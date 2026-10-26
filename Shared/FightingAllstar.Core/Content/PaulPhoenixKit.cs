using System.Collections.Generic;

namespace FightingAllstar.Core.Content
{
    /// <summary>Authoring migration. The saved generic passive owns all combat behavior.</summary>
    public static class PaulPhoenixKit
    {
        public const string CharacterId = "fighter.pre-release.paul-phoenix";
        public const string DefenseId = "status.paul-phoenix.team-defense";
        public const string RepeatId = CharacterId + ".repeat-target-extra";

        public static void Upgrade(CharacterDefinition character)
        {
            if (character?.Id != CharacterId) return;
            character.Passive = new PassiveDefinition { Id = CharacterId + ".passive",
                Auras = new List<PassiveAuraDefinition> {
                    new PassiveAuraDefinition { Id = CharacterId + ".team-single-target-damage",
                        Gate = new PassiveGate { Presence = PassivePresence.LivingActive },
                        Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = false },
                        Modifiers = new List<StatModifierDefinition> { new StatModifierDefinition {
                            Target = ModifierTarget.SingleTargetDamageDealt, Operation = ModifierOperation.PercentagePoints, Amount = 5000 } } },
                    new PassiveAuraDefinition { Id = CharacterId + ".rage-art",
                        Gate = new PassiveGate { Presence = PassivePresence.LivingActive },
                        Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self, IncludeOwner = true, IncludeReserve = false },
                        Conditions = new List<EffectConditionDefinition> { new EffectConditionDefinition {
                            Kind = EffectConditionKind.TargetHealthAtMost, Subject = ConditionSubject.Owner, Threshold = 3999 } },
                        Modifiers = new List<StatModifierDefinition> { new StatModifierDefinition {
                            Target = ModifierTarget.Stat, Stat = StatId.Attack, Operation = ModifierOperation.PercentOfBase, Amount = 3000 } } } },
                Reactions = new List<PassiveReactionDefinition> { new PassiveReactionDefinition {
                    Id = RepeatId, ExecutionVersion = 1, Trigger = PassiveEventKind.DamageResolved,
                    Gate = new PassiveGate { Presence = PassivePresence.LivingActive },
                    ActorRelation = PassiveRelation.Self, TargetRelation = PassiveRelation.Enemies,
                    OwnTeamTurnOnly = true, CardOriginOnly = true, FilterDamageOrigin = true, DamageOrigin = ElementalDamageOrigin.Card,
                    DamageTiming = PassiveDamageTiming.FinalHit, LimitScope = PassiveLimitScope.RootActionTarget,
                    Conditions = new List<EffectConditionDefinition> { new EffectConditionDefinition {
                        Kind = EffectConditionKind.ActorAttackedTargetEarlierThisTurn, Subject = ConditionSubject.EventTarget } },
                    Commands = new List<PassiveCommandDefinition> {
                        new PassiveCommandDefinition { Kind = PassiveCommandKind.ExecuteEffect,
                            Effect = new CardEffectOperationDefinition { Id = CharacterId + ".repeat-damage", Kind = CardEffectOperationKind.Damage,
                                Target = EffectTargetScope.TriggerTarget, Damage = new DamageEffectRecipe {
                                    Family = DamageFamily.Additional, Scaling = StatScaling.MaxHealth, StatSource = DamageStatSource.Target,
                                    CoefficientBp = 1600, CannotCrit = true, CannotBlock = true } } },
                        new PassiveCommandDefinition { Kind = PassiveCommandKind.ExecuteEffect,
                            Effect = new CardEffectOperationDefinition { Id = CharacterId + ".repeat-heal", Kind = CardEffectOperationKind.Heal,
                                Target = EffectTargetScope.Self, Value = new EffectValueDefinition {
                                    Source = EffectValueSource.TargetMaxHealth, CoefficientBp = 1600 } } },
                        new PassiveCommandDefinition { Kind = PassiveCommandKind.ExecuteEffect,
                            Effect = new CardEffectOperationDefinition { Id = CharacterId + ".repeat-team-defense", Kind = CardEffectOperationKind.ApplyStatus,
                                Target = EffectTargetScope.AllAllies, Status = new StatusApplicationRecipe {
                                    StatusRecipeId = DefenseId, DurationOverride = 2,
                                    InlineRecipe = new StatusRecipeDefinition { Id = DefenseId, NameKey = "Defense-Related +10%",
                                        Polarity = StatusPolarity.Buff, Behavior = StatusBehavior.Stat, DefaultDuration = 2,
                                        SkipApplyingTurnEnd = true, Stacking = StatusStackingPolicy.RefreshDuration,
                                        Modifiers = new List<StatModifierDefinition> { new StatModifierDefinition {
                                            Target = ModifierTarget.StatBundle, Bundle = StatBundleKind.DefenseRelated,
                                            Operation = ModifierOperation.PercentOfBase, Amount = 1000 } } } } } } } } } };
            character.PassiveId = character.Passive.Id;
            character.ReviewNotes.RemoveAll(n => n.Contains("repeat-target condition") || n.StartsWith("Paul kit:"));
            character.ReviewNotes.Add("Paul kit: on-field aura grants the team +50% single-target card damage. Each repeated successful attack against the same enemy during the same turn triggers the whole package once per action/target: Additional damage equal to 16% enemy Max HP, healing equal to 16% Paul's Max HP, and +10% Defense-related stats for the active team for two owner turns. Rage Art continuously grants +30% base Attack strictly below 40% HP; healing to 40% or above removes it.");
        }
    }
}
