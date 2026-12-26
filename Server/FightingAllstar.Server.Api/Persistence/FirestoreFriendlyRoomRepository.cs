using FightingAllstar.Contracts.Multiplayer;
using FightingAllstar.Core.Content;
using FightingAllstar.Server.Application.Multiplayer;
using Google.Cloud.Firestore;
using Grpc.Core;

namespace FightingAllstar.Server.Api.Persistence;

/// <summary>
/// Firestore Admin SDK adapter for Live Mode Friendly Match rooms.
/// Re-materializes validated teams from FriendlyRoomView + ICharacterCatalogProvider inside the server
/// so client-readable friendly_rooms/{roomCode} stays compact and free of internal server blobs.
/// </summary>
public sealed class FirestoreFriendlyRoomRepository : IFriendlyRoomRepository
{
    private readonly FirestoreDb _db;
    private readonly ICharacterCatalogProvider _catalog;

    public FirestoreFriendlyRoomRepository(FirestoreDb db, ICharacterCatalogProvider catalog)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    }

    public async Task<bool> TryCreateRoomAsync(FriendlyRoomRecord room, CancellationToken cancellationToken)
    {
        var roomRef = _db.Collection(FirestoreDocumentCodec.FriendlyRoomsCollection).Document(room.View.RoomCode);
        try
        {
            await roomRef.CreateAsync(FirestoreDocumentCodec.BuildFriendlyRoomDocument(room.View), cancellationToken)
                .ConfigureAwait(false);
            return true;
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.AlreadyExists)
        {
            return false;
        }
    }

    public async Task<FriendlyRoomRecord> GetRoomAsync(string roomCode, CancellationToken cancellationToken)
    {
        var doc = await _db.Collection(FirestoreDocumentCodec.FriendlyRoomsCollection)
            .Document(roomCode)
            .GetSnapshotAsync(cancellationToken)
            .ConfigureAwait(false);
        return HydrateRecord(doc);
    }

    public async Task<FriendlyRoomMutationOutcome> MutateRoomAsync(string roomCode,
        Func<FriendlyRoomRecord, FriendlyRoomMutationPlan> mutator, CancellationToken cancellationToken)
    {
        var roomRef = _db.Collection(FirestoreDocumentCodec.FriendlyRoomsCollection).Document(roomCode);

        return await _db.RunTransactionAsync(async tx =>
        {
            var doc = await tx.GetSnapshotAsync(roomRef, cancellationToken).ConfigureAwait(false);
            var record = HydrateRecord(doc);
            var plan = mutator(record);
            if (plan == null || !plan.Succeeded)
            {
                return new FriendlyRoomMutationOutcome
                {
                    Succeeded = false,
                    ErrorCode = plan?.ErrorCode ?? "mutation_failed",
                    ErrorMessage = plan?.ErrorMessage ?? "Friendly room mutation rejected.",
                    CurrentRevision = plan?.CurrentRevision ?? 0
                };
            }

            tx.Set(roomRef, FirestoreDocumentCodec.BuildFriendlyRoomDocument(plan.UpdatedRoom.View));
            if (plan.LaunchMatch != null)
                FirestoreDocumentCodec.WriteCreatedMatch(tx, _db, plan.LaunchMatch);

            return new FriendlyRoomMutationOutcome
            {
                Succeeded = true,
                Room = plan.UpdatedRoom.View,
                CreatedMatch = plan.LaunchMatch
            };
        }, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    private FriendlyRoomRecord HydrateRecord(DocumentSnapshot doc)
    {
        if (doc == null || !doc.Exists) return null;
        var json = FirestoreDocumentCodec.ReadString(doc, "roomViewJson");
        if (string.IsNullOrWhiteSpace(json)) return null;
        var view = SnapshotJson.Deserialize<FriendlyRoomView>(json);
        if (view == null) return null;

        ValidatedTeamLoadout hostTeam = null;
        if (view.Host?.Team?.Fighters != null && view.Host.Team.Fighters.Count > 0)
            TeamLoadoutValidator.TryValidateFriendlyTeam(view.Host.Team, _catalog, out hostTeam, out _, out _);

        ValidatedTeamLoadout guestTeam = null;
        if (view.Guest?.Team?.Fighters != null && view.Guest.Team.Fighters.Count > 0)
            TeamLoadoutValidator.TryValidateFriendlyTeam(view.Guest.Team, _catalog, out guestTeam, out _, out _);

        return new FriendlyRoomRecord
        {
            View = view,
            HostValidatedTeam = hostTeam,
            GuestValidatedTeam = guestTeam
        };
    }
}
