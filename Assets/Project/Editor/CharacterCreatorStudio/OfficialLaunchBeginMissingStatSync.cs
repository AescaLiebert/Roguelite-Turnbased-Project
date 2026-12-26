#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;
using FightingAllstar.Presentation.Content;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FightingAllstar.EditorTools.CharacterCreatorStudio
{
    /// <summary>Copies only missing primary stats from Official Launch/Begin native assets into Studio metadata.</summary>
    public static class OfficialLaunchBeginMissingStatSync
    {
        private const string MenuPath = "Fighting Allstar/Character Creator/Sync Missing Official Launch and Begin Stats";
        private static readonly StatId[] PrimaryStats = { StatId.Attack, StatId.Defense, StatId.MaxHealth, StatId.CombatClass };

        private sealed class UpdatePlan
        {
            public CharacterObject Source;
            public CharacterDefinition Metadata;
            public string BundleHash;
            public readonly List<string> Fields = new List<string>();
        }

        private sealed class SecondaryStatRule
        {
            public readonly StatId Stat;
            public readonly Func<CharacterSecondaryStats, float> Read;
            public readonly Action<CharacterSecondaryStats, float> Write;
            public readonly StatId? SampleFrom;

            public SecondaryStatRule(StatId stat, Func<CharacterSecondaryStats, float> read,
                Action<CharacterSecondaryStats, float> write, StatId? sampleFrom = null)
            {
                Stat = stat;
                Read = read;
                Write = write;
                SampleFrom = sampleFrom;
            }
        }

        private sealed class SecondaryUpdatePlan
        {
            public CharacterObject Source;
            public CharacterDefinition Metadata;
            public string BundleHash;
            public readonly Dictionary<SecondaryStatRule, float> Values = new Dictionary<SecondaryStatRule, float>();
        }

        private static readonly SecondaryStatRule[] SecondaryStatRules =
        {
            new SecondaryStatRule(StatId.Pierce, stats => stats.PierceRate, (stats, value) => stats.PierceRate = value),
            new SecondaryStatRule(StatId.Resistance, stats => stats.Resistance, (stats, value) => stats.Resistance = value),
            new SecondaryStatRule(StatId.Regeneration, stats => stats.Regenerate, (stats, value) => stats.Regenerate = value),
            new SecondaryStatRule(StatId.CritChance, stats => stats.CritChance, (stats, value) => stats.CritChance = value),
            new SecondaryStatRule(StatId.CritDamage, stats => stats.CritDmg, (stats, value) => stats.CritDmg = value),
            new SecondaryStatRule(StatId.CritResistance, stats => stats.CritResistance, (stats, value) => stats.CritResistance = value),
            new SecondaryStatRule(StatId.CritDefense, stats => stats.CritDefense, (stats, value) => stats.CritDefense = value),
            new SecondaryStatRule(StatId.Recovery, stats => stats.RecoveryRate, (stats, value) => stats.RecoveryRate = value),
            new SecondaryStatRule(StatId.BlockChance, stats => stats.BlockChance, (stats, value) => stats.BlockChance = value),
            new SecondaryStatRule(StatId.BlockPower, stats => stats.BlockPower, (stats, value) => stats.BlockPower = value),
            new SecondaryStatRule(StatId.LifeSteal, stats => stats.LifeSteal, (stats, value) => stats.LifeSteal = value),
            new SecondaryStatRule(StatId.Evade, stats => stats.EvadeRate, (stats, value) => stats.EvadeRate = value, StatId.BlockChance),
            new SecondaryStatRule(StatId.Perception, stats => stats.PerceptionRate, (stats, value) => stats.PerceptionRate = value),
            new SecondaryStatRule(StatId.Control, stats => stats.ControlRate, (stats, value) => stats.ControlRate = value),
            new SecondaryStatRule(StatId.Avoidance, stats => stats.AvoidanceRate, (stats, value) => stats.AvoidanceRate = value)
        };

        [MenuItem(MenuPath)]
        private static void SyncMissingStats()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            {
                EditorUtility.DisplayDialog("Official character stats", "Return to Edit Mode and wait for compilation before syncing stats.", "OK");
                return;
            }

            var targets = CharacterObjectRegistrySO.LoadAll()
                .Where(character => character != null &&
                    character.MainPhase == CharacterMainPhase.OfficialRelease &&
                    (character.SubPhase == CharacterSubPhase.Launch || character.SubPhase == CharacterSubPhase.Begin))
                .OrderBy(character => character.FighterName, StringComparer.Ordinal)
                .ToArray();

            var plans = new List<UpdatePlan>();
            var failures = new List<string>();
            foreach (var source in targets)
            {
                try
                {
                    if (!source.StudioOwned)
                        throw new InvalidOperationException("Studio metadata is missing.");

                    var metadata = source.CreateStudioMetadata();
                    if (metadata.BaseStats == null) metadata.BaseStats = new StatBlock();
                    var nativeStats = CharacterObjectCatalogBuilder.ReadNativeBaseStats(source);
                    var missing = PrimaryStats
                        .Where(stat => metadata.BaseStats.Get(stat) == 0 && nativeStats.Get(stat) > 0)
                        .ToArray();
                    if (missing.Length == 0) continue;

                    var session = StudioProductionBridge.OpenSource(source);
                    try
                    {
                        if (!StudioDraftRepository.TryRead(session, out var document, out var library, out var error))
                            throw new InvalidOperationException(error);

                        var stats = StudioDocumentService.BeginKitEditing(document).BaseStats;
                        foreach (var stat in missing) stats.Set(stat, nativeStats.Get(stat));

                        var compiled = StudioCompiler.Compile(document, library);
                        if (!compiled.Success)
                        {
                            var diagnostic = compiled.Diagnostics.FirstOrDefault();
                            throw new InvalidOperationException(diagnostic == null ? "Studio compile failed." : diagnostic.ToString());
                        }

                        metadata.BaseStats = compiled.Character.BaseStats.Clone();
                        var plan = new UpdatePlan
                        {
                            Source = source,
                            Metadata = metadata,
                            BundleHash = compiled.Hashes.Bundle
                        };
                        plan.Fields.AddRange(missing.Select(StatLabel));
                        plans.Add(plan);
                    }
                    finally
                    {
                        if (session != null) Object.DestroyImmediate(session);
                    }
                }
                catch (Exception exception)
                {
                    failures.Add(source.FighterName + ": " + exception.Message);
                }
            }

            if (failures.Count > 0)
            {
                var details = string.Join("\n", failures);
                Debug.LogError("Official Launch/Begin stat sync stopped without saving.\n" + details);
                EditorUtility.DisplayDialog("Official character stats", "No assets were changed because some characters could not be compiled:\n\n" + details, "OK");
                return;
            }

            if (plans.Count == 0)
            {
                EditorUtility.DisplayDialog("Official character stats", "All Official Launch/Begin primary stats are already populated.", "OK");
                return;
            }

            Undo.IncrementCurrentGroup();
            var undoGroup = Undo.GetCurrentGroup();
            const string action = "Populate missing Official Launch/Begin stats";
            Undo.SetCurrentGroupName(action);
            Undo.RegisterCompleteObjectUndo(plans.Select(plan => (Object)plan.Source).ToArray(), action);
            foreach (var plan in plans)
            {
                plan.Source.SetStudioMetadata(plan.Metadata, plan.BundleHash);
                EditorUtility.SetDirty(plan.Source);
                AssetDatabase.SaveAssetIfDirty(plan.Source);
            }
            Undo.CollapseUndoOperations(undoGroup);

            var report = string.Join("\n", plans.Select(plan => plan.Source.FighterName + ": " + string.Join(", ", plan.Fields)));
            Debug.Log("Populated missing Studio primary stats for " + plans.Count + " Official Launch/Begin characters.\n" + report);
            EditorUtility.DisplayDialog("Official character stats", "Populated missing stats for " + plans.Count + " character(s).\n\n" + report + "\n\nReopen the character in Studio Edit to refresh its view.", "OK");
        }

        [MenuItem("Fighting Allstar/Character Creator/Randomize Missing Official Launch and Begin Substats")]
        private static void RandomizeMissingSubstats()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            {
                EditorUtility.DisplayDialog("Official character substats", "Return to Edit Mode and wait for compilation before randomizing substats.", "OK");
                return;
            }

            var allCharacters = CharacterObjectRegistrySO.LoadAll().Where(character => character != null).ToArray();
            var targets = allCharacters
                .Where(character => character.MainPhase == CharacterMainPhase.OfficialRelease &&
                    (character.SubPhase == CharacterSubPhase.Launch || character.SubPhase == CharacterSubPhase.Begin))
                .OrderBy(character => character.FighterName, StringComparer.Ordinal)
                .ToArray();
            var samplePools = BuildSamplePools(allCharacters);
            var plans = new List<SecondaryUpdatePlan>();
            var failures = new List<string>();

            foreach (var source in targets)
            {
                try
                {
                    if (!source.StudioOwned) throw new InvalidOperationException("Studio metadata is missing.");
                    var metadata = source.CreateStudioMetadata();
                    if (metadata.BaseStats == null) metadata.BaseStats = new StatBlock();
                    var native = source.SecondaryStats ?? NewSecondaryStats();
                    var missing = SecondaryStatRules.Where(rule => rule.Read(native) == 0f).ToArray();
                    if (missing.Length == 0) continue;

                    var changes = new Dictionary<SecondaryStatRule, float>();
                    foreach (var rule in missing)
                    {
                        if (!samplePools.TryGetValue(rule.Stat, out var samples) || samples.Length == 0)
                            throw new InvalidOperationException("No existing project values are available for " + rule.Stat + ".");
                        var value = samples[new System.Random(StableSeed(source.DefinitionId, rule.Stat)).Next(samples.Length)];
                        changes.Add(rule, value);
                    }

                    var session = StudioProductionBridge.OpenSource(source);
                    try
                    {
                        if (!StudioDraftRepository.TryRead(session, out var document, out var library, out var error))
                            throw new InvalidOperationException(error);
                        var stats = StudioDocumentService.BeginKitEditing(document).BaseStats;
                        foreach (var change in changes)
                            stats.Set(change.Key.Stat, Mathf.RoundToInt(change.Value * 100f));

                        var compiled = StudioCompiler.Compile(document, library);
                        if (!compiled.Success)
                        {
                            var diagnostic = compiled.Diagnostics.FirstOrDefault();
                            throw new InvalidOperationException(diagnostic == null ? "Studio compile failed." : diagnostic.ToString());
                        }

                        metadata.BaseStats = compiled.Character.BaseStats.Clone();
                        var plan = new SecondaryUpdatePlan
                        {
                            Source = source,
                            Metadata = metadata,
                            BundleHash = compiled.Hashes.Bundle
                        };
                        foreach (var change in changes) plan.Values.Add(change.Key, change.Value);
                        plans.Add(plan);
                    }
                    finally
                    {
                        if (session != null) Object.DestroyImmediate(session);
                    }
                }
                catch (Exception exception)
                {
                    failures.Add(source.FighterName + ": " + exception.Message);
                }
            }

            if (failures.Count > 0)
            {
                var details = string.Join("\n", failures);
                Debug.LogError("Official Launch/Begin substat randomization stopped without saving.\n" + details);
                EditorUtility.DisplayDialog("Official character substats", "No assets were changed because some characters could not be compiled:\n\n" + details, "OK");
                return;
            }

            if (plans.Count == 0)
            {
                EditorUtility.DisplayDialog("Official character substats", "All Official Launch/Begin substats are already populated.", "OK");
                return;
            }

            Undo.IncrementCurrentGroup();
            var undoGroup = Undo.GetCurrentGroup();
            const string action = "Randomize missing Official Launch/Begin substats";
            Undo.SetCurrentGroupName(action);
            Undo.RegisterCompleteObjectUndo(plans.Select(plan => (Object)plan.Source).ToArray(), action);
            foreach (var plan in plans)
            {
                if (plan.Source.SecondaryStats == null) plan.Source.SecondaryStats = NewSecondaryStats();
                foreach (var change in plan.Values) change.Key.Write(plan.Source.SecondaryStats, change.Value);
                plan.Source.SetStudioMetadata(plan.Metadata, plan.BundleHash);
                EditorUtility.SetDirty(plan.Source);
                AssetDatabase.SaveAssetIfDirty(plan.Source);
            }
            Undo.CollapseUndoOperations(undoGroup);

            var activeRefresh = plans.Select(RefreshOpenStudioSession).FirstOrDefault(message => !string.IsNullOrEmpty(message));

            var valueCount = plans.Sum(plan => plan.Values.Count);
            var report = string.Join("\n", plans.Select(plan => plan.Source.FighterName + ": " +
                string.Join(", ", plan.Values.Select(change => StatLabel(change.Key.Stat) + " " + change.Value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)))));
            Debug.Log("Randomized " + valueCount + " missing Studio secondary stats for " + plans.Count + " Official Launch/Begin characters.\n" + report);
            EditorUtility.DisplayDialog("Official character substats", "Randomized " + valueCount + " missing substat values across " + plans.Count + " character(s).\n\n" + report +
                (string.IsNullOrEmpty(activeRefresh) ? "\n\nReopen the character in Studio Edit to refresh its view." : "\n\n" + activeRefresh), "OK");
        }

        private static string RefreshOpenStudioSession(SecondaryUpdatePlan plan)
        {
            var window = Resources.FindObjectsOfTypeAll<CharacterCreatorStudioWindow>()
                .FirstOrDefault(candidate => candidate != null && candidate.Draft != null && candidate.Draft.IsDirectSession &&
                    candidate.Draft.SourceCharacter == plan.Source);
            if (window == null) return null;

            var session = window.Draft;
            var hadUnsavedChanges = StudioDraftRepository.Revision(session.DocumentJson, session.LibraryJson) != session.SavedRevision;
            if (!StudioDraftRepository.TryRead(session, out var document, out var library, out var error))
                return "Stats were saved, but the open Studio draft could not be refreshed: " + error;

            var stats = StudioDocumentService.BeginKitEditing(document).BaseStats;
            foreach (var change in plan.Values)
                stats.Set(change.Key.Stat, Mathf.RoundToInt(change.Value * 100f));
            var compiled = StudioCompiler.Compile(document, library);
            if (!compiled.Success)
                return "Stats were saved, but the open Studio draft could not be refreshed: " +
                    (compiled.Diagnostics.FirstOrDefault()?.ToString() ?? "Studio compile failed.");

            session.DocumentJson = SnapshotJson.Serialize(document);
            session.LibraryJson = SnapshotJson.Serialize(library);
            session.ImportedSourceHash = StudioProductionBridge.SourceFingerprint(plan.Source);
            if (!hadUnsavedChanges)
                session.SavedRevision = StudioDraftRepository.Revision(session.DocumentJson, session.LibraryJson);
            window.LoadDraft(session);
            return hadUnsavedChanges
                ? "The open Studio view was refreshed and its unsaved edits were preserved."
                : "The open Studio view was refreshed.";
        }

        private static Dictionary<StatId, float[]> BuildSamplePools(CharacterObject[] characters)
        {
            var pools = new Dictionary<StatId, float[]>();
            foreach (var rule in SecondaryStatRules)
            {
                pools[rule.Stat] = characters
                    .Where(character => character.SecondaryStats != null)
                    .Select(character => rule.Read(character.SecondaryStats))
                    .Where(value => value > 0f)
                    .Distinct()
                    .OrderBy(value => value)
                    .ToArray();
            }

            foreach (var rule in SecondaryStatRules)
            {
                if (pools[rule.Stat].Length == 0 && rule.SampleFrom.HasValue && pools.TryGetValue(rule.SampleFrom.Value, out var fallback))
                    pools[rule.Stat] = fallback;
            }
            return pools;
        }

        private static CharacterSecondaryStats NewSecondaryStats()
        {
            return new CharacterSecondaryStats
            {
                RecoveryRate = 100f,
                AvoidanceRate = 100f,
                ControlRate = 100f,
                PerceptionRate = 100f
            };
        }

        private static int StableSeed(string characterId, StatId stat)
        {
            unchecked
            {
                uint hash = 2166136261;
                var input = (characterId ?? string.Empty) + "|" + stat;
                foreach (var character in input) hash = (hash ^ character) * 16777619;
                return (int)(hash & 0x7fffffff);
            }
        }

        private static string StatLabel(StatId stat)
        {
            switch (stat)
            {
                case StatId.Attack: return "Attack";
                case StatId.Defense: return "Defense";
                case StatId.MaxHealth: return "Health";
                case StatId.CombatClass: return "Base CC";
                default: return stat.ToString();
            }
        }
    }
}
#endif
