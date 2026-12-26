#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Content;
using FightingAllstar.Presentation.Content;
using NUnit.Framework;
using UnityEditor;

namespace FightingAllstar.EditorTools.CharacterCreatorStudio
{
    public sealed class StudioExternalCardCopyTests
    {
        private static SkillDefinition SourceSkillFixture()
        {
            var skill = new SkillDefinition
            {
                Id = "fighter.source.skill.2",
                Slot = 2,
                HasAuthoredCategory = true,
                Category = CardCategory.AttackDebuff,
                TargetScope = EffectTargetScope.AllEnemies,
                DamageAnimation = new DamageAttackDefinition { HitCount = 3, Range = AttackRange.Long }
            };
            for (var r = 1; r <= 3; r++)
            {
                skill.Ranks.Add(new SkillRankDefinition
                {
                    Rank = r,
                    HasCardKind = true,
                    Category = CardCategory.AttackDebuff,
                    TargetScope = EffectTargetScope.AllEnemies,
                    Description = "Source desc R" + r,
                    SourceDescription = "Source original R" + r,
                    Wording = new AuthoredDescription
                    {
                        Text = "Deal <color=#FBBF24><b>" + (100 * r) + "%</b></color> damage.",
                        AutomaticKeywords = false,
                        KeywordNotes = "※Ignite: Custom note R" + r,
                        Highlights = new List<DescriptionHighlight> { new DescriptionHighlight { Text = "Ignite", Role = DescriptionHighlightRole.Keyword } }
                    },
                    Effect = new EffectDefinition
                    {
                        Id = "src.r" + r,
                        Kind = EffectKind.Damage,
                        Target = EffectTargetScope.AllEnemies,
                        CoefficientBp = 10000 * r,
                        Sequence = new List<CardEffectStep>
                        {
                            new CardEffectStep
                            {
                                Timing = CardEffectTiming.AfterAction,
                                Effect = new EffectStepDefinition
                                {
                                    Id = "src.step." + r,
                                    Kind = EffectKind.ApplyStatus,
                                    Target = EffectTargetScope.AllEnemies,
                                    StatusDurationOverride = 2,
                                    StatusRecipe = new StatusRecipeDefinition { Id = "status.debuff.ignite", NameKey = "Ignite", Polarity = StatusPolarity.Debuff, DefaultDuration = 2 }
                                }
                            }
                        }
                    }
                });
            }
            return skill;
        }

        private static SkillDefinition TargetSkillFixture()
        {
            var skill = new SkillDefinition
            {
                Id = "fighter.target.skill.1",
                Slot = 1,
                Category = CardCategory.Buff,
                TargetScope = EffectTargetScope.Self,
                DamageAnimation = new DamageAttackDefinition { HitCount = 1, Range = AttackRange.Close }
            };
            for (var r = 1; r <= 3; r++)
            {
                skill.Ranks.Add(new SkillRankDefinition
                {
                    Rank = r,
                    TargetScope = EffectTargetScope.Self,
                    Description = "Target old R" + r,
                    Effect = new EffectDefinition { Id = "tgt.r" + r, Kind = EffectKind.Heal, Target = EffectTargetScope.Self, HealCoefficientBp = 5000 * r }
                });
            }
            return skill;
        }

        private static UltimateCardCopyData SourceUltimateFixture()
        {
            var data = new UltimateCardCopyData
            {
                HasCardSettings = true,
                Category = CardCategory.AttackDebuff,
                TargetScope = EffectTargetScope.AllEnemies,
                DamageAnimation = new DamageAttackDefinition { HitCount = 5, Range = AttackRange.Long }
            };
            for (var c = 0; c <= 5; c++)
            {
                data.Tiers.Add(new UltimateTierDefinition
                {
                    Tier = c,
                    Category = CardCategory.AttackDebuff,
                    SourceLabel = "Source Ult C" + c,
                    Description = "Source ult desc C" + c,
                    SourceDescription = "Source ult orig C" + c,
                    Wording = new AuthoredDescription { Text = "Ult C" + c, AutomaticKeywords = false, KeywordNotes = "※Note C" + c },
                    Effect = new EffectDefinition { Id = "src.ult." + c, Kind = EffectKind.Damage, Target = EffectTargetScope.AllEnemies, CoefficientBp = 30000 + c * 3000 }
                });
            }
            return data;
        }

        [Test]
        public void ExternalSkillFullCopyPreservesTargetIdentityAndDeepClones()
        {
            var source = SourceSkillFixture();
            var target = TargetSkillFixture();
            var sourceSnapshot = SnapshotJson.Serialize(source);

            CharacterCreatorStudioWindow.CopyExternalSkill(target, source, ExternalCardCopyScope.FullAllEntries);

            Assert.AreEqual("fighter.target.skill.1", target.Id);
            Assert.AreEqual(1, target.Slot);
            Assert.AreEqual(CardCategory.AttackDebuff, target.Category);
            Assert.AreEqual(EffectTargetScope.AllEnemies, target.TargetScope);
            Assert.AreEqual(1, target.DamageAnimation.HitCount);
            Assert.AreEqual(AttackRange.Close, target.DamageAnimation.Range);
            Assert.AreEqual(1, target.Ranks[2].Effect.Attack.HitCount);
            Assert.AreEqual(AttackRange.Close, target.Ranks[2].Effect.Attack.Range);
            Assert.AreEqual(3, target.Ranks.Count);
            Assert.AreEqual("※Ignite: Custom note R3", target.Ranks[2].Wording.KeywordNotes);
            Assert.AreEqual(30000, target.Ranks[2].Effect.CoefficientBp);

            // Mutating target must never affect source.
            target.Ranks[2].Wording.KeywordNotes = "Mutated";
            target.Ranks[2].Effect.Sequence[0].Effect.StatusRecipe.DefaultDuration = 99;
            target.DamageAnimation.HitCount = 9;
            Assert.AreEqual(sourceSnapshot, SnapshotJson.Serialize(source));
        }

        [Test]
        public void ExternalSkillSingleRankAndDescriptionsOnlyWorkCleanly()
        {
            var source = SourceSkillFixture();
            var target = TargetSkillFixture();
            var oldR1 = SnapshotJson.Serialize(target.Ranks[0]);

            CharacterCreatorStudioWindow.CopyExternalSkill(target, source, ExternalCardCopyScope.SingleEntry, targetRank: 2, sourceRank: 3);
            Assert.AreEqual(oldR1, SnapshotJson.Serialize(target.Ranks[0]));
            Assert.AreEqual(2, target.Ranks[1].Rank);
            Assert.AreEqual(30000, target.Ranks[1].Effect.CoefficientBp);
            Assert.AreEqual(EffectTargetScope.Self, target.Ranks[1].TargetScope);

            var target2 = TargetSkillFixture();
            CharacterCreatorStudioWindow.CopyExternalSkill(target2, source, ExternalCardCopyScope.DescriptionsAndWordingOnly);
            Assert.AreEqual(EffectKind.Heal, target2.Ranks[0].Effect.Kind);
            Assert.AreEqual("Source desc R1", target2.Ranks[0].Description);
            Assert.AreEqual("※Ignite: Custom note R2", target2.Ranks[1].Wording.KeywordNotes);
        }

        [Test]
        public void ExternalUltimateCopySupportsAllScopesAndDeepClones()
        {
            var source = SourceUltimateFixture();
            var sourceSnapshot = SnapshotJson.Serialize(source);
            var target = new CharacterDefinition
            {
                HasUltimateCardSettings = true,
                UltimateDamageAnimation = new DamageAttackDefinition { HitCount = 2, Range = AttackRange.Close }
            };
            for (var c = 0; c <= 5; c++)
                target.UltimateTiers.Add(new UltimateTierDefinition { Tier = c, Description = "Old C" + c, Effect = new EffectDefinition { Kind = EffectKind.Heal } });

            CharacterCreatorStudioWindow.CopyExternalUltimate(target, source, ExternalCardCopyScope.FullAllEntries);
            Assert.IsTrue(target.HasUltimateCardSettings);
            Assert.AreEqual(CardCategory.AttackDebuff, target.UltimateCategory);
            Assert.AreEqual(EffectTargetScope.AllEnemies, target.UltimateTargetScope);
            Assert.AreEqual(2, target.UltimateDamageAnimation.HitCount);
            Assert.AreEqual(AttackRange.Close, target.UltimateDamageAnimation.Range);
            Assert.AreEqual(2, target.UltimateTiers[5].Effect.Attack.HitCount);
            Assert.AreEqual(6, target.UltimateTiers.Count);
            Assert.AreEqual("※Note C5", target.UltimateTiers[5].Wording.KeywordNotes);

            target.UltimateTiers[5].Wording.KeywordNotes = "Changed";
            target.UltimateDamageAnimation.HitCount = 1;
            Assert.AreEqual(sourceSnapshot, SnapshotJson.Serialize(source));

            var targetDescOnly = new CharacterDefinition();
            for (var c = 0; c <= 5; c++)
                targetDescOnly.UltimateTiers.Add(new UltimateTierDefinition { Tier = c, Description = "Old C" + c, Effect = new EffectDefinition { Kind = EffectKind.Heal, HealCoefficientBp = 1000 } });
            CharacterCreatorStudioWindow.CopyExternalUltimate(targetDescOnly, source, ExternalCardCopyScope.DescriptionsAndWordingOnly);
            Assert.AreEqual(EffectKind.Heal, targetDescOnly.UltimateTiers[0].Effect.Kind);
            Assert.AreEqual("Source ult desc C4", targetDescOnly.UltimateTiers[4].Description);
            Assert.AreEqual("※Note C4", targetDescOnly.UltimateTiers[4].Wording.KeywordNotes);
        }

        [Test]
        public void ExternalCopyFromRealCharacterAssetsSurvivesNativeRoundtrip()
        {
            var kensou = AssetDatabase.LoadAssetAtPath<CharacterObject>("Assets/Project/Data/Character/Pre-Release_Phase/PR_KOF/kensou98.asset");
            var heidern = AssetDatabase.LoadAssetAtPath<CharacterObject>("Assets/Project/Data/Character/Pre-Release_Phase/PR_KOF/heidern95.asset");
            if (kensou == null || heidern == null) return;

            var targetDef = CharacterObjectCatalogBuilder.CreateDefinition(kensou);
            var extSkill = CharacterCreatorStudioWindow.ExtractSkillFromAsset(heidern.Skill1);
            var extUlt = CharacterCreatorStudioWindow.ExtractUltimateFromAsset(heidern.Ultimate);

            CharacterCreatorStudioWindow.CopyExternalSkill(targetDef.Skills[0], extSkill, ExternalCardCopyScope.FullAllEntries);
            CharacterCreatorStudioWindow.CopyExternalUltimate(targetDef, extUlt, ExternalCardCopyScope.FullAllEntries);

            Assert.AreEqual(kensou.DefinitionId + ".skill.1", targetDef.Skills[0].Id);
            Assert.AreEqual(1, targetDef.Skills[0].Slot);
            StudioProductionBridge.ValidateNativeRoundtrip(kensou, targetDef, "external-card-copy-test");
        }
    }
}
#endif
