using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;

namespace FightingAllstar.Core.Meta
{
    public sealed class GeneratedCandidateTeam
    {
        public string[] Slots;
        public string Archetype;
    }

    public sealed class TeamCandidateGenerationConfig
    {
        public int MaxTeams = 64;
        /// <summary>Number of top-power active fighters used to enumerate ceiling/SSR cores.</summary>
        public int TopActivePoolSize = 7;
        /// <summary>Number of top reserve specialists tested per top 3-active core for 4th-slot playoffs.</summary>
        public int FourthSlotVariantsPerTopCore = 3;
        /// <summary>How many top 3-active cores receive automatic 4th-slot playoff expansion.</summary>
        public int TopCoresForFourthSlotPlayoff = 6;
        /// <summary>Budget fraction reserved for power-ceiling + synergy + challenger cores before random coverage fill.</summary>
        public double PowerAndSynergyBudgetRatio = 0.70;

        public static TeamCandidateGenerationConfig Default => new TeamCandidateGenerationConfig();
    }

    /// <summary>
    /// Rarity-, stat-, role-, passive-, and synergy-aware candidate team generator for META tierlist evaluation.
    /// Guarantees high-rarity/power-ceiling teams (e.g., Full SSR with proper 4th-slot Reserve specialist),
    /// pairs newly-unlocked phase characters with strong teammates, and supports 4th-slot playoff expansion.
    /// </summary>
    public static class TeamCandidateGenerator
    {
        public static List<GeneratedCandidateTeam> GenerateCandidates(
            IReadOnlyList<CharacterDefinition> eligible,
            DungeonProfile profile,
            ISet<string> existingTeamKeys = null,
            TeamCandidateGenerationConfig config = null,
            System.Random rng = null)
        {
            var results = new List<GeneratedCandidateTeam>();
            if (eligible == null || eligible.Count < 4) return results;

            var cfg = config ?? TeamCandidateGenerationConfig.Default;
            var rand = rng ?? new System.Random(20261209);
            var maxNew = Math.Max(1, cfg.MaxTeams);

            var byId = new Dictionary<string, CharacterDefinition>(StringComparer.Ordinal);
            var cleanEligible = new List<CharacterDefinition>(eligible.Count);
            foreach (var c in eligible)
            {
                if (c == null || string.IsNullOrWhiteSpace(c.Id) || byId.ContainsKey(c.Id)) continue;
                byId.Add(c.Id, c);
                cleanEligible.Add(c);
            }
            if (cleanEligible.Select(TeamIdentityRules.Identity).Distinct().Count() < 4) return results;

            var seenKeys = new HashSet<string>(StringComparer.Ordinal);
            if (existingTeamKeys != null)
            {
                foreach (var k in existingTeamKeys)
                    if (!string.IsNullOrEmpty(k)) seenKeys.Add(k);
            }

            var usage = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var c in cleanEligible) usage[c.Id] = 0;

            bool TryAdd(string[] rawSlots, string archetype)
            {
                if (results.Count >= maxNew) return false;
                if (!TeamMetaKeyRules.TryCanonicalizeTeam(rawSlots, out var key, out var norm)) return false;
                if (!TeamIdentityRules.HasUniqueCharacters(norm.Select(id => byId.TryGetValue(id, out var fighter) ? fighter : null))) return false;
                if (!seenKeys.Add(key)) return false;

                foreach (var id in norm) usage[id]++;
                results.Add(new GeneratedCandidateTeam
                {
                    Slots = norm,
                    Archetype = string.IsNullOrWhiteSpace(archetype) ? DefaultLabel(norm, byId) : archetype.Trim()
                });
                return true;
            }

            var activeRanked = cleanEligible
                .OrderByDescending(GetActiveSuitabilityScore)
                .ThenByDescending(GetPowerScore)
                .ThenBy(c => c.Id, StringComparer.Ordinal)
                .ToList();

            var reserveRanked = cleanEligible
                .OrderByDescending(GetReserveSuitabilityScore)
                .ThenByDescending(GetPowerScore)
                .ThenBy(c => c.Id, StringComparer.Ordinal)
                .ToList();

            var powerRanked = cleanEligible
                .OrderByDescending(GetPowerScore)
                .ThenBy(c => c.Id, StringComparer.Ordinal)
                .ToList();

            // 1. Guaranteed Power-Ceiling & Full-Top-Rarity teams (e.g., Full SSR + best 4th-slot Reserve)
            var topRarity = powerRanked.Max(GetRarityTier);
            var topRarityFighters = powerRanked.Where(c => GetRarityTier(c) == topRarity).ToList();
            if (topRarityFighters.Select(TeamIdentityRules.Identity).Distinct().Count() >= 4)
            {
                // Best reserve among top-rarity units goes in slot 4; best 3 actives go in front 3.
                var bestTopReserve = topRarityFighters
                    .OrderByDescending(GetReserveSuitabilityScore)
                    .ThenByDescending(GetPowerScore)
                    .First();
                var topActives = topRarityFighters
                    .Where(c => TeamIdentityRules.Identity(c) != TeamIdentityRules.Identity(bestTopReserve))
                    .OrderByDescending(GetActiveSuitabilityScore)
                    .ThenByDescending(GetPowerScore)
                    .GroupBy(TeamIdentityRules.Identity).Select(group => group.First())
                    .ToList();

                // Enumerate top-rarity 3-active cores paired with best top-rarity reserve + top overall reserves
                var coreCount = 0;
                for (var a = 0; a < topActives.Count && results.Count < maxNew && coreCount < 6; a++)
                {
                    for (var b = a + 1; b < topActives.Count && results.Count < maxNew && coreCount < 6; b++)
                    {
                        for (var c = b + 1; c < topActives.Count && results.Count < maxNew && coreCount < 6; c++)
                        {
                            coreCount++;
                            var act = new[] { topActives[a].Id, topActives[b].Id, topActives[c].Id };
                            TryAdd(new[] { act[0], act[1], act[2], bestTopReserve.Id },
                                "Top-Rarity · " + ShortName(topActives[a].DisplayName) + " / " + ShortName(topActives[b].DisplayName));

                            // Also seed top reserve specialists for 4th-slot playoff
                            var addedVariants = 1;
                            foreach (var sub in reserveRanked)
                            {
                                if (addedVariants >= Math.Max(1, cfg.FourthSlotVariantsPerTopCore)) break;
                                if (act.Contains(sub.Id, StringComparer.Ordinal)) continue;
                                if (TryAdd(new[] { act[0], act[1], act[2], sub.Id },
                                    DefaultLabel(new[] { act[0], act[1], act[2], sub.Id }, byId)))
                                {
                                    addedVariants++;
                                }
                            }
                        }
                    }
                }
            }

            // 2. Top-Power 3-Active Cores × Best 4th-Slot Specialists (covers mixed SSR + top SR/R cores)
            var powerCap = Math.Max(4, (int)Math.Round(maxNew * Math.Max(0.3, Math.Min(0.9, cfg.PowerAndSynergyBudgetRatio))));
            var topActPool = activeRanked.GroupBy(TeamIdentityRules.Identity).Select(group => group.First())
                .Take(Math.Max(4, cfg.TopActivePoolSize)).ToList();
            var expandedCores = 0;
            for (var a = 0; a < topActPool.Count && results.Count < powerCap && expandedCores < cfg.TopCoresForFourthSlotPlayoff * 3; a++)
            {
                for (var b = a + 1; b < topActPool.Count && results.Count < powerCap && expandedCores < cfg.TopCoresForFourthSlotPlayoff * 3; b++)
                {
                    for (var c = b + 1; c < topActPool.Count && results.Count < powerCap && expandedCores < cfg.TopCoresForFourthSlotPlayoff * 3; c++)
                    {
                        var act = new[] { topActPool[a].Id, topActPool[b].Id, topActPool[c].Id };
                        var subVariants = expandedCores < cfg.TopCoresForFourthSlotPlayoff
                            ? Math.Max(1, cfg.FourthSlotVariantsPerTopCore)
                            : 1;
                        var added = 0;
                        foreach (var sub in reserveRanked)
                        {
                            if (added >= subVariants || results.Count >= powerCap) break;
                            if (act.Contains(sub.Id, StringComparer.Ordinal)) continue;
                            if (TryAdd(new[] { act[0], act[1], act[2], sub.Id }, null))
                                added++;
                        }
                        if (added > 0) expandedCores++;
                    }
                }
            }

            // 3. Newly Unlocked Phase Challengers paired with STRONG role-proper teammates (not random fodder)
            if (profile != null && profile.Phase > 0)
            {
                var newlyUnlocked = cleanEligible.Where(c =>
                {
                    var cp = (int)CharacterPhaseRules.ResolveMainPhase(c.MainPhase, c.CategoryId);
                    var cs = CharacterPhaseRules.SubPhaseCode(CharacterPhaseRules.ResolveSubPhase(c.SubPhase, c.CategoryId));
                    return cp == profile.Phase && cs == profile.SubPhase;
                }).OrderByDescending(GetPowerScore).ToList();

                foreach (var anchor in newlyUnlocked)
                {
                    if (results.Count >= powerCap) break;

                    if (IsReserveOnlySpecialist(anchor))
                    {
                        // Put Reserve specialist in slot 4 behind top-power 3-active cores
                        var tries = 0;
                        for (var a = 0; a < Math.Min(5, activeRanked.Count) && tries < 2 && results.Count < powerCap; a++)
                        {
                            var partners = activeRanked
                                .Where(x => TeamIdentityRules.Identity(x) != TeamIdentityRules.Identity(anchor))
                                .GroupBy(TeamIdentityRules.Identity).Select(group => group.First())
                                .Skip(a)
                                .Take(3)
                                .ToList();
                            if (partners.Count == 3 && TryAdd(
                                new[] { partners[0].Id, partners[1].Id, partners[2].Id, anchor.Id },
                                ShortName(partners[0].DisplayName) + " · " + ShortName(anchor.DisplayName) + " Challenger"))
                            {
                                tries++;
                            }
                        }
                    }
                    else
                    {
                        // Put active challenger in front 3 paired with top active partners + top reserve specialist
                        var bestPartners = activeRanked
                            .Where(x => TeamIdentityRules.Identity(x) != TeamIdentityRules.Identity(anchor))
                            .GroupBy(TeamIdentityRules.Identity).Select(group => group.First())
                            .Take(6)
                            .ToList();
                        for (var i = 0; i < 2 && i + 1 < bestPartners.Count && results.Count < powerCap; i++)
                        {
                            var p1 = bestPartners[i];
                            var p2 = bestPartners[i + 1];
                            var sub = reserveRanked.FirstOrDefault(x =>
                                TeamIdentityRules.Identity(x) != TeamIdentityRules.Identity(anchor) &&
                                TeamIdentityRules.Identity(x) != TeamIdentityRules.Identity(p1) &&
                                TeamIdentityRules.Identity(x) != TeamIdentityRules.Identity(p2));
                            if (sub == null) continue;
                            TryAdd(
                                new[] { anchor.Id, p1.Id, p2.Id, sub.Id },
                                ShortName(anchor.DisplayName) + " · " + ShortName(p1.DisplayName) + " Challenger");
                        }
                    }
                }
            }

            // 4. Synergy Cores: Mono-Series & Same-Attribute / Elemental Reaction teams (role-aware)
            var bySeries = cleanEligible
                .GroupBy(c => DungeonProfile.NormalizeSeriesId(c.SeriesId) ?? "other")
                .Where(g => g.Count() >= 4)
                .ToList();

            foreach (var group in bySeries)
            {
                if (results.Count >= powerCap) break;
                var pool = group.ToList();
                var seriesAct = pool.OrderByDescending(GetActiveSuitabilityScore).ThenByDescending(GetPowerScore).ToList();
                var seriesSub = pool.OrderByDescending(GetReserveSuitabilityScore).ThenByDescending(GetPowerScore).ToList();
                var seriesName = DungeonProfile.SeriesDisplayName(group.Key);

                var addedForSeries = 0;
                var seriesLimit = string.IsNullOrEmpty(profile?.SeriesId) ? 5 : Math.Max(6, maxNew / 3);
                for (var attempt = 0; attempt < seriesLimit * 4 && addedForSeries < seriesLimit && results.Count < powerCap; attempt++)
                {
                    var picked = PickRoleAwareTeam(seriesAct, seriesSub, usage, rand, powerBias: attempt < 2 ? 1.0 : 0.4);
                    if (picked == null) break;
                    if (TryAdd(picked, seriesName + " · " + ShortName(byId[picked[0]].DisplayName) + " / " + ShortName(byId[picked[1]].DisplayName)))
                        addedForSeries++;
                }
            }

            // Same-attribute synergy cores (many passives buff a specific attribute, e.g. Green/Red)
            var byAttr = cleanEligible
                .Where(c => !string.IsNullOrWhiteSpace(c.AttributeId))
                .GroupBy(c => c.AttributeId, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() >= 4)
                .ToList();

            foreach (var group in byAttr)
            {
                if (results.Count >= powerCap) break;
                var pool = group.ToList();
                var attrAct = pool.OrderByDescending(GetActiveSuitabilityScore).ThenByDescending(GetPowerScore).ToList();
                var attrSub = pool.OrderByDescending(GetReserveSuitabilityScore).ThenByDescending(GetPowerScore).ToList();
                var picked = PickRoleAwareTeam(attrAct, attrSub, usage, rand, powerBias: 0.9);
                if (picked != null)
                    TryAdd(picked, ShortName(byId[picked[0]].DisplayName) + " · " + ShortName(byId[picked[1]].DisplayName) + " Synergy");
            }

            // 5. Authored EnemyFormationTemplates (if present on profile)
            if (profile?.EnemyFormationTemplates != null)
            {
                foreach (var tpl in profile.EnemyFormationTemplates)
                {
                    if (results.Count >= maxNew) break;
                    if (tpl?.Fighters == null || tpl.Fighters.Count != 4) continue;
                    TryAdd(tpl.Fighters.Select(f => f?.FighterId).ToArray(), tpl.Id);
                }
            }

            // 6. Role-Aware Balanced Coverage Fill (ensures all fighters still get viable, role-proper teams)
            for (var attempt = 0; attempt < maxNew * 12 && results.Count < maxNew; attempt++)
            {
                var picked = PickRoleAwareTeam(activeRanked, reserveRanked, usage, rand, powerBias: 0.35);
                if (picked == null) break;
                TryAdd(picked, null);
            }

            return results;
        }

        /// <summary>
        /// Given a strong 3-active core, generates the highest-suitability 4th-slot Reserve variants
        /// not already present in existingTeamKeys so top cores get tested with their optimal sub.
        /// </summary>
        public static List<GeneratedCandidateTeam> GenerateFourthSlotPlayoffVariants(
            string[] activeThreeIds,
            IReadOnlyList<CharacterDefinition> eligible,
            ISet<string> existingTeamKeys,
            int maxVariants = 4)
        {
            var results = new List<GeneratedCandidateTeam>();
            if (activeThreeIds == null || activeThreeIds.Length < 3 || eligible == null || maxVariants <= 0)
                return results;

            var byId = new Dictionary<string, CharacterDefinition>(StringComparer.Ordinal);
            foreach (var c in eligible)
                if (c != null && !string.IsNullOrWhiteSpace(c.Id) && !byId.ContainsKey(c.Id))
                    byId.Add(c.Id, c);

            var actSet = new HashSet<(bool HasFamily, string Id)>();
            for (var i = 0; i < 3; i++)
            {
                if (string.IsNullOrWhiteSpace(activeThreeIds[i]) || !byId.TryGetValue(activeThreeIds[i], out var fighter) ||
                    !actSet.Add(TeamIdentityRules.Identity(fighter)))
                    return results;
            }

            var candidates = byId.Values
                .Where(c => !actSet.Contains(TeamIdentityRules.Identity(c)))
                .OrderByDescending(GetReserveSuitabilityScore)
                .ThenByDescending(GetPowerScore)
                .ThenBy(c => c.Id, StringComparer.Ordinal);

            foreach (var sub in candidates)
            {
                if (results.Count >= maxVariants) break;
                var slots = new[] { activeThreeIds[0], activeThreeIds[1], activeThreeIds[2], sub.Id };
                if (!TeamMetaKeyRules.TryCanonicalizeTeam(slots, out var key, out var norm)) continue;
                if (existingTeamKeys != null && existingTeamKeys.Contains(key)) continue;

                results.Add(new GeneratedCandidateTeam
                {
                    Slots = norm,
                    Archetype = DefaultLabel(norm, byId)
                });
            }

            return results;
        }

        /// <summary>
        /// Mutates one slot of a high-performing team with a strong compatible fighter to discover
        /// upgraded meta compositions during iterative evolution.
        /// </summary>
        public static GeneratedCandidateTeam TryMutateTeam(
            string[] parentSlots,
            IReadOnlyList<CharacterDefinition> eligible,
            ISet<string> existingTeamKeys,
            System.Random rng)
        {
            if (parentSlots == null || parentSlots.Length != 4 || eligible == null || eligible.Count < 5)
                return null;

            var rand = rng ?? new System.Random();
            var byId = new Dictionary<string, CharacterDefinition>(StringComparer.Ordinal);
            foreach (var c in eligible)
                if (c != null && !string.IsNullOrWhiteSpace(c.Id) && !byId.ContainsKey(c.Id))
                    byId.Add(c.Id, c);

            if (!TeamIdentityRules.HasUniqueCharacters(parentSlots.Select(id =>
                id != null && byId.TryGetValue(id, out var fighter) ? fighter : null))) return null;

            // 50% chance to test a new 4th-slot reserve specialist, 50% chance to upgrade one active slot
            var mutateReserve = rand.NextDouble() < 0.5;
            var slotIdx = mutateReserve ? 3 : rand.Next(3);
            var retained = new HashSet<(bool HasFamily, string Id)>(parentSlots.Where((id, index) => index != slotIdx)
                .Select(id => TeamIdentityRules.Identity(byId[id])));
            var available = byId.Values.Where(c => c.Id != parentSlots[slotIdx] && !retained.Contains(TeamIdentityRules.Identity(c)));
            var ranked = mutateReserve
                ? available.OrderByDescending(GetReserveSuitabilityScore).ThenByDescending(GetPowerScore).Take(6).ToList()
                : available.OrderByDescending(GetActiveSuitabilityScore).ThenByDescending(GetPowerScore).Take(8).ToList();

            if (ranked.Count == 0) return null;
            var replacement = ranked[rand.Next(ranked.Count)];
            var mutated = (string[])parentSlots.Clone();
            mutated[slotIdx] = replacement.Id;

            if (!TeamMetaKeyRules.TryCanonicalizeTeam(mutated, out var key, out var norm))
                return null;
            if (existingTeamKeys != null && existingTeamKeys.Contains(key))
                return null;

            return new GeneratedCandidateTeam
            {
                Slots = norm,
                Archetype = DefaultLabel(norm, byId)
            };
        }

        public static int GetRarityTier(CharacterDefinition c)
        {
            var r = (c?.RarityId ?? string.Empty).Trim().ToLowerInvariant();
            if (r.EndsWith("lr")) return 6;
            if (r.EndsWith("ue")) return 5;
            if (r.EndsWith("ex")) return 4;
            if (r.EndsWith("fes")) return 3;
            if (r.EndsWith("ssr")) return 2;
            if (r.EndsWith("sr")) return 1;
            if (r.EndsWith(".r") || r == "r") return 0;
            return 1;
        }

        public static double GetPowerScore(CharacterDefinition c)
        {
            if (c == null) return 0.0;
            var rarityWeight = GetRarityTier(c) * 100000.0;
            var stats = c.BaseStats;
            if (stats == null) return rarityWeight;
            var cc = stats.CombatClass > 0
                ? stats.CombatClass
                : stats.Attack + stats.Defense + (stats.MaxHealth / 10);
            return rarityWeight + cc;
        }

        public static bool IsReserveSpecialist(CharacterDefinition c)
        {
            if (c == null) return false;
            var role = c.Role ?? string.Empty;
            if (role.IndexOf("4th Slot", StringComparison.OrdinalIgnoreCase) >= 0 ||
                role.IndexOf("(Sub)", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            var srcType = c.PassiveSource?.SourceType ?? string.Empty;
            if (srcType.IndexOf("SUB", StringComparison.OrdinalIgnoreCase) >= 0 ||
                srcType.IndexOf("Off-Field", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            if (c.Passive?.Auras != null && c.Passive.Auras.Any(a => a?.Gate?.Presence == PassivePresence.LivingReserve))
                return true;
            if (c.Passive?.Reactions != null && c.Passive.Reactions.Any(r => r?.Gate?.Presence == PassivePresence.LivingReserve))
                return true;

            return false;
        }

        public static bool IsReserveOnlySpecialist(CharacterDefinition c)
        {
            if (!IsReserveSpecialist(c)) return false;
            var role = (c?.Role ?? string.Empty).Trim();
            // Dedicated 4th-slot supports (not dual-tagged like "Crowd Control, 4th Slot Support (Sub)")
            return role.IndexOf("Attacker", StringComparison.OrdinalIgnoreCase) < 0 &&
                   role.IndexOf("Tank", StringComparison.OrdinalIgnoreCase) < 0 &&
                   role.IndexOf("Crowd Control", StringComparison.OrdinalIgnoreCase) < 0;
        }

        public static bool HasRosterWidePassive(CharacterDefinition c)
        {
            if (c?.Passive == null) return false;
            if (c.Passive.Auras != null && c.Passive.Auras.Any(a =>
                    a?.Gate?.Presence == PassivePresence.LivingRoster &&
                    (a.Targets?.Relation == PassiveRelation.Allies || a.Targets?.Relation == PassiveRelation.Enemies)))
                return true;
            if (c.Passive.Reactions != null && c.Passive.Reactions.Any(r =>
                    r?.Gate?.Presence == PassivePresence.LivingRoster))
                return true;
            return false;
        }

        public static double GetActiveSuitabilityScore(CharacterDefinition c)
        {
            if (c == null) return 0.0;
            var score = GetPowerScore(c);
            var role = c.Role ?? string.Empty;
            if (role.IndexOf("Attacker", StringComparison.OrdinalIgnoreCase) >= 0) score += 45000.0;
            else if (role.IndexOf("Crowd Control", StringComparison.OrdinalIgnoreCase) >= 0) score += 38000.0;
            else if (role.IndexOf("Tank", StringComparison.OrdinalIgnoreCase) >= 0) score += 32000.0;
            else if (role.IndexOf("Support", StringComparison.OrdinalIgnoreCase) >= 0 && !IsReserveOnlySpecialist(c)) score += 25000.0;

            // Penalize pure 4th-slot sub-only units in active front 3 so they naturally go to Reserve
            if (IsReserveOnlySpecialist(c)) score -= 90000.0;
            return score;
        }

        public static double GetReserveSuitabilityScore(CharacterDefinition c)
        {
            if (c == null) return 0.0;
            var score = GetPowerScore(c);
            if (IsReserveSpecialist(c)) score += 160000.0;
            if (IsReserveOnlySpecialist(c)) score += 35000.0;
            if (HasRosterWidePassive(c)) score += 50000.0;
            return score;
        }

        private static string[] PickRoleAwareTeam(
            List<CharacterDefinition> activeRanked,
            List<CharacterDefinition> reserveRanked,
            Dictionary<string, int> usage,
            System.Random rng,
            double powerBias)
        {
            if (activeRanked == null || activeRanked.Count < 4) return null;

            // Pick Reserve (slot 3) biased toward Reserve specialists & low usage
            var reservePool = reserveRanked.Count > 0 ? reserveRanked : activeRanked;
            var reserve = reservePool
                .Select((c, idx) =>
                {
                    var rankNorm = 1.0 - (double)idx / Math.Max(1, reservePool.Count);
                    var used = usage.TryGetValue(c.Id, out var u) ? u : 0;
                    var score = powerBias * rankNorm * 3.0 - used * 0.25 + rng.NextDouble() * 1.8;
                    return (Character: c, Score: score);
                })
                .OrderByDescending(x => x.Score)
                .First().Character;

            // Pick 3 distinct Active fighters biased toward active suitability & diversity
            var actives = activeRanked
                .Where(c => TeamIdentityRules.Identity(c) != TeamIdentityRules.Identity(reserve))
                .Select((c, idx) =>
                {
                    var rankNorm = 1.0 - (double)idx / Math.Max(1, activeRanked.Count);
                    var used = usage.TryGetValue(c.Id, out var u) ? u : 0;
                    var score = powerBias * rankNorm * 3.0 - used * 0.30 + rng.NextDouble() * 2.0;
                    return (Character: c, Score: score);
                })
                .OrderByDescending(x => x.Score)
                .GroupBy(x => TeamIdentityRules.Identity(x.Character)).Select(group => group.First())
                .Take(3)
                .Select(x => x.Character.Id)
                .ToList();

            if (actives.Count < 3) return null;
            return new[] { actives[0], actives[1], actives[2], reserve.Id };
        }

        private static string DefaultLabel(string[] slots, Dictionary<string, CharacterDefinition> byId)
        {
            if (slots == null || slots.Length < 2) return "META Formation";
            var n0 = byId.TryGetValue(slots[0], out var c0) ? ShortName(c0.DisplayName) : slots[0];
            var n1 = byId.TryGetValue(slots[1], out var c1) ? ShortName(c1.DisplayName) : slots[1];
            return n0 + " · " + n1 + " Core";
        }

        private static string ShortName(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName)) return "Fighter";
            var close = displayName.IndexOf(']');
            return close >= 0 && close + 1 < displayName.Length ? displayName.Substring(close + 1).Trim() : displayName.Trim();
        }
    }
}
