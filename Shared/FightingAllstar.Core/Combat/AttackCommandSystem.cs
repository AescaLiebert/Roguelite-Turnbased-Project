using System;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    /// <summary>Changes only a local hit calculation. No statuses, persistent stats, extra packets or passive activations.</summary>
    public static class AttackCommandSystem
    {
        public static void ApplyAbilityCommands(EffectDefinition ability, CardEffectContext context, AttackEffectCalculation calculation)
        {
            if (ability?.Sequence == null || context == null || calculation == null) return;
            foreach (var step in ability.Sequence)
                if (step?.Timing == CardEffectTiming.BeforeDamage && step.Effect?.Kind == EffectKind.ExecuteCommand &&
                    CardEffectSystem.ConditionsPass(step.Effect.Conditions, context, context.SelectedTarget))
                    Apply(step.Effect.Command, context.EffectOwner ?? context.Actor, context.Actor, calculation);
        }

        public static bool Apply(PassiveCommandDefinition command, FighterState owner, FighterState actor, AttackEffectCalculation calculation)
        {
            if (command == null || calculation == null || !AttackCommandRules.IsSupported(command.Kind)) return false;
            var amount = command.Kind == PassiveCommandKind.GuaranteeCurrentCritical ? 1 : command.Amount;
            if (command.ValueSource == PassiveValueSource.OwnerMissingHealthPercent)
            {
                if (command.Kind != PassiveCommandKind.IncreaseCurrentCritChancePercent || owner == null || actor?.Id != owner.Id) return false;
                var maximum = Math.Max(1, StatusSystem.GetEffectiveStats(owner).MaxHealth);
                amount = (int)((long)command.Amount * (maximum - Math.Max(0, Math.Min(maximum, owner.Health))) / maximum);
            }
            else if (command.ValueSource != PassiveValueSource.Fixed) return false;
            if (amount <= 0) return false;
            switch (command.Kind)
            {
                case PassiveCommandKind.IncreaseCurrentAttackPercent:
                    calculation.Attacker.Attack = (int)Math.Min(int.MaxValue, (long)calculation.Attacker.Attack * (10000L + amount) / 10000L); break;
                case PassiveCommandKind.IncreaseCurrentCritChancePercent:
                    calculation.Attacker.CritChanceBp = (int)Math.Min(int.MaxValue, (long)calculation.Attacker.CritChanceBp + amount); break;
                case PassiveCommandKind.GuaranteeCurrentCritical:
                    calculation.Policy.GuaranteedCritical = true; break;
                case PassiveCommandKind.IncreaseCurrentDamageDealtPercent:
                    calculation.Policy.OutgoingIncreaseBp = (int)Math.Min(int.MaxValue, (long)calculation.Policy.OutgoingIncreaseBp + amount); break;
                case PassiveCommandKind.IncreaseCurrentDamageDealtByBaseStatPercent:
                    var value = Math.Max(0, actor?.Definition?.BaseStats?.Get(command.ScalingStat) ?? 0);
                    calculation.Policy.NonCriticalOutgoingIncreaseBp = (int)Math.Min(int.MaxValue,
                        (long)calculation.Policy.NonCriticalOutgoingIncreaseBp + (long)value * Math.Max(0, command.ScalingCoefficientBp) / 10000L); break;
                case PassiveCommandKind.IgnoreCurrentTargetCritDefensePercent:
                    calculation.Defender.CritDefenseBp = (int)Math.Max(0L, (long)calculation.Defender.CritDefenseBp * (10000L - Math.Min(10000, amount)) / 10000L); break;
            }
            return true;
        }
    }
}
