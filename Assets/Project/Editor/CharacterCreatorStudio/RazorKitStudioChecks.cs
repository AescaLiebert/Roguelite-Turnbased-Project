#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;
using FightingAllstar.Presentation.Content;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.EditorTools.CharacterCreatorStudio
{
    public static class RazorKitStudioChecks
    {
        public static object Run()
        {
            var checks = new List<string>();
            Action<bool, string> check = (ok, message) => {
                if (!ok) throw new InvalidOperationException(message);
                checks.Add(message);
            };
            var source = AssetDatabase.LoadAssetAtPath<CharacterObject>(
                "Assets/Project/Data/Character/Pre-Release_Phase/PR_Genshin-Impact/razor.asset");
            var kit = CharacterObjectCatalogBuilder.CreateDefinition(source);
            check(kit.Passive.Reactions.Count == 3 && kit.Passive.Auras.Count == 0, "Native package loads the corrected passive.");
            var session = StudioProductionBridge.OpenSource(source);
            var window = ScriptableObject.CreateInstance<CharacterCreatorStudioWindow>();
            try
            {
                window.ShowUtility(); window.CreateGUI(); window.LoadDraft(session);
                check(window.Compilation.Success, "Reopened Studio package compiles without blockers.");
                StudioProductionBridge.ValidateNativeRoundtrip(source, window.Compilation.Character, "razor-check");
                check(true, "Native serialization preserves the compiled kit.");
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var type = typeof(CharacterCreatorStudioWindow);
                var document = (StudioDocument)type.GetField("_document", flags).GetValue(window);
                check(document.CompatibilityReasons.Count == 0, "No unsupported character rule remains.");
                var panel = new VisualElement(); window.rootVisualElement.Add(panel);
                var status = kit.UltimateTiers[0].Effect.StatusRecipe;
                type.GetMethod("DrawAbilityStatusDefinition", flags).Invoke(window, new object[] { panel, status, "razor-check" });
                for (var depth = 0; depth < 6; depth++) foreach (var fold in panel.Query<Foldout>().ToList()) fold.value = true;
                check(panel.Query<Label>().ToList().Any(l => l.text == "Card Disable Immunity Mask"), "Wolf immunity has an editable Studio field.");
                check(panel.Query<Label>().ToList().Any(l => l.text == "Physical Damage Dealt Bp"), "Physical damage bonus has an editable Studio field.");
                panel.Clear();
                var node = new StudioConditionNode { Kind = EffectConditionKind.TargetHasElementalAura, StringValue = "Electro" };
                type.GetMethod("DrawConditionPredicate", flags).Invoke(window, new object[] { panel, node, null, false });
                check(panel.Query<Label>().ToList().Any(l => l.text == "Elemental aura"), "Electro aura condition exposes its element selector.");
                return new { Success = true, Checks = checks };
            }
            finally
            {
                window.Close(); UnityEngine.Object.DestroyImmediate(window);
                UnityEngine.Object.DestroyImmediate(session);
            }
        }
    }
}
#endif
