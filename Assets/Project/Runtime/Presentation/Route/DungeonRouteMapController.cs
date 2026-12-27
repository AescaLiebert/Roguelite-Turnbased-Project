using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Run;
using FightingAllstar.Presentation;
using FightingAllstar.Presentation.Navigation;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using CoreBattleState = FightingAllstar.Core.Combat.BattleState;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Presentation.Route
{
    /// <summary>Presents the current run as a route map or a Series Dungeon card screen.</summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class DungeonRouteMapController : MonoBehaviour
    {
        public event Action<RunState> RunChanged;
        public event Action<EncounterProjection> EncounterReady;
        public event Action ReturnToEntryRequested;

        private UIDocument _document;
        private VisualTreeAsset _routeView, _seriesView;
        private VisualElement _boundRoot, _seriesInspector, _runDetailsModal, _helpModal;
        private VisualElement _seriesStagePage, _stagePageNodeActions, _stagePageCommit, _stagePageHeroBg, _stagePageHeroArt, _stagePageAccentSlash;
        private VisualElement _seriesBoonPage, _boonPageCards;
        private Label _boonPageSeriesTitle, _boonPageFragments, _boonPageSelectionHint, _boonPageError;
        private Button _boonPageBackButton, _boonConfirmButton;
        private SeriesDungeonBoonTransition _boonTransition;
        private static AudioClip _boonSelectClip;
        private AudioSource _uiAudioSource;
        private string _pendingBoonNodeId;
        private SeriesBoonOffer[] _pendingBoonOffers;
        private SeriesBoonOffer _pendingBoonFeaturedOffer;
        private int _selectedBoonIndex = -1;
        private readonly List<BoonChoiceSlot> _boonChoiceSlots = new List<BoonChoiceSlot>();
        private static Texture2D _stageHeroScrimTex;

        private sealed class BoonChoiceSlot
        {
            public int Index;
            public SeriesBoonOffer Offer;
            public Button Card;
            public VisualElement Surface;
            public VisualElement Outline;
            public VisualElement Emblem;
            public bool Hovered;
        }
        private Label _stagePageTitle, _stagePageSubtitle, _stagePageStageLabel, _stagePageSeriesLabel, _stagePageFragments, _stagePageRewardValue, _stagePageError;
        private Button _closeSeriesInspector, _seriesBackButton, _seriesCloseHomeButton, _seriesHelpButton, _stagePageBackButton;
        private Button _runDetailsButton, _closeRunDetailsButton, _closeHelpButton, _refreshStageButton;
        private Label _tapeBadge, _refreshCountLabel, _runDetailsMeta;
        private VisualElement _runDetailsContent;
        private SeriesDungeonStageTransition _stageTransition;
        private RouteNodeType _stagePageType = RouteNodeType.Battle;
        private LocalRunStateStore _store;
        [NonSerialized] private RunState _run;
        private VisualElement _rows;
        private VisualElement _choicePanel;
        private VisualElement _commitPanel;
        private Label _title;
        private Label _summary;
        private Label _fragments;
        private Label _boonFeedback;
        private Label _error;
        private Label _inspectorError;
        private int _requestSequence;
        private bool _confirmAbandon;
        private bool _animateNextDeckReveal = true;
        private int _lastRenderedSeriesStage = -1;
        private Button _abandonButton;
        private Button _returnLoadoutButton;
        private IVisualElementScheduledItem _pendingScroll;
        private LabyrinthBoard _board;
        private VisualElement _enemyOverlay;
        private SummonSequenceView _rewardSequence;
        [NonSerialized] private string _inspectedNodeId;

        private void OnDisable()
        {
            CancelPendingScroll(); CloseEnemyDetails();
            _rewardSequence?.Dispose(); _rewardSequence = null;
            UnbindView();
        }

        private void UnbindView()
        {
            _stageTransition?.Cancel();
            _stageTransition = null;
            _boonTransition?.Cancel();
            _boonTransition = null;
            _boonChoiceSlots.Clear();
            if (_abandonButton != null) _abandonButton.clicked -= Abandon;
            if (_returnLoadoutButton != null) _returnLoadoutButton.clicked -= ReturnToDungeonSelect;
            if (_closeSeriesInspector != null) _closeSeriesInspector.clicked -= CloseSeriesDetails;
            if (_stagePageBackButton != null) _stagePageBackButton.clicked -= CloseStagePage;
            if (_boonPageBackButton != null) _boonPageBackButton.clicked -= CloseBoonPage;
            if (_boonConfirmButton != null) _boonConfirmButton.clicked -= ConfirmSeriesBoonSelection;
            if (_seriesBackButton != null) _seriesBackButton.clicked -= ReturnToPlayModes;
            if (_seriesCloseHomeButton != null) _seriesCloseHomeButton.clicked -= ReturnHome;
            if (_seriesHelpButton != null) _seriesHelpButton.clicked -= OpenHelpModal;
            if (_closeHelpButton != null) _closeHelpButton.clicked -= CloseHelpModal;
            if (_runDetailsButton != null) _runDetailsButton.clicked -= OpenRunDetailsModal;
            if (_closeRunDetailsButton != null) _closeRunDetailsButton.clicked -= CloseRunDetailsModal;
            if (_refreshStageButton != null) _refreshStageButton.clicked -= RefreshSeriesStage;
            _boundRoot = null;
        }

        private void CancelPendingScroll()
        {
            _pendingScroll?.Pause();
            _pendingScroll = null;
        }

        private void Awake()
        {
            _document = GetComponent<UIDocument>();
            _routeView = _document.visualTreeAsset;
            _store = new LocalRunStateStore();
            if (_store.TryLoad(out var saved)) _run = saved;
        }

        private void OnEnable() => Refresh();

        private bool BindView(bool seriesDungeon)
        {
            if (_document == null) return false;
            if (_routeView == null) _routeView = _document.visualTreeAsset;
            if (seriesDungeon && _seriesView == null)
                _seriesView = Resources.Load<VisualTreeAsset>("UI/SeriesDungeon");
            var tree = seriesDungeon ? _seriesView : _routeView;
            if (tree == null)
            {
                Debug.LogError("The dungeon screen asset is missing.", this);
                return false;
            }
            if (_document.visualTreeAsset != tree)
            {
                UnbindView();
                _document.visualTreeAsset = tree;
            }
            var root = _document.rootVisualElement;
            if (root == null) return false;
            if (_boundRoot == root) return true;
            _boundRoot = root;
            _rows = root.Q<VisualElement>("route-rows");
            AccountHeaderView.Bind(root, ReturnHome);
            _choicePanel = root.Q<VisualElement>("node-actions");
            _commitPanel = root.Q<VisualElement>("node-commit-actions");
            _title = root.Q<Label>("route-title");
            _tapeBadge = root.Q<Label>("series-tape-badge");
            _summary = root.Q<Label>("route-summary");
            _fragments = root.Q<Label>("fragment-balance");
            _boonFeedback = root.Q<Label>("boon-feedback");
            _seriesInspector = root.Q("series-inspector");
            _closeSeriesInspector = root.Q<Button>("close-series-inspector");
            _runDetailsModal = root.Q("series-run-details-modal");
            _runDetailsMeta = root.Q<Label>("run-details-meta");
            _runDetailsContent = root.Q("run-details-content");
            _helpModal = root.Q("series-help-modal");
            _seriesBackButton = root.Q<Button>("series-back");
            _seriesCloseHomeButton = root.Q<Button>("series-close-home");
            _seriesHelpButton = root.Q<Button>("series-help");
            _closeHelpButton = root.Q<Button>("close-series-help");
            _runDetailsButton = root.Q<Button>("series-run-details");
            _closeRunDetailsButton = root.Q<Button>("close-run-details");
            _refreshStageButton = root.Q<Button>("series-refresh");
            _refreshCountLabel = root.Q<Label>("series-refresh-count");
            _seriesStagePage = root.Q("series-stage-page");
            _stagePageBackButton = root.Q<Button>("stage-page-back");
            _stagePageNodeActions = root.Q("stage-page-node-actions");
            _stagePageCommit = root.Q("stage-page-commit");
            _stagePageHeroBg = root.Q("stage-page-hero-bg");
            _stagePageHeroArt = root.Q("stage-page-hero-art");
            _stagePageAccentSlash = root.Q("stage-page-accent-slash");
            _stagePageTitle = root.Q<Label>("stage-page-title");
            _stagePageSubtitle = root.Q<Label>("stage-page-subtitle");
            _stagePageStageLabel = root.Q<Label>("stage-page-stage-label");
            _stagePageSeriesLabel = root.Q<Label>("stage-page-series-label");
            _stagePageFragments = root.Q<Label>("stage-page-fragments");
            _stagePageRewardValue = root.Q<Label>("stage-page-reward-value");
            _stagePageError = root.Q<Label>("stage-page-error");
            _seriesBoonPage = root.Q("series-boon-page");
            _boonPageBackButton = root.Q<Button>("boon-page-back");
            _boonPageSeriesTitle = root.Q<Label>("boon-page-series-title");
            _boonPageFragments = root.Q<Label>("boon-page-fragments");
            _boonPageCards = root.Q("boon-page-cards");
            _boonPageSelectionHint = root.Q<Label>("boon-page-selection-hint");
            _boonPageError = root.Q<Label>("boon-page-error");
            _boonConfirmButton = _seriesBoonPage?.Q<Button>("boon-confirm");

            if (seriesDungeon)
            {
                var screenRoot = root.Q("series-dungeon-root") ?? root;
                if (_seriesStagePage != null) _seriesStagePage.style.display = DisplayStyle.None;
                if (_seriesBoonPage != null) _seriesBoonPage.style.display = DisplayStyle.None;
                if (_seriesInspector != null) _seriesInspector.style.display = DisplayStyle.None;
                if (_runDetailsModal != null) _runDetailsModal.style.display = DisplayStyle.None;
                if (_helpModal != null) _helpModal.style.display = DisplayStyle.None;
                ArcadeUiChrome.AttachMovingPattern(screenRoot, "series-pattern");
                _stageTransition = new SeriesDungeonStageTransition(screenRoot);
                _boonTransition = new SeriesDungeonBoonTransition(screenRoot);
                screenRoot.RegisterCallback<GeometryChangedEvent>(evt =>
                {
                    var size = evt.newRect.size;
                    screenRoot.EnableInClassList("series-compact", size.x < 1400 || size.y < 820);
                    screenRoot.EnableInClassList("series-narrow", size.x < 920);
                });

                var boonBackdrop = root.Q("boon-page-backdrop");
                if (boonBackdrop != null) boonBackdrop.generateVisualContent += SeriesDungeonVisuals.PaintBoonBackdrop;
                var boonBackIcon = root.Q("boon-page-back-icon");
                if (boonBackIcon != null) boonBackIcon.generateVisualContent += SeriesDungeonVisuals.PaintBoonBackArrow;
                var boonWalletGem = root.Q("boon-page-wallet-gem");
                if (boonWalletGem != null) boonWalletGem.generateVisualContent += SeriesDungeonVisuals.PaintBoonFragmentEmblem;
                var boonOrnLeft = root.Q("boon-heading-ornament-left");
                if (boonOrnLeft != null) boonOrnLeft.generateVisualContent += ctx => SeriesDungeonVisuals.PaintBoonHeadingOrnament(ctx, starOnRight: true);
                var boonOrnRight = root.Q("boon-heading-ornament-right");
                if (boonOrnRight != null) boonOrnRight.generateVisualContent += ctx => SeriesDungeonVisuals.PaintBoonHeadingOrnament(ctx, starOnRight: false);

                var accent = root.Q("series-title-accent");
                if (accent != null) accent.generateVisualContent += SeriesDungeonVisuals.PaintTitleAccent;
                var tray = root.Q("series-tray");
                if (tray != null) tray.generateVisualContent += SeriesDungeonVisuals.PaintTrayChrome;
                var walletGem = root.Q("series-wallet-gem");
                if (walletGem != null) walletGem.generateVisualContent += SeriesDungeonVisuals.PaintFragmentCrystal;
                var stageWalletGem = root.Q("stage-page-wallet-gem");
                if (stageWalletGem != null) stageWalletGem.generateVisualContent += SeriesDungeonVisuals.PaintFragmentCrystal;
                var stageRewardGem = root.Q("stage-page-reward-gem");
                if (stageRewardGem != null) stageRewardGem.generateVisualContent += SeriesDungeonVisuals.PaintFragmentCrystal;
                var stageBackIcon = root.Q("stage-page-back-icon");
                if (stageBackIcon != null) stageBackIcon.generateVisualContent += SeriesDungeonVisuals.PaintBackChevron;
                if (_stagePageHeroBg != null)
                    _stagePageHeroBg.generateVisualContent += ctx => SeriesDungeonVisuals.PaintCardBackdrop(ctx, _stagePageType, default);
                var stageHeroScrim = root.Q("stage-page-hero-scrim");
                if (stageHeroScrim != null)
                    stageHeroScrim.style.backgroundImage = new StyleBackground(GetStageHeroScrimTexture());
                var stagePanel = root.Q("stage-page-panel");
                if (stagePanel != null) stagePanel.generateVisualContent += SeriesDungeonVisuals.PaintTrayChrome;
                var backIcon = root.Q("series-back-icon");
                if (backIcon != null) backIcon.generateVisualContent += SeriesDungeonVisuals.PaintBackChevron;
                var closeIcon = root.Q("series-close-icon");
                if (closeIcon != null) closeIcon.generateVisualContent += SeriesDungeonVisuals.PaintCloseCross;
                var detailsIcon = root.Q("series-details-icon");
                if (detailsIcon != null) detailsIcon.generateVisualContent += SeriesDungeonVisuals.PaintListIcon;
                var refreshIcon = root.Q("series-refresh-icon");
                if (refreshIcon != null) refreshIcon.generateVisualContent += SeriesDungeonVisuals.PaintRefreshIcon;

                if (_seriesBackButton != null) _seriesBackButton.clicked += ReturnToPlayModes;
                if (_seriesCloseHomeButton != null) _seriesCloseHomeButton.clicked += ReturnHome;
                if (_seriesHelpButton != null) _seriesHelpButton.clicked += OpenHelpModal;
                if (_closeHelpButton != null) _closeHelpButton.clicked += CloseHelpModal;
                if (_runDetailsButton != null) _runDetailsButton.clicked += OpenRunDetailsModal;
                if (_closeRunDetailsButton != null) _closeRunDetailsButton.clicked += CloseRunDetailsModal;
                if (_refreshStageButton != null) _refreshStageButton.clicked += RefreshSeriesStage;
                if (_stagePageBackButton != null) _stagePageBackButton.clicked += CloseStagePage;
                if (_boonPageBackButton != null) _boonPageBackButton.clicked += CloseBoonPage;
                if (_boonConfirmButton != null) _boonConfirmButton.clicked += ConfirmSeriesBoonSelection;

                if (_runDetailsModal != null)
                    _runDetailsModal.RegisterCallback<ClickEvent>(evt => { if (evt.target == _runDetailsModal) CloseRunDetailsModal(); });
                if (_helpModal != null)
                    _helpModal.RegisterCallback<ClickEvent>(evt => { if (evt.target == _helpModal) CloseHelpModal(); });
                if (_seriesInspector != null)
                    _seriesInspector.RegisterCallback<ClickEvent>(evt => { if (evt.target == _seriesInspector) CloseSeriesDetails(); });

                screenRoot.RegisterCallback<KeyDownEvent>(evt =>
                {
                    if (evt.keyCode != KeyCode.Escape) return;
                    if (_enemyOverlay != null) { CloseEnemyDetails(); evt.StopPropagation(); return; }
                    if (_helpModal?.style.display.value == DisplayStyle.Flex) { CloseHelpModal(); evt.StopPropagation(); return; }
                    if (_runDetailsModal?.style.display.value == DisplayStyle.Flex) { CloseRunDetailsModal(); evt.StopPropagation(); return; }
                    if (_seriesInspector?.style.display.value == DisplayStyle.Flex) { CloseSeriesDetails(); evt.StopPropagation(); return; }
                    if (_seriesBoonPage?.style.display.value == DisplayStyle.Flex) { CloseBoonPage(); evt.StopPropagation(); return; }
                    if (_seriesStagePage?.style.display.value == DisplayStyle.Flex) { CloseStagePage(); evt.StopPropagation(); }
                });
            }

            if (_closeSeriesInspector != null)
            {
                _closeSeriesInspector.clicked += CloseSeriesDetails;
                _seriesInspector.RegisterCallback<KeyDownEvent>(evt =>
                {
                    if (evt.keyCode != KeyCode.Escape) return;
                    CloseSeriesDetails();
                    evt.StopPropagation();
                });
            }
            _error = root.Q<Label>("route-error");
            _inspectorError = root.Q<Label>("series-inspector-error");
            _abandonButton = root.Q<Button>("abandon-button");
            if (_abandonButton != null) _abandonButton.clicked += Abandon;
            _returnLoadoutButton = root.Q<Button>("return-dungeon-button") ?? root.Q<Button>("return-loadout-button");
            if (_returnLoadoutButton != null) _returnLoadoutButton.clicked += ReturnToDungeonSelect;
            return true;
        }

        public void Bind(RunState run) => SetRun(run);

        public void SetRun(RunState run)
        {
            CloseSeriesDetails();
            CloseStagePageImmediate();
            CloseBoonPageImmediate();
            ClearPendingBoonDraft();
            CloseRunDetailsModal();
            CloseHelpModal();
            SetBoonFeedback(string.Empty);
            _inspectedNodeId = null;
            _confirmAbandon = false;
            _lastRenderedSeriesStage = -1;
            _animateNextDeckReveal = true;
            _run = run == null ? null : run.Clone();
            PersistAndNotify();
            Refresh();
        }

        public RunState GetRunSnapshot() => _run == null ? null : _run.Clone();

        public bool ApplyBattleResult(CoreBattleState battle, string battleReceiptId, out string error)
        {
            error = null;
            if (_run == null || battle == null || battle.Phase != BattlePhase.Complete)
            { error = "A completed battle and active run are required."; return false; }
            var results = RunBattleBridge.BuildRunResults(_run, battle);
            var won = !battle.IsDraw && battle.Winner == TeamSide.Player;
            if (!DungeonRunEngine.TryApplyBattleResult(_run, battle.MatchId, battleReceiptId, _run.Revision,
                _run.RunId + ":battle-result:" + battleReceiptId, won, results, out var next, out error)) return false;
            _run = next;
            CloseBoonPageImmediate();
            ClearPendingBoonDraft();
            SetBoonFeedback(string.Empty);
            _animateNextDeckReveal = true;
            PersistAndNotify();
            Refresh();
            if (!won)
                ShowError(_run.Mode == DungeonMode.SeriesDungeon && !_run.Roster.Exists(f => !f.IsDefeated && f.CurrentHealth > 0)
                    ? "All session fighters were defeated. Abandon this run to start another."
                    : "Stage not cleared. Prepare another team to retry, or abandon when ready.");
            return true;
        }

        private void Refresh()
        {
            CancelPendingScroll();
            if (_run == null) return;
            var seriesDungeon = _run.Mode == DungeonMode.SeriesDungeon;
            if (!BindView(seriesDungeon)) return;
            _rows.Clear();
            _choicePanel.Clear();
            _commitPanel?.Clear();
            var profile = DungeonFlowContext.GetProfileForId(_run.ProfileId);
            var legacySeriesRoute = _run.Mode == DungeonMode.Route && profile.Mode == DungeonMode.SeriesDungeon;
            if (_title != null)
            {
                _title.text = seriesDungeon
                    ? (_run.Status == RunStatus.Completed ? "Series Dungeon · Cleared" : "Series Dungeon")
                    : profile.DisplayName + (legacySeriesRoute ? " · Legacy route" : " · " + _run.Status);
            }
            if (_tapeBadge != null)
            {
                var diffLabel = DungeonDifficulty.Display(DungeonDifficulty.Level(_run.DifficultyBonusPercent));
                _tapeBadge.text = seriesDungeon ? profile.DisplayName + "  ·  " + diffLabel : string.Empty;
                _tapeBadge.style.display = seriesDungeon ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (_fragments != null)
            {
                _fragments.text = _run.Fragments.ToString("N0");
            }
            if (seriesDungeon) RenderSeriesCards();
            else
            {
                if (_summary != null) _summary.text = string.Empty;
                var board = new LabyrinthBoard(_run, InspectNode);
                _board = board;
                _rows.Add(board);
                if (_rows is ScrollView scroll && board.CurrentTile != null)
                {
                    _pendingScroll = board.schedule.Execute(() =>
                    {
                        if (!isActiveAndEnabled || _board != board) return;
                        TryScrollToCurrentTile(scroll, board);
                    });
                    _pendingScroll.ExecuteLater(50);
                }
            }
            if (!seriesDungeon || _seriesInspector?.style.display.value == DisplayStyle.Flex || _seriesStagePage?.style.display.value == DisplayStyle.Flex) RenderSelectedNode();
            ShowPendingRewards();
            if (_abandonButton != null)
            {
                _abandonButton.SetEnabled(_run.Status != RunStatus.Completed && _run.Status != RunStatus.Defeated && _run.Status != RunStatus.Abandoned);
                _abandonButton.text = _confirmAbandon ? "Confirm abandon" : "Abandon run";
            }
            if (_returnLoadoutButton != null)
            {
                var runEnded = _run.Status == RunStatus.Completed || _run.Status == RunStatus.Defeated || _run.Status == RunStatus.Abandoned;
                _returnLoadoutButton.style.display = runEnded ? DisplayStyle.Flex : DisplayStyle.None;
                if (runEnded)
                    _returnLoadoutButton.text = "Return to Dungeon Select";
            }
            if (_runDetailsModal?.style.display.value == DisplayStyle.Flex) PopulateRunDetails();
        }

        private void RenderSeriesCards()
        {
            _board = null;
            var current = _run.FindNode(_run.CurrentNodeId);
            var total = _run.Nodes.Max(n => n.Row);
            var stage = Math.Min(total, current.Row + (current.Progress == RouteNodeProgress.Completed ? 1 : 0));
            if (_summary != null)
                _summary.text = "Stage " + stage + " of " + total;

            var stageCards = _run.Nodes
                .Where(node => node.Row == stage)
                .OrderBy(SeriesCardSortOrder)
                .ThenBy(node => node.Column)
                .ToList();
            if (!stageCards.Exists(node => node.Id == _inspectedNodeId))
                _inspectedNodeId = stage == current.Row ? current.Id : stageCards[0].Id;

            var cleared = _run.Nodes.Count(node => DungeonRewards.IsBattle(node.Type) && node.Progress == RouteNodeProgress.Completed);
            var progress = _boundRoot.Q("series-progress");
            progress.Clear();
            progress.EnableInClassList("series-progress-dense", total >= 9);
            for (var number = 1; number <= total; number++)
            {
                if (number > 1)
                {
                    var link = new VisualElement { pickingMode = PickingMode.Ignore };
                    link.AddToClassList("series-track-link");
                    link.EnableInClassList("series-track-link-cleared", number - 1 <= cleared);
                    progress.Add(link);
                }

                var isBoss = number % 3 == 0;
                var isCleared = number <= cleared;
                var isCurrent = number == stage && number > cleared;
                var step = new VisualElement
                {
                    tooltip = "Stage " + number + (isBoss ? " · Boss" : string.Empty) +
                        (isCleared ? " (Cleared)" : isCurrent ? " (Current)" : string.Empty)
                };
                step.AddToClassList("series-progress-node");
                step.EnableInClassList("series-progress-boss", isBoss);
                step.EnableInClassList("series-progress-cleared", isCleared);
                step.EnableInClassList("series-progress-current", isCurrent);

                if (isBoss)
                {
                    var skull = new VisualElement { pickingMode = PickingMode.Ignore };
                    skull.AddToClassList("series-boss-skull");
                    skull.generateVisualContent += SeriesDungeonVisuals.PaintBossSkull;
                    step.Add(skull);
                }
                else if (isCurrent)
                {
                    var dot = new VisualElement { pickingMode = PickingMode.Ignore };
                    dot.AddToClassList("series-progress-current-dot");
                    step.Add(dot);
                }
                progress.Add(step);
            }

            if (_refreshCountLabel != null)
                _refreshCountLabel.text = DungeonRunEngine.SeriesRefreshesRemaining(_run).ToString();
            if (_refreshStageButton != null)
                _refreshStageButton.SetEnabled(DungeonRunEngine.CanRefreshSeriesStage(_run));

            var deck = new VisualElement { name = "series-cards" };
            deck.AddToClassList("series-card-deck");
            _rows.Add(deck);

            foreach (var node in stageCards)
            {
                var boon = node.Type == RouteNodeType.Boon;
                var offer = boon ? DungeonRunEngine.GetSeriesBoonOffer(_run, node) : default;
                var cardType = node.Type;
                var pendingBoon = boon && IsPendingBoonDraftFor(node.Id);
                var unaffordable = boon && !pendingBoon && _run.Fragments < DungeonRunEngine.BoonCardCost;

                var card = new Button(() => InspectNode(node.Id)) { name = "route-node-" + node.Id };
                card.AddToClassList("series-card");
                card.AddToClassList("series-card-" + cardType.ToString().ToLowerInvariant());
                card.EnableInClassList("series-card-refreshed", boon && !pendingBoon && node.BoonPurchases > 0);
                card.EnableInClassList("series-card-boon-pending", pendingBoon);
                card.EnableInClassList("series-card-bypassed", node.Progress == RouteNodeProgress.Bypassed);
                card.EnableInClassList("series-card-unaffordable", unaffordable);

                // Inner rounded ticket-card body
                var frame = new VisualElement { pickingMode = PickingMode.Ignore };
                frame.AddToClassList("series-card-frame");
                card.Add(frame);

                // Top-left coral barcode tab protruding above Boss / hovered cards
                var barcode = new VisualElement { pickingMode = PickingMode.Ignore };
                barcode.AddToClassList("series-card-barcode");
                barcode.generateVisualContent += SeriesDungeonVisuals.PaintBarcodeTab;
                card.Add(barcode);

                // Dark top title band
                var header = new VisualElement { pickingMode = PickingMode.Ignore };
                header.AddToClassList("series-card-header");
                var title = new Label(boon ? SeriesBoonTitle(offer) : SeriesCardTitle(cardType))
                {
                    pickingMode = PickingMode.Ignore
                };
                title.AddToClassList("series-card-title");
                header.Add(title);
                frame.Add(header);

                // Full-bleed artwork window with procedural backdrop + fighter portrait or boon emblem
                var art = new VisualElement { pickingMode = PickingMode.Ignore };
                art.AddToClassList("series-card-art");
                var backdrop = new VisualElement { pickingMode = PickingMode.Ignore };
                backdrop.AddToClassList("series-card-backdrop");
                backdrop.generateVisualContent += ctx => SeriesDungeonVisuals.PaintCardBackdrop(ctx, cardType, offer);
                art.Add(backdrop);

                var lead = node.EnemyTeamSnapshot.FirstOrDefault(f => !f.IsReserve);
                var character = lead == null ? null : CharacterIconView.FindCharacter(lead.DefinitionId);
                if (boon)
                {
                    var emblem = new VisualElement { pickingMode = PickingMode.Ignore };
                    emblem.AddToClassList("series-boon-emblem");
                    emblem.AddToClassList("series-boon-" + offer.ToString().ToLowerInvariant());
                    art.Add(emblem);
                }
                else if (character != null)
                {
                    var sprite = character.FighterFull ?? character.FighterPic ?? character.FighterIcon;
                    var portrait = new Image
                    {
                        sprite = sprite,
                        scaleMode = ScaleMode.ScaleAndCrop,
                        pickingMode = PickingMode.Ignore
                    };
                    portrait.AddToClassList("series-card-portrait");
                    art.Add(portrait);

                    var vignette = new VisualElement { pickingMode = PickingMode.Ignore };
                    vignette.AddToClassList("series-card-vignette");
                    art.Add(vignette);

                    var leadPill = new Label(character.FighterName) { pickingMode = PickingMode.Ignore };
                    leadPill.AddToClassList("series-card-lead-pill");
                    art.Add(leadPill);
                }
                frame.Add(art);

                // Perforated cream ticket stub footer with purple Fragment crystal + delta
                var ticket = new VisualElement { pickingMode = PickingMode.Ignore };
                ticket.AddToClassList("series-card-ticket");
                ticket.generateVisualContent += SeriesDungeonVisuals.PaintTicketFooter;
                if (node.Progress != RouteNodeProgress.Completed && !pendingBoon)
                {
                    var gem = new VisualElement { pickingMode = PickingMode.Ignore };
                    gem.AddToClassList("series-card-gem");
                    gem.generateVisualContent += SeriesDungeonVisuals.PaintFragmentCrystal;
                    ticket.Add(gem);
                }
                var value = pendingBoon
                    ? "PICK BOON"
                    : boon ? "−" + DungeonRunEngine.BoonCardCost : "+" + DungeonRunEngine.FragmentReward(cardType);
                var amount = new Label(node.Progress == RouteNodeProgress.Completed ? "Cleared" : value)
                {
                    pickingMode = PickingMode.Ignore
                };
                amount.AddToClassList("series-card-amount");
                ticket.Add(amount);
                frame.Add(ticket);

                card.tooltip = pendingBoon
                    ? "Paid Boon Card · Click to choose 1 of 3 Boons"
                    : boon
                        ? SeriesBoonTitle(offer) + " · Costs " + DungeonRunEngine.BoonCardCost + " Fragments"
                        : SeriesCardTitle(cardType) + (character != null ? " · Lead: " + character.FighterName : "") +
                          " · Reward +" + DungeonRunEngine.FragmentReward(cardType) + " Fragments";
                deck.Add(card);
            }

            var shouldAnimate = _animateNextDeckReveal || _lastRenderedSeriesStage != stage;
            _lastRenderedSeriesStage = stage;
            _animateNextDeckReveal = false;
            SeriesDungeonVisuals.RevealCards(deck, shouldAnimate);
        }

        private static int SeriesCardSortOrder(RouteNodeType type) => type switch
        {
            RouteNodeType.Boss => 0,
            RouteNodeType.Elite => 1,
            RouteNodeType.Battle => 2,
            RouteNodeType.Boon => 3,
            _ => 4
        };

        private static int SeriesCardSortOrder(RouteNodeState node) => SeriesCardSortOrder(node.Type);

        private static string SeriesBoonTitle(SeriesBoonOffer offer) => offer switch
        {
            SeriesBoonOffer.EmberSeal => "Ember Seal",
            SeriesBoonOffer.IronWard => "Iron Ward",
            SeriesBoonOffer.Lifebloom => "Lifebloom",
            _ => "Star Echo"
        };

        private static string SeriesCardTitle(RouteNodeType type) => type switch
        {
            RouteNodeType.Battle => "Normal Encounter",
            RouteNodeType.Elite => "Elite Encounter",
            RouteNodeType.Boss => "Boss Encounter",
            _ => "Boon Card"
        };

        public static bool TryScrollToCurrentTile(ScrollView scroll, LabyrinthBoard board)
        {
            var tile = board?.CurrentTile;
            if (scroll == null || tile == null || scroll.panel == null ||
                tile.panel != scroll.panel || !scroll.contentContainer.Contains(tile)) return false;
            scroll.ScrollTo(tile);
            return true;
        }

        private void RenderSelectedNode()
        {
            CloseEnemyDetails();
            _choicePanel?.Clear();
            _commitPanel?.Clear();
            _stagePageNodeActions?.Clear();
            _stagePageCommit?.Clear();
            var node = DungeonRunEngine.InspectNode(_run, _inspectedNodeId ?? _run.CurrentNodeId);
            if (node == null) return;
            var seriesDungeon = _run.Mode == DungeonMode.SeriesDungeon;
            var useFullStagePage = seriesDungeon && _seriesStagePage != null && DungeonRewards.IsBattle(node.Type);
            var targetActions = useFullStagePage ? _stagePageNodeActions : _choicePanel;
            var targetCommit = useFullStagePage ? _stagePageCommit : (_commitPanel ?? _choicePanel);

            if (useFullStagePage)
            {
                PopulateStagePageChrome(node);
            }

            var heading = new VisualElement(); heading.AddToClassList("stage-identity"); targetActions.Add(heading);
            var emblem = new VisualElement(); emblem.AddToClassList("stage-emblem"); emblem.AddToClassList("stage-" + node.Type.ToString().ToLowerInvariant()); heading.Add(emblem);
            if (seriesDungeon && node.Type == RouteNodeType.Boon)
                emblem.generateVisualContent += SeriesDungeonVisuals.PaintFragmentCrystal;
            var title = new Label(seriesDungeon ? (node.Type == RouteNodeType.Boon
                ? SeriesBoonTitle(DungeonRunEngine.GetSeriesBoonOffer(_run, node)) : SeriesCardTitle(node.Type)) :
                "STAGE " + (node.Row + 1) + " · " + node.Type.ToString().ToUpperInvariant()) { name = "choice-title" }; heading.Add(title);
            var selected = node.Id == _run.CurrentNodeId && node.Progress == RouteNodeProgress.Selected;
            var actionable = DungeonRunEngine.CanEnterNode(_run, node.Id) || selected &&
                (_run.Status == RunStatus.InBattle || _run.Status == RunStatus.InProgress);
            var status = new Label(node.Progress.ToString().ToUpperInvariant()) { name = "inspection-status" }; status.AddToClassList("stage-status");
            status.EnableInClassList("available", actionable); heading.Add(status);
            if (!string.IsNullOrWhiteSpace(node.TacticalTag)) { var tag = new Label(node.TacticalTag); tag.AddToClassList("stage-tactic"); targetActions.Add(tag); }
            if (node.Type == RouteNodeType.Start) targetActions.Add(new Label("Select a platform to inspect its formation and rewards."));
            if (DungeonRewards.IsBattle(node.Type)) RenderBattleInspection(node, targetActions);
            if (node.Type == RouteNodeType.Rest) RenderRestChoices();
            else if (node.Type == RouteNodeType.Boon && seriesDungeon)
                RenderSeriesBoon(node);
            else if (node.Type == RouteNodeType.Boon || !seriesDungeon && node.Type == RouteNodeType.Elite && selected && _run.Status == RunStatus.InProgress && _run.Rewards.Exists(r => r.NodeId == node.Id))
                RenderBoonChoices(node);
            else if (DungeonRewards.IsBattle(node.Type) && node.Progress != RouteNodeProgress.Completed)
            {
                var enterText = useFullStagePage
                    ? (selected && _run.Status == RunStatus.InProgress ? "Retry · Prepare Team  »" : selected ? "Resume · Prepare Team  »" : "Prepare Team  »")
                    : (selected && _run.Status == RunStatus.InProgress ? "RETRY · PREPARE TEAM →" : selected ? "RESUME · PREPARE TEAM →" : "PREPARE TEAM →");
                var enter = new Button(() => { if (CommitInspectedNode()) { CloseSeriesDetails(); BuildEncounter(); } })
                    { text = enterText, name = "enter-stage-button" };
                enter.AddToClassList("primary-button");
                enter.AddToClassList("prepare-team-button");
                enter.SetEnabled(actionable);
                targetCommit.Add(enter);
            }
            foreach (var button in targetActions.Query<Button>(className: "route-content-action").ToList()) button.SetEnabled(actionable);
            if (targetCommit != null)
                foreach (var button in targetCommit.Query<Button>(className: "route-content-action").ToList()) button.SetEnabled(actionable);
        }

        private void PopulateStagePageChrome(RouteNodeState node)
        {
            _stagePageType = node.Type;
            var profile = DungeonFlowContext.GetProfileForId(_run.ProfileId);
            var total = _run.Nodes.Max(n => n.Row);
            if (_stagePageStageLabel != null) _stagePageStageLabel.text = "Stage " + node.Row;
            if (_stagePageSeriesLabel != null)
                _stagePageSeriesLabel.text = ("SERIES DUNGEON · " + profile.DisplayName).ToUpperInvariant();
            if (_stagePageFragments != null) _stagePageFragments.text = _run.Fragments.ToString("N0");
            if (_stagePageTitle != null) _stagePageTitle.text = SeriesCardTitle(node.Type);
            if (_stagePageSubtitle != null)
                _stagePageSubtitle.text = "SERIES DUNGEON  ·  STAGE " + node.Row + " OF " + total;
            if (_stagePageRewardValue != null)
                _stagePageRewardValue.text = "+" + DungeonRunEngine.FragmentReward(node.Type);
            if (_stagePageAccentSlash != null)
            {
                _stagePageAccentSlash.EnableInClassList("stage-page-accent-elite", node.Type == RouteNodeType.Elite);
                _stagePageAccentSlash.EnableInClassList("stage-page-accent-boss", node.Type == RouteNodeType.Boss);
            }
            var lead = node.EnemyTeamSnapshot.FirstOrDefault(f => !f.IsReserve);
            var character = lead == null ? null : CharacterIconView.FindCharacter(lead.DefinitionId);
            if (_stagePageHeroArt != null)
            {
                var sprite = character == null ? null : (character.FighterFull ?? character.FighterPic ?? character.FighterIcon);
                _stagePageHeroArt.style.backgroundImage = sprite != null ? new StyleBackground(sprite) : StyleKeyword.Null;
            }
            _stagePageHeroBg?.MarkDirtyRepaint();
        }

        private static Texture2D GetStageHeroScrimTexture()
        {
            if (_stageHeroScrimTex != null) return _stageHeroScrimTex;
            const int w = 128;
            const int h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "StageHeroScrimGradient",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            var pixels = new Color[w * h];
            for (var y = 0; y < h; y++)
            {
                // Unity textures have y=0 at bottom, y=h-1 at top; add subtle top dark vignette for topbar legibility.
                var topNorm = (float)y / (h - 1);
                var topT = Mathf.Clamp01((topNorm - 0.78f) / 0.22f);
                var topAlpha = topT * topT * 0.56f;
                for (var x = 0; x < w; x++)
                {
                    var u = (float)x / (w - 1);
                    var rightT = Mathf.Clamp01((u - 0.42f) / 0.56f);
                    var smooth = rightT * rightT * (3f - 2f * rightT);
                    var alpha = Mathf.Clamp01(Mathf.Max(smooth, topAlpha));
                    pixels[y * w + x] = new Color(0.067f, 0.075f, 0.106f, alpha);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            _stageHeroScrimTex = tex;
            return tex;
        }

        public void InspectNode(string nodeId)
        {
            var inspected = DungeonRunEngine.InspectNode(_run, nodeId);
            if (inspected == null) return;
            _inspectedNodeId = nodeId;
            if (_board != null)
                foreach (var tile in _board.Query<Button>().ToList()) tile.EnableInClassList("tile-inspected", tile.name == "route-node-" + nodeId);

            var seriesDungeon = _run.Mode == DungeonMode.SeriesDungeon;
            if (seriesDungeon && _seriesBoonPage != null && inspected.Type == RouteNodeType.Boon)
            {
                CommitAndOpenSeriesBoonPage(inspected);
                return;
            }

            if (seriesDungeon && _seriesStagePage != null && DungeonRewards.IsBattle(inspected.Type))
            {
                ShowError(null);
                RenderSelectedNode();
                var clickedCard = _rows?.Q<Button>("route-node-" + nodeId);
                var lead = inspected.EnemyTeamSnapshot.FirstOrDefault(f => !f.IsReserve);
                var character = lead == null ? null : CharacterIconView.FindCharacter(lead.DefinitionId);
                var art = character == null ? null : (character.FighterFull ?? character.FighterPic ?? character.FighterIcon);
                _stageTransition?.PlayEnter(clickedCard, inspected.Type, art, () =>
                {
                    _stagePageCommit?.Q<Button>("enter-stage-button")?.Focus();
                });
                return;
            }

            if (_seriesInspector != null)
            {
                if (Application.isPlaying)
                    ScreenMotion.ShowModal(_seriesInspector, _seriesInspector.Q("series-inspector-dialog"));
                else
                    _seriesInspector.style.display = DisplayStyle.Flex;
                _closeSeriesInspector.Focus();
            }
            ShowError(null); RenderSelectedNode();
        }

        private void CloseStagePage()
        {
            if (_seriesStagePage == null || _seriesStagePage.style.display.value == DisplayStyle.None) return;
            CloseEnemyDetails();
            ShowError(null);
            _stageTransition?.PlayExit(() => _rows?.Q<Button>("route-node-" + _inspectedNodeId)?.Focus());
        }

        private void CloseStagePageImmediate()
        {
            _stageTransition?.Cancel();
            if (_seriesStagePage != null) _seriesStagePage.style.display = DisplayStyle.None;
            RestoreSeriesDeckDisplay();
        }

        private void CloseBoonPageImmediate()
        {
            _boonTransition?.Cancel();
            if (_seriesBoonPage != null) _seriesBoonPage.style.display = DisplayStyle.None;
            RestoreSeriesDeckDisplay();
        }

        private void RestoreSeriesDeckDisplay()
        {
            if (_boundRoot == null) return;
            var top = _boundRoot.Q(className: "series-topbar");
            var main = _boundRoot.Q(className: "series-main");
            var foot = _boundRoot.Q(className: "series-footer");
            if (top != null) top.style.display = DisplayStyle.Flex;
            if (main != null) main.style.display = DisplayStyle.Flex;
            if (foot != null) foot.style.display = DisplayStyle.Flex;
        }

        private bool IsPendingBoonDraftFor(string nodeId)
        {
            return !string.IsNullOrEmpty(nodeId)
                && string.Equals(_pendingBoonNodeId, nodeId, StringComparison.Ordinal)
                && _pendingBoonOffers != null
                && _pendingBoonOffers.Length == 3;
        }

        private void ClearPendingBoonDraft()
        {
            _pendingBoonNodeId = null;
            _pendingBoonOffers = null;
            _selectedBoonIndex = -1;
            _boonChoiceSlots.Clear();
        }

        private void CommitAndOpenSeriesBoonPage(RouteNodeState node)
        {
            if (_run == null || node == null || _seriesBoonPage == null) return;
            var clickedCard = _rows?.Q<Button>("route-node-" + node.Id);

            // Reopen an already-paid pending Boon selection without charging Fragments again.
            if (IsPendingBoonDraftFor(node.Id))
            {
                ShowError(null);
                PopulateBoonPage(_pendingBoonOffers, _selectedBoonIndex);
                _boonTransition?.PlayEnter(clickedCard, _pendingBoonFeaturedOffer, () =>
                {
                    var focusIndex = _selectedBoonIndex >= 0 ? _selectedBoonIndex : 1;
                    if (focusIndex >= 0 && focusIndex < _boonChoiceSlots.Count)
                        _boonChoiceSlots[focusIndex].Card?.Focus();
                });
                return;
            }

            var featured = DungeonRunEngine.GetSeriesBoonOffer(_run, node);
            var cost = DungeonRunEngine.BoonCardCost;
            if (_run.Fragments < cost)
            {
                ShowError("Need " + (cost - _run.Fragments) + " more Fragments to open a Boon Card (" + cost + " Fragments).");
                PlayCardRejectedNudge(clickedCard);
                return;
            }

            if (!DungeonRunEngine.TryChooseNode(_run, node.Id, _run.Revision, NextRequest("boon"), out var next, out var error))
            {
                ShowError(error);
                PlayCardRejectedNudge(clickedCard);
                return;
            }

            try { _store.Save(next); }
            catch (Exception exception)
            {
                ShowError("Could not save the Boon Card purchase. " + exception.Message);
                return;
            }

            _run = next;
            DungeonFlowContext.BeginDungeonFlowForEncounter(DungeonFlowContext.GetProfileForId(_run.ProfileId), _run, null);
            RunChanged?.Invoke(_run.Clone());
            if (_fragments != null) _fragments.text = _run.Fragments.ToString("N0");

            _pendingBoonNodeId = node.Id;
            _pendingBoonFeaturedOffer = featured;
            _pendingBoonOffers = BuildSeriesBoonTrio(featured);
            _selectedBoonIndex = -1;

            ShowError(null);
            PopulateBoonPage(_pendingBoonOffers, selectedIndex: -1);
            _boonTransition?.PlayEnter(clickedCard, featured, () =>
            {
                if (_boonChoiceSlots.Count > 1)
                    _boonChoiceSlots[1].Card?.Focus();
            });
        }

        private static SeriesBoonOffer[] BuildSeriesBoonTrio(SeriesBoonOffer featured)
        {
            if (featured == SeriesBoonOffer.StarEcho)
                return new[] { SeriesBoonOffer.EmberSeal, SeriesBoonOffer.StarEcho, SeriesBoonOffer.Lifebloom };
            return new[] { SeriesBoonOffer.EmberSeal, SeriesBoonOffer.IronWard, SeriesBoonOffer.Lifebloom };
        }

        private static string SeriesBoonEffectRichText(SeriesBoonOffer offer) => offer switch
        {
            SeriesBoonOffer.EmberSeal => "Gain <color=#2C63DC>12%</color> ATK\nnext battle.",
            SeriesBoonOffer.IronWard => "Start with an\n<color=#2C63DC>8%</color> HP shield.",
            SeriesBoonOffer.Lifebloom => "Restore <color=#2C63DC>15%</color> HP\nafter battle.",
            _ => "Gain <color=#2C63DC>+1</color> Power Gauge\nat battle start."
        };

        private void PopulateBoonPage(SeriesBoonOffer[] offers, int selectedIndex)
        {
            if (_seriesBoonPage == null || _boonPageCards == null || offers == null) return;
            if (_boonPageSeriesTitle != null)
                _boonPageSeriesTitle.text = "Series Dungeon";
            if (_boonPageFragments != null && _run != null)
                _boonPageFragments.text = _run.Fragments.ToString("N0") + " Fragments";

            _boonPageCards.Clear();
            _boonChoiceSlots.Clear();
            _selectedBoonIndex = selectedIndex;

            for (var i = 0; i < offers.Length; i++)
            {
                var idx = i;
                var offer = offers[i];
                var slot = new BoonChoiceSlot { Index = idx, Offer = offer };

                var card = new Button(() => SelectBoonChoice(idx))
                {
                    name = "boon-choice-" + idx,
                    tooltip = SeriesBoonTitle(offer)
                };
                card.AddToClassList("boon-choice-card");
                slot.Card = card;

                var surface = new VisualElement { name = "boon-card-surface-" + idx, pickingMode = PickingMode.Ignore };
                surface.AddToClassList("boon-card-surface");
                surface.generateVisualContent += ctx => SeriesDungeonVisuals.PaintBoonCardSurface(ctx, _selectedBoonIndex == slot.Index, slot.Hovered);
                slot.Surface = surface;
                card.Add(surface);

                var top = new VisualElement { pickingMode = PickingMode.Ignore };
                top.AddToClassList("boon-card-top");

                var emblem = new VisualElement { name = "boon-card-emblem-" + idx, pickingMode = PickingMode.Ignore };
                emblem.AddToClassList("boon-card-emblem");
                emblem.generateVisualContent += ctx => SeriesDungeonVisuals.PaintBoonEmblem(ctx, slot.Offer, _selectedBoonIndex == slot.Index);
                slot.Emblem = emblem;
                top.Add(emblem);

                var titleLabel = new Label(SeriesBoonTitle(offer))
                {
                    name = "boon-card-title-" + idx,
                    pickingMode = PickingMode.Ignore
                };
                titleLabel.AddToClassList("boon-card-title");
                top.Add(titleLabel);
                card.Add(top);

                var bottom = new VisualElement();
                bottom.AddToClassList("boon-card-bottom");

                var effectScroll = new ScrollView(ScrollViewMode.Vertical)
                {
                    name = "boon-card-effect-scroll",
                    horizontalScrollerVisibility = ScrollerVisibility.Hidden,
                    verticalScrollerVisibility = ScrollerVisibility.Auto
                };
                effectScroll.AddToClassList("boon-card-effect-scroll");
                if (effectScroll.verticalScroller != null)
                {
                    effectScroll.verticalScroller.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());
                    effectScroll.verticalScroller.RegisterCallback<PointerUpEvent>(evt => evt.StopPropagation());
                    effectScroll.verticalScroller.RegisterCallback<ClickEvent>(evt => evt.StopPropagation());
                }

                var effectLabel = new Label(SeriesBoonEffectRichText(offer))
                {
                    name = "boon-card-effect-text",
                    enableRichText = true,
                    pickingMode = PickingMode.Ignore
                };
                effectLabel.AddToClassList("boon-card-effect-text");
                effectScroll.Add(effectLabel);
                bottom.Add(effectScroll);
                card.Add(bottom);

                var outline = new VisualElement { name = "boon-card-outline-" + idx, pickingMode = PickingMode.Ignore };
                outline.AddToClassList("boon-card-outline");
                outline.generateVisualContent += ctx => SeriesDungeonVisuals.PaintBoonCardOutline(ctx, _selectedBoonIndex == slot.Index, slot.Hovered);
                slot.Outline = outline;
                card.Add(outline);

                card.RegisterCallback<PointerEnterEvent>(_ =>
                {
                    slot.Hovered = true;
                    slot.Surface?.MarkDirtyRepaint();
                    slot.Outline?.MarkDirtyRepaint();
                });
                card.RegisterCallback<PointerLeaveEvent>(_ =>
                {
                    slot.Hovered = false;
                    slot.Surface?.MarkDirtyRepaint();
                    slot.Outline?.MarkDirtyRepaint();
                });

                _boonChoiceSlots.Add(slot);
                _boonPageCards.Add(card);
            }

            UpdateBoonSelectionVisuals(animateSelection: false, previousIndex: -1);
        }

        private void SelectBoonChoice(int index)
        {
            if (_pendingBoonOffers == null || index < 0 || index >= _pendingBoonOffers.Length) return;
            var previousIndex = _selectedBoonIndex;
            _selectedBoonIndex = index;
            UpdateBoonSelectionVisuals(animateSelection: true, previousIndex: previousIndex);
            PlayBoonSelectSfx();
        }

        private void UpdateBoonSelectionVisuals(bool animateSelection, int previousIndex)
        {
            var hasSelection = _selectedBoonIndex >= 0 && _selectedBoonIndex < _boonChoiceSlots.Count;
            for (var i = 0; i < _boonChoiceSlots.Count; i++)
            {
                var slot = _boonChoiceSlots[i];
                var isSelected = i == _selectedBoonIndex;
                slot.Card.EnableInClassList("boon-choice-selected", isSelected);
                slot.Card.EnableInClassList("boon-choice-dimmed", hasSelection && !isSelected);
                slot.Surface?.MarkDirtyRepaint();
                slot.Emblem?.MarkDirtyRepaint();
                slot.Outline?.MarkDirtyRepaint();

                if (animateSelection && isSelected && Application.isPlaying && slot.Card.panel != null)
                {
                    SeriesDungeonVisuals.PlayBoonSelectionSparkle(slot.Card);
                    ScreenMotion.Cancel(slot.Card);
                    ScreenMotion.Animate(slot.Card, 210, progress =>
                    {
                        var eased = ScreenMotion.EaseOut(progress);
                        var sc = Mathf.Lerp(1.062f, 1.032f, eased);
                        slot.Card.style.scale = new Scale(new Vector3(sc, sc, 1f));
                    }, () => slot.Card.style.scale = StyleKeyword.Null);
                }
            }

            if (_boonPageSelectionHint != null)
            {
                if (hasSelection)
                {
                    _boonPageSelectionHint.text = "Selected: " + SeriesBoonTitle(_boonChoiceSlots[_selectedBoonIndex].Offer) + "  ·  Press Confirm to claim";
                    _boonPageSelectionHint.AddToClassList("boon-selection-hint-active");
                }
                else
                {
                    _boonPageSelectionHint.text = "Select a Boon card above";
                    _boonPageSelectionHint.RemoveFromClassList("boon-selection-hint-active");
                }
            }

            if (_boonConfirmButton != null)
            {
                _boonConfirmButton.SetEnabled(hasSelection);
                if (animateSelection && hasSelection && previousIndex < 0 && Application.isPlaying && _boonConfirmButton.panel != null)
                    ScreenMotion.Pulse(_boonConfirmButton, sparkle: false);
            }
        }

        private void ConfirmSeriesBoonSelection()
        {
            if (_pendingBoonOffers == null || _selectedBoonIndex < 0 || _selectedBoonIndex >= _pendingBoonOffers.Length)
            {
                ShowError("Select one of the Boon cards first.");
                return;
            }

            var chosen = _pendingBoonOffers[_selectedBoonIndex];
            var nodeId = _pendingBoonNodeId;
            ClearPendingBoonDraft();
            ShowError(null);

            _boonTransition?.PlayExit(() =>
            {
                _animateNextDeckReveal = false;
                Refresh();
                var nextNode = _run?.FindNode(nodeId);
                var nextOffer = nextNode != null ? DungeonRunEngine.GetSeriesBoonOffer(_run, nextNode) : default;
                SetBoonFeedback("Claimed " + SeriesBoonTitle(chosen) + "  ·  Spent " + DungeonRunEngine.BoonCardCost +
                    " Fragments  ·  Next offer: " + SeriesBoonTitle(nextOffer));
                _rows?.Q<Button>("route-node-" + nodeId)?.Focus();
            });
        }

        private void CloseBoonPage()
        {
            if (_seriesBoonPage == null || _seriesBoonPage.style.display.value == DisplayStyle.None) return;
            ShowError(null);
            var nodeId = _pendingBoonNodeId ?? _inspectedNodeId;
            _boonTransition?.PlayExit(() =>
            {
                _animateNextDeckReveal = false;
                Refresh();
                _rows?.Q<Button>("route-node-" + nodeId)?.Focus();
            });
        }

        private void PlayCardRejectedNudge(VisualElement card)
        {
            if (card == null || !Application.isPlaying || card.panel == null) return;
            ScreenMotion.Cancel(card);
            ScreenMotion.Animate(card, 240, progress =>
            {
                var decay = 1f - progress;
                var dx = Mathf.Sin(progress * Mathf.PI * 5f) * 9f * decay;
                card.style.translate = new Translate(dx, 0f);
            }, () => card.style.translate = StyleKeyword.Null);
        }

        private void PlayBoonSelectSfx()
        {
            if (!Application.isPlaying) return;
            if (_boonSelectClip == null)
                _boonSelectClip = Resources.Load<AudioClip>("Audio/Battle/card-selecting");
            if (_boonSelectClip == null) return;
            if (_uiAudioSource == null)
            {
                _uiAudioSource = GetComponent<AudioSource>() ?? gameObject.AddComponent<AudioSource>();
                _uiAudioSource.playOnAwake = false;
                _uiAudioSource.spatialBlend = 0f;
            }
            _uiAudioSource.pitch = UnityEngine.Random.Range(0.97f, 1.04f);
            _uiAudioSource.PlayOneShot(_boonSelectClip, 0.72f);
        }

        private void CloseSeriesDetails()
        {
            if (_seriesInspector == null) return;
            CloseEnemyDetails();
            if (Application.isPlaying && _seriesInspector.style.display.value == DisplayStyle.Flex)
                ScreenMotion.Hide(_seriesInspector);
            else
                _seriesInspector.style.display = DisplayStyle.None;
            _rows?.Q<Button>("route-node-" + _inspectedNodeId)?.Focus();
        }

        private void OpenRunDetailsModal()
        {
            if (_runDetailsModal == null || _run == null) return;
            PopulateRunDetails();
            if (Application.isPlaying)
                ScreenMotion.ShowModal(_runDetailsModal, _runDetailsModal.Q("series-run-details-dialog"));
            else
                _runDetailsModal.style.display = DisplayStyle.Flex;
            _closeRunDetailsButton?.Focus();
        }

        private void CloseRunDetailsModal()
        {
            if (_runDetailsModal == null) return;
            if (Application.isPlaying && _runDetailsModal.style.display.value == DisplayStyle.Flex)
                ScreenMotion.Hide(_runDetailsModal);
            else
                _runDetailsModal.style.display = DisplayStyle.None;
            _runDetailsButton?.Focus();
        }

        private void OpenHelpModal()
        {
            if (_helpModal == null) return;
            if (Application.isPlaying)
                ScreenMotion.ShowModal(_helpModal, _helpModal.Q("series-help-dialog"));
            else
                _helpModal.style.display = DisplayStyle.Flex;
            _closeHelpButton?.Focus();
        }

        private void CloseHelpModal()
        {
            if (_helpModal == null) return;
            if (Application.isPlaying && _helpModal.style.display.value == DisplayStyle.Flex)
                ScreenMotion.Hide(_helpModal);
            else
                _helpModal.style.display = DisplayStyle.None;
            _seriesHelpButton?.Focus();
        }

        private void PopulateRunDetails()
        {
            if (_run == null || _runDetailsContent == null) return;
            var profile = DungeonFlowContext.GetProfileForId(_run.ProfileId);
            var difficulty = DungeonDifficulty.Display(DungeonDifficulty.Level(_run.DifficultyBonusPercent));
            var living = _run.Roster.Count(f => !f.IsDefeated && f.CurrentHealth > 0);
            if (_runDetailsMeta != null)
                _runDetailsMeta.text = $"{profile.DisplayName}  ·  {difficulty}  ·  {_run.Fragments:N0} Fragments  ·  {living}/{_run.Roster.Count} Fighters Ready";

            _runDetailsContent.Clear();
            foreach (var fighter in _run.Roster.OrderBy(f => f.IsDefeated).ThenBy(f => f.DefinitionId, StringComparer.Ordinal))
            {
                var asset = CharacterIconView.FindCharacter(fighter.DefinitionId);
                var row = new VisualElement();
                row.AddToClassList("series-roster-row");
                row.EnableInClassList("series-roster-row-defeated", fighter.IsDefeated);
                row.Add(CharacterIconView.Create(asset, 54));

                var copy = new VisualElement();
                copy.AddToClassList("series-roster-copy");
                var name = new Label(asset?.FighterName ?? fighter.DefinitionId);
                name.AddToClassList("series-roster-name");
                copy.Add(name);

                var maxHp = Math.Max(1, fighter.Stats?.MaxHealth ?? 1);
                var curHp = fighter.IsDefeated ? 0 : Math.Max(0, fighter.CurrentHealth);
                var hpText = fighter.IsDefeated
                    ? "DEFEATED · UNAVAILABLE"
                    : $"Lv {fighter.Level} · C{fighter.ConstellationTier} · {curHp:N0} / {maxHp:N0} HP";
                var hpLabel = new Label(hpText);
                hpLabel.AddToClassList("series-roster-hp");
                copy.Add(hpLabel);

                var track = new VisualElement();
                track.AddToClassList("series-hp-track");
                var fill = new VisualElement();
                fill.AddToClassList("series-hp-fill");
                fill.style.width = Length.Percent(Mathf.Clamp01((float)curHp / maxHp) * 100f);
                track.Add(fill);
                copy.Add(track);

                row.Add(copy);
                _runDetailsContent.Add(row);
            }
        }

        private void RefreshSeriesStage()
        {
            if (_run == null || _run.Mode != DungeonMode.SeriesDungeon) return;
            var profile = DungeonFlowContext.GetProfileForId(_run.ProfileId);
            var catalog = DungeonFlowContext.Catalog;
            if (!DungeonRunEngine.TryRefreshSeriesStage(_run, _run.Revision, NextRequest("refresh-stage"),
                out var next, out var error, catalog, profile))
            {
                ShowError(error);
                return;
            }
            try { _store.Save(next); }
            catch (Exception exception)
            {
                ShowError("Could not save refreshed stage cards. " + exception.Message);
                return;
            }
            _run = next;
            CloseBoonPageImmediate();
            ClearPendingBoonDraft();
            DungeonFlowContext.BeginDungeonFlowForEncounter(profile, _run, null);
            RunChanged?.Invoke(_run.Clone());
            ShowError(null);
            _animateNextDeckReveal = true;
            Refresh();
            var remaining = DungeonRunEngine.SeriesRefreshesRemaining(_run);
            SetBoonFeedback("Stage cards refreshed  ·  " + remaining + (remaining == 1 ? " refresh remaining" : " refreshes remaining"));
        }

        private void SetBoonFeedback(string message)
        {
            if (_boonFeedback == null) return;
            _boonFeedback.text = message ?? string.Empty;
            _boonFeedback.style.display = string.IsNullOrEmpty(message) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private void RenderBattleInspection(RouteNodeState node, VisualElement container = null)
        {
            var host = container ?? _choicePanel;
            var formationHeading = new VisualElement(); formationHeading.AddToClassList("stage-formation-heading"); host.Add(formationHeading);
            formationHeading.Add(new Label("Enemy Preview") { name = "enemy-formation-title" });
            var cc = new Label("CC  " + node.EnemyTeamSnapshot.Sum(f => (long)(f.Stats?.CombatClass ?? 0)).ToString("N0")); cc.AddToClassList("stage-team-cc"); formationHeading.Add(cc);
            var grid = new VisualElement { name = "enemy-info-grid" }; host.Add(grid);
            // UnityEngine.Object overloads ==/!= for missing serialized references. The C# null
            // conditional operator does not use that overload, so a missing targetTexture can
            // still pass through and throw when RenderTexture.width is read.
            var targetTexture = _document.panelSettings == null ? null : _document.panelSettings.targetTexture;
            var width = targetTexture != null ? targetTexture.width : Screen.width;
            CharacterGridView.Populate(grid, node.EnemyTeamSnapshot.OrderBy(f => f.IsReserve).ThenBy(f => f.FormationSlot)
                .Select(f => CharacterIconView.FindCharacter(f.DefinitionId)), select: c => RenderEnemyDetails(node.EnemyTeamSnapshot.Find(f => f.DefinitionId == c.DefinitionId), grid.Q("character-" + c.DefinitionId)),
                badge: c => node.EnemyTeamSnapshot.Any(f => f.DefinitionId == c.DefinitionId && f.IsReserve) ? "SUB" :
                    (node.EnemyTeamSnapshot.Find(f => f.DefinitionId == c.DefinitionId)?.FormationSlot + 1).ToString(), iconSize: width < 1400 ? 104 : 128,
                showNames: false);
            var rewardHeading = new VisualElement(); rewardHeading.AddToClassList("stage-reward-heading-row"); host.Add(rewardHeading);
            rewardHeading.Add(new Label("Rewards") { name = "stage-reward-heading" });
            var basket = new Label(DungeonRewards.ArtifactBasketLabel(_run.RewardPhase, _run.RewardSubPhase)); basket.AddToClassList("stage-basket-badge"); rewardHeading.Add(basket);
            var rewardScroll = new ScrollView(ScrollViewMode.Horizontal)
            { name = "stage-reward-scroll", horizontalScrollerVisibility = ScrollerVisibility.Hidden, verticalScrollerVisibility = ScrollerVisibility.Hidden };
            rewardScroll.AddToClassList("stage-reward-scroll"); host.Add(rewardScroll);
            var rewards = new VisualElement { name = "stage-reward-grid" }; rewardScroll.Add(rewards);
            ItemRewardView.Populate(rewards, DungeonRewards.Preview(_run, node), _document.rootVisualElement,
                rule: item => DungeonRewards.PreviewRule(item, _run.DifficultyBonusPercent, node.Type,
                    new DungeonProfile { Phase = _run.RewardPhase, SubPhase = _run.RewardSubPhase, Mode = _run.Mode }),
                previewArtifactRarity: DungeonRewards.HighestArtifact(_run.DifficultyBonusPercent), previewOnly: true);
            if (container == _stagePageNodeActions)
            {
                var tileSide = width < 1400 ? 78f : 92f;
                var footerH = width < 1400 ? 18f : 20f;
                foreach (var tile in rewards.Children())
                {
                    tile.style.width = tileSide + 4f;
                    tile.style.minWidth = tileSide + 4f;
                    tile.style.height = tileSide + footerH + 4f;
                    tile.style.minHeight = tileSide + footerH + 4f;
                    var frame = tile.Q(className: "item-reward-frame");
                    if (frame != null)
                    {
                        frame.style.width = tileSide;
                        frame.style.height = tileSide + footerH;
                        var icon = frame.Q(className: "item-reward-icon");
                        if (icon != null && !tile.ClassListContains("artifact-item-tile"))
                            icon.style.height = tileSide - 4f;
                        var amt = frame.Q(className: "item-reward-amount");
                        if (amt != null) amt.style.height = footerH;
                    }
                }
            }
            if (node.Type == RouteNodeType.Battle || node.Type == RouteNodeType.Elite)
            {
                var bonus = node.Type == RouteNodeType.Elite ? "Double currency and materials. " : "";
                var recovery = new Label(bonus + $"On victory, active survivors recover {DungeonRunEngine.VictoryHealPercent}% of max HP.");
                recovery.AddToClassList("stage-tactic");
                host.Add(recovery);
            }
        }

        private void CloseEnemyDetails()
        {
            var overlay = _enemyOverlay; _enemyOverlay = null;
            if (overlay?.userData is Action close) close(); else overlay?.RemoveFromHierarchy();
        }

        private void RenderEnemyDetails(EncounterFighterSnapshot fighter, VisualElement anchor = null)
        {
            if (fighter == null) return;
            CloseEnemyDetails();
            _enemyOverlay = CharacterLookup.Show(_document.rootVisualElement,
                CharacterIconView.FindCharacter(fighter.DefinitionId), anchor, enemy: fighter,
                profile: DungeonFlowContext.GetProfileForId(_run.ProfileId), onClose: () => _enemyOverlay = null);
        }

        private VisualElement SupportCard(string kind, string title, string value, string copy)
        {
            var card = new VisualElement { name = kind + "-preview" }; card.AddToClassList("support-preview"); card.AddToClassList("support-" + kind);
            var header = new VisualElement(); header.AddToClassList("support-heading"); card.Add(header);
            var emblem = new VisualElement(); emblem.AddToClassList("support-emblem"); header.Add(emblem);
            var copyBlock = new VisualElement(); copyBlock.AddToClassList("support-heading-copy"); header.Add(copyBlock);
            var heading = new Label(title); heading.AddToClassList("support-title"); copyBlock.Add(heading);
            var amount = new Label(value); amount.AddToClassList("support-value"); copyBlock.Add(amount);
            var description = new Label(copy); description.AddToClassList("support-copy"); card.Add(description);
            _choicePanel.Add(card); return card;
        }

        private void RenderRestChoices()
        {
            var injured = _run.Roster.Exists(f => !f.IsDefeated && f.CurrentHealth > 0 && f.CurrentHealth < f.Stats.MaxHealth);
            var card = SupportCard("rest", "RECOVERY POINT", "+40% MAX HP", "Restore living fighters. Defeated fighters remain unavailable until this run ends.");
            foreach (var fighter in _run.Roster.OrderBy(f => f.IsDefeated))
            {
                var line = new VisualElement(); line.AddToClassList("recovery-fighter"); card.Add(line);
                line.Add(CharacterIconView.Create(CharacterIconView.FindCharacter(fighter.DefinitionId), 48));
                var recovered = Math.Min(fighter.Stats.MaxHealth, fighter.CurrentHealth + Math.Max(1, fighter.Stats.MaxHealth * 40L / 100));
                var label = new Label((CharacterIconView.FindCharacter(fighter.DefinitionId)?.FighterName ?? fighter.DefinitionId) + "\n" +
                    (fighter.IsDefeated ? "DEFEATED · UNAVAILABLE" : fighter.CurrentHealth.ToString("N0") + " → " + recovered.ToString("N0") + " HP"));
                line.Add(label);
            }
            var heal = new Button(() => ApplyRest(injured ? RestChoice.HealLiving : RestChoice.Continue, null))
                { text = injured ? "Recover fighters →" : "Continue →", name = "rest-confirm" };
            heal.AddToClassList("primary-button"); heal.AddToClassList("route-content-action"); (_commitPanel ?? _choicePanel).Add(heal);
        }

        private void RenderBoonChoices(RouteNodeState node)
        {
            var boost = node.StatBoost ?? DungeonStatBoost.Generate(_run.Seed, node.Id);
            SupportCard("boon", "STAT BLESSING", boost.Description, "One random stat, one random increase. Applies to living fighters and later recruits for this run.");
            var claimed = _run.StatBoosts.Exists(b => b.NodeId == node.Id);
            var button = new Button(() => ChooseBoon("stat-boost:" + node.Id))
                { text = claimed ? "Blessing claimed" : "Claim " + boost.Description + " →", name = "boon-confirm" };
            button.AddToClassList("primary-button"); button.AddToClassList("route-content-action"); (_commitPanel ?? _choicePanel).Add(button);
            if (_run.StatBoosts.Count > 0)
            {
                var summary = new Label("RUN BLESSINGS · " + string.Join(" · ", _run.StatBoosts.Select(b => b.Description)));
                summary.AddToClassList("support-copy"); _choicePanel.Add(summary);
            }
        }

        private void RenderSeriesBoon(RouteNodeState node)
        {
            var cost = DungeonRunEngine.BoonCardCost;
            var card = SupportCard("boon", "ENTRY COST", cost + " Fragments",
                "Opening this card deals a new Boon Card. Boon effects are coming later.");
            var emblem = card.Q(className: "support-emblem");
            if (emblem != null) emblem.generateVisualContent += SeriesDungeonVisuals.PaintFragmentCrystal;
            var revision = _run.Revision;
            var button = new Button(() => OpenSeriesBoon(node.Id, revision))
            {
                text = _run.Fragments < cost ? "Need " + (cost - _run.Fragments) + " more Fragments" : "Open Boon Card",
                name = "boon-confirm"
            };
            button.AddToClassList("primary-button");
            button.AddToClassList("route-content-action");
            (_commitPanel ?? _choicePanel).Add(button);
        }

        private void OpenSeriesBoon(string nodeId, long revision)
        {
            if (!DungeonRunEngine.TryChooseNode(_run, nodeId, revision, NextRequest("boon"), out var next, out var error))
            { ShowError(error); return; }
            try { _store.Save(next); }
            catch (Exception exception)
            { ShowError("Could not save the Boon Card. " + exception.Message); return; }
            _run = next;
            DungeonFlowContext.BeginDungeonFlowForEncounter(DungeonFlowContext.GetProfileForId(_run.ProfileId), _run, null);
            RunChanged?.Invoke(_run.Clone());
            CloseSeriesDetails();
            ShowError(null);
            Refresh();
            SetBoonFeedback("Spent " + DungeonRunEngine.BoonCardCost + " Fragments  ·  New offer: " +
                SeriesBoonTitle(DungeonRunEngine.GetSeriesBoonOffer(_run, _run.FindNode(nodeId))));
        }

        private void ShowPendingRewards()
        {
            if (_document?.rootVisualElement == null || _run == null || _rewardSequence != null) return;
            var receipt = _run.Rewards.FirstOrDefault(r => !r.CompletionBonus && !_run.PresentedRewardIds.Contains(r.Id));
            if (receipt == null) return;
            var root = _document.rootVisualElement;
            var runId = _run.RunId;
            // A saved receipt is only presented as obtained after its idempotent account delivery.
            if (PlayerInventoryService.Instance?.Snapshot?.items?.ClaimedReceiptIds.Contains(receipt.Id) != true)
            { ShowError("Rewards are saved. Inventory delivery is still pending."); return; }
            _rewardSequence = new SummonSequenceView(root);
            try
            {
                _rewardSequence.PlayItems(receipt, () =>
                {
                    _rewardSequence?.Dispose(); _rewardSequence = null;
                    if (!isActiveAndEnabled || _run == null || _run.RunId != runId) return;
                    if (!DungeonRunEngine.TryAcknowledgeReward(_run, receipt.Id, _run.Revision, NextRequest("reward-ack"), out var next, out var error))
                    { ShowError(error); ShowPendingRewards(); return; }
                    try { _store.Save(next); }
                    catch (Exception exception)
                    { ShowError("Could not save reward acknowledgment. Please retry: " + exception.Message); ShowPendingRewards(); return; }
                    _run = next;
                    DungeonFlowContext.BeginDungeonFlowForEncounter(DungeonFlowContext.GetProfileForId(_run.ProfileId), _run, null);
                    RunChanged?.Invoke(_run.Clone());
                    ItemRewardView.CloseTooltip(root);
                    ShowPendingRewards();
                });
            }
            catch (Exception error)
            {
                _rewardSequence?.Dispose(); _rewardSequence = null;
                ShowError("Your rewards are saved. Reopen the route to view them: " + error.Message);
                Debug.LogException(error, this);
            }
        }

        public void PresentSavedRewards() => ShowPendingRewards();

        private bool CommitInspectedNode()
        {
            var nodeId = _inspectedNodeId ?? _run.CurrentNodeId;
            if (nodeId == _run.CurrentNodeId && _run.FindNode(nodeId)?.Progress == RouteNodeProgress.Selected)
            {
                var node = _run.FindNode(nodeId);
                if (_run.Status == RunStatus.InProgress && DungeonRewards.IsBattle(node.Type) && !_run.Rewards.Exists(r => r.NodeId == nodeId))
                {
                    if (!DungeonRunEngine.TryRetryBattle(_run, _run.Revision, NextRequest("retry"), out var retry, out var retryError))
                    { ShowError(retryError); return false; }
                    _run = retry; PersistAndNotify();
                }
                return true;
            }
            if (DungeonRunEngine.TryChooseNode(_run, nodeId, _run.Revision, NextRequest("node"), out var next, out var error))
            {
                _run = next;
                PersistAndNotify();
                return true;
            }
            else ShowError(error);
            return false;
        }

        private void ApplyRest(RestChoice choice, string fighterId)
        {
            if (!CommitInspectedNode()) return;
            if (DungeonRunEngine.TryApplyRest(_run, choice, fighterId, _run.Revision, NextRequest("rest"), out var next, out var error))
            {
                _run = next;
                PersistAndNotify();
                Refresh();
            }
            else ShowError(error);
        }

        private void ChooseBoon(string boonId)
        {
            if (!CommitInspectedNode()) return;
            if (DungeonRunEngine.TryChooseBoon(_run, boonId, _run.Revision, NextRequest("boon"), out var next, out var error))
            {
                _run = next;
                PersistAndNotify();
                Refresh();
            }
            else ShowError(error);
        }

        private void BuildEncounter()
        {
            if (_run == null || _run.Status != RunStatus.InBattle) return;
            EncounterReady?.Invoke(new EncounterProjection { BattleId = _run.PendingBattleId, RunRevision = _run.Revision });
        }

        private void Abandon()
        {
            if (_run == null) return;
            if (!_confirmAbandon)
            {
                _confirmAbandon = true;
                ShowError("Choose Abandon again to end this run. Permanent roster ownership is kept.");
                if (_abandonButton != null) _abandonButton.text = "Confirm abandon";
                return;
            }
            if (DungeonRunEngine.TryAbandon(_run, _run.Revision, NextRequest("abandon"), out var next, out var error))
            {
                _confirmAbandon = false;
                _run = next; PersistAndNotify();
                if (!TryDeliverRewards()) { Refresh(); return; }
                _run = null;
                _store.Clear();
                DungeonFlowContext.Clear();
                if (ReturnToEntryRequested != null)
                {
                    ReturnToEntryRequested.Invoke();
                }
                else
                {
                    FightingAllstar.Presentation.ScreenMotion.LoadScene("Combat");
                }
            }
            else { _confirmAbandon = false; ShowError(error); }
        }

        private void ReturnToDungeonSelect()
        {
            if (!TryDeliverRewards()) return;
            _store.Clear();
            _run = null;
            DungeonFlowContext.Clear();
            if (ReturnToEntryRequested != null)
            {
                ReturnToEntryRequested.Invoke();
            }
            else
            {
                FightingAllstar.Presentation.ScreenMotion.LoadScene("Combat");
            }
        }

        private void ReturnToPlayModes()
        {
            // Keep the active run persisted so returning to Dungeon resumes cleanly.
            FrontEndController.ReturnToPlay();
        }

        private void ReturnHome()
        {
            // The active run stays persisted so returning from Home resumes the map.
            FightingAllstar.Presentation.ScreenMotion.LoadScene("MainMenu");
        }

        private void PersistAndNotify()
        {
            if (_run == null) return;
            // Persist receipts before wallet writes. A restart safely retries unclaimed victories.
            _store.Save(_run);
            DungeonFlowContext.BeginDungeonFlowForEncounter(DungeonFlowContext.GetProfileForId(_run.ProfileId), _run, null);
            TryDeliverRewards();
            RunChanged?.Invoke(_run.Clone());
        }

        private bool TryDeliverRewards()
        {
            if (_run == null || (_run.Rewards.Count == 0 && _run.Status != RunStatus.Completed)) return true;
            var inventory = PlayerInventoryService.Instance;
            if (inventory == null) { ShowError("Rewards are saved and will be delivered when your inventory is available."); return false; }
            try
            {
                foreach (var reward in _run.Rewards) inventory.GrantDungeonReward(reward);
                if (_run.Status == RunStatus.Completed && !_run.RewardClaimed)
                {
                    _run.RewardClaimed = true;
                }
                _store.Save(_run);
                return true;
            }
            catch (Exception error) { ShowError("Reward delivery will retry: " + error.Message); return false; }
        }

        private string NextRequest(string action) => _run.RunId + ":ui:" + action + ":" + _run.Revision + ":" + (++_requestSequence);
        private static bool IsElementVisible(VisualElement element)
        {
            if (element == null) return false;
            return element.style.display.keyword != StyleKeyword.Null
                ? element.style.display.value != DisplayStyle.None
                : element.resolvedStyle.display != DisplayStyle.None;
        }

        private void ShowError(string error)
        {
            var label = IsElementVisible(_seriesBoonPage) ? _boonPageError
                : IsElementVisible(_seriesStagePage) ? _stagePageError
                : IsElementVisible(_seriesInspector) ? _inspectorError
                : _error;
            if (label != null)
            {
                label.text = error ?? string.Empty;
                if (label == _error || label == _stagePageError || label == _boonPageError)
                    label.style.display = string.IsNullOrEmpty(error) ? DisplayStyle.None : DisplayStyle.Flex;
            }
        }

        private static string NodeLabel(RouteNodeState node)
        {
            var label = node.Type.ToString();
            if (node.Type == RouteNodeType.Battle || node.Type == RouteNodeType.Elite || node.Type == RouteNodeType.Boss)
            {
                label += "\n";
                foreach (var fighter in node.EnemyTeamSnapshot) label += fighter.DefinitionId.Replace("fighter.", string.Empty) + " ";
            }
            return label + "\n" + node.Progress;
        }
    }
}
