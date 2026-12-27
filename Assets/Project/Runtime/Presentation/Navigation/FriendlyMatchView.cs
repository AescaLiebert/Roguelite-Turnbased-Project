using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;
using FightingAllstar.Core.Studio;
using FightingAllstar.Presentation.Combat;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Navigation
{
    /// <summary>Player-facing Battle Lab setup screen ("Friendly Match") with full Level, Ult Tier, and Artifact configuration.</summary>
    public static class FriendlyMatchView
    {
        private const string OverlayName = "friendly-match-overlay";

        public static bool IsOpen(VisualElement root) => root?.Q(OverlayName) != null;

        public static void Show(VisualElement root, Action onBack = null)
        {
            if (root == null) return;
            var existing = root.Q(OverlayName);
            if (existing != null)
            {
                existing.BringToFront();
                return;
            }

            var tree = Resources.Load<VisualTreeAsset>("UI/FriendlyMatch");
            if (tree == null)
            {
                Debug.LogError("FriendlyMatch UXML is missing from Resources/UI/FriendlyMatch.uxml.");
                return;
            }

            var overlay = tree.CloneTree();
            overlay.name = OverlayName;
            overlay.AddToClassList("friendly-overlay");

            root.Add(overlay);
            var style = Resources.Load<StyleSheet>("UI/FriendlyMatchStyles");
            if (style != null && !overlay.styleSheets.Contains(style)) overlay.styleSheets.Add(style);
            ArtifactItemView.AttachStyle(overlay);

            overlay.userData = new Binding(root, overlay, FriendlyMatchSetup.Current, onBack);
            ScreenMotion.Enter(overlay);
        }

        public static void Close(VisualElement root)
        {
            var overlay = root?.Q(OverlayName);
            if (overlay?.userData is Binding binding) binding.Close();
        }

        private sealed class Binding
        {
            private readonly VisualElement _root;
            private readonly VisualElement _overlay;
            private readonly VisualElement _screen;
            private readonly VisualElement _alliesHost;
            private readonly VisualElement _enemiesHost;
            private readonly VisualElement _rulesRow;
            private readonly VisualElement _arenaHost;
            private readonly FriendlyMatchDeck _deck;
            private readonly VisualElement _inspector;
            private readonly Label _status;
            private readonly Button _launch;
            private readonly FriendlyMatchSetup _setup;
            private readonly Action _onBack;

            private bool _inspectAllies = true;
            private int _selectedPosition;
            private bool _artifactTab;
            private bool _pickingFighter;
            private int _rosterPhase;
            private int _rosterSubPhase;
            private int _rosterSort;
            private ArtifactSlot? _selectedArtifactSlot;
            private ArtifactSet _artifactSet = ArtifactSet.Striker;
            private ArtifactRarity _artifactRarity = ArtifactRarity.SSR;
            private StatId _artifactMainStat = StatId.MaxHealth;
            private int _artifactLevel;
            private bool _closed;

            public Binding(VisualElement root, VisualElement overlay, FriendlyMatchSetup setup, Action onBack)
            {
                _root = root;
                _overlay = overlay;
                _screen = overlay.Q("friendly-screen");
                _alliesHost = overlay.Q("friendly-allies");
                _enemiesHost = overlay.Q("friendly-enemies");
                _rulesRow = overlay.Q("friendly-rules-row");
                _arenaHost = overlay.Q("friendly-arena-host");
                FriendlyMatchDeck.StyleScreen(_screen);
                _deck = new FriendlyMatchDeck(_screen);
                _inspector = overlay.Q("friendly-slot-inspector");
                _status = overlay.Q<Label>("friendly-status");
                _launch = overlay.Q<Button>("friendly-launch");
                _setup = setup;
                _onBack = onBack;

                _setup.EnsureInitialized();

                var back = overlay.Q<Button>("friendly-back");
                if (back != null) back.clicked += Close;

                var reset = overlay.Q<Button>("friendly-reset");
                if (reset != null)
                {
                    reset.clicked += () =>
                    {
                        _setup.Reset();
                        _inspectAllies = true;
                        _selectedPosition = 0;
                        _artifactTab = false;
                        _pickingFighter = false;
                        _selectedArtifactSlot = null;
                        SetStatus("Teams and rules reset to defaults.");
                        BuildMatchRules();
                        RefreshFormation();
                        RefreshInspector();
                        _deck.Reveal();
                    };
                }

                if (_launch != null) _launch.clicked += LaunchMatch;

                overlay.RegisterCallback<KeyDownEvent>(evt =>
                {
                    if (evt.keyCode != KeyCode.Escape) return;
                    if (_pickingFighter)
                    {
                        _pickingFighter = false;
                        RefreshInspector();
                        evt.StopPropagation();
                        return;
                    }
                    Close();
                    evt.StopPropagation();
                });

                BuildMatchRules();
                RefreshFormation();
                RefreshInspector();
                back?.Focus();
            }

            public void Close()
            {
                if (_closed) return;
                _closed = true;
                ScreenMotion.Remove(_overlay, () => _onBack?.Invoke());
            }

            private void SetStatus(string message)
            {
                if (_status == null) return;
                _status.text = message ?? string.Empty;
                _status.style.display = string.IsNullOrEmpty(message) ? DisplayStyle.None : DisplayStyle.Flex;
            }

            private void BuildMatchRules()
            {
                if (_rulesRow == null) return;
                _rulesRow.Clear();
                _arenaHost.Clear();

                var firstTurn = new DropdownField("First Turn", FriendlyMatchSetup.FirstTurnLabels.ToList(), (int)_setup.FirstTurn)
                { name = "friendly-first-turn" };
                firstTurn.RegisterValueChangedCallback(_ => _setup.FirstTurn = (BattleLabFirstTurn)firstTurn.index);
                _rulesRow.Add(firstTurn);

                var passiveMode = new DropdownField("Passive Rules", new List<string> { "PvP", "PvE" },
                    _setup.PassiveMode == BattleModeMask.PvE ? 1 : 0)
                { name = "friendly-passive-mode" };
                passiveMode.RegisterValueChangedCallback(_ =>
                    _setup.PassiveMode = passiveMode.index == 1 ? BattleModeMask.PvE : BattleModeMask.PvP);
                _rulesRow.Add(passiveMode);

                var ai = new DropdownField("Opponent AI", new List<string> { "Standard", "Expert" }, _setup.ExpertOpponent ? 1 : 0)
                { name = "friendly-ai-mode" };
                ai.RegisterValueChangedCallback(_ => _setup.ExpertOpponent = ai.index == 1);
                _rulesRow.Add(ai);

                var stage = new DropdownField("Arena", FriendlyMatchSetup.StageLabels.ToList(), _setup.StageIndex)
                { name = "friendly-stage" };
                stage.RegisterValueChangedCallback(_ => _setup.StageIndex = stage.index);
                _arenaHost.Add(stage);

                var timer = new DropdownField("Match Timer", FriendlyMatchSetup.TimerLabels.ToList(), _setup.TurnTimerIndex)
                { name = "friendly-turn-timer" };
                timer.RegisterValueChangedCallback(_ => _setup.TurnTimerIndex = Mathf.Clamp(timer.index, 0, FriendlyMatchSetup.TimerValues.Length - 1));
                _rulesRow.Add(timer);
            }

            private void RefreshFormation()
            {
                DrawTeam(_alliesHost, true);
                DrawTeam(_enemiesHost, false);

                var canLaunch = _setup.CanLaunch;
                if (_launch != null)
                {
                    _launch.SetEnabled(canLaunch);
                    _launch.tooltip = canLaunch ? "Launch Friendly Match" : "Choose at least one active fighter (POS 1–3) on each squad.";
                }
                if (!canLaunch) SetStatus("Choose at least one active fighter (POS 1–3) for both squads.");
            }

            private void DrawTeam(VisualElement parent, bool ally)
            {
                var totalCc = _setup.TeamCombatClass(ally, out var complete);
                var row = FriendlyMatchDeck.Formation(parent, ally, ally ? "Your Squad" : "Opponent Squad",
                    complete ? $"CC {totalCc:N0}" : "CC —");
                var slots = _setup.Slots(ally);
                for (var i = 0; i < slots.Count; i++)
                {
                    var position = i;
                    var slot = slots[i];
                    var tile = new Button(() => SelectSlot(ally, position))
                    {
                        name = (ally ? "friendly-ally-" : "friendly-enemy-") + i,
                        userData = (ally, position)
                    };
                    FriendlyMatchDeck.AddSlot(row, tile, position, slot.Character, slot.Level, slot.Tier,
                        _inspectAllies == ally && _selectedPosition == i);
                    if (!slot.Occupied) continue;
                    FriendlyMatchDeck.BindDrag(tile, () => SelectSlot(ally, position),
                        (team, target) => _setup.CanSwap(ally, position, team, target),
                        (team, target) => SwapSlots(ally, position, team, target));
                }
            }

            private void SelectSlot(bool ally, int position)
            {
                _inspectAllies = ally;
                _selectedPosition = position;
                _selectedArtifactSlot = null;
                _pickingFighter = !_setup.Slots(ally)[position].Occupied;
                if (_pickingFighter) _artifactTab = false;
                RefreshFormation();
                RefreshInspector();
                _deck.Reveal();
                if (_pickingFighter)
                    _inspector.Q<TextField>("friendly-fighter-search")?.Focus();
                else
                    _screen.Q<Button>((ally ? "friendly-ally-" : "friendly-enemy-") + position)?.Focus();
            }

            private void SwapSlots(bool firstAlly, int firstIndex, bool secondAlly, int secondIndex)
            {
                if (firstAlly == secondAlly && firstIndex == secondIndex) return;
                if (!_setup.Swap(firstAlly, firstIndex, secondAlly, secondIndex))
                {
                    SetStatus("That swap would put the same fighter on one squad twice.");
                    return;
                }
                SetStatus(null);
                SelectSlot(secondAlly, secondIndex);
            }

            private void RefreshInspector()
            {
                if (_inspector == null) return;
                _inspector.Clear();

                var ally = _inspectAllies;
                var index = _selectedPosition;
                var slot = _setup.Slots(ally)[index];
                var occupied = slot.Occupied;
                _deck.Show(slot.Character, _pickingFighter, _artifactTab);

                var tabs = new VisualElement();
                tabs.AddToClassList("friendly-tabs");
                _inspector.Add(tabs);

                var fighterTab = new Button(() => { _artifactTab = false; RefreshInspector(); })
                { text = "Fighter", name = "friendly-tab-fighter" };
                fighterTab.AddToClassList("friendly-tab");
                fighterTab.EnableInClassList("friendly-active", !_artifactTab);
                tabs.Add(fighterTab);

                var artifactTab = new Button(() =>
                {
                    _artifactTab = true;
                    _pickingFighter = false;
                    if (!_selectedArtifactSlot.HasValue)
                        SelectArtifactSlot(slot, ArtifactSlot.Flower, refresh: false);
                    RefreshInspector();
                })
                { text = "Artifacts", tooltip = $"{slot.Artifacts.Count}/5 equipped", name = "friendly-tab-artifacts" };
                artifactTab.AddToClassList("friendly-tab");
                artifactTab.AddToClassList("friendly-tab-last");
                artifactTab.EnableInClassList("friendly-active", _artifactTab);
                artifactTab.SetEnabled(occupied);
                tabs.Add(artifactTab);

                FriendlyMatchDeck.AddName(_inspector, slot.Character);

                if (_artifactTab && occupied)
                {
                    DrawArtifactsTab(slot);
                    return;
                }

                if (occupied && !_pickingFighter)
                {
                    void Changed()
                    {
                        RefreshFormation();
                        RefreshInspector();
                    }
                    FriendlyMatchDeck.AddSettings(_inspector, "friendly", slot.Level, slot.Tier,
                        _setup.ResolveSlotStats(ally, index),
                        value => { slot.Level = value; Changed(); },
                        value => { slot.Tier = value; Changed(); });
                }

                var pickerRow = new VisualElement();
                pickerRow.AddToClassList("friendly-fighter-actions");
                pickerRow.AddToClassList("friendly-row");
                _inspector.Add(pickerRow);

                var chooseBtn = ActionButton(pickerRow, _pickingFighter ? "Close Roster" : occupied ? "Change Fighter" : "Choose Fighter", () =>
                {
                    _pickingFighter = !_pickingFighter;
                    RefreshInspector();
                    if (_pickingFighter) _inspector.Q<TextField>("friendly-fighter-search")?.Focus();
                }, name: "friendly-choose-fighter");
                chooseBtn.AddToClassList("friendly-primary");

                if (occupied)
                {
                    var removeBtn = ActionButton(pickerRow, "Remove", () =>
                    {
                        _setup.RemoveFighter(ally, index);
                        SelectSlot(ally, index);
                    }, name: "friendly-remove-fighter");
                    removeBtn.AddToClassList("friendly-danger");
                }

                if (_pickingFighter) DrawFighterPicker(ally, index);
            }

            private void DrawFighterPicker(bool ally, int index)
            {
                var box = new VisualElement();
                box.AddToClassList("friendly-picker-box");
                _inspector.Add(box);

                var search = new TextField("Search") { name = "friendly-fighter-search" };
                box.Add(search);

                var phases = Enum.GetValues(typeof(CharacterMainPhase)).Cast<CharacterMainPhase>().ToList();
                var subPhases = Enum.GetValues(typeof(CharacterSubPhase)).Cast<CharacterSubPhase>().ToList();

                var filters = new VisualElement();
                filters.AddToClassList("friendly-roster-filters");
                box.Add(filters);

                var phase = new DropdownField("Phase", phases.Select(CharacterPhaseRules.MainPhaseLabel).Prepend("All phases").ToList(), _rosterPhase)
                { name = "friendly-fighter-phase" };
                var subPhase = new DropdownField("Sub-phase", subPhases.Select(CharacterPhaseRules.SubPhaseLabel).Prepend("All sub-phases").ToList(), _rosterSubPhase)
                { name = "friendly-fighter-sub-phase" };
                var sort = new DropdownField("Sort", new List<string> { "Name", "Phase (earliest first)", "Phase (latest first)" }, _rosterSort)
                { name = "friendly-fighter-sort" };
                filters.Add(phase);
                filters.Add(subPhase);
                filters.Add(sort);

                var grid = new VisualElement();
                grid.AddToClassList("friendly-roster");
                box.Add(grid);

                var used = _setup.Slots(ally)
                    .Select((s, i) => i == index ? null : s.Character?.DefinitionId)
                    .Where(id => !string.IsNullOrEmpty(id))
                    .ToHashSet();

                var available = CharacterObjectRegistrySO.LoadAll()
                    .Where(c => c != null && c.RuntimeReady && !used.Contains(c.DefinitionId))
                    .ToList();

                void Refresh()
                {
                    var query = search.value?.Trim() ?? "";
                    var visible = available.Where(c =>
                        (phase.index == 0 || c.MainPhase == phases[phase.index - 1]) &&
                        (subPhase.index == 0 || c.SubPhase == subPhases[subPhase.index - 1]) &&
                        (query.Length == 0 ||
                         (c.FighterName ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                         (c.DefinitionId ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0));

                    var direction = sort.index == 2 ? -1 : 1;
                    var ordered = sort.index == 0
                        ? visible.OrderBy(c => c.FighterName)
                        : visible
                            .OrderBy(c => c.MainPhase == CharacterMainPhase.Unassigned ? int.MaxValue : direction * (int)c.MainPhase)
                            .ThenBy(c => c.SubPhase == CharacterSubPhase.Unassigned ? int.MaxValue : direction * (int)c.SubPhase)
                            .ThenBy(c => c.FighterName);

                    CharacterGridView.Populate(grid, ordered, c =>
                    {
                        if (_setup.AssignFighter(ally, index, c))
                        {
                            _pickingFighter = false;
                            SetStatus(null);
                            RefreshFormation();
                            RefreshInspector();
                            _deck.Reveal();
                        }
                    }, emptyMessage: available.Count == 0 ? "No fighters available." : "No fighters match these filters.",
                        iconSize: 60, showNames: false);
                    FriendlyMatchDeck.FitRoster(grid);
                }

                search.RegisterValueChangedCallback(_ => Refresh());
                phase.RegisterValueChangedCallback(_ => { _rosterPhase = phase.index; Refresh(); });
                subPhase.RegisterValueChangedCallback(_ => { _rosterSubPhase = subPhase.index; Refresh(); });
                sort.RegisterValueChangedCallback(_ => { _rosterSort = sort.index; Refresh(); });
                Refresh();
            }

            private void SelectArtifactSlot(FriendlyMatchSlot fighter, ArtifactSlot slot, bool refresh = true)
            {
                var artifact = fighter.Artifacts.FirstOrDefault(a => a.Slot == slot);
                _selectedArtifactSlot = slot;
                _artifactSet = artifact?.Set ?? ArtifactSet.Striker;
                _artifactRarity = artifact?.Rarity ?? ArtifactRarity.SSR;
                _artifactMainStat = artifact?.MainStat?.Stat ?? StatId.MaxHealth;
                _artifactLevel = artifact?.Level ?? 0;
                if (refresh) RefreshInspector();
            }

            private void DrawArtifactsTab(FriendlyMatchSlot fighter)
            {
                if (!_selectedArtifactSlot.HasValue)
                    SelectArtifactSlot(fighter, ArtifactSlot.Flower, refresh: false);

                var selectedSlot = _selectedArtifactSlot.Value;
                FriendlyMatchDeck.AddArtifactTray(_inspector, "friendly", fighter.Artifacts, selectedSlot,
                    slot => SelectArtifactSlot(fighter, slot));
                var equipped = fighter.Artifacts.FirstOrDefault(a => a.Slot == selectedSlot);

                var catalogLabel = new Label(ArtifactRules.SlotName(selectedSlot) + " Set Catalog");
                catalogLabel.AddToClassList("friendly-section-label");
                _inspector.Add(catalogLabel);

                var catalog = new VisualElement();
                catalog.AddToClassList("friendly-catalog-row");
                _inspector.Add(catalog);

                foreach (var item in ItemCatalog.Artifacts())
                {
                    if (!ArtifactRules.TryIdentity(item.Id, out var set, out var slot) || slot != selectedSlot) continue;
                    var chosenSet = set;
                    var preview = new ArtifactInstance { Set = chosenSet, Slot = slot, Rarity = _artifactRarity };
                    var btn = new Button(() => { _artifactSet = chosenSet; RefreshInspector(); })
                    {
                        name = "friendly-artifact-set-" + chosenSet,
                        tooltip = item.Name
                    };
                    btn.AddToClassList("friendly-catalog-tile");
                    btn.EnableInClassList("friendly-selected", chosenSet == _artifactSet);
                    btn.Add(ArtifactItemView.CreateFrame(preview, showOwner: false, iconSize: 44));
                    catalog.Add(btn);
                }

                var meta = new Label($"{ArtifactRules.SetName(_artifactSet)} · {_artifactRarity}");
                meta.AddToClassList("friendly-subtle");
                _inspector.Add(meta);

                var rarities = new VisualElement();
                rarities.AddToClassList("friendly-chip-row");
                _inspector.Add(rarities);

                foreach (ArtifactRarity rarity in Enum.GetValues(typeof(ArtifactRarity)))
                {
                    var chosenRarity = rarity;
                    var text = chosenRarity == ArtifactRarity.Common ? "C"
                        : chosenRarity == ArtifactRarity.Uncommon ? "UC" : chosenRarity.ToString();
                    var btn = new Button(() => { _artifactRarity = chosenRarity; RefreshInspector(); })
                    {
                        text = text,
                        name = "friendly-artifact-rarity-" + chosenRarity,
                        tooltip = chosenRarity.ToString()
                    };
                    btn.AddToClassList("friendly-chip");
                    btn.EnableInClassList("friendly-selected", chosenRarity == _artifactRarity);
                    rarities.Add(btn);
                }

                var mainStats = Enum.GetValues(typeof(StatId)).Cast<StatId>()
                    .Where(s => ArtifactRules.TryMainStatRange(selectedSlot, s, out _, out _))
                    .ToList();
                if (!mainStats.Contains(_artifactMainStat)) _artifactMainStat = mainStats[0];

                List<string> BuildMainLabels() => mainStats.Select(stat =>
                {
                    var line = new ArtifactStatLine { Stat = stat, Percent = true };
                    line.Value = ArtifactRules.MainValue(new ArtifactInstance { Slot = selectedSlot, Level = _artifactLevel, MainStat = line });
                    return ArtifactItemView.StatText(line);
                }).ToList();

                var mainDropdown = new DropdownField("Main Stat", BuildMainLabels(), mainStats.IndexOf(_artifactMainStat))
                { name = "friendly-artifact-main" };
                _inspector.Add(mainDropdown);

                var actions = new VisualElement();
                actions.AddToClassList("friendly-row");
                _inspector.Add(actions);

                bool SamePiece() => equipped != null && equipped.Set == _artifactSet && equipped.Rarity == _artifactRarity &&
                                    equipped.MainStat?.Stat == _artifactMainStat;

                var createBtn = ActionButton(actions, "", () =>
                {
                    _setup.EquipOrUpdateArtifact(fighter, selectedSlot, _artifactSet, _artifactRarity, _artifactMainStat, _artifactLevel);
                    RefreshFormation();
                    RefreshInspector();
                }, name: "friendly-artifact-equip");
                createBtn.AddToClassList("friendly-primary");

                void UpdateCreateAction()
                {
                    var samePiece = SamePiece();
                    createBtn.text = equipped == null ? "Create & Equip" : samePiece ? "Apply Level" : "Replace";
                    createBtn.SetEnabled(!samePiece || equipped.Level != _artifactLevel);
                }

                void ApplyArtifactLevel(int newLevel)
                {
                    _artifactLevel = Mathf.Clamp(newLevel, 0, ArtifactRules.MaxLevel);
                    var selectedIdx = mainStats.IndexOf(_artifactMainStat);
                    mainDropdown.choices = BuildMainLabels();
                    mainDropdown.SetValueWithoutNotify(mainDropdown.choices[Math.Max(0, selectedIdx)]);
                    UpdateCreateAction();
                }

                _inspector.Insert(_inspector.IndexOf(mainDropdown),
                    FriendlyMatchDeck.CreateArtifactLevelPresets("friendly", _artifactLevel, ApplyArtifactLevel));
                UpdateCreateAction();

                mainDropdown.RegisterValueChangedCallback(_ =>
                {
                    if (mainDropdown.index >= 0 && mainDropdown.index < mainStats.Count)
                        _artifactMainStat = mainStats[mainDropdown.index];
                    UpdateCreateAction();
                });

                if (equipped != null)
                {
                    var removeBtn = ActionButton(actions, "Remove Piece", () =>
                    {
                        fighter.Artifacts.Remove(equipped);
                        RefreshFormation();
                        RefreshInspector();
                    }, name: "friendly-artifact-remove");
                    removeBtn.AddToClassList("friendly-danger");
                }

                if (fighter.Artifacts.Count > 0)
                {
                    ActionButton(actions, "Clear All", () =>
                    {
                        fighter.Artifacts.Clear();
                        RefreshFormation();
                        RefreshInspector();
                    }, name: "friendly-artifact-clear");
                }

                if (equipped != null)
                {
                    var detailsCard = new VisualElement();
                    detailsCard.AddToClassList("friendly-artifact-card");
                    _inspector.Add(detailsCard);
                    var details = new VisualElement();
                    detailsCard.Add(details);
                    ArtifactItemView.FillDetails(details, equipped, showSetBonuses: false, showMetadata: false, showOwner: false);
                }

                var setCard = new VisualElement();
                setCard.AddToClassList("friendly-artifact-card");
                _inspector.Add(setCard);
                var setDetails = new VisualElement();
                setCard.Add(setDetails);
                ArtifactItemView.FillSetDetails(setDetails, _artifactSet, ArtifactRules.SetCount(fighter.Artifacts, _artifactSet));
            }

            private void LaunchMatch()
            {
                try
                {
                    var config = _setup.BuildConfiguration();
                    BattleLabContext.PrepareFriendlyMatch(config,
                        exitHandler: FrontEndController.ReturnToFriendlyMatch,
                        expertOpponent: _setup.ExpertOpponent,
                        turnTimerSeconds: _setup.TurnTimerSeconds);
                    ScreenMotion.LoadScene(_setup.StageScene);
                }
                catch (Exception ex)
                {
                    SetStatus(ex.Message);
                    Debug.LogWarning("Friendly Match launch blocked: " + ex.Message);
                }
            }

            private static Button ActionButton(VisualElement parent, string text, Action onClick, string name = null)
            {
                var btn = new Button(onClick) { text = text, name = name };
                btn.AddToClassList("friendly-action-btn");
                parent.Add(btn);
                return btn;
            }
        }
    }
}
