using System;
using System.Collections.Generic;

namespace FightingAllstar.Core.Content
{
    public enum DamageFamily { Normal, True, Additional, DamageOverTime, Destructive, ElementalReaction, Spread }
    public enum DotType { None, Bleed, Shock, Poison, FrostBite, Corrosion }
    public enum StatScaling { Attack, Defense, MaxHealth, Fixed, SpecificStat, CurrentHealth, MissingHealth }
    public enum SourceProvenance { Supplied, Derived, Proposal, GeneratedStartingValue }
    public enum StatId
    {
        Attack, Defense, MaxHealth, CombatClass, Pierce, Resistance, Regeneration,
        CritChance, CritDamage, CritResistance, CritDefense, Recovery, BlockChance,
        BlockPower, LifeSteal, Evade, Perception, Control, Avoidance,
        ReflectDamage, // Hidden combat stat, stored as basis points.
        // Append new values to keep numeric IDs in saved stat lines and authored content stable.
        DamageOverTimeDealt, DamageDealt, AdditionalDamageDealt, ShieldEfficiency
    }
    public enum EffectKind { Damage, ApplyStatus, Heal, Cleanse, RemoveBuffs, RemoveDebuffs, ChangePowerGauge, ModifyCardRank, RemoveStance, None, Summon, TransferStats, ExecuteCommand, ApplyField, RemoveCard, CastAbility, GrantRevive }
    public enum StatusPolarity { Buff, Debuff, Neutral }
    public enum StatusColor { Normal, Grey }
    public enum ModifierOperation { Flat, PercentOfBase, PercentagePoints, Multiplier }
    // Keep numeric IDs stable for existing authored Unity/JSON assets.
    public enum ModifierTarget { Stat, DamageDealt, DamageTaken, FinalDamageDealt, FinalDamageTaken, FinalDamageReduction, NormalDamageReduction, StatBundle, UltimateDamageDealt, AttributeAdvantageDamageDealt, ElementalDamageDealt, ElementalResistance, EntityDamageDealt, SingleTargetDamageDealt, DotTypeDamageDealt, ElementalReactionDamageDealt, PowerGaugeGainRate, DamageTakenDebuffPotency }
    public static class ModifierTargetDisplay
    {
        public static string Name(ModifierTarget target) =>
            target == ModifierTarget.AttributeAdvantageDamageDealt ? "Damage Dealt with Attribute Advantage" :
            target == ModifierTarget.DotTypeDamageDealt ? "Specific DOT Type Dealt" :
            System.Text.RegularExpressions.Regex.Replace(target.ToString(), "([a-z])([A-Z])", "$1 $2");
    }
    public enum StatBundleKind { None, AttackRelated, DefenseRelated, HpRelated, BasicStats, AllStats }
    public enum EffectTrigger
    {
        OnBattleStart, OnTurnStart, OnTurnEnd, BeforeCard, AfterCard, AfterDamageDealt,
        AfterDamageTaken, AfterStatusApplied, OnFighterDefeated
    }
    public enum CardEffectTiming { BeforeAction, Damaging, AfterDamage, AfterAction, BeforeDamage }

    /// <summary>Stable vocabulary for status tags and effect keywords; values are content IDs, not display text.</summary>
    public static class CombatTags
    {
        public const string Ignite = "status.ignite";
        public const string EvilFlame = "status.evil-flame";
        public const string Bleed = "status.bleed";
        public const string Shock = "status.shock";
        public const string Poison = "status.poison";
        public const string Stun = "control.stun";
        public const string Paralyze = "control.paralyze";
        public const string Seal = "control.seal";
        public const string Petrify = "control.petrify";
        public const string Stance = "status.stance";
        public const string BrokenFracture = "status.broken-fracture";
        public const string Explosion = "status.explosion";
    }

    /// <summary>All ratios are stored as basis points. 10,000 basis points equals 100%.</summary>
    [Serializable]
    public sealed class StatBlock
    {
        public int Attack;
        public int Defense;
        public int MaxHealth;
        public int CombatClass;
        public bool HasDerivedCombatClass;
        public int CombatClassReferenceValue, CombatClassFlatBonus;
        public int ConstellationCombatClassBonus;
        public long CombatClassReferenceScore, CombatClassGrowthScore;
        public int PierceBp;
        public int ResistanceBp;
        public int RegenerationBp;
        public int CritChanceBp;
        public int CritDamageBp;
        public int CritResistanceBp;
        public int CritDefenseBp;
        public int RecoveryBp = 10000;
        public int BlockChanceBp;
        public int BlockPowerBp;
        public int LifeStealBp;
        public int EvadeBp;
        public int PerceptionBp = 10000;
        public int ControlBp = 10000; // Multiplies debuff application chance; 10000 is neutral.
        public int AvoidanceBp = 10000; // Divides debuff application chance; 10000 is neutral.
        public int ReflectDamageBp;
        public int DamageOverTimeDealtBp;
        public int DamageDealtBp;
        public int AdditionalDamageDealtBp;
        public int ShieldEfficiencyBp; // Bonus efficiency; zero is neutral (100% absorption per shield point).

        public List<ElementalModifierDefinition> ElementalModifiers = new List<ElementalModifierDefinition>();
        public StatBlock Clone()
        {
            var copy = (StatBlock)MemberwiseClone();
            copy.ElementalModifiers = ElementalModifiers?.ConvertAll(m => m?.Clone()) ?? new List<ElementalModifierDefinition>();
            return copy;
        }

        public int Get(StatId stat)
        {
            switch (stat)
            {
                case StatId.Attack: return Attack;
                case StatId.Defense: return Defense;
                case StatId.MaxHealth: return MaxHealth;
                case StatId.CombatClass: return CombatClass;
                case StatId.Pierce: return PierceBp;
                case StatId.Resistance: return ResistanceBp;
                case StatId.Regeneration: return RegenerationBp;
                case StatId.CritChance: return CritChanceBp;
                case StatId.CritDamage: return CritDamageBp;
                case StatId.CritResistance: return CritResistanceBp;
                case StatId.CritDefense: return CritDefenseBp;
                case StatId.Recovery: return RecoveryBp;
                case StatId.BlockChance: return BlockChanceBp;
                case StatId.BlockPower: return BlockPowerBp;
                case StatId.LifeSteal: return LifeStealBp;
                case StatId.Evade: return EvadeBp;
                case StatId.Perception: return PerceptionBp;
                case StatId.Control: return ControlBp;
                case StatId.Avoidance: return AvoidanceBp;
                case StatId.ReflectDamage: return ReflectDamageBp;
                case StatId.DamageOverTimeDealt: return DamageOverTimeDealtBp;
                case StatId.DamageDealt: return DamageDealtBp;
                case StatId.AdditionalDamageDealt: return AdditionalDamageDealtBp;
                case StatId.ShieldEfficiency: return ShieldEfficiencyBp;
                default: throw new ArgumentOutOfRangeException(nameof(stat), stat, "Unknown combat stat.");
            }
        }

        public void Set(StatId stat, int value)
        {
            switch (stat)
            {
                case StatId.Attack: Attack = value; break;
                case StatId.Defense: Defense = value; break;
                case StatId.MaxHealth: MaxHealth = value; break;
                case StatId.CombatClass: CombatClass = value; break;
                case StatId.Pierce: PierceBp = value; break;
                case StatId.Resistance: ResistanceBp = value; break;
                case StatId.Regeneration: RegenerationBp = value; break;
                case StatId.CritChance: CritChanceBp = value; break;
                case StatId.CritDamage: CritDamageBp = value; break;
                case StatId.CritResistance: CritResistanceBp = value; break;
                case StatId.CritDefense: CritDefenseBp = value; break;
                case StatId.Recovery: RecoveryBp = value; break;
                case StatId.BlockChance: BlockChanceBp = value; break;
                case StatId.BlockPower: BlockPowerBp = value; break;
                case StatId.LifeSteal: LifeStealBp = value; break;
                case StatId.Evade: EvadeBp = value; break;
                case StatId.Perception: PerceptionBp = value; break;
                case StatId.Control: ControlBp = value; break;
                case StatId.Avoidance: AvoidanceBp = value; break;
                case StatId.ReflectDamage: ReflectDamageBp = value; break;
                case StatId.DamageOverTimeDealt: DamageOverTimeDealtBp = value; break;
                case StatId.DamageDealt: DamageDealtBp = value; break;
                case StatId.AdditionalDamageDealt: AdditionalDamageDealtBp = value; break;
                case StatId.ShieldEfficiency: ShieldEfficiencyBp = value; break;
                default: throw new ArgumentOutOfRangeException(nameof(stat), stat, "Unknown combat stat.");
            }
        }
    }

    [Serializable]
    public sealed class DamagePolicy
    {
        public DamageProfileDefinition AuthoredProfile;
        public bool BypassIncomingCap;
        public bool BypassFatalSave;
        public int PhysicalReceivedIncreaseBp;
        public int ShieldEfficiencyBp = 10000;
        public int ExplosionFactorBp = 10000;
        public ElementId Element;
        public int ElementFactorBp = 10000;
        public int ElementResistanceFactorBp = 10000;
        public int DotBridgeFactorBp = 10000;
        public int AmplificationBp = 10000;
        public DamageFamily Family;
        public int OutgoingIncreaseBp;
        public int NonCriticalOutgoingIncreaseBp;
        public int OutgoingDecreaseBp;
        public int IncomingIncreaseBp;
        public int IncomingDecreaseBp;
        public int FamilyDealtIncreaseBp;
        public int FamilyDealtDecreaseBp;
        public int FamilyReceivedIncreaseBp;
        public int FamilyReceivedDecreaseBp;
        public int AttributeFactorBp = 10000;
        /// <summary>Final-tier attacker damage dealt increase across all damage families. 100 bp = 1%.</summary>
        public int FinalDealtIncreaseBp;
        /// <summary>Final-tier attacker damage dealt decrease across all damage families. 100 bp = 1%.</summary>
        public int FinalDealtDecreaseBp;
        /// <summary>Final-tier target damage taken increase across all damage families. 100 bp = 1%.</summary>
        public int FinalTakenIncreaseBp;
        /// <summary>Final-tier target damage taken decrease across all damage families. 100 bp = 1%.</summary>
        public int FinalTakenDecreaseBp;
        /// <summary>Final-tier target damage reduction across all damage families, before the final floor and damage cap.</summary>
        public int FinalReductionBp;
        public int BaseDamageReductionBp;
        public int DamageCap = int.MaxValue;
        public int Shield;
        public bool BypassDefense;
        public bool BypassResistance;
        public bool BypassGenericReduction;
        public bool BypassDamageCap;
        public bool BypassShield;
        public bool BypassConstruct;
        public bool BypassSurviveAtOne;
        public bool CannotCrit;
        public bool GuaranteedCritical;
        public bool CannotBlock;
        public DamagePolicy Clone()
        {
            var copy = (DamagePolicy)MemberwiseClone();
            copy.AuthoredProfile = AuthoredProfile?.Clone();
            return copy;
        }
    }

    [Serializable]
    public sealed class DamagePacket
    {
        public int HitCount = 1;
        public int HitIndex = 1;
        public int BaseAmount;
        public int CoefficientBp = 10000;
        public int KeywordFactorBp = 10000;
        public int VarianceBp = 10000;
        public DamagePolicy Policy = new DamagePolicy();
        public DamagePacket Clone() => new DamagePacket { BaseAmount = BaseAmount, CoefficientBp = CoefficientBp,
            KeywordFactorBp = KeywordFactorBp, VarianceBp = VarianceBp, HitCount = HitCount, HitIndex = HitIndex,
            Policy = Policy == null ? null : Policy.Clone() };
    }

    [Serializable]
    public sealed class DamageResult
    {
        public int FormulaDamage;
        public int ConstructAbsorbed;
        public int ShieldAbsorbed;
        public int HpDirectedDamage;
        public bool AllocationSurviveAtOne;
        public int CalculatedDamage;
        public int ShieldLost;
        public int HealthLost;
        public int RemainingHealth;
        public int RemainingShield;
        public bool WasCritical;
        public bool WasBlocked;
        public bool WasEndured;
        public bool WasDamageImmune;
        public bool Executed;
        public bool WasCapped;
    }

    /// <summary>Non-recursive effect payload shared by root effects and sequence steps.</summary>
    /// <summary>Declarative pre-draft revive aura (not a status buff; triggers after full death before sub-entry &amp; draft).</summary>
    [Serializable]
    public sealed class ReviveEffectRecipe
    {
        public const string DefaultGoldenWingsVfxKey = "revive.golden-wings";

        public string Id;
        public int HealthBp = 4000;
        public int MaxTriggersPerBattle = 1;
        public bool ResetToInitialFieldEntry = true;
        public string VfxKey = DefaultGoldenWingsVfxKey;
        public bool IsConfigured => !string.IsNullOrWhiteSpace(Id);
        public ReviveEffectRecipe Clone() => (ReviveEffectRecipe)MemberwiseClone();

        public List<string> Validate()
        {
            var errors = new List<string>();
            if (HealthBp < 1 || HealthBp > 10000)
                errors.Add("Revive health percentage must be between 1 and 10000 basis points.");
            if (MaxTriggersPerBattle < 1)
                errors.Add("Revive max triggers per battle must be at least 1.");
            return errors;
        }
    }

    [Serializable]
    public class EffectOperationDefinition
    {
        /// <summary>Ability-owned calculation command. Valid only in a BeforeDamage sequence step.</summary>
        [field: NonSerialized]
        public PassiveCommandDefinition Command { get; set; }
        public bool ShouldSerializeCommand() => Command != null;
        /// <summary>Optional packet payload for sequence damage; primary attacks keep their legacy fields.</summary>
        [field: NonSerialized]
        public DamageEffectRecipe DamageRecipe { get; set; }
        public DamageProfileDefinition DamageProfile;
        public bool Explosion;
        public string ConsumeTargetRecipeId;
        public int DamagePerConsumedStackBp;
        /// <summary>Snapshot the owner's layers at the first hit, after BeforeAction effects.</summary>
        public string SourceStackRecipeId;
        /// <summary>Source-layer contribution to the coefficient multiplier, in basis points per layer.</summary>
        public int SourceStackDamageBp;
        /// <summary>Zero leaves the per-stack coefficient unscaled; otherwise multiplies by explicit DOT Dealt.</summary>
        /// <summary>Scales explicit DOT Dealt as an increase to the stack multiplier's 1.0 baseline.</summary>
        public int SourceStackDotScaleBp;
        public bool ConsumeSourceStacks;
        public int OnKillSelfHealMaxHealthBp;
        public int OnKillSelfHealDamageDealtBp;
        public ElementId DamageElement;
        public ElementalApplicationDefinition ElementalApplication;
        public DamageAttackDefinition Attack = new DamageAttackDefinition();
        public SpreadDefinition Spread;
        public int DamageHitCount => Kind == EffectKind.Damage ? Attack?.ResolvedHitCount ?? 1 : 1;
        public string Id;
        public EffectKind Kind = EffectKind.Damage;
        public DamageFamily Family;
        public DotType DotType;
        public StatScaling Scaling;
        public StatId ScalingStat = StatId.Attack;
        public int Magnitude;
        public int CoefficientBp = 10000;
        public int KeywordFactorBp = 10000;
        public string KeywordId;
        public List<EffectConditionDefinition> Conditions = new List<EffectConditionDefinition>();
        public StatusRecipeDefinition StatusRecipe;
        public StatTransferRecipeDefinition StatTransfer;
        public ReviveEffectRecipe ReviveRecipe;
        // Native assets persist the authoritative entity graph in their Studio JSON payload.
        [field: NonSerialized]
        public BattleEntityDefinition Summon { get; set; }
        [field: NonSerialized]
        public BattleFieldDefinition Field { get; set; }
        public int StatusDurationOverride;
        public int StatusStackCount = 1;
        public int StatusPotencyBp;
        /// <summary>Authored status proc chance in basis points; 10000 is 100% and zero is 0%.</summary>
        public int StatusApplyChanceBp = 10000;
        /// <summary>Adds a fraction of the effect owner's current stat to the authored status proc chance.</summary>
        public StatId StatusApplyChanceBonusStat = StatId.CritChance;
        public int StatusApplyChanceBonusCoefficientBp;
        public EffectValueDefinition HealValue;
        public StatId HealScalingStat = StatId.Attack;
        public int HealCoefficientBp;
        public int PowerGaugeAmount;
        public bool DrainGaugePerRankReduced;
        public bool DrainGaugePerCardRemoved;
        public bool RemoveSingle;
        public string RemoveStatusTag;
        public bool ScaleStacksByRemovedCount;
        public bool ScalePotencyByRemovedCount;
        public bool UseTotalActionRemovedCount;
        public CastAbilityMode CastMode;
        public int CastSkillSlot = 1;
        public int CastCardRank = 1;
        public bool CastConsumePowerGauge;
        public bool CastDisallowNested;
        public bool CastAsCounter;
        public EffectTargetScope Target = EffectTargetScope.SelectedEnemy;
        /// <summary>Optional bounded target query overriding simple EffectTargetScope on sequence steps.</summary>
        [field: NonSerialized]
        public TargetQueryDefinition TargetQuery { get; set; }
        public bool ShouldSerializeTargetQuery() => TargetQuery != null;

        internal void CopyOperationTo(EffectOperationDefinition copy)
        {
            copy.Command = Command?.Clone();
            copy.DamageRecipe = DamageRecipe?.Clone();
            copy.DamageProfile = DamageProfile?.Clone();
            copy.Explosion = Explosion;
            copy.ConsumeTargetRecipeId = ConsumeTargetRecipeId;
            copy.DamagePerConsumedStackBp = DamagePerConsumedStackBp;
            copy.SourceStackRecipeId = SourceStackRecipeId;
            copy.SourceStackDamageBp = SourceStackDamageBp;
            copy.SourceStackDotScaleBp = SourceStackDotScaleBp;
            copy.ConsumeSourceStacks = ConsumeSourceStacks;
            copy.OnKillSelfHealMaxHealthBp = OnKillSelfHealMaxHealthBp;
            copy.OnKillSelfHealDamageDealtBp = OnKillSelfHealDamageDealtBp;
            copy.DamageElement = DamageElement;
            copy.ElementalApplication = ElementalApplication?.IsConfigured == true ? ElementalApplication.Clone() : null;
            copy.Attack = Attack?.Clone() ?? new DamageAttackDefinition();
            copy.Spread = Spread?.Clone();
            copy.Id = Id;
            copy.Kind = Kind;
            copy.Family = Family;
            copy.Scaling = Scaling;
            copy.ScalingStat = ScalingStat;
            copy.Magnitude = Magnitude;
            copy.CoefficientBp = CoefficientBp;
            copy.KeywordFactorBp = KeywordFactorBp;
            copy.KeywordId = KeywordId;
            copy.Conditions = Conditions?.ConvertAll(c => c?.Clone()) ?? new List<EffectConditionDefinition>();
            copy.StatusRecipe = StatusRecipe?.Clone();
            copy.StatTransfer = StatTransfer?.Clone();
            copy.ReviveRecipe = ReviveRecipe?.Clone();
            copy.Summon = Summon?.Clone();
            copy.Field = Field?.Clone();
            copy.StatusDurationOverride = StatusDurationOverride;
            copy.StatusStackCount = StatusStackCount;
            copy.StatusPotencyBp = StatusPotencyBp;
            copy.StatusApplyChanceBp = StatusApplyChanceBp;
            copy.StatusApplyChanceBonusStat = StatusApplyChanceBonusStat;
            copy.StatusApplyChanceBonusCoefficientBp = StatusApplyChanceBonusCoefficientBp;
            copy.HealValue = HealValue?.IsConfigured == true ? HealValue.Clone() : null;
            copy.HealScalingStat = HealScalingStat;
            copy.HealCoefficientBp = HealCoefficientBp;
            copy.PowerGaugeAmount = PowerGaugeAmount;
            copy.DrainGaugePerRankReduced = DrainGaugePerRankReduced;
            copy.DrainGaugePerCardRemoved = DrainGaugePerCardRemoved;
            copy.RemoveSingle = RemoveSingle;
            copy.RemoveStatusTag = RemoveStatusTag;
            copy.ScaleStacksByRemovedCount = ScaleStacksByRemovedCount;
            copy.ScalePotencyByRemovedCount = ScalePotencyByRemovedCount;
            copy.UseTotalActionRemovedCount = UseTotalActionRemovedCount;
            copy.Target = Target;
            copy.TargetQuery = TargetQuery?.Clone();
            copy.CastMode = CastMode;
            copy.CastSkillSlot = CastSkillSlot;
            copy.CastCardRank = CastCardRank;
            copy.CastConsumePowerGauge = CastConsumePowerGauge;
            copy.CastDisallowNested = CastDisallowNested;
            copy.CastAsCounter = CastAsCounter;
        }

        public EffectDefinition ToEffectDefinition()
        {
            var copy = new EffectDefinition();
            CopyOperationTo(copy);
            return copy;
        }

        public EffectOperationDefinition CloneOperation()
        {
            var copy = new EffectOperationDefinition();
            CopyOperationTo(copy);
            return copy;
        }
    }

    [Serializable]
    public sealed class EffectDefinition : EffectOperationDefinition
    {
        public List<CardTargetingRuleDefinition> TargetingRules = new List<CardTargetingRuleDefinition>();
        public bool ShouldSerializeTargetingRules() => TargetingRules?.Count > 0;
        /// <summary>Extra damage dealt when this card hits a target with attribute advantage, in basis points.</summary>
        public int AttributeAdvantageDamageBonusBp;
        public List<CardEffectBatchDefinition> Batches = new List<CardEffectBatchDefinition>();
        // Sequence steps use EffectStepDefinition, which cannot contain another Sequence.
        // This keeps Unity's serialized graph finite while preserving one authored step layer.
        public List<CardEffectStep> Sequence = new List<CardEffectStep>();

        public EffectDefinition Clone()
        {
            var copy = new EffectDefinition();
            CopyOperationTo(copy);
            if (TargetingRules != null) foreach (var rule in TargetingRules) copy.TargetingRules.Add(rule?.Clone());
            copy.AttributeAdvantageDamageBonusBp = AttributeAdvantageDamageBonusBp;
            if (Batches != null) foreach (var batch in Batches) copy.Batches.Add(batch?.Clone());
            if (Sequence != null) foreach (var step in Sequence) copy.Sequence.Add(step == null ? null : step.Clone());
            ElementalApplicationDefinition.Upgrade(copy);
            return copy;
        }
    }

    [Serializable]
    public sealed class EffectStepDefinition : EffectOperationDefinition
    {
        public EffectStepDefinition Clone()
        {
            var copy = new EffectStepDefinition();
            CopyOperationTo(copy);
            return copy;
        }

        public static EffectStepDefinition From(EffectOperationDefinition source)
        {
            if (source == null) return null;
            var copy = new EffectStepDefinition();
            source.CopyOperationTo(copy);
            return copy;
        }
    }

    [Serializable]
    public sealed class CardEffectStep
    {
        public CardEffectTiming Timing = CardEffectTiming.Damaging;
        public string BatchId;
        public EffectOperationDefinition Effect;
        public CardEffectStep Clone() => new CardEffectStep { Timing = Timing,
            BatchId = BatchId,
            Effect = Effect == null ? null : Effect.CloneOperation() };
    }

    [Serializable]
    public sealed class CardEffectBatchDefinition
    {
        public string Id;
        public int ApplyChanceBp = 10000;
        public CardEffectBatchDefinition Clone() => (CardEffectBatchDefinition)MemberwiseClone();
    }

    [Serializable]
    public sealed class StatModifierDefinition
    {
        public ModifierTarget Target = ModifierTarget.Stat;
        public StatId Stat;
        public StatBundleKind Bundle;
        public DamageFamily Family;
        public ModifierOperation Operation;
        public int Amount;
        /// <summary>Zero is constant; otherwise Amount applies per this many basis points of the status owner's missing HP.</summary>
        public int MissingHealthStepBp;
        public ElementId Element;
        public string EntityDefinitionId;
        /// <summary>Optional flat amount derived from the status applier's stat snapshot.</summary>
        public StatId AdditiveSourceStat = StatId.Defense;
        public int AdditiveSourceStatCoefficientBp;
        public bool ScaleByStatusPotency;
        public int PotencyCoefficientBp = 10000;
        public bool ScaleByTargetDebuffCount;
        // Runtime stat transfers snapshot a final stat amount. This keeps other percent modifiers
        // from scaling that transferred amount a second time.
        public bool ApplyAfterModifiers;

        // Unity drops enum fields when this object is nested past its serialization depth limit
        // (for example Passive Command -> Effect -> Status -> Inline Recipe -> Modifiers).
        // These integer mirrors remain serializable at that depth. Editor drawers use them only
        // when the corresponding enum SerializedProperty is unavailable.
        public int SerializedTarget = -1;
        public int SerializedStat = -1;
        public int SerializedBundle = -1;
        public int SerializedFamily = -1;
        public int SerializedOperation = -1;
        public int SerializedElement = -1;
        public int SerializedDotType = -1;
        public DotType DotType;
        public int SerializedReaction = -1;
        public ElementalReactionId Reaction;

        private ModifierTarget AuthoredTarget => SerializedTarget >= 0 ? (ModifierTarget)SerializedTarget : Target;
        public bool IsLegacyDotDealt => AuthoredTarget == ModifierTarget.FinalDamageDealt && ResolvedFamily == DamageFamily.DamageOverTime;
        public ModifierTarget ResolvedTarget => IsLegacyDotDealt ? ModifierTarget.Stat : AuthoredTarget;
        public StatId ResolvedStat => IsLegacyDotDealt ? StatId.DamageOverTimeDealt : SerializedStat >= 0 ? (StatId)SerializedStat : Stat;
        public StatBundleKind ResolvedBundle => SerializedBundle >= 0 ? (StatBundleKind)SerializedBundle : Bundle;
        public DamageFamily ResolvedFamily => SerializedFamily >= 0 ? (DamageFamily)SerializedFamily : Family;
        public ModifierOperation ResolvedOperation => IsLegacyDotDealt ? ModifierOperation.PercentagePoints :
            SerializedOperation >= 0 ? (ModifierOperation)SerializedOperation : Operation;
        public ElementId ResolvedElement => SerializedElement >= 0 ? (ElementId)SerializedElement : Element;
        public DotType ResolvedDotType => SerializedDotType >= 0 ? (DotType)SerializedDotType : DotType;
        public ElementalReactionId ResolvedReaction => SerializedReaction >= 0 ? (ElementalReactionId)SerializedReaction : Reaction;

        public StatModifierDefinition Clone() => (StatModifierDefinition)MemberwiseClone();
    }

    /// <summary>Defines which stats a bundle modifier affects and the operation used for each member.</summary>
    public static class StatBundleRules
    {
        public static bool Contains(StatBundleKind bundle, StatId stat)
        {
            switch (bundle)
            {
                case StatBundleKind.AttackRelated:
                    return stat == StatId.Attack || stat == StatId.Pierce || stat == StatId.CritChance || stat == StatId.CritDamage;
                case StatBundleKind.DefenseRelated:
                    return stat == StatId.Defense || stat == StatId.CritResistance || stat == StatId.CritDefense || stat == StatId.Resistance;
                case StatBundleKind.HpRelated:
                    return stat == StatId.MaxHealth || stat == StatId.Regeneration || stat == StatId.Recovery || stat == StatId.LifeSteal;
                case StatBundleKind.BasicStats:
                    return stat == StatId.Attack || stat == StatId.Defense || stat == StatId.MaxHealth;
                case StatBundleKind.AllStats:
                    return stat == StatId.Attack || stat == StatId.Defense || stat == StatId.MaxHealth ||
                        stat == StatId.Pierce || stat == StatId.Resistance || stat == StatId.Regeneration ||
                        stat == StatId.CritChance || stat == StatId.CritDamage || stat == StatId.CritResistance ||
                        stat == StatId.CritDefense || stat == StatId.Recovery || stat == StatId.LifeSteal;
                default:
                    return false;
            }
        }

        public static ModifierOperation OperationFor(StatId stat) =>
            stat == StatId.Attack || stat == StatId.Defense || stat == StatId.MaxHealth
                ? ModifierOperation.PercentOfBase
                : ModifierOperation.PercentagePoints;
    }

    [Serializable]
    public sealed class PassiveTriggerDefinition
    {
        public EffectTrigger Trigger;
        public string RequiredTag;
        public int RequiredStackCount;
        public List<EffectConditionDefinition> Conditions = new List<EffectConditionDefinition>();
        public List<CardEffectOperationDefinition> Operations = new List<CardEffectOperationDefinition>();
        public List<EffectDefinition> Effects = new List<EffectDefinition>();
        public PassiveTriggerDefinition Clone()
        {
            var copy = new PassiveTriggerDefinition { Trigger = Trigger, RequiredTag = RequiredTag, RequiredStackCount = RequiredStackCount };
            if (Conditions != null) foreach (var condition in Conditions) copy.Conditions.Add(condition?.Clone());
            if (Operations != null) foreach (var operation in Operations) copy.Operations.Add(operation?.Clone());
            if (Effects != null) foreach (var effect in Effects) copy.Effects.Add(effect == null ? null : effect.Clone());
            return copy;
        }
    }

    [Serializable]
    public sealed class PassiveDefinition
    {
        public List<string> BattleTraitGrants = new List<string>();
        public List<CombatPolicyDefinition> Policies = new List<CombatPolicyDefinition>();
        public CombatSupportDefinition Support;
        public string Id;
        public List<PassiveAuraDefinition> Auras = new List<PassiveAuraDefinition>();
        public List<PassiveReactionDefinition> Reactions = new List<PassiveReactionDefinition>();
        public List<PassiveTriggerDefinition> Triggers = new List<PassiveTriggerDefinition>();
        public PassiveDefinition Clone()
        {
            var copy = new PassiveDefinition { Id = Id, Support = Support?.IsConfigured == true ? Support.Clone() : null };
            if (BattleTraitGrants != null) copy.BattleTraitGrants.AddRange(BattleTraitGrants);
            if (Policies != null) foreach (var policy in Policies) copy.Policies.Add(policy?.Clone());
            if (Auras != null) foreach (var aura in Auras) copy.Auras.Add(aura?.Clone());
            if (Reactions != null) foreach (var reaction in Reactions) copy.Reactions.Add(reaction?.Clone());
            if (Triggers != null) foreach (var trigger in Triggers) copy.Triggers.Add(trigger == null ? null : trigger.Clone());
            return copy;
        }
    }

    [Serializable]
    public sealed class SkillRankDefinition
    {
        public int Rank;
        public bool HasCardKind;
        public CardCategory Category;
        public bool HasTargetOverride;
        public EffectTargetScope TargetScope;
        public EffectDefinition Effect;
        public string DescriptionKey;
        public string Description;
        public string SourceDescription;
        public SourceProvenance Provenance;
        public AuthoredDescription Wording;
        public SkillRankDefinition Clone() => new SkillRankDefinition { Rank = Rank, HasCardKind = HasCardKind, Category = Category, HasTargetOverride = HasTargetOverride, TargetScope = TargetScope, Effect = Effect == null ? null : Effect.Clone(),
            DescriptionKey = DescriptionKey, Description = Description, SourceDescription = SourceDescription, Provenance = Provenance, Wording = Wording?.Clone() };
    }

    [Serializable]
    public sealed class SkillDefinition
    {
        public string Id;
        public int Slot;
        public CardCategory Category;
        /// <summary>When true, even Attack is explicit and SourceType is only metadata.</summary>
        public bool HasAuthoredCategory;
        public EffectTargetScope TargetScope = EffectTargetScope.SelectedEnemy;
        /// <summary>Shared hit choreography and damage target for every rank and damage step in this skill.</summary>
        public DamageAttackDefinition DamageAnimation;
        public string SourceTarget;
        public string SourceType;
        public string SourceEffectTags;
        public List<SkillRankDefinition> Ranks = new List<SkillRankDefinition>();
        public List<AbilityVariantDefinition> Variants = new List<AbilityVariantDefinition>();
        public List<AbilityValueOverride> ValueOverrides = new List<AbilityValueOverride>();
        public SkillDefinition Clone()
        {
            var copy = new SkillDefinition { Id = Id, Slot = Slot, Category = Category, HasAuthoredCategory = HasAuthoredCategory, TargetScope = TargetScope,
                DamageAnimation = DamageAnimation?.Clone(),
                SourceTarget = SourceTarget, SourceType = SourceType, SourceEffectTags = SourceEffectTags };
            if (Ranks != null) foreach (var rank in Ranks) copy.Ranks.Add(rank == null ? null : rank.Clone());
            if (Variants != null) foreach (var variant in Variants) copy.Variants.Add(variant?.Clone());
            if (ValueOverrides != null) foreach (var value in ValueOverrides) copy.ValueOverrides.Add(value?.Clone());
            return copy;
        }
    }

    [Serializable]
    public sealed class UltimateTierDefinition
    {
        public CardCategory Category;
        public int Tier;
        public string SourceLabel;
        public string Description;
        public string SourceDescription;
        public EffectDefinition Effect;
        public SourceProvenance Provenance;
        public AuthoredDescription Wording;
        public UltimateTierDefinition Clone() => new UltimateTierDefinition { Tier = Tier, SourceLabel = SourceLabel, Category = Category,
            Description = Description, SourceDescription = SourceDescription, Effect = Effect == null ? null : Effect.Clone(), Provenance = Provenance, Wording = Wording?.Clone() };
    }

    [Serializable]
    public sealed class SourceStatField
    {
        public string StatId;
        public string SourceField;
        public float SourceValue;
        public string Unit;
        public string Provenance;
        public float Value;
        public SourceStatField Clone() => (SourceStatField)MemberwiseClone();
    }

    [Serializable]
    public sealed class PassiveSourceDefinition
    {
        public string SourceType;
        public string Description;
        public string Restriction;
        public string Provenance;
        public AuthoredDescription Wording;
        public PassiveSourceDefinition Clone() { var copy = (PassiveSourceDefinition)MemberwiseClone(); copy.Wording = Wording?.Clone(); return copy; }
    }

    [Serializable]
    public sealed class HolyRelicSourceDefinition
    {
        public string Description;
        public bool EnabledInPrototype;
        public string Provenance;
        public HolyRelicSourceDefinition Clone() => (HolyRelicSourceDefinition)MemberwiseClone();
    }

    [Serializable]
    public sealed class CharacterDefinition
    {
        public int CategoryId;
        public CharacterMainPhase MainPhase;
        public CharacterSubPhase SubPhase;
        public int SchemaVersion = 1;
        public bool RuntimeReady;
        public string Id;
        public string SourceId;
        public int SourceRecord;
        public string DisplayName;
        public string FamilyId;
        public string Role;
        public string SeriesId;
        public string AttributeId;
        public string RarityId;
        public List<string> TraitIds = new List<string>();
        public StatBlock BaseStats = new StatBlock();
        public CharacterStatGrowth StatGrowth = new CharacterStatGrowth();
        public List<FightingAllstar.Core.Run.ArtifactInstance> ArtifactLoadout = new List<FightingAllstar.Core.Run.ArtifactInstance>();
        public List<SkillDefinition> Skills = new List<SkillDefinition>();
        public string PassiveId;
        public PassiveSourceDefinition PassiveSource;
        public PassiveDefinition Passive;
        public HolyRelicSourceDefinition HolyRelicSource;
        public List<string> ReviewNotes = new List<string>();
        public List<string> SourceTraits = new List<string>();
        public List<SourceStatField> SourceStats = new List<SourceStatField>();
        public List<UltimateTierDefinition> UltimateTiers = new List<UltimateTierDefinition>();
        /// <summary>Shared card settings for the Ultimate C0–C5 progression.</summary>
        public bool HasUltimateCardSettings;
        public CardCategory UltimateCategory = CardCategory.Attack;
        public EffectTargetScope UltimateTargetScope = EffectTargetScope.SelectedEnemy;
        public DamageAttackDefinition UltimateDamageAnimation;
        public SourceProvenance StatsProvenance;
        public CharacterDefinition Clone()
        {
            var copy = new CharacterDefinition { SchemaVersion = SchemaVersion, RuntimeReady = RuntimeReady, Id = Id, SourceId = SourceId,
                CategoryId = CategoryId, MainPhase = MainPhase, SubPhase = SubPhase, SourceRecord = SourceRecord, DisplayName = DisplayName, FamilyId = FamilyId, Role = Role,
                SeriesId = SeriesId, AttributeId = AttributeId, RarityId = RarityId, BaseStats = BaseStats == null ? null : BaseStats.Clone(),
                PassiveId = PassiveId, StatsProvenance = StatsProvenance, StatGrowth = StatGrowth?.Clone(),
                HasUltimateCardSettings = HasUltimateCardSettings, UltimateCategory = UltimateCategory,
                UltimateTargetScope = UltimateTargetScope, UltimateDamageAnimation = UltimateDamageAnimation?.Clone() };
            if (TraitIds != null) copy.TraitIds.AddRange(TraitIds);
            if (ArtifactLoadout != null) foreach (var artifact in ArtifactLoadout) copy.ArtifactLoadout.Add(artifact?.Clone());
            if (SourceTraits != null) copy.SourceTraits.AddRange(SourceTraits);
            if (ReviewNotes != null) copy.ReviewNotes.AddRange(ReviewNotes);
            copy.PassiveSource = PassiveSource == null ? null : PassiveSource.Clone();
            copy.Passive = Passive == null ? null : Passive.Clone();
            copy.HolyRelicSource = HolyRelicSource == null ? null : HolyRelicSource.Clone();
            if (SourceStats != null) foreach (var stat in SourceStats) copy.SourceStats.Add(stat == null ? null : stat.Clone());
            if (Skills != null) foreach (var skill in Skills) copy.Skills.Add(skill == null ? null : skill.Clone());
            if (UltimateTiers != null) foreach (var tier in UltimateTiers) copy.UltimateTiers.Add(tier == null ? null : tier.Clone());
            return copy;
        }
    }

    [Serializable]
    public sealed class ContentCatalog
    {
        public ElementalRuleSet ElementalRules;
        public int SchemaVersion = 1;
        public string ContentVersion;
        public string ContentHash;
        public List<CharacterDefinition> Characters = new List<CharacterDefinition>();
        public List<StatusRecipeDefinition> StatusRecipes = new List<StatusRecipeDefinition>();
        public List<AttackEffectRecipeDefinition> AttackEffectRecipes = new List<AttackEffectRecipeDefinition>();
        public List<CardEffectRecipeDefinition> CardEffectRecipes = new List<CardEffectRecipeDefinition>();
    }

    public static class ContentValidator
    {
        public static List<string> Validate(ContentCatalog catalog, bool requireRuntimeReady = true)
        {
            var errors = new List<string>();
            if (catalog == null) { errors.Add("Catalog is missing."); return errors; }
            if (catalog.SchemaVersion != 1) errors.Add("Unsupported catalog schema version.");
            errors.AddRange(ElementalContentValidator.Validate(catalog.ElementalRules, catalog.StatusRecipes));
            errors.AddRange(EffectRecipeValidator.Validate(catalog.StatusRecipes, catalog.CardEffectRecipes,
                catalog.AttackEffectRecipes));
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var draftCount = 0;
            foreach (var fighter in catalog.Characters)
            {
                if (fighter == null) { errors.Add("Catalog contains a null character."); continue; }
                errors.AddRange(PassiveRuleValidator.Validate(fighter.Passive));
                errors.AddRange(SkillEffectValidator.Validate(fighter));
                errors.AddRange(ElementalContentValidator.Validate(fighter, catalog.ElementalRules));
                if (string.IsNullOrWhiteSpace(fighter.Id)) errors.Add("Character has no stable definition id.");
                else if (!ids.Add(fighter.Id)) errors.Add("Duplicate character id: " + fighter.Id);
                if (string.IsNullOrWhiteSpace(fighter.SourceId)) errors.Add(fighter.Id + " has no source id.");
                if (fighter.BaseStats == null || fighter.BaseStats.Attack < 0 || fighter.BaseStats.Defense < 0 || fighter.BaseStats.MaxHealth <= 0)
                    errors.Add(fighter.Id + " has invalid base stats.");
                if (fighter.Skills == null || fighter.Skills.Count != 2) errors.Add(fighter.Id + " must define exactly two skills.");
                else
                {
                    var slots = new HashSet<int>();
                    foreach (var skill in fighter.Skills)
                    {
                        if (skill == null || string.IsNullOrWhiteSpace(skill.Id)) { errors.Add(fighter.Id + " has a skill without a stable id."); continue; }
                        if (skill.Slot < 1 || skill.Slot > 2 || !slots.Add(skill.Slot)) errors.Add(skill.Id + " has an invalid or duplicate slot.");
                        ValidateRanks(fighter.Id, skill.Ranks, errors);
                    }
                }
                if (string.IsNullOrWhiteSpace(fighter.PassiveId)) errors.Add(fighter.Id + " has no passive definition id.");
                if (fighter.UltimateTiers == null || fighter.UltimateTiers.Count != 6) errors.Add(fighter.Id + " must define all six C0-C5 ultimate tiers.");
                else for (var i = 0; i < fighter.UltimateTiers.Count; i++)
                    if (fighter.UltimateTiers[i] == null || fighter.UltimateTiers[i].Tier != i || fighter.UltimateTiers[i].Effect == null)
                        errors.Add(fighter.Id + " has an incomplete or out-of-order ultimate tier at " + i + ".");
                if (requireRuntimeReady && !fighter.RuntimeReady) draftCount++;
            }
            if (draftCount > 0)
                errors.Add(draftCount + " character" + (draftCount == 1 ? " is" : "s are") +
                    " still marked as draft and cannot be loaded at runtime.");
            return errors;
        }

        private static void ValidateRanks(string fighterId, List<SkillRankDefinition> ranks, List<string> errors)
        {
            if (ranks == null || ranks.Count != 3) { errors.Add(fighterId + " skill must define ranks 1-3."); return; }
            for (var i = 0; i < 3; i++)
                if (ranks[i] == null || ranks[i].Rank != i + 1 || ranks[i].Effect == null)
                    errors.Add(fighterId + " skill has an incomplete or out-of-order rank at " + (i + 1) + ".");
        }
    }

    /// <summary>Checks WIP authoring completeness without pretending that source prose is executable gameplay.</summary>
    public static class ContentAuthoringValidator
    {
        public static List<string> ValidateDrafts(ContentCatalog catalog)
        {
            var errors = new List<string>();
            if (catalog == null) { errors.Add("Catalog is missing."); return errors; }
            if (catalog.Characters == null) { errors.Add("Catalog character list is missing."); return errors; }
            if (catalog.Characters.Count != 29) errors.Add("WIP roster catalog must contain all 29 source characters.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var sourceIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var fighter in catalog.Characters)
            {
                if (fighter == null) { errors.Add("Catalog contains a null character."); continue; }
                if (string.IsNullOrWhiteSpace(fighter.Id) || !ids.Add(fighter.Id)) errors.Add("Character has a missing or duplicate stable id: " + fighter.Id);
                if (string.IsNullOrWhiteSpace(fighter.SourceId) || !sourceIds.Add(fighter.SourceId)) errors.Add(fighter.Id + " has a missing or duplicate source id.");
                if (fighter.RuntimeReady) errors.Add(fighter.Id + " must remain a draft until its effects are executable.");
                if (fighter.BaseStats == null || fighter.BaseStats.Attack < 0 || fighter.BaseStats.Defense < 0 || fighter.BaseStats.MaxHealth <= 0)
                    errors.Add(fighter.Id + " has invalid normalized stats.");
                if (fighter.SourceStats == null || fighter.SourceStats.Count != 19) errors.Add(fighter.Id + " must retain all 19 source stat records.");
                if (fighter.PassiveSource == null || string.IsNullOrWhiteSpace(fighter.PassiveSource.Description)) errors.Add(fighter.Id + " is missing its source passive text.");
                if (fighter.Skills == null || fighter.Skills.Count != 2) errors.Add(fighter.Id + " must retain both source cards.");
                else foreach (var skill in fighter.Skills)
                {
                    if (skill == null || skill.Ranks == null || skill.Ranks.Count != 3) { errors.Add(fighter.Id + " has an incomplete source card."); continue; }
                    for (var i = 0; i < 3; i++)
                        if (skill.Ranks[i] == null || skill.Ranks[i].Rank != i + 1 || string.IsNullOrWhiteSpace(skill.Ranks[i].SourceDescription))
                            errors.Add(fighter.Id + " has an incomplete source card rank.");
                }
                if (fighter.UltimateTiers == null || fighter.UltimateTiers.Count != 6) errors.Add(fighter.Id + " must retain all six source constellation tiers.");
                else for (var i = 0; i < 6; i++)
                    if (fighter.UltimateTiers[i] == null || fighter.UltimateTiers[i].Tier != i || string.IsNullOrWhiteSpace(fighter.UltimateTiers[i].SourceDescription))
                        errors.Add(fighter.Id + " has an incomplete source constellation tier.");
            }
            return errors;
        }
    }

    public static class ContentAliases
    {
        public static string NormalizeStat(string value)
        {
            if (value == null) return string.Empty;
            switch (value.Trim().Replace("_", "").Replace(" ", "").ToLowerInvariant())
            {
                case "evasion": return "Evade";
                case "penetration": return "Perception";
                case "crowdcontrol": return "Control";
                case "regenerate": return "Regeneration";
                case "resistence": return "Resistance";
                default: return value.Trim();
            }
        }
    }
}
