using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat.AI;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;

namespace FightingAllstar.Core.Meta
{
    public sealed class GeneratedCandidateTeam
    {
        public string[] Slots;
        public string Archetype;
        public AiPersonality Personality = AiPersonality.Genius;
    }

    public sealed class TeamCandidateGenerationConfig
    {
        public int MaxTeams = 96;
        /// <summary>Battle mode used to evaluate passive mode gates (PvE vs PvP).</summary>
        public BattleModeMask PassiveMode = BattleModeMask.All;
        /// <summary>Number of top-power active fighters used to enumerate ceiling/SSR cores.</summary>
        public int TopActivePoolSize = 7;
        /// <summary>Number of top reserve specialists tested per top 3-active core for 4th-slot playoffs.</summary>
        public int FourthSlotVariantsPerTopCore = 2;
        /// <summary>How many top 3-active cores receive automatic 4th-slot playoff expansion.</summary>
        public int TopCoresForFourthSlotPlayoff = 4;
        /// <summary>Maximum variants of the exact same 3-active core seeded during initial generation (relaxed only for tiny rosters).</summary>
        public int MaxInitialVariantsPerActiveCore = 2;
        /// <summary>Maximum fraction of the generated pool any single character may occupy (auto-floored for tiny rosters).</summary>
        public double MaxPerCharacterPoolRatio = 0.12;
        /// <summary>When true, reserves balanced quotas across Enemy AI personalities (Reckless, Defensive, Tactical, Genius).</summary>
        public bool EnforcePersonalityQuotas = true;
        /// <summary>Budget fraction reserved for structured archetypes before synergy-guided coverage fill.</summary>
        public double PowerAndSynergyBudgetRatio = 0.85;

        public static TeamCandidateGenerationConfig Default => new TeamCandidateGenerationConfig();
    }

    /// <summary>
    /// Attribute-, Passive-Restriction-, Trait-, Roster-Dependency-, Stat/CC-, and Rarity-aware
    /// candidate team formatter for META tierlist evaluation.
    /// Allocates explicit budgets across distinct playstyles (High-CC OTK Nuke, Stall/Tank/Sustain,
    /// Attribute Synergy, Trait/Pair Synergy, DOT/Elemental Reaction, Top-Rarity Ceiling, and Phase Challengers)
    /// so the arena evaluates genuinely distinct archetypes instead of random or single-core filler.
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
            var mode = cfg.PassiveMode == 0 ? BattleModeMask.All : cfg.PassiveMode;

            var byId = new Dictionary<string, CharacterDefinition>(StringComparer.Ordinal);
            var cleanEligible = new List<CharacterDefinition>(eligible.Count);
            foreach (var c in eligible)
            {
                if (c == null || string.IsNullOrWhiteSpace(c.Id) || byId.ContainsKey(c.Id)) continue;
                byId.Add(c.Id, c);
                cleanEligible.Add(c);
            }
            if (cleanEligible.Select(TeamIdentityRules.Identity).Distinct().Count() < 4) return results;

            var profiles = UnitCombatProfile.AnalyzeRoster(cleanEligible, mode);
            var allProfiles = cleanEligible.Select(c => profiles[c.Id]).ToList();

            var seenKeys = new HashSet<string>(StringComparer.Ordinal);
            var coreCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            if (existingTeamKeys != null)
            {
                foreach (var k in existingTeamKeys)
                {
                    if (string.IsNullOrEmpty(k)) continue;
                    seenKeys.Add(k);
                    var bar = k.IndexOf('|');
                    if (bar > 0)
                    {
                        var ck = k.Substring(0, bar);
                        coreCounts[ck] = coreCounts.TryGetValue(ck, out var cnt) ? cnt + 1 : 1;
                    }
                }
            }

            var usage = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var c in cleanEligible) usage[c.Id] = 0;

            var distinctIdentityCount = Math.Max(4, cleanEligible.Select(TeamIdentityRules.Identity).Distinct().Count());
            var minFeasiblePerChar = (int)Math.Ceiling((4.0 * maxNew) / distinctIdentityCount) + 2;
            var configuredPerChar = cfg.MaxPerCharacterPoolRatio > 0.0
                ? Math.Max(2, (int)Math.Ceiling(maxNew * cfg.MaxPerCharacterPoolRatio))
                : int.MaxValue;
            var perCharCap = Math.Max(configuredPerChar, minFeasiblePerChar);

            var personalityCounts = new Dictionary<AiPersonality, int>
            {
                [AiPersonality.Reckless] = 0,
                [AiPersonality.Defensive] = 0,
                [AiPersonality.Tactical] = 0,
                [AiPersonality.Genius] = 0
            };
            var personalityTargetCap = cfg.EnforcePersonalityQuotas
                ? Math.Max(3, (int)Math.Ceiling(maxNew * 0.30))
                : int.MaxValue;
            var enforceCharCap = true;
            var enforcePersonalityCap = false;

            var maxCoreVariants = Math.Max(1, cfg.MaxInitialVariantsPerActiveCore);

            bool TryAdd(string[] rawSlots, string archetype, int coreCapOverride = -1)
            {
                if (results.Count >= maxNew) return false;
                if (!TeamMetaKeyRules.TryCanonicalizeTeam(rawSlots, out var key, out var norm)) return false;
                if (!TeamIdentityRules.HasUniqueCharacters(norm.Select(id => byId.TryGetValue(id, out var fighter) ? fighter : null))) return false;
                if (seenKeys.Contains(key)) return false;

                var personality = ClassifyTeamPersonality(norm, byId);

                if (enforceCharCap && perCharCap < int.MaxValue)
                {
                    for (var i = 0; i < norm.Length; i++)
                    {
                        if (usage.TryGetValue(norm[i], out var uCount) && uCount >= perCharCap)
                            return false;
                    }
                }

                if (enforcePersonalityCap && cfg.EnforcePersonalityQuotas && personalityCounts[personality] >= personalityTargetCap)
                    return false;

                var cap = coreCapOverride > 0 ? coreCapOverride : maxCoreVariants;
                if (cap > 0 && TeamMetaKeyRules.TryBuildActiveCoreKey(norm, out var coreKey))
                {
                    if (coreCounts.TryGetValue(coreKey, out var currentCoreCount) && currentCoreCount >= cap)
                        return false;
                    coreCounts[coreKey] = currentCoreCount + 1;
                }

                seenKeys.Add(key);
                foreach (var id in norm) usage[id]++;
                personalityCounts[personality]++;
                results.Add(new GeneratedCandidateTeam
                {
                    Slots = norm,
                    Archetype = string.IsNullOrWhiteSpace(archetype) ? DefaultLabel(norm, byId, personality) : archetype.Trim(),
                    Personality = personality
                });
                return true;
            }

            // Separate explicit archetype budgets so no single SSR pile starves Stall, OTK, Attribute, or Trait comps!
            var structuredBudget = Math.Max(4, (int)Math.Round(maxNew * Math.Max(0.5, Math.Min(0.95, cfg.PowerAndSynergyBudgetRatio))));
            var budgetTopRarity = Math.Max(3, (int)Math.Round(structuredBudget * 0.14));
            var budgetOtk = Math.Max(3, (int)Math.Round(structuredBudget * 0.20));
            var budgetStall = Math.Max(3, (int)Math.Round(structuredBudget * 0.20));
            var budgetAttribute = Math.Max(3, (int)Math.Round(structuredBudget * 0.18));
            var budgetTraitPair = Math.Max(2, (int)Math.Round(structuredBudget * 0.14));
            var budgetReaction = Math.Max(2, (int)Math.Round(structuredBudget * 0.08));
            var budgetChallenger = Math.Max(2, (int)Math.Round(structuredBudget * 0.10));

            // 1. Guaranteed Top-Rarity / Power-Ceiling Cores (capped tightly; synergy-matched 4th slots!)
            SeedTopRarityCeilingCores(allProfiles, byId, cfg, budgetTopRarity, TryAdd);

            // 2. High-CC OTK / Burst Nuke Archetype (maximizes team CC + lethal burst + offensive/gauge buffers)
            SeedOtkHighCcTeams(allProfiles, byId, usage, budgetOtk, TryAdd);

            // 3. Stall / Tank / Sustain / Control Archetype (carry + mitigation/sustain/control + matching def/heal sub)
            SeedStallSustainTeams(allProfiles, byId, usage, budgetStall, TryAdd);

            // 4. Passive-Driven Attribute Synergy Cores (e.g., Blue DEF/ATK, Green ATK/DEF/HP, Red ATK, Purple)
            SeedAttributeSynergyTeams(allProfiles, byId, usage, budgetAttribute, TryAdd);

            // 5. Passive-Driven Trait, Roster-Requirement Pair & Series Synergy Cores (Women, Mondstadt, Liyue, Tekken, Clark+Ralf, etc.)
            SeedTraitPairAndSeriesTeams(allProfiles, byId, profile, usage, budgetTraitPair, TryAdd);

            // 6. DOT / Elemental Reaction Synergy Cores (Ignite/Burn, Freeze, Electro Reaction, Bleed, Shock)
            SeedDotAndElementalReactionTeams(allProfiles, byId, usage, budgetReaction, TryAdd);

            // 7. Newly Unlocked Phase Challengers paired with synergy-compatible teammates
            if (profile != null && profile.Phase > 0)
                SeedNewlyUnlockedChallengers(allProfiles, byId, profile, budgetChallenger, TryAdd);

            // 8. Authored EnemyFormationTemplates (if present on profile)
            if (profile?.EnemyFormationTemplates != null)
            {
                foreach (var tpl in profile.EnemyFormationTemplates)
                {
                    if (results.Count >= maxNew) break;
                    if (tpl?.Fighters == null || tpl.Fighters.Count != 4) continue;
                    TryAdd(tpl.Fighters.Select(f => f?.FighterId).ToArray(), tpl.Id, coreCapOverride: 4);
                }
            }

            // 8b. Enemy AI Personality Quota Seeding (ensures Reckless, Defensive, Tactical, Genius each reach ~25% when roster supports it)
            if (cfg.EnforcePersonalityQuotas && results.Count < maxNew)
            {
                enforcePersonalityCap = true;
                SeedPersonalityQuotaTeams(allProfiles, byId, usage, personalityCounts, maxNew, perCharCap, rand, TryAdd);
            }

            // 9. Synergy-Guided Diverse Coverage Fill (respects per-character & personality caps first, relaxes only if tiny roster cannot fill)
            FillWithSynergyGuidedDiversity(allProfiles, byId, usage, rand, maxNew, perCharCap, results, TryAdd);
            if (results.Count < maxNew)
            {
                enforcePersonalityCap = false;
                FillWithSynergyGuidedDiversity(allProfiles, byId, usage, rand, maxNew, perCharCap, results, TryAdd);
            }
            if (results.Count < maxNew)
            {
                enforceCharCap = false;
                FillWithSynergyGuidedDiversity(allProfiles, byId, usage, rand, maxNew, int.MaxValue, results, TryAdd);
            }

            return results;
        }

        private static void SeedTopRarityCeilingCores(
            List<UnitCombatProfile> allProfiles,
            Dictionary<string, CharacterDefinition> byId,
            TeamCandidateGenerationConfig cfg,
            int budget,
            Func<string[], string, int, bool> tryAdd)
        {
            var added = 0;
            var topRarity = allProfiles.Max(p => p.RarityTier);
            var topRarityUnits = allProfiles.Where(p => p.RarityTier == topRarity).ToList();

            if (topRarityUnits.Select(p => TeamIdentityRules.Identity(p.Definition)).Distinct().Count() >= 4)
            {
                // Pick top active fighters of top rarity (excluding pure reserve-only specialists first)
                var bestTopReserve = topRarityUnits
                    .OrderByDescending(p => (p.WorksFromReserve ? 1000.0 : 0.0) + (p.IsReserveOnly ? 300.0 : 0.0) + p.ReserveUtilityScore + p.CombatClassScore)
                    .First();

                var topActives = topRarityUnits
                    .Where(p => TeamIdentityRules.Identity(p.Definition) != TeamIdentityRules.Identity(bestTopReserve.Definition))
                    .OrderByDescending(p => (p.IsReserveOnly ? -200.0 : 0.0) + p.OffenseScore * 0.9 + p.StallTankScore * 0.45 + p.ControlGaugeScore * 0.45 + p.CombatClassScore * 0.6)
                    .GroupBy(p => TeamIdentityRules.Identity(p.Definition))
                    .Select(g => g.First())
                    .Take(5)
                    .ToList();

                var subVariants = Math.Max(2, cfg.FourthSlotVariantsPerTopCore);
                var coreLimit = Math.Max(2, Math.Min(4, budget / Math.Max(1, subVariants)));
                var coresSeeded = 0;

                for (var a = 0; a < topActives.Count && added < budget && coresSeeded < coreLimit; a++)
                {
                    for (var b = a + 1; b < topActives.Count && added < budget && coresSeeded < coreLimit; b++)
                    {
                        for (var c = b + 1; c < topActives.Count && added < budget && coresSeeded < coreLimit; c++)
                        {
                            var active3 = new[] { topActives[a], topActives[b], topActives[c] };
                            var coreAdded = 0;

                            // Always include the top-rarity full-SSR team first
                            if (tryAdd(
                                new[] { active3[0].Id, active3[1].Id, active3[2].Id, bestTopReserve.Id },
                                "Top-Rarity · " + ShortName(active3[0].Definition.DisplayName) + " / " + ShortName(active3[1].Definition.DisplayName),
                                subVariants))
                            {
                                added++;
                                coreAdded++;
                            }

                            // Pair the same top-rarity core with its highest SYNERGY-FIT 4th-slot reserve
                            var bestSubs = RankBestReservesForCore(active3, allProfiles, TeamPlaystyleArchetype.Balanced, subVariants + 1);
                            foreach (var sub in bestSubs)
                            {
                                if (coreAdded >= subVariants || added >= budget) break;
                                if (tryAdd(
                                    new[] { active3[0].Id, active3[1].Id, active3[2].Id, sub.Id },
                                    "Ceiling · " + ShortName(active3[0].Definition.DisplayName) + " / " + ShortName(active3[1].Definition.DisplayName),
                                    subVariants))
                                {
                                    added++;
                                    coreAdded++;
                                }
                            }

                            if (coreAdded > 0) coresSeeded++;
                        }
                    }
                }
            }
        }

        private static void SeedOtkHighCcTeams(
            List<UnitCombatProfile> allProfiles,
            Dictionary<string, CharacterDefinition> byId,
            Dictionary<string, int> usage,
            int budget,
            Func<string[], string, int, bool> tryAdd)
        {
            // Pool of strong High-CC / High-Burst / Gauge-Control active units (not pure reserve-only)
            var activeCandidates = allProfiles
                .Where(p => !p.IsReserveOnly)
                .OrderByDescending(p => p.OffenseScore * 1.15 + p.CombatClassScore * 1.05 + p.ControlGaugeScore * 0.40 + p.RarityTier * 18.0 + (p.HasOpeningGauge ? 45.0 : 0.0))
                .GroupBy(p => TeamIdentityRules.Identity(p.Definition))
                .Select(g => g.First())
                .Take(10)
                .ToList();

            // Also include high-burst/high-CC units that happen to be dual-tagged or have strong offensive passives
            var burstAnchors = allProfiles
                .OrderByDescending(p => p.OffenseScore * 1.35 + p.CombatClassScore * 0.90 + p.RarityTier * 14.0 - (p.IsReserveOnly ? 90.0 : 0.0))
                .Take(8)
                .ToList();

            var pool = MergeDistinctProfiles(activeCandidates, burstAnchors, 11);
            var scored = EvaluateTopTriosWithBestReserve(pool, allProfiles, TeamPlaystyleArchetype.OtkHighCc, maxReservesPerCore: 2, maxTriosToEvaluate: 140);

            var added = 0;
            foreach (var cand in scored)
            {
                if (added >= budget) break;
                var label = "OTK High-CC · " + ShortName(byId[cand.Slots[0]].DisplayName) + " / " + ShortName(byId[cand.Slots[1]].DisplayName);
                if (tryAdd(cand.Slots, label, -1))
                    added++;
            }
        }

        private static void SeedStallSustainTeams(
            List<UnitCombatProfile> allProfiles,
            Dictionary<string, CharacterDefinition> byId,
            Dictionary<string, int> usage,
            int budget,
            Func<string[], string, int, bool> tryAdd)
        {
            // 1. Tank / Sustain / Control / Enemy-Weakening anchors
            var stallAnchors = allProfiles
                .Where(p => !p.IsReserveOnly)
                .OrderByDescending(p => p.StallTankScore * 1.25 + p.SustainScore * 1.15 + p.ControlGaugeScore * 0.85 +
                                        (p.HasTeamHealOrShield ? 55.0 : 0.0) + (p.HasEnemyWeakeningAura ? 55.0 : 0.0) + p.RarityTier * 10.0)
                .GroupBy(p => TeamIdentityRules.Identity(p.Definition))
                .Select(g => g.First())
                .Take(9)
                .ToList();

            // 2. Top carries that can anchor a Stall/Protect-the-Carry comp (e.g., Robert94 + Terry96 + Barbara/Kaeya + Joe96/Brian94!)
            var topCarries = allProfiles
                .Where(p => !p.IsReserveOnly)
                .OrderByDescending(p => p.OffenseScore * 1.3 + p.RarityTier * 16.0)
                .GroupBy(p => TeamIdentityRules.Identity(p.Definition))
                .Select(g => g.First())
                .Take(4)
                .ToList();

            var pool = MergeDistinctProfiles(stallAnchors, topCarries, 12);
            var scored = EvaluateTopTriosWithBestReserve(pool, allProfiles, TeamPlaystyleArchetype.StallSustain, maxReservesPerCore: 2, maxTriosToEvaluate: 180);

            var added = 0;
            foreach (var cand in scored)
            {
                if (added >= budget) break;
                var sub = allProfiles.FirstOrDefault(p => p.Id == cand.Slots[3]);
                var tag = sub != null && sub.TeamBuffs.Any(b => !string.IsNullOrEmpty(b.AttributeId) && b.IsDefensive)
                    ? FormatAttributeName(sub.TeamBuffs.First(b => !string.IsNullOrEmpty(b.AttributeId)).AttributeId) + " Stall"
                    : "Stall Sustain";
                var label = tag + " · " + ShortName(byId[cand.Slots[0]].DisplayName) + " / " + ShortName(byId[cand.Slots[1]].DisplayName);
                if (tryAdd(cand.Slots, label, -1))
                    added++;
            }
        }

        private static void SeedAttributeSynergyTeams(
            List<UnitCombatProfile> allProfiles,
            Dictionary<string, CharacterDefinition> byId,
            Dictionary<string, int> usage,
            int budget,
            Func<string[], string, int, bool> tryAdd)
        {
            // Find every attribute that has either attribute-restricted passive buffers OR >= 3 distinct fighters
            var byAttr = allProfiles
                .Where(p => !string.IsNullOrEmpty(p.AttributeId))
                .GroupBy(p => p.AttributeId, StringComparer.OrdinalIgnoreCase)
                .ToList();

            // Prioritize attributes that actually have attribute-restricted passive buffers (e.g. Blue: Joe96/Clark94/Heidern95/Sophitia, Green: Yuri94/Chang94/Chin94, Red: Benimaru94, Purple: Lisa)
            var attrBuffers = new Dictionary<string, List<UnitCombatProfile>>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in allProfiles)
            {
                foreach (var buff in p.TeamBuffs)
                {
                    if (string.IsNullOrEmpty(buff.AttributeId)) continue;
                    if (!attrBuffers.TryGetValue(buff.AttributeId, out var list))
                    {
                        list = new List<UnitCombatProfile>();
                        attrBuffers[buff.AttributeId] = list;
                    }
                    if (!list.Contains(p)) list.Add(p);
                }
            }

            var orderedAttrs = byAttr
                .Where(g => g.Select(p => TeamIdentityRules.Identity(p.Definition)).Distinct().Count() >= 3)
                .OrderByDescending(g => (attrBuffers.TryGetValue(g.Key, out var bl) ? bl.Count * 10 : 0) + g.Count())
                .ToList();

            if (orderedAttrs.Count == 0) return;

            var added = 0;
            var perAttrBudget = Math.Max(2, (int)Math.Ceiling((double)budget / orderedAttrs.Count));

            foreach (var group in orderedAttrs)
            {
                if (added >= budget) break;
                var attrId = group.Key;
                var attrName = FormatAttributeName(attrId);
                var sameAttr = group.ToList();
                attrBuffers.TryGetValue(attrId, out var buffers);

                var attrActives = sameAttr
                    .Where(p => !p.IsReserveOnly)
                    .OrderByDescending(p => p.OffenseScore + p.StallTankScore * 0.7 + p.SustainScore * 0.6 + p.ControlGaugeScore * 0.6 + p.RarityTier * 16.0)
                    .GroupBy(p => TeamIdentityRules.Identity(p.Definition))
                    .Select(g => g.First())
                    .Take(8)
                    .ToList();

                if (attrActives.Count < 3)
                {
                    attrActives = sameAttr
                        .OrderByDescending(p => p.OffenseScore + p.StallTankScore + p.RarityTier * 15.0)
                        .GroupBy(p => TeamIdentityRules.Identity(p.Definition))
                        .Select(g => g.First())
                        .Take(6)
                        .ToList();
                }
                if (attrActives.Count < 3) continue;

                // Build BOTH an Offensive/Nuke variant AND a Defensive/Stall variant for each supported attribute!
                var reservePool = buffers != null && buffers.Count > 0
                    ? MergeDistinctProfiles(buffers, allProfiles, allProfiles.Count)
                    : allProfiles;

                var attrAdded = 0;
                var styles = new[] { TeamPlaystyleArchetype.OtkHighCc, TeamPlaystyleArchetype.StallSustain, TeamPlaystyleArchetype.AttributeSynergy };
                foreach (var style in styles)
                {
                    if (attrAdded >= perAttrBudget || added >= budget) break;
                    var scored = EvaluateTopTriosWithBestReserve(attrActives, reservePool, style, maxReservesPerCore: 2, maxTriosToEvaluate: 60);
                    foreach (var cand in scored)
                    {
                        if (attrAdded >= perAttrBudget || added >= budget) break;
                        var styleWord = style == TeamPlaystyleArchetype.OtkHighCc ? "Nuke"
                            : style == TeamPlaystyleArchetype.StallSustain ? "Stall" : "Synergy";
                        var label = attrName + " " + styleWord + " · " + ShortName(byId[cand.Slots[0]].DisplayName) + " / " + ShortName(byId[cand.Slots[1]].DisplayName);
                        if (tryAdd(cand.Slots, label, -1))
                        {
                            attrAdded++;
                            added++;
                            break; // move to next playstyle for this attribute before adding more of the same style
                        }
                    }
                }
            }
        }

        private static void SeedTraitPairAndSeriesTeams(
            List<UnitCombatProfile> allProfiles,
            Dictionary<string, CharacterDefinition> byId,
            DungeonProfile profile,
            Dictionary<string, int> usage,
            int budget,
            Func<string[], string, int, bool> tryAdd)
        {
            var added = 0;

            // A. Explicit Roster-Requirement Pairs (e.g., Clark98 <-> Ralf98, Mature96 <-> Vice96)
            foreach (var anchor in allProfiles)
            {
                if (added >= budget) break;
                if (anchor.RosterDependencies.Count == 0) continue;

                foreach (var dep in anchor.RosterDependencies)
                {
                    if (added >= budget) break;
                    var partners = allProfiles
                        .Where(p => TeamIdentityRules.Identity(p.Definition) != TeamIdentityRules.Identity(anchor.Definition) &&
                                    p.MatchesFilter(dep.AttributeId, dep.TraitId, dep.SeriesId, dep.FamilyId))
                        .OrderByDescending(p => p.OffenseScore + p.StallTankScore + p.RarityTier * 15.0)
                        .Take(Math.Max(1, dep.Threshold))
                        .ToList();

                    if (partners.Count < dep.Threshold) continue;

                    var activeSeed = new List<UnitCombatProfile> { anchor };
                    foreach (var partner in partners)
                    {
                        if (activeSeed.Count < 3 && !partner.IsReserveOnly)
                            activeSeed.Add(partner);
                    }

                    // Fill remaining active slots with highest-synergy teammates
                    var usedFamilies = new HashSet<(bool, string)>(activeSeed.Select(p => TeamIdentityRules.Identity(p.Definition)));
                    var fillActives = allProfiles
                        .Where(p => !p.IsReserveOnly && !usedFamilies.Contains(TeamIdentityRules.Identity(p.Definition)))
                        .OrderByDescending(p => (string.Equals(p.AttributeId, anchor.AttributeId, StringComparison.OrdinalIgnoreCase) ? 35.0 : 0.0) +
                                                p.OffenseScore * 0.7 + p.StallTankScore * 0.5 + p.ControlGaugeScore * 0.5 + p.RarityTier * 14.0)
                        .ToList();

                    foreach (var f in fillActives)
                    {
                        if (activeSeed.Count >= 3) break;
                        if (usedFamilies.Add(TeamIdentityRules.Identity(f.Definition)))
                            activeSeed.Add(f);
                    }
                    if (activeSeed.Count < 3) continue;

                    var bestSub = RankBestReservesForCore(activeSeed, allProfiles, TeamPlaystyleArchetype.TraitPairSynergy, 1).FirstOrDefault();
                    if (bestSub == null) continue;

                    var label = "Pair · " + ShortName(anchor.Definition.DisplayName) + " / " + ShortName(partners[0].Definition.DisplayName);
                    if (tryAdd(new[] { activeSeed[0].Id, activeSeed[1].Id, activeSeed[2].Id, bestSub.Id }, label, -1))
                        added++;
                }
            }

            // B. Trait-Restricted Passive Synergy Cores (trait.women, trait.region.mondstadt, trait.region.liyue, trait.tekken, trait.japan, etc.)
            var passiveTraits = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in allProfiles)
            {
                foreach (var buff in p.TeamBuffs)
                    if (!string.IsNullOrEmpty(buff.TraitId)) passiveTraits.Add(buff.TraitId);
            }

            foreach (var traitId in passiveTraits)
            {
                if (added >= budget) break;
                var traitMembers = allProfiles
                    .Where(p => p.HasTrait(traitId))
                    .OrderByDescending(p => p.OffenseScore + p.StallTankScore * 0.7 + p.SustainScore * 0.7 + p.RarityTier * 15.0)
                    .ToList();

                var distinctMembers = traitMembers
                    .GroupBy(p => TeamIdentityRules.Identity(p.Definition))
                    .Select(g => g.First())
                    .ToList();
                if (distinctMembers.Count < 3) continue;

                var traitActives = distinctMembers.Where(p => !p.IsReserveOnly).Take(7).ToList();
                if (traitActives.Count < 3) traitActives = distinctMembers.Take(6).ToList();

                var traitBuffers = allProfiles
                    .Where(p => p.TeamBuffs.Any(b => string.Equals(b.TraitId, traitId, StringComparison.OrdinalIgnoreCase)))
                    .ToList();
                var reservePool = MergeDistinctProfiles(traitBuffers, allProfiles, allProfiles.Count);

                var scored = EvaluateTopTriosWithBestReserve(traitActives, reservePool, TeamPlaystyleArchetype.TraitPairSynergy, maxReservesPerCore: 2, maxTriosToEvaluate: 40);
                var traitLabel = FormatTraitName(traitId);
                var traitAdded = 0;
                foreach (var cand in scored)
                {
                    if (traitAdded >= 2 || added >= budget) break;
                    var label = traitLabel + " · " + ShortName(byId[cand.Slots[0]].DisplayName) + " / " + ShortName(byId[cand.Slots[1]].DisplayName);
                    if (tryAdd(cand.Slots, label, -1))
                    {
                        traitAdded++;
                        added++;
                    }
                }
            }

            // C. Mono-Series Cores (if budget remains)
            var bySeries = allProfiles
                .GroupBy(p => DungeonProfile.NormalizeSeriesId(p.SeriesId) ?? "other")
                .Where(g => g.Select(p => TeamIdentityRules.Identity(p.Definition)).Distinct().Count() >= 4)
                .OrderByDescending(g => g.Count())
                .ToList();

            foreach (var grp in bySeries)
            {
                if (added >= budget) break;
                var seriesName = DungeonProfile.SeriesDisplayName(grp.Key);
                var members = grp.ToList();
                var actives = members.Where(p => !p.IsReserveOnly)
                    .OrderByDescending(p => p.OffenseScore + p.StallTankScore * 0.6 + p.RarityTier * 15.0)
                    .GroupBy(p => TeamIdentityRules.Identity(p.Definition)).Select(g => g.First())
                    .Take(7).ToList();
                if (actives.Count < 3) continue;

                var scored = EvaluateTopTriosWithBestReserve(actives, members, TeamPlaystyleArchetype.Balanced, maxReservesPerCore: 1, maxTriosToEvaluate: 35);
                foreach (var cand in scored.Take(2))
                {
                    if (added >= budget) break;
                    var label = seriesName + " · " + ShortName(byId[cand.Slots[0]].DisplayName) + " / " + ShortName(byId[cand.Slots[1]].DisplayName);
                    if (tryAdd(cand.Slots, label, -1))
                        added++;
                }
            }
        }

        private static void SeedDotAndElementalReactionTeams(
            List<UnitCombatProfile> allProfiles,
            Dictionary<string, CharacterDefinition> byId,
            Dictionary<string, int> usage,
            int budget,
            Func<string[], string, int, bool> tryAdd)
        {
            var added = 0;

            // 1. DOT/Status Applier + Exploiter Cores (Ignite/Burn, Bleed, Shock, Frostbite)
            var statusTags = new[] { CombatTags.Ignite, CombatTags.Bleed, CombatTags.Shock, "status.frostbite", "dot.bleed", "dot.shock" };
            foreach (var tag in statusTags)
            {
                if (added >= budget) break;
                var appliers = allProfiles.Where(p => p.AppliedTags.Contains(tag)).ToList();
                var exploiters = allProfiles.Where(p => p.ExploitedTags.Contains(tag)).ToList();
                var combined = MergeDistinctProfiles(exploiters, appliers, 8)
                    .Where(p => !p.IsReserveOnly)
                    .GroupBy(p => TeamIdentityRules.Identity(p.Definition)).Select(g => g.First())
                    .ToList();

                if (combined.Count < 2 || (appliers.Count == 0 && exploiters.Count == 0)) continue;

                // If only 2 units share the tag, bring in 2 top versatile partners to complete trios
                if (combined.Count < 3)
                {
                    var extras = allProfiles
                        .Where(p => !p.IsReserveOnly && !combined.Any(c => TeamIdentityRules.Identity(c.Definition) == TeamIdentityRules.Identity(p.Definition)))
                        .OrderByDescending(p => p.OffenseScore + p.ControlGaugeScore + p.RarityTier * 12.0)
                        .Take(3);
                    combined.AddRange(extras);
                }

                var scored = EvaluateTopTriosWithBestReserve(combined, allProfiles, TeamPlaystyleArchetype.DotReaction, maxReservesPerCore: 1, maxTriosToEvaluate: 30);
                foreach (var cand in scored.Take(2))
                {
                    if (added >= budget) break;
                    var tagName = FormatTagName(tag);
                    var label = tagName + " · " + ShortName(byId[cand.Slots[0]].DisplayName) + " / " + ShortName(byId[cand.Slots[1]].DisplayName);
                    if (tryAdd(cand.Slots, label, -1))
                        added++;
                }
            }

            // 2. Multi-Element Reaction Cores (Genshin / Elemental kits: Freeze, Vaporize, Electro-Charged, Overload, Swirl)
            var elementalUnits = allProfiles
                .Where(p => p.Elements.Count > 0 && !p.IsReserveOnly)
                .OrderByDescending(p => p.OffenseScore + p.SustainScore * 0.7 + p.ControlGaugeScore * 0.7 + p.RarityTier * 14.0)
                .GroupBy(p => TeamIdentityRules.Identity(p.Definition)).Select(g => g.First())
                .Take(9)
                .ToList();

            if (elementalUnits.Count >= 3 && added < budget)
            {
                var scored = EvaluateTopTriosWithBestReserve(elementalUnits, allProfiles, TeamPlaystyleArchetype.DotReaction, maxReservesPerCore: 1, maxTriosToEvaluate: 50);
                foreach (var cand in scored)
                {
                    if (added >= budget) break;
                    var label = "Elemental · " + ShortName(byId[cand.Slots[0]].DisplayName) + " / " + ShortName(byId[cand.Slots[1]].DisplayName);
                    if (tryAdd(cand.Slots, label, -1))
                        added++;
                }
            }
        }

        private static void SeedNewlyUnlockedChallengers(
            List<UnitCombatProfile> allProfiles,
            Dictionary<string, CharacterDefinition> byId,
            DungeonProfile profile,
            int budget,
            Func<string[], string, int, bool> tryAdd)
        {
            var newlyUnlocked = allProfiles.Where(p =>
            {
                var c = p.Definition;
                var cp = (int)CharacterPhaseRules.ResolveMainPhase(c.MainPhase, c.CategoryId);
                var cs = CharacterPhaseRules.SubPhaseCode(CharacterPhaseRules.ResolveSubPhase(c.SubPhase, c.CategoryId));
                return cp == profile.Phase && cs == profile.SubPhase;
            }).OrderByDescending(p => p.RarityTier * 100.0 + p.CombatClassScore + p.OffenseScore).ToList();

            var added = 0;
            foreach (var anchor in newlyUnlocked)
            {
                if (added >= budget) break;

                if (anchor.IsReserveOnly)
                {
                    // Find 3 active fighters that ACTUALLY benefit from this new Reserve unit's Attribute/Trait/Style!
                    var compatibleActives = allProfiles
                        .Where(p => !p.IsReserveOnly && TeamIdentityRules.Identity(p.Definition) != TeamIdentityRules.Identity(anchor.Definition))
                        .OrderByDescending(p => ScoreCompatibilityWithReserve(p, anchor))
                        .GroupBy(p => TeamIdentityRules.Identity(p.Definition)).Select(g => g.First())
                        .Take(5)
                        .ToList();

                    if (compatibleActives.Count >= 3)
                    {
                        var slots = new[] { compatibleActives[0].Id, compatibleActives[1].Id, compatibleActives[2].Id, anchor.Id };
                        if (tryAdd(slots, ShortName(compatibleActives[0].Definition.DisplayName) + " · " + ShortName(anchor.Definition.DisplayName) + " Challenger", -1))
                            added++;
                    }
                }
                else
                {
                    // Pick 2 best synergy-compatible active partners + best synergy-compatible reserve for this new fighter
                    var archetype = InferSingleUnitArchetype(anchor);
                    var partners = allProfiles
                        .Where(p => !p.IsReserveOnly && TeamIdentityRules.Identity(p.Definition) != TeamIdentityRules.Identity(anchor.Definition))
                        .OrderByDescending(p => ScorePairSynergy(anchor, p, archetype))
                        .GroupBy(p => TeamIdentityRules.Identity(p.Definition)).Select(g => g.First())
                        .Take(5)
                        .ToList();

                    if (partners.Count >= 2)
                    {
                        var active3 = new[] { anchor, partners[0], partners[1] };
                        var sub = RankBestReservesForCore(active3, allProfiles, archetype, 1).FirstOrDefault();
                        if (sub != null && tryAdd(
                            new[] { anchor.Id, partners[0].Id, partners[1].Id, sub.Id },
                            ShortName(anchor.Definition.DisplayName) + " · " + ShortName(partners[0].Definition.DisplayName) + " Challenger",
                            -1))
                        {
                            added++;
                        }
                    }
                }
            }
        }

        private static void FillWithSynergyGuidedDiversity(
            List<UnitCombatProfile> allProfiles,
            Dictionary<string, CharacterDefinition> byId,
            Dictionary<string, int> usage,
            System.Random rng,
            int maxNew,
            int perCharCap,
            List<GeneratedCandidateTeam> results,
            Func<string[], string, int, bool> tryAdd)
        {
            var archetypes = new[]
            {
                TeamPlaystyleArchetype.OtkHighCc,
                TeamPlaystyleArchetype.StallSustain,
                TeamPlaystyleArchetype.AttributeSynergy,
                TeamPlaystyleArchetype.Balanced
            };

            // Pass 1: respect per-core cap, sampling underrepresented anchors + synergy partners + best matching sub
            for (var attempt = 0; attempt < maxNew * 10 && results.Count < maxNew; attempt++)
            {
                var style = archetypes[attempt % archetypes.Length];
                var picked = BuildSynergyGuidedTeam(allProfiles, usage, style, rng, perCharCap);
                if (picked == null) break;
                var prefix = style == TeamPlaystyleArchetype.OtkHighCc ? "OTK"
                    : style == TeamPlaystyleArchetype.StallSustain ? "Stall"
                    : style == TeamPlaystyleArchetype.AttributeSynergy ? "Synergy" : "Flex";
                tryAdd(picked, prefix + " · " + ShortName(byId[picked[0]].DisplayName) + " / " + ShortName(byId[picked[1]].DisplayName), -1);
            }

            // Pass 2 (tiny rosters only): relax core cap so small 5-7 unit rosters can still fill requested MaxTeams
            if (results.Count < maxNew)
            {
                for (var attempt = 0; attempt < maxNew * 6 && results.Count < maxNew; attempt++)
                {
                    var style = archetypes[attempt % archetypes.Length];
                    var picked = BuildSynergyGuidedTeam(allProfiles, usage, style, rng, perCharCap);
                    if (picked == null) break;
                    tryAdd(picked, null, 99);
                }
            }
        }

        private static string[] BuildSynergyGuidedTeam(
            List<UnitCombatProfile> allProfiles,
            Dictionary<string, int> usage,
            TeamPlaystyleArchetype style,
            System.Random rng,
            int perCharCap = int.MaxValue)
        {
            var eligibleProfiles = perCharCap < int.MaxValue
                ? allProfiles.Where(p => !usage.TryGetValue(p.Id, out var u) || u < perCharCap).ToList()
                : allProfiles;
            if (eligibleProfiles.Select(p => TeamIdentityRules.Identity(p.Definition)).Distinct().Count() < 4)
                return null;

            var activeCandidates = eligibleProfiles.Where(p => !p.IsReserveOnly).ToList();
            if (activeCandidates.Select(p => TeamIdentityRules.Identity(p.Definition)).Distinct().Count() < 3)
                activeCandidates = eligibleProfiles;

            // Pick an anchor biased toward playstyle strength & lower usage (so viable overlooked units get tested!)
            var anchor = activeCandidates
                .Select(p =>
                {
                    var used = usage.TryGetValue(p.Id, out var u) ? u : 0;
                    var styleFit = style == TeamPlaystyleArchetype.OtkHighCc
                        ? p.OffenseScore + p.CombatClassScore * 0.7
                        : style == TeamPlaystyleArchetype.StallSustain
                            ? p.StallTankScore + p.SustainScore + p.ControlGaugeScore * 0.6
                            : p.OffenseScore * 0.7 + p.StallTankScore * 0.5 + p.CombatClassScore * 0.5;
                    var score = styleFit * 0.025 + p.RarityTier * 0.45 - used * 0.35 + rng.NextDouble() * 2.2;
                    return (Profile: p, Score: score);
                })
                .OrderByDescending(x => x.Score)
                .First().Profile;

            var chosen = new List<UnitCombatProfile> { anchor };
            var chosenFamilies = new HashSet<(bool, string)> { TeamIdentityRules.Identity(anchor.Definition) };

            for (var slot = 0; slot < 2; slot++)
            {
                var next = activeCandidates
                    .Where(p => !chosenFamilies.Contains(TeamIdentityRules.Identity(p.Definition)))
                    .Select(p =>
                    {
                        var used = usage.TryGetValue(p.Id, out var u) ? u : 0;
                        var syn = chosen.Sum(c => ScorePairSynergy(c, p, style)) / chosen.Count;
                        var score = syn * 0.02 - used * 0.28 + rng.NextDouble() * 1.9;
                        return (Profile: p, Score: score);
                    })
                    .OrderByDescending(x => x.Score)
                    .FirstOrDefault().Profile;

                if (next == null) return null;
                chosen.Add(next);
                chosenFamilies.Add(TeamIdentityRules.Identity(next.Definition));
            }

            // Pick 4th slot from top synergy-compatible reserves under perCharCap
            var topSubs = RankBestReservesForCore(chosen, eligibleProfiles, style, 4);
            if (topSubs.Count == 0) return null;
            var sub = topSubs
                .Select((p, idx) =>
                {
                    var used = usage.TryGetValue(p.Id, out var u) ? u : 0;
                    return (Profile: p, Score: (topSubs.Count - idx) * 1.1 - used * 0.22 + rng.NextDouble() * 1.4);
                })
                .OrderByDescending(x => x.Score)
                .First().Profile;

            return new[] { chosen[0].Id, chosen[1].Id, chosen[2].Id, sub.Id };
        }

        private static List<(string[] Slots, double Score)> EvaluateTopTriosWithBestReserve(
            List<UnitCombatProfile> activePool,
            List<UnitCombatProfile> reservePool,
            TeamPlaystyleArchetype archetype,
            int maxReservesPerCore,
            int maxTriosToEvaluate)
        {
            var uniqueActives = activePool
                .GroupBy(p => TeamIdentityRules.Identity(p.Definition))
                .Select(g => g.First())
                .ToList();

            var scored = new List<(string[] Slots, double Score)>();
            var evaluated = 0;

            for (var a = 0; a < uniqueActives.Count && evaluated < maxTriosToEvaluate; a++)
            {
                for (var b = a + 1; b < uniqueActives.Count && evaluated < maxTriosToEvaluate; b++)
                {
                    for (var c = b + 1; c < uniqueActives.Count && evaluated < maxTriosToEvaluate; c++)
                    {
                        evaluated++;
                        var active3 = new[] { uniqueActives[a], uniqueActives[b], uniqueActives[c] };
                        var bestSubs = RankBestReservesForCore(active3, reservePool, archetype, Math.Max(1, maxReservesPerCore));
                        foreach (var sub in bestSubs)
                        {
                            var team4 = new[] { active3[0], active3[1], active3[2], sub };
                            var score = TeamSynergyEvaluator.ScoreTeam(team4, archetype);
                            scored.Add((new[] { active3[0].Id, active3[1].Id, active3[2].Id, sub.Id }, score));
                        }
                    }
                }
            }

            return scored.OrderByDescending(x => x.Score).ToList();
        }

        private static List<UnitCombatProfile> RankBestReservesForCore(
            IReadOnlyList<UnitCombatProfile> active3,
            IReadOnlyList<UnitCombatProfile> allProfiles,
            TeamPlaystyleArchetype archetype,
            int count)
        {
            var actFamilies = new HashSet<(bool, string)>(active3.Select(p => TeamIdentityRules.Identity(p.Definition)));
            return allProfiles
                .Where(p => !actFamilies.Contains(TeamIdentityRules.Identity(p.Definition)))
                .Select(p => (Profile: p, Fit: TeamSynergyEvaluator.ScoreReserveFit(active3, p, archetype)))
                .OrderByDescending(x => x.Fit)
                .ThenByDescending(x => x.Profile.CombatClass)
                .ThenBy(x => x.Profile.Id, StringComparer.Ordinal)
                .Take(Math.Max(1, count))
                .Select(x => x.Profile)
                .ToList();
        }

        private static double ScoreCompatibilityWithReserve(UnitCombatProfile active, UnitCombatProfile reserve)
        {
            var score = active.OffenseScore * 0.7 + active.StallTankScore * 0.5 + active.RarityTier * 14.0;
            foreach (var buff in reserve.TeamBuffs)
            {
                if (buff.Relation == PassiveRelation.Allies &&
                    active.MatchesFilter(buff.AttributeId, buff.TraitId, buff.SeriesId, buff.FamilyId))
                {
                    var isRestricted = !string.IsNullOrEmpty(buff.AttributeId) || !string.IsNullOrEmpty(buff.TraitId) ||
                                       !string.IsNullOrEmpty(buff.SeriesId) || !string.IsNullOrEmpty(buff.FamilyId);
                    score += isRestricted ? 140.0 + buff.Strength * 10.0 : buff.Strength * 6.0;
                }
            }
            return score;
        }

        private static double ScorePairSynergy(UnitCombatProfile a, UnitCombatProfile b, TeamPlaystyleArchetype archetype)
        {
            var score = archetype == TeamPlaystyleArchetype.OtkHighCc
                ? b.OffenseScore * 1.1 + b.CombatClassScore * 0.8 + b.ControlGaugeScore * 0.4 + b.RarityTier * 12.0
                : archetype == TeamPlaystyleArchetype.StallSustain
                    ? b.StallTankScore * 1.1 + b.SustainScore * 1.0 + b.ControlGaugeScore * 0.7 + b.RarityTier * 10.0
                    : b.OffenseScore * 0.75 + b.StallTankScore * 0.65 + b.SustainScore * 0.45 + b.ControlGaugeScore * 0.5 + b.RarityTier * 12.0;

            if (!string.IsNullOrEmpty(a.AttributeId) && string.Equals(a.AttributeId, b.AttributeId, StringComparison.OrdinalIgnoreCase))
                score += 32.0;

            foreach (var buff in a.TeamBuffs)
            {
                if (buff.Relation == PassiveRelation.Allies && b.MatchesFilter(buff.AttributeId, buff.TraitId, buff.SeriesId, buff.FamilyId))
                    score += 35.0;
            }
            foreach (var buff in b.TeamBuffs)
            {
                if (buff.Relation == PassiveRelation.Allies && a.MatchesFilter(buff.AttributeId, buff.TraitId, buff.SeriesId, buff.FamilyId))
                    score += 35.0;
            }
            foreach (var dep in a.RosterDependencies)
                if (b.MatchesFilter(dep.AttributeId, dep.TraitId, dep.SeriesId, dep.FamilyId)) score += 90.0;
            foreach (var dep in b.RosterDependencies)
                if (a.MatchesFilter(dep.AttributeId, dep.TraitId, dep.SeriesId, dep.FamilyId)) score += 90.0;

            foreach (var t in a.AppliedTags)
                if (b.ExploitedTags.Contains(t)) score += 45.0;
            foreach (var t in b.AppliedTags)
                if (a.ExploitedTags.Contains(t)) score += 45.0;

            return score;
        }

        private static TeamPlaystyleArchetype InferSingleUnitArchetype(UnitCombatProfile p)
        {
            if (p.StallTankScore + p.SustainScore > p.OffenseScore * 1.45)
                return TeamPlaystyleArchetype.StallSustain;
            if (p.OffenseScore >= 65.0 || p.CombatClassScore >= 75.0 || p.HasOpeningGauge)
                return TeamPlaystyleArchetype.OtkHighCc;
            return TeamPlaystyleArchetype.Balanced;
        }

        private static TeamPlaystyleArchetype InferCoreArchetype(IReadOnlyList<UnitCombatProfile> active3)
        {
            if (active3 == null || active3.Count == 0) return TeamPlaystyleArchetype.Balanced;
            var avgOff = active3.Average(p => p.OffenseScore);
            var avgTankSus = active3.Average(p => (p.StallTankScore + p.SustainScore) * 0.5);
            if (avgTankSus > avgOff * 1.08 || active3.Any(p => p.HasTeamHealOrShield || p.HasEnemyWeakeningAura))
                return TeamPlaystyleArchetype.StallSustain;
            if (avgOff >= 60.0 || active3.Average(p => p.CombatClassScore) >= 70.0)
                return TeamPlaystyleArchetype.OtkHighCc;
            return TeamPlaystyleArchetype.Balanced;
        }

        private static List<UnitCombatProfile> MergeDistinctProfiles(
            List<UnitCombatProfile> primary,
            List<UnitCombatProfile> secondary,
            int maxCount)
        {
            var result = new List<UnitCombatProfile>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in primary)
            {
                if (result.Count >= maxCount) break;
                if (seen.Add(p.Id)) result.Add(p);
            }
            foreach (var p in secondary)
            {
                if (result.Count >= maxCount) break;
                if (seen.Add(p.Id)) result.Add(p);
            }
            return result;
        }

        /// <summary>
        /// Given a strong 3-active core, generates the highest SYNERGY-COMPATIBLE 4th-slot Reserve variants
        /// (checking Attributes, Passive Restrictions, Traits, Roster Requirements, and Mode)
        /// not already present in existingTeamKeys so top cores get tested with their true optimal sub.
        /// </summary>
        public static List<GeneratedCandidateTeam> GenerateFourthSlotPlayoffVariants(
            string[] activeThreeIds,
            IReadOnlyList<CharacterDefinition> eligible,
            ISet<string> existingTeamKeys,
            int maxVariants = 4,
            BattleModeMask passiveMode = BattleModeMask.All)
        {
            var results = new List<GeneratedCandidateTeam>();
            if (activeThreeIds == null || activeThreeIds.Length < 3 || eligible == null || maxVariants <= 0)
                return results;

            var byId = new Dictionary<string, CharacterDefinition>(StringComparer.Ordinal);
            var cleanEligible = new List<CharacterDefinition>(eligible.Count);
            foreach (var c in eligible)
            {
                if (c != null && !string.IsNullOrWhiteSpace(c.Id) && !byId.ContainsKey(c.Id))
                {
                    byId.Add(c.Id, c);
                    cleanEligible.Add(c);
                }
            }

            var actSet = new HashSet<(bool HasFamily, string Id)>();
            var activeDefs = new List<CharacterDefinition>(3);
            for (var i = 0; i < 3; i++)
            {
                if (string.IsNullOrWhiteSpace(activeThreeIds[i]) || !byId.TryGetValue(activeThreeIds[i], out var fighter) ||
                    !actSet.Add(TeamIdentityRules.Identity(fighter)))
                    return results;
                activeDefs.Add(fighter);
            }

            var mode = passiveMode == 0 ? BattleModeMask.All : passiveMode;
            var profiles = UnitCombatProfile.AnalyzeRoster(cleanEligible, mode);
            var activeProfiles = activeDefs.Select(d => profiles[d.Id]).ToList();
            var coreArchetype = InferCoreArchetype(activeProfiles);

            var candidates = cleanEligible
                .Where(c => !actSet.Contains(TeamIdentityRules.Identity(c)))
                .Select(c => (Character: c, Fit: TeamSynergyEvaluator.ScoreReserveFit(activeProfiles, profiles[c.Id], coreArchetype)))
                .OrderByDescending(x => x.Fit)
                .ThenByDescending(x => GetPowerScore(x.Character))
                .ThenBy(x => x.Character.Id, StringComparer.Ordinal);

            foreach (var item in candidates)
            {
                if (results.Count >= maxVariants) break;
                var slots = new[] { activeThreeIds[0], activeThreeIds[1], activeThreeIds[2], item.Character.Id };
                if (!TeamMetaKeyRules.TryCanonicalizeTeam(slots, out var key, out var norm)) continue;
                if (existingTeamKeys != null && existingTeamKeys.Contains(key)) continue;

                var personality = ClassifyTeamPersonality(norm, byId);
                results.Add(new GeneratedCandidateTeam
                {
                    Slots = norm,
                    Archetype = DefaultLabel(norm, byId, personality),
                    Personality = personality
                });
            }

            return results;
        }

        /// <summary>
        /// Classifies a 4-fighter team's active trio into its Enemy AI personality archetype
        /// via AiPersonalityProfile.ClassifyDefinitions (Reckless, Defensive, Tactical, Genius).
        /// </summary>
        public static AiPersonality ClassifyTeamPersonality(
            IReadOnlyList<string> slots,
            IReadOnlyDictionary<string, CharacterDefinition> byId)
        {
            if (slots == null || slots.Count == 0 || byId == null)
                return AiPersonality.Genius;

            var activeDefs = new List<CharacterDefinition>(3);
            var limit = Math.Min(3, slots.Count);
            for (var i = 0; i < limit; i++)
            {
                var id = slots[i];
                if (!string.IsNullOrEmpty(id) && byId.TryGetValue(id, out var def) && def != null)
                    activeDefs.Add(def);
            }
            return AiPersonalityProfile.ClassifyDefinitions(activeDefs);
        }

        /// <summary>
        /// Orchestrates a new candidate team of the requested Enemy AI personality by combining
        /// learned high-lift pairs from PairSynergyMatrix with kit-aware 3rd-active &amp; 4th-reserve
        /// selection, strictly respecting per-character and per-active-core pool caps.
        /// </summary>
        public static GeneratedCandidateTeam BuildPairSynergyChallenger(
            IReadOnlyList<CharacterDefinition> eligible,
            PairSynergyMatrix pairMatrix,
            AiPersonality targetPersonality,
            ISet<string> existingTeamKeys,
            IReadOnlyDictionary<string, int> poolCharCounts,
            int maxPerChar,
            IReadOnlyDictionary<string, int> poolCoreCounts,
            int maxPerActiveCore,
            BattleModeMask passiveMode,
            System.Random rng)
        {
            if (eligible == null || eligible.Count < 4) return null;
            var rand = rng ?? new System.Random();

            var byId = new Dictionary<string, CharacterDefinition>(StringComparer.Ordinal);
            var cleanEligible = new List<CharacterDefinition>(eligible.Count);
            foreach (var c in eligible)
            {
                if (c != null && !string.IsNullOrWhiteSpace(c.Id) && !byId.ContainsKey(c.Id))
                {
                    byId.Add(c.Id, c);
                    cleanEligible.Add(c);
                }
            }

            bool UnderCharCap(string id) =>
                maxPerChar <= 0 || poolCharCounts == null || !poolCharCounts.TryGetValue(id, out var cnt) || cnt < maxPerChar;

            var availableIds = new HashSet<string>(
                cleanEligible.Where(c => UnderCharCap(c.Id)).Select(c => c.Id),
                StringComparer.Ordinal);
            if (availableIds.Count < 4) return null;

            var mode = passiveMode == 0 ? BattleModeMask.All : passiveMode;
            var profiles = UnitCombatProfile.AnalyzeRoster(cleanEligible, mode);
            var availProfiles = cleanEligible.Where(c => availableIds.Contains(c.Id)).Select(c => profiles[c.Id]).ToList();
            var style = MapPersonalityToPlaystyle(targetPersonality);

            var topPairs = pairMatrix != null
                ? pairMatrix.GetTopSynergyPairs(availableIds, maxCount: 24, minMatches: 3)
                : new List<LearnedSynergyPair>();

            // Shuffle lightly among top learned pairs so evolution explores diverse combos instead of 1 pair forever
            var candidatePairs = topPairs
                .Where(p => p.Lift > -0.02 && !profiles[p.FirstId].IsReserveOnly && !profiles[p.SecondId].IsReserveOnly)
                .OrderByDescending(p => p.Lift + (rand.NextDouble() * 0.04))
                .Take(10)
                .ToList();

            foreach (var pair in candidatePairs)
            {
                var pA = profiles[pair.FirstId];
                var pB = profiles[pair.SecondId];
                if (TeamIdentityRules.Identity(pA.Definition) == TeamIdentityRules.Identity(pB.Definition)) continue;

                var usedFamilies = new HashSet<(bool, string)>
                {
                    TeamIdentityRules.Identity(pA.Definition),
                    TeamIdentityRules.Identity(pB.Definition)
                };

                var thirdCandidates = availProfiles
                    .Where(p => !p.IsReserveOnly && !usedFamilies.Contains(TeamIdentityRules.Identity(p.Definition)))
                    .Select(p =>
                    {
                        var kitSyn = ScorePairSynergy(pA, p, style) + ScorePairSynergy(pB, p, style);
                        var lift = pairMatrix != null
                            ? (pairMatrix.GetPairLift(pA.Id, p.Id) + pairMatrix.GetPairLift(pB.Id, p.Id)) * 300.0
                            : 0.0;
                        return (Profile: p, Score: kitSyn + lift + rand.NextDouble() * 25.0);
                    })
                    .OrderByDescending(x => x.Score)
                    .Take(8)
                    .ToList();

                foreach (var third in thirdCandidates)
                {
                    var active3 = new[] { pA, pB, third.Profile };
                    var activeDefs = new[] { pA.Definition, pB.Definition, third.Profile.Definition };
                    if (AiPersonalityProfile.ClassifyDefinitions(activeDefs) != targetPersonality)
                        continue;

                    var activeIds = new[] { pA.Id, pB.Id, third.Profile.Id };
                    if (maxPerActiveCore > 0 && poolCoreCounts != null &&
                        TeamMetaKeyRules.TryBuildActiveCoreKey(activeIds, out var coreKey) &&
                        poolCoreCounts.TryGetValue(coreKey, out var coreCnt) && coreCnt >= maxPerActiveCore)
                        continue;

                    var bestSubs = RankBestReservesForCore(active3, availProfiles, style, 4);
                    foreach (var sub in bestSubs)
                    {
                        var slots = new[] { pA.Id, pB.Id, third.Profile.Id, sub.Id };
                        if (!TeamMetaKeyRules.TryCanonicalizeTeam(slots, out var key, out var norm)) continue;
                        if (existingTeamKeys != null && existingTeamKeys.Contains(key)) continue;

                        return new GeneratedCandidateTeam
                        {
                            Slots = norm,
                            Archetype = targetPersonality + " · " + ShortName(pA.Definition.DisplayName) + " / " + ShortName(pB.Definition.DisplayName),
                            Personality = targetPersonality
                        };
                    }
                }
            }

            // Fallback when pair matrix is still cold: build a fresh kit-aware team matching targetPersonality under caps
            var usageMap = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var p in availProfiles)
                usageMap[p.Id] = poolCharCounts != null && poolCharCounts.TryGetValue(p.Id, out var c) ? c : 0;

            for (var attempt = 0; attempt < 24; attempt++)
            {
                var picked = BuildSynergyGuidedTeam(availProfiles, usageMap, style, rand);
                if (picked == null) break;
                if (ClassifyTeamPersonality(picked, byId) != targetPersonality) continue;
                if (!TeamMetaKeyRules.TryCanonicalizeTeam(picked, out var key, out var norm)) continue;
                if (existingTeamKeys != null && existingTeamKeys.Contains(key)) continue;
                if (maxPerActiveCore > 0 && poolCoreCounts != null &&
                    TeamMetaKeyRules.TryBuildActiveCoreKey(norm, out var coreKey) &&
                    poolCoreCounts.TryGetValue(coreKey, out var coreCnt) && coreCnt >= maxPerActiveCore)
                    continue;

                return new GeneratedCandidateTeam
                {
                    Slots = norm,
                    Archetype = DefaultLabel(norm, byId, targetPersonality),
                    Personality = targetPersonality
                };
            }

            return null;
        }

        private static void SeedPersonalityQuotaTeams(
            List<UnitCombatProfile> allProfiles,
            Dictionary<string, CharacterDefinition> byId,
            Dictionary<string, int> usage,
            Dictionary<AiPersonality, int> personalityCounts,
            int maxNew,
            int perCharCap,
            System.Random rng,
            Func<string[], string, int, bool> tryAdd)
        {
            var targetPerPersonality = Math.Max(2, maxNew / 4);
            var personalities = new[]
            {
                AiPersonality.Reckless,
                AiPersonality.Defensive,
                AiPersonality.Tactical,
                AiPersonality.Genius
            };

            foreach (var target in personalities)
            {
                var style = MapPersonalityToPlaystyle(target);
                var attempts = 0;
                while (personalityCounts[target] < targetPerPersonality && attempts++ < maxNew * 3)
                {
                    var picked = BuildSynergyGuidedTeam(allProfiles, usage, style, rng, perCharCap);
                    if (picked == null) break;
                    if (ClassifyTeamPersonality(picked, byId) != target) continue;
                    tryAdd(picked, DefaultLabel(picked, byId, target), -1);
                }
            }
        }

        private static TeamPlaystyleArchetype MapPersonalityToPlaystyle(AiPersonality personality) => personality switch
        {
            AiPersonality.Reckless => TeamPlaystyleArchetype.OtkHighCc,
            AiPersonality.Defensive => TeamPlaystyleArchetype.StallSustain,
            AiPersonality.Tactical => TeamPlaystyleArchetype.DotReaction,
            _ => TeamPlaystyleArchetype.Balanced
        };

        /// <summary>
        /// Mutates one slot of a high-performing team with a synergy-compatible fighter (evaluated against
        /// the retained 3 teammates' Attributes, Passive Restrictions, Traits, and Playstyle) to discover
        /// upgraded meta compositions during iterative evolution without collapsing into generic SSR piles.
        /// </summary>
        public static GeneratedCandidateTeam TryMutateTeam(
            string[] parentSlots,
            IReadOnlyList<CharacterDefinition> eligible,
            ISet<string> existingTeamKeys,
            System.Random rng,
            BattleModeMask passiveMode = BattleModeMask.All)
        {
            if (parentSlots == null || parentSlots.Length != 4 || eligible == null || eligible.Count < 5)
                return null;

            var rand = rng ?? new System.Random();
            var byId = new Dictionary<string, CharacterDefinition>(StringComparer.Ordinal);
            var cleanEligible = new List<CharacterDefinition>(eligible.Count);
            foreach (var c in eligible)
            {
                if (c != null && !string.IsNullOrWhiteSpace(c.Id) && !byId.ContainsKey(c.Id))
                {
                    byId.Add(c.Id, c);
                    cleanEligible.Add(c);
                }
            }

            if (!TeamIdentityRules.HasUniqueCharacters(parentSlots.Select(id =>
                id != null && byId.TryGetValue(id, out var fighter) ? fighter : null))) return null;

            var mode = passiveMode == 0 ? BattleModeMask.All : passiveMode;
            var profiles = UnitCombatProfile.AnalyzeRoster(cleanEligible, mode);
            var parentProfiles = parentSlots.Select(id => profiles[id]).ToArray();
            var archetype = InferCoreArchetype(new[] { parentProfiles[0], parentProfiles[1], parentProfiles[2] });

            // 50% chance to test a new synergy-matched 4th-slot reserve specialist, 50% chance to upgrade one active slot
            var mutateReserve = rand.NextDouble() < 0.5;
            var slotIdx = mutateReserve ? 3 : rand.Next(3);
            var retained = new HashSet<(bool HasFamily, string Id)>(parentSlots.Where((id, index) => index != slotIdx)
                .Select(id => TeamIdentityRules.Identity(byId[id])));

            var available = cleanEligible
                .Where(c => c.Id != parentSlots[slotIdx] && !retained.Contains(TeamIdentityRules.Identity(c)))
                .Select(c =>
                {
                    var trial = (UnitCombatProfile[])parentProfiles.Clone();
                    trial[slotIdx] = profiles[c.Id];
                    var score = mutateReserve
                        ? TeamSynergyEvaluator.ScoreReserveFit(new[] { trial[0], trial[1], trial[2] }, trial[3], archetype)
                        : TeamSynergyEvaluator.ScoreTeam(trial, archetype);
                    return (Character: c, Score: score);
                })
                .OrderByDescending(x => x.Score)
                .Take(mutateReserve ? 5 : 6)
                .Select(x => x.Character)
                .ToList();

            if (available.Count == 0) return null;
            var replacement = available[rand.Next(available.Count)];
            var mutated = (string[])parentSlots.Clone();
            mutated[slotIdx] = replacement.Id;

            if (!TeamMetaKeyRules.TryCanonicalizeTeam(mutated, out var key, out var norm))
                return null;
            if (existingTeamKeys != null && existingTeamKeys.Contains(key))
                return null;

            var mutPersonality = ClassifyTeamPersonality(norm, byId);
            return new GeneratedCandidateTeam
            {
                Slots = norm,
                Archetype = DefaultLabel(norm, byId, mutPersonality),
                Personality = mutPersonality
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
                : (int)Math.Min(int.MaxValue, CombatClassRules.Score(stats) / 10);
            if (cc <= 0) cc = stats.Attack + stats.Defense + (stats.MaxHealth / 10);
            return rarityWeight + cc;
        }

        public static bool IsReserveSpecialist(CharacterDefinition c)
        {
            if (c == null) return false;
            var srcType = c.PassiveSource?.SourceType ?? string.Empty;
            if (srcType.IndexOf("SUB", StringComparison.OrdinalIgnoreCase) >= 0 ||
                srcType.IndexOf("Off-Field", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            if (c.Passive?.Auras != null && c.Passive.Auras.Any(a => a?.Gate?.Presence == PassivePresence.LivingReserve))
                return true;
            if (c.Passive?.Reactions != null && c.Passive.Reactions.Any(r => r?.Gate?.Presence == PassivePresence.LivingReserve))
                return true;

            var role = c.Role ?? string.Empty;
            if (role.IndexOf("4th Slot", StringComparison.OrdinalIgnoreCase) >= 0 ||
                role.IndexOf("4th SUB", StringComparison.OrdinalIgnoreCase) >= 0 ||
                role.IndexOf("(Sub)", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            return false;
        }

        public static bool IsReserveOnlySpecialist(CharacterDefinition c)
        {
            if (!IsReserveSpecialist(c)) return false;
            var role = (c?.Role ?? string.Empty).Trim();
            return role.IndexOf("Attacker", StringComparison.OrdinalIgnoreCase) < 0 &&
                   role.IndexOf("Tank", StringComparison.OrdinalIgnoreCase) < 0 &&
                   role.IndexOf("Defender", StringComparison.OrdinalIgnoreCase) < 0 &&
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
            var profile = UnitCombatProfile.Build(c, BattleModeMask.All);
            var score = GetPowerScore(c) + (profile.RawOffense * 45.0) + (profile.RawStallTank * 30.0) + (profile.RawControlGauge * 30.0);
            if (profile.IsReserveOnly) score -= 90000.0;
            return score;
        }

        public static double GetReserveSuitabilityScore(CharacterDefinition c)
        {
            if (c == null) return 0.0;
            var profile = UnitCombatProfile.Build(c, BattleModeMask.All);
            var score = GetPowerScore(c) + profile.RawReserveUtility * 200.0;
            if (profile.WorksFromReserve) score += 160000.0;
            if (profile.IsReserveOnly) score += 35000.0;
            if (HasRosterWidePassive(c)) score += 50000.0;
            return score;
        }

        private static string FormatAttributeName(string attrId)
        {
            if (string.IsNullOrWhiteSpace(attrId)) return "Element";
            var clean = attrId.StartsWith("attribute.", StringComparison.OrdinalIgnoreCase)
                ? attrId.Substring("attribute.".Length) : attrId;
            return clean.Length > 0 ? char.ToUpperInvariant(clean[0]) + clean.Substring(1) : "Element";
        }

        private static string FormatTraitName(string traitId)
        {
            if (string.IsNullOrWhiteSpace(traitId)) return "Trait";
            var clean = traitId;
            if (clean.StartsWith("trait.region.", StringComparison.OrdinalIgnoreCase))
                clean = clean.Substring("trait.region.".Length);
            else if (clean.StartsWith("trait.", StringComparison.OrdinalIgnoreCase))
                clean = clean.Substring("trait.".Length);
            clean = clean.Replace('-', ' ');
            return clean.Length > 0 ? char.ToUpperInvariant(clean[0]) + clean.Substring(1) : "Trait";
        }

        private static string FormatTagName(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return "Reaction";
            var idx = tag.LastIndexOf('.');
            var clean = idx >= 0 && idx + 1 < tag.Length ? tag.Substring(idx + 1) : tag;
            return clean.Length > 0 ? char.ToUpperInvariant(clean[0]) + clean.Substring(1) : "Reaction";
        }

        private static string DefaultLabel(string[] slots, Dictionary<string, CharacterDefinition> byId, AiPersonality personality = AiPersonality.Genius)
        {
            if (slots == null || slots.Length < 2) return personality + " Formation";
            var n0 = byId.TryGetValue(slots[0], out var c0) ? ShortName(c0.DisplayName) : slots[0];
            var n1 = byId.TryGetValue(slots[1], out var c1) ? ShortName(c1.DisplayName) : slots[1];
            return personality + " · " + n0 + " / " + n1;
        }

        private static string ShortName(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName)) return "Fighter";
            var close = displayName.IndexOf(']');
            return close >= 0 && close + 1 < displayName.Length ? displayName.Substring(close + 1).Trim() : displayName.Trim();
        }
    }
}
