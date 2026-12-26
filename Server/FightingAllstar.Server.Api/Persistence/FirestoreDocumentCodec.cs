using System.Security.Cryptography;
using System.Text;
using FightingAllstar.Contracts.Multiplayer;
using FightingAllstar.Contracts.Projections;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Server.Application.Battle;
using Google.Cloud.Firestore;

namespace FightingAllstar.Server.Api.Persistence;

/// <summary>Canonical Firestore collection names, safe document IDs, and dual-view document payloads.</summary>
internal static class FirestoreDocumentCodec
{
    public const string MatchesCollection = "matches";
    public const string MatchViewsSubcollection = "views";
    public const string ReceiptsCollection = "receipts";
    public const string GrantsCollection = "grants";
    public const string ProfilesCollection = "profiles";
    public const string MatchmakingTicketsCollection = "matchmaking_tickets";
    public const string MatchmakingQueuesCollection = "matchmaking_queues";
    public const string PvpQueueDocId = "pvp";
    public const string FriendlyRoomsCollection = "friendly_rooms";

    public static string ReceiptDocId(string matchId, string subjectId, string requestId)
    {
        var input = matchId + "|" + subjectId + "|" + requestId;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return "battle_" + Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static Dictionary<string, object> BuildMatchDocument(long storageVersion, string matchId, string matchMode,
        string stageScene, string playerSubjectId, string opponentSubjectId, string playerDisplayName,
        string opponentDisplayName, long playerCombatClass, long opponentCombatClass, int turnDurationSeconds,
        long turnDeadlineUnixSeconds, int playerConsecutiveTimeouts, int opponentConsecutiveTimeouts,
        string completionReason, string friendlyRoomCode, BattleState state, long updatedAtUnixSeconds,
        PvpMatchSettlementView playerSettlement = null, PvpMatchSettlementView opponentSettlement = null)
    {
        return new Dictionary<string, object>
        {
            ["schemaVersion"] = 1,
            ["storageVersion"] = storageVersion,
            ["matchId"] = matchId,
            ["matchMode"] = matchMode ?? MultiplayerConstants.MatchModePvp,
            ["stageScene"] = stageScene ?? MultiplayerConstants.DefaultStageScene,
            ["playerSubjectId"] = playerSubjectId,
            ["opponentSubjectId"] = opponentSubjectId,
            ["playerDisplayName"] = playerDisplayName ?? string.Empty,
            ["opponentDisplayName"] = opponentDisplayName ?? string.Empty,
            ["playerCombatClass"] = playerCombatClass,
            ["opponentCombatClass"] = opponentCombatClass,
            ["turnDurationSeconds"] = turnDurationSeconds,
            ["turnDeadlineUnixSeconds"] = turnDeadlineUnixSeconds,
            ["playerConsecutiveTimeouts"] = playerConsecutiveTimeouts,
            ["opponentConsecutiveTimeouts"] = opponentConsecutiveTimeouts,
            ["completionReason"] = completionReason,
            ["friendlyRoomCode"] = friendlyRoomCode,
            ["playerSettlementJson"] = playerSettlement == null ? null : SnapshotJson.Serialize(playerSettlement),
            ["opponentSettlementJson"] = opponentSettlement == null ? null : SnapshotJson.Serialize(opponentSettlement),
            ["phase"] = state.Phase.ToString(),
            ["revision"] = state.Revision,
            ["stateJson"] = SnapshotJson.Serialize(state),
            ["updatedAtUnixSeconds"] = updatedAtUnixSeconds
        };
    }

    public static Dictionary<string, object> BuildProfileDocument(FightingAllstar.Server.Application.Multiplayer.PlayerProfileRecord profile)
    {
        var stats = profile.PvpStats ?? new PvpStatsView();
        return new Dictionary<string, object>
        {
            ["schemaVersion"] = 1,
            ["uid"] = profile.SubjectId,
            ["displayName"] = profile.DisplayName ?? "Player",
            ["authProvider"] = profile.AuthProvider ?? "firebase",
            ["profileRevision"] = profile.ProfileRevision,
            ["pvpRating"] = stats.Rating,
            ["pvpPeakRating"] = stats.PeakRating,
            ["pvpWins"] = stats.Wins,
            ["pvpLosses"] = stats.Losses,
            ["pvpDraws"] = stats.Draws,
            ["savedPvpFormation"] = profile.SavedPvpFormation ?? new List<string>(),
            ["createdAtUnixSeconds"] = profile.CreatedAtUnixSeconds,
            ["updatedAtUnixSeconds"] = profile.UpdatedAtUnixSeconds,
            ["profileJson"] = SnapshotJson.Serialize(profile)
        };
    }

    public static FightingAllstar.Server.Application.Multiplayer.PlayerProfileRecord ParseProfileDocument(
        DocumentSnapshot doc, string subjectId)
    {
        if (doc == null || !doc.Exists) return null;
        var profileJson = ReadString(doc, "profileJson");
        if (!string.IsNullOrWhiteSpace(profileJson))
        {
            var parsed = SnapshotJson.Deserialize<FightingAllstar.Server.Application.Multiplayer.PlayerProfileRecord>(profileJson);
            if (parsed != null)
            {
                parsed.SubjectId = subjectId;
                parsed.PvpStats ??= new PvpStatsView();
                return parsed;
            }
        }

        var record = new FightingAllstar.Server.Application.Multiplayer.PlayerProfileRecord
        {
            SubjectId = subjectId,
            DisplayName = ReadString(doc, "displayName", "Player"),
            AuthProvider = ReadString(doc, "authProvider", "firebase"),
            ProfileRevision = ReadLong(doc, "profileRevision", 1),
            CreatedAtUnixSeconds = ReadLong(doc, "createdAtUnixSeconds"),
            UpdatedAtUnixSeconds = ReadLong(doc, "updatedAtUnixSeconds"),
            PvpStats = new PvpStatsView
            {
                Rating = ReadInt(doc, "pvpRating", PvpStatsView.DefaultRating),
                PeakRating = ReadInt(doc, "pvpPeakRating", PvpStatsView.DefaultRating),
                Wins = ReadInt(doc, "pvpWins"),
                Losses = ReadInt(doc, "pvpLosses"),
                Draws = ReadInt(doc, "pvpDraws")
            }
        };

        if (doc.TryGetValue<List<string>>("savedPvpFormation", out var pvpFormation) && pvpFormation != null)
            record.SavedPvpFormation = pvpFormation;
        if (doc.TryGetValue<List<string>>("savedFormation", out var savedFormation) && savedFormation != null)
            record.SavedFormation = savedFormation;

        var ownedJson = ReadString(doc, "ownedCharactersJson");
        if (!string.IsNullOrWhiteSpace(ownedJson))
            record.OwnedCharacters = SnapshotJson.Deserialize<List<FightingAllstar.Server.Application.Multiplayer.OwnedCharacterProfileRecord>>(ownedJson)
                ?? new List<FightingAllstar.Server.Application.Multiplayer.OwnedCharacterProfileRecord>();

        return record;
    }

    public static Dictionary<string, object> BuildViewDocument(BattleView view, long updatedAtUnixSeconds)
    {
        return new Dictionary<string, object>
        {
            ["schemaVersion"] = 1,
            ["matchId"] = view.MatchId,
            ["recipientSubjectId"] = view.RecipientSubjectId,
            ["recipientSide"] = view.RecipientSide,
            ["matchMode"] = view.MatchMode ?? MultiplayerConstants.MatchModePvp,
            ["stageScene"] = view.StageScene ?? MultiplayerConstants.DefaultStageScene,
            ["revision"] = view.Revision,
            ["latestEventId"] = view.LatestEventId,
            ["turnNumber"] = view.TurnNumber,
            ["actingSide"] = view.ActingSide,
            ["phase"] = view.Phase,
            ["turnDeadlineUnixSeconds"] = view.TurnDeadlineUnixSeconds,
            ["winner"] = view.Winner,
            ["isDraw"] = view.IsDraw,
            ["completionReason"] = view.CompletionReason,
            ["viewJson"] = SnapshotJson.Serialize(view),
            ["updatedAtUnixSeconds"] = updatedAtUnixSeconds
        };
    }

    public static Dictionary<string, object> BuildTicketDocument(MatchmakingTicketView ticket)
    {
        return new Dictionary<string, object>
        {
            ["schemaVersion"] = ticket.SchemaVersion,
            ["ticketId"] = ticket.TicketId,
            ["subjectId"] = ticket.SubjectId,
            ["mode"] = ticket.Mode,
            ["status"] = ticket.Status,
            ["matchId"] = ticket.MatchId,
            ["stageScene"] = ticket.StageScene,
            ["opponentSubjectId"] = ticket.OpponentSubjectId,
            ["opponentDisplayName"] = ticket.OpponentDisplayName,
            ["expiresAtUnixSeconds"] = ticket.ExpiresAtUnixSeconds,
            ["updatedAtUnixSeconds"] = ticket.UpdatedAtUnixSeconds,
            ["ticketJson"] = SnapshotJson.Serialize(ticket)
        };
    }

    public static Dictionary<string, object> BuildFriendlyRoomDocument(FriendlyRoomView room)
    {
        return new Dictionary<string, object>
        {
            ["schemaVersion"] = room.SchemaVersion,
            ["roomCode"] = room.RoomCode,
            ["status"] = room.Status,
            ["stageScene"] = room.StageScene,
            ["hostSubjectId"] = room.HostSubjectId,
            ["guestSubjectId"] = room.GuestSubjectId,
            ["memberUids"] = room.MemberUids ?? new List<string>(),
            ["activeMatchId"] = room.ActiveMatchId,
            ["lastCompletedMatchId"] = room.LastCompletedMatchId,
            ["revision"] = room.Revision,
            ["expiresAtUnixSeconds"] = room.ExpiresAtUnixSeconds,
            ["updatedAtUnixSeconds"] = room.UpdatedAtUnixSeconds,
            ["roomViewJson"] = SnapshotJson.Serialize(room)
        };
    }

    public static void WriteCreatedMatch(Transaction tx, FirestoreDb db, BattleMatchCreationRecord creation)
    {
        var matchRef = db.Collection(MatchesCollection).Document(creation.MatchId);
        tx.Create(matchRef, BuildMatchDocument(
            storageVersion: 1,
            creation.MatchId,
            creation.MatchMode,
            creation.StageScene,
            creation.PlayerSubjectId,
            creation.OpponentSubjectId,
            creation.PlayerDisplayName,
            creation.OpponentDisplayName,
            creation.PlayerCombatClass,
            creation.OpponentCombatClass,
            creation.TurnDurationSeconds,
            creation.TurnDeadlineUnixSeconds,
            playerConsecutiveTimeouts: 0,
            opponentConsecutiveTimeouts: 0,
            completionReason: null,
            creation.FriendlyRoomCode,
            creation.InitialState,
            creation.CreatedAtUnixSeconds));

        var playerViewRef = matchRef.Collection(MatchViewsSubcollection).Document(creation.PlayerSubjectId);
        var opponentViewRef = matchRef.Collection(MatchViewsSubcollection).Document(creation.OpponentSubjectId);
        tx.Set(playerViewRef, BuildViewDocument(creation.PlayerView, creation.CreatedAtUnixSeconds));
        tx.Set(opponentViewRef, BuildViewDocument(creation.OpponentView, creation.CreatedAtUnixSeconds));
    }

    public static string ReadString(DocumentSnapshot doc, string field, string fallback = null)
    {
        return doc.TryGetValue<string>(field, out var value) ? value : fallback;
    }

    public static long ReadLong(DocumentSnapshot doc, string field, long fallback = 0)
    {
        return doc.TryGetValue<long>(field, out var value) ? value : fallback;
    }

    public static int ReadInt(DocumentSnapshot doc, string field, int fallback = 0)
    {
        return doc.TryGetValue<int>(field, out var value) ? value : fallback;
    }
}
