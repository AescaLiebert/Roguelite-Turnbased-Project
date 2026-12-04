using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat.AI
{
    public static class EnemyAiPlanner
    {
        private static readonly ulong[] CombatSeeds =
            { 0x9E3779B97F4A7C15UL, 0xD1B54A32D192ED03UL, 0x94D049BB133111EBUL };
        private static readonly ulong[] CardSeeds =
            { 0xE7037ED1A0B428DBUL, 0xA0761D6478BD642FUL, 0x8EBC6AF09C88C6E3UL };

        public static Action<string> LogCallback;

        public static TurnPlan CreatePlan(BattleState state, AiPersonalityProfile profileOverride = null) =>
            CreatePlan(state, profileOverride, null);

        internal static TurnPlan CreatePlan(BattleState state, AiPersonalityProfile profileOverride,
            TacticalAdaptation adaptation)
        {
            if (state == null || state.Phase != BattlePhase.Planning || state.ActionBudget <= 0 ||
                state.Team(state.ActingSide).LivingActive().Count == 0)
                return null;

            var observation = AiPlanningObservation.Create(state);
            var profile = profileOverride ?? AiPersonalityProfile.DeriveFromTeam(observation.Team(observation.ActingSide));
            var requestId = "enemy-ai:" + observation.MatchId + ":" + observation.Revision;
            var watch = Stopwatch.StartNew();
            var counts = new SearchCounts();
            try
            {
                if (!BattleEngine.TryPrepareAiSimulation(ref observation, out var error))
                    return Fallback(observation, error);

                var evaluator = new TacticalOutcomeEvaluator(observation, observation.ActingSide, profile);
                var candidates = SearchPrefixes(observation, profile, evaluator, requestId, adaptation,
                    Math.Max(1, Math.Min(32, profile.BeamWidth)), Math.Max(1, profile.SearchNodeBudget), counts);
                var finalists = candidates.OrderByDescending(node => node.Score).ThenBy(node => node.TieBreaker)
                    .Take(Math.Max(1, profile.OutcomeEvaluationDepth));
                SearchNode selected = null;
                var bestScore = double.NegativeInfinity;
                var bestReply = 0.0;
                BattleState selectedOutcome = null;
                foreach (var finalist in finalists)
                {
                    if (!TryScoreFinalist(observation, finalist.Plan, profile, evaluator, adaptation, counts,
                        out var score, out var reply, out var outcome))
                        continue;

                    // Only very close outcomes can change places. Replay and fairness fixtures
                    // can set noise to zero to compare the forecast scores directly.
                    score += profile.NoisePercent * ((finalist.TieBreaker >> 11) * (1.0 / (1UL << 53)) - 0.5);
                    if (score <= bestScore) continue;
                    selected = finalist;
                    bestScore = score;
                    bestReply = reply;
                    selectedOutcome = outcome;
                }

                if (selected == null) return Fallback(observation, "No candidate resolved in the outcome samples.");
                var description = Describe(observation, selected.Plan, selectedOutcome);
                LogCallback?.Invoke(FormattableString.Invariant($"[EnemyAiPlanner] {description}. Score {bestScore:F3}, reply adjustment {bestReply:F3}. {counts.Prefixes} prefixes, {counts.Turns} outcome samples, {counts.ReplyPrefixes} reply prefixes. {watch.Elapsed.TotalMilliseconds:F1} ms."));
                return selected.Plan;
            }
            catch (Exception exception)
            {
                return Fallback(observation, exception.Message);
            }
        }

        private static List<SearchNode> SearchPrefixes(BattleState initial, AiPersonalityProfile profile,
            TacticalOutcomeEvaluator evaluator, string requestId, TacticalAdaptation adaptation, int width,
            int nodeBudget, SearchCounts counts, bool isReply = false)
        {
            var root = new SearchNode(initial, new TurnPlan { RequestId = requestId, ExpectedRevision = initial.Revision },
                PrefixScore(initial, initial, profile, evaluator, adaptation, 0, 0));
            var output = new List<SearchNode> { root };
            var frontier = new List<SearchNode> { root };
            var attempted = 0;
            var maxDepth = initial.ActionBudget;
            for (int depth = 0; depth < maxDepth && frontier.Count > 0 && attempted < nodeBudget; depth++)
            {
                var sources = frontier.Where(node => !node.State.Winner.HasValue && !node.State.IsDraw)
                    .Select(node => (node, actions: CollectActions(initial, node.State, maxDepth - depth))).ToList();
                var children = new List<SearchNode>();
                var allowance = (nodeBudget - attempted) / (maxDepth - depth);
                if (depth == 0 && !isReply && sources.Count > 0)
                    allowance = Math.Max(allowance, Math.Min(nodeBudget - attempted, sources[0].actions.Count));

                // Distribute the remaining work across parents so one popular opening cannot
                // use the entire budget before another opening is evaluated.
                for (int actionIndex = 0; allowance > 0 && sources.Any(entry => entry.actions.Count > actionIndex); actionIndex++)
                {
                    foreach (var entry in sources)
                    {
                        if (entry.actions.Count <= actionIndex) continue;
                        var action = entry.actions[actionIndex];
                        var plan = AppendAction(entry.node.Plan, action);
                        attempted++;
                        allowance--;
                        if (isReply) counts.ReplyPrefixes++;
                        else counts.Prefixes++;
                        if (BattleEngine.TrySimulatePreparedAiPlan(initial, plan, CombatSeeds[0], CardSeeds[0],
                            false, out var outcome, out _))
                        {
                            var moves = entry.node.Moves + (action.IsMove ? 1 : 0);
                            var score = PrefixScore(initial, outcome, profile, evaluator, adaptation, depth + 1, moves);
                            var opening = depth == 0 ? ClassifyOpening(initial, action) : entry.node.Opening;
                            children.Add(new SearchNode(outcome, plan, score, moves, opening));
                        }
                        if (allowance == 0) break;
                    }
                }
                frontier = SelectBeam(children, width);
                output.AddRange(frontier);
            }
            return output;
        }

        private static List<SearchNode> SelectBeam(List<SearchNode> children, int width)
        {
            var ordered = children.OrderByDescending(node => node.Score).ThenBy(node => node.TieBreaker).ToList();
            var beam = new List<SearchNode>();
            var distinctOpeners = new HashSet<OpeningRole>();
            foreach (var node in ordered)
            {
                if (distinctOpeners.Add(node.Opening)) beam.Add(node);
                if (beam.Count >= Math.Max(1, width - 1)) break;
            }
            foreach (var node in ordered)
            {
                if (beam.Count >= width) break;
                if (!beam.Contains(node)) beam.Add(node);
            }
            return beam;
        }

        private static OpeningRole ClassifyOpening(BattleState initial, PlannedAction action)
        {
            if (action.IsMove) return OpeningRole.Move;
            var card = initial.Team(initial.ActingSide).Hand.Find(item => item.Id == action.CardId);
            switch (CardRules.GetEffectCategory(card))
            {
                case CardCategory.Buff:
                case CardCategory.Recovery:
                case CardCategory.Stance:
                    return OpeningRole.Support;
                case CardCategory.Debuff:
                case CardCategory.AttackDebuff:
                    return OpeningRole.Control;
                default:
                    return OpeningRole.Attack;
            }
        }

        private static List<PlannedAction> CollectActions(BattleState initial, BattleState simulated, int remaining)
        {
            var own = simulated.Team(simulated.ActingSide);
            var opposing = simulated.OtherTeam(simulated.ActingSide);
            var allies = own.LivingActive().Where(fighter => StartedActive(initial.Team(initial.ActingSide), fighter))
                .OrderBy(fighter => (double)fighter.Health / Math.Max(1, fighter.Stats.MaxHealth)).ToList();
            var targets = opposing.LivingActive().Where(fighter => StartedActive(initial.OtherTeam(initial.ActingSide), fighter))
                .OrderByDescending(fighter => (fighter.PowerGauge >= CardRules.UltimateGaugeCost ? 1 : 0) +
                    (1 - (double)fighter.Health / Math.Max(1, fighter.Stats.MaxHealth))).ToList();
            var startingOwn = initial.Team(initial.ActingSide);
            var startingTargets = initial.OtherTeam(initial.ActingSide);
            var taunt = CardTargetingSystem.GetActiveTaunter(opposing);
            var playsByCard = new List<List<PlannedAction>>();
            var moves = new List<PlannedAction>();
            foreach (var handCard in own.Hand.OrderByDescending(item => item.Kind == CardKind.Ultimate))
            {
                var card = handCard.Clone();
                var owner = own.FindFighter(card.OwnerFighterId);
                if (owner == null || !owner.IsAlive || owner.IsReserve ||
                    !AbilityVariantSystem.TryResolve(owner, card, out var effect))
                    continue;

                var blocked = StatusSystem.IsCardUseBlocked(owner, CardRules.GetEffectCategory(card), card.Rank,
                    card.Kind == CardKind.Ultimate, effect.Sequence?.Count > 0);
                if (card.Kind != CardKind.Ultimate || owner.PowerGauge >= CardRules.UltimateGaugeCost || blocked || own.TrainingDeck)
                {
                    var plays = new List<PlannedAction>();
                    switch (card.TargetScope)
                    {
                        case EffectTargetScope.Self:
                            AddPlay(plays, card, owner);
                            break;
                        case EffectTargetScope.AllAllies:
                            AddPlay(plays, card, startingOwn.LivingActive().FirstOrDefault());
                            break;
                        case EffectTargetScope.AllEnemies:
                            AddPlay(plays, card, startingTargets.LivingActive().FirstOrDefault());
                            break;
                        case EffectTargetScope.SelectedAlly:
                            foreach (var ally in allies)
                                AddPlay(plays, card, ally);
                            break;
                        default:
                            foreach (var target in targets)
                                if (taunt == null || target.Id == taunt.Id || CardTargetingSystem.IgnoresTaunt(simulated, owner, card, target))
                                    AddPlay(plays, card, target);
                            break;
                    }
                    if (plays.Count > 0) playsByCard.Add(plays);
                }

                if (card.Kind == CardKind.Ultimate) continue;
                var index = own.Hand.IndexOf(handCard);
                var canReachUltimate = !owner.PowerGaugeDisabled && owner.PowerGauge < CardRules.UltimateGaugeCost &&
                    (long)Math.Max(0, owner.PowerGaugeRemainderBp) + PowerGaugeRules.GainRateBp(owner) >=
                    (CardRules.UltimateGaugeCost - owner.PowerGauge) * 10000L;
                for (int destination = 0; destination < own.Hand.Count; destination++)
                {
                    if (destination == index) continue;
                    var opensMerge = ImprovesMerge(own.Hand, index, destination, remaining > 1);
                    if (!opensMerge && !canReachUltimate) continue;
                    moves.Add(new PlannedAction { IsMove = true, CardId = card.Id, DestinationIndex = destination });
                    if (canReachUltimate && !opensMerge) canReachUltimate = false;
                }
            }
            var actions = new List<PlannedAction>();
            for (int targetIndex = 0; playsByCard.Any(plays => plays.Count > targetIndex); targetIndex++)
                foreach (var plays in playsByCard)
                    if (plays.Count > targetIndex) actions.Add(plays[targetIndex]);
            actions.AddRange(moves);
            return actions;
        }

        private static bool StartedActive(BattleTeamState team, FighterState fighter)
        {
            var original = team.FindFighter(fighter.Id);
            return original != null && original.IsAlive && !original.IsReserve;
        }

        private static bool ImprovesMerge(List<CardState> hand, int from, int to, bool includeSetup)
        {
            var reordered = new List<CardState>(hand);
            reordered.RemoveAt(from);
            reordered.Insert(to, hand[from]);
            for (int left = 0; left < reordered.Count; left++)
            {
                for (int gap = 1; gap <= (includeSetup ? 2 : 1) && left + gap < reordered.Count; gap++)
                {
                    var first = reordered[left];
                    var second = reordered[left + gap];
                    if (first.Kind == CardKind.Skill && second.Kind == CardKind.Skill && first.Rank < 3 &&
                        first.Rank == second.Rank && first.OwnerFighterId == second.OwnerFighterId && first.SkillId == second.SkillId &&
                        Math.Abs(hand.IndexOf(first) - hand.IndexOf(second)) > gap)
                        return true;
                }
            }
            return false;
        }

        private static void AddPlay(List<PlannedAction> actions, CardState card, FighterState target)
        {
            if (target != null) actions.Add(new PlannedAction { CardId = card.Id, TargetFighterId = target.Id });
        }

        private static TurnPlan AppendAction(TurnPlan prefix, PlannedAction action)
        {
            var result = new TurnPlan { RequestId = prefix.RequestId, ExpectedRevision = prefix.ExpectedRevision,
                Actions = new List<PlannedAction>(prefix.Actions) };
            result.Actions.Add(action);
            return result;
        }

        private static double PrefixScore(BattleState initial, BattleState outcome, AiPersonalityProfile profile,
            TacticalOutcomeEvaluator evaluator, TacticalAdaptation adaptation, int actionCount, int moves)
        {
            var side = initial.ActingSide;
            var score = evaluator.Evaluate(outcome);
            if (outcome.Winner.HasValue || outcome.IsDraw) return score;
            var fizzles = outcome.Execution?.Actions.Count(action => action.State == PlannedActionState.Fizzled) ?? 0;
            score -= (initial.ActionBudget - actionCount) * Math.Abs(profile.WastedSlots) * .20;
            score -= moves * .04 + fizzles * .08;
            return score + (adaptation?.ScoreAdjustment(initial, outcome, side) ?? 0);
        }

        private static bool TryScoreFinalist(BattleState initial, TurnPlan plan, AiPersonalityProfile profile,
            TacticalOutcomeEvaluator evaluator, TacticalAdaptation adaptation, SearchCounts counts, out double score,
            out double reply, out BattleState sample)
        {
            score = 0;
            reply = 0;
            sample = null;
            var sampleCount = Math.Max(1, Math.Min(profile.OutcomeSamples, CombatSeeds.Length));
            var moves = plan.Actions.Count(action => action.IsMove);
            for (int index = 0; index < sampleCount; index++)
            {
                counts.Turns++;
                if (!BattleEngine.TrySimulatePreparedAiPlan(initial, plan, CombatSeeds[index], CardSeeds[index],
                    true, out var outcome, out _))
                    return false;

                sample ??= outcome;
                score += PrefixScore(initial, outcome, profile, evaluator, adaptation, plan.Actions.Count, moves);
                if (index == 0 && profile.ReplyWeight > 0 && profile.ReplyNodeBudget > 0)
                    reply = EstimateReply(initial, outcome, profile, evaluator, counts);
            }
            score = score / sampleCount + reply;
            return true;
        }

        private static double EstimateReply(BattleState initial, BattleState end, AiPersonalityProfile profile,
            TacticalOutcomeEvaluator evaluator, SearchCounts counts)
        {
            if (end.Winner.HasValue || end.IsDraw || end.ActingSide == initial.ActingSide) return 0;
            var replyStart = AiPlanningObservation.Create(end);
            var replyProfile = AiPersonalityProfile.DeriveFromTeam(replyStart.Team(replyStart.ActingSide));
            var requestId = "enemy-ai-reply:" + end.MatchId + ":" + end.Revision;
            var replyEvaluator = new TacticalOutcomeEvaluator(replyStart, replyStart.ActingSide, replyProfile);
            var replies = SearchPrefixes(replyStart, replyProfile, replyEvaluator, requestId, null, 1,
                profile.ReplyNodeBudget, counts, isReply: true);
            var response = replies.OrderByDescending(node => node.Score).ThenBy(node => node.TieBreaker).First().Plan;
            if (!BattleEngine.TrySimulatePreparedAiPlan(end, response, CombatSeeds[1], CardSeeds[1],
                true, out var result, out _))
                return 0;

            var before = evaluator.Evaluate(end);
            var after = evaluator.Evaluate(result);
            // The reply hand came from a public-kit sample, so only discount the forecast
            // by a bounded amount even if that one hand would end the real match.
            return Math.Max(-3, Math.Min(0, after - before)) * Math.Min(1, profile.ReplyWeight);
        }

        private static TurnPlan Fallback(BattleState observation, string reason)
        {
            LogCallback?.Invoke("[EnemyAiPlanner] Used legal fallback. " + reason);
            return LegalAi.CreatePlan(observation);
        }

        private static string Describe(BattleState initial, TurnPlan plan, BattleState outcome)
        {
            if (plan.Actions.Count == 0) return "Held the available actions";
            var opposing = initial.OtherTeam(initial.ActingSide);
            var first = plan.Actions[0];
            var firstAction = first.IsMove ? $"moved {first.CardId} to {first.DestinationIndex}"
                : $"played {first.CardId} against {first.TargetFighterId}";
            var reason = "improved the projected board";
            if (outcome.Winner == initial.ActingSide) reason = "found lethal";
            else if (opposing.LivingActive().Exists(before => before.PowerGauge >= CardRules.UltimateGaugeCost &&
                outcome.OtherTeam(initial.ActingSide).FindFighter(before.Id)?.PowerGauge < CardRules.UltimateGaugeCost))
                reason = "denied an opponent's ready ultimate";
            else if (outcome.Events.Exists(item => item.Kind == BattleEventKind.ElementalReactionTriggered))
                reason = "set up or gained value from an elemental reaction";
            else if (outcome.Events.Exists(item => item.Kind == BattleEventKind.CardsMerged))
                reason = "improved hand rank and gauge";
            return $"Chose {plan.Actions.Count} action(s), {firstAction}, and {reason}";
        }

        private sealed class SearchNode
        {
            internal readonly BattleState State;
            internal readonly TurnPlan Plan;
            internal readonly double Score;
            internal readonly int Moves;
            internal readonly OpeningRole Opening;
            internal readonly ulong TieBreaker;

            internal SearchNode(BattleState state, TurnPlan plan, double score, int moves = 0,
                OpeningRole opening = OpeningRole.Attack)
            {
                State = state;
                Plan = plan;
                Score = score;
                Moves = moves;
                Opening = opening;
                ulong hash = unchecked((ulong)plan.ExpectedRevision * 0x9E3779B97F4A7C15UL + 14695981039346656037UL);
                foreach (var action in plan.Actions)
                {
                    foreach (var character in action.CardId) hash = unchecked((hash ^ character) * 1099511628211UL);
                    foreach (var character in action.TargetFighterId ?? string.Empty)
                        hash = unchecked((hash ^ character) * 1099511628211UL);
                    hash = unchecked((hash ^ (ulong)action.DestinationIndex) * 1099511628211UL);
                }
                TieBreaker = hash;
            }
        }

        private enum OpeningRole { Attack, Control, Support, Move }

        private sealed class SearchCounts
        {
            internal int Prefixes;
            internal int Turns;
            internal int ReplyPrefixes;
        }
    }
}
