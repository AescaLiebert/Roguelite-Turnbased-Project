using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Navigation
{
    /// <summary>
    /// Owned fighter collection matching the Figma Character screen (17:265).
    /// Supports Rarity, Attribute, and Season (CharacterMainPhase) filters,
    /// multi-key ascending/descending sorting, and a seamless horizontal slide
    /// transition with Main Menu while keeping the persistent Top_Header stationary.
    /// </summary>
    public static class CharacterInventoryView
    {
        private const int SlideDurationMs = 260;

        public static void Initialize(VisualElement root)
        {
            var panel = root?.Q("character-inventory");
            if (panel == null || panel.userData is Binding) return;
            panel.userData = new Binding(root, panel);
        }

        public static void Show(VisualElement root)
        {
            Initialize(root);
            if (root?.Q("character-inventory")?.userData is Binding binding) binding.Show();
        }

        public static void Close(VisualElement root, bool instant = false)
        {
            if (root?.Q("character-inventory")?.userData is Binding binding) binding.Close(instant);
        }

        internal static void RefreshIfDirty(VisualElement panel)
        {
            if (panel?.userData is Binding binding) binding.RefreshIfDirty();
        }

        private enum SortKey
        {
            Rarity = 0,
            Level = 1,
            Constellation = 2,
            Season = 3,
            Name = 4
        }

        private sealed class Binding
        {
            private readonly VisualElement _root;
            private readonly VisualElement _panel;
            private readonly VisualElement _grid;
            private readonly VisualElement _home;
            private readonly ScrollView _scroll;
            private readonly DropdownField _rarity;
            private readonly DropdownField _attribute;
            private readonly DropdownField _season;
            private readonly Button _closeButton;
            private readonly Button _sortButton;
            private readonly VisualElement _sortIcon;
            private readonly VisualElement _sortScrim;
            private readonly Button _sortOrderButton;
            private readonly (SortKey key, Button button)[] _sortOptionButtons;
            private readonly List<CharacterMainPhase> _seasonPhases;

            private List<CharacterObject> _visible;
            private SortKey _sortKey = SortKey.Rarity;
            private bool _sortDescending = true;
            private bool _dirty;
            private bool _subscribed;
            private bool _resetting;
            private bool _open;
            private IVisualElementScheduledItem _slideItem;
            private int _transitionVersion;

            public Binding(VisualElement root, VisualElement panel)
            {
                _root = root;
                _panel = panel;
                _home = root.Q("home-screen");
                _panel.style.display = DisplayStyle.None;

                _grid = panel.Q("inventory-grid");
                _scroll = panel.Q<ScrollView>("inventory-scroll");
                _rarity = panel.Q<DropdownField>("inventory-rarity");
                _attribute = panel.Q<DropdownField>("inventory-attribute");
                _season = panel.Q<DropdownField>("inventory-season");
                _closeButton = panel.Q<Button>("inventory-close");
                _sortButton = panel.Q<Button>("inventory-sort-btn");
                _sortIcon = panel.Q("inventory-sort-icon");
                _sortScrim = panel.Q("inventory-sort-scrim");
                _sortOrderButton = panel.Q<Button>("inventory-sort-order");

                _seasonPhases = Enum.GetValues(typeof(CharacterMainPhase))
                    .Cast<CharacterMainPhase>()
                    .Where(p => p != CharacterMainPhase.Unassigned)
                    .ToList();

                ConfigureDropdown(_rarity,
                    new[] { "All" }.Concat(Enum.GetNames(typeof(FighterRarity)).Reverse()).ToList(),
                    "Rarity");

                ConfigureDropdown(_attribute,
                    new[] { "All" }.Concat(Enum.GetNames(typeof(FighterAttribute))).ToList(),
                    "Attribute");

                ConfigureDropdown(_season,
                    new[] { "All" }.Concat(_seasonPhases.Select(CharacterPhaseRules.MainPhaseLabel)).ToList(),
                    "Season");

                _sortOptionButtons = new[]
                {
                    (SortKey.Rarity, panel.Q<Button>("sort-opt-rarity")),
                    (SortKey.Level, panel.Q<Button>("sort-opt-level")),
                    (SortKey.Constellation, panel.Q<Button>("sort-opt-constellation")),
                    (SortKey.Season, panel.Q<Button>("sort-opt-season")),
                    (SortKey.Name, panel.Q<Button>("sort-opt-name"))
                };

                var openButton = root.Q<Button>("character-inventory-open");
                if (openButton != null) openButton.clicked += Show;
                if (_closeButton != null) _closeButton.clicked += () => Close(false);

                var resetButton = panel.Q<Button>("inventory-reset");
                if (resetButton != null) resetButton.clicked += () => { Reset(); SetSortPopoverOpen(false); };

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
                        FilterChanged();
                        SetSortPopoverOpen(false);
                    };
                }

                if (_sortOrderButton != null)
                {
                    _sortOrderButton.clicked += () =>
                    {
                        _sortDescending = !_sortDescending;
                        UpdateSortVisuals();
                        FilterChanged();
                    };
                }

                _rarity?.RegisterValueChangedCallback(_ => FilterChanged());
                _attribute?.RegisterValueChangedCallback(_ => FilterChanged());
                _season?.RegisterValueChangedCallback(_ => FilterChanged());

                panel.RegisterCallback<KeyDownEvent>(evt =>
                {
                    if (evt.keyCode != KeyCode.Escape) return;
                    if (IsSortPopoverOpen())
                    {
                        SetSortPopoverOpen(false);
                        evt.StopPropagation();
                        return;
                    }
                    Close(false);
                    evt.StopPropagation();
                }, TrickleDown.TrickleDown);

                panel.RegisterCallback<AttachToPanelEvent>(_ => Subscribe());
                panel.RegisterCallback<DetachFromPanelEvent>(_ => Unsubscribe());
                UpdateSortVisuals();
                if (panel.panel != null) Subscribe();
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

            public void Show()
            {
                if (_open) return;
                _open = true;
                SetSortPopoverOpen(false);

                // Keep persistent Top_Header identical across Main Menu <-> Character (no header jump).
                var hasFigmaHeader = _root.Q("account-header")?.ClassListContains("mm-top-header") == true;
                if (!hasFigmaHeader)
                {
                    var section = _root.Q<Label>("section-title");
                    if (section != null) section.text = "CHARACTERS";
                    AccountHeaderView.OverrideBack(_root, this, () => Close(false), "Back to Home");
                }

                Refresh();
                RunSlideTransition(opening: true, instant: !Application.isPlaying || _panel.panel == null);
                _closeButton?.Focus();
            }

            public void Close(bool instant = false)
            {
                if (!_open) return;
                _open = false;
                SetSortPopoverOpen(false);
                AccountHeaderView.ClearBackOverride(_root, this);

                var section = _root.Q<Label>("section-title");
                if (section != null) section.text = "HOME";

                RunSlideTransition(opening: false, instant: instant || !Application.isPlaying || _panel.panel == null);
                _root.Q<Button>("character-inventory-open")?.Focus();
            }

            /// <summary>
            /// Smooth horizontal slide between Home and Character Inventory while Top_Header stays locked in place.
            /// Opening: Home pushes subtly left while Character slides in cleanly from the right.
            /// Closing: Character slides out to the right while Home slides back from the left.
            /// </summary>
            private void RunSlideTransition(bool opening, bool instant)
            {
                _slideItem?.Pause();
                _slideItem = null;
                var version = ++_transitionVersion;

                if (instant)
                {
                    ResetElementTransform(_panel);
                    ResetElementTransform(_home);
                    _panel.style.display = opening ? DisplayStyle.Flex : DisplayStyle.None;
                    if (_home != null) _home.style.display = opening ? DisplayStyle.None : DisplayStyle.Flex;
                    return;
                }

                var width = _root.layout.width;
                if (float.IsNaN(width) || width < 100f) width = 1920f;
                var homeOffset = width * 0.18f;

                _panel.style.display = DisplayStyle.Flex;
                if (_home != null) _home.style.display = DisplayStyle.Flex;

                // Apply initial frame pose immediately so there is zero 1-frame flash.
                ApplySlideFrame(opening, 0f, width, homeOffset);

                _slideItem = ScreenMotion.Animate(_panel, SlideDurationMs, progress =>
                {
                    if (version != _transitionVersion) return;
                    ApplySlideFrame(opening, progress, width, homeOffset);
                }, () =>
                {
                    if (version != _transitionVersion) return;
                    _slideItem = null;
                    ResetElementTransform(_panel);
                    ResetElementTransform(_home);
                    _panel.style.display = opening ? DisplayStyle.Flex : DisplayStyle.None;
                    if (_home != null) _home.style.display = opening ? DisplayStyle.None : DisplayStyle.Flex;
                });
            }

            private void ApplySlideFrame(bool opening, float progress, float width, float homeOffset)
            {
                var eased = ScreenMotion.EaseOut(progress);
                if (opening)
                {
                    _panel.style.translate = new Translate(Mathf.Lerp(width, 0f, eased), 0f);
                    _panel.style.opacity = Mathf.Clamp01(eased * 1.4f);
                    if (_home != null)
                    {
                        _home.style.translate = new Translate(Mathf.Lerp(0f, -homeOffset, eased), 0f);
                        _home.style.opacity = 1f - eased;
                    }
                }
                else
                {
                    _panel.style.translate = new Translate(Mathf.Lerp(0f, width, eased), 0f);
                    _panel.style.opacity = 1f - eased * 0.35f;
                    if (_home != null)
                    {
                        _home.style.translate = new Translate(Mathf.Lerp(-homeOffset, 0f, eased), 0f);
                        _home.style.opacity = eased;
                    }
                }
            }

            private static void ResetElementTransform(VisualElement element)
            {
                if (element == null) return;
                element.style.translate = StyleKeyword.Null;
                element.style.opacity = StyleKeyword.Null;
            }

            private bool IsSortPopoverOpen() =>
                _sortScrim != null && _sortScrim.style.display == DisplayStyle.Flex;

            private void SetSortPopoverOpen(bool open)
            {
                if (_sortScrim == null) return;
                _sortScrim.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
                _sortButton?.EnableInClassList("sort-active", open || _sortKey != SortKey.Rarity || !_sortDescending);
            }

            private void UpdateSortVisuals()
            {
                foreach (var entry in _sortOptionButtons)
                    entry.button?.EnableInClassList("selected", entry.key == _sortKey);

                if (_sortOrderButton != null)
                    _sortOrderButton.text = _sortDescending ? "Order: Descending ↓" : "Order: Ascending ↑";

                _sortIcon?.EnableInClassList("ascending", !_sortDescending);
                _sortButton?.EnableInClassList("sort-active", IsSortPopoverOpen() || _sortKey != SortKey.Rarity || !_sortDescending);
                if (_sortButton != null)
                    _sortButton.tooltip = $"Sort: {_sortKey} ({(_sortDescending ? "Descending" : "Ascending")})";
            }

            private void Subscribe()
            {
                if (_subscribed) return;
                PlayerInventoryService.InventoryChanged += Changed;
                _subscribed = true;
            }

            private void Unsubscribe()
            {
                _slideItem?.Pause();
                _slideItem = null;
                AccountHeaderView.ClearBackOverride(_root, this);
                if (!_subscribed) return;
                PlayerInventoryService.InventoryChanged -= Changed;
                _subscribed = false;
            }

            private void Changed()
            {
                if (!_open) return;
                if (_panel.style.display == DisplayStyle.None) _dirty = true;
                else Refresh();
            }

            public void RefreshIfDirty()
            {
                if (_dirty) Refresh();
            }

            private void FilterChanged()
            {
                if (_resetting) return;
                if (_scroll != null) _scroll.scrollOffset = Vector2.zero;
                Refresh();
            }

            private void Reset()
            {
                _resetting = true;
                if (_rarity != null) _rarity.index = 0;
                if (_attribute != null) _attribute.index = 0;
                if (_season != null) _season.index = 0;
                _sortKey = SortKey.Rarity;
                _sortDescending = true;
                UpdateSortVisuals();
                _resetting = false;
                FilterChanged();
            }

            private void Refresh()
            {
                _dirty = false;
                var inventory = PlayerInventoryService.Instance;
                var owned = inventory?.GetOwnedDefinitions()
                    .Where(c => c != null)
                    .GroupBy(c => c.DefinitionId)
                    .Select(g => g.First())
                    .ToList() ?? new List<CharacterObject>();

                var rarityFiltered = _rarity != null && _rarity.index > 0;
                var attributeFiltered = _attribute != null && _attribute.index > 0;
                var seasonFiltered = _season != null && _season.index > 0 && _season.index - 1 < _seasonPhases.Count;
                var selectedPhase = seasonFiltered ? _seasonPhases[_season.index - 1] : CharacterMainPhase.Unassigned;

                _rarity?.EnableInClassList("filter-active", rarityFiltered);
                _attribute?.EnableInClassList("filter-active", attributeFiltered);
                _season?.EnableInClassList("filter-active", seasonFiltered);

                var filtered = owned.Where(c =>
                    (!rarityFiltered || c.FighterRarity.ToString() == _rarity.value) &&
                    (!attributeFiltered || c.FighterAttribute.ToString() == _attribute.value) &&
                    (!seasonFiltered || c.MainPhase == selectedPhase));

                IOrderedEnumerable<CharacterObject> ordered;
                switch (_sortKey)
                {
                    case SortKey.Name:
                        ordered = _sortDescending
                            ? filtered.OrderBy(c => c.FighterName, StringComparer.OrdinalIgnoreCase)
                            : filtered.OrderByDescending(c => c.FighterName, StringComparer.OrdinalIgnoreCase);
                        break;
                    case SortKey.Level:
                        ordered = _sortDescending
                            ? filtered.OrderByDescending(c => inventory?.Snapshot.FindDefinition(c.DefinitionId)?.level ?? 1)
                            : filtered.OrderBy(c => inventory?.Snapshot.FindDefinition(c.DefinitionId)?.level ?? 1);
                        break;
                    case SortKey.Constellation:
                        ordered = _sortDescending
                            ? filtered.OrderByDescending(c => inventory?.Snapshot.FindDefinition(c.DefinitionId)?.constellationTier ?? 0)
                            : filtered.OrderBy(c => inventory?.Snapshot.FindDefinition(c.DefinitionId)?.constellationTier ?? 0);
                        break;
                    case SortKey.Season:
                        ordered = _sortDescending
                            ? filtered.OrderByDescending(c => CharacterPhaseRules.MainPhaseCode(c.MainPhase))
                                .ThenByDescending(c => CharacterPhaseRules.SubPhaseCode(c.SubPhase))
                            : filtered.OrderBy(c => CharacterPhaseRules.MainPhaseCode(c.MainPhase))
                                .ThenBy(c => CharacterPhaseRules.SubPhaseCode(c.SubPhase));
                        break;
                    default:
                        ordered = _sortDescending
                            ? filtered.OrderByDescending(c => c.FighterRarity)
                            : filtered.OrderBy(c => c.FighterRarity);
                        break;
                }

                _visible = ordered
                    .ThenBy(c => c.FighterName, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(c => c.DefinitionId, StringComparer.Ordinal)
                    .ToList();

                CharacterGridView.Populate(_grid, _visible, Select, badge: c =>
                {
                    var record = inventory?.Snapshot.FindDefinition(c.DefinitionId);
                    return "Lv " + (record?.level ?? 1) + "\nC" + (record?.constellationTier ?? 0);
                }, iconSize: 162f, showNames: false,
                    emptyMessage: owned.Count == 0
                        ? "Your collection is empty. Summon fighters to add them here."
                        : "No owned fighters match these filters.");
            }

            private void Select(CharacterObject character)
            {
                if (character == null) return;
                SetSortPopoverOpen(false);
                CharacterHubView.Show(_root, character, _visible);
            }
        }
    }
}
