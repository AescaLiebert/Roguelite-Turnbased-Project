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
        private VisualElement _boundRoot, _seriesInspector;
        private Button _closeSeriesInspector;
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
            if (_abandonButton != null) _abandonButton.clicked -= Abandon;
            if (_returnLoadoutButton != null) _returnLoadoutButton.clicked -= ReturnToDungeonSelect;
            if (_closeSeriesInspector != null) _closeSeriesInspector.clicked -= CloseSeriesDetails;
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
            _summary = root.Q<Label>("route-summary");
            _fragments = root.Q<Label>("fragment-balance");
            _boonFeedback = root.Q<Label>("boon-feedback");
            _seriesInspector = root.Q("series-inspector");
            _closeSeriesInspector = root.Q<Button>("close-series-inspector");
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
            if (_boonFeedback != null) _boonFeedback.text = string.Empty;
            _inspectedNodeId = null;
            _confirmAbandon = false;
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
            if (_boonFeedback != null) _boonFeedback.text = string.Empty;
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
            if (_title != null) _title.text = profile.DisplayName +
                (seriesDungeon ? (_run.Status == RunStatus.Completed ? " · Dungeon cleared" : string.Empty) :
                    legacySeriesRoute ? " · Legacy route" : " · " + _run.Status);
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
            if (!seriesDungeon || _seriesInspector?.style.display.value == DisplayStyle.Flex) RenderSelectedNode();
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
        }

        private void RenderSeriesCards()
        {
            _board = null;
            var current = _run.FindNode(_run.CurrentNodeId);
            var total = _run.Nodes.Max(n => n.Row);
            var stage = Math.Min(total, current.Row + (current.Progress == RouteNodeProgress.Completed ? 1 : 0));
            if (_summary != null)
                _summary.text = DungeonDifficulty.Display(DungeonDifficulty.Level(_run.DifficultyBonusPercent)) + "  /  Stage " + stage + " of " + total;
            var stageCards = _run.Nodes.Where(node => node.Row == stage).ToList();
            if (!stageCards.Exists(node => node.Id == _inspectedNodeId))
                _inspectedNodeId = stage == current.Row ? current.Id : stageCards[0].Id;
            var cleared = _run.Nodes.Count(node => DungeonRewards.IsBattle(node.Type) && node.Progress == RouteNodeProgress.Completed);
            var progress = _boundRoot.Q("series-progress");
            progress.Clear();
            for (var number = 1; number <= total; number++)
            {
                var step = new Label(number.ToString()) { tooltip = "Stage " + number + (number % 3 == 0 ? " · Boss" : string.Empty) };
                step.AddToClassList("series-progress-step");
                step.EnableInClassList("series-progress-boss", number % 3 == 0);
                step.EnableInClassList("series-progress-cleared", number <= cleared);
                step.EnableInClassList("series-progress-current", number == stage && number > cleared);
                progress.Add(step);
            }
            var deck = new VisualElement { name = "series-cards" };
            deck.AddToClassList("series-card-deck");
            _rows.Add(deck);
            foreach (var node in stageCards)
            {
                var boon = node.Type == RouteNodeType.Boon;
                var offer = boon ? DungeonRunEngine.GetSeriesBoonOffer(_run, node) : default;
                var card = new Button(() => InspectNode(node.Id)) { name = "route-node-" + node.Id };
                card.AddToClassList("series-card");
                card.AddToClassList("series-card-" + node.Type.ToString().ToLowerInvariant());
                card.EnableInClassList("series-card-refreshed", boon && node.BoonPurchases > 0);
                card.EnableInClassList("series-card-bypassed", node.Progress == RouteNodeProgress.Bypassed);
                var kind = new Label(SeriesCardTitle(node.Type));
                kind.AddToClassList("series-card-kind");
                card.Add(kind);
                var art = new VisualElement();
                art.AddToClassList("series-card-art");
                var lead = node.EnemyTeamSnapshot.FirstOrDefault(f => !f.IsReserve);
                var character = lead == null ? null : CharacterIconView.FindCharacter(lead.DefinitionId);
                if (boon)
                {
                    var emblem = new VisualElement();
                    emblem.AddToClassList("series-boon-emblem");
                    emblem.AddToClassList("series-boon-" + offer.ToString().ToLowerInvariant());
                    art.Add(emblem);
                }
                else if (character != null)
                {
                    var portrait = new Image { sprite = character.FighterPic ?? character.FighterIcon, scaleMode = ScaleMode.ScaleToFit };
                    portrait.AddToClassList("series-card-portrait");
                    art.Add(portrait);
                }
                card.Add(art);
                var title = new Label(boon ? SeriesBoonTitle(offer) : character?.FighterName ?? SeriesCardTitle(node.Type));
                title.AddToClassList("series-card-title");
                card.Add(title);
                var value = boon ? "−" + DungeonRunEngine.BoonCardCost :
                    "+" + DungeonRunEngine.FragmentReward(node.Type);
                var amount = new Label(node.Progress == RouteNodeProgress.Completed ? "Cleared" : value + " Fragments");
                amount.AddToClassList("series-card-amount");
                card.Add(amount);
                deck.Add(card);
            }
        }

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
            CloseEnemyDetails(); _choicePanel.Clear();
            _commitPanel?.Clear();
            var node = DungeonRunEngine.InspectNode(_run, _inspectedNodeId ?? _run.CurrentNodeId);
            if (node == null) return;
            var heading = new VisualElement(); heading.AddToClassList("stage-identity"); _choicePanel.Add(heading);
            var emblem = new VisualElement(); emblem.AddToClassList("stage-emblem"); emblem.AddToClassList("stage-" + node.Type.ToString().ToLowerInvariant()); heading.Add(emblem);
            var seriesDungeon = _run.Mode == DungeonMode.SeriesDungeon;
            var title = new Label(seriesDungeon ? (node.Type == RouteNodeType.Boon
                ? SeriesBoonTitle(DungeonRunEngine.GetSeriesBoonOffer(_run, node)) : SeriesCardTitle(node.Type)) :
                "STAGE " + (node.Row + 1) + " · " + node.Type.ToString().ToUpperInvariant()) { name = "choice-title" }; heading.Add(title);
            var selected = node.Id == _run.CurrentNodeId && node.Progress == RouteNodeProgress.Selected;
            var actionable = DungeonRunEngine.CanEnterNode(_run, node.Id) || selected &&
                (_run.Status == RunStatus.InBattle || _run.Status == RunStatus.InProgress);
            var status = new Label(node.Progress.ToString().ToUpperInvariant()) { name = "inspection-status" }; status.AddToClassList("stage-status");
            status.EnableInClassList("available", actionable); heading.Add(status);
            if (!string.IsNullOrWhiteSpace(node.TacticalTag)) { var tag = new Label(node.TacticalTag); tag.AddToClassList("stage-tactic"); _choicePanel.Add(tag); }
            if (node.Type == RouteNodeType.Start) _choicePanel.Add(new Label("Select a platform to inspect its formation and rewards."));
            if (DungeonRewards.IsBattle(node.Type)) RenderBattleInspection(node);
            if (node.Type == RouteNodeType.Rest) RenderRestChoices();
            else if (node.Type == RouteNodeType.Boon && seriesDungeon)
                RenderSeriesBoon(node);
            else if (node.Type == RouteNodeType.Boon || !seriesDungeon && node.Type == RouteNodeType.Elite && selected && _run.Status == RunStatus.InProgress && _run.Rewards.Exists(r => r.NodeId == node.Id))
                RenderBoonChoices(node);
            else if (DungeonRewards.IsBattle(node.Type) && node.Progress != RouteNodeProgress.Completed)
            {
                var enter = new Button(() => { if (CommitInspectedNode()) { CloseSeriesDetails(); Refresh(); BuildEncounter(); } })
                    { text = selected && _run.Status == RunStatus.InProgress ? "RETRY · PREPARE TEAM →" : selected ? "RESUME · PREPARE TEAM →" : "PREPARE TEAM →", name = "enter-stage-button" };
                enter.AddToClassList("primary-button");
                enter.AddToClassList("prepare-team-button");
                enter.SetEnabled(actionable);
                (_commitPanel ?? _choicePanel).Add(enter);
            }
            foreach (var button in _choicePanel.Query<Button>(className: "route-content-action").ToList()) button.SetEnabled(actionable);
            if (_commitPanel != null)
                foreach (var button in _commitPanel.Query<Button>(className: "route-content-action").ToList()) button.SetEnabled(actionable);
        }

        public void InspectNode(string nodeId)
        {
            if (DungeonRunEngine.InspectNode(_run, nodeId) == null) return;
            _inspectedNodeId = nodeId;
            if (_board != null)
                foreach (var tile in _board.Query<Button>().ToList()) tile.EnableInClassList("tile-inspected", tile.name == "route-node-" + nodeId);
            if (_seriesInspector != null)
            {
                _seriesInspector.style.display = DisplayStyle.Flex;
                _closeSeriesInspector.Focus();
            }
            ShowError(null); RenderSelectedNode();
        }

        private void CloseSeriesDetails()
        {
            if (_seriesInspector == null) return;
            CloseEnemyDetails();
            _seriesInspector.style.display = DisplayStyle.None;
            _rows?.Q<Button>("route-node-" + _inspectedNodeId)?.Focus();
        }

        private void RenderBattleInspection(RouteNodeState node)
        {
            var formationHeading = new VisualElement(); formationHeading.AddToClassList("stage-formation-heading"); _choicePanel.Add(formationHeading);
            formationHeading.Add(new Label("ENEMY FORMATION") { name = "enemy-formation-title" });
            var cc = new Label("CC  " + node.EnemyTeamSnapshot.Sum(f => (long)(f.Stats?.CombatClass ?? 0)).ToString("N0")); cc.AddToClassList("stage-team-cc"); formationHeading.Add(cc);
            var grid = new VisualElement { name = "enemy-info-grid" }; _choicePanel.Add(grid);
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
            var rewardHeading = new VisualElement(); rewardHeading.AddToClassList("stage-reward-heading-row"); _choicePanel.Add(rewardHeading);
            rewardHeading.Add(new Label("REWARDS") { name = "stage-reward-heading" });
            var basket = new Label(DungeonRewards.ArtifactBasketLabel(_run.RewardPhase, _run.RewardSubPhase)); basket.AddToClassList("stage-basket-badge"); rewardHeading.Add(basket);
            var rewardScroll = new ScrollView(ScrollViewMode.Horizontal)
            { name = "stage-reward-scroll", horizontalScrollerVisibility = ScrollerVisibility.Hidden, verticalScrollerVisibility = ScrollerVisibility.Hidden };
            rewardScroll.AddToClassList("stage-reward-scroll"); _choicePanel.Add(rewardScroll);
            var rewards = new VisualElement { name = "stage-reward-grid" }; rewardScroll.Add(rewards);
            ItemRewardView.Populate(rewards, DungeonRewards.Preview(_run, node), _document.rootVisualElement,
                rule: item => DungeonRewards.PreviewRule(item, _run.DifficultyBonusPercent, node.Type,
                    new DungeonProfile { Phase = _run.RewardPhase, SubPhase = _run.RewardSubPhase, Mode = _run.Mode }),
                previewArtifactRarity: DungeonRewards.HighestArtifact(_run.DifficultyBonusPercent), previewOnly: true);
            if (node.Type == RouteNodeType.Battle || node.Type == RouteNodeType.Elite)
            {
                var bonus = node.Type == RouteNodeType.Elite ? "Double currency and materials. " : "";
                var recovery = new Label(bonus + $"On victory, active survivors recover {DungeonRunEngine.VictoryHealPercent}% of max HP.");
                recovery.AddToClassList("stage-tactic");
                _choicePanel.Add(recovery);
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
            SupportCard("boon", "ENTRY COST", cost + " Fragments",
                "Opening this card deals a new Boon Card. Boon effects are coming later.");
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
            if (_boonFeedback != null)
                _boonFeedback.text = "Spent " + DungeonRunEngine.BoonCardCost + " Fragments  ·  New offer: " +
                    SeriesBoonTitle(DungeonRunEngine.GetSeriesBoonOffer(_run, _run.FindNode(nodeId)));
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
        private void ShowError(string error)
        {
            var label = _seriesInspector?.style.display.value == DisplayStyle.Flex ? _inspectorError : _error;
            if (label != null) label.text = error ?? string.Empty;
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
