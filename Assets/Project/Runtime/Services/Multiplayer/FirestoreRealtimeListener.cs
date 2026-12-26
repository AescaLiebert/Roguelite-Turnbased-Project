using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using FightingAllstar.Contracts.Multiplayer;
using FightingAllstar.Contracts.Projections;
using FightingAllstar.Core.Content;
using UnityEngine;
#if FIREBASE_FIRESTORE_SDK
using Firebase.Firestore;
#endif

namespace FightingAllstar.Services.Multiplayer
{
    /// <summary>
    /// Subscribes to server-written read-only projection documents for real-time server -> client push updates.
    /// Uses native Firebase Firestore Listen() when FIREBASE_FIRESTORE_SDK is defined, and falls back to
    /// lightweight HTTP polling during local development before the Firebase Unity SDK is imported.
    /// </summary>
    public interface IMultiplayerRealtimeListener
    {
        bool IsNativeFirestoreEnabled { get; }

        IDisposable ListenMatchView(string matchId, string subjectId, Action<BattleView> onView, Action<string> onError = null);
        IDisposable ListenMatchmakingTicket(string subjectId, Action<MatchmakingTicketView> onTicket, Action<string> onError = null);
        IDisposable ListenFriendlyRoom(string roomCode, Action<FriendlyRoomView> onRoom, Action<string> onError = null);
    }

    public sealed class FirestoreRealtimeListener : IMultiplayerRealtimeListener
    {
        private readonly MultiplayerEndpointConfig _config;
        private readonly MultiplayerApiClient _api;

        public FirestoreRealtimeListener(MultiplayerEndpointConfig config, MultiplayerApiClient api)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _api = api ?? throw new ArgumentNullException(nameof(api));
        }

        public bool IsNativeFirestoreEnabled
        {
            get
            {
#if FIREBASE_FIRESTORE_SDK
                return true;
#else
                return false;
#endif
            }
        }

        public IDisposable ListenMatchView(string matchId, string subjectId, Action<BattleView> onView, Action<string> onError = null)
        {
#if FIREBASE_FIRESTORE_SDK
            var docRef = FirebaseFirestore.DefaultInstance
                .Collection("matches").Document(matchId)
                .Collection("views").Document(subjectId);
            var registration = docRef.Listen(snapshot =>
            {
                if (snapshot == null || !snapshot.Exists) return;
                if (!snapshot.TryGetValue<string>("viewJson", out var json) || string.IsNullOrWhiteSpace(json)) return;
                try
                {
                    var view = SnapshotJson.Deserialize<BattleView>(json);
                    if (view != null) MultiplayerCoroutineRunner.EnqueueMainThread(() => onView?.Invoke(view));
                }
                catch (Exception ex)
                {
                    MultiplayerCoroutineRunner.EnqueueMainThread(() => onError?.Invoke(ex.Message));
                }
            });
            return new ActionDisposable(() => registration?.Stop());
#else
            return StartFallbackPoll(async ct =>
            {
                var response = await _api.GetBattleViewAsync(matchId, 0, ct);
                if (response != null && response.Succeeded && response.View != null)
                    onView?.Invoke(response.View);
                else if (response?.Error != null && response.Error.Code != "cancelled")
                    onError?.Invoke(response.Error.Message);
            });
#endif
        }

        public IDisposable ListenMatchmakingTicket(string subjectId, Action<MatchmakingTicketView> onTicket, Action<string> onError = null)
        {
#if FIREBASE_FIRESTORE_SDK
            var docRef = FirebaseFirestore.DefaultInstance
                .Collection("matchmaking_tickets").Document(subjectId);
            var registration = docRef.Listen(snapshot =>
            {
                if (snapshot == null || !snapshot.Exists) return;
                if (!snapshot.TryGetValue<string>("ticketJson", out var json) || string.IsNullOrWhiteSpace(json)) return;
                try
                {
                    var ticket = SnapshotJson.Deserialize<MatchmakingTicketView>(json);
                    if (ticket != null) MultiplayerCoroutineRunner.EnqueueMainThread(() => onTicket?.Invoke(ticket));
                }
                catch (Exception ex)
                {
                    MultiplayerCoroutineRunner.EnqueueMainThread(() => onError?.Invoke(ex.Message));
                }
            });
            return new ActionDisposable(() => registration?.Stop());
#else
            return StartFallbackPoll(async ct =>
            {
                var response = await _api.GetPvpTicketAsync(ct);
                if (response != null && response.Succeeded && response.Ticket != null)
                    onTicket?.Invoke(response.Ticket);
                else if (response?.Error != null && response.Error.Code != "ticket_not_found" && response.Error.Code != "cancelled")
                    onError?.Invoke(response.Error.Message);
            });
#endif
        }

        public IDisposable ListenFriendlyRoom(string roomCode, Action<FriendlyRoomView> onRoom, Action<string> onError = null)
        {
#if FIREBASE_FIRESTORE_SDK
            var docRef = FirebaseFirestore.DefaultInstance
                .Collection("friendly_rooms").Document(roomCode);
            var registration = docRef.Listen(snapshot =>
            {
                if (snapshot == null || !snapshot.Exists) return;
                if (!snapshot.TryGetValue<string>("roomViewJson", out var json) || string.IsNullOrWhiteSpace(json)) return;
                try
                {
                    var room = SnapshotJson.Deserialize<FriendlyRoomView>(json);
                    if (room != null) MultiplayerCoroutineRunner.EnqueueMainThread(() => onRoom?.Invoke(room));
                }
                catch (Exception ex)
                {
                    MultiplayerCoroutineRunner.EnqueueMainThread(() => onError?.Invoke(ex.Message));
                }
            });
            return new ActionDisposable(() => registration?.Stop());
#else
            return StartFallbackPoll(async ct =>
            {
                var response = await _api.GetFriendlyRoomAsync(roomCode, ct);
                if (response != null && response.Succeeded && response.Room != null)
                    onRoom?.Invoke(response.Room);
                else if (response?.Error != null && response.Error.Code != "cancelled")
                    onError?.Invoke(response.Error.Message);
            });
#endif
        }

        private IDisposable StartFallbackPoll(Func<CancellationToken, Task> pollOnce)
        {
            var cts = new CancellationTokenSource();
            var runner = MultiplayerCoroutineRunner.Ensure();
            var coroutine = runner.StartCoroutine(PollLoop(pollOnce, Mathf.Max(0.5f, _config.fallbackPollIntervalSeconds), cts.Token));
            return new ActionDisposable(() =>
            {
                cts.Cancel();
                if (runner != null && coroutine != null) runner.StopCoroutine(coroutine);
                cts.Dispose();
            });
        }

        private static IEnumerator PollLoop(Func<CancellationToken, Task> pollOnce, float intervalSeconds, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                var task = pollOnce(ct);
                while (!task.IsCompleted)
                {
                    if (ct.IsCancellationRequested) yield break;
                    yield return null;
                }
                var waitUntil = Time.realtimeSinceStartup + intervalSeconds;
                while (Time.realtimeSinceStartup < waitUntil)
                {
                    if (ct.IsCancellationRequested) yield break;
                    yield return null;
                }
            }
        }

        private sealed class ActionDisposable : IDisposable
        {
            private Action _onDispose;
            public ActionDisposable(Action onDispose) => _onDispose = onDispose;
            public void Dispose()
            {
                var action = Interlocked.Exchange(ref _onDispose, null);
                action?.Invoke();
            }
        }
    }

    /// <summary>Persistent main-thread dispatcher and coroutine host for multiplayer listeners across scene loads.</summary>
    internal sealed class MultiplayerCoroutineRunner : MonoBehaviour
    {
        private static MultiplayerCoroutineRunner _instance;
        private static readonly System.Collections.Concurrent.ConcurrentQueue<Action> MainThreadQueue =
            new System.Collections.Concurrent.ConcurrentQueue<Action>();

        public static MultiplayerCoroutineRunner Ensure()
        {
            if (_instance != null) return _instance;
            var go = new GameObject("MultiplayerCoroutineRunner");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<MultiplayerCoroutineRunner>();
            return _instance;
        }

        public static void EnqueueMainThread(Action action)
        {
            if (action == null) return;
            Ensure();
            MainThreadQueue.Enqueue(action);
        }

        private void Update()
        {
            while (MainThreadQueue.TryDequeue(out var action))
            {
                try { action(); }
                catch (Exception ex) { Debug.LogException(ex, this); }
            }
        }
    }
}
