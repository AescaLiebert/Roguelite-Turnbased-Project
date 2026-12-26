using System;
using System.Collections.Generic;

namespace FightingAllstar.Core.Content
{
    public enum BattleFieldRemovalCause { Expired, Replaced, OwnerDefeated, BattleEnded }

    /// <summary>Authoritative team-wide field zone definition (1 per team, unremovable, owner-linked).</summary>
    [Serializable]
    public sealed class BattleFieldDefinition
    {
        public int SchemaVersion = 1;
        public string Id;
        public string NameKey;
        public string PresentationKey;
        public string Description;
        public int Duration = 2;
        public List<string> Tags = new List<string>();
        public List<StatModifierDefinition> Modifiers = new List<StatModifierDefinition>();
        public List<ElementalModifierDefinition> ElementalModifiers = new List<ElementalModifierDefinition>();
        public List<string> ImmuneStatusTags = new List<string>();
        public List<ElementalReactionId> ImmuneReactions = new List<ElementalReactionId>();
        public int PowerGaugeGainBp;
        public ElementId DamageInfusionElement;
        // Reactions stay non-serialized for Unity type trees; Studio/JSON payloads serialize this property.
        [field: NonSerialized]
        public List<PassiveReactionDefinition> Reactions { get; set; } = new List<PassiveReactionDefinition>();

        public BattleFieldDefinition Clone()
        {
            var copy = (BattleFieldDefinition)MemberwiseClone();
            copy.Tags = Tags == null ? new List<string>() : new List<string>(Tags);
            copy.Modifiers = Modifiers?.ConvertAll(m => m?.Clone()) ?? new List<StatModifierDefinition>();
            copy.ElementalModifiers = ElementalModifiers?.ConvertAll(m => m?.Clone()) ?? new List<ElementalModifierDefinition>();
            copy.ImmuneStatusTags = ImmuneStatusTags == null ? new List<string>() : new List<string>(ImmuneStatusTags);
            copy.ImmuneReactions = ImmuneReactions == null ? new List<ElementalReactionId>() : new List<ElementalReactionId>(ImmuneReactions);
            copy.Reactions = Reactions?.ConvertAll(r => r?.Clone()) ?? new List<PassiveReactionDefinition>();
            return copy;
        }

        public List<string> Validate()
        {
            var errors = new List<string>();
            if (SchemaVersion != 1) errors.Add("Unsupported field definition schema version.");
            if (string.IsNullOrWhiteSpace(Id)) errors.Add("A field requires a stable definition id.");
            if (Duration <= 0) errors.Add("A field requires a positive duration on its owner's turn-start clock.");
            if (!Enum.IsDefined(typeof(ElementId), DamageInfusionElement))
                errors.Add("Invalid field damage infusion element.");
            if (ImmuneReactions != null) foreach (var reaction in ImmuneReactions)
                if (!Enum.IsDefined(typeof(ElementalReactionId), reaction) || reaction == ElementalReactionId.None)
                    errors.Add("Invalid field immune elemental reaction.");
            if (Reactions != null && Reactions.Count > 0)
                errors.AddRange(PassiveRuleValidator.Validate(new PassiveDefinition { Id = Id + ".field-reactions", Reactions = Reactions }));
            return errors;
        }
    }
}
