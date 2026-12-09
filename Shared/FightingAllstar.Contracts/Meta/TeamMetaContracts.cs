using System;
using System.Collections.Generic;

namespace FightingAllstar.Contracts.Meta
{
    public enum MetaBucketStatus
    {
        NotEnoughData = 0,
        AiSeededOnly = 1,
        Ready = 2
    }

    public enum MetaTier
    {
        Unranked = 0,
        C = 1,
        B = 2,
        A = 3,
        S = 4,
        SPlus = 5
    }

    public static class MetaBadgeIds
    {
        public const string HighUsage = "HIGH_USAGE";
        public const string TopWinRate = "TOP_WINRATE";
        public const string MetaPick = "META_PICK";
    }

    /// <summary>Aggregated, read-only META tierlist snapshot isolated to one Series/Phase/Sub-Phase/Mode bucket.</summary>
    [Serializable]
    public sealed class TeamMetaSnapshot
    {
        public int SchemaVersion = 1;
        public string BucketKey;
        public string SeriesId;
        public int Phase;
        public int SubPhase;
        public string Mode;
        public string ContentVersion;
        public long GeneratedAtUnixSeconds;
        public MetaBucketStatus Status;
        public int TotalPlayerRuns;
        public int TotalAiMatches;
        public List<TeamMetaEntry> Teams = new List<TeamMetaEntry>();

        public TeamMetaSnapshot Clone()
        {
            var copy = new TeamMetaSnapshot
            {
                SchemaVersion = SchemaVersion,
                BucketKey = BucketKey,
                SeriesId = SeriesId,
                Phase = Phase,
                SubPhase = SubPhase,
                Mode = Mode,
                ContentVersion = ContentVersion,
                GeneratedAtUnixSeconds = GeneratedAtUnixSeconds,
                Status = Status,
                TotalPlayerRuns = TotalPlayerRuns,
                TotalAiMatches = TotalAiMatches
            };
            if (Teams != null)
            {
                foreach (var entry in Teams)
                {
                    if (entry != null) copy.Teams.Add(entry.Clone());
                }
            }
            return copy;
        }
    }

    /// <summary>One ranked 3-active + 1-reserve team entry inside a Phase/Sub-Phase bucket.</summary>
    [Serializable]
    public sealed class TeamMetaEntry
    {
        public string TeamKey;
        public string[] RecommendedSlots = Array.Empty<string>();
        public string DisplayArchetype;
        public int Rank;
        public MetaTier Tier;
        public int CompositeScoreBp;
        public int UseRateBp;
        public int AiWinRateBp;
        public int RawAiWinRateBp;
        public int PlayerRunCount;
        public int AiMatchCount;
        public int EloRating;
        public int DominanceScoreBp;
        public int AvgRemainingHpBp;
        public int AvgWinTurnsX10;
        public bool IsManualTeam;
        public int PreviousRank;
        public bool IsNewInPhase;
        public List<string> Badges = new List<string>();

        public TeamMetaEntry Clone()
        {
            var copy = new TeamMetaEntry
            {
                TeamKey = TeamKey,
                RecommendedSlots = RecommendedSlots == null ? Array.Empty<string>() : (string[])RecommendedSlots.Clone(),
                DisplayArchetype = DisplayArchetype,
                Rank = Rank,
                Tier = Tier,
                CompositeScoreBp = CompositeScoreBp,
                UseRateBp = UseRateBp,
                AiWinRateBp = AiWinRateBp,
                RawAiWinRateBp = RawAiWinRateBp,
                PlayerRunCount = PlayerRunCount,
                AiMatchCount = AiMatchCount,
                EloRating = EloRating,
                DominanceScoreBp = DominanceScoreBp,
                AvgRemainingHpBp = AvgRemainingHpBp,
                AvgWinTurnsX10 = AvgWinTurnsX10,
                IsManualTeam = IsManualTeam,
                PreviousRank = PreviousRank,
                IsNewInPhase = IsNewInPhase
            };
            if (Badges != null) copy.Badges.AddRange(Badges);
            return copy;
        }
    }

    /// <summary>Server-harvested online player usage rollup input for one bucket and slot layout.</summary>
    [Serializable]
    public sealed class TeamUsageSample
    {
        public string BucketKey;
        public string[] Slots = Array.Empty<string>();
        public int RunCount;
        public int DistinctPlayerCount;
    }

    /// <summary>Offline ML-Agents paired-side evaluation summary for one team in one bucket.</summary>
    [Serializable]
    public sealed class AiTeamEvaluationRecord
    {
        public string BucketKey;
        public string[] Slots = Array.Empty<string>();
        public string DisplayArchetype;
        public int Wins;
        public int Losses;
        public int Draws;
        public int EloRating = 1500;
        /// <summary>Average surviving team HP% across all AI matches in basis points (0..10000). 0 = not recorded.</summary>
        public int AvgRemainingHpBp;
        /// <summary>Average turns needed to win multiplied by 10 (e.g., 85 = 8.5 turns). 0 = no wins / not recorded.</summary>
        public int AvgWinTurnsX10;
        /// <summary>Number of decisive wins achieved with all 4 team members still alive (zero ally KOs).</summary>
        public int CleanWinCount;
        /// <summary>True when registered via the user's Manual Meta Team Registry or Coordinator list.</summary>
        public bool IsManualTeam;
        public string ModelVersion;

        public int TotalMatches => Math.Max(0, Wins) + Math.Max(0, Losses) + Math.Max(0, Draws);
    }

    /// <summary>Export bundle produced by the ML-Agents evaluation runner for one bucket.</summary>
    [Serializable]
    public sealed class AiBucketEvaluationBatch
    {
        public int SchemaVersion = 1;
        public string BucketKey;
        public string ContentVersion;
        public string ModelVersion;
        /// <summary>Rules/reward/arena evaluation epoch. Mismatched epochs prevent stale pre-change stats from leaking.</summary>
        public string EvalEpoch;
        public long EvaluatedAtUnixSeconds;
        public List<AiTeamEvaluationRecord> Results = new List<AiTeamEvaluationRecord>();
    }
}
