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
            Check(target.Statuses.Instances.Count == 3 &&
                target.Statuses.Instances.Select(s => s.RecipeId).SequenceEqual(expected),
                "BasicStats splits into 3 separate ATK/DEF/HP status instances using canonical status IDs.");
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

        var transfer = new EffectDefinition { Kind = EffectKind.TransferStats,
            StatTransfer = new StatTransferRecipeDefinition {
                SourceStatus = new StatusRecipeDefinition { Id = "status.buff.extort", Polarity = StatusPolarity.Buff },
                TargetStatus = new StatusRecipeDefinition { Id = "status.debuff.extort", Polarity = StatusPolarity.Debuff } } };
        var transferBadges = Details(transfer);
        Check(transferBadges.Count == 2, "Transfer Stats previews both source and target statuses.");
        Check(transferBadges[0].Polarity == StatusPolarity.Buff && transferBadges[1].Polarity == StatusPolarity.Debuff,
            "Transfer Stats previews the source buff before the target debuff.");
        foreach (var badge in transferBadges)
            Check(badge.Icon != null && badge.Icon == StatusVisualData.GetSprite(
                badge.Polarity == StatusPolarity.Buff ? "status.buff.extort" : "status.debuff.extort", badge.Polarity),
                "Transfer Stats uses the authored Extort artwork for each side.");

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
        return checks + RunSummonIcons();
    }

    public static void VerifySummonIcons()
    {
        var exitCode = 0;
        string report;
        try { report = "PASS: " + RunSummonIcons() + " summon StatusVisualData/card preview assertions."; }
        catch (Exception error) { report = "FAIL: " + error; exitCode = 1; }
        System.IO.Directory.CreateDirectory("Artifacts/SummonStatusIcons");
        System.IO.File.WriteAllText("Artifacts/SummonStatusIcons/Review.md", report);
        Debug.Log(report);
        EditorApplication.Exit(exitCode);
    }

    public static void VerifyFischlFollowup()
    {
        var checks = 0; var exitCode = 0; string report;
        var scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
        try
        {
            void Check(bool ok, string message) { if (!ok) throw new Exception(message); checks++; }
            void RunCase(bool useUltimate)
            {
            var source = AssetDatabase.LoadAssetAtPath<CharacterObject>("Assets/Project/Data/Character/Pre-Release_Phase/PR_Genshin-Impact/fischl.asset");
            var fischl = CharacterObjectCatalogBuilder.CreateDefinition(source);
            var enemy = fischl.Clone(); enemy.Id = "fixture.overload-enemy";
            enemy.Passive = new PassiveDefinition { Id = enemy.Id + ".passive" }; enemy.PassiveId = enemy.Passive.Id;
            enemy.BaseStats.MaxHealth = 1000000;
            var state = BattleEngine.Create("fischl-followup-visual", new[] { fischl }, null, new[] { enemy }, null, 917);
            var owner = state.Player.Fighters[0]; owner.PowerGauge = 5;
            var oz = BattleEntitySystem.CreateOrReplace(state, owner, owner.Definition.Skills.Single(s => s.Slot == 2).Ranks[0].Effect.Summon);
            state.Opponent.Fighters[0].ElementStatuses.Apply(ElementId.Pyro, owner.Id, "fixture-pyro");
            var before = state.Clone(); var eventStart = state.Events.Count;
            var card = new CardState { Id = "fixture-fischl-ultimate", OwnerFighterId = owner.Id, Kind = CardKind.Ultimate,
                UltimateTier = 0, Category = CardCategory.Ultimate, EffectCategory = CardCategory.Attack,
                TargetScope = owner.Definition.UltimateTargetScope, Rank = 1 };
            if (!useUltimate)
            {
                var skill = owner.Definition.Skills.Single(s => s.Slot == 1);
                card = new CardState { Id = "fixture-fischl-skill", OwnerFighterId = owner.Id, Kind = CardKind.Skill,
                    SkillId = skill.Id, Category = skill.Category, EffectCategory = skill.Category, TargetScope = skill.TargetScope, Rank = 1 };
            }
            state.Player.Hand.Clear(); state.Player.Hand.Add(card);
            Check(BattleEngine.TryResolvePlan(state, new TurnPlan { RequestId = "followup-visual", ExpectedRevision = state.Revision,
                Actions = new List<PlannedAction> { new PlannedAction { CardId = card.Id, TargetFighterId = state.Opponent.Fighters[0].Id } } },
                out var after, out var error), error);
            Check(after.Events.Skip(eventStart).Any(e => e.Kind == BattleEventKind.ElementalReactionTriggered && e.ElementalReaction == ElementalReactionId.Overload),
                "Saved Fischl/Oz attack must cause Overload.");
            var root = new GameObject("Fischl follow-up playback fixture");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
            var views = new Dictionary<string, GameObject>();
            foreach (var fighter in before.Player.Fighters.Concat(before.Opponent.Fighters))
            {
                var view = new GameObject(fighter.Id); view.transform.SetParent(root.transform);
                view.transform.position = new Vector3(0, 0, fighter.Side == TeamSide.Player ? -4 : 4); views.Add(fighter.Id, view);
            }
            var stage = root.AddComponent<BattleStagePresenter>(); stage.Initialize(views, before);
            var presenter = stage.Entities; presenter.Sync(before);
            var controller = root.AddComponent<CoreBattleSceneController>();
            var privateFields = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(CoreBattleSceneController).GetField("_stage", privateFields).SetValue(controller, stage);
            typeof(CoreBattleSceneController).GetField("_snapshot", privateFields).SetValue(controller, after);
            typeof(CoreBattleSceneController).GetField("_displayState", privateFields).SetValue(controller, before);
            var presentEvent = typeof(CoreBattleSceneController).GetMethod("PresentEvent", privateFields);
            IEnumerator Present(BattleEvent fact) => (IEnumerator)presentEvent.Invoke(controller, new object[] { fact });
            void Drain(IEnumerator routine)
            {
                var stack = new Stack<IEnumerator>(); stack.Push(routine); var frames = 0;
                while (stack.Count > 0)
                {
                    var current = stack.Peek(); if (!current.MoveNext()) { stack.Pop(); continue; }
                    if (current.Current is IEnumerator nested) { stack.Push(nested); continue; }
                    presenter.Tick(1f / 60); if (++frames > 600) throw new Exception("Oz follow-up playback did not finish.");
                }
            }
            var start = after.Events.Skip(eventStart).Single(e => e.Kind == BattleEventKind.EntityActionStarted && e.RootActionId.Contains(":followup:"));
            var end = after.Events.Single(e => e.Kind == BattleEventKind.EntityActionEnded && e.RootActionId == start.RootActionId);
            var damage = after.Events.Single(e => e.Kind == BattleEventKind.DamageApplied && e.EffectId == "fighter.pre-release.fischl.passive.oz-electro-reaction");
            Check(damage.EntityId == start.EntityId && damage.EntityId == oz.Id && damage.DamageFamily == DamageFamily.Additional,
                "Passive Additional damage is linked to the existing Oz.");
            var outer = after.Events.Take(after.Events.IndexOf(start)).LastOrDefault(e => e.Kind == BattleEventKind.EntityActionStarted &&
                e.EntityId == oz.Id && !e.RootActionId.Contains(":followup:"));
            if (outer != null) Drain(Present(outer));
            Drain(Present(start)); presenter.Tick(0);
            Check(controller.PresentationPhase == BattlePresentationPhase.ResolvingSummon &&
                presenter.StateOf(oz.Id) == BattleEntityVisualState.Acting && presenter.IsResolving,
                "The normal battle controller routes the follow-up into ResolvingSummon/Acting.");
            Check(root.GetComponentsInChildren<LineRenderer>().Any(b => b.name == "Electro bolt" && b.enabled),
                "Oz's lightning is visible for the saved status.oz ID using its summon.oz presentation profile.");
            Check(root.GetComponentsInChildren<SkinnedMeshRenderer>().Length > 0, "The test uses Oz's authored animated model.");
            var electro = after.Events.SingleOrDefault(e => e.Kind == BattleEventKind.ElementStatusApplied &&
                e.ParentEventId == damage.Id && e.DamageElement == ElementId.Electro);
            Check(electro != null && electro.EntityId == oz.Id, "The passive follow-up emits its own Electro aura event.");
            BattlePlaybackState.Apply(before, electro);
            Check(before.Opponent.FindFighter(electro.TargetId).ElementStatuses.Has(ElementId.Electro),
                "The battle display receives Electro before Oz's follow-up action ends.");
            Drain(Present(end));
            if (outer != null)
            {
                Check(presenter.StateOf(oz.Id) == BattleEntityVisualState.Acting && presenter.IsResolving,
                    "An Oz-triggered reaction finishes its child action without losing the parent attack state.");
                Drain(Present(after.Events.Single(e => e.Kind == BattleEventKind.EntityActionEnded && e.RootActionId == outer.RootActionId)));
            }
            Check(presenter.StateOf(oz.Id) == BattleEntityVisualState.Idle && !presenter.IsResolving, "Oz must finish its follow-up and return to Idle.");
            presenter.Clear(); UnityEngine.Object.DestroyImmediate(root);
            }
            RunCase(false); RunCase(true);
            report = "PASS: " + checks + " saved Fischl Overload/Oz assertions through the normal battle controller (ResolvingSummon -> Acting -> visible lightning + Electro aura -> Idle, including nested Oz attack).";
        }
        catch (Exception error) { report = "FAIL: " + error; exitCode = 1; }
        finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
        System.IO.Directory.CreateDirectory("Artifacts/FischlFollowup");
        System.IO.File.WriteAllText("Artifacts/FischlFollowup/Review.md", report); Debug.Log(report); EditorApplication.Exit(exitCode);
    }

    private static int RunSummonIcons()
    {
        var checks = 0;
        void Check(bool ok, string message) { if (!ok) throw new Exception(message); checks++; }
        List<CombatStatusBadgeData> Details(EffectDefinition effect) => CombatDetailFormatter.ExtractCardDetails(
            new CardState { Kind = CardKind.Ultimate, UltimateTier = 0 }, new FighterState { Definition = new CharacterDefinition {
                UltimateTiers = { new UltimateTierDefinition { Tier = 0, Effect = effect } } } }, null).statuses;
        foreach (var summon in new[] { GenshinSummonKits.CreateOz(), GenshinSummonKits.CreateGuoba() })
        {
            var catalog = Resources.Load<BattleEntityPresentationCatalog>("BattleEntityPresentationCatalog");
            var profile = catalog.Find(summon.PresentationKey);
            var visual = profile.statusVisualData;
            Check(visual != null && visual.Icon != null, summon.NameKey + " profile references authored StatusVisualData artwork.");
            Check(visual.Id == (summon.Id == GenshinSummonKits.OzId ? "status.oz" : "status.guoba"), "Summon uses the existing status visual ID.");
            Check(StatusVisualData.Get(summon.MarkerRecipe.Id, StatusPolarity.Buff) == visual,
                "Buff marker resolves its explicitly assigned neutral summon visual.");
            var summonEffect = new EffectDefinition { Kind = EffectKind.Summon, Summon = summon };
            var badge = Details(summonEffect).Single();
            Check(badge.Name == visual.DisplayName && badge.Icon == visual.Icon && badge.Polarity == StatusPolarity.Buff,
                "Summon card preview shows authored name/icon and retains the marker's combat polarity.");
            var ultimate = new EffectDefinition { Kind = EffectKind.Damage, Sequence = {
                new CardEffectStep { Timing = CardEffectTiming.AfterDamage, Effect = new EffectOperationDefinition {
                    Kind = EffectKind.Summon, Summon = summon } } } };
            Check(Details(ultimate).Single().Icon == visual.Icon, "After-damage Ultimate summon displays the same status icon.");
            var spriteMethod = typeof(CoreFighterHud).GetMethod("ResolveStatusSprite", BindingFlags.Static | BindingFlags.NonPublic);
            Check((Sprite)spriteMethod.Invoke(null, new object[] { summon.MarkerRecipe.Id, StatusPolarity.Buff }) == visual.Icon,
                "Live summon status uses the same authored icon as card preview.");
        }
        return checks;
    }
}
#endif
