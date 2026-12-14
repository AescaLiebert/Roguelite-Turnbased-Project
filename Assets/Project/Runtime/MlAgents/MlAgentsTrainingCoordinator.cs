using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FightingAllstar.Contracts.Meta;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Combat.AI;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Meta;
using FightingAllstar.Core.Meta.Rl;
using FightingAllstar.Core.Run;
using FightingAllstar.Core.Studio;
using FightingAllstar.Presentation.Content;
using FightingAllstar.Presentation.Route;
using FightingAllstar.Services.Meta;
using Newtonsoft.Json;
using UnityEngine;

namespace FightingAllstar.Runtime.MlAgents
{
    public enum MlAgentsSeriesFilter
    {
        OpenCircuitAllSeries = 0,
        KOF = 1,
        Tekken = 2,
        SoulCalibur = 3,
        GenshinImpact = 4
    }

    public enum MlAgentsTrainingMode
    {
        /// <summary>Balanced Swiss + 4th-slot playoff matchmaking across manual teams + smart generated candidates.</summary>
        BalancedRosterPool = 0,
        /// <summary>Runs manual teams through a clean gauntlet first, then transitions to balanced Swiss matchmaking.</summary>
        ManualActorGauntlet = 1
    }

    /// <summary>
    /// Coordinates local headless ML-Agents episodes over FightingAllstar.Core.BattleEngine,
    /// checks ManualMetaTeamRegistrySO FIRST before generating role/rarity-aware candidate teams,
    /// prevents stale pre-change W/L records from leaking via EvalEpoch guards,
    /// runs Swiss Elo-neighbor + 4th-slot sibling playoff matchmaking with periodic evolution,
    /// and exports Phase/Sub-Phase-isolated TeamMetaSnapshot JSON into StreamingAssets/MetaTierlists/.
    /// </summary>
    public sealed class MlAgentsTrainingCoordinator : MonoBehaviour
    {
        [Header("Target META Bucket (Strict Phase Isolation)")]
        [SerializeField] private MlAgentsSeriesFilter seriesFilter = MlAgentsSeriesFilter.OpenCircuitAllSeries;
        [SerializeField] private CharacterMainPhase mainPhase = CharacterMainPhase.PreRelease;
        [SerializeField] private CharacterSubPhase subPhase = CharacterSubPhase.Launch;
        [SerializeField] private DungeonMode dungeonMode = DungeonMode.Route;
        [SerializeField] private string contentVersion = "";

        [Header("Manual Teams (Checked First Before Generation)")]
        [Tooltip("Optional shared ScriptableObject registry of manual teams (auto-loads Resources/Meta/ManualMetaTeamRegistry if unassigned). Checked FIRST before generating candidates.")]
        [SerializeField] private ManualMetaTeamRegistrySO manualTeamRegistry;
        [Tooltip("Additional scene-local manual 4-fighter teams. Always injected before candidate generation in BOTH BalancedRosterPool and ManualActorGauntlet.")]
        [SerializeField] private List<ManualTeamFormation> manualActorTeams = new List<ManualTeamFormation>();

        [Header("Training & Matchmaking Mode")]
        [SerializeField] private MlAgentsTrainingMode trainingMode = MlAgentsTrainingMode.BalancedRosterPool;
        [Tooltip("Loads and preserves existing ranked teams from this bucket's JSON when EvalEpoch & ModelVersion match.")]
        [SerializeField] private bool loadExistingTierlistAsOpponents = true;
        [Tooltip("Keep false for symmetric Self-Play (both sides share the same RL policy). Set true only when Side A and Side B use different AI policies.")]
        [SerializeField] private bool scoreActorSideOnly = false;
        [Tooltip("Prevents ManualActorGauntlet from subtracting losses/Elo from opponent teams while benchmarking a manual team.")]
        [SerializeField] private bool protectOpponentStatsInGauntlet = true;
        [Tooltip("After each manual team finishes this many gauntlet rounds (0 = unlimited), automatically transition to balanced Swiss matchmaking across the whole pool so rankings stay calibrated.")]
        [SerializeField, Range(0, 10)] private int maxGauntletRoundsPerManualTeam = 2;

        [Header("Swiss Matchmaking & 4th-Slot Evolution")]
        [Tooltip("Fraction of matches paired against Elo-neighbor peers so top teams fight top teams instead of farming weak filler.")]
        [SerializeField, Range(0f, 0.9f)] private float swissMatchmakingRatio = 0.55f;
        [Tooltip("Fraction of matches pitting sibling teams with the SAME 3-active core against each other to isolate the true strongest 4th slot.")]
        [SerializeField, Range(0f, 0.5f)] private float fourthSlotPlayoffRatio = 0.25f;
        [Tooltip("Periodically evolves top cores per Enemy AI personality using learned pair synergy, retiring weak same-personality non-manual filler under strict diversity caps.")]
        [SerializeField] private bool enablePoolEvolution = true;
        [SerializeField, Range(50, 1000)] private int evolveEveryNEpisodes = 150;
        [Tooltip("Maximum fraction of the training pool any single character may occupy (~12% => ~18/150; auto-floored for tiny rosters).")]
        [SerializeField, Range(0.05f, 0.5f)] private float maxCharacterPoolShare = 0.12f;
        [Tooltip("Maximum variants of any identical 3-active core allowed in the training pool during seeding and evolution.")]
        [SerializeField, Range(1, 5)] private int maxActiveCoreVariantsInPool = 2;
        [Tooltip("Minimum share of the pool preserved per Enemy AI personality (Reckless, Defensive, Tactical, Genius) during evolution.")]
        [SerializeField, Range(0.05f, 0.25f)] private float minPersonalityQuotaShare = 0.20f;
        [Tooltip("Maximum new challengers added per evolution cycle to keep pool churn low.")]
        [SerializeField, Range(1, 4)] private int maxEvolutionAdditionsPerStep = 2;

        [Header("Evaluation Epoch & Leak Guard")]
        [Tooltip("Bump this whenever battle rules, rewards, or arena setup change so stale pre-change W/L stats cannot leak into the tierlist.")]
        [SerializeField] private string evalEpoch = "selfplay-v3";
        [Tooltip("When true, ignores stale W/L/Elo records from older EvalEpoch or ModelVersion JSON files.")]
        [SerializeField] private bool resetStatsOnEpochMismatch = true;

        [Header("Phase Continuity (Soft-Reset Champions)")]
        [Tooltip("When starting a fresh sub-phase (no current .ai_eval.json yet), seeds Top-K defending champions from the previous sub-phase using soft-reset Elo and capped virtual matches.")]
        [SerializeField] private bool inheritPreviousPhaseChampions = true;
        [SerializeField, Range(4, 64)] private int previousPhaseTopK = 24;
        [SerializeField, Range(0f, 1f)] private float carryoverEloRetention = 0.5f;
        [SerializeField, Range(1, 20)] private int carryoverMaxSeedMatches = 8;

        [Header("Benchmark Rules")]
        [SerializeField] private int benchmarkLevel = 90;
        [SerializeField, Range(0, 5)] private int benchmarkConstellation = 0;
        [SerializeField] private BattleModeMask passiveMode = BattleModeMask.PvE;
        [SerializeField, Range(4, 150)] private int maxCandidateTeams = 96;
        [SerializeField] private string modelVersion = "local-mlagent-v2";

        [Header("Local Snapshot Export")]
        [SerializeField] private int exportEveryNEpisodes = 25;
        [SerializeField] private bool exportOnDisable = true;

        private sealed class TeamStats
        {
            public string TeamKey;
            public string ActiveCoreKey;
            public string[] Slots;
            public string Archetype;
            public AiPersonality Personality;
            public int Wins;
            public int Losses;
            public int Draws;
            public double Elo = 1500.0;
            public long TotalRemainingHpBp;
            public int HpSamples;
            public long TotalWinTurnsX10;
            public int WinTurnSamples;
            public int CleanWins;
            public bool IsManualActor;

            public int TotalMatches => Wins + Losses + Draws;
        }

        private DungeonProfile _profile;
        private string _bucketKey;
        private TeamMetaSnapshot _previousPhaseSnapshot;
        private List<CharacterDefinition> _eligibleRoster;
        private Dictionary<string, CharacterDefinition> _byId;
        private List<TeamStats> _allTeams;
        private Dictionary<string, TeamStats> _teamsByKey;
        private List<TeamStats> _actorTeams;
        private List<TeamStats> _opponentGauntlet;
        private readonly PairSynergyMatrix _pairSynergy = new PairSynergyMatrix();
        private System.Random _rng;
        private int _nextActorCursor;
        private int _gauntletRound;
        private bool _gauntletCompleted;
        private int _episodesCompleted;
        private bool _initialized;
        private string _metaOutputDirOverride;

        public string BucketKey => _bucketKey;
        public int EpisodesCompleted => _episodesCompleted;

        public void ConfigureTarget(MlAgentsSeriesFilter series, CharacterMainPhase phase, CharacterSubPhase sub,
            DungeonMode mode = DungeonMode.Route, int candidateLimit = 64)
        {
            seriesFilter = series;
            mainPhase = phase;
            subPhase = sub;
            dungeonMode = mode;
            maxCandidateTeams = Mathf.Clamp(candidateLimit, 4, 150);
        }

        private void Awake()
        {
            Application.runInBackground = true;
            EnsureInitialized();
        }

        private void OnDisable()
        {
            if (exportOnDisable && _initialized && _episodesCompleted > 0)
                ExportCurrentSnapshot();
        }

        private void OnApplicationQuit()
        {
            if (exportOnDisable && _initialized && _episodesCompleted > 0)
                ExportCurrentSnapshot();
        }

        public void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;
            ApplyRuntimeOverrides();
            _rng = new System.Random(unchecked(Environment.TickCount ^ Guid.NewGuid().GetHashCode()));

            if (manualTeamRegistry == null)
                manualTeamRegistry = Resources.Load<ManualMetaTeamRegistrySO>("Meta/ManualMetaTeamRegistry");

            var seriesId = ResolveSeriesId(seriesFilter);
            var phaseNum = Math.Max(1, CharacterPhaseRules.MainPhaseCode(mainPhase));
            var subNum = Math.Max(0, CharacterPhaseRules.SubPhaseCode(subPhase));

            _profile = dungeonMode == DungeonMode.SeriesChallengeBoss && !string.IsNullOrEmpty(seriesId)
                ? DungeonProfile.SeriesChallengeBoss(seriesId, phaseNum, subNum)
                : DungeonProfile.Filtered(seriesId, phaseNum, subNum);
            _profile = EnemyTemplateLibrarySO.ApplyResourcesTo(_profile);

            var loadedCatalog = CharacterObjectCatalogBuilder.Load(null);
            if (string.IsNullOrWhiteSpace(contentVersion))
                contentVersion = string.IsNullOrWhiteSpace(loadedCatalog?.ContentVersion)
                    ? TeamMetaKeyRules.DefaultContentVersion
                    : loadedCatalog.ContentVersion;
            _bucketKey = TeamMetaKeyRules.BuildBucketKey(_profile, contentVersion);

            var catalog = loadedCatalog?.Characters;
            var eligible = catalog?.Where(c => c != null && c.RuntimeReady && c.BaseStats != null && _profile.Accepts(c)).ToList();

            if (eligible == null || eligible.Select(TeamIdentityRules.Identity).Distinct().Count() < 4)
            {
                var fallback = GenshinStarterRoster.Create();
                foreach (var c in fallback)
                {
                    if (c.MainPhase == CharacterMainPhase.Unassigned) c.MainPhase = CharacterMainPhase.PreRelease;
                    if (c.SubPhase == CharacterSubPhase.Unassigned) c.SubPhase = CharacterSubPhase.Launch;
                }
                eligible = fallback.Where(c => _profile.Accepts(c)).ToList();
                if (eligible.Select(TeamIdentityRules.Identity).Distinct().Count() < 4) eligible = fallback;
            }

            _eligibleRoster = eligible;
            _byId = new Dictionary<string, CharacterDefinition>(StringComparer.Ordinal);
            foreach (var c in eligible)
                if (!_byId.ContainsKey(c.Id)) _byId.Add(c.Id, c);

            BuildPools(eligible);
            var manualCount = _allTeams.Count(t => t.IsManualActor);
            Debug.Log("[ML-Agents] Coordinator initialized (" + trainingMode + ", epoch=" + evalEpoch + ") for " + _bucketKey +
                " (" + _profile.DisplayName + "): " + _allTeams.Count + " total team(s) (" + manualCount + " manual), " +
                _actorTeams.Count + " actor(s) vs " + _opponentGauntlet.Count + " opponent(s), scoreActorSideOnly=" + scoreActorSideOnly + ".");
        }

        public BattleState CreateEpisode(out string playerTeamKey, out string opponentTeamKey)
        {
            EnsureInitialized();
            if (_allTeams.Count == 0)
                throw new InvalidOperationException("ML-Agents needs a team of four eligible fighters with distinct character identities.");

            TeamStats actorTeam;
            TeamStats oppTeam;

            if (IsActiveGauntletPhase())
            {
                var actorIndex = _nextActorCursor % _actorTeams.Count;
                actorTeam = _actorTeams[actorIndex];
                var oppIndex = (actorIndex + _gauntletRound) % _opponentGauntlet.Count;
                oppTeam = _opponentGauntlet[oppIndex];
                if (_opponentGauntlet.Count > 1 && string.Equals(actorTeam.TeamKey, oppTeam.TeamKey, StringComparison.Ordinal))
                    oppTeam = _opponentGauntlet[(oppIndex + 1) % _opponentGauntlet.Count];

                _nextActorCursor++;
                if (_nextActorCursor % Math.Max(1, _actorTeams.Count) == 0)
                {
                    _gauntletRound++;
                    if (maxGauntletRoundsPerManualTeam > 0 &&
                        _gauntletRound >= maxGauntletRoundsPerManualTeam * Math.Max(1, _opponentGauntlet.Count))
                    {
                        _gauntletCompleted = true;
                        _actorTeams = new List<TeamStats>(_allTeams);
                        _opponentGauntlet = new List<TeamStats>(_allTeams);
                        Debug.Log("[ML-Agents] Manual gauntlet completed (" + maxGauntletRoundsPerManualTeam +
                            " full round(s)); switching to balanced Swiss + 4th-slot playoff matchmaking across all " +
                            _allTeams.Count + " teams.");
                    }
                }
            }
            else
            {
                actorTeam = PickLowestMatchActor();
                oppTeam = PickBalancedSwissOpponent(actorTeam);
                _nextActorCursor++;
            }

            playerTeamKey = actorTeam.TeamKey;
            opponentTeamKey = oppTeam.TeamKey;

            var seedBytes = Guid.NewGuid().ToByteArray();
            var combatSeed = BitConverter.ToUInt64(seedBytes, 0);
            var drawSeed = BitConverter.ToUInt64(seedBytes, 8);

            var lab = new BattleLabConfiguration
            {
                Mode = BattleLabMode.RealBattle,
                PassiveMode = passiveMode,
                FirstTurn = BattleLabFirstTurn.CombatClass,
                Seed = combatSeed
            };

            for (var i = 0; i < 4; i++)
            {
                lab.Actors.Add(new BattleLabFighter
                {
                    Definition = _byId[actorTeam.Slots[i]].Clone(),
                    Position = i,
                    Level = benchmarkLevel,
                    Tier = benchmarkConstellation
                });
                lab.Targets.Add(new BattleLabFighter
                {
                    Definition = _byId[oppTeam.Slots[i]].Clone(),
                    Position = i,
                    Level = benchmarkLevel,
                    Tier = benchmarkConstellation
                });
            }

            return BattleLabSimulation.Create(lab, out _, combatSeed, drawSeed);
        }

        public void RecordEpisodeOutcome(string playerTeamKey, string opponentTeamKey, TeamSide? winner, bool isDraw)
        {
            RecordEpisodeOutcome(playerTeamKey, opponentTeamKey,
                new BattleEpisodeMetrics(winner, isDraw, turnCount: 0, 0, 0, false, false));
        }

        public void RecordEpisodeOutcome(string playerTeamKey, string opponentTeamKey, BattleEpisodeMetrics metrics)
        {
            if (!_initialized) return;
            _teamsByKey.TryGetValue(playerTeamKey ?? string.Empty, out var actor);
            _teamsByKey.TryGetValue(opponentTeamKey ?? string.Empty, out var opponent);

            if (actor != null && opponent != null)
            {
                var actorOnly = scoreActorSideOnly || (IsActiveGauntletPhase() && protectOpponentStatsInGauntlet);
                double scoreActor;
                if (metrics.IsDraw || !metrics.Winner.HasValue)
                {
                    actor.Draws++;
                    if (!actorOnly) opponent.Draws++;
                    scoreActor = 0.5;
                }
                else if (metrics.Winner.Value == TeamSide.Player)
                {
                    actor.Wins++;
                    if (metrics.TurnCount > 0)
                    {
                        actor.TotalWinTurnsX10 += metrics.TurnCount * 10L;
                        actor.WinTurnSamples++;
                    }
                    if (metrics.PlayerCleanWin) actor.CleanWins++;

                    if (!actorOnly) opponent.Losses++;
                    scoreActor = 1.0;
                }
                else
                {
                    actor.Losses++;
                    if (!actorOnly)
                    {
                        opponent.Wins++;
                        if (metrics.TurnCount > 0)
                        {
                            opponent.TotalWinTurnsX10 += metrics.TurnCount * 10L;
                            opponent.WinTurnSamples++;
                        }
                        if (metrics.OpponentCleanWin) opponent.CleanWins++;
                    }
                    scoreActor = 0.0;
                }

                if (metrics.TurnCount > 0)
                {
                    actor.TotalRemainingHpBp += Math.Max(0, Math.Min(10000, metrics.PlayerRemainingHpBp));
                    actor.HpSamples++;
                    if (!actorOnly)
                    {
                        opponent.TotalRemainingHpBp += Math.Max(0, Math.Min(10000, metrics.OpponentRemainingHpBp));
                        opponent.HpSamples++;
                    }
                }

                // Strength-of-schedule Elo update: beating higher-Elo opponents rewards more points.
                var expectedActor = 1.0 / (1.0 + Math.Pow(10.0, (opponent.Elo - actor.Elo) / 400.0));
                actor.Elo += 24.0 * (scoreActor - expectedActor);
                if (!actorOnly)
                    opponent.Elo += 24.0 * ((1.0 - scoreActor) - (1.0 - expectedActor));

                // Feed empirical outcome into the learned pair-synergy matrix
                _pairSynergy.RecordTeamMatch(actor.Slots, scoreActor);
                if (!actorOnly)
                    _pairSynergy.RecordTeamMatch(opponent.Slots, 1.0 - scoreActor);
            }

            _episodesCompleted++;
            if (enablePoolEvolution && !IsActiveGauntletPhase() &&
                evolveEveryNEpisodes > 0 && _episodesCompleted % evolveEveryNEpisodes == 0)
            {
                EvolveCandidatePool();
            }

            if (exportEveryNEpisodes > 0 && _episodesCompleted % exportEveryNEpisodes == 0)
                ExportCurrentSnapshot();
        }

        [ContextMenu("Export META Snapshot Now")]
        public void ExportCurrentSnapshot()
        {
            if (!_initialized || _allTeams == null) return;
            var evals = new List<AiTeamEvaluationRecord>();
            foreach (var c in _allTeams)
            {
                if (c.TotalMatches <= 0) continue;
                evals.Add(new AiTeamEvaluationRecord
                {
                    BucketKey = _bucketKey,
                    Slots = (string[])c.Slots.Clone(),
                    DisplayArchetype = c.Archetype,
                    Wins = c.Wins,
                    Losses = c.Losses,
                    Draws = c.Draws,
                    EloRating = (int)Math.Round(c.Elo),
                    AvgRemainingHpBp = c.HpSamples > 0 ? (int)Math.Round((double)c.TotalRemainingHpBp / c.HpSamples) : 0,
                    AvgWinTurnsX10 = c.WinTurnSamples > 0 ? (int)Math.Round((double)c.TotalWinTurnsX10 / c.WinTurnSamples) : 0,
                    CleanWinCount = c.CleanWins,
                    IsManualTeam = c.IsManualActor,
                    ModelVersion = modelVersion
                });
            }

            if (evals.Count == 0) return;

            var rankCfg = TeamMetaRankingConfig.Default;
            rankCfg.MinBucketAiMatches = Math.Min(rankCfg.MinBucketAiMatches, Math.Max(4, evals.Sum(e => e.TotalMatches)));
            rankCfg.MinTeamAiMatches = 2;
            rankCfg.AllowAiSeededColdStart = true;

            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var snapshot = TeamMetaRankingEngine.BuildSnapshot(_profile, contentVersion, null, evals, now, rankCfg, _previousPhaseSnapshot);
            var batch = new AiBucketEvaluationBatch
            {
                BucketKey = _bucketKey,
                ContentVersion = TeamMetaKeyRules.NormalizeContentVersion(contentVersion),
                ModelVersion = modelVersion,
                EvalEpoch = evalEpoch,
                EvaluatedAtUnixSeconds = now,
                Results = evals
            };

            var dir = GetMetaTierlistsDirectory();
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            var safe = TeamMetaKeyRules.ToSafeFileName(_bucketKey);
            var snapPath = Path.Combine(dir, safe + ".json");
            var evalPath = Path.Combine(dir, safe + ".ai_eval.json");

            File.WriteAllText(snapPath, JsonConvert.SerializeObject(snapshot, Formatting.Indented));
            File.WriteAllText(evalPath, JsonConvert.SerializeObject(batch, Formatting.Indented));
            TeamMetaService.Instance.InvalidateCache(_bucketKey);

            var manualSummary = string.Empty;
            var firstManual = _allTeams.FirstOrDefault(t => t.IsManualActor);
            if (firstManual != null)
            {
                var ranked = snapshot.Teams.Find(t => string.Equals(t.TeamKey, firstManual.TeamKey, StringComparison.Ordinal));
                if (ranked != null)
                    manualSummary = " | Manual [" + firstManual.Archetype + "] -> Rank #" + ranked.Rank +
                        " (" + (ranked.AiWinRateBp / 100.0).ToString("F1") + "% Win, Elo " + ranked.EloRating +
                        ", Dom " + (ranked.DominanceScoreBp / 100.0).ToString("F1") + "%)";
            }

            Debug.Log("[ML-Agents] Exported " + snapshot.Teams.Count + " teams (" + _episodesCompleted +
                " episodes, epoch=" + evalEpoch + ")" + manualSummary + " -> " + snapPath);
        }

        [ContextMenu("Archive & Reset Current Bucket JSON")]
        public void ArchiveAndResetCurrentBucket()
        {
            var seriesId = ResolveSeriesId(seriesFilter);
            var phaseNum = Math.Max(1, CharacterPhaseRules.MainPhaseCode(mainPhase));
            var subNum = Math.Max(0, CharacterPhaseRules.SubPhaseCode(subPhase));
            var profile = dungeonMode == DungeonMode.SeriesChallengeBoss && !string.IsNullOrEmpty(seriesId)
                ? DungeonProfile.SeriesChallengeBoss(seriesId, phaseNum, subNum)
                : DungeonProfile.Filtered(seriesId, phaseNum, subNum);
            var ver = string.IsNullOrWhiteSpace(contentVersion) ? "scriptable-object-cards-v1" : contentVersion;
            var key = TeamMetaKeyRules.BuildBucketKey(profile, ver);
            var safe = TeamMetaKeyRules.ToSafeFileName(key);
            var dir = GetMetaTierlistsDirectory();
            var snapPath = Path.Combine(dir, safe + ".json");
            var evalPath = Path.Combine(dir, safe + ".ai_eval.json");

            var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var archiveDir = Path.Combine(Application.dataPath, "..", "Tools", "MlAgentsTraining", "archive", "reset_" + safe + "_" + stamp);
            var moved = 0;

            foreach (var src in new[] { snapPath, evalPath })
            {
                if (!File.Exists(src)) continue;
                Directory.CreateDirectory(archiveDir);
                File.Copy(src, Path.Combine(archiveDir, Path.GetFileName(src)), overwrite: true);
                File.Delete(src);
                moved++;
            }

            TeamMetaService.Instance.InvalidateCache(key);
            Debug.Log("[ML-Agents] Archived & reset " + moved + " file(s) for " + key + " -> " + archiveDir);
        }

        private bool IsActiveGauntletPhase() =>
            trainingMode == MlAgentsTrainingMode.ManualActorGauntlet && !_gauntletCompleted && _actorTeams != null && _actorTeams.Count > 0;

        private TeamStats PickLowestMatchActor()
        {
            var minMatches = _actorTeams.Min(t => t.TotalMatches);
            // Allow small window (+2) so 16 parallel arenas spread across different under-sampled teams.
            var candidates = _actorTeams.Where(t => t.TotalMatches <= minMatches + 2).ToList();
            if (candidates.Count == 0) return _actorTeams[_nextActorCursor % _actorTeams.Count];
            return candidates[_rng.Next(candidates.Count)];
        }

        private TeamStats PickBalancedSwissOpponent(TeamStats actor)
        {
            var others = _opponentGauntlet.Where(t => !string.Equals(t.TeamKey, actor.TeamKey, StringComparison.Ordinal)).ToList();
            if (others.Count == 0) return actor;

            var roll = _rng.NextDouble();

            // 1. Direct 4th-Slot Sibling Playoff: pit teams sharing the SAME 3-active core against each other!
            if (roll < fourthSlotPlayoffRatio && !string.IsNullOrEmpty(actor.ActiveCoreKey))
            {
                var siblings = others
                    .Where(t => string.Equals(t.ActiveCoreKey, actor.ActiveCoreKey, StringComparison.Ordinal))
                    .OrderBy(t => t.TotalMatches)
                    .ToList();
                if (siblings.Count > 0)
                    return siblings[_rng.Next(Math.Min(3, siblings.Count))];
            }

            // 2. Swiss Elo-Neighbor Matchmaking: pit peers of similar Elo against each other
            if (roll < fourthSlotPlayoffRatio + swissMatchmakingRatio)
            {
                var windowSize = Math.Max(4, Math.Min(12, others.Count / 4 + 3));
                var neighbors = others
                    .OrderBy(t => Math.Abs(t.Elo - actor.Elo))
                    .Take(windowSize)
                    .OrderBy(t => t.TotalMatches)
                    .Take(Math.Max(2, windowSize / 2))
                    .ToList();
                if (neighbors.Count > 0)
                    return neighbors[_rng.Next(neighbors.Count)];
            }

            // 3. Broad ladder coverage: bias toward under-sampled opponents across all tiers
            var minOppMatches = others.Min(t => t.TotalMatches);
            var underSampled = others.Where(t => t.TotalMatches <= minOppMatches + 4).ToList();
            var pool = underSampled.Count > 0 ? underSampled : others;
            return pool[_rng.Next(pool.Count)];
        }

        private int ComputeEffectivePoolCharCap(int poolCap)
        {
            var distinctIds = _eligibleRoster != null
                ? Math.Max(4, _eligibleRoster.Select(TeamIdentityRules.Identity).Distinct().Count())
                : 4;
            var configured = Math.Max(2, (int)Math.Ceiling(poolCap * Math.Max(0.05f, maxCharacterPoolShare)));
            var minFeasible = (int)Math.Ceiling((4.0 * poolCap) / distinctIds) + 2;
            return Math.Max(configured, minFeasible);
        }

        private void BuildPoolUsageMaps(
            out Dictionary<string, int> charCounts,
            out Dictionary<string, int> coreCounts,
            out Dictionary<AiPersonality, int> personalityCounts)
        {
            charCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            coreCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            personalityCounts = new Dictionary<AiPersonality, int>
            {
                [AiPersonality.Reckless] = 0,
                [AiPersonality.Defensive] = 0,
                [AiPersonality.Tactical] = 0,
                [AiPersonality.Genius] = 0
            };

            if (_allTeams == null) return;
            foreach (var t in _allTeams)
            {
                if (t?.Slots == null) continue;
                foreach (var id in t.Slots)
                {
                    if (!string.IsNullOrEmpty(id))
                        charCounts[id] = charCounts.TryGetValue(id, out var c) ? c + 1 : 1;
                }
                if (!string.IsNullOrEmpty(t.ActiveCoreKey))
                    coreCounts[t.ActiveCoreKey] = coreCounts.TryGetValue(t.ActiveCoreKey, out var cc) ? cc + 1 : 1;
                personalityCounts[t.Personality] = personalityCounts.TryGetValue(t.Personality, out var pc) ? pc + 1 : 1;
            }
        }

        private static bool PassesPoolDiversityCaps(
            string[] slots,
            Dictionary<string, int> charCounts,
            int maxPerChar,
            Dictionary<string, int> coreCounts,
            int maxPerCore)
        {
            if (slots == null || slots.Length != 4) return false;
            if (maxPerChar > 0 && charCounts != null)
            {
                for (var i = 0; i < 4; i++)
                {
                    if (charCounts.TryGetValue(slots[i], out var c) && c >= maxPerChar)
                        return false;
                }
            }
            if (maxPerCore > 0 && coreCounts != null &&
                TeamMetaKeyRules.TryBuildActiveCoreKey(slots, out var coreKey) &&
                coreCounts.TryGetValue(coreKey, out var cc) && cc >= maxPerCore)
            {
                return false;
            }
            return true;
        }

        private void EvolveCandidatePool()
        {
            if (_eligibleRoster == null || _eligibleRoster.Count < 4 || _allTeams == null || _allTeams.Count < 4)
                return;

            var cap = Math.Max(4, maxCandidateTeams);
            var effectiveCharCap = ComputeEffectivePoolCharCap(cap);
            var coreCap = Math.Max(1, maxActiveCoreVariantsInPool);
            var maxAdditions = Math.Max(1, maxEvolutionAdditionsPerStep);

            BuildPoolUsageMaps(out var charCounts, out var coreCounts, out var personalityCounts);
            var existingKeys = new HashSet<string>(_teamsByKey.Keys, StringComparer.Ordinal);

            // Cycle through Enemy AI personalities so each archetype evolves fairly and keeps its quota
            var personalities = new[]
            {
                AiPersonality.Reckless,
                AiPersonality.Defensive,
                AiPersonality.Tactical,
                AiPersonality.Genius
            };
            var startOffset = (_episodesCompleted / Math.Max(1, evolveEveryNEpisodes)) % personalities.Length;
            var addedCount = 0;

            for (var pIdx = 0; pIdx < personalities.Length && addedCount < maxAdditions; pIdx++)
            {
                var targetPersonality = personalities[(startOffset + pIdx) % personalities.Length];
                var samePersonalityPool = _allTeams.Where(t => t.Personality == targetPersonality).ToList();
                if (samePersonalityPool.Count < 2) continue;

                // Same-personality replacement: only retire a weak non-manual team of the SAME personality
                TeamStats weakest = null;
                if (_allTeams.Count >= cap)
                {
                    weakest = samePersonalityPool
                        .Where(t => !t.IsManualActor && t.TotalMatches >= 12)
                        .OrderBy(t => t.Elo)
                        .ThenBy(t => (double)t.Wins / Math.Max(1, t.TotalMatches))
                        .FirstOrDefault();
                    if (weakest == null) continue;
                }

                // Temporarily subtract weakest's usage when checking whether replacement fits caps
                if (weakest != null)
                {
                    foreach (var id in weakest.Slots)
                        if (charCounts.ContainsKey(id)) charCounts[id]--;
                    if (!string.IsNullOrEmpty(weakest.ActiveCoreKey) && coreCounts.ContainsKey(weakest.ActiveCoreKey))
                        coreCounts[weakest.ActiveCoreKey]--;
                }

                GeneratedCandidateTeam chosen = null;

                // 1. Primary: orchestrate a high-lift learned-pair challenger of targetPersonality under caps
                chosen = TeamCandidateGenerator.BuildPairSynergyChallenger(
                    _eligibleRoster, _pairSynergy, targetPersonality, existingKeys,
                    charCounts, effectiveCharCap, coreCounts, coreCap, passiveMode, _rng);

                // 2. Fallback: 4th-slot Reserve optimization on Top 3 cores of targetPersonality under caps
                if (chosen == null)
                {
                    var topSameCores = samePersonalityPool
                        .Where(t => t.TotalMatches >= 6)
                        .OrderByDescending(t => t.Elo)
                        .ToList();
                    var seenCores = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var top in topSameCores)
                    {
                        if (seenCores.Count >= 3 || chosen != null) break;
                        if (string.IsNullOrEmpty(top.ActiveCoreKey) || !seenCores.Add(top.ActiveCoreKey)) continue;
                        if (coreCounts.TryGetValue(top.ActiveCoreKey, out var cc) && cc >= coreCap) continue;

                        var variants = TeamCandidateGenerator.GenerateFourthSlotPlayoffVariants(
                            top.Slots, _eligibleRoster, existingKeys, maxVariants: 2, passiveMode: passiveMode);
                        foreach (var v in variants)
                        {
                            if (v.Personality != targetPersonality) continue;
                            if (!PassesPoolDiversityCaps(v.Slots, charCounts, effectiveCharCap, coreCounts, coreCap)) continue;
                            chosen = v;
                            break;
                        }
                    }
                }

                if (chosen == null || !TeamMetaKeyRules.TryCanonicalizeTeam(chosen.Slots, out var chosenKey, out _))
                {
                    // Restore weakest's counts if no valid replacement was found
                    if (weakest != null)
                    {
                        foreach (var id in weakest.Slots)
                            charCounts[id] = charCounts.TryGetValue(id, out var c) ? c + 1 : 1;
                        if (!string.IsNullOrEmpty(weakest.ActiveCoreKey))
                            coreCounts[weakest.ActiveCoreKey] = coreCounts.TryGetValue(weakest.ActiveCoreKey, out var cc) ? cc + 1 : 1;
                    }
                    continue;
                }

                if (weakest != null)
                {
                    _allTeams.Remove(weakest);
                    _teamsByKey.Remove(weakest.TeamKey);
                    _actorTeams.Remove(weakest);
                    _opponentGauntlet.Remove(weakest);
                }

                existingKeys.Add(chosenKey);
                var created = RegisterTeamInternal(chosen.Slots, chosen.Archetype, isManual: false);
                if (created != null)
                {
                    foreach (var id in created.Slots)
                        charCounts[id] = charCounts.TryGetValue(id, out var c) ? c + 1 : 1;
                    if (!string.IsNullOrEmpty(created.ActiveCoreKey))
                        coreCounts[created.ActiveCoreKey] = coreCounts.TryGetValue(created.ActiveCoreKey, out var cc) ? cc + 1 : 1;
                    if (!_actorTeams.Contains(created)) _actorTeams.Add(created);
                    if (!_opponentGauntlet.Contains(created)) _opponentGauntlet.Add(created);
                    addedCount++;
                }
            }

            if (addedCount > 0)
                Debug.Log("[ML-Agents] Evolution step (@" + _episodesCompleted + " ep): added " + addedCount +
                    " diversity-capped challenger(s) (pool=" + _allTeams.Count + ", pairsTracked=" + _pairSynergy.TrackedPairCount + ").");
        }

        private void BuildPools(List<CharacterDefinition> eligible)
        {
            _allTeams = new List<TeamStats>();
            _teamsByKey = new Dictionary<string, TeamStats>(StringComparer.Ordinal);
            _actorTeams = new List<TeamStats>();
            _opponentGauntlet = new List<TeamStats>();
            _pairSynergy.Clear();
            _gauntletCompleted = false;
            _gauntletRound = 0;
            _nextActorCursor = 0;

            // 1. ALWAYS check & register Manual Teams FIRST (shared registry + scene-local list)
            var manualSources = new List<ManualTeamFormation>();
            if (manualTeamRegistry?.Teams != null) manualSources.AddRange(manualTeamRegistry.Teams);
            if (manualActorTeams != null) manualSources.AddRange(manualActorTeams);

            var registeredManual = 0;
            foreach (var manual in manualSources)
            {
                if (manual == null || !manual.IsEnabled) continue;
                var team = RegisterTeamInternal(manual.ToDefinitionIds(), manual.TeamName, isManual: true);
                if (team != null)
                {
                    registeredManual++;
                    if (!_actorTeams.Contains(team)) _actorTeams.Add(team);
                }
                else if (manual.HasAnyFighterAssigned())
                {
                    Debug.LogWarning("[ML-Agents] Skipped manual team '" + manual.TeamName +
                        "': requires 4 eligible runtime-ready fighters with distinct character identities for " + _profile.DisplayName + ".");
                }
            }
            if (registeredManual > 0)
                Debug.Log("[ML-Agents] Checked manual teams first: registered " + registeredManual + " eligible manual team(s).");

            // Load previous sub-phase published snapshot (if any) for NEW / rising / falling trend badges.
            _previousPhaseSnapshot = TryLoadPreviousPhaseSnapshot();

            // 2. Load & preserve existing ranked teams from this exact bucket's .ai_eval.json ONLY IF EvalEpoch matches
            var loadedCurrent = false;
            if (loadExistingTierlistAsOpponents)
            {
                var existingBatch = TryLoadAiEvalBatch(_bucketKey);
                if (existingBatch?.Results != null && existingBatch.Results.Count > 0)
                {
                    var epochMatches = IsMatchingEvalEpoch(existingBatch);
                    if (!epochMatches && resetStatsOnEpochMismatch)
                    {
                        Debug.LogWarning("[ML-Agents] Existing .ai_eval.json for " + _bucketKey +
                            " has stale epoch/model ('" + (existingBatch.EvalEpoch ?? "legacy") + "' / '" +
                            (existingBatch.ModelVersion ?? "none") + "', expected '" + evalEpoch + "' / '" + modelVersion +
                            "'). Ignoring legacy W/L/Elo records to prevent old-version leakage.");
                    }
                    else
                    {
                        foreach (var rec in existingBatch.Results.OrderByDescending(r => r.EloRating))
                        {
                            var team = RegisterTeamInternal(
                                rec.Slots, rec.DisplayArchetype, isManual: rec.IsManualTeam,
                                rec.Wins, rec.Losses, rec.Draws, rec.EloRating,
                                rec.AvgRemainingHpBp, rec.AvgWinTurnsX10, rec.CleanWinCount);
                            if (team == null) continue;
                            loadedCurrent = true;
                            if (!_opponentGauntlet.Contains(team))
                                _opponentGauntlet.Add(team);
                        }
                    }
                }
            }

            // 2b. Soft-reset Top-K defending champions from previous sub-phase (only if same epoch or guard disabled)
            if (!loadedCurrent && inheritPreviousPhaseChampions &&
                TeamMetaKeyRules.TryBuildPreviousBucketKey(_profile, contentVersion, out var prevBucketKey))
            {
                var prevBatch = TryLoadAiEvalBatch(prevBucketKey);
                if (prevBatch?.Results != null && prevBatch.Results.Count > 0)
                {
                    if (!IsMatchingEvalEpoch(prevBatch) && resetStatsOnEpochMismatch)
                    {
                        Debug.LogWarning("[ML-Agents] Skipping previous-phase carryover from " + prevBucketKey +
                            " because its EvalEpoch ('" + (prevBatch.EvalEpoch ?? "legacy") + "') does not match '" + evalEpoch + "'.");
                    }
                    else
                    {
                        var softCarried = TeamMetaRankingEngine.CreateSoftResetCarryover(
                            prevBatch, _bucketKey, previousPhaseTopK, carryoverEloRetention, carryoverMaxSeedMatches);
                        var targetCapForCarry = Math.Max(4, maxCandidateTeams);
                        var carryCharCap = Math.Max(2, ComputeEffectivePoolCharCap(targetCapForCarry) / 2);
                        var carryCoreCap = Math.Max(1, maxActiveCoreVariantsInPool);
                        BuildPoolUsageMaps(out var carryChars, out var carryCores, out _);
                        var seededCount = 0;
                        foreach (var rec in softCarried)
                        {
                            if (!PassesPoolDiversityCaps(rec.Slots, carryChars, carryCharCap, carryCores, carryCoreCap))
                                continue;
                            var team = RegisterTeamInternal(rec.Slots, rec.DisplayArchetype, isManual: rec.IsManualTeam,
                                rec.Wins, rec.Losses, rec.Draws, rec.EloRating);
                            if (team != null)
                            {
                                seededCount++;
                                foreach (var id in team.Slots)
                                    carryChars[id] = carryChars.TryGetValue(id, out var c) ? c + 1 : 1;
                                if (!string.IsNullOrEmpty(team.ActiveCoreKey))
                                    carryCores[team.ActiveCoreKey] = carryCores.TryGetValue(team.ActiveCoreKey, out var cc) ? cc + 1 : 1;
                                if (!_opponentGauntlet.Contains(team)) _opponentGauntlet.Add(team);
                            }
                        }
                        if (seededCount > 0)
                            Debug.Log("[ML-Agents] Soft-reset seeded " + seededCount + " defending champion team(s) from " + prevBucketKey +
                                " (Elo retention=" + carryoverEloRetention.ToString("F2") + ", maxSeedMatches=" + carryoverMaxSeedMatches + ").");
                    }
                }
            }

            // 3. Attribute-, Passive-Restriction-, Trait-, CC-, and Rarity-Aware Smart Candidate Generation
            var targetPoolSize = Math.Max(4, maxCandidateTeams);
            if (_allTeams.Count < targetPoolSize)
            {
                var genCfg = TeamCandidateGenerationConfig.Default;
                genCfg.MaxTeams = targetPoolSize - _allTeams.Count;
                genCfg.PassiveMode = passiveMode;
                genCfg.MaxInitialVariantsPerActiveCore = Math.Max(1, maxActiveCoreVariantsInPool);
                genCfg.MaxPerCharacterPoolRatio = Math.Max(0.05, maxCharacterPoolShare);
                genCfg.EnforcePersonalityQuotas = true;
                var generated = TeamCandidateGenerator.GenerateCandidates(
                    eligible, _profile, new HashSet<string>(_teamsByKey.Keys, StringComparer.Ordinal), genCfg, _rng);

                foreach (var cand in generated)
                {
                    var team = RegisterTeamInternal(cand.Slots, cand.Archetype, isManual: false);
                    if (team != null && !_opponentGauntlet.Contains(team))
                        _opponentGauntlet.Add(team);
                }
            }

            // 4. Ensure every Manual Team's 3-active core also gets sibling 4th-slot playoff variants if space allows
            foreach (var manual in _allTeams.Where(t => t.IsManualActor).ToList())
            {
                if (_allTeams.Count >= targetPoolSize) break;
                var variants = TeamCandidateGenerator.GenerateFourthSlotPlayoffVariants(
                    manual.Slots, eligible, new HashSet<string>(_teamsByKey.Keys, StringComparer.Ordinal), maxVariants: 2, passiveMode: passiveMode);
                foreach (var v in variants)
                {
                    if (_allTeams.Count >= targetPoolSize) break;
                    var team = RegisterTeamInternal(v.Slots, v.Archetype, isManual: false);
                    if (team != null && !_opponentGauntlet.Contains(team))
                        _opponentGauntlet.Add(team);
                }
            }

            // 5. Finalize actor & gauntlet lists based on mode
            if (trainingMode == MlAgentsTrainingMode.ManualActorGauntlet && _actorTeams.Count > 0)
            {
                if (_opponentGauntlet.Count == 0) _opponentGauntlet.AddRange(_allTeams);
            }
            else
            {
                if (trainingMode == MlAgentsTrainingMode.ManualActorGauntlet && _actorTeams.Count == 0)
                    Debug.LogWarning("[ML-Agents] ManualActorGauntlet selected with no valid Manual Actor Teams; falling back to BalancedRosterPool.");
                _actorTeams = new List<TeamStats>(_allTeams);
                _opponentGauntlet = new List<TeamStats>(_allTeams);
            }
        }

        private TeamStats RegisterTeamInternal(
            string[] rawSlots,
            string customArchetype,
            bool isManual,
            int initWins = 0,
            int initLosses = 0,
            int initDraws = 0,
            int initElo = 1500,
            int initAvgHpBp = 0,
            int initAvgWinTurnsX10 = 0,
            int initCleanWins = 0)
        {
            if (!TeamMetaKeyRules.TryCanonicalizeTeam(rawSlots, out var key, out var norm)) return null;
            if (!TeamIdentityRules.HasUniqueCharacters(norm.Select(id => _byId.TryGetValue(id, out var fighter) ? fighter : null))) return null;
            TeamMetaKeyRules.TryBuildActiveCoreKey(norm, out var activeCoreKey);

            if (_teamsByKey.TryGetValue(key, out var existing))
            {
                if (isManual)
                {
                    existing.IsManualActor = true;
                    if (!string.IsNullOrWhiteSpace(customArchetype)) existing.Archetype = customArchetype.Trim();
                }
                else if (existing.TotalMatches == 0 && (initWins + initLosses + initDraws) > 0)
                {
                    // Existing entry came from manual registration (0 matches); hydrate saved stats from current valid epoch!
                    HydrateStats(existing, initWins, initLosses, initDraws, initElo, initAvgHpBp, initAvgWinTurnsX10, initCleanWins);
                }
                return existing;
            }

            var personality = TeamCandidateGenerator.ClassifyTeamPersonality(norm, _byId);
            var label = !string.IsNullOrWhiteSpace(customArchetype)
                ? customArchetype.Trim()
                : personality + " · " + ShortName(_byId[norm[0]].DisplayName) + " / " + ShortName(_byId[norm[1]].DisplayName);
            var created = new TeamStats
            {
                TeamKey = key,
                ActiveCoreKey = activeCoreKey,
                Slots = norm,
                Archetype = label,
                Personality = personality,
                IsManualActor = isManual
            };
            HydrateStats(created, initWins, initLosses, initDraws, initElo, initAvgHpBp, initAvgWinTurnsX10, initCleanWins);
            if (initWins + initLosses + initDraws > 0)
                _pairSynergy.RecordAggregateTeamStats(norm, initWins, initLosses, initDraws);
            _teamsByKey.Add(key, created);
            _allTeams.Add(created);
            return created;
        }

        private static void HydrateStats(
            TeamStats target,
            int wins,
            int losses,
            int draws,
            int elo,
            int avgHpBp,
            int avgWinTurnsX10,
            int cleanWins)
        {
            target.Wins = Math.Max(0, wins);
            target.Losses = Math.Max(0, losses);
            target.Draws = Math.Max(0, draws);
            target.Elo = elo > 0 ? elo : 1500.0;
            var total = target.TotalMatches;
            if (avgHpBp > 0 && total > 0)
            {
                target.TotalRemainingHpBp = (long)Math.Min(10000, avgHpBp) * total;
                target.HpSamples = total;
            }
            if (avgWinTurnsX10 > 0 && target.Wins > 0)
            {
                target.TotalWinTurnsX10 = (long)avgWinTurnsX10 * target.Wins;
                target.WinTurnSamples = target.Wins;
            }
            target.CleanWins = Math.Max(0, Math.Min(target.Wins, cleanWins));
        }

        private bool IsMatchingEvalEpoch(AiBucketEvaluationBatch batch)
        {
            if (batch == null) return false;
            var expectedEpoch = (evalEpoch ?? string.Empty).Trim();
            var batchEpoch = (batch.EvalEpoch ?? string.Empty).Trim();
            if (!string.Equals(expectedEpoch, batchEpoch, StringComparison.OrdinalIgnoreCase))
                return false;
            if (!string.IsNullOrWhiteSpace(modelVersion) &&
                !string.Equals(modelVersion.Trim(), (batch.ModelVersion ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase))
                return false;
            return true;
        }

        private string GetMetaTierlistsDirectory()
        {
            return !string.IsNullOrWhiteSpace(_metaOutputDirOverride)
                ? _metaOutputDirOverride
                : Path.Combine(Application.streamingAssetsPath, "MetaTierlists");
        }

        private void ApplyRuntimeOverrides()
        {
            var args = Environment.GetCommandLineArgs();
            string ReadOverride(string argName, string envName)
            {
                for (var i = 0; i < args.Length - 1; i++)
                {
                    if (string.Equals(args[i], argName, StringComparison.OrdinalIgnoreCase) &&
                        !string.IsNullOrWhiteSpace(args[i + 1]))
                        return args[i + 1].Trim();
                }
                var env = Environment.GetEnvironmentVariable(envName);
                return string.IsNullOrWhiteSpace(env) ? null : env.Trim();
            }

            var seriesArg = ReadOverride("-faSeries", "FA_MLAGENTS_SERIES");
            if (!string.IsNullOrEmpty(seriesArg))
            {
                if (Enum.TryParse<MlAgentsSeriesFilter>(seriesArg, true, out var parsedSeries))
                    seriesFilter = parsedSeries;
                else
                {
                    switch (seriesArg.ToLowerInvariant())
                    {
                        case "open-circuit":
                        case "opencircuit":
                        case "all":
                            seriesFilter = MlAgentsSeriesFilter.OpenCircuitAllSeries;
                            break;
                        case "kof":
                            seriesFilter = MlAgentsSeriesFilter.KOF;
                            break;
                        case "tekken":
                            seriesFilter = MlAgentsSeriesFilter.Tekken;
                            break;
                        case "soulcalibur":
                            seriesFilter = MlAgentsSeriesFilter.SoulCalibur;
                            break;
                        case "genshin":
                        case "genshin-impact":
                            seriesFilter = MlAgentsSeriesFilter.GenshinImpact;
                            break;
                    }
                }
            }

            var mainPhaseArg = ReadOverride("-faMainPhase", "FA_MLAGENTS_MAIN_PHASE");
            if (!string.IsNullOrEmpty(mainPhaseArg) && Enum.TryParse<CharacterMainPhase>(mainPhaseArg, true, out var parsedMain))
                mainPhase = parsedMain;

            var subPhaseArg = ReadOverride("-faSubPhase", "FA_MLAGENTS_SUB_PHASE");
            if (!string.IsNullOrEmpty(subPhaseArg) && Enum.TryParse<CharacterSubPhase>(subPhaseArg, true, out var parsedSub))
                subPhase = parsedSub;

            var modeArg = ReadOverride("-faMode", "FA_MLAGENTS_MODE");
            if (!string.IsNullOrEmpty(modeArg))
            {
                if (string.Equals(modeArg, "route", StringComparison.OrdinalIgnoreCase))
                    dungeonMode = DungeonMode.Route;
                else if (string.Equals(modeArg, "series-boss", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(modeArg, "boss", StringComparison.OrdinalIgnoreCase))
                    dungeonMode = DungeonMode.SeriesChallengeBoss;
                else if (Enum.TryParse<DungeonMode>(modeArg, true, out var parsedMode))
                    dungeonMode = parsedMode;
            }

            var levelArg = ReadOverride("-faLevel", "FA_MLAGENTS_LEVEL");
            if (int.TryParse(levelArg, out var parsedLevel) && parsedLevel > 0)
                benchmarkLevel = parsedLevel;

            var constArg = ReadOverride("-faConstellation", "FA_MLAGENTS_CONSTELLATION");
            if (int.TryParse(constArg, out var parsedConst))
                benchmarkConstellation = Mathf.Clamp(parsedConst, 0, 5);

            var passiveArg = ReadOverride("-faPassiveMode", "FA_MLAGENTS_PASSIVE_MODE");
            if (!string.IsNullOrEmpty(passiveArg) && Enum.TryParse<BattleModeMask>(passiveArg, true, out var parsedPassive))
                passiveMode = parsedPassive;

            var maxTeamsArg = ReadOverride("-faMaxTeams", "FA_MLAGENTS_MAX_TEAMS");
            if (int.TryParse(maxTeamsArg, out var parsedMaxTeams))
                maxCandidateTeams = Mathf.Clamp(parsedMaxTeams, 4, 150);

            var epochArg = ReadOverride("-faEvalEpoch", "FA_MLAGENTS_EVAL_EPOCH");
            if (!string.IsNullOrEmpty(epochArg))
                evalEpoch = epochArg;

            var modelVerArg = ReadOverride("-faModelVersion", "FA_MLAGENTS_MODEL_VERSION");
            if (!string.IsNullOrEmpty(modelVerArg))
                modelVersion = modelVerArg;

            var metaDirArg = ReadOverride("-faMetaDir", "FA_MLAGENTS_META_DIR");
            if (!string.IsNullOrWhiteSpace(metaDirArg))
                _metaOutputDirOverride = metaDirArg;
        }

        private AiBucketEvaluationBatch TryLoadAiEvalBatch(string bucketKey)
        {
            try
            {
                var safe = TeamMetaKeyRules.ToSafeFileName(bucketKey);
                var path = Path.Combine(GetMetaTierlistsDirectory(), safe + ".ai_eval.json");
                if (!File.Exists(path)) return null;
                var loaded = JsonConvert.DeserializeObject<AiBucketEvaluationBatch>(File.ReadAllText(path));
                return loaded != null && string.Equals(loaded.BucketKey, bucketKey, StringComparison.Ordinal) ? loaded : null;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ML-Agents] Could not load AI evaluation batch " + bucketKey + ": " + ex.Message);
                return null;
            }
        }

        private TeamMetaSnapshot TryLoadPreviousPhaseSnapshot()
        {
            if (!TeamMetaKeyRules.TryBuildPreviousBucketKey(_profile, contentVersion, out var prevKey))
                return null;
            try
            {
                var safe = TeamMetaKeyRules.ToSafeFileName(prevKey);
                var path = Path.Combine(GetMetaTierlistsDirectory(), safe + ".json");
                if (!File.Exists(path)) return null;
                var loaded = JsonConvert.DeserializeObject<TeamMetaSnapshot>(File.ReadAllText(path));
                return loaded != null && string.Equals(loaded.BucketKey, prevKey, StringComparison.Ordinal) ? loaded : null;
            }
            catch
            {
                return null;
            }
        }

        public static string ResolveSeriesId(MlAgentsSeriesFilter filter) => filter switch
        {
            MlAgentsSeriesFilter.KOF => "series.kof",
            MlAgentsSeriesFilter.Tekken => "series.tekken",
            MlAgentsSeriesFilter.SoulCalibur => "series.soulcalibur",
            MlAgentsSeriesFilter.GenshinImpact => "series.genshin-impact",
            _ => null
        };

        private static string ShortName(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName)) return "Fighter";
            var close = displayName.IndexOf(']');
            return close >= 0 && close + 1 < displayName.Length ? displayName.Substring(close + 1).Trim() : displayName.Trim();
        }
    }
}
