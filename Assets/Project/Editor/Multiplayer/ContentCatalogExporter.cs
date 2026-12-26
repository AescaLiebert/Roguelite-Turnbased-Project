using System;
using System.Collections.Generic;
using System.IO;
using FightingAllstar.Core.Content;
using FightingAllstar.Presentation.Content;
using UnityEditor;
using UnityEngine;

namespace FightingAllstar.EditorTools.Multiplayer
{
    /// <summary>
    /// Exports all runtime-ready CharacterObject ScriptableObjects into Server/FightingAllstar.Server.Api/content-catalog.json
    /// so the Cloud Run server runs 100% identical character stats, skills, ultimates, and passives as the Unity mobile builds.
    /// </summary>
    public static class ContentCatalogExporter
    {
        [Serializable]
        private sealed class ServerCatalogExportDocument
        {
            public string ContentVersion = CharacterObjectCatalogBuilder.DefaultContentVersion;
            public List<CharacterDefinition> Characters = new List<CharacterDefinition>();
        }

        [MenuItem("Tools/Fighting Allstar/Export Server Content Catalog (JSON)")]
        public static void ExportServerContentCatalog()
        {
            var assets = CharacterObjectRegistrySO.LoadAll();
            var doc = new ServerCatalogExportDocument
            {
                ContentVersion = CharacterObjectCatalogBuilder.DefaultContentVersion,
                Characters = new List<CharacterDefinition>()
            };

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var skipped = new List<string>();
            foreach (var asset in assets)
            {
                if (asset == null || !asset.RuntimeReady) continue;
                CharacterDefinition definition;
                try
                {
                    definition = CharacterObjectCatalogBuilder.CreateDefinition(asset);
                }
                catch (Exception ex)
                {
                    skipped.Add($"{asset.DefinitionId ?? asset.name}: {ex.Message}");
                    continue;
                }
                if (definition == null || string.IsNullOrWhiteSpace(definition.Id)) continue;
                if (!seen.Add(definition.Id))
                {
                    skipped.Add($"{definition.Id}: Duplicate DefinitionId skipped ({asset.name}).");
                    continue;
                }
                doc.Characters.Add(definition);
            }

            if (doc.Characters.Count == 0)
            {
                Debug.LogError("Server Content Catalog export aborted: 0 valid runtime-ready fighters found.");
                return;
            }

            var projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var outputPath = Path.Combine(projectRoot, "Server", "FightingAllstar.Server.Api", "content-catalog.json");
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath) ?? projectRoot);
            File.WriteAllText(outputPath, SnapshotJson.Serialize(doc));

            if (skipped.Count > 0)
            {
                Debug.LogWarning($"Exported {doc.Characters.Count} valid fighter(s) to {outputPath}, skipped {skipped.Count} incomplete asset(s):\n- " +
                                 string.Join("\n- ", skipped));
            }
            else
            {
                Debug.Log($"Exported {doc.Characters.Count} runtime-ready fighter(s) to {outputPath}");
            }
        }
    }
}
