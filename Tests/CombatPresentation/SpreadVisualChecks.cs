#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Presentation.Combat;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

[InitializeOnLoad]
public static class SpreadVisualChecks
{
    static SpreadVisualChecks() { EditorApplication.update += Tick; }
    public static void Run() { SessionState.SetBool("SpreadVisualChecks", true); EditorApplication.EnterPlaymode(); }
    private static void Tick()
    {
        if (!SessionState.GetBool("SpreadVisualChecks", false) || !EditorApplication.isPlaying) return;
        SessionState.SetBool("SpreadVisualChecks", false);
        new GameObject("Spread verification").AddComponent<SpreadVisualRunner>();
    }
}

public sealed class SpreadVisualRunner : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private int checks;
    private string output;
    private void Check(bool passed, string message) { checks++; if (!passed) throw new Exception(message); }
    private IEnumerator Start()
    {
        output = Path.GetFullPath("Artifacts/SpreadFinalImpact"); Directory.CreateDirectory(output);
        var routine = Verify();
        while (true)
        {
            object next;
            try { if (!routine.MoveNext()) break; next = routine.Current; }
            catch (Exception error) { File.WriteAllText(Path.Combine(output, "result.txt"), "FAIL: " + error); Debug.LogException(error); EditorApplication.Exit(1); yield break; }
            yield return next;
        }
    }

    private IEnumerator Verify()
    {
        Application.runInBackground = true; QualitySettings.vSyncCount = 0;
        var camera = new GameObject("Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>(); camera.tag = "MainCamera";
        camera.transform.position = new Vector3(0, 4, -12); camera.transform.LookAt(new Vector3(0, 1, 0));
        camera.orthographic = true; camera.orthographicSize = 4.5f; camera.aspect = 1280f / 720;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.035f, .045f, .075f);
        var light = new GameObject("Light", typeof(Light)).GetComponent<Light>(); light.type = LightType.Directional;
        light.transform.rotation = Quaternion.Euler(40, -35, 0);
        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.transform.localScale = Vector3.one * 2;
        var ui = new GameObject("Spread UI"); ui.SetActive(false); var doc = ui.AddComponent<UIDocument>();
        var panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
        panelSettings.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>("Assets/UI Toolkit/UnityThemes/UnityDefaultRuntimeTheme.tss");
        panelSettings.targetTexture = new RenderTexture(1280, 720, 24); doc.panelSettings = panelSettings; ui.SetActive(true);
        var root = doc.rootVisualElement;
        root.style.position = Position.Absolute; root.style.left = root.style.right = root.style.top = root.style.bottom = 0;
        var title = new Label("ONE FINAL IMPACT · DIRECT + ADDITIONAL + SPREAD + OVERLOAD");
        title.style.position = Position.Absolute; title.style.left = 28; title.style.top = 24; title.style.fontSize = 25; title.style.color = Color.white; root.Add(title);

        var effect = new EffectDefinition { Scaling = StatScaling.Fixed, Magnitude = 600, DamageElement = ElementId.Pyro,
            Target = EffectTargetScope.SelectedEnemy, Attack = new DamageAttackDefinition { HitCount = 3, Reaction = HitReaction.KnockUp },
            Spread = new SpreadDefinition { Timing = SpreadTiming.Final, RatioBp = 5000 } };
        effect.Sequence.Add(new CardEffectStep { Timing = CardEffectTiming.AfterAction, Effect = new EffectOperationDefinition {
            Id = "spread.visual.extra", Kind = EffectKind.Damage, Target = EffectTargetScope.SelectedEnemy,
            DamageRecipe = new DamageEffectRecipe { Family = DamageFamily.Additional, Scaling = StatScaling.Fixed,
                FixedAmount = 120, CannotCrit = true, CannotBlock = true } } });
        CharacterDefinition Fighter(string id) => new CharacterDefinition { Id = id, DisplayName = id,
            TraitIds = new List<string> { ElementalRuleSet.GenshinTrait }, BaseStats = new StatBlock { Attack = 100, MaxHealth = 100000 },
            Skills = new List<SkillDefinition> { new SkillDefinition { Id = id + ".skill", Category = CardCategory.Attack,
                TargetScope = EffectTargetScope.SelectedEnemy, Ranks = new List<SkillRankDefinition> { new SkillRankDefinition { Rank = 1, Effect = effect.Clone() } } } } };
        var state = BattleEngine.Create("spread-visual", new[] { Fighter("source") }, null,
            new[] { Fighter("left"), Fighter("center"), Fighter("right") }, null, 21);
        var target = state.Opponent.Fighters[1]; target.ElementStatuses.Apply(ElementId.Electro, "fixture", "electro");
        var card = new CardState { Id = "spread.visual.card", OwnerFighterId = state.Player.Fighters[0].Id,
            SkillId = state.Player.Fighters[0].Definition.Skills[0].Id, Rank = 1, Kind = CardKind.Skill,
            Category = CardCategory.Attack, EffectCategory = CardCategory.Attack, TargetScope = EffectTargetScope.SelectedEnemy };
        state.Player.Hand.Clear(); state.Player.Hand.Add(card);
        var plan = new PlanDraft(state); Check(plan.QueuePlay(card.Id, target.Id, out var error), error);
        Check(BattleEngine.TryResolvePlan(state, plan.BuildPlan("spread-visual"), out var resolved, out error), error);
        var last = resolved.Events.Last(e => e.Kind == BattleEventKind.HitStarted);
        var batch = resolved.Events.Where(e => e.ImpactBatchId == last.Id && e.Kind != BattleEventKind.HitStarted).ToList();
        Check(batch.Any(e => e.DamageOrigin == ElementalDamageOrigin.Spread) && batch.Any(e => e.DamageOrigin == ElementalDamageOrigin.Reaction) &&
            batch.Any(e => e.DamageFamily == DamageFamily.Additional), "Fixture did not produce all final damage categories.");
        var views = new Dictionary<string, GameObject>();
        void View(string id, Vector3 position, Color color)
        {
            var actor = new GameObject(id); actor.transform.position = position;
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule); body.transform.SetParent(actor.transform, false); body.transform.localPosition = Vector3.up;
            var material = new Material(Shader.Find("Standard")); material.color = color; body.GetComponent<Renderer>().sharedMaterial = material;
            views.Add(id, actor);
        }
        View(state.Player.Fighters[0].Id, new Vector3(0, 0, -3), Color.cyan);
        for (var i = 0; i < 3; i++) View(state.Opponent.Fighters[i].Id, new Vector3((i - 1) * 3, 0, 1), Color.red);
        var stage = new GameObject("Stage").AddComponent<BattleStagePresenter>(); stage.Initialize(views);
        var controller = new GameObject("Controller").AddComponent<CoreBattleSceneController>(); controller.enabled = false;
        void Set(string name, object value) => typeof(CoreBattleSceneController).GetField(name, Private).SetValue(controller, value);
        object Call(string name, params object[] args) => typeof(CoreBattleSceneController).GetMethod(name, Private).Invoke(controller, args);
        Set("_snapshot", resolved); Set("_displayState", state.Clone()); Set("_stage", stage); Set("_hitWindow", true);
        var controllerViews = (Dictionary<string, GameObject>)typeof(CoreBattleSceneController).GetField("_fighterViews", Private).GetValue(controller);
        foreach (var pair in views) controllerViews.Add(pair.Key, pair.Value);
        var layer = new VisualElement(); layer.style.position = Position.Absolute; layer.style.left = layer.style.right = layer.style.top = layer.style.bottom = 0;
        root.Add(layer); Set("_effectsLayer", layer);
        yield return null; yield return null;
        var frame = Time.frameCount;
        var feedback = controller.StartCoroutine((IEnumerator)Call("PresentFeedbackBatch", batch));
        var labels = layer.Query<Label>().ToList();
        foreach (var amount in batch.Where(e => e.Kind == BattleEventKind.DamageApplied).Select(e => e.Amount).Distinct())
            Check(labels.Any(label => label.text == GenshinCombatTextStyle.FormatNumber(amount.ToString("N0"))), "Damage number did not spawn at final contact: " + amount);
        Check(labels.Any(label => label.text == GenshinCombatTextStyle.ReactionName(ElementalReactionId.Overload)), "Elemental caption waited instead of joining the damage burst.");
        Check(Time.frameCount == frame, "Damage categories were staggered across frames.");
        Check(stage.transform.Find("Final Spread Burst") != null, "Spread VFX did not start with final numbers.");
        yield return null;
        var poses = (IDictionary)typeof(BattleStagePresenter).GetField("_reactionPoses", Private).GetValue(stage);
        Check(poses.Count == 3, "Final packets must start one concurrent body reaction per affected enemy.");
        FightingAllstar.EditorTools.BattlePreviewCapture.Save(Path.Combine(output, "01-final-impact.png"), doc);
        yield return feedback;
        Check(stage.TargetsReady, "Shared body-reaction recovery never completed.");
        foreach (var actor in state.Opponent.Fighters)
            Check(Vector3.Distance(views[actor.Id].transform.position, new Vector3((actor.FormationSlot - 1) * 3, 0, 1)) < .001f, "Splash actor did not return home.");

        foreach (var mode in new[] { SpreadTiming.Normal, SpreadTiming.Final })
        {
            effect.Spread.Timing = mode;
            var text = CardDescriptionText.Format("", effect);
            Check(text.Contains("spread 50% Pyro damage to surrounding enemies"), "Spread description lost its damage type.");
            Check(!text.Contains("Normal Spread") && !text.Contains("Final Spread") && !text.Contains("each hit") && !text.Contains("excluding"), "Description leaked timing or exclusions.");
        }
        effect.DamageElement = ElementId.None;
        foreach (var family in new[] { DamageFamily.Additional, DamageFamily.True, DamageFamily.DamageOverTime, DamageFamily.Normal })
        {
            effect.Family = family;
            var type = family == DamageFamily.DamageOverTime ? "DOT" : family.ToString().ToLowerInvariant();
            Check(CardDescriptionText.Format("", effect).Contains("spread 50% " + type + " damage to surrounding enemies"), "Spread description omitted " + type);
        }
        controller.StartCoroutine(stage.SpreadBurst(target.Id, true)); yield return null; Call("OnDisable");
        Check(!stage.GetComponentsInChildren<LineRenderer>(true).Any(line => line.gameObject.activeInHierarchy), "Skip/disable left a Spread VFX alive.");
        File.WriteAllText(Path.Combine(output, "result.txt"), "PASS: " + checks + " Unity simultaneous final numbers/caption/VFX, concurrent reactions, recovery, simple descriptions and cleanup checks.");
        EditorApplication.Exit(0);
    }
}
#endif
