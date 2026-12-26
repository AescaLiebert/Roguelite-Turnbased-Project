using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FightingAllstar.Contracts.Multiplayer;
using FightingAllstar.Contracts.Security;

namespace FightingAllstar.Server.Application.Multiplayer
{
    /// <summary>Authoritative server profile bootstrap, read, and real-inventory PvP formation management.</summary>
    public sealed class PlayerProfileService
    {
        private readonly IPlayerProfileRepository _profileRepository;
        private readonly ICharacterCatalogProvider _catalogProvider;
        private readonly ITokenIdentityValidator _identityValidator;
        private readonly IServerClock _clock;

        public PlayerProfileService(IPlayerProfileRepository profileRepository, ICharacterCatalogProvider catalogProvider,
            ITokenIdentityValidator identityValidator, IServerClock clock)
        {
            _profileRepository = profileRepository ?? throw new ArgumentNullException(nameof(profileRepository));
            _catalogProvider = catalogProvider ?? throw new ArgumentNullException(nameof(catalogProvider));
            _identityValidator = identityValidator ?? throw new ArgumentNullException(nameof(identityValidator));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        }

        public async Task<ProfileResult> BootstrapAsync(string bearerToken, BootstrapProfileRequest request,
            CancellationToken cancellationToken)
        {
            var auth = await AuthenticateAsync(bearerToken, cancellationToken).ConfigureAwait(false);
            if (!auth.Succeeded) return auth.Failure;

            var starters = _catalogProvider.GetStarterDefinitions(4);
            var displayName = MultiplayerConstants.SanitizeDisplayName(request?.DisplayName, "Player");
            var profile = await _profileRepository.BootstrapOrReadProfileAsync(
                auth.Identity.SubjectId,
                displayName,
                auth.Identity.Provider,
                starters,
                _clock.UtcNowUnixSeconds,
                cancellationToken).ConfigureAwait(false);

            if (profile == null)
                return ProfileResult.Failure("profile_bootstrap_failed", "Could not initialize player profile.");

            return ProfileResult.Success(profile.ToView());
        }

        public async Task<ProfileResult> GetProfileAsync(string bearerToken, CancellationToken cancellationToken)
        {
            var auth = await AuthenticateAsync(bearerToken, cancellationToken).ConfigureAwait(false);
            if (!auth.Succeeded) return auth.Failure;

            var profile = await _profileRepository.ReadProfileAsync(auth.Identity.SubjectId, cancellationToken).ConfigureAwait(false);
            if (profile == null)
                return ProfileResult.Failure("profile_not_found", "No server player profile exists yet. Call /v1/profile/bootstrap first.");

            return ProfileResult.Success(profile.ToView());
        }

        public async Task<ProfileResult> SavePvpFormationAsync(string bearerToken, SavePvpFormationRequest request,
            CancellationToken cancellationToken)
        {
            var auth = await AuthenticateAsync(bearerToken, cancellationToken).ConfigureAwait(false);
            if (!auth.Succeeded) return auth.Failure;
            if (request == null || request.FormationInstanceIds == null || !request.FormationInstanceIds.Any(id => !string.IsNullOrWhiteSpace(id)))
                return ProfileResult.Failure("invalid_team", "Provide 1 to 4 owned fighter instance IDs for your PvP formation.");

            var existing = await _profileRepository.ReadProfileAsync(auth.Identity.SubjectId, cancellationToken).ConfigureAwait(false);
            if (existing == null)
                return ProfileResult.Failure("profile_not_found", "No server player profile exists yet. Call /v1/profile/bootstrap first.");

            if (!TeamLoadoutValidator.TryValidateOwnedTeam(existing, request.FormationInstanceIds, _catalogProvider,
                    out _, out var error))
                return ProfileResult.Failure("invalid_team", error, existing.ProfileRevision);

            var cleanFormation = request.FormationInstanceIds
                .Take(4)
                .Select(id => string.IsNullOrWhiteSpace(id) ? string.Empty : id.Trim())
                .ToList();
            var displayName = string.IsNullOrWhiteSpace(request.DisplayName)
                ? null
                : MultiplayerConstants.SanitizeDisplayName(request.DisplayName, existing.DisplayName);

            var updated = await _profileRepository.SavePvpFormationAsync(
                auth.Identity.SubjectId,
                cleanFormation,
                displayName,
                _clock.UtcNowUnixSeconds,
                cancellationToken).ConfigureAwait(false);

            if (updated == null)
                return ProfileResult.Failure("profile_not_found", "Player profile was not found.");

            return ProfileResult.Success(updated.ToView());
        }

        private async Task<(bool Succeeded, VerifiedIdentity Identity, ProfileResult Failure)> AuthenticateAsync(
            string bearerToken, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(bearerToken))
                return (false, null, ProfileResult.Failure("unauthenticated", "A verified account identity is required."));
            var identity = await _identityValidator.ValidateAsync(bearerToken, cancellationToken).ConfigureAwait(false);
            if (identity == null || string.IsNullOrWhiteSpace(identity.SubjectId)
                || identity.ExpiresAtUnixSeconds <= _clock.UtcNowUnixSeconds)
                return (false, null, ProfileResult.Failure("unauthenticated", "The supplied identity token is invalid or expired."));
            return (true, identity, null);
        }
    }
}
