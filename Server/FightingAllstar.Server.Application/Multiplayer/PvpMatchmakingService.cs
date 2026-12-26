using System;
using System.Threading;
using System.Threading.Tasks;
using FightingAllstar.Contracts.Multiplayer;
using FightingAllstar.Contracts.Security;
using FightingAllstar.Server.Application.Battle;

namespace FightingAllstar.Server.Application.Multiplayer
{
    /// <summary>Server-internal queued PvP ticket holding the validated real-inventory loadout for atomic pairing.</summary>
    public sealed class PvpQueuedTicketRecord
    {
        public MatchmakingTicketView Ticket;
        public ValidatedTeamLoadout ValidatedTeam;
    }

    public sealed class PvpQueueJoinOutcome
    {
        public MatchmakingTicketView CallerTicket;
        public BattleMatchCreationRecord CreatedMatch;
    }

    public interface IPvpMatchmakingRepository
    {
        Task<PvpQueueJoinOutcome> JoinOrMatchAsync(PvpQueuedTicketRecord candidate, long nowUnixSeconds,
            Func<PvpQueuedTicketRecord, PvpQueuedTicketRecord, BattleMatchCreationRecord> matchFactory,
            CancellationToken cancellationToken);

        Task<MatchmakingTicketView> HeartbeatAsync(string subjectId, long nowUnixSeconds, long newExpiresAtUnixSeconds,
            CancellationToken cancellationToken);

        Task<MatchmakingTicketView> LeaveQueueAsync(string subjectId, long nowUnixSeconds,
            CancellationToken cancellationToken);

        Task<MatchmakingTicketView> GetTicketAsync(string subjectId, CancellationToken cancellationToken);
    }

    /// <summary>Server-authoritative PvP matchmaking backed by each player's verified real inventory.</summary>
    public sealed class PvpMatchmakingService
    {
        private readonly IPvpMatchmakingRepository _matchmakingRepository;
        private readonly IPlayerProfileRepository _profileRepository;
        private readonly ICharacterCatalogProvider _catalogProvider;
        private readonly ITokenIdentityValidator _identityValidator;
        private readonly IServerClock _clock;
        private readonly int _turnDurationSeconds;

        public PvpMatchmakingService(IPvpMatchmakingRepository matchmakingRepository,
            IPlayerProfileRepository profileRepository, ICharacterCatalogProvider catalogProvider,
            ITokenIdentityValidator identityValidator, IServerClock clock,
            int turnDurationSeconds = MultiplayerConstants.DefaultTurnDurationSeconds)
        {
            _matchmakingRepository = matchmakingRepository ?? throw new ArgumentNullException(nameof(matchmakingRepository));
            _profileRepository = profileRepository ?? throw new ArgumentNullException(nameof(profileRepository));
            _catalogProvider = catalogProvider ?? throw new ArgumentNullException(nameof(catalogProvider));
            _identityValidator = identityValidator ?? throw new ArgumentNullException(nameof(identityValidator));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _turnDurationSeconds = turnDurationSeconds > 0 ? turnDurationSeconds : MultiplayerConstants.DefaultTurnDurationSeconds;
        }

        public async Task<MatchmakingResult> JoinQueueAsync(string bearerToken, JoinPvpQueueRequest request,
            CancellationToken cancellationToken)
        {
            var auth = await AuthenticateAsync(bearerToken, cancellationToken).ConfigureAwait(false);
            if (!auth.Succeeded) return auth.Failure;

            var stage = MultiplayerConstants.NormalizeStageScene(request?.StagePreference);
            if (stage == null)
                return MatchmakingResult.Failure("invalid_stage", "Unsupported battle stage requested.");

            var profile = await _profileRepository.ReadProfileAsync(auth.Identity.SubjectId, cancellationToken).ConfigureAwait(false);
            if (profile == null)
                return MatchmakingResult.Failure("profile_not_found", "No server player profile was found for this account.");

            if (!TeamLoadoutValidator.TryValidateOwnedTeam(profile, request?.FormationInstanceIds, _catalogProvider,
                    out var validatedTeam, out var teamError))
                return MatchmakingResult.Failure("invalid_team", teamError);

            var now = _clock.UtcNowUnixSeconds;
            var displayName = MultiplayerConstants.SanitizeDisplayName(
                string.IsNullOrWhiteSpace(request?.DisplayName) ? profile.DisplayName : request.DisplayName);

            var candidate = new PvpQueuedTicketRecord
            {
                Ticket = new MatchmakingTicketView
                {
                    SchemaVersion = 1,
                    TicketId = "pvp_" + Guid.NewGuid().ToString("N"),
                    SubjectId = auth.Identity.SubjectId,
                    DisplayName = displayName,
                    Mode = MultiplayerConstants.MatchModePvp,
                    Status = MultiplayerConstants.TicketStatusSearching,
                    TeamCombatClass = validatedTeam.TeamCombatClass,
                    PlayerRating = profile.PvpStats != null && profile.PvpStats.Rating >= PvpStatsView.MinimumRating
                        ? profile.PvpStats.Rating
                        : PvpStatsView.DefaultRating,
                    StageScene = stage,
                    QueuedAtUnixSeconds = now,
                    HeartbeatAtUnixSeconds = now,
                    ExpiresAtUnixSeconds = now + MultiplayerConstants.QueueHeartbeatTtlSeconds,
                    UpdatedAtUnixSeconds = now
                },
                ValidatedTeam = validatedTeam
            };

            var outcome = await _matchmakingRepository.JoinOrMatchAsync(candidate, now, (waiting, incoming) =>
            {
                var matchId = "pvp_" + Guid.NewGuid().ToString("N");
                var selectedStage = MultiplayerConstants.NormalizeStageScene(waiting.Ticket.StageScene)
                    ?? MultiplayerConstants.NormalizeStageScene(incoming.Ticket.StageScene)
                    ?? MultiplayerConstants.DefaultStageScene;
                return TeamLoadoutValidator.CreateAuthoritativeMatch(
                    matchId,
                    MultiplayerConstants.MatchModePvp,
                    selectedStage,
                    waiting.Ticket.SubjectId,
                    waiting.Ticket.DisplayName,
                    waiting.ValidatedTeam,
                    incoming.Ticket.SubjectId,
                    incoming.Ticket.DisplayName,
                    incoming.ValidatedTeam,
                    now,
                    _turnDurationSeconds);
            }, cancellationToken).ConfigureAwait(false);

            if (outcome?.CallerTicket == null)
                return MatchmakingResult.Failure("queue_failed", "Could not enter PvP matchmaking.");

            var initialView = outcome.CreatedMatch == null
                ? null
                : string.Equals(outcome.CreatedMatch.PlayerSubjectId, auth.Identity.SubjectId, StringComparison.Ordinal)
                    ? outcome.CreatedMatch.PlayerView
                    : outcome.CreatedMatch.OpponentView;

            return MatchmakingResult.Success(outcome.CallerTicket, initialView);
        }

        public async Task<MatchmakingResult> HeartbeatAsync(string bearerToken, CancellationToken cancellationToken)
        {
            var auth = await AuthenticateAsync(bearerToken, cancellationToken).ConfigureAwait(false);
            if (!auth.Succeeded) return auth.Failure;

            var now = _clock.UtcNowUnixSeconds;
            var ticket = await _matchmakingRepository.HeartbeatAsync(auth.Identity.SubjectId, now,
                now + MultiplayerConstants.QueueHeartbeatTtlSeconds, cancellationToken).ConfigureAwait(false);
            if (ticket == null)
                return MatchmakingResult.Failure("ticket_not_found", "No active matchmaking ticket found.");
            return MatchmakingResult.Success(ticket);
        }

        public async Task<MatchmakingResult> LeaveQueueAsync(string bearerToken, CancellationToken cancellationToken)
        {
            var auth = await AuthenticateAsync(bearerToken, cancellationToken).ConfigureAwait(false);
            if (!auth.Succeeded) return auth.Failure;

            var ticket = await _matchmakingRepository.LeaveQueueAsync(auth.Identity.SubjectId, _clock.UtcNowUnixSeconds,
                cancellationToken).ConfigureAwait(false);
            if (ticket == null)
                return MatchmakingResult.Failure("ticket_not_found", "No matchmaking ticket found to cancel.");
            return MatchmakingResult.Success(ticket);
        }

        public async Task<MatchmakingResult> GetTicketAsync(string bearerToken, CancellationToken cancellationToken)
        {
            var auth = await AuthenticateAsync(bearerToken, cancellationToken).ConfigureAwait(false);
            if (!auth.Succeeded) return auth.Failure;

            var ticket = await _matchmakingRepository.GetTicketAsync(auth.Identity.SubjectId, cancellationToken).ConfigureAwait(false);
            if (ticket == null)
                return MatchmakingResult.Failure("ticket_not_found", "No matchmaking ticket found.");
            return MatchmakingResult.Success(ticket);
        }

        private async Task<(bool Succeeded, VerifiedIdentity Identity, MatchmakingResult Failure)> AuthenticateAsync(
            string bearerToken, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(bearerToken))
                return (false, null, MatchmakingResult.Failure("unauthenticated", "A verified account identity is required."));
            var identity = await _identityValidator.ValidateAsync(bearerToken, cancellationToken).ConfigureAwait(false);
            if (identity == null || string.IsNullOrWhiteSpace(identity.SubjectId)
                || identity.ExpiresAtUnixSeconds <= _clock.UtcNowUnixSeconds)
                return (false, null, MatchmakingResult.Failure("unauthenticated", "The supplied identity token is invalid or expired."));
            return (true, identity, null);
        }
    }
}
