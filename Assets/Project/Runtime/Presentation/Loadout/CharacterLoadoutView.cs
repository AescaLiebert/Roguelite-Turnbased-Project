using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;
using FightingAllstar.Presentation.Navigation;
using FightingAllstar.Presentation.Route;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Loadout
{
    [RequireComponent(typeof(UIDocument), typeof(CharacterSelectionManager))]
    public sealed class CharacterLoadoutView : MonoBehaviour
    {
        private const float DragThreshold = 9f;

        private enum SortKey
        {
            Rarity = 0,
            Level = 1,
            Constellation = 2,
            Season = 3,
            Name = 4
        }

        private VisualElement _root;
        private VisualElement _screenRoot;
        private CharacterSelectionManager _manager;
        private TeamMetaDrawerView _metaDrawer;
        private DropdownField _rarityFilter;
        private DropdownField _attributeFilter;
        private DropdownField _seasonFilter;
        private TextField _searchField;
        private Button _sortButton;
        private VisualElement _sortIcon;
        private VisualElement _sortScrim;
        private Button _sortOrderButton;
        private (SortKey key, Button button)[] _sortOptionButtons;
        private List<CharacterMainPhase> _seasonPhases;
        private SortKey _sortKey = SortKey.Rarity;
        private bool _sortDescending = true;
        private int _selected;
        private bool _initialized;
        private VisualElement _enemyOverlay;

        private void OnEnable()
        {
            _root = GetComponent<UIDocument>().rootVisualElement;
            _initialized = false;
            _root.schedule.Execute(InitializeUI).ExecuteLater(1);
        }

        private void OnDisable()
        {
            CloseEnemyDetails();
            _metaDrawer?.Dispose();
            _metaDrawer = null;
        }

        private void InitializeUI()
        {
            if (_initialized || !isActiveAndEnabled || _root == null) return;
            _initialized = true;
            _manager = GetComponent<CharacterSelectionManager>();
            _manager.EnsureInitialized();

            _screenRoot = _root.Q("loadout-root") ?? _root;
            ArcadeUiChrome.AttachMovingPattern(_screenRoot, "loadout-pattern");
            _screenRoot.RegisterCallback<GeometryChangedEvent>(evt => ApplyResponsiveClasses(evt.newRect.size));
            if (_screenRoot.layout.width > 0f && _screenRoot.layout.height > 0f)
                ApplyResponsiveClasses(_screenRoot.layout.size);

            var backIcon = _root.Q("loadout-back-icon");
            if (backIcon != null) backIcon.generateVisualContent += SeriesDungeonVisuals.PaintBackChevron;
            var backButton = _root.Q<Button>("loadout-back");
            if (backButton != null) backButton.clicked += _manager.OnBackButtonClicked;

            var rosterPanel = _root.Q("loadout-roster-panel");
            if (rosterPanel != null) rosterPanel.generateVisualContent += SeriesDungeonVisuals.PaintTrayChrome;
            var lineupPanel = _root.Q("loadout-lineup-panel");
            if (lineupPanel != null) lineupPanel.generateVisualContent += SeriesDungeonVisuals.PaintTrayChrome;

            AccountHeaderView.Bind(_root, _manager.OnBackButtonClicked);

            _searchField = _root.Q<TextField>("fighter-search");
            if (_searchField != null)
            {
                _searchField.textEdition.placeholder = "Search fighter...";
                _searchField.RegisterValueChangedCallback(_ => RefreshCollection());
            }

            BindInventoryFilters();

            var activeInfoBtn = _root.Q<Button>("active-character-equipment");
            if (activeInfoBtn != null) activeInfoBtn.clicked += OpenActiveCharacterInspector;

            var clearBtn = _root.Q<Button>("clear-position");
            if (clearBtn != null) clearBtn.clicked += () => AssignToSlot(_selected, null);

            var playBtn = _root.Q<Button>("loadout-play");
            if (playBtn != null)
            {
                playBtn.clicked += () =>
                {
                    var scene = SceneManager.GetActiveScene().name;
                    _manager.OnPlayButtonClicked();
                    if (SceneManager.GetActiveScene().name == scene) SetStatus(_manager.TeamStatus);
                };
            }

            _metaDrawer = new TeamMetaDrawerView(_root, ApplySuggestedTeam);
            _root.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Escape) return;
                if (_enemyOverlay != null) { CloseEnemyDetails(); evt.StopPropagation(); return; }
                if (IsSortPopoverOpen()) { SetSortPopoverOpen(false); evt.StopPropagation(); return; }
                if (_metaDrawer != null && _metaDrawer.IsOpen) { _metaDrawer.Close(); evt.StopPropagation(); }
            });

            Refresh();
        }

        private void BindInventoryFilters()
        {
            _rarityFilter = _root.Q<DropdownField>("inventory-rarity");
            _attributeFilter = _root.Q<DropdownField>("inventory-attribute");
            _seasonFilter = _root.Q<DropdownField>("inventory-season");
            _sortButton = _root.Q<Button>("inventory-sort-btn");
            _sortIcon = _root.Q("inventory-sort-icon");
            _sortScrim = _root.Q("inventory-sort-scrim");
            _sortOrderButton = _root.Q<Button>("inventory-sort-order");

            _seasonPhases = Enum.GetValues(typeof(CharacterMainPhase))
                .Cast<CharacterMainPhase>()
                .Where(p => p != CharacterMainPhase.Unassigned)
                .ToList();

            ConfigureDropdown(_rarityFilter,
                new[] { "All" }.Concat(Enum.GetNames(typeof(FighterRarity)).Reverse()).ToList(),
                "Rarity");
            ConfigureDropdown(_attributeFilter,
                new[] { "All" }.Concat(Enum.GetNames(typeof(FighterAttribute))).ToList(),
                "Attribute");
            ConfigureDropdown(_seasonFilter,
                new[] { "All" }.Concat(_seasonPhases.Select(CharacterPhaseRules.MainPhaseLabel)).ToList(),
                "Season");

            _rarityFilter?.RegisterValueChangedCallback(_ => RefreshCollection());
            _attributeFilter?.RegisterValueChangedCallback(_ => RefreshCollection());
            _seasonFilter?.RegisterValueChangedCallback(_ => RefreshCollection());

            _sortOptionButtons = new[]
            {
                (SortKey.Rarity, _root.Q<Button>("sort-opt-rarity")),
                (SortKey.Level, _root.Q<Button>("sort-opt-level")),
                (SortKey.Constellation, _root.Q<Button>("sort-opt-constellation")),
                (SortKey.Season, _root.Q<Button>("sort-opt-season")),
                (SortKey.Name, _root.Q<Button>("sort-opt-name"))
            };

            if (_sortButton != null) _sortButton.clicked += () => SetSortPopoverOpen(!IsSortPopoverOpen());
            if (_sortScrim != null)
            {
                _sortScrim.RegisterCallback<ClickEvent>(evt =>
                {
                    if (evt.target == _sortScrim) SetSortPopoverOpen(false);
                });
            }

            foreach (var entry in _sortOptionButtons)
            {
                if (entry.button == null) continue;
                var captured = entry.key;
                entry.button.clicked += () =>
                {
                    _sortKey = captured;
                    UpdateSortVisuals();
                    RefreshCollection();
                    SetSortPopoverOpen(false);
                };
            }

            if (_sortOrderButton != null)
            {
                _sortOrderButton.clicked += () =>
                {
                    _sortDescending = !_sortDescending;
                    UpdateSortVisuals();
                    RefreshCollection();
                };
            }

            var resetBtn = _root.Q<Button>("inventory-reset");
            if (resetBtn != null)
            {
                resetBtn.clicked += () =>
                {
                    if (_searchField != null) _searchField.SetValueWithoutNotify(string.Empty);
                    ResetDropdown(_rarityFilter);
                    ResetDropdown(_attributeFilter);
                    ResetDropdown(_seasonFilter);
                    _sortKey = SortKey.Rarity;
                    _sortDescending = true;
                    UpdateSortVisuals();
                    SetSortPopoverOpen(false);
                    RefreshCollection();
                };
            }

            UpdateSortVisuals();
        }

        private static void ConfigureDropdown(DropdownField field, List<string> choices, string placeholder)
        {
            if (field == null) return;
            field.choices = choices;
            field.formatSelectedValueCallback = value =>
                string.IsNullOrEmpty(value) || value == "All" ? placeholder : value;
            field.SetValueWithoutNotify(choices[0]);
            field.index = 0;
        }

        private static void ResetDropdown(DropdownField field)
        {
            if (field == null || field.choices == null || field.choices.Count == 0) return;
            field.SetValueWithoutNotify(field.choices[0]);
            field.index = 0;
        }

        private bool IsSortPopoverOpen() =>
            _sortScrim != null && _sortScrim.style.display == DisplayStyle.Flex;

        private void SetSortPopoverOpen(bool open)
        {
            if (_sortScrim == null) return;
            _sortScrim.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            UpdateSortVisuals();
        }

        private void UpdateSortVisuals()
        {
            if (_sortOptionButtons != null)
            {
                foreach (var entry in _sortOptionButtons)
                    entry.button?.EnableInClassList("selected", entry.key == _sortKey);
            }
            if (_sortOrderButton != null)
                _sortOrderButton.text = _sortDescending ? "Order: Descending ↓" : "Order: Ascending ↑";
            _sortIcon?.EnableInClassList("ascending", !_sortDescending);
            _sortButton?.EnableInClassList("sort-active", IsSortPopoverOpen() || _sortKey != SortKey.Rarity || !_sortDescending);
        }

        private void ApplyResponsiveClasses(Vector2 size)
        {
            if (_screenRoot == null || size.x <= 0f) return;
            var portrait = size.y > size.x * 1.05f;
            _screenRoot.EnableInClassList("loadout-compact", !portrait && (size.x < 1400f || size.y < 840f));
            _screenRoot.EnableInClassList("loadout-stacked", size.x < 960f || portrait);
        }

        /// <summary>
        /// Active Team Info strictly opens the Character Inspector for the currently selected lineup character.
        /// </summary>
        private void OpenActiveCharacterInspector()
        {
            var selected = _manager.GetSlot(_selected)?.AssignedCharacter;
            if (selected == null)
            {
                selected = Enumerable.Range(0, 4).Select(i => _manager.GetSlot(i)?.AssignedCharacter).FirstOrDefault(c => c != null);
            }
            if (selected == null) return;

            var sessionFighter = DungeonFlowContext.FindRunFighter(selected.DefinitionId);
            CharacterLookup.Show(_root, selected, profile: DungeonFlowContext.ActiveProfile, sessionFighter: sessionFighter);
        }

        private void ApplySuggestedTeam(IReadOnlyList<string> recommendedSlots)
        {
            if (recommendedSlots == null || recommendedSlots.Count == 0) return;
            var applied = _manager.ApplySuggestedFormation(recommendedSlots, out var error);
            if (error != null) SetStatus(error);
            if (applied > 0)
            {
                Refresh();
                SetStatus(applied == 4
                    ? "Applied suggested META team."
                    : "Applied " + applied + " available fighter(s) from suggested META team.");
                _metaDrawer?.Close();
            }
        }

        private void AssignToSlot(int slotIndex, CharacterObject character)
        {
            if (!_manager.TryAssignToSlot(slotIndex, character, out var error))
            {
                SetStatus(error);
                return;
            }
            _selected = slotIndex;
            SetStatus(null);
            Refresh();
        }

        private void QuickSelectFromRoster(CharacterObject character)
        {
            if (character == null) return;
            // If already slotted, select that slot; otherwise assign to selected slot (or first empty slot).
            var existingSlot = FindSlottedIndex(character);
            if (existingSlot >= 0)
            {
                _selected = existingSlot;
                Refresh();
                return;
            }
            var target = _selected;
            if (_manager.GetSlot(target)?.AssignedCharacter != null)
            {
                for (var i = 0; i < 4; i++)
                {
                    if (_manager.GetSlot(i)?.AssignedCharacter == null)
                    {
                        target = i;
                        break;
                    }
                }
            }
            AssignToSlot(target, character);
        }

        private int FindSlottedIndex(CharacterObject character)
        {
            if (character == null) return -1;
            for (var i = 0; i < 4; i++)
            {
                if (_manager.GetSlot(i)?.AssignedCharacter?.DefinitionId == character.DefinitionId)
                    return i;
            }
            return -1;
        }

        private void Refresh()
        {
            RefreshHeaderChrome();
            RefreshEnemyPreview();
            RefreshFormationSlots();
            var currentSlots = Enumerable.Range(0, 4).Select(i => _manager.GetSlot(i)?.AssignedCharacter).ToArray();
            _metaDrawer?.UpdateFromFormation(DungeonFlowContext.ActiveProfile, currentSlots);
            RefreshCollection();
        }

        private void RefreshHeaderChrome()
        {
            var profile = DungeonFlowContext.ActiveProfile;
            var run = DungeonFlowContext.ActiveRun;
            var node = run?.FindNode(run.CurrentNodeId);
            var stageLabel = _root.Q<Label>("loadout-stage-label");
            var seriesLabel = _root.Q<Label>("loadout-series-label");
            var policyLabel = _root.Q<Label>("loadout-policy");

            if (stageLabel != null)
                stageLabel.text = run != null && node != null && node.Row > 0 ? "Stage " + node.Row : "Team Setup";
            if (seriesLabel != null)
                seriesLabel.text = profile == null ? "OPEN CIRCUIT" :
                    (run?.Mode == DungeonMode.SeriesDungeon ? "SERIES DUNGEON · " : "DUNGEON · ") + profile.DisplayName.ToUpperInvariant();
            if (policyLabel != null)
                policyLabel.text = profile == null
                    ? "THREE ACTIVE POSITIONS & ONE RESERVE"
                    : profile.Restrictions.Count > 0
                        ? profile.DisplayName.ToUpperInvariant() + " · " + string.Join(" · ", profile.Restrictions.Select(r => r.Description))
                        : (run?.Mode == DungeonMode.SeriesDungeon ? "SERIES DUNGEON · " : "") + profile.DisplayName.ToUpperInvariant();

            var walletGem = _root.Q("loadout-wallet-gem");
            var walletAmount = _root.Q<Label>("loadout-wallet-amount");
            var walletUnit = _root.Q<Label>("loadout-wallet-unit");
            var isSeries = run?.Mode == DungeonMode.SeriesDungeon;
            if (walletGem != null)
            {
                walletGem.EnableInClassList("loadout-wallet-diamond", !isSeries);
                if (isSeries && walletGem.userData == null)
                {
                    walletGem.userData = true;
                    walletGem.generateVisualContent += SeriesDungeonVisuals.PaintFragmentCrystal;
                }
            }
            if (walletAmount != null)
                walletAmount.text = isSeries ? run.Fragments.ToString("N0") : (PlayerInventoryService.Instance?.Diamonds ?? 0).ToString("N0");
            if (walletUnit != null)
                walletUnit.text = isSeries ? "Fragments" : "Diamonds";
        }

        private void RefreshEnemyPreview()
        {
            var section = _root.Q("loadout-enemy-section");
            var host = _root.Q("loadout-enemy-preview");
            if (host == null) return;
            host.Clear();

            var run = DungeonFlowContext.ActiveRun;
            var node = run?.FindNode(run.CurrentNodeId);
            var enemies = node?.EnemyTeamSnapshot ?? DungeonFlowContext.PendingEncounter?.EnemyTeam;
            if (enemies == null || enemies.Count == 0)
            {
                if (section != null) section.style.display = DisplayStyle.Flex;
                host.Add(new Label("No enemy formation preview available.") { style = { fontSize = 14, color = new Color(0.65f, 0.70f, 0.82f) } });
                return;
            }

            if (section != null) section.style.display = DisplayStyle.Flex;
            var ordered = enemies.Where(e => e != null).OrderBy(e => e.IsReserve).ThenBy(e => e.FormationSlot).ToList();
            CharacterGridView.Populate(
                host,
                ordered.Select(e => CharacterIconView.FindCharacter(e.DefinitionId)),
                select: c =>
                {
                    var snap = ordered.Find(e => e.DefinitionId == c.DefinitionId);
                    OpenEnemyDetails(snap, host.Q("character-" + c.DefinitionId));
                },
                badge: c =>
                {
                    var snap = ordered.Find(e => e.DefinitionId == c.DefinitionId);
                    return snap == null ? null : snap.IsReserve ? "SUB" : (snap.FormationSlot + 1).ToString();
                },
                iconSize: 80,
                showNames: false);
        }

        private void OpenEnemyDetails(EncounterFighterSnapshot enemy, VisualElement anchor)
        {
            if (enemy == null) return;
            CloseEnemyDetails();
            _enemyOverlay = CharacterLookup.Show(
                _root,
                CharacterIconView.FindCharacter(enemy.DefinitionId),
                anchor,
                enemy: enemy,
                profile: DungeonFlowContext.ActiveProfile,
                onClose: () => _enemyOverlay = null);
        }

        private void CloseEnemyDetails()
        {
            var overlay = _enemyOverlay;
            _enemyOverlay = null;
            if (overlay?.userData is Action close) close();
            else overlay?.RemoveFromHierarchy();
        }

        private void RefreshFormationSlots()
        {
            var slotsHost = _root.Q("formation-slots");
            if (slotsHost == null) return;
            slotsHost.Clear();

            var assignedCount = 0;
            for (var i = 0; i < 4; i++)
            {
                var index = i;
                var character = _manager.GetSlot(i)?.AssignedCharacter;
                if (character != null) assignedCount++;

                var slotBtn = new Button
                {
                    name = "formation-position-" + i,
                    userData = i
                };
                slotBtn.AddToClassList("formation-slot");
                slotBtn.EnableInClassList("selected", i == _selected);
                slotBtn.EnableInClassList("occupied", character != null);
                slotBtn.EnableInClassList("reserve-position", i == 3);

                var head = new VisualElement { pickingMode = PickingMode.Ignore };
                head.AddToClassList("formation-slot-head");
                var role = new Label(i == 3 ? "RESERVE" : "POS " + (i + 1)) { pickingMode = PickingMode.Ignore };
                role.AddToClassList("formation-role");
                var badge = new Label(i == 3 ? "SUB" : (i + 1).ToString()) { pickingMode = PickingMode.Ignore };
                badge.AddToClassList("formation-slot-badge");
                head.Add(role);
                head.Add(badge);
                slotBtn.Add(head);

                var iconHost = new VisualElement { pickingMode = PickingMode.Ignore };
                iconHost.AddToClassList("formation-icon");
                if (character == null)
                {
                    var empty = new VisualElement { pickingMode = PickingMode.Ignore };
                    empty.AddToClassList("empty-position");
                    empty.Add(new Label("+") { pickingMode = PickingMode.Ignore });
                    iconHost.Add(empty);
                }
                else
                {
                    var icon = CharacterIconView.CreateFilling(character, i == 3 ? "SUB" : null);
                    icon.pickingMode = PickingMode.Ignore;
                    iconHost.Add(icon);
                }
                slotBtn.Add(iconHost);

                var footer = new VisualElement { pickingMode = PickingMode.Ignore };
                footer.AddToClassList("formation-slot-footer");
                footer.EnableInClassList("formation-slot-footer-empty", character == null);
                if (character != null)
                {
                    var runFighter = DungeonFlowContext.FindRunFighter(character.DefinitionId);
                    var owned = runFighter == null ? PlayerInventoryService.Instance?.FindOwnedByDefinition(character.DefinitionId) : null;
                    var resolved = LoadoutStats.Resolve(character);
                    var level = runFighter?.Level ?? owned?.level ?? 1;
                    var lvlLabel = new Label("Lv. " + level) { pickingMode = PickingMode.Ignore };
                    lvlLabel.AddToClassList("formation-level");
                    footer.Add(lvlLabel);

                    var healthBar = new VisualElement { name = "formation-health-" + i, pickingMode = PickingMode.Ignore };
                    healthBar.AddToClassList("formation-health-bar");
                    var fill = new VisualElement { pickingMode = PickingMode.Ignore };
                    fill.AddToClassList("formation-health-fill");
                    var maxHp = Math.Max(1, resolved?.MaxHealth ?? 1);
                    var remaining = runFighter == null ? maxHp : runFighter.IsDefeated ? 0 : runFighter.CurrentHealth;
                    fill.style.width = Length.Percent(100f * Mathf.Clamp01(remaining / (float)maxHp));
                    healthBar.Add(fill);
                    footer.Add(healthBar);

                    slotBtn.tooltip = character.FighterName + " · Lv. " + level + " · Drag to reorder or click Active Team Info to inspect";
                }
                else
                {
                    var emptyLabel = new Label("Empty") { pickingMode = PickingMode.Ignore };
                    emptyLabel.AddToClassList("formation-level");
                    footer.Add(emptyLabel);
                }
                slotBtn.Add(footer);

                BindSlotPointerAndDrag(slotBtn, index, character);
                slotsHost.Add(slotBtn);
            }

            var lineupLabel = _root.Q<Label>("lineup-count-label");
            if (lineupLabel != null) lineupLabel.text = "Challenge Lineup (" + assignedCount + "/4)";

            var assigned = Enumerable.Range(0, 4).Select(i => _manager.GetSlot(i)?.AssignedCharacter).Where(c => c != null).ToList();
            var infoBtn = _root.Q<Button>("active-character-equipment");
            if (infoBtn != null)
            {
                var selectedChar = _manager.GetSlot(_selected)?.AssignedCharacter;
                infoBtn.text = selectedChar != null ? "Inspect · " + ShortName(selectedChar.FighterName) : "Active Team Info";
                infoBtn.tooltip = selectedChar != null
                    ? "Open Character Inspector for " + selectedChar.FighterName
                    : "Select a slotted fighter to open their Character Inspector";
                infoBtn.SetEnabled(assigned.Count > 0);
            }

            var clearBtn = _root.Q<Button>("clear-position");
            if (clearBtn != null)
                clearBtn.SetEnabled(_manager.GetSlot(_selected)?.AssignedCharacter != null);

            var teamCC = LoadoutStats.TeamCombatClass(assigned);
            var enemyCC = LoadoutStats.EnemyCombatClass;
            var ccLabel = _root.Q<Label>("formation-stats");
            if (ccLabel != null)
            {
                ccLabel.text = LoadoutStats.Comparison(teamCC, enemyCC);
                ccLabel.EnableInClassList("cc-first", assigned.Count > 0 && teamCC >= enemyCC);
                ccLabel.EnableInClassList("cc-second", assigned.Count == 0 || teamCC < enemyCC);
                ccLabel.tooltip = teamCC >= enemyCC && assigned.Count > 0 ? "Your team acts first." : "The enemy team acts first.";
            }
        }

        private void BindSlotPointerAndDrag(Button slotBtn, int index, CharacterObject character)
        {
            var pointerId = -1;
            Vector2 start = default;
            VisualElement ghost = null;
            Button dropHighlight = null;
            VisualElement rosterPanel = null;

            void HighlightDrop(Button target, bool overRoster)
            {
                if (dropHighlight != target)
                {
                    dropHighlight?.RemoveFromClassList("loadout-drop-target");
                    dropHighlight = target;
                    dropHighlight?.AddToClassList("loadout-drop-target");
                }
                rosterPanel?.EnableInClassList("loadout-roster-drop-remove", overRoster);
            }

            void Cleanup()
            {
                pointerId = -1;
                HighlightDrop(null, false);
                ghost?.RemoveFromHierarchy();
                ghost = null;
                slotBtn.RemoveFromClassList("loadout-dragging");
            }

            slotBtn.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0 || pointerId >= 0) return;
                pointerId = evt.pointerId;
                start = evt.position;
                rosterPanel = _root.Q("loadout-roster-panel");
                slotBtn.CapturePointer(pointerId);
                evt.StopImmediatePropagation();
            }, TrickleDown.TrickleDown);

            slotBtn.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (evt.pointerId != pointerId || character == null) return;
                evt.StopImmediatePropagation();
                if (ghost == null)
                {
                    if (Vector2.Distance(start, evt.position) < DragThreshold) return;
                    ghost = CreateDragGhost(character);
                    _screenRoot.Add(ghost);
                    slotBtn.AddToClassList("loadout-dragging");
                }
                var local = _screenRoot.WorldToLocal(evt.position) - new Vector2(54f, 54f);
                ghost.style.translate = new Translate(local.x, local.y);
                var hitSlot = PickFormationSlot(evt.position);
                var overRoster = hitSlot == null && IsPointOverRoster(evt.position);
                HighlightDrop(hitSlot != slotBtn ? hitSlot : null, overRoster);
            }, TrickleDown.TrickleDown);

            slotBtn.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (evt.button != 0 || evt.pointerId != pointerId) return;
                var dragged = ghost != null;
                var targetSlot = PickFormationSlot(evt.position);
                var overRoster = targetSlot == null && IsPointOverRoster(evt.position);
                Cleanup();
                slotBtn.ReleasePointer(evt.pointerId);
                evt.StopImmediatePropagation();

                if (!dragged)
                {
                    _selected = index;
                    Refresh();
                }
                else if (targetSlot != null && targetSlot.userData is int dest && dest != index)
                {
                    _manager.SwapFormationPositions(index, dest);
                    _selected = dest;
                    SetStatus(null);
                    Refresh();
                }
                else if (overRoster && character != null)
                {
                    AssignToSlot(index, null);
                }
            }, TrickleDown.TrickleDown);

            slotBtn.RegisterCallback<PointerCaptureOutEvent>(evt => { if (evt.pointerId == pointerId) Cleanup(); });
            slotBtn.RegisterCallback<DetachFromPanelEvent>(_ => Cleanup());
        }

        private void BindRosterCardDrag(VisualElement card, CharacterObject character)
        {
            if (card == null || character == null) return;
            var pointerId = -1;
            Vector2 start = default;
            VisualElement ghost = null;
            Button dropHighlight = null;

            void Highlight(Button target)
            {
                if (dropHighlight == target) return;
                dropHighlight?.RemoveFromClassList("loadout-drop-target");
                dropHighlight = target;
                dropHighlight?.AddToClassList("loadout-drop-target");
            }

            void Cleanup()
            {
                pointerId = -1;
                Highlight(null);
                ghost?.RemoveFromHierarchy();
                ghost = null;
                card.RemoveFromClassList("loadout-dragging");
            }

            card.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0 || pointerId >= 0 || !card.enabledInHierarchy) return;
                pointerId = evt.pointerId;
                start = evt.position;
                card.CapturePointer(pointerId);
                evt.StopImmediatePropagation();
            }, TrickleDown.TrickleDown);

            card.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (evt.pointerId != pointerId) return;
                evt.StopImmediatePropagation();
                if (ghost == null)
                {
                    if (Vector2.Distance(start, evt.position) < DragThreshold) return;
                    ghost = CreateDragGhost(character);
                    _screenRoot.Add(ghost);
                    card.AddToClassList("loadout-dragging");
                }
                var local = _screenRoot.WorldToLocal(evt.position) - new Vector2(54f, 54f);
                ghost.style.translate = new Translate(local.x, local.y);
                Highlight(PickFormationSlot(evt.position));
            }, TrickleDown.TrickleDown);

            card.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (evt.button != 0 || evt.pointerId != pointerId) return;
                var dragged = ghost != null;
                var targetSlot = PickFormationSlot(evt.position);
                Cleanup();
                card.ReleasePointer(evt.pointerId);
                evt.StopImmediatePropagation();

                if (!dragged)
                {
                    QuickSelectFromRoster(character);
                }
                else if (targetSlot != null && targetSlot.userData is int dest)
                {
                    AssignToSlot(dest, character);
                }
            }, TrickleDown.TrickleDown);

            card.RegisterCallback<PointerCaptureOutEvent>(evt => { if (evt.pointerId == pointerId) Cleanup(); });
            card.RegisterCallback<DetachFromPanelEvent>(_ => Cleanup());
        }

        private VisualElement CreateDragGhost(CharacterObject character)
        {
            var ghost = new VisualElement { pickingMode = PickingMode.Ignore };
            ghost.AddToClassList("loadout-drag-ghost");
            var icon = CharacterIconView.CreateFilling(character);
            icon.pickingMode = PickingMode.Ignore;
            ghost.Add(icon);
            return ghost;
        }

        private Button PickFormationSlot(Vector2 panelPoint)
        {
            var hit = _root?.panel?.Pick(panelPoint);
            while (hit != null && !hit.ClassListContains("formation-slot")) hit = hit.parent;
            return hit as Button;
        }

        private bool IsPointOverRoster(Vector2 panelPoint)
        {
            var panel = _root?.Q("loadout-roster-panel");
            return panel != null && panel.worldBound.Contains(panelPoint);
        }

        private void RefreshCollection()
        {
            var search = _searchField?.value?.Trim() ?? string.Empty;
            var roster = _manager.LoadoutRoster().ToList();
            var filtered = roster.Where(c => MatchesFilters(c, search)).ToList();
            var visible = SortRoster(filtered);

            var countLabel = _root.Q<Label>("collection-count");
            if (countLabel != null)
                countLabel.text = "Fighter Roster (" + visible.Count + (visible.Count != roster.Count ? " / " + roster.Count : "") + ")";

            var session = DungeonFlowContext.UsesSessionRoster;
            var grid = _root.Q("collection-grid");
            CharacterGridView.Populate(
                grid,
                visible,
                select: QuickSelectFromRoster,
                enabled: c => session || c.RuntimeReady,
                badge: c => DungeonFlowContext.IsCharacterDefeated(c) ? "DEFEATED" : c.RuntimeReady ? null : "DRAFT",
                emptyMessage: "No fighters match these filters.",
                unavailableReason: c => DungeonFlowContext.IsCharacterDefeated(c) ? "Defeated for this run" : null,
                iconSize: 108,
                defeated: DungeonFlowContext.IsCharacterDefeated,
                showNames: true);

            // Overlay active lineup slot numbers (1, 2, 3, SUB) and wire Drag & Drop onto every roster card.
            foreach (var character in visible)
            {
                var card = grid?.Q("character-" + character.DefinitionId);
                if (card == null) continue;
                var slotted = FindSlottedIndex(character);
                card.EnableInClassList("roster-slotted", slotted >= 0);
                if (slotted >= 0)
                {
                    var badge = new Label(slotted == 3 ? "SUB" : (slotted + 1).ToString()) { pickingMode = PickingMode.Ignore };
                    badge.AddToClassList("roster-slot-badge");
                    card.Add(badge);
                }
                if (card.enabledSelf)
                    BindRosterCardDrag(card, character);
            }
        }

        private bool MatchesFilters(CharacterObject c, string search)
        {
            if (c == null) return false;
            if (!string.IsNullOrEmpty(search) &&
                (c.FighterName ?? string.Empty).IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0 &&
                (c.DefinitionId ?? string.Empty).IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0)
                return false;

            if (_rarityFilter != null && _rarityFilter.index > 0 &&
                !string.Equals(c.FighterRarity.ToString(), _rarityFilter.value, StringComparison.OrdinalIgnoreCase))
                return false;

            if (_attributeFilter != null && _attributeFilter.index > 0 &&
                !string.Equals(c.FighterAttribute.ToString(), _attributeFilter.value, StringComparison.OrdinalIgnoreCase))
                return false;

            if (_seasonFilter != null && _seasonFilter.index > 0 && _seasonPhases != null)
            {
                var idx = _seasonFilter.index - 1;
                if (idx >= 0 && idx < _seasonPhases.Count && c.MainPhase != _seasonPhases[idx])
                    return false;
            }
            return true;
        }

        private List<CharacterObject> SortRoster(List<CharacterObject> list)
        {
            var dir = _sortDescending ? -1 : 1;
            int GetLevel(CharacterObject c) =>
                DungeonFlowContext.FindRunFighter(c.DefinitionId)?.Level ??
                PlayerInventoryService.Instance?.FindOwnedByDefinition(c.DefinitionId)?.level ?? 1;
            int GetTier(CharacterObject c) =>
                DungeonFlowContext.FindRunFighter(c.DefinitionId)?.ConstellationTier ??
                PlayerInventoryService.Instance?.FindOwnedByDefinition(c.DefinitionId)?.constellationTier ?? 0;

            return list
                .OrderBy(DungeonFlowContext.IsCharacterDefeated)
                .ThenBy(c => _sortKey switch
                {
                    SortKey.Rarity => dir * (int)c.FighterRarity,
                    SortKey.Level => dir * GetLevel(c),
                    SortKey.Constellation => dir * GetTier(c),
                    SortKey.Season => c.MainPhase == CharacterMainPhase.Unassigned ? int.MaxValue : dir * (int)c.MainPhase,
                    _ => 0
                })
                .ThenBy(c => _sortKey == SortKey.Name && _sortDescending ? "" : (c.FighterName ?? ""), StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(c => _sortKey == SortKey.Name && _sortDescending ? (c.FighterName ?? "") : "", StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private void SetStatus(string message)
        {
            var label = _root?.Q<Label>("loadout-status");
            if (label == null) return;
            label.text = message ?? string.Empty;
            label.style.display = string.IsNullOrEmpty(message) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private static string ShortName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Fighter";
            var end = name.StartsWith("[", StringComparison.Ordinal) ? name.IndexOf(']') : -1;
            var trimmed = end >= 0 && end + 1 < name.Length ? name.Substring(end + 1).Trim() : name.Trim();
            return trimmed.Length > 18 ? trimmed.Substring(0, 18) + "…" : trimmed;
        }
    }
}
