namespace FightingAllstar.Core.Combat
{
    /// <summary>Presentation grouping only; authoritative event order stays intact.</summary>
    public static class ImpactPresentationRules
    {
        public static bool IsFeedback(BattleEventKind kind) =>
            kind == BattleEventKind.DamageApplied || kind == BattleEventKind.HealApplied ||
            kind == BattleEventKind.StatusApplied || kind == BattleEventKind.StatusRemoved ||
            kind == BattleEventKind.PassiveTriggered || kind == BattleEventKind.PassiveStatsChanged ||
            kind == BattleEventKind.PowerGaugeChanged || kind == BattleEventKind.AttackEvaded ||
            kind == BattleEventKind.StatusImmuned || kind == BattleEventKind.StatusesChanged ||
            kind == BattleEventKind.RecoveryBlocked || kind == BattleEventKind.StatusWeaker ||
            kind == BattleEventKind.ElementalReactionTriggered || kind == BattleEventKind.ElementStatusApplied ||
            kind == BattleEventKind.ElementStatusesChanged;

        public static bool IsImpactMember(BattleEvent fact) => fact != null &&
            (IsFeedback(fact.Kind) || fact.ImpactBatchId > 0 &&
                (fact.Kind == BattleEventKind.EntityAbsorbedDamage || fact.Kind == BattleEventKind.EntityRemoved));
    }
}
