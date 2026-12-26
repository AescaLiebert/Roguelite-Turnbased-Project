using FightingAllstar.Contracts.Multiplayer;
using FightingAllstar.Contracts.Projections;
using FightingAllstar.Contracts.Protocol;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Server.Application;
using FightingAllstar.Server.Application.Battle;
using FightingAllstar.Server.Application.Multiplayer;
using Google.Cloud.Firestore;

namespace FightingAllstar.Server.Api.Persistence;

/// <summary>
/// Firestore Admin SDK adapter for authoritative battles.
/// Atomically compares storageVersion before writing matches/{matchId}, both redacted views/{uid},
/// the idempotency receipt, optional ranked PvP Elo settlement + grant ledger, and Friendly Room reopening.
/// </summary>
public sealed class FirestoreBattleCommandRepository : IBattleCommandRepository
{
    private readonly FirestoreDb _db;
    private readonly IServerClock _clock;

    public FirestoreBattleCommandRepository(FirestoreDb db, IServerClock clock)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public async Task<BattleCommandSnapshot> ReadAsync(string matchId, string authenticatedSubjectId, string requestId,
        CancellationToken cancellationToken)
    {
        var matchRef = _db.Collection(FirestoreDocumentCodec.MatchesCollection).Document(matchId);
        var matchDoc = await matchRef.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        if (!matchDoc.Exists) return null;

        var stateJson = FirestoreDocumentCodec.ReadString(matchDoc, "stateJson");
        if (string.IsNullOrWhiteSpace(stateJson)) return null;

        CommandReceipt<BattleView> receipt = null;
        if (!string.IsNullOrWhiteSpace(requestId))
        {
            var receiptId = FirestoreDocumentCodec.ReceiptDocId(matchId, authenticatedSubjectId, requestId);
            var receiptDoc = await _db.Collection(FirestoreDocumentCodec.ReceiptsCollection)
                .Document(receiptId)
                .GetSnapshotAsync(cancellationToken)
                .ConfigureAwait(false);
            if (receiptDoc.Exists)
            {
                var receiptJson = FirestoreDocumentCodec.ReadString(receiptDoc, "receiptJson");
                if (!string.IsNullOrWhiteSpace(receiptJson))
                    receipt = SnapshotJson.Deserialize<CommandReceipt<BattleView>>(receiptJson);
            }
        }

        var playerSettlementJson = FirestoreDocumentCodec.ReadString(matchDoc, "playerSettlementJson");
        var opponentSettlementJson = FirestoreDocumentCodec.ReadString(matchDoc, "opponentSettlementJson");

        return new BattleCommandSnapshot
        {
            StorageVersion = FirestoreDocumentCodec.ReadLong(matchDoc, "storageVersion", 1).ToString(),
            PlayerSubjectId = FirestoreDocumentCodec.ReadString(matchDoc, "playerSubjectId"),
            OpponentSubjectId = FirestoreDocumentCodec.ReadString(matchDoc, "opponentSubjectId"),
            MatchMode = FirestoreDocumentCodec.ReadString(matchDoc, "matchMode", MultiplayerConstants.MatchModePvp),
            StageScene = FirestoreDocumentCodec.ReadString(matchDoc, "stageScene", MultiplayerConstants.DefaultStageScene),
            PlayerDisplayName = FirestoreDocumentCodec.ReadString(matchDoc, "playerDisplayName", string.Empty),
            OpponentDisplayName = FirestoreDocumentCodec.ReadString(matchDoc, "opponentDisplayName", string.Empty),
            PlayerCombatClass = FirestoreDocumentCodec.ReadLong(matchDoc, "playerCombatClass"),
            OpponentCombatClass = FirestoreDocumentCodec.ReadLong(matchDoc, "opponentCombatClass"),
            TurnDurationSeconds = FirestoreDocumentCodec.ReadInt(matchDoc, "turnDurationSeconds", MultiplayerConstants.DefaultTurnDurationSeconds),
            TurnDeadlineUnixSeconds = FirestoreDocumentCodec.ReadLong(matchDoc, "turnDeadlineUnixSeconds"),
            PlayerConsecutiveTimeouts = FirestoreDocumentCodec.ReadInt(matchDoc, "playerConsecutiveTimeouts"),
            OpponentConsecutiveTimeouts = FirestoreDocumentCodec.ReadInt(matchDoc, "opponentConsecutiveTimeouts"),
            CompletionReason = FirestoreDocumentCodec.ReadString(matchDoc, "completionReason"),
            FriendlyRoomCode = FirestoreDocumentCodec.ReadString(matchDoc, "friendlyRoomCode"),
            PlayerSettlement = string.IsNullOrWhiteSpace(playerSettlementJson) ? null : SnapshotJson.Deserialize<PvpMatchSettlementView>(playerSettlementJson),
            OpponentSettlement = string.IsNullOrWhiteSpace(opponentSettlementJson) ? null : SnapshotJson.Deserialize<PvpMatchSettlementView>(opponentSettlementJson),
            State = SnapshotJson.Deserialize<BattleState>(stateJson),
            ExistingReceipt = receipt
        };
    }

    public async Task<BattleCommitOutcome> TryCommitAsync(string matchId, string authenticatedSubjectId, string expectedStorageVersion,
        BattleCommitRequest commit, CancellationToken cancellationToken)
    {
        if (!long.TryParse(expectedStorageVersion, out var expectedVersion))
            return BattleCommitOutcome.Conflict();
        var matchRef = _db.Collection(FirestoreDocumentCodec.MatchesCollection).Document(matchId);
        var now = _clock.UtcNowUnixSeconds;

        return await _db.RunTransactionAsync(async tx =>
        {
            // All reads MUST precede all writes in a Firestore transaction.
            var matchDoc = await tx.GetSnapshotAsync(matchRef, cancellationToken).ConfigureAwait(false);
            if (!matchDoc.Exists) return BattleCommitOutcome.Conflict();

            var currentVersion = FirestoreDocumentCodec.ReadLong(matchDoc, "storageVersion", 1);
            if (currentVersion != expectedVersion) return BattleCommitOutcome.Conflict();

            var playerSubjectId = FirestoreDocumentCodec.ReadString(matchDoc, "playerSubjectId");
            var opponentSubjectId = FirestoreDocumentCodec.ReadString(matchDoc, "opponentSubjectId");
            var friendlyRoomCode = FirestoreDocumentCodec.ReadString(matchDoc, "friendlyRoomCode");

            DocumentReference roomRef = null;
            DocumentSnapshot roomDoc = null;
            if (commit.NextState.Phase == BattlePhase.Complete && !string.IsNullOrWhiteSpace(friendlyRoomCode))
            {
                roomRef = _db.Collection(FirestoreDocumentCodec.FriendlyRoomsCollection).Document(friendlyRoomCode);
                roomDoc = await tx.GetSnapshotAsync(roomRef, cancellationToken).ConfigureAwait(false);
            }

            DocumentReference grantRef = null;
            DocumentSnapshot grantDoc = null;
            DocumentReference playerProfileRef = null;
            DocumentSnapshot playerProfileDoc = null;
            DocumentReference opponentProfileRef = null;
            DocumentSnapshot opponentProfileDoc = null;
            if (commit.SettleRankedPvp && !string.IsNullOrWhiteSpace(commit.PvpSettlementGrantId))
            {
                grantRef = _db.Collection(FirestoreDocumentCodec.GrantsCollection).Document(commit.PvpSettlementGrantId);
                playerProfileRef = _db.Collection(FirestoreDocumentCodec.ProfilesCollection).Document(playerSubjectId);
                opponentProfileRef = _db.Collection(FirestoreDocumentCodec.ProfilesCollection).Document(opponentSubjectId);
                grantDoc = await tx.GetSnapshotAsync(grantRef, cancellationToken).ConfigureAwait(false);
                playerProfileDoc = await tx.GetSnapshotAsync(playerProfileRef, cancellationToken).ConfigureAwait(false);
                opponentProfileDoc = await tx.GetSnapshotAsync(opponentProfileRef, cancellationToken).ConfigureAwait(false);
            }

            var playerView = SnapshotJson.Deserialize<BattleView>(SnapshotJson.Serialize(commit.PlayerView));
            var opponentView = SnapshotJson.Deserialize<BattleView>(SnapshotJson.Serialize(commit.OpponentView));
            PvpMatchSettlementView playerSettlement = null;
            PvpMatchSettlementView opponentSettlement = null;

            if (commit.SettleRankedPvp && grantRef != null)
            {
                if (grantDoc != null && grantDoc.Exists)
                {
                    var pJson = FirestoreDocumentCodec.ReadString(grantDoc, "playerSettlementJson");
                    var oJson = FirestoreDocumentCodec.ReadString(grantDoc, "opponentSettlementJson");
                    playerSettlement = string.IsNullOrWhiteSpace(pJson) ? null : SnapshotJson.Deserialize<PvpMatchSettlementView>(pJson);
                    opponentSettlement = string.IsNullOrWhiteSpace(oJson) ? null : SnapshotJson.Deserialize<PvpMatchSettlementView>(oJson);
                }
                else
                {
                    var pProfile = FirestoreDocumentCodec.ParseProfileDocument(playerProfileDoc, playerSubjectId);
                    var oProfile = FirestoreDocumentCodec.ParseProfileDocument(opponentProfileDoc, opponentSubjectId);
                    var settlement = PvpEloRating.Settle(matchId, pProfile?.PvpStats, oProfile?.PvpStats,
                        commit.NextState.Winner, commit.NextState.IsDraw, now);

                    playerSettlement = settlement.PlayerSettlement;
                    opponentSettlement = settlement.OpponentSettlement;

                    if (pProfile != null)
                    {
                        pProfile.PvpStats = settlement.UpdatedPlayerStats;
                        pProfile.ProfileRevision++;
                        pProfile.UpdatedAtUnixSeconds = now;
                        tx.Set(playerProfileRef, FirestoreDocumentCodec.BuildProfileDocument(pProfile));
                    }
                    if (oProfile != null)
                    {
                        oProfile.PvpStats = settlement.UpdatedOpponentStats;
                        oProfile.ProfileRevision++;
                        oProfile.UpdatedAtUnixSeconds = now;
                        tx.Set(opponentProfileRef, FirestoreDocumentCodec.BuildProfileDocument(oProfile));
                    }

                    tx.Create(grantRef, new Dictionary<string, object>
                    {
                        ["schemaVersion"] = 1,
                        ["grantId"] = commit.PvpSettlementGrantId,
                        ["matchId"] = matchId,
                        ["playerSubjectId"] = playerSubjectId,
                        ["opponentSubjectId"] = opponentSubjectId,
                        ["playerSettlementJson"] = SnapshotJson.Serialize(playerSettlement),
                        ["opponentSettlementJson"] = SnapshotJson.Serialize(opponentSettlement),
                        ["createdAtUnixSeconds"] = now
                    });
                }

                playerView.Settlement = playerSettlement;
                opponentView.Settlement = opponentSettlement;
            }

            var matchMode = FirestoreDocumentCodec.ReadString(matchDoc, "matchMode", MultiplayerConstants.MatchModePvp);
            var stageScene = FirestoreDocumentCodec.ReadString(matchDoc, "stageScene", MultiplayerConstants.DefaultStageScene);
            var playerDisplayName = FirestoreDocumentCodec.ReadString(matchDoc, "playerDisplayName", string.Empty);
            var opponentDisplayName = FirestoreDocumentCodec.ReadString(matchDoc, "opponentDisplayName", string.Empty);
            var playerCc = FirestoreDocumentCodec.ReadLong(matchDoc, "playerCombatClass");
            var opponentCc = FirestoreDocumentCodec.ReadLong(matchDoc, "opponentCombatClass");
            var turnDuration = FirestoreDocumentCodec.ReadInt(matchDoc, "turnDurationSeconds", MultiplayerConstants.DefaultTurnDurationSeconds);

            var nextVersion = currentVersion + 1;
            tx.Set(matchRef, FirestoreDocumentCodec.BuildMatchDocument(
                nextVersion,
                matchId,
                matchMode,
                stageScene,
                playerSubjectId,
                opponentSubjectId,
                playerDisplayName,
                opponentDisplayName,
                playerCc,
                opponentCc,
                turnDuration,
                commit.TurnDeadlineUnixSeconds,
                commit.PlayerConsecutiveTimeouts,
                commit.OpponentConsecutiveTimeouts,
                commit.CompletionReason,
                friendlyRoomCode,
                commit.NextState,
                now,
                playerSettlement,
                opponentSettlement));

            var playerViewRef = matchRef.Collection(FirestoreDocumentCodec.MatchViewsSubcollection).Document(playerSubjectId);
            var opponentViewRef = matchRef.Collection(FirestoreDocumentCodec.MatchViewsSubcollection).Document(opponentSubjectId);
            tx.Set(playerViewRef, FirestoreDocumentCodec.BuildViewDocument(playerView, now));
            tx.Set(opponentViewRef, FirestoreDocumentCodec.BuildViewDocument(opponentView, now));

            if (commit.Receipt != null && !string.IsNullOrWhiteSpace(commit.Receipt.RequestId))
            {
                var finalizedReceipt = SnapshotJson.Deserialize<CommandReceipt<BattleView>>(SnapshotJson.Serialize(commit.Receipt));
                finalizedReceipt.Result = string.Equals(authenticatedSubjectId, playerSubjectId, StringComparison.Ordinal)
                    ? playerView
                    : opponentView;
                var receiptId = FirestoreDocumentCodec.ReceiptDocId(matchId, authenticatedSubjectId, commit.Receipt.RequestId);
                var receiptRef = _db.Collection(FirestoreDocumentCodec.ReceiptsCollection).Document(receiptId);
                tx.Set(receiptRef, new Dictionary<string, object>
                {
                    ["schemaVersion"] = 1,
                    ["matchId"] = matchId,
                    ["subjectId"] = authenticatedSubjectId,
                    ["requestId"] = commit.Receipt.RequestId,
                    ["payloadHash"] = commit.Receipt.PayloadHash,
                    ["resultRevision"] = commit.Receipt.ResultRevision,
                    ["receiptJson"] = SnapshotJson.Serialize(finalizedReceipt),
                    ["updatedAtUnixSeconds"] = now
                });
            }

            if (roomRef != null && roomDoc != null && roomDoc.Exists)
            {
                var roomJson = FirestoreDocumentCodec.ReadString(roomDoc, "roomViewJson");
                if (!string.IsNullOrWhiteSpace(roomJson))
                {
                    var roomView = SnapshotJson.Deserialize<FriendlyRoomView>(roomJson);
                    if (roomView != null && string.Equals(roomView.ActiveMatchId, matchId, StringComparison.Ordinal))
                    {
                        roomView.Status = MultiplayerConstants.RoomStatusOpen;
                        roomView.ActiveMatchId = null;
                        roomView.LastCompletedMatchId = matchId;
                        if (roomView.Host != null) roomView.Host.IsReady = false;
                        if (roomView.Guest != null) roomView.Guest.IsReady = false;
                        roomView.Revision++;
                        roomView.UpdatedAtUnixSeconds = now;
                        roomView.ExpiresAtUnixSeconds = now + MultiplayerConstants.FriendlyRoomTtlSeconds;
                        tx.Set(roomRef, FirestoreDocumentCodec.BuildFriendlyRoomDocument(roomView));
                    }
                }
            }

            return BattleCommitOutcome.Success(playerView, opponentView);
        }, cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}
