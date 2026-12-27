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
            var statScaled = command.Kind == PassiveCommandKind.IncreaseCurrentDamageDealtByBaseStatPercent ||
                command.Kind == PassiveCommandKind.IncreaseCurrentDamageDealtByEffectiveStatPercent;
            var noAmountRequired = command.Kind == PassiveCommandKind.GuaranteeCurrentCritical ||
                command.Kind == PassiveCommandKind.PreventCurrentBlock ||
                command.Kind == PassiveCommandKind.ApplyCurrentDamageProfile ||
                statScaled;
            var amount = noAmountRequired ? 1 : command.Amount;
            if (command.ValueSource == PassiveValueSource.OwnerMissingHealthPercent)
            {
                if (command.Kind != PassiveCommandKind.IncreaseCurrentCritChancePercent || owner == null || actor?.Id != owner.Id) return false;
                var maximum = Math.Max(1, StatusSystem.GetEffectiveStats(owner).MaxHealth);
                amount = (int)((long)command.Amount * (maximum - Math.Max(0, Math.Min(maximum, owner.Health))) / maximum);
            }
            else if (command.ValueSource == PassiveValueSource.OwnerCounter)
            {
                if (command.Kind != PassiveCommandKind.IncreaseCurrentDamageDealtPercent || owner == null) return false;
                var key = !string.IsNullOrWhiteSpace(command.ValueBinding) ? command.ValueBinding : command.CounterKey;
                var stacks = CharacterPassiveRuntime.Counter(owner, key);
                amount = (int)Math.Min(int.MaxValue, (long)command.Amount * Math.Max(0, stacks));
            }
            else if (command.ValueSource == PassiveValueSource.OwnerStatusStacks)
            {
                if (command.Kind != PassiveCommandKind.IncreaseCurrentDamageDealtPercent || owner == null) return false;
                var recipeId = !string.IsNullOrWhiteSpace(command.ValueBinding) ? command.ValueBinding : command.CounterKey;
                var stacks = string.IsNullOrWhiteSpace(recipeId) ? 0 : StatusSystem.Count(owner, recipeId: recipeId);
                amount = (int)Math.Min(int.MaxValue, (long)command.Amount * Math.Max(0, stacks));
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
                case PassiveCommandKind.PreventCurrentBlock:
                    calculation.Policy.CannotBlock = true; break;
                case PassiveCommandKind.IncreaseCurrentDefenderBasicStatsPercent:
                    calculation.Defender.Attack = (int)Math.Min(int.MaxValue, (long)calculation.Defender.Attack * (10000L + amount) / 10000L);
                    calculation.Defender.Defense = (int)Math.Min(int.MaxValue, (long)calculation.Defender.Defense * (10000L + amount) / 10000L);
                    calculation.Defender.MaxHealth = (int)Math.Min(int.MaxValue, (long)calculation.Defender.MaxHealth * (10000L + amount) / 10000L);
                    break;
                case PassiveCommandKind.ApplyCurrentDamageProfile:
                    if (command.DamageProfile == null) return false;
                    if (command.DamageProfile.ExplicitTrueDamage)
                        calculation.Policy.Family = DamageFamily.True;
                    CombatPolicySystem.ApplyProfile(calculation.Policy, command.DamageProfile);
                    break;
                case PassiveCommandKind.IncreaseCurrentDamageDealtPercent:
                    calculation.Policy.OutgoingIncreaseBp = (int)Math.Min(int.MaxValue, (long)calculation.Policy.OutgoingIncreaseBp + amount); break;
                case PassiveCommandKind.IncreaseCurrentDamageDealtByBaseStatPercent:
                    var value = Math.Max(0, actor?.Definition?.BaseStats?.Get(command.ScalingStat) ?? 0);
                    calculation.Policy.NonCriticalOutgoingIncreaseBp = (int)Math.Min(int.MaxValue,
                        (long)calculation.Policy.NonCriticalOutgoingIncreaseBp + (long)value * Math.Max(0, command.ScalingCoefficientBp) / 10000L); break;
                case PassiveCommandKind.IncreaseCurrentDamageDealtByEffectiveStatPercent:
                    var effectiveValue = Math.Max(0, calculation.Attacker.Get(command.ScalingStat));
                    calculation.Policy.OutgoingIncreaseBp = (int)Math.Min(int.MaxValue,
                        (long)calculation.Policy.OutgoingIncreaseBp + (long)effectiveValue * Math.Max(0, command.ScalingCoefficientBp) / 10000L); break;
                case PassiveCommandKind.IgnoreCurrentTargetCritDefensePercent:
                    calculation.Defender.CritDefenseBp = (int)Math.Max(0L, (long)calculation.Defender.CritDefenseBp * (10000L - Math.Min(10000, amount)) / 10000L); break;
            }
            return true;
        }
    }
}
