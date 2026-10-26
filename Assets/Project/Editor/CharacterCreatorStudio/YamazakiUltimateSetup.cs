#if UNITY_EDITOR
using System;
using System.Linq;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;
using FightingAllstar.Presentation.Content;
using UnityEditor;
using UnityEngine;

namespace FightingAllstar.EditorTools.CharacterCreatorStudio
{
    public static class YamazakiUltimateSetup
    {
        public static object Apply()
        {
            var source = AssetDatabase.LoadAssetAtPath<CharacterObject>(
                "Assets/Project/Data/Character/Pre-Release_Phase/PR_KOF/yamazaki97.asset");
            var kit = CharacterObjectCatalogBuilder.CreateDefinition(source);
            var lowerTiers = SnapshotJson.Serialize(kit.UltimateTiers.Where(t => t.Tier < 5));
            YamazakiUltimate.Upgrade(kit);
            var session = StudioProductionBridge.OpenSource(source);
            try
            {
                if (!StudioDraftRepository.TryRead(session, out var document, out var library, out var error))
                    throw new InvalidOperationException(error);
                YamazakiUltimate.Upgrade(StudioDocumentService.BeginKitEditing(document));
                var compiled = StudioCompiler.Compile(document, library);
                if (!compiled.Success) throw new InvalidOperationException(string.Join("; ", compiled.Diagnostics.Select(d => d.Message)));
                StudioProductionBridge.ValidateNativeRoundtrip(source, compiled.Character, "yamazaki-orochi-blood");
                if (lowerTiers != SnapshotJson.Serialize(kit.UltimateTiers.Where(t => t.Tier < 5)))
                    throw new InvalidOperationException("Lower ultimate tiers changed.");
                Undo.RecordObject(source.Ultimate, "Add LV.5 Orochi Blood");
                source.Ultimate.SetStudioDefinition(kit.UltimateTiers);
                EditorUtility.SetDirty(source.Ultimate);
                AssetDatabase.SaveAssetIfDirty(source.Ultimate);
                AssetDatabase.ImportAsset(AssetDatabase.GetAssetPath(source.Ultimate), ImportAssetOptions.ForceUpdate);
                var saved = CharacterObjectCatalogBuilder.CreateDefinition(source);
                if (lowerTiers != SnapshotJson.Serialize(saved.UltimateTiers.Where(t => t.Tier < 5)))
                    throw new InvalidOperationException("Lower tiers changed on serialization.");
                return new { Success = true, Status = YamazakiUltimate.StatusId, Tier = 5,
                    Timing = "Before Action", Duration = 2, LowerTiersUnchanged = true };
            }
            finally { UnityEngine.Object.DestroyImmediate(session); }
        }
    }
}
#endif
