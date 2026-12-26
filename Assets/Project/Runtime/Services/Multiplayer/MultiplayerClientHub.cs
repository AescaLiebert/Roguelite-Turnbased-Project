using System;

namespace FightingAllstar.Services.Multiplayer
{
    /// <summary>Shared client service locator wiring Auth, HTTP API, and Firestore real-time listeners.</summary>
    public static class MultiplayerClientHub
    {
        private static MultiplayerEndpointConfig _config;
        private static IMultiplayerAuthProvider _auth;
        private static MultiplayerApiClient _api;
        private static IMultiplayerRealtimeListener _listener;
        private static MultiplayerProfileClientService _profile;

        public static MultiplayerEndpointConfig Config => _config ??= MultiplayerEndpointConfig.LoadOrDefault();
        public static IMultiplayerAuthProvider Auth
        {
            get
            {
                if (_auth != null) return _auth;

                // Publish the provider before binding inventory contexts. Binding may
                // notify UI listeners, which can read Auth again while this getter runs.
                var auth = new FirebaseMultiplayerAuthProvider(Config);
                _auth = auth;
                auth.InitializeAccountContexts();
                return auth;
            }
        }
        public static MultiplayerApiClient Api => _api ??= new MultiplayerApiClient(Config, Auth);
        public static IMultiplayerRealtimeListener Listener => _listener ??= new FirestoreRealtimeListener(Config, Api);
        public static MultiplayerProfileClientService Profile => _profile ??= new MultiplayerProfileClientService(Api, Auth);

        public static void ConfigureForTests(MultiplayerEndpointConfig config, IMultiplayerAuthProvider auth,
            MultiplayerApiClient api, IMultiplayerRealtimeListener listener)
        {
            _config = config;
            _auth = auth;
            _api = api;
            _listener = listener;
            _profile = api != null && auth != null ? new MultiplayerProfileClientService(api, auth) : null;
        }
    }
}
