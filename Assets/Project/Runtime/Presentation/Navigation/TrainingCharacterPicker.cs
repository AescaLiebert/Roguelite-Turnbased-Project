using System;
using System.Linq;
using System.Collections.Generic;
using FightingAllstar.Core.Content;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Navigation
{
    public static class TrainingCharacterPicker
    {
        public static void Show(VisualElement root)
        {
            if (root.Q("training-picker") != null) return;
            var characters = CharacterObjectRegistrySO.LoadAll().Where(c => c != null).ToList();
            var overlay = new VisualElement { name = "training-picker" };
            overlay.AddToClassList("training-overlay");
            var panel = new VisualElement(); panel.AddToClassList("training-panel"); overlay.Add(panel);
            panel.style.color = UnityEngine.Color.white;
            var heading = new VisualElement(); heading.AddToClassList("training-toolbar"); panel.Add(heading);
            heading.Add(new Label("TRAINING / CHOOSE A FIGHTER") { name = "training-title" });
            Action dismiss = () => ScreenMotion.Remove(overlay, () => root.Q<Button>("training")?.Focus());
            var close = new Button(dismiss) { text = "CLOSE" };
            heading.Add(close);
            panel.Add(new Label("Practice with any ready fighter. One action each turn. All skill ranks and ultimate are replenished; ultimate is free. No rewards."));
            var passiveMode = new DropdownField("Passive rules", new List<string> { "PVE", "PVP" }, 0) { name = "training-passive-mode" };
            panel.Add(passiveMode);
            panel.Add(new Label("PvP/PvE selects mode-restricted passives. Elemental reaction base damage is character level × 100."));
            var filters = new VisualElement(); filters.AddToClassList("training-toolbar"); panel.Add(filters);
            var search = new TextField("Search") { name = "training-search" }; filters.Add(search);
            var attribute = new DropdownField("Attribute", new[] { "All" }.Concat(Enum.GetNames(typeof(FighterAttribute))).ToList(), 0); filters.Add(attribute);
            var rarity = new DropdownField("Rarity", new[] { "All" }.Concat(Enum.GetNames(typeof(FighterRarity))).ToList(), 0); filters.Add(rarity);
            var seriesIds = new[] { "" }.Concat(characters.Select(c => c.SeriesId).Where(s => !string.IsNullOrEmpty(s)).Distinct().OrderBy(s => s)).ToList();
            var series = new DropdownField("Series", seriesIds.Select(SeriesName).ToList(), 0) { name = "training-series" }; filters.Add(series);
            var sort = new DropdownField("Sort", new List<string> { "Name", "Rarity", "Character ID" }, 0); filters.Add(sort);
            var maximumTier = characters.Where(c => c.Ultimate?.levels != null).SelectMany(c => c.Ultimate.levels)
                .Where(l => l != null).Select(l => l.level).DefaultIfEmpty(0).Max();
            var tier = new DropdownField("Constellation", Enumerable.Range(0, maximumTier + 1).Select(i => "C" + i).ToList(), 0) { name = "training-tier" }; filters.Add(tier);
            var shortcuts = new VisualElement(); shortcuts.AddToClassList("training-toolbar"); panel.Add(shortcuts);
            void ClearFilters() { search.SetValueWithoutNotify(""); attribute.SetValueWithoutNotify("All"); rarity.SetValueWithoutNotify("All"); }
            var all = new Button { text = "ALL FIGHTERS", name = "training-all" }; shortcuts.Add(all);
            var status = new Label(); status.AddToClassList("training-status"); panel.Add(status);
            var scroll = new ScrollView(ScrollViewMode.Vertical)
            { name = "training-scroll", horizontalScrollerVisibility = ScrollerVisibility.Hidden, verticalScrollerVisibility = ScrollerVisibility.Auto };
            scroll.AddToClassList("training-scroll"); panel.Add(scroll);
            var grid = new VisualElement(); grid.AddToClassList("training-grid"); scroll.Add(grid);
            Action refresh = () =>
            {
                grid.Clear();
                var filtered = characters.Where(c => (string.IsNullOrWhiteSpace(search.value) ||
                    (c.FighterName ?? "").IndexOf(search.value.Trim(), StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (c.DefinitionId ?? "").IndexOf(search.value.Trim(), StringComparison.OrdinalIgnoreCase) >= 0) &&
                    (attribute.index == 0 || c.FighterAttribute.ToString() == attribute.value) &&
                    (rarity.index == 0 || c.FighterRarity.ToString() == rarity.value) &&
                    (series.index <= 0 || c.SeriesId == seriesIds[series.index]));
                var ordered = sort.index == 1 ? filtered.OrderByDescending(c => c.FighterRarity).ThenBy(c => c.FighterName) :
                    sort.index == 2 ? filtered.OrderBy(c => c.ID).ThenBy(c => c.FighterName) : filtered.OrderBy(c => c.FighterName);
                var visible = ordered.ToList();
                status.text = visible.Count + " / " + characters.Count + " fighters · Draft fighters are unavailable";
                foreach (var character in visible)
                {
                    var button = new Button(() =>
                    {
                        try
                        {
                            TrainingContext.Prepare(character, tier.index,
                                passiveMode.index == 1 ? BattleModeMask.PvP : BattleModeMask.PvE);
                            ScreenMotion.LoadScene("Training");
                        }
                        catch (Exception exception) { status.text = exception.Message; }
                    }) { name = "training-fighter:" + character.DefinitionId };
                    button.AddToClassList("training-character");
                    button.Add(CharacterIconView.Create(character, 110));
                    button.Add(new Label(character.FighterName));
                    button.Add(new Label(character.RuntimeReady ? character.FighterRarity + " / " + character.FighterAttribute : "DRAFT"));
                    button.SetEnabled(character.RuntimeReady);
                    grid.Add(button);
                }
                if (visible.Count == 0) grid.Add(new Label("No fighters match these filters."));
            };
            search.RegisterValueChangedCallback(_ => refresh());
            attribute.RegisterValueChangedCallback(_ => refresh());
            rarity.RegisterValueChangedCallback(_ => refresh());
            series.RegisterValueChangedCallback(_ => refresh());
            sort.RegisterValueChangedCallback(_ => refresh());
            all.clicked += () => { ClearFilters(); series.index = 0; refresh(); scroll.scrollOffset = UnityEngine.Vector2.zero; };
            overlay.RegisterCallback<KeyDownEvent>(evt => { if (evt.keyCode == UnityEngine.KeyCode.Escape) { dismiss(); evt.StopPropagation(); } });
            root.Add(overlay); ScreenMotion.ShowModal(overlay, panel);
            refresh(); search.Focus();
        }

        private static string SeriesName(string id) => string.IsNullOrEmpty(id) ? "All" : id == "series.genshin-impact"
            ? "Genshin Impact" : System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(id.Replace("series.", "").Replace('-', ' '));
    }
}
