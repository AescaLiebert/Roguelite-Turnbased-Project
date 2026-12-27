using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace GenerateOfficialMiddle
{
    internal static class Program
    {
        public static void Main(string[] args)
        {
            var root = Path.GetFullPath(args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal)) ?? Directory.GetCurrentDirectory());
            var checkOnly = args.Contains("--check");
            var specs = OfficialMiddleRoster.BuildAll();
            Console.WriteLine($"Building and validating {specs.Count} Official-Middle character packages...");

            var tekkenDir = Path.Combine(root, "Assets", "Project", "Data", "Character", "Official_Phase", "Official_Tekken");
            var tekkenMetaPath = tekkenDir + ".meta";
            var tekkenGuid = UnityAssetWriter.DeterministicGuid("folder:Official_Tekken");

            var allFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(tekkenMetaPath))
                allFiles[tekkenMetaPath] = UnityAssetWriter.RenderFolderMeta(tekkenGuid);

            var newCharGuids = new List<string>();
            foreach (var spec in specs)
            {
                var pkg = UnityAssetWriter.BuildPackage(root, spec);
                newCharGuids.Add(pkg.CharacterGuid);
                foreach (var kv in pkg.Files) allFiles[kv.Key] = kv.Value;
                Console.WriteLine($"  [OK] {spec.Character.CategoryId} {spec.Character.Id} ({spec.Character.DisplayName}) -> Official_Phase/{spec.Folder}/{spec.Slug}.asset (guid {pkg.CharacterGuid})");
            }

            // Update Assets/Resources/CharacterObjectRegistry.asset idempotently
            var registryPath = Path.Combine(root, "Assets", "Resources", "CharacterObjectRegistry.asset");
            var registryText = File.ReadAllText(registryPath);
            var sbReg = new StringBuilder(registryText.TrimEnd('\r', '\n'));
            sbReg.Append('\n');
            var addedCount = 0;
            foreach (var guid in newCharGuids)
            {
                if (!registryText.Contains(guid, StringComparison.OrdinalIgnoreCase))
                {
                    sbReg.Append($"  - {{fileID: 11400000, guid: {guid}, type: 2}}\n");
                    addedCount++;
                }
            }
            if (addedCount > 0) allFiles[registryPath] = sbReg.ToString();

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
                : $"Generation complete: wrote {written} files ({specs.Count} characters, +{addedCount} registry entries).");
            if (checkOnly && written > 0) Environment.ExitCode = 1;
        }
    }
}
