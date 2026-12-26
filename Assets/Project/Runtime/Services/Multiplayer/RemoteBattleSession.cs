using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FightingAllstar.Contracts.Multiplayer;
using FightingAllstar.Contracts.Projections;
using FightingAllstar.Contracts.Protocol;
using FightingAllstar.Core.Combat;

namespace FightingAllstar.Services.Multiplayer
{
    /// <summary>
    /// Authoritative remote PvP / online Friendly Match battle session.
    /// Sends player commands via HTTPS to Cloud Run and receives real-time updates via Firestore Listen().
    /// </summary>
    public sealed class RemoteBattleSession : IBattleSession, IDisposable
    {
        private readonly string _matchId;
        private readonly string _subjectId;
        private readonly MultiplayerApiClient _api;
        private readonly IMultiplayerRealtimeListener _listener;

        private IDisposable _subscription;
        private BattleView _latestView;
        private BattleState _latestLocalState;
        private long _lastProcessedRevision;
        private long _lastProcessedEventId;
        private long _serverClockOffsetSeconds;
        private int _commandSequence;
        private bool _disposed;

        public string MatchId => _matchId;
        public BattleView LatestView => _latestView;
        public long LastProcessedEventId => _lastProcessedEventId;
        public bool IsSubmitting { get; private set; }
        public bool IsMyTurn => _latestLocalState != null &&
                                _latestLocalState.Phase == BattlePhase.Planning &&
                                _latestLocalState.ActingSide == TeamSide.Player;
        public bool IsComplete => _latestLocalState != null && _latestLocalState.Phase == BattlePhase.Complete;

        public float RemainingTurnSeconds
        {
            get
            {
                if (_latestView == null || _latestView.TurnDeadlineUnixSeconds <= 0 || IsComplete) return 0f;
                var estimatedServerNow = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + _serverClockOffsetSeconds;
                return _latestView.TurnDeadlineUnixSeconds - estimatedServerNow;
            }
        }

        public event Action<BattleView, BattleState, IReadOnlyList<BattleEvent>> OnRemoteUpdateReceived;
        public event Action<string> OnError;

        public RemoteBattleSession(string matchId, string subjectId, BattleView initialView,
            MultiplayerApiClient api, IMultiplayerRealtimeListener listener)
        {
            _matchId = !string.IsNullOrWhiteSpace(matchId) ? matchId : throw new ArgumentNullException(nameof(matchId));
            _subjectId = !string.IsNullOrWhiteSpace(subjectId) ? subjectId : throw new ArgumentNullException(nameof(subjectId));
            _api = api ?? throw new ArgumentNullException(nameof(api));
            _listener = listener ?? throw new ArgumentNullException(nameof(listener));

            if (initialView != null)
                ApplyView(initialView, emitUpdate: false);
        }

        public void StartListening()
        {
            if (_disposed || _subscription != null) return;
            _subscription = _listener.ListenMatchView(_matchId, _subjectId,
                view => ApplyView(view, emitUpdate: true),
                error => OnError?.Invoke(error));
        }

        public BattleState GetSnapshot() => _latestLocalState?.Clone();

        public IReadOnlyList<BattleEvent> GetEventsAfter(long eventId)
        {
            var list = new List<BattleEvent>();
            if (_latestLocalState?.Events == null) return list;
            foreach (var e in _latestLocalState.Events)
                if (e.Id > eventId) list.Add(e.Clone());
            return list;
        }

        public bool Submit(TurnPlan plan, out string error)
        {
            error = "RemoteBattleSession requires asynchronous SubmitPlanAsync().";
            return false;
        }

        public async Task<BattleCommandResponse> SubmitPlanAsync(TurnPlan plan, CancellationToken ct = default)
        {
            if (_disposed) return BattleCommandResponse.Failure("disposed", "Battle session is closed.");
            if (IsSubmitting) return BattleCommandResponse.Failure("busy", "A battle command is already in flight.");
            if (plan == null) return BattleCommandResponse.Failure("invalid_command", "Turn plan is required.");

            IsSubmitting = true;
            try
            {
                var envelope = new CommandEnvelope<SubmitBattlePlan>
                {
                    SchemaVersion = 1,
                    RequestId = string.IsNullOrWhiteSpace(plan.RequestId) ? NextRequestId("plan") : plan.RequestId,
                    ExpectedRevision = plan.ExpectedRevision > 0 ? plan.ExpectedRevision : (_latestView?.Revision ?? 1),
                    Payload = new SubmitBattlePlan
                    {
                        Actions = (plan.Actions ?? new List<PlannedAction>()).Select(a => new PlannedActionDto
                        {
                            IsMove = a.IsMove,
                            CardId = a.CardId,
                            TargetFighterId = a.TargetFighterId,
                            DestinationIndex = a.DestinationIndex
                        }).ToList()
                    }
                };

                var response = await _api.SubmitBattlePlanAsync(_matchId, envelope, ct);
                if (response != null && response.Succeeded && response.View != null)
                    ApplyView(response.View, emitUpdate: true);
                return response ?? BattleCommandResponse.Failure("network_error", "Empty response from server.");
            }
            finally
            {
                IsSubmitting = false;
            }
        }

        public async Task<BattleCommandResponse> ClaimTimeoutAsync(CancellationToken ct = default)
        {
            if (_disposed || IsSubmitting || IsComplete || _latestView == null)
                return BattleCommandResponse.Failure("ignored", "Timeout claim is not applicable.");

            IsSubmitting = true;
            try
            {
                var envelope = new CommandEnvelope<ClaimTurnTimeout>
                {
                    SchemaVersion = 1,
                    RequestId = NextRequestId("timeout:" + _latestView.Revision),
                    ExpectedRevision = _latestView.Revision,
                    Payload = new ClaimTurnTimeout { Reason = "turn_timer_expired" }
                };

                var response = await _api.ClaimTurnTimeoutAsync(_matchId, envelope, ct);
                if (response != null && response.Succeeded && response.View != null)
                    ApplyView(response.View, emitUpdate: true);
                return response ?? BattleCommandResponse.Failure("network_error", "Empty response from server.");
            }
            finally
            {
                IsSubmitting = false;
            }
        }

        public async Task<BattleCommandResponse> SurrenderAsync(string reason = "player_surrender", CancellationToken ct = default)
        {
            if (_disposed || IsComplete)
                return BattleCommandResponse.Failure("battle_completed", "Battle is already complete.");

            IsSubmitting = true;
            try
            {
                var envelope = new CommandEnvelope<SurrenderBattle>
                {
                    SchemaVersion = 1,
                    RequestId = NextRequestId("surrender"),
                    ExpectedRevision = _latestView?.Revision ?? 0,
                    Payload = new SurrenderBattle { Reason = reason }
                };

                var response = await _api.SurrenderBattleAsync(_matchId, envelope, ct);
                if (response != null && response.Succeeded && response.View != null)
                    ApplyView(response.View, emitUpdate: true);
                return response ?? BattleCommandResponse.Failure("network_error", "Empty response from server.");
            }
            finally
            {
                IsSubmitting = false;
            }
        }

        public async Task ResyncAsync(CancellationToken ct = default)
        {
            if (_disposed) return;
            var response = await _api.GetBattleViewAsync(_matchId, 0, ct);
            if (response != null && response.Succeeded && response.View != null)
                ApplyView(response.View, emitUpdate: true);
            else if (response?.Error != null)
                OnError?.Invoke(response.Error.Message);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _subscription?.Dispose();
            _subscription = null;
        }

        private void ApplyView(BattleView view, bool emitUpdate)
        {
            if (_disposed || view == null) return;
            if (view.ServerTimeUnixSeconds > 0)
                _serverClockOffsetSeconds = view.ServerTimeUnixSeconds - DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            if (view.Revision < _lastProcessedRevision) return;
            if (view.Revision == _lastProcessedRevision && view.LatestEventId <= _lastProcessedEventId && _latestLocalState != null)
                return;

            var deltaEvents = BattleViewHydrator.ExtractEventsAfter(view, _lastProcessedEventId);
            var hydratedState = BattleViewHydrator.ToLocalBattleState(view);

            _latestView = view;
            _latestLocalState = hydratedState;
            _lastProcessedRevision = view.Revision;
            _lastProcessedEventId = Math.Max(_lastProcessedEventId, view.LatestEventId);

            if (emitUpdate)
                OnRemoteUpdateReceived?.Invoke(view, hydratedState.Clone(), deltaEvents);
        }

        private string NextRequestId(string prefix) =>
            _matchId + ":" + _subjectId + ":" + prefix + ":" + (++_commandSequence);
    }
}
