#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;
using FightingAllstar.Presentation.Content;
using UnityEditor;
using UnityEngine;

namespace FightingAllstar.EditorTools.CharacterCreatorStudio
{
    public static class HeihachiPassiveSetup
    {
        public static object Apply()
        {
            var source = AssetDatabase.LoadAssetAtPath<CharacterObject>(
                "Assets/Project/Data/Character/Pre-Release_Phase/PR_Tekken/heihachi-mishima.asset");
            var kit = CharacterObjectCatalogBuilder.CreateDefinition(source);
            var oldRules = new HashSet<string>(kit.Passive.Reactions.Select(r => r.Id));
            var unchanged = new UnityEngine.Object[] { source.Skill1, source.Skill2, source.Ultimate }
                .ToDictionary(AssetDatabase.GetAssetPath, o => File.ReadAllBytes(AssetDatabase.GetAssetPath(o)));
            var session = StudioProductionBridge.OpenSource(source);
            try
            {
                if (!StudioDraftRepository.TryRead(session, out var document, out var library, out var error))
                    throw new InvalidOperationException(error);
                var actions = new HashSet<string>(); var conditions = new HashSet<string>();
                Action<string> condition = null; Action<string> action = null;
                condition = id => {
                    if (string.IsNullOrEmpty(id) || !conditions.Add(id)) return;
                    var node = document.Conditions.FirstOrDefault(c => c.Id == id);
                    if (node != null) foreach (var child in node.Children) condition(child);
                };
                action = id => {
                    if (string.IsNullOrEmpty(id) || !actions.Add(id)) return;
                    var node = document.Actions.FirstOrDefault(a => a.Id == id);
                    if (node == null) return;
                    condition(node.ConditionRootId);
                    foreach (var child in node.Children.Concat(node.ElseChildren)) action(child);
                };
                foreach (var rule in document.Rules.Where(r => string.IsNullOrEmpty(r.StatusId)))
                { oldRules.Add(rule.Id); condition(rule.ConditionRootId); action(rule.ActionRootId); action(rule.ElseActionRootId); }
                document.Rules.RemoveAll(r => oldRules.Contains(r.Id) && string.IsNullOrEmpty(r.StatusId));
                document.Actions.RemoveAll(a => actions.Contains(a.Id));
                document.Conditions.RemoveAll(c => conditions.Contains(c.Id));
                document.ReplacedNativeReactionIds.RemoveAll(oldRules.Contains);
                document.NativeReactionOrder.RemoveAll(oldRules.Contains);
                foreach (var id in oldRules) document.CompatibilityReasons.Remove(id);
                HeihachiPassive.Upgrade(kit);
                var editing = StudioDocumentService.BeginKitEditing(document);
                editing.Passive = kit.Passive.Clone(); editing.ReviewNotes = new List<string>(kit.ReviewNotes);
                document.LegacyCharacter.Passive = kit.Passive.Clone();
                StudioPassiveEditing.ImportReactions(document, library);
                var compiled = StudioCompiler.Compile(document, library);
                if (!compiled.Success) throw new InvalidOperationException(string.Join("; ", compiled.Diagnostics.Select(d => d.Message)));
                StudioProductionBridge.ValidateNativeRoundtrip(source, compiled.Character, "heihachi-mishima-passive");
                Undo.RecordObjects(new UnityEngine.Object[] { source, source.PassiveDefinition }, "Implement Heihachi passive");
                source.PassiveDefinition.SetStudioDefinition(compiled.Character.Passive);
                source.SetStudioMetadata(compiled.Character, compiled.Hashes.Bundle);
                var embedded = StudioDocumentService.Clone(document);
                embedded.AuthoredCharacter = embedded.LegacyCharacter = null;
                source.SetStudioAuthoring(SnapshotJson.Serialize(embedded), SnapshotJson.Serialize(library));
                foreach (var asset in new UnityEngine.Object[] { source.PassiveDefinition, source })
                { EditorUtility.SetDirty(asset); AssetDatabase.SaveAssetIfDirty(asset); }
                foreach (var file in unchanged)
                    if (!File.ReadAllBytes(file.Key).SequenceEqual(file.Value)) throw new InvalidOperationException("Skill/ultimate asset changed: " + file.Key);
                return new { Success = true, Auras = compiled.Character.Passive.Auras.Count,
                    Reactions = compiled.Character.Passive.Reactions.Count, SkillsAndUltimateUnchanged = true };
            }
            finally { UnityEngine.Object.DestroyImmediate(session); }
        }
    }
}
#endif
