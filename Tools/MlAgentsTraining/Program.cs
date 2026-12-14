using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FightingAllstar.Contracts.Meta;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Combat.AI;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Meta;
using FightingAllstar.Core.Meta.Rl;
using FightingAllstar.Core.Run;
using FightingAllstar.Core.Studio;
using Newtonsoft.Json;

namespace MlAgentsTrainingRunner
{
    /// <summary>
    /// Multi-core headless Battle Lab AI tournament &amp; META Tierlist exporter.
    /// Runs mirrored paired-side matches (A vs B and B vs A on identical seeds) across all CPU cores
    /// using the real Battle System AI (EnemyAiPlanner), Swiss + 4th-slot playoff matchmaking,
    /// learned PairSynergyMatrix evolution under strict diversity caps, and phase carryover.
    /// </summary>
    internal static class Program
    {
        private sealed class TeamTracker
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

            public int TotalMatches => Wins + Losses + Draws;
        }

        private static string _logPath;
        private static readonly object _logLock = new object();

        private static int Main(string[] args)
        {
            var series = GetArg(args, "--series", "open-circuit");
            var phase = int.Parse(GetArg(args, "--phase", "1"));
            var subPhaseArg = GetArg(args, "--subphase", "all");
            var pairedBudgetArg = GetArg(args, "--paired-budget", "400,1000,2000,4000,8000");
            var pairsFallback = int.Parse(GetArg(args, "--pairs", "2"));
            var level = int.Parse(GetArg(args, "--level", "90"));
            var constellation = int.Parse(GetArg(args, "--constellation", "1"));
            var maxTeams = Math.Max(4, Math.Min(150, int.Parse(GetArg(args, "--teams", "150"))));
            var modeArg = GetArg(args, "--mode", "pvp");
            var policyName = GetArg(args, "--policy", "expert");
            var evalEpoch = GetArg(args, "--epoch", "battlelab-ai-v1");
            var modelVersion = GetArg(args, "--model-version", "battlelab-" + policyName.ToLowerInvariant() + "-v1");
            var outDir = GetArg(args, "--out", Path.Combine("Assets", "StreamingAssets", "MetaTierlists"));
            var catalogPath = GetArg(args, "--catalog", Path.Combine("Tools", "MlAgentsTraining", "content_catalog.json"));
            _logPath = GetArg(args, "--log", Path.Combine("Tools", "MlAgentsTraining", "results", "battlelab_wip_c1_pipeline.log"));

            if (!string.IsNullOrWhiteSpace(_logPath))
            {
                var logDir = Path.GetDirectoryName(_logPath);
                if (!string.IsNullOrEmpty(logDir)) Directory.CreateDirectory(logDir);
            }

            var loadedCatalog = LoadCatalog(catalogPath, out var catalogVersion);
            var version = GetArg(args, "--version", string.IsNullOrWhiteSpace(catalogVersion) ? "scriptable-object-cards-v1" : catalogVersion);

            var passiveMode = string.Equals(modeArg, "pvp", StringComparison.OrdinalIgnoreCase)
                ? BattleModeMask.PvP
                : string.Equals(modeArg, "all", StringComparison.OrdinalIgnoreCase)
                    ? BattleModeMask.All
                    : BattleModeMask.PvE;
            // BattleLabSimulation requires explicit PvE or PvP mode for combat rules
            var battleMode = passiveMode == BattleModeMask.PvE ? BattleModeMask.PvE : BattleModeMask.PvP;

            IBattlePolicy policy = string.Equals(policyName, "expert", StringComparison.OrdinalIgnoreCase)
                ? (IBattlePolicy)EnemyAiBattlePolicy.Instance
                : string.Equals(policyName, "dungeon", StringComparison.OrdinalIgnoreCase)
                    ? (IBattlePolicy)DungeonFastPlannerPolicy.Instance
                    : FastHeuristicBattlePolicy.Instance;

            int[] subPhases;
            int[] pairedBudgets;
            if (string.Equals(subPhaseArg, "all", StringComparison.OrdinalIgnoreCase))
            {
                subPhases = new[] { 0, 1, 2, 3, 4 };
                var parsedBudgets = pairedBudgetArg.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(s => int.Parse(s.Trim()))
                    .ToArray();
                pairedBudgets = new int[5];
                for (var i = 0; i < 5; i++)
                    pairedBudgets[i] = i < parsedBudgets.Length ? parsedBudgets[i] : parsedBudgets[parsedBudgets.Length - 1];
            }
            else
            {
                subPhases = new[] { int.Parse(subPhaseArg) };
                var singleBudget = pairedBudgetArg.Contains(",")
                    ? Math.Max(40, maxTeams * pairsFallback * 3)
                    : int.Parse(pairedBudgetArg);
                pairedBudgets = new[] { singleBudget };
            }

            Directory.CreateDirectory(outDir);
            Log($"=== Starting Headless Battle Lab AI META Tournament (Policy={policyName}, Threads={Environment.ProcessorCount}, Series={series}, Phase={phase}, Lv.{level} C{constellation}, Mode={battleMode}, MaxTeams={maxTeams}, CatalogUnits={loadedCatalog.Count}) ===");

            var pipelineWatch = Stopwatch.StartNew();
            AiBucketEvaluationBatch previousBatch = null;
            TeamMetaSnapshot previousSnapshot = null;

            for (var stageIdx = 0; stageIdx < subPhases.Length; stageIdx++)
            {
                var subPhase = subPhases[stageIdx];
                var pairedBudget = Math.Max(20, pairedBudgets[stageIdx]);
                var profile = DungeonProfile.Filtered(series == "open-circuit" ? null : series, phase, subPhase);
                var bucketKey = TeamMetaKeyRules.BuildBucketKey(profile, version);

                var eligible = loadedCatalog
                    .Where(c => c != null && c.RuntimeReady && c.BaseStats != null && profile.Accepts(c))
                    .ToList();
                var distinctFighters = eligible.Select(TeamIdentityRules.Identity).Distinct().Count();
                if (distinctFighters < 4)
                {
                    Log($"ERROR: Not enough distinct eligible character identities ({distinctFighters}) for {profile.DisplayName}.");
                    return 1;
                }

                // If running a single subPhase > 0, load previous sub-phase files from disk if present
                if (stageIdx == 0 && subPhase > 0 && TeamMetaKeyRules.TryBuildPreviousBucketKey(profile, version, out var prevKey))
                {
                    var prevSafe = TeamMetaKeyRules.ToSafeFileName(prevKey);
                    var prevEvalPath = Path.Combine(outDir, prevSafe + ".ai_eval.json");
                    var prevSnapPath = Path.Combine(outDir, prevSafe + ".json");
                    if (File.Exists(prevEvalPath))
                        previousBatch = JsonConvert.DeserializeObject<AiBucketEvaluationBatch>(File.ReadAllText(prevEvalPath));
                    if (File.Exists(prevSnapPath))
                        previousSnapshot = JsonConvert.DeserializeObject<TeamMetaSnapshot>(File.ReadAllText(prevSnapPath));
                }

                RunStageTournament(
                    stageIdx + 1,
                    subPhases.Length,
                    profile,
                    bucketKey,
                    version,
                    eligible,
                    policy,
                    level,
                    constellation,
                    battleMode,
                    maxTeams,
                    pairedBudget,
                    evalEpoch,
                    modelVersion,
                    outDir,
                    previousBatch,
                    previousSnapshot,
                    out var stageBatch,
                    out var stageSnapshot);

                previousBatch = stageBatch;
                previousSnapshot = stageSnapshot;
            }

            Log($"=== All {subPhases.Length} stage(s) completed cleanly in {pipelineWatch.Elapsed:hh\\:mm\\:ss}! ===");
            return 0;
        }

        private static void RunStageTournament(
            int stageNumber,
            int totalStages,
            DungeonProfile profile,
            string bucketKey,
            string contentVersion,
            List<CharacterDefinition> eligible,
            IBattlePolicy policy,
            int level,
            int constellation,
            BattleModeMask battleMode,
            int maxTeams,
            int totalPairedMatches,
            string evalEpoch,
            string modelVersion,
            string outDir,
            AiBucketEvaluationBatch previousBatch,
            TeamMetaSnapshot previousSnapshot,
            out AiBucketEvaluationBatch finalBatch,
            out TeamMetaSnapshot finalSnapshot)
        {
            var stageWatch = Stopwatch.StartNew();
            var rng = new Random(20261212 + profile.Phase * 100 + profile.SubPhase * 17);
            var byId = eligible.ToDictionary(c => c.Id, StringComparer.Ordinal);
            var distinctIds = Math.Max(4, eligible.Select(TeamIdentityRules.Identity).Distinct().Count());

            var effectiveCharCap = Math.Max(
                Math.Max(2, (int)Math.Ceiling(maxTeams * 0.12)),
                (int)Math.Ceiling((4.0 * maxTeams) / distinctIds) + 2);
            const int maxCoreVariants = 2;

            var teams = new List<TeamTracker>(maxTeams);
            var teamsByKey = new Dictionary<string, TeamTracker>(StringComparer.Ordinal);
            var pairSynergy = new PairSynergyMatrix();

            TeamTracker RegisterTeam(string[] rawSlots, string archetype, int initW = 0, int initL = 0, int initD = 0, int initElo = 1500)
            {
                if (!TeamMetaKeyRules.TryCanonicalizeTeam(rawSlots, out var key, out var norm)) return null;
                if (teamsByKey.ContainsKey(key)) return null;
                if (!TeamIdentityRules.HasUniqueCharacters(norm.Select(id => byId.TryGetValue(id, out var f) ? f : null))) return null;
                TeamMetaKeyRules.TryBuildActiveCoreKey(norm, out var coreKey);

                var personality = TeamCandidateGenerator.ClassifyTeamPersonality(norm, byId);
                var label = !string.IsNullOrWhiteSpace(archetype) ? archetype.Trim() : personality.ToString();
                var tracker = new TeamTracker
                {
                    TeamKey = key,
                    ActiveCoreKey = coreKey,
                    Slots = norm,
                    Archetype = label,
                    Personality = personality,
                    Wins = Math.Max(0, initW),
                    Losses = Math.Max(0, initL),
                    Draws = Math.Max(0, initD),
                    Elo = initElo > 0 ? initElo : 1500.0
                };
                if (tracker.TotalMatches > 0)
                    pairSynergy.RecordAggregateTeamStats(norm, tracker.Wins, tracker.Losses, tracker.Draws);
                teamsByKey.Add(key, tracker);
                teams.Add(tracker);
                return tracker;
            }

            // 1. Soft-reset carryover from previous sub-phase under strict diversity caps
            var carriedCount = 0;
            if (previousBatch?.Results != null && previousBatch.Results.Count > 0)
            {
                var softCarried = TeamMetaRankingEngine.CreateSoftResetCarryover(
                    previousBatch, bucketKey, topK: 24, eloRetention: 0.50, maxSeedMatches: 6);
                var carryCharCap = Math.Max(2, effectiveCharCap / 2);
                var carryChars = new Dictionary<string, int>(StringComparer.Ordinal);
                var carryCores = new Dictionary<string, int>(StringComparer.Ordinal);

                foreach (var rec in softCarried)
                {
                    if (!PassesCaps(rec.Slots, carryChars, carryCharCap, carryCores, maxCoreVariants)) continue;
                    var t = RegisterTeam(rec.Slots, rec.DisplayArchetype, rec.Wins, rec.Losses, rec.Draws, rec.EloRating);
                    if (t == null) continue;
                    carriedCount++;
                    foreach (var id in t.Slots) carryChars[id] = carryChars.TryGetValue(id, out var c) ? c + 1 : 1;
                    if (!string.IsNullOrEmpty(t.ActiveCoreKey))
                        carryCores[t.ActiveCoreKey] = carryCores.TryGetValue(t.ActiveCoreKey, out var cc) ? cc + 1 : 1;
                }
            }

            // 2. 3-Layer Orchestrator Initial Pool Seeding (Kit Synergy + Enemy AI Personality Quotas + Diversity Caps)
            if (teams.Count < maxTeams)
            {
                var genCfg = TeamCandidateGenerationConfig.Default;
                genCfg.MaxTeams = maxTeams - teams.Count;
                genCfg.PassiveMode = battleMode;
                genCfg.MaxInitialVariantsPerActiveCore = maxCoreVariants;
                genCfg.MaxPerCharacterPoolRatio = 0.12;
                genCfg.EnforcePersonalityQuotas = true;

                var generated = TeamCandidateGenerator.GenerateCandidates(
                    eligible, profile, new HashSet<string>(teamsByKey.Keys, StringComparer.Ordinal), genCfg, rng);
                foreach (var cand in generated)
                    RegisterTeam(cand.Slots, cand.Archetype);
            }

            Log($">>> Stage {stageNumber}/{totalStages}: {profile.DisplayName} ({bucketKey}) | EligibleFighters={eligible.Count} ({distinctIds} distinct) | Pool={teams.Count} ({carriedCount} carried) | PairedMatches={totalPairedMatches} ({totalPairedMatches * 2} mirrored games)");

            // 3. Wave-parallel mirrored Swiss + 4th-slot playoff tournament with periodic pair-synergy evolution
            const int wavePairs = 50; // 50 pairs = 100 mirrored games per parallel wave
            const int evolveEveryPairs = 100;
            var evolutionCutoff = (int)(totalPairedMatches * 0.80); // Freeze pool for final 20% so late additions converge
            var pairsDone = 0;
            var nextEvolutionAt = evolveEveryPairs;
            ulong seedCursor = 202612120000UL + (ulong)(profile.Phase * 1000000 + profile.SubPhase * 100000);

            finalBatch = null;
            finalSnapshot = null;

            while (pairsDone < totalPairedMatches && teams.Count >= 2)
            {
                var pairsThisWave = Math.Min(wavePairs, totalPairedMatches - pairsDone);
                var wavePairings = ScheduleSwissWave(teams, pairsThisWave, rng, ref seedCursor);

                // Each pairing runs BOTH (A vs B) and (B vs A) on the exact same seed across all CPU cores
                var gameTotal = wavePairings.Count * 2;
                var outcomes = new BattleEpisodeMetrics[gameTotal];

                Parallel.For(0, gameTotal, gameIdx =>
                {
                    var pairing = wavePairings[gameIdx / 2];
                    var swap = (gameIdx & 1) == 1;
                    var pSlots = swap ? pairing.B.Slots : pairing.A.Slots;
                    var oSlots = swap ? pairing.A.Slots : pairing.B.Slots;
                    outcomes[gameIdx] = SimulateBattleLabMatch(pSlots, oSlots, byId, policy, pairing.Seed, level, constellation, battleMode);
                });

                // Deterministically apply outcomes in scheduled order
                for (var pIdx = 0; pIdx < wavePairings.Count; pIdx++)
                {
                    var pairing = wavePairings[pIdx];
                    ApplyGameOutcome(pairing.A, pairing.B, outcomes[pIdx * 2], pairSynergy);
                    ApplyGameOutcome(pairing.B, pairing.A, outcomes[pIdx * 2 + 1], pairSynergy);
                }

                pairsDone += wavePairings.Count;

                // Periodic diversity-capped, same-personality pair-synergy evolution
                if (pairsDone >= nextEvolutionAt && pairsDone <= evolutionCutoff)
                {
                    nextEvolutionAt += evolveEveryPairs;
                    EvolvePool(teams, teamsByKey, eligible, byId, pairSynergy, effectiveCharCap, maxCoreVariants, maxTeams, battleMode, pairsDone, rng);
                }

                // Export live snapshot after every wave so live sneak-peeks are always up to date
                ExportBucketFiles(profile, bucketKey, contentVersion, evalEpoch, modelVersion, outDir, teams, previousSnapshot, out finalBatch, out finalSnapshot);

                if (pairsDone == totalPairedMatches || pairsDone % 100 == 0)
                {
                    var top = finalSnapshot?.Teams?.FirstOrDefault();
                    var topInfo = top != null
                        ? $"#1 {top.DisplayArchetype} (Elo {top.EloRating}, {top.AiWinRateBp / 100.0:F1}% win, {top.AvgWinTurnsX10 / 10.0:F1} turns)"
                        : "warming up";
                    Log($"  [{profile.DisplayName}] {pairsDone}/{totalPairedMatches} pairs ({pairsDone * 2}/{totalPairedMatches * 2} games) | Elapsed {stageWatch.Elapsed:mm\\:ss} | {topInfo}");
                }
            }

            if (finalBatch == null || finalSnapshot == null)
                ExportBucketFiles(profile, bucketKey, contentVersion, evalEpoch, modelVersion, outDir, teams, previousSnapshot, out finalBatch, out finalSnapshot);

            var totalW = finalBatch.Results.Sum(r => r.Wins);
            var totalL = finalBatch.Results.Sum(r => r.Losses);
            var totalD = finalBatch.Results.Sum(r => r.Draws);
            Log($"<<< Completed Stage {stageNumber}/{totalStages}: {profile.DisplayName} in {stageWatch.Elapsed:mm\\:ss} | RankedTeams={finalSnapshot.Teams.Count} | W={totalW} L={totalL} D={totalD}");
        }

        private static List<(TeamTracker A, TeamTracker B, ulong Seed)> ScheduleSwissWave(
            List<TeamTracker> teams,
            int pairCount,
            Random rng,
            ref ulong seedCursor)
        {
            var list = new List<(TeamTracker A, TeamTracker B, ulong Seed)>(pairCount);
            var wavePickedCounts = new Dictionary<string, int>(StringComparer.Ordinal);

            for (var i = 0; i < pairCount; i++)
            {
                // Pick under-sampled actor (accounting for matches already scheduled in this wave)
                var minTotal = teams.Min(t => t.TotalMatches + (wavePickedCounts.TryGetValue(t.TeamKey, out var w) ? w : 0));
                var actorPool = teams
                    .Where(t => t.TotalMatches + (wavePickedCounts.TryGetValue(t.TeamKey, out var w) ? w : 0) <= minTotal + 2)
                    .ToList();
                var actor = actorPool[rng.Next(actorPool.Count)];

                var others = teams.Where(t => !string.Equals(t.TeamKey, actor.TeamKey, StringComparison.Ordinal)).ToList();
                TeamTracker opp = null;
                var roll = rng.NextDouble();

                // 25% 4th-slot sibling playoff
                if (roll < 0.25 && !string.IsNullOrEmpty(actor.ActiveCoreKey))
                {
                    var siblings = others
                        .Where(t => string.Equals(t.ActiveCoreKey, actor.ActiveCoreKey, StringComparison.Ordinal))
                        .OrderBy(t => t.TotalMatches)
                        .ToList();
                    if (siblings.Count > 0)
                        opp = siblings[rng.Next(Math.Min(3, siblings.Count))];
                }

                // 55% Swiss Elo-neighbor matchmaking
                if (opp == null && roll < 0.80)
                {
                    var window = Math.Max(4, Math.Min(14, others.Count / 4 + 3));
                    var neighbors = others
                        .OrderBy(t => Math.Abs(t.Elo - actor.Elo))
                        .Take(window)
                        .OrderBy(t => t.TotalMatches + (wavePickedCounts.TryGetValue(t.TeamKey, out var w) ? w : 0))
                        .Take(Math.Max(2, window / 2))
                        .ToList();
                    if (neighbors.Count > 0)
                        opp = neighbors[rng.Next(neighbors.Count)];
                }

                // 20% broad under-sampled ladder coverage
                if (opp == null)
                {
                    var minOpp = others.Min(t => t.TotalMatches + (wavePickedCounts.TryGetValue(t.TeamKey, out var w) ? w : 0));
                    var under = others
                        .Where(t => t.TotalMatches + (wavePickedCounts.TryGetValue(t.TeamKey, out var w) ? w : 0) <= minOpp + 4)
                        .ToList();
                    var pool = under.Count > 0 ? under : others;
                    opp = pool[rng.Next(pool.Count)];
                }

                wavePickedCounts[actor.TeamKey] = (wavePickedCounts.TryGetValue(actor.TeamKey, out var ca) ? ca : 0) + 2;
                wavePickedCounts[opp.TeamKey] = (wavePickedCounts.TryGetValue(opp.TeamKey, out var cb) ? cb : 0) + 2;
                list.Add((actor, opp, seedCursor++));
            }

            return list;
        }

        private static BattleEpisodeMetrics SimulateBattleLabMatch(
            string[] playerSlots,
            string[] opponentSlots,
            Dictionary<string, CharacterDefinition> byId,
            IBattlePolicy policy,
            ulong seed,
            int level,
            int constellation,
            BattleModeMask battleMode)
        {
            var lab = new BattleLabConfiguration
            {
                Mode = BattleLabMode.RealBattle,
                PassiveMode = battleMode,
                FirstTurn = BattleLabFirstTurn.CombatClass,
                Seed = seed
            };

            for (var i = 0; i < 4; i++)
            {
                lab.Actors.Add(new BattleLabFighter
                {
                    Definition = byId[playerSlots[i]].Clone(),
                    Position = i,
                    Level = level,
                    Tier = constellation
                });
                lab.Targets.Add(new BattleLabFighter
                {
                    Definition = byId[opponentSlots[i]].Clone(),
                    Position = i,
                    Level = level,
                    Tier = constellation
                });
            }

            var battle = BattleLabSimulation.Create(lab, out _, seed, seed ^ 0x9E3779B97F4A7C15UL);
            var guard = 0;
            while (battle.Phase != BattlePhase.Complete && guard++ < BattleEngine.MaximumCompletedTurns + 4)
            {
                var obs = AiPlanningObservation.Create(battle);
                var reqId = "meta:" + seed + ":" + battle.Revision;
                var plan = policy.ChoosePlan(obs, battle.ActingSide, reqId) ?? new TurnPlan
                {
                    RequestId = reqId,
                    ExpectedRevision = battle.Revision
                };

                if (!BattleEngine.TryResolvePlan(battle, plan, out var next, out _))
                {
                    var fallback = EnemyAiPlanner.CreatePlan(battle) ?? new TurnPlan
                    {
                        RequestId = reqId + ":fb",
                        ExpectedRevision = battle.Revision
                    };
                    if (!BattleEngine.TryResolvePlan(battle, fallback, out next, out _))
                    {
                        BattleEngine.ResolveTurnLimitOutcome(battle);
                        break;
                    }
                }
                battle = next;
            }

            if (battle.Phase != BattlePhase.Complete)
                BattleEngine.ResolveTurnLimitOutcome(battle);

            return BattleRlEnvironment.ComputeMetrics(battle);
        }

        private static void ApplyGameOutcome(
            TeamTracker player,
            TeamTracker opponent,
            BattleEpisodeMetrics metrics,
            PairSynergyMatrix pairSynergy)
        {
            double scorePlayer;
            if (metrics.IsDraw || !metrics.Winner.HasValue)
            {
                player.Draws++;
                opponent.Draws++;
                scorePlayer = 0.5;
            }
            else if (metrics.Winner.Value == TeamSide.Player)
            {
                player.Wins++;
                opponent.Losses++;
                if (metrics.TurnCount > 0)
                {
                    player.TotalWinTurnsX10 += metrics.TurnCount * 10L;
                    player.WinTurnSamples++;
                }
                if (metrics.PlayerCleanWin) player.CleanWins++;
                scorePlayer = 1.0;
            }
            else
            {
                player.Losses++;
                opponent.Wins++;
                if (metrics.TurnCount > 0)
                {
                    opponent.TotalWinTurnsX10 += metrics.TurnCount * 10L;
                    opponent.WinTurnSamples++;
                }
                if (metrics.OpponentCleanWin) opponent.CleanWins++;
                scorePlayer = 0.0;
            }

            if (metrics.TurnCount > 0)
            {
                player.TotalRemainingHpBp += Math.Max(0, Math.Min(10000, metrics.PlayerRemainingHpBp));
                player.HpSamples++;
                opponent.TotalRemainingHpBp += Math.Max(0, Math.Min(10000, metrics.OpponentRemainingHpBp));
                opponent.HpSamples++;
            }

            var expectedPlayer = 1.0 / (1.0 + Math.Pow(10.0, (opponent.Elo - player.Elo) / 400.0));
            player.Elo += 24.0 * (scorePlayer - expectedPlayer);
            opponent.Elo += 24.0 * ((1.0 - scorePlayer) - (1.0 - expectedPlayer));

            pairSynergy.RecordTeamMatch(player.Slots, scorePlayer);
            pairSynergy.RecordTeamMatch(opponent.Slots, 1.0 - scorePlayer);
        }

        private static void EvolvePool(
            List<TeamTracker> teams,
            Dictionary<string, TeamTracker> teamsByKey,
            List<CharacterDefinition> eligible,
            Dictionary<string, CharacterDefinition> byId,
            PairSynergyMatrix pairSynergy,
            int effectiveCharCap,
            int coreCap,
            int poolCap,
            BattleModeMask battleMode,
            int pairsDone,
            Random rng)
        {
            var charCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            var coreCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var t in teams)
            {
                foreach (var id in t.Slots) charCounts[id] = charCounts.TryGetValue(id, out var c) ? c + 1 : 1;
                if (!string.IsNullOrEmpty(t.ActiveCoreKey))
                    coreCounts[t.ActiveCoreKey] = coreCounts.TryGetValue(t.ActiveCoreKey, out var cc) ? cc + 1 : 1;
            }

            var existingKeys = new HashSet<string>(teamsByKey.Keys, StringComparer.Ordinal);
            var personalities = new[] { AiPersonality.Reckless, AiPersonality.Defensive, AiPersonality.Tactical, AiPersonality.Genius };
            var startOffset = (pairsDone / 100) % personalities.Length;
            var added = 0;

            for (var pIdx = 0; pIdx < personalities.Length && added < 2; pIdx++)
            {
                var targetP = personalities[(startOffset + pIdx) % personalities.Length];
                var samePool = teams.Where(t => t.Personality == targetP).ToList();
                if (samePool.Count < 2) continue;

                TeamTracker weakest = null;
                if (teams.Count >= poolCap)
                {
                    weakest = samePool
                        .Where(t => t.TotalMatches >= 8)
                        .OrderBy(t => t.Elo)
                        .ThenBy(t => (double)t.Wins / Math.Max(1, t.TotalMatches))
                        .FirstOrDefault();
                    if (weakest == null) continue;

                    foreach (var id in weakest.Slots) charCounts[id]--;
                    if (!string.IsNullOrEmpty(weakest.ActiveCoreKey)) coreCounts[weakest.ActiveCoreKey]--;
                }

                var chosen = TeamCandidateGenerator.BuildPairSynergyChallenger(
                    eligible, pairSynergy, targetP, existingKeys,
                    charCounts, effectiveCharCap, coreCounts, coreCap, battleMode, rng);

                if (chosen == null)
                {
                    var seenCores = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var top in samePool.Where(t => t.TotalMatches >= 6).OrderByDescending(t => t.Elo))
                    {
                        if (seenCores.Count >= 3 || chosen != null) break;
                        if (string.IsNullOrEmpty(top.ActiveCoreKey) || !seenCores.Add(top.ActiveCoreKey)) continue;
                        if (coreCounts.TryGetValue(top.ActiveCoreKey, out var cc) && cc >= coreCap) continue;

                        var variants = TeamCandidateGenerator.GenerateFourthSlotPlayoffVariants(
                            top.Slots, eligible, existingKeys, maxVariants: 2, passiveMode: battleMode);
                        foreach (var v in variants)
                        {
                            if (v.Personality != targetP) continue;
                            if (!PassesCaps(v.Slots, charCounts, effectiveCharCap, coreCounts, coreCap)) continue;
                            chosen = v;
                            break;
                        }
                    }
                }

                if (chosen == null || !TeamMetaKeyRules.TryCanonicalizeTeam(chosen.Slots, out var newKey, out var norm))
                {
                    if (weakest != null)
                    {
                        foreach (var id in weakest.Slots) charCounts[id] = charCounts.TryGetValue(id, out var c) ? c + 1 : 1;
                        if (!string.IsNullOrEmpty(weakest.ActiveCoreKey))
                            coreCounts[weakest.ActiveCoreKey] = coreCounts.TryGetValue(weakest.ActiveCoreKey, out var cc) ? cc + 1 : 1;
                    }
                    continue;
                }

                if (weakest != null)
                {
                    teams.Remove(weakest);
                    teamsByKey.Remove(weakest.TeamKey);
                }

                TeamMetaKeyRules.TryBuildActiveCoreKey(norm, out var newCore);
                var created = new TeamTracker
                {
                    TeamKey = newKey,
                    ActiveCoreKey = newCore,
                    Slots = norm,
                    Archetype = chosen.Archetype,
                    Personality = chosen.Personality
                };
                existingKeys.Add(newKey);
                teamsByKey.Add(newKey, created);
                teams.Add(created);
                foreach (var id in norm) charCounts[id] = charCounts.TryGetValue(id, out var c) ? c + 1 : 1;
                if (!string.IsNullOrEmpty(newCore))
                    coreCounts[newCore] = coreCounts.TryGetValue(newCore, out var cc) ? cc + 1 : 1;
                added++;
            }
        }

        private static void ExportBucketFiles(
            DungeonProfile profile,
            string bucketKey,
            string contentVersion,
            string evalEpoch,
            string modelVersion,
            string outDir,
            List<TeamTracker> teams,
            TeamMetaSnapshot previousSnapshot,
            out AiBucketEvaluationBatch batch,
            out TeamMetaSnapshot snapshot)
        {
            var evals = teams
                .Where(t => t.TotalMatches > 0)
                .Select(t => new AiTeamEvaluationRecord
                {
                    BucketKey = bucketKey,
                    Slots = (string[])t.Slots.Clone(),
                    DisplayArchetype = t.Archetype,
                    Wins = t.Wins,
                    Losses = t.Losses,
                    Draws = t.Draws,
                    EloRating = (int)Math.Round(t.Elo),
                    AvgRemainingHpBp = t.HpSamples > 0 ? (int)Math.Round((double)t.TotalRemainingHpBp / t.HpSamples) : 0,
                    AvgWinTurnsX10 = t.WinTurnSamples > 0 ? (int)Math.Round((double)t.TotalWinTurnsX10 / t.WinTurnSamples) : 0,
                    CleanWinCount = t.CleanWins,
                    ModelVersion = modelVersion
                })
                .ToList();

            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var rankCfg = TeamMetaRankingConfig.Default;
            rankCfg.MinBucketAiMatches = Math.Min(rankCfg.MinBucketAiMatches, Math.Max(4, evals.Sum(e => e.TotalMatches)));
            rankCfg.MinTeamAiMatches = 2;
            rankCfg.AllowAiSeededColdStart = true;

            snapshot = TeamMetaRankingEngine.BuildSnapshot(profile, contentVersion, null, evals, now, rankCfg, previousSnapshot);
            batch = new AiBucketEvaluationBatch
            {
                BucketKey = bucketKey,
                ContentVersion = TeamMetaKeyRules.NormalizeContentVersion(contentVersion),
                ModelVersion = modelVersion,
                EvalEpoch = evalEpoch,
                EvaluatedAtUnixSeconds = now,
                Results = evals
            };

            var safe = TeamMetaKeyRules.ToSafeFileName(bucketKey);
            File.WriteAllText(Path.Combine(outDir, safe + ".json"), JsonConvert.SerializeObject(snapshot, Formatting.Indented));
            File.WriteAllText(Path.Combine(outDir, safe + ".ai_eval.json"), JsonConvert.SerializeObject(batch, Formatting.Indented));
        }

        private static bool PassesCaps(
            string[] slots,
            Dictionary<string, int> charCounts,
            int maxPerChar,
            Dictionary<string, int> coreCounts,
            int maxPerCore)
        {
            if (slots == null || slots.Length != 4) return false;
            for (var i = 0; i < 4; i++)
                if (charCounts.TryGetValue(slots[i], out var c) && c >= maxPerChar) return false;
            if (TeamMetaKeyRules.TryBuildActiveCoreKey(slots, out var ck) &&
                coreCounts.TryGetValue(ck, out var cc) && cc >= maxPerCore)
                return false;
            return true;
        }

        private static List<CharacterDefinition> LoadCatalog(string catalogPath, out string contentVersion)
        {
            contentVersion = null;
            if (!string.IsNullOrWhiteSpace(catalogPath) && File.Exists(catalogPath))
            {
                var loaded = SnapshotJson.Deserialize<ContentCatalog>(File.ReadAllText(catalogPath));
                if (loaded?.Characters != null && loaded.Characters.Count > 0)
                {
                    contentVersion = loaded.ContentVersion;
                    return loaded.Characters;
                }
            }
            var defaults = GenshinStarterRoster.Create();
            foreach (var c in defaults)
            {
                if (c.MainPhase == CharacterMainPhase.Unassigned) c.MainPhase = CharacterMainPhase.PreRelease;
                if (c.SubPhase == CharacterSubPhase.Unassigned) c.SubPhase = CharacterSubPhase.Launch;
            }
            return defaults;
        }

        private static void Log(string message)
        {
            var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}";
            Console.WriteLine(line);
            if (!string.IsNullOrWhiteSpace(_logPath))
            {
                lock (_logLock)
                {
                    File.AppendAllText(_logPath, line + Environment.NewLine);
                }
            }
        }

        private static string GetArg(string[] args, string flag, string fallback)
        {
            for (var i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            return fallback;
        }
    }
}
