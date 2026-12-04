using System.Collections.Generic;

namespace FightingAllstar.Core.Content
{
    /// <summary>Authoring migration; combat executes the saved generic passive.</summary>
    public static class HeihachiPassive
    {
        public const string CharacterId = "fighter.pre-release.heihachi-mishima";
        public const string TriggerId = CharacterId + ".shock-critical";
        public const string CounterKey = "critical-stacks";

        public static void Upgrade(CharacterDefinition character)
        {
            if (character?.Id != CharacterId) return;
            character.Passive ??= new PassiveDefinition { Id = CharacterId + ".passive" };
            var passive = character.Passive;
            passive.Reactions.RemoveAll(r => r.Id == TriggerId || r.Id == CharacterId + ".shock-crit-stack" ||
                r.Id == CharacterId + ".shock-crit-bonus" || r.Id == CharacterId + ".shock-crit-cleanse");
            passive.Auras.RemoveAll(a => a.Id == CharacterId + ".passive.critical-growth");
            passive.Auras.Add(new PassiveAuraDefinition {
                Id = CharacterId + ".passive.critical-growth", Gate = new PassiveGate { Presence = PassivePresence.LivingActive },
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self, IncludeOwner = true, IncludeReserve = false },
                Scaling = PassiveScaling.OwnerCounter, ScalingKey = CounterKey, MaximumUnits = 8,
                Modifiers = new List<StatModifierDefinition> {
                    new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = StatId.CritChance,
                        Operation = ModifierOperation.PercentagePoints, Amount = 700 },
                    new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = StatId.CritDamage,
                        Operation = ModifierOperation.PercentagePoints, Amount = 700 } } });
            passive.Reactions.Insert(0, new PassiveReactionDefinition {
                Id = TriggerId, ExecutionVersion = 1, Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.OnContact, Gate = new PassiveGate { Presence = PassivePresence.LivingActive },
                ActorRelation = PassiveRelation.Self, TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true, RequireCritical = true, FilterDamageOrigin = true, DamageOrigin = ElementalDamageOrigin.Card,
                LimitScope = PassiveLimitScope.RootActionTarget, MaximumActivations = 1,
                Conditions = new List<EffectConditionDefinition> { new EffectConditionDefinition {
                    Kind = EffectConditionKind.TargetHasStatusTag, Subject = ConditionSubject.EventTarget, Tag = CombatTags.Shock } },
                Commands = new List<PassiveCommandDefinition> {
                    new PassiveCommandDefinition { Kind = PassiveCommandKind.ExecuteEffect,
                        Effect = new CardEffectOperationDefinition { Id = TriggerId + ".dot-damage", Kind = CardEffectOperationKind.Damage,
                            Target = EffectTargetScope.TriggerTarget, Damage = new DamageEffectRecipe {
                                Family = DamageFamily.DamageOverTime, DotType = DotType.Shock, Scaling = StatScaling.Attack, StatSource = DamageStatSource.EffectOwner,
                                CoefficientBp = 5000, CannotCrit = true, CannotBlock = true } } },
                    new PassiveCommandDefinition { Kind = PassiveCommandKind.ExecuteEffect,
                        Effect = new CardEffectOperationDefinition { Id = TriggerId + ".remove-shock", Kind = CardEffectOperationKind.RemoveStatus,
                            Target = EffectTargetScope.TriggerTarget, RemovePolarity = StatusPolarity.Debuff,
                            RemoveTag = CombatTags.Shock, RemoveAll = true } },
                    new PassiveCommandDefinition { Kind = PassiveCommandKind.IncrementCounter,
                        CounterKey = CounterKey, CounterCap = 8, Amount = 1 } } });
            character.PassiveId = passive.Id;
            character.ReviewNotes.RemoveAll(n => n.StartsWith("Critical hits against Shocked targets grant") || n.StartsWith("Heihachi passive:"));
            character.ReviewNotes.Add("Heihachi passive: a successful critical card hit against an enemy already bearing Shock resolves one complete package per action/target: immediate DOT-family damage equal to 50% of Heihachi's current Attack, removal of all Shock-tagged debuffs from every source on that enemy, then +7 percentage points Crit Chance and Crit Damage. Eight permanent passive growth stacks cap both bonuses at +56%; the damage/removal still work at the cap. Other debuffs are retained. Skill and ultimate criticals qualify; passive/generated DOT packets cannot recursively trigger the rule. Other passive clauses are preserved.");
        }
    }
}
