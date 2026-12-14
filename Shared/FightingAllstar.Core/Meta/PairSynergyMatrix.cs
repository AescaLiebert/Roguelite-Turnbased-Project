using System;
using System.Collections.Generic;
using System.Linq;

namespace FightingAllstar.Core.Meta
{
    public readonly struct LearnedSynergyPair
    {
        public readonly string FirstId;
        public readonly string SecondId;
        public readonly int Matches;
        public readonly double PairWinRate;
        public readonly double Lift;

        public LearnedSynergyPair(string firstId, string secondId, int matches, double pairWinRate, double lift)
        {
            FirstId = firstId;
            SecondId = secondId;
            Matches = matches;
            PairWinRate = pairWinRate;
            Lift = lift;
        }
    }

    /// <summary>
    /// Tracks individual unit win-rate baselines and unordered pair win rates across simulated matches
    /// to compute empirical pair-synergy lift: WinRate(A, B) - 0.5 * (WinRate(A) + WinRate(B)).
    /// Lets evolution discover true emergent synergies from match outcomes without hardcoding units.
    /// </summary>
    public sealed class PairSynergyMatrix
    {
        private sealed class OutcomeCounter
        {
            public double ScoreSum;
            public int Matches;

            public double SmoothedRate(double priorMatches) =>
                (ScoreSum + 0.5 * priorMatches) / (Matches + priorMatches);
        }

        private readonly Dictionary<string, OutcomeCounter> _unitStats =
            new Dictionary<string, OutcomeCounter>(StringComparer.Ordinal);
        private readonly Dictionary<string, OutcomeCounter> _pairStats =
            new Dictionary<string, OutcomeCounter>(StringComparer.Ordinal);
        private readonly Dictionary<string, (string A, string B)> _pairIds =
            new Dictionary<string, (string A, string B)>(StringComparer.Ordinal);

        private readonly double _unitPrior;
        private readonly double _pairPrior;

        public int TotalTeamRecords { get; private set; }
        public int TrackedPairCount => _pairStats.Count;

        public PairSynergyMatrix(double unitPriorMatches = 8.0, double pairPriorMatches = 6.0)
        {
            _unitPrior = Math.Max(1.0, unitPriorMatches);
            _pairPrior = Math.Max(1.0, pairPriorMatches);
        }

        public void Clear()
        {
            _unitStats.Clear();
            _pairStats.Clear();
            _pairIds.Clear();
            TotalTeamRecords = 0;
        }

        /// <summary>
        /// Records a team's match outcome (score = 1.0 win, 0.0 loss, 0.5 draw) for every unit
        /// and every unordered pair on the 4-fighter roster.
        /// </summary>
        public void RecordTeamMatch(IReadOnlyList<string> slots, double score)
        {
            if (slots == null || slots.Count == 0) return;
            var clampedScore = Math.Max(0.0, Math.Min(1.0, score));
            var unique = new List<string>(slots.Count);
            for (var i = 0; i < slots.Count; i++)
            {
                var id = slots[i]?.Trim();
                if (string.IsNullOrEmpty(id)) continue;
                if (!unique.Contains(id)) unique.Add(id);
            }
            if (unique.Count == 0) return;

            TotalTeamRecords++;
            for (var i = 0; i < unique.Count; i++)
            {
                var u = unique[i];
                if (!_unitStats.TryGetValue(u, out var counter))
                {
                    counter = new OutcomeCounter();
                    _unitStats.Add(u, counter);
                }
                counter.ScoreSum += clampedScore;
                counter.Matches++;
            }

            for (var i = 0; i < unique.Count; i++)
            {
                for (var j = i + 1; j < unique.Count; j++)
                {
                    var key = BuildPairKey(unique[i], unique[j], out var first, out var second);
                    if (!_pairStats.TryGetValue(key, out var pCounter))
                    {
                        pCounter = new OutcomeCounter();
                        _pairStats.Add(key, pCounter);
                        _pairIds[key] = (first, second);
                    }
                    pCounter.ScoreSum += clampedScore;
                    pCounter.Matches++;
                }
            }
        }

        /// <summary>Hydrates the matrix from saved aggregate W/L/D stats (e.g. on bucket reload).</summary>
        public void RecordAggregateTeamStats(IReadOnlyList<string> slots, int wins, int losses, int draws)
        {
            var total = Math.Max(0, wins) + Math.Max(0, losses) + Math.Max(0, draws);
            if (total <= 0 || slots == null || slots.Count == 0) return;
            var scoreSum = Math.Max(0, wins) + 0.5 * Math.Max(0, draws);

            var unique = new List<string>(slots.Count);
            for (var i = 0; i < slots.Count; i++)
            {
                var id = slots[i]?.Trim();
                if (string.IsNullOrEmpty(id)) continue;
                if (!unique.Contains(id)) unique.Add(id);
            }
            if (unique.Count == 0) return;

            TotalTeamRecords += total;
            for (var i = 0; i < unique.Count; i++)
            {
                var u = unique[i];
                if (!_unitStats.TryGetValue(u, out var counter))
                {
                    counter = new OutcomeCounter();
                    _unitStats.Add(u, counter);
                }
                counter.ScoreSum += scoreSum;
                counter.Matches += total;
            }

            for (var i = 0; i < unique.Count; i++)
            {
                for (var j = i + 1; j < unique.Count; j++)
                {
                    var key = BuildPairKey(unique[i], unique[j], out var first, out var second);
                    if (!_pairStats.TryGetValue(key, out var pCounter))
                    {
                        pCounter = new OutcomeCounter();
                        _pairStats.Add(key, pCounter);
                        _pairIds[key] = (first, second);
                    }
                    pCounter.ScoreSum += scoreSum;
                    pCounter.Matches += total;
                }
            }
        }

        public double GetUnitWinRate(string unitId)
        {
            if (string.IsNullOrWhiteSpace(unitId)) return 0.5;
            return _unitStats.TryGetValue(unitId.Trim(), out var c) ? c.SmoothedRate(_unitPrior) : 0.5;
        }

        public double GetPairLift(string idA, string idB, int minMatches = 3)
        {
            if (string.IsNullOrWhiteSpace(idA) || string.IsNullOrWhiteSpace(idB)) return 0.0;
            var key = BuildPairKey(idA.Trim(), idB.Trim(), out var first, out var second);
            if (!_pairStats.TryGetValue(key, out var pair) || pair.Matches < Math.Max(1, minMatches))
                return 0.0;

            var pairRate = pair.SmoothedRate(_pairPrior);
            var baseline = 0.5 * (GetUnitWinRate(first) + GetUnitWinRate(second));
            return pairRate - baseline;
        }

        /// <summary>Returns the average positive/negative pair lift across all pairs on a team.</summary>
        public double ScoreTeamPairLift(IReadOnlyList<string> slots, int minMatches = 3)
        {
            if (slots == null || slots.Count < 2) return 0.0;
            var sum = 0.0;
            var count = 0;
            for (var i = 0; i < slots.Count; i++)
            {
                for (var j = i + 1; j < slots.Count; j++)
                {
                    sum += GetPairLift(slots[i], slots[j], minMatches);
                    count++;
                }
            }
            return count > 0 ? sum / count : 0.0;
        }

        /// <summary>Returns the highest-lift learned pairs among eligible units.</summary>
        public List<LearnedSynergyPair> GetTopSynergyPairs(ISet<string> eligibleIds, int maxCount = 24, int minMatches = 4)
        {
            var list = new List<LearnedSynergyPair>();
            var minM = Math.Max(1, minMatches);
            foreach (var kv in _pairStats)
            {
                var c = kv.Value;
                if (c.Matches < minM) continue;
                var ids = _pairIds[kv.Key];
                if (eligibleIds != null && (!eligibleIds.Contains(ids.A) || !eligibleIds.Contains(ids.B)))
                    continue;
                var pairRate = c.SmoothedRate(_pairPrior);
                var baseline = 0.5 * (GetUnitWinRate(ids.A) + GetUnitWinRate(ids.B));
                var lift = pairRate - baseline;
                list.Add(new LearnedSynergyPair(ids.A, ids.B, c.Matches, pairRate, lift));
            }

            return list
                .OrderByDescending(p => p.Lift)
                .ThenByDescending(p => p.PairWinRate)
                .ThenByDescending(p => p.Matches)
                .ThenBy(p => p.FirstId, StringComparer.Ordinal)
                .ThenBy(p => p.SecondId, StringComparer.Ordinal)
                .Take(Math.Max(1, maxCount))
                .ToList();
        }

        private static string BuildPairKey(string a, string b, out string first, out string second)
        {
            if (string.CompareOrdinal(a, b) <= 0)
            {
                first = a;
                second = b;
            }
            else
            {
                first = b;
                second = a;
            }
            return first + "|" + second;
        }
    }
}
