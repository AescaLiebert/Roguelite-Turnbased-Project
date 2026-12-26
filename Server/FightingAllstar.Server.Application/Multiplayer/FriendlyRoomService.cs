using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using FightingAllstar.Contracts.Multiplayer;
using FightingAllstar.Contracts.Security;
using FightingAllstar.Server.Application.Battle;

namespace FightingAllstar.Server.Application.Multiplayer
{
    /// <summary>Server-internal Friendly Match room state holding Live Mode member teams and validated loadouts.</summary>
    public sealed class FriendlyRoomRecord
    {
        public FriendlyRoomView View;
        public ValidatedTeamLoadout HostValidatedTeam;
        public ValidatedTeamLoadout GuestValidatedTeam;
    }

    public sealed class FriendlyRoomMutationPlan
    {
        public bool Succeeded;
        public string ErrorCode;
        public string ErrorMessage;
        public long CurrentRevision;
        public FriendlyRoomRecord UpdatedRoom;
        public BattleMatchCreationRecord LaunchMatch;

        public static FriendlyRoomMutationPlan Ok(FriendlyRoomRecord updated, BattleMatchCreationRecord launchMatch = null) =>
            new FriendlyRoomMutationPlan { Succeeded = true, UpdatedRoom = updated, LaunchMatch = launchMatch };

        public static FriendlyRoomMutationPlan Fail(string code, string message, long revision = 0) =>
            new FriendlyRoomMutationPlan { ErrorCode = code, ErrorMessage = message, CurrentRevision = revision };
    }

    public sealed class FriendlyRoomMutationOutcome
    {
        public bool Succeeded;
        public string ErrorCode;
        public string ErrorMessage;
        public long CurrentRevision;
        public FriendlyRoomView Room;
        public BattleMatchCreationRecord CreatedMatch;
    }

    public interface IFriendlyRoomRepository
    {
        Task<bool> TryCreateRoomAsync(FriendlyRoomRecord room, CancellationToken cancellationToken);
        Task<FriendlyRoomRecord> GetRoomAsync(string roomCode, CancellationToken cancellationToken);
        Task<FriendlyRoomMutationOutcome> MutateRoomAsync(string roomCode,
            Func<FriendlyRoomRecord, FriendlyRoomMutationPlan> mutator, CancellationToken cancellationToken);
    }

    /// <summary>
    /// Server-authoritative Live Mode Friendly Match room service.
    /// Both players configure custom sandbox teams (levels, constellations, artifacts) and see each other's team live,
    /// with Battle Lab Opening State overrides completely excluded.
    /// </summary>
    public sealed class FriendlyRoomService
    {
        private readonly IFriendlyRoomRepository _repository;
        private readonly ICharacterCatalogProvider _catalogProvider;
        private readonly ITokenIdentityValidator _identityValidator;
        private readonly IServerClock _clock;
        private readonly int _turnDurationSeconds;

        public FriendlyRoomService(IFriendlyRoomRepository repository, ICharacterCatalogProvider catalogProvider,
            ITokenIdentityValidator identityValidator, IServerClock clock,
            int turnDurationSeconds = MultiplayerConstants.DefaultTurnDurationSeconds)
        {
            _repository = repository ?? throw new ArgumentNullException(nameof(repository));
            _catalogProvider = catalogProvider ?? throw new ArgumentNullException(nameof(catalogProvider));
            _identityValidator = identityValidator ?? throw new ArgumentNullException(nameof(identityValidator));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _turnDurationSeconds = turnDurationSeconds > 0 ? turnDurationSeconds : MultiplayerConstants.DefaultTurnDurationSeconds;
        }

        public async Task<FriendlyRoomResult> CreateRoomAsync(string bearerToken, CreateFriendlyRoomRequest request,
            CancellationToken cancellationToken)
        {
            var auth = await AuthenticateAsync(bearerToken, cancellationToken).ConfigureAwait(false);
            if (!auth.Succeeded) return auth.Failure;

            var stage = MultiplayerConstants.NormalizeStageScene(request?.StageScene);
            if (stage == null)
                return FriendlyRoomResult.Failure("invalid_stage", "Unsupported Friendly Match stage.");
            var timerSeconds = MultiplayerConstants.NormalizeFriendlyTurnTimer(request?.TurnDurationSeconds, _turnDurationSeconds);
            if (!timerSeconds.HasValue)
                return FriendlyRoomResult.Failure("invalid_timer", "Unsupported Friendly Match turn timer (allowed: Unlimited, 60s, 30s).");

            ValidatedTeamLoadout hostValidated = null;
            FriendlyTeamConfigDto normalizedTeam = new FriendlyTeamConfigDto();
            if (request?.InitialTeam?.Fighters != null && request.InitialTeam.Fighters.Count > 0)
            {
                if (!TeamLoadoutValidator.TryValidateFriendlyTeam(request.InitialTeam, _catalogProvider,
                        out hostValidated, out normalizedTeam, out var teamError))
                    return FriendlyRoomResult.Failure("invalid_team", teamError);
            }

            var now = _clock.UtcNowUnixSeconds;
            var hostName = MultiplayerConstants.SanitizeDisplayName(request?.DisplayName, "Host");

            for (var attempt = 0; attempt < 8; attempt++)
            {
                var roomCode = GenerateRoomCode();
                var record = new FriendlyRoomRecord
                {
                    View = new FriendlyRoomView
                    {
                        SchemaVersion = 1,
                        RoomCode = roomCode,
                        Status = MultiplayerConstants.RoomStatusOpen,
                        StageScene = stage,
                        TurnDurationSeconds = timerSeconds.Value,
                        HostSubjectId = auth.Identity.SubjectId,
                        GuestSubjectId = null,
                        MemberUids = new List<string> { auth.Identity.SubjectId },
                        Host = new FriendlyRoomMemberView
                        {
                            SubjectId = auth.Identity.SubjectId,
                            DisplayName = hostName,
                            IsHost = true,
                            IsReady = false,
                            Team = normalizedTeam,
                            TeamCombatClass = hostValidated?.TeamCombatClass ?? 0,
                            UpdatedAtUnixSeconds = now
                        },
                        Guest = null,
                        Revision = 1,
                        CreatedAtUnixSeconds = now,
                        ExpiresAtUnixSeconds = now + MultiplayerConstants.FriendlyRoomTtlSeconds,
                        UpdatedAtUnixSeconds = now
                    },
                    HostValidatedTeam = hostValidated
                };

                if (await _repository.TryCreateRoomAsync(record, cancellationToken).ConfigureAwait(false))
                    return FriendlyRoomResult.Success(record.View);
            }

            return FriendlyRoomResult.Failure("room_allocation_failed", "Could not allocate a unique room code. Try again.");
        }

        public async Task<FriendlyRoomResult> GetRoomAsync(string bearerToken, string rawRoomCode,
            CancellationToken cancellationToken)
        {
            var auth = await AuthenticateAsync(bearerToken, cancellationToken).ConfigureAwait(false);
            if (!auth.Succeeded) return auth.Failure;

            var roomCode = MultiplayerConstants.NormalizeRoomCode(rawRoomCode);
            if (!MultiplayerConstants.IsValidRoomCode(roomCode))
                return FriendlyRoomResult.Failure("invalid_room_code", "Room code must be 6 valid characters.");

            var room = await _repository.GetRoomAsync(roomCode, cancellationToken).ConfigureAwait(false);
            if (room?.View == null)
                return FriendlyRoomResult.Failure("room_not_found", "Friendly Match room was not found.");
            if (!IsMember(room.View, auth.Identity.SubjectId))
                return FriendlyRoomResult.Failure("forbidden", "This account is not a member of the room.");

            return FriendlyRoomResult.Success(room.View);
        }

        public async Task<FriendlyRoomResult> JoinRoomAsync(string bearerToken, string rawRoomCode,
            JoinFriendlyRoomRequest request, CancellationToken cancellationToken)
        {
            var auth = await AuthenticateAsync(bearerToken, cancellationToken).ConfigureAwait(false);
            if (!auth.Succeeded) return auth.Failure;

            var roomCode = MultiplayerConstants.NormalizeRoomCode(rawRoomCode);
            if (!MultiplayerConstants.IsValidRoomCode(roomCode))
                return FriendlyRoomResult.Failure("invalid_room_code", "Room code must be 6 valid characters.");

            ValidatedTeamLoadout guestValidated = null;
            FriendlyTeamConfigDto normalizedTeam = new FriendlyTeamConfigDto();
            if (request?.InitialTeam?.Fighters != null && request.InitialTeam.Fighters.Count > 0)
            {
                if (!TeamLoadoutValidator.TryValidateFriendlyTeam(request.InitialTeam, _catalogProvider,
                        out guestValidated, out normalizedTeam, out var teamError))
                    return FriendlyRoomResult.Failure("invalid_team", teamError);
            }

            var now = _clock.UtcNowUnixSeconds;
            var guestName = MultiplayerConstants.SanitizeDisplayName(request?.DisplayName, "Guest");

            var outcome = await _repository.MutateRoomAsync(roomCode, existing =>
            {
                if (existing?.View == null)
                    return FriendlyRoomMutationPlan.Fail("room_not_found", "Friendly Match room was not found.");
                var view = existing.View;
                if (view.Status == MultiplayerConstants.RoomStatusClosed || view.ExpiresAtUnixSeconds <= now)
                    return FriendlyRoomMutationPlan.Fail("room_closed", "This Friendly Match room has closed or expired.", view.Revision);
                if (string.Equals(view.HostSubjectId, auth.Identity.SubjectId, StringComparison.Ordinal))
                    return FriendlyRoomMutationPlan.Ok(existing);
                if (string.Equals(view.GuestSubjectId, auth.Identity.SubjectId, StringComparison.Ordinal))
                    return FriendlyRoomMutationPlan.Ok(existing);
                if (!string.IsNullOrEmpty(view.GuestSubjectId))
                    return FriendlyRoomMutationPlan.Fail("room_full", "This Friendly Match room already has two players.", view.Revision);
                if (view.Status != MultiplayerConstants.RoomStatusOpen)
                    return FriendlyRoomMutationPlan.Fail("room_in_battle", "This room is currently in battle.", view.Revision);

                view.GuestSubjectId = auth.Identity.SubjectId;
                view.MemberUids = new List<string> { view.HostSubjectId, view.GuestSubjectId };
                view.Guest = new FriendlyRoomMemberView
                {
                    SubjectId = auth.Identity.SubjectId,
                    DisplayName = guestName,
                    IsHost = false,
                    IsReady = false,
                    Team = normalizedTeam,
                    TeamCombatClass = guestValidated?.TeamCombatClass ?? 0,
                    UpdatedAtUnixSeconds = now
                };
                existing.GuestValidatedTeam = guestValidated;
                view.Revision++;
                view.UpdatedAtUnixSeconds = now;
                view.ExpiresAtUnixSeconds = now + MultiplayerConstants.FriendlyRoomTtlSeconds;
                return FriendlyRoomMutationPlan.Ok(existing);
            }, cancellationToken).ConfigureAwait(false);

            return ToResult(outcome, auth.Identity.SubjectId);
        }

        public async Task<FriendlyRoomResult> UpdateTeamAsync(string bearerToken, string rawRoomCode,
            UpdateFriendlyTeamRequest request, CancellationToken cancellationToken)
        {
            var auth = await AuthenticateAsync(bearerToken, cancellationToken).ConfigureAwait(false);
            if (!auth.Succeeded) return auth.Failure;

            var roomCode = MultiplayerConstants.NormalizeRoomCode(rawRoomCode);
            if (!MultiplayerConstants.IsValidRoomCode(roomCode))
                return FriendlyRoomResult.Failure("invalid_room_code", "Room code must be 6 valid characters.");
            if (request == null)
                return FriendlyRoomResult.Failure("invalid_request", "A team update payload is required.");

            ValidatedTeamLoadout validatedTeam = null;
            FriendlyTeamConfigDto normalizedTeam = null;
            if (request.Team != null && request.Team.Fighters != null && request.Team.Fighters.Count > 0)
            {
                if (!TeamLoadoutValidator.TryValidateFriendlyTeam(request.Team, _catalogProvider,
                        out validatedTeam, out normalizedTeam, out var teamError))
                    return FriendlyRoomResult.Failure("invalid_team", teamError);
            }
            else if (request.Ready)
            {
                // Ready can toggle using the member's already-configured team; validated inside mutation below.
            }

            var now = _clock.UtcNowUnixSeconds;

            var outcome = await _repository.MutateRoomAsync(roomCode, existing =>
            {
                if (existing?.View == null)
                    return FriendlyRoomMutationPlan.Fail("room_not_found", "Friendly Match room was not found.");
                var view = existing.View;
                if (view.Status == MultiplayerConstants.RoomStatusClosed || view.ExpiresAtUnixSeconds <= now)
                    return FriendlyRoomMutationPlan.Fail("room_closed", "This Friendly Match room has closed or expired.", view.Revision);
                if (view.Status != MultiplayerConstants.RoomStatusOpen)
                    return FriendlyRoomMutationPlan.Fail("room_in_battle", "Cannot edit teams while a battle is active.", view.Revision);

                var isHost = string.Equals(view.HostSubjectId, auth.Identity.SubjectId, StringComparison.Ordinal);
                var isGuest = string.Equals(view.GuestSubjectId, auth.Identity.SubjectId, StringComparison.Ordinal);
                if (!isHost && !isGuest)
                    return FriendlyRoomMutationPlan.Fail("forbidden", "This account is not a member of the room.", view.Revision);

                var member = isHost ? view.Host : view.Guest;
                if (validatedTeam != null)
                {
                    member.Team = normalizedTeam;
                    member.TeamCombatClass = validatedTeam.TeamCombatClass;
                    if (isHost) existing.HostValidatedTeam = validatedTeam;
                    else existing.GuestValidatedTeam = validatedTeam;
                }

                var currentValidated = isHost ? existing.HostValidatedTeam : existing.GuestValidatedTeam;
                if (request.Ready && (currentValidated == null || currentValidated.Fighters.Count == 0))
                    return FriendlyRoomMutationPlan.Fail("team_required", "Configure at least 1 active fighter before marking Ready.", view.Revision);

                member.IsReady = request.Ready;
                member.UpdatedAtUnixSeconds = now;
                view.Revision++;
                view.UpdatedAtUnixSeconds = now;
                view.ExpiresAtUnixSeconds = now + MultiplayerConstants.FriendlyRoomTtlSeconds;

                BattleMatchCreationRecord launchMatch = null;
                if (view.Host != null && view.Guest != null && view.Host.IsReady && view.Guest.IsReady &&
                    existing.HostValidatedTeam != null && existing.GuestValidatedTeam != null)
                {
                    var matchId = "frd_" + Guid.NewGuid().ToString("N");
                    launchMatch = TeamLoadoutValidator.CreateAuthoritativeMatch(
                        matchId,
                        MultiplayerConstants.MatchModeFriendly,
                        view.StageScene,
                        view.HostSubjectId,
                        view.Host.DisplayName,
                        existing.HostValidatedTeam,
                        view.GuestSubjectId,
                        view.Guest.DisplayName,
                        existing.GuestValidatedTeam,
                        now,
                        view.TurnDurationSeconds,
                        friendlyRoomCode: view.RoomCode);
                    view.Status = MultiplayerConstants.RoomStatusInBattle;
                    view.ActiveMatchId = matchId;
                }

                return FriendlyRoomMutationPlan.Ok(existing, launchMatch);
            }, cancellationToken).ConfigureAwait(false);

            return ToResult(outcome, auth.Identity.SubjectId);
        }

        public async Task<FriendlyRoomResult> UpdateSettingsAsync(string bearerToken, string rawRoomCode,
            UpdateFriendlyRoomSettingsRequest request, CancellationToken cancellationToken)
        {
            var auth = await AuthenticateAsync(bearerToken, cancellationToken).ConfigureAwait(false);
            if (!auth.Succeeded) return auth.Failure;

            var roomCode = MultiplayerConstants.NormalizeRoomCode(rawRoomCode);
            if (!MultiplayerConstants.IsValidRoomCode(roomCode))
                return FriendlyRoomResult.Failure("invalid_room_code", "Room code must be 6 valid characters.");
            var stage = string.IsNullOrWhiteSpace(request?.StageScene)
                ? null
                : MultiplayerConstants.NormalizeStageScene(request.StageScene);
            if (!string.IsNullOrWhiteSpace(request?.StageScene) && stage == null)
                return FriendlyRoomResult.Failure("invalid_stage", "Unsupported Friendly Match stage.");
            int? requestedTimer = null;
            if (request?.TurnDurationSeconds.HasValue == true)
            {
                requestedTimer = MultiplayerConstants.NormalizeFriendlyTurnTimer(request.TurnDurationSeconds);
                if (!requestedTimer.HasValue)
                    return FriendlyRoomResult.Failure("invalid_timer", "Unsupported Friendly Match turn timer (allowed: Unlimited, 60s, 30s).");
            }

            var now = _clock.UtcNowUnixSeconds;
            var outcome = await _repository.MutateRoomAsync(roomCode, existing =>
            {
                if (existing?.View == null)
                    return FriendlyRoomMutationPlan.Fail("room_not_found", "Friendly Match room was not found.");
                var view = existing.View;
                if (view.Status != MultiplayerConstants.RoomStatusOpen || view.ExpiresAtUnixSeconds <= now)
                    return FriendlyRoomMutationPlan.Fail("room_unavailable", "Room settings can only be changed while Open.", view.Revision);
                if (!string.Equals(view.HostSubjectId, auth.Identity.SubjectId, StringComparison.Ordinal))
                    return FriendlyRoomMutationPlan.Fail("forbidden", "Only the room host can change match settings.", view.Revision);

                if (stage != null) view.StageScene = stage;
                if (requestedTimer.HasValue) view.TurnDurationSeconds = requestedTimer.Value;
                if (view.Host != null) view.Host.IsReady = false;
                if (view.Guest != null) view.Guest.IsReady = false;
                view.Revision++;
                view.UpdatedAtUnixSeconds = now;
                return FriendlyRoomMutationPlan.Ok(existing);
            }, cancellationToken).ConfigureAwait(false);

            return ToResult(outcome, auth.Identity.SubjectId);
        }

        public async Task<FriendlyRoomResult> LeaveRoomAsync(string bearerToken, string rawRoomCode,
            CancellationToken cancellationToken)
        {
            var auth = await AuthenticateAsync(bearerToken, cancellationToken).ConfigureAwait(false);
            if (!auth.Succeeded) return auth.Failure;

            var roomCode = MultiplayerConstants.NormalizeRoomCode(rawRoomCode);
            if (!MultiplayerConstants.IsValidRoomCode(roomCode))
                return FriendlyRoomResult.Failure("invalid_room_code", "Room code must be 6 valid characters.");

            var now = _clock.UtcNowUnixSeconds;
            var outcome = await _repository.MutateRoomAsync(roomCode, existing =>
            {
                if (existing?.View == null)
                    return FriendlyRoomMutationPlan.Fail("room_not_found", "Friendly Match room was not found.");
                var view = existing.View;
                if (!IsMember(view, auth.Identity.SubjectId))
                    return FriendlyRoomMutationPlan.Fail("forbidden", "This account is not a member of the room.", view.Revision);
                if (view.Status == MultiplayerConstants.RoomStatusInBattle)
                    return FriendlyRoomMutationPlan.Fail("room_in_battle", "Surrender the active battle before leaving the room.", view.Revision);

                if (string.Equals(view.HostSubjectId, auth.Identity.SubjectId, StringComparison.Ordinal))
                {
                    view.Status = MultiplayerConstants.RoomStatusClosed;
                    view.ActiveMatchId = null;
                    if (view.Host != null) view.Host.IsReady = false;
                    if (view.Guest != null) view.Guest.IsReady = false;
                }
                else
                {
                    view.GuestSubjectId = null;
                    view.Guest = null;
                    existing.GuestValidatedTeam = null;
                    view.MemberUids = new List<string> { view.HostSubjectId };
                    if (view.Host != null) view.Host.IsReady = false;
                }

                view.Revision++;
                view.UpdatedAtUnixSeconds = now;
                return FriendlyRoomMutationPlan.Ok(existing);
            }, cancellationToken).ConfigureAwait(false);

            return ToResult(outcome, auth.Identity.SubjectId);
        }

        private static FriendlyRoomResult ToResult(FriendlyRoomMutationOutcome outcome, string callerSubjectId)
        {
            if (outcome == null || !outcome.Succeeded)
                return FriendlyRoomResult.Failure(outcome?.ErrorCode ?? "room_error",
                    outcome?.ErrorMessage ?? "Room update failed.", outcome?.CurrentRevision ?? 0);

            var initialView = outcome.CreatedMatch == null
                ? null
                : string.Equals(outcome.CreatedMatch.PlayerSubjectId, callerSubjectId, StringComparison.Ordinal)
                    ? outcome.CreatedMatch.PlayerView
                    : outcome.CreatedMatch.OpponentView;

            return FriendlyRoomResult.Success(outcome.Room, initialView);
        }

        private static bool IsMember(FriendlyRoomView view, string subjectId)
        {
            return string.Equals(view.HostSubjectId, subjectId, StringComparison.Ordinal) ||
                   string.Equals(view.GuestSubjectId, subjectId, StringComparison.Ordinal);
        }

        private static string GenerateRoomCode()
        {
            var chars = new char[MultiplayerConstants.RoomCodeLength];
            var buffer = new byte[MultiplayerConstants.RoomCodeLength];
            using (var rng = RandomNumberGenerator.Create())
                rng.GetBytes(buffer);
            var alphabet = MultiplayerConstants.RoomCodeAlphabet;
            for (var i = 0; i < chars.Length; i++)
                chars[i] = alphabet[buffer[i] % alphabet.Length];
            return new string(chars);
        }

        private async Task<(bool Succeeded, VerifiedIdentity Identity, FriendlyRoomResult Failure)> AuthenticateAsync(
            string bearerToken, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(bearerToken))
                return (false, null, FriendlyRoomResult.Failure("unauthenticated", "A verified account identity is required."));
            var identity = await _identityValidator.ValidateAsync(bearerToken, cancellationToken).ConfigureAwait(false);
            if (identity == null || string.IsNullOrWhiteSpace(identity.SubjectId)
                || identity.ExpiresAtUnixSeconds <= _clock.UtcNowUnixSeconds)
                return (false, null, FriendlyRoomResult.Failure("unauthenticated", "The supplied identity token is invalid or expired."));
            return (true, identity, null);
        }
    }
}
