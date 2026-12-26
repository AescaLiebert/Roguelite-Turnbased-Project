using FightingAllstar.Core.Content;
using FightingAllstar.Server.Application.Multiplayer;
using Google.Cloud.Firestore;

namespace FightingAllstar.Server.Api.Persistence;

/// <summary>Reads and transactionally manages server-only player profiles under Firestore profiles/{uid}.</summary>
public sealed class FirestorePlayerProfileRepository : IPlayerProfileRepository
{
    private readonly FirestoreDb _db;

    public FirestorePlayerProfileRepository(FirestoreDb db)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
    }

    public async Task<PlayerProfileRecord> ReadProfileAsync(string subjectId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(subjectId)) return null;
        var doc = await _db.Collection(FirestoreDocumentCodec.ProfilesCollection)
            .Document(subjectId)
            .GetSnapshotAsync(cancellationToken)
            .ConfigureAwait(false);
        return FirestoreDocumentCodec.ParseProfileDocument(doc, subjectId);
    }

    public async Task<PlayerProfileRecord> BootstrapOrReadProfileAsync(string subjectId, string displayName,
        string authProvider, IReadOnlyList<CharacterDefinition> starterRoster, long nowUnixSeconds,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(subjectId)) return null;
        var profileRef = _db.Collection(FirestoreDocumentCodec.ProfilesCollection).Document(subjectId);

        return await _db.RunTransactionAsync(async tx =>
        {
            var doc = await tx.GetSnapshotAsync(profileRef, cancellationToken).ConfigureAwait(false);
            if (doc.Exists)
            {
                var existing = FirestoreDocumentCodec.ParseProfileDocument(doc, subjectId);
                if (existing != null) return existing;
            }

            var created = PlayerProfileRecord.CreateStarter(subjectId, displayName, authProvider, starterRoster, nowUnixSeconds);
            tx.Set(profileRef, FirestoreDocumentCodec.BuildProfileDocument(created));
            return created;
        }, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<PlayerProfileRecord> SavePvpFormationAsync(string subjectId, List<string> formationInstanceIds,
        string displayName, long nowUnixSeconds, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(subjectId)) return null;
        var profileRef = _db.Collection(FirestoreDocumentCodec.ProfilesCollection).Document(subjectId);

        return await _db.RunTransactionAsync(async tx =>
        {
            var doc = await tx.GetSnapshotAsync(profileRef, cancellationToken).ConfigureAwait(false);
            var profile = FirestoreDocumentCodec.ParseProfileDocument(doc, subjectId);
            if (profile == null) return null;

            profile.SavedPvpFormation = formationInstanceIds == null ? new List<string>() : new List<string>(formationInstanceIds);
            if (!string.IsNullOrWhiteSpace(displayName)) profile.DisplayName = displayName;
            profile.ProfileRevision++;
            profile.UpdatedAtUnixSeconds = nowUnixSeconds;
            tx.Set(profileRef, FirestoreDocumentCodec.BuildProfileDocument(profile));
            return profile;
        }, cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}
