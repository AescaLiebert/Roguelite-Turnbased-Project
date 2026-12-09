using System;
using System.Collections.Generic;
using FightingAllstar.Contracts.Meta;

namespace FightingAllstar.Core.Meta
{
    public enum TeamSuggestionFilterMode
    {
        MatchFormation = 0,
        AllMeta = 1
    }

    public enum TeamSuggestionRoleMatch
    {
        FlexibleSetMatch = 0,
        StrictRoleMatch = 1
    }

    public sealed class TeamSuggestionQuery
    {
        /// <summary>Length 0..4 array representing slots [Active0, Active1, Active2, Reserve]. Null/empty entries are ignored.</summary>
        public string[] SlottedFighterIds = Array.Empty<string>();
        public TeamSuggestionFilterMode Mode = TeamSuggestionFilterMode.MatchFormation;
        public TeamSuggestionRoleMatch RoleMatch = TeamSuggestionRoleMatch.FlexibleSetMatch;
        public bool OwnedOnly;
        /// <summary>When true, keeps only the highest-ranked variant of any identical 4-character set (filtering out 4th-sub-slot swaps without deleting raw data).</summary>
        public bool DeduplicateSameFourRoster = true;
        /// <summary>Maximum variants shown per unique 3-active core in unfiltered AllMeta view (0 = unlimited, 1 = show only the strongest 4th slot per 3-man core).</summary>
        public int MaxVariantsPerActiveCore = 1;
        /// <summary>Maximum times any single character may appear in unfiltered AllMeta view (0 = unlimited). Filters out weaker redundant filler teams without deleting raw data.</summary>
        public int MaxTeamsPerCharacter = 10;
        /// <summary>Maximum matched teams returned when filtering by slotted characters (0 = unlimited). Eliminates low-tier clutter and UI lag.</summary>
        public int MaxFilteredResults = 10;
        /// <summary>Maximum cards returned in unfiltered AllMeta view (0 = unlimited) to keep UI rendering instant.</summary>
        public int MaxAllMetaResults = 30;
        public ISet<string> OwnedFighterIds;
        public ISet<string> DefeatedFighterIds;
        public ISet<string> EligibleFighterIds;
    }

    public sealed class TeamSuggestionMatch
    {
        public TeamMetaEntry Entry;
        public int MatchedSlotCount;
        public int ExactRoleMatchCount;
        public int OwnedMemberCount;
        public int DefeatedMemberCount;
        public bool CanQuickApply;
    }

    public sealed class TeamSuggestionResult
    {
        public bool HasEnoughData;
        public bool IsBucketEmpty;
        public bool IsFilterEmpty;
        public MetaBucketStatus BucketStatus;
        public int FilteredOutByDuplicateRosterCount;
        public int FilteredOutByActiveCoreCount;
        public int FilteredOutByCapCount;
        public List<string> ActiveFilterIds = new List<string>();
        public List<TeamSuggestionMatch> Matches = new List<TeamSuggestionMatch>();
    }

    /// <summary>
    /// Live in-memory filter over a Phase/Sub-Phase TeamMetaSnapshot.
    /// Zero slotted characters (or AllMeta mode) yields the unfiltered Team META Tierlist.
    /// Slotted characters filter the dataset while preserving the exact bucket rank order.
    /// </summary>
    public static class TeamSuggestionFilter
    {
        public static TeamSuggestionResult Filter(TeamMetaSnapshot snapshot, TeamSuggestionQuery query)
        {
            var result = new TeamSuggestionResult();
            var q = query ?? new TeamSuggestionQuery();

            var activeFilterSet = new HashSet<string>(StringComparer.Ordinal);
            var slottedActive = new HashSet<string>(StringComparer.Ordinal);
            string slottedReserve = null;

            if (q.SlottedFighterIds != null)
            {
                for (var i = 0; i < q.SlottedFighterIds.Length && i < 4; i++)
                {
                    var id = q.SlottedFighterIds[i]?.Trim();
                    if (string.IsNullOrEmpty(id)) continue;
                    if (activeFilterSet.Add(id))
                        result.ActiveFilterIds.Add(id);
                    if (i < 3) slottedActive.Add(id);
                    else slottedReserve = id;
                }
            }

            if (snapshot == null || snapshot.Status == MetaBucketStatus.NotEnoughData || snapshot.Teams == null || snapshot.Teams.Count == 0)
            {
                result.BucketStatus = snapshot?.Status ?? MetaBucketStatus.NotEnoughData;
                result.IsBucketEmpty = true;
                result.HasEnoughData = false;
                return result;
            }

            result.BucketStatus = snapshot.Status;
            var applySlotFilter = q.Mode == TeamSuggestionFilterMode.MatchFormation && activeFilterSet.Count > 0;
            var resultCap = applySlotFilter ? q.MaxFilteredResults : q.MaxAllMetaResults;
            var seenFourRosterKeys = q.DeduplicateSameFourRoster
                ? new HashSet<string>(StringComparer.Ordinal)
                : null;
            var activeCoreCap = !applySlotFilter && q.MaxVariantsPerActiveCore > 0 ? q.MaxVariantsPerActiveCore : 0;
            var activeCoreCounts = activeCoreCap > 0
                ? new Dictionary<string, int>(StringComparer.Ordinal)
                : null;
            var perCharacterCap = q.MaxTeamsPerCharacter;
            var perCharacterCounts = !applySlotFilter && perCharacterCap > 0
                ? new Dictionary<string, int>(StringComparer.Ordinal)
                : null;

            foreach (var entry in snapshot.Teams)
            {
                if (entry?.RecommendedSlots == null || entry.RecommendedSlots.Length != 4) continue;

                var matched = 0;
                var exactRole = 0;
                if (applySlotFilter)
                {
                    var entryReserve = entry.RecommendedSlots[3];
                    var entrySet = new HashSet<string>(entry.RecommendedSlots, StringComparer.Ordinal);

                    var allPresent = true;
                    foreach (var filterId in activeFilterSet)
                    {
                        if (!entrySet.Contains(filterId))
                        {
                            allPresent = false;
                            break;
                        }
                        matched++;
                    }
                    if (!allPresent) continue;

                    var entryActiveSet = new HashSet<string>(StringComparer.Ordinal)
                    {
                        entry.RecommendedSlots[0],
                        entry.RecommendedSlots[1],
                        entry.RecommendedSlots[2]
                    };

                    foreach (var actId in slottedActive)
                    {
                        if (entryActiveSet.Contains(actId)) exactRole++;
                    }
                    if (!string.IsNullOrEmpty(slottedReserve) && string.Equals(entryReserve, slottedReserve, StringComparison.Ordinal))
                        exactRole++;

                    if (q.RoleMatch == TeamSuggestionRoleMatch.StrictRoleMatch && exactRole != activeFilterSet.Count)
                        continue;
                }

                var ownedCount = 0;
                var defeatedCount = 0;
                var allEligible = true;
                for (var i = 0; i < 4; i++)
                {
                    var memberId = entry.RecommendedSlots[i];
                    if (q.OwnedFighterIds == null || q.OwnedFighterIds.Contains(memberId))
                        ownedCount++;
                    if (q.DefeatedFighterIds != null && q.DefeatedFighterIds.Contains(memberId))
                        defeatedCount++;
                    if (q.EligibleFighterIds != null && !q.EligibleFighterIds.Contains(memberId))
                        allEligible = false;
                }

                var canQuickApply = ownedCount == 4 && defeatedCount == 0 && allEligible;
                if (q.OwnedOnly && !canQuickApply) continue;

                // Non-destructive 4-fighter dedupe: keep only the highest-ranked team for an identical
                // 4-character roster so swapping the 4th reserve slot does not create duplicate cards.
                if (seenFourRosterKeys != null && !seenFourRosterKeys.Add(BuildSortedFourRosterKey(entry.RecommendedSlots)))
                {
                    result.FilteredOutByDuplicateRosterCount++;
                    continue;
                }

                // Non-destructive 3-active-core consolidation: in unfiltered AllMeta view, show only the
                // strongest 4th-slot variant(s) for each 3-active core so one OP trio doesn't flood S+ with weaker subs.
                string activeCoreKey = null;
                if (activeCoreCounts != null && TeamMetaKeyRules.TryBuildActiveCoreKey(entry.RecommendedSlots, out activeCoreKey))
                {
                    if (activeCoreCounts.TryGetValue(activeCoreKey, out var coreCount) && coreCount >= activeCoreCap)
                    {
                        result.FilteredOutByActiveCoreCount++;
                        continue;
                    }
                }

                // Non-destructive Top-K pruning: in unfiltered AllMeta view, if any fighter on this lower-ranked
                // team has already appeared in MaxTeamsPerCharacter higher-ranked teams, filter it out of display.
                if (activeCoreCounts != null && !string.IsNullOrEmpty(activeCoreKey))
                {
                    activeCoreCounts[activeCoreKey] = activeCoreCounts.TryGetValue(activeCoreKey, out var cc) ? cc + 1 : 1;
                }

                if (perCharacterCounts != null)
                {
                    var saturated = false;
                    for (var i = 0; i < 4; i++)
                    {
                        if (perCharacterCounts.TryGetValue(entry.RecommendedSlots[i], out var count) && count >= perCharacterCap)
                        {
                            saturated = true;
                            break;
                        }
                    }
                    if (saturated)
                    {
                        result.FilteredOutByCapCount++;
                        continue;
                    }
                }

                if (resultCap > 0 && result.Matches.Count >= resultCap)
                {
                    result.FilteredOutByCapCount++;
                    // Snapshot is already sorted by Rank ascending, so we can exit early once capped.
                    break;
                }

                if (activeCoreCounts != null && !string.IsNullOrEmpty(activeCoreKey))
                {
                    activeCoreCounts[activeCoreKey] = activeCoreCounts.TryGetValue(activeCoreKey, out var cc) ? cc + 1 : 1;
                }

                if (perCharacterCounts != null)
                {
                    for (var i = 0; i < 4; i++)
                    {
                        var memberId = entry.RecommendedSlots[i];
                        perCharacterCounts[memberId] = perCharacterCounts.TryGetValue(memberId, out var c) ? c + 1 : 1;
                    }
                }

                result.Matches.Add(new TeamSuggestionMatch
                {
                    Entry = entry,
                    MatchedSlotCount = matched,
                    ExactRoleMatchCount = exactRole,
                    OwnedMemberCount = ownedCount,
                    DefeatedMemberCount = defeatedCount,
                    CanQuickApply = canQuickApply
                });
            }

            // Preserve the exact bucket rank order from the WinRate/UseRate formula;
            // only use exact role alignment when two entries share identical Rank/CompositeScore.
            result.Matches.Sort((a, b) =>
            {
                var cmp = a.Entry.Rank.CompareTo(b.Entry.Rank);
                if (cmp != 0) return cmp;
                cmp = b.ExactRoleMatchCount.CompareTo(a.ExactRoleMatchCount);
                if (cmp != 0) return cmp;
                return string.CompareOrdinal(a.Entry.TeamKey, b.Entry.TeamKey);
            });

            result.IsFilterEmpty = result.Matches.Count == 0;
            result.HasEnoughData = result.Matches.Count > 0;
            return result;
        }

        private static string BuildSortedFourRosterKey(string[] slots)
        {
            var sorted = new[] { slots[0] ?? string.Empty, slots[1] ?? string.Empty, slots[2] ?? string.Empty, slots[3] ?? string.Empty };
            Array.Sort(sorted, StringComparer.Ordinal);
            return string.Join("|", sorted);
        }
    }
}
