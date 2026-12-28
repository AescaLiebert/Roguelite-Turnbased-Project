using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FightingAllstar.Contracts.Multiplayer;
using FightingAllstar.Contracts.Projections;
using FightingAllstar.Core.Combat;
using FightingAllstar.Presentation.Navigation;
using FightingAllstar.Services.Multiplayer;
using TMPro;
using UnityEngine;
using UnityEngine.UIElements;
using CoreBattleState = FightingAllstar.Core.Combat.BattleState;

namespace FightingAllstar.Presentation.Combat
{
    public sealed partial class CoreBattleSceneController
    {
        private bool _onlineMode;
        private RemoteBattleSession _remoteSession;
        private OnlineMatchContext.PendingMatch _onlineMatch;
        private readonly Queue<(BattleView View, CoreBattleState LocalState, IReadOnlyList<BattleEvent> Events)> _onlinePendingUpdates =
            new Queue<(BattleView, CoreBattleState, IReadOnlyList<BattleEvent>)>();
        private long _onlineLastTimeoutClaimRevision = -1;
        private float _onlineNextTimeoutRetryTime;
        private bool _onlineTimeoutClaimInFlight;
        private bool _onlineSurrenderInFlight;
        private VisualElement _onlineHudStrip;
        private Label _onlineModeBadge;
        private Label _onlineTimerLabel;
        private Label _onlineStatusLabel;
        private long _offlineTimerRevision = -1;
        private float _offlineTurnDeadlineUnscaled;
        private bool _offlineTimerBound;

        private bool TryStartOnlineBattle()
        {
            if (!OnlineMatchContext.TryConsume(out var pending) || pending == null)
                return false;

            _onlineMode = true;
            _onlineMatch = pending;
            _battleLab = false;
            _trainingMode = false;

            BindBattleHud();
            if (damageTotalPanel != null) damageTotalPanel.SetActive(false);
            if (damageTotalValue != null)
            {
                damageTotalValue.enableAutoSizing = true;
                damageTotalValue.fontSizeMin = 18f;
                damageTotalValue.fontSizeMax = Mathf.Max(18f, damageTotalValue.fontSizeMax);
                damageTotalValue.textWrappingMode = TextWrappingModes.NoWrap;
                damageTotalValue.overflowMode = TextOverflowModes.Truncate;
            }

            BindOnlineHudControls();

            if (pending.InitialView != null)
                InitializeOnlineSession(pending.InitialView);
            else
                _ = FetchInitialOnlineViewAsync(pending.MatchId);

            return true;
        }

        private async Task FetchInitialOnlineViewAsync(string matchId)
        {
            SetOnlineStatus("Syncing online battle state...");
            var response = await MultiplayerClientHub.Api.GetBattleViewAsync(matchId, 0);
            if (this == null || !isActiveAndEnabled) return;
            if (response == null || !response.Succeeded || response.View == null)
            {
                SetOnlineStatus(response?.Error?.Message ?? "Failed to load online match.");
                SetControls(false);
                return;
            }
            InitializeOnlineSession(response.View);
        }

        private void InitializeOnlineSession(BattleView initialView)
        {
            try
            {
                var subjectId = !string.IsNullOrWhiteSpace(initialView.RecipientSubjectId)
                    ? initialView.RecipientSubjectId
                    : MultiplayerClientHub.Auth.SubjectId;

                _remoteSession = new RemoteBattleSession(
                    _onlineMatch.MatchId,
                    subjectId,
                    initialView,
                    MultiplayerClientHub.Api,
                    MultiplayerClientHub.Listener);
                _remoteSession.OnRemoteUpdateReceived += OnOnlineRemoteUpdate;
                _remoteSession.OnError += OnOnlineError;
                _session = _remoteSession;

                var initialState = _remoteSession.GetSnapshot();
                var encounter = BattleViewHydrator.BuildEncounterProjection(initialState);
                EnsureFighterAttributes(encounter);

                var playerCC = initialView.OwnCombatClass > 0
                    ? initialView.OwnCombatClass
                    : FightingAllstar.Core.Run.DungeonEnemyFactory.TeamCombatClass(encounter.PlayerTeam);
                var opponentCC = initialView.OpponentCombatClass > 0
                    ? initialView.OpponentCombatClass
                    : FightingAllstar.Core.Run.DungeonEnemyFactory.TeamCombatClass(encounter.EnemyTeam);
                var playerFirst = initialState.ActingSide == TeamSide.Player;

                _snapshot = initialState.Clone();
                _displayState = BattlePlaybackState.BeforeOpeningDeal(initialState);
                SpawnFighterViews(_snapshot, encounter);
                _stage = gameObject.AddComponent<BattleStagePresenter>();
                _stage.Initialize(_fighterViews, _snapshot);
                InitializeProfilePlayback();
                SetBattleHudVisible(false);
                RefreshView();
                UpdateOnlineHudLabels();

                _remoteSession.StartListening();
                PlayOpeningSequence(playerCC, opponentCC, playerFirst, encounter);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex, this);
                SetOnlineStatus("Failed to initialize online battle: " + ex.Message);
                SetControls(false);
            }
        }

        private void BindOnlineHudControls()
        {
            var root = battleDocument?.rootVisualElement;
            if (root == null) return;

            var surrenderBtn = root.Q<Button>("surrender-button");
            if (surrenderBtn != null) surrenderBtn.text = "Surrender";

            var resultContinue = root.Q<Button>("result-continue");
            if (resultContinue != null)
            {
                resultContinue.text = !string.IsNullOrEmpty(_onlineMatch?.FriendlyRoomCode)
                    ? "Return to Room"
                    : "Back to PvP";
            }

            _onlineHudStrip = new VisualElement { name = "online-battle-strip", pickingMode = PickingMode.Ignore };
            _onlineHudStrip.style.position = Position.Absolute;
            _onlineHudStrip.style.top = 14f;
            _onlineHudStrip.style.left = 20f;
            _onlineHudStrip.style.flexDirection = FlexDirection.Row;
            _onlineHudStrip.style.alignItems = Align.Center;
            _onlineHudStrip.style.backgroundColor = new Color(0.05f, 0.08f, 0.14f, 0.86f);
            _onlineHudStrip.style.borderTopLeftRadius = 10f;
            _onlineHudStrip.style.borderTopRightRadius = 10f;
            _onlineHudStrip.style.borderBottomLeftRadius = 10f;
            _onlineHudStrip.style.borderBottomRightRadius = 10f;
            _onlineHudStrip.style.borderLeftWidth = 1f;
            _onlineHudStrip.style.borderRightWidth = 1f;
            _onlineHudStrip.style.borderTopWidth = 1f;
            _onlineHudStrip.style.borderBottomWidth = 1f;
            _onlineHudStrip.style.borderLeftColor = new Color(0.92f, 0.76f, 0.38f, 0.55f);
            _onlineHudStrip.style.borderRightColor = new Color(0.92f, 0.76f, 0.38f, 0.55f);
            _onlineHudStrip.style.borderTopColor = new Color(0.92f, 0.76f, 0.38f, 0.55f);
            _onlineHudStrip.style.borderBottomColor = new Color(0.92f, 0.76f, 0.38f, 0.55f);
            _onlineHudStrip.style.paddingLeft = 12f;
            _onlineHudStrip.style.paddingRight = 12f;
            _onlineHudStrip.style.paddingTop = 6f;
            _onlineHudStrip.style.paddingBottom = 6f;

            _onlineModeBadge = new Label(_onlineMatch?.MatchMode == MultiplayerConstants.MatchModeFriendly ? "FRIENDLY LIVE" : "PVP ARENA")
            {
                pickingMode = PickingMode.Ignore
            };
            _onlineModeBadge.style.color = new Color(0.96f, 0.80f, 0.42f, 1f);
            _onlineModeBadge.style.fontSize = 13f;
            _onlineModeBadge.style.marginRight = 12f;
            _onlineHudStrip.Add(_onlineModeBadge);

            _onlineTimerLabel = new Label("00:45") { pickingMode = PickingMode.Ignore };
            _onlineTimerLabel.style.color = Color.white;
            _onlineTimerLabel.style.fontSize = 16f;
            _onlineTimerLabel.style.marginRight = 12f;
            _onlineHudStrip.Add(_onlineTimerLabel);

            _onlineStatusLabel = new Label("Connecting...") { pickingMode = PickingMode.Ignore };
            _onlineStatusLabel.style.color = new Color(0.80f, 0.88f, 0.98f, 1f);
            _onlineStatusLabel.style.fontSize = 13f;
            _onlineHudStrip.Add(_onlineStatusLabel);

            root.Add(_onlineHudStrip);
        }

        private void CommitOnlineDraft()
        {
            if (_remoteSession == null || _remoteSession.IsSubmitting || _isPlayingEvents) return;
            var plan = _draft == null
                ? new TurnPlan { RequestId = _snapshot.MatchId + ":request:" + (++_requestSequence), ExpectedRevision = _snapshot.Revision }
                : _draft.BuildPlan(_snapshot.MatchId + ":request:" + (++_requestSequence));

            _suppressDraftCardPlayback = _draft != null && _draftCards.Count > 0;
            _displayState = _suppressDraftCardPlayback ? _draft.GetPreviewSnapshot() : _snapshot.Clone();
            _draft = null;
            _draftCards.Clear();
            _tooltipCardId = null;
            SetControls(false);
            SetOnlineStatus("Submitting turn...");
            _ = SubmitOnlinePlanAsync(plan);
        }

        private async Task SubmitOnlinePlanAsync(TurnPlan plan)
        {
            var response = await _remoteSession.SubmitPlanAsync(plan);
            if (this == null || !isActiveAndEnabled) return;
            if (response == null || !response.Succeeded)
            {
                _commitPending = false;
                _suppressDraftCardPlayback = false;
                var msg = response?.Error?.Message ?? "Turn submission failed.";
                Debug.LogWarning("Online turn rejected: " + msg, this);
                SetOnlineStatus(msg);
                if (response?.Error?.Code == "revision_conflict" || response?.Error?.Code == "not_your_turn")
                    await _remoteSession.ResyncAsync();
                RefreshView();
            }
        }

        private void OnOnlineRemoteUpdate(BattleView view, CoreBattleState nextLocalState, IReadOnlyList<BattleEvent> deltaEvents)
        {
            if (this == null || !isActiveAndEnabled) return;
            _onlinePendingUpdates.Enqueue((view, nextLocalState, deltaEvents));
            if (_openingSequenceComplete && !_isPlayingEvents && !_isAnimatingCards)
                TryDrainOnlineUpdates();
        }

        private bool TryDrainOnlineUpdates()
        {
            if (!_onlineMode || _onlinePendingUpdates.Count == 0) return false;

            var combinedEvents = new List<BattleEvent>();
            CoreBattleState latestState = null;
            while (_onlinePendingUpdates.Count > 0)
            {
                var item = _onlinePendingUpdates.Dequeue();
                latestState = item.LocalState;
                if (item.Events != null) combinedEvents.AddRange(item.Events);
            }

            if (latestState == null) return false;
            _snapshot = latestState.Clone();
            UpdateOnlineHudLabels();

            if (combinedEvents.Count > 0)
            {
                StartCoroutine(PlayEvents(combinedEvents));
                return true;
            }

            _commitPending = false;
            _suppressDraftCardPlayback = false;
            if (_snapshot.Phase == BattlePhase.Complete)
            {
                _displayState = _snapshot.Clone();
                ShowBattleResult();
            }
            else
            {
                SetPhase(_snapshot.ActingSide == TeamSide.Player
                    ? BattlePresentationPhase.Planning
                    : BattlePresentationPhase.EnemyPlanning);
                RefreshView();
                UpdateTargetVisual();
            }
            return true;
        }

        private void TickOnlineTurnTimer()
        {
            if (!_onlineMode || _remoteSession == null) return;
            UpdateOnlineHudLabels();

            if (!_openingSequenceComplete || _isPlayingEvents || _remoteSession.IsComplete || _remoteSession.IsSubmitting)
                return;

            var view = _remoteSession.LatestView;
            if (view == null || view.TurnDeadlineUnixSeconds <= 0) return;

            var remaining = _remoteSession.RemainingTurnSeconds;
            var isMyTurn = _remoteSession.IsMyTurn;

            // Active side locks controls immediately at 00:00 and lets the server auto-play random legal cards.
            // Waiting side waits 1.0s past 00:00 so a last-second opponent submission can arrive first.
            var triggerThreshold = isMyTurn ? 0f : -1.0f;
            if (remaining > triggerThreshold) return;

            if (isMyTurn)
                CancelLocalDraftForTimeout();

            if (_onlineTimeoutClaimInFlight || _isAnimatingCards) return;
            if (_onlineLastTimeoutClaimRevision == view.Revision) return;
            if (Time.unscaledTime < _onlineNextTimeoutRetryTime) return;

            _onlineLastTimeoutClaimRevision = view.Revision;
            _ = ClaimOnlineTimeoutAsync(isMyTurn);
        }

        private void CancelLocalDraftForTimeout()
        {
            SetControls(false);
            DismissAllyTargetPicker();
            if (_draft != null || _draftCards.Count > 0 || !string.IsNullOrEmpty(_tooltipCardId))
            {
                _draft = null;
                _draftCards.Clear();
                _suppressDraftCardPlayback = false;
                HideTooltip();
                if (_snapshot != null) _displayState = _snapshot.Clone();
                RenderHand();
                RenderActionField();
                RefreshGaugePreviews();
            }
        }

        private async Task ClaimOnlineTimeoutAsync(bool isMyTurn)
        {
            _onlineTimeoutClaimInFlight = true;
            try
            {
                SetOnlineStatus(isMyTurn
                    ? "Time's up — auto-playing random cards..."
                    : "Opponent timed out — resolving turn...");
                var response = await _remoteSession.ClaimTimeoutAsync();
                if (this == null || !isActiveAndEnabled) return;
                if (response == null || !response.Succeeded)
                {
                    var code = response?.Error?.Code;
                    if (code == "turn_not_expired" || code == "network_error" || code == "busy")
                    {
                        _onlineLastTimeoutClaimRevision = -1;
                        _onlineNextTimeoutRetryTime = Time.unscaledTime + 0.75f;
                    }
                    else if (code == "revision_conflict" || code == "battle_completed")
                    {
                        await _remoteSession.ResyncAsync();
                    }
                }
            }
            finally
            {
                _onlineTimeoutClaimInFlight = false;
            }
        }

        private void UpdateOnlineHudLabels()
        {
            if (!_onlineMode || _remoteSession == null) return;
            var view = _remoteSession.LatestView;
            if (_onlineTimerLabel != null)
            {
                if (view == null || _remoteSession.IsComplete)
                {
                    _onlineTimerLabel.text = "--:--";
                    _onlineTimerLabel.style.color = new Color(0.75f, 0.8f, 0.88f, 1f);
                }
                else if (view.TurnDeadlineUnixSeconds <= 0)
                {
                    _onlineTimerLabel.text = "∞";
                    _onlineTimerLabel.style.color = new Color(0.60f, 0.90f, 1f, 1f);
                }
                else
                {
                    var secs = Mathf.Max(0, Mathf.CeilToInt(_remoteSession.RemainingTurnSeconds));
                    _onlineTimerLabel.text = string.Format("{0:00}:{1:00}", secs / 60, secs % 60);
                    _onlineTimerLabel.style.color = secs <= 10
                        ? new Color(1f, 0.35f, 0.32f, 1f)
                        : Color.white;
                }
            }

            if (_onlineStatusLabel != null && !_remoteSession.IsSubmitting)
            {
                var oppName = string.IsNullOrWhiteSpace(view?.OpponentDisplayName) ? "Opponent" : view.OpponentDisplayName;
                if (_remoteSession.IsComplete)
                    _onlineStatusLabel.text = FormatOnlineCompletionSubtitle();
                else if (_remoteSession.IsMyTurn)
                    _onlineStatusLabel.text = "YOUR TURN · vs " + oppName;
                else
                    _onlineStatusLabel.text = "WAITING FOR " + oppName.ToUpperInvariant() + "...";
            }
        }

        private void SetOnlineStatus(string message)
        {
            if (_onlineStatusLabel != null && !string.IsNullOrEmpty(message))
                _onlineStatusLabel.text = message;
        }

        private void OnOnlineError(string message)
        {
            if (this == null || !isActiveAndEnabled) return;
            Debug.LogWarning("Online battle sync warning: " + message, this);
            SetOnlineStatus(message);
        }

        private string FormatOnlineCompletionSubtitle()
        {
            var view = _remoteSession?.LatestView;
            var reason = view?.CompletionReason;
            var reasonText = reason switch
            {
                MultiplayerConstants.CompletionSurrender => "Match ended by surrender",
                MultiplayerConstants.CompletionTimeoutForfeit => "Match ended by turn timeout",
                MultiplayerConstants.CompletionDrawTurnLimit => "40-turn limit reached (Draw)",
                _ => _onlineMatch?.MatchMode == MultiplayerConstants.MatchModeFriendly
                    ? "Friendly Match complete · Unranked"
                    : "PvP Battle complete"
            };

            if (view?.Settlement != null && view.Settlement.IsRankedPvp)
            {
                var s = view.Settlement;
                var deltaText = s.RatingDelta >= 0 ? "+" + s.RatingDelta : s.RatingDelta.ToString();
                return $"{reasonText}\n{s.RankTierName} · Rating {s.RatingAfter:N0} ({deltaText}) · {s.WinsAfter}W-{s.LossesAfter}L" +
                       (s.DrawsAfter > 0 ? $"-{s.DrawsAfter}D" : string.Empty);
            }

            return reasonText;
        }

        private void SurrenderOnlineBattle()
        {
            if (_onlineSurrenderInFlight || _remoteSession == null) return;
            if (_remoteSession.IsComplete)
            {
                FinishOnlineBattle();
                return;
            }
            _onlineSurrenderInFlight = true;
            SetControls(false);
            SetOnlineStatus("Surrendering match...");
            _ = ExecuteOnlineSurrenderAsync();
        }

        private async Task ExecuteOnlineSurrenderAsync()
        {
            try
            {
                var response = await _remoteSession.SurrenderAsync("player_surrender");
                if (this == null || !isActiveAndEnabled) return;
                if (response == null || !response.Succeeded)
                {
                    SetOnlineStatus(response?.Error?.Message ?? "Could not surrender right now.");
                    _onlineSurrenderInFlight = false;
                    RefreshView();
                }
            }
            catch (Exception ex)
            {
                Debug.LogException(ex, this);
                _onlineSurrenderInFlight = false;
            }
        }

        private void FinishOnlineBattle()
        {
            if (_onlineMatch?.MatchMode == MultiplayerConstants.MatchModePvp)
                _ = MultiplayerClientHub.Profile.RefreshAsync();
            DisposeOnlineSession();
            var exit = _onlineMatch?.OnExit;
            var roomCode = _onlineMatch?.FriendlyRoomCode;
            _onlineMatch = null;
            if (exit != null)
            {
                exit();
                return;
            }
            if (!string.IsNullOrEmpty(roomCode))
                FrontEndController.ReturnToOnlineFriendlyRoom(roomCode);
            else
                FrontEndController.ReturnToPvp();
        }

        private void DisposeOnlineSession()
        {
            if (_remoteSession == null) return;
            _remoteSession.OnRemoteUpdateReceived -= OnOnlineRemoteUpdate;
            _remoteSession.OnError -= OnOnlineError;
            _remoteSession.Dispose();
            _remoteSession = null;
        }

        private void OnApplicationPause(bool paused)
        {
            if (!paused && _onlineMode && _remoteSession != null && !_remoteSession.IsComplete)
                _ = _remoteSession.ResyncAsync();
        }

        private void OnDestroy()
        {
            DisposeOnlineSession();
        }

        private void TickOfflineFriendlyTurnTimer()
        {
            if (!_battleLab || !BattleLabContext.IsFriendlyMatch || BattleLabContext.TurnTimerSeconds <= 0)
                return;

            if (!_offlineTimerBound)
                BindOfflineFriendlyTimerStrip();

            if (_onlineTimerLabel == null || _snapshot == null) return;

            if (_snapshot.Phase == BattlePhase.Complete)
            {
                _onlineTimerLabel.text = "--:--";
                SetOnlineStatus("Friendly Match complete");
                return;
            }

            if (!_openingSequenceComplete || _isPlayingEvents || _isAnimatingCards || _commitPending ||
                _snapshot.Phase != BattlePhase.Planning || _snapshot.ActingSide != TeamSide.Player)
            {
                if (_offlineTimerRevision != _snapshot.Revision)
                {
                    _offlineTimerRevision = _snapshot.Revision;
                    _offlineTurnDeadlineUnscaled = Time.unscaledTime + BattleLabContext.TurnTimerSeconds;
                }
                var previewSecs = BattleLabContext.TurnTimerSeconds;
                _onlineTimerLabel.text = string.Format("{0:00}:{1:00}", previewSecs / 60, previewSecs % 60);
                _onlineTimerLabel.style.color = Color.white;
                return;
            }

            if (_offlineTimerRevision != _snapshot.Revision)
            {
                _offlineTimerRevision = _snapshot.Revision;
                _offlineTurnDeadlineUnscaled = Time.unscaledTime + BattleLabContext.TurnTimerSeconds;
            }

            var remaining = _offlineTurnDeadlineUnscaled - Time.unscaledTime;
            var displaySecs = Mathf.Max(0, Mathf.CeilToInt(remaining));
            _onlineTimerLabel.text = string.Format("{0:00}:{1:00}", displaySecs / 60, displaySecs % 60);
            _onlineTimerLabel.style.color = displaySecs <= 10 ? new Color(1f, 0.35f, 0.32f, 1f) : Color.white;
            SetOnlineStatus("YOUR TURN · Drafting");

            if (remaining <= 0f)
            {
                _commitPending = true;
                AutoCommitRandomOfflineTurn();
            }
        }

        private void BindOfflineFriendlyTimerStrip()
        {
            var root = battleDocument?.rootVisualElement;
            if (root == null) return;
            _offlineTimerBound = true;

            _onlineHudStrip = new VisualElement { name = "offline-friendly-timer-strip", pickingMode = PickingMode.Ignore };
            _onlineHudStrip.style.position = Position.Absolute;
            _onlineHudStrip.style.top = 14f;
            _onlineHudStrip.style.left = 20f;
            _onlineHudStrip.style.flexDirection = FlexDirection.Row;
            _onlineHudStrip.style.alignItems = Align.Center;
            _onlineHudStrip.style.backgroundColor = new Color(0.05f, 0.08f, 0.14f, 0.86f);
            _onlineHudStrip.style.borderTopLeftRadius = 10f;
            _onlineHudStrip.style.borderTopRightRadius = 10f;
            _onlineHudStrip.style.borderBottomLeftRadius = 10f;
            _onlineHudStrip.style.borderBottomRightRadius = 10f;
            _onlineHudStrip.style.borderLeftWidth = 1f;
            _onlineHudStrip.style.borderRightWidth = 1f;
            _onlineHudStrip.style.borderTopWidth = 1f;
            _onlineHudStrip.style.borderBottomWidth = 1f;
            _onlineHudStrip.style.borderLeftColor = new Color(0.92f, 0.76f, 0.38f, 0.55f);
            _onlineHudStrip.style.borderRightColor = new Color(0.92f, 0.76f, 0.38f, 0.55f);
            _onlineHudStrip.style.borderTopColor = new Color(0.92f, 0.76f, 0.38f, 0.55f);
            _onlineHudStrip.style.borderBottomColor = new Color(0.92f, 0.76f, 0.38f, 0.55f);
            _onlineHudStrip.style.paddingLeft = 12f;
            _onlineHudStrip.style.paddingRight = 12f;
            _onlineHudStrip.style.paddingTop = 6f;
            _onlineHudStrip.style.paddingBottom = 6f;

            _onlineModeBadge = new Label("FRIENDLY VS AI") { pickingMode = PickingMode.Ignore };
            _onlineModeBadge.style.color = new Color(0.96f, 0.80f, 0.42f, 1f);
            _onlineModeBadge.style.fontSize = 13f;
            _onlineModeBadge.style.marginRight = 12f;
            _onlineHudStrip.Add(_onlineModeBadge);

            var initialSecs = BattleLabContext.TurnTimerSeconds;
            _onlineTimerLabel = new Label(string.Format("{0:00}:{1:00}", initialSecs / 60, initialSecs % 60)) { pickingMode = PickingMode.Ignore };
            _onlineTimerLabel.style.color = Color.white;
            _onlineTimerLabel.style.fontSize = 16f;
            _onlineTimerLabel.style.marginRight = 12f;
            _onlineHudStrip.Add(_onlineTimerLabel);

            _onlineStatusLabel = new Label("MATCH TIMER") { pickingMode = PickingMode.Ignore };
            _onlineStatusLabel.style.color = new Color(0.80f, 0.88f, 0.98f, 1f);
            _onlineStatusLabel.style.fontSize = 13f;
            _onlineHudStrip.Add(_onlineStatusLabel);

            root.Add(_onlineHudStrip);
        }

        private void AutoCommitRandomOfflineTurn()
        {
            SetControls(false);
            DismissAllyTargetPicker();
            HideTooltip();
            SetOnlineStatus("Time's up — auto-playing random cards...");

            var draft = new PlanDraft(_snapshot);
            var seed = _snapshot.RngState ^ ((ulong)_snapshot.Revision * 0x9E3779B97F4A7C15UL) ^ ((ulong)_snapshot.TurnNumber << 32) ^ 0xBF58476D1CE4E5B9UL;
            var rng = new DeterministicRandom(seed);

            while (draft.RemainingActions > 0)
            {
                var team = draft.Preview;
                if (team?.Hand == null || team.Hand.Count == 0) break;

                var candidates = new List<CardState>();
                for (var i = 0; i < team.Hand.Count; i++)
                {
                    var card = team.Hand[i];
                    if (card == null) continue;
                    var owner = team.FindFighter(card.OwnerFighterId);
                    if (owner == null || !owner.IsAlive || owner.IsReserve) continue;

                    FightingAllstar.Core.Content.EffectDefinition effect;
                    var hasEffect = card.Kind == CardKind.Skill
                        ? CardRules.TryGetSkill(owner.Definition, card.SkillId, card.Rank, out effect)
                        : CardRules.TryGetUltimate(owner.Definition, card.UltimateTier, out effect);
                    if (hasEffect && StatusSystem.IsCardUseBlocked(owner,
                            CardRules.GetEffectCategory(card), card.Rank,
                            card.Kind == CardKind.Ultimate, effect.Sequence != null && effect.Sequence.Count > 0))
                        continue;

                    if (card.Kind == CardKind.Ultimate && owner.PowerGauge < PowerGaugeRules.GetUltimateCost(owner) && !team.TrainingDeck)
                        continue;

                    candidates.Add(card);
                }

                if (candidates.Count == 0) break;

                var queued = false;
                while (candidates.Count > 0)
                {
                    var pick = rng.Next(candidates.Count);
                    var chosen = candidates[pick];
                    candidates.RemoveAt(pick);

                    var owner = team.FindFighter(chosen.OwnerFighterId);
                    var previewState = draft.GetPreviewSnapshot();
                    var friendly = previewState.Team(owner.Side);
                    var enemy = previewState.OtherTeam(owner.Side);

                    string targetId;
                    switch (chosen.TargetScope)
                    {
                        case FightingAllstar.Core.Content.EffectTargetScope.Self:
                            targetId = owner.Id;
                            break;
                        case FightingAllstar.Core.Content.EffectTargetScope.SelectedAlly:
                        {
                            var allies = friendly.LivingActive();
                            targetId = allies.Count == 0 ? null : allies[rng.Next(allies.Count)].Id;
                            break;
                        }
                        case FightingAllstar.Core.Content.EffectTargetScope.AllAllies:
                        {
                            var allies = friendly.LivingActive();
                            targetId = allies.Count == 0 ? null : allies[0].Id;
                            break;
                        }
                        case FightingAllstar.Core.Content.EffectTargetScope.AllEnemies:
                        {
                            var enemies = enemy.LivingActive();
                            targetId = enemies.Count == 0 ? null : enemies[0].Id;
                            break;
                        }
                        default:
                        {
                            var taunter = !draft.IgnoresTaunt(chosen) ? CardTargetingSystem.GetActiveTaunter(enemy) : null;
                            if (taunter != null) targetId = taunter.Id;
                            else
                            {
                                var enemies = enemy.LivingActive();
                                targetId = enemies.Count == 0 ? null : enemies[rng.Next(enemies.Count)].Id;
                            }
                            break;
                        }
                    }

                    if (!string.IsNullOrEmpty(targetId) && draft.QueuePlay(chosen.Id, targetId, out _))
                    {
                        queued = true;
                        break;
                    }
                }

                if (!queued) break;
            }

            _draft = draft;
            _draftCards.Clear();
            _suppressDraftCardPlayback = false;
            CommitDraft();
        }
    }
}
