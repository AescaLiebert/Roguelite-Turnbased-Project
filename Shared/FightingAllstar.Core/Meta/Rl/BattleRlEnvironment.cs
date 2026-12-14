using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Combat.AI;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Meta.Rl
{
    public sealed class BattleRlRewardConfig
    {
        public float WinReward = 1.0f;
        public float LossReward = -1.0f;
        public float DrawReward = -0.2f;
        public float EnemyKoReward = 0.08f;
        public float AllyKoPenalty = -0.08f;
        public float ReactionBonus = 0.02f;
        public float MergeOrDrainBonus = 0.015f;
        public float TurnStepPenalty = -0.002f;
        public int MaxTurns = 40;

        public static BattleRlRewardConfig Default => new BattleRlRewardConfig();
    }

    public sealed class BattleRlStepResult
    {
        public float Reward;
        public bool Done;
        public TeamSide? Winner;
        public bool IsDraw;
        public bool TurnCommitted;
        public string Info;
    }

    /// <summary>Final battle telemetry used to distinguish strong teams &amp; 4th-slot variants beyond binary W/L.</summary>
    public readonly struct BattleEpisodeMetrics
    {
        public readonly TeamSide? Winner;
        public readonly bool IsDraw;
        public readonly int TurnCount;
        /// <summary>Player team remaining HP% in basis points (0..10000).</summary>
        public readonly int PlayerRemainingHpBp;
        /// <summary>Opponent team remaining HP% in basis points (0..10000).</summary>
        public readonly int OpponentRemainingHpBp;
        /// <summary>True when Player won with all 4 fighters alive (0 ally KOs).</summary>
        public readonly bool PlayerCleanWin;
        /// <summary>True when Opponent won with all 4 fighters alive (0 ally KOs).</summary>
        public readonly bool OpponentCleanWin;

        public BattleEpisodeMetrics(
            TeamSide? winner,
            bool isDraw,
            int turnCount,
            int playerRemainingHpBp,
            int opponentRemainingHpBp,
            bool playerCleanWin,
            bool opponentCleanWin)
        {
            Winner = winner;
            IsDraw = isDraw;
            TurnCount = turnCount;
            PlayerRemainingHpBp = playerRemainingHpBp;
            OpponentRemainingHpBp = opponentRemainingHpBp;
            PlayerCleanWin = playerCleanWin;
            OpponentCleanWin = opponentCleanWin;
        }
    }

    /// <summary>
    /// Pure headless step-by-step RL gym environment over FightingAllstar.Core.BattleEngine.
    /// Every observation and legal action mask is derived exclusively from AiPlanningObservation,
    /// guaranteeing zero leakage of opponent private hands or live RNG.
    /// </summary>
    public sealed class BattleRlEnvironment
    {
        public const int MaxHandSlots = 7;
        public const int TargetBucketCount = 7; // 0..2 enemy active, 3..5 ally active, 6 self/AoE/fixed
        public const int PlayActionCount = MaxHandSlots * TargetBucketCount; // 49
        public const int MoveActionOffset = PlayActionCount;                 // 49
        public const int MoveActionCount = MaxHandSlots * (MaxHandSlots - 1);// 42
        public const int PassActionIndex = MoveActionOffset + MoveActionCount; // 91
        public const int FlatActionCount = PassActionIndex + 1;              // 92

        public const int FighterFeatureCount = 14;
        public const int HandFeatureCount = 9;
        public const int ObservationSize = 6 + (4 * FighterFeatureCount) + (4 * FighterFeatureCount) + (MaxHandSlots * HandFeatureCount) + 5; // 186

        private readonly BattleRlRewardConfig _rewards;
        private BattleState _liveState;
        private BattleState _observation;
        private PlanDraft _draft;
        private int _stepCounter;

        public TeamSide ControlledSide { get; private set; }
        public bool SelfPlayMode { get; private set; }
        public bool IsDone => _liveState == null || _liveState.Phase == BattlePhase.Complete || _liveState.TurnNumber > _rewards.MaxTurns;
        public TeamSide ActingSide => _liveState?.ActingSide ?? TeamSide.Player;
        public BattleState CurrentObservation => _observation;
        public int TurnNumber => _liveState?.TurnNumber ?? 0;

        public BattleRlEnvironment(BattleRlRewardConfig rewardConfig = null)
        {
            _rewards = rewardConfig ?? BattleRlRewardConfig.Default;
        }

        public void Reset(BattleState initialBattle, TeamSide controlledSide = TeamSide.Player, bool selfPlayMode = false, IBattlePolicy opponentPolicy = null)
        {
            _liveState = initialBattle ?? throw new ArgumentNullException(nameof(initialBattle));
            ControlledSide = controlledSide;
            SelfPlayMode = selfPlayMode;
            _stepCounter = 0;

            if (!SelfPlayMode && !IsDone && _liveState.ActingSide != ControlledSide)
            {
                AdvanceOpponentTurns(opponentPolicy);
            }

            RefreshDraftFromObservation();
        }

        /// <summary>Encodes the current detached AiPlanningObservation into a fixed-length normalized float vector.</summary>
        public float[] EncodeObservation()
        {
            var obs = new float[ObservationSize];
            if (_observation == null) return obs;

            var side = _observation.ActingSide;
            var ownTeam = _observation.Team(side);
            var enemyTeam = _observation.OtherTeam(side);
            var previewTeam = _draft?.Preview ?? ownTeam;
            var cursor = 0;

            // 1. Turn context (6)
            obs[cursor++] = Clamp01(_observation.TurnNumber / (float)Math.Max(1, _rewards.MaxTurns));
            obs[cursor++] = Clamp01((_draft?.RemainingActions ?? _observation.ActionBudget) / 3f);
            obs[cursor++] = _observation.Mode == BattleModeMask.PvP ? 1f : 0f;
            obs[cursor++] = Clamp01(CountAlive(ownTeam) / 4f);
            obs[cursor++] = Clamp01(CountAlive(enemyTeam) / 4f);
            obs[cursor++] = Clamp01((enemyTeam?.Hand?.Count ?? 0) / (float)MaxHandSlots);

            // 2. Own 4 fighters (56)
            WriteTeamFeatures(obs, ref cursor, ownTeam);

            // 3. Enemy 4 public fighters (56)
            WriteTeamFeatures(obs, ref cursor, enemyTeam);

            // 4. Own 7 hand slots from live draft preview (63)
            var hand = previewTeam?.Hand;
            for (var h = 0; h < MaxHandSlots; h++)
            {
                if (hand == null || h >= hand.Count || hand[h] == null)
                {
                    cursor += HandFeatureCount;
                    continue;
                }

                var card = hand[h];
                var owner = previewTeam.FindFighter(card.OwnerFighterId);
                var hasMerge = (h > 0 && CanMerge(hand[h - 1], card)) || (h + 1 < hand.Count && CanMerge(card, hand[h + 1]));
                var blocked = IsCardBlocked(owner, card);
                var canAffordUlt = card.Kind != CardKind.Ultimate || (owner != null && owner.PowerGauge >= CardRules.UltimateGaugeCost);

                obs[cursor++] = 1f;
                obs[cursor++] = owner == null ? 0f : Clamp01((owner.FormationSlot + 1) / 3f);
                obs[cursor++] = card.Kind == CardKind.Ultimate ? 1f : 0f;
                obs[cursor++] = Clamp01(card.Rank / 3f);
                obs[cursor++] = Clamp01(((int)card.Category) / 6f);
                obs[cursor++] = Clamp01(((int)card.TargetScope) / 4f);
                obs[cursor++] = blocked ? 1f : 0f;
                obs[cursor++] = hasMerge ? 1f : 0f;
                obs[cursor++] = canAffordUlt ? 1f : 0f;
            }

            // 5. Draft & team summary (5)
            obs[cursor++] = Clamp01((_draft?.Actions.Count ?? 0) / 3f);
            obs[cursor++] = TeamHealthRatio(ownTeam);
            obs[cursor++] = TeamHealthRatio(enemyTeam);
            obs[cursor++] = Clamp01(CountReadyUltimates(ownTeam) / 3f);
            obs[cursor++] = Clamp01(CountReadyUltimates(enemyTeam) / 3f);

            return obs;
        }

        /// <summary>Computes an exact legality mask over all 92 discrete actions using PlanDraft rules.</summary>
        public bool[] GetActionMask()
        {
            var mask = new bool[FlatActionCount];
            if (IsDone || _observation == null || _draft == null || _draft.RemainingActions <= 0)
            {
                mask[PassActionIndex] = true;
                return mask;
            }

            var previewTeam = _draft.Preview;
            var enemyTeam = _observation.OtherTeam(_observation.ActingSide);
            var hand = previewTeam?.Hand;
            var anyNonPass = false;

            if (hand != null)
            {
                var handCount = Math.Min(MaxHandSlots, hand.Count);
                for (var h = 0; h < handCount; h++)
                {
                    var card = hand[h];
                    if (card == null) continue;
                    var owner = previewTeam.FindFighter(card.OwnerFighterId);
                    if (owner == null || !owner.IsAlive || owner.IsReserve) continue;
                    if (card.Kind == CardKind.Ultimate && owner.PowerGauge < CardRules.UltimateGaugeCost && !previewTeam.TrainingDeck)
                        continue;

                    switch (card.TargetScope)
                    {
                        case EffectTargetScope.Self:
                        case EffectTargetScope.AllAllies:
                        case EffectTargetScope.AllEnemies:
                            if (ResolveTargetId(_observation, card, 6) != null)
                            {
                                mask[h * TargetBucketCount + 6] = true;
                                anyNonPass = true;
                            }
                            break;
                        case EffectTargetScope.SelectedAlly:
                            for (var a = 0; a < 3; a++)
                            {
                                if (ResolveTargetId(_observation, card, 3 + a) != null)
                                {
                                    mask[h * TargetBucketCount + 3 + a] = true;
                                    anyNonPass = true;
                                }
                            }
                            break;
                        default:
                            for (var e = 0; e < 3; e++)
                            {
                                if (ResolveTargetId(_observation, card, e) != null)
                                {
                                    mask[h * TargetBucketCount + e] = true;
                                    anyNonPass = true;
                                }
                            }
                            break;
                    }
                }

                // Legal moves (non-ultimate cards moved to a distinct valid hand index)
                for (var from = 0; from < handCount; from++)
                {
                    var card = hand[from];
                    if (card == null || card.Kind == CardKind.Ultimate) continue;
                    for (var to = 0; to < handCount; to++)
                    {
                        if (to == from) continue;
                        var moveIdx = EncodeMoveAction(from, to);
                        if (moveIdx >= MoveActionOffset && moveIdx < PassActionIndex)
                        {
                            mask[moveIdx] = true;
                            anyNonPass = true;
                        }
                    }
                }
            }

            // Allow pass once at least one action is queued or if no other legal actions exist.
            if (!anyNonPass || _draft.Actions.Count > 0)
                mask[PassActionIndex] = true;

            return mask;
        }

        public BattleRlStepResult Step(int actionIndex, IBattlePolicy opponentPolicy = null)
        {
            var result = new BattleRlStepResult();
            if (IsDone)
            {
                if (_liveState != null && _liveState.Phase != BattlePhase.Complete)
                    BattleEngine.ResolveTurnLimitOutcome(_liveState);
                result.Done = true;
                result.Winner = _liveState?.Winner;
                result.IsDraw = _liveState?.IsDraw ?? true;
                return result;
            }

            if (_draft == null) RefreshDraftFromObservation();
            var actingSide = _liveState.ActingSide;
            var commitNow = false;

            if (actionIndex == PassActionIndex || actionIndex < 0 || actionIndex >= FlatActionCount)
            {
                commitNow = true;
            }
            else if (actionIndex < MoveActionOffset)
            {
                var handSlot = actionIndex / TargetBucketCount;
                var targetSlot = actionIndex % TargetBucketCount;
                var hand = _draft.Preview.Hand;
                if (handSlot < hand.Count)
                {
                    var card = hand[handSlot];
                    var targetId = ResolveTargetId(_observation, card, targetSlot);
                    string reason = null;
                    if (targetId == null || !_draft.QueuePlay(card.Id, targetId, out reason))
                    {
                        result.Info = "Fallback commit after invalid play: " + (reason ?? "invalid target");
                        commitNow = true;
                    }
                }
                else
                {
                    commitNow = true;
                }
            }
            else
            {
                DecodeMoveAction(actionIndex, out var from, out var to);
                var hand = _draft.Preview.Hand;
                if (from < hand.Count && to < hand.Count)
                {
                    if (!_draft.QueueMove(hand[from].Id, to, out var reason))
                    {
                        result.Info = "Fallback commit after invalid move: " + reason;
                        commitNow = true;
                    }
                }
                else
                {
                    commitNow = true;
                }
            }

            if (!commitNow && _draft.RemainingActions <= 0)
                commitNow = true;

            if (!commitNow)
                return result;

            var reward = CommitActivePlanAndMeasureReward(actingSide);
            result.TurnCommitted = true;

            if (!SelfPlayMode && !IsDone && _liveState.ActingSide != ControlledSide)
            {
                reward += AdvanceOpponentTurns(opponentPolicy);
            }

            if (IsDone)
            {
                if (_liveState.Phase != BattlePhase.Complete)
                    BattleEngine.ResolveTurnLimitOutcome(_liveState);
                result.Done = true;
                result.Winner = _liveState.Winner;
                result.IsDraw = _liveState.IsDraw || !_liveState.Winner.HasValue;
                if (result.IsDraw)
                    reward += _rewards.DrawReward;
                else
                    reward += _liveState.Winner.Value == (SelfPlayMode ? actingSide : ControlledSide)
                        ? _rewards.WinReward
                        : _rewards.LossReward;
            }
            else
            {
                RefreshDraftFromObservation();
            }

            result.Reward = reward;
            return result;
        }

        public static int EncodeMoveAction(int from, int to)
        {
            if (from < 0 || from >= MaxHandSlots || to < 0 || to >= MaxHandSlots || from == to) return -1;
            var packedTo = to > from ? to - 1 : to;
            return MoveActionOffset + from * (MaxHandSlots - 1) + packedTo;
        }

        public static void DecodeMoveAction(int actionIndex, out int from, out int to)
        {
            var local = actionIndex - MoveActionOffset;
            from = local / (MaxHandSlots - 1);
            var packedTo = local % (MaxHandSlots - 1);
            to = packedTo >= from ? packedTo + 1 : packedTo;
        }

        private float CommitActivePlanAndMeasureReward(TeamSide actingSide)
        {
            _stepCounter++;
            var beforeOwnAlive = CountAlive(_liveState.Team(actingSide));
            var beforeEnemyAlive = CountAlive(_liveState.OtherTeam(actingSide));
            var beforeEvents = _liveState.Events?.Count ?? 0;

            var plan = _draft.BuildPlan("rl:" + _liveState.MatchId + ":" + _liveState.Revision + ":" + _stepCounter);
            if (!BattleEngine.TryResolvePlan(_liveState, plan, out var next, out _))
            {
                // Guaranteed legal fallback via EnemyAiPlanner or empty pass so training never deadlocks.
                var fallback = EnemyAiPlanner.CreatePlan(_liveState) ?? new TurnPlan
                {
                    RequestId = plan.RequestId + ":fallback",
                    ExpectedRevision = _liveState.Revision
                };
                if (!BattleEngine.TryResolvePlan(_liveState, fallback, out next, out _))
                {
                    _liveState.IsDraw = true;
                    _liveState.Phase = BattlePhase.Complete;
                    return _rewards.TurnStepPenalty;
                }
            }

            _liveState = next;

            var reward = _rewards.TurnStepPenalty;
            var afterOwnAlive = CountAlive(_liveState.Team(actingSide));
            var afterEnemyAlive = CountAlive(_liveState.OtherTeam(actingSide));
            reward += Math.Max(0, beforeEnemyAlive - afterEnemyAlive) * _rewards.EnemyKoReward;
            reward += Math.Max(0, beforeOwnAlive - afterOwnAlive) * _rewards.AllyKoPenalty;

            if (_liveState.Events != null)
            {
                for (var i = beforeEvents; i < _liveState.Events.Count; i++)
                {
                    var evt = _liveState.Events[i];
                    if (evt == null) continue;
                    if (evt.Kind == BattleEventKind.ElementalReactionTriggered)
                        reward += _rewards.ReactionBonus;
                    else if (evt.Kind == BattleEventKind.CardsMerged)
                        reward += _rewards.MergeOrDrainBonus;
                }
            }

            return reward;
        }

        private float AdvanceOpponentTurns(IBattlePolicy opponentPolicy)
        {
            var policy = opponentPolicy ?? EnemyAiBattlePolicy.Instance;
            var rewardDelta = 0f;
            var guard = 0;

            while (!IsDone && _liveState.ActingSide != ControlledSide && guard++ < 8)
            {
                var beforeOwnAlive = CountAlive(_liveState.Team(ControlledSide));
                var beforeEnemyAlive = CountAlive(_liveState.OtherTeam(ControlledSide));

                var obs = AiPlanningObservation.Create(_liveState);
                var reqId = "opp:" + _liveState.MatchId + ":" + _liveState.Revision + ":" + guard;
                var plan = policy.ChoosePlan(obs, _liveState.ActingSide, reqId) ?? new TurnPlan
                {
                    RequestId = reqId,
                    ExpectedRevision = _liveState.Revision
                };

                if (!BattleEngine.TryResolvePlan(_liveState, plan, out var next, out _))
                {
                    var safeFallback = EnemyAiPlanner.CreatePlan(_liveState) ?? new TurnPlan
                    {
                        RequestId = reqId + ":fb",
                        ExpectedRevision = _liveState.Revision
                    };
                    if (!BattleEngine.TryResolvePlan(_liveState, safeFallback, out next, out _))
                    {
                        _liveState.IsDraw = true;
                        _liveState.Phase = BattlePhase.Complete;
                        break;
                    }
                }

                _liveState = next;
                var afterOwnAlive = CountAlive(_liveState.Team(ControlledSide));
                var afterEnemyAlive = CountAlive(_liveState.OtherTeam(ControlledSide));
                rewardDelta += Math.Max(0, beforeEnemyAlive - afterEnemyAlive) * _rewards.EnemyKoReward;
                rewardDelta += Math.Max(0, beforeOwnAlive - afterOwnAlive) * _rewards.AllyKoPenalty;
            }

            return rewardDelta;
        }

        private void RefreshDraftFromObservation()
        {
            if (IsDone)
            {
                _observation = null;
                _draft = null;
                return;
            }
            _observation = AiPlanningObservation.Create(_liveState);
            _draft = new PlanDraft(_observation);
        }

        private static string ResolveTargetId(BattleState state, CardState card, int targetBucket)
        {
            if (state == null || card == null) return null;
            var friendly = state.Team(state.ActingSide);
            var enemy = state.OtherTeam(state.ActingSide);
            var owner = friendly.FindFighter(card.OwnerFighterId);
            if (owner == null) return null;

            switch (card.TargetScope)
            {
                case EffectTargetScope.Self:
                    return targetBucket == 6 ? owner.Id : null;
                case EffectTargetScope.AllAllies:
                    return targetBucket == 6 && friendly.LivingActive().Count > 0 ? friendly.LivingActive()[0].Id : null;
                case EffectTargetScope.AllEnemies:
                    return targetBucket == 6 && enemy.LivingActive().Count > 0 ? enemy.LivingActive()[0].Id : null;
                case EffectTargetScope.SelectedAlly:
                    if (targetBucket < 3 || targetBucket > 5) return null;
                    var allySlot = targetBucket - 3;
                    var ally = friendly.Fighters.Find(f => f.IsAlive && !f.IsReserve && f.FormationSlot == allySlot);
                    return ally?.Id;
                default:
                    if (targetBucket < 0 || targetBucket > 2) return null;
                    var target = enemy.Fighters.Find(f => f.IsAlive && !f.IsReserve && f.FormationSlot == targetBucket);
                    return target?.Id;
            }
        }

        private static void WriteTeamFeatures(float[] obs, ref int cursor, BattleTeamState team)
        {
            var fighters = team?.Fighters;
            for (var i = 0; i < 4; i++)
            {
                if (fighters == null || i >= fighters.Count || fighters[i] == null)
                {
                    cursor += FighterFeatureCount;
                    continue;
                }

                var f = fighters[i];
                var stats = StatusSystem.GetEffectiveStats(f);
                var maxHp = Math.Max(1, stats?.MaxHealth ?? 1);
                var hasTaunt = f.Statuses?.Instances?.Any(s => s?.Recipe != null && (s.Recipe.HasTaunt || (s.Recipe.Behavior & StatusBehavior.Taunt) != 0)) == true;
                var hasStance = f.Statuses?.Instances?.Any(s => s?.Recipe != null && ((s.Recipe.Behavior & StatusBehavior.Stance) != 0 || s.Recipe.Tags.Contains(CombatTags.Stance))) == true;
                var hasInfect = f.Statuses?.Instances?.Any(s => s?.Recipe != null && (s.Recipe.Behavior & StatusBehavior.PreventsRecovery) != 0) == true;
                var isDisabled = f.Statuses?.Instances?.Any(s => s?.Recipe != null && (s.Recipe.Behavior & StatusBehavior.Disable) != 0) == true;
                var statusCount = f.Statuses?.Instances?.Count ?? 0;
                var elemStacks = f.ElementStatuses?.Instances?.Count ?? 0;

                obs[cursor++] = 1f;
                obs[cursor++] = f.IsAlive ? 1f : 0f;
                obs[cursor++] = f.IsReserve ? 1f : 0f;
                obs[cursor++] = Clamp01(f.Health / (float)maxHp);
                obs[cursor++] = Clamp01(f.Shield / (float)maxHp);
                obs[cursor++] = Clamp01(f.PowerGauge / (float)Math.Max(1, CardRules.UltimateGaugeCost));
                obs[cursor++] = Clamp01((stats?.Attack ?? 0) / 10000f);
                obs[cursor++] = Clamp01((stats?.Defense ?? 0) / 10000f);
                obs[cursor++] = hasTaunt ? 1f : 0f;
                obs[cursor++] = hasStance ? 1f : 0f;
                obs[cursor++] = hasInfect ? 1f : 0f;
                obs[cursor++] = isDisabled ? 1f : 0f;
                obs[cursor++] = Clamp01(statusCount / 6f);
                obs[cursor++] = Clamp01(elemStacks / 4f);
            }
        }

        private static bool CanMerge(CardState left, CardState right) =>
            left != null && right != null &&
            left.Kind == CardKind.Skill && right.Kind == CardKind.Skill &&
            left.Rank < 3 && left.Rank == right.Rank &&
            string.Equals(left.OwnerFighterId, right.OwnerFighterId, StringComparison.Ordinal) &&
            string.Equals(left.SkillId, right.SkillId, StringComparison.Ordinal);

        private static bool IsCardBlocked(FighterState owner, CardState card)
        {
            if (owner == null || card == null || owner.Definition == null) return true;
            EffectDefinition effect;
            var hasEffect = card.Kind == CardKind.Skill
                ? CardRules.TryGetSkill(owner.Definition, card.SkillId, card.Rank, out effect)
                : CardRules.TryGetUltimate(owner.Definition, card.UltimateTier, out effect);
            return hasEffect && StatusSystem.IsCardUseBlocked(owner, CardRules.GetEffectCategory(card), card.Rank,
                card.Kind == CardKind.Ultimate, effect?.Sequence != null && effect.Sequence.Count > 0);
        }

        private static int CountAlive(BattleTeamState team) => team?.Fighters?.Count(f => f != null && f.IsAlive) ?? 0;

        private static int CountReadyUltimates(BattleTeamState team) =>
            team?.Fighters?.Count(f => f != null && f.IsAlive && !f.IsReserve && f.PowerGauge >= CardRules.UltimateGaugeCost) ?? 0;

        private static float TeamHealthRatio(BattleTeamState team)
        {
            if (team?.Fighters == null || team.Fighters.Count == 0) return 0f;
            long cur = 0, max = 0;
            foreach (var f in team.Fighters)
            {
                if (f == null) continue;
                var m = Math.Max(1, f.Definition?.BaseStats?.MaxHealth ?? 1);
                cur += Math.Max(0, f.Health);
                max += m;
            }
            return max > 0 ? Clamp01((float)cur / max) : 0f;
        }

        public BattleEpisodeMetrics GetFinalMetrics() => ComputeMetrics(_liveState);

        public static BattleEpisodeMetrics ComputeMetrics(BattleState state)
        {
            if (state == null)
                return new BattleEpisodeMetrics(null, isDraw: true, turnCount: 0, 0, 0, false, false);

            var isDraw = state.IsDraw || !state.Winner.HasValue;
            var winner = isDraw ? (TeamSide?)null : state.Winner;
            var playerHpBp = (int)Math.Round(TeamHealthRatio(state.Player) * 10000f);
            var oppHpBp = (int)Math.Round(TeamHealthRatio(state.Opponent) * 10000f);
            var playerAlive = CountAlive(state.Player);
            var oppAlive = CountAlive(state.Opponent);
            var playerClean = !isDraw && winner == TeamSide.Player && playerAlive >= (state.Player?.Fighters?.Count ?? 4);
            var oppClean = !isDraw && winner == TeamSide.Opponent && oppAlive >= (state.Opponent?.Fighters?.Count ?? 4);

            return new BattleEpisodeMetrics(
                winner,
                isDraw,
                Math.Max(1, state.TurnNumber),
                playerHpBp,
                oppHpBp,
                playerClean,
                oppClean);
        }

        private static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;
    }
}
