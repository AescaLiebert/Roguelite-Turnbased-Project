#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.EditorTools.CharacterCreatorStudio
{
    public static class GeoKitStudioChecks
    {
        [InitializeOnLoadMethod]
        private static void RunRequestedChecks()
        {
            const string request = "Library/GeoKitStudioChecks.request";
            if (!File.Exists(request)) return;
            EditorApplication.delayCall += () => {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                File.Delete(request);
                try { Run(); }
                catch (Exception error)
                {
                    Directory.CreateDirectory("Artifacts/GeoKits");
                    File.WriteAllText("Artifacts/GeoKits/studio-ui-evidence.json", SnapshotJson.Serialize(new { Success = false, Error = error.ToString() }));
                    Debug.LogException(error);
                }
            };
        }
        public static void RunBatch()
        {
            try { Run(); EditorApplication.Exit(0); }
            catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
        }

        public static object Run()
        {
            var checks = new List<string>();
            Action<bool, string> check = (ok, text) => { if (!ok) throw new InvalidOperationException(text); checks.Add(text); };
            var type = typeof(CharacterCreatorStudioWindow);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var preferenceKey = "FightingAllstar.CharacterStudio." + StudioDraftRepository.Revision(Application.dataPath, "");
            var preferences = new[] { ".character", ".draft", ".page", ".locale" }.ToDictionary(s => preferenceKey + s, s => EditorPrefs.GetString(preferenceKey + s, ""));
            foreach (var slug in new[] { "ningguang", "noelle" })
            {
                var source = AssetDatabase.LoadAssetAtPath<CharacterObject>("Assets/Project/Data/Character/Pre-Release_Phase/PR_Genshin-Impact/" + slug + ".asset");
                check(source != null, slug + " native source is available.");
                var originals = new UnityEngine.Object[] { source, source.Skill1, source.Skill2, source.Ultimate, source.PassiveDefinition }
                    .ToDictionary(AssetDatabase.GetAssetPath, o => File.ReadAllBytes(AssetDatabase.GetAssetPath(o)));
                var session = StudioProductionBridge.OpenSource(source);
                CharacterCreatorStudioWindow window = null;
                try
                {
                    window = ScriptableObject.CreateInstance<CharacterCreatorStudioWindow>(); window.ShowUtility(); window.CreateGUI(); window.LoadDraft(session);
                    check(window.rootVisualElement.panel != null, slug + " controls use an attached Unity panel.");
                    var kit = (CharacterDefinition)type.GetMethod("EditableKit", flags).Invoke(window, null);
                    var document = (StudioDocument)type.GetField("_document", flags).GetValue(window);
                    var commands = document.Actions.Select(a => a.Command).Where(c => c != null)
                        .Concat(kit.Passive.Reactions.SelectMany(Commands)).ToList();
                    var panel = new VisualElement(); window.rootVisualElement.Add(panel);
                    Action expand = () => { for (var depth = 0; depth < 6; depth++) foreach (var fold in panel.Query<Foldout>().ToList()) fold.value = true; };
                    Action<PassiveCommandDefinition> operation = command => {
                        panel.Clear(); type.GetMethod("DrawOperation", flags).Invoke(window, new object[] { panel,
                            new StudioActionNode { Id = "geo-ui-check", Kind = StudioActionKind.Command, Command = command }, true, false }); expand(); };
                    Action<EffectOperationDefinition, bool> ability = (effect, primary) => {
                        panel.Clear(); type.GetMethod("DrawAbilityOperation", flags).Invoke(window, new object[] { panel, effect, "geo-ui-check", primary }); expand(); };
                    if (slug == "ningguang")
                    {
                        var rule = document.Rules.Single(r => r.Id == kit.Id + ".passive.star-jade");
                        check(rule.Settings.DamageTiming == PassiveDamageTiming.AfterAction &&
                            rule.Settings.LimitScope == PassiveLimitScope.RootActionTarget && rule.Settings.MaximumActivations == 1,
                            "Native Studio reopens Star Jade as after-action, once per enemy target.");
                        var summon = commands.Single(c => c.Effect?.Kind == CardEffectOperationKind.Summon);
                        operation(summon);
                        check(panel.Query<EnumField>().ToList().Any(f => f.label == "Category") && panel.Query<Toggle>().ToList().Any(f => f.label == "Capacity Is Shield"),
                            "Jade Screen exposes construct category and shield capacity.");
                        check(panel.Query<IntegerField>().ToList().Any(f => f.label == "Capacity Coefficient Bp" && f.value == 2000), "Jade Screen absorption formula is visible.");
                        var capacity = panel.Query<IntegerField>().ToList().Single(f => f.label == "Capacity Coefficient Bp");
                        capacity.value = 2100; check(window.Compilation.Success && summon.Effect.Summon.CapacityCoefficientBp == 2100, "Construct capacity widget changes compilable authoring data."); capacity.value = 2000;
                        var star = commands.Single(c => c.Effect?.Status?.InlineRecipe?.Id == GenshinSummonKits.StarJadeRecipeId);
                        operation(star);
                        check(panel.Query<IntegerField>().ToList().Any(f => f.label == "Damage Dealt Bp" && f.value == 300), "Passive Star Jade exposes its 3% Geo modifier.");
                        var damage = kit.Skills.Single(s => s.Slot == 2).Ranks[0].Effect;
                        ability(damage, true);
                        check(panel.Query<FloatField>().ToList().Any(f => f.label == "Added damage per stack (%)" && f.value == 30), "Skill 2 exposes 30% per-stack damage.");
                        var consume = panel.Query<Toggle>().ToList().Single(f => f.label == "Consume all source stacks after action");
                        consume.value = false; check(window.Compilation.Success && !damage.ConsumeSourceStacks, "Stack consumption widget changes compilable data."); consume.value = true;
                    }
                    else
                    {
                        var healRule = StudioPassiveView.Mechanics(document).Single(m => m.Id == kit.Id + ".shielded-healing");
                        check(healRule.Kind == "Event rule" && healRule.State == "Supported", "Noelle shield healing is editable, not a compatibility declaration.");
                        var heal = commands.Single(c => c.Effect?.Id == kit.Id + ".shielded-healing.team");
                        operation(heal);
                        var damageShare = panel.Query<FloatField>().ToList().Single(f => f.label == "Damage dealt healed (%)");
                        var defenseShare = panel.Query<FloatField>().ToList().Single(f => f.label == "Added source stat (%)");
                        check(damageShare.value == 10 && defenseShare.value == 25, "Shield healing exposes 10% damage dealt and 25% source DEF.");
                        damageShare.value = 12; defenseShare.value = 30;
                        check(window.Compilation.Success && heal.ScalingCoefficientBp == 1200 && heal.Effect.Value.AdditiveSourceStatCoefficientBp == 3000,
                            "Both shield-healing widgets change compilable executable data.");
                        damageShare.value = 10; defenseShare.value = 25;
                        var emergency = commands.Single(c => c.Effect?.Status?.InlineRecipe?.Id.EndsWith("passive-team-barrier") == true);
                        operation(emergency);
                        check(panel.Query<IntegerField>().ToList().Any(f => f.label == "Barrier Coefficient Bp" && f.value == 30000), "Emergency passive exposes its 300% DEF barrier.");
                        var stance = kit.Skills.Single(s => s.Slot == 2).Ranks[0].Effect;
                        ability(stance, true);
                        check(panel.Query<EnumField>().ToList().Any(f => f.label == "Recipients" && (EffectTargetScope)f.value == EffectTargetScope.AllAllies), "Stance child shields expose all-ally recipients.");
                        check(panel.Query<IntegerField>().ToList().Any(f => f.label == "Barrier Coefficient Bp" && f.value == 60000), "Stance child shield formula is editable.");
                        var entry = stance.Sequence.Single(s => s.Effect?.Id.Contains("skill2-entry-geo") == true).Effect;
                        ability(entry, false);
                        check(panel.Query<EnumField>().ToList().Any(f => f.label == "Damage element" && (ElementId)f.value == ElementId.Geo), "Stance entry exposes its Geo element.");
                        check(panel.Query<IntegerField>().ToList().Any(f => f.label == "Damage coefficient (bp)" && f.value == 10000), "Stance entry exposes its rank-one 100% DEF coefficient.");
                        var value = panel.Query<IntegerField>().ToList().Single(f => f.label == "Damage coefficient (bp)");
                        value.value = 11000; check(window.Compilation.Success && entry.DamageRecipe.CoefficientBp == 11000, "Stance entry damage widget changes compilable data."); value.value = 10000;
                        var ult = kit.UltimateTiers[0].Effect.Sequence.Single(s => s.Effect?.StatusRecipe?.Id.EndsWith("ultimate-execution-girl") == true).Effect;
                        ability(ult, false);
                        check(panel.Query<EnumField>().ToList().Any(f => f.label == "Infuse owned damage with" && (ElementId)f.value == ElementId.Geo), "Execution Girl exposes Geo infusion.");
                        check(panel.Query<FloatField>().ToList().Any(f => f.label == "Added source stat (%)" && f.value == 100), "Execution Girl exposes its 100% DEF-to-ATK modifier.");
                    }
                    check(window.Compilation.Success, slug + " remains compilable after actual widget callbacks.");
                }
                finally
                {
                    if (window != null) window.Close();
                    UnityEngine.Object.DestroyImmediate(session);
                    foreach (var preference in preferences) EditorPrefs.SetString(preference.Key, preference.Value);
                }
                check(originals.All(p => File.ReadAllBytes(p.Key).SequenceEqual(p.Value)), slug + " verification leaves all five native files unchanged.");
            }
            var evidence = new { Success = true, Checks = checks.Count, Results = checks };
            Directory.CreateDirectory("Artifacts/GeoKits");
            File.WriteAllText("Artifacts/GeoKits/studio-ui-evidence.json", SnapshotJson.Serialize(evidence));
            Debug.Log("PASS: " + checks.Count + " Geo Studio checks.");
            return evidence;
        }

        private static IEnumerable<PassiveCommandDefinition> Commands(PassiveReactionDefinition rule) =>
            rule.Commands.Concat(rule.ElseCommands).Concat(Commands(rule.Actions));
        private static IEnumerable<PassiveCommandDefinition> Commands(IEnumerable<PassiveActionDefinition> actions)
        {
            foreach (var action in actions)
            {
                foreach (var command in action.Commands) yield return command;
                foreach (var command in Commands(action.Children)) yield return command;
                foreach (var command in Commands(action.ElseChildren)) yield return command;
            }
        }
    }
}
#endif
