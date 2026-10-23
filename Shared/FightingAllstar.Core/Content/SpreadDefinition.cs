using System;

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
        public bool IsConfigured => RatioBp > 0;
        public SpreadDefinition Clone() => (SpreadDefinition)MemberwiseClone();
    }
}
