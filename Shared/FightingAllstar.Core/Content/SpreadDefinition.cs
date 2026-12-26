using System;
using System.Collections.Generic;

namespace FightingAllstar.Core.Content
{
    public enum SpreadTiming { Normal, Final }

    /// <summary>Local formation splash. Overlapping origins use the largest contribution per recipient.</summary>
    [Serializable]
    public sealed class SpreadDefinition
    {
        public SpreadTiming Timing;
        public int RatioBp;
        public bool IncludeAdditionalDamage;
        public List<EffectConditionDefinition> Conditions = new List<EffectConditionDefinition>();
        public bool IsConfigured => RatioBp > 0;
        public SpreadDefinition Clone()
        {
            var copy = (SpreadDefinition)MemberwiseClone();
            copy.Conditions = Conditions?.ConvertAll(c => c?.Clone()) ?? new List<EffectConditionDefinition>();
            return copy;
        }
    }
}
