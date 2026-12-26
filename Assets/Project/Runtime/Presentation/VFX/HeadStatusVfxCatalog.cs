using System;
using System.Collections.Generic;
using FightingAllstar.Presentation.Combat;
using UnityEngine;
using UnityEngine.VFX;

namespace FightingAllstar.Presentation.VFX
{
    public static class HeadStatusVfxIds
    {
        public static readonly int IconTexture = Shader.PropertyToID("IconTexture");
        public static readonly int DirectionSign = Shader.PropertyToID("DirectionSign");
    }

    [Serializable]
    public sealed class HeadStatusVfxPreset
    {
        public ActorVisualEffectKind kind;
        public string displayTitle;
        public GameObject prefab;
        public Texture2D iconTexture;
        [ColorUsage(true, true)] public Color coreColor = new Color(2.4f, 2.0f, 1.1f, 1f);
        [ColorUsage(true, true)] public Color midColor = new Color(1.6f, 0.55f, 0.08f, 1f);
        [ColorUsage(true, true)] public Color rimColor = new Color(1.05f, 0.14f, 0.04f, 1f);
        public Color inkColor = new Color(0.08f, 0.02f, 0.02f, 1f);
        [Min(0.1f)] public float scale = 1.0f;
        [Min(0.1f)] public float intensity = 1.0f;
        public float directionSign = 1.0f;
    }

    /// <summary>
    /// Centralized Resources catalog holding the GPU-instanced Unity 6.7 VFX Graph asset,
    /// themed status icon textures, and HDR color presets for all Head Status VFX.
    /// Burst SFX are centralized in SFXLibrary.
    /// </summary>
    [CreateAssetMenu(fileName = "HeadStatusVfxCatalog", menuName = "Fighting Allstar/VFX/Head Status VFX Catalog")]
    public sealed class HeadStatusVfxCatalog : ScriptableObject
    {
        public const string ResourcesPath = "HeadStatusVfxCatalog";

        [Header("Unified Unity 6.7 VFX Graph Asset")]
        public VisualEffectAsset headStatusVfxAsset;

        [Header("Category Presets")]
        public List<HeadStatusVfxPreset> presets = new List<HeadStatusVfxPreset>();

        private static HeadStatusVfxCatalog _cached;

        public static HeadStatusVfxCatalog Load()
        {
            if (_cached == null)
                _cached = Resources.Load<HeadStatusVfxCatalog>(ResourcesPath);
            return _cached;
        }

        public static void ClearCache() => _cached = null;

        public HeadStatusVfxPreset FindPreset(ActorVisualEffectKind kind)
        {
            if (presets == null) return null;
            for (var i = 0; i < presets.Count; i++)
                if (presets[i] != null && presets[i].kind == kind)
                    return presets[i];
            return null;
        }

        public void ApplyPresetToEffect(VisualEffect vfx, HeadStatusVfxPreset preset, float scaleMultiplier = 1f, uint? deterministicSeed = null)
        {
            if (vfx == null || preset == null) return;
            if (headStatusVfxAsset != null && vfx.visualEffectAsset != headStatusVfxAsset)
                vfx.visualEffectAsset = headStatusVfxAsset;

            if (deterministicSeed.HasValue)
            {
                vfx.resetSeedOnPlay = false;
                vfx.startSeed = deterministicSeed.Value;
                if (vfx.HasUInt(AnimeVfxIds.Seed)) vfx.SetUInt(AnimeVfxIds.Seed, deterministicSeed.Value);
            }
            else
            {
                vfx.resetSeedOnPlay = true;
            }

            if (vfx.HasVector4(AnimeVfxIds.CoreColor)) vfx.SetVector4(AnimeVfxIds.CoreColor, preset.coreColor);
            if (vfx.HasVector4(AnimeVfxIds.MidColor)) vfx.SetVector4(AnimeVfxIds.MidColor, preset.midColor);
            if (vfx.HasVector4(AnimeVfxIds.RimColor)) vfx.SetVector4(AnimeVfxIds.RimColor, preset.rimColor);
            if (vfx.HasVector4(AnimeVfxIds.InkColor)) vfx.SetVector4(AnimeVfxIds.InkColor, preset.inkColor);
            if (vfx.HasFloat(AnimeVfxIds.Scale)) vfx.SetFloat(AnimeVfxIds.Scale, Mathf.Max(0.1f, preset.scale * scaleMultiplier));
            if (vfx.HasFloat(AnimeVfxIds.Intensity)) vfx.SetFloat(AnimeVfxIds.Intensity, Mathf.Max(0.1f, preset.intensity));
            if (vfx.HasFloat(HeadStatusVfxIds.DirectionSign)) vfx.SetFloat(HeadStatusVfxIds.DirectionSign, preset.directionSign);
            if (preset.iconTexture != null && vfx.HasTexture(HeadStatusVfxIds.IconTexture))
                vfx.SetTexture(HeadStatusVfxIds.IconTexture, preset.iconTexture);
        }
    }
}
