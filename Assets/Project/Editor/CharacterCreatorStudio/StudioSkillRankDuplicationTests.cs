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
    public sealed class StudioSkillRankDuplicationTests
    {
        private static SkillDefinition Fixture()
        {
            var skill = new SkillDefinition
            {
                Id = "test.skill.1",
                Slot = 1,
                Category = CardCategory.Attack,
                TargetScope = EffectTargetScope.AllEnemies
            };
            for (var i = 1; i <= 3; i++)
                skill.Ranks.Add(new SkillRankDefinition
                {
                    Rank = i,
                    TargetScope = EffectTargetScope.AllEnemies,
                    Description = "Original R" + i,
                    Effect = new EffectDefinition { Target = EffectTargetScope.AllEnemies }
                });
            var source = skill.Ranks[1];
            source.HasCardKind = true;
            source.Category = CardCategory.AttackDebuff;
            source.Description = "Custom description";
            source.SourceDescription = "Source description";
            source.Wording = new AuthoredDescription
            {
                Text = "Deal {damage}% damage",
                KeywordNotes = "Status notes",
                Highlights = new List<DescriptionHighlight> { new DescriptionHighlight { Text = "damage" } }
            };
            source.Effect.Id = "main";
            source.Effect.Conditions.Add(new EffectConditionDefinition
            {
                Kind = EffectConditionKind.Always,
                Children = new List<EffectConditionDefinition> { new EffectConditionDefinition { Kind = EffectConditionKind.Always } }
            });
            source.Effect.TargetingRules.Add(new CardTargetingRuleDefinition
            {
                Id = "targeting",
                Conditions = new List<EffectConditionDefinition> { new EffectConditionDefinition { Kind = EffectConditionKind.Always } }
            });
            source.Effect.Batches.Add(new CardEffectBatchDefinition { Id = "batch", ApplyChanceBp = 7500 });
            source.Effect.Sequence.Add(new CardEffectStep
            {
                Timing = CardEffectTiming.AfterAction,
                BatchId = "batch",
                Effect = new EffectOperationDefinition
                {
                    Id = "status",
                    Kind = EffectKind.ApplyStatus,
                    StatusApplyChanceBp = 6500,
                    Conditions = new List<EffectConditionDefinition> { new EffectConditionDefinition { Kind = EffectConditionKind.Always } },
                    StatusRecipe = new StatusRecipeDefinition
                    {
                        Id = "test.status",
                        Tags = new List<string> { "tag" },
                        Modifiers = new List<StatModifierDefinition> { new StatModifierDefinition { Amount = 1200 } }
                    }
                }
            });
            return skill;
        }

        [Test]
        public void CopiesFullRankAndKeepsSourceAndUnselectedRanks()
        {
            var skill = Fixture();
            var original = skill.Ranks.Select(SnapshotJson.Serialize).ToArray();
            CharacterCreatorStudioWindow.CopySkillRanks(skill, 2, 3);
            var copy = skill.Ranks[2];
            Assert.AreEqual(3, copy.Rank);
            var expected = skill.Ranks[1].Clone();
            expected.Rank = 3;
            Assert.AreEqual(SnapshotJson.Serialize(expected), SnapshotJson.Serialize(copy));
            Assert.AreEqual(copy.Effect.Batches[0].Id, copy.Effect.Sequence[0].BatchId);
            Assert.AreEqual(original[0], SnapshotJson.Serialize(skill.Ranks[0]));
            Assert.AreEqual(original[1], SnapshotJson.Serialize(skill.Ranks[1]));
        }

        [Test]
        public void CopiesToAllOtherRanksWithoutSharingMutableData()
        {
            var skill = Fixture();
            var original = SnapshotJson.Serialize(skill.Ranks[1]);
            CharacterCreatorStudioWindow.CopySkillRanks(skill, 2, 1, 3);
            var target = skill.Ranks[2];
            target.Effect.Conditions[0].Children[0].Threshold = 99;
            target.Effect.TargetingRules[0].Conditions[0].Threshold = 99;
            target.Effect.Batches[0].ApplyChanceBp = 1;
            target.Effect.Sequence[0].Effect.Conditions[0].Threshold = 99;
            target.Effect.Sequence[0].Effect.StatusRecipe.Modifiers[0].Amount = 1;
            target.Effect.Sequence[0].Effect.StatusRecipe.Tags.Add("changed");
            target.Wording.Highlights[0].Text = "changed";
            Assert.AreEqual(original, SnapshotJson.Serialize(skill.Ranks[1]));
            foreach (var rank in skill.Ranks.Where(r => r.Rank != 3))
            {
                var normalized = rank.Clone();
                normalized.Rank = 2;
                Assert.AreEqual(original, SnapshotJson.Serialize(normalized), "R" + rank.Rank + " must own an independent copy.");
            }
        }

        [Test]
        public void CreatesMissingDestinationAndReplacesRatherThanAppends()
        {
            var skill = Fixture();
            skill.Ranks.RemoveAt(2);
            CharacterCreatorStudioWindow.CopySkillRanks(skill, 2, 3, 3);
            CharacterCreatorStudioWindow.CopySkillRanks(skill, 2, 3);
            CollectionAssert.AreEqual(Enumerable.Range(1, 3), skill.Ranks.Select(r => r.Rank));
            Assert.AreEqual(1, skill.Ranks[2].Effect.Sequence.Count);
            Assert.AreEqual(1, skill.Ranks[2].Effect.Batches.Count);
        }

        [Test]
        public void NormalizesCopiedSharedTargetAndDamageAnimation()
        {
            var skill = Fixture();
            skill.TargetScope = EffectTargetScope.AllEnemies;
            skill.DamageAnimation = new DamageAttackDefinition { HitCount = 4, Range = AttackRange.Long };
            skill.Ranks[1].TargetScope = EffectTargetScope.SelectedEnemy;
            skill.Ranks[1].Effect.Kind = EffectKind.Damage;
            skill.Ranks[1].Effect.Target = EffectTargetScope.SelectedEnemy;
            skill.Ranks[1].Effect.Attack = new DamageAttackDefinition { HitCount = 1, Range = AttackRange.Close };
            var sourceBefore = SnapshotJson.Serialize(skill.Ranks[1]);

            CharacterCreatorStudioWindow.CopySkillRanks(skill, 2, 3);

            Assert.AreEqual(sourceBefore, SnapshotJson.Serialize(skill.Ranks[1]));
            Assert.AreEqual(EffectTargetScope.AllEnemies, skill.Ranks[2].TargetScope);
            Assert.AreEqual(EffectTargetScope.AllEnemies, skill.Ranks[2].Effect.Target);
            Assert.AreEqual(4, skill.Ranks[2].Effect.Attack.HitCount);
            Assert.AreEqual(AttackRange.Long, skill.Ranks[2].Effect.Attack.Range);
        }

        [Test]
        public void RejectsInvalidTargetsBeforeChangingAnyRank()
        {
            var skill = Fixture();
            var original = SnapshotJson.Serialize(skill);
            Assert.Throws<ArgumentException>(() => CharacterCreatorStudioWindow.CopySkillRanks(skill, 2, 1, 2));
            Assert.Throws<ArgumentException>(() => CharacterCreatorStudioWindow.CopySkillRanks(skill, 2, 1, 4));
            Assert.Throws<ArgumentException>(() => CharacterCreatorStudioWindow.CopySkillRanks(skill, 2, 0));
            Assert.Throws<ArgumentException>(() => CharacterCreatorStudioWindow.CopySkillRanks(skill, 2));
            Assert.AreEqual(original, SnapshotJson.Serialize(skill));
            skill.Ranks.RemoveAt(1);
            Assert.Throws<InvalidOperationException>(() => CharacterCreatorStudioWindow.CopySkillRanks(skill, 2, 1));
        }

        [Test]
        public void DuplicatedRanksSurviveNativeRoundtrip()
        {
            var source = AssetDatabase.LoadAssetAtPath<CharacterObject>(
                "Assets/Project/Data/Character/Pre-Release_Phase/PR_KOF/kensou98.asset");
            Assert.IsNotNull(source);
            var character = CharacterObjectCatalogBuilder.CreateDefinition(source);
            character.Skills[0].Ranks[0].Wording = Fixture().Ranks[1].Wording.Clone();
            CharacterCreatorStudioWindow.CopySkillRanks(character.Skills[0], 1, 2, 3);
            StudioProductionBridge.ValidateNativeRoundtrip(source, character, "skill-rank-duplication-test");
        }
    }
}
#endif
