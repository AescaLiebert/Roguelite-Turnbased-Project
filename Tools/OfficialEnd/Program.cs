using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace GenerateOfficialEnd
{
    internal static class Program
    {
        public static void Main(string[] args)
        {
            var root = Path.GetFullPath(args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal)) ?? Directory.GetCurrentDirectory());
            var checkOnly = args.Contains("--check");
            var specs = OfficialEndRoster.BuildAll();
            var statusVisuals = OfficialEndRoster.BuildNewStatusVisuals();
            var keywords = OfficialEndRoster.BuildKeywordCatalogEntries();
            Console.WriteLine($"Building and validating {statusVisuals.Count} new StatusVisualData and {specs.Count} Official-End character packages...");

            var allFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            // Create folder .meta for new Official_Phase franchise directories.
            foreach (var newFolder in new[] { "Official_Street-Fighter", "Official_Guilty-Gear", "Official_DOA" })
            {
                var dir = Path.Combine(root, "Assets", "Project", "Data", "Character", "Official_Phase", newFolder);
                var metaPath = dir + ".meta";
                if (!File.Exists(metaPath))
                    allFiles[metaPath] = UnityAssetWriter.RenderFolderMeta(UnityAssetWriter.DeterministicGuid("folder:" + newFolder));
            }

            // Build new StatusVisualData assets and collect their GUIDs for StatusVisualDataCatalog.asset.
            var newVisualGuids = new List<string>();
            foreach (var visual in statusVisuals)
            {
                var (guid, assetPath, assetYaml, metaYaml) = UnityAssetWriter.BuildStatusVisual(root, visual);
                allFiles[assetPath] = assetYaml;
                allFiles[assetPath + ".meta"] = metaYaml;
                newVisualGuids.Add(guid);
                Console.WriteLine($"  [Visual] {visual.Id} -> StatusData/{visual.RelativeAssetPath} (guid {guid})");
            }

            // Register new StatusVisualData in StatusVisualDataCatalog.asset.
            var visualCatalogPath = Path.Combine(root, "Assets", "Resources", "StatusData", "StatusVisualDataCatalog.asset");
            var visualCatalogText = File.ReadAllText(visualCatalogPath);
            var sbVis = new StringBuilder(visualCatalogText.TrimEnd('\r', '\n'));
            sbVis.Append('\n');
            var addedVisuals = 0;
            foreach (var guid in newVisualGuids)
            {
                if (!visualCatalogText.Contains(guid, StringComparison.OrdinalIgnoreCase))
                {
                    sbVis.Append($"  - {{fileID: 11400000, guid: {guid}, type: 2}}\n");
                    addedVisuals++;
                }
            }
            if (addedVisuals > 0) allFiles[visualCatalogPath] = sbVis.ToString();

            // Register new named buffs/debuffs in CombatKeywordCatalog.asset.
            var kwCatalogPath = Path.Combine(root, "Assets", "Project", "Resources", "UI", "CombatKeywordCatalog.asset");
            var kwCatalogText = File.ReadAllText(kwCatalogPath);
            var sbKw = new StringBuilder(kwCatalogText.TrimEnd('\r', '\n'));
            sbKw.Append('\n');
            var addedKeywords = 0;
            foreach (var kw in keywords)
            {
                if (kwCatalogText.Contains($"- name: {kw.Name}", StringComparison.OrdinalIgnoreCase) ||
                    kwCatalogText.Contains($"- name: {UnityAssetWriter.YamlQuote(kw.Name)}", StringComparison.OrdinalIgnoreCase))
                    continue;
                sbKw.Append($"  - name: {UnityAssetWriter.YamlQuote(kw.Name)}\n");
                sbKw.Append($"    explanation: {UnityAssetWriter.YamlQuote(kw.Explanation)}\n");
                if (kw.Aliases == null || kw.Aliases.Length == 0)
                    sbKw.Append("    aliases: []\n");
                else
                {
                    sbKw.Append("    aliases:\n");
                    foreach (var alias in kw.Aliases) sbKw.Append($"    - {UnityAssetWriter.YamlQuote(alias)}\n");
                }
                sbKw.Append("    enabled: 1\n");
                addedKeywords++;
            }
            if (addedKeywords > 0) allFiles[kwCatalogPath] = sbKw.ToString();

            // Build all 15 Studio-owned character packages.
            var newCharGuids = new List<string>();
            foreach (var spec in specs)
            {
                var pkg = UnityAssetWriter.BuildPackage(root, spec);
                newCharGuids.Add(pkg.CharacterGuid);
                foreach (var kv in pkg.Files) allFiles[kv.Key] = kv.Value;
                Console.WriteLine($"  [OK] {spec.Character.CategoryId} {spec.Character.Id} ({spec.Character.DisplayName}) -> Official_Phase/{spec.Folder}/{spec.Slug}.asset (guid {pkg.CharacterGuid})");
            }

            // Register character GUIDs in CharacterObjectRegistry.asset.
            var registryPath = Path.Combine(root, "Assets", "Resources", "CharacterObjectRegistry.asset");
            var registryText = File.ReadAllText(registryPath);
            var sbReg = new StringBuilder(registryText.TrimEnd('\r', '\n'));
            sbReg.Append('\n');
            var addedChars = 0;
            foreach (var guid in newCharGuids)
            {
                if (!registryText.Contains(guid, StringComparison.OrdinalIgnoreCase))
                {
                    sbReg.Append($"  - {{fileID: 11400000, guid: {guid}, type: 2}}\n");
                    addedChars++;
                }
            }
            if (addedChars > 0) allFiles[registryPath] = sbReg.ToString();

            var written = 0;
            foreach (var kv in allFiles)
            {
                var existing = File.Exists(kv.Key) ? File.ReadAllText(kv.Key) : null;
                if (existing == kv.Value) continue;
                written++;
                if (!checkOnly)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(kv.Key)!);
                    File.WriteAllText(kv.Key, kv.Value, new UTF8Encoding(false));
                }
            }

            Console.WriteLine(checkOnly
                ? $"Check complete: {written} files differ out of {allFiles.Count}."
                : $"Generation complete: wrote {written} files ({specs.Count} characters, +{addedChars} registry entries, +{addedVisuals} status visuals, +{addedKeywords} keyword entries).");
            if (checkOnly && written > 0) Environment.ExitCode = 1;
        }
    }
}
