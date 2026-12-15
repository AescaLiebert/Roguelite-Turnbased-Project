using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Contracts.Meta;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Meta;
using FightingAllstar.Core.Run;
using FightingAllstar.Services.Meta;
using FightingAllstar.Presentation;
using FightingAllstar.Presentation.Navigation;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Route
{
    [RequireComponent(typeof(UIDocument))]
    public sealed class DungeonEntryController : MonoBehaviour
    {
        public event Action<RunState> RunStarted;
        [SerializeField] private int baseCompletionDiamonds = 320;
        private string _userId, _version, _hash, _unavailable;
        private List<CharacterDefinition> _catalog;
        private DropdownField _phase, _subPhase, _mode;
        private sealed class Stage
        {
            public readonly string Card, Series;
            public Stage(string card, string series) { Card = card; Series = series; }
        }
        private static readonly Stage[] Stages = {
            new Stage("open-circuit", null), new Stage("kof", "series.kof"),
            new Stage("tekken", "series.tekken"), new Stage("soul-calibur", "series.soulcalibur"),
            new Stage("genshin-impact", "series.genshin-impact") };
        private string _selectedStage = "open-circuit";
        private bool _busy, _initialized;
        private VisualElement _root, _modal, _browser;
        private SliderInt _difficulty;
        private Label _status, _description, _reward;
        private Button _start;
        private int SelectedPhase => Math.Max(1, Array.IndexOf(DungeonProfile.PhaseNames, _phase.value) + 1);
        private int SelectedSubPhase => Math.Max(0, Array.IndexOf(DungeonProfile.SubPhaseNames, _subPhase.value));
        private string _recommendationKey;
        private long _recommendedCC;
        private string _metaKey;
        private TeamMetaSnapshot _meta;
        private bool _loadingMeta;
        public string SelectedStageId => _selectedStage;
        private DungeonProfile Profile => DungeonFlowContext.CreateEntryProfile(Stages.First(s => s.Card == _selectedStage).Series,
            SelectedPhase, SelectedSubPhase, seriesBoss: _mode?.index == 1, openCircuitStageCards: true);

        private void OnEnable()
        {
            _root = GetComponent<UIDocument>().rootVisualElement;
            _root.Q<Button>("start-run-button")?.SetEnabled(false);
            _initialized = false; _busy = false;
            _root.schedule.Execute(InitializeUI).ExecuteLater(1);
        }
        private void InitializeUI()
        {
            if (!isActiveAndEnabled || _initialized) return;
            _browser = _root.Q("series-browser"); _modal = _root.Q("configuration-overlay");
            _phase = _root.Q<DropdownField>("phase-filter"); _subPhase = _root.Q<DropdownField>("subphase-filter");
            _phase.choices = new List<string>(DungeonProfile.PhaseNames); _phase.index = 0;
            _subPhase.choices = new List<string>(DungeonProfile.SubPhaseNames); _subPhase.index = 0;
            // These copy labels are optional in the current compact dungeon entry layout.
            _status = _root.Q<Label>("entry-status"); _description = _root.Q<Label>("profile-description");
            _reward = _root.Q<Label>("reward-preview"); _difficulty = _root.Q<SliderInt>("difficulty-slider");
            _difficulty.lowValue = 1; _difficulty.highValue = 5; _difficulty.SetValueWithoutNotify(1);
            _start = _root.Q<Button>("start-run-button"); _start.clicked += StartRun;
            _phase.RegisterValueChangedCallback(_ => Refresh()); _subPhase.RegisterValueChangedCallback(_ => Refresh());
            _mode = _root.Q<DropdownField>("dungeon-mode");
            if (_mode != null)
            {
                UpdateModeOptions();
                _mode.RegisterValueChangedCallback(_ => Refresh());
            }
            _difficulty.RegisterValueChangedCallback(_ => Refresh());
            foreach (var stage in Stages)
                _root.Q<Button>(stage.Card).clicked += () => SelectDungeonStage(stage.Card);
            _root.Q<Button>("preview-details").clicked += OpenPreview;
            AccountHeaderView.Bind(_root, () =>
            {
                if (_busy) return;
                _busy = true;
                _root.SetEnabled(false);
                FrontEndController.ReturnToPlay();
            });
            _root.Q<Button>("close-configuration").clicked += CloseConfiguration;
            var cancel = _root.Q<Button>("cancel-configuration");
            if (cancel != null) cancel.clicked += CloseConfiguration;
            _modal.RegisterCallback<ClickEvent>(evt => { if (evt.target == _modal) CloseConfiguration(); });
            _root.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Escape || _modal.style.display.value != DisplayStyle.Flex) return;
                CloseConfiguration(); evt.StopPropagation();
            });
            _initialized = true; _modal.style.display = DisplayStyle.None; Refresh();
        }
        public void Bind(string userId, string contentVersion, string contentHash, ulong seed,
            IReadOnlyList<CharacterDefinition> catalog, IReadOnlyList<RunFighterSeed> roster)
        {
            _userId = userId; _version = contentVersion; _hash = contentHash;
            _catalog = catalog?.Select(c => c.Clone()).ToList(); _unavailable = null;
            _recommendationKey = null;
            _metaKey = null;
            if (!_initialized) return;
            Refresh();
        }
        public void SelectDungeonStage(string stageId)
        {
            if (_busy || !Stages.Any(s => s.Card == stageId)) return;
            _selectedStage = stageId;
            UpdateModeOptions();
            Refresh();
        }

        private void UpdateModeOptions()
        {
            if (_mode == null) return;
            var index = _selectedStage != "open-circuit" && _mode.index == 1 ? 1 : 0;
            _mode.choices = new List<string> { "Series Dungeon" };
            if (_selectedStage != "open-circuit") _mode.choices.Add("Series Challenge Boss");
            _mode.SetValueWithoutNotify(_mode.choices[index]);
        }
        private void OpenPreview()
        {
            if (_busy) return;
            Refresh(); ScreenMotion.ShowModal(_modal); _browser.SetEnabled(false); _root.Q<Button>("close-configuration").Focus();
        }
        private void CloseConfiguration()
        {
            if (_modal == null) return;
            ScreenMotion.Hide(_modal); _browser.SetEnabled(true); _root.Q<Button>("preview-details").Focus();
        }
        public void ShowUnavailable(string message) { _unavailable = message; Refresh(); }
        private async void LoadMeta(string key)
        {
            _metaKey = key;
            _meta = null;
            _loadingMeta = true;
            TeamMetaSnapshot snapshot = null;
            bool refreshOnArrival = false;
            try
            {
                var pending = TeamMetaService.Instance.GetByBucketKeyAsync(key);
                // Cached and absent buckets finish inline during the current refresh.
                refreshOnArrival = !pending.IsCompleted;
                snapshot = await pending;
            }
            catch (Exception ex) { Debug.LogWarning($"Dungeon META unavailable for {key}. {ex.Message}", this); }
            if (this == null || _metaKey != key) return;
            _meta = snapshot;
            _loadingMeta = false;
            _recommendationKey = null;
            if (refreshOnArrival && isActiveAndEnabled) Refresh();
        }

        private void Refresh()
        {
            if (!_initialized) return;
            RefreshAvailableFilters();
            var profile = Profile;
            var enemies = _catalog?.Where(c => c.RuntimeReady && c.BaseStats != null && profile.Accepts(c)).ToList() ?? new List<CharacterDefinition>();
            var owned = PlayerInventoryService.Instance?.GetOwnedDefinitions().Where(c => c.RuntimeReady && DungeonFlowContext.IsCharacterEligible(profile, c)).ToList() ?? new List<CharacterObject>();
            foreach (var stage in Stages)
            {
                var stageProfile = DungeonFlowContext.CreateEntryProfile(stage.Series, SelectedPhase, SelectedSubPhase);
                var count = _catalog?.Count(c => c.RuntimeReady && c.BaseStats != null && stageProfile.Accepts(c)) ?? 0;
                var tape = _root.Q<Button>(stage.Card);
                tape.EnableInClassList("selected", stage.Card == _selectedStage);
                var hasStage = DungeonAvailability.Phases(stage.Series, _catalog).Count > 0;
                tape.SetEnabled(hasStage);
                tape.tooltip = hasStage ? "Insert " + DungeonProfile.SeriesDisplayName(stage.Series) + " tape" : "This tape needs four eligible enemy fighters.";
                _root.Q<Label>(stage.Card + "-availability").text = !hasStage ? "Unavailable" : count < 4 ? "Stages available" : count + " eligible fighters";
            }
            _root.Q<Label>("configuration-title").text = profile.DisplayName;
            _root.Q<Label>("difficulty-value").text = DungeonDifficulty.Display(_difficulty.value);
            var browserStatus = _root.Q<Label>("series-status");
            browserStatus.text = _unavailable ?? string.Empty;
            browserStatus.style.display = _unavailable == null ? DisplayStyle.None : DisplayStyle.Flex;
            AccountHeaderView.Refresh(_root);
            _root.Q<Label>("stage-route-info").text = profile.Mode switch
            {
                DungeonMode.SeriesDungeon => DungeonDifficulty.SeriesStageCount(_difficulty.value) + " STAGES · BOSS EVERY THIRD STAGE",
                DungeonMode.SeriesChallengeBoss => "SERIES BOSS · EXCLUSIVE RELIC CORE",
                _ => profile.Rows.Count + " ROUTE ROWS · BRANCHING PATHS"
            };
            var hint = _root.Q<Label>("selection-hint");
            if (hint != null) hint.text = profile.Mode switch
            {
                DungeonMode.SeriesDungeon => "Choose encounter cards to earn Fragments and open Boon Cards.",
                DungeonMode.SeriesChallengeBoss => "Prepare your formation for a single boss encounter.",
                _ => "Choose your route, then prepare your formation."
            };
            var difficulty = DungeonDifficulty.BonusPercent(_difficulty.value);
            var metaKey = TeamMetaKeyRules.BuildBucketKey(profile, _version);
            if (_catalog != null && metaKey != _metaKey)
            {
                _start.SetEnabled(false);
                LoadMeta(metaKey);
            }
            var recommendation = _root.Q<Label>("recommended-combat-class");
            if (recommendation != null)
            {
                var key = profile.Id + ":" + difficulty;
                if (key != _recommendationKey)
                {
                    _recommendedCC = 0;
                    if (!_loadingMeta && (profile.Mode != DungeonMode.SeriesChallengeBoss || !string.IsNullOrEmpty(profile.SeriesId)) &&
                        DungeonAvailability.HasEnemyRoster(profile, _catalog))
                        _recommendedCC = DungeonEnemyFactory.RecommendedCombatClass(profile, _catalog, difficulty, _meta, _version);
                    _recommendationKey = key;
                }
                recommendation.text = _recommendedCC > 0 ? "RECOMMENDED TEAM CC  " + _recommendedCC.ToString("N0") : "RECOMMENDED TEAM CC  —";
                recommendation.tooltip = "Based on enemy teams including the boss. Combat Class predicts turn order; team skills and route recovery also affect success.";
            }
            _reward.text = "Reward Preview";
            var hasEnemyRoster = DungeonAvailability.HasEnemyRoster(profile, _catalog);
            _start.SetEnabled(!_busy && !_loadingMeta && _unavailable == null && hasEnemyRoster && owned.Count >= 1);
            if (_status != null) _status.text = _unavailable ?? (_loadingMeta ? "Checking enemy teams…" :
                !hasEnemyRoster ? "This stage needs four eligible enemy fighters." :
                owned.Count == 0 ? "Summon an eligible fighter to enter." :
                owned.Count + " owned fighters eligible");
            if (profile.Mode == DungeonMode.SeriesChallengeBoss && string.IsNullOrEmpty(profile.SeriesId))
            { _start.SetEnabled(false); if (_status != null) _status.text = "Choose a specific series for Series Challenge Boss."; }
            ItemRewardView.Populate(_root.Q("dungeon-reward-grid"), DungeonRewards.Preview(profile, enemies.Select(c => FranchiseTraits.MaterialSeriesId(c.TraitIds)), difficulty), _root,
                rule: item => DungeonRewards.PreviewRule(item, difficulty, profile.Mode == DungeonMode.SeriesChallengeBoss ? RouteNodeType.Boss : RouteNodeType.Battle, profile),
                previewArtifactRarity: DungeonRewards.HighestArtifact(difficulty), previewOnly: true, previewArtifactSets: DungeonRewards.ArtifactBasket(profile.Phase, profile.SubPhase));
            var assets = PlayerInventoryService.Instance?.GetCatalog() ?? CharacterObjectRegistrySO.LoadAll();
            // Filter series and inclusive stage cutoff first. Ownership/readiness affects overlays, never membership or rarity order.
            var matching = assets.Where(c => c != null && DungeonFlowContext.IsCharacterEligible(profile, c))
                .OrderByDescending(c => c.FighterRarity).ThenBy(c => c.FighterName, StringComparer.Ordinal).ThenBy(c => c.DefinitionId, StringComparer.Ordinal).ToList();
            var readyIds = new HashSet<string>(enemies.Select(c => c.Id));
            var ownedIds = new HashSet<string>(owned.Select(c => c.DefinitionId));
            Func<CharacterObject, string> unavailable = c => !c.RuntimeReady || !readyIds.Contains(c.DefinitionId) ? "Not runtime ready" :
                !ownedIds.Contains(c.DefinitionId) ? "Not owned" : null;
            CharacterGridView.Populate(_root.Q("dungeon-preview-grid"), matching,
                select: c => CharacterLookup.Show(_root, c, profile: profile),
                unavailableReason: unavailable, allowUnavailablePreview: true, iconSize: 84,
                emptyMessage: "No characters in this stage filter.", showNames: false);
            if (_description != null) _description.text = profile.DisplayName + " · Through " + _phase.value + " / " + _subPhase.value + " (includes earlier stages)" +
                " · " + matching.Count + " eligible characters · " + matching.Count(c => unavailable(c) == null) + " usable.";
        }
        private void RefreshAvailableFilters()
        {
            if (_catalog == null) return;
            var series = Stages.First(s => s.Card == _selectedStage).Series;
            var phases = DungeonAvailability.Phases(series, _catalog).Select(p => DungeonProfile.PhaseNames[p - 1]).ToList();
            var previousPhase = _phase.value;
            _phase.choices = phases;
            _phase.SetValueWithoutNotify(phases.Contains(previousPhase) ? previousPhase : phases.FirstOrDefault() ?? string.Empty);
            _phase.SetEnabled(phases.Count > 0);
            var subs = phases.Count == 0 ? new List<string>() : DungeonAvailability.SubPhases(series, SelectedPhase, _catalog)
                .Select(s => DungeonProfile.SubPhaseNames[s]).ToList();
            var previousSub = _subPhase.value;
            _subPhase.choices = subs;
            _subPhase.SetValueWithoutNotify(subs.Contains(previousSub) ? previousSub : subs.FirstOrDefault() ?? string.Empty);
            _subPhase.SetEnabled(subs.Count > 0);
        }
        private void StartRun()
        {
            if (_busy || !_start.enabledSelf || _catalog == null) return;
            _busy = true; _start.SetEnabled(false);
            try
            {
                var seed = BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(), 0); var profile = Profile;
                var roster = new List<RunFighterSeed>();
                if (profile.Mode == DungeonMode.SeriesDungeon)
                {
                    var inventory = PlayerInventoryService.Instance;
                    foreach (var definition in _catalog.Where(c => c.RuntimeReady && c.BaseStats != null && profile.Accepts(c)))
                        if (inventory?.FindOwnedByDefinition(definition.Id) != null)
                            roster.Add(inventory.CreateRunFighterSeed(definition, 0));
                    if (roster.Count == 0) throw new InvalidOperationException("Summon an eligible fighter to enter.");
                }
                var run = DungeonRunEngine.CreateRun(Guid.NewGuid().ToString("N"), _userId, Guid.NewGuid().ToString("N"),
                    profile, DungeonDifficulty.BonusPercent(_difficulty.value), seed, _version, _hash, roster, _catalog, baseCompletionDiamonds, deferFormation: true, meta: _meta);
                DungeonFlowContext.BeginDungeonFlow(profile, DungeonDifficulty.BonusPercent(_difficulty.value), _userId, seed, _version, _hash, _catalog, baseCompletionDiamonds);
                new LocalRunStateStore().Save(run); RunStarted?.Invoke(run);
            }
            catch (Exception ex) { _busy = false; Refresh(); if (_status != null) _status.text = ex.Message; else Debug.LogException(ex, this); }
        }
    }
}
