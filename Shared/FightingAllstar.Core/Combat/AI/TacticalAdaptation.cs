using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat.AI
{
    /// <summary>Battle-local corrections from comparable resolved contacts.</summary>
    internal sealed class TacticalAdaptation
    {
        private const ulong ForecastSeed = 0x9E3779B97F4A7C15UL;
        private const int MaximumContexts = 64;
        private const double MaximumResidual = .20;
        private const double OrdinaryVariance = .08;
        private const double MinimumInfluence = .001;
        private readonly Dictionary<ContactContext, Estimate> _estimates = new Dictionary<ContactContext, Estimate>();

        internal void Observe(BattleState before, TurnPlan plan, BattleState resolved)
        {
            var observation = AiPlanningObservation.Create(before);
            var actual = Collect(observation, resolved.Events, before.Events.Count, before.ActingSide);
            if (actual.Count == 0 || !BattleEngine.TrySimulateAiPrefix(observation, plan, ForecastSeed, out var forecast, out _))
                return;

            var predicted = Collect(observation, forecast.Events, 0, before.ActingSide);
            foreach (var pair in actual)
            {
                if (!predicted.TryGetValue(pair.Key, out var expected) || expected <= 0) continue;
                var residual = pair.Value / expected - 1;
                if (Math.Abs(residual) <= OrdinaryVariance) residual = 0;
                if (!_estimates.TryGetValue(pair.Key, out var old) && residual == 0) continue;
                var weight = Decay(old.Weight, before.TurnNumber - old.LastTurn);
                var adjustment = Math.Max(-MaximumResidual, Math.Min(MaximumResidual, residual));
                _estimates[pair.Key] = new Estimate(
                    (old.Residual * weight + adjustment) / (weight + 1),
                    Math.Min(4, weight + 1), before.TurnNumber);
            }

            if (_estimates.Count <= MaximumContexts) return;
            var expired = _estimates.OrderBy(pair => pair.Value.LastTurn)
                .Take(_estimates.Count - MaximumContexts).Select(pair => pair.Key).ToArray();
            foreach (var key in expired) _estimates.Remove(key);
        }

        internal double ScoreAdjustment(BattleState initial, BattleState simulated, TeamSide side)
        {
            if (_estimates.Count == 0 || !simulated.Events.Exists(item =>
                item.Kind == BattleEventKind.CardPlayed && item.Card != null && _estimates.Keys.Any(key =>
                    key.Source == item.SourceId && key.Skill == item.Card.SkillId && key.Rank == item.Card.Rank)))
                return 0;

            double result = 0;
            foreach (var pair in Collect(initial, simulated.Events, 0, side))
            {
                if (!_estimates.TryGetValue(pair.Key, out var estimate)) continue;
                var weight = Decay(estimate.Weight, initial.TurnNumber - estimate.LastTurn);
                var influence = estimate.Residual * weight / (weight + 3);
                if (Math.Abs(influence) >= MinimumInfluence) result += pair.Value * influence;
            }
            return Math.Max(-.18, Math.Min(.18, result * 5));
        }

        private static double Decay(double weight, int elapsedTurns) =>
            weight * Math.Pow(.85, Math.Max(0, elapsedTurns));

        private static Dictionary<ContactContext, double> Collect(BattleState initial, List<BattleEvent> events, int start, TeamSide side)
        {
            var result = new Dictionary<ContactContext, double>();
            var display = initial.Clone(shareDefinitions: true);
            BattleEvent play = null;
            for (var index = start; index < events.Count; index++)
            {
                var item = events[index];
                if (item.Kind == BattleEventKind.TurnEnded) break;
                if (item.Kind == BattleEventKind.CardPlayed)
                    play = display.Team(side).FindFighter(item.SourceId) != null ? item : null;
                if (play?.Card != null && (item.RootActionId ?? item.CardId) == play.CardId && item.SourceId == play.SourceId)
                {
                    bool healing = item.Kind == BattleEventKind.HealApplied && item.HealthRestored > 0 &&
                        item.HealthRestored == item.Amount;
                    bool damage = item.Kind == BattleEventKind.DamageApplied && item.DamageOrigin == ElementalDamageOrigin.Card &&
                        !item.WasCritical && !item.WasBlocked && !item.WasEndured && !item.WasDamageImmune && item.HealthAfter > 0;
                    if (healing || damage)
                    {
                        var owner = display.Team(side).FindFighter(play.SourceId);
                        var target = display.Player.FindFighter(item.TargetId) ?? display.Opponent.FindFighter(item.TargetId);
                        if (target != null)
                        {
                            var key = new ContactContext(owner.Id, play.Card.SkillId, play.Card.VariantId,
                                play.Card.Rank, target.Id, item.EffectId, item.HitIndex, healing,
                                Context(owner, true), Context(target, false));
                            var amount = healing ? item.HealthRestored : (long)item.HealthLost + item.ShieldLost;
                            var effectiveMaximum = Math.Max(1, StatusSystem.GetEffectiveStats(target).MaxHealth);
                            if (amount > 0 && (!healing || item.HealthAfter < effectiveMaximum))
                            {
                                result.TryGetValue(key, out var total);
                                result[key] = total + (double)amount / effectiveMaximum;
                            }
                        }
                    }
                }
                BattlePlaybackState.Apply(display, item);
                if (item.Kind == BattleEventKind.ActionCompleted || item.Kind == BattleEventKind.ActionFizzled)
                    play = null;
            }
            return result;
        }

        private static string Context(FighterState fighter, bool source)
        {
            var stats = StatusSystem.GetEffectiveStats(fighter);
            var band = source
                ? (long)stats.Attack * 20 / Math.Max(1, fighter.Stats.Attack)
                : (long)stats.Defense * 20 / Math.Max(1, fighter.Stats.Defense);
            var statuses = fighter.Statuses.Instances
                .Where(status => status.RemainingDuration != 0)
                .Select(status => (status.RecipeId ?? "") + ":" + status.StackCount)
                .OrderBy(status => status, StringComparer.Ordinal);
            var elements = fighter.ElementStatuses.Instances.Select(status => status.Element)
                .Distinct().OrderBy(element => element);
            return band + "/" + string.Join(",", statuses) + "/" + string.Join(",", elements);
        }

        private readonly struct Estimate
        {
            internal readonly double Residual;
            internal readonly double Weight;
            internal readonly int LastTurn;

            internal Estimate(double residual, double weight, int lastTurn)
            {
                Residual = residual;
                Weight = weight;
                LastTurn = lastTurn;
            }
        }

        private readonly struct ContactContext : IEquatable<ContactContext>
        {
            private readonly (string Source, string Skill, string Variant, int Rank, string Target,
                string Effect, int HitIndex, bool Healing, string SourceContext, string TargetContext) _key;

            internal ContactContext(string source, string skill, string variant, int rank, string target,
                string effect, int hitIndex, bool healing, string sourceContext, string targetContext)
            {
                _key = (source, skill, variant, rank, target, effect, hitIndex, healing, sourceContext, targetContext);
            }

            internal string Source => _key.Source;
            internal string Skill => _key.Skill;
            internal int Rank => _key.Rank;
            public bool Equals(ContactContext other) => _key.Equals(other._key);
            public override bool Equals(object other) => other is ContactContext context && Equals(context);
            public override int GetHashCode() => _key.GetHashCode();
        }
    }
}
