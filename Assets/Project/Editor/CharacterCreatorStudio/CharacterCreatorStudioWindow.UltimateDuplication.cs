#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Content;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.EditorTools.CharacterCreatorStudio
{
    public sealed partial class CharacterCreatorStudioWindow
    {
        [SerializeField] private int _ultimateCopyDestination = 1;

        private void BuildUltimateLevelDuplication(VisualElement parent, CharacterDefinition character, UltimateTierDefinition source)
        {
            var box = Node(parent, "DUPLICATE ULTIMATE LEVEL");
            box.name = "studio-ultimate-duplication";
            var destinations = Enumerable.Range(0, 6).Where(t => t != _kitTier).ToList();
            if (_ultimateCopyDestination == _kitTier || _ultimateCopyDestination < -1 || _ultimateCopyDestination > 5)
                _ultimateCopyDestination = destinations[0];
            var choices = destinations.Select(t => "C" + t).ToList();
            const string all = "All other levels";
            choices.Add(all);
            var destination = new PopupField<string>("Copy C" + _kitTier + " to", choices,
                _ultimateCopyDestination == -1 ? all : "C" + _ultimateCopyDestination);
            destination.name = "studio-ultimate-copy-destination";
            destination.RegisterValueChangedCallback(e =>
                _ultimateCopyDestination = e.newValue == all ? -1 : int.Parse(e.newValue.Substring(1)));
            box.Add(destination);
            var button = Button(box, "Copy current level", () =>
            {
                var sourceTier = _kitTier;
                var targets = _ultimateCopyDestination == -1 ? destinations.ToArray() : new[] { _ultimateCopyDestination };
                Edit("Duplicate Ultimate C" + sourceTier, () =>
                {
                    CopyUltimateLevels(character, sourceTier, targets);
                    SetStatus("Copied Ultimate C" + sourceTier + " to " + string.Join(", ", targets.Select(t => "C" + t)) + ". Save character to persist; Undo restores the previous setup.");
                }, true);
            });
            button.name = "studio-ultimate-copy-level";
            button.SetEnabled(source != null);
        }

        // Tier-local IDs stay intact so batch, condition and wording references keep resolving.
        // Each destination owns its entire graph and can be edited independently.
        internal static void CopyUltimateLevels(CharacterDefinition character, int sourceTier, params int[] destinationTiers)
        {
            if (character == null) throw new ArgumentNullException(nameof(character));
            if (sourceTier < 0 || sourceTier > 5) throw new ArgumentOutOfRangeException(nameof(sourceTier));
            var source = character.UltimateTiers?.SingleOrDefault(t => t?.Tier == sourceTier);
            if (source == null) throw new InvalidOperationException("Create the source Ultimate level before copying it.");
            if (destinationTiers == null || destinationTiers.Length == 0)
                throw new ArgumentException("Select a destination Ultimate level.", nameof(destinationTiers));
            if (destinationTiers.Any(t => t < 0 || t > 5 || t == sourceTier))
                throw new ArgumentException("Choose a different destination from C0 to C5.", nameof(destinationTiers));

            // Prepare every copy before replacing anything, including when copying to all levels.
            var copies = destinationTiers.Distinct().Select(t =>
            {
                var copy = source.Clone();
                copy.Tier = t;
                return copy;
            }).ToArray();
            foreach (var copy in copies)
            {
                var index = character.UltimateTiers.FindIndex(t => t?.Tier == copy.Tier);
                if (index >= 0) character.UltimateTiers[index] = copy;
                else character.UltimateTiers.Add(copy);
            }
            character.UltimateTiers.Sort((a, b) => (a?.Tier ?? -1).CompareTo(b?.Tier ?? -1));
        }
    }
}
#endif
