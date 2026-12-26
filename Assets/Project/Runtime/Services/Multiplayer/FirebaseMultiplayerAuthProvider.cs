using System;
using System.Threading;
using System.Threading.Tasks;
using FightingAllstar.Adapters;
using UnityEngine;
#if FIREBASE_AUTH_SDK
using Firebase.Auth;
#endif

namespace FightingAllstar.Services.Multiplayer
{
    public sealed class AuthOperationResult
    {
        public bool Succeeded;
        public string SubjectId;
        public string DisplayName;
        public string Provider;
        public string ErrorMessage;

        public static AuthOperationResult Ok(string subjectId, string displayName, string provider) =>
            new AuthOperationResult { Succeeded = true, SubjectId = subjectId, DisplayName = displayName, Provider = provider };

        public static AuthOperationResult Fail(string error) =>
            new AuthOperationResult { Succeeded = false, ErrorMessage = error };
    }

    /// <summary>Native platform sign-in credential payload supplied by Google Sign-In or Sign in with Apple SDKs.</summary>
    public sealed class NativeProviderCredentialResult
    {
        public bool Succeeded;
        public string IdToken;
        public string AccessTokenOrNonce;
        public string DisplayName;
        public string ErrorMessage;
    }

    /// <summary>Client identity adapter supplying verified Firebase Auth ID tokens (or local dev tokens).</summary>
    public interface IMultiplayerAuthProvider
    {
        bool IsSignedIn { get; }
        bool IsGuest { get; }
        bool IsFirebaseSdkEnabled { get; }
        string SubjectId { get; }
        string DisplayName { get; }
        string ProviderLabel { get; }

        Func<Task<NativeProviderCredentialResult>> GoogleNativeSignInHandler { get; set; }
        Func<Task<NativeProviderCredentialResult>> AppleNativeSignInHandler { get; set; }

        event Action AuthStateChanged;

        Task<string> GetBearerTokenAsync(bool forceRefresh = false, CancellationToken cancellationToken = default);
        Task<AuthOperationResult> SignInWithGoogleAsync(string idToken, string accessToken, bool linkCurrentGuest = false);
        Task<AuthOperationResult> SignInWithAppleAsync(string idToken, string rawNonce, bool linkCurrentGuest = false);
        Task<AuthOperationResult> SignInAnonymouslyAsync();
        Task<bool> SignInDevAsync(string subjectId, string displayName);
        void SignOut();
    }

    /// <summary>
    /// Mobile-first Firebase Auth adapter for iOS (Apple + Google) and Android (Google + Anonymous).
    /// Define FIREBASE_AUTH_SDK in Player Settings -> Scripting Define Symbols after importing FirebaseAuth.unitypackage.
    /// Automatically binds LocalPlayerAccountContext and PlayerInventoryService on identity changes.
    /// </summary>
    public sealed class FirebaseMultiplayerAuthProvider : IMultiplayerAuthProvider
    {
        private const string PrefDevUid = "fa.mp.devUid";
        private const string PrefDevName = "fa.mp.devDisplayName";
        private const string PrefDevGuest = "fa.mp.devIsGuest";

        private readonly MultiplayerEndpointConfig _config;
        private string _devSubjectId;
        private string _devDisplayName;
        private bool _devIsGuest;
        private bool _isBindingAccount;

        public Func<Task<NativeProviderCredentialResult>> GoogleNativeSignInHandler { get; set; }
        public Func<Task<NativeProviderCredentialResult>> AppleNativeSignInHandler { get; set; }

        public event Action AuthStateChanged;

        public FirebaseMultiplayerAuthProvider(MultiplayerEndpointConfig config)
        {
            _config = config ?? MultiplayerEndpointConfig.LoadOrDefault();
            LoadDevIdentity();
        }

        internal void InitializeAccountContexts()
        {
            // Only switch PlayerInventoryService on startup if a real Firebase user or an explicitly saved dev account exists;
            // avoids needless SaveCurrent() calls during first UI refresh and preserves guest:local-development saves.
            var hasExplicitDevAccount = !string.IsNullOrWhiteSpace(PlayerPrefs.GetString(PrefDevUid, string.Empty));
#if FIREBASE_AUTH_SDK
            var hasFirebaseUser = FirebaseAuth.DefaultInstance?.CurrentUser != null;
            if (!hasFirebaseUser && !hasExplicitDevAccount) return;
#else
            if (!hasExplicitDevAccount) return;
#endif
            BindAccountContexts();
        }

        public bool IsFirebaseSdkEnabled
        {
            get
            {
#if FIREBASE_AUTH_SDK
                return true;
#else
                return false;
#endif
            }
        }

        public bool IsSignedIn
        {
            get
            {
#if FIREBASE_AUTH_SDK
                if (FirebaseAuth.DefaultInstance?.CurrentUser != null) return true;
#endif
                return _config.allowDevAuthFallback && !string.IsNullOrWhiteSpace(_devSubjectId);
            }
        }

        public bool IsGuest
        {
            get
            {
#if FIREBASE_AUTH_SDK
                var user = FirebaseAuth.DefaultInstance?.CurrentUser;
                if (user != null) return user.IsAnonymous;
#endif
                return _devIsGuest || string.IsNullOrWhiteSpace(_devSubjectId);
            }
        }

        public string SubjectId
        {
            get
            {
#if FIREBASE_AUTH_SDK
                var user = FirebaseAuth.DefaultInstance?.CurrentUser;
                if (user != null && !string.IsNullOrWhiteSpace(user.UserId)) return user.UserId;
#endif
                return _devSubjectId;
            }
        }

        public string DisplayName
        {
            get
            {
#if FIREBASE_AUTH_SDK
                var user = FirebaseAuth.DefaultInstance?.CurrentUser;
                if (user != null)
                {
                    if (!string.IsNullOrWhiteSpace(user.DisplayName)) return user.DisplayName;
                    if (!string.IsNullOrWhiteSpace(user.Email)) return user.Email.Split('@')[0];
                    return user.IsAnonymous ? "Guest" : "Player";
                }
#endif
                return string.IsNullOrWhiteSpace(_devDisplayName) ? "Player" : _devDisplayName;
            }
        }

        public string ProviderLabel
        {
            get
            {
#if FIREBASE_AUTH_SDK
                var user = FirebaseAuth.DefaultInstance?.CurrentUser;
                if (user != null) return user.IsAnonymous ? "Firebase Guest" : "Firebase Auth";
#endif
                if (_config.allowDevAuthFallback && !string.IsNullOrWhiteSpace(_devSubjectId))
                    return _devIsGuest ? "Local Guest" : "Local Dev Auth";
                return "Signed Out";
            }
        }

#if FIREBASE_AUTH_SDK
        public async Task<string> GetBearerTokenAsync(bool forceRefresh = false, CancellationToken cancellationToken = default)
        {
            var user = FirebaseAuth.DefaultInstance?.CurrentUser;
            if (user != null)
            {
                var idToken = await user.TokenAsync(forceRefresh);
                if (!string.IsNullOrWhiteSpace(idToken)) return idToken;
            }
            if (_config.allowDevAuthFallback)
            {
                EnsureDefaultDevIdentity();
                if (!string.IsNullOrWhiteSpace(_devSubjectId))
                    return "dev:" + _devSubjectId;
            }
            return null;
        }

        public async Task<AuthOperationResult> SignInWithGoogleAsync(string idToken, string accessToken, bool linkCurrentGuest = false)
        {
            if (string.IsNullOrWhiteSpace(idToken))
                return AuthOperationResult.Fail("Google ID token is required.");
            try
            {
                var auth = FirebaseAuth.DefaultInstance;
                var credential = GoogleAuthProvider.GetCredential(idToken, accessToken);
                FirebaseUser user;
                if (linkCurrentGuest && auth.CurrentUser != null && auth.CurrentUser.IsAnonymous)
                {
                    var linked = await auth.CurrentUser.LinkWithCredentialAsync(credential);
                    user = linked.User;
                }
                else
                {
                    user = await auth.SignInWithCredentialAsync(credential);
                }
                NotifyAuthChanged();
                return AuthOperationResult.Ok(user.UserId, DisplayName, "google.com");
            }
            catch (Exception ex)
            {
                return AuthOperationResult.Fail("Google sign-in failed: " + ex.Message);
            }
        }

        public async Task<AuthOperationResult> SignInWithAppleAsync(string idToken, string rawNonce, bool linkCurrentGuest = false)
        {
            if (string.IsNullOrWhiteSpace(idToken))
                return AuthOperationResult.Fail("Apple ID token is required.");
            try
            {
                var auth = FirebaseAuth.DefaultInstance;
                var credential = OAuthProvider.GetCredential("apple.com", idToken, rawNonce);
                FirebaseUser user;
                if (linkCurrentGuest && auth.CurrentUser != null && auth.CurrentUser.IsAnonymous)
                {
                    var linked = await auth.CurrentUser.LinkWithCredentialAsync(credential);
                    user = linked.User;
                }
                else
                {
                    user = await auth.SignInWithCredentialAsync(credential);
                }
                NotifyAuthChanged();
                return AuthOperationResult.Ok(user.UserId, DisplayName, "apple.com");
            }
            catch (Exception ex)
            {
                return AuthOperationResult.Fail("Apple sign-in failed: " + ex.Message);
            }
        }

        public async Task<AuthOperationResult> SignInAnonymouslyAsync()
        {
            try
            {
                var result = await FirebaseAuth.DefaultInstance.SignInAnonymouslyAsync();
                NotifyAuthChanged();
                return AuthOperationResult.Ok(result.User.UserId, DisplayName, "anonymous");
            }
            catch (Exception ex)
            {
                return AuthOperationResult.Fail("Guest sign-in failed: " + ex.Message);
            }
        }
#else
        public Task<string> GetBearerTokenAsync(bool forceRefresh = false, CancellationToken cancellationToken = default)
        {
            if (_config.allowDevAuthFallback)
            {
                EnsureDefaultDevIdentity();
                if (!string.IsNullOrWhiteSpace(_devSubjectId))
                    return Task.FromResult("dev:" + _devSubjectId);
            }
            return Task.FromResult<string>(null);
        }

        public Task<AuthOperationResult> SignInWithGoogleAsync(string idToken, string accessToken, bool linkCurrentGuest = false)
        {
            return Task.FromResult(AuthOperationResult.Fail(
                "Import FirebaseAuth.unitypackage and add FIREBASE_AUTH_SDK to Scripting Define Symbols to enable Google Sign-In."));
        }

        public Task<AuthOperationResult> SignInWithAppleAsync(string idToken, string rawNonce, bool linkCurrentGuest = false)
        {
            return Task.FromResult(AuthOperationResult.Fail(
                "Import FirebaseAuth.unitypackage and add FIREBASE_AUTH_SDK to Scripting Define Symbols to enable Sign in with Apple."));
        }

        public Task<AuthOperationResult> SignInAnonymouslyAsync()
        {
            if (!_config.allowDevAuthFallback)
                return Task.FromResult(AuthOperationResult.Fail("Firebase Auth SDK is not enabled."));
            var guestId = "guest_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            SaveDevIdentity(guestId, "Guest " + guestId.Substring(6, 4).ToUpperInvariant(), isGuest: true);
            NotifyAuthChanged();
            return Task.FromResult(AuthOperationResult.Ok(_devSubjectId, _devDisplayName, "anonymous"));
        }
#endif

        public Task<bool> SignInDevAsync(string subjectId, string displayName)
        {
            if (!_config.allowDevAuthFallback)
                return Task.FromResult(false);

            var cleanUid = string.IsNullOrWhiteSpace(subjectId)
                ? "dev_" + SystemInfo.deviceUniqueIdentifier.Substring(0, Math.Min(8, SystemInfo.deviceUniqueIdentifier.Length)).ToLowerInvariant()
                : subjectId.Trim();
            var cleanName = string.IsNullOrWhiteSpace(displayName) ? cleanUid : displayName.Trim();

            SaveDevIdentity(cleanUid, cleanName, isGuest: false);
            NotifyAuthChanged();
            return Task.FromResult(true);
        }

        public void SignOut()
        {
#if FIREBASE_AUTH_SDK
            FirebaseAuth.DefaultInstance?.SignOut();
#endif
            _devSubjectId = null;
            _devDisplayName = null;
            _devIsGuest = true;
            PlayerPrefs.DeleteKey(PrefDevUid);
            PlayerPrefs.DeleteKey(PrefDevName);
            PlayerPrefs.DeleteKey(PrefDevGuest);
            PlayerPrefs.Save();
            NotifyAuthChanged();
        }

        private void NotifyAuthChanged()
        {
            BindAccountContexts();
            AuthStateChanged?.Invoke();
        }

        private void BindAccountContexts()
        {
            if (_isBindingAccount) return;
            _isBindingAccount = true;
            try
            {
                var uid = SubjectId;
                var target = string.IsNullOrWhiteSpace(uid) ? LocalPlayerAccountContext.GuestSubjectId : uid;
                LocalPlayerAccountContext.BindAuthenticatedSubject(target);
                if (PlayerInventoryService.Instance != null &&
                    !string.Equals(PlayerInventoryService.Instance.SubjectId, target, StringComparison.Ordinal))
                {
                    PlayerInventoryService.Instance.BindAuthenticatedSubject(target);
                }
            }
            finally
            {
                _isBindingAccount = false;
            }
        }

        private void SaveDevIdentity(string uid, string displayName, bool isGuest)
        {
            _devSubjectId = uid;
            _devDisplayName = displayName;
            _devIsGuest = isGuest;
            PlayerPrefs.SetString(PrefDevUid, _devSubjectId);
            PlayerPrefs.SetString(PrefDevName, _devDisplayName);
            PlayerPrefs.SetInt(PrefDevGuest, isGuest ? 1 : 0);
            PlayerPrefs.Save();
        }

        private void LoadDevIdentity()
        {
            _devSubjectId = PlayerPrefs.GetString(PrefDevUid, string.Empty);
            _devDisplayName = PlayerPrefs.GetString(PrefDevName, string.Empty);
            _devIsGuest = PlayerPrefs.GetInt(PrefDevGuest, 0) == 1;
            if (_config.allowDevAuthFallback && string.IsNullOrWhiteSpace(_devSubjectId))
                EnsureDefaultDevIdentity();
        }

        private void EnsureDefaultDevIdentity()
        {
            if (!string.IsNullOrWhiteSpace(_devSubjectId)) return;
            var rawId = SystemInfo.deviceUniqueIdentifier;
            var suffix = string.IsNullOrWhiteSpace(rawId)
                ? Guid.NewGuid().ToString("N").Substring(0, 8)
                : rawId.Substring(0, Math.Min(8, rawId.Length));
            _devSubjectId = "dev_" + suffix.ToLowerInvariant();
            _devDisplayName = "Player " + suffix.Substring(0, Math.Min(4, suffix.Length)).ToUpperInvariant();
            _devIsGuest = false;
        }
    }
}
