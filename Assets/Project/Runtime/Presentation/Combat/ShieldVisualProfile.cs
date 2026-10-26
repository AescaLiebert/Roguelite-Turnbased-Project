using UnityEngine;

namespace FightingAllstar.Presentation.Combat
{
    [CreateAssetMenu(menuName = "Fighting Allstar/Shield Visual Profile")]
    public sealed class ShieldVisualProfile : ScriptableObject
    {
        [Header("Shared geometry and prefab")]
        public ActorShieldVisual Prefab;
        public Mesh ShellMesh, FacetMesh, ShardMesh;
        public Material Material;
        [Header("Palette and readability")]
        [ColorUsage(true, true)] public Color Tint = new Color(1f, .64f, .13f, 1f);
        [ColorUsage(true, true)] public Color EdgeTint = new Color(1.5f, 1.04f, .33f, 1f);
        [Range(0, .4f)] public float SurfaceOpacity = .045f;
        [Range(0, 1)] public float EdgeOpacity = .56f;
        [Range(0, 1)] public float ShellEdgeOpacity = .065f;
        [Range(0, 1)] public float FacetOpacity = .21f;
        [Range(3, 12)] public int FacetCount = 8;
        [Tooltip("Sphere diameter relative to body height. XYZ remain equal.")]
        [Range(1f, 2f)] public float HeightScale = 1.13f;
        [Range(.25f, .9f)] public float RadiusPerHeight = .45f;
        [Range(0, 1)] public float ParticleDensity = .35f;
        [Header("Starting animation values — tune at the battle camera")]
        [Min(.05f)] public float EntryDuration = .45f;
        [Min(.05f)] public float HitDuration = .12f;
        [Min(.05f)] public float RefreshDuration = .18f;
        [Min(.05f)] public float ExpiryDuration = .35f;
        [Min(.05f)] public float BreakDuration = .25f;
        [Range(0, 30)] public float OrbitDegreesPerSecond = 8f;
        public AnimationCurve EntryCurve = AnimationCurve.EaseInOut(0, 0, 1, 1);
        public AnimationCurve ExitCurve = AnimationCurve.EaseInOut(0, 0, 1, 1);
        [Header("Audio")]
        public AudioClip EntrySound, HitSound, RefreshSound, ExpirySound, BreakSound;
        [Range(0, 1)] public float Volume = .2f;
    }
}
