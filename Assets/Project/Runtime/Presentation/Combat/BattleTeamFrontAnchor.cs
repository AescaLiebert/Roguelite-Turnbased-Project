using FightingAllstar.Core.Combat;
using UnityEngine;

namespace FightingAllstar.Presentation.Combat
{
    /// <summary>Optional arena-authored team-front origin. Its transform defines the fixed facing.</summary>
    public sealed class BattleTeamFrontAnchor : MonoBehaviour
    {
        public TeamSide side;
        public Transform[] activeSlots = new Transform[3];
        [Min(0)] public float slotHalfWidth = .9f;
        [Min(0)] public float edgeMargin = .4f;
        [Min(.01f)] public float missingSlotSpacing = 3f;
    }
}
