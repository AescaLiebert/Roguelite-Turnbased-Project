using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FightingAllstar.Core.Content;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Navigation
{
    /// <summary>Series-tabbed fighter codex grouped by rarity, wired to the read-only CharacterLookup inspector.</summary>
    public static class CharacterCodexView
    {
        private const string OverlayName = "character-codex-overlay";
        private static readonly string[] PreferredSeriesOrder =
        {
            "series.kof94",
            "series.kof95",
            "series.kof96",
            "series.kof97",
            "series.kof98",
            "series.kof99",
            "series.kof2000",
            "series.kof2001",
            "series.kof2002",
            "series.kof2003",
            "series.kofxiv",
            "series.kof",
            "series.tekken7",
            "series.scii",
            "series.genshin-impact",
            "series.opm"
        };

        public static void Show(VisualElement root)
        {
            if (root == null || root.Q(OverlayName) != null) return;
            var tree = Resources.Load<VisualTreeAsset>("UI/CharacterCodex");
            if (tree == null)
            {
                Debug.LogError("CharacterCodex UXML is missing from Resources/UI/CharacterCodex.uxml.");
                return;
            }

            var style = Resources.Load<StyleSheet>("UI/CharacterCodex");
            var overlay = tree.CloneTree();
            overlay.name = OverlayName;
            overlay.AddToClassList("codex-overlay");
            if (style != null) overlay.styleSheets.Add(style);

            var host = root.Q("menu-stage") ?? root;
            host.Add(overlay);
            overlay.userData = new Binding(root, overlay);
            ScreenMotion.ShowModal(overlay);
        }

        public static bool Close(VisualElement root)
        {
            if (root?.Q(OverlayName)?.userData is Binding binding)
            {
                binding.Close();
                return true;
            }
            return false;
        }

        private sealed class Binding
        {
            private readonly VisualElement _root;
            private readonly VisualElement _overlay;
            private readonly VisualElement _home;
            private readonly TabView _tabView;
            private readonly Label _summary;
            private readonly VisualElement _previousFocus;
            private readonly string _previousSection;
            private string _selectedSeriesKey;
            private bool _closed;

            public Binding(VisualElement root, VisualElement overlay)
            {
                _root = root;
                _overlay = overlay;
                _home = root.Q("home-screen");
                _tabView = overlay.Q<TabView>("codex-tab-view");
                _summary = overlay.Q<Label>("codex-summary");
                _previousFocus = root.panel?.focusController.focusedElement as VisualElement;

                var section = root.Q<Label>("section-title");
                _previousSection = section?.text;
                if (section != null) section.text = "CODEX";
                if (_home != null) _home.style.display = DisplayStyle.None;
                AccountHeaderView.OverrideBack(_root, this, Close, "Back to Home");

                var closeButton = overlay.Q<Button>("codex-close");
                if (closeButton != null) closeButton.clicked += Close;

                if (_tabView != null)
                {
                    _tabView.reorderable = false;
                    _tabView.AddToClassList(TabView.verticalUssClassName);
                    _tabView.activeTabChanged += (_, next) =>
                    {
                        if (next?.userData is string seriesKey) _selectedSeriesKey = seriesKey;
                    };
                }

                overlay.RegisterCallback<KeyDownEvent>(evt =>
                {
                    if (evt.keyCode != KeyCode.Escape) return;
                    if (_root.Q(className: "character-lookup") != null) return;
                    Close();
                    evt.StopPropagation();
                }, TrickleDown.TrickleDown);

                overlay.RegisterCallback<DetachFromPanelEvent>(_ => CleanupSubscriptions());
                PlayerInventoryService.InventoryChanged += OnInventoryChanged;

                Refresh();
            }

            private void OnInventoryChanged()
            {
                if (!_closed && _overlay.panel != null) Refresh();
            }

            public void Refresh()
            {
                if (_closed || _tabView == null) return;

                var characters = CharacterObjectRegistrySO.LoadAll()
                    .Where(c => c != null)
                    .GroupBy(c => string.IsNullOrEmpty(c.DefinitionId) ? c.name : c.DefinitionId, StringComparer.OrdinalIgnoreCase)
                    .Select(g => g.First())
                    .ToList();

                var ownedIds = GetOwnedIds();
                var totalOwned = characters.Count(c => IsOwned(ownedIds, c));
                if (_summary != null) _summary.text = totalOwned + " / " + characters.Count + " OWNED";

                var iconArt = CharacterIconArtSO.Load();
                var seriesGroups = characters
                    .GroupBy(ResolveSeriesKey, StringComparer.OrdinalIgnoreCase)
                    .OrderBy(g => IsKofSeries(g.Key) ? 0 : 1)
                    .ThenBy(g => SeriesSortOrder(g.Key))
                    .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                // Preserve active series across refreshes.
                var desiredSeries = _selectedSeriesKey;
                if (string.IsNullOrEmpty(desiredSeries) && seriesGroups.Count > 0)
                    desiredSeries = seriesGroups[0].Key;

                _tabView.Clear();

                if (seriesGroups.Count == 0)
                {
                    var emptyTab = new Tab("EMPTY");
                    var emptyLabel = new Label("No fighters are currently registered in the codex.");
                    emptyLabel.AddToClassList("codex-empty");
                    emptyTab.Add(emptyLabel);
                    _tabView.Add(emptyTab);
                    return;
                }

                Tab activeTab = null;
                foreach (var seriesGroup in seriesGroups)
                {
                    var seriesKey = seriesGroup.Key;
                    var seriesCharacters = seriesGroup.ToList();
                    var seriesOwned = seriesCharacters.Count(c => IsOwned(ownedIds, c));
                    var logo = iconArt?.Series(seriesKey);
                    var displayName = SeriesDisplayName(seriesKey);
                    var countText = seriesOwned + " / " + seriesCharacters.Count;

                    var tab = logo != null
                        ? new Tab(countText, Background.FromSprite(logo))
                        : new Tab(countText);
                    tab.name = "codex-tab-" + SanitizeName(seriesKey);
                    tab.userData = seriesKey;
                    tab.tooltip = displayName + " (" + countText + ")";
                    tab.tabHeader.name = "codex-tab-header-" + SanitizeName(seriesKey);
                    tab.tabHeader.tooltip = tab.tooltip;

                    if (logo == null)
                    {
                        var fallback = new Label(displayName) { pickingMode = PickingMode.Ignore };
                        fallback.AddToClassList("codex-tab-fallback-logo");
                        tab.tabHeader.Insert(0, fallback);
                    }

                    tab.Add(BuildRarityScroll(seriesCharacters, ownedIds, iconArt));
                    _tabView.Add(tab);

                    if (activeTab == null || string.Equals(seriesKey, desiredSeries, StringComparison.OrdinalIgnoreCase))
                        activeTab = tab;
                }

                if (activeTab != null)
                {
                    _tabView.activeTab = activeTab;
                    _selectedSeriesKey = activeTab.userData as string;
                }
            }

            private VisualElement BuildRarityScroll(List<CharacterObject> seriesCharacters, HashSet<string> ownedIds, CharacterIconArtSO iconArt)
            {
                var scroll = new ScrollView(ScrollViewMode.Vertical)
                {
                    name = "codex-rarity-scroll",
                    horizontalScrollerVisibility = ScrollerVisibility.Hidden,
                    verticalScrollerVisibility = ScrollerVisibility.Hidden
                };
                scroll.AddToClassList("codex-rarity-scroll");

                var rarityGroups = seriesCharacters
                    .GroupBy(c => c.FighterRarity)
                    .OrderByDescending(g => (int)g.Key)
                    .ToList();

                foreach (var rarityGroup in rarityGroups)
                {
                    var rarity = rarityGroup.Key;
                    var fighters = rarityGroup
                        .OrderBy(c => c.ID)
                        .ThenBy(c => c.FighterName, StringComparer.OrdinalIgnoreCase)
                        .ThenBy(c => c.DefinitionId, StringComparer.Ordinal)
                        .ToList();
                    var rarityOwned = fighters.Count(c => IsOwned(ownedIds, c));

                    var section = new VisualElement { name = "codex-rarity-" + rarity.ToString().ToLowerInvariant() };
                    section.AddToClassList("codex-rarity-section");
                    section.AddToClassList("rarity-" + rarity.ToString().ToLowerInvariant());

                    var header = new VisualElement();
                    header.AddToClassList("codex-rarity-header");

                    var badgeGroup = new VisualElement();
                    badgeGroup.AddToClassList("codex-rarity-badge-group");
                    var raritySprite = iconArt?.Rarity(rarity)?.label;
                    if (raritySprite != null)
                    {
                        var icon = new Image { sprite = raritySprite, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                        icon.AddToClassList("codex-rarity-icon");
                        badgeGroup.Add(icon);
                    }
                    var title = new Label(rarity.ToString());
                    title.AddToClassList("codex-rarity-title");
                    badgeGroup.Add(title);
                    header.Add(badgeGroup);

                    var count = new Label(rarityOwned + " / " + fighters.Count)
                    {
                        name = "codex-rarity-count-" + rarity.ToString().ToLowerInvariant()
                    };
                    count.AddToClassList("codex-rarity-count");
                    header.Add(count);
                    section.Add(header);

                    var grid = new VisualElement { name = "codex-grid-" + rarity.ToString().ToLowerInvariant() };
                    grid.AddToClassList("codex-rarity-grid");

                    foreach (var character in fighters)
                    {
                        var owned = IsOwned(ownedIds, character);
                        grid.Add(CreateCharacterCard(character, owned));
                    }

                    section.Add(grid);
                    scroll.Add(section);
                }

                return scroll;
            }

            private Button CreateCharacterCard(CharacterObject character, bool owned)
            {
                var item = character;
                Button card = null;
                card = new Button(() => CharacterLookup.Show(_root, item, anchor: card))
                {
                    name = "codex-character-" + item.DefinitionId,
                    tooltip = item.FighterName + " · " + item.FighterRarity + " · " + item.FighterAttribute +
                              (owned ? " · Owned" : " · Unowned") +
                              (item.RuntimeReady ? string.Empty : " · Draft")
                };
                card.AddToClassList("codex-card");
                card.AddToClassList(owned ? "codex-card-owned" : "codex-card-unowned");

                var iconWrap = new VisualElement { pickingMode = PickingMode.Ignore };
                iconWrap.AddToClassList("codex-card-icon-wrap");

                var badge = item.RuntimeReady ? null : "DRAFT";
                var icon = CharacterIconView.CreateFilling(item, badge);
                icon.pickingMode = PickingMode.Ignore;
                iconWrap.Add(icon);

                if (!owned)
                {
                    var shade = new VisualElement { name = "codex-unowned-overlay", pickingMode = PickingMode.Ignore };
                    shade.AddToClassList("codex-unowned-overlay");
                    iconWrap.Add(shade);
                }

                card.Add(iconWrap);

                var nameLabel = new Label(item.FighterName) { pickingMode = PickingMode.Ignore };
                nameLabel.AddToClassList("codex-card-name");
                card.Add(nameLabel);

                return card;
            }

            public void Close()
            {
                if (_closed) return;
                _closed = true;
                CleanupSubscriptions();
                if (_root.Q(className: "character-lookup")?.userData is Action closeLookup) closeLookup();
                if (_home != null) _home.style.display = DisplayStyle.Flex;
                var section = _root.Q<Label>("section-title");
                if (section != null) section.text = _previousSection ?? "HOME";
                ScreenMotion.Remove(_overlay, () =>
                {
                    if (_previousFocus?.panel != null) _previousFocus.Focus();
                    else _root.Q<Button>("codex")?.Focus();
                });
            }

            private void CleanupSubscriptions()
            {
                AccountHeaderView.ClearBackOverride(_root, this);
                PlayerInventoryService.InventoryChanged -= OnInventoryChanged;
            }
        }

        private static HashSet<string> GetOwnedIds()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var snapshot = PlayerInventoryService.Instance?.Snapshot;
            if (snapshot?.characters == null) return set;
            foreach (var owned in snapshot.characters)
            {
                if (owned != null && !string.IsNullOrEmpty(owned.definitionId))
                    set.Add(owned.definitionId);
            }
            return set;
        }

        private static bool IsOwned(HashSet<string> ownedIds, CharacterObject character) =>
            character != null && !string.IsNullOrEmpty(character.DefinitionId) && ownedIds.Contains(character.DefinitionId);

        private static string ResolveSeriesKey(CharacterObject character)
        {
            if (character == null) return "series.other";
            if (!string.IsNullOrWhiteSpace(character.SeriesId)) return character.SeriesId.Trim().ToLowerInvariant();
            var materialSeries = FranchiseTraits.MaterialSeriesId(character.TraitIds);
            return string.IsNullOrWhiteSpace(materialSeries) ? "series.other" : materialSeries.Trim().ToLowerInvariant();
        }

        private static bool IsKofSeries(string seriesKey) =>
            !string.IsNullOrEmpty(seriesKey) && seriesKey.StartsWith("series.kof", StringComparison.OrdinalIgnoreCase);

        private static int SeriesSortOrder(string seriesKey)
        {
            var idx = Array.FindIndex(PreferredSeriesOrder, item => string.Equals(item, seriesKey, StringComparison.OrdinalIgnoreCase));
            return idx >= 0 ? idx : PreferredSeriesOrder.Length;
        }

        private static string SeriesDisplayName(string seriesKey)
        {
            switch ((seriesKey ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "series.kof94": return "KOF '94";
                case "series.kof95": return "KOF '95";
                case "series.kof96": return "KOF '96";
                case "series.kof97": return "KOF '97";
                case "series.kof98": return "KOF '98";
                case "series.kof99": return "KOF '99";
                case "series.kof2000": return "KOF '00";
                case "series.kof2001": return "KOF '01";
                case "series.kof2002": return "KOF '02";
                case "series.kof2003": return "KOF '03";
                case "series.kofxiv": return "KOF XIV";
                case "series.kof": return "THE KING OF FIGHTERS";
                case "series.tekken7": return "TEKKEN 7";
                case "series.tekken": return "TEKKEN";
                case "series.scii": return "SOULCALIBUR II";
                case "series.sc":
                case "series.soulcalibur": return "SOULCALIBUR";
                case "series.genshin-impact": return "GENSHIN IMPACT";
                case "series.opm": return "ONE PUNCH MAN";
                default:
                    var clean = (seriesKey ?? "OTHER").Replace("series.", "").Replace('-', ' ').Replace('_', ' ');
                    return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(clean).ToUpperInvariant();
            }
        }

        private static string SanitizeName(string key) =>
            (key ?? "other").Replace('.', '-').Replace(' ', '-').ToLowerInvariant();
    }
}
