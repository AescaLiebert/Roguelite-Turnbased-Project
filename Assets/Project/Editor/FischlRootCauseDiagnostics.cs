#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;
using FightingAllstar.Presentation.Combat;
using FightingAllstar.Presentation.Content;
using FightingAllstar.EditorTools.CharacterCreatorStudio;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

// Explicit diagnostic commands; neither command runs automatically during editor updates.
public static class FischlRootCauseDiagnostics
{
    private const string Folder = "Artifacts/FischlRootCause";

    [MenuItem("Fighting Allstar/Diagnostics/Repair and verify Fischl passive")]
    public static void Repair()
    {
        Directory.CreateDirectory(Folder);
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play mode before repairing the saved character.");
        var source = AssetDatabase.LoadAssetAtPath<CharacterObject>("Assets/Project/Data/Character/Pre-Release_Phase/PR_Genshin-Impact/fischl.asset");
        var windows = Resources.FindObjectsOfTypeAll<CharacterCreatorStudioWindow>().Where(w => w.Draft?.SourceCharacter == source).ToArray();
        var draft = windows.FirstOrDefault()?.Draft ?? StudioProductionBridge.OpenSource(source);
        // Use the active buffer so the repair preserves edits currently open in Studio.
        StudioProductionBridge.SaveSource(draft);
        var reopened = StudioProductionBridge.OpenSource(source);
        if (!StudioDraftRepository.TryRead(reopened, out var document, out var library, out var error)) throw new Exception(error);
        var compiled = StudioCompiler.Compile(document, library);
        if (!compiled.Success) throw new Exception(string.Join("\n", compiled.Diagnostics));
        var rule = compiled.Character.Passive.Reactions.Single(r => r.Id == "fighter.pre-release.fischl.passive.oz-electro-reaction");
        var json = SnapshotJson.Serialize(rule);
        if (!json.Contains("\"ActingEntityKey\":\"summon.oz\"") || !json.Contains("\"BypassDefense\":true"))
            throw new Exception("Save/reopen lost the Oz presentation link or defense bypass.");
        StudioProductionBridge.SaveSource(reopened);
        foreach (var window in windows) window.LoadDraft(StudioProductionBridge.OpenSource(source));
        File.WriteAllText(Folder + "/repair-result.json", JsonConvert.SerializeObject(new {
            Result = "PASS: native package saved, reopened, saved again; Oz action link and damage profile retained",
            Passive = CharacterObjectCatalogBuilder.CreateDefinition(source).Passive,
            OpenWindows = windows.Length,
            LabConfigurations = windows.Select(w => w.BuildLabConfiguration())
        }, Formatting.Indented));
        UnityEngine.Object.DestroyImmediate(reopened);
        if (windows.Length == 0) UnityEngine.Object.DestroyImmediate(draft);
    }

    [MenuItem("Fighting Allstar/Diagnostics/Capture Fischl loaded state")]
    public static void Capture()
    {
        Directory.CreateDirectory(Folder);
        var source = AssetDatabase.LoadAssetAtPath<CharacterObject>("Assets/Project/Data/Character/Pre-Release_Phase/PR_Genshin-Impact/fischl.asset");
        var result = new JObject { ["Playing"] = EditorApplication.isPlaying, ["CoreAssembly"] = typeof(BattleEngine).Assembly.Location };
        result["LoadedPassive"] = JToken.Parse(FightingAllstar.Core.Content.SnapshotJson.Serialize(CharacterObjectCatalogBuilder.CreateDefinition(source).Passive));
        result["LoadedAuthoring"] = JToken.Parse(source.StudioAuthoringJson);
        result["SourceDirty"] = EditorUtility.IsDirty(source);
        result["OpenDrafts"] = JArray.FromObject(Resources.FindObjectsOfTypeAll<CharacterCreatorStudioWindow>().Select(w => new {
            Source = w.Draft?.SourceCharacter?.name,
            w.Draft?.ImportedSourceHash,
            w.Draft?.SavedRevision,
            DocumentJson = w.Draft?.DocumentJson,
            Passive = w.Compilation?.Character?.Passive
        }));
        var controllers = Resources.FindObjectsOfTypeAll<CoreBattleSceneController>();
        result["Battles"] = JArray.FromObject(controllers.Select(c => {
            var state = (BattleState)typeof(CoreBattleSceneController).GetField("_snapshot", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(c);
            return new {
                c.PresentationPhase,
                Passive = state?.Player.Fighters.FirstOrDefault(f => f.Definition.Id == "fighter.pre-release.fischl")?.Definition.Passive,
                Entities = state?.Entities,
                Events = state?.Events.Where(e => e.Kind == BattleEventKind.EntityActionStarted || e.Kind == BattleEventKind.EntityActionEnded ||
                    e.Kind == BattleEventKind.ElementalReactionTriggered || e.Kind == BattleEventKind.DamageApplied).TakeLast(60)
            };
        }));
        File.WriteAllText(Folder + "/loaded-state.json", result.ToString(Formatting.Indented));
    }
}
#endif
