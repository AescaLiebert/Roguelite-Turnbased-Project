#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;
using FightingAllstar.Presentation.Content;
using NUnit.Framework;
using UnityEditor;

namespace FightingAllstar.EditorTools.CharacterCreatorStudio
{
    public sealed class StudioUltimateDuplicationTests
    {
        private static CharacterDefinition Fixture()
        {
            var character = new CharacterDefinition();
            for (var i = 0; i <= 5; i++)
                character.UltimateTiers.Add(new UltimateTierDefinition { Tier = i, Description = "Original C" + i, Effect = new EffectDefinition() });
            var source = character.UltimateTiers[2];
            source.SourceLabel = "Ultimate name";
            source.Description = "Custom description";
            source.SourceDescription = "Source description";
            source.Wording = new AuthoredDescription { Text = "Deal {damage}% damage", KeywordNotes = "Status notes",
                Highlights = new List<DescriptionHighlight> { new DescriptionHighlight { Text = "damage" } } };
            source.Effect.Id = "main";
            source.Effect.Conditions.Add(new EffectConditionDefinition { Kind = EffectConditionKind.Always,
                Children = new List<EffectConditionDefinition> { new EffectConditionDefinition { Kind = EffectConditionKind.Always } } });
            source.Effect.TargetingRules.Add(new CardTargetingRuleDefinition { Id = "targeting",
                Conditions = new List<EffectConditionDefinition> { new EffectConditionDefinition { Kind = EffectConditionKind.Always } } });
            source.Effect.Batches.Add(new CardEffectBatchDefinition { Id = "batch", ApplyChanceBp = 7500 });
            source.Effect.Sequence.Add(new CardEffectStep { Timing = CardEffectTiming.AfterAction, BatchId = "batch",
                Effect = new EffectOperationDefinition { Id = "status", Kind = EffectKind.ApplyStatus, StatusApplyChanceBp = 6500,
                    Conditions = new List<EffectConditionDefinition> { new EffectConditionDefinition { Kind = EffectConditionKind.Always } },
                    StatusRecipe = new StatusRecipeDefinition { Id = "test.status", Tags = new List<string> { "tag" },
                        Modifiers = new List<StatModifierDefinition> { new StatModifierDefinition { Amount = 1200 } } } } });
            return character;
        }

        [Test]
        public void CopiesFullLevelAndKeepsSourceAndUnselectedLevels()
        {
            var character = Fixture();
            var original = character.UltimateTiers.Select(SnapshotJson.Serialize).ToArray();
            CharacterCreatorStudioWindow.CopyUltimateLevels(character, 2, 5);
            var copy = character.UltimateTiers[5];
            Assert.AreEqual(5, copy.Tier);
            var expected = character.UltimateTiers[2].Clone(); expected.Tier = 5;
            Assert.AreEqual(SnapshotJson.Serialize(expected), SnapshotJson.Serialize(copy));
            Assert.AreEqual(copy.Effect.Batches[0].Id, copy.Effect.Sequence[0].BatchId);
            for (var i = 0; i < 5; i++) Assert.AreEqual(original[i], SnapshotJson.Serialize(character.UltimateTiers[i]));
        }

        [Test]
        public void CopiesToAllOtherLevelsWithoutSharingMutableData()
        {
            var character = Fixture();
            var original = SnapshotJson.Serialize(character.UltimateTiers[2]);
            CharacterCreatorStudioWindow.CopyUltimateLevels(character, 2, 0, 1, 3, 4, 5);
            var target = character.UltimateTiers[5];
            target.Effect.Conditions[0].Children[0].Threshold = 99;
            target.Effect.TargetingRules[0].Conditions[0].Threshold = 99;
            target.Effect.Batches[0].ApplyChanceBp = 1;
            target.Effect.Sequence[0].Effect.Conditions[0].Threshold = 99;
            target.Effect.Sequence[0].Effect.StatusRecipe.Modifiers[0].Amount = 1;
            target.Effect.Sequence[0].Effect.StatusRecipe.Tags.Add("changed");
            target.Wording.Highlights[0].Text = "changed";
            Assert.AreEqual(original, SnapshotJson.Serialize(character.UltimateTiers[2]));
            foreach (var tier in character.UltimateTiers.Where(t => t.Tier != 5))
            {
                var normalized = tier.Clone(); normalized.Tier = 2;
                Assert.AreEqual(original, SnapshotJson.Serialize(normalized), "C" + tier.Tier + " must own an independent copy.");
            }
        }

        [Test]
        public void CreatesMissingDestinationAndReplacesRatherThanAppends()
        {
            var character = Fixture();
            character.UltimateTiers.RemoveAt(4);
            CharacterCreatorStudioWindow.CopyUltimateLevels(character, 2, 4, 4);
            CharacterCreatorStudioWindow.CopyUltimateLevels(character, 2, 4);
            CollectionAssert.AreEqual(Enumerable.Range(0, 6), character.UltimateTiers.Select(t => t.Tier));
            Assert.AreEqual(1, character.UltimateTiers[4].Effect.Sequence.Count);
            Assert.AreEqual(1, character.UltimateTiers[4].Effect.Batches.Count);
        }

        [Test]
        public void RejectsInvalidTargetsBeforeChangingAnyLevel()
        {
            var character = Fixture();
            var original = SnapshotJson.Serialize(character);
            Assert.Throws<ArgumentException>(() => CharacterCreatorStudioWindow.CopyUltimateLevels(character, 2, 1, 2));
            Assert.Throws<ArgumentException>(() => CharacterCreatorStudioWindow.CopyUltimateLevels(character, 2, 1, 6));
            Assert.Throws<ArgumentException>(() => CharacterCreatorStudioWindow.CopyUltimateLevels(character, 2));
            Assert.AreEqual(original, SnapshotJson.Serialize(character));
            character.UltimateTiers.RemoveAt(2);
            Assert.Throws<InvalidOperationException>(() => CharacterCreatorStudioWindow.CopyUltimateLevels(character, 2, 1));
        }

        [Test]
        public void DuplicatedLevelsSurviveNativeRoundtrip()
        {
            var source = AssetDatabase.LoadAssetAtPath<CharacterObject>(
                "Assets/Project/Data/Character/Pre-Release_Phase/PR_KOF/kensou98.asset");
            Assert.IsNotNull(source);
            var character = CharacterObjectCatalogBuilder.CreateDefinition(source);
            character.UltimateTiers[0].Wording = Fixture().UltimateTiers[2].Wording.Clone();
            CharacterCreatorStudioWindow.CopyUltimateLevels(character, 0, 1, 2, 3, 4, 5);
            StudioProductionBridge.ValidateNativeRoundtrip(source, character, "ultimate-duplication-test");
        }
    }
}
#endif
