using System;
using System.Collections.Generic;
using FightingAllstar.Core.Content;
using UnityEngine.UIElements;

namespace FightingAllstar.EditorTools.CharacterCreatorStudio
{
    public sealed partial class CharacterCreatorStudioWindow
    {
        private void DrawSpreadSettings(VisualElement parent, SpreadDefinition spread, Action<SpreadDefinition> assign, string path = "spread")
        {
            ToggleControl(parent, "Spread", spread != null, enabled => assign(enabled ? new SpreadDefinition() : null), true);
            if (spread == null) return;
            EnumControl(parent, "Spread timing", spread.Timing, value => spread.Timing = (SpreadTiming)value, true);
            BasisPointPercentControl(parent, "Spread damage (%)", spread.RatioBp, value => spread.RatioBp = Math.Max(0, value));
            if (spread.Timing == SpreadTiming.Normal)
                ToggleControl(parent, "Include additional damage", spread.IncludeAdditionalDamage, value => spread.IncludeAdditionalDamage = value);
            Body(parent, spread.Timing == SpreadTiming.Final
                ? "One burst on the last hit, including on-attack additional damage. Adjacent occupied slots; strongest overlap wins. Set a damage percentage to enable."
                : "Splash on each hit to adjacent occupied slots. Strongest overlap wins. Set a damage percentage to enable.", "studio-subtle");
            if (spread.Conditions == null) spread.Conditions = new List<EffectConditionDefinition>();
            DrawAbilityConditions(parent, spread.Conditions, path + ".spread.conditions");
        }
    }
}
