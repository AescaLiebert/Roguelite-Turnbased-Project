#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.EditorTools.CharacterCreatorStudio
{
    public sealed partial class CharacterCreatorStudioWindow
    {
        [SerializeField] private int _skillRankCopyDestination = 2;

        private void BuildSkillRankDuplication(VisualElement parent, SkillDefinition skill, SkillRankDefinition source)
        {
            var box = Node(parent, "DUPLICATE SKILL RANK");
            box.name = "studio-skill-rank-duplication";
            var destinations = Enumerable.Range(1, 3).Where(r => r != _kitRank).ToList();
            if (_skillRankCopyDestination == _kitRank ||
                (_skillRankCopyDestination != -1 && (_skillRankCopyDestination < 1 || _skillRankCopyDestination > 3)))
                _skillRankCopyDestination = destinations[0];
            var choices = destinations.Select(r => "R" + r).ToList();
            const string all = "All other ranks";
            choices.Add(all);
            var destination = new PopupField<string>("Copy R" + _kitRank + " to", choices,
                _skillRankCopyDestination == -1 ? all : "R" + _skillRankCopyDestination);
            destination.name = "studio-skill-rank-copy-destination";
            destination.RegisterValueChangedCallback(e =>
                _skillRankCopyDestination = e.newValue == all ? -1 : int.Parse(e.newValue.Substring(1)));
            box.Add(destination);
            var button = Button(box, "Copy current rank", () =>
            {
                var sourceRank = _kitRank;
                var targets = _skillRankCopyDestination == -1 ? destinations.ToArray() : new[] { _skillRankCopyDestination };
                Edit("Duplicate Skill " + skill.Slot + " R" + sourceRank, () =>
                {
                    CopySkillRanks(skill, sourceRank, targets);
                    SetStatus("Copied Skill " + skill.Slot + " R" + sourceRank + " to " + string.Join(", ", targets.Select(r => "R" + r)) + ". Save character to persist; Undo restores the previous setup.");
                }, true);
            });
            button.name = "studio-skill-rank-copy";
            button.SetEnabled(source != null);
        }

        // Rank-local IDs stay intact so batch, condition and wording references keep resolving.
        // Each destination owns its entire graph and can be edited independently.
        internal static void CopySkillRanks(SkillDefinition skill, int sourceRank, params int[] destinationRanks)
        {
            if (skill == null) throw new ArgumentNullException(nameof(skill));
            if (sourceRank < 1 || sourceRank > 3) throw new ArgumentOutOfRangeException(nameof(sourceRank));
            var source = skill.Ranks?.SingleOrDefault(r => r?.Rank == sourceRank);
            if (source == null) throw new InvalidOperationException("Create the source skill rank before copying it.");
            if (destinationRanks == null || destinationRanks.Length == 0)
                throw new ArgumentException("Select a destination skill rank.", nameof(destinationRanks));
            if (destinationRanks.Any(r => r < 1 || r > 3 || r == sourceRank))
                throw new ArgumentException("Choose a different destination from R1 to R3.", nameof(destinationRanks));

            if (skill.Ranks == null) skill.Ranks = new List<SkillRankDefinition>();
            // Prepare every copy before replacing anything, including when copying to all ranks.
            var copies = destinationRanks.Distinct().Select(r =>
            {
                var copy = source.Clone();
                copy.Rank = r;
                var targetScope = CardRules.ResolveTargetScope(skill, copy);
                copy.TargetScope = targetScope;
                CardRules.ApplySharedDamageSettings(copy.Effect, targetScope, skill.DamageAnimation);
                return copy;
            }).ToArray();
            foreach (var copy in copies)
            {
                var index = skill.Ranks.FindIndex(r => r?.Rank == copy.Rank);
                if (index >= 0) skill.Ranks[index] = copy;
                else skill.Ranks.Add(copy);
            }
            skill.Ranks.Sort((a, b) => (a?.Rank ?? -1).CompareTo(b?.Rank ?? -1));
        }
    }
}
#endif
