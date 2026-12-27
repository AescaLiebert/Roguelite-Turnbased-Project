using System;
using System.Collections.Generic;
using System.Linq;

namespace FightingAllstar.Core.Content
{
    public static class FranchiseTraits
    {
        // A fighter's visual series can identify a particular release (e.g. KOF '96).
        // Inventory stacks are shared across releases of the same franchise.
        public static string MaterialSeriesId(IEnumerable<string> traitIds)
        {
            if (traitIds == null) return null;
            foreach (var trait in traitIds)
            {
                switch (CanonicalId(trait))
                {
                    case "trait.kof": return "series.kof";
                    case "trait.tekken": return "series.tekken";
                    case "trait.soul-calibur": return "series.soulcalibur";
                    case "trait.genshin-impact": return "series.genshin-impact";
                    case "trait.opm": return "series.opm";
                    case "trait.doa": return "series.doa";
                    case "trait.street-fighter": return "series.street-fighter";
                    case "trait.guilty-gear": return "series.guilty-gear";
                }
            }
            return null;
        }

        public static string FromSeriesId(string seriesId)
        {
            var id = seriesId?.Trim().ToLowerInvariant();
            if (id == "series.sc" || id == "series.soulcalibur") return "trait.soul-calibur";
            return id?.StartsWith("series.", StringComparison.Ordinal) == true ? "trait." + id.Substring(7) : id;
        }

        public static bool Matches(IEnumerable<string> traitIds, string requiredTraitId)
        {
            var required = CanonicalId(requiredTraitId);
            return !string.IsNullOrEmpty(required) && traitIds?.Any(id => CanonicalId(id) == required) == true;
        }

        private static string CanonicalId(string traitId)
        {
            var id = traitId?.Trim().ToLowerInvariant();
            return id?.StartsWith("trait.series-", StringComparison.Ordinal) == true
                ? "trait." + id.Substring("trait.series-".Length) : id;
        }
    }
}
