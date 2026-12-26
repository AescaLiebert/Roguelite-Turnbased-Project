using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FightingAllstar.Contracts.Multiplayer;
using FightingAllstar.Contracts.Projections;
using FightingAllstar.Contracts.Protocol;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Server.Application.Battle;

namespace FightingAllstar.Server.Application.Multiplayer
{
    /// <summary>
    /// Thread-safe, atomic in-memory store for headless tests and local development servers.
    /// Mirrors the exact transactional semantics of the Firestore production adapters, including dual BattleViews
    /// and Friendly Room rematch reset on battle completion.
    /// </summary>
    public sealed class InMemoryMultiplayerStore :
        IBattleCommandRepository,
        IPlayerProfileRepository,
        IPvpMatchmakingRepository,
        IFriendlyRoomRepository
    {
        private readonly object _gate = new object();
        private readonly Dictionary<string, PlayerProfileRecord> _profiles = new Dictionary<string, PlayerProfileRecord>(StringComparer.Ordinal);
        private readonly Dictionary<string, StoredMatch> _matches = new Dictionary<string, StoredMatch>(StringComparer.Ordinal);
        private readonly Dictionary<string, Dictionary<string, BattleView>> _publishedViews =
            new Dictionary<string, Dictionary<string, BattleView>>(StringComparer.Ordinal);
        private readonly Dictionary<string, CommandReceipt<BattleView>> _receipts =
            new Dictionary<string, CommandReceipt<BattleView>>(StringComparer.Ordinal);
        private readonly Dictionary<string, PvpQueuedTicketRecord> _tickets =
            new Dictionary<string, PvpQueuedTicketRecord>(StringComparer.Ordinal);
        private readonly Dictionary<string, FriendlyRoomRecord> _rooms =
            new Dictionary<string, FriendlyRoomRecord>(StringComparer.Ordinal);
        private readonly Dictionary<string, PvpSettlementOutcome> _settlementGrants =
            new Dictionary<string, PvpSettlementOutcome>(StringComparer.Ordinal);

        private sealed class StoredMatch
        {
            public long Version;
            public string PlayerSubjectId;
            public string OpponentSubjectId;
            public string MatchMode;
            public string StageScene;
            public string PlayerDisplayName;
            public string OpponentDisplayName;
            public long PlayerCombatClass;
            public long OpponentCombatClass;
            public int TurnDurationSeconds;
            public long TurnDeadlineUnixSeconds;
            public int PlayerConsecutiveTimeouts;
            public int OpponentConsecutiveTimeouts;
            public string CompletionReason;
            public string FriendlyRoomCode;
            public PvpMatchSettlementView PlayerSettlement;
            public PvpMatchSettlementView OpponentSettlement;
            public BattleState State;
        }

        public void UpsertProfile(PlayerProfileRecord profile)
        {
            if (profile == null || string.IsNullOrWhiteSpace(profile.SubjectId))
                throw new ArgumentException("Profile requires a SubjectId.", nameof(profile));
            lock (_gate)
            {
                _profiles[profile.SubjectId] = profile.Clone();
            }
        }

        public BattleView GetPublishedView(string matchId, string subjectId)
        {
            lock (_gate)
            {
                if (!_publishedViews.TryGetValue(matchId, out var perMatch)) return null;
                return perMatch.TryGetValue(subjectId, out var view) ? CloneJson(view) : null;
            }
        }

        public void SeedMatch(BattleMatchCreationRecord creation)
        {
            lock (_gate)
            {
                SaveCreatedMatchLocked(creation);
            }
        }

        public Task<PlayerProfileRecord> ReadProfileAsync(string subjectId, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                return Task.FromResult(_profiles.TryGetValue(subjectId, out var profile) ? profile.Clone() : null);
            }
        }

        public Task<PlayerProfileRecord> BootstrapOrReadProfileAsync(string subjectId, string displayName, string authProvider,
            IReadOnlyList<CharacterDefinition> starterRoster, long nowUnixSeconds, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                if (_profiles.TryGetValue(subjectId, out var existing))
                {
                    if (!string.IsNullOrWhiteSpace(authProvider)) existing.AuthProvider = authProvider;
                    return Task.FromResult(existing.Clone());
                }

                var created = PlayerProfileRecord.CreateStarter(subjectId, displayName, authProvider, starterRoster, nowUnixSeconds);
                _profiles[subjectId] = created;
                return Task.FromResult(created.Clone());
            }
        }

        public Task<PlayerProfileRecord> SavePvpFormationAsync(string subjectId, List<string> formationInstanceIds,
            string displayName, long nowUnixSeconds, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                if (!_profiles.TryGetValue(subjectId, out var profile))
                    return Task.FromResult<PlayerProfileRecord>(null);

                profile.SavedPvpFormation = formationInstanceIds == null ? new List<string>() : new List<string>(formationInstanceIds);
                if (!string.IsNullOrWhiteSpace(displayName)) profile.DisplayName = displayName;
                profile.ProfileRevision++;
                profile.UpdatedAtUnixSeconds = nowUnixSeconds;
                return Task.FromResult(profile.Clone());
            }
        }

        public bool HasSettlementGrant(string grantId)
        {
            lock (_gate) return !string.IsNullOrWhiteSpace(grantId) && _settlementGrants.ContainsKey(grantId);
        }

        public Task<BattleCommandSnapshot> ReadAsync(string matchId, string authenticatedSubjectId, string requestId,
            CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                if (!_matches.TryGetValue(matchId, out var match)) return Task.FromResult<BattleCommandSnapshot>(null);
                CommandReceipt<BattleView> receipt = null;
                if (!string.IsNullOrWhiteSpace(requestId))
                {
                    var key = ReceiptKey(matchId, authenticatedSubjectId, requestId);
                    if (_receipts.TryGetValue(key, out var found)) receipt = CloneJson(found);
                }

                return Task.FromResult(new BattleCommandSnapshot
                {
                    StorageVersion = match.Version.ToString(),
                    PlayerSubjectId = match.PlayerSubjectId,
                    OpponentSubjectId = match.OpponentSubjectId,
                    MatchMode = match.MatchMode,
                    StageScene = match.StageScene,
                    PlayerDisplayName = match.PlayerDisplayName,
                    OpponentDisplayName = match.OpponentDisplayName,
                    PlayerCombatClass = match.PlayerCombatClass,
                    OpponentCombatClass = match.OpponentCombatClass,
                    TurnDurationSeconds = match.TurnDurationSeconds,
                    TurnDeadlineUnixSeconds = match.TurnDeadlineUnixSeconds,
                    PlayerConsecutiveTimeouts = match.PlayerConsecutiveTimeouts,
                    OpponentConsecutiveTimeouts = match.OpponentConsecutiveTimeouts,
                    CompletionReason = match.CompletionReason,
                    FriendlyRoomCode = match.FriendlyRoomCode,
                    PlayerSettlement = CloneJson(match.PlayerSettlement),
                    OpponentSettlement = CloneJson(match.OpponentSettlement),
                    State = match.State.Clone(),
                    ExistingReceipt = receipt
                });
            }
        }

        public Task<BattleCommitOutcome> TryCommitAsync(string matchId, string authenticatedSubjectId, string expectedStorageVersion,
            BattleCommitRequest commit, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                if (!_matches.TryGetValue(matchId, out var match)) return Task.FromResult(BattleCommitOutcome.Conflict());
                if (!string.Equals(match.Version.ToString(), expectedStorageVersion, StringComparison.Ordinal))
                    return Task.FromResult(BattleCommitOutcome.Conflict());

                var playerView = CloneJson(commit.PlayerView);
                var opponentView = CloneJson(commit.OpponentView);

                // Atomic, idempotent ranked PvP Elo + W/L/D settlement (Friendly Match is never settled).
                if (commit.SettleRankedPvp && !string.IsNullOrWhiteSpace(commit.PvpSettlementGrantId))
                {
                    if (_settlementGrants.TryGetValue(commit.PvpSettlementGrantId, out var existingSettlement))
                    {
                        playerView.Settlement = CloneJson(existingSettlement.PlayerSettlement);
                        opponentView.Settlement = CloneJson(existingSettlement.OpponentSettlement);
                        match.PlayerSettlement = CloneJson(existingSettlement.PlayerSettlement);
                        match.OpponentSettlement = CloneJson(existingSettlement.OpponentSettlement);
                    }
                    else
                    {
                        _profiles.TryGetValue(match.PlayerSubjectId, out var pProfile);
                        _profiles.TryGetValue(match.OpponentSubjectId, out var oProfile);
                        var settlement = PvpEloRating.Settle(matchId, pProfile?.PvpStats, oProfile?.PvpStats,
                            commit.NextState.Winner, commit.NextState.IsDraw, commit.CommittedAtUnixSeconds);
                        _settlementGrants[commit.PvpSettlementGrantId] = settlement;

                        if (pProfile != null)
                        {
                            pProfile.PvpStats = settlement.UpdatedPlayerStats.Clone();
                            pProfile.ProfileRevision++;
                            pProfile.UpdatedAtUnixSeconds = commit.CommittedAtUnixSeconds;
                        }
                        if (oProfile != null)
                        {
                            oProfile.PvpStats = settlement.UpdatedOpponentStats.Clone();
                            oProfile.ProfileRevision++;
                            oProfile.UpdatedAtUnixSeconds = commit.CommittedAtUnixSeconds;
                        }

                        playerView.Settlement = CloneJson(settlement.PlayerSettlement);
                        opponentView.Settlement = CloneJson(settlement.OpponentSettlement);
                        match.PlayerSettlement = CloneJson(settlement.PlayerSettlement);
                        match.OpponentSettlement = CloneJson(settlement.OpponentSettlement);
                    }
                }

                match.Version++;
                match.State = commit.NextState.Clone();
                match.TurnDeadlineUnixSeconds = commit.TurnDeadlineUnixSeconds;
                match.PlayerConsecutiveTimeouts = commit.PlayerConsecutiveTimeouts;
                match.OpponentConsecutiveTimeouts = commit.OpponentConsecutiveTimeouts;
                match.CompletionReason = commit.CompletionReason;

                _publishedViews[matchId] = new Dictionary<string, BattleView>(StringComparer.Ordinal)
                {
                    [match.PlayerSubjectId] = CloneJson(playerView),
                    [match.OpponentSubjectId] = CloneJson(opponentView)
                };

                if (commit.Receipt != null && !string.IsNullOrWhiteSpace(commit.Receipt.RequestId))
                {
                    var receiptCopy = CloneJson(commit.Receipt);
                    receiptCopy.Result = string.Equals(authenticatedSubjectId, match.PlayerSubjectId, StringComparison.Ordinal)
                        ? CloneJson(playerView)
                        : CloneJson(opponentView);
                    var key = ReceiptKey(matchId, authenticatedSubjectId, commit.Receipt.RequestId);
                    _receipts[key] = receiptCopy;
                }

                if (commit.NextState.Phase == BattlePhase.Complete &&
                    !string.IsNullOrWhiteSpace(match.FriendlyRoomCode) &&
                    _rooms.TryGetValue(match.FriendlyRoomCode, out var room) &&
                    room?.View != null &&
                    string.Equals(room.View.ActiveMatchId, matchId, StringComparison.Ordinal))
                {
                    room.View.Status = MultiplayerConstants.RoomStatusOpen;
                    room.View.ActiveMatchId = null;
                    room.View.LastCompletedMatchId = matchId;
                    if (room.View.Host != null) room.View.Host.IsReady = false;
                    if (room.View.Guest != null) room.View.Guest.IsReady = false;
                    room.View.Revision++;
                }

                return Task.FromResult(BattleCommitOutcome.Success(playerView, opponentView));
            }
        }

        public Task<PvpQueueJoinOutcome> JoinOrMatchAsync(PvpQueuedTicketRecord candidate, long nowUnixSeconds,
            Func<PvpQueuedTicketRecord, PvpQueuedTicketRecord, BattleMatchCreationRecord> matchFactory,
            CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                // Mark expired searching tickets cleanly before pairing.
                foreach (var record in _tickets.Values)
                {
                    if (record?.Ticket != null &&
                        string.Equals(record.Ticket.Status, MultiplayerConstants.TicketStatusSearching, StringComparison.Ordinal) &&
                        record.Ticket.ExpiresAtUnixSeconds <= nowUnixSeconds)
                    {
                        record.Ticket.Status = MultiplayerConstants.TicketStatusExpired;
                        record.Ticket.UpdatedAtUnixSeconds = nowUnixSeconds;
                    }
                }

                var opponent = _tickets.Values
                    .Where(t => t?.Ticket != null &&
                                string.Equals(t.Ticket.Status, MultiplayerConstants.TicketStatusSearching, StringComparison.Ordinal) &&
                                !string.Equals(t.Ticket.SubjectId, candidate.Ticket.SubjectId, StringComparison.Ordinal) &&
                                t.Ticket.ExpiresAtUnixSeconds > nowUnixSeconds &&
                                t.ValidatedTeam != null)
                    .OrderBy(t => Math.Abs(t.Ticket.PlayerRating - candidate.Ticket.PlayerRating))
                    .ThenBy(t => Math.Abs(t.Ticket.TeamCombatClass - candidate.Ticket.TeamCombatClass))
                    .ThenBy(t => t.Ticket.QueuedAtUnixSeconds)
                    .FirstOrDefault();

                if (opponent == null)
                {
                    var stored = CloneTicketRecord(candidate);
                    _tickets[candidate.Ticket.SubjectId] = stored;
                    return Task.FromResult(new PvpQueueJoinOutcome { CallerTicket = CloneJson(stored.Ticket) });
                }

                var created = matchFactory(CloneTicketRecord(opponent), CloneTicketRecord(candidate));
                SaveCreatedMatchLocked(created);

                opponent.Ticket.Status = MultiplayerConstants.TicketStatusMatched;
                opponent.Ticket.MatchId = created.MatchId;
                opponent.Ticket.StageScene = created.StageScene;
                opponent.Ticket.OpponentSubjectId = candidate.Ticket.SubjectId;
                opponent.Ticket.OpponentDisplayName = candidate.Ticket.DisplayName;
                opponent.Ticket.UpdatedAtUnixSeconds = nowUnixSeconds;

                var callerRecord = CloneTicketRecord(candidate);
                callerRecord.Ticket.Status = MultiplayerConstants.TicketStatusMatched;
                callerRecord.Ticket.MatchId = created.MatchId;
                callerRecord.Ticket.StageScene = created.StageScene;
                callerRecord.Ticket.OpponentSubjectId = opponent.Ticket.SubjectId;
                callerRecord.Ticket.OpponentDisplayName = opponent.Ticket.DisplayName;
                callerRecord.Ticket.UpdatedAtUnixSeconds = nowUnixSeconds;
                _tickets[candidate.Ticket.SubjectId] = callerRecord;

                return Task.FromResult(new PvpQueueJoinOutcome
                {
                    CallerTicket = CloneJson(callerRecord.Ticket),
                    CreatedMatch = created
                });
            }
        }

        public Task<MatchmakingTicketView> HeartbeatAsync(string subjectId, long nowUnixSeconds,
            long newExpiresAtUnixSeconds, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                if (!_tickets.TryGetValue(subjectId, out var record) || record?.Ticket == null)
                    return Task.FromResult<MatchmakingTicketView>(null);
                if (string.Equals(record.Ticket.Status, MultiplayerConstants.TicketStatusSearching, StringComparison.Ordinal))
                {
                    record.Ticket.HeartbeatAtUnixSeconds = nowUnixSeconds;
                    record.Ticket.ExpiresAtUnixSeconds = newExpiresAtUnixSeconds;
                    record.Ticket.UpdatedAtUnixSeconds = nowUnixSeconds;
                }
                return Task.FromResult(CloneJson(record.Ticket));
            }
        }

        public Task<MatchmakingTicketView> LeaveQueueAsync(string subjectId, long nowUnixSeconds,
            CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                if (!_tickets.TryGetValue(subjectId, out var record) || record?.Ticket == null)
                    return Task.FromResult<MatchmakingTicketView>(null);
                if (string.Equals(record.Ticket.Status, MultiplayerConstants.TicketStatusSearching, StringComparison.Ordinal))
                {
                    record.Ticket.Status = MultiplayerConstants.TicketStatusCancelled;
                    record.Ticket.UpdatedAtUnixSeconds = nowUnixSeconds;
                }
                return Task.FromResult(CloneJson(record.Ticket));
            }
        }

        public Task<MatchmakingTicketView> GetTicketAsync(string subjectId, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                return Task.FromResult(_tickets.TryGetValue(subjectId, out var record) && record?.Ticket != null
                    ? CloneJson(record.Ticket)
                    : null);
            }
        }

        public Task<bool> TryCreateRoomAsync(FriendlyRoomRecord room, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                if (_rooms.ContainsKey(room.View.RoomCode)) return Task.FromResult(false);
                _rooms[room.View.RoomCode] = CloneRoomRecord(room);
                return Task.FromResult(true);
            }
        }

        public Task<FriendlyRoomRecord> GetRoomAsync(string roomCode, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                return Task.FromResult(_rooms.TryGetValue(roomCode, out var room) ? CloneRoomRecord(room) : null);
            }
        }

        public Task<FriendlyRoomMutationOutcome> MutateRoomAsync(string roomCode,
            Func<FriendlyRoomRecord, FriendlyRoomMutationPlan> mutator, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                var current = _rooms.TryGetValue(roomCode, out var found) ? CloneRoomRecord(found) : null;
                var plan = mutator(current);
                if (plan == null || !plan.Succeeded)
                {
                    return Task.FromResult(new FriendlyRoomMutationOutcome
                    {
                        Succeeded = false,
                        ErrorCode = plan?.ErrorCode ?? "mutation_failed",
                        ErrorMessage = plan?.ErrorMessage ?? "Room update rejected.",
                        CurrentRevision = plan?.CurrentRevision ?? 0
                    });
                }

                _rooms[roomCode] = CloneRoomRecord(plan.UpdatedRoom);
                if (plan.LaunchMatch != null)
                    SaveCreatedMatchLocked(plan.LaunchMatch);

                return Task.FromResult(new FriendlyRoomMutationOutcome
                {
                    Succeeded = true,
                    Room = CloneJson(plan.UpdatedRoom.View),
                    CreatedMatch = plan.LaunchMatch
                });
            }
        }

        private void SaveCreatedMatchLocked(BattleMatchCreationRecord creation)
        {
            _matches[creation.MatchId] = new StoredMatch
            {
                Version = 1,
                PlayerSubjectId = creation.PlayerSubjectId,
                OpponentSubjectId = creation.OpponentSubjectId,
                MatchMode = creation.MatchMode,
                StageScene = creation.StageScene,
                PlayerDisplayName = creation.PlayerDisplayName,
                OpponentDisplayName = creation.OpponentDisplayName,
                PlayerCombatClass = creation.PlayerCombatClass,
                OpponentCombatClass = creation.OpponentCombatClass,
                TurnDurationSeconds = creation.TurnDurationSeconds,
                TurnDeadlineUnixSeconds = creation.TurnDeadlineUnixSeconds,
                FriendlyRoomCode = creation.FriendlyRoomCode,
                State = creation.InitialState.Clone()
            };
            _publishedViews[creation.MatchId] = new Dictionary<string, BattleView>(StringComparer.Ordinal)
            {
                [creation.PlayerSubjectId] = CloneJson(creation.PlayerView),
                [creation.OpponentSubjectId] = CloneJson(creation.OpponentView)
            };
        }

        private static string ReceiptKey(string matchId, string subjectId, string requestId) =>
            matchId + "|" + subjectId + "|" + requestId;

        private static PvpQueuedTicketRecord CloneTicketRecord(PvpQueuedTicketRecord source) => new PvpQueuedTicketRecord
        {
            Ticket = CloneJson(source.Ticket),
            ValidatedTeam = CloneJson(source.ValidatedTeam)
        };

        private static FriendlyRoomRecord CloneRoomRecord(FriendlyRoomRecord source) => new FriendlyRoomRecord
        {
            View = CloneJson(source.View),
            HostValidatedTeam = CloneJson(source.HostValidatedTeam),
            GuestValidatedTeam = CloneJson(source.GuestValidatedTeam)
        };

        private static T CloneJson<T>(T value) where T : class =>
            value == null ? null : SnapshotJson.Deserialize<T>(SnapshotJson.Serialize(value));
    }
}
