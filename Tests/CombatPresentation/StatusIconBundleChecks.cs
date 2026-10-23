#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Presentation.Combat;
using FightingAllstar.Presentation.Content;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class StatusIconBundleChecks
{
    public static int Run()
    {
        var checks = 0;
        void Check(bool ok, string message) { if (!ok) throw new Exception(message); checks++; }
        List<CombatStatusBadgeData> Details(EffectDefinition effect) => CombatDetailFormatter.ExtractCardDetails(
            new CardState { Kind = CardKind.Ultimate, UltimateTier = 0 }, new FighterState { Definition = new CharacterDefinition {
                UltimateTiers = { new UltimateTierDefinition { Tier = 0, Effect = effect } } } }, null).statuses;
        StatusRecipeDefinition Bundle(StatBundleKind kind, int amount, StatusPolarity polarity) => new StatusRecipeDefinition {
            Id = "test.bundle", Polarity = polarity, Behavior = StatusBehavior.Stat, DefaultDuration = 2,
            Modifiers = { new StatModifierDefinition { Target = ModifierTarget.StatBundle, Bundle = kind,
                Amount = amount, Operation = ModifierOperation.PercentagePoints } } };
        foreach (var polarity in new[] { StatusPolarity.Buff, StatusPolarity.Debuff })
        {
            var up = polarity == StatusPolarity.Buff;
            var recipe = Bundle(StatBundleKind.BasicStats, up ? 2500 : -2500, polarity);
            var original = SnapshotJson.Serialize(recipe);
            var badges = Details(new EffectDefinition { Kind = EffectKind.ApplyStatus, StatusRecipe = recipe });
            Check(badges.Select(b => b.Name).SequenceEqual(new[] { "Attack", "Defense", "Max HP" }.Select(n => (up ? "Increase " : "Decrease ") + n)), "Basic Stats badge order is ATK, DEF, HP.");
            foreach (var badge in badges) Check(badge.Icon != null && badge.Polarity == polarity, "Each bundle icon has artwork and its original polarity.");
            var expected = new[] { up ? "status.increase.attack" : "status.decrease.atk", up ? "status.increase.DEF" : "status.decrease.defense",
                up ? "status.increase.hp" : "status.decrease.hp" };
            for (var i = 0; i < 3; i++) Check(badges[i].Icon == StatusVisualData.GetSprite(expected[i], polarity), "Each icon uses its corresponding individual-stat artwork.");
            Check(recipe.Modifiers.Count == 1 && SnapshotJson.Serialize(recipe) == original, "Visual expansion never changes the status recipe.");
            var target = new FighterState { Id = "bundle-target", Health = 1000, IsAlive = true, Definition = new CharacterDefinition {
                BaseStats = new StatBlock { Attack = 100, Defense = 100, MaxHealth = 1000 } } };
            StatusSystem.Apply(target, "source", TeamSide.Player, recipe, "single-bundle", "test", 1);
            Check(target.Statuses.Instances.Count == 1 && CombatDetailFormatter.BasicStatBundleIcons(target.Statuses.Instances[0]).Count == 3,
                "One real status application projects three visual icons.");
            var stats = StatusSystem.GetEffectiveStats(target);
            Check(stats.Attack == (up ? 125 : 75) && stats.Defense == (up ? 125 : 75) && stats.MaxHealth == (up ? 1250 : 750), "All three gameplay stats are still modified exactly once.");
            var mirrored = recipe.Clone(); var modifier = mirrored.Modifiers[0];
            modifier.Target = ModifierTarget.Stat; modifier.SerializedTarget = (int)ModifierTarget.StatBundle;
            modifier.Bundle = StatBundleKind.None; modifier.SerializedBundle = (int)StatBundleKind.BasicStats;
            Check(Details(new EffectDefinition { Kind = EffectKind.ApplyStatus, StatusRecipe = mirrored }).Count == 3, "Unity mirrored modifier values retain the bundle expansion.");
        }
        foreach (var bundle in new[] { StatBundleKind.AttackRelated, StatBundleKind.DefenseRelated, StatBundleKind.HpRelated, StatBundleKind.AllStats })
            Check(Details(new EffectDefinition { Kind = EffectKind.ApplyStatus, StatusRecipe = Bundle(bundle, 2500, StatusPolarity.Buff) }).Count == 1,
                "Other bundles retain one icon: " + bundle);

        var root = new EffectDefinition { Kind = EffectKind.Damage };
        CardEffectStep Step(CardEffectTiming timing, StatusRecipeDefinition recipe) => new CardEffectStep {
            Timing = timing, Effect = new EffectStepDefinition { Kind = EffectKind.ApplyStatus, StatusRecipe = recipe } };
        var shock = new StatusRecipeDefinition { Id = "status.debuff.shock", Polarity = StatusPolarity.Debuff, Behavior = StatusBehavior.DamageOverTime };
        root.Sequence.Add(Step(CardEffectTiming.AfterAction, shock));
        root.Sequence.Add(Step(CardEffectTiming.BeforeAction, Bundle(StatBundleKind.BasicStats, -2500, StatusPolarity.Debuff)));
        root.Sequence.Add(Step(CardEffectTiming.AfterDamage, Bundle(StatBundleKind.BasicStats, -2500, StatusPolarity.Debuff)));
        var sequenceBefore = SnapshotJson.Serialize(root);
        Check(Details(root).Select(b => b.Name).SequenceEqual(new[] { "Decrease Attack", "Decrease Defense", "Decrease Max HP", "Shock" }),
            "Badge order follows phases, expands bundles contiguously, and deduplicates later repeats.");
        Check(SnapshotJson.Serialize(root) == sequenceBefore, "Sorting badges never reorders the authored actions.");
        var heidern = AssetDatabase.LoadAssetAtPath<CharacterObject>("Assets/Project/Data/Character/Pre-Release_Phase/PR_KOF/heidern95.asset");
        if (heidern != null)
        {
            var definition = CharacterObjectCatalogBuilder.CreateDefinition(heidern);
            Check(Details(definition.UltimateTiers[0].Effect).Select(b => b.Name).SequenceEqual(new[] { "Decrease Attack", "Decrease Defense", "Decrease HP", "Shock" }),
                "The actual Heidern ultimate displays ATK, DEF, HP, Shock in execution order.");
        }

        var hudObject = new GameObject("BundleIconHudCheck"); hudObject.SetActive(false);
        try
        {
            // Supply the authored gauge hierarchy before AddComponent invokes OnValidate.
            var gaugePanel = new GameObject("GaugePanel", typeof(RectTransform)); gaugePanel.transform.SetParent(hudObject.transform);
            var gauge = new GameObject("GaugeSlider", typeof(RectTransform), typeof(Slider)); gauge.transform.SetParent(gaugePanel.transform);
            var fillArea = new GameObject("Fill Area", typeof(RectTransform)); fillArea.transform.SetParent(gauge.transform);
            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image)); fill.transform.SetParent(fillArea.transform);
            gauge.GetComponent<Slider>().fillRect = fill.GetComponent<RectTransform>();
            var hud = hudObject.AddComponent<CoreFighterHud>();
            var panel = new GameObject("StatusPanel", typeof(RectTransform), typeof(GridLayoutGroup)); panel.transform.SetParent(hudObject.transform);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var views = (IDictionary)typeof(CoreFighterHud).GetField("_statusViews", flags).GetValue(hud);
            var render = typeof(CoreFighterHud).GetMethod("SetStatusViews", flags);
            var recipe = Bundle(StatBundleKind.BasicStats, -2500, StatusPolarity.Debuff);
            var status = new StatusInstance { InstanceId = "one-status", RecipeId = recipe.Id, Recipe = recipe, RemainingDuration = 2, StackCount = 1 };
            var statuses = new List<StatusInstance> { status };
            render.Invoke(hud, new object[] { statuses, panel, views, false });
            Check(views.Count == 3 && panel.transform.childCount == 3, "The live HUD renders three icons for one instance.");
            foreach (var entry in views.Values)
                Check((string)entry.GetType().GetField("InstanceId").GetValue(entry) == "one-status", "All live icons retain the same gameplay status identity.");
            status.RemainingDuration = 1;
            render.Invoke(hud, new object[] { statuses, panel, views, false });
            Check(views.Count == 3 && views.Values.Cast<object>().All(entry => (int)entry.GetType().GetField("RemainingDuration").GetValue(entry) == 1),
                "Updating a status updates all three duration displays without duplicating them.");
            var inspectorGroup = hud.CreateInspectorStatusIcon(status, hudObject.transform);
            Check(inspectorGroup.childCount == 3, "The character inspector shows all three projections of the same status.");
            render.Invoke(hud, new object[] { new List<StatusInstance>(), panel, views, false });
            Check(views.Count == 0, "Removing one real status removes all three live projections.");
        }
        finally { UnityEngine.Object.DestroyImmediate(hudObject); }
        return checks;
    }
}
#endif
