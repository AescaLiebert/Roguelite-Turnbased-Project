using FightingAllstar.Core.Content;
using UnityEngine;
using UnityEngine.VFX;

namespace FightingAllstar.Presentation.VFX
{
    /// <summary>
    /// Standard whole-game controller for Unity 6.7+ VFX Graph assets in Fighting Allstar.
    /// Drives the standard Blackboard Contract with cached IDs, supports elemental re-skinning,
    /// pooling via Stop/Reinit/Play, and deterministic seeding for offscreen contact-sheet captures.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AnimeVfxController : MonoBehaviour
    {
        [Header("Gameplay Contract")]
        public AnimeVfxTier tier = AnimeVfxTier.SkillCard;
        public ElementId element = ElementId.Pyro;
        [Min(0.1f)] public float gameplayRadius = 1.5f;
        [Min(0.1f)] public float baseScale = 1.0f;
        [Min(0.1f)] public float intensityMultiplier = 1.0f;

        [Header("Component References")]
        public VisualEffect visualEffect;
        public bool autoApplyElementOnEnable = true;

        private static uint _runtimeSeedCounter = 101u;
        private Renderer[] _fallbackRenderers;
        private MaterialPropertyBlock _mpb;

        public VisualEffect Effect
        {
            get
            {
                if (visualEffect == null)
                    visualEffect = GetComponentInChildren<VisualEffect>(true);
                return visualEffect;
            }
        }

        private void Awake()
        {
            if (visualEffect == null)
                visualEffect = GetComponentInChildren<VisualEffect>(true);
            _fallbackRenderers = GetComponentsInChildren<Renderer>(true);
        }

        private void OnEnable()
        {
            if (autoApplyElementOnEnable)
                ApplyElement(element, intensityMultiplier);
        }

        /// <summary>Applies the canonical 4-color HDR + Dark Ink palette for the given element.</summary>
        public void ApplyElement(ElementId targetElement, float extraIntensity = 1.0f)
        {
            element = targetElement;
            intensityMultiplier = Mathf.Max(0.1f, extraIntensity);
            var tierScale = AnimeVfxElementPalette.DefaultTierIntensity(tier) * intensityMultiplier;
            var palette = AnimeVfxElementPalette.ForElement(targetElement).WithIntensity(tierScale);
            ApplyPalette(palette, tierScale);
        }

        public void ApplyPalette(AnimeVfxElementPalette palette, float intensity = 1.0f)
        {
            var vfx = Effect;
            if (vfx != null && vfx.visualEffectAsset != null)
            {
                SetVector4IfExposed(vfx, AnimeVfxIds.CoreColor, palette.coreColor);
                SetVector4IfExposed(vfx, AnimeVfxIds.MidColor, palette.midColor);
                SetVector4IfExposed(vfx, AnimeVfxIds.RimColor, palette.rimColor);
                SetVector4IfExposed(vfx, AnimeVfxIds.InkColor, palette.inkColor);
                SetFloatIfExposed(vfx, AnimeVfxIds.Intensity, intensity);
                SetFloatIfExposed(vfx, AnimeVfxIds.Radius, gameplayRadius);
                SetFloatIfExposed(vfx, AnimeVfxIds.Scale, baseScale);
            }

            if (_fallbackRenderers != null && _fallbackRenderers.Length > 0)
            {
                if (_mpb == null) _mpb = new MaterialPropertyBlock();
                for (var i = 0; i < _fallbackRenderers.Length; i++)
                {
                    var rend = _fallbackRenderers[i];
                    if (rend == null || rend.GetComponent<VisualEffect>() != null) continue;
                    rend.GetPropertyBlock(_mpb);
                    _mpb.SetColor(AnimeVfxIds.ShaderCoreColor, palette.coreColor);
                    _mpb.SetColor(AnimeVfxIds.ShaderMidColor, palette.midColor);
                    _mpb.SetColor(AnimeVfxIds.ShaderRimColor, palette.rimColor);
                    _mpb.SetColor(AnimeVfxIds.ShaderInkColor, palette.inkColor);
                    rend.SetPropertyBlock(_mpb);
                }
            }
        }

        /// <summary>
        /// Sets a deterministic seed (for offscreen contact sheets) or rolls a fresh runtime seed
        /// so consecutive casts never look identical.
        /// </summary>
        public void ApplySeed(uint seed, bool deterministic)
        {
            var vfx = Effect;
            if (vfx == null) return;

            vfx.resetSeedOnPlay = !deterministic;
            vfx.startSeed = seed;
            if (vfx.HasUInt(AnimeVfxIds.Seed))
                vfx.SetUInt(AnimeVfxIds.Seed, seed);
            else if (vfx.HasFloat(AnimeVfxIds.Seed))
                vfx.SetFloat(AnimeVfxIds.Seed, (seed % 10000u) / 10000f);
        }

        public void ReseedRuntime()
        {
            _runtimeSeedCounter = unchecked(_runtimeSeedCounter * 1664525u + 1013904223u);
            ApplySeed(_runtimeSeedCounter, deterministic: false);
        }

        public void SetVisibility(float visibility)
        {
            var clamped = Mathf.Clamp01(visibility);
            var vfx = Effect;
            if (vfx != null)
                SetFloatIfExposed(vfx, AnimeVfxIds.Visibility, clamped);
        }

        public void PlayOneShot(Vector3 worldPos, Vector3 hitNormal, float radiusOverride = -1f)
        {
            transform.position = worldPos + (hitNormal.sqrMagnitude > 0.001f ? hitNormal.normalized * 0.05f : Vector3.zero);
            if (radiusOverride > 0f) gameplayRadius = radiusOverride;

            ReseedRuntime();
            var vfx = Effect;
            if (vfx == null) return;

            SetFloatIfExposed(vfx, AnimeVfxIds.Radius, gameplayRadius);
            SetFloatIfExposed(vfx, AnimeVfxIds.Scale, baseScale);
            SetVector3IfExposed(vfx, AnimeVfxIds.HitNormal, hitNormal.sqrMagnitude > 0.001f ? hitNormal.normalized : Vector3.up);
            SetVector3IfExposed(vfx, AnimeVfxIds.TargetPosition, worldPos);
            SetFloatIfExposed(vfx, AnimeVfxIds.Visibility, 1f);

            vfx.SendEvent(AnimeVfxIds.EventOnPlay);
        }

        public void TriggerEnter()
        {
            ReseedRuntime();
            var vfx = Effect;
            if (vfx == null) return;
            SetFloatIfExposed(vfx, AnimeVfxIds.Visibility, 1f);
            vfx.SendEvent(AnimeVfxIds.EventOnEnter);
        }

        public void TriggerAct(Vector3 targetWorldPos, Vector3 hitNormal)
        {
            var vfx = Effect;
            if (vfx == null) return;
            SetVector3IfExposed(vfx, AnimeVfxIds.TargetPosition, targetWorldPos);
            SetVector3IfExposed(vfx, AnimeVfxIds.HitNormal, hitNormal.sqrMagnitude > 0.001f ? hitNormal.normalized : Vector3.up);
            vfx.SendEvent(AnimeVfxIds.EventOnAct);
            vfx.SendEvent(AnimeVfxIds.EventOnImpact);
        }

        public void TriggerExit()
        {
            var vfx = Effect;
            if (vfx == null) return;
            vfx.SendEvent(AnimeVfxIds.EventOnExit);
            vfx.SendEvent(AnimeVfxIds.EventOnStop);
        }

        /// <summary>Cleanly resets a pooled VFX Graph instance without Instantiate/Destroy allocations.</summary>
        public void ResetForPool()
        {
            var vfx = Effect;
            if (vfx == null) return;
            vfx.Stop();
            vfx.Reinit();
        }

        /// <summary>Deterministic simulation step for offscreen contact-sheet verification.</summary>
        public void SimulateDeterministic(float deltaTime, uint stepCount = 1u)
        {
            var vfx = Effect;
            if (vfx == null) return;
            vfx.Simulate(deltaTime, stepCount);
        }

        private static void SetVector4IfExposed(VisualEffect vfx, int id, Vector4 value)
        {
            if (vfx.HasVector4(id)) vfx.SetVector4(id, value);
        }

        private static void SetVector3IfExposed(VisualEffect vfx, int id, Vector3 value)
        {
            if (vfx.HasVector3(id)) vfx.SetVector3(id, value);
        }

        private static void SetFloatIfExposed(VisualEffect vfx, int id, float value)
        {
            if (vfx.HasFloat(id)) vfx.SetFloat(id, value);
        }
    }
}
