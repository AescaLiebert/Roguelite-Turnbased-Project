using System.Text;
using FightingAllstar.Contracts.Multiplayer;
using FightingAllstar.Contracts.Protocol;
using FightingAllstar.Core.Content;
using FightingAllstar.Server.Application.Battle;
using FightingAllstar.Server.Application.Multiplayer;
using Newtonsoft.Json;

namespace FightingAllstar.Server.Api.Endpoints;

public static class MultiplayerEndpointExtensions
{
    private const int MaxRequestBodyBytes = 256 * 1024;

    public static WebApplication MapMultiplayerEndpoints(this WebApplication app)
    {
        app.MapGet("/healthz", () => Results.Ok(new { status = "ok" }));

        var v1 = app.MapGroup("/v1");

        // --- Authoritative Server Profile & PvP Rating ---
        v1.MapPost("/profile/bootstrap", async (HttpContext http, PlayerProfileService service, CancellationToken ct) =>
        {
            var (ok, body, parseError) = await ReadBodyAsync<BootstrapProfileRequest>(http, allowEmpty: true, ct);
            if (!ok) return WriteJson(http, 400, ProfileResult.Failure("invalid_json", parseError));
            var result = await service.BootstrapAsync(ExtractBearer(http), body ?? new BootstrapProfileRequest(), ct);
            return WriteJson(http, result.Succeeded ? 200 : MapErrorStatus(result.Error?.Code), result);
        });

        v1.MapGet("/profile", async (HttpContext http, PlayerProfileService service, CancellationToken ct) =>
        {
            var result = await service.GetProfileAsync(ExtractBearer(http), ct);
            return WriteJson(http, result.Succeeded ? 200 : MapErrorStatus(result.Error?.Code), result);
        });

        v1.MapPut("/profile/pvp-formation", async (HttpContext http, PlayerProfileService service, CancellationToken ct) =>
        {
            var (ok, body, parseError) = await ReadBodyAsync<SavePvpFormationRequest>(http, allowEmpty: false, ct);
            if (!ok) return WriteJson(http, 400, ProfileResult.Failure("invalid_json", parseError));
            var result = await service.SavePvpFormationAsync(ExtractBearer(http), body, ct);
            return WriteJson(http, result.Succeeded ? 200 : MapErrorStatus(result.Error?.Code), result);
        });

        // --- PvP Matchmaking (Real Inventory) ---
        v1.MapPost("/pvp/queue/join", async (HttpContext http, PvpMatchmakingService service, CancellationToken ct) =>
        {
            var (ok, body, parseError) = await ReadBodyAsync<JoinPvpQueueRequest>(http, allowEmpty: true, ct);
            if (!ok) return WriteJson(http, 400, MatchmakingResult.Failure("invalid_json", parseError));
            var result = await service.JoinQueueAsync(ExtractBearer(http), body ?? new JoinPvpQueueRequest(), ct);
            return WriteJson(http, result.Succeeded ? 200 : MapErrorStatus(result.Error?.Code), result);
        });

        v1.MapPost("/pvp/queue/heartbeat", async (HttpContext http, PvpMatchmakingService service, CancellationToken ct) =>
        {
            var result = await service.HeartbeatAsync(ExtractBearer(http), ct);
            return WriteJson(http, result.Succeeded ? 200 : MapErrorStatus(result.Error?.Code), result);
        });

        v1.MapPost("/pvp/queue/leave", async (HttpContext http, PvpMatchmakingService service, CancellationToken ct) =>
        {
            var result = await service.LeaveQueueAsync(ExtractBearer(http), ct);
            return WriteJson(http, result.Succeeded ? 200 : MapErrorStatus(result.Error?.Code), result);
        });

        v1.MapGet("/pvp/queue/ticket", async (HttpContext http, PvpMatchmakingService service, CancellationToken ct) =>
        {
            var result = await service.GetTicketAsync(ExtractBearer(http), ct);
            return WriteJson(http, result.Succeeded ? 200 : MapErrorStatus(result.Error?.Code), result);
        });

        // --- Live Mode Friendly Match Rooms (No Opening State) ---
        v1.MapPost("/friendly/rooms", async (HttpContext http, FriendlyRoomService service, CancellationToken ct) =>
        {
            var (ok, body, parseError) = await ReadBodyAsync<CreateFriendlyRoomRequest>(http, allowEmpty: true, ct);
            if (!ok) return WriteJson(http, 400, FriendlyRoomResult.Failure("invalid_json", parseError));
            var result = await service.CreateRoomAsync(ExtractBearer(http), body ?? new CreateFriendlyRoomRequest(), ct);
            return WriteJson(http, result.Succeeded ? 200 : MapErrorStatus(result.Error?.Code), result);
        });

        v1.MapGet("/friendly/rooms/{roomCode}", async (string roomCode, HttpContext http, FriendlyRoomService service, CancellationToken ct) =>
        {
            var result = await service.GetRoomAsync(ExtractBearer(http), roomCode, ct);
            return WriteJson(http, result.Succeeded ? 200 : MapErrorStatus(result.Error?.Code), result);
        });

        v1.MapPost("/friendly/rooms/{roomCode}/join", async (string roomCode, HttpContext http, FriendlyRoomService service, CancellationToken ct) =>
        {
            var (ok, body, parseError) = await ReadBodyAsync<JoinFriendlyRoomRequest>(http, allowEmpty: true, ct);
            if (!ok) return WriteJson(http, 400, FriendlyRoomResult.Failure("invalid_json", parseError));
            var result = await service.JoinRoomAsync(ExtractBearer(http), roomCode, body ?? new JoinFriendlyRoomRequest(), ct);
            return WriteJson(http, result.Succeeded ? 200 : MapErrorStatus(result.Error?.Code), result);
        });

        v1.MapPut("/friendly/rooms/{roomCode}/team", async (string roomCode, HttpContext http, FriendlyRoomService service, CancellationToken ct) =>
        {
            var (ok, body, parseError) = await ReadBodyAsync<UpdateFriendlyTeamRequest>(http, allowEmpty: false, ct);
            if (!ok) return WriteJson(http, 400, FriendlyRoomResult.Failure("invalid_json", parseError));
            var result = await service.UpdateTeamAsync(ExtractBearer(http), roomCode, body, ct);
            return WriteJson(http, result.Succeeded ? 200 : MapErrorStatus(result.Error?.Code), result);
        });

        v1.MapPut("/friendly/rooms/{roomCode}/settings", async (string roomCode, HttpContext http, FriendlyRoomService service, CancellationToken ct) =>
        {
            var (ok, body, parseError) = await ReadBodyAsync<UpdateFriendlyRoomSettingsRequest>(http, allowEmpty: false, ct);
            if (!ok) return WriteJson(http, 400, FriendlyRoomResult.Failure("invalid_json", parseError));
            var result = await service.UpdateSettingsAsync(ExtractBearer(http), roomCode, body, ct);
            return WriteJson(http, result.Succeeded ? 200 : MapErrorStatus(result.Error?.Code), result);
        });

        v1.MapPost("/friendly/rooms/{roomCode}/leave", async (string roomCode, HttpContext http, FriendlyRoomService service, CancellationToken ct) =>
        {
            var result = await service.LeaveRoomAsync(ExtractBearer(http), roomCode, ct);
            return WriteJson(http, result.Succeeded ? 200 : MapErrorStatus(result.Error?.Code), result);
        });

        // --- Authoritative In-Game Battle Commands ---
        v1.MapGet("/matches/{matchId}/view", async (string matchId, long? afterEventId, HttpContext http,
            BattleCommandService service, CancellationToken ct) =>
        {
            var result = await service.GetBattleViewAsync(ExtractBearer(http), matchId, afterEventId ?? 0, ct);
            return WriteJson(http, result.Succeeded ? 200 : MapErrorStatus(result.Error?.Code), result);
        });

        v1.MapPost("/matches/{matchId}/plan", async (string matchId, HttpContext http,
            BattleCommandService service, CancellationToken ct) =>
        {
            var (ok, body, parseError) = await ReadBodyAsync<CommandEnvelope<SubmitBattlePlan>>(http, allowEmpty: false, ct);
            if (!ok) return WriteJson(http, 400, BattleCommandResult.Failure("invalid_json", parseError));
            var result = await service.SubmitPlanAsync(ExtractBearer(http), matchId, body, ct);
            return WriteJson(http, result.Succeeded ? 200 : MapErrorStatus(result.Error?.Code), result);
        });

        v1.MapPost("/matches/{matchId}/timeout", async (string matchId, HttpContext http,
            BattleCommandService service, CancellationToken ct) =>
        {
            var (ok, body, parseError) = await ReadBodyAsync<CommandEnvelope<ClaimTurnTimeout>>(http, allowEmpty: false, ct);
            if (!ok) return WriteJson(http, 400, BattleCommandResult.Failure("invalid_json", parseError));
            var result = await service.ClaimTurnTimeoutAsync(ExtractBearer(http), matchId, body, ct);
            return WriteJson(http, result.Succeeded ? 200 : MapErrorStatus(result.Error?.Code), result);
        });

        v1.MapPost("/matches/{matchId}/surrender", async (string matchId, HttpContext http,
            BattleCommandService service, CancellationToken ct) =>
        {
            var (ok, body, parseError) = await ReadBodyAsync<CommandEnvelope<SurrenderBattle>>(http, allowEmpty: false, ct);
            if (!ok) return WriteJson(http, 400, BattleCommandResult.Failure("invalid_json", parseError));
            var result = await service.SurrenderAsync(ExtractBearer(http), matchId, body, ct);
            return WriteJson(http, result.Succeeded ? 200 : MapErrorStatus(result.Error?.Code), result);
        });

        return app;
    }

    private static string ExtractBearer(HttpContext http)
    {
        var header = http.Request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(header)) return null;
        const string prefix = "Bearer ";
        return header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? header.Substring(prefix.Length).Trim()
            : null;
    }

    private static async Task<(bool Ok, T Value, string Error)> ReadBodyAsync<T>(HttpContext http, bool allowEmpty,
        CancellationToken cancellationToken) where T : class
    {
        if (http.Request.ContentLength.HasValue && http.Request.ContentLength.Value > MaxRequestBodyBytes)
            return (false, null, "Request payload exceeds the 256 KB limit.");

        using var memory = new MemoryStream();
        var buffer = new byte[8192];
        var total = 0;
        while (true)
        {
            var read = await http.Request.Body.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false);
            if (read == 0) break;
            total += read;
            if (total > MaxRequestBodyBytes)
                return (false, null, "Request payload exceeds the 256 KB limit.");
            memory.Write(buffer, 0, read);
        }

        var json = Encoding.UTF8.GetString(memory.ToArray()).Trim();
        if (string.IsNullOrEmpty(json))
            return allowEmpty ? (true, null, null) : (false, null, "A JSON request body is required.");

        try
        {
            var value = SnapshotJson.Deserialize<T>(json);
            if (value == null && !allowEmpty)
                return (false, null, "Request JSON deserialized to null.");
            return (true, value, null);
        }
        catch (JsonException ex)
        {
            return (false, null, "Malformed JSON payload: " + ex.Message);
        }
    }

    private static IResult WriteJson<T>(HttpContext http, int statusCode, T payload)
    {
        var json = SnapshotJson.Serialize(payload);
        return Results.Content(json, "application/json; charset=utf-8", Encoding.UTF8, statusCode);
    }

    private static int MapErrorStatus(string code) => code switch
    {
        "unauthenticated" => 401,
        "forbidden" => 403,
        "match_not_found" or "room_not_found" or "ticket_not_found" or "profile_not_found" => 404,
        "revision_conflict" or "idempotency_conflict" or "not_your_turn" or "turn_not_expired"
            or "battle_completed" or "room_full" or "room_in_battle" or "room_closed" or "room_unavailable" => 409,
        _ => 400
    };
}
