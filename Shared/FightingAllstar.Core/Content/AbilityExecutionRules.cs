using System;
using System.Collections.Generic;

namespace FightingAllstar.Core.Content
{
    public enum CardTargetingRuleKind { IgnoreTaunt, AutoTargetLowestHealthEnemy }

    /// <summary>Ability-owned selection policy, evaluated before choosing a target and again at execution.</summary>
    [Serializable]
    public sealed class CardTargetingRuleDefinition
    {
        public string Id;
        public CardTargetingRuleKind Kind;
        public List<EffectConditionDefinition> Conditions = new List<EffectConditionDefinition>();
        public CardTargetingRuleDefinition Clone() => new CardTargetingRuleDefinition { Id = Id, Kind = Kind,
            Conditions = Conditions?.ConvertAll(c => c?.Clone()) ?? new List<EffectConditionDefinition>() };
    }

    public static class AttackCommandRules
    {
        public static bool IsSupported(PassiveCommandKind kind) =>
            kind == PassiveCommandKind.IncreaseCurrentAttackPercent ||
            kind == PassiveCommandKind.IncreaseCurrentCritChancePercent ||
            kind == PassiveCommandKind.GuaranteeCurrentCritical ||
            kind == PassiveCommandKind.IncreaseCurrentDamageDealtPercent ||
            kind == PassiveCommandKind.IgnoreCurrentTargetCritDefensePercent ||
            kind == PassiveCommandKind.IncreaseCurrentDamageDealtByBaseStatPercent ||
            kind == PassiveCommandKind.IncreaseCurrentDamageDealtByEffectiveStatPercent ||
            kind == PassiveCommandKind.PreventCurrentBlock ||
            kind == PassiveCommandKind.IncreaseCurrentDefenderBasicStatsPercent ||
            kind == PassiveCommandKind.ApplyCurrentDamageProfile;
    }
}
