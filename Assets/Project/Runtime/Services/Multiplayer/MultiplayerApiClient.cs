using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FightingAllstar.Contracts.Multiplayer;
using FightingAllstar.Contracts.Protocol;
using FightingAllstar.Core.Content;
using UnityEngine;
using UnityEngine.Networking;

namespace FightingAllstar.Services.Multiplayer
{
    /// <summary>Stateless HTTPS client targeting FightingAllstar.Server.Api on Cloud Run with Firebase Bearer auth.</summary>
    public sealed class MultiplayerApiClient
    {
        private readonly MultiplayerEndpointConfig _config;
        private readonly IMultiplayerAuthProvider _auth;

        public MultiplayerApiClient(MultiplayerEndpointConfig config, IMultiplayerAuthProvider auth)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _auth = auth ?? throw new ArgumentNullException(nameof(auth));
        }

        // --- Authoritative Server Profile & PvP Rating ---

        public Task<ProfileResult> BootstrapProfileAsync(BootstrapProfileRequest request, CancellationToken ct = default) =>
            SendAsync("POST", "/v1/profile/bootstrap", request ?? new BootstrapProfileRequest(),
                (code, msg) => ProfileResult.Failure(code, msg), ct);

        public Task<ProfileResult> GetProfileAsync(CancellationToken ct = default) =>
            SendAsync<object, ProfileResult>("GET", "/v1/profile", null,
                (code, msg) => ProfileResult.Failure(code, msg), ct);

        public Task<ProfileResult> SavePvpFormationAsync(SavePvpFormationRequest request, CancellationToken ct = default) =>
            SendAsync("PUT", "/v1/profile/pvp-formation", request ?? new SavePvpFormationRequest(),
                (code, msg) => ProfileResult.Failure(code, msg), ct);

        // --- PvP Matchmaking ---

        public Task<MatchmakingResult> JoinPvpQueueAsync(JoinPvpQueueRequest request, CancellationToken ct = default) =>
            SendAsync("POST", "/v1/pvp/queue/join", request ?? new JoinPvpQueueRequest(),
                MatchmakingResult.Failure, ct);

        public Task<MatchmakingResult> HeartbeatPvpQueueAsync(CancellationToken ct = default) =>
            SendAsync<object, MatchmakingResult>("POST", "/v1/pvp/queue/heartbeat", null,
                MatchmakingResult.Failure, ct);

        public Task<MatchmakingResult> LeavePvpQueueAsync(CancellationToken ct = default) =>
            SendAsync<object, MatchmakingResult>("POST", "/v1/pvp/queue/leave", null,
                MatchmakingResult.Failure, ct);

        public Task<MatchmakingResult> GetPvpTicketAsync(CancellationToken ct = default) =>
            SendAsync<object, MatchmakingResult>("GET", "/v1/pvp/queue/ticket", null,
                MatchmakingResult.Failure, ct);

        // --- Live Mode Friendly Match Rooms ---

        public Task<FriendlyRoomResult> CreateFriendlyRoomAsync(CreateFriendlyRoomRequest request, CancellationToken ct = default) =>
            SendAsync("POST", "/v1/friendly/rooms", request ?? new CreateFriendlyRoomRequest(),
                (code, msg) => FriendlyRoomResult.Failure(code, msg), ct);

        public Task<FriendlyRoomResult> GetFriendlyRoomAsync(string roomCode, CancellationToken ct = default) =>
            SendAsync<object, FriendlyRoomResult>("GET", "/v1/friendly/rooms/" + Uri.EscapeDataString(roomCode ?? string.Empty),
                null, (code, msg) => FriendlyRoomResult.Failure(code, msg), ct);

        public Task<FriendlyRoomResult> JoinFriendlyRoomAsync(string roomCode, JoinFriendlyRoomRequest request, CancellationToken ct = default) =>
            SendAsync("POST", "/v1/friendly/rooms/" + Uri.EscapeDataString(roomCode ?? string.Empty) + "/join",
                request ?? new JoinFriendlyRoomRequest(), (code, msg) => FriendlyRoomResult.Failure(code, msg), ct);

        public Task<FriendlyRoomResult> UpdateFriendlyTeamAsync(string roomCode, UpdateFriendlyTeamRequest request, CancellationToken ct = default) =>
            SendAsync("PUT", "/v1/friendly/rooms/" + Uri.EscapeDataString(roomCode ?? string.Empty) + "/team",
                request, (code, msg) => FriendlyRoomResult.Failure(code, msg), ct);

        public Task<FriendlyRoomResult> UpdateFriendlySettingsAsync(string roomCode, UpdateFriendlyRoomSettingsRequest request, CancellationToken ct = default) =>
            SendAsync("PUT", "/v1/friendly/rooms/" + Uri.EscapeDataString(roomCode ?? string.Empty) + "/settings",
                request, (code, msg) => FriendlyRoomResult.Failure(code, msg), ct);

        public Task<FriendlyRoomResult> LeaveFriendlyRoomAsync(string roomCode, CancellationToken ct = default) =>
            SendAsync<object, FriendlyRoomResult>("POST", "/v1/friendly/rooms/" + Uri.EscapeDataString(roomCode ?? string.Empty) + "/leave",
                null, (code, msg) => FriendlyRoomResult.Failure(code, msg), ct);

        // --- Authoritative In-Game Battle ---

        public Task<BattleCommandResponse> GetBattleViewAsync(string matchId, long afterEventId = 0, CancellationToken ct = default) =>
            SendAsync<object, BattleCommandResponse>(
                "GET",
                "/v1/matches/" + Uri.EscapeDataString(matchId ?? string.Empty) + "/view?afterEventId=" + Math.Max(0, afterEventId),
                null,
                (code, msg) => BattleCommandResponse.Failure(code, msg), ct);

        public Task<BattleCommandResponse> SubmitBattlePlanAsync(string matchId, CommandEnvelope<SubmitBattlePlan> envelope, CancellationToken ct = default) =>
            SendAsync("POST", "/v1/matches/" + Uri.EscapeDataString(matchId ?? string.Empty) + "/plan",
                envelope, (code, msg) => BattleCommandResponse.Failure(code, msg), ct);

        public Task<BattleCommandResponse> ClaimTurnTimeoutAsync(string matchId, CommandEnvelope<ClaimTurnTimeout> envelope, CancellationToken ct = default) =>
            SendAsync("POST", "/v1/matches/" + Uri.EscapeDataString(matchId ?? string.Empty) + "/timeout",
                envelope, (code, msg) => BattleCommandResponse.Failure(code, msg), ct);

        public Task<BattleCommandResponse> SurrenderBattleAsync(string matchId, CommandEnvelope<SurrenderBattle> envelope, CancellationToken ct = default) =>
            SendAsync("POST", "/v1/matches/" + Uri.EscapeDataString(matchId ?? string.Empty) + "/surrender",
                envelope, (code, msg) => BattleCommandResponse.Failure(code, msg), ct);

        private async Task<TResponse> SendAsync<TRequest, TResponse>(string method, string path, TRequest payload,
            Func<string, string, TResponse> failureFactory, CancellationToken ct)
            where TResponse : class
        {
            var token = await _auth.GetBearerTokenAsync(forceRefresh: false, ct);
            if (string.IsNullOrWhiteSpace(token))
                return failureFactory("unauthenticated", "Sign in with Firebase Auth before connecting to multiplayer.");

            var first = await ExecuteOnceAsync(method, path, token, payload, failureFactory, ct);
            if (first.StatusCode == 401 && _auth.IsFirebaseSdkEnabled)
            {
                // Firebase ID tokens expire hourly; retry once with a forced refresh.
                var refreshed = await _auth.GetBearerTokenAsync(forceRefresh: true, ct);
                if (!string.IsNullOrWhiteSpace(refreshed))
                    first = await ExecuteOnceAsync(method, path, refreshed, payload, failureFactory, ct);
            }
            return first.Body;
        }

        private async Task<(long StatusCode, TResponse Body)> ExecuteOnceAsync<TRequest, TResponse>(string method, string path,
            string token, TRequest payload, Func<string, string, TResponse> failureFactory, CancellationToken ct)
            where TResponse : class
        {
            var url = _config.ResolvedApiBaseUrl + path;
            using var request = new UnityWebRequest(url, method);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = Math.Max(5, _config.httpTimeoutSeconds);
            request.SetRequestHeader("Authorization", "Bearer " + token);
            request.SetRequestHeader("Accept", "application/json");

            if (payload != null || method == "POST" || method == "PUT")
            {
                var json = payload == null ? "{}" : SnapshotJson.Serialize(payload);
                var bytes = Encoding.UTF8.GetBytes(json);
                request.uploadHandler = new UploadHandlerRaw(bytes);
                request.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
            }

            var operation = request.SendWebRequest();
            while (!operation.isDone)
            {
                if (ct.IsCancellationRequested)
                {
                    request.Abort();
                    return (0, failureFactory("cancelled", "Request was cancelled."));
                }
                await Task.Yield();
            }

            var responseText = request.downloadHandler?.text;
            if (!string.IsNullOrWhiteSpace(responseText))
            {
                try
                {
                    var parsed = SnapshotJson.Deserialize<TResponse>(responseText);
                    if (parsed != null) return (request.responseCode, parsed);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("Failed to parse multiplayer response from " + path + ": " + ex.Message);
                }
            }

            if (request.result == UnityWebRequest.Result.ConnectionError)
                return (request.responseCode, failureFactory("network_error",
                    "Could not reach multiplayer server (" + _config.ResolvedApiBaseUrl + "): " + request.error));

            return (request.responseCode, failureFactory("http_" + request.responseCode,
                string.IsNullOrWhiteSpace(request.error) ? "Unexpected server response." : request.error));
        }
    }
}
