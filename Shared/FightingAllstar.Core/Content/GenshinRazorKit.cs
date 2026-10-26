using System.Collections.Generic;

namespace FightingAllstar.Core.Content
{
    /// <summary>Explicit authoring migration; combat executes the saved generic kit.</summary>
    public static class GenshinRazorKit
    {
        public const string CharacterId = "fighter.pre-release.razor";
        public const string SigilId = CharacterId + ".status.electro-sigil";
        public const string WolfId = CharacterId + ".status.wolf-within";
        public const string PhysicalId = CharacterId + ".status.physical-damage";

        public static void Upgrade(CharacterDefinition character)
        {
            if (character?.Id != CharacterId) return;
            var passive = character.Passive = new PassiveDefinition { Id = CharacterId + ".passive" };
            var sigil = new StatusRecipeDefinition {
                Id = SigilId, NameKey = "Electro Sigil", Polarity = StatusPolarity.Buff,
                Behavior = StatusBehavior.Stat, DurationClock = StatusDurationClock.Permanent, DefaultDuration = 0,
                Stacking = StatusStackingPolicy.AddStacks, MaxStacks = int.MaxValue,
                Modifiers = new List<StatModifierDefinition> { new StatModifierDefinition {
                    Target = ModifierTarget.Stat, Stat = StatId.Attack, Operation = ModifierOperation.PercentOfBase, Amount = 1000 } } };
            var stack = AttackRule("electro-sigil-stack");
            stack.DamageTiming = PassiveDamageTiming.OnContact;
            stack.LimitScope = PassiveLimitScope.RootAction;
            stack.Conditions.Add(ElectroTarget());
            stack.Commands.Add(Apply(sigil));
            passive.Reactions.Add(stack);

            var gauge = AttackRule("electro-critical-gauge");
            gauge.DamageTiming = PassiveDamageTiming.OnContact;
            gauge.LimitScope = PassiveLimitScope.RootAction;
            gauge.RequireCritical = true;
            gauge.Conditions.Add(ElectroTarget());
            gauge.Commands.Add(new PassiveCommandDefinition { Kind = PassiveCommandKind.ChangePowerGauge, Amount = 1 });
            passive.Reactions.Add(gauge);

            const string consumedBinding = "razor.consumed-sigils";
            var physical = Apply(new StatusRecipeDefinition { Id = PhysicalId, NameKey = "Physical Damage +20%",
                Polarity = StatusPolarity.Buff, Behavior = StatusBehavior.Stat,
                Stacking = StatusStackingPolicy.IndependentStacks, MaxStacks = int.MaxValue,
                DefaultDuration = 4, SkipApplyingTurnEnd = true, PhysicalDamageDealtBp = 2000 });
            physical.ValueSource = PassiveValueSource.Binding;
            physical.ValueBinding = consumedBinding;
            physical.EffectBinding = PassiveEffectBindingField.StatusStackCount;
            var burst = new PassiveReactionDefinition {
                Id = CharacterId + ".ultimate-consume-sigils", ExecutionVersion = 1,
                Trigger = PassiveEventKind.BeforeAction, ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Any, CardOriginOnly = true, FilterCategory = true, Category = CardCategory.Ultimate,
                LimitScope = PassiveLimitScope.RootAction,
                Actions = new List<PassiveActionDefinition> { new PassiveActionDefinition {
                    Id = CharacterId + ".convert-own-sigils", Kind = PassiveActionKind.ForEachTarget,
                    Target = EffectTargetScope.Self, MaximumTargets = 1,
                    Children = new List<PassiveActionDefinition> { new PassiveActionDefinition {
                        Id = CharacterId + ".consume-sigils", Kind = PassiveActionKind.ConsumeStatusLayers,
                        StatusRecipeId = SigilId, Amount = int.MaxValue, RequireFullAmount = false,
                        ResultBinding = consumedBinding,
                        Children = new List<PassiveActionDefinition> { new PassiveActionDefinition {
                            Id = CharacterId + ".convert-to-physical-buffs", Kind = PassiveActionKind.Command,
                            Commands = new List<PassiveCommandDefinition> { physical } } } } } } } };
            passive.Reactions.Add(burst);
            character.PassiveId = passive.Id;

            foreach (var tier in character.UltimateTiers)
            {
                var follow = AttackRule("wolf-electro-follow-up");
                follow.DamageTiming = PassiveDamageTiming.FinalHit;
                follow.LimitScope = PassiveLimitScope.RootActionTarget;
                follow.Commands.Add(new PassiveCommandDefinition {
                    Kind = PassiveCommandKind.ExecuteEffect, ValueSource = PassiveValueSource.EventDamage,
                    EffectBinding = PassiveEffectBindingField.DamageFixedAmount, ScalingCoefficientBp = tier.Tier >= 5 ? 5000 : 3000,
                    Effect = new CardEffectOperationDefinition { Id = CharacterId + ".wolf-electro-damage",
                        Kind = CardEffectOperationKind.Damage, Target = EffectTargetScope.TriggerTarget,
                        Damage = new DamageEffectRecipe { Family = DamageFamily.Additional, DamageElement = ElementId.Electro,
                            Scaling = StatScaling.Fixed, CannotCrit = true, CannotBlock = true } } });
                var wolf = new StatusRecipeDefinition { Id = WolfId, NameKey = "Wolf Within",
                    Polarity = StatusPolarity.Buff, Behavior = StatusBehavior.Stat | StatusBehavior.Triggered,
                    DefaultDuration = 4, SkipApplyingTurnEnd = true,
                    CardDisableImmunityMask = CardCategoryMask.AllCards | CardCategoryMask.RankTwoOrThree | CardCategoryMask.CardEffects,
                    Modifiers = new List<StatModifierDefinition> { new StatModifierDefinition {
                        Target = ModifierTarget.StatBundle, Bundle = StatBundleKind.BasicStats,
                        Operation = ModifierOperation.PercentOfBase, Amount = 2500 } },
                    Reactions = new List<PassiveReactionDefinition> { follow } };
                tier.Effect = new EffectDefinition { Id = tier.Effect?.Id ?? CharacterId + ".ultimate",
                    Kind = EffectKind.ApplyStatus, Target = EffectTargetScope.Self, StatusRecipe = wolf, StatusDurationOverride = 4 };
                if (tier.Tier >= 5) tier.Effect.Sequence.Add(new CardEffectStep { Timing = CardEffectTiming.AfterAction,
                    Effect = new EffectStepDefinition { Id = CharacterId + ".ultimate-heal", Kind = EffectKind.Heal,
                        Target = EffectTargetScope.Self, HealValue = new EffectValueDefinition {
                            Source = EffectValueSource.TargetMaxHealth, CoefficientBp = 1500 } } });
            }
            character.ReviewNotes.RemoveAll(note => note.Contains("wolf form") || note.StartsWith("Razor kit:"));
            character.ReviewNotes.Add("Razor kit: attacks against an existing Electro aura grant one permanent Electro Sigil (+10% Attack) per action, with no authored stack cap. A critical hit against Electro grants one gauge per action. Ultimate consumes all Sigils and grants one independent +20% physical damage buff per Sigil consumed, each lasting four owner turns; zero Sigils grant no physical buff. Wolf Within lasts four owner turns and grants +25% Basic Stats, immunity to all card-use disables, and one Electro additional packet per target based on 30% of attack damage (50% at LV.5). LV.5 heals 15% max HP once on ultimate activation.");
        }

        private static PassiveReactionDefinition AttackRule(string suffix) => new PassiveReactionDefinition {
            Id = CharacterId + "." + suffix, ExecutionVersion = 1, Trigger = PassiveEventKind.DamageResolved,
            ActorRelation = PassiveRelation.Self, TargetRelation = PassiveRelation.Enemies, CardOriginOnly = true,
            Gate = new PassiveGate { Presence = PassivePresence.LivingActive },
            FilterDamageOrigin = true, DamageOrigin = ElementalDamageOrigin.Card };

        private static EffectConditionDefinition ElectroTarget() => new EffectConditionDefinition {
            Kind = EffectConditionKind.TargetHasElementalAura, Subject = ConditionSubject.EventTarget, StringValue = "Electro" };

        private static PassiveCommandDefinition Apply(StatusRecipeDefinition recipe) => new PassiveCommandDefinition {
            Kind = PassiveCommandKind.ExecuteEffect,
            Effect = new CardEffectOperationDefinition { Id = recipe.Id + ".apply", Kind = CardEffectOperationKind.ApplyStatus,
                Target = EffectTargetScope.Self, Status = new StatusApplicationRecipe {
                    StatusRecipeId = recipe.Id, InlineRecipe = recipe, DurationOverride = recipe.DefaultDuration } } };
    }
}
