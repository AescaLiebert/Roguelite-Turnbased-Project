using System;

namespace FightingAllstar.Core.Combat
{
    public static class PowerGaugeRules
    {
        public const int MaxUltimateGaugeCost = 10;

        public static int GetUltimateCost(FighterState fighter)
        {
            var cost = CardRules.UltimateGaugeCost;
            var policies = fighter?.Definition?.Passive?.Policies;
            if (policies == null || policies.Count == 0) return cost;
            var hasPolicy = false;
            foreach (var policy in policies)
            {
                if (policy == null || policy.Kind != Content.CombatPolicyKind.UltimateGaugeCost) continue;
                if (policy.UltimateGaugeCost >= 1 && policy.UltimateGaugeCost <= MaxUltimateGaugeCost)
                {
                    cost = hasPolicy ? Math.Min(cost, policy.UltimateGaugeCost) : policy.UltimateGaugeCost;
                    hasPolicy = true;
                }
            }
            return cost;
        }

        /// <summary>Current whole gauge points across both living, on-field teams; reserves do not contribute.</summary>
        public static int HighestActiveGauge(BattleState state)
        {
            if (state == null) return 0;
            var highest = 0;
            foreach (var team in new[] { state.Player, state.Opponent })
                foreach (var fighter in team.Fighters)
                    if (fighter != null && fighter.IsAlive && fighter.Health > 0 && !fighter.IsReserve)
                        highest = Math.Max(highest, Math.Min(GetUltimateCost(fighter), fighter.PowerGauge));
            return highest;
        }

        public static int GainRateBp(FighterState fighter)
        {
            long rate = 10000 + (fighter?.FieldPowerGaugeGainBp ?? 0);
            if (fighter?.PassiveContributions != null) foreach (var c in fighter.PassiveContributions)
                if (c?.Modifier?.ResolvedTarget == Content.ModifierTarget.PowerGaugeGainRate)
                    rate += c.Modifier.Amount;
            if (fighter?.Statuses?.Instances != null) foreach (var status in fighter.Statuses.Instances)
                rate += status?.Recipe?.PowerGaugeGainBp ?? 0;
            return (int)Math.Max(0, Math.Min(int.MaxValue, rate));
        }

        public static int GainForAction(FighterState fighter)
        {
            var maxGauge = GetUltimateCost(fighter);
            if (fighter == null || fighter.PowerGaugeDisabled || fighter.PowerGauge >= maxGauge)
            {
                if (fighter != null) fighter.PowerGaugeRemainderBp = 0;
                return 0;
            }
            if (StatusSystem.IsPowerGaugeGainBlocked(fighter)) return 0;
            var amount = (long)Math.Max(0, fighter.PowerGaugeRemainderBp) + GainRateBp(fighter);
            var previous = fighter.PowerGauge;
            fighter.PowerGauge = (int)Math.Min(maxGauge, fighter.PowerGauge + amount / 10000);
            fighter.PowerGaugeRemainderBp = fighter.PowerGauge >= maxGauge ? 0 : (int)(amount % 10000);
            return fighter.PowerGauge - previous;
        }

        public static void SpendUltimate(FighterState fighter)
        {
            fighter.PowerGauge = 0;
            fighter.PowerGaugeRemainderBp = 0;
        }
    }
}
