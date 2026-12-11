using FightingAllstar.Core.Content;
using UnityEngine.UIElements;
namespace FightingAllstar.Presentation
{
    /// <summary>The same four-stat composition for kit, progression and encounter inspection.</summary>
    public static class BasicStatPreview
    {
        public static void Render(VisualElement container, StatBlock current, StatBlock next = null)
        {
            if (container == null || current == null) return;
            // Reuse the same rows between upgrades. Only cap transitions change the column count.
            var columns = next == null ? 2 : 4;
            if (container.childCount != 4 || container[0].childCount != columns)
            {
                container.Clear();
                container.AddToClassList("basic-stat-preview");
                foreach (var stat in new[] { "CC", "ATK", "DEF", "HP" })
                {
                    var row = new VisualElement(); row.AddToClassList("basic-stat-row");
                    AddLabel(row, stat, "basic-stat-name"); AddLabel(row, "", "basic-stat-current");
                    if (next != null) { AddLabel(row, "→", "basic-stat-arrow"); AddLabel(row, "", "basic-stat-next"); }
                    container.Add(row);
                }
            }
            Update(container[0], current.CombatClass, next?.CombatClass);
            Update(container[1], current.Attack, next?.Attack);
            Update(container[2], current.Defense, next?.Defense);
            Update(container[3], current.MaxHealth, next?.MaxHealth);
        }
        private static void Update(VisualElement row, int value, int? next)
        {
            ((Label)row[1]).text = value.ToString("N0");
            if (next.HasValue) ((Label)row[3]).text = next.Value.ToString("N0") + (next.Value > value ? "  ↑" : "");
        }
        private static void AddLabel(VisualElement row, string text, string css) { var label = new Label(text); label.AddToClassList(css); row.Add(label); }
    }
}
