using System;
using System.Collections.Generic;

namespace FightingAllstar.Core.Content
{
    [Serializable]
    public sealed class EffectDatabaseDefinition
    {
        public int SchemaVersion = 1;
        public string ContentVersion;
        public List<StatusRecipeDefinition> StatusRecipes = new List<StatusRecipeDefinition>();
        public List<AttackEffectRecipeDefinition> AttackEffectRecipes = new List<AttackEffectRecipeDefinition>();
        public List<CardEffectRecipeDefinition> CardEffectRecipes = new List<CardEffectRecipeDefinition>();
        public EffectDatabaseDefinition Clone()
        {
            var copy = new EffectDatabaseDefinition { SchemaVersion = SchemaVersion, ContentVersion = ContentVersion };
            foreach (var item in StatusRecipes) copy.StatusRecipes.Add(item.Clone());
            foreach (var item in AttackEffectRecipes) copy.AttackEffectRecipes.Add(item.Clone());
            foreach (var item in CardEffectRecipes) copy.CardEffectRecipes.Add(item.Clone());
            return copy;
        }
    }

    [Flags]
    public enum StatusBehavior
    {
        None = 0,
        Stat = 1 << 0,
        DamageOverTime = 1 << 1,
        Disable = 1 << 2,
        Stance = 1 << 3,
        Triggered = 1 << 4,
        PreventsRecovery = 1 << 5,
        Heal = 1 << 6,
        Taunt = 1 << 7,
        Barrier = 1 << 8
    }

    public enum StatusStackingPolicy
    {
        RefreshStronger,
        RefreshDuration,
        IndependentStacks,
        AddStacks,
        ReplaceAlways,
        IgnoreExisting
    }

    public enum StatusIdentityScope { Recipe, RecipeAndSource }
    public enum StatusDurationClock { TargetTurnStart, TargetTurnEnd, SourceTurnEnd, ActionEnd, Permanent }
    public enum StatusTickTiming { None, TargetTurnStart, TargetTurnEnd, WhenTargetTakesDamage, OnExpire }
    public enum StatusSnapshotScaling { Fixed, TriggeringHealthDamage, SourceAttack, TargetMaxHealth }
    public enum StatusHealScaling { Fixed, SourceAttack, TargetMaxHealth, TurnStartRecovery, TargetMissingHealth, SourceMaxHealth }
    public enum StatusBreakRule { None, OnDamageTaken, OnCardUsed, OnSourceDefeated }
    public enum BarrierSourceStat { Attack, Defense, MaxHealth, ResolvedDamage }
    public enum BarrierDurationPolicy { Refresh, Replace }
    public enum BarrierAmountPolicy { Replace, Accumulate }

    [Flags]
    public enum CardCategoryMask
    {
        None = 0,
        Attack = 1 << 0,
        Debuff = 1 << 1,
        Buff = 1 << 2,
        Recovery = 1 << 3,
        Stance = 1 << 4,
        Ultimate = 1 << 5,
        RankTwoOrThree = 1 << 6,
        CardEffects = 1 << 7,
        ReceiveBlueBuffs = 1 << 8,
        ReceiveStances = 1 << 9,
        GainPowerGauge = 1 << 10,
        GainDebuffImmunity = 1 << 11,
        GainAdditionalDamageImmunity = 1 << 12,
        GainFatalDamageProtection = 1 << 13,
        CardEffectsExceptStanceAndRecovery = 1 << 14,
        CounterAndFollowUp = 1 << 15,
        AllCards = Attack | Debuff | Buff | Recovery | Stance | Ultimate
    }

    public enum CardCategory { Attack, Debuff, Buff, Recovery, Stance, AttackDebuff, Ultimate }
    public enum EffectTargetScope { Self, SelectedEnemy, SelectedAlly, AllEnemies, AllAllies, TriggerActor, TriggerTarget, StatusOwner, OperationTarget }
    public enum CardEffectOperationKind { Damage, ApplyStatus, RemoveStatus, Cleanse, Heal, ChangePowerGauge, RemoveCard, ModifyCardRank, TransferStats, Summon, ReduceCurrentDamage, ApplyField, ApplyElementalAura, CastAbility, GrantRevive }
    public enum CastAbilityMode { OwnSkill, OwnUltimate, TargetAllyRandomAbility }
    public enum CardEffectWindow { BeforeAction, Damaging, Damage, AfterDamage, AfterAction }
    public enum EffectConditionKind
    {
        Always,
        SourceHasStatusTag,
        TargetHasStatusTag,
        TargetHasBuff,
        TargetHasDebuff,
        TargetHasRecipe,
        TargetHasRecipeFromEffectOwner,
        ActorIsEffectOwner,
        ActorIsAllyOfEffectOwner,
        ActorIsEnemyOfEffectOwner,
        TargetAttributeIs,
        WasCritical,
        WasBlocked,
        SourceGaugeAtLeast,
        TargetGaugeAtLeast,
        SourceHealthAtMost,
        TargetHealthAtMost,
        CounterAtLeast, TargetTraitIs, TargetSeriesIs, RosterCountAtLeast, TargetIsAlive,
        ActorWasNotDamagedSincePreviousTurnStart,
        ActorWasDamagedDuringPreviousEnemyTurn,
        ActorWasNotDamagedDuringPreviousEnemyTurn,
        TargetIsLowestHealthEnemy,
        ActorHasAttributeAdvantage,
        ActorHasAttributeDisadvantage,
        ResourceEnteredAtLeast, ResourceExitedBelow, RemovedLayersAtLeast, BindingValueAtLeast,
        OwnerCardsPlayedThisTurnAtLeast, OwnerCardsPlayedPreviousTurnAtLeast, OwnerLevelAtLeast,
        OwnerTierAtLeast, CardRankAtLeast, RemovedStatusFromEffectOwner,
        ActionHitAttributeAdvantage,
        TargetFamilyIs, TargetHasShield, TargetHasElementalAura, ActorAttackedTargetEarlierThisTurn, TeamHasField,
        OwnerHasHighestCombatClass, TeamElementalAuraCountAtLeast, AllAlliesMatchFilter,
        TeamCombatClassHigherThanEnemy, TeamCombatClassLowerThanEnemy, AllEnemiesHaveElementalAura, TargetHasDamageTakenDebuff
    }
    public enum ConditionLogic { Leaf, All, Any, Not }
    public enum ConditionSubject { OperationTarget, Owner, Actor, EventTarget }
    public enum EffectValueSource { Fixed, ActualHealthDamage, ActualShieldDamage, SourceAttack, TargetMaxHealth, TargetMissingHealth }
    public enum StatusPotencySource
    {
        Authored,
        EffectOwnerStatus,
        TriggerActorStatus,
        TriggerTargetStatus,
        OperationTargetStatus,
        EffectOwnerDefense
    }

    public enum AttackEffectKind
    {
        Charge, Shatter, Rupture, Detonate, Blaze, Depletes, Fills, Clash, CoDestruction,
        Sever, Spike, Breakthrough, Despair, Pierce, Weakpoint, Flood, PowerStrike, Cleave,
        Quell, Amplify, SecretTechnique, RemoveBuff, CancelStance, Wave, AbsorbEnergy,
        DotBurst, DotExplosion, Abyss
    }

    [Serializable]
    public sealed class AttackEffectRecipeDefinition
    {
        public string Id;
        public AttackEffectKind Kind;
        public DamageFamily OutputFamily;
        public CardEffectWindow Window = CardEffectWindow.Damaging;
        public int PrimaryValueBp;
        public int SecondaryValue;
        public bool RuntimeReady = true;
        public AttackEffectRecipeDefinition Clone() => (AttackEffectRecipeDefinition)MemberwiseClone();
    }

    [Serializable]
    public sealed class PeriodicDamageDefinition
    {
        public ElementId Element;
        public DamageFamily Family = DamageFamily.DamageOverTime;
        public DotType DotType;
        public StatusTickTiming Timing = StatusTickTiming.TargetTurnEnd;
        public StatusSnapshotScaling Scaling = StatusSnapshotScaling.TriggeringHealthDamage;
        public int CoefficientBp = 10000;
        public int FixedAmount;
        public bool ConsumeOnTrigger;
        public PeriodicDamageDefinition Clone() => (PeriodicDamageDefinition)MemberwiseClone();
    }

    [Serializable]
    public sealed class PeriodicHealingDefinition
    {
        public StatusTickTiming Timing = StatusTickTiming.TargetTurnStart;
        public StatusHealScaling Scaling = StatusHealScaling.Fixed;
        public int CoefficientBp = 10000;
        public int FixedAmount;
        public PeriodicHealingDefinition Clone() => (PeriodicHealingDefinition)MemberwiseClone();
    }

    // Authoring payloads deliberately avoid StatusRecipe -> Effect -> StatusRecipe cycles.
    [Serializable]
    public sealed class StanceChildDefinition
    {
        public EffectTargetScope Target = EffectTargetScope.Self;
        public int BarrierCoefficientBp;
        public int BarrierMaxHealthCapBp;
        public BarrierSourceStat BarrierSourceStat;
        [field: NonSerialized]
        public List<PassiveReactionDefinition> Reactions { get; set; } = new List<PassiveReactionDefinition>();
        public string Id;
        public string NameKey;
        public bool DebuffImmunity;
        public bool AdditionalDamageImmunity;
        public bool EvadeAttacks;
        public bool Taunt;
        public int RecoverDamageTakenBp;
        public List<StatModifierDefinition> Modifiers = new List<StatModifierDefinition>();
        public bool CounterEnabled;
        public int CounterMaxTriggers;
        public bool CounterTriggersOnAllyAttacked;
        public int AllyDamageRedirectReductionBp;
        public int OwnerRedirectedDamageBp;
        public CardCategory CounterCategory = CardCategory.Attack;
        public EffectTargetScope CounterTarget = EffectTargetScope.SelectedEnemy;
        public List<EffectConditionDefinition> CounterConditions = new List<EffectConditionDefinition>();
        public CounterEffectDefinition CounterEffect;
        public StanceChildDefinition Clone()
        {
            var copy = (StanceChildDefinition)MemberwiseClone();
            copy.Reactions = Reactions?.ConvertAll(r => r?.Clone()) ?? new List<PassiveReactionDefinition>();
            copy.Modifiers = Modifiers?.ConvertAll(m => m?.Clone()) ?? new List<StatModifierDefinition>();
            copy.CounterConditions = CounterConditions?.ConvertAll(c => c?.Clone()) ?? new List<EffectConditionDefinition>();
            copy.CounterEffect = CounterEffect?.Clone();
            return copy;
        }
        public StatusRecipeDefinition ToRecipe() => new StatusRecipeDefinition {
            Id = Id, NameKey = NameKey, Polarity = StatusPolarity.Neutral,
            Behavior = StatusBehavior.Stance | (Taunt ? StatusBehavior.Taunt : StatusBehavior.None) |
                (BarrierCoefficientBp > 0 ? StatusBehavior.Barrier : StatusBehavior.None),
            BarrierCoefficientBp = BarrierCoefficientBp, BarrierSourceStat = BarrierSourceStat,
            BarrierMaxHealthCapBp = BarrierMaxHealthCapBp,
            DurationClock = StatusDurationClock.Permanent, DebuffImmunity = DebuffImmunity,
            AdditionalDamageImmunity = AdditionalDamageImmunity, EvadeAttacks = EvadeAttacks,
            RecoverDamageTakenBp = RecoverDamageTakenBp,
            Modifiers = Modifiers?.ConvertAll(m => m?.Clone()) ?? new List<StatModifierDefinition>(),
            CounterEnabled = CounterEnabled, CounterMaxTriggers = CounterMaxTriggers, CounterTriggersOnAllyAttacked = CounterTriggersOnAllyAttacked,
            AllyDamageRedirectReductionBp = AllyDamageRedirectReductionBp, OwnerRedirectedDamageBp = OwnerRedirectedDamageBp,
            CounterCategory = CounterCategory, CounterTarget = CounterTarget,
            CounterConditions = CounterConditions?.ConvertAll(c => c?.Clone()) ?? new List<EffectConditionDefinition>(),
            CounterEffect = CounterEffect?.Clone(),
            Reactions = Reactions?.ConvertAll(r => r?.Clone()) ?? new List<PassiveReactionDefinition>() };
    }

    [Serializable]
    public class CounterOperationDefinition
    {
        public SpreadDefinition Spread;
        public DamageAttackDefinition Attack = new DamageAttackDefinition();
        public EffectKind Kind = EffectKind.Damage;
        public EffectTargetScope Target = EffectTargetScope.SelectedEnemy;
        public DamageFamily Family;
        public DotType DotType;
        public ElementId DamageElement;
        public StatScaling Scaling = StatScaling.Attack;
        public int CoefficientBp = 10000;
        public int Magnitude;
        public string KeywordId;
        public CardEffectTiming Timing = CardEffectTiming.AfterAction;
        public EffectValueSource HealSource = EffectValueSource.SourceAttack;
        public int HealAmount;
        public int HealCoefficientBp = 10000;
        public string StatusRecipeId;
        public StatusPolarity StatusPolarity = StatusPolarity.Debuff;
        public int StatusApplyChanceBp = 10000;
        public int StatusDurationOverride;
        public int StatusStackCount = 1;
        public int StatusPotencyBp;
        public int PowerGaugeAmount;
          public EffectDefinition ToEffect() => new EffectDefinition {
              Spread = Spread?.Clone(),
              Attack = Attack?.Clone() ?? new DamageAttackDefinition(),
            Kind = Kind, Target = Target, Family = Family, DotType = DotType, DamageElement = DamageElement, Scaling = Scaling,
            CoefficientBp = CoefficientBp, Magnitude = Magnitude, KeywordId = KeywordId,
            HealValue = new EffectValueDefinition { Source = HealSource, FixedAmount = HealAmount, CoefficientBp = HealCoefficientBp },
            StatusRecipe = string.IsNullOrWhiteSpace(StatusRecipeId) ? null :
                StandardEffectDatabase.CreateStatusRecipes().Find(s => s.Id == StatusRecipeId)?.Clone() ??
                new StatusRecipeDefinition { Id = StatusRecipeId, Polarity = StatusPolarity },
            StatusApplyChanceBp = StatusApplyChanceBp, StatusDurationOverride = StatusDurationOverride,
            StatusStackCount = StatusStackCount, StatusPotencyBp = StatusPotencyBp,
            PowerGaugeAmount = PowerGaugeAmount };
        public CounterOperationDefinition CloneOperation()
        {
              var copy = (CounterOperationDefinition)MemberwiseClone();
              copy.Spread = Spread?.Clone();
              copy.Attack = Attack?.Clone() ?? new DamageAttackDefinition();
            return copy;
        }
    }

    [Serializable]
    public sealed class CounterEffectDefinition : CounterOperationDefinition
    {
        public CounterAnimationDefinition CounterAnimation = new CounterAnimationDefinition();
        public List<CounterOperationDefinition> Sequence = new List<CounterOperationDefinition>();
        public CounterEffectDefinition Clone()
        {
            var copy = (CounterEffectDefinition)CloneOperation();
            copy.CounterAnimation = CounterAnimation?.Clone() ?? new CounterAnimationDefinition();
            copy.Sequence = Sequence?.ConvertAll(s => s?.CloneOperation()) ?? new List<CounterOperationDefinition>();
            return copy;
        }
        public EffectDefinition ToRuntimeEffect()
        {
            var result = ToEffect();
            if (Sequence != null) foreach (var step in Sequence)
                if (step != null) result.Sequence.Add(new CardEffectStep { Timing = step.Timing,
                    Effect = EffectStepDefinition.From(step.ToEffect()) });
            return result;
        }
    }

    public enum PassiveHudZone
    {
        Standard = 0,
        SideVertical = 1,
        UpperSlider = 2,
        Hidden = 3
    }

    /// <summary>Declarative HUD slot placement for unique/passive statuses (Side vertical counter or Upper slider bar).</summary>
    [Serializable]
    public sealed class StatusHudPresentationDefinition
    {
        public PassiveHudZone Zone = PassiveHudZone.Standard;
        public string ColorHex;
        public string IconKey;
        public string CounterKey;
        public int MaxValue;
        public LevelScaledInt MaxValueByLevel;
        public bool ShowAmountLabel = true;
        public bool ShowWhenZero;
        public int SortOrder;

        public int ResolveMaxValue(int level) =>
            MaxValueByLevel != null && MaxValueByLevel.IsConfigured
                ? MaxValueByLevel.Evaluate(level)
                : MaxValue;

        public StatusHudPresentationDefinition Clone()
        {
            var copy = (StatusHudPresentationDefinition)MemberwiseClone();
            copy.MaxValueByLevel = MaxValueByLevel?.Clone();
            return copy;
        }
    }

    [Serializable]
    public sealed class StatusRecipeDefinition
    {
        public ElementId DamageInfusionElement;
        public bool StructuralEntityMarker;
        public int PowerGaugeGainBp;
        public int EndTurnPowerGaugeLoss;
        public int PhysicalDamageReceivedBp;
        public int PhysicalDamageDealtBp;
        // Rejects newly applied card-use restrictions; existing restrictions remain active.
        public CardCategoryMask CardDisableImmunityMask;
        public bool SkipApplyingTurnEnd;
        public TriggeredElementalAttackDefinition NaturalExpiryAttack;
        public TriggeredElementalAttackDefinition Retaliation;
        public List<ElementalModifierDefinition> ElementalModifiers = new List<ElementalModifierDefinition>();
        public string Id;
        public string NameKey;
        public StatusPolarity Polarity;
        public StatusColor Color = StatusColor.Normal;
        public StatusBehavior Behavior;
        public StatusStackingPolicy Stacking = StatusStackingPolicy.RefreshStronger;
        public StatusIdentityScope Identity = StatusIdentityScope.Recipe;
        public StatusDurationClock DurationClock = StatusDurationClock.TargetTurnEnd;
        public int DefaultDuration = 2;
        public int MaxStacks = 1;
        public int DefaultPotencyBp;
        /// <summary>Shield granted when this Barrier status is applied, as a fraction of its selected source stat.</summary>
        public int BarrierCoefficientBp;
        public int BarrierMaxHealthCapBp;
        public BarrierSourceStat BarrierSourceStat;
        public BarrierDurationPolicy BarrierDurationPolicy;
        public BarrierAmountPolicy BarrierAmountPolicy;
        /// <summary>Reduces un-bonused base hit damage in basis points (10000 = 100%), leaving keyword/crit/bonus/additional damage.</summary>
        public int BaseDamageReductionBp;
        public bool BypassDebuffImmunity;
        public StatusBreakRule BreakRule;
        public CardCategoryMask DisableMask;
        public List<string> Tags = new List<string>();
        public List<StatModifierDefinition> Modifiers = new List<StatModifierDefinition>();
        public PeriodicDamageDefinition PeriodicDamage;
        public PeriodicHealingDefinition PeriodicHealing;
        public bool DebuffImmunity;
        public bool AdditionalDamageImmunity;
        // Prevents all incoming damage, including ultimates, DOT and bypass profiles.
        public bool DamageImmunity;
        // Retained to load older authored assets; new recipes should set StatusBehavior.Taunt.
        public bool Taunt;
        public bool HasTaunt => (Behavior & StatusBehavior.Taunt) != 0 || Taunt;
        public bool EvadeAttacks;
        /// <summary>When true, forces the affected fighter's enemy-targeting attacks onto this status's source.</summary>
        public bool ForceTargetSource;
        /// <summary>Bonus final damage taken (in basis points) applied to the attack that breaks Freeze.</summary>
        public int BreakDamageBonusBp;
        /// <summary>When true, applying this status purges existing non-grey buffs, debuffs, stances and barriers (like Freeze/Petrify).</summary>
        public bool PurgeNonGreyStatusesOnApply;
        /// <summary>When true, prevents new non-grey statuses from being applied while active (like Freeze/Petrify).</summary>
        public bool BlocksNonGreyStatusesWhileActive;
        // Child recipes live only while the containing stance instance exists.
        public List<StanceChildDefinition> StanceChildren = new List<StanceChildDefinition>();
        public int RecoverDamageTakenBp;
        public bool CounterEnabled;
        /// <summary>Zero is unlimited; positive values consume and remove the stance after that many counters.</summary>
        public int CounterMaxTriggers;
        public bool CounterTriggersOnAllyAttacked;
        public int AllyDamageRedirectReductionBp;
        public int OwnerRedirectedDamageBp;
        public bool DisableBlock;
        public CardCategory CounterCategory = CardCategory.Attack;
        public EffectTargetScope CounterTarget = EffectTargetScope.SelectedEnemy;
        public List<EffectConditionDefinition> CounterConditions = new List<EffectConditionDefinition>();
        public CounterEffectDefinition CounterEffect;
        public int SurviveLethalCharges;
        public int IgnoreCritResistanceBp;
        public int IgnoreCritDefenseBp;
        public List<string> ImmuneStatusTags = new List<string>();
        public List<ElementalReactionId> ImmuneReactions = new List<ElementalReactionId>();
        public StatusHudPresentationDefinition HudPresentation;
        // Character/status reaction authoring belongs in PassiveDefinition. Keeping this as a
        // property preserves runtime and JSON scenarios without creating the Unity type cycle
        // StatusRecipe -> Reaction -> Command -> InlineRecipe -> StatusRecipe.
        [field: NonSerialized]
        public List<PassiveReactionDefinition> Reactions { get; set; } = new List<PassiveReactionDefinition>();

        /// <summary>Preserves authored Neutral statuses and migrates legacy stance/healing buffs.</summary>
        public void NormalizePolarity()
        {
            // Entity markers carry typed lifecycle identity; their definition names are not status categories.
            if (StructuralEntityMarker) return;
            if (Polarity != StatusPolarity.Buff) return;
            if ((Behavior & (StatusBehavior.Stance | StatusBehavior.Heal)) != 0)
                Polarity = StatusPolarity.Neutral;
            else if (!string.IsNullOrEmpty(Id) &&
                (Id.StartsWith("status.debuff.", StringComparison.OrdinalIgnoreCase) ||
                 Id.StartsWith("status.disable.", StringComparison.OrdinalIgnoreCase) ||
                 Id.StartsWith("status.decrease.", StringComparison.OrdinalIgnoreCase)))
                Polarity = StatusPolarity.Debuff;
        }

        public StatusRecipeDefinition Clone()
        {
            var copy = (StatusRecipeDefinition)MemberwiseClone();
            copy.NaturalExpiryAttack = NaturalExpiryAttack?.IsConfigured == true ? NaturalExpiryAttack.Clone() : null;
            copy.Retaliation = Retaliation?.IsConfigured == true ? Retaliation.Clone() : null;
            copy.ElementalModifiers = ElementalModifiers?.ConvertAll(m => m?.Clone()) ?? new List<ElementalModifierDefinition>();
            copy.NormalizePolarity();
            if (copy.Taunt) copy.Behavior |= StatusBehavior.Taunt;
            copy.Tags = Tags == null ? new List<string>() : new List<string>(Tags);
            copy.Modifiers = new List<StatModifierDefinition>();
            if (Modifiers != null) foreach (var modifier in Modifiers) copy.Modifiers.Add(modifier?.Clone());
            copy.PeriodicDamage = PeriodicDamage?.Clone();
            StandardDotRules.Normalize(copy);
            copy.PeriodicHealing = PeriodicHealing?.Clone();
            copy.CounterConditions = CounterConditions?.ConvertAll(c => c?.Clone()) ?? new List<EffectConditionDefinition>();
            copy.CounterEffect = CounterEffect?.Clone();
            copy.StanceChildren = new List<StanceChildDefinition>();
            if (StanceChildren != null) foreach (var child in StanceChildren) copy.StanceChildren.Add(child?.Clone());
            copy.ImmuneStatusTags = new List<string>(ImmuneStatusTags ?? new List<string>());
            copy.ImmuneReactions = new List<ElementalReactionId>(ImmuneReactions ?? new List<ElementalReactionId>());
            copy.HudPresentation = HudPresentation?.Clone();
            copy.Reactions = new List<PassiveReactionDefinition>();
            if (Reactions != null) foreach (var reaction in Reactions) copy.Reactions.Add(reaction.Clone());
            return copy;
        }
    }

    [Serializable]
    public sealed class EffectConditionDefinition
    {
        // Studio source provenance is diagnostic-only. It survives Clone but never enters
        // serialized runtime bundles or changes combat/hash semantics.
        [field: NonSerialized]
        [Newtonsoft.Json.JsonIgnore]
        public string StudioNodeId { get; set; }
        public EffectConditionKind Kind;
        public string RecipeId;
        public string Tag;
        public string StringValue;
        public int Threshold;
        public LevelScaledInt ThresholdByLevel;
        public bool Negate;
        public ConditionLogic Logic;
        public ConditionSubject Subject;
        // Runtime/JSON condition groups may recurse, but Unity must not build a serialized
        // type tree through this member or it expands EffectConditionDefinition forever.
        // Unity-authored effects use their containing Conditions list as an implicit AND group.
        [field: NonSerialized]
        public List<EffectConditionDefinition> Children { get; set; } = new List<EffectConditionDefinition>();
        public PassiveTargetFilter RosterFilter;
        public bool InitialRoster;

        public int ResolveThreshold(int level) =>
            ThresholdByLevel != null && ThresholdByLevel.IsConfigured
                ? ThresholdByLevel.Evaluate(level)
                : Threshold;

        public EffectConditionDefinition Clone()
        {
            var copy = (EffectConditionDefinition)MemberwiseClone();
            copy.ThresholdByLevel = ThresholdByLevel?.Clone();
            copy.Children = new List<EffectConditionDefinition>();
            if (Children != null) foreach (var child in Children) copy.Children.Add(child?.Clone());
            copy.RosterFilter = RosterFilter?.Clone();
            return copy;
        }
    }

    [Serializable]
    public sealed class EffectValueDefinition
    {
        public EffectValueSource Source;
        public int FixedAmount;
        public int CoefficientBp = 10000;
        // Optional additive term evaluated from the effect owner's current stat, before one recovery event.
        public StatId AdditiveSourceStat = StatId.Defense;
        public int AdditiveSourceStatCoefficientBp;
        public bool UseMultiplyByOwnerStat;
        public StatId MultiplyByOwnerStat = StatId.DamageOverTimeDealt;
        public int MultiplyByOwnerStatBaseBp = 10000;
        public int MaximumAmount = int.MaxValue;
        public bool IsConfigured => Source != EffectValueSource.Fixed || FixedAmount != 0 || AdditiveSourceStatCoefficientBp != 0;
        public EffectValueDefinition Clone() => (EffectValueDefinition)MemberwiseClone();
    }

    public enum DamageStatSource { EffectOwner, Target }

    [Serializable]
    public sealed class DamageEffectRecipe
    {
        // Optional owned entity that performs this passive packet. Rules/scaling stay on the passive.
        public string ActingEntityKey;
        public ElementId DamageElement;
        /// <summary>Explicit delayed follow-up; excluded from the triggering action's Final Spread.</summary>
        public bool AfterActionFollowUp;
        public DamageProfileDefinition Profile;
        public DamageFamily Family;
        public DotType DotType;
        public StatScaling Scaling = StatScaling.Attack;
        public DamageStatSource StatSource;
        public StatId ScalingStat = StatId.Attack;
        public int FixedAmount;
        public int CoefficientBp = 10000;
        public int KeywordFactorBp = 10000;
        public string AttackEffectId;
        public bool CannotCrit;
        public bool CannotBlock;
        public int ProcChanceBp = 10000;
        // Compatibility for old recipes. New authoring uses StatSource + Scaling.
        public bool ScaleFromTargetMaxHealth;
        public DamageEffectRecipe Clone()
        {
            var copy = (DamageEffectRecipe)MemberwiseClone();
            copy.Profile = Profile?.Clone();
            return copy;
        }
    }

    [Serializable]
    public sealed class StatusApplicationRecipe
    {
        public string StatusRecipeId;
        public int DurationOverride;
        public int StackCount = 1;
        public StatusPotencySource PotencySource;
        // Used when potency is copied from a status. If empty, StatusRecipeId is used.
        public string PotencySourceRecipeId;
        public int PotencyBp;
        public int ProcChanceBp = 10000;
        public StatusRecipeDefinition InlineRecipe;
        public StatusApplicationRecipe Clone()
        {
            var copy = (StatusApplicationRecipe)MemberwiseClone();
            copy.InlineRecipe = InlineRecipe?.Clone();
            return copy;
        }
    }

    [Serializable]
    public sealed class StatTransferRecipeDefinition
    {
        public int CoefficientBp = 5000;
        public List<StatId> Stats = new List<StatId> { StatId.Attack, StatId.Defense };
        public StatusRecipeDefinition SourceStatus = new StatusRecipeDefinition
        {
            Polarity = StatusPolarity.Buff, Behavior = StatusBehavior.Stat,
            Stacking = StatusStackingPolicy.RefreshDuration, DurationClock = StatusDurationClock.TargetTurnStart
        };
        public StatusRecipeDefinition TargetStatus = new StatusRecipeDefinition
        {
            Polarity = StatusPolarity.Debuff, Behavior = StatusBehavior.Stat,
            Stacking = StatusStackingPolicy.RefreshDuration, DurationClock = StatusDurationClock.TargetTurnEnd
        };

        public StatTransferRecipeDefinition Clone()
        {
            var copy = (StatTransferRecipeDefinition)MemberwiseClone();
            copy.Stats = new List<StatId>(Stats ?? new List<StatId>());
            copy.SourceStatus = SourceStatus?.Clone();
            copy.TargetStatus = TargetStatus?.Clone();
            return copy;
        }
    }

    [Serializable]
    public sealed class CardEffectOperationDefinition
    {
        public TargetQueryDefinition TargetQuery;
        public string Id;
        public int Order;
        public CardEffectWindow Window;
        public CardEffectOperationKind Kind;
        public EffectTargetScope Target;
        public List<EffectConditionDefinition> Conditions = new List<EffectConditionDefinition>();
        public DamageEffectRecipe Damage;
        [field: NonSerialized]
        public BattleEntityDefinition Summon { get; set; }
        [field: NonSerialized]
        public BattleFieldDefinition Field { get; set; }
        public StatusApplicationRecipe Status;
        public StatTransferRecipeDefinition StatTransfer;
        public ReviveEffectRecipe Revive;
        public StatusPolarity RemovePolarity;
        public string RemoveRecipeId;
        public string RemoveTag;
        public bool RemoveAll = true;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling = Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int RemoveMaxCount;
        public int Magnitude;
        public bool DrainGaugePerCardRemoved;
        public int ProcChanceBp = 10000;
        public int StatusDurationOverride;
        public ElementId Element;
        public CastAbilityMode CastMode;
        public int CastSkillSlot = 1;
        public int CastCardRank = 1;
        public bool CastConsumePowerGauge;
        public bool CastDisallowNested;
        public bool CastAsCounter;
        public string ResultBinding;
        public EffectValueDefinition Value;

        public CardEffectOperationDefinition Clone()
        {
            var copy = (CardEffectOperationDefinition)MemberwiseClone();
            copy.TargetQuery = TargetQuery?.Clone();
            copy.Conditions = new List<EffectConditionDefinition>();
            if (Conditions != null) foreach (var condition in Conditions) copy.Conditions.Add(condition?.Clone());
            copy.Damage = Damage?.Clone();
            copy.Summon = Summon?.Clone();
            copy.Field = Field?.Clone();
            copy.Status = Status?.Clone();
            copy.StatTransfer = StatTransfer?.Clone();
            copy.Revive = Revive?.Clone();
            copy.Value = Value?.Clone();
            return copy;
        }
    }

    [Serializable]
    public sealed class CardEffectRecipeDefinition
    {
        public string Id;
        public CardCategory Category;
        public List<CardEffectOperationDefinition> Operations = new List<CardEffectOperationDefinition>();

        public CardEffectRecipeDefinition Clone()
        {
            var copy = new CardEffectRecipeDefinition { Id = Id, Category = Category };
            if (Operations != null) foreach (var operation in Operations) copy.Operations.Add(operation?.Clone());
            return copy;
        }
    }

    public static class EffectRecipeValidator
    {
        // Unity can materialize this nested field on every effect, so require a status identity
        // before treating a non-TransferStats operation's default recipe as authored content.
        public static bool IsStatTransferConfigured(StatTransferRecipeDefinition transfer) => transfer != null &&
            (!string.IsNullOrWhiteSpace(transfer.SourceStatus?.Id) ||
             !string.IsNullOrWhiteSpace(transfer.TargetStatus?.Id));

        public static List<string> ValidateStatTransfer(StatTransferRecipeDefinition transfer)
        {
            var errors = new List<string>();
            if (transfer == null) { errors.Add("Stat transfer requires an authored recipe."); return errors; }
            if (transfer.CoefficientBp <= 0 || transfer.CoefficientBp > 10000)
                errors.Add("Stat transfer coefficient must be between 1 and 10000 basis points.");
            if (transfer.Stats == null || transfer.Stats.Count == 0)
                errors.Add("Stat transfer requires at least one stat.");
            else
            {
                var seen = new HashSet<StatId>();
                foreach (var stat in transfer.Stats)
                    if (!Enum.IsDefined(typeof(StatId), stat) || !seen.Add(stat))
                        errors.Add("Stat transfer contains an invalid or duplicate stat.");
            }
            if (transfer.SourceStatus?.Polarity != StatusPolarity.Buff)
                errors.Add("Stat transfer source status must be a Buff.");
            if (transfer.TargetStatus?.Polarity != StatusPolarity.Debuff)
                errors.Add("Stat transfer target status must be a Debuff.");
            errors.AddRange(Validate(new[] { transfer.SourceStatus, transfer.TargetStatus }, null));
            return errors;
        }

        public static List<string> Validate(EffectDatabaseDefinition database)
        {
            if (database == null) return new List<string> { "Effect database is missing." };
            var errors = Validate(database.StatusRecipes, database.CardEffectRecipes, database.AttackEffectRecipes);
            if (database.SchemaVersion != 1) errors.Insert(0, "Unsupported effect database schema version.");
            if (string.IsNullOrWhiteSpace(database.ContentVersion)) errors.Insert(0, "Effect database requires a content version.");
            return errors;
        }

        public static List<string> Validate(IReadOnlyList<StatusRecipeDefinition> statuses,
            IReadOnlyList<CardEffectRecipeDefinition> cardEffects,
            IReadOnlyList<AttackEffectRecipeDefinition> attackEffects = null)
        {
            var errors = new List<string>();
            var statusIds = new HashSet<string>(StringComparer.Ordinal);
            if (statuses != null)
                foreach (var status in statuses)
                {
                    if (status == null || string.IsNullOrWhiteSpace(status.Id)) { errors.Add("Status recipe has no stable id."); continue; }
                    if (!statusIds.Add(status.Id)) errors.Add("Duplicate status recipe id: " + status.Id);
                    if (status.StructuralEntityMarker) errors.Add(status.Id + ": structural markers are created only by Summon operations.");
                    if (!Enum.IsDefined(typeof(ElementId), status.DamageInfusionElement)) errors.Add(status.Id + ": invalid damage infusion element.");
                    if (status.BarrierCoefficientBp < 0 || status.BarrierMaxHealthCapBp < 0 ||
                        !Enum.IsDefined(typeof(BarrierSourceStat), status.BarrierSourceStat)) errors.Add(status.Id + ": invalid barrier formula.");
                    if (status.BaseDamageReductionBp < 0 || status.BaseDamageReductionBp > 10000)
                        errors.Add(status.Id + ": base damage reduction must be between 0 and 10000 basis points.");
                    foreach (var child in status.StanceChildren ?? new List<StanceChildDefinition>())
                        if (child == null || !Enum.IsDefined(typeof(EffectTargetScope), child.Target) || child.BarrierCoefficientBp < 0 ||
                            child.BarrierMaxHealthCapBp < 0 || !Enum.IsDefined(typeof(BarrierSourceStat), child.BarrierSourceStat))
                            errors.Add(status.Id + ": invalid stance child target or shield formula.");
                    ElementalContentValidator.ValidateModifiers(status.ElementalModifiers, errors);
                    foreach (var modifier in status.Modifiers ?? new List<StatModifierDefinition>())
                    {
                        if (modifier == null || modifier.AdditiveSourceStatCoefficientBp < 0 ||
                            !Enum.IsDefined(typeof(StatId), modifier.AdditiveSourceStat))
                            errors.Add(status.Id + ": invalid source-stat modifier formula.");
                        if (modifier != null && (modifier.MissingHealthStepBp < 0 || modifier.MissingHealthStepBp > 10000 ||
                            modifier.MissingHealthStepBp > 0 &&
                                !(modifier.ResolvedTarget == ModifierTarget.Stat && modifier.ResolvedStat != StatId.MaxHealth ||
                                  modifier.ResolvedTarget == ModifierTarget.DamageTaken ||
                                  modifier.ResolvedTarget == ModifierTarget.NormalDamageReduction)))
                            errors.Add(status.Id + ": invalid missing-HP stat modifier formula.");
                        if (modifier?.ResolvedTarget == ModifierTarget.DotTypeDamageDealt &&
                            (modifier.ResolvedDotType == DotType.None || !Enum.IsDefined(typeof(DotType), modifier.ResolvedDotType) ||
                             modifier.ResolvedOperation != ModifierOperation.PercentagePoints))
                            errors.Add(status.Id + ": a specific DOT bonus requires a DOT type and percentage points.");
                    }
                    if (status.DurationClock != StatusDurationClock.Permanent && status.DefaultDuration <= 0)
                        errors.Add(status.Id + " requires a positive default duration.");
                    if (status.MaxStacks <= 0) errors.Add(status.Id + " requires a positive max stack count.");
                    if ((status.Behavior & StatusBehavior.DamageOverTime) != 0 && status.PeriodicDamage == null)
                        errors.Add(status.Id + " is DOT but has no periodic damage recipe.");
                    if ((status.Behavior & StatusBehavior.Heal) != 0 && status.PeriodicHealing == null)
                        errors.Add(status.Id + " is Heal but has no periodic healing recipe.");
                    if (status.PeriodicHealing != null &&
                        status.PeriodicHealing.Timing != StatusTickTiming.TargetTurnStart &&
                        status.PeriodicHealing.Timing != StatusTickTiming.TargetTurnEnd)
                        errors.Add(status.Id + " healing must trigger at target turn start or target turn end.");
                    if (status.PeriodicHealing?.Scaling == StatusHealScaling.TurnStartRecovery &&
                        status.PeriodicHealing.Timing != StatusTickTiming.TargetTurnStart)
                        errors.Add(status.Id + " can only scale from turn-start Recovery at target turn start.");
                    if ((status.Behavior & StatusBehavior.Disable) != 0 && status.DisableMask == CardCategoryMask.None)
                        errors.Add(status.Id + " is Disable but has no disable mask.");
                }

            var attackIds = new HashSet<string>(StringComparer.Ordinal);
            if (attackEffects != null)
                foreach (var attack in attackEffects)
                {
                    if (attack == null || string.IsNullOrWhiteSpace(attack.Id)) { errors.Add("Attack-effect recipe has no stable id."); continue; }
                    if (!attackIds.Add(attack.Id)) errors.Add("Duplicate attack-effect recipe id: " + attack.Id);
                }

            var cardIds = new HashSet<string>(StringComparer.Ordinal);
            if (cardEffects != null)
                foreach (var card in cardEffects)
                {
                    if (card == null || string.IsNullOrWhiteSpace(card.Id)) { errors.Add("Card-effect recipe has no stable id."); continue; }
                    if (!cardIds.Add(card.Id)) errors.Add("Duplicate card-effect recipe id: " + card.Id);
                    var operationIds = new HashSet<string>(StringComparer.Ordinal);
                    var orders = new HashSet<int>();
                    if (card.Operations == null) continue;
                    foreach (var operation in card.Operations)
                    {
                        if (operation == null || string.IsNullOrWhiteSpace(operation.Id)) { errors.Add(card.Id + " has an operation without an id."); continue; }
                        if (!operationIds.Add(operation.Id)) errors.Add(card.Id + " has duplicate operation id: " + operation.Id);
                        if (!orders.Add(operation.Order)) errors.Add(card.Id + " has duplicate operation order: " + operation.Order);
                        errors.AddRange(ValidateValue(operation.Value));
                        if (operation.Kind == CardEffectOperationKind.Damage && operation.Damage == null)
                            errors.Add(card.Id + "/" + operation.Id + " is Damage but has no damage recipe.");
                        if (operation.Kind == CardEffectOperationKind.Summon)
                        {
                            if (operation.Summon == null) errors.Add(card.Id + "/" + operation.Id + " is Summon but has no entity definition.");
                            else errors.AddRange(operation.Summon.Validate());
                            if (operation.Target != EffectTargetScope.Self || operation.TargetQuery != null)
                                errors.Add(card.Id + "/" + operation.Id + " must summon once for its effect owner.");
                        }
                        if (operation.Kind == CardEffectOperationKind.ApplyField)
                        {
                            if (operation.Field == null) errors.Add(card.Id + "/" + operation.Id + " is ApplyField but has no field definition.");
                            else errors.AddRange(operation.Field.Validate());
                            if (operation.Target != EffectTargetScope.Self || operation.TargetQuery != null)
                                errors.Add(card.Id + "/" + operation.Id + " must apply field once for its effect owner.");
                        }
                        if (operation.Kind == CardEffectOperationKind.TransferStats)
                            foreach (var error in ValidateStatTransfer(operation.StatTransfer))
                                errors.Add(card.Id + "/" + operation.Id + ": " + error);
                        if (operation.Damage != null && !string.IsNullOrEmpty(operation.Damage.AttackEffectId) &&
                            !attackIds.Contains(operation.Damage.AttackEffectId))
                            errors.Add(card.Id + "/" + operation.Id + " references an unknown attack-effect recipe.");
                        if (operation.Kind == CardEffectOperationKind.ApplyStatus &&
                            operation.Status?.InlineRecipe?.StructuralEntityMarker == true)
                            errors.Add(card.Id + "/" + operation.Id + ": structural markers are created only by Summon operations.");
                        if (operation.Kind == CardEffectOperationKind.ApplyStatus &&
                            (operation.Status == null || !statusIds.Contains(operation.Status.StatusRecipeId)))
                            errors.Add(card.Id + "/" + operation.Id + " references an unknown status recipe.");
                    }
                }
            return errors;
        }

        public static List<string> ValidateValue(EffectValueDefinition value)
        {
            var errors = new List<string>();
            if (value != null && (value.FixedAmount < 0 || value.CoefficientBp < 0 || value.MaximumAmount < 0 ||
                value.AdditiveSourceStatCoefficientBp < 0 || !Enum.IsDefined(typeof(EffectValueSource), value.Source) ||
                !Enum.IsDefined(typeof(StatId), value.AdditiveSourceStat))) errors.Add("Invalid effect value formula.");
            return errors;
        }
    }
}
