using System;
using System.Collections.Generic;
using FightingAllstar.Contracts.Protocol;

namespace FightingAllstar.Contracts.Multiplayer
{
    /// <summary>Server-owned ranked PvP Elo rating and match record stored inside profiles/{uid}.</summary>
    [Serializable]
    public sealed class PvpStatsView
    {
        public const int DefaultRating = 1000;
        public const int MinimumRating = 100;

        public int Rating = DefaultRating;
        public int PeakRating = DefaultRating;
        public int Wins;
        public int Losses;
        public int Draws;
        public int CurrentWinStreak;
        public int BestWinStreak;
        public long LastMatchAtUnixSeconds;

        public int TotalMatches => Wins + Losses + Draws;

        public PvpStatsView Clone() => (PvpStatsView)MemberwiseClone();
    }

    /// <summary>
    /// Idempotent ranked PvP settlement summary attached to BattleView.Settlement upon battle completion.
    /// Always null for Friendly Match (unranked, no rewards).
    /// </summary>
    [Serializable]
    public sealed class PvpMatchSettlementView
    {
        public string MatchId;
        public bool IsRankedPvp;
        public string Outcome; // "Win" | "Loss" | "Draw"
        public int RatingBefore;
        public int RatingAfter;
        public int RatingDelta;
        public int WinsAfter;
        public int LossesAfter;
        public int DrawsAfter;
        public string RankTierName;
    }

    /// <summary>Compact server-authoritative fighter summary returned by /v1/profile endpoints.</summary>
    [Serializable]
    public sealed class ProfileOwnedFighterView
    {
        public string InstanceId;
        public string DefinitionId;
        public int Level = 1;
        public int ConstellationTier;
        public int EquippedArtifactCount;
    }

    /// <summary>Client-readable server profile summary returned by /v1/profile and /v1/profile/bootstrap.</summary>
    [Serializable]
    public sealed class PlayerProfileView
    {
        public int SchemaVersion = 1;
        public string SubjectId;
        public string DisplayName;
        public string AuthProvider;
        public long ProfileRevision;
        public PvpStatsView PvpStats = new PvpStatsView();
        public List<string> SavedPvpFormation = new List<string>();
        public List<ProfileOwnedFighterView> OwnedFighters = new List<ProfileOwnedFighterView>();
        public long UpdatedAtUnixSeconds;
    }

    [Serializable]
    public sealed class BootstrapProfileRequest
    {
        public string DisplayName;
    }

    [Serializable]
    public sealed class SavePvpFormationRequest
    {
        public List<string> FormationInstanceIds = new List<string>();
        public string DisplayName;
    }

    [Serializable]
    public sealed class ProfileResult
    {
        public bool Succeeded;
        public PlayerProfileView Profile;
        public CommandError Error;

        public static ProfileResult Success(PlayerProfileView profile) =>
            new ProfileResult { Succeeded = true, Profile = profile };

        public static ProfileResult Failure(string code, string message, long revision = 0) =>
            new ProfileResult { Error = new CommandError { Code = code, Message = message, CurrentRevision = revision } };
    }
}
