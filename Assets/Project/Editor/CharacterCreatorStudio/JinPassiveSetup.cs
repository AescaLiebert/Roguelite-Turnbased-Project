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
    public static class JinPassiveSetup
    {
        public static object Apply()
        {
            var source = AssetDatabase.LoadAssetAtPath<CharacterObject>(
                "Assets/Project/Data/Character/Pre-Release_Phase/PR_Tekken/jin.asset");
            var kit = CharacterObjectCatalogBuilder.CreateDefinition(source);
            var unchanged = new UnityEngine.Object[] { source.Skill1, source.Skill2, source.Ultimate }
                .ToDictionary(AssetDatabase.GetAssetPath, o => File.ReadAllBytes(AssetDatabase.GetAssetPath(o)));
            var session = StudioProductionBridge.OpenSource(source);
            try
            {
                if (!StudioDraftRepository.TryRead(session, out var document, out var library, out var error))
                    throw new InvalidOperationException(error);
                var existing = document.Rules.Single(r => r.Id == JinPassive.GaugeRuleId);
                var remove = new HashSet<string>();
                Action<string> visit = null;
                visit = id => {
                    if (string.IsNullOrEmpty(id) || !remove.Add(id)) return;
                    var action = document.Actions.FirstOrDefault(a => a.Id == id);
                    if (action != null) foreach (var child in action.Children.Concat(action.ElseChildren)) visit(child);
                };
                visit(existing.ActionRootId); visit(existing.ElseActionRootId);
                document.Actions.RemoveAll(a => remove.Contains(a.Id));
                JinPassive.Upgrade(kit);
                var replacement = kit.Passive.Reactions.Single(r => r.Id == JinPassive.GaugeRuleId);
                existing.Trigger = replacement.Trigger; existing.RuntimeVersion = replacement.ExecutionVersion;
                existing.Gate = replacement.Gate.Clone(); existing.Settings = replacement.Clone();
                existing.ConditionRootId = JinPassive.GaugeRuleId + ".highest-gauge-eligible";
                document.Conditions.RemoveAll(c => c.Id == existing.ConditionRootId);
                document.Conditions.Add(new StudioConditionNode { Id = existing.ConditionRootId, Kind = EffectConditionKind.Always });
                existing.ElseActionRootId = null; existing.AmountParameterId = null;
                existing.ActionRootId = JinPassive.GaugeRuleId + ".highest-active-gauge";
                document.Actions.Add(new StudioActionNode { Id = existing.ActionRootId, Kind = StudioActionKind.Command,
                    Command = replacement.Commands.Single().Clone() });
                var editing = StudioDocumentService.BeginKitEditing(document);
                editing.Passive = kit.Passive.Clone(); editing.ReviewNotes = new List<string>(kit.ReviewNotes);
                var compiled = StudioCompiler.Compile(document, library);
                if (!compiled.Success) throw new InvalidOperationException(string.Join("; ", compiled.Diagnostics.Select(d => d.Message)));
                StudioProductionBridge.ValidateNativeRoundtrip(source, compiled.Character, "jin-gauge");
                Undo.RecordObjects(new UnityEngine.Object[] { source, source.PassiveDefinition }, "Implement Jin highest-field gauge");
                source.PassiveDefinition.SetStudioDefinition(compiled.Character.Passive);
                source.SetStudioMetadata(compiled.Character, compiled.Hashes.Bundle);
                var embedded = StudioDocumentService.Clone(document); embedded.AuthoredCharacter = embedded.LegacyCharacter = null;
                source.SetStudioAuthoring(SnapshotJson.Serialize(embedded), SnapshotJson.Serialize(library));
                foreach (var asset in new UnityEngine.Object[] { source.PassiveDefinition, source })
                { EditorUtility.SetDirty(asset); AssetDatabase.SaveAssetIfDirty(asset); }
                foreach (var file in unchanged)
                    if (!File.ReadAllBytes(file.Key).SequenceEqual(file.Value)) throw new InvalidOperationException("Skill/ultimate asset changed: " + file.Key);
                return new { Success = true, Trigger = "Allied turn start", Limit = "Once per battle", OtherFightersLoseGauge = false,
                    SkillsAndUltimateUnchanged = true };
            }
            finally { UnityEngine.Object.DestroyImmediate(session); }
        }
    }
}
#endif
