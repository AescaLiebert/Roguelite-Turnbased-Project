using FightingAllstar.Contracts.Multiplayer;
using FightingAllstar.Core.Content;
using FightingAllstar.Server.Application.Battle;
using FightingAllstar.Server.Application.Multiplayer;
using Google.Cloud.Firestore;

namespace FightingAllstar.Server.Api.Persistence;

/// <summary>
/// Zero-Redis, low-traffic Firestore PvP matchmaker.
/// Uses a single transactional index document (matchmaking_queues/pvp) paired with per-user read-only
/// matchmaking_tickets/{uid} listener documents for instant MatchFound pushes at minimal Firestore read/write cost.
/// </summary>
public sealed class FirestorePvpMatchmakingRepository : IPvpMatchmakingRepository
{
    private readonly FirestoreDb _db;

    public FirestorePvpMatchmakingRepository(FirestoreDb db)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
    }

    public async Task<PvpQueueJoinOutcome> JoinOrMatchAsync(PvpQueuedTicketRecord candidate, long nowUnixSeconds,
        Func<PvpQueuedTicketRecord, PvpQueuedTicketRecord, BattleMatchCreationRecord> matchFactory,
        CancellationToken cancellationToken)
    {
        var queueRef = _db.Collection(FirestoreDocumentCodec.MatchmakingQueuesCollection)
            .Document(FirestoreDocumentCodec.PvpQueueDocId);

        return await _db.RunTransactionAsync(async tx =>
        {
            var queueDoc = await tx.GetSnapshotAsync(queueRef, cancellationToken).ConfigureAwait(false);
            var entries = new Dictionary<string, string>(StringComparer.Ordinal);
            if (queueDoc.Exists && queueDoc.TryGetValue<Dictionary<string, string>>("entries", out var stored) && stored != null)
            {
                foreach (var kv in stored) entries[kv.Key] = kv.Value;
            }

            // Prune expired searching tickets and collect active opponents.
            var expiredTickets = new List<MatchmakingTicketView>();
            var activeOpponents = new List<PvpQueuedTicketRecord>();
            foreach (var key in entries.Keys.ToList())
            {
                var record = string.IsNullOrWhiteSpace(entries[key])
                    ? null
                    : SnapshotJson.Deserialize<PvpQueuedTicketRecord>(entries[key]);
                if (record?.Ticket == null || record.ValidatedTeam == null)
                {
                    entries.Remove(key);
                    continue;
                }
                if (record.Ticket.ExpiresAtUnixSeconds <= nowUnixSeconds)
                {
                    entries.Remove(key);
                    record.Ticket.Status = MultiplayerConstants.TicketStatusExpired;
                    record.Ticket.UpdatedAtUnixSeconds = nowUnixSeconds;
                    expiredTickets.Add(record.Ticket);
                    continue;
                }
                if (!string.Equals(record.Ticket.SubjectId, candidate.Ticket.SubjectId, StringComparison.Ordinal))
                    activeOpponents.Add(record);
            }

            foreach (var expired in expiredTickets)
            {
                var expiredRef = _db.Collection(FirestoreDocumentCodec.MatchmakingTicketsCollection).Document(expired.SubjectId);
                tx.Set(expiredRef, FirestoreDocumentCodec.BuildTicketDocument(expired));
            }

            var opponent = activeOpponents
                .OrderBy(t => Math.Abs(t.Ticket.PlayerRating - candidate.Ticket.PlayerRating))
                .ThenBy(t => Math.Abs(t.Ticket.TeamCombatClass - candidate.Ticket.TeamCombatClass))
                .ThenBy(t => t.Ticket.QueuedAtUnixSeconds)
                .FirstOrDefault();

            if (opponent == null)
            {
                entries[candidate.Ticket.SubjectId] = SnapshotJson.Serialize(candidate);
                tx.Set(queueRef, new Dictionary<string, object>
                {
                    ["schemaVersion"] = 1,
                    ["entries"] = entries,
                    ["updatedAtUnixSeconds"] = nowUnixSeconds
                });
                var callerTicketRef = _db.Collection(FirestoreDocumentCodec.MatchmakingTicketsCollection)
                    .Document(candidate.Ticket.SubjectId);
                tx.Set(callerTicketRef, FirestoreDocumentCodec.BuildTicketDocument(candidate.Ticket));

                return new PvpQueueJoinOutcome { CallerTicket = candidate.Ticket };
            }

            entries.Remove(opponent.Ticket.SubjectId);
            entries.Remove(candidate.Ticket.SubjectId);

            var createdMatch = matchFactory(opponent, candidate);
            FirestoreDocumentCodec.WriteCreatedMatch(tx, _db, createdMatch);

            opponent.Ticket.Status = MultiplayerConstants.TicketStatusMatched;
            opponent.Ticket.MatchId = createdMatch.MatchId;
            opponent.Ticket.StageScene = createdMatch.StageScene;
            opponent.Ticket.OpponentSubjectId = candidate.Ticket.SubjectId;
            opponent.Ticket.OpponentDisplayName = candidate.Ticket.DisplayName;
            opponent.Ticket.UpdatedAtUnixSeconds = nowUnixSeconds;

            candidate.Ticket.Status = MultiplayerConstants.TicketStatusMatched;
            candidate.Ticket.MatchId = createdMatch.MatchId;
            candidate.Ticket.StageScene = createdMatch.StageScene;
            candidate.Ticket.OpponentSubjectId = opponent.Ticket.SubjectId;
            candidate.Ticket.OpponentDisplayName = opponent.Ticket.DisplayName;
            candidate.Ticket.UpdatedAtUnixSeconds = nowUnixSeconds;

            tx.Set(queueRef, new Dictionary<string, object>
            {
                ["schemaVersion"] = 1,
                ["entries"] = entries,
                ["updatedAtUnixSeconds"] = nowUnixSeconds
            });

            var oppTicketRef = _db.Collection(FirestoreDocumentCodec.MatchmakingTicketsCollection)
                .Document(opponent.Ticket.SubjectId);
            var selfTicketRef = _db.Collection(FirestoreDocumentCodec.MatchmakingTicketsCollection)
                .Document(candidate.Ticket.SubjectId);
            tx.Set(oppTicketRef, FirestoreDocumentCodec.BuildTicketDocument(opponent.Ticket));
            tx.Set(selfTicketRef, FirestoreDocumentCodec.BuildTicketDocument(candidate.Ticket));

            return new PvpQueueJoinOutcome
            {
                CallerTicket = candidate.Ticket,
                CreatedMatch = createdMatch
            };
        }, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<MatchmakingTicketView> HeartbeatAsync(string subjectId, long nowUnixSeconds,
        long newExpiresAtUnixSeconds, CancellationToken cancellationToken)
    {
        var queueRef = _db.Collection(FirestoreDocumentCodec.MatchmakingQueuesCollection)
            .Document(FirestoreDocumentCodec.PvpQueueDocId);
        var ticketRef = _db.Collection(FirestoreDocumentCodec.MatchmakingTicketsCollection).Document(subjectId);

        return await _db.RunTransactionAsync(async tx =>
        {
            var queueDoc = await tx.GetSnapshotAsync(queueRef, cancellationToken).ConfigureAwait(false);
            var ticketDoc = await tx.GetSnapshotAsync(ticketRef, cancellationToken).ConfigureAwait(false);
            if (!ticketDoc.Exists) return null;

            var ticketJson = FirestoreDocumentCodec.ReadString(ticketDoc, "ticketJson");
            var ticket = string.IsNullOrWhiteSpace(ticketJson) ? null : SnapshotJson.Deserialize<MatchmakingTicketView>(ticketJson);
            if (ticket == null) return null;
            if (!string.Equals(ticket.Status, MultiplayerConstants.TicketStatusSearching, StringComparison.Ordinal))
                return ticket;

            ticket.HeartbeatAtUnixSeconds = nowUnixSeconds;
            ticket.ExpiresAtUnixSeconds = newExpiresAtUnixSeconds;
            ticket.UpdatedAtUnixSeconds = nowUnixSeconds;

            if (queueDoc.Exists && queueDoc.TryGetValue<Dictionary<string, string>>("entries", out var entries) &&
                entries != null && entries.TryGetValue(subjectId, out var entryJson) && !string.IsNullOrWhiteSpace(entryJson))
            {
                var queued = SnapshotJson.Deserialize<PvpQueuedTicketRecord>(entryJson);
                if (queued?.Ticket != null)
                {
                    queued.Ticket = ticket;
                    entries[subjectId] = SnapshotJson.Serialize(queued);
                    tx.Set(queueRef, new Dictionary<string, object>
                    {
                        ["schemaVersion"] = 1,
                        ["entries"] = entries,
                        ["updatedAtUnixSeconds"] = nowUnixSeconds
                    });
                }
            }

            tx.Set(ticketRef, FirestoreDocumentCodec.BuildTicketDocument(ticket));
            return ticket;
        }, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<MatchmakingTicketView> LeaveQueueAsync(string subjectId, long nowUnixSeconds,
        CancellationToken cancellationToken)
    {
        var queueRef = _db.Collection(FirestoreDocumentCodec.MatchmakingQueuesCollection)
            .Document(FirestoreDocumentCodec.PvpQueueDocId);
        var ticketRef = _db.Collection(FirestoreDocumentCodec.MatchmakingTicketsCollection).Document(subjectId);

        return await _db.RunTransactionAsync(async tx =>
        {
            var queueDoc = await tx.GetSnapshotAsync(queueRef, cancellationToken).ConfigureAwait(false);
            var ticketDoc = await tx.GetSnapshotAsync(ticketRef, cancellationToken).ConfigureAwait(false);
            if (!ticketDoc.Exists) return null;

            var ticketJson = FirestoreDocumentCodec.ReadString(ticketDoc, "ticketJson");
            var ticket = string.IsNullOrWhiteSpace(ticketJson) ? null : SnapshotJson.Deserialize<MatchmakingTicketView>(ticketJson);
            if (ticket == null) return null;

            if (string.Equals(ticket.Status, MultiplayerConstants.TicketStatusSearching, StringComparison.Ordinal))
            {
                ticket.Status = MultiplayerConstants.TicketStatusCancelled;
                ticket.UpdatedAtUnixSeconds = nowUnixSeconds;

                if (queueDoc.Exists && queueDoc.TryGetValue<Dictionary<string, string>>("entries", out var entries) &&
                    entries != null && entries.Remove(subjectId))
                {
                    tx.Set(queueRef, new Dictionary<string, object>
                    {
                        ["schemaVersion"] = 1,
                        ["entries"] = entries,
                        ["updatedAtUnixSeconds"] = nowUnixSeconds
                    });
                }

                tx.Set(ticketRef, FirestoreDocumentCodec.BuildTicketDocument(ticket));
            }

            return ticket;
        }, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<MatchmakingTicketView> GetTicketAsync(string subjectId, CancellationToken cancellationToken)
    {
        var doc = await _db.Collection(FirestoreDocumentCodec.MatchmakingTicketsCollection)
            .Document(subjectId)
            .GetSnapshotAsync(cancellationToken)
            .ConfigureAwait(false);
        if (!doc.Exists) return null;
        var json = FirestoreDocumentCodec.ReadString(doc, "ticketJson");
        return string.IsNullOrWhiteSpace(json) ? null : SnapshotJson.Deserialize<MatchmakingTicketView>(json);
    }
}
