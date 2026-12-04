using System;
using System.Collections.Generic;
using FightingAllstar.Core.Combat;

namespace FightingAllstar.Core.Studio
{
    public enum BattleLabMetric { DamageDealt, Recovery, DamageReceived, ShieldAbsorbed }

    /// <summary>Totals from the battle's ordered event stream, keyed by runtime fighter ID.</summary>
    public sealed class BattleLabStatistics
    {
        private readonly Dictionary<string, long[]> totals = new Dictionary<string, long[]>(StringComparer.Ordinal);
        public long LastEventId { get; private set; }

        public bool Record(BattleEvent fact)
        {
            if (fact == null || fact.Id <= LastEventId) return false;
            LastEventId = fact.Id;
            switch (fact.Kind)
            {
                case BattleEventKind.DamageApplied:
                    if (fact.ReflectionContributions?.Count > 0)
                    {
                        foreach (var contribution in fact.ReflectionContributions)
                            Add(contribution.SourceId, BattleLabMetric.DamageDealt, contribution.HealthLost);
                    }
                    else Add(fact.SourceId, BattleLabMetric.DamageDealt, fact.HealthLost);
                    Add(fact.TargetId, BattleLabMetric.DamageReceived, fact.HealthLost);
                    Add(fact.TargetId, BattleLabMetric.ShieldAbsorbed, fact.ShieldLost);
                    return fact.HealthLost > 0 || fact.ShieldLost > 0;
                case BattleEventKind.HealApplied:
                    Add(fact.SourceId ?? fact.TargetId, BattleLabMetric.Recovery, fact.HealthRestored);
                    return fact.HealthRestored > 0;
                default:
                    return false;
            }
        }

        public long Get(string fighterId, BattleLabMetric metric) =>
            fighterId != null && totals.TryGetValue(fighterId, out var values) ? values[(int)metric] : 0;

        private void Add(string fighterId, BattleLabMetric metric, int amount)
        {
            if (string.IsNullOrEmpty(fighterId) || amount <= 0) return;
            if (!totals.TryGetValue(fighterId, out var values)) totals.Add(fighterId, values = new long[4]);
            values[(int)metric] += amount;
        }
    }
}
