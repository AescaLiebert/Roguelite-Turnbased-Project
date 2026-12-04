using System;
using System.Collections.Generic;
using System.Linq;

namespace FightingAllstar.Core.Content
{
    public static class FranchiseTraits
    {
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
            return id == "trait.series-kof" ? "trait.kof" : id;
        }
    }
}
