using System;
using System.Collections.Generic;
using UnityEngine;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Presentation.Combat
{
    [CreateAssetMenu(menuName = "Fighting Allstar/Battle Entity Presentation")]
    public sealed class BattleEntityPresentationProfile : ScriptableObject
    {
        public string definitionId;
        public GameObject prefab;
        public Sprite portrait;
        [Tooltip("Optional StatusVisualData used by the locked status marker for this entity.")]
        public StatusVisualData statusVisualData;
        public bool teamFront;
        public bool followFormation;
        [Tooltip("Use the formation floor instead of the owner's mesh-pivot height.")]
        public bool groundToFormation;
        public BattleEntityPlacement placement;
        public BattleEntityPlacement Placement => teamFront ? BattleEntityPlacement.TeamFrontFixed :
            followFormation ? BattleEntityPlacement.OwnerFormationFollow : placement;
        [Min(0)] public float usableTeamWidth;
        public Vector3 placementOffset;
        public float modelScale = 1;
        public float modelYaw = 180;
        public Bounds presentationBounds = new Bounds(Vector3.up, Vector3.one * 3);
        public AnimationClip spawn, idle, attack, absorbHit, capacityBreak, despawn;
        public float revealTime = .28f;
        public float emitTime = .48f;
        public Color effectColor = Color.white;
        public AudioClip spawnSound, attackSound, absorbSound, breakSound, despawnSound;
    }

}
