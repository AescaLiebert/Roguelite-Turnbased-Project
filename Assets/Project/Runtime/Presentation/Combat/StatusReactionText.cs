using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Presentation.Combat
{
    /// <summary>Player-facing summaries of reactions granted by a status.</summary>
    public static class StatusReactionText
    {
        public static IEnumerable<string> Describe(StatusRecipeDefinition recipe)
        {
            foreach (var text in DescribeAttackFollowUps(recipe)) yield return text;
            if (recipe?.Reactions == null) yield break;
            foreach (var rule in recipe.Reactions)
            {
                if (rule == null || rule.Trigger != PassiveEventKind.DamageResolved || rule.ActorRelation != PassiveRelation.Enemies ||
                    rule.TargetRelation != PassiveRelation.Self || rule.RequireCritical || rule.RequireBlocked ||
                    rule.FilterCategory || rule.FilterDamageFamily || rule.OwnTeamTurnOnly) continue;
                var women = rule.Conditions.Any(c => c.Logic == ConditionLogic.Leaf && !c.Negate &&
                    c.Kind == EffectConditionKind.TargetTraitIs && c.Subject == ConditionSubject.Actor && c.StringValue == "trait.women");
                // Complex programs retain their authored skill wording; do not claim an unconditional response.
                if (rule.Conditions.Any(c => c.Logic != ConditionLogic.Leaf || c.Negate || c.Kind != EffectConditionKind.Always &&
                    !(women && c.Kind == EffectConditionKind.TargetTraitIs && c.StringValue == "trait.women"))) continue;
                foreach (var command in rule.Commands)
                {
                    var operation = command.Effect;
                    if (command.Kind != PassiveCommandKind.ExecuteEffect || operation?.Kind != CardEffectOperationKind.ApplyStatus ||
                        operation.Target != EffectTargetScope.TriggerActor || operation.TargetQuery != null) continue;
                    var status = operation.Status;
                    var id = status?.InlineRecipe?.Id ?? status?.StatusRecipeId;
                    if (string.IsNullOrEmpty(id)) continue;
                    var name = status.InlineRecipe?.NameKey;
                    if (string.IsNullOrWhiteSpace(name)) name = StatusLibrary.GetDisplayName(id, status.InlineRecipe?.Polarity ?? StatusPolarity.Debuff);
                    var potency = status.PotencySource == StatusPotencySource.Authored && status.PotencyBp != 0
                        ? " (" + (status.PotencyBp / 100d).ToString("0.##") + "%)" : "";
                    var duration = status.DurationOverride > 0 ? status.DurationOverride : status.InlineRecipe?.DefaultDuration ?? 0;
                    yield return "While active, when attacked" + (women ? " by an enemy with the Women trait" : "") +
                        (rule.ExcludeUltimate ? " (except Ultimate attacks)" : "") + ", applies " + name + potency + " to the attacker" + (duration > 0 ? " for " + duration + " turns." : ".");
                }
            }
        }

        public static IEnumerable<string> DescribeAttackFollowUps(StatusRecipeDefinition recipe)
        {
            if (recipe?.Reactions == null) yield break;
            foreach (var rule in recipe.Reactions)
            {
                if (rule == null || rule.Trigger != PassiveEventKind.DamageResolved || !rule.CardOriginOnly ||
                    rule.ActorRelation != PassiveRelation.Self || rule.TargetRelation != PassiveRelation.Enemies ||
                    rule.LimitScope != PassiveLimitScope.RootActionTarget || rule.RequireCritical || rule.RequireBlocked ||
                    rule.FilterCategory || rule.FilterDamageFamily || rule.OwnTeamTurnOnly ||
                    rule.Conditions.Any(c => c == null || c.Negate || c.Logic != ConditionLogic.Leaf || c.Kind != EffectConditionKind.Always)) continue;

                foreach (var command in rule.Commands)
                {
                    var effect = command?.Effect;
                    if (command?.Kind != PassiveCommandKind.ExecuteEffect || command.ValueSource != PassiveValueSource.EventDamage ||
                        command.EffectBinding != PassiveEffectBindingField.DamageFixedAmount ||
                        effect?.Kind != CardEffectOperationKind.Damage || effect.Damage?.Family != DamageFamily.Additional ||
                        effect.Target != EffectTargetScope.TriggerTarget || effect.TargetQuery != null) continue;

                    var percent = Math.Max(0, command.Amount) * (decimal)Math.Max(0, command.ScalingCoefficientBp) / 100m;
                    var element = effect.Damage.DamageElement == ElementId.None ? "" : effect.Damage.DamageElement + " ";
                    yield return "Attacks deal additional " + element + "damage equal to " + percent.ToString("0.##") +
                        "% of damage dealt to each enemy hit.";
                }
            }
        }
    }
}
