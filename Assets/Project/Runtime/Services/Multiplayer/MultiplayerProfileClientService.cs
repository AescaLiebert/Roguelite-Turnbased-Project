using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FightingAllstar.Contracts.Multiplayer;

namespace FightingAllstar.Services.Multiplayer
{
    /// <summary>Client cache and sync facade for server-authoritative profiles/{uid} and PvP Elo stats.</summary>
    public sealed class MultiplayerProfileClientService
    {
        private readonly MultiplayerApiClient _api;
        private readonly IMultiplayerAuthProvider _auth;

        public PlayerProfileView CurrentProfile { get; private set; }
        public bool IsLoading { get; private set; }
        public string LastError { get; private set; }

        public event Action<PlayerProfileView> ProfileUpdated;

        public MultiplayerProfileClientService(MultiplayerApiClient api, IMultiplayerAuthProvider auth)
        {
            _api = api ?? throw new ArgumentNullException(nameof(api));
            _auth = auth ?? throw new ArgumentNullException(nameof(auth));
            _auth.AuthStateChanged += ClearCache;
        }

        public void ClearCache()
        {
            CurrentProfile = null;
            LastError = null;
            ProfileUpdated?.Invoke(null);
        }

        public async Task<ProfileResult> BootstrapAsync(bool forceRefresh = false, CancellationToken ct = default)
        {
            if (!forceRefresh && CurrentProfile != null &&
                string.Equals(CurrentProfile.SubjectId, _auth.SubjectId, StringComparison.Ordinal))
            {
                return ProfileResult.Success(CurrentProfile);
            }

            IsLoading = true;
            try
            {
                var result = await _api.BootstrapProfileAsync(new BootstrapProfileRequest
                {
                    DisplayName = _auth.DisplayName
                }, ct);

                if (result != null && result.Succeeded && result.Profile != null)
                {
                    CurrentProfile = result.Profile;
                    LastError = null;
                    ProfileUpdated?.Invoke(CurrentProfile);
                }
                else
                {
                    LastError = result?.Error?.Message ?? "Failed to sync server profile.";
                }
                return result ?? ProfileResult.Failure("network_error", "Empty response from profile bootstrap.");
            }
            finally
            {
                IsLoading = false;
            }
        }

        public async Task<ProfileResult> RefreshAsync(CancellationToken ct = default)
        {
            IsLoading = true;
            try
            {
                var result = await _api.GetProfileAsync(ct);
                if (result != null && result.Succeeded && result.Profile != null)
                {
                    CurrentProfile = result.Profile;
                    LastError = null;
                    ProfileUpdated?.Invoke(CurrentProfile);
                }
                else if (result?.Error?.Code == "profile_not_found")
                {
                    return await BootstrapAsync(forceRefresh: true, ct);
                }
                else
                {
                    LastError = result?.Error?.Message ?? "Failed to refresh server profile.";
                }
                return result ?? ProfileResult.Failure("network_error", "Empty response from profile fetch.");
            }
            finally
            {
                IsLoading = false;
            }
        }

        public async Task<ProfileResult> SavePvpFormationAsync(List<string> formationInstanceIds,
            string displayName = null, CancellationToken ct = default)
        {
            IsLoading = true;
            try
            {
                var result = await _api.SavePvpFormationAsync(new SavePvpFormationRequest
                {
                    FormationInstanceIds = formationInstanceIds ?? new List<string>(),
                    DisplayName = displayName
                }, ct);

                if (result != null && result.Succeeded && result.Profile != null)
                {
                    CurrentProfile = result.Profile;
                    LastError = null;
                    ProfileUpdated?.Invoke(CurrentProfile);
                }
                else
                {
                    LastError = result?.Error?.Message ?? "Failed to save PvP formation.";
                }
                return result ?? ProfileResult.Failure("network_error", "Empty response while saving PvP formation.");
            }
            finally
            {
                IsLoading = false;
            }
        }

        public static string GetRankTierName(int rating)
        {
            if (rating >= 2100) return "Grandmaster";
            if (rating >= 1800) return "Master";
            if (rating >= 1500) return "Platinum";
            if (rating >= 1300) return "Gold";
            if (rating >= 1100) return "Silver";
            return "Bronze";
        }

        public static string FormatRankSummary(PvpStatsView stats)
        {
            if (stats == null) return "Unranked · 1,000 Elo";
            var rating = stats.Rating < PvpStatsView.MinimumRating ? PvpStatsView.DefaultRating : stats.Rating;
            var tier = GetRankTierName(rating);
            return $"{tier} · {rating:N0} Elo · {stats.Wins}W-{stats.Losses}L" +
                   (stats.Draws > 0 ? $"-{stats.Draws}D" : string.Empty);
        }
    }
}
