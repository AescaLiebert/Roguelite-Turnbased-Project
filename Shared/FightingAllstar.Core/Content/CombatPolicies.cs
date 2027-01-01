using System;
using System.Collections.Generic;

namespace FightingAllstar.Core.Content
{
    public enum CombatPolicyKind { IncomingDamageCap, GaugeLossGuard, BeforeDefeat, StatReductionImmunity, UltimateGaugeCost, BasicStatRedistribution }

    /// <summary>Declarative interception owned by a passive. Caps limit HP-directed loss per committed contact.</summary>
    [Serializable]
    public sealed class CombatPolicyDefinition
    {
        public string Id;
        public int Priority;
        public CombatPolicyKind Kind;
        public PassiveGate Gate = new PassiveGate();
        public PassiveTargetFilter Targets;
        public List<EffectConditionDefinition> Conditions = new List<EffectConditionDefinition>();
        public int MaximumHealthDamageBp = 4900;
        public string ResourceKey;
        public int ResourceCost;
        public int HealMaxHealthBp = 5000;
        public StatId HealScalingStat = StatId.Defense;
        public int HealStatCoefficientBp;
        public bool CleanseDebuffs;
        public bool Bypassable = true;
        public int UltimateGaugeCost = 5;
        public int RedistributionStackBonusBp = 1000;
        public int RedistributionStackBudget = 3;
        public PassiveHudZone RedistributionHudZone = PassiveHudZone.SideVertical;

        public CombatPolicyDefinition Clone()
        {
            var copy = (CombatPolicyDefinition)MemberwiseClone();
            copy.Gate = Gate?.Clone();
            copy.Targets = Targets?.Clone();
            copy.Conditions = Conditions?.ConvertAll(c => c?.Clone()) ?? new List<EffectConditionDefinition>();
            return copy;
        }
    }

    /// <summary>Explicit damage semantics. A null profile preserves the legacy family behavior.</summary>
    [Serializable]
    public sealed class DamageProfileDefinition
    {
        public string Id;
        public bool ExplicitTrueDamage;
        public bool GuaranteedCritical;
        public bool CannotCrit;
        public bool CannotBlock;
        public int TrueDamageBonusBp = 2000;
        public bool BypassDefense;
        public bool BypassResistance;
        public bool BypassGenericReduction;
        public bool BypassFinalReduction;
        public bool BypassShield;
        public bool BypassConstruct;
        public bool BypassDamageCap;
        public bool BypassFatalSave;
        public DamageProfileDefinition Clone() => (DamageProfileDefinition)MemberwiseClone();
    }
}
