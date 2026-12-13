using System.Collections.Generic;
using FightingAllstar.Core.Content;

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

        public static bool IsReflectedDamage(BattleEvent fact) => fact?.Kind == BattleEventKind.DamageApplied &&
            (fact.DamageOrigin == ElementalDamageOrigin.Reflection || fact.ReflectionContributions != null);

        public static HashSet<BattleEvent> FindDefeatImpacts(IReadOnlyList<BattleEvent> events)
        {
            var pending = new Dictionary<string, BattleEvent>();
            var confirmed = new HashSet<BattleEvent>();
            foreach (var item in events)
            {
                switch (item.Kind)
                {
                    case BattleEventKind.DamageApplied when !item.WasDamageImmune && !string.IsNullOrEmpty(item.TargetId):
                        if (item.HealthAfter > 0)
                        {
                            pending.Remove(item.TargetId);
                            break;
                        }
                        pending.TryGetValue(item.TargetId, out var previous);
                        // Multi-hit cards keep hitting defeated targets until the authored combo ends.
                        var comboContinues = previous != null && item.HitCount > 1 &&
                            item.HitIndex > previous.HitIndex && item.CardId == previous.CardId &&
                            item.SourceId == previous.SourceId;
                        if (item.HealthLost > 0 || comboContinues || previous == null && item.Amount > 0)
                            pending[item.TargetId] = item;
                        break;
                    case BattleEventKind.HealApplied:
                    case BattleEventKind.PassiveStatsChanged:
                        if (item.HealthAfter > 0 && !string.IsNullOrEmpty(item.TargetId))
                            pending.Remove(item.TargetId);
                        break;
                    case BattleEventKind.FighterDefeated when !string.IsNullOrEmpty(item.SourceId):
                        // Defeat may be emitted after follow-up, entity, or status-resolution events.
                        if (pending.TryGetValue(item.SourceId, out var impact)) confirmed.Add(impact);
                        pending.Remove(item.SourceId);
                        break;
                }
            }
            return confirmed;
        }

        public static bool SharesImpactBatch(BattleEvent first, BattleEvent next) =>
            first.ImpactBatchId == next.ImpactBatchId ||
            first.DamageOrigin != ElementalDamageOrigin.Reflection && next.DamageOrigin != ElementalDamageOrigin.Reflection &&
            (first.ImpactBatchId == 0 || next.ImpactBatchId == 0);
    }
}
