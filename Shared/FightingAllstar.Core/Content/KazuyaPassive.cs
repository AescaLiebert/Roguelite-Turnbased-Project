using System.Collections.Generic;

namespace FightingAllstar.Core.Content
{
    /// <summary>Authoring migration; runtime behavior is owned by the generic saved passive.</summary>
    public static class KazuyaPassive
    {
        public const string CharacterId = "fighter.pre-release.kazuya-mishima";
        public const string InvincibleId = "status.kazuya.invincible";
        public const string UsedKey = "kazuya.low-health-used";
        public const string RecoveryKey = "kazuya.next-attack-heal";
        public const string ProtectionId = CharacterId + ".low-health-protection";
        public const string RecoveryId = CharacterId + ".low-health-recovery";

        public static void Upgrade(CharacterDefinition character)
        {
            if (character?.Id != CharacterId) return;
            character.Passive ??= new PassiveDefinition { Id = CharacterId + ".passive" };
            var passive = character.Passive;
            passive.Auras.RemoveAll(a => a.Id == CharacterId + ".passive.tekken-basic-stats");
            passive.Auras.Add(new PassiveAuraDefinition {
                Id = CharacterId + ".passive.tekken-basic-stats",
                Gate = new PassiveGate { Presence = PassivePresence.LivingActive },
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true,
                    IncludeReserve = false, TraitId = "trait.tekken" },
                Modifiers = new List<StatModifierDefinition> { new StatModifierDefinition {
                    Target = ModifierTarget.StatBundle, Bundle = StatBundleKind.BasicStats,
                    Operation = ModifierOperation.PercentOfBase, Amount = 2000 } } });
            passive.Reactions.RemoveAll(r => r.Id == ProtectionId || r.Id.StartsWith(ProtectionId + ".") ||
                r.Id == RecoveryId || r.Id.StartsWith(RecoveryId + "."));
            var invincible = new StatusRecipeDefinition { Id = InvincibleId, NameKey = "Invincible",
                Polarity = StatusPolarity.Buff, Behavior = StatusBehavior.Stat, DamageImmunity = true,
                DefaultDuration = 1, DurationClock = StatusDurationClock.TargetTurnEnd, SkipApplyingTurnEnd = true,
                Stacking = StatusStackingPolicy.RefreshDuration };
            foreach (var trigger in new[] { PassiveEventKind.DamageResolved, PassiveEventKind.BattleStarted,
                PassiveEventKind.TeamTurnStarted, PassiveEventKind.ReserveEntered })
            {
                var rule = new PassiveReactionDefinition {
                    Id = trigger == PassiveEventKind.DamageResolved ? ProtectionId : ProtectionId + "." + trigger,
                    ExecutionVersion = 1, Trigger = trigger, DamageTiming = PassiveDamageTiming.OnContact,
                    Gate = new PassiveGate { Presence = PassivePresence.LivingActive },
                    ActorRelation = trigger == PassiveEventKind.ReserveEntered ? PassiveRelation.Self : PassiveRelation.Any,
                    TargetRelation = trigger == PassiveEventKind.DamageResolved ? PassiveRelation.Self : PassiveRelation.Any,
                    AllowReactionOrigin = true, LimitScope = PassiveLimitScope.Battle, MaximumActivations = 1,
                    Conditions = new List<EffectConditionDefinition> {
                        new EffectConditionDefinition { Kind = EffectConditionKind.TargetHealthAtMost,
                            Subject = ConditionSubject.Owner, Threshold = 2999 },
                        Counter(UsedKey, true) },
                    Commands = new List<PassiveCommandDefinition> {
                        Set(UsedKey, 1), Set(RecoveryKey, 1),
                        new PassiveCommandDefinition { Kind = PassiveCommandKind.ExecuteEffect,
                            Effect = new CardEffectOperationDefinition { Id = ProtectionId + ".apply", Kind = CardEffectOperationKind.ApplyStatus,
                                Target = EffectTargetScope.Self, TargetQuery = OwnerQuery(), Status = new StatusApplicationRecipe {
                                    StatusRecipeId = InvincibleId, InlineRecipe = invincible.Clone(), DurationOverride = 1 } } } } };
                passive.Reactions.Add(rule);
            }
            foreach (var category in new[] { CardCategory.Attack, CardCategory.AttackDebuff })
                passive.Reactions.Add(new PassiveReactionDefinition {
                    Id = category == CardCategory.Attack ? RecoveryId : RecoveryId + ".attack-debuff",
                    ExecutionVersion = 1, Trigger = PassiveEventKind.AfterAction,
                    Gate = new PassiveGate { Presence = PassivePresence.LivingActive },
                    ActorRelation = PassiveRelation.Self, TargetRelation = PassiveRelation.Any,
                    CardOriginOnly = true, FilterCategory = true, Category = category,
                    LimitScope = PassiveLimitScope.Battle, MaximumActivations = 1,
                    Conditions = new List<EffectConditionDefinition> { Counter(RecoveryKey, false) },
                    Commands = new List<PassiveCommandDefinition> { Set(RecoveryKey, 0),
                        new PassiveCommandDefinition { Kind = PassiveCommandKind.ExecuteEffect,
                            Effect = new CardEffectOperationDefinition { Id = RecoveryId + ".heal", Kind = CardEffectOperationKind.Heal,
                                Target = EffectTargetScope.Self, TargetQuery = OwnerQuery(), Value = new EffectValueDefinition {
                                    Source = EffectValueSource.TargetMaxHealth, CoefficientBp = 3000 } } } } });
            character.PassiveId = passive.Id;
            character.ReviewNotes.RemoveAll(n => n.StartsWith("Kazuya passive:") ||
                n.StartsWith("The low-health protection and recovery each trigger"));
            character.ReviewNotes.Add("Kazuya passive: while on field, Tekken allies including Kazuya gain +20% Basic Stats. Once per battle, surviving damage below 30% HP immediately grants Invincible for one owner turn and arms a one-time 30% own Max HP heal after his next attack card (including an attacking ultimate). The ready heal persists after Invincible expires, and cannot trigger before the low-HP event. Starting or entering the field below 30% also qualifies. Invincible prevents all incoming damage, including shield loss, ultimates, Additional, True, Destructive and DOT. It does not undo a lethal hit or cleanse debuffs. Other passive clauses are preserved.");
        }

        private static TargetQueryDefinition OwnerQuery() => new TargetQueryDefinition {
            BaseScope = EffectTargetScope.Self, Anchor = TargetQueryAnchor.Owner, Limit = 1 };
        private static EffectConditionDefinition Counter(string key, bool negate) => new EffectConditionDefinition {
            Kind = EffectConditionKind.CounterAtLeast, StringValue = key, Threshold = 1, Negate = negate,
            Subject = ConditionSubject.Owner };
        private static PassiveCommandDefinition Set(string key, int value) => new PassiveCommandDefinition {
            Kind = PassiveCommandKind.SetCounter, CounterKey = key, CounterCap = 1, Amount = value };
    }
}
