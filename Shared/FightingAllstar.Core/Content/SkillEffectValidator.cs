using System;
using System.Collections.Generic;

namespace FightingAllstar.Core.Content
{
    /// <summary>Context validation for canonical native skill/ultimate payloads.</summary>
    public static class SkillEffectValidator
    {
        public static List<string> Validate(CharacterDefinition character)
        {
            var errors = new List<string>();
            if (character == null) { errors.Add("Missing character."); return errors; }
            void Conditions(IEnumerable<EffectConditionDefinition> list, string path, bool outcomes, int depth = 0,
                PassiveEventKind? trigger = null, bool selection = false)
            {
                if (depth > 32) { errors.Add(path + ": condition depth exceeds 32."); return; }
                foreach (var c in list ?? new List<EffectConditionDefinition>())
                {
                    if (c == null) continue;
                    if (!Enum.IsDefined(typeof(ConditionLogic), c.Logic) || !Enum.IsDefined(typeof(ConditionSubject), c.Subject) ||
                        !Enum.IsDefined(typeof(EffectConditionKind), c.Kind)) errors.Add(path + ": invalid condition.");
                    if (c.Logic == ConditionLogic.Not && c.Children.Count != 1) errors.Add(path + ": Not requires one child.");
                    if (c.Logic != ConditionLogic.Leaf && c.Children.Count == 0) errors.Add(path + ": condition group requires children.");
                    if (c.Logic == ConditionLogic.Leaf)
                    {
                        if ((c.Kind == EffectConditionKind.TargetHasElementalAura ||
                             c.Kind == EffectConditionKind.TeamElementalAuraCountAtLeast ||
                             c.Kind == EffectConditionKind.AllEnemiesHaveElementalAura) &&
                            (!Enum.TryParse<ElementId>(c.StringValue, true, out var aura) || aura < ElementId.Pyro || aura > ElementId.Dendro))
                            errors.Add(path + ": choose an applicable elemental aura.");
                        if (selection && c.Subject != ConditionSubject.Owner && c.Subject != ConditionSubject.Actor &&
                            (c.Kind.ToString().StartsWith("Target", StringComparison.Ordinal) ||
                             c.Kind == EffectConditionKind.ActorHasAttributeAdvantage || c.Kind == EffectConditionKind.ActorHasAttributeDisadvantage))
                            errors.Add(path + ": selection rules require owner/actor or roster conditions, before a target is chosen.");
                        if (!outcomes && (c.Kind == EffectConditionKind.WasCritical || c.Kind == EffectConditionKind.WasBlocked ||
                            c.Kind == EffectConditionKind.ActionHitAttributeAdvantage))
                            errors.Add(path + ": hit outcomes are unavailable before primary damage resolves.");
                        if (c.Kind == EffectConditionKind.ActorAttackedTargetEarlierThisTurn &&
                            trigger != PassiveEventKind.DamageResolved && trigger != PassiveEventKind.BeforeDamage && !outcomes)
                            errors.Add(path + ": repeated-target history requires an attack action context.");
                        var resourcePredicate = c.Kind == EffectConditionKind.ResourceEnteredAtLeast || c.Kind == EffectConditionKind.ResourceExitedBelow;
                        var removalPredicate = c.Kind == EffectConditionKind.RemovedLayersAtLeast || c.Kind == EffectConditionKind.RemovedStatusFromEffectOwner;
                        if (c.Kind == EffectConditionKind.ActionHitAttributeAdvantage && trigger.HasValue)
                            errors.Add(path + ": action-hit outcomes belong to card sequences, not passive event conditions.");
                        if (resourcePredicate && trigger != PassiveEventKind.ResourceChanged || removalPredicate && trigger != PassiveEventKind.StatusRemoved ||
                            c.Kind == EffectConditionKind.BindingValueAtLeast)
                            errors.Add(path + ": this predicate requires its matching event/action-program context.");
                    }
                    Conditions(c.Children, path, outcomes, depth + 1, trigger, selection);
                }
            }
            void Status(StatusRecipeDefinition recipe, string path, int depth)
            {
                if (recipe == null) return;
                if (depth > 16) { errors.Add(path + ": status reaction nesting exceeds 16."); return; }
                foreach (var modifier in recipe.Modifiers ?? new List<StatModifierDefinition>())
                    if (modifier != null && (modifier.MissingHealthStepBp < 0 || modifier.MissingHealthStepBp > 10000 ||
                        modifier.MissingHealthStepBp > 0 &&
                            !(modifier.ResolvedTarget == ModifierTarget.Stat && modifier.ResolvedStat != StatId.MaxHealth ||
                              modifier.ResolvedTarget == ModifierTarget.DamageTaken ||
                              modifier.ResolvedTarget == ModifierTarget.NormalDamageReduction)))
                        errors.Add(path + ": missing-HP scaling requires a stat other than MaxHP (or DamageTaken/NormalDamageReduction) and a step of 1–10000 bp (or zero for constant).");
                errors.AddRange(PassiveRuleValidator.Validate(new PassiveDefinition { Id = path, Reactions = recipe.Reactions }));
                foreach (var child in recipe.StanceChildren) if (child != null) Status(child.ToRecipe(), path + "/" + child.Id, depth + 1);
                foreach (var reaction in recipe.Reactions ?? new List<PassiveReactionDefinition>())
                {
                    if (reaction == null) continue;
                    Conditions(reaction.Conditions, path + "/" + reaction.Id, reaction.Trigger == PassiveEventKind.DamageResolved, trigger: reaction.Trigger);
                    foreach (var command in reaction.Commands ?? new List<PassiveCommandDefinition>())
                        Status(command?.Effect?.Status?.InlineRecipe, path + "/" + reaction.Id, depth + 1);
                }
            }
            void Operation(EffectOperationDefinition op, string path, bool outcomes, bool root)
            {
                if (op == null) return;
                Conditions(op.Conditions, path, outcomes);
                if (op.Kind == EffectKind.ExecuteCommand)
                {
                    if (root || op.Command == null || !AttackCommandRules.IsSupported(op.Command.Kind) ||
                        op.Command.Amount < 0 ||
                        op.Command.ValueSource != PassiveValueSource.Fixed &&
                            op.Command.ValueSource != PassiveValueSource.OwnerMissingHealthPercent &&
                            op.Command.ValueSource != PassiveValueSource.OwnerCounter &&
                            op.Command.ValueSource != PassiveValueSource.OwnerStatusStacks ||
                        op.Command.ValueSource == PassiveValueSource.OwnerMissingHealthPercent &&
                            op.Command.Kind != PassiveCommandKind.IncreaseCurrentCritChancePercent ||
                        (op.Command.ValueSource == PassiveValueSource.OwnerCounter || op.Command.ValueSource == PassiveValueSource.OwnerStatusStacks) &&
                            op.Command.Kind != PassiveCommandKind.IncreaseCurrentDamageDealtPercent)
                        errors.Add(path + ": a sequence calculation command must be a supported local-hit modifier with a valid amount/value source.");
                }
                else if (op.Command != null) errors.Add(path + ": a command payload requires the ExecuteCommand action.");
                if (op.Spread != null)
                {
                    if (op.Spread.IsConfigured && (!root || op.Kind != EffectKind.Damage || op.Target != EffectTargetScope.SelectedEnemy && op.Target != EffectTargetScope.AllEnemies))
                        errors.Add(path + ": Spread belongs to a primary enemy-targeting damage action.");
                    if (!Enum.IsDefined(typeof(SpreadTiming), op.Spread.Timing) || op.Spread.RatioBp < 0)
                        errors.Add(path + ": invalid Spread timing or ratio.");
                }
                if (op.DamageRecipe != null)
                {
                    var d = op.DamageRecipe;
                    if (root || op.Kind != EffectKind.Damage) errors.Add(path + ": a packet recipe belongs to a sequence damage operation.");
                    if (d.CoefficientBp < 0 || d.FixedAmount < 0 || d.KeywordFactorBp < 0 ||
                        !Enum.IsDefined(typeof(DamageFamily), d.Family) || !Enum.IsDefined(typeof(DamageStatSource), d.StatSource) ||
                        !Enum.IsDefined(typeof(StatScaling), d.Scaling) || !Enum.IsDefined(typeof(StatId), d.ScalingStat) ||
                        !Enum.IsDefined(typeof(ElementId), d.DamageElement)) errors.Add(path + ": invalid damage packet.");
                }
                Status(op.StatusRecipe, path, 0);
                if (op.Kind == EffectKind.TransferStats)
                    errors.AddRange(EffectRecipeValidator.ValidateStatTransfer(op.StatTransfer).ConvertAll(error => path + ": " + error));
                else if (EffectRecipeValidator.IsStatTransferConfigured(op.StatTransfer))
                    errors.Add(path + ": a stat-transfer recipe requires the TransferStats action.");
                if (op.Kind == EffectKind.GrantRevive)
                {
                    if (op.ReviveRecipe == null) errors.Add(path + ": GrantRevive requires a revive recipe.");
                    else errors.AddRange(op.ReviveRecipe.Validate().ConvertAll(error => path + ": " + error));
                    if (op.StatusApplyChanceBp < 0 || op.StatusApplyChanceBp > 10000)
                        errors.Add(path + ": invalid revive proc chance.");
                }
                else if (op.ReviveRecipe != null && op.ReviveRecipe.IsConfigured)
                    errors.Add(path + ": a revive recipe requires the GrantRevive action.");
            }
            void Effect(EffectDefinition effect, string path)
            {
                if (effect == null) return;
                Operation(effect, path, false, true);
                foreach (var rule in effect.TargetingRules ?? new List<CardTargetingRuleDefinition>())
                {
                    if (rule == null || !Enum.IsDefined(typeof(CardTargetingRuleKind), rule.Kind))
                        errors.Add(path + ": invalid conditional targeting rule.");
                    else Conditions(rule.Conditions, path + "/targeting/" + rule.Id, false, selection: true);
                }
                foreach (var step in effect.Sequence ?? new List<CardEffectStep>())
                    if (step?.Effect != null)
                    {
                        if (!Enum.IsDefined(typeof(CardEffectTiming), step.Timing) ||
                            (step.Timing == CardEffectTiming.BeforeDamage) != (step.Effect.Kind == EffectKind.ExecuteCommand))
                            errors.Add(path + ": calculation commands run only BeforeDamage; other sequence effects use action timings.");
                        if (step.Effect.Kind == EffectKind.ExecuteCommand && !string.IsNullOrEmpty(step.BatchId))
                            errors.Add(path + ": a calculation command cannot use a random effect batch.");
                        Operation(step.Effect, path + "/" + step.Effect.Id,
                            step.Timing == CardEffectTiming.AfterDamage || step.Timing == CardEffectTiming.AfterAction, false);
                    }
            }
            foreach (var skill in character.Skills ?? new List<SkillDefinition>())
            {
                if (skill == null) continue;
                foreach (var rank in skill.Ranks ?? new List<SkillRankDefinition>()) if (rank != null) Effect(rank.Effect, skill.Id + "/rank" + rank.Rank);
                foreach (var variant in skill.Variants ?? new List<AbilityVariantDefinition>()) if (variant != null) foreach (var rank in variant.Ranks) if (rank != null) Effect(rank.Effect, variant.Id + "/rank" + rank.Rank);
            }
            foreach (var tier in character.UltimateTiers ?? new List<UltimateTierDefinition>()) if (tier != null) Effect(tier.Effect, character.Id + "/ultimate" + tier.Tier);
            return errors;
        }
    }
}
