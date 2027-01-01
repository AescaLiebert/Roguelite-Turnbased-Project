#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Presentation.Combat;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.EditorTools.CharacterCreatorStudio
{
    public enum ExternalCardCopyScope
    {
        FullAllEntries,
        SingleEntry,
        DescriptionsAndWordingOnly
    }

    internal sealed class UltimateCardCopyData
    {
        public bool HasCardSettings;
        public CardCategory Category = CardCategory.Attack;
        public EffectTargetScope TargetScope = EffectTargetScope.SelectedEnemy;
        public DamageAttackDefinition DamageAnimation;
        public List<UltimateTierDefinition> Tiers = new List<UltimateTierDefinition>();
    }

    public sealed partial class CharacterCreatorStudioWindow
    {
        [SerializeField] private SkillCardSO _externalSkillCopyAsset;
        [SerializeField] private ExternalCardCopyScope _externalSkillCopyScope = ExternalCardCopyScope.FullAllEntries;
        [SerializeField] private int _externalSkillSourceRank = 1;

        [SerializeField] private UltimateCardSO _externalUltimateCopyAsset;
        [SerializeField] private ExternalCardCopyScope _externalUltimateCopyScope = ExternalCardCopyScope.FullAllEntries;
        [SerializeField] private int _externalUltimateSourceTier;

        private void BuildExternalSkillCopy(VisualElement parent, SkillDefinition targetSkill, SkillCardSO currentAsset)
        {
            var box = Node(parent, "EXTERNAL COPY · SKILL SO DATA");
            box.name = "studio-external-skill-copy";
            Body(box, "Copy internal actions, base settings, descriptions, wording & all ranks (R1–R3) from another SkillCardSO. Destination card ID, slot, artwork and Damage Animation stay intact.", "studio-subtle");

            var presets = RegisteredSkillPresets(currentAsset);
            if (presets.Count > 0)
            {
                const string placeholder = "Pick from registered character…";
                var labels = new List<string> { placeholder };
                labels.AddRange(presets.Select(p => p.label));
                var matched = presets.FirstOrDefault(p => p.asset == _externalSkillCopyAsset);
                var picker = new PopupField<string>("Quick pick character", labels, matched.asset != null ? matched.label : placeholder)
                {
                    name = "studio-external-skill-preset"
                };
                picker.RegisterValueChangedCallback(e =>
                {
                    var found = presets.FirstOrDefault(p => p.label == e.newValue);
                    if (found.asset == null) return;
                    _externalSkillCopyAsset = found.asset;
                    Rebuild();
                });
                box.Add(picker);
            }

            var sourceField = new ObjectField("Source SkillCardSO")
            {
                objectType = typeof(SkillCardSO),
                allowSceneObjects = false,
                value = _externalSkillCopyAsset,
                name = "studio-external-skill-source"
            };
            sourceField.RegisterValueChangedCallback(e =>
            {
                _externalSkillCopyAsset = e.newValue as SkillCardSO;
                Rebuild();
            });
            box.Add(sourceField);

            SkillDefinition previewSource = null;
            string readError = null;
            if (_externalSkillCopyAsset != null)
            {
                try { previewSource = ExtractSkillFromAsset(_externalSkillCopyAsset); }
                catch (Exception ex) { readError = ex.Message; }
            }

            if (_externalSkillCopyAsset == null)
                Body(box, "Drag any SkillCardSO or choose a character above to copy its skill data.", "studio-subtle");
            else if (readError != null)
                Body(box, "Cannot read source SkillCardSO: " + readError, "studio-warning");
            else
            {
                var wordingCount = previewSource.Ranks.Count(r => r?.Wording != null);
                var sameNote = _externalSkillCopyAsset == currentAsset ? " · same SO as current skill" : "";
                Body(box,
                    (_externalSkillCopyAsset.cardName ?? _externalSkillCopyAsset.name) +
                    " · " + previewSource.Category + " · " + previewSource.TargetScope +
                    " · " + previewSource.Ranks.Count + " rank(s) · " + wordingCount + " authored wording(s)" + sameNote,
                    "studio-code");
            }

            var scopeChoices = new List<string>
            {
                "All ranks (R1–R3) + base settings",
                "Current rank only (R" + _kitRank + " ← external rank)",
                "Descriptions & wording only (all ranks)"
            };
            var scopeField = new PopupField<string>("Copy scope", scopeChoices, (int)_externalSkillCopyScope)
            {
                name = "studio-external-skill-scope"
            };
            scopeField.RegisterValueChangedCallback(e =>
            {
                _externalSkillCopyScope = (ExternalCardCopyScope)scopeField.index;
                Rebuild();
            });
            box.Add(scopeField);

            if (_externalSkillCopyScope == ExternalCardCopyScope.SingleEntry)
            {
                _externalSkillSourceRank = Mathf.Clamp(_externalSkillSourceRank, 1, 3);
                var rankChoices = new List<string> { "R1", "R2", "R3" };
                var srcRankField = new PopupField<string>("External source rank", rankChoices, _externalSkillSourceRank - 1)
                {
                    name = "studio-external-skill-source-rank"
                };
                srcRankField.RegisterValueChangedCallback(e => _externalSkillSourceRank = srcRankField.index + 1);
                box.Add(srcRankField);
            }

            var copyBtn = Button(box, "Copy from Skill SO", () =>
            {
                if (_externalSkillCopyAsset == null) return;
                var extracted = ExtractSkillFromAsset(_externalSkillCopyAsset);
                var scope = _externalSkillCopyScope;
                var destRank = _kitRank;
                var srcRank = Mathf.Clamp(_externalSkillSourceRank, 1, 3);
                var sourceName = string.IsNullOrWhiteSpace(_externalSkillCopyAsset.cardName) ? _externalSkillCopyAsset.name : _externalSkillCopyAsset.cardName;
                Edit("External copy Skill " + targetSkill.Slot + " from " + sourceName, () =>
                {
                    CopyExternalSkill(targetSkill, extracted, scope, destRank, srcRank);
                    var detail = scope == ExternalCardCopyScope.FullAllEntries ? "all ranks (R1–R3) + base settings"
                        : scope == ExternalCardCopyScope.SingleEntry ? "R" + srcRank + " → R" + destRank
                        : "descriptions & wording (R1–R3)";
                    SetStatus("Copied " + detail + " from " + sourceName + " into Skill " + targetSkill.Slot + " (applied live to Skill SO; Ctrl+Z undoes).");
                }, true);
            });
            copyBtn.name = "studio-external-skill-copy-button";
            copyBtn.SetEnabled(previewSource != null && readError == null);
        }

        private void BuildExternalUltimateCopy(VisualElement parent, CharacterDefinition targetCharacter, UltimateCardSO currentAsset)
        {
            var box = Node(parent, "EXTERNAL COPY · ULTIMATE SO DATA");
            box.name = "studio-external-ultimate-copy";
            Body(box, "Copy internal actions, base settings, descriptions, wording & all levels (C0–C5) from another UltimateCardSO. Destination artwork, character identity and Damage Animation stay intact.", "studio-subtle");

            var presets = RegisteredUltimatePresets(currentAsset);
            if (presets.Count > 0)
            {
                const string placeholder = "Pick from registered character…";
                var labels = new List<string> { placeholder };
                labels.AddRange(presets.Select(p => p.label));
                var matched = presets.FirstOrDefault(p => p.asset == _externalUltimateCopyAsset);
                var picker = new PopupField<string>("Quick pick character", labels, matched.asset != null ? matched.label : placeholder)
                {
                    name = "studio-external-ultimate-preset"
                };
                picker.RegisterValueChangedCallback(e =>
                {
                    var found = presets.FirstOrDefault(p => p.label == e.newValue);
                    if (found.asset == null) return;
                    _externalUltimateCopyAsset = found.asset;
                    Rebuild();
                });
                box.Add(picker);
            }

            var sourceField = new ObjectField("Source UltimateCardSO")
            {
                objectType = typeof(UltimateCardSO),
                allowSceneObjects = false,
                value = _externalUltimateCopyAsset,
                name = "studio-external-ultimate-source"
            };
            sourceField.RegisterValueChangedCallback(e =>
            {
                _externalUltimateCopyAsset = e.newValue as UltimateCardSO;
                Rebuild();
            });
            box.Add(sourceField);

            UltimateCardCopyData previewSource = null;
            string readError = null;
            if (_externalUltimateCopyAsset != null)
            {
                try { previewSource = ExtractUltimateFromAsset(_externalUltimateCopyAsset); }
                catch (Exception ex) { readError = ex.Message; }
            }

            if (_externalUltimateCopyAsset == null)
                Body(box, "Drag any UltimateCardSO or choose a character above to copy its ultimate data.", "studio-subtle");
            else if (readError != null)
                Body(box, "Cannot read source UltimateCardSO: " + readError, "studio-warning");
            else
            {
                var wordingCount = previewSource.Tiers.Count(t => t?.Wording != null);
                var sameNote = _externalUltimateCopyAsset == currentAsset ? " · same SO as current ultimate" : "";
                Body(box,
                    (_externalUltimateCopyAsset.ultimateName ?? _externalUltimateCopyAsset.name) +
                    " · " + previewSource.Category + " · " + previewSource.TargetScope +
                    " · " + previewSource.Tiers.Count + " level(s) · " + wordingCount + " authored wording(s)" + sameNote,
                    "studio-code");
            }

            var scopeChoices = new List<string>
            {
                "All levels (C0–C5) + base settings",
                "Current level only (C" + _kitTier + " ← external level)",
                "Descriptions & wording only (all levels)"
            };
            var scopeField = new PopupField<string>("Copy scope", scopeChoices, (int)_externalUltimateCopyScope)
            {
                name = "studio-external-ultimate-scope"
            };
            scopeField.RegisterValueChangedCallback(e =>
            {
                _externalUltimateCopyScope = (ExternalCardCopyScope)scopeField.index;
                Rebuild();
            });
            box.Add(scopeField);

            if (_externalUltimateCopyScope == ExternalCardCopyScope.SingleEntry)
            {
                _externalUltimateSourceTier = Mathf.Clamp(_externalUltimateSourceTier, 0, 5);
                var tierChoices = Enumerable.Range(0, 6).Select(i => "C" + i).ToList();
                var srcTierField = new PopupField<string>("External source level", tierChoices, _externalUltimateSourceTier)
                {
                    name = "studio-external-ultimate-source-tier"
                };
                srcTierField.RegisterValueChangedCallback(e => _externalUltimateSourceTier = srcTierField.index);
                box.Add(srcTierField);
            }

            var copyBtn = Button(box, "Copy from Ultimate SO", () =>
            {
                if (_externalUltimateCopyAsset == null) return;
                var extracted = ExtractUltimateFromAsset(_externalUltimateCopyAsset);
                var scope = _externalUltimateCopyScope;
                var destTier = _kitTier;
                var srcTier = Mathf.Clamp(_externalUltimateSourceTier, 0, 5);
                var sourceName = string.IsNullOrWhiteSpace(_externalUltimateCopyAsset.ultimateName) ? _externalUltimateCopyAsset.name : _externalUltimateCopyAsset.ultimateName;
                Edit("External copy Ultimate from " + sourceName, () =>
                {
                    CopyExternalUltimate(targetCharacter, extracted, scope, destTier, srcTier);
                    var detail = scope == ExternalCardCopyScope.FullAllEntries ? "all levels (C0–C5) + base settings"
                        : scope == ExternalCardCopyScope.SingleEntry ? "C" + srcTier + " → C" + destTier
                        : "descriptions & wording (C0–C5)";
                    SetStatus("Copied " + detail + " from " + sourceName + " into Ultimate (applied live to Ultimate SO; Ctrl+Z undoes).");
                }, true);
            });
            copyBtn.name = "studio-external-ultimate-copy-button";
            copyBtn.SetEnabled(previewSource != null && readError == null);
        }

        private static List<(string label, SkillCardSO asset)> RegisteredSkillPresets(SkillCardSO exclude)
        {
            var results = new List<(string label, SkillCardSO asset)>();
            var seen = new HashSet<SkillCardSO>();
            foreach (var character in CharacterObjectRegistrySO.LoadAll()
                .Where(c => c != null)
                .OrderBy(c => c.FighterName ?? c.name, StringComparer.OrdinalIgnoreCase))
            {
                var name = string.IsNullOrWhiteSpace(character.FighterName) ? character.name : character.FighterName;
                if (character.Skill1 != null && character.Skill1 != exclude && seen.Add(character.Skill1))
                    results.Add((name + " · Skill 1" + (string.IsNullOrWhiteSpace(character.Skill1.cardName) ? "" : " (" + character.Skill1.cardName + ")"), character.Skill1));
                if (character.Skill2 != null && character.Skill2 != exclude && seen.Add(character.Skill2))
                    results.Add((name + " · Skill 2" + (string.IsNullOrWhiteSpace(character.Skill2.cardName) ? "" : " (" + character.Skill2.cardName + ")"), character.Skill2));
            }
            return results;
        }

        private static List<(string label, UltimateCardSO asset)> RegisteredUltimatePresets(UltimateCardSO exclude)
        {
            var results = new List<(string label, UltimateCardSO asset)>();
            var seen = new HashSet<UltimateCardSO>();
            foreach (var character in CharacterObjectRegistrySO.LoadAll()
                .Where(c => c != null)
                .OrderBy(c => c.FighterName ?? c.name, StringComparer.OrdinalIgnoreCase))
            {
                var name = string.IsNullOrWhiteSpace(character.FighterName) ? character.name : character.FighterName;
                if (character.Ultimate != null && character.Ultimate != exclude && seen.Add(character.Ultimate))
                    results.Add((name + " · Ultimate" + (string.IsNullOrWhiteSpace(character.Ultimate.ultimateName) ? "" : " (" + character.Ultimate.ultimateName + ")"), character.Ultimate));
            }
            return results;
        }

        internal static SkillDefinition ExtractSkillFromAsset(SkillCardSO card)
        {
            if (card == null) throw new ArgumentNullException(nameof(card));
            if (card.statusVisuals != null)
                foreach (var visual in card.statusVisuals) StatusVisualData.Register(visual);

            if (card.StudioOwned)
            {
                var authored = card.CreateStudioDefinition().Clone();
                if (authored.DamageAnimation == null) authored.DamageAnimation = FirstDamageAnimation(authored.Ranks?.Select(r => r?.Effect));
                CardRules.ApplySharedSkillSettings(authored);
                return authored;
            }

            if (card.ranks == null || card.ranks.Count == 0 || card.ranks[0] == null)
                throw new InvalidOperationException("SkillCardSO has no rank data.");

            var firstEffect = card.ranks[0].runtimeEffect;
            var skill = new SkillDefinition
            {
                Id = card.name,
                Slot = 1,
                HasAuthoredCategory = true,
                Category = ConvertSkillType(card.ranks[0].skillType),
                TargetScope = firstEffect?.Target ?? EffectTargetScope.SelectedEnemy,
                DamageAnimation = FirstDamageAnimation(card.ranks.Select(r => r?.runtimeEffect)),
                SourceTarget = firstEffect?.Target.ToString(),
                SourceType = card.ranks[0].skillType.ToString()
            };

            for (var i = 0; i < card.ranks.Count; i++)
            {
                var rank = card.ranks[i];
                if (rank == null || rank.runtimeEffect == null) continue;
                var effect = rank.runtimeEffect.Clone();
                SanitizeCopiedEffect(effect);
                skill.Ranks.Add(new SkillRankDefinition
                {
                    Rank = i + 1,
                    HasCardKind = true,
                    Category = ConvertSkillType(rank.skillType),
                    HasTargetOverride = effect.Target != skill.TargetScope,
                    TargetScope = effect.Target,
                    Effect = effect,
                    Description = CardDescriptionText.Format(rank.description, effect, rank.Wording),
                    Wording = rank.Wording?.Clone(),
                    SourceDescription = rank.description,
                    Provenance = SourceProvenance.Supplied
                });
            }

            if (skill.Ranks.Count == 0)
                throw new InvalidOperationException("SkillCardSO has no valid ranks with runtime effects.");
            CardRules.ApplySharedSkillSettings(skill);
            return skill;
        }

        internal static UltimateCardCopyData ExtractUltimateFromAsset(UltimateCardSO card)
        {
            if (card == null) throw new ArgumentNullException(nameof(card));
            if (card.statusVisuals != null)
                foreach (var visual in card.statusVisuals) StatusVisualData.Register(visual);

            var data = new UltimateCardCopyData();
            if (card.StudioOwned)
            {
                var tiers = card.CreateStudioDefinition();
                if (tiers == null || tiers.Count == 0)
                    throw new InvalidOperationException("UltimateCardSO has no tier data.");
                data.Tiers = tiers.Where(t => t != null).Select(t => t.Clone()).OrderBy(t => t.Tier).ToList();
                if (card.HasStudioCardSettings)
                {
                    data.HasCardSettings = true;
                    data.Category = card.StudioCategory;
                    data.TargetScope = card.StudioTargetScope;
                    data.DamageAnimation = card.StudioDamageAnimation?.Clone();
                }
                else
                {
                    var baseTier = data.Tiers.FirstOrDefault(t => t.Tier == 0) ?? data.Tiers[0];
                    data.HasCardSettings = false;
                    data.Category = baseTier.Category;
                    data.TargetScope = baseTier.Effect?.Target ?? EffectTargetScope.SelectedEnemy;
                    data.DamageAnimation = null;
                }
                return data;
            }

            if (card.levels == null || card.levels.Count == 0)
                throw new InvalidOperationException("UltimateCardSO has no constellation tier data.");

            for (var i = 0; i < card.levels.Count; i++)
            {
                var level = card.levels[i];
                if (level == null || level.runtimeEffect == null) continue;
                var effect = level.runtimeEffect.Clone();
                SanitizeCopiedEffect(effect);
                data.Tiers.Add(new UltimateTierDefinition
                {
                    Tier = level.level,
                    Category = ConvertSkillType(level.skillType),
                    SourceLabel = card.ultimateName,
                    Description = CardDescriptionText.Format(level.description, effect, level.Wording, level.level),
                    Wording = level.Wording?.Clone(),
                    SourceDescription = level.description,
                    Effect = effect,
                    Provenance = SourceProvenance.Supplied
                });
            }

            if (data.Tiers.Count == 0)
                throw new InvalidOperationException("UltimateCardSO has no valid constellation levels.");

            data.Tiers.Sort((a, b) => a.Tier.CompareTo(b.Tier));
            var c0 = data.Tiers.FirstOrDefault(t => t.Tier == 0) ?? data.Tiers[0];
            data.HasCardSettings = true;
            data.Category = c0.Category;
            data.TargetScope = c0.Effect?.Target ?? EffectTargetScope.SelectedEnemy;
            data.DamageAnimation = FirstDamageAnimation(c0.Effect);
            return data;
        }

        internal static void CopyExternalSkill(
            SkillDefinition targetSkill,
            SkillDefinition sourceSkill,
            ExternalCardCopyScope scope,
            int targetRank = 1,
            int sourceRank = 1)
        {
            if (targetSkill == null) throw new ArgumentNullException(nameof(targetSkill));
            if (sourceSkill == null) throw new ArgumentNullException(nameof(sourceSkill));
            if (sourceSkill.Ranks == null || sourceSkill.Ranks.Count == 0)
                throw new InvalidOperationException("Source skill has no ranks to copy.");

            if (targetSkill.Ranks == null) targetSkill.Ranks = new List<SkillRankDefinition>();

            if (scope == ExternalCardCopyScope.FullAllEntries)
            {
                // Preserve destination identity (Id & Slot), Variants, and Damage Animation;
                // deep-copy Category, Target, and all ranks (R1-R3).
                var preservedAnimation = targetSkill.DamageAnimation?.Clone()
                    ?? FirstDamageAnimation(targetSkill.Ranks?.Select(r => r?.Effect));
                targetSkill.Category = sourceSkill.Category;
                targetSkill.HasAuthoredCategory = sourceSkill.HasAuthoredCategory;
                targetSkill.TargetScope = sourceSkill.TargetScope;
                targetSkill.DamageAnimation = preservedAnimation;
                targetSkill.SourceTarget = sourceSkill.SourceTarget;
                targetSkill.SourceType = sourceSkill.SourceType;
                targetSkill.Ranks = sourceSkill.Ranks
                    .Where(r => r != null)
                    .Select(r =>
                    {
                        var copy = r.Clone();
                        ApplyPreservedDamageAnimation(copy.Effect, preservedAnimation);
                        return copy;
                    })
                    .OrderBy(r => r.Rank)
                    .ToList();
                CardRules.ApplySharedSkillSettings(targetSkill);
                return;
            }

            if (scope == ExternalCardCopyScope.SingleEntry)
            {
                if (targetRank < 1 || targetRank > 3) throw new ArgumentOutOfRangeException(nameof(targetRank));
                if (sourceRank < 1 || sourceRank > 3) throw new ArgumentOutOfRangeException(nameof(sourceRank));
                var sourceEntry = sourceSkill.Ranks.FirstOrDefault(r => r?.Rank == sourceRank);
                if (sourceEntry == null)
                    throw new InvalidOperationException("Source skill does not define R" + sourceRank + ".");

                var preservedAnimation = targetSkill.DamageAnimation?.Clone()
                    ?? FirstDamageAnimation(targetSkill.Ranks?.Select(r => r?.Effect));
                var copy = sourceEntry.Clone();
                copy.Rank = targetRank;
                var sharedTarget = CardRules.ResolveTargetScope(targetSkill);
                copy.TargetScope = sharedTarget;
                ApplyPreservedDamageAnimation(copy.Effect, preservedAnimation);
                CardRules.ApplySharedDamageSettings(copy.Effect, sharedTarget, preservedAnimation);
                var existingIndex = targetSkill.Ranks.FindIndex(r => r?.Rank == targetRank);
                if (existingIndex >= 0) targetSkill.Ranks[existingIndex] = copy;
                else targetSkill.Ranks.Add(copy);
                targetSkill.Ranks.Sort((a, b) => (a?.Rank ?? -1).CompareTo(b?.Rank ?? -1));
                return;
            }

            if (scope == ExternalCardCopyScope.DescriptionsAndWordingOnly)
            {
                foreach (var src in sourceSkill.Ranks.Where(r => r != null))
                {
                    var dst = targetSkill.Ranks.FirstOrDefault(r => r?.Rank == src.Rank);
                    if (dst == null) continue;
                    dst.Description = src.Description;
                    dst.SourceDescription = src.SourceDescription;
                    dst.Wording = src.Wording?.Clone();
                }
            }
        }

        internal static void CopyExternalUltimate(
            CharacterDefinition targetCharacter,
            UltimateCardCopyData source,
            ExternalCardCopyScope scope,
            int targetTier = 0,
            int sourceTier = 0)
        {
            if (targetCharacter == null) throw new ArgumentNullException(nameof(targetCharacter));
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (source.Tiers == null || source.Tiers.Count == 0)
                throw new InvalidOperationException("Source ultimate has no levels to copy.");

            if (targetCharacter.UltimateTiers == null) targetCharacter.UltimateTiers = new List<UltimateTierDefinition>();

            var preservedUltimateAnimation = targetCharacter.HasUltimateCardSettings
                ? targetCharacter.UltimateDamageAnimation?.Clone()
                : FirstDamageAnimation(targetCharacter.UltimateTiers?.Select(t => t?.Effect));

            if (scope == ExternalCardCopyScope.FullAllEntries)
            {
                // Preserve destination Damage Animation; copy Category, Target, and all tiers (C0-C5).
                targetCharacter.HasUltimateCardSettings = source.HasCardSettings || preservedUltimateAnimation != null;
                targetCharacter.UltimateCategory = source.Category;
                targetCharacter.UltimateTargetScope = source.TargetScope;
                targetCharacter.UltimateDamageAnimation = preservedUltimateAnimation;
                targetCharacter.UltimateTiers = source.Tiers
                    .Where(t => t != null)
                    .Select(t =>
                    {
                        var copy = t.Clone();
                        ApplyPreservedDamageAnimation(copy.Effect, preservedUltimateAnimation);
                        return copy;
                    })
                    .OrderBy(t => t.Tier)
                    .ToList();
                return;
            }

            if (scope == ExternalCardCopyScope.SingleEntry)
            {
                if (targetTier < 0 || targetTier > 5) throw new ArgumentOutOfRangeException(nameof(targetTier));
                if (sourceTier < 0 || sourceTier > 5) throw new ArgumentOutOfRangeException(nameof(sourceTier));
                var sourceEntry = source.Tiers.FirstOrDefault(t => t?.Tier == sourceTier);
                if (sourceEntry == null)
                    throw new InvalidOperationException("Source ultimate does not define C" + sourceTier + ".");

                var copy = sourceEntry.Clone();
                copy.Tier = targetTier;
                ApplyPreservedDamageAnimation(copy.Effect, preservedUltimateAnimation);
                var existingIndex = targetCharacter.UltimateTiers.FindIndex(t => t?.Tier == targetTier);
                if (existingIndex >= 0) targetCharacter.UltimateTiers[existingIndex] = copy;
                else targetCharacter.UltimateTiers.Add(copy);
                targetCharacter.UltimateTiers.Sort((a, b) => (a?.Tier ?? -1).CompareTo(b?.Tier ?? -1));
                return;
            }

            if (scope == ExternalCardCopyScope.DescriptionsAndWordingOnly)
            {
                foreach (var src in source.Tiers.Where(t => t != null))
                {
                    var dst = targetCharacter.UltimateTiers.FirstOrDefault(t => t?.Tier == src.Tier);
                    if (dst == null) continue;
                    dst.SourceLabel = src.SourceLabel;
                    dst.Description = src.Description;
                    dst.SourceDescription = src.SourceDescription;
                    dst.Wording = src.Wording?.Clone();
                }
            }
        }

        private static void ApplyPreservedDamageAnimation(EffectDefinition effect, DamageAttackDefinition preserved)
        {
            if (effect == null) return;
            if (effect.Kind == EffectKind.Damage && effect.DamageRecipe == null)
                effect.Attack = preserved?.Clone();
            if (effect.Sequence == null) return;
            foreach (var step in effect.Sequence)
                if (step?.Effect?.Kind == EffectKind.Damage && step.Effect.DamageRecipe == null)
                    step.Effect.Attack = preserved?.Clone();
        }

        private static CardCategory ConvertSkillType(SkillType value) => value switch
        {
            SkillType.Buff => CardCategory.Buff,
            SkillType.Debuff => CardCategory.Debuff,
            SkillType.Stance => CardCategory.Stance,
            SkillType.Heal => CardCategory.Recovery,
            SkillType.DebuffAtk => CardCategory.AttackDebuff,
            _ => CardCategory.Attack
        };

        private static void SanitizeCopiedEffect(EffectOperationDefinition effect)
        {
            if (effect == null) return;
            if (effect.StatusRecipe != null && !string.IsNullOrWhiteSpace(effect.StatusRecipe.Id))
                effect.StatusRecipe.NormalizePolarity();
            if (effect is EffectDefinition root && root.Sequence != null)
            {
                foreach (var step in root.Sequence)
                    if (step?.Effect != null) SanitizeCopiedEffect(step.Effect);
            }
        }
    }
}
#endif
