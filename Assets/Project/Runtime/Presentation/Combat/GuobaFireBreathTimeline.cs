using FightingAllstar.Presentation.VFX;
using UnityEngine;

namespace FightingAllstar.Presentation.Combat
{
    /// <summary>
    /// Authored Anime / Toon Fire Breath attack VFX timeline for Guoba, built strictly on
    /// the Fighting Allstar Standard Anime VFX Toolset (AnimeUber, AnimeCelSmoke, M_VFX_BreathCone,
    /// M_VFX_WindRing, M_VFX_GroundQuad).
    ///
    /// Layers (Sasuke-style anime fireball breath):
    ///   1. Mouth Ignition 4-Point Star Flash (0.45s -> 0.62s)
    ///   2. Outer Stepped Cel Crimson-Orange Fire Cone + Dark Ink Contrast Rim
    ///   3. Inner Blazing Electric-Yellow Core Cone + Warm Optical Glow
    ///   4. 4x Staggered Crisp Matte-White Expanding Air-Pressure Wind Rings
    ///   5. 6x Billowing Front Cel Fireball Puffs (C-crescent erosion)
    ///   6. 12x Drifting Glowing Sparks + Warm Ground Fire Spill
    /// </summary>
    public sealed class GuobaFireBreathTimeline : BattleEntityVisualTimeline
    {
        [Header("Timing (Matches Guoba_Attack.anim 1.50s / emitTime 0.48s)")]
        public float anticipationStart = 0.40f;
        public float emitStart = 0.48f;
        public float detachStart = 1.14f;
        public float breathEnd = 1.42f;

        [Header("Geometry & Reach Tuning")]
        [Min(0.1f)] public float effectScale = 2.5f;
        [Min(0.5f)] public float breathLength = 2.95f;
        [Min(0.2f)] public float breathWidth = 1.05f;
        [Min(0.2f)] public float windRingStartScale = 0.34f;
        [Min(0.5f)] public float windRingEndScale = 1.56f;

        [Header("Authored Prefab References")]
        public Transform emitSocket;
        public Transform breathAimRoot;
        public Transform outerHaloCone;
        public Renderer outerHaloRenderer;
        public Transform outerCone;
        public Renderer outerConeRenderer;
        public Transform innerCone;
        public Renderer innerConeRenderer;
        public Transform mouthFlash;
        public Renderer mouthFlashRenderer;
        public Transform groundSpill;
        public Renderer groundSpillRenderer;
        public Transform[] windRings;
        public Renderer[] windRingRenderers;
        public Transform[] celPuffs;
        public Renderer[] celPuffRenderers;
        public Transform[] sparks;
        public Renderer[] sparkRenderers;

        // Keep BattleEntityPresenter's aim & subtle spark emitter active so GuobaV2GameplayChecks stays 100% green.
        public override bool UsesPresenterEffects => true;

        private MaterialPropertyBlock _mpb;
        private Vector3 _targetWorldPos;
        private bool _hasTarget;
        private float _activeTime;

        private static readonly int WipeId = Shader.PropertyToID("_UVClipWipe");
        private static readonly int LifeAgeId = Shader.PropertyToID("_LifeAge");
        private static readonly int HeatAmountId = Shader.PropertyToID("_HeatAmount");

        // Deterministic staggered ring launch offsets, roll angles, and tilt for dynamic anime asymmetry
        private static readonly float[] RingDelays = { 0.00f, 0.17f, 0.34f, 0.51f };
        private static readonly float[] RingRolls = { 18f, -42f, 112f, -135f };
        private static readonly float[] RingTilts = { 6f, -9f, 8f, -5f };

        private static readonly Vector3[] PuffOffsets =
        {
            new Vector3( 0.00f,  0.14f, 0.78f),
            new Vector3(-0.36f,  0.22f, 0.86f),
            new Vector3( 0.38f,  0.08f, 0.84f),
            new Vector3(-0.22f, -0.18f, 0.94f),
            new Vector3( 0.26f,  0.34f, 0.96f),
            new Vector3( 0.04f, -0.04f, 1.04f)
        };

        private static readonly Vector3[] SparkSeeds =
        {
            new Vector3(-0.18f, -0.14f, 0.24f), new Vector3( 0.22f, -0.10f, 0.32f),
            new Vector3(-0.28f,  0.16f, 0.42f), new Vector3( 0.14f, -0.22f, 0.48f),
            new Vector3(-0.10f, -0.26f, 0.56f), new Vector3( 0.34f,  0.12f, 0.62f),
            new Vector3(-0.42f, -0.06f, 0.70f), new Vector3( 0.28f, -0.28f, 0.74f),
            new Vector3(-0.24f,  0.30f, 0.80f), new Vector3( 0.44f,  0.22f, 0.86f),
            new Vector3(-0.32f, -0.22f, 0.92f), new Vector3( 0.16f,  0.36f, 0.98f)
        };

        public float CurrentBreathVisibility { get; private set; }
        public int ActiveWindRingCount { get; private set; }

        public override void Initialize(Renderer[] renderers)
        {
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            HideAll();
        }

        public override void OnState(BattleEntityVisualState state, float presentationTime)
        {
            if (state != BattleEntityVisualState.Acting)
                HideAll();
        }

        public override void OnAction(Vector3 targetWorldPosition, float presentationTime)
        {
            _targetWorldPos = targetWorldPosition;
            _hasTarget = true;
        }

        public override void Sample(BattleEntityVisualState state, float elapsed, float duration,
            float presentationTime, float visibility, float pulse)
        {
            if (_mpb == null) _mpb = new MaterialPropertyBlock();

            if (state != BattleEntityVisualState.Acting || visibility <= 0.001f ||
                elapsed < anticipationStart || elapsed > breathEnd + 0.04f)
            {
                HideAll();
                return;
            }

            _activeTime = presentationTime;
            AlignBreathAim();

            var activeLen = Mathf.Max(0.05f, breathEnd - emitStart);
            var breathT = Mathf.Clamp01((elapsed - emitStart) / activeLen);
            var isEmitting = elapsed >= emitStart && elapsed <= breathEnd;

            // 1. Mouth Anticipation / 1-Frame Ignition Star Flash (0.40s -> 0.64s)
            UpdateMouthFlash(elapsed, visibility);

            if (!isEmitting)
            {
                SetHidden(outerHaloCone, outerHaloRenderer);
                SetHidden(outerCone, outerConeRenderer);
                SetHidden(innerCone, innerConeRenderer);
                SetHidden(groundSpill, groundSpillRenderer);
                HideArray(windRings, windRingRenderers);
                HideArray(celPuffs, celPuffRenderers);
                HideArray(sparks, sparkRenderers);
                CurrentBreathVisibility = 0f;
                ActiveWindRingCount = 0;
                return;
            }

            // Sakuga envelope: 1-frame snap burst -> blazing hold -> rapid mouth-to-tip detach!
            var snapIn = EaseOutExpo(Mathf.Clamp01((elapsed - emitStart) / 0.14f));
            var detachT = Mathf.Clamp01((elapsed - detachStart) / Mathf.Max(0.04f, breathEnd - detachStart));
            var fadeOut = 1f - SmoothStep01(0.70f, 1.0f, detachT);
            var masterVis = snapIn * fadeOut * visibility;
            CurrentBreathVisibility = masterVis;

            // 2. Outer Crimson-Orange Cel Fire Cone & Inner Blazing Electric-Yellow Core Cone
            UpdateBreathCones(elapsed, snapIn, detachT, masterVis);

            // 3. 4x Staggered Crisp Matte-White Expanding Air-Pressure Wind Rings
            UpdateWindRings(elapsed, visibility);

            // 4. 6x Billowing Front Cel Fireball Puffs
            UpdateCelPuffs(elapsed, breathT, snapIn, fadeOut * visibility);

            // 5. 12x Drifting Glowing Sparks / Embers
            UpdateSparks(elapsed, breathT, masterVis);

            // 6. Warm Ground Fire Spill
            UpdateGroundSpill(snapIn, fadeOut * visibility);
        }

        public override void Clear()
        {
            _hasTarget = false;
            HideAll();
        }

        private void AlignBreathAim()
        {
            if (breathAimRoot == null) return;
            var origin = emitSocket != null ? emitSocket.position : transform.position + Vector3.up * 0.7f;
            breathAimRoot.position = origin;

            Vector3 dir;
            if (_hasTarget)
            {
                dir = _targetWorldPos - origin;
                if (dir.sqrMagnitude < 0.01f)
                    dir = transform.parent != null ? transform.parent.forward : -transform.forward;
            }
            else
            {
                // Guoba's model has modelYaw=180 relative to placement root, so parent.forward faces the enemy.
                dir = transform.parent != null ? transform.parent.forward : (emitSocket != null ? emitSocket.forward : Vector3.forward);
            }

            // Slight natural downward-to-level breath pitch so cone sweeps cleanly into target chest/ground
            dir.y = Mathf.Clamp(dir.y, -0.35f, 0.35f);
            if (dir.sqrMagnitude < 0.0001f) dir = Vector3.forward;
            breathAimRoot.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            breathAimRoot.localScale = Vector3.one * Mathf.Max(0.1f, effectScale);
        }

        private void UpdateMouthFlash(float elapsed, float visibility)
        {
            if (mouthFlash == null || mouthFlashRenderer == null) return;

            var flashVis = 0f;
            var scale = 0.01f;
            if (elapsed >= anticipationStart && elapsed < emitStart)
            {
                // Tight anticipation charge spark inside Guoba's open mouth
                var u = Mathf.Clamp01((elapsed - anticipationStart) / Mathf.Max(0.01f, emitStart - anticipationStart));
                flashVis = u * 0.85f * visibility;
                scale = Mathf.Lerp(0.12f, 0.36f, u * u);
            }
            else if (elapsed >= emitStart && elapsed <= emitStart + 0.22f)
            {
                // Explosive 4-point anime ignition star burst at frame 0 of eruption
                var u = Mathf.Clamp01((elapsed - emitStart) / 0.22f);
                var pop = EaseOutExpo(Mathf.Clamp01(u / 0.18f));
                var fade = Mathf.Pow(1f - u, 1.8f);
                flashVis = pop * fade * visibility;
                scale = Mathf.Lerp(0.55f, 1.35f, pop) * (1f - u * 0.35f);
            }

            if (flashVis <= 0.005f)
            {
                SetHidden(mouthFlash, mouthFlashRenderer);
                return;
            }

            mouthFlash.localPosition = new Vector3(0f, 0f, 0.08f);
            mouthFlash.localScale = Vector3.one * scale;
            BillboardTowardCamera(mouthFlash, elapsed * 140f);
            SetUberProps(mouthFlashRenderer, flashVis, 0.02f, new Vector4(0f, 1f, 1f, 0.05f), _activeTime, 0.11f);
        }

        private void UpdateBreathCones(float elapsed, float snapIn, float detachT, float masterVis)
        {
            var breathElapsed = Mathf.Max(0f, elapsed - emitStart);
            var lenScale = (breathLength / 3.0f) * Mathf.Lerp(0.18f, 1.0f, snapIn);
            var widthPulse = 1f + Mathf.Sin(breathElapsed * 22f) * 0.05f;
            var wScale = breathWidth * Mathf.Lerp(0.45f, 1.0f, snapIn) * widthPulse;

            // Longitudinal UV wipe:
            //   - Leading front snaps 0 -> 1.0 during ignition
            //   - Trailing mouth detaches 0 -> 0.92 during exit
            var wipeMin = detachT > 0.001f ? Mathf.Lerp(0f, 0.94f, detachT * detachT) : 0f;
            var wipeMax = Mathf.Lerp(0.25f, 1.0f, snapIn);
            var wipeVec = new Vector4(wipeMin, wipeMax, 1f, 0.14f);

            // Soft warm orange atmospheric glow sheath framing the blazing yellow cel core
            if (outerHaloCone != null && outerHaloRenderer != null)
            {
                outerHaloCone.localPosition = Vector3.zero;
                outerHaloCone.localRotation = Quaternion.Euler(0f, 0f, -breathElapsed * 24f);
                outerHaloCone.localScale = new Vector3(wScale * 1.18f, wScale * 1.14f, lenScale * 1.02f);
                SetUberProps(outerHaloRenderer, masterVis * 0.42f, Mathf.Lerp(0.24f, 0.58f, detachT), wipeVec, breathElapsed * 0.8f, 0.89f);
            }

            if (outerCone != null && outerConeRenderer != null)
            {
                outerCone.localPosition = Vector3.zero;
                outerCone.localRotation = Quaternion.Euler(0f, 0f, breathElapsed * 38f);
                outerCone.localScale = new Vector3(wScale * 1.04f, wScale * 1.00f, lenScale);
                var erosion = Mathf.Lerp(0.42f, 0.78f, detachT);
                SetUberProps(outerConeRenderer, masterVis, erosion, wipeVec, breathElapsed, 0.17f);
            }

            if (innerCone != null && innerConeRenderer != null)
            {
                innerCone.localPosition = new Vector3(0f, 0f, 0.02f);
                innerCone.localRotation = Quaternion.Euler(0f, 0f, -breathElapsed * 62f + 45f);
                innerCone.localScale = new Vector3(wScale * 0.82f, wScale * 0.78f, lenScale * 0.94f);
                var innerWipe = new Vector4(Mathf.Min(0.96f, wipeMin + 0.03f), wipeMax, 1f, 0.10f);
                var erosion = Mathf.Lerp(0.26f, 0.74f, detachT);
                SetUberProps(innerConeRenderer, masterVis, erosion, innerWipe, breathElapsed * 1.25f, 0.53f);
            }
        }

        private void UpdateWindRings(float elapsed, float visibility)
        {
            ActiveWindRingCount = 0;
            if (windRings == null || windRingRenderers == null) return;

            const float ringLife = 0.48f;
            var breathElapsed = elapsed - emitStart;

            for (var i = 0; i < windRings.Length; i++)
            {
                var tr = windRings[i];
                var rend = i < windRingRenderers.Length ? windRingRenderers[i] : null;
                if (tr == null || rend == null) continue;

                var delay = i < RingDelays.Length ? RingDelays[i] : i * 0.17f;
                var localT = (breathElapsed - delay) / ringLife;
                if (localT <= 0f || localT >= 1f)
                {
                    SetHidden(tr, rend);
                    continue;
                }

                ActiveWindRingCount++;
                var ease = 1f - Mathf.Pow(1f - localT, 2.4f);
                var zPos = Mathf.Lerp(0.28f, breathLength * 0.88f, ease);
                var rScale = Mathf.Lerp(windRingStartScale, windRingEndScale, ease) * breathWidth;
                // Slightly flatten along Z as ring expands to keep razor-sharp anime ribbon feel
                var zThin = Mathf.Lerp(1.0f, 0.55f, localT);

                var roll = (i < RingRolls.Length ? RingRolls[i] : i * 75f) + localT * 65f;
                var tilt = i < RingTilts.Length ? RingTilts[i] : 0f;

                tr.localPosition = new Vector3(0f, Mathf.Sin(localT * Mathf.PI) * 0.08f, zPos);
                tr.localRotation = Quaternion.Euler(tilt, tilt * 0.6f, roll);
                tr.localScale = new Vector3(rScale, rScale, rScale * zThin);

                var ringVis = SmoothStep01(0f, 0.12f, localT) * (1f - SmoothStep01(0.68f, 1.0f, localT)) * visibility * 0.66f;
                // Crisp angular wipe along the ring arc as it dissipates
                var wipeMin = SmoothStep01(0.55f, 1.0f, localT) * 0.72f;
                var wipeVec = new Vector4(wipeMin, 1.0f, 0f, 0.08f);
                SetUberProps(rend, ringVis, Mathf.Lerp(0.01f, 0.25f, localT), wipeVec, breathElapsed, 0.23f * i);
            }
        }

        private void UpdateCelPuffs(float elapsed, float breathT, float snapIn, float vis)
        {
            if (celPuffs == null || celPuffRenderers == null) return;

            var breathElapsed = Mathf.Max(0f, elapsed - emitStart);
            const float cycle = 0.44f;

            for (var i = 0; i < celPuffs.Length; i++)
            {
                var tr = celPuffs[i];
                var rend = i < celPuffRenderers.Length ? celPuffRenderers[i] : null;
                if (tr == null || rend == null) continue;

                var phase = breathElapsed - i * 0.075f;
                if (phase <= 0f || vis <= 0.005f)
                {
                    SetHidden(tr, rend);
                    continue;
                }

                var life = (phase % cycle) / cycle;
                var offset = i < PuffOffsets.Length ? PuffOffsets[i] : new Vector3(0f, 0f, 0.85f);
                var z = breathLength * Mathf.Lerp(offset.z * 0.62f, offset.z * 1.10f, life) * snapIn;
                var spread = Mathf.Lerp(0.65f, 1.25f, life) * breathWidth;

                tr.localPosition = new Vector3(offset.x * spread, offset.y * spread + life * 0.25f, z);
                var size = Mathf.Lerp(0.45f, 1.15f, EaseOutExpo(life)) * breathWidth;
                tr.localScale = Vector3.one * size;
                BillboardTowardCamera(tr, i * 57f + life * 35f);

                rend.enabled = true;
                rend.GetPropertyBlock(_mpb);
                _mpb.SetFloat(AnimeVfxIds.ShaderVisibility, vis * SmoothStep01(0f, 0.12f, life));
                _mpb.SetFloat(LifeAgeId, life);
                _mpb.SetFloat(HeatAmountId, Mathf.Lerp(1.0f, 0.35f, life));
                _mpb.SetFloat(AnimeVfxIds.ShaderSeed, 0.19f * (i + 1));
                rend.SetPropertyBlock(_mpb);
            }
        }

        private void UpdateSparks(float elapsed, float breathT, float masterVis)
        {
            if (sparks == null || sparkRenderers == null) return;

            var breathElapsed = Mathf.Max(0f, elapsed - emitStart);
            const float cycle = 0.52f;

            for (var i = 0; i < sparks.Length; i++)
            {
                var tr = sparks[i];
                var rend = i < sparkRenderers.Length ? sparkRenderers[i] : null;
                if (tr == null || rend == null) continue;

                var phase = breathElapsed - i * 0.032f;
                if (phase <= 0f || masterVis <= 0.005f)
                {
                    SetHidden(tr, rend);
                    continue;
                }

                var u = (phase % cycle) / cycle;
                var seed = i < SparkSeeds.Length ? SparkSeeds[i] : new Vector3(0f, 0f, 0.5f);
                var z = Mathf.Lerp(0.20f, breathLength * seed.z * 1.15f, u);
                var swirl = Mathf.Sin(u * 6.28318f + i * 1.7f) * 0.14f;
                var yDrift = seed.y * breathWidth + u * 0.22f;
                var xDrift = seed.x * breathWidth + swirl;

                tr.localPosition = new Vector3(xDrift, yDrift, z);
                var size = Mathf.Lerp(0.16f, 0.04f, u) * (1f + 0.35f * (i % 3));
                tr.localScale = Vector3.one * size;
                BillboardTowardCamera(tr, i * 31f);

                var sparkVis = SmoothStep01(0f, 0.10f, u) * (1f - SmoothStep01(0.65f, 1.0f, u)) * masterVis;
                SetUberProps(rend, sparkVis, 0.02f, new Vector4(0f, 1f, 1f, 0.05f), breathElapsed, i * 0.13f);
            }
        }

        private void UpdateGroundSpill(float snapIn, float vis)
        {
            if (groundSpill == null || groundSpillRenderer == null) return;
            if (vis <= 0.005f)
            {
                SetHidden(groundSpill, groundSpillRenderer);
                return;
            }

            // Place flat just above the floor directly beneath the midpoint of the breath cone
            var s = Mathf.Max(0.1f, effectScale);
            var floorY = transform.parent != null ? transform.parent.position.y + 0.03f : transform.position.y + 0.03f;
            var midPos = breathAimRoot != null
                ? breathAimRoot.position + breathAimRoot.forward * (breathLength * 0.52f * s)
                : transform.position + transform.forward * (1.4f * s);
            groundSpill.position = new Vector3(midPos.x, floorY, midPos.z);
            groundSpill.rotation = Quaternion.Euler(0f, breathAimRoot != null ? breathAimRoot.eulerAngles.y : 0f, 0f);
            groundSpill.localScale = new Vector3(breathWidth * 1.35f * snapIn * s, 1f, breathLength * 0.72f * snapIn * s);

            SetUberProps(groundSpillRenderer, vis * 0.52f, 0.08f, new Vector4(0f, 1f, 1f, 0.05f), _activeTime, 0.77f);
        }

        private void SetUberProps(Renderer rend, float visibility, float erosion, Vector4 wipe, float customTime, float seed)
        {
            rend.enabled = visibility > 0.004f;
            if (!rend.enabled) return;

            rend.GetPropertyBlock(_mpb);
            _mpb.SetFloat(AnimeVfxIds.ShaderVisibility, Mathf.Clamp01(visibility));
            _mpb.SetFloat(AnimeVfxIds.ShaderErosion, Mathf.Clamp01(erosion));
            _mpb.SetVector(WipeId, wipe);
            _mpb.SetFloat(AnimeVfxIds.ShaderCustomTime, customTime);
            _mpb.SetFloat(AnimeVfxIds.ShaderSeed, seed);
            rend.SetPropertyBlock(_mpb);
        }

        private void BillboardTowardCamera(Transform tr, float rollDeg)
        {
            var cam = Camera.main;
            if (cam != null)
            {
                var toCam = cam.transform.position - tr.position;
                if (toCam.sqrMagnitude > 0.001f)
                {
                    tr.rotation = Quaternion.LookRotation(Vector3.up, toCam.normalized) * Quaternion.Euler(0f, rollDeg, 0f);
                    return;
                }
            }
            // Fallback facing camera-forward in offscreen previews where Camera.main is null
            tr.localRotation = Quaternion.Euler(-90f, rollDeg, 0f);
        }

        private void HideAll()
        {
            CurrentBreathVisibility = 0f;
            ActiveWindRingCount = 0;
            SetHidden(outerHaloCone, outerHaloRenderer);
            SetHidden(outerCone, outerConeRenderer);
            SetHidden(innerCone, innerConeRenderer);
            SetHidden(mouthFlash, mouthFlashRenderer);
            SetHidden(groundSpill, groundSpillRenderer);
            HideArray(windRings, windRingRenderers);
            HideArray(celPuffs, celPuffRenderers);
            HideArray(sparks, sparkRenderers);
        }

        private void HideArray(Transform[] transforms, Renderer[] renderers)
        {
            if (transforms == null) return;
            for (var i = 0; i < transforms.Length; i++)
                SetHidden(transforms[i], renderers != null && i < renderers.Length ? renderers[i] : null);
        }

        private void SetHidden(Transform tr, Renderer rend)
        {
            if (tr != null) tr.localScale = Vector3.zero;
            if (rend != null)
            {
                rend.enabled = false;
                if (_mpb != null)
                {
                    rend.GetPropertyBlock(_mpb);
                    _mpb.SetFloat(AnimeVfxIds.ShaderVisibility, 0f);
                    rend.SetPropertyBlock(_mpb);
                }
            }
        }

        private static float EaseOutExpo(float t)
        {
            t = Mathf.Clamp01(t);
            return t >= 1f ? 1f : 1f - Mathf.Pow(2f, -10f * t);
        }

        private static float SmoothStep01(float edge0, float edge1, float x)
        {
            var t = Mathf.Clamp01((x - edge0) / Mathf.Max(0.00001f, edge1 - edge0));
            return t * t * (3f - 2f * t);
        }
    }
}
