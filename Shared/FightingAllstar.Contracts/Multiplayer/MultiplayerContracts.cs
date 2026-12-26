using System;
using System.Collections.Generic;
using FightingAllstar.Contracts.Projections;
using FightingAllstar.Contracts.Protocol;

namespace FightingAllstar.Contracts.Multiplayer
{
    /// <summary>Shared constants and validators for PvP matchmaking and Live Mode Friendly Match rooms.</summary>
    public static class MultiplayerConstants
    {
        public const string MatchModePvp = "PvP";
        public const string MatchModeFriendly = "Friendly";
        public const string MatchModePve = "PvE";

        public const string DefaultStageScene = "Battle";
        public static readonly string[] AllowedStages = { "Battle", "BattleTeyvat", "Training" };

        public const string TicketStatusSearching = "Searching";
        public const string TicketStatusMatched = "Matched";
        public const string TicketStatusCancelled = "Cancelled";
        public const string TicketStatusExpired = "Expired";

        public const string RoomStatusOpen = "Open";
        public const string RoomStatusInBattle = "InBattle";
        public const string RoomStatusClosed = "Closed";

        public const string CompletionNormal = "Normal";
        public const string CompletionDrawTurnLimit = "DrawTurnLimit";
        public const string CompletionSurrender = "Surrender";
        public const string CompletionTimeoutForfeit = "TimeoutForfeit";

        public const int DefaultTurnDurationSeconds = 45;
        public const int TurnTimerUnlimited = 0;
        public const int DefaultFriendlyTurnDurationSeconds = 60;
        public static readonly int[] AllowedFriendlyTurnTimers = { TurnTimerUnlimited, 60, 30 };
        public const int MaxConsecutiveTimeoutsForForfeit = 2;
        public const int QueueHeartbeatTtlSeconds = 30;
        public const int FriendlyRoomTtlSeconds = 1800;
        public const int RoomCodeLength = 6;
        public const string RoomCodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

        public static string NormalizeStageScene(string stageScene)
        {
            if (string.IsNullOrWhiteSpace(stageScene)) return DefaultStageScene;
            var trimmed = stageScene.Trim();
            foreach (var allowed in AllowedStages)
                if (string.Equals(allowed, trimmed, StringComparison.Ordinal)) return allowed;
            return null;
        }

        public static int? NormalizeFriendlyTurnTimer(int? turnDurationSeconds, int fallback = DefaultFriendlyTurnDurationSeconds)
        {
            if (!turnDurationSeconds.HasValue) return fallback;
            var value = turnDurationSeconds.Value;
            if (value == TurnTimerUnlimited || value == 30 || value == 45 || value == 60) return value;
            return null;
        }

        public static bool IsValidRoomCode(string roomCode)
        {
            if (string.IsNullOrEmpty(roomCode) || roomCode.Length != RoomCodeLength) return false;
            for (var i = 0; i < roomCode.Length; i++)
                if (RoomCodeAlphabet.IndexOf(roomCode[i]) < 0) return false;
            return true;
        }

        public static string NormalizeRoomCode(string roomCode)
        {
            return string.IsNullOrWhiteSpace(roomCode) ? string.Empty : roomCode.Trim().ToUpperInvariant();
        }

        public static string SanitizeDisplayName(string displayName, string fallback = "Player")
        {
            if (string.IsNullOrWhiteSpace(displayName)) return fallback;
            var trimmed = displayName.Trim();
            return trimmed.Length > 32 ? trimmed.Substring(0, 32) : trimmed;
        }
    }

    /// <summary>PvP queue entry request using the player's server-owned inventory.</summary>
    [Serializable]
    public sealed class JoinPvpQueueRequest
    {
        /// <summary>Owned character instance IDs in slot order [POS 1, POS 2, POS 3, SUB]; omit to use saved formation.</summary>
        public List<string> FormationInstanceIds = new List<string>();
        public string DisplayName;
        public string StagePreference;
    }

    /// <summary>
    /// Client-readable ticket projection stored at matchmaking_tickets/{uid}.
    /// Clients listen to their own document via Firestore for instant MatchFound push notifications.
    /// </summary>
    [Serializable]
    public sealed class MatchmakingTicketView
    {
        public int SchemaVersion = 1;
        public string TicketId;
        public string SubjectId;
        public string DisplayName;
        public string Mode = MultiplayerConstants.MatchModePvp;
        public string Status = MultiplayerConstants.TicketStatusSearching;
        public string MatchId;
        public string OpponentSubjectId;
        public string OpponentDisplayName;
        public long TeamCombatClass;
        public int PlayerRating = PvpStatsView.DefaultRating;
        public string StageScene = MultiplayerConstants.DefaultStageScene;
        public long QueuedAtUnixSeconds;
        public long HeartbeatAtUnixSeconds;
        public long ExpiresAtUnixSeconds;
        public long UpdatedAtUnixSeconds;
    }

    [Serializable]
    public sealed class MatchmakingResult
    {
        public bool Succeeded;
        public MatchmakingTicketView Ticket;
        public BattleView InitialBattleView;
        public CommandError Error;

        public static MatchmakingResult Success(MatchmakingTicketView ticket, BattleView initialBattleView = null) =>
            new MatchmakingResult { Succeeded = true, Ticket = ticket, InitialBattleView = initialBattleView };

        public static MatchmakingResult Failure(string code, string message) =>
            new MatchmakingResult { Error = new CommandError { Code = code, Message = message } };
    }

    /// <summary>Sandbox artifact stat line for online Friendly Match (validated against ArtifactRules on the server).</summary>
    [Serializable]
    public sealed class FriendlyArtifactStatLineDto
    {
        public string Stat;
        public bool Percent;
        public int Value;
    }

    /// <summary>Sandbox artifact configuration for online Friendly Match.</summary>
    [Serializable]
    public sealed class FriendlyArtifactDto
    {
        public string Set;
        public string Slot;
        public int Rarity = 5;
        public int Level;
        public FriendlyArtifactStatLineDto MainStat;
        public List<FriendlyArtifactStatLineDto> Substats = new List<FriendlyArtifactStatLineDto>();
    }

    /// <summary>
    /// Sandbox fighter slot for online Friendly Match.
    /// Intentionally excludes Battle Lab Opening State overrides (HP%, Gauge, Shield, Status, FirstTurn).
    /// </summary>
    [Serializable]
    public sealed class FriendlyFighterSlotDto
    {
        public int Position;
        public string DefinitionId;
        public int Level = 1;
        public int ConstellationTier;
        public List<FriendlyArtifactDto> Artifacts = new List<FriendlyArtifactDto>();
    }

    /// <summary>Complete 1-4 fighter sandbox team for online Friendly Match (no Opening State overrides).</summary>
    [Serializable]
    public sealed class FriendlyTeamConfigDto
    {
        public List<FriendlyFighterSlotDto> Fighters = new List<FriendlyFighterSlotDto>();
    }

    [Serializable]
    public sealed class CreateFriendlyRoomRequest
    {
        public string DisplayName;
        public string StageScene = MultiplayerConstants.DefaultStageScene;
        public int? TurnDurationSeconds;
        public FriendlyTeamConfigDto InitialTeam;
    }

    [Serializable]
    public sealed class JoinFriendlyRoomRequest
    {
        public string DisplayName;
        public FriendlyTeamConfigDto InitialTeam;
    }

    [Serializable]
    public sealed class UpdateFriendlyTeamRequest
    {
        public FriendlyTeamConfigDto Team;
        public bool Ready;
    }

    [Serializable]
    public sealed class UpdateFriendlyRoomSettingsRequest
    {
        public string StageScene = MultiplayerConstants.DefaultStageScene;
        public int? TurnDurationSeconds;
    }

    /// <summary>Live Mode member state visible to both players inside a Friendly Match room.</summary>
    [Serializable]
    public sealed class FriendlyRoomMemberView
    {
        public string SubjectId;
        public string DisplayName;
        public bool IsHost;
        public bool IsReady;
        public FriendlyTeamConfigDto Team = new FriendlyTeamConfigDto();
        public long TeamCombatClass;
        public long UpdatedAtUnixSeconds;
    }

    /// <summary>
    /// Client-readable Live Mode Friendly Match room projection stored at friendly_rooms/{roomCode}.
    /// Both Host and Guest listen to this document via Firestore; memberUids enforces strict member-only read access.
    /// </summary>
    [Serializable]
    public sealed class FriendlyRoomView
    {
        public int SchemaVersion = 1;
        public string RoomCode;
        public string Status = MultiplayerConstants.RoomStatusOpen;
        public string StageScene = MultiplayerConstants.DefaultStageScene;
        public int TurnDurationSeconds = MultiplayerConstants.DefaultFriendlyTurnDurationSeconds;
        public string HostSubjectId;
        public string GuestSubjectId;
        public List<string> MemberUids = new List<string>();
        public FriendlyRoomMemberView Host;
        public FriendlyRoomMemberView Guest;
        public string ActiveMatchId;
        public string LastCompletedMatchId;
        public long Revision;
        public long CreatedAtUnixSeconds;
        public long ExpiresAtUnixSeconds;
        public long UpdatedAtUnixSeconds;
    }

    [Serializable]
    public sealed class FriendlyRoomResult
    {
        public bool Succeeded;
        public FriendlyRoomView Room;
        public BattleView InitialBattleView;
        public CommandError Error;

        public static FriendlyRoomResult Success(FriendlyRoomView room, BattleView initialBattleView = null) =>
            new FriendlyRoomResult { Succeeded = true, Room = room, InitialBattleView = initialBattleView };

        public static FriendlyRoomResult Failure(string code, string message, long revision = 0) =>
            new FriendlyRoomResult { Error = new CommandError { Code = code, Message = message, CurrentRevision = revision } };
    }

    /// <summary>Client-side DTO matching BattleCommandResult returned by /v1/matches/{matchId}/* endpoints.</summary>
    [Serializable]
    public sealed class BattleCommandResponse
    {
        public bool Succeeded;
        public BattleView View;
        public CommandError Error;

        public static BattleCommandResponse Success(BattleView view) =>
            new BattleCommandResponse { Succeeded = true, View = view };

        public static BattleCommandResponse Failure(string code, string message, long revision = 0) =>
            new BattleCommandResponse { Error = new CommandError { Code = code, Message = message, CurrentRevision = revision } };
    }
}
