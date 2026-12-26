using System;
using UnityEngine;

namespace FightingAllstar.Services.Multiplayer
{
    /// <summary>
    /// Client connection settings for the Cloud Run ASP.NET Core multiplayer API and Firestore listeners.
    /// Create an optional asset at Resources/MultiplayerEndpointConfig.asset to override defaults per build.
    /// </summary>
    [CreateAssetMenu(fileName = "MultiplayerEndpointConfig", menuName = "Fighting Allstar/Multiplayer Endpoint Config")]
    public sealed class MultiplayerEndpointConfig : ScriptableObject
    {
        private const string PrefApiBaseUrl = "fa.mp.apiBaseUrl";

        [Header("Cloud Run HTTP API")]
        [Tooltip("Production Cloud Run URL (e.g. https://fighting-allstar-api-xxxxx-as.a.run.app) or local dev URL.")]
        public string apiBaseUrl = "http://127.0.0.1:5000";

        [Header("Timeouts & Fallbacks")]
        [Range(5, 60)] public int httpTimeoutSeconds = 15;
        [Range(0.5f, 10f)] public float fallbackPollIntervalSeconds = 1.25f;
        [Range(5f, 25f)] public float queueHeartbeatIntervalSeconds = 15f;

        [Header("Development")]
        [Tooltip("Allows local dev:<uid> tokens when FIREBASE_AUTH_SDK is not installed.")]
        public bool allowDevAuthFallback = true;

        private static MultiplayerEndpointConfig _cached;

        public static MultiplayerEndpointConfig LoadOrDefault()
        {
            if (_cached != null) return _cached;
            _cached = Resources.Load<MultiplayerEndpointConfig>("MultiplayerEndpointConfig");
            if (_cached == null)
            {
                _cached = CreateInstance<MultiplayerEndpointConfig>();
                _cached.name = "MultiplayerEndpointConfig (Runtime Default)";
            }
            return _cached;
        }

        public string ResolvedApiBaseUrl
        {
            get
            {
                var overrideUrl = PlayerPrefs.GetString(PrefApiBaseUrl, string.Empty);
                var raw = !string.IsNullOrWhiteSpace(overrideUrl) ? overrideUrl : apiBaseUrl;
                return string.IsNullOrWhiteSpace(raw) ? "http://127.0.0.1:5000" : raw.Trim().TrimEnd('/');
            }
        }

        public static void SetRuntimeApiBaseUrlOverride(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) PlayerPrefs.DeleteKey(PrefApiBaseUrl);
            else PlayerPrefs.SetString(PrefApiBaseUrl, url.Trim().TrimEnd('/'));
            PlayerPrefs.Save();
        }
    }
}
