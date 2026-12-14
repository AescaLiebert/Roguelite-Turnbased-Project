using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Contracts.Meta;
using FightingAllstar.Core.Run;

namespace FightingAllstar.Core.Meta
{
    public sealed class TeamMetaRankingConfig
    {
        public int MinBucketPlayerRuns = 50;
        public int MinBucketAiMatches = 200;
        public int MinTeamAiMatches = 10;
        public int MinTeamPlayerRuns = 3;
        public bool AllowAiSeededColdStart = true;
        public int WinRatePriorMatches = 20;
        public int EloPriorMatches = 10;
        public int DominancePriorMatches = 8;
        /// <summary>Weight given to draws in win-rate calculation (&lt; 0.5 discourages 40-turn stall comps).</summary>
        public double DrawCredit = 0.35;
        /// <summary>Logistic Elo scale dividing (Elo - 1500) when normalizing Strength-of-Schedule into 0..1.</summary>
        public double EloLogisticScale = 350.0;
        /// <summary>AI strength blend weights (when dominance telemetry is recorded): Elo + WinRate + Dominance = 10000 bp.</summary>
        public int AiEloWeightBp = 5500;
        public int AiWinRateWeightBp = 3000;
        public int AiDominanceWeightBp = 1500;
        public double UseRateLogGamma = 25.0;
        public int WinRateWeightBp = 6500;
        public int MaxEntriesPerBucket = 100;
        /// <summary>Maximum times any single character may appear in the Top 20 of the All META tierlist (0 = unlimited).</summary>
        public int MaxCharacterAppearancesInTop20 = 3;
        /// <summary>Minimum Elo required for a non-capped lower-ranked team to leapfrog higher-ranked capped winners into Top 20.</summary>
        public int MinEloForTop20Promotion = 1500;
        /// <summary>Maximum share of the full bucket list any single character may occupy (e.g. 0.25 = at most 25%, 0 = unlimited).</summary>
        public double MaxCharacterShareInBucket = 0.25;
        public int SPlusMinWinRateBp = 6000;

        public static TeamMetaRankingConfig Default => new TeamMetaRankingConfig();
    }

    /// <summary>
    /// Computes strict Phase/Sub-Phase-isolated Team META Tierlist snapshots from
    /// player usage samples and ML-Agents paired-side win-rate evaluations.
    /// </summary>
    public static class TeamMetaRankingEngine
    {
        private sealed class TeamAccumulator
        {
            public string TeamKey;
            public int PlayerRuns;
            public int AiWins;
            public int AiLosses;
            public int AiDraws;
            public int BestOrderWeight = -1;
            public string[] BestSlotOrder;
            public long WeightedEloSum;
            public int EloMatches;
            public long WeightedHpSum;
            public int HpMatches;
            public long WeightedWinTurnsSum;
            public int WinTurnWins;
            public int CleanWins;
            public bool IsManualTeam;
            public string DisplayArchetype;

            public int AiMatches => AiWins + AiLosses + AiDraws;
        }

        /// <summary>
        /// Soft-resets Top-K reigning champion teams from a previous sub-phase into the next sub-phase:
        /// pulls Elo toward 1500 by eloRetention and caps prior match volume to maxSeedMatches so old teams
        /// start as defending benchmarks yet naturally fall off if new-phase teams beat them.
        /// Player Use Rate is NEVER carried over.
        /// </summary>
        public static List<AiTeamEvaluationRecord> CreateSoftResetCarryover(
            AiBucketEvaluationBatch previousBatch,
            string targetBucketKey,
            int topK = 32,
            double eloRetention = 0.50,
            int maxSeedMatches = 8)
        {
            var carried = new List<AiTeamEvaluationRecord>();
            if (previousBatch?.Results == null || string.IsNullOrWhiteSpace(targetBucketKey)) return carried;

            var clampedRetention = Math.Max(0.0, Math.Min(1.0, eloRetention));
            var seedCap = Math.Max(1, maxSeedMatches);
            var limit = Math.Max(1, topK);

            var ranked = previousBatch.Results
                .Where(r => r != null && r.TotalMatches > 0 && TeamMetaKeyRules.TryCanonicalizeTeam(r.Slots, out _, out _))
                .OrderByDescending(r => r.EloRating)
                .ThenByDescending(r => (r.Wins + 0.5 * r.Draws) / Math.Max(1, r.TotalMatches))
                .Take(limit)
                .ToList();

            foreach (var rec in ranked)
            {
                var total = rec.TotalMatches;
                var seedTotal = Math.Min(seedCap, total);
                var winRatio = (double)Math.Max(0, rec.Wins) / total;
                var drawRatio = (double)Math.Max(0, rec.Draws) / total;

                var seedWins = (int)Math.Round(seedTotal * winRatio);
                var seedDraws = (int)Math.Round(seedTotal * drawRatio);
                if (seedWins + seedDraws > seedTotal)
                    seedDraws = Math.Max(0, seedTotal - seedWins);
                var seedLosses = Math.Max(0, seedTotal - seedWins - seedDraws);

                var baseElo = rec.EloRating > 0 ? rec.EloRating : 1500;
                var seedElo = (int)Math.Round(1500.0 + clampedRetention * (baseElo - 1500.0));

                carried.Add(new AiTeamEvaluationRecord
                {
                    BucketKey = targetBucketKey,
                    Slots = (string[])rec.Slots.Clone(),
                    DisplayArchetype = rec.DisplayArchetype,
                    Wins = seedWins,
                    Losses = seedLosses,
                    Draws = seedDraws,
                    EloRating = seedElo,
                    IsManualTeam = rec.IsManualTeam,
                    ModelVersion = rec.ModelVersion
                });
            }

            return carried;
        }

        public static TeamMetaSnapshot BuildSnapshot(
            DungeonProfile profile,
            string contentVersion,
            IReadOnlyList<TeamUsageSample> playerSamples,
            IReadOnlyList<AiTeamEvaluationRecord> aiEvaluations,
            long generatedAtUnixSeconds,
            TeamMetaRankingConfig config = null,
            TeamMetaSnapshot previousPhaseSnapshot = null)
        {
            var cfg = config ?? TeamMetaRankingConfig.Default;
            var seriesKey = TeamMetaKeyRules.NormalizeSeriesKey(profile?.SeriesId);
            var phase = Math.Max(0, profile?.Phase ?? 0);
            var subPhase = Math.Max(0, profile?.SubPhase ?? 0);
            var mode = profile?.Mode ?? DungeonMode.Route;
            var normalizedVersion = TeamMetaKeyRules.NormalizeContentVersion(contentVersion);
            var bucketKey = TeamMetaKeyRules.BuildBucketKey(seriesKey, phase, subPhase, mode, normalizedVersion);

            var snapshot = new TeamMetaSnapshot
            {
                BucketKey = bucketKey,
                SeriesId = seriesKey == TeamMetaKeyRules.OpenCircuitSeriesKey ? null : seriesKey,
                Phase = phase,
                SubPhase = subPhase,
                Mode = TeamMetaKeyRules.NormalizeModeKey(mode),
                ContentVersion = normalizedVersion,
                GeneratedAtUnixSeconds = generatedAtUnixSeconds,
                Status = MetaBucketStatus.NotEnoughData
            };

            var accumulators = new Dictionary<string, TeamAccumulator>(StringComparer.Ordinal);
            var totalPlayerRuns = 0;
            var totalAiMatches = 0;

            if (playerSamples != null)
            {
                foreach (var sample in playerSamples)
                {
                    if (sample == null || sample.RunCount <= 0) continue;
                    // Strict phase/sub-phase isolation: never inherit records from another bucket.
                    if (!string.Equals(sample.BucketKey, bucketKey, StringComparison.Ordinal)) continue;
                    if (!TeamMetaKeyRules.TryCanonicalizeTeam(sample.Slots, out var teamKey, out var normalizedSlots)) continue;

                    totalPlayerRuns += sample.RunCount;
                    if (!accumulators.TryGetValue(teamKey, out var acc))
                    {
                        acc = new TeamAccumulator { TeamKey = teamKey };
                        accumulators.Add(teamKey, acc);
                    }
                    acc.PlayerRuns += sample.RunCount;
                    if (sample.RunCount > acc.BestOrderWeight)
                    {
                        acc.BestOrderWeight = sample.RunCount;
                        acc.BestSlotOrder = normalizedSlots;
                    }
                }
            }

            if (aiEvaluations != null)
            {
                foreach (var eval in aiEvaluations)
                {
                    if (eval == null) continue;
                    // Strict phase/sub-phase isolation: never inherit records from another bucket.
                    if (!string.Equals(eval.BucketKey, bucketKey, StringComparison.Ordinal)) continue;
                    var matches = eval.TotalMatches;
                    if (matches <= 0) continue;
                    if (!TeamMetaKeyRules.TryCanonicalizeTeam(eval.Slots, out var teamKey, out var normalizedSlots)) continue;

                    totalAiMatches += matches;
                    if (!accumulators.TryGetValue(teamKey, out var acc))
                    {
                        acc = new TeamAccumulator { TeamKey = teamKey };
                        accumulators.Add(teamKey, acc);
                    }
                    var wins = Math.Max(0, eval.Wins);
                    var losses = Math.Max(0, eval.Losses);
                    var draws = Math.Max(0, eval.Draws);
                    acc.AiWins += wins;
                    acc.AiLosses += losses;
                    acc.AiDraws += draws;
                    acc.WeightedEloSum += (long)(eval.EloRating > 0 ? eval.EloRating : 1500) * matches;
                    acc.EloMatches += matches;
                    if (eval.AvgRemainingHpBp > 0)
                    {
                        acc.WeightedHpSum += (long)Math.Min(10000, eval.AvgRemainingHpBp) * matches;
                        acc.HpMatches += matches;
                    }
                    if (eval.AvgWinTurnsX10 > 0 && wins > 0)
                    {
                        acc.WeightedWinTurnsSum += (long)eval.AvgWinTurnsX10 * wins;
                        acc.WinTurnWins += wins;
                    }
                    acc.CleanWins += Math.Max(0, Math.Min(wins, eval.CleanWinCount));
                    if (eval.IsManualTeam) acc.IsManualTeam = true;
                    if (!string.IsNullOrWhiteSpace(eval.DisplayArchetype) && string.IsNullOrWhiteSpace(acc.DisplayArchetype))
                        acc.DisplayArchetype = eval.DisplayArchetype.Trim();
                    if (acc.BestSlotOrder == null)
                        acc.BestSlotOrder = normalizedSlots;
                }
            }

            snapshot.TotalPlayerRuns = totalPlayerRuns;
            snapshot.TotalAiMatches = totalAiMatches;

            var hasEnoughAi = totalAiMatches >= Math.Max(1, cfg.MinBucketAiMatches);
            var hasEnoughPlayers = totalPlayerRuns >= Math.Max(1, cfg.MinBucketPlayerRuns);

            if (!hasEnoughAi)
            {
                snapshot.Status = MetaBucketStatus.NotEnoughData;
                return snapshot;
            }

            if (!hasEnoughPlayers && !cfg.AllowAiSeededColdStart)
            {
                snapshot.Status = MetaBucketStatus.NotEnoughData;
                return snapshot;
            }

            var status = hasEnoughPlayers ? MetaBucketStatus.Ready : MetaBucketStatus.AiSeededOnly;

            var eligible = new List<TeamAccumulator>();
            foreach (var acc in accumulators.Values)
            {
                if (acc.AiMatches < Math.Max(1, cfg.MinTeamAiMatches)) continue;
                if (status == MetaBucketStatus.Ready && acc.PlayerRuns < Math.Max(0, cfg.MinTeamPlayerRuns)) continue;
                if (acc.BestSlotOrder == null || acc.BestSlotOrder.Length != 4) continue;
                eligible.Add(acc);
            }

            if (eligible.Count == 0)
            {
                snapshot.Status = MetaBucketStatus.NotEnoughData;
                return snapshot;
            }

            var maxUseRate = 0.0;
            if (status == MetaBucketStatus.Ready && totalPlayerRuns > 0)
            {
                foreach (var acc in eligible)
                {
                    var u = (double)acc.PlayerRuns / totalPlayerRuns;
                    if (u > maxUseRate) maxUseRate = u;
                }
            }

            var winWeight = Math.Max(0, Math.Min(10000, cfg.WinRateWeightBp)) / 10000.0;
            var useWeight = 1.0 - winWeight;
            var priorM = Math.Max(0, cfg.WinRatePriorMatches);
            var eloPriorM = Math.Max(0, cfg.EloPriorMatches);
            var domPriorM = Math.Max(0, cfg.DominancePriorMatches);
            var drawCredit = Math.Max(0.0, Math.Min(0.5, cfg.DrawCredit));
            var eloScale = Math.Max(50.0, cfg.EloLogisticScale);
            var gamma = Math.Max(1.0, cfg.UseRateLogGamma);
            var useLogDenom = maxUseRate > 0.0 ? Math.Log(1.0 + gamma * maxUseRate) : 1.0;

            var entries = new List<TeamMetaEntry>(eligible.Count);
            foreach (var acc in eligible)
            {
                var effectiveWins = acc.AiWins + drawCredit * acc.AiDraws;
                var rawWinRate = effectiveWins / acc.AiMatches;
                var smoothedWinRate = (effectiveWins + priorM * 0.5) / (acc.AiMatches + priorM);

                var elo = acc.EloMatches > 0 ? (int)Math.Round((double)acc.WeightedEloSum / acc.EloMatches) : 1500;
                var shrunkElo = 1500.0 + (elo - 1500.0) * ((double)acc.AiMatches / (acc.AiMatches + eloPriorM));
                var normalizedElo = 1.0 / (1.0 + Math.Pow(10.0, -(shrunkElo - 1500.0) / eloScale));

                var avgHpBp = acc.HpMatches > 0 ? (int)Math.Round((double)acc.WeightedHpSum / acc.HpMatches) : 0;
                var avgWinTurnsX10 = acc.WinTurnWins > 0 ? (int)Math.Round((double)acc.WeightedWinTurnsSum / acc.WinTurnWins) : 0;
                var hasDominance = acc.HpMatches > 0 || acc.WinTurnWins > 0;
                var dominance = 0.5;
                if (hasDominance)
                {
                    var hpComp = acc.HpMatches > 0 ? Math.Max(0.0, Math.Min(1.0, avgHpBp / 10000.0)) : 0.5;
                    var speedComp = acc.WinTurnWins > 0
                        ? Math.Max(0.0, Math.Min(1.0, 1.0 - ((avgWinTurnsX10 / 10.0) - 3.0) / 37.0))
                        : 0.5;
                    var cleanComp = acc.AiWins > 0
                        ? Math.Max(0.0, Math.Min(1.0, (double)acc.CleanWins / acc.AiWins))
                        : 0.0;
                    var rawDom = 0.50 * hpComp + 0.30 * speedComp + 0.20 * cleanComp;
                    dominance = (rawDom * acc.AiMatches + domPriorM * 0.5) / (acc.AiMatches + domPriorM);
                }

                // Strength-of-schedule Elo + Bayesian Win Rate + Battle Dominance
                double aiStrength;
                if (hasDominance)
                {
                    var wElo = Math.Max(0, cfg.AiEloWeightBp);
                    var wWin = Math.Max(0, cfg.AiWinRateWeightBp);
                    var wDom = Math.Max(0, cfg.AiDominanceWeightBp);
                    var wSum = Math.Max(1, wElo + wWin + wDom);
                    aiStrength = (wElo * normalizedElo + wWin * smoothedWinRate + wDom * dominance) / wSum;
                }
                else
                {
                    var wElo = Math.Max(0, cfg.AiEloWeightBp);
                    var wWin = Math.Max(0, cfg.AiWinRateWeightBp + cfg.AiDominanceWeightBp);
                    var wSum = Math.Max(1, wElo + wWin);
                    aiStrength = (wElo * normalizedElo + wWin * smoothedWinRate) / wSum;
                }

                var useRate = status == MetaBucketStatus.Ready && totalPlayerRuns > 0
                    ? (double)acc.PlayerRuns / totalPlayerRuns
                    : 0.0;

                var normalizedUse = status == MetaBucketStatus.Ready && maxUseRate > 0.0 && useLogDenom > 0.0
                    ? Math.Log(1.0 + gamma * useRate) / useLogDenom
                    : 0.0;

                var composite = status == MetaBucketStatus.Ready
                    ? winWeight * aiStrength + useWeight * normalizedUse
                    : aiStrength;

                entries.Add(new TeamMetaEntry
                {
                    TeamKey = acc.TeamKey,
                    RecommendedSlots = (string[])acc.BestSlotOrder.Clone(),
                    DisplayArchetype = acc.DisplayArchetype,
                    CompositeScoreBp = ToBasisPoints(composite),
                    UseRateBp = ToBasisPoints(useRate),
                    AiWinRateBp = ToBasisPoints(smoothedWinRate),
                    RawAiWinRateBp = ToBasisPoints(rawWinRate),
                    PlayerRunCount = status == MetaBucketStatus.Ready ? acc.PlayerRuns : 0,
                    AiMatchCount = acc.AiMatches,
                    EloRating = elo,
                    DominanceScoreBp = hasDominance ? ToBasisPoints(dominance) : 0,
                    AvgRemainingHpBp = avgHpBp,
                    AvgWinTurnsX10 = avgWinTurnsX10,
                    IsManualTeam = acc.IsManualTeam
                });
            }

            entries.Sort((a, b) =>
            {
                var cmp = b.CompositeScoreBp.CompareTo(a.CompositeScoreBp);
                if (cmp != 0) return cmp;
                cmp = b.EloRating.CompareTo(a.EloRating);
                if (cmp != 0) return cmp;
                cmp = b.DominanceScoreBp.CompareTo(a.DominanceScoreBp);
                if (cmp != 0) return cmp;
                cmp = b.AiWinRateBp.CompareTo(a.AiWinRateBp);
                if (cmp != 0) return cmp;
                cmp = b.UseRateBp.CompareTo(a.UseRateBp);
                if (cmp != 0) return cmp;
                return string.CompareOrdinal(a.TeamKey, b.TeamKey);
            });

            var cap = Math.Max(1, cfg.MaxEntriesPerBucket);
            entries = ApplyAllMetaDiversityCaps(entries, cfg, cap);

            AssignRanksTiersAndBadges(entries, status, cfg, previousPhaseSnapshot);

            snapshot.Status = status;
            snapshot.Teams = entries;
            return snapshot;
        }

        /// <summary>
        /// Enforces All-META diversity caps on a score-sorted team list:
        /// - Top 20: no character appears more than MaxCharacterAppearancesInTop20 (default 3) times.
        ///   Excess teams are deferred to ranks #21+ so the per-character filter still finds them.
        /// - Full bucket: no character appears in more than MaxCharacterShareInBucket (default 25%) of entries.
        /// Small buckets (3 or fewer teams) gracefully preserve entries.
        /// </summary>
        private static List<TeamMetaEntry> ApplyAllMetaDiversityCaps(
            List<TeamMetaEntry> sorted,
            TeamMetaRankingConfig cfg,
            int maxEntries)
        {
            if (sorted == null || sorted.Count == 0) return new List<TeamMetaEntry>();
            if (sorted.Count <= 3 || (cfg.MaxCharacterAppearancesInTop20 <= 0 && cfg.MaxCharacterShareInBucket <= 0.0))
                return sorted.Count > maxEntries ? sorted.GetRange(0, maxEntries) : sorted;

            const int topWindow = 20;
            var top20Cap = cfg.MaxCharacterAppearancesInTop20 > 0 ? cfg.MaxCharacterAppearancesInTop20 : int.MaxValue;
            var targetEntries = Math.Min(sorted.Count, maxEntries);
            var distinctChars = Math.Max(4, sorted
                .Where(e => e?.RecommendedSlots != null)
                .SelectMany(e => e.RecommendedSlots)
                .Where(id => !string.IsNullOrEmpty(id))
                .Distinct(StringComparer.Ordinal)
                .Count());
            var minFeasibleBucketCap = (int)Math.Ceiling((4.0 * targetEntries) / distinctChars) + 2;
            var bucketCharCap = cfg.MaxCharacterShareInBucket > 0.0
                ? Math.Max(Math.Max(top20Cap < int.MaxValue ? top20Cap : 3, minFeasibleBucketCap), (int)Math.Floor(maxEntries * cfg.MaxCharacterShareInBucket))
                : int.MaxValue;

            var top20 = new List<TeamMetaEntry>(Math.Min(topWindow, maxEntries));
            var deferredFromTop20 = new List<TeamMetaEntry>();
            var remaining = new List<TeamMetaEntry>();
            var charCounts = new Dictionary<string, int>(StringComparer.Ordinal);

            bool FitsCap(TeamMetaEntry entry, int limit)
            {
                if (limit == int.MaxValue || entry?.RecommendedSlots == null) return true;
                for (var i = 0; i < entry.RecommendedSlots.Length; i++)
                {
                    var id = entry.RecommendedSlots[i];
                    if (!string.IsNullOrEmpty(id) && charCounts.TryGetValue(id, out var c) && c >= limit)
                        return false;
                }
                return true;
            }

            void RecordCounts(TeamMetaEntry entry)
            {
                if (entry?.RecommendedSlots == null) return;
                for (var i = 0; i < entry.RecommendedSlots.Length; i++)
                {
                    var id = entry.RecommendedSlots[i];
                    if (string.IsNullOrEmpty(id)) continue;
                    charCounts[id] = charCounts.TryGetValue(id, out var c) ? c + 1 : 1;
                }
            }

            // Pass 1: Build a diverse Top 20 (each character <= MaxCharacterAppearancesInTop20),
            // never promoting a losing (< MinEloForTop20Promotion) team ahead of deferred >=1500 Elo winners.
            var topTarget = Math.Min(topWindow, maxEntries);
            for (var i = 0; i < sorted.Count; i++)
            {
                var entry = sorted[i];
                if (top20.Count < topTarget)
                {
                    if (FitsCap(entry, top20Cap))
                    {
                        if (deferredFromTop20.Count > 0 && cfg.MinEloForTop20Promotion > 0 && entry.EloRating < cfg.MinEloForTop20Promotion)
                        {
                            remaining.Add(entry);
                        }
                        else
                        {
                            top20.Add(entry);
                            RecordCounts(entry);
                        }
                    }
                    else
                    {
                        deferredFromTop20.Add(entry);
                    }
                }
                else
                {
                    remaining.Add(entry);
                }
            }

            // Pass 2: Fill ranks #21..maxEntries from deferred + remaining in original score order under bucketCharCap
            var result = new List<TeamMetaEntry>(Math.Min(sorted.Count, maxEntries));
            result.AddRange(top20);

            var tailCandidates = new List<TeamMetaEntry>(deferredFromTop20.Count + remaining.Count);
            tailCandidates.AddRange(deferredFromTop20);
            tailCandidates.AddRange(remaining);

            for (var i = 0; i < tailCandidates.Count && result.Count < maxEntries; i++)
            {
                var entry = tailCandidates[i];
                if (!FitsCap(entry, bucketCharCap)) continue;
                result.Add(entry);
                RecordCounts(entry);
            }

            return result;
        }

        private static void AssignRanksTiersAndBadges(List<TeamMetaEntry> entries, MetaBucketStatus status, TeamMetaRankingConfig cfg, TeamMetaSnapshot previousPhaseSnapshot)
        {
            var count = entries.Count;
            if (count == 0) return;

            Dictionary<string, int> previousRankByKey = null;
            if (previousPhaseSnapshot?.Teams != null && previousPhaseSnapshot.Teams.Count > 0)
            {
                previousRankByKey = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var prev in previousPhaseSnapshot.Teams)
                {
                    if (prev != null && !string.IsNullOrEmpty(prev.TeamKey) && prev.Rank > 0 && !previousRankByKey.ContainsKey(prev.TeamKey))
                        previousRankByKey.Add(prev.TeamKey, prev.Rank);
                }
            }

            var topWinThresholdIndex = Math.Max(0, (int)Math.Ceiling(count * 0.20) - 1);
            var winRateCutoff = entries.Select(e => e.AiWinRateBp).OrderByDescending(v => v).ElementAt(topWinThresholdIndex);

            var useRateCutoff = int.MaxValue;
            if (status == MetaBucketStatus.Ready)
            {
                var positiveUse = entries.Where(e => e.UseRateBp > 0).Select(e => e.UseRateBp).OrderByDescending(v => v).ToList();
                if (positiveUse.Count > 0)
                {
                    var idx = Math.Max(0, (int)Math.Ceiling(positiveUse.Count * 0.20) - 1);
                    useRateCutoff = positiveUse[idx];
                }
            }

            for (var i = 0; i < count; i++)
            {
                var entry = entries[i];
                entry.Rank = i + 1;
                if (previousRankByKey != null)
                {
                    if (previousRankByKey.TryGetValue(entry.TeamKey, out var prevRank))
                    {
                        entry.PreviousRank = prevRank;
                        entry.IsNewInPhase = false;
                    }
                    else
                    {
                        entry.PreviousRank = 0;
                        entry.IsNewInPhase = true;
                    }
                }
                else
                {
                    entry.PreviousRank = 0;
                    entry.IsNewInPhase = false;
                }
                var percentile = (double)i / count;

                if (percentile < 0.10 && entry.AiWinRateBp >= cfg.SPlusMinWinRateBp)
                    entry.Tier = MetaTier.SPlus;
                else if (percentile < 0.25)
                    entry.Tier = MetaTier.S;
                else if (percentile < 0.55)
                    entry.Tier = MetaTier.A;
                else if (percentile < 0.85)
                    entry.Tier = MetaTier.B;
                else
                    entry.Tier = MetaTier.C;

                entry.Badges.Clear();
                if (status == MetaBucketStatus.Ready && entry.UseRateBp >= useRateCutoff && entry.UseRateBp > 0)
                    entry.Badges.Add(MetaBadgeIds.HighUsage);
                if (entry.AiWinRateBp >= winRateCutoff)
                    entry.Badges.Add(MetaBadgeIds.TopWinRate);
                if (entry.Tier == MetaTier.SPlus || entry.Tier == MetaTier.S)
                    entry.Badges.Add(MetaBadgeIds.MetaPick);
            }
        }

        private static int ToBasisPoints(double ratio)
        {
            if (double.IsNaN(ratio) || double.IsInfinity(ratio)) return 0;
            var clamped = Math.Max(0.0, Math.Min(1.0, ratio));
            return (int)Math.Round(clamped * 10000.0);
        }
    }
}
