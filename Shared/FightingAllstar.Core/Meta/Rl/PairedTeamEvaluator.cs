using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Contracts.Meta;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Combat.AI;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;
using FightingAllstar.Core.Studio;

namespace FightingAllstar.Core.Meta.Rl
{
    public interface IBattlePolicy
    {
        TurnPlan ChoosePlan(BattleState observation, TeamSide side, string requestId);
    }

    public sealed class EnemyAiBattlePolicy : IBattlePolicy
    {
        public static readonly EnemyAiBattlePolicy Instance = new EnemyAiBattlePolicy();

        public TurnPlan ChoosePlan(BattleState observation, TeamSide side, string requestId)
        {
            var plan = EnemyAiPlanner.CreatePlan(observation);
            if (plan != null) plan.RequestId = requestId;
            return plan;
        }
    }

    /// <summary>
    /// High-speed (&lt; 1 ms/turn) tactical policy using the real BoardAnalyzer (stance cancels,
    /// cleanse-before-heal, 5-PG ultimate denial, elemental contacts, ready ultimates, threat priority,
    /// and rank-up play ordering) without heavy multi-branch battle-state cloning.
    /// Designed for Unity ML-Agents main-thread sparring so 16+ parallel arenas never stall or time out.
    /// </summary>
    public sealed class FastHeuristicBattlePolicy : IBattlePolicy
    {
        public static readonly FastHeuristicBattlePolicy Instance = new FastHeuristicBattlePolicy();

        public TurnPlan ChoosePlan(BattleState observation, TeamSide side, string requestId)
        {
            if (observation == null) return null;
            var draft = new PlanDraft(observation);
            var situation = BoardAnalyzer.Analyze(observation);
            var enemyTeam = observation.OtherTeam(side);
            var friendlyTeam = observation.Team(side);

            var threatById = new Dictionary<string, ThreatProfile>(StringComparer.Ordinal);
            if (situation?.PlayerFighters != null)
            {
                foreach (var t in situation.PlayerFighters)
                    if (t != null && !string.IsNullOrEmpty(t.FighterId) && !threatById.ContainsKey(t.FighterId))
                        threatById.Add(t.FighterId, t);
            }

            var activeStanceEnemy = situation?.PlayerFighters?.FirstOrDefault(p => p.HasStance);
            var ultReadyEnemy = situation?.PlayerFighters?.Where(p => p.UltimateReady).OrderByDescending(p => p.EstimatedDps).FirstOrDefault();

            for (var slot = 0; slot < 3 && draft.RemainingActions > 0; slot++)
            {
                var hand = draft.Preview.Hand;
                if (hand == null || hand.Count == 0) break;

                var enemies = enemyTeam.LivingActive();
                var allies = friendlyTeam.LivingActive();
                if (enemies.Count == 0 || allies.Count == 0) break;

                var lowestAlly = allies.OrderBy(f => (float)f.Health / Math.Max(1, f.Definition?.BaseStats?.MaxHealth ?? 1)).First();
                var allyLowHp = (float)lowestAlly.Health / Math.Max(1, lowestAlly.Definition?.BaseStats?.MaxHealth ?? 1) < 0.55f;
                var topThreat = enemies.OrderByDescending(e =>
                {
                    var sc = threatById.TryGetValue(e.Id, out var tp) ? tp.EstimatedDps : (e.Definition?.BaseStats?.Attack ?? 100);
                    if (e.PowerGauge >= CardRules.UltimateGaugeCost) sc *= 1.4f;
                    var maxHp = Math.Max(1, e.Definition?.BaseStats?.MaxHealth ?? 1);
                    if ((float)e.Health / maxHp < 0.35f) sc *= 1.35f;
                    return sc;
                }).First();

                CardState bestCard = null;
                string bestTarget = null;
                var bestScore = int.MinValue;

                for (var h = 0; h < hand.Count; h++)
                {
                    var card = hand[h];
                    if (card == null) continue;
                    var owner = draft.Preview.FindFighter(card.OwnerFighterId);
                    if (owner == null || !owner.IsAlive || owner.IsReserve) continue;
                    if (card.Kind == CardKind.Ultimate && owner.PowerGauge < CardRules.UltimateGaugeCost && !draft.Preview.TrainingDeck)
                        continue;

                    EffectDefinition effect;
                    var hasEffect = card.Kind == CardKind.Skill
                        ? CardRules.TryGetSkill(owner.Definition, card.SkillId, card.Rank, out effect)
                        : CardRules.TryGetUltimate(owner.Definition, card.UltimateTier, out effect);
                    var blocked = hasEffect && StatusSystem.IsCardUseBlocked(owner, CardRules.GetEffectCategory(card), card.Rank,
                        card.Kind == CardKind.Ultimate, effect?.Sequence != null && effect.Sequence.Count > 0);
                    if (blocked) continue;

                    var score = card.Kind == CardKind.Ultimate ? 900 : card.Rank * 140;
                    var category = CardRules.GetEffectCategory(card);

                    // Bonus for freeing an automatic adjacency merge when playing this separator card
                    if (h > 0 && h + 1 < hand.Count && CanMergeSimple(hand[h - 1], hand[h + 1]))
                        score += 180;

                    var isStanceCancel = hasEffect && HasKind(effect, EffectKind.RemoveStance);
                    var isCleanse = hasEffect && HasKind(effect, EffectKind.RemoveDebuffs);
                    var isDrain = hasEffect && effect != null && effect.PowerGaugeAmount < 0;
                    var hasElement = hasEffect && HasElementalContact(effect);

                    if (isStanceCancel && activeStanceEnemy != null) score += 260;
                    if (isCleanse && allies.Any(a => a.Statuses.Instances.Any(s => s?.Recipe?.Polarity == StatusPolarity.Debuff))) score += 220;
                    if (isDrain && ultReadyEnemy != null) score += 240;
                    if (hasElement && observation.Team(side).ElementalReactionsEnabled)
                    {
                        var anyEnemyAura = enemies.Any(e => e.ElementStatuses?.Instances?.Count > 0);
                        score += anyEnemyAura ? 160 : 85;
                    }

                    if (category == CardCategory.Attack || category == CardCategory.AttackDebuff) score += 70;
                    else if (category == CardCategory.Recovery) score += allyLowHp ? 250 : -120;
                    else if (category == CardCategory.Buff || category == CardCategory.Stance) score += slot == 0 ? 110 : 30;
                    else if (category == CardCategory.Debuff) score += 95;

                    string targetId;
                    switch (card.TargetScope)
                    {
                        case EffectTargetScope.Self:
                            targetId = owner.Id;
                            break;
                        case EffectTargetScope.AllAllies:
                            targetId = allies[0].Id;
                            break;
                        case EffectTargetScope.AllEnemies:
                            targetId = enemies[0].Id;
                            score += enemies.Count * 35;
                            break;
                        case EffectTargetScope.SelectedAlly:
                            targetId = lowestAlly.Id;
                            break;
                        default:
                            if (isStanceCancel && activeStanceEnemy != null && enemies.Any(e => e.Id == activeStanceEnemy.FighterId))
                                targetId = activeStanceEnemy.FighterId;
                            else if (isDrain && ultReadyEnemy != null && enemies.Any(e => e.Id == ultReadyEnemy.FighterId))
                                targetId = ultReadyEnemy.FighterId;
                            else if (hasElement && observation.Team(side).ElementalReactionsEnabled)
                                targetId = enemies.FirstOrDefault(e => e.ElementStatuses?.Instances?.Count > 0)?.Id ?? topThreat.Id;
                            else
                                targetId = topThreat.Id;
                            break;
                    }

                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestCard = card;
                        bestTarget = targetId;
                    }
                }

                if (bestCard == null || !draft.QueuePlay(bestCard.Id, bestTarget, out _))
                    break;
            }

            return draft.BuildPlan(requestId);
        }

        private static bool CanMergeSimple(CardState left, CardState right) =>
            left != null && right != null &&
            left.Kind == CardKind.Skill && right.Kind == CardKind.Skill &&
            left.Rank < 3 && left.Rank == right.Rank &&
            string.Equals(left.OwnerFighterId, right.OwnerFighterId, StringComparison.Ordinal) &&
            string.Equals(left.SkillId, right.SkillId, StringComparison.Ordinal);

        private static bool HasKind(EffectDefinition effect, EffectKind kind)
        {
            if (effect == null) return false;
            if (effect.Kind == kind) return true;
            return effect.Sequence != null && effect.Sequence.Any(s => s?.Effect != null && s.Effect.Kind == kind);
        }

        private static bool HasElementalContact(EffectDefinition effect)
        {
            if (effect == null) return false;
            if (effect.DamageElement != ElementId.None) return true;
            return effect.Sequence != null && effect.Sequence.Any(s => s?.Effect != null && s.Effect.DamageElement != ElementId.None);
        }
    }

    /// <summary>Full Dungeon EnemyAiPlanner with tight ForFastTraining budget (use in multi-core CLI / offline evaluation).</summary>
    public sealed class DungeonFastPlannerPolicy : IBattlePolicy
    {
        public static readonly DungeonFastPlannerPolicy Instance = new DungeonFastPlannerPolicy();

        public TurnPlan ChoosePlan(BattleState observation, TeamSide side, string requestId)
        {
            if (observation == null) return null;
            var profile = AiPersonalityProfile.ForFastTraining(observation.Team(side));
            var plan = EnemyAiPlanner.CreatePlan(observation, profile);
            if (plan != null)
            {
                plan.RequestId = requestId;
                return plan;
            }
            return new TurnPlan { RequestId = requestId, ExpectedRevision = observation.Revision };
        }
    }

    /// <summary>Adapts any discrete RL/ONNX policy (observation + legal mask -> flat action 0..91) into IBattlePolicy.</summary>
    public sealed class RlActionBattlePolicy : IBattlePolicy
    {
        private readonly Func<float[], bool[], int> _selectAction;

        public RlActionBattlePolicy(Func<float[], bool[], int> selectAction)
        {
            _selectAction = selectAction ?? throw new ArgumentNullException(nameof(selectAction));
        }

        public TurnPlan ChoosePlan(BattleState observation, TeamSide side, string requestId)
        {
            var env = new BattleRlEnvironment();
            env.Reset(observation.Clone(), controlledSide: side, selfPlayMode: true);
            var draft = new PlanDraft(observation);

            for (var step = 0; step < 3 && draft.RemainingActions > 0; step++)
            {
                var obsVec = env.EncodeObservation();
                var mask = env.GetActionMask();
                var action = _selectAction(obsVec, mask);
                if (action < 0 || action >= BattleRlEnvironment.FlatActionCount || !mask[action])
                    action = Array.IndexOf(mask, true);
                if (action < 0 || action == BattleRlEnvironment.PassActionIndex)
                    break;

                if (action < BattleRlEnvironment.MoveActionOffset)
                {
                    var h = action / BattleRlEnvironment.TargetBucketCount;
                    var t = action % BattleRlEnvironment.TargetBucketCount;
                    if (h >= draft.Preview.Hand.Count) break;
                    var card = draft.Preview.Hand[h];
                    var targetId = ResolveTarget(observation, side, card, t);
                    if (targetId == null || !draft.QueuePlay(card.Id, targetId, out _)) break;
                }
                else
                {
                    BattleRlEnvironment.DecodeMoveAction(action, out var from, out var to);
                    if (from >= draft.Preview.Hand.Count || to >= draft.Preview.Hand.Count) break;
                    if (!draft.QueueMove(draft.Preview.Hand[from].Id, to, out _)) break;
                }
            }

            return draft.BuildPlan(requestId);
        }

        private static string ResolveTarget(BattleState state, TeamSide side, CardState card, int targetBucket)
        {
            var friendly = state.Team(side);
            var enemy = state.OtherTeam(side);
            var owner = friendly.FindFighter(card.OwnerFighterId);
            switch (card.TargetScope)
            {
                case EffectTargetScope.Self: return owner?.Id;
                case EffectTargetScope.AllAllies: return friendly.LivingActive().FirstOrDefault()?.Id;
                case EffectTargetScope.AllEnemies: return enemy.LivingActive().FirstOrDefault()?.Id;
                case EffectTargetScope.SelectedAlly:
                    return friendly.Fighters.Find(f => f.IsAlive && !f.IsReserve && f.FormationSlot == targetBucket - 3)?.Id;
                default:
                    return enemy.Fighters.Find(f => f.IsAlive && !f.IsReserve && f.FormationSlot == targetBucket)?.Id;
            }
        }
    }

    public sealed class PairedEvaluationConfig
    {
        public int PairedSeedsPerMatchup = 2;
        public int MaxOpponentsPerTeam = 6;
        public int MaxTurnsPerBattle = 40;
        public int BenchmarkLevel = 90;
        public int BenchmarkConstellation = 0;
        public BattleModeMask PassiveMode = BattleModeMask.PvE;
        public double EloKFactor = 24.0;

        public static PairedEvaluationConfig Default => new PairedEvaluationConfig();
    }

    /// <summary>
    /// Runs mirrored paired-side headless matches over FightingAllstar.Core to compute
    /// unbiased Win Rates and Elo ratings for a Phase/Sub-Phase candidate team pool.
    /// </summary>
    public static class PairedTeamEvaluator
    {
        private sealed class CandidateTracker
        {
            public string TeamKey;
            public string[] Slots;
            public string Archetype;
            public int Wins;
            public int Losses;
            public int Draws;
            public double Elo = 1500.0;
            public long TotalRemainingHpBp;
            public long TotalWinTurns;
            public int CleanWins;
        }

        public static AiBucketEvaluationBatch EvaluateBucket(
            DungeonProfile profile,
            string contentVersion,
            IReadOnlyList<CharacterDefinition> catalog,
            IReadOnlyList<string[]> candidateTeams,
            IBattlePolicy policy = null,
            ulong baseSeed = 10001UL,
            PairedEvaluationConfig config = null,
            string modelVersion = "ml-baseline-v1",
            long evaluatedAtUnixSeconds = 0,
            Action<int, int> onMatchCompleted = null)
        {
            var cfg = config ?? PairedEvaluationConfig.Default;
            var activePolicy = policy ?? FastHeuristicBattlePolicy.Instance;
            var bucketKey = TeamMetaKeyRules.BuildBucketKey(profile, contentVersion);

            var byId = new Dictionary<string, CharacterDefinition>(StringComparer.Ordinal);
            if (catalog != null)
            {
                foreach (var def in catalog)
                    if (def != null && def.RuntimeReady && def.BaseStats != null && (profile == null || profile.Accepts(def)) && !byId.ContainsKey(def.Id))
                        byId.Add(def.Id, def);
            }

            var trackers = new List<CandidateTracker>();
            var seenKeys = new HashSet<string>(StringComparer.Ordinal);
            if (candidateTeams != null)
            {
                foreach (var team in candidateTeams)
                {
                    if (!TeamMetaKeyRules.TryCanonicalizeTeam(team, out var key, out var norm)) continue;
                    if (!seenKeys.Add(key)) continue;
                    if (!TeamIdentityRules.HasUniqueCharacters(norm.Select(id => byId.TryGetValue(id, out var fighter) ? fighter : null))) continue;
                    trackers.Add(new CandidateTracker
                    {
                        TeamKey = key,
                        Slots = norm,
                        Archetype = InferArchetypeLabel(norm, byId)
                    });
                }
            }

            var seedCounter = baseSeed;
            var total = trackers.Count;
            if (total >= 2)
            {
                var maxOpponents = Math.Min(total - 1, Math.Max(1, cfg.MaxOpponentsPerTeam));
                var pairsDone = new HashSet<string>(StringComparer.Ordinal);

                var pairsList = new List<(int A, int B)>();
                for (var i = 0; i < total; i++)
                {
                    for (var step = 1; step <= maxOpponents; step++)
                    {
                        var j = (i + step) % total;
                        if (i == j) continue;
                        var a = Math.Min(i, j);
                        var b = Math.Max(i, j);
                        if (pairsDone.Add(a + ":" + b))
                            pairsList.Add((a, b));
                    }
                }

                var seedsPerPair = Math.Max(1, cfg.PairedSeedsPerMatchup);
                var scheduled = new List<(int A, int B, ulong Seed)>(pairsList.Count * seedsPerPair * 2);
                foreach (var pair in pairsList)
                {
                    for (var s = 0; s < seedsPerPair; s++)
                    {
                        var matchSeed = seedCounter++;
                        scheduled.Add((pair.A, pair.B, matchSeed));
                        scheduled.Add((pair.B, pair.A, matchSeed));
                    }
                }

                var totalMatches = scheduled.Count;
                var outcomes = new BattleEpisodeMetrics[totalMatches];
                var completed = 0;

                System.Threading.Tasks.Parallel.For(0, totalMatches, idx =>
                {
                    var item = scheduled[idx];
                    outcomes[idx] = SimulateMatchMetrics(trackers[item.A].Slots, trackers[item.B].Slots, byId, activePolicy, item.Seed, cfg);
                    var done = System.Threading.Interlocked.Increment(ref completed);
                    onMatchCompleted?.Invoke(done, totalMatches);
                });

                // Apply Elo, W/L/D & dominance metrics deterministically in scheduled order so parallel runs remain 100% reproducible.
                for (var idx = 0; idx < totalMatches; idx++)
                {
                    var item = scheduled[idx];
                    var p = trackers[item.A];
                    var o = trackers[item.B];
                    var m = outcomes[idx];
                    double scorePlayer;
                    if (!m.IsDraw && m.Winner == TeamSide.Player)
                    {
                        p.Wins++;
                        o.Losses++;
                        p.TotalWinTurns += Math.Max(1, m.TurnCount);
                        if (m.PlayerCleanWin) p.CleanWins++;
                        scorePlayer = 1.0;
                    }
                    else if (!m.IsDraw && m.Winner == TeamSide.Opponent)
                    {
                        p.Losses++;
                        o.Wins++;
                        o.TotalWinTurns += Math.Max(1, m.TurnCount);
                        if (m.OpponentCleanWin) o.CleanWins++;
                        scorePlayer = 0.0;
                    }
                    else
                    {
                        p.Draws++;
                        o.Draws++;
                        scorePlayer = 0.5;
                    }

                    p.TotalRemainingHpBp += m.PlayerRemainingHpBp;
                    o.TotalRemainingHpBp += m.OpponentRemainingHpBp;

                    var expectedPlayer = 1.0 / (1.0 + Math.Pow(10.0, (o.Elo - p.Elo) / 400.0));
                    p.Elo += cfg.EloKFactor * (scorePlayer - expectedPlayer);
                    o.Elo += cfg.EloKFactor * ((1.0 - scorePlayer) - (1.0 - expectedPlayer));
                }
            }

            var batch = new AiBucketEvaluationBatch
            {
                BucketKey = bucketKey,
                ContentVersion = TeamMetaKeyRules.NormalizeContentVersion(contentVersion),
                ModelVersion = modelVersion,
                EvalEpoch = "paired-v2",
                EvaluatedAtUnixSeconds = evaluatedAtUnixSeconds > 0 ? evaluatedAtUnixSeconds : DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            };

            foreach (var t in trackers)
            {
                var matches = t.Wins + t.Losses + t.Draws;
                batch.Results.Add(new AiTeamEvaluationRecord
                {
                    BucketKey = bucketKey,
                    Slots = (string[])t.Slots.Clone(),
                    DisplayArchetype = t.Archetype,
                    Wins = t.Wins,
                    Losses = t.Losses,
                    Draws = t.Draws,
                    EloRating = (int)Math.Round(t.Elo),
                    AvgRemainingHpBp = matches > 0 ? (int)Math.Round((double)t.TotalRemainingHpBp / matches) : 0,
                    AvgWinTurnsX10 = t.Wins > 0 ? (int)Math.Round((double)t.TotalWinTurns * 10.0 / t.Wins) : 0,
                    CleanWinCount = t.CleanWins,
                    ModelVersion = modelVersion
                });
            }

            return batch;
        }

        private static BattleEpisodeMetrics SimulateMatchMetrics(
            string[] playerSlots,
            string[] opponentSlots,
            Dictionary<string, CharacterDefinition> byId,
            IBattlePolicy policy,
            ulong seed,
            PairedEvaluationConfig cfg)
        {
            var labConfig = new BattleLabConfiguration
            {
                Mode = BattleLabMode.RealBattle,
                PassiveMode = cfg.PassiveMode,
                FirstTurn = BattleLabFirstTurn.CombatClass,
                Seed = seed
            };

            for (var i = 0; i < 4; i++)
            {
                labConfig.Actors.Add(new BattleLabFighter
                {
                    Definition = byId[playerSlots[i]].Clone(),
                    Position = i,
                    Level = cfg.BenchmarkLevel,
                    Tier = cfg.BenchmarkConstellation
                });
                labConfig.Targets.Add(new BattleLabFighter
                {
                    Definition = byId[opponentSlots[i]].Clone(),
                    Position = i,
                    Level = cfg.BenchmarkLevel,
                    Tier = cfg.BenchmarkConstellation
                });
            }

            var battle = BattleLabSimulation.Create(labConfig, out _, seed, seed ^ 0x9E3779B97F4A7C15UL);
            var turns = 0;
            while (battle.Phase != BattlePhase.Complete && turns++ < cfg.MaxTurnsPerBattle)
            {
                var obs = AiPlanningObservation.Create(battle);
                var reqId = "eval:" + seed + ":" + battle.Revision;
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
                        battle.IsDraw = true;
                        battle.Phase = BattlePhase.Complete;
                        break;
                    }
                }
                battle = next;
            }

            if (battle.Phase != BattlePhase.Complete)
                BattleEngine.ResolveTurnLimitOutcome(battle);
            return BattleRlEnvironment.ComputeMetrics(battle);
        }

        private static string InferArchetypeLabel(string[] slots, Dictionary<string, CharacterDefinition> byId)
        {
            var names = new List<string>(2);
            for (var i = 0; i < 2 && i < slots.Length; i++)
            {
                if (byId.TryGetValue(slots[i], out var def) && !string.IsNullOrWhiteSpace(def.DisplayName))
                {
                    var text = def.DisplayName.Trim();
                    var close = text.IndexOf(']');
                    if (close >= 0 && close + 1 < text.Length) text = text.Substring(close + 1).Trim();
                    names.Add(text);
                }
            }
            return names.Count >= 2 ? names[0] + " · " + names[1] + " Core" : "META Formation";
        }
    }
}
