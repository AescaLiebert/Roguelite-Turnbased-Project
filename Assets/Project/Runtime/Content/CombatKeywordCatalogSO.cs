using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace FightingAllstar.Presentation.Combat
{
    /// <summary>
    /// Editable ScriptableObject catalog of global auto-generated combat keywords.
    /// Place at Resources/UI/CombatKeywordCatalog.asset to override built-in defaults
    /// across runtime tooltips, character hub, battle inspector, and Character Creator Studio.
    /// </summary>
    [CreateAssetMenu(fileName = "CombatKeywordCatalog", menuName = "Fighting Allstar/Combat Keyword Catalog")]
    public sealed class CombatKeywordCatalogSO : ScriptableObject
    {
        public const string ResourcePath = "UI/CombatKeywordCatalog";
        public const string DefaultAssetPath = "Assets/Project/Resources/UI/CombatKeywordCatalog.asset";

        [Serializable]
        public sealed class KeywordEntry
        {
            public string name = "";
            [TextArea(2, 5)]
            public string explanation = "";
            public string[] aliases = Array.Empty<string>();
            public bool enabled = true;
        }

        [Tooltip("Editable global keyword definitions used for auto-highlighting and auto keyword explanations.")]
        public List<KeywordEntry> entries = new List<KeywordEntry>();

        private void OnEnable()
        {
            CombatTextCatalog.InvalidateCache();
        }

        private void OnValidate()
        {
            CombatTextCatalog.InvalidateCache();
        }

        [ContextMenu("Seed Missing Default Keywords")]
        public int SeedMissingDefaults()
        {
            if (entries == null) entries = new List<KeywordEntry>();
            var existing = new HashSet<string>(
                entries.Where(e => e != null && !string.IsNullOrWhiteSpace(e.name)).Select(e => e.name.Trim()),
                StringComparer.OrdinalIgnoreCase);
            var added = 0;
            foreach (var term in CombatTextCatalog.DefaultTerms)
            {
                if (!existing.Add(term.Name)) continue;
                entries.Add(new KeywordEntry
                {
                    name = term.Name,
                    explanation = term.Explanation,
                    aliases = term.Aliases != null ? (string[])term.Aliases.Clone() : Array.Empty<string>(),
                    enabled = true
                });
                added++;
            }
            if (added > 0)
            {
#if UNITY_EDITOR
                UnityEditor.EditorUtility.SetDirty(this);
#endif
                CombatTextCatalog.InvalidateCache();
            }
            return added;
        }

        [ContextMenu("Reset All To Built-in Defaults")]
        public void ResetToDefaults()
        {
            entries = CombatTextCatalog.DefaultTerms.Select(term => new KeywordEntry
            {
                name = term.Name,
                explanation = term.Explanation,
                aliases = term.Aliases != null ? (string[])term.Aliases.Clone() : Array.Empty<string>(),
                enabled = true
            }).ToList();
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(this);
#endif
            CombatTextCatalog.InvalidateCache();
        }
    }

#if UNITY_EDITOR
    public sealed class CombatKeywordCatalogAssetPostprocessor : UnityEditor.AssetPostprocessor
    {
        private static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets,
            string[] movedAssets, string[] movedFromAssetPaths)
        {
            if (ContainsKeywordCatalog(importedAssets) || ContainsKeywordCatalog(movedAssets) ||
                ContainsAsset(deletedAssets) || ContainsAsset(movedFromAssetPaths))
            {
                CombatTextCatalog.InvalidateCache();
            }
        }

        private static bool ContainsKeywordCatalog(string[] paths)
        {
            if (paths == null) return false;
            foreach (var path in paths)
                if (UnityEditor.AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(CombatKeywordCatalogSO))
                    return true;
            return false;
        }

        private static bool ContainsAsset(string[] paths)
        {
            if (paths == null) return false;
            foreach (var path in paths)
                if (path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }
    }
#endif
}
