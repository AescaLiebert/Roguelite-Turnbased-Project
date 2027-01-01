using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Combat
{
    public enum BattlePresentationPhase { ComparingCC, OpeningDeal, Planning, CardExecution, TurnSwitch, Complete, ResolvingStatus, EnemyPlanning, ResolvingSummon, DeckRealign, KoSequence }

    public sealed partial class CoreBattleSceneController
    {
        public BattlePresentationPhase PresentationPhase { get; private set; }
        [System.NonSerialized] private BattleState _displayState;
        private BattleStagePresenter _stage;
        private bool _hudRevealed;
        private bool _isAnimatingCards;
        private bool _commitPending;
        private bool _suppressDraftCardPlayback;
        private readonly List<CardState> _draftCards = new List<CardState>();
        private readonly List<BattleEvent> _executionEvents = new List<BattleEvent>();
        private HitReaction _actionFramingReaction;
        private BattleEvent _pendingActionMotion;
        private BattleEvent _pendingCounterMotion;
        private int _generatedCastNormalExecutionDepth;
        private List<string> _actionFeedbackTargets;

        private static List<string> SnapshotActionFeedbackTargets(IReadOnlyList<BattleEvent> events, int start)
        {
            var ids = new List<string>(events[start].TargetIds ?? new List<string>());
            for (var i = start + 1; i < events.Count; i++)
            {
                var fact = events[i];
                if (fact.Kind == BattleEventKind.ActionCompleted || fact.Kind == BattleEventKind.CounterEnded ||
                    fact.Kind == BattleEventKind.CardPlayed || fact.Kind == BattleEventKind.CounterStarted) break;
                if (fact.Kind == BattleEventKind.DamageApplied && !string.IsNullOrEmpty(fact.TargetId) && !ids.Contains(fact.TargetId)) ids.Add(fact.TargetId);
            }
            return ids;
        }
        private readonly Stack<BattlePresentationPhase> _entityPhaseStack = new Stack<BattlePresentationPhase>();

        private static HitReaction SnapshotActionReaction(IReadOnlyList<BattleEvent> events, int start)
        {
            var reaction = HitReaction.Hit;
            var action = events[start];
            for (var i = start + 1; i < events.Count; i++)
            {
                var item = events[i];
                if (item.Kind == BattleEventKind.CardPlayed || item.Kind == BattleEventKind.CounterStarted ||
                    item.Kind == BattleEventKind.ActionCompleted || item.Kind == BattleEventKind.CounterEnded) break;
                if (item.SourceId != action.SourceId || !item.HasHitReaction) continue;
                if (item.Reaction == HitReaction.KnockUp) return HitReaction.KnockUp;
                if (item.Reaction == HitReaction.KnockBack) reaction = HitReaction.KnockBack;
            }
            return reaction;
        }
        private int _executionIndex = -1;
        private VisualElement _tray;
        private VisualElement _effectsLayer;
        private VisualElement _turnBanner;
        private Label _turnBannerTitle;
        private Label _turnBannerSub;
        private VisualElement _phaseContainer;
        private Label _phaseLabel;
        private Label _phaseTurnLabel;
        private Label _executionLabel;
        private VisualElement _executionOverlay;
        private VisualElement _execCardContainer;
        private VisualElement _execCardFace;
        private Image _execCardArtwork;
        private VisualElement _execCardHoloGlow;
        private Image _execCardRankFrame;
        private Label _execCardSkillSlot;
        private Image _execCardSkillType;
        private readonly List<Label> _execCardStars = new List<Label>();
        private Image _execTypeIcon;
        private Label _execCardTitle;
        private VisualElement _execStatusGrid;
        private Label _execCardDesc;
        private Label _execKeywordsDesc;
        private bool _isExecutionOverlayVisible;
        private VisualElement _resultPanel;
        private Label _resultTitle;
        private Button _commitButton;
        private VisualElement _topRightControls;
        private VisualElement _ccComparison;
        private Button _skipButton;
        private readonly Dictionary<string, int> _textLanes = new Dictionary<string, int>();
        private readonly FloatingCombatTextPool _fctPool = new FloatingCombatTextPool();
        private bool CanPlan => _inspector == null && !LabStatisticsOpen && _openingSequenceComplete && !_isPlayingEvents && !_isAnimatingCards && !_commitPending &&
            (!_onlineMode || (_remoteSession != null && !_remoteSession.IsSubmitting)) &&
            _snapshot != null && _snapshot.Phase == BattlePhase.Planning && _snapshot.ActingSide == TeamSide.Player &&
            PresentationPhase == BattlePresentationPhase.Planning;

        private void BindPresentationHud(VisualElement root)
        {
            _tray = root.Q<VisualElement>("battle-card-tray");
            _effectsLayer = root.Q<VisualElement>("battle-effects");
            _fctPool.Initialize(_effectsLayer, 24, FctSettings);
            _turnBanner = root.Q<VisualElement>("turn-banner");
            _turnBannerTitle = root.Q<Label>("turn-banner-title");
            _turnBannerSub = root.Q<Label>("turn-banner-sub");
            _phaseContainer = root.Q<VisualElement>("phase-container");
            _phaseLabel = root.Q<Label>("battle-phase");
            _phaseTurnLabel = root.Q<Label>("battle-phase-turn");
            _executionLabel = root.Q<Label>("execution-label");
            _executionOverlay = root.Q<VisualElement>("card-execution-overlay");
            _execCardContainer = root.Q<VisualElement>("exec-card-container");
            _execCardFace = root.Q<VisualElement>("exec-card-face");
            _execCardArtwork = root.Q<Image>("exec-card-artwork");
            _execCardHoloGlow = root.Q<VisualElement>("exec-card-holo-glow");
            _execCardRankFrame = root.Q<Image>("exec-card-rank-frame");
            _execCardSkillSlot = root.Q<Label>("exec-card-skill-slot");
            _execCardSkillType = root.Q<Image>("exec-card-skill-type");
            _execCardStars.Clear();
            for (var i = 0; i < 3; i++)
            {
                var star = root.Q<Label>("exec-card-star-" + i);
                if (star != null) _execCardStars.Add(star);
            }
            _execTypeIcon = root.Q<Image>("exec-type-icon");
            _execCardTitle = root.Q<Label>("exec-card-title");
            _execStatusGrid = root.Q<VisualElement>("exec-status-grid");
            _execCardDesc = root.Q<Label>("exec-card-desc");
            _execKeywordsDesc = root.Q<Label>("exec-keywords-desc");
            if (_executionOverlay != null) _executionOverlay.style.display = DisplayStyle.None;
            _resultPanel = root.Q<VisualElement>("battle-result");
            _resultTitle = root.Q<Label>("result-title");
            _commitButton = root.Q<Button>("commit-button");
            _topRightControls = root.Q<VisualElement>("top-right-controls");
            _ccComparison = root.Q<VisualElement>("cc-comparison");
            _skipButton = root.Q<Button>("skip-animation");
            if (_skipButton != null) _skipButton.clicked += SkipAnimations;
            if (_commitButton != null) _commitButton.clicked += () =>
            {
                if (!CanPlan) return;
                _commitPending = true;
                CommitDraft();
            };
            var continueButton = root.Q<Button>("result-continue");
            if (continueButton != null) continueButton.clicked += FinishBattle;
            if (_effectsLayer != null) _effectsLayer.pickingMode = PickingMode.Ignore;
            if (_turnBanner != null) _turnBanner.pickingMode = PickingMode.Ignore;
            if (_phaseLabel != null) _phaseLabel.pickingMode = PickingMode.Ignore;
            SetPhase(BattlePresentationPhase.ComparingCC);
        }

        private void SetPhase(BattlePresentationPhase phase)
        {
            PresentationPhase = phase;
            UpdateTargetVisual();
            UpdateTauntVisuals();
            if (_skipButton != null) _skipButton.style.display = phase == BattlePresentationPhase.Planning ||
                phase == BattlePresentationPhase.Complete || phase == BattlePresentationPhase.KoSequence ? DisplayStyle.None : DisplayStyle.Flex;
            RefreshLateGameHud();
            if (_phaseLabel == null) return;
            _phaseLabel.text = phase switch
            {
                BattlePresentationPhase.ComparingCC => "COMBAT CLASS",
                BattlePresentationPhase.OpeningDeal => "DECK INITIATE",
                BattlePresentationPhase.Planning => "YOUR TURN  ·  SELECT CARDS IN ORDER",
                BattlePresentationPhase.EnemyPlanning => "ENEMY TURN  ·  PLANNING ACTIONS",
                BattlePresentationPhase.DeckRealign => "ENEMY DECK  ·  REALIGNING",
                BattlePresentationPhase.CardExecution => "CARD EXECUTION",
                BattlePresentationPhase.TurnSwitch => "TURN CHANGE",
                BattlePresentationPhase.ResolvingStatus => "RESOLVING STATUS",
                BattlePresentationPhase.ResolvingSummon => "RESOLVING SUMMON",
                BattlePresentationPhase.KoSequence => "KO!",
                _ => "BATTLE COMPLETE"
            };
        }

        private void RefreshLateGameHud()
        {
            var state = _displayState ?? _snapshot;
            if (state == null) return;
            var round = LateGamePunishmentRules.GetRoundNumber(state.CompletedTurnCount);
            var damagePercent = LateGamePunishmentRules.GetDamagePercent(state);
            var isWarning = !state.IsTraining && round == LateGamePunishmentRules.WarningRound;
            var isActive = damagePercent > 0;

            if (_phaseContainer != null)
            {
                _phaseContainer.EnableInClassList("late-game-warning", isWarning);
                _phaseContainer.EnableInClassList("late-game-active", isActive);
            }

            if (_phaseTurnLabel != null)
            {
                if (isActive)
                    _phaseTurnLabel.text = "TURN " + round + "  ·  -" + damagePercent + "% HP";
                else if (isWarning)
                    _phaseTurnLabel.text = "TURN " + round + "  ·  WARNING";
                else
                    _phaseTurnLabel.text = "TURN " + Mathf.Max(1, state.TurnNumber);
            }
        }

        private void SetBattleHudVisible(bool visible)
        {
            _hudRevealed = visible;
            if (_tray != null) _tray.style.visibility = visible ? Visibility.Visible : Visibility.Hidden;
            SetEnemyHandVisible(visible);
            if (_topRightControls != null) _topRightControls.style.visibility = visible ? Visibility.Visible : Visibility.Hidden;
            foreach (var hud in _fighterBillboards.Values)
                if (hud != null) hud.gameObject.SetActive(visible);
            // The authored uGUI tray is superseded by the UI Toolkit card tray.
            foreach (var transform in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (transform.name == "UnitUICanvas") transform.gameObject.SetActive(visible);
                if (transform.name == "WholeCardSystemUI") transform.gameObject.SetActive(false);
            }
        }

        private IEnumerator CompareCombatClass(long playerCC, long enemyCC, bool playerFirst, Sprite playerIcon, Sprite enemyIcon)
        {
            // Wait for scene activation frames and black fade-in curtain to clear so Team CC Comparison never skips.
            yield return null;
            yield return null;
            var waitGuard = 0f;
            while (ScreenMotion.IsSceneTransitionActive && waitGuard < 1.2f)
            {
                waitGuard += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                yield return null;
            }

            var locked = _ccComparison == null;
            _stage?.PlayCue(locked ? SfxCue.MatchStartCcLock : SfxCue.MatchStartCcEnter);
            if (_ccComparison == null) { yield return FallbackOpening(playerCC, enemyCC, playerFirst); yield break; }
            var intro = new CombatClassIntro(playerCC, enemyCC, playerFirst, playerIcon, enemyIcon);
            _ccComparison.Add(intro);
            _ccComparison.style.display = DisplayStyle.Flex;
            try
            {
                yield return BattleStagePresenter.Tween(CombatClassIntro.Duration, t =>
                {
                    if (!locked && t * CombatClassIntro.Duration >= CombatClassIntro.LockTime)
                    {
                        locked = true;
                        _stage?.PlayCue(SfxCue.MatchStartCcLock);
                    }
                    var size = _ccComparison.contentRect.size;
                    if (size.x > 0 && size.y > 0)
                        intro.Apply(t * CombatClassIntro.Duration, size.x, size.y);
                }, smooth: false);
            }
            finally
            {
                intro.RemoveFromHierarchy();
                _ccComparison.style.display = DisplayStyle.None;
            }
            yield return OpeningDeal();
        }

        private IEnumerator FallbackOpening(long playerCC, long enemyCC, bool playerFirst)
        {
            yield return Banner("COMBAT CLASS\n" + playerCC.ToString("N0") + "   VS   " + enemyCC.ToString("N0"), false, 1.5f);
            yield return Banner(playerFirst ? "YOU GO FIRST" : "ENEMY GOES FIRST", !playerFirst, .8f);
            yield return OpeningDeal();
        }

        private IEnumerator OpeningDeal()
        {
            _isPlayingEvents = true;
            SetPhase(BattlePresentationPhase.OpeningDeal);
            SetBattleHudVisible(true);
            RefreshWorldViews();
            SetControls(false);
            yield return _stage.Turn(_snapshot.ActingSide);
            yield return Banner("DECK INITIATE", false, .55f);
            yield return PlayEvents(_session.GetEventsAfter(0));
        }

        private IEnumerator AnimateDraft(IReadOnlyList<BattleEvent> events)
        {
            _isAnimatingCards = true;
            SetControls(false);
            HideTooltip();
            RenderActionField();
            RefreshGaugePreviews();
            yield return PresentDraftEvents(events);
            _isAnimatingCards = false;
            RefreshView();
            if (_draft != null && _draft.Actions.Count >= _snapshot.ActionBudget)
            {
                _commitPending = true;
                yield return CommitFilledActionField();
            }
        }

        private IEnumerator PresentDraftEvents(IReadOnlyList<BattleEvent> events)
        {
            for (var i = 0; i < events.Count; i++)
            {
                var item = events[i];
                if (item.Kind == BattleEventKind.CardPlayed || item.Kind == BattleEventKind.CardMoved ||
                    item.Kind == BattleEventKind.CardsMerged)
                    yield return AnimateCardEvent(item, true);
                else if (item.Kind == BattleEventKind.CardRankChanged)
                    PresentRankChanges(CollectRankChanges(events, ref i));
                else if (ImpactPresentationRules.IsImpactMember(item))
                {
                    var batch = new List<BattleEvent> { item };
                    while (i + 1 < events.Count && ImpactPresentationRules.IsImpactMember(events[i + 1]) &&
                        ImpactPresentationRules.SharesImpactBatch(item, events[i + 1]))
                        batch.Add(events[++i]);
                    yield return PresentFeedbackBatch(batch);
                }
                else yield return PresentEventCore(item);
            }
        }

        private IEnumerator AnimateCardEvent(BattleEvent item, bool drafting = false) =>
            AnimateCardEventCore(item, drafting);

        private IEnumerator AnimateCardEventCore(BattleEvent item, bool drafting, List<CardState> enemyHandAfter = null)
        {
            var owner = _displayState.Player.FindFighter(item.SourceId) ?? _displayState.Opponent.FindFighter(item.SourceId);
            if (owner == null)
            {
                ApplyHandPresentationEvent(item, enemyHandAfter);
                yield break;
            }
            var side = owner.Side;
            var handViews = HandCardViews(side);
            var handPositions = CaptureHandPositions(side);
            handViews.TryGetValue(item.CardId ?? string.Empty, out var view);
            if (item.Kind == BattleEventKind.CardsMerged)
            {
                handViews.TryGetValue(item.ConsumedCardId ?? string.Empty, out var consumed);
                var impactPosition = Vector2.zero;
                var impactWidth = side == TeamSide.Player ? CardWidth : EnemyCardWidth;
                var impactHeight = side == TeamSide.Player ? CardHeight : EnemyCardHeight;
                var collided = view != null && consumed != null;
                if (collided)
                {
                    var halfDistance = (consumed.worldBound.center - view.worldBound.center) * .5f;
                    impactPosition = _effectsLayer.WorldToLocal((view.worldBound.center + consumed.worldBound.center) * .5f);
                    var survivorStart = view.resolvedStyle.translate;
                    var consumedStart = consumed.resolvedStyle.translate;
                    view.AddToClassList("merge-colliding");
                    consumed.AddToClassList("merge-colliding");
                    view.BringToFront();
                    consumed.BringToFront();
                    yield return BattleStagePresenter.Tween(.14f, t =>
                    {
                        // Accelerate both cards into their shared midpoint, at full opacity.
                        var rush = t * t;
                        view.style.translate = new Translate(survivorStart.x + halfDistance.x * rush, survivorStart.y + halfDistance.y * rush);
                        consumed.style.translate = new Translate(consumedStart.x - halfDistance.x * rush, consumedStart.y - halfDistance.y * rush);
                        view.style.scale = consumed.style.scale = new Scale(Vector3.one);
                    });
                    view.RemoveFromClassList("merge-colliding");
                    consumed.RemoveFromClassList("merge-colliding");
                    handPositions = CaptureHandPositions(side);
                }
                ApplyHandPresentationEvent(item, enemyHandAfter);
                if (_onlineMode && side == TeamSide.Opponent && enemyHandAfter == null && string.IsNullOrEmpty(item.ConsumedCardId))
                {
                    var hiddenIdx = _displayState.Opponent.Hand.FindLastIndex(
                        FightingAllstar.Services.Multiplayer.BattleViewHydrator.IsHiddenPlaceholderCard);
                    if (hiddenIdx >= 0) _displayState.Opponent.Hand.RemoveAt(hiddenIdx);
                }
                RenderHand(side);
                if (collided) StartCoroutine(MergeImpact(impactPosition, impactWidth, impactHeight));
                yield return ReflowHand(handPositions, item.CardId, side);
                UpdateDisplayedHud(item.SourceId);
                yield return new WaitForSecondsRealtime(.06f);
                yield break;
            }
            if (side == TeamSide.Player && item.Kind == BattleEventKind.CardPlayed && drafting && view != null)
            {
                var slot = _actionSlots.Count - _draft.Actions.Count;
                if (slot >= 0 && slot < _actionSlots.Count)
                {
                    var destination = _actionSlots[slot].worldBound.center - view.worldBound.center;
                    _actionContents[slot].style.opacity = 0;
                    yield return BattleStagePresenter.Tween(.24f, t =>
                    {
                        view.style.translate = new Translate(destination.x * t, destination.y * t - Mathf.Sin(t * Mathf.PI) * 24);
                        view.style.scale = new Scale(Vector3.one * (1 - .12f * t));
                    });
                    _actionContents[slot].style.opacity = 1;
                }
            }
            var drawnCardId = item.CardId;
            ApplyHandPresentationEvent(item, enemyHandAfter);
            if (_onlineMode && side == TeamSide.Opponent && enemyHandAfter == null &&
                item.Kind == BattleEventKind.CardDrawn && string.IsNullOrEmpty(drawnCardId) && item.Card == null)
            {
                drawnCardId = FightingAllstar.Services.Multiplayer.BattleViewHydrator.HiddenCardPrefix + "evt:" + item.Id;
                if (!_displayState.Opponent.Hand.Exists(c => c.Id == drawnCardId))
                {
                    _displayState.Opponent.Hand.Add(new CardState
                    {
                        Id = drawnCardId,
                        OwnerFighterId = owner.Id,
                        SkillId = string.Empty,
                        Rank = 1,
                        Kind = CardKind.Skill,
                        Category = CardCategory.Attack,
                        EffectCategory = CardCategory.Attack,
                        TargetScope = EffectTargetScope.SelectedEnemy
                    });
                }
            }
            RenderHand(side);
            if (item.Kind == BattleEventKind.CardDrawn && !string.IsNullOrEmpty(drawnCardId) && handViews.TryGetValue(drawnCardId, out view))
            {
                view.style.opacity = 1;
                view.style.scale = new Scale(Vector3.one);
                var ultimate = item.Card?.Kind == CardKind.Ultimate;
                _stage?.PlayCue(ultimate ? SfxCue.CardUltimateDraw : SfxCue.CardDraw);
                // Enter from the left edge of the hand, including when only a few cards remain.
                var startX = -view.style.left.value.value - (side == TeamSide.Player ? CardWidth : EnemyCardWidth);
                view.style.translate = new Translate(startX, 0);
                view.style.rotate = new Rotate(new Angle(0, AngleUnit.Degree));
                var energy = view.Q<CardEnergyElement>("card-energy");
                yield return BattleStagePresenter.Tween(.12f, t =>
                {
                    view.style.translate = new Translate(startX * (1 - t), 0);
                    view.style.scale = new Scale(Vector3.one);
                    if (energy != null) { energy.Burst = ultimate ? Mathf.Sin(t * Mathf.PI) : 0; energy.MarkDirtyRepaint(); }
                });
                view.style.translate = new Translate(0, 0);
                view.style.rotate = new Rotate(new Angle(0, AngleUnit.Degree));
                view.style.scale = new Scale(Vector3.one);
                if (energy != null) energy.Burst = 0;
                if (item.Card?.Kind == CardKind.Ultimate) SyncUltimateReady();
            }
            else if (item.Kind == BattleEventKind.CardMoved || item.Kind == BattleEventKind.CardPlayed)
                yield return ReflowHand(handPositions, item.Kind == BattleEventKind.CardMoved ? item.CardId : null, side);
            else yield return new WaitForSecondsRealtime(.12f);
            UpdateDisplayedHud(item.SourceId);
        }

        private VisualElement _counterCue;
        private float _feedbackSettlesAt;
        private bool _resolvingTeamStatuses;
        private bool _hitWindow;
        private bool _beforeActionWindow;
        private bool _hasQueuedCardExecution;
        private bool _turnChangePresented;
        private readonly HashSet<string> _statusAnimationActors = new HashSet<string>();
        private readonly HashSet<string> _passiveActivationActionsPresented = new HashSet<string>(System.StringComparer.Ordinal);
        private string _executionHiddenActorId;

        private IEnumerator WaitForFeedback()
        {
            while (Time.unscaledTime < _feedbackSettlesAt) yield return null;
            foreach (var id in _statusAnimationActors) yield return _stage.WaitForActionEnd(id);
            _statusAnimationActors.Clear();
        }

        private void PlayStatusAnimation(BattleEvent item)
        {
            if (string.IsNullOrEmpty(item.TargetId)) return;
            if (_beforeActionWindow && item.TargetId == _pendingActionMotion?.SourceId) return;
            var duration = _stage.ActorStatusFeedback(item);
            if (_beforeActionWindow) return;
            _feedbackSettlesAt = Mathf.Max(_feedbackSettlesAt, Time.unscaledTime + duration);
            _statusAnimationActors.Add(item.TargetId);
        }

        private void PlayStatusRefreshFeedback(BattleEvent item, bool succeeded)
        {
            if (item == null || string.IsNullOrEmpty(item.TargetId) || string.IsNullOrEmpty(item.StatusRecipeId)) return;
            if (_fighterBillboards.TryGetValue(item.TargetId, out var hud) && hud != null)
                hud.PlayStatusRefreshFeedback(item.StatusRecipeId, succeeded);
        }

        private IEnumerator FinishActionVisual()
        {
            _damageTotalActionOpen = false;
            _stage?.ReleaseHeldTargetReactions();
            yield return RecoverExecutionActorVisuals();
            yield return WaitForFeedback();
            SetUltimateHud(false);
        }

        private IEnumerator RecoverExecutionActorVisuals()
        {
            if (_stage != null) yield return _stage.RecoverAttacker();
            RestoreExecutionActorVisuals();
        }

        private IEnumerator ReturnToPlanningAndRestore(TeamSide side, float duration)
        {
            if (_stage != null) yield return _stage.ReturnToPlanning(side, duration);
            RestoreExecutionActorVisuals();
        }

        private void HideExecutionActorVisuals(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (_executionHiddenActorId == id) return;
            if (!string.IsNullOrEmpty(_executionHiddenActorId) && _executionHiddenActorId != id)
                RestoreExecutionActorVisuals();
            _executionHiddenActorId = id;
            _stage?.SetPersistentEffectsHidden(id, true);
        }

        private void RestoreExecutionActorVisuals()
        {
            if (string.IsNullOrEmpty(_executionHiddenActorId)) return;
            var id = _executionHiddenActorId;
            _stage?.SetPersistentEffectsHidden(id, false);
            _executionHiddenActorId = null;
        }

        private bool ShouldPresentPassiveActivation(BattleEvent item)
        {
            if (item == null || item.EffectOrigin == EffectOrigin.SkillGrantedStatus ||
                item.Message == "BeforeDefeat" || item.Message == "DamageCapReached" ||
                !string.IsNullOrEmpty(item.PassiveCounterKey)) return false;
            var actionId = string.IsNullOrEmpty(item.RootActionId) ? item.CardId : item.RootActionId;
            if (string.IsNullOrEmpty(actionId)) return true;
            return _passiveActivationActionsPresented.Add(actionId);
        }


        private static bool IsActionOnlyStatus(BattleEvent item)
        {
            if (item == null || string.IsNullOrEmpty(item.StatusRecipeId) || item.StatusesAfter == null) return false;
            var status = item.StatusesAfter.Find(s => s.RecipeId == item.StatusRecipeId);
            return status?.Recipe?.DurationClock == StatusDurationClock.ActionEnd;
        }

        private static bool IsExpiredStatusMessage(string message) =>
            !string.IsNullOrEmpty(message) &&
            (message.IndexOf("expired", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
             message.IndexOf("Counter stance consumed", System.StringComparison.OrdinalIgnoreCase) >= 0);

        private static bool IsSimultaneousFeedback(BattleEventKind kind) =>
            kind == BattleEventKind.DamageApplied || kind == BattleEventKind.HealApplied ||
            kind == BattleEventKind.StatusApplied || kind == BattleEventKind.StatusRemoved ||
            kind == BattleEventKind.PassiveTriggered || kind == BattleEventKind.PassiveStatsChanged ||
            kind == BattleEventKind.PowerGaugeChanged || kind == BattleEventKind.AttackEvaded ||
            kind == BattleEventKind.StatusImmuned || kind == BattleEventKind.StatusesChanged ||
            kind == BattleEventKind.RecoveryBlocked || kind == BattleEventKind.StatusWeaker ||
            kind == BattleEventKind.ElementalReactionTriggered || kind == BattleEventKind.ElementStatusApplied ||
            kind == BattleEventKind.ElementStatusesChanged;

        private IEnumerator PresentFeedbackBatch(IReadOnlyList<BattleEvent> batch, ISet<string> lethalTargetIds = null,
            bool restoreUltimateHud = false)
        {
            var (impacts, hitCount, visible) = ApplyFeedbackBatch(batch);
            if (restoreUltimateHud) SetUltimateHud(false);
            if (impacts.Count > 0) yield return _stage.ReactMultiple(impacts, HitImpactScale(hitCount), lethalTargetIds, waitForCompletion: !_hitWindow);
            else if (visible) _stage.PlayCue(SfxCue.GenericFeedback);
            if (visible && !_hitWindow && eventDelay > 0) yield return new WaitForSecondsRealtime(eventDelay);
        }

        private void PresentBeforeActionFeedback(IReadOnlyList<BattleEvent> batch)
        {
            var (impacts, hitCount, visible) = ApplyFeedbackBatch(batch);
            if (impacts.Count > 0) StartCoroutine(_stage.ReactMultiple(impacts, HitImpactScale(hitCount)));
            else if (visible) _stage.PlayCue(SfxCue.GenericFeedback);
        }

        private (List<BattleEvent> Impacts, int HitCount, bool Visible) ApplyFeedbackBatch(IReadOnlyList<BattleEvent> batch)
        {
            var impacts = new List<BattleEvent>();
            var spreadOrigins = new HashSet<string>();
            var hitCount = 1;
            var visible = false;
            foreach (var item in batch)
            {
                if (item.Kind == BattleEventKind.DamageApplied && !item.WasDamageImmune) _stage.ActorStatusDamageFeedback(item);
                SettleCardGaugePreview(item);
                BattlePlaybackState.Apply(_displayState, item);
                if (!ImpactPresentationRules.IsReflectedDamage(item))
                    UpdateDisplayedHud(item.TargetId, item);
                if (item.Kind == BattleEventKind.StatusApplied || item.Kind == BattleEventKind.StatusRemoved ||
                    item.Kind == BattleEventKind.StatusesChanged || item.Kind == BattleEventKind.DamageApplied && item.StatusesAfter != null)
                    RefreshCardAvailability(item.TargetId);
                switch (item.Kind)
                {
                    case BattleEventKind.EntityAbsorbedDamage:
                        StartCoroutine(_stage.Entities.Absorb(item));
                        break;
                    case BattleEventKind.EntityRemoved:
                        StartCoroutine(_stage.Entities.Remove(item));
                        break;
                    case BattleEventKind.PowerGaugeChanged:
                        PlayPowerGaugeFeedback(item);
                        break;
                    case BattleEventKind.ElementStatusApplied:
                        visible = true;
                        FloatText(item.TargetId, item.DamageElement.ToString(), "status", element: item.DamageElement, styleSourceId: item.SourceId);
                        _stage.Pulse(item.TargetId, GenshinCombatTextStyle.ElementColor(item.DamageElement));
                        _stage.PlayCue(SfxCue.ElementApplied);
                        break;
                    case BattleEventKind.ElementStatusesChanged:
                        break;
                    case BattleEventKind.ElementalReactionTriggered:
                        visible = true;
                        StartCoroutine(PresentReactionFeedback(item));
                        break;
                    case BattleEventKind.DamageApplied:
                        if (item.WasDamageImmune) break;
                        if (ImpactPresentationRules.IsReflectedDamage(item))
                        {
                            impacts.Add(item);
                            break;
                        }
                        if (item.DamageOrigin == ElementalDamageOrigin.Spread && spreadOrigins.Add(item.ImpactOriginId ?? item.TargetId))
                            StartCoroutine(_stage.SpreadBurst(item.ImpactOriginId, item.Message == "Final Spread"));
                        hitCount = Mathf.Max(hitCount, item.HitCount);
                        visible = true;
                        FloatDamageText(item, item.WasEndured ? "Patience" :
                            (item.WasBlocked ? "BLOCK\n" : "") + item.Amount.ToString("N0"),
                            item.WasEndured ? "status" : item.WasCritical ? "critical" : item.WasBlocked ? "blocked" : "damage",
                            hitCount, 1f);
                        PresentShieldDamage(item, hitCount);
                        UpdateDamageTotal(item.SourceId, (long)item.Amount);
                        impacts.Add(item);
                        break;
                    case BattleEventKind.HealApplied:
                        visible = true;
                        FloatText(item.TargetId, "+" + item.Amount.ToString("N0"), "heal", styleSourceId: item.SourceId);
                        _stage.PlayHealFeedback(item.TargetId);
                        break;
                    case BattleEventKind.RecoveryBlocked:
                        visible = true;
                        FloatRecoveryBlocked(item.TargetId);
                        break;
                    case BattleEventKind.PassiveTriggered:
                        if (ShouldPresentPassiveActivation(item))
                        {
                            visible = true;
                            if (item.EffectOrigin != EffectOrigin.SkillGrantedStatus) FloatText(item.SourceId, "Active Unique", "passive");
                            _stage.Pulse(item.SourceId, new Color(1f, .85f, .25f));
                        }
                        break;
                    case BattleEventKind.StatusApplied:
                        if (IsActionOnlyStatus(item)) break;
                        visible = true;
                        PlayStatusAnimation(item);
                        if (item.StatusOutcome == StatusApplyOutcome.Refreshed)
                            PlayStatusRefreshFeedback(item, true);
                        FloatText(item.TargetId, FeedbackName(item), "status", styleSourceId: item.SourceId);
                        if (!_stage.UsesShieldProfile(item.StatusRecipeId)) _stage.Pulse(item.TargetId, new Color(.85f, .4f, 1f));
                        break;
                    case BattleEventKind.StatusesChanged:
                        break;
                    case BattleEventKind.StatusRemoved:
                        visible = true;
                        if (item.WasStanceCancelled) impacts.Add(item);
                        else PlayStatusAnimation(item);
                        if (!string.IsNullOrEmpty(item.Message) && !IsExpiredStatusMessage(item.Message))
                        {
                            FloatText(item.TargetId, item.Message, "status");
                        }
                        break;
                    case BattleEventKind.AttackEvaded:
                        visible = true;
                        FloatText(item.TargetId, item.Message == "Invincible" ? "Invincible" : "Evade", "evade");
                        break;
                    case BattleEventKind.StatusImmuned:
                        visible = true;
                        FloatText(item.TargetId, "Immunity", "immunity");
                        _stage.Pulse(item.TargetId, new Color(1f, 0.85f, 0.4f));
                        break;
                    case BattleEventKind.StatusWeaker:
                        visible = true;
                        PlayStatusRefreshFeedback(item, false);
                        break;
                }
            }
            long reflectionTotal = 0;
            foreach (var reflection in impacts.Where(ImpactPresentationRules.IsReflectedDamage)
                .GroupBy(item => item.TargetId))
            {
                var last = reflection.Last();
                UpdateDisplayedHud(reflection.Key, last);
                var verticalOffset = 0f;
                foreach (var tick in reflection.GroupBy(item => (item.DamageFamily, item.DamageElement)))
                {
                    var amount = tick.Sum(item =>
                        item.ReflectionContributions?.Sum(contribution => (long)contribution.Amount) ?? item.Amount);
                    reflectionTotal += amount;
                    var element = tick.Key.DamageElement;
                    var type = element == ElementId.None ? tick.Key.DamageFamily.ToString() : element.ToString();
                    var caption = type.ToUpperInvariant() + " REFLECT";
                    var first = tick.First();
                    FloatText(reflection.Key, caption + "\n" + amount.ToString("N0"), "damage",
                        element: element, styleSourceId: first.ImpactOriginId ?? first.SourceId, verticalOffset: verticalOffset);
                    verticalOffset += .7f;
                }
                PresentShieldDamage(reflection.Key, reflection.Sum(item => item.ShieldLost), last.ShieldAfter, 1, 1f);
                visible = true;
            }
            if (reflectionTotal > 0)
            {
                if (_resolvingTeamStatuses) UpdateDamageTotal(null, reflectionTotal);
                else ShowDamageTotal(reflectionTotal, "TOTAL REFLECT DAMAGE");
            }
            return (impacts, hitCount, visible);
        }

        private static float HitImpactScale(int hitCount) => hitCount > 3
            ? Mathf.Clamp(.72f / hitCount / .28f, .1f, 1f) : 1f;

        private static bool UsesAreaCamera(CardState card, IReadOnlyList<string> targets) =>
            card?.TargetScope == EffectTargetScope.AllEnemies || card?.TargetScope == EffectTargetScope.AllAllies ||
            targets?.Count > 1;

        private IEnumerator PlayPendingCounterMotion()
        {
            var counter = _pendingCounterMotion;
            _pendingCounterMotion = null;
            if (counter == null) yield break;
            yield return _stage.PlayCounterAction();
        }

        private IEnumerator PlayPendingActionMotion()
        {
            var action = _pendingActionMotion;
            _pendingActionMotion = null;
            if (action == null) yield break;
            HideExecutionActorVisuals(action.SourceId);
            if (action.Card?.Kind == CardKind.Ultimate)
            {
                if (_fighterBillboards.TryGetValue(action.SourceId, out var hud) && hud != null)
                    yield return hud.WaitForPowerGaugeDepletion();
                yield return UltimateCutIn(action);
            }
            _stage.ReserveImpactTargets(action.SourceId, _actionFeedbackTargets, _actionFramingReaction);
            if (_profilePlayback?.CanPlay(action) == true) { yield return _profilePlayback.BeginAction(action); yield break; }
            yield return _stage.PlayWindUp();
            var targetIds = action.TargetIds != null && action.TargetIds.Count > 0
                ? action.TargetIds : new List<string> { action.TargetId };
            var category = CardRules.GetEffectCategory(action.Card);
            var area = UsesAreaCamera(action.Card, targetIds);
            if (action.HitCount > 0)
                yield return _stage.BeginDamageAttack(action.SourceId, targetIds, action.HitCount, action.AttackRange,
                    area, _actionFramingReaction);
            else if (action.Card != null && (category == CardCategory.Recovery || category == CardCategory.Debuff ||
                category == CardCategory.Buff || category == CardCategory.Stance))
                yield return _stage.SupportAction(action.SourceId, targetIds, category);
            else if (area)
                yield return _stage.AttackArea(action.SourceId, targetIds, category == CardCategory.AttackDebuff);
            else
                yield return _stage.Attack(action.SourceId, action.TargetId, category == CardCategory.AttackDebuff);
        }

        private IEnumerator PresentEvent(BattleEvent item)
        {
            if (ApplyAlreadyPresentedEnemyHandEvent(item)) yield break;
            if (TryStageEnemyHandChange(item)) yield break;
            yield return PresentEventCore(item);
        }

        private static List<BattleEvent> CollectRankChanges(IReadOnlyList<BattleEvent> events, ref int index)
        {
            var first = events[index];
            var changes = new List<BattleEvent> { first };
            while (index + 1 < events.Count)
            {
                var next = events[index + 1];
                if (next.Kind != BattleEventKind.CardRankChanged || next.SourceId != first.SourceId ||
                    next.RootActionId != first.RootActionId || next.ResolvedInDraft != first.ResolvedInDraft) break;
                changes.Add(next);
                index++;
            }
            return changes;
        }

        private void PresentRankChanges(List<BattleEvent> changes)
        {
            var sides = new HashSet<TeamSide>();
            var cardTargets = new List<(string CardId, TeamSide Side, bool Up)>();
            var anyUp = false;
            var anyChange = false;
            foreach (var item in changes)
            {
                ApplyAlreadyPresentedEnemyHandEvent(item);
                BattlePlaybackState.Apply(_displayState, item);
                var ownerId = item.Card?.OwnerFighterId ?? item.TargetId ?? item.SourceId;
                var owner = _displayState.Player.FindFighter(ownerId) ?? _displayState.Opponent.FindFighter(ownerId);
                if (owner == null) continue;
                var up = item.Message?.Contains("decreased") != true;
                sides.Add(owner.Side);
                anyChange = true;
                anyUp |= up;
                if (!string.IsNullOrEmpty(item.CardId))
                    cardTargets.Add((item.CardId, owner.Side, up));
                if (owner.Side == TeamSide.Opponent)
                {
                    // Keep the visible hand current while earlier layout changes finish playing back.
                    CardRules.ApplyRankChange(_enemyRealigningHand?.Find(card => card.Id == item.CardId), item);
                    foreach (var step in _enemyHandRealignSteps)
                        CardRules.ApplyRankChange(step.HandAfter.Find(card => card.Id == item.CardId), item);
                }
                RefreshPlannedCardRank(item, owner);
            }
            foreach (var side in sides) RenderHand(side);
            RefreshPlayerActionSlotAvailability();
            var animatedViews = new HashSet<VisualElement>();
            foreach (var (cardId, side, up) in cardTargets)
            {
                if (HandCardViews(side).TryGetValue(cardId, out var handView) && handView != null && animatedViews.Add(handView))
                    StartCoroutine(PlayCardRankVfx(handView, up));
                var plannedView = FindPlannedCardView(cardId, side);
                if (plannedView != null && animatedViews.Add(plannedView))
                    StartCoroutine(PlayCardRankVfx(plannedView, up));
            }
            if (anyChange) _stage?.PlayCue(anyUp ? SfxCue.CardRankUp : SfxCue.CardRankDown);
        }

        private void PresentBeforeActionEvent(BattleEvent item)
        {
            if (ApplyAlreadyPresentedEnemyHandEvent(item)) return;
            if (item.Kind == BattleEventKind.FighterDefeated)
            {
                PresentDefeat(item);
                return;
            }
            SettleCardGaugePreview(item);
            BattlePlaybackState.Apply(_displayState, item);
            switch (item.Kind)
            {
                case BattleEventKind.PowerGaugeChanged:
                    UpdateDisplayedHud(item.TargetId, item);
                    PlayPowerGaugeFeedback(item);
                    break;
                case BattleEventKind.EntityCreated:
                    StartCoroutine(_stage.Entities.Create(item, _displayState));
                    break;
                case BattleEventKind.EntityActionStarted:
                    StartCoroutine(_stage.Entities.BeginAction(item, _displayState));
                    break;
                case BattleEventKind.EntityActionEnded:
                    StartCoroutine(_stage.Entities.EndAction(item));
                    break;
                case BattleEventKind.EntityAbsorbedDamage:
                    StartCoroutine(_stage.Entities.Absorb(item));
                    break;
                case BattleEventKind.EntityRemoved:
                    StartCoroutine(_stage.Entities.Remove(item));
                    break;
                case BattleEventKind.CardDrawn:
                case BattleEventKind.CardsMerged:
                case BattleEventKind.CardRemoved:
                {
                    var ownerId = item.Card?.OwnerFighterId ?? item.TargetId ?? item.SourceId;
                    var owner = _displayState.Player.FindFighter(ownerId) ?? _displayState.Opponent.FindFighter(ownerId);
                    if (owner != null) RenderHand(owner.Side);
                    UpdateDisplayedHud(ownerId);
                    break;
                }
                case BattleEventKind.ReserveEntered:
                    RefreshWorldViews();
                    _stage.RememberPose(item.SourceId);
                    FloatText(item.SourceId, "SUB ENTER", "status");
                    StartCoroutine(_stage.EnterFromSky(item.SourceId));
                    break;
                case BattleEventKind.FighterRevived:
                    RefreshWorldViews();
                    UpdateDisplayedHud(item.SourceId, item);
                    FloatText(item.SourceId, "REVIVE", "passive");
                    StartCoroutine(_stage.ReviveAtOriginalPosition(item.SourceId, item.Message));
                    break;
            }
        }

        private IEnumerator PresentEventCore(BattleEvent item, List<CardState> enemyHandAfter = null)
        {
            switch (item.Kind)
            {
                case BattleEventKind.EntityCreated:
                {
                    var previous = PresentationPhase;
                    SetPhase(BattlePresentationPhase.ResolvingSummon);
                    BattlePlaybackState.Apply(_displayState, item);
                    yield return _stage.Entities.Create(item, _displayState);
                    SetPhase(previous);
                    yield break;
                }
                case BattleEventKind.EntityActionStarted:
                    _entityPhaseStack.Push(PresentationPhase);
                    SetPhase(BattlePresentationPhase.ResolvingSummon);
                    BattlePlaybackState.Apply(_displayState, item);
                    yield return _stage.Entities.BeginAction(item, _displayState);
                    yield break;
                case BattleEventKind.EntityActionEnded:
                    BattlePlaybackState.Apply(_displayState, item);
                    yield return _stage.Entities.EndAction(item);
                    SetPhase(_entityPhaseStack.Count > 0 ? _entityPhaseStack.Pop() : BattlePresentationPhase.ResolvingStatus);
                    yield break;
                case BattleEventKind.EntityAbsorbedDamage:
                    BattlePlaybackState.Apply(_displayState, item);
                    yield return _stage.Entities.Absorb(item);
                    yield break;
                case BattleEventKind.EntityRemoved:
                    BattlePlaybackState.Apply(_displayState, item);
                    yield return _stage.Entities.Remove(item);
                    yield break;
                case BattleEventKind.ElementalReactionTriggered:
                    StartCoroutine(PresentReactionFeedback(item));
                    yield break;
                case BattleEventKind.BattleStarted: yield break;
                case BattleEventKind.HitStarted:
                    _hitWindow = true;
                    if (_stage.IsCounterActive) { yield return _stage.CounterHit(item.HitIndex, item.TargetIds); yield break; }
                    if (_profilePlayback?.LiveActive == true) { yield return _profilePlayback.WaitContact(item.HitIndex); yield break; }
                    yield return _stage.DamageHit(item.HitIndex, item.TargetIds);
                    yield break;
                case BattleEventKind.ActionTiming:
                    _hitWindow = item.Timing == CardEffectTiming.Damaging;
                    if (_hitWindow && _pendingGaugeCard != null)
                    {
                        _pendingGaugeCard = null;
                        RefreshGaugePreviews();
                    }
                    if (item.Timing == CardEffectTiming.Damaging && _pendingCounterMotion != null)
                        yield return PlayPendingCounterMotion();
                    else if (item.Timing == CardEffectTiming.Damaging && _pendingActionMotion != null)
                        yield return PlayPendingActionMotion();
                    else if (item.Timing == CardEffectTiming.AfterDamage)
                    {
                        if (_ultimateHudHidden) SetUltimateHud(false);
                        yield return _stage.WaitForLastHit();
                        _stage.ReleaseHeldTargetReactions();
                        yield return _stage.WaitForDefeatAnimations();
                    }
                    else if (item.Timing == CardEffectTiming.AfterAction)
                    {
                        if (_stage.IsCounterActive)
                        {
                            _damageTotalActionOpen = false;
                            _stage.ReleaseHeldTargetReactions();
                            yield return _stage.RecoverCounter();
                            yield return WaitForFeedback();
                        }
                        else
                        {
                            yield return FinishActionVisual();
                        }
                    }
                    // Damaging/AfterDamage are barriers: do not batch across a hit boundary.
                    yield break;
                case BattleEventKind.ActionCompleted:
                    BattlePlaybackState.Apply(_displayState, item);
                    yield return FinishActionVisual();
                    yield return SettleEnemyHand();
                    if (_isExecutionOverlayVisible) yield return AnimateExecutionExit();
                    if (!_hasQueuedCardExecution && _targetReticle != null) _targetReticle.SetVisible(false);
                    yield return _stage.CompleteExecution(_hasQueuedCardExecution, _displayState.ActingSide);
                    yield break;
                case BattleEventKind.StatusResolutionStarted:
                    yield return FinishActionVisual();
                    if (_isExecutionOverlayVisible) yield return AnimateExecutionExit();
                    ResetDamageTotal();
                    _resolvingTeamStatuses = true;
                    SetPhase(BattlePresentationPhase.ResolvingStatus);
                    if (_targetReticle != null) _targetReticle.SetVisible(false);
                    // End-turn effects settle with their owner still on screen. The incoming
                    // side's camera/banner already switched at TurnEnded/TurnStarted.
                    if (item.Message != null && item.Message.StartsWith("Turn-end"))
                        yield return ReturnToPlanningAndRestore(_displayState.ActingSide, .35f);
                    yield break;
                case BattleEventKind.StatusResolutionEnded:
                    yield return WaitForFeedback();
                    if (_damageTotalAmount > 0) _damageTotalLastImpact = Time.realtimeSinceStartup;
                    _resolvingTeamStatuses = false;
                    yield break;
                case BattleEventKind.PassiveStatsChanged:
                case BattleEventKind.PowerGaugeChanged:
                case BattleEventKind.StatusesChanged:
                    SettleCardGaugePreview(item);
                    BattlePlaybackState.Apply(_displayState, item);
                    UpdateDisplayedHud(item.TargetId, item);
                    RefreshCardAvailability(item.TargetId);
                    PlayPowerGaugeFeedback(item);
                    yield break;
                case BattleEventKind.ElementStatusesChanged:
                    BattlePlaybackState.Apply(_displayState, item);
                    UpdateDisplayedHud(item.TargetId, item);
                    yield break;
                case BattleEventKind.ElementStatusApplied:
                    BattlePlaybackState.Apply(_displayState, item);
                    UpdateDisplayedHud(item.TargetId, item);
                    FloatText(item.TargetId, item.DamageElement.ToString(), "status", element: item.DamageElement, styleSourceId: item.SourceId);
                    _stage.Pulse(item.TargetId, GenshinCombatTextStyle.ElementColor(item.DamageElement));
                    _stage.PlayCue(SfxCue.ElementApplied);
                    yield break;
                case BattleEventKind.StatusApplied:
                    BattlePlaybackState.Apply(_displayState, item);
                    UpdateDisplayedHud(item.TargetId, item);
                    RefreshCardAvailability(item.TargetId);
                    if (IsActionOnlyStatus(item)) yield break;
                    PlayStatusAnimation(item);
                    var statusName = FeedbackName(item);
                    if (item.ShieldChanged && item.ShieldAfter > 0) _stage.ShieldActivated(item.TargetId, item.StatusRecipeId);
                    else if (!_stage.UsesShieldProfile(item.StatusRecipeId)) _stage.Pulse(item.TargetId, new Color(.85f, .4f, 1f));
                    if (item.StatusOutcome == StatusApplyOutcome.Refreshed)
                        PlayStatusRefreshFeedback(item, true);
                    FloatText(item.TargetId, statusName, "status", styleSourceId: item.SourceId);
                    yield break;
                case BattleEventKind.StatusRemoved:
                    BattlePlaybackState.Apply(_displayState, item);
                    UpdateDisplayedHud(item.TargetId, item);
                    RefreshCardAvailability(item.TargetId);
                    if (!string.IsNullOrEmpty(item.Message) && !IsExpiredStatusMessage(item.Message))
                    {
                        FloatText(item.TargetId, item.Message, "status");
                    }
                    if (item.WasStanceCancelled) yield return _stage.ReactMultiple(new[] { item }, waitForCompletion: !_hitWindow && _pendingActionMotion == null);
                    yield break;
                case BattleEventKind.AttackEvaded:
                    FloatText(item.TargetId, item.Message == "Invincible" ? "Invincible" : "Evade", "evade");
                    yield break;
                case BattleEventKind.StatusImmuned:
                    FloatText(item.TargetId, "Immunity", "immunity");
                    _stage.Pulse(item.TargetId, new Color(1f, 0.85f, 0.4f));
                    yield break;
                case BattleEventKind.StatusWeaker:
                    PlayStatusRefreshFeedback(item, false);
                    yield break;
                case BattleEventKind.CardRemoved:
                    var removedOwnerId = item.Card?.OwnerFighterId ?? item.TargetId ?? item.SourceId;
                    var removedOwner = _displayState.Player.FindFighter(removedOwnerId) ?? _displayState.Opponent.FindFighter(removedOwnerId);
                    var removedSide = removedOwner?.Side ?? TeamSide.Player;
                    var removedViews = HandCardViews(removedSide);
                    var handPositions = CaptureHandPositions(removedSide);
                    if (removedViews.TryGetValue(item.CardId ?? string.Empty, out var removedView) && removedView != null)
                    {
                        removedView.BringToFront();
                        _stage.PlayCue(SfxCue.CardRemoved);
                        yield return BattleStagePresenter.Tween(.2f, t =>
                        {
                            removedView.style.translate = new Translate(0, -26 * t);
                            removedView.style.scale = new Scale(Vector3.one * (1 - .28f * t));
                            removedView.style.opacity = 1 - t;
                        });
                    }
                    ApplyHandPresentationEvent(item, enemyHandAfter);
                    RenderHand(removedSide);
                    yield return ReflowHand(handPositions, null, removedSide);
                    SyncUltimateReady();
                    yield break;
                case BattleEventKind.PassiveTriggered:
                    if (ShouldPresentPassiveActivation(item))
                    {
                        if (item.EffectOrigin != EffectOrigin.SkillGrantedStatus) FloatText(item.SourceId, "Active Unique", "passive");
                        _stage.Pulse(item.SourceId, new Color(1f, .85f, .25f));
                        _stage.PlayCue(SfxCue.PassiveTriggered);
                        yield return new WaitForSecondsRealtime(.35f);
                    }
                    yield break;
                case BattleEventKind.TurnPlanCommitted:
                    yield return PresentCommittedPlan(item);
                    yield break;
                case BattleEventKind.LateGameWarning:
                    yield return PresentLateGameWarning(item);
                    yield break;
                case BattleEventKind.TurnStarted:
                    yield return FinishActionVisual();
                    yield return SettleEnemyHand();
                    BattlePlaybackState.Apply(_displayState, item);
                    _stage?.ResetDraftStances();
                    RefreshLateGameHud();
                    _executionIndex = -1;
                    ClearExecution();
                    ClearEnemyPlan();
                    RefreshGaugePreviews();
                    if (_turnChangePresented) _turnChangePresented = false;
                    else
                    {
                        SetPhase(BattlePresentationPhase.TurnSwitch);
                        yield return PresentTurnChange(_displayState.ActingSide);
                        if (_displayState.ActingSide == TeamSide.Opponent)
                            yield return new WaitForSecondsRealtime(0.75f);
                    }
                    yield return _stage.PresentDisabledTurn(_displayState, _displayState.ActingSide);
                    yield break;
                case BattleEventKind.TurnEnded:
                    yield return SettleEnemyHand();
                    BattlePlaybackState.Apply(_displayState, item);
                    _stage?.ResetDraftStances();
                    _suppressDraftCardPlayback = false;
                    _executionIndex = -1;
                    ClearExecution();
                    ClearEnemyPlan();
                    RefreshGaugePreviews();
                    var incomingSide = _displayState.ActingSide == TeamSide.Player ? TeamSide.Opponent : TeamSide.Player;
                    _turnChangePresented = true;
                    SetPhase(BattlePresentationPhase.TurnSwitch);
                    yield return RecoverExecutionActorVisuals();
                    yield return PresentTurnChange(incomingSide);
                    if (incomingSide == TeamSide.Opponent)
                        yield return new WaitForSecondsRealtime(0.75f);
                    yield break;
                case BattleEventKind.CardDrawn:
                case BattleEventKind.CardsMerged:
                case BattleEventKind.CardMoved:
                    if (item.Kind == BattleEventKind.CardMoved) AdvanceExecution(item);
                    if (_suppressDraftCardPlayback && _displayState.Player.FindFighter(item.SourceId) != null)
                    {
                        if (item.Kind == BattleEventKind.CardMoved) yield break;
                        if (item.Kind == BattleEventKind.CardsMerged &&
                            !_displayState.Player.Hand.Exists(card => card.Id == item.ConsumedCardId)) yield break;
                    }
                    if (_hitWindow && enemyHandAfter == null && item.Kind == BattleEventKind.CardsMerged)
                    {
                        var mergeOwner = _displayState.Player.FindFighter(item.SourceId) ?? _displayState.Opponent.FindFighter(item.SourceId);
                        BattlePlaybackState.Apply(_displayState, item);
                        if (mergeOwner != null) RenderHand(mergeOwner.Side);
                        yield break;
                    }
                    yield return AnimateCardEventCore(item, false, enemyHandAfter);
                    yield break;
                case BattleEventKind.CounterStarted:
                    ResetDamageTotal(true);
                    yield return WaitForFeedback();
                    yield return RecoverExecutionActorVisuals();
                    if (_isExecutionOverlayVisible) yield return AnimateExecutionExit();
                    var counterUser = _displayState.Player.FindFighter(item.SourceId) ?? _displayState.Opponent.FindFighter(item.SourceId);
                    var counterCategory = CardRules.GetEffectCategory(item.Card);
                    var counterTargets = item.TargetIds != null && item.TargetIds.Count > 0
                        ? item.TargetIds : new List<string> { item.TargetId };
                    if (item.Card != null && (item.Message == "FOLLOW-UP" || item.Message == "CHASE" || item.Message == "GENERATED CAST"))
                    {
                        _generatedCastNormalExecutionDepth++;
                        _pendingActionMotion = item;
                        if (item.Message == "FOLLOW-UP" || item.Message == "CHASE")
                            FloatText(item.SourceId, "FOLLOW-UP", "passive");
                        DisplayCardExecution(item.Card, counterUser);
                        SetPhase(BattlePresentationPhase.CardExecution);
                        UpdateDisplayedHud(item.SourceId);
                        if (_executionOverlay != null) yield return AnimateExecutionEnter();
                        yield return _stage.BeginExecution(item.SourceId, item.TargetId, item.Card.Rank,
                            item.Card.Kind == CardKind.Ultimate, counterCategory, counterTargets,
                            UsesAreaCamera(item.Card, counterTargets),
                            item.Card.TargetScope == EffectTargetScope.Self, prepareBeforeAction: true);
                        yield break;
                    }
                    _counterCue?.RemoveFromHierarchy();
                    _counterCue = new VisualElement();
                    _counterCue.AddToClassList("counter-cue");
                    _counterCue.Add(new Image { sprite = LoadCharacter(counterUser.Definition.Id)?.FighterIcon });
                    _counterCue.Add(new Label("COUNTER · " + counterUser.Definition.DisplayName));
                    _effectsLayer.Add(_counterCue);
                    _stage.PlayCue(SfxCue.CounterActivate);
                    FloatText(item.SourceId, "COUNTER", "passive");
                    yield return new WaitForSecondsRealtime(.28f);
                    yield return _stage.BeginCounter(item.SourceId, counterTargets, item.CounterIsTeamWide,
                        item.CounterAnimation, item.AttackRange, counterCategory, item.HitCount, _displayState.ActingSide);
                    _pendingCounterMotion = item;
                    yield break;
                case BattleEventKind.CounterEnded:
                    if (_generatedCastNormalExecutionDepth > 0)
                    {
                        _generatedCastNormalExecutionDepth--;
                        _damageTotalActionOpen = false;
                        _pendingActionMotion = null;
                        yield return FinishActionVisual();
                        if (_isExecutionOverlayVisible) yield return AnimateExecutionExit();
                        if (!_hasQueuedCardExecution && _targetReticle != null) _targetReticle.SetVisible(false);
                        yield return _stage.CompleteExecution(_hasQueuedCardExecution || _generatedCastNormalExecutionDepth > 0, _displayState.ActingSide);
                        yield break;
                    }
                    _damageTotalActionOpen = false;
                    _pendingCounterMotion = null;
                    _stage.ReleaseHeldTargetReactions();
                    yield return _stage.RecoverCounter();
                    yield return _stage.WaitForDefeatAnimations();
                    yield return WaitForFeedback();
                    _counterCue?.RemoveFromHierarchy(); _counterCue = null;
                    yield break;
                case BattleEventKind.CardPlayed:
                    ResetDamageTotal(true);
                    yield return WaitForFeedback();
                    yield return RecoverExecutionActorVisuals();
                    if (_isExecutionOverlayVisible) yield return AnimateExecutionExit();
                    _pendingActionMotion = item;
                    AdvanceExecution(item);
                    var playedOwner = _displayState.Player.FindFighter(item.SourceId) ?? _displayState.Opponent.FindFighter(item.SourceId);
                    if (playedOwner?.Side == TeamSide.Opponent && _enemyDraftHand == null)
                    {
                        SetPhase(BattlePresentationPhase.DeckRealign);
                        yield return AnimateEnemyCardUse(item);
                    }
                    else
                    {
                        BattlePlaybackState.Apply(_displayState, item);
                        RenderHand(playedOwner?.Side ?? TeamSide.Player);
                    }
                    SetPhase(BattlePresentationPhase.CardExecution);
                    UpdateDisplayedHud(item.SourceId);
                    if (_executionOverlay != null)
                    {
                        yield return AnimateExecutionEnter();
                    }
                    var targetIds = item.TargetIds != null && item.TargetIds.Count > 0
                        ? item.TargetIds : new List<string> { item.TargetId };
                    var effectCategory = CardRules.GetEffectCategory(item.Card);
                    yield return _stage.BeginExecution(item.SourceId, item.TargetId, item.Card?.Rank ?? 1,
                        item.Card?.Kind == CardKind.Ultimate, effectCategory, targetIds,
                        UsesAreaCamera(item.Card, targetIds),
                        item.Card?.TargetScope == EffectTargetScope.Self, prepareBeforeAction: true);
                    yield break;
                case BattleEventKind.DamageApplied:
                    if (item.WasDamageImmune)
                    {
                        BattlePlaybackState.Apply(_displayState, item);
                        UpdateDisplayedHud(item.TargetId, item);
                        yield break;
                    }
                    _stage.ActorStatusDamageFeedback(item);
                    BattlePlaybackState.Apply(_displayState, item);
                    UpdateDisplayedHud(item.TargetId, item);
                    if (item.StatusesAfter != null) RefreshCardAvailability(item.TargetId);
                    var textLifetimeScale = item.HitCount > 3
                        ? Mathf.Clamp((1.2f / Mathf.Sqrt(item.HitCount)) / 1.45f, .65f, 1f) : 1f;
                    if (item.WasEndured)
                    {
                        FloatDamageText(item, "Patience", "status", item.HitCount, textLifetimeScale);
                    }
                    else
                    {
                        var caption = (item.WasBlocked ? "BLOCK\n" : "") + item.Amount.ToString("N0");
                        FloatDamageText(item, caption, item.WasCritical ? "critical" : item.WasBlocked ? "blocked" : "damage", item.HitCount, textLifetimeScale);
                    }
                    if (!item.WasEndured || _resolvingTeamStatuses) UpdateDamageTotal(item.SourceId, item.Amount);
                    PresentShieldDamage(item, item.HitCount, textLifetimeScale);
                    yield return _stage.ReactMultiple(new[] { item }, HitImpactScale(item.HitCount), waitForCompletion: !_hitWindow);
                    if (eventDelay > 0) yield return new WaitForSecondsRealtime(eventDelay);
                    if (_isExecutionOverlayVisible)
                    {
                        yield return new WaitForSecondsRealtime(0.12f);
                        yield return AnimateExecutionExit();
                    }
                    yield break;
                case BattleEventKind.HealApplied:
                    BattlePlaybackState.Apply(_displayState, item);
                    UpdateDisplayedHud(item.TargetId, item);
                    FloatText(item.TargetId, "+" + item.Amount.ToString("N0"), "heal", styleSourceId: item.SourceId);
                    _stage.PlayHealFeedback(item.TargetId);
                    if (eventDelay > 0) yield return new WaitForSecondsRealtime(eventDelay);
                    yield break;
                case BattleEventKind.RecoveryBlocked:
                    FloatRecoveryBlocked(item.TargetId);
                    yield break;
                case BattleEventKind.FighterDefeated:
                    PresentDefeat(item);
                    yield break;
                case BattleEventKind.ReserveEntered:
                    BattlePlaybackState.Apply(_displayState, item);
                    RefreshWorldViews();
                    yield return _stage.EnterFromSky(item.SourceId);
                    _stage.RememberPose(item.SourceId);
                    FloatText(item.SourceId, "SUB ENTER", "status");
                    yield return new WaitForSecondsRealtime(.2f);
                    yield break;
                case BattleEventKind.FighterRevived:
                    BattlePlaybackState.Apply(_displayState, item);
                    RefreshWorldViews();
                    UpdateDisplayedHud(item.SourceId, item);
                    FloatText(item.SourceId, "REVIVE", "passive");
                    yield return _stage.ReviveAtOriginalPosition(item.SourceId, item.Message);
                    yield return new WaitForSecondsRealtime(.15f);
                    yield break;
                case BattleEventKind.ActionFizzled:
                    BattlePlaybackState.Apply(_displayState, item);
                    AdvanceExecution(item);
                    if (_isExecutionOverlayVisible) yield return AnimateExecutionExit();
                    if (_executionLabel != null) _executionLabel.text = "SKIPPED · " + item.Message;
                    if (item.Message == HealingCardBlockedMessage)
                        FloatText(item.SourceId, HealingCardBlockedMessage, "status");
                    _stage.FlinchIfDisabled(item.SourceId);
                    yield return new WaitForSecondsRealtime(.45f);
                    if (_executionEvents.Count > 0 && _executionIndex >= _executionEvents.Count)
                    {
                        if (_targetReticle != null) _targetReticle.SetVisible(false);
                        yield return ReturnToPlanningAndRestore(_displayState.ActingSide, .4f);
                    }
                    yield break;
                case BattleEventKind.BattleCompleted:
                    BattlePlaybackState.Apply(_displayState, item);
                    _stage?.ResetDraftStances();
                    yield return FinishActionVisual();
                    yield return SettleEnemyHand();
                    ClearEnemyPlan();
                    yield return RecoverExecutionActorVisuals();
                    yield return new WaitForSecondsRealtime(.45f);
                    yield break;
            }
        }

        private void PresentDefeat(BattleEvent item)
        {
            _profilePlayback?.Record(item);
            if (_fighterBillboards.TryGetValue(item.SourceId, out var hud) && hud != null) hud.gameObject.SetActive(false);
            if (_targetReticle != null) _targetReticle.SetVisible(false);
            if (!_koSequenceActive && !_koSequenceCompleted)
                FloatText(item.SourceId, "DEFEATED", "status");
            _stage.BeginDefeat(item.SourceId);
            BattlePlaybackState.Apply(_displayState, item);
            SyncUltimateReady();
            if (_preferredTargetId == item.SourceId) _preferredTargetId = null;
            RenderHand();
            RenderEnemyHand();
        }

        private bool IsSameTeam(string fighterIdA, string fighterIdB)
        {
            if (string.IsNullOrEmpty(fighterIdA) || string.IsNullOrEmpty(fighterIdB)) return false;
            if (fighterIdA == fighterIdB) return true;
            var a = _displayState?.Player?.FindFighter(fighterIdA) ?? _displayState?.Opponent?.FindFighter(fighterIdA);
            var b = _displayState?.Player?.FindFighter(fighterIdB) ?? _displayState?.Opponent?.FindFighter(fighterIdB);
            return a != null && b != null && a.Side == b.Side;
        }

        private void UpdateDamageTotal(string ownerId, long appliedDamage)
        {
            if (appliedDamage <= 0) return;
            if (!_resolvingTeamStatuses)
            {
                if (string.IsNullOrEmpty(ownerId)) return;
                if (string.IsNullOrEmpty(_damageTotalOwnerId))
                {
                    _damageTotalOwnerId = ownerId;
                    _damageTotalAmount = 0;
                }
                else if (_damageTotalOwnerId != ownerId && !(_damageTotalActionOpen && IsSameTeam(_damageTotalOwnerId, ownerId)))
                {
                    _damageTotalOwnerId = ownerId;
                    _damageTotalAmount = 0;
                }
            }
            _damageTotalAmount = System.Math.Min(long.MaxValue - appliedDamage, _damageTotalAmount) + appliedDamage;
            ShowDamageTotal(_damageTotalAmount, "TOTAL DAMAGE");
        }

        private void ShowDamageTotal(long amount, string title)
        {
            EnsureDamageTotal();
            _damageTotalLastImpact = Time.realtimeSinceStartup;
            if (_damageTotalLabel != null)
            {
                _damageTotalTitle.text = title;
                _damageTotalLabel.text = amount.ToString("N0");
                // Preserve every digit for large totals; no ellipsis or numeric rounding.
                var width = Mathf.Clamp(_effectsLayer.resolvedStyle.width * .36f, 160f, 292f);
                _damageTotalElement.style.width = width;
                _damageTotalLabel.style.fontSize = Mathf.Min(64f, width / Mathf.Max(1f, _damageTotalLabel.text.Length * .62f));
                _damageTotalElement.style.display = DisplayStyle.Flex;
                _damageTotalElement.style.opacity = 1f;
            }
            if (damageTotalPanel != null) damageTotalPanel.SetActive(false);
            if (_damageTotalHideCoroutine != null) StopCoroutine(_damageTotalHideCoroutine);
            _damageTotalHideCoroutine = StartCoroutine(HideDamageTotalAfterDelay());
        }

        private IEnumerator HideDamageTotalAfterDelay()
        {
            yield return BattleStagePresenter.Tween(.2f, t =>
            {
                if (_damageTotalElement == null) return;
                _damageTotalElement.style.scale = new Scale(Vector3.one * (1f + .16f * Mathf.Sin(t * Mathf.PI)));
                _damageTotalElement.style.translate = new Translate(0, -5f * Mathf.Sin(t * Mathf.PI));
            });
            while (_damageTotalActionOpen || _resolvingTeamStatuses ||
                Time.realtimeSinceStartup < _damageTotalLastImpact + 1.35f) yield return null;
            yield return BattleStagePresenter.Tween(.22f, t =>
            {
                if (_damageTotalElement != null) _damageTotalElement.style.opacity = 1f - t;
            });
            if (_damageTotalElement != null) _damageTotalElement.style.display = DisplayStyle.None;
            _damageTotalHideCoroutine = null;
        }

        private IEnumerator PresentDamageBatch(IReadOnlyList<BattleEvent> batch)
        {
            var impacts = new List<BattleEvent>();
            foreach (var item in batch)
            {
                BattlePlaybackState.Apply(_displayState, item);
                UpdateDisplayedHud(item.TargetId, item);
                if (item.WasDamageImmune) continue;
                if (item.WasEndured)
                {
                    FloatDamageText(item, "Patience", "status");
                }
                else
                {
                    var caption = (item.WasBlocked ? "BLOCK\n" : "") + item.Amount.ToString("N0");
                    FloatDamageText(item, caption, item.WasCritical ? "critical" : item.WasBlocked ? "blocked" : "damage");
                }
                if (!item.WasEndured || _resolvingTeamStatuses)
                    UpdateDamageTotal(item.SourceId, item.Amount);
                PresentShieldDamage(item);
                impacts.Add(item);
            }

            if (impacts.Count > 0) yield return _stage.ReactMultiple(impacts);
            if (eventDelay > 0) yield return new WaitForSecondsRealtime(eventDelay);
            if (_isExecutionOverlayVisible)
            {
                yield return new WaitForSecondsRealtime(0.12f);
                yield return AnimateExecutionExit();
            }
        }

        private IEnumerator PresentHealBatch(IReadOnlyList<BattleEvent> batch)
        {
            foreach (var item in batch)
            {
                BattlePlaybackState.Apply(_displayState, item);
                UpdateDisplayedHud(item.TargetId, item);
                FloatText(item.TargetId, "+" + item.Amount.ToString("N0"), "heal", styleSourceId: item.SourceId);
                _stage.PlayHealFeedback(item.TargetId);
            }
            if (eventDelay > 0) yield return new WaitForSecondsRealtime(eventDelay);
        }

        private IEnumerator PresentPassiveBatch(IReadOnlyList<BattleEvent> batch)
        {
            foreach (var item in batch)
            {
                if (!ShouldPresentPassiveActivation(item)) continue;
                if (item.EffectOrigin != EffectOrigin.SkillGrantedStatus) FloatText(item.SourceId, "Active Unique", "passive");
                _stage.Pulse(item.SourceId, new Color(1f, .85f, .25f));
            }
            _stage.PlayCue(SfxCue.PassiveTriggered);
            yield return new WaitForSecondsRealtime(.35f);
        }

        private void UpdateDisplayedHud(string id, BattleEvent cause = null)
        {
            SyncUltimateReady();
            var fighter = _displayState.Player.FindFighter(id) ?? _displayState.Opponent.FindFighter(id);
            if (fighter == null) return;
            _stage.SyncActorVisualEffects(fighter, cause);
            if (!_fighterBillboards.TryGetValue(id, out var hud) || hud == null) return;
            var currentMaxHealth = StatusSystem.GetEffectiveStats(fighter).MaxHealth;
            hud.SetCoreHealth(fighter.Health, currentMaxHealth);
            hud.SetShield(BattleCharacterInspector.EffectiveShield(fighter), currentMaxHealth);
            var shownStatuses = CoreFighterHud.DisplayStatuses(fighter);
            foreach (var status in shownStatuses)
            {
                var parent = shownStatuses.Find(s => s.InstanceId == status.ParentInstanceId);
                if (parent == null) continue;
                status.RemainingDuration = parent.RemainingDuration;
                status.Recipe.DurationClock = parent.Recipe.DurationClock;
                status.Recipe.DefaultDuration = parent.Recipe.DefaultDuration;
            }
            hud.SetStatuses(shownStatuses);
            hud.SetElementStatuses(fighter.ElementStatuses.Instances, fighter.ElementStatuses.ReactionStatuses);
            hud.SetPassiveIndicators(fighter);

            ShowPowerGauge(hud, fighter);
        }

        private void PresentShieldDamage(BattleEvent item, int hitCount = 1, float durationScale = 1f)
        {
            if (item != null) PresentShieldDamage(item.TargetId, item.ShieldLost, item.ShieldAfter, hitCount, durationScale);
        }

        private void PresentShieldDamage(string targetId, int shieldLost, int shieldAfter, int hitCount, float durationScale)
        {
            if (shieldLost <= 0) return;
            var broken = shieldAfter <= 0;
            _stage?.ShieldImpact(targetId, broken);
        }

        private static bool IsExecutionEvent(BattleEvent item) => item.Kind == BattleEventKind.CardPlayed ||
            item.Kind == BattleEventKind.CardMoved || item.Kind == BattleEventKind.ActionFizzled;

        private void PrepareExecution(IReadOnlyList<BattleEvent> events, int start)
        {
            _executionEvents.Clear();
            for (var i = start; i < events.Count; i++)
            {
                if (events[i].Kind == BattleEventKind.TurnEnded || events[i].Kind == BattleEventKind.TurnStarted) break;
                if (IsExecutionEvent(events[i])) _executionEvents.Add(events[i]);
            }
            _executionIndex = 0;
            ClearExecution();
            var firstOwner = _executionEvents.Count == 0 ? null :
                _displayState.Player.FindFighter(_executionEvents[0].SourceId);
            if (firstOwner != null) PopulatePlayerExecutionSlots();
        }

        private void AdvanceExecution(BattleEvent item)
        {
            AdvanceEnemyPlan(item);
            for (var i = 0; i < _actionSlots.Count; i++)
            {
                var order = _actionSlots.Count - 1 - i;
                _actionSlots[i].EnableInClassList("executing", order == _executionIndex);
                _actionSlots[i].style.opacity = order < _executionIndex ? .25f : 1;
            }
            _executionIndex++;
            RefreshGaugePreviews();
            RefreshPlayerActionSlotAvailability();

            if (item.Kind == BattleEventKind.CardPlayed && item.Card != null)
            {
                var owner = _displayState.Player.FindFighter(item.SourceId) ?? _displayState.Opponent.FindFighter(item.SourceId);
                DisplayCardExecution(item.Card, owner);
            }
            else if (item.Kind == BattleEventKind.CardMoved)
            {
                DismissExecutionOverlayImmediate();
            }

            if (_executionLabel != null)
            {
                var owner = _displayState.Player.FindFighter(item.SourceId) ?? _displayState.Opponent.FindFighter(item.SourceId);
                var target = _displayState.Player.FindFighter(item.TargetId) ?? _displayState.Opponent.FindFighter(item.TargetId);
                var name = item.Kind == BattleEventKind.CardMoved ? "MOVE" : GetTooltip(item.Card, owner);
                _executionLabel.text = _executionIndex + " / " + _executionEvents.Count + "   " + name +
                    (target == null ? "" : "  →  " + ShortId(target.Definition.Id));
            }
        }

        private void DisplayCardExecution(CardState card, FighterState owner)
        {
            if (card == null || owner == null || _executionOverlay == null) return;

            var character = LoadCharacter(owner.Definition?.Id);
            var icon = GetCardIcon(card, owner);
            if (_execCardArtwork != null)
            {
                _execCardArtwork.sprite = icon;
                _execCardArtwork.tintColor = Color.white;
                _execCardArtwork.scaleMode = ScaleMode.ScaleAndCrop;
            }

            if (_execCardFace != null)
            {
                _execCardFace.style.backgroundColor = icon == null ? SlotColor(owner) : new Color(0.09f, 0.10f, 0.12f, 1f);
            }

            if (_execCardRankFrame != null)
            {
                _execCardRankFrame.image = card.Kind == CardKind.Ultimate ? rankThreeFrameTexture : RankFrameTexture(card.Rank);
                _execCardRankFrame.scaleMode = ScaleMode.StretchToFill;
                _execCardRankFrame.style.display = _execCardRankFrame.image == null ? DisplayStyle.None : DisplayStyle.Flex;
            }

            var skillType = GetCardSkillType(card, owner);
            var skillTypeSprite = LoadSkillTypeSprite(skillType);
            if (_execCardSkillType != null)
            {
                _execCardSkillType.sprite = skillTypeSprite;
                _execCardSkillType.style.display = skillTypeSprite != null ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (_execTypeIcon != null)
            {
                _execTypeIcon.sprite = skillTypeSprite;
                _execTypeIcon.style.display = skillTypeSprite != null ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (card.Kind == CardKind.Ultimate)
            {
                if (_execCardSkillSlot != null) _execCardSkillSlot.text = "ULT";
                if (_execCardHoloGlow != null) _execCardHoloGlow.style.display = DisplayStyle.Flex;
                for (var i = 0; i < _execCardStars.Count; i++)
                {
                    _execCardStars[i].EnableInClassList("active-star", true);
                }
            }
            else
            {
                if (_execCardHoloGlow != null) _execCardHoloGlow.style.display = DisplayStyle.None;
                var skillDef = owner.Definition?.Skills?.Find(item => item != null && item.Id == card.SkillId);
                if (_execCardSkillSlot != null) _execCardSkillSlot.text = skillDef != null && skillDef.Slot == 2 ? "2" : "1";
                var rank = Mathf.Clamp(card.Rank, 1, 3);
                for (var i = 0; i < _execCardStars.Count; i++)
                {
                    _execCardStars[i].EnableInClassList("active-star", i < rank);
                }
            }

            var title = GetCardTitle(card, owner, character);
            if (_execCardTitle != null) _execCardTitle.text = title;

            var (desc, keywords, statuses) = ExtractCardDetails(card, owner, character);
            if (_execCardDesc != null) _execCardDesc.text = desc;
            if (_execKeywordsDesc != null)
            {
                _execKeywordsDesc.text = keywords;
                _execKeywordsDesc.style.display = string.IsNullOrEmpty(keywords) ? DisplayStyle.None : DisplayStyle.Flex;
            }

            if (_execStatusGrid != null)
            {
                _execStatusGrid.Clear();
                foreach (var st in statuses)
                {
                    _execStatusGrid.Add(CreateStatusBadge(st));
                }
            }
        }

        private IEnumerator AnimateExecutionEnter()
        {
            if (_executionOverlay == null) yield break;
            _isExecutionOverlayVisible = true;
            _executionOverlay.style.display = DisplayStyle.Flex;
            _executionOverlay.style.opacity = 0f;
            _executionOverlay.style.translate = new Translate(-36f, 0f);
            if (_execCardContainer != null)
                _execCardContainer.style.scale = new Scale(Vector3.one * 0.9f);

            yield return BattleStagePresenter.Tween(0.22f, t =>
            {
                if (_executionOverlay == null) return;
                var ease = Mathf.Sin(t * Mathf.PI * 0.5f);
                _executionOverlay.style.opacity = Mathf.Clamp01(t * 1.5f);
                _executionOverlay.style.translate = new Translate(Mathf.Lerp(-36f, 0f, ease), 0f);
                if (_execCardContainer != null)
                    _execCardContainer.style.scale = new Scale(Vector3.one * Mathf.Lerp(0.9f, 1f, ease));
            });
        }

        private IEnumerator AnimateExecutionExit()
        {
            if (_executionOverlay == null || !_isExecutionOverlayVisible) yield break;
            _isExecutionOverlayVisible = false;

            yield return BattleStagePresenter.Tween(0.18f, t =>
            {
                if (_executionOverlay == null) return;
                var ease = t * t;
                _executionOverlay.style.opacity = 1f - t;
                _executionOverlay.style.translate = new Translate(Mathf.Lerp(0f, 30f, ease), 0f);
            });

            if (_executionOverlay != null)
            {
                _executionOverlay.style.display = DisplayStyle.None;
                _executionOverlay.style.translate = new Translate(0f, 0f);
            }
        }

        private void DismissExecutionOverlayImmediate()
        {
            _isExecutionOverlayVisible = false;
            if (_executionOverlay != null)
            {
                _executionOverlay.style.display = DisplayStyle.None;
                _executionOverlay.style.opacity = 0f;
                _executionOverlay.style.translate = new Translate(0f, 0f);
            }
        }

        private void ClearExecution()
        {
            DismissExecutionOverlayImmediate();
            _actionSlotCardEntries.Clear();
            foreach (var content in _actionContents) { content.Clear(); content.style.opacity = 1; }
            foreach (var slot in _actionSlots)
            { slot.RemoveFromClassList("executing"); slot.style.opacity = 1; slot.style.display = DisplayStyle.None; }
            foreach (var marker in _actionMarkers) marker.style.display = DisplayStyle.Flex;
            if (_executionLabel != null) _executionLabel.style.display = DisplayStyle.None;
        }

        private IEnumerator Banner(string text, bool enemy, float hold)
        {
            if (_turnBanner == null) yield break;
            var lines = (text ?? string.Empty).Split('\n');
            var turn = lines[0] == "YOUR TURN" || lines[0] == "ENEMY TURN";
            _turnBanner.EnableInClassList("turn-announcement", turn);
            _turnBanner.EnableInClassList("enemy", enemy);
            if (_turnBannerTitle != null) _turnBannerTitle.text = lines[0];
            if (_turnBannerSub != null)
            {
                _turnBannerSub.text = lines.Length > 1 ? lines[1] : "";
                _turnBannerSub.style.display = turn || lines.Length < 2 ? DisplayStyle.None : DisplayStyle.Flex;
            }
            _turnBanner.style.display = DisplayStyle.Flex;
            _turnBanner.BringToFront();
            var sign = enemy ? 1f : -1f;
            yield return BattleStagePresenter.Tween(.24f, t =>
            {
                _turnBanner.style.opacity = Mathf.Clamp01(t * 3f);
                _turnBanner.style.translate = new Translate(sign * 90f * (1 - t), 8f * (1 - t));
                _turnBanner.style.scale = new Scale(Vector3.one * Mathf.Lerp(1.15f, 1f, t));
            });
            yield return new WaitForSecondsRealtime(hold);
            yield return BattleStagePresenter.Tween(.2f, t =>
            {
                _turnBanner.style.opacity = 1f - t;
                _turnBanner.style.translate = new Translate(-sign * 45f * t, -4f * t);
            });
            _turnBanner.style.display = DisplayStyle.None;
            _turnBanner.style.scale = new Scale(Vector3.one);
            _turnBanner.style.translate = new Translate(0, 0);
        }

        private AttributeAffinity ResolveEventAffinity(BattleEvent item)
        {
            if (item == null) return AttributeAffinity.Neutral;
            if (item.Affinity != AttributeAffinity.Neutral) return item.Affinity;
            if (!string.IsNullOrEmpty(item.SourceId) && !string.IsNullOrEmpty(item.TargetId))
            {
                var src = _displayState?.Player?.FindFighter(item.SourceId) ?? _displayState?.Opponent?.FindFighter(item.SourceId);
                var tgt = _displayState?.Player?.FindFighter(item.TargetId) ?? _displayState?.Opponent?.FindFighter(item.TargetId);
                var srcAttr = src?.Definition?.AttributeId;
                if (string.IsNullOrEmpty(srcAttr) && src?.Definition != null)
                {
                    var co = LoadCharacter(src.Definition.Id);
                    if (co != null) srcAttr = "attribute." + co.FighterAttribute.ToString().ToLowerInvariant();
                }
                var tgtAttr = tgt?.Definition?.AttributeId;
                if (string.IsNullOrEmpty(tgtAttr) && tgt?.Definition != null)
                {
                    var co = LoadCharacter(tgt.Definition.Id);
                    if (co != null) tgtAttr = "attribute." + co.FighterAttribute.ToString().ToLowerInvariant();
                }
                return AttributeRules.GetAffinity(srcAttr, tgtAttr);
            }
            return AttributeAffinity.Neutral;
        }

        private void FloatText(string fighterId, string text, string kind, int hitCount = 1, float durationScale = 1f, AttributeAffinity affinity = AttributeAffinity.Neutral,
            ElementId element = ElementId.None, ElementalReactionId reaction = ElementalReactionId.None, string styleSourceId = null, float verticalOffset = 0f)
        {
            if (string.IsNullOrEmpty(fighterId) || string.IsNullOrEmpty(text)) return;
            EmitFloatText(fighterId, text, kind, hitCount, durationScale, affinity, element, reaction, styleSourceId, verticalOffset);
        }

        private void FloatDamageText(BattleEvent item, string text, string kind, int hitCount = 1, float durationScale = 1f)
        {
            var dotType = item.DotType;
            if (dotType == DotType.None && (item.DamageFamily == DamageFamily.DamageOverTime ||
                item.DamageOrigin == ElementalDamageOrigin.DamageOverTime))
                dotType = StandardDotRules.TypeFor(item.StatusRecipeId);
            EmitFloatText(item.TargetId, text, kind, hitCount, durationScale, ResolveEventAffinity(item),
                FeedbackElement(item), item.ElementalReaction, item.SourceId, 0f, dotType,
                followRecipient: item.DamageOrigin == ElementalDamageOrigin.DamageOverTime);
        }

        private void FloatRecoveryBlocked(string fighterId) =>
            EmitFloatText(fighterId, RecoveryBlockedMessage, "status", 1, 1f, AttributeAffinity.Neutral,
                ElementId.None, ElementalReactionId.None, null, 0f, followRecipient: true);

        private void EmitFloatText(string fighterId, string text, string kind, int hitCount, float durationScale, AttributeAffinity affinity,
            ElementId element, ElementalReactionId reaction, string styleSourceId, float verticalOffset, DotType dotType = DotType.None,
            bool followRecipient = false)
        {
            if (string.IsNullOrEmpty(fighterId) || _effectsLayer == null || !_fighterViews.TryGetValue(fighterId, out var view) || view == null || !view.activeInHierarchy) return;
            var genshin = UsesGenshinCombatText(styleSourceId ?? fighterId);
            var lane = 0;
            if (genshin)
            {
                _textLanes.TryGetValue(fighterId, out lane);
                if (kind != "reaction") _textLanes[fighterId] = (lane + 1) % 4;
            }
            if (hitCount > 3 && durationScale >= 1f)
                durationScale = Mathf.Clamp((1.2f / Mathf.Sqrt(hitCount)) / FctSettings.BaseDurationNumeric, FctSettings.MinMultiHitDurationScale, 1f);

            var isStatus = kind == "status" || kind == "passive" || kind == "reaction";
            var height = isStatus && !(genshin && kind == "reaction") ? 2.6f : 2.25f;
            StartCoroutine(AnimateCombatText(view.transform, Vector3.up * (height + verticalOffset),
                text, kind, lane, durationScale, affinity, element, reaction, genshin, fighterId, dotType,
                followRecipient || kind == "heal"));
        }

        private bool UsesGenshinCombatText(string sourceId)
        {
            var state = _displayState ?? _snapshot;
            var fighter = state?.Player.FindFighter(sourceId) ?? state?.Opponent.FindFighter(sourceId);
            return fighter?.Definition?.TraitIds?.Contains(ElementalRuleSet.GenshinTrait) == true;
        }

        private bool TryProjectCombatText(Vector3 world, out Vector2 point, out Vector2 layerSize)
        {
            point = Vector2.zero;
            layerSize = _effectsLayer?.layout.size ?? Vector2.zero;
            var camera = Camera.main;
            if (camera == null || _effectsLayer?.panel == null || !(layerSize.x > 0f && layerSize.y > 0f))
                return false;
            var viewport = camera.WorldToViewportPoint(world);
            if (viewport.z <= 0f) return false;
            // The effects layer fills the viewport in panel units, including with DPI scaling.
            point = new Vector2(viewport.x * layerSize.x, (1f - viewport.y) * layerSize.y);
            return true;
        }

        private IEnumerator AnimateCombatText(Transform recipient, Vector3 worldOffset, string text, string kind, int lane,
            float durationScale, AttributeAffinity affinity, ElementId element, ElementalReactionId reaction, bool genshin,
            string fighterId, DotType dotType, bool followRecipient)
        {
            var projected = TryProjectCombatText(recipient.position + worldOffset, out var point, out var layerSize);
            if (!followRecipient && !projected) yield break;
            if (_fctPool.TotalCount == 0 && _effectsLayer != null)
                _fctPool.Initialize(_effectsLayer, 24, FctSettings);
            var item = _fctPool.Acquire(text, kind, affinity, element, reaction, genshin, dotType);
            var group = item.Group;
            var numeric = kind == "damage" || kind == "critical" || kind == "blocked" || kind == "heal";
            var settings = FctSettings;
            var duration = (numeric ? settings.BaseDurationNumeric : settings.BaseDurationStatus) * Mathf.Clamp(durationScale, settings.MinMultiHitDurationScale, 1f);
            if (genshin) duration = (kind == "reaction" ? 1.2f : 1.15f) * Mathf.Clamp(durationScale, settings.MinMultiHitDurationScale, 1f);
            if (!_beforeActionWindow)
                _feedbackSettlesAt = Mathf.Max(_feedbackSettlesAt, Time.unscaledTime + Mathf.Min(duration, 0.75f));

            var inStack = false;
            var placement = genshin ? GenshinCombatTextStyle.Placement(lane, kind == "reaction") : Vector2.zero;
            yield return BattleStagePresenter.Tween(duration, t =>
            {
                if (followRecipient)
                    projected = recipient != null && recipient.gameObject.activeInHierarchy &&
                        TryProjectCombatText(recipient.position + worldOffset, out point, out layerSize);
                if (!projected)
                {
                    group.style.opacity = 0f;
                    return;
                }
                var seconds = t * duration;
                if (genshin)
                {
                    var x = Mathf.Clamp(point.x - GenshinCombatTextStyle.Width / 2 + placement.x, 4,
                        Mathf.Max(4, layerSize.x - GenshinCombatTextStyle.Width - 4));
                    var y = Mathf.Clamp(point.y + placement.y, 62, Mathf.Max(62, layerSize.y - 130));
                    var offset = GenshinCombatTextStyle.Offset(seconds, duration, lane, kind == "reaction");
                    group.style.left = x + offset.x;
                    group.style.top = y + offset.y;
                    group.style.scale = new Scale(Vector3.one * GenshinCombatTextStyle.Scale(seconds, kind == "critical", kind == "reaction"));
                    group.style.opacity = GenshinCombatTextStyle.Opacity(seconds, duration);
                    return;
                }
                if (!inStack)
                {
                    _fctPool.PlaceInGeneralStack(item, fighterId, point, layerSize);
                    inStack = true;
                }
                var anchorOffset = followRecipient ? _fctPool.GeneralStackAnchorOffset(item, point, layerSize) : Vector2.zero;
                var rise = numeric
                    ? (seconds < .12f ? settings.InitialRisePixels * (seconds / .12f) : settings.InitialRisePixels + settings.DriftRisePixels * Mathf.Pow(t, .7f))
                    : (settings.InitialRisePixels + settings.DriftRisePixels) * t;
                group.style.left = anchorOffset.x;
                group.style.top = anchorOffset.y - rise;
                var pop = 1f;
                if (numeric || kind == "evade" || kind == "immunity")
                {
                    var targetPop = kind == "critical" ? settings.PopScaleCritical : settings.PopScaleNormal;
                    if (seconds < .06f) pop = Mathf.Lerp(.75f, targetPop, seconds / .06f);
                    else if (seconds < .18f) pop = Mathf.Lerp(targetPop, 1f, (seconds - .06f) / .12f);
                }
                group.style.scale = new Scale(Vector3.one * pop);

                // Smooth graceful fade: solid for first 45%, then smoothly eases out to 0
                float opacity;
                var fadeStart = settings.FadeStartPercent;
                if (t < fadeStart)
                {
                    opacity = 1f;
                }
                else
                {
                    var fadeProgress = (t - fadeStart) / Mathf.Max(0.01f, 1f - fadeStart);
                    opacity = 1f - Mathf.SmoothStep(0f, 1f, fadeProgress);
                }
                group.style.opacity = opacity;
            }, false);
            _fctPool.Release(item);
        }

        private float CombatTextFontSize(string text, string kind) =>
            FloatingCombatTextPool.CalculateFontSize(text, kind, FctSettings);

        private void ShowBattleResult()
        {
            SetPhase(BattlePresentationPhase.Complete);
            _stage?.SyncFields(null);
            _stage?.ClearAuras();
            SetControls(false);
            ClearExecution();
            if (_targetReticle != null) _targetReticle.SetVisible(false);
            if (TryPresentDungeonBattleResult())
            {
                CompleteLabStatistics();
                return;
            }
            if (_resultPanel != null) ScreenMotion.ShowModal(_resultPanel);
            if (_resultTitle != null) _resultTitle.text = _snapshot.IsDraw ? "DRAW" :
                _snapshot.Winner == TeamSide.Player ? "YOU WIN" : "DEFEAT";
            if (_onlineMode && _resultPanel != null)
            {
                var subtitle = _resultPanel.Q<Label>(className: "result-subtitle");
                if (subtitle != null) subtitle.text = FormatOnlineCompletionSubtitle();
            }
            CompleteLabStatistics();
            if (_resultPanel == null) FinishBattle();
        }

        private void SkipAnimations()
        {
            _profilePlayback?.Cancel();
            if (_inspector != null || _session == null || _isAnimatingCards || PresentationPhase == BattlePresentationPhase.Complete || CanPlan) return;
            StopAllCoroutines();
            ResetKoSequenceState();
            ClearHandDrag();
            ClearEnemyPlan();
            ClearEnemyHandRealignment();
            ClearCinematicHud();
            _stage?.SnapToPlanning();
            _stage?.ClearAuras();
            _stage?.ResetDraftStances();
            RestoreExecutionActorVisuals();
            _textLanes.Clear();
            _fctPool?.Clear();
            _statusAnimationActors.Clear();
            _feedbackSettlesAt = 0f;
            _resolvingTeamStatuses = false;
            _beforeActionWindow = _hitWindow = false;
            _pendingActionMotion = _pendingCounterMotion = null;
            _generatedCastNormalExecutionDepth = 0;
            _turnChangePresented = false;
            _effectsLayer?.Clear();
            if (_ccComparison != null)
            {
                _ccComparison.Clear();
                _ccComparison.style.display = DisplayStyle.None;
            }
            if (_turnBanner != null) _turnBanner.style.display = DisplayStyle.None;
            ClearExecution();
            _openingSequenceComplete = true;
            _isPlayingEvents = _commitPending = _suppressDraftCardPlayback = false;
            _executionIndex = -1;
            SetBattleHudVisible(true);
            SetPhase(BattlePresentationPhase.Planning);
            RefreshView();
            _entityPhaseStack.Clear();
            _stage?.Entities?.CancelAndSync(_displayState);
            CompleteLabStatistics();
            if (_snapshot.Phase == BattlePhase.Complete) ShowBattleResult();
        }

        private static GameObject CreatePlaceholder(FighterState fighter, Vector3 position, Quaternion rotation)
        {
            var root = new GameObject("Placeholder");
            root.transform.SetPositionAndRotation(position, rotation);
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Model";
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = Vector3.up;
            var renderer = body.GetComponent<Renderer>();
            var properties = new MaterialPropertyBlock();
            properties.SetColor("_Color", fighter.Side == TeamSide.Player ? new Color(.18f, .6f, .95f) : new Color(.9f, .25f, .22f));
            renderer.SetPropertyBlock(properties);
            return root;
        }

        private void OnDisable()
        {
            if (_targetReticle != null) _targetReticle.SetVisible(false);
            if (_opponentTauntReticle != null) _opponentTauntReticle.SetVisible(false);
            _profilePlayback?.Dispose(); _profilePlayback=null;
            _entityPhaseStack.Clear();
            _stage?.Entities?.Clear();
            _stage?.ClearFields();
            RestoreLabBackgroundSimulation();
            if (_inspector != null) Destroy(_inspector.gameObject);
            _inspector = null;
            _inspectHeldId = null;
            DismissAllyTargetPicker();
            StopAllCoroutines();
            ResetKoSequenceState();
            DisposeBattleRewardSequence();
            ClearHandDrag();
            ClearEnemyPlan();
            ClearEnemyHandRealignment();
            ClearCinematicHud();
            _fctPool?.Clear();
            _feedbackSettlesAt = 0f;
            _turnChangePresented = false;
            _beforeActionWindow = _hitWindow = _resolvingTeamStatuses = false;
            _pendingActionMotion = _pendingCounterMotion = null;
            _generatedCastNormalExecutionDepth = 0;
            _statusAnimationActors.Clear();
            if (_stage != null) { _stage.Restore(); _stage.ClearAuras(); }
            _effectsLayer?.Clear();
        }
    }
}
