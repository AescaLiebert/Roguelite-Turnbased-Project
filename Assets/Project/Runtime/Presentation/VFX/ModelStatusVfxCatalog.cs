using System;
using System.Collections.Generic;
using FightingAllstar.Presentation.Combat;
using UnityEngine;
using UnityEngine.VFX;

namespace FightingAllstar.Presentation.VFX
{
    public static class ModelStatusVfxIds
    {
        public static readonly int EventOnLoop = Shader.PropertyToID("OnLoop");
        public static readonly int Height = Shader.PropertyToID("Height");
    }

    [Serializable]
    public sealed class ModelStatusVfxPreset
    {
        public ActorVisualEffectKind kind;
        public string displayTitle;
        public VisualEffectAsset vfxAsset;
        public GameObject prefab;
        public bool isOneShotTrigger;
        [Min(0.1f)] public float triggerDuration = 0.90f;
        [Min(0.1f)] public float enterDuration = 0.36f;
        [Min(0.1f)] public float exitTailDuration = 0.35f;
        [Min(0.1f)] public float scaleMultiplier = 1.0f;
        [Min(0.1f)] public float intensity = 1.0f;
        [Header("Soft Model Glow Shell (Immunity Loops)")]
        public bool enableModelGlow;
        public Color modelGlowColor = new Color(1.0f, 0.99f, 0.94f, 1f);
        [Range(0f, 1f)] public float modelGlowAlpha = 0.22f;
        [Header("Standard Anime VFX Palette Overrides")]
        public bool overridePalette;
        [ColorUsage(true, true)] public Color coreColor = new Color(2.60f, 2.25f, 0.85f, 1f);
        [ColorUsage(true, true)] public Color midColor = new Color(1.75f, 0.58f, 0.06f, 1f);
        [ColorUsage(true, true)] public Color rimColor = new Color(1.05f, 0.12f, 0.02f, 1f);
        public Color inkColor = new Color(0.09f, 0.02f, 0.01f, 1f);
    }

    /// <summary>
    /// Centralized Resources catalog holding the GPU-instanced Unity 6.7 VFX Graph assets
    /// and prefabs for actor model status VFX:
    ///   - DebuffImmunity (Persistent: soft white model glow + subtle small non-circular white arc wisps)
    ///   - AdditionalDamageImmunity (Persistent: soft purple model glow + subtle small non-circular purple arc wisps)
    ///   - Evade (Persistent: multi white horizontal speed-lines over dark-ink backdrop)
    ///   - ResistanceUp (One-Shot Trigger: white-gold ground circulation rings + outward spotlight rays)
    ///   - CardDisable (One-Shot Trigger: chain lock snap-in burst + interlocking 3D chains & padlock)
    /// </summary>
    [CreateAssetMenu(fileName = "ModelStatusVfxCatalog", menuName = "Fighting Allstar/VFX/Model Status VFX Catalog")]
    public sealed class ModelStatusVfxCatalog : ScriptableObject
    {
        public const string ResourcesPath = "ModelStatusVfxCatalog";

        [Header("Shared Soft Model Rim Glow Material")]
        public Material softModelGlowMaterial;

        [Header("Model Status VFX Presets")]
        public List<ModelStatusVfxPreset> presets = new List<ModelStatusVfxPreset>();

        private static ModelStatusVfxCatalog _cached;

        public static ModelStatusVfxCatalog Load()
        {
            if (_cached == null)
                _cached = Resources.Load<ModelStatusVfxCatalog>(ResourcesPath);
            return _cached;
        }

        public static void ClearCache() => _cached = null;

        public ModelStatusVfxPreset FindPreset(ActorVisualEffectKind kind)
        {
            if (presets == null) return null;
            for (var i = 0; i < presets.Count; i++)
                if (presets[i] != null && presets[i].kind == kind)
                    return presets[i];
            return null;
        }

        public void ApplyToEffect(VisualEffect vfx, ModelStatusVfxPreset preset, float actorHeight, float actorRadius, uint? deterministicSeed = null)
        {
            if (vfx == null || preset == null) return;
            if (preset.vfxAsset != null && vfx.visualEffectAsset != preset.vfxAsset)
                vfx.visualEffectAsset = preset.vfxAsset;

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

            var normScale = Mathf.Clamp(actorHeight / 2.0f, 0.72f, 1.55f) * Mathf.Max(0.1f, preset.scaleMultiplier);
            if (vfx.HasFloat(AnimeVfxIds.Scale)) vfx.SetFloat(AnimeVfxIds.Scale, normScale);
            if (vfx.HasFloat(AnimeVfxIds.Radius)) vfx.SetFloat(AnimeVfxIds.Radius, Mathf.Clamp(actorRadius, 0.40f, 1.35f));
            if (vfx.HasFloat(ModelStatusVfxIds.Height)) vfx.SetFloat(ModelStatusVfxIds.Height, Mathf.Clamp(actorHeight, 1.35f, 4.0f));
            if (vfx.HasFloat(AnimeVfxIds.Intensity)) vfx.SetFloat(AnimeVfxIds.Intensity, Mathf.Max(0.1f, preset.intensity));
            if (preset.overridePalette)
            {
                if (vfx.HasVector4(AnimeVfxIds.CoreColor)) vfx.SetVector4(AnimeVfxIds.CoreColor, preset.coreColor);
                if (vfx.HasVector4(AnimeVfxIds.MidColor)) vfx.SetVector4(AnimeVfxIds.MidColor, preset.midColor);
                if (vfx.HasVector4(AnimeVfxIds.RimColor)) vfx.SetVector4(AnimeVfxIds.RimColor, preset.rimColor);
                if (vfx.HasVector4(AnimeVfxIds.InkColor)) vfx.SetVector4(AnimeVfxIds.InkColor, preset.inkColor);
            }
        }
    }
}
