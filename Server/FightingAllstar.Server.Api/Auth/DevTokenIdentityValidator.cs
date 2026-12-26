using FightingAllstar.Contracts.Security;
using FightingAllstar.Server.Application;

namespace FightingAllstar.Server.Api.Auth;

/// <summary>
/// Strictly local-development validator accepting "dev:<uid>" tokens.
/// Never registered in Production; requires ASPNETCORE_ENVIRONMENT=Development and FIGHTING_ALLSTAR_DEV_AUTH=true.
/// </summary>
public sealed class DevTokenIdentityValidator : ITokenIdentityValidator
{
    private const string Prefix = "dev:";
    private readonly IServerClock _clock;

    public DevTokenIdentityValidator(IServerClock clock)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public Task<VerifiedIdentity> ValidateAsync(string bearerToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(bearerToken)) return Task.FromResult<VerifiedIdentity>(null);
        var trimmed = bearerToken.Trim();
        if (!trimmed.StartsWith(Prefix, StringComparison.Ordinal)) return Task.FromResult<VerifiedIdentity>(null);
        var uid = trimmed.Substring(Prefix.Length).Trim();
        if (string.IsNullOrWhiteSpace(uid) || uid.Length > 128 || uid.Contains('/'))
            return Task.FromResult<VerifiedIdentity>(null);

        var now = _clock.UtcNowUnixSeconds;
        return Task.FromResult(new VerifiedIdentity
        {
            SubjectId = uid,
            Provider = "dev",
            IssuedAtUnixSeconds = now,
            ExpiresAtUnixSeconds = now + 3600
        });
    }
}
