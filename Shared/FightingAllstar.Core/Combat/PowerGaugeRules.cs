using System;

namespace FightingAllstar.Core.Combat
{
    public static class PowerGaugeRules
    {
        /// <summary>Current whole gauge points across both living, on-field teams; reserves do not contribute.</summary>
        public static int HighestActiveGauge(BattleState state)
        {
            if (state == null) return 0;
            var highest = 0;
            foreach (var team in new[] { state.Player, state.Opponent })
                foreach (var fighter in team.Fighters)
                    if (fighter != null && fighter.IsAlive && fighter.Health > 0 && !fighter.IsReserve)
                        highest = Math.Max(highest, Math.Min(CardRules.UltimateGaugeCost, fighter.PowerGauge));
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
            if (fighter == null || fighter.PowerGaugeDisabled || fighter.PowerGauge >= CardRules.UltimateGaugeCost)
            {
                if (fighter != null) fighter.PowerGaugeRemainderBp = 0;
                return 0;
            }
            var amount = (long)Math.Max(0, fighter.PowerGaugeRemainderBp) + GainRateBp(fighter);
            var previous = fighter.PowerGauge;
            fighter.PowerGauge = (int)Math.Min(CardRules.UltimateGaugeCost, fighter.PowerGauge + amount / 10000);
            fighter.PowerGaugeRemainderBp = fighter.PowerGauge >= CardRules.UltimateGaugeCost ? 0 : (int)(amount % 10000);
            return fighter.PowerGauge - previous;
        }

        public static void SpendUltimate(FighterState fighter)
        {
            fighter.PowerGauge = 0;
            fighter.PowerGaugeRemainderBp = 0;
        }
    }
}
