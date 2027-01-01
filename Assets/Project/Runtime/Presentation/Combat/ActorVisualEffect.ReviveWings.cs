using UnityEngine;
using UnityEngine.Rendering;

namespace FightingAllstar.Presentation.Combat
{
    public sealed partial class ActorVisualEffect
    {
        private const float ReviveWingsFallbackDuration = 1.15f;

        private static Texture2D s_reviveWingsFallbackTex;
        private static Texture2D s_revivePillarFallbackTex;

        private GameObject _reviveFallbackRoot;
        private Transform _reviveFallbackInk;
        private Transform _reviveFallbackWings;
        private Transform _reviveFallbackPillar;
        private Material _reviveInkMat;
        private Material _reviveWingMat;
        private Material _revivePillarMat;
        private float _reviveFallbackStarted = -100f;
        private bool _reviveFallbackActive;

        /// <summary>
        /// One-shot procedural golden-yellow anime wing + central light streak burst used seamlessly
        /// before the Unity Editor bakes VFX_ModelStatus_ReviveWings.vfx into ModelStatusVfxCatalog.
        /// Strictly non-looping; auto-deactivates after 1.15s.
        /// </summary>
        private void PlayReviveWingsFallback()
        {
            EnsureReviveWingsFallback();
            _reviveFallbackStarted = Time.unscaledTime;
            _reviveFallbackActive = true;
            if (_reviveFallbackRoot != null)
            {
                _reviveFallbackRoot.SetActive(true);
                UpdateReviveWingsFallback(_reviveFallbackStarted, Camera.main);
            }
        }

        private void EnsureReviveWingsFallback()
        {
            if (_reviveFallbackRoot != null) return;
            EnsureReviveFallbackTextures();

            var shader = Shader.Find("Sprites/Default")
                ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) return;

            _reviveFallbackRoot = new GameObject("AVE ReviveWings OneShot");
            _reviveFallbackRoot.transform.SetParent(EnsureModelStatusContainer(), false);
            _reviveFallbackRoot.transform.localScale = Vector3.one;

            _reviveInkMat = new Material(shader) { name = "AVE ReviveWings Ink", mainTexture = s_reviveWingsFallbackTex };
            _reviveWingMat = new Material(shader) { name = "AVE ReviveWings Hero", mainTexture = s_reviveWingsFallbackTex };
            _revivePillarMat = new Material(shader) { name = "AVE ReviveWings Pillar", mainTexture = s_revivePillarFallbackTex };

            _reviveFallbackInk = CreateReviveQuad("InkWings", _reviveFallbackRoot.transform, _reviveInkMat, 0.04f);
            _reviveFallbackWings = CreateReviveQuad("HeroWings", _reviveFallbackRoot.transform, _reviveWingMat, 0f);
            _reviveFallbackPillar = CreateReviveQuad("CenterPillar", _reviveFallbackRoot.transform, _revivePillarMat, -0.04f);
            _reviveFallbackRoot.SetActive(false);
        }

        private static Transform CreateReviveQuad(string name, Transform parent, Material mat, float localZ)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Object.Destroy(col);
                else Object.DestroyImmediate(col);
            }
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0f, localZ);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go.transform;
        }

        private void UpdateReviveWingsFallback(float now, Camera camera)
        {
            if (!_reviveFallbackActive || _reviveFallbackRoot == null) return;
            var elapsed = now - _reviveFallbackStarted;
            if (elapsed >= ReviveWingsFallbackDuration)
            {
                StopReviveWingsFallback();
                return;
            }

            var t = Mathf.Clamp01(elapsed / ReviveWingsFallbackDuration);
            var anchor = ComputeFootAnchorWorld(ActorVisualEffectKind.ReviveWings) + Vector3.up * (_height * 0.58f);
            var rot = Quaternion.identity;
            if (camera != null)
            {
                var toward = Vector3.ProjectOnPlane(camera.transform.position - anchor, Vector3.up);
                if (toward.sqrMagnitude > 0.0001f)
                    rot = Quaternion.LookRotation(-toward.normalized, Vector3.up);
            }
            _reviveFallbackRoot.transform.SetPositionAndRotation(anchor, rot);

            // Sakuga EaseOutExpo wing snap-open -> radiant peak hold -> crisp fade dissolve.
            var open = 1f - Mathf.Pow(2f, -10f * Mathf.Clamp01(t / 0.24f));
            var fade = t < 0.08f
                ? t / 0.08f
                : t < 0.58f
                    ? 1f
                    : 1f - Mathf.Clamp01((t - 0.58f) / 0.42f);
            var wingWidth = Mathf.Max(1.6f, _height * 1.38f) * Mathf.Lerp(0.32f, 1.08f, open);
            var wingHeight = Mathf.Max(1.4f, _height * 1.15f) * Mathf.Lerp(0.45f, 1.05f, open);

            if (_reviveFallbackInk != null)
            {
                _reviveFallbackInk.localScale = new Vector3(wingWidth * 1.07f, wingHeight * 1.06f, 1f);
                _reviveInkMat.color = new Color(0.18f, 0.08f, 0.01f, fade * 0.72f);
            }
            if (_reviveFallbackWings != null)
            {
                _reviveFallbackWings.localScale = new Vector3(wingWidth, wingHeight, 1f);
                _reviveWingMat.color = new Color(1.00f, 0.88f, 0.14f, fade * 0.98f);
            }
            if (_reviveFallbackPillar != null)
            {
                var pillarFade = t < 0.06f ? t / 0.06f : 1f - Mathf.Clamp01((t - 0.30f) / 0.46f);
                var pillarW = Mathf.Max(0.42f, _bodyRadius * 0.95f) * Mathf.Lerp(1.25f, 0.52f, t);
                var pillarH = Mathf.Max(1.6f, _height * 1.32f) * Mathf.Lerp(0.55f, 1.12f, open);
                _reviveFallbackPillar.localScale = new Vector3(pillarW, pillarH, 1f);
                _revivePillarMat.color = new Color(1.00f, 0.97f, 0.74f, Mathf.Clamp01(pillarFade));
            }
        }

        private void StopReviveWingsFallback(bool destroy = false)
        {
            _reviveFallbackActive = false;
            if (_reviveFallbackRoot != null)
            {
                if (destroy)
                {
                    ActorVisualEffectGeometry.Release(_reviveFallbackRoot);
                    _reviveFallbackRoot = null;
                    _reviveFallbackInk = null;
                    _reviveFallbackWings = null;
                    _reviveFallbackPillar = null;
                }
                else
                {
                    _reviveFallbackRoot.SetActive(false);
                }
            }
            if (destroy)
            {
                if (_reviveInkMat != null) { ActorVisualEffectGeometry.Release(_reviveInkMat); _reviveInkMat = null; }
                if (_reviveWingMat != null) { ActorVisualEffectGeometry.Release(_reviveWingMat); _reviveWingMat = null; }
                if (_revivePillarMat != null) { ActorVisualEffectGeometry.Release(_revivePillarMat); _revivePillarMat = null; }
            }
        }

        private static void EnsureReviveFallbackTextures()
        {
            if (s_reviveWingsFallbackTex == null)
                s_reviveWingsFallbackTex = BuildRuntimeReviveWingsTexture();
            if (s_revivePillarFallbackTex == null)
                s_revivePillarFallbackTex = BuildRuntimeRevivePillarTexture();
        }

        private static Texture2D BuildRuntimeReviveWingsTexture()
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false)
            {
                name = "RuntimeReviveWingsTex",
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color32[size * size];
            for (var y = 0; y < size; y++)
            {
                var v = (y + 0.5f) / size;
                for (var x = 0; x < size; x++)
                {
                    var u = (x + 0.5f) / size;
                    var sample = SampleAnimeGoldenWings(u, v);
                    px[y * size + x] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(sample.r * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(sample.g * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(sample.b * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(sample.a * 255f), 0, 255));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D BuildRuntimeRevivePillarTexture()
        {
            const int w = 128, h = 256;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false)
            {
                name = "RuntimeRevivePillarTex",
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color32[w * h];
            for (var y = 0; y < h; y++)
            {
                var v = (y + 0.5f) / h;
                for (var x = 0; x < w; x++)
                {
                    var u = (x + 0.5f) / w;
                    var dx = Mathf.Abs(u - 0.5f);
                    var taper = Mathf.SmoothStep(0.03f, 0.24f, v) * Mathf.SmoothStep(0.98f, 0.60f, v);
                    var width = (0.14f + 0.05f * Mathf.Sin(v * 22f)) * taper;
                    var field = width - dx;
                    var a = Mathf.Clamp01((field + 0.015f) / 0.03f);
                    var core = Mathf.Clamp01(1f - dx / Mathf.Max(0.02f, width * 0.45f));
                    var r = 1f;
                    var g = Mathf.Lerp(0.84f, 1.00f, core);
                    var b = Mathf.Lerp(0.28f, 0.96f, core);
                    px[y * w + x] = new Color32(
                        (byte)Mathf.RoundToInt(r * 255f),
                        (byte)Mathf.RoundToInt(g * 255f),
                        (byte)Mathf.RoundToInt(b * 255f),
                        (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>
        /// Evaluates a symmetric pair of sweeping upward feathered golden-yellow anime wings
        /// matching Orochi's iconic golden resurrection wings.
        /// </summary>
        public static Color SampleAnimeGoldenWings(float u, float v)
        {
            var sx = Mathf.Abs(u - 0.5f) * 2f; // 0 at center spine, 1 at outer edge
            if (sx < 0.02f || sx > 0.97f || v < 0.08f || v > 0.97f) return Color.clear;

            // Curved wing root arch sweeping outward and soaring upward in a dramatic V/U silhouette
            var bestField = -1f;
            var bestCore = 0f;

            // 6 layered primary & secondary soaring feathers per wing
            for (var i = 0; i < 6; i++)
            {
                var frac = i / 5f; // 0 = tallest outermost sweeping primary, 1 = lower inner plume
                var startX = Mathf.Lerp(0.11f, 0.08f, frac);
                var startY = Mathf.Lerp(0.32f, 0.24f, frac);
                var tipX = Mathf.Lerp(0.88f, 0.50f, frac);
                var tipY = Mathf.Lerp(0.92f, 0.34f, frac);
                var bowY = Mathf.Lerp(-0.18f, -0.06f, frac); // graceful concave swoop upward

                var segX = tipX - startX;
                var segY = tipY - startY;
                var lenSq = Mathf.Max(0.0001f, segX * segX + segY * segY);
                var along = Mathf.Clamp01(((sx - startX) * segX + (v - startY) * segY) / lenSq);

                var spineX = Mathf.Lerp(startX, tipX, along);
                var spineY = Mathf.Lerp(startY, tipY, along) + bowY * 4f * along * (1f - along);
                var dist = Mathf.Sqrt((sx - spineX) * (sx - spineX) + (v - spineY) * (v - spineY));

                var baseW = Mathf.Lerp(0.066f, 0.052f, frac);
                var featherProfile = Mathf.SmoothStep(0f, 0.16f, along) * Mathf.Pow(1f - along, 0.65f);
                var halfW = baseW * featherProfile;
                var field = halfW - dist;
                if (field > bestField)
                {
                    bestField = field;
                    bestCore = Mathf.Clamp01(1f - dist / Mathf.Max(0.005f, halfW)) * (1f - 0.35f * along);
                }
            }

            // Inner golden wing-joint flare connecting both wings cleanly behind torso
            var rootDist = Mathf.Sqrt(sx * sx / (0.28f * 0.28f) + (v - 0.33f) * (v - 0.33f) / (0.14f * 0.14f));
            var rootField = (1f - rootDist) * 0.075f;
            if (rootField > bestField)
            {
                bestField = rootField;
                bestCore = Mathf.Max(bestCore, Mathf.Clamp01(1f - rootDist));
            }

            // Crisp stepped cel alpha cut (tight 0.012 transition = hand-drawn anime silhouette)
            var alpha = Mathf.SmoothStep(-0.002f, 0.012f, bestField);
            if (alpha <= 0.002f) return Color.clear;

            var midStep = Mathf.SmoothStep(0.18f, 0.34f, bestCore);
            var hotStep = Mathf.SmoothStep(0.58f, 0.78f, bestCore);
            var r = 1.00f;
            var g = Mathf.Lerp(0.68f, 0.92f, midStep);
            g = Mathf.Lerp(g, 1.00f, hotStep);
            var b = Mathf.Lerp(0.05f, 0.22f, midStep);
            b = Mathf.Lerp(b, 0.86f, hotStep);
            return new Color(r, g, b, alpha);
        }
    }
}
