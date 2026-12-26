#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;
using FightingAllstar.Presentation.Content;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FightingAllstar.EditorTools.CharacterCreatorStudio
{
    public static partial class StudioProductionBridge
    {
        // This object is an Undo/preview buffer only. It is never created as a .asset.
        public static StudioDraftAsset OpenSource(CharacterObject source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            var current = CharacterObjectCatalogBuilder.CreateDefinition(source);
            StudioDocument doc; DescriptionLibrary library;
            if (string.IsNullOrEmpty(source.StudioAuthoringJson))
            {
                doc = StudioDocumentService.ImportCharacter(current); library = DescriptionLibrary.CreateOpeningGaugeLibrary();
                doc.Id = "studio.native." + AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source));
                doc.Description.OwnerId = doc.Id;
            }
            else
            {
                var saved = SnapshotJson.Deserialize<StudioDocument>(source.StudioAuthoringJson);
                if (!StudioDocumentService.TryMigrate(saved, out doc, out var diagnostics)) throw new InvalidOperationException(string.Join("\n", diagnostics));
                doc.LegacyCharacter = current.Clone();
                doc.AuthoredCharacter = RemoveCompiledAdditions(current, doc);
                library = SnapshotJson.Deserialize<DescriptionLibrary>(source.StudioLibraryJson);
                if (library == null) throw new InvalidOperationException("The embedded wording library is missing.");
            }
            StudioPassiveEditing.Normalize(doc);
            StudioPassiveEditing.ImportReactions(doc, library);
            StudioPassiveEditing.UpgradeChizuruBlockReduction(doc);
            StudioPassiveEditing.UpgradeClarkRalfAttack(doc);
            StudioPassiveEditing.UpgradeFischlOzReaction(doc);
            var session = ScriptableObject.CreateInstance<StudioDraftAsset>(); session.name = source.name + " · editing";
            session.hideFlags = HideFlags.HideInHierarchy;
            session.SourceCharacter = source; session.ImportedSourceHash = SourceFingerprint(source);
            session.DocumentJson = SnapshotJson.Serialize(doc); session.LibraryJson = SnapshotJson.Serialize(library);
            session.SavedRevision = StudioDraftRepository.Revision(session.DocumentJson, session.LibraryJson);
            return session;
        }

        private static CharacterDefinition RemoveCompiledAdditions(CharacterDefinition current, StudioDocument doc)
        {
            return StudioPassiveEditing.RemoveGenerated(current, doc);
        }

        private static void EmbedAuthoring(CharacterObject character, StudioDocument doc, DescriptionLibrary library, string oldId)
        {
            var embedded = StudioDocumentService.Clone(doc); embedded.LegacyCharacter = null; embedded.AuthoredCharacter = null;
            string Remap(string json)
            {
                var token = JToken.Parse(json);
                foreach (var value in ((JContainer)token).Descendants().OfType<JValue>().Where(v => v.Type == JTokenType.String))
                { var text = (string)value.Value; if (text == oldId || text.StartsWith(oldId + ".", StringComparison.Ordinal)) value.Value = character.DefinitionId + text.Substring(oldId.Length); }
                return token.ToString(Newtonsoft.Json.Formatting.None);
            }
            character.SetStudioAuthoring(Remap(SnapshotJson.Serialize(embedded)), Remap(SnapshotJson.Serialize(library)));
        }

        private static CharacterObject _verifiedDirectOwner;
        private static Object[] _verifiedDirectChildren;

        public static bool HasDirtyDirectAssets(CharacterObject source)
        {
            if (source == null) return false;
            return EditorUtility.IsDirty(source) ||
                (source.Skill1 != null && EditorUtility.IsDirty(source.Skill1)) ||
                (source.Skill2 != null && EditorUtility.IsDirty(source.Skill2)) ||
                (source.Ultimate != null && EditorUtility.IsDirty(source.Ultimate)) ||
                (source.PassiveDefinition != null && EditorUtility.IsDirty(source.PassiveDefinition));
        }

        private static bool ValidateDirectAssetOwnership(CharacterObject source, out Object[] objects, out string error)
        {
            objects = null; error = null;
            if (source == null) { error = "Open a native character first."; return false; }
            var targets = new Object[] { source.Skill1, source.Skill2, source.Ultimate, source.PassiveDefinition, source };
            if (targets.Any(o => o == null || !EditorUtility.IsPersistent(o)) || targets.Distinct().Count() != 5)
            {
                error = "The character must reference five distinct, saved native assets.";
                return false;
            }
            var cached = _verifiedDirectOwner == source && _verifiedDirectChildren != null &&
                _verifiedDirectChildren.Length == 4 &&
                _verifiedDirectChildren[0] == source.Skill1 &&
                _verifiedDirectChildren[1] == source.Skill2 &&
                _verifiedDirectChildren[2] == source.Ultimate &&
                _verifiedDirectChildren[3] == source.PassiveDefinition;
            if (!cached)
            {
                foreach (var other in CharacterObjectRegistrySO.LoadAll().Where(c => c != source))
                {
                    if (new Object[] { other.Skill1, other.Skill2, other.Ultimate, other.PassiveDefinition }
                        .Any(o => o != null && targets.Contains(o)))
                    {
                        error = "A data asset is shared by another character. Give this character its own data asset before editing it.";
                        return false;
                    }
                }
                _verifiedDirectOwner = source;
                _verifiedDirectChildren = new Object[] { source.Skill1, source.Skill2, source.Ultimate, source.PassiveDefinition };
            }
            objects = targets;
            return true;
        }

        /// <summary>
        /// Immediately applies the compiled character definition to the five native ScriptableObjects
        /// with Unity Undo and SetDirty, matching normal Inspector SO editing.
        /// Works in both Edit Mode and Play Mode without ForceUpdate reimports or full-catalog reloads.
        /// </summary>
        public static bool TryLiveApplyToSource(
            StudioDraftAsset session,
            StudioDocument doc,
            DescriptionLibrary library,
            StudioCompileResult compiled,
            string undoLabel,
            out string warning)
        {
            warning = null;
            var source = session?.SourceCharacter;
            if (session == null || !session.IsDirectSession || source == null) return false;
            if (doc == null || library == null) return false;
            if (compiled == null || !compiled.Success || compiled.Character == null)
            {
                warning = "Compile errors present — SOs kept at last valid state until fixed.";
                return false;
            }
            var definition = compiled.Character;
            if (definition.Id != source.DefinitionId || definition.CategoryId != source.ID)
            {
                warning = "Identity changed; use Create new character to publish under a new ID.";
                return false;
            }
            if (!ValidateDirectAssetOwnership(source, out var objects, out warning))
                return false;

            Undo.RecordObjects(objects, string.IsNullOrWhiteSpace(undoLabel) ? "Edit character SO" : undoLabel);
            ApplyLiveInPlace(source, definition, compiled.Hashes.Bundle);
            EmbedAuthoring(source, doc, library, doc.SourceCharacterId);
            foreach (var obj in objects) EditorUtility.SetDirty(obj);
            session.ImportedSourceHash = SourceFingerprint(source);
            session.SavedRevision = StudioDraftRepository.Revision(session.DocumentJson, session.LibraryJson);
            return true;
        }

        /// <summary>
        /// Writes any dirty native character SOs to disk (works in Edit Mode and Play Mode).
        /// </summary>
        public static void FlushDirectAssets(
            StudioDraftAsset session,
            StudioDocument doc,
            DescriptionLibrary library,
            StudioCompileResult compiled)
        {
            var source = session?.SourceCharacter;
            if (session == null || !session.IsDirectSession || source == null)
                throw new InvalidOperationException("Open a native character to save its asset set.");
            if (compiled == null || !compiled.Success)
                throw new InvalidOperationException(compiled == null ? "Character has not compiled." : string.Join("\n", compiled.Diagnostics));
            if (!TryLiveApplyToSource(session, doc, library, compiled, "Save character SOs", out var warning) && !string.IsNullOrEmpty(warning))
                throw new InvalidOperationException(warning);
            var objects = new Object[] { source.Skill1, source.Skill2, source.Ultimate, source.PassiveDefinition, source };
            foreach (var obj in objects)
            {
                if (obj == null) continue;
                EditorUtility.SetDirty(obj);
                AssetDatabase.SaveAssetIfDirty(obj);
            }
            session.ImportedSourceHash = SourceFingerprint(source);
            session.SavedRevision = StudioDraftRepository.Revision(session.DocumentJson, session.LibraryJson);
        }

        private static void ApplyLiveInPlace(CharacterObject character, CharacterDefinition d, string hash)
        {
            var a = character.Skill1;
            var b = character.Skill2;
            var ultimate = character.Ultimate;
            var passive = character.PassiveDefinition;

            var data = new SerializedObject(character);
            data.Update();
            data.FindProperty("definitionId").stringValue = d.Id;
            data.FindProperty("runtimeReady").boolValue = true;
            data.FindProperty("id").intValue = d.CategoryId;
            data.FindProperty("fighterName").stringValue = d.DisplayName;
            data.FindProperty("familyId").stringValue = d.FamilyId ?? "";
            data.FindProperty("seriesId").stringValue = d.SeriesId ?? "";
            data.FindProperty("role").stringValue = d.Role ?? "";
            data.FindProperty("mainPhase").intValue = (int)d.MainPhase;
            data.FindProperty("subPhase").intValue = (int)d.SubPhase;
            var traits = data.FindProperty("traitIds");
            traits.arraySize = d.TraitIds.Count;
            for (var i = 0; i < traits.arraySize; i++) traits.GetArrayElementAtIndex(i).stringValue = d.TraitIds[i];
            data.FindProperty("passiveSourceDescription").stringValue = d.PassiveSource?.Description ?? "";
            data.FindProperty("passiveSourceType").intValue = (int)CharacterPassiveMetadata.ParseSourceType(d.PassiveSource?.SourceType);
            data.FindProperty("passiveRestriction").intValue = (int)CharacterPassiveMetadata.ParseRestriction(d.PassiveSource?.Restriction);
            data.ApplyModifiedPropertiesWithoutUndo();

            character.attack = d.BaseStats.Attack;
            character.defense = d.BaseStats.Defense;
            character.health = d.BaseStats.MaxHealth;
            character.Classpower = d.BaseStats.CombatClass;
            character.LevelGrowth = d.StatGrowth?.Clone();
            character.FighterAttribute = Parse<FighterAttribute>(d.AttributeId, "attribute.");
            character.FighterRarity = Parse<FighterRarity>(d.RarityId, "rarity.");
            var s = d.BaseStats;
            character.SecondaryStats = new CharacterSecondaryStats
            {
                PierceRate = s.PierceBp / 100f, Resistance = s.ResistanceBp / 100f, Regenerate = s.RegenerationBp / 100f,
                CritChance = s.CritChanceBp / 100f, CritDmg = s.CritDamageBp / 100f, CritResistance = s.CritResistanceBp / 100f,
                CritDefense = s.CritDefenseBp / 100f, RecoveryRate = s.RecoveryBp / 100f, BlockChance = s.BlockChanceBp / 100f,
                BlockPower = s.BlockPowerBp / 100f, LifeSteal = s.LifeStealBp / 100f, AvoidanceRate = s.AvoidanceBp / 100f,
                EvadeRate = s.EvadeBp / 100f, ControlRate = s.ControlBp / 100f, PerceptionRate = s.PerceptionBp / 100f
            };
            character.SetStudioMetadata(d, hash);

            if (string.IsNullOrWhiteSpace(a.cardName)) a.cardName = d.DisplayName + " · Skill 1";
            if (string.IsNullOrWhiteSpace(b.cardName)) b.cardName = d.DisplayName + " · Skill 2";
            if (string.IsNullOrWhiteSpace(ultimate.ultimateName)) ultimate.ultimateName = d.DisplayName + " · Ultimate";
            a.SetStudioDefinition(d.Skills.Single(x => x.Slot == 1));
            b.SetStudioDefinition(d.Skills.Single(x => x.Slot == 2));
            if (d.HasUltimateCardSettings) ultimate.SetStudioCardSettings(d.UltimateCategory, d.UltimateTargetScope, d.UltimateDamageAnimation);
            else ultimate.ClearStudioCardSettings();
            ultimate.SetStudioDefinition(d.UltimateTiers);
            passive.SetStudioDefinition(d.Passive);
        }

        public static void SaveSource(StudioDraftAsset session) => SaveSource(session, true, true);

        public static void SaveSource(StudioDraftAsset session, bool rehydrateSession) => SaveSource(session, rehydrateSession, true);

        public static void SaveSource(StudioDraftAsset session, bool rehydrateSession, bool registerAssetUndo)
        {
            EditingOnly();
            var source = session?.SourceCharacter;
            if (source == null || !session.IsDirectSession) throw new InvalidOperationException("Open a native character to save its asset set.");
            var fingerprint = SourceFingerprint(source);
            if (fingerprint != session.ImportedSourceHash)
            {
                // A domain reload can materialize fields added by a newer code schema.
                // Accept the old fingerprint only when existing source data still matches exactly.
                if (LegacyCompatibleFingerprint(source) != session.ImportedSourceHash)
                    throw new InvalidOperationException("The native character changed since opening. Reopen it before saving; pending edits are retained in recovery.");
                session.ImportedSourceHash = fingerprint;
            }
            if (!StudioDraftRepository.TryRead(session, out var doc, out var library, out var error)) throw new InvalidOperationException(error);
            var compiled = StudioCompiler.Compile(doc, library);
            if (!compiled.Success) throw new InvalidOperationException(string.Join("\n", compiled.Diagnostics));
            var definition = compiled.Character;
            if (definition.Id != source.DefinitionId || definition.CategoryId != source.ID) throw new InvalidOperationException("Save keeps the native identity. Use Save as new character for another identity.");
            var objects = new Object[] { source.Skill1, source.Skill2, source.Ultimate, source.PassiveDefinition, source };
            if (objects.Any(o => o == null || !EditorUtility.IsPersistent(o)) || objects.Distinct().Count() != 5) throw new InvalidOperationException("The character must reference five distinct, saved native assets.");
            foreach (var other in CharacterObjectRegistrySO.LoadAll().Where(c => c != source))
                if (new Object[] { other.Skill1, other.Skill2, other.Ultimate, other.PassiveDefinition }.Any(o => o != null && objects.Contains(o)))
                    throw new InvalidOperationException("A data asset is shared by another character. Give this character its own data asset before editing it.");
            ValidateNativeRoundtrip(source, definition, compiled.Hashes.Bundle); ValidateCandidate(definition, source);
            var before = objects.ToDictionary(AssetDatabase.GetAssetPath, o => File.ReadAllBytes(AssetDatabase.GetAssetPath(o)));
            var originalJson = objects.ToDictionary(o => o, EditorJsonUtility.ToJson);
            Undo.FlushUndoRecordObjects();
            var group = -1;
            if (registerAssetUndo)
            {
                Undo.IncrementCurrentGroup(); group = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Save character kit");
                Undo.RegisterCompleteObjectUndo(objects.Append(session).ToArray(), "Save character kit");
            }
            try
            {
                Apply(source, source.Skill1, source.Skill2, source.Ultimate, source.PassiveDefinition, definition, source, compiled.Hashes.Bundle);
                // Only the flat rule/writer metadata is embedded. Native SOs own all base kit data.
                EmbedAuthoring(source, doc, library, doc.SourceCharacterId);
                foreach (var obj in objects) { EditorUtility.SetDirty(obj); AssetDatabase.SaveAssetIfDirty(obj); VerificationCheckpoint?.Invoke(AssetDatabase.GetAssetPath(obj)); }
                foreach (var path in before.Keys) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                if (GameplayHash(CharacterObjectCatalogBuilder.CreateDefinition(source)) != GameplayHash(definition)) throw new InvalidOperationException("Native save changed the authored gameplay definition.");
                if (rehydrateSession)
                {
                    // Rehydrate from the saved five assets so the next Save never appends Studio rules twice.
                    var reopened = OpenSource(source);
                    session.DocumentJson = reopened.DocumentJson; session.LibraryJson = reopened.LibraryJson;
                    session.ImportedSourceHash = reopened.ImportedSourceHash; session.SavedRevision = reopened.SavedRevision;
                    Object.DestroyImmediate(reopened);
                }
                else
                {
                    // A non-rehydrating commit keeps the active document object graph alive for existing callers.
                    session.ImportedSourceHash = SourceFingerprint(source);
                    session.SavedRevision = StudioDraftRepository.Revision(session.DocumentJson, session.LibraryJson);
                }
                if (group >= 0) Undo.CollapseUndoOperations(group);
            }
            catch
            {
                foreach (var obj in objects) { EditorJsonUtility.FromJsonOverwrite(originalJson[obj], obj); EditorUtility.ClearDirty(obj); }
                foreach (var pair in before) { File.WriteAllBytes(pair.Key, pair.Value); AssetDatabase.ImportAsset(pair.Key, ImportAssetOptions.ForceUpdate); }
                if (group >= 0) Undo.RevertAllDownToGroup(group);
                throw;
            }
        }
    }
}
#endif
