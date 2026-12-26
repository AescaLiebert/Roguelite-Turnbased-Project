using UnityEngine;

namespace FightingAllstar.Presentation.Combat
{
    /// <summary>
    /// Deterministic prefab-authored VFX timeline for Xiangling's Pyronado.
    /// Owns Enter (ignition gust + twin cross-slashes + radial launch), Loop (clockwise
    /// slot-safe orbit with cel-eroding fireball puffs & ground light pool), Acting
    /// (turn-end wider forward slash expansion), and Exit (inward collapse + noise erosion).
    /// </summary>
    public sealed class PyronadoVisualTimeline : BattleEntityVisualTimeline
    {
        [Header("Orbit & Scale Tuning")]
        [Min(.4f)] public float idleOrbitRadius = 1.25f;
        [Min(.2f)] public float orbitHeight = 0.72f;
        [Min(30f)] public float orbitDegreesPerSecond = 248f;
        [Min(60f)] public float wheelSelfSpinDegreesPerSecond = 520f;
        [Min(.3f)] public float wheelScale = 1.05f;
        [Min(.5f)] public float actingForwardReach = 1.85f;
        [Min(1f)] public float actingSlashScale = 2.45f;

        [Header("Authored Prefab References")]
        public Transform wheelPivot;
        public Transform vortexDisc;
        public Renderer vortexDiscRenderer;
        public Transform outerWhipRing;
        public Renderer outerWhipRingRenderer;
        public Transform trailWake;
        public Renderer trailWakeRenderer;
        public Transform groundPool;
        public Renderer groundPoolRenderer;
        public Transform slashRoot;
        public Transform[] enterSlashes;
        public Renderer[] enterSlashRenderers;
        public Transform[] actingSlashes;
        public Renderer[] actingSlashRenderers;
        public Transform[] enterGusts;
        public Renderer[] enterGustRenderers;
        public Transform[] celPuffs;
        public Renderer[] celPuffRenderers;
        public Transform[] embers;
        public Renderer[] emberRenderers;

        private MaterialPropertyBlock _mpb;
        private Vector3 _actionLocalDir = Vector3.forward;
        private float _exitStartAngle;
        private float _exitStartRadius;
        private bool _exitCaptured;

        private static readonly int AgeId = Shader.PropertyToID("_Age");
        private static readonly int RevealId = Shader.PropertyToID("_Reveal");
        private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");
        private static readonly int SurgeId = Shader.PropertyToID("_Surge");
        private static readonly int VisibilityId = Shader.PropertyToID("_Visibility");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");
        private static readonly int PuffAgeId = Shader.PropertyToID("_PuffAge");

        public override bool UsesPresenterEffects => false;

        public float CurrentOrbitRadius { get; private set; }
        public float CurrentForwardOffset { get; private set; }
        public float CurrentActingSlashVisibility { get; private set; }

        public override float EvaluateVisibility(BattleEntityVisualState state, float elapsed, float duration, float fallback)
        {
            if (state == BattleEntityVisualState.Appearing)
                return Mathf.Clamp01(elapsed / Mathf.Max(0.05f, duration * 0.22f));
            if (state == BattleEntityVisualState.Despawning || state == BattleEntityVisualState.Breaking)
                return 1f - Smooth(Mathf.Clamp01(elapsed / Mathf.Max(0.05f, duration)));
            return 1f;
        }

        public override void Initialize(Renderer[] renderers)
        {
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            Clear();
        }

        public override void OnState(BattleEntityVisualState state, float presentationTime)
        {
            if (state == BattleEntityVisualState.Despawning || state == BattleEntityVisualState.Breaking)
            {
                _exitStartAngle = (presentationTime * orbitDegreesPerSecond) * Mathf.Deg2Rad;
                _exitStartRadius = CurrentOrbitRadius > 0.1f ? CurrentOrbitRadius : idleOrbitRadius;
                _exitCaptured = true;
            }
            else if (state == BattleEntityVisualState.Appearing)
            {
                _exitCaptured = false;
                _actionLocalDir = Vector3.forward;
            }
        }

        public override void OnAction(Vector3 targetWorldPosition, float presentationTime)
        {
            var localDelta = transform.InverseTransformPoint(targetWorldPosition);
            localDelta.y = 0f;
            _actionLocalDir = localDelta.sqrMagnitude > 0.001f ? localDelta.normalized : Vector3.forward;
        }

        public override void Sample(BattleEntityVisualState state, float elapsed, float duration,
            float presentationTime, float visibility, float pulse)
        {
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            var dur = Mathf.Max(0.05f, duration);
            var t = Mathf.Clamp01(elapsed / dur);
            var appearing = state == BattleEntityVisualState.Appearing;
            var acting = state == BattleEntityVisualState.Acting;
            var removing = state == BattleEntityVisualState.Despawning || state == BattleEntityVisualState.Breaking;

            // Default steady Loop parameters
            var orbitAngleRad = presentationTime * orbitDegreesPerSecond * Mathf.Deg2Rad;
            var radius = idleOrbitRadius;
            var wheelVis = 1f;
            var wheelReveal = 1f;
            var wheelDissolve = 0f;
            var surge = pulse * 0.45f;
            var localWheelScale = wheelScale;
            var forwardShift = Vector3.zero;
            var groundScale = 1f;
            var groundVis = 0.85f;
            var puffActiveStrength = 1f;

            if (appearing)
            {
                // Enter Beat 1..4 (0.85s): gusts & cross-slashes -> radial unwrap into Loop
                var launchT = Mathf.Clamp01(Mathf.InverseLerp(0.48f, 1.0f, t));
                var launchEase = 1f - Mathf.Pow(1f - launchT, 3f);
                radius = Mathf.Lerp(0.46f, idleOrbitRadius, launchEase);
                // Smooth deceleration from rapid launch spin into steady clockwise cadence
                var extraSpin = (1f - launchEase) * 2.1f;
                orbitAngleRad = (presentationTime * orbitDegreesPerSecond * Mathf.Deg2Rad) - extraSpin;
                wheelReveal = Smooth(Mathf.InverseLerp(0.42f, 0.88f, t));
                wheelVis = Smooth(Mathf.InverseLerp(0.36f, 0.56f, t));
                localWheelScale = wheelScale * Mathf.Lerp(0.55f, 1.0f, launchEase);
                // Two iconic HDR flash peaks (Beat 2 at ~0.32 and Beat 3 at ~0.58)
                var flashA = Mathf.Exp(-Mathf.Pow((t - 0.30f) / 0.11f, 2f)) * 1.15f;
                var flashB = Mathf.Exp(-Mathf.Pow((t - 0.56f) / 0.10f, 2f)) * 1.25f;
                surge = Mathf.Max(flashA, flashB);
                groundVis = Smooth(Mathf.InverseLerp(0.10f, 0.40f, t)) * (0.85f + surge * 0.35f);
                groundScale = Mathf.Lerp(0.75f, 1.15f, Smooth(Mathf.InverseLerp(0.15f, 0.72f, t)));
                puffActiveStrength = Smooth(Mathf.InverseLerp(0.42f, 0.70f, t));
            }
            else if (acting)
            {
                // Turn-end Attack: anticipation coil -> wider forward slash sweep -> smooth reel-in
                var coil = Mathf.Sin(Mathf.Clamp01(t / 0.24f) * Mathf.PI);
                var sweepWindow = Mathf.Sin(Mathf.Clamp01(Mathf.InverseLerp(0.18f, 0.78f, t)) * Mathf.PI);
                var sweepEase = Smooth(sweepWindow);
                var speedBonus = Smooth(Mathf.Clamp01(Mathf.InverseLerp(0.05f, 0.72f, t))) * 3.8f;
                orbitAngleRad += speedBonus;
                radius = Mathf.Lerp(idleOrbitRadius, idleOrbitRadius * 1.65f, sweepEase) - coil * 0.16f;
                forwardShift = _actionLocalDir * (actingForwardReach * sweepEase);
                localWheelScale = wheelScale * (1f + 0.34f * sweepEase + 0.14f * coil);
                surge = Mathf.Clamp(coil * 0.75f + sweepEase * 1.35f, 0f, 1.6f);
                groundScale = 1f + 0.95f * sweepEase;
                groundVis = 0.88f + 0.42f * sweepEase;
            }
            else if (removing)
            {
                // Exit: decelerating inward collapse + inner-to-outer noise erosion
                if (!_exitCaptured)
                {
                    _exitStartAngle = orbitAngleRad;
                    _exitStartRadius = idleOrbitRadius;
                    _exitCaptured = true;
                }
                var decelArc = (orbitDegreesPerSecond * Mathf.Deg2Rad) * dur * (t - 0.38f * t * t);
                orbitAngleRad = _exitStartAngle + decelArc;
                radius = Mathf.Lerp(_exitStartRadius, idleOrbitRadius * 0.66f, Smooth(t));
                wheelDissolve = Smooth(Mathf.InverseLerp(0.08f, 0.96f, t));
                wheelVis = 1f - Smooth(Mathf.InverseLerp(0.68f, 1.0f, t));
                localWheelScale = wheelScale * Mathf.Lerp(1.0f, 0.62f, Smooth(t));
                groundVis = (1f - Smooth(t)) * 0.85f;
                groundScale = Mathf.Lerp(1.0f, 0.65f, t);
                puffActiveStrength = 1f - Smooth(Mathf.InverseLerp(0.55f, 1.0f, t));
            }

            CurrentOrbitRadius = radius;
            CurrentForwardOffset = forwardShift.magnitude;

            // Clockwise orbit in Unity Y-up left-handed coordinates: (sin(a), y, cos(a))
            var bob = Mathf.Sin(presentationTime * 5.0f) * 0.035f + (removing ? Smooth(t) * 0.22f : 0f);
            var wheelLocalPos = forwardShift + new Vector3(Mathf.Sin(orbitAngleRad) * radius, orbitHeight + bob, Mathf.Cos(orbitAngleRad) * radius);

            if (wheelPivot != null)
            {
                wheelPivot.localPosition = wheelLocalPos;
                wheelPivot.localRotation = Quaternion.identity;
                wheelPivot.localScale = Vector3.one * localWheelScale;
            }

            // Primary Vortex Disc + counter-drifting Upper Whip Ring
            if (vortexDisc != null)
            {
                vortexDisc.localRotation = Quaternion.Euler(0f, presentationTime * wheelSelfSpinDegreesPerSecond, 0f);
                vortexDisc.localScale = new Vector3(1f, removing ? Mathf.Lerp(1f, 0.45f, t) : 1f, 1f);
            }
            ApplyShader(vortexDiscRenderer, presentationTime, wheelReveal, wheelDissolve, surge, wheelVis, 0.13f, 0f);

            if (outerWhipRing != null)
            {
                outerWhipRing.localRotation = Quaternion.Euler(4.5f * Mathf.Sin(presentationTime * 4.2f), -presentationTime * 190f, 3.5f * Mathf.Cos(presentationTime * 3.7f));
            }
            ApplyShader(outerWhipRingRenderer, presentationTime, wheelReveal, wheelDissolve, surge * 1.1f, wheelVis * 0.96f, 0.61f, 0f);

            // Curved orbital wake ribbon trailing clockwise behind the wheel
            if (trailWake != null)
            {
                trailWake.localPosition = forwardShift + Vector3.up * (orbitHeight + bob * 0.5f);
                trailWake.localRotation = Quaternion.Euler(0f, orbitAngleRad * Mathf.Rad2Deg, 0f);
                trailWake.localScale = new Vector3(radius, 1f, radius);
            }
            ApplyShader(trailWakeRenderer, presentationTime, wheelReveal, wheelDissolve, surge, wheelVis * (appearing ? Smooth(Mathf.InverseLerp(0.50f, 0.85f, t)) : 0.92f), 0.37f, 0f);

            // Ground bounce light pool tracking XZ under the Pyronado wheel (plus central flash during Enter)
            if (groundPool != null)
            {
                var poolPos = appearing ? Vector3.Lerp(Vector3.zero, wheelLocalPos, Smooth(Mathf.InverseLerp(0.45f, 0.95f, t))) : wheelLocalPos;
                groundPool.localPosition = new Vector3(poolPos.x, 0.015f, poolPos.z);
                groundPool.localRotation = Quaternion.Euler(0f, presentationTime * 42f, 0f);
                groundPool.localScale = Vector3.one * (1.55f * groundScale);
            }
            ApplyShader(groundPoolRenderer, presentationTime, 1f, removing ? t : 0f, surge, groundVis, 0.21f, 0f);

            SampleEnterEffects(appearing, t, presentationTime, surge);
            SampleActingForwardSlash(acting, t, presentationTime, surge);
            SampleCelFireballPuffs(appearing, acting, removing, t, presentationTime, orbitAngleRad, radius, forwardShift, puffActiveStrength);
            SampleEmbers(appearing, acting, removing, t, presentationTime, orbitAngleRad, radius, forwardShift, Mathf.Max(wheelVis, appearing ? 0.9f : 0f));
        }

        private void SampleEnterEffects(bool appearing, float t, float presentationTime, float surge)
        {
            // Enter Beat 1: Pale-gold wind gust ribbons spiraling inward around Xiangling
            if (enterGusts != null)
            {
                var gustVis = appearing ? Mathf.Sin(Mathf.Clamp01(t / 0.44f) * Mathf.PI) : 0f;
                for (var i = 0; i < enterGusts.Length; i++)
                {
                    var gust = enterGusts[i];
                    var rend = enterGustRenderers != null && i < enterGustRenderers.Length ? enterGustRenderers[i] : null;
                    if (gust != null && gustVis > 0.001f)
                    {
                        var phase = Mathf.Clamp01(t / 0.44f);
                        var ang = i * 120f + phase * 195f;
                        var r = Mathf.Lerp(1.32f, 0.72f, Smooth(phase));
                        gust.localPosition = new Vector3(0f, 0.24f + i * 0.22f + phase * 0.24f, 0f);
                        gust.localRotation = Quaternion.Euler(6f * (i - 1), ang, 8f * (i % 2 == 0 ? 1 : -1));
                        gust.localScale = new Vector3(r, 0.65f + 0.35f * gustVis, r);
                    }
                    ApplyShader(rend, presentationTime, 1f, 0f, surge, gustVis * 0.85f, i * 0.31f, 0f);
                }
            }

            // Enter Beats 1–3: Dark-backed diagonal ignition slash + twin cross-swirl arcs + launch ring
            if (enterSlashes != null)
            {
                for (var i = 0; i < enterSlashes.Length; i++)
                {
                    var slash = enterSlashes[i];
                    var rend = enterSlashRenderers != null && i < enterSlashRenderers.Length ? enterSlashRenderers[i] : null;
                    float vis = 0f, reveal = 1f, dissolve = 0f;
                    if (appearing)
                    {
                        var start = i == 0 ? 0.06f : i == 1 ? 0.18f : 0.42f;
                        var end = i == 0 ? 0.42f : i == 1 ? 0.56f : 0.78f;
                        var localT = Mathf.InverseLerp(start, end, t);
                        if (localT > 0.001f && localT < 0.999f)
                        {
                            vis = Mathf.Sin(localT * Mathf.PI);
                            reveal = Mathf.Clamp01(localT * 2.4f);
                            dissolve = Mathf.Clamp01(Mathf.InverseLerp(0.45f, 1.0f, localT));
                            if (slash != null)
                            {
                                var tiltX = i == 0 ? 22f : i == 1 ? -18f : 4f;
                                var tiltZ = i == 0 ? -14f : i == 1 ? 16f : 0f;
                                var yaw = i * 95f + localT * 310f;
                                var scale = i == 2 ? Mathf.Lerp(1.15f, 1.78f, Smooth(localT)) : Mathf.Lerp(1.35f, 1.92f, Smooth(localT));
                                slash.localPosition = Vector3.up * (i == 0 ? 0.92f : i == 1 ? 0.78f : 0.62f);
                                slash.localRotation = Quaternion.Euler(tiltX, yaw, tiltZ);
                                slash.localScale = Vector3.one * scale;
                            }
                        }
                    }
                    ApplyShader(rend, presentationTime, reveal, dissolve, surge, vis, 0.17f + i * 0.29f, 0f);
                }
            }
        }

        private void SampleActingForwardSlash(bool acting, float t, float presentationTime, float surge)
        {
            CurrentActingSlashVisibility = 0f;
            if (slashRoot != null)
            {
                var yaw = Mathf.Atan2(_actionLocalDir.x, _actionLocalDir.z) * Mathf.Rad2Deg;
                slashRoot.localRotation = Quaternion.Euler(0f, yaw, 0f);
            }
            if (actingSlashes == null) return;
            for (var i = 0; i < actingSlashes.Length; i++)
            {
                var slash = actingSlashes[i];
                var rend = actingSlashRenderers != null && i < actingSlashRenderers.Length ? actingSlashRenderers[i] : null;
                float vis = 0f, reveal = 1f, dissolve = 0f;
                if (acting)
                {
                    var start = i == 0 ? 0.18f : 0.26f;
                    var end = i == 0 ? 0.78f : 0.86f;
                    var localT = Mathf.InverseLerp(start, end, t);
                    if (localT > 0.001f && localT < 0.999f)
                    {
                        var ease = 1f - Mathf.Pow(1f - localT, 2.5f);
                        vis = Mathf.Sin(localT * Mathf.PI);
                        reveal = Mathf.Clamp01(localT * 2.5f);
                        dissolve = Mathf.Clamp01(Mathf.InverseLerp(0.48f, 1.0f, localT));
                        CurrentActingSlashVisibility = Mathf.Max(CurrentActingSlashVisibility, vis);
                        if (slash != null)
                        {
                            // Wide sweeping forward crescent expanding out toward enemy formation!
                            var sweepYaw = Mathf.Lerp(-70f, 115f, ease) + (i == 1 ? -28f : 0f);
                            var reach = actingForwardReach * (0.35f + 0.55f * ease);
                            var s = actingSlashScale * Mathf.Lerp(0.75f, 1.28f, ease) * (i == 1 ? 0.92f : 1.08f);
                            slash.localPosition = new Vector3(0f, orbitHeight + (i == 1 ? 0.34f : 0.08f), reach);
                            slash.localRotation = Quaternion.Euler(i == 1 ? -11f : 7f, sweepYaw, i == 1 ? 12f : -7f);
                            slash.localScale = new Vector3(s, 1.35f, s * 1.15f);
                        }
                    }
                }
                ApplyShader(rend, presentationTime, reveal, dissolve, surge * 1.25f, vis, 0.43f + i * 0.37f, 0f);
            }
        }

        private void SampleCelFireballPuffs(bool appearing, bool acting, bool removing, float t, float presentationTime,
            float orbitAngleRad, float radius, Vector3 forwardShift, float strength)
        {
            if (celPuffs == null) return;
            var cam = Camera.main;
            var count = celPuffs.Length;
            for (var i = 0; i < count; i++)
            {
                var puff = celPuffs[i];
                var rend = celPuffRenderers != null && i < celPuffRenderers.Length ? celPuffRenderers[i] : null;
                if (puff == null) continue;
                if (strength <= 0.001f)
                {
                    ApplyShader(rend, presentationTime, 1f, 0f, 0f, 0f, i * 0.2f, 1f);
                    continue;
                }

                // Deterministic staggered trail puffs shedding behind the clockwise wheel & eroding into C-crescents
                var cycle = Mathf.Repeat(presentationTime * 1.65f + (float)i / count, 1f);
                var lagAngle = orbitAngleRad - (0.35f + cycle * 1.55f);
                var driftRadius = radius + (0.10f + cycle * 0.38f) * Mathf.Sin(i * 2.17f + 0.7f);
                var liftY = orbitHeight + 0.06f + cycle * (removing ? 0.62f : 0.34f) + Mathf.Sin(i * 1.7f) * 0.08f;
                var localPos = forwardShift * (1f - cycle * 0.35f) + new Vector3(Mathf.Sin(lagAngle) * driftRadius, liftY, Mathf.Cos(lagAngle) * driftRadius);
                puff.localPosition = localPos;
                if (cam != null)
                    puff.rotation = Quaternion.LookRotation(cam.transform.forward, cam.transform.up) * Quaternion.Euler(0f, 0f, i * 73f + cycle * 65f);
                else
                    puff.localRotation = Quaternion.Euler(0f, 0f, i * 73f + cycle * 65f);

                var popScale = Mathf.Sin(Mathf.Clamp01(cycle / 0.22f) * Mathf.PI * 0.5f) * Mathf.Lerp(0.65f, 1.18f, cycle);
                var baseSize = (acting ? 0.82f : 0.66f) * (0.85f + 0.3f * ((i * 37) % 5) * 0.25f);
                puff.localScale = Vector3.one * (baseSize * popScale);

                var vis = strength * Mathf.Clamp01(cycle * 7f) * (1f - Smooth(Mathf.InverseLerp(0.75f, 1.0f, cycle)));
                ApplyShader(rend, presentationTime, 1f, 0f, acting ? 0.8f : 0f, vis, (i + 1) * 0.193f, cycle);
            }
        }

        private void SampleEmbers(bool appearing, bool acting, bool removing, float t, float presentationTime,
            float orbitAngleRad, float radius, Vector3 forwardShift, float strength)
        {
            if (embers == null) return;
            var cam = Camera.main;
            var count = embers.Length;
            for (var i = 0; i < count; i++)
            {
                var ember = embers[i];
                var rend = emberRenderers != null && i < emberRenderers.Length ? emberRenderers[i] : null;
                if (ember == null) continue;
                if (strength <= 0.001f)
                {
                    ApplyShader(rend, presentationTime, 1f, 0f, 0f, 0f, i * 0.13f, 0f);
                    continue;
                }
                var seed = (i + 1) * 0.6180339f;
                var cycle = Mathf.Repeat(presentationTime * (0.95f + (i % 4) * 0.22f) + seed, 1f);
                var ang = appearing ? (i * 2.39996f + cycle * 1.1f) : (orbitAngleRad - cycle * (1.2f + (i % 3) * 0.55f));
                var r = (appearing ? Mathf.Lerp(0.35f, 1.55f, cycle) : radius + (cycle * 0.55f - 0.12f) * (i % 2 == 0 ? 1f : -0.6f));
                var y = 0.22f + orbitHeight * 0.65f + cycle * (removing ? 1.45f : 1.05f) + Mathf.Sin(cycle * 6.28f + i) * 0.08f;
                ember.localPosition = forwardShift * (1f - cycle * 0.45f) + new Vector3(Mathf.Sin(ang) * r, y, Mathf.Cos(ang) * r);
                if (cam != null) ember.rotation = cam.transform.rotation;
                var size = (0.09f + (i % 3) * 0.035f) * (acting ? 1.3f : 1f) * (1f - cycle * 0.55f);
                ember.localScale = Vector3.one * size;
                var twinkle = 0.72f + 0.28f * Mathf.Sin(presentationTime * 14f + i * 3.1f);
                var vis = strength * Mathf.Clamp01(cycle * 6f) * (1f - Smooth(Mathf.InverseLerp(0.55f, 1.0f, cycle))) * twinkle;
                ApplyShader(rend, presentationTime, 1f, 0f, acting ? 0.9f : 0.2f, vis, seed, cycle);
            }
        }

        private void ApplyShader(Renderer renderer, float age, float reveal, float dissolve, float surge, float vis, float seed, float puffAge)
        {
            if (renderer == null) return;
            var active = vis > 0.002f;
            if (renderer.enabled != active) renderer.enabled = active;
            if (!active) return;
            renderer.GetPropertyBlock(_mpb);
            _mpb.SetFloat(AgeId, age);
            _mpb.SetFloat(RevealId, Mathf.Clamp01(reveal));
            _mpb.SetFloat(DissolveId, Mathf.Clamp01(dissolve));
            _mpb.SetFloat(SurgeId, Mathf.Max(0f, surge));
            _mpb.SetFloat(VisibilityId, Mathf.Clamp01(vis));
            _mpb.SetFloat(SeedId, seed);
            _mpb.SetFloat(PuffAgeId, Mathf.Clamp01(puffAge));
            renderer.SetPropertyBlock(_mpb);
        }

        private static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        public override void Clear()
        {
            _exitCaptured = false;
            _actionLocalDir = Vector3.forward;
            CurrentOrbitRadius = idleOrbitRadius;
            CurrentForwardOffset = 0f;
            CurrentActingSlashVisibility = 0f;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            DisableAll(enterSlashRenderers);
            DisableAll(actingSlashRenderers);
            DisableAll(enterGustRenderers);
            DisableAll(celPuffRenderers);
            DisableAll(emberRenderers);
            ApplyShader(vortexDiscRenderer, 0f, 1f, 0f, 0f, 0f, 0f, 0f);
            ApplyShader(outerWhipRingRenderer, 0f, 1f, 0f, 0f, 0f, 0f, 0f);
            ApplyShader(trailWakeRenderer, 0f, 1f, 0f, 0f, 0f, 0f, 0f);
            ApplyShader(groundPoolRenderer, 0f, 1f, 0f, 0f, 0f, 0f, 0f);
        }

        private void DisableAll(Renderer[] renderers)
        {
            if (renderers == null) return;
            for (var i = 0; i < renderers.Length; i++)
                ApplyShader(renderers[i], 0f, 1f, 0f, 0f, 0f, 0f, 0f);
        }
    }
}
