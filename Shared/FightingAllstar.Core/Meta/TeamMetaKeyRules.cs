using System;
using System.Collections.Generic;
using System.Text;
using FightingAllstar.Core.Run;

namespace FightingAllstar.Core.Meta
{
    /// <summary>Builds phase-isolated bucket keys and canonical 3-active + 1-reserve team keys.</summary>
    public static class TeamMetaKeyRules
    {
        public const string DefaultContentVersion = "v1";
        public const string OpenCircuitSeriesKey = "open-circuit";
        public const string RouteModeKey = "route";
        public const string SeriesBossModeKey = "series-boss";

        public static string NormalizeSeriesKey(string seriesId)
        {
            var normalized = DungeonProfile.NormalizeSeriesId(seriesId);
            if (string.IsNullOrWhiteSpace(normalized) || normalized == "*")
                return OpenCircuitSeriesKey;
            return normalized;
        }

        public static string NormalizeModeKey(DungeonMode mode) =>
            mode == DungeonMode.SeriesChallengeBoss ? SeriesBossModeKey : RouteModeKey;

        public static string NormalizeContentVersion(string contentVersion) =>
            string.IsNullOrWhiteSpace(contentVersion) ? DefaultContentVersion : contentVersion.Trim().ToLowerInvariant();

        public static string BuildBucketKey(DungeonProfile profile, string contentVersion = DefaultContentVersion)
        {
            if (profile == null)
                return BuildBucketKey(null, 0, 0, DungeonMode.Route, contentVersion);
            return BuildBucketKey(profile.SeriesId, profile.Phase, profile.SubPhase, profile.Mode, contentVersion);
        }

        public static string BuildBucketKey(string seriesId, int phase, int subPhase, DungeonMode mode,
            string contentVersion = DefaultContentVersion)
        {
            var seriesKey = NormalizeSeriesKey(seriesId);
            var safePhase = Math.Max(0, phase);
            var safeSubPhase = Math.Max(0, subPhase);
            var modeKey = NormalizeModeKey(mode);
            var version = NormalizeContentVersion(contentVersion);
            return "meta:" + seriesKey + ":" + safePhase + ":" + safeSubPhase + ":" + modeKey + ":" + version;
        }

        /// <summary>
        /// Resolves the immediately preceding progression sub-phase:
        /// (phase, sub > 0) -> (phase, sub - 1); (phase > 1, 0) -> (phase - 1, 4).
        /// </summary>
        public static bool TryGetPreviousSubPhase(int phase, int subPhase, out int previousPhase, out int previousSubPhase)
        {
            previousPhase = 0;
            previousSubPhase = 0;
            if (phase < 1 || subPhase < 0 || subPhase > 4) return false;
            if (subPhase > 0)
            {
                previousPhase = phase;
                previousSubPhase = subPhase - 1;
                return true;
            }
            if (phase > 1)
            {
                previousPhase = phase - 1;
                previousSubPhase = 4;
                return true;
            }
            return false;
        }

        public static bool TryBuildPreviousBucketKey(DungeonProfile profile, string contentVersion, out string previousBucketKey)
        {
            previousBucketKey = null;
            if (profile == null) return false;
            if (!TryGetPreviousSubPhase(profile.Phase, profile.SubPhase, out var prevPhase, out var prevSub))
                return false;
            previousBucketKey = BuildBucketKey(profile.SeriesId, prevPhase, prevSub, profile.Mode, contentVersion);
            return true;
        }

        /// <summary>Converts a bucket key into a deterministic Windows/Android-safe filename (without extension).</summary>
        public static string ToSafeFileName(string bucketKey)
        {
            if (string.IsNullOrWhiteSpace(bucketKey)) return "meta_unknown";
            var sb = new StringBuilder(bucketKey.Length);
            for (var i = 0; i < bucketKey.Length; i++)
            {
                var c = bucketKey[i];
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_')
                    sb.Append(char.ToLowerInvariant(c));
                else
                    sb.Append('_');
            }
            return sb.ToString();
        }

        /// <summary>
        /// Canonicalizes a complete 4-fighter team ([active0, active1, active2, reserve]).
        /// Active order is sorted canonically while reserve remains distinct. Partial or duplicate teams return false.
        /// </summary>
        public static bool TryCanonicalizeTeam(IReadOnlyList<string> slots, out string canonicalTeamKey, out string[] normalizedSlots)
        {
            canonicalTeamKey = null;
            normalizedSlots = null;
            if (slots == null || slots.Count != 4) return false;

            var cleaned = new string[4];
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < 4; i++)
            {
                var id = slots[i]?.Trim();
                if (string.IsNullOrEmpty(id)) return false;
                if (!seen.Add(id)) return false;
                cleaned[i] = id;
            }

            var active = new[] { cleaned[0], cleaned[1], cleaned[2] };
            Array.Sort(active, StringComparer.Ordinal);
            canonicalTeamKey = "act:" + active[0] + "," + active[1] + "," + active[2] + "|sub:" + cleaned[3];
            normalizedSlots = cleaned;
            return true;
        }

        /// <summary>
        /// Builds the canonical 3-active core key ("act:a,b,c"), ignoring the 4th Reserve slot.
        /// Used to group sibling 4th-slot variants for playoffs and best-sub consolidation.
        /// </summary>
        public static bool TryBuildActiveCoreKey(IReadOnlyList<string> slots, out string activeCoreKey)
        {
            activeCoreKey = null;
            if (slots == null || slots.Count < 3) return false;
            var active = new string[3];
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < 3; i++)
            {
                var id = slots[i]?.Trim();
                if (string.IsNullOrEmpty(id) || !seen.Add(id)) return false;
                active[i] = id;
            }
            Array.Sort(active, StringComparer.Ordinal);
            activeCoreKey = "act:" + active[0] + "," + active[1] + "," + active[2];
            return true;
        }
    }
}
