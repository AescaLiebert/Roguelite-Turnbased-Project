using System;
using System.Linq;
using FightingAllstar.Core.Run;
using FightingAllstar.Presentation.Route;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Navigation
{
    /// <summary>
    /// Refactored Main Menu presenter matching the Figma Fighting Allstar design (frame 8:62).
    /// Coordinates character-driven visuals (attribute shadow + name/lore backdrop), top-right
    /// utility buttons (Backpack, Codex, Settings [later]), player level placeholder [later],
    /// moving hatch hover response, and active dungeon status.
    /// </summary>
    public static class MainMenuView
    {
        private const string DefaultBuildVersionText = "Build Version 0.01b";
        private const int DefaultPlaceholderPlayerLevel = 10;

        public static void Initialize(VisualElement root)
        {
            var stage = root?.Q("menu-stage");
            if (stage == null) return;
            if (stage.userData is Binding existing)
            {
                existing.Refresh();
                return;
            }

            var binding = new Binding(root, stage);
            stage.userData = binding;
            binding.Initialize();
        }

        public static MainMenuCharacterPresenter GetCharacterPresenter(VisualElement root)
        {
            return root?.Q("menu-stage")?.userData is Binding binding ? binding.CharacterPresenter : null;
        }

        public static void SetFeaturedCharacter(VisualElement root, CharacterObject character, bool persistSelection = false)
        {
            GetCharacterPresenter(root)?.SetCharacter(character, persistSelection);
        }

        /// <summary>Hook for future Player Level progression system.</summary>
        public static void SetPlayerLevel(VisualElement root, int level)
        {
            var valueLabel = root?.Q<Label>("player-level-value");
            if (valueLabel != null) valueLabel.text = Mathf.Max(1, level).ToString();
        }

        public static void RefreshDungeon(VisualElement root, RunState run)
        {
            var card = root.Q("route-card");
            if (card == null) return;

            var active = run != null && (run.Status == RunStatus.InProgress || run.Status == RunStatus.InBattle);
            card.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
            card.SetEnabled(active);

            var playDungeon = root.Q<Button>("play-dungeon");
            var resumable = DungeonFlowController.CanResumeRun(run);
            if (playDungeon != null)
                playDungeon.text = resumable ? "Resume Dungeon  ›" : "Choose a Dungeon  ›";

            var progress = root.Q<Label>("play-dungeon-progress");
            if (progress != null)
            {
                progress.style.display = resumable ? DisplayStyle.Flex : DisplayStyle.None;
                if (resumable)
                {
                    var savedProfile = DungeonFlowContext.GetProfileForId(run.ProfileId);
                    progress.text = run.Status == RunStatus.Completed
                        ? "Rewards ready to view"
                        : "Saved run · " + savedProfile.DisplayName;
                }
            }

            if (!active) return;

            var profile = DungeonFlowContext.GetProfileForId(run.ProfileId);
            var node = run.FindNode(run.CurrentNodeId);
            var rows = run.Nodes.Count == 0 ? 0 : run.Nodes.Max(n => n.Row);

            var nameLabel = root.Q<Label>("current-dungeon-name");
            if (nameLabel != null) nameLabel.text = profile.DisplayName;

            var stageLabel = root.Q<Label>("current-dungeon-stage");
            if (stageLabel != null)
            {
                if (run.Mode == DungeonMode.SeriesDungeon && node != null)
                {
                    var stage = Math.Min(rows, node.Row + (node.Progress == RouteNodeProgress.Completed ? 1 : 0));
                    stageLabel.text = "STAGE " + stage + " / " + rows + " · " + run.Fragments.ToString("N0") + " FRAGMENTS";
                }
                else
                {
                    stageLabel.text = node == null || node.Type == RouteNodeType.Start
                        ? "READY TO BEGIN · " + rows + " STAGES"
                        : "STAGE " + node.Row + " / " + rows + " · " + node.Type.ToString().ToUpperInvariant() +
                          (node.Progress == RouteNodeProgress.Completed ? " COMPLETE" : run.Status == RunStatus.InBattle ? " IN PROGRESS" : "");
                }
            }

            var diffLabel = root.Q<Label>("current-dungeon-difficulty");
            if (diffLabel != null)
                diffLabel.text = DungeonDifficulty.Display(DungeonDifficulty.Level(run.DifficultyBonusPercent));

            var seriesLabel = root.Q<Label>("route-series");
            if (seriesLabel != null)
                seriesLabel.text = DungeonProfile.SeriesDisplayName(profile.SeriesId).ToUpperInvariant();

            card.tooltip = "Resume " + profile.DisplayName;
        }

        private sealed class Binding
        {
            private readonly VisualElement _root;
            private readonly VisualElement _stage;
            private readonly MainMenuCharacterPresenter _characterPresenter;
            private IVisualElementScheduledItem _toastHideItem;
            private bool _subscribed;
            private string _subject;

            public MainMenuCharacterPresenter CharacterPresenter => _characterPresenter;

            public Binding(VisualElement root, VisualElement stage)
            {
                _root = root;
                _stage = stage;
                _characterPresenter = new MainMenuCharacterPresenter(root);

                BindUtilityButtons();
                BindHatchHoverFeedback();
                ApplyStaticMetadata();

                _stage.RegisterCallback<AttachToPanelEvent>(_ => Subscribe());
                _stage.RegisterCallback<DetachFromPanelEvent>(_ => OnDetach());
            }

            public void Initialize()
            {
                _characterPresenter.SelectInitialCharacter();
                if (_stage.panel != null) Subscribe();
                else Refresh();
            }

            private void BindUtilityButtons()
            {
                var backpack = _root.Q<Button>("backpack");
                if (backpack != null) backpack.clicked += () => BackpackView.Show(_root);

                // Settings & Player Level are intentionally stubbed for later implementation.
                var settings = _root.Q<Button>("settings");
                if (settings != null) settings.clicked += () => ShowToast("Settings — coming soon");

                var levelBadge = _root.Q<Button>("player-level-badge");
                if (levelBadge != null) levelBadge.clicked += () => ShowToast("Player Level progression — coming soon");
            }

            private void BindHatchHoverFeedback()
            {
                BindButtonHatchSpeed("battle", "play-hatch", 2.2f);
                BindButtonHatchSpeed("summon", "summon-hatch", 2.0f);
                BindButtonHatchSpeed("character-inventory-open", "character-hatch", 2.0f);
            }

            private void BindButtonHatchSpeed(string buttonName, string hatchName, float hoverMultiplier)
            {
                var button = _root.Q<Button>(buttonName);
                var hatch = _root.Q<ScrollingDiagonalHatchElement>(hatchName);
                if (button == null || hatch == null) return;

                button.RegisterCallback<PointerEnterEvent>(_ => hatch.SpeedMultiplier = hoverMultiplier);
                button.RegisterCallback<PointerLeaveEvent>(_ => hatch.SpeedMultiplier = 1f);
            }

            private void ApplyStaticMetadata()
            {
                SetPlayerLevel(_root, DefaultPlaceholderPlayerLevel);

                var versionLabel = _root.Q<Label>("build-version");
                if (versionLabel != null)
                {
                    var appVersion = Application.version;
                    versionLabel.text = string.IsNullOrWhiteSpace(appVersion) || appVersion == "1.0"
                        ? DefaultBuildVersionText
                        : "Build Version " + appVersion;
                }
            }

            private void ShowToast(string message)
            {
                var toast = _root.Q("mm-toast");
                var label = _root.Q<Label>("mm-toast-label");
                if (toast == null || label == null) return;

                label.text = message;
                toast.style.display = DisplayStyle.Flex;
                ScreenMotion.Enter(toast);

                _toastHideItem?.Pause();
                _toastHideItem = toast.schedule.Execute(() => ScreenMotion.Hide(toast)).StartingIn(1800);
            }

            private void Subscribe()
            {
                if (!_subscribed)
                {
                    PlayerInventoryService.InventoryChanged += InventoryChanged;
                    _subscribed = true;
                }
                Refresh();
            }

            private void OnDetach()
            {
                if (_subscribed)
                {
                    PlayerInventoryService.InventoryChanged -= InventoryChanged;
                    _subscribed = false;
                }
                _toastHideItem?.Pause();
                _toastHideItem = null;
                _characterPresenter.Dispose();
            }

            private void InventoryChanged()
            {
                if (_subject != PlayerInventoryService.Instance?.SubjectId) Refresh();
            }

            public void Refresh()
            {
                _subject = PlayerInventoryService.Instance?.SubjectId;
                var loaded = new LocalRunStateStore().TryLoad(out var run);
                if (!loaded || run.UserId != PlayerInventoryService.Instance?.SubjectId) run = null;
                RefreshDungeon(_root, run);
            }
        }
    }
}
