using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;
using Newtonsoft.Json;

namespace GenerateOfficialEnd
{
    public sealed class StatusVisualSpec
    {
        public string RelativeAssetPath; // Relative to Assets/Project/Data/StatusData/
        public string AssetName;
        public string Id;
        public string DisplayName;
        public string IconGuid;
        public int Polarity; // 0 = Buff, 1 = Debuff, 2 = Neutral
        public int ActorVisualEffect;
        public string[] Keywords;
        public string Description;
    }

    public sealed class KeywordCatalogSpec
    {
        public string Name;
        public string Explanation;
        public string[] Aliases;
    }

    public static class UnityAssetWriter
    {
        private const string CharacterObjectScriptGuid = "ee29a43cb258c704eb29ebc05fba9245";
        private const string PassiveDefinitionScriptGuid = "a2dff930a7384ce2a32f7c75b849d0c4";
        private const string SkillCardScriptGuid = "490f307fcf853f5409e974c8521bfb46";
        private const string UltimateCardScriptGuid = "fe9ad1cdb4878bd4787c7185e9af84d4";
        private const string StatusVisualDataScriptGuid = "9666d9fe4691a054dae7deae827391e9";
        private const string PlaceholderPrefabGuid = "e90363883aa40f44caa193cce3ffdb5b";
        private const long PlaceholderPrefabFileId = 413966902510188558;

        private static readonly JsonSerializerSettings YamlStringSettings = new()
        {
            StringEscapeHandling = StringEscapeHandling.EscapeNonAscii
        };

        public static string DeterministicGuid(string seed)
        {
            using var md5 = MD5.Create();
            var bytes = md5.ComputeHash(Encoding.UTF8.GetBytes("official-end-v1:" + seed));
            return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
        }

        public static string YamlQuote(string value) =>
            JsonConvert.SerializeObject(value ?? string.Empty, YamlStringSettings);

        private static string YamlJson<T>(T value) =>
            YamlQuote(SnapshotJson.Serialize(value));

        public static int AttributeEnum(string attributeId) => (attributeId ?? "").ToLowerInvariant() switch
        {
            "attribute.red" => 0,
            "attribute.green" => 1,
            "attribute.blue" => 2,
            "attribute.yellow" => 3,
            "attribute.purple" => 4,
            "attribute.darkness" => 5,
            "attribute.light" => 6,
            "attribute.infinity" => 7,
            _ => throw new InvalidOperationException("Unknown attribute: " + attributeId)
        };

        public static int RarityEnum(string rarityId) => (rarityId ?? "").ToLowerInvariant() switch
        {
            "rarity.r" => 0,
            "rarity.sr" => 1,
            "rarity.ssr" => 2,
            "rarity.fes" => 3,
            _ => throw new InvalidOperationException("Unknown rarity: " + rarityId)
        };

        public static int NativeSkillType(CardCategory category) => category switch
        {
            CardCategory.Buff => 1,
            CardCategory.Debuff => 2,
            CardCategory.Stance => 3,
            CardCategory.Recovery => 4,
            CardCategory.AttackDebuff => 5,
            _ => 0
        };

        public sealed class PackageOutput
        {
            public string CharacterGuid;
            public Dictionary<string, string> Files = new(StringComparer.OrdinalIgnoreCase);
        }

        public static (string Guid, string AssetPath, string AssetYaml, string MetaYaml) BuildStatusVisual(string projectRoot, StatusVisualSpec spec)
        {
            var guid = DeterministicGuid("status-visual:" + spec.RelativeAssetPath);
            var assetPath = Path.Combine(projectRoot, "Assets", "Project", "Data", "StatusData",
                spec.RelativeAssetPath.Replace('/', Path.DirectorySeparatorChar));
            var sb = new StringBuilder();
            sb.AppendLine("%YAML 1.1");
            sb.AppendLine("%TAG !u! tag:unity3d.com,2011:");
            sb.AppendLine("--- !u!114 &11400000");
            sb.AppendLine("MonoBehaviour:");
            sb.AppendLine("  m_ObjectHideFlags: 0");
            sb.AppendLine("  m_CorrespondingSourceObject: {fileID: 0}");
            sb.AppendLine("  m_PrefabInstance: {fileID: 0}");
            sb.AppendLine("  m_PrefabAsset: {fileID: 0}");
            sb.AppendLine("  m_GameObject: {fileID: 0}");
            sb.AppendLine("  m_Enabled: 1");
            sb.AppendLine("  m_EditorHideFlags: 0");
            sb.AppendLine($"  m_Script: {{fileID: 11500000, guid: {StatusVisualDataScriptGuid}, type: 3}}");
            sb.AppendLine($"  m_Name: {spec.AssetName}");
            sb.AppendLine("  m_EditorClassIdentifier: Assembly-CSharp::FightingAllstar.Presentation.Combat.StatusVisualData");
            sb.AppendLine($"  id: {spec.Id}");
            sb.AppendLine($"  displayName: {YamlQuote(spec.DisplayName)}");
            sb.AppendLine($"  icon: {{fileID: 21300000, guid: {spec.IconGuid}, type: 3}}");
            sb.AppendLine($"  actorVisualEffect: {spec.ActorVisualEffect}");
            sb.AppendLine("  shieldVisualProfile: {fileID: 0}");
            sb.AppendLine($"  polarity: {spec.Polarity}");
            if (spec.Keywords == null || spec.Keywords.Length == 0)
                sb.AppendLine("  keywords: []");
            else
            {
                sb.AppendLine("  keywords:");
                foreach (var kw in spec.Keywords) sb.AppendLine($"  - {YamlQuote(kw)}");
            }
            sb.AppendLine($"  description: {YamlQuote(spec.Description)}");
            sb.AppendLine("  useRecipeDescription: 0");
            return (guid, assetPath, sb.ToString(), RenderAssetMeta(guid));
        }

        public static PackageOutput BuildPackage(string projectRoot, RosterSpec spec)
        {
            var character = spec.Character;
            var library = DescriptionLibrary.CreateOpeningGaugeLibrary();

            var charGuid = DeterministicGuid($"{spec.Folder}/{spec.Slug}.asset");
            var passiveGuid = DeterministicGuid($"{spec.Folder}/{spec.Slug}_Passive.asset");
            var skill1Guid = DeterministicGuid($"{spec.Folder}/{spec.Slug}_skilldata1.asset");
            var skill2Guid = DeterministicGuid($"{spec.Folder}/{spec.Slug}_skilldata2.asset");
            var ultGuid = DeterministicGuid($"{spec.Folder}/{spec.Slug}_ultdata1.asset");

            var doc = StudioDocumentService.ImportCharacter(character);
            doc.Id = "studio.native." + charGuid;
            if (doc.Description != null) doc.Description.OwnerId = doc.Id;
            doc.Name = character.DisplayName;
            StudioDocumentService.BeginKitEditing(doc);
            StudioPassiveEditing.ImportReactions(doc, library);
            var compiled = StudioCompiler.Compile(doc, library);
            if (!compiled.Success)
            {
                var diags = string.Join("\n  ", compiled.Diagnostics.Select(d => $"[{d.Severity}] {d.Code} ({d.SourceId}): {d.Message}"));
                throw new InvalidOperationException($"StudioCompiler failed for {character.Id}:\n  {diags}");
            }

            var finalChar = compiled.Character;
            finalChar.RuntimeReady = true;
            var catalog = new ContentCatalog
            {
                Characters = new List<CharacterDefinition> { finalChar },
                ElementalRules = ElementalRuleSet.CreateDefault(),
                StatusRecipes = StandardEffectDatabase.CreateStatusRecipes(),
                AttackEffectRecipes = StandardEffectDatabase.CreateAttackEffects()
            };
            var catalogErrors = ContentValidator.Validate(catalog, requireRuntimeReady: true);
            if (catalogErrors.Count > 0)
                throw new InvalidOperationException($"ContentValidator failed for {character.Id}:\n  " + string.Join("\n  ", catalogErrors));

            var savedDoc = SnapshotJson.Deserialize<StudioDocument>(SnapshotJson.Serialize(doc));
            savedDoc.LegacyCharacter = null;
            savedDoc.AuthoredCharacter = null;

            var reopenDoc = SnapshotJson.Deserialize<StudioDocument>(SnapshotJson.Serialize(savedDoc));
            reopenDoc.LegacyCharacter = finalChar.Clone();
            reopenDoc.AuthoredCharacter = StudioPassiveEditing.RemoveGenerated(finalChar, reopenDoc);
            StudioPassiveEditing.Normalize(reopenDoc);
            StudioPassiveEditing.ImportReactions(reopenDoc, library);
            var reopened = StudioCompiler.Compile(reopenDoc, library);
            if (!reopened.Success)
            {
                var diags = string.Join("\n  ", reopened.Diagnostics.Select(d => $"[{d.Severity}] {d.Code} ({d.SourceId}): {d.Message}"));
                throw new InvalidOperationException($"Studio reopen round-trip failed for {character.Id}:\n  {diags}");
            }

            var folder = Path.Combine(projectRoot, "Assets", "Project", "Data", "Character", "Official_Phase", spec.Folder);
            var output = new PackageOutput { CharacterGuid = charGuid };

            var charPath = Path.Combine(folder, spec.Slug + ".asset");
            var passivePath = Path.Combine(folder, spec.Slug + "_Passive.asset");
            var s1Path = Path.Combine(folder, spec.Slug + "_skilldata1.asset");
            var s2Path = Path.Combine(folder, spec.Slug + "_skilldata2.asset");
            var ultPath = Path.Combine(folder, spec.Slug + "_ultdata1.asset");

            output.Files[charPath] = RenderCharacterAsset(spec, finalChar, savedDoc, library, compiled.Hashes.Bundle, passiveGuid, skill1Guid, skill2Guid, ultGuid);
            output.Files[charPath + ".meta"] = RenderAssetMeta(charGuid);

            output.Files[passivePath] = RenderPassiveAsset(spec.Slug + "_Passive", finalChar.Passive);
            output.Files[passivePath + ".meta"] = RenderAssetMeta(passiveGuid);

            output.Files[s1Path] = RenderSkillAsset(spec.Slug + "_skilldata1", $"{finalChar.DisplayName} · Skill 1", finalChar.Skills.Single(s => s.Slot == 1));
            output.Files[s1Path + ".meta"] = RenderAssetMeta(skill1Guid);

            output.Files[s2Path] = RenderSkillAsset(spec.Slug + "_skilldata2", $"{finalChar.DisplayName} · Skill 2", finalChar.Skills.Single(s => s.Slot == 2));
            output.Files[s2Path + ".meta"] = RenderAssetMeta(skill2Guid);

            output.Files[ultPath] = RenderUltimateAsset(spec.Slug + "_ultdata1", $"{finalChar.DisplayName} · Ultimate", finalChar);
            output.Files[ultPath + ".meta"] = RenderAssetMeta(ultGuid);

            return output;
        }

        public static string RenderFolderMeta(string guid) =>
            $"fileFormatVersion: 2\nguid: {guid}\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {{}}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n";

        private static string RenderAssetMeta(string guid) =>
            $"fileFormatVersion: 2\nguid: {guid}\nNativeFormatImporter:\n  externalObjects: {{}}\n  mainObjectFileID: 11400000\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n";

        private static string RenderCharacterAsset(RosterSpec spec, CharacterDefinition c, StudioDocument savedDoc,
            DescriptionLibrary library, string bundleHash, string passiveGuid, string skill1Guid, string skill2Guid, string ultGuid)
        {
            var metadata = c.Clone();
            metadata.Skills.Clear();
            metadata.UltimateTiers.Clear();
            metadata.Passive = null;

            var sb = new StringBuilder();
            sb.AppendLine("%YAML 1.1");
            sb.AppendLine("%TAG !u! tag:unity3d.com,2011:");
            sb.AppendLine("--- !u!114 &11400000");
            sb.AppendLine("MonoBehaviour:");
            sb.AppendLine("  m_ObjectHideFlags: 0");
            sb.AppendLine("  m_CorrespondingSourceObject: {fileID: 0}");
            sb.AppendLine("  m_PrefabInstance: {fileID: 0}");
            sb.AppendLine("  m_PrefabAsset: {fileID: 0}");
            sb.AppendLine("  m_GameObject: {fileID: 0}");
            sb.AppendLine("  m_Enabled: 1");
            sb.AppendLine("  m_EditorHideFlags: 0");
            sb.AppendLine($"  m_Script: {{fileID: 11500000, guid: {CharacterObjectScriptGuid}, type: 3}}");
            sb.AppendLine($"  m_Name: {spec.Slug}");
            sb.AppendLine("  m_EditorClassIdentifier: Assembly-CSharp::CharacterObject");
            sb.AppendLine($"  definitionId: {c.Id}");
            sb.AppendLine("  runtimeReady: 1");
            sb.AppendLine($"  familyId: {c.FamilyId}");
            sb.AppendLine($"  seriesId: {c.SeriesId}");
            sb.AppendLine($"  role: {c.Role ?? string.Empty}");
            sb.AppendLine($"  mainPhase: {(int)c.MainPhase}");
            sb.AppendLine($"  subPhase: {(int)c.SubPhase}");
            sb.AppendLine("  traitIds:");
            foreach (var t in c.TraitIds) sb.AppendLine($"  - {t}");
            sb.AppendLine($"  passiveSourceDescription: {YamlQuote(c.PassiveSource?.Description)}");
            sb.AppendLine($"  passiveSourceType: {spec.PassiveSourceType}");
            sb.AppendLine($"  passiveRestriction: {spec.PassiveRestriction}");
            sb.AppendLine($"  passiveDefinition: {{fileID: 11400000, guid: {passiveGuid}, type: 2}}");
            sb.AppendLine("  studioSchema: 1");
            sb.AppendLine($"  studioMetadataJson: {YamlJson(metadata)}");
            sb.AppendLine($"  studioBundleHash: {bundleHash}");
            sb.AppendLine($"  studioAuthoringJson: {YamlJson(savedDoc)}");
            sb.AppendLine($"  studioLibraryJson: {YamlJson(library)}");
            sb.AppendLine($"  id: {c.CategoryId}");
            sb.AppendLine($"  fighterName: {YamlQuote(c.DisplayName)}");
            sb.AppendLine("  fighterPic: {fileID: 0}");
            sb.AppendLine("  fighterIcon: {fileID: 0}");
            sb.AppendLine("  fighterFull: {fileID: 0}");
            sb.AppendLine("  fighterPassive: {fileID: 0}");
            sb.AppendLine("  fighterCard1: {fileID: 0}");
            sb.AppendLine("  fighterCard2: {fileID: 0}");
            sb.AppendLine("  fighterUltimate: {fileID: 0}");
            sb.AppendLine($"  fighter3DPrefab: {{fileID: {PlaceholderPrefabFileId}, guid: {PlaceholderPrefabGuid}, type: 3}}");
            sb.AppendLine("  fighter3DMesh: {fileID: 0}");
            sb.AppendLine("  fighter3DMaterial: {fileID: 0}");
            sb.AppendLine("  fighterModelYawOffset: 0");
            sb.AppendLine($"  Skill1: {{fileID: 11400000, guid: {skill1Guid}, type: 2}}");
            sb.AppendLine($"  Skill2: {{fileID: 11400000, guid: {skill2Guid}, type: 2}}");
            sb.AppendLine($"  Ultimate: {{fileID: 11400000, guid: {ultGuid}, type: 2}}");
            sb.AppendLine($"  FighterAttribute: {AttributeEnum(c.AttributeId)}");
            sb.AppendLine($"  FighterRarity: {RarityEnum(c.RarityId)}");
            sb.AppendLine("  fighterLevel: 1");
            sb.AppendLine("  fighterAwakening: 0");
            sb.AppendLine("  fighterUltimateLevel: 1");
            sb.AppendLine("  LevelGrowth:");
            sb.AppendLine($"    AttackBp: {c.StatGrowth.AttackBp}");
            sb.AppendLine($"    DefenseBp: {c.StatGrowth.DefenseBp}");
            sb.AppendLine($"    HealthBp: {c.StatGrowth.HealthBp}");
            sb.AppendLine($"  Classpower: {c.BaseStats.CombatClass}");
            sb.AppendLine($"  attack: {c.BaseStats.Attack}");
            sb.AppendLine($"  defense: {c.BaseStats.Defense}");
            sb.AppendLine($"  health: {c.BaseStats.MaxHealth}");
            sb.AppendLine("  SecondaryStats:");
            sb.AppendLine($"    PierceRate: {Pct(c.BaseStats.PierceBp)}");
            sb.AppendLine($"    Resistance: {Pct(c.BaseStats.ResistanceBp)}");
            sb.AppendLine($"    Regenerate: {Pct(c.BaseStats.RegenerationBp)}");
            sb.AppendLine($"    CritChance: {Pct(c.BaseStats.CritChanceBp)}");
            sb.AppendLine($"    CritDmg: {Pct(c.BaseStats.CritDamageBp)}");
            sb.AppendLine($"    CritResistance: {Pct(c.BaseStats.CritResistanceBp)}");
            sb.AppendLine($"    CritDefense: {Pct(c.BaseStats.CritDefenseBp)}");
            sb.AppendLine($"    RecoveryRate: {Pct(c.BaseStats.RecoveryBp)}");
            sb.AppendLine($"    BlockChance: {Pct(c.BaseStats.BlockChanceBp)}");
            sb.AppendLine($"    BlockPower: {Pct(c.BaseStats.BlockPowerBp)}");
            sb.AppendLine($"    LifeSteal: {Pct(c.BaseStats.LifeStealBp)}");
            sb.AppendLine($"    AvoidanceRate: {Pct(c.BaseStats.AvoidanceBp)}");
            sb.AppendLine($"    EvadeRate: {Pct(c.BaseStats.EvadeBp)}");
            sb.AppendLine($"    ControlRate: {Pct(c.BaseStats.ControlBp)}");
            sb.AppendLine($"    PerceptionRate: {Pct(c.BaseStats.PerceptionBp)}");
            return sb.ToString();
        }

        private static string Pct(int bp) => (bp / 100.0).ToString("0.##", CultureInfo.InvariantCulture);

        private static string RenderPassiveAsset(string assetName, PassiveDefinition passive)
        {
            var sb = new StringBuilder();
            sb.AppendLine("%YAML 1.1");
            sb.AppendLine("%TAG !u! tag:unity3d.com,2011:");
            sb.AppendLine("--- !u!114 &11400000");
            sb.AppendLine("MonoBehaviour:");
            sb.AppendLine("  m_ObjectHideFlags: 0");
            sb.AppendLine("  m_CorrespondingSourceObject: {fileID: 0}");
            sb.AppendLine("  m_PrefabInstance: {fileID: 0}");
            sb.AppendLine("  m_PrefabAsset: {fileID: 0}");
            sb.AppendLine("  m_GameObject: {fileID: 0}");
            sb.AppendLine("  m_Enabled: 1");
            sb.AppendLine("  m_EditorHideFlags: 0");
            sb.AppendLine($"  m_Script: {{fileID: 11500000, guid: {PassiveDefinitionScriptGuid}, type: 3}}");
            sb.AppendLine($"  m_Name: {assetName}");
            sb.AppendLine("  m_EditorClassIdentifier: Assembly-CSharp::PassiveDefinitionSO");
            sb.AppendLine("  statusVisuals: []");
            sb.AppendLine("  definition:");
            sb.AppendLine("    BattleTraitGrants: []");
            sb.AppendLine("    Policies: []");
            sb.AppendLine($"    Id: {passive.Id}");
            sb.AppendLine("    Auras: []");
            sb.AppendLine("    Reactions: []");
            sb.AppendLine("    Triggers: []");
            sb.AppendLine("  studioSchema: 1");
            sb.AppendLine($"  studioDefinitionJson: {YamlJson(passive)}");
            return sb.ToString();
        }

        private static string RenderSkillAsset(string assetName, string cardName, SkillDefinition skill)
        {
            var sb = new StringBuilder();
            sb.AppendLine("%YAML 1.1");
            sb.AppendLine("%TAG !u! tag:unity3d.com,2011:");
            sb.AppendLine("--- !u!114 &11400000");
            sb.AppendLine("MonoBehaviour:");
            sb.AppendLine("  m_ObjectHideFlags: 0");
            sb.AppendLine("  m_CorrespondingSourceObject: {fileID: 0}");
            sb.AppendLine("  m_PrefabInstance: {fileID: 0}");
            sb.AppendLine("  m_PrefabAsset: {fileID: 0}");
            sb.AppendLine("  m_GameObject: {fileID: 0}");
            sb.AppendLine("  m_Enabled: 1");
            sb.AppendLine("  m_EditorHideFlags: 0");
            sb.AppendLine($"  m_Script: {{fileID: 11500000, guid: {SkillCardScriptGuid}, type: 3}}");
            sb.AppendLine($"  m_Name: {assetName}");
            sb.AppendLine("  m_EditorClassIdentifier: Assembly-CSharp::SkillCardSO");
            sb.AppendLine($"  cardName: {YamlQuote(cardName)}");
            sb.AppendLine("  cardIcon: {fileID: 0}");
            sb.AppendLine("  statusVisuals: []");
            sb.AppendLine("  ranks:");
            var rids = new List<(int rid, AuthoredDescription wording)>();
            for (var i = 0; i < skill.Ranks.Count; i++)
            {
                var rank = skill.Ranks[i];
                var rid = 1000 + i;
                rids.Add((rid, rank.Wording ?? new AuthoredDescription { Text = rank.Description }));
                var cat = rank.HasCardKind ? rank.Category : skill.Category;
                sb.AppendLine("  - Wording:");
                sb.AppendLine($"      rid: {rid}");
                sb.AppendLine($"    description: {YamlQuote(rank.Description)}");
                sb.AppendLine($"    skillType: {NativeSkillType(cat)}");
            }
            sb.AppendLine("  studioSchema: 1");
            sb.AppendLine($"  studioDefinitionJson: {YamlJson(skill)}");
            AppendWordingReferences(sb, rids);
            return sb.ToString();
        }

        private static string RenderUltimateAsset(string assetName, string ultName, CharacterDefinition c)
        {
            var sb = new StringBuilder();
            sb.AppendLine("%YAML 1.1");
            sb.AppendLine("%TAG !u! tag:unity3d.com,2011:");
            sb.AppendLine("--- !u!114 &11400000");
            sb.AppendLine("MonoBehaviour:");
            sb.AppendLine("  m_ObjectHideFlags: 0");
            sb.AppendLine("  m_CorrespondingSourceObject: {fileID: 0}");
            sb.AppendLine("  m_PrefabInstance: {fileID: 0}");
            sb.AppendLine("  m_PrefabAsset: {fileID: 0}");
            sb.AppendLine("  m_GameObject: {fileID: 0}");
            sb.AppendLine("  m_Enabled: 1");
            sb.AppendLine("  m_EditorHideFlags: 0");
            sb.AppendLine($"  m_Script: {{fileID: 11500000, guid: {UltimateCardScriptGuid}, type: 3}}");
            sb.AppendLine($"  m_Name: {assetName}");
            sb.AppendLine("  m_EditorClassIdentifier: Assembly-CSharp::UltimateCardSO");
            sb.AppendLine($"  ultimateName: {YamlQuote(ultName)}");
            sb.AppendLine("  icon: {fileID: 0}");
            sb.AppendLine("  statusVisuals: []");
            sb.AppendLine("  levels:");
            var rids = new List<(int rid, AuthoredDescription wording)>();
            for (var i = 0; i < c.UltimateTiers.Count; i++)
            {
                var tier = c.UltimateTiers[i];
                var rid = 1000 + i;
                rids.Add((rid, tier.Wording ?? new AuthoredDescription { Text = tier.Description }));
                var cat = c.HasUltimateCardSettings ? c.UltimateCategory : tier.Category;
                sb.AppendLine("  - Wording:");
                sb.AppendLine($"      rid: {rid}");
                sb.AppendLine($"    level: {tier.Tier}");
                sb.AppendLine($"    description: {YamlQuote(tier.Description)}");
                sb.AppendLine($"    skillType: {NativeSkillType(cat)}");
            }
            sb.AppendLine("  studioSchema: 1");
            sb.AppendLine($"  studioDefinitionJson: {YamlJson(c.UltimateTiers)}");
            sb.AppendLine($"  hasStudioCardSettings: {(c.HasUltimateCardSettings ? 1 : 0)}");
            sb.AppendLine($"  studioCategory: {(int)c.UltimateCategory}");
            sb.AppendLine($"  studioTargetScope: {(int)c.UltimateTargetScope}");
            var anim = c.UltimateDamageAnimation;
            sb.AppendLine("  studioDamageAnimation:");
            sb.AppendLine($"    HitCount: {anim?.HitCount ?? 1}");
            sb.AppendLine($"    Range: {(int)(anim?.Range ?? AttackRange.Close)}");
            sb.AppendLine($"    Reaction: {(int)(anim?.Reaction ?? HitReaction.None)}");
            sb.AppendLine($"    ReactionTiming: {(int)(anim?.ReactionTiming ?? HitReactionTiming.LastHit)}");
            sb.AppendLine("  studioCardSettingsVersion: 1");
            sb.AppendLine($"  hasStudioDamageAnimation: {(anim != null ? 1 : 0)}");
            AppendWordingReferences(sb, rids);
            return sb.ToString();
        }

        private static void AppendWordingReferences(StringBuilder sb, List<(int rid, AuthoredDescription wording)> rids)
        {
            sb.AppendLine("  references:");
            sb.AppendLine("    version: 2");
            sb.AppendLine("    RefIds:");
            foreach (var (rid, wording) in rids)
            {
                sb.AppendLine($"    - rid: {rid}");
                sb.AppendLine("      type: {class: AuthoredDescription, ns: FightingAllstar.Core.Content, asm: FightingAllstar.Core}");
                sb.AppendLine("      data:");
                sb.AppendLine($"        Text: {YamlQuote(wording?.Text)}");
                sb.AppendLine($"        AutoHighlight: {(wording?.AutoHighlight == true ? 1 : 0)}");
                sb.AppendLine($"        AutomaticKeywords: {(wording?.AutomaticKeywords != false ? 1 : 0)}");
                sb.AppendLine($"        KeywordNotes: {YamlQuote(wording?.KeywordNotes)}");
                sb.AppendLine("        Highlights: []");
            }
        }
    }
}
