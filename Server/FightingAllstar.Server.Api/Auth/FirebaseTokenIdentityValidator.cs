using FightingAllstar.Contracts.Security;
using FirebaseAdmin.Auth;

namespace FightingAllstar.Server.Api.Auth;

/// <summary>Verifies Firebase Auth ID tokens from iOS, Android, or Web clients via Firebase Admin SDK.</summary>
public sealed class FirebaseTokenIdentityValidator : ITokenIdentityValidator
{
    private readonly FirebaseAuth _firebaseAuth;
    private readonly ILogger<FirebaseTokenIdentityValidator> _logger;

    public FirebaseTokenIdentityValidator(FirebaseAuth firebaseAuth, ILogger<FirebaseTokenIdentityValidator> logger)
    {
        _firebaseAuth = firebaseAuth ?? throw new ArgumentNullException(nameof(firebaseAuth));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<VerifiedIdentity> ValidateAsync(string bearerToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(bearerToken)) return null;
        try
        {
            var decoded = await _firebaseAuth.VerifyIdTokenAsync(bearerToken.Trim(), checkRevoked: false, cancellationToken)
                .ConfigureAwait(false);
            if (decoded == null || string.IsNullOrWhiteSpace(decoded.Uid)) return null;

            var provider = "firebase";
            if (decoded.Claims != null &&
                decoded.Claims.TryGetValue("firebase", out var firebaseClaim) &&
                firebaseClaim is IReadOnlyDictionary<string, object> firebaseMap &&
                firebaseMap.TryGetValue("sign_in_provider", out var providerObj) &&
                providerObj is string providerName &&
                !string.IsNullOrWhiteSpace(providerName))
            {
                provider = providerName;
            }

            return new VerifiedIdentity
            {
                SubjectId = decoded.Uid,
                Provider = provider,
                IssuedAtUnixSeconds = decoded.IssuedAtTimeSeconds,
                ExpiresAtUnixSeconds = decoded.ExpirationTimeSeconds
            };
        }
        catch (FirebaseAuthException ex)
        {
            _logger.LogDebug(ex, "Rejected invalid Firebase ID token ({ErrorCode}).", ex.AuthErrorCode);
            return null;
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            _logger.LogDebug(ex, "Rejected malformed bearer token.");
            return null;
        }
    }
}
