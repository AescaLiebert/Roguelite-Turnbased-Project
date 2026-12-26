using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FightingAllstar.Presentation.Combat
{
    public enum ShieldVisualPhase { Dormant, Entering, Active, Expiring, Breaking }

    /// <summary>Pooled presentation for an authored barrier profile. Capacity comes only from replayed combat state.</summary>
    [ExecuteAlways]
    public sealed class ActorShieldVisual : MonoBehaviour
    {
        [SerializeField] private ShieldVisualProfile profile;
        [SerializeField] private Transform geometry;
        [SerializeField] private MeshRenderer shell;
        [SerializeField] private List<Transform> facets = new List<Transform>();
        [SerializeField] private ParticleSystem motes, fragments;
        [SerializeField] private AudioSource audioSource;
        private MaterialPropertyBlock _block;
        private float _radius, _phaseStarted, _pulseStarted = -100, _pulseDuration, _pulseStrength;
        private bool _configured, _hidden;
        private Action _finished;
        private int _audioVariation;
        private Vector3 _impactDirection = Vector3.forward;
        private bool _directionalPulse;
        public ShieldVisualPhase Phase { get; private set; }
        public int Capacity { get; private set; }
        public ShieldVisualProfile Profile => profile;
        public bool IsEntering => Phase == ShieldVisualPhase.Entering;
        public bool IsExiting => Phase == ShieldVisualPhase.Expiring || Phase == ShieldVisualPhase.Breaking;
        public Transform Geometry => geometry;

        public void BuildForProfile(ShieldVisualProfile settings)
        {
            profile = settings;
            if (geometry != null && shell != null && facets.Count == profile.FacetCount) return;
            if (geometry != null) ReleaseObject(geometry.gameObject);
            geometry = new GameObject("Gold shell and crystal facets").transform;
            geometry.SetParent(transform, false); facets.Clear();
            shell = MeshPart("Enclosing faceted shell", profile.ShellMesh, geometry);
            for (var i = 0; i < profile.FacetCount; i++)
                facets.Add(MeshPart("Crystal facet " + (i + 1), profile.FacetMesh, geometry).transform);
            motes = Particles("Quiet crystal motes", geometry, false);
            fragments = Particles("Formation and break fragments", geometry, true);
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false; audioSource.spatialBlend = .3f;
            audioSource.rolloffMode = AudioRolloffMode.Linear; audioSource.minDistance = 2; audioSource.maxDistance = 18;
        }

        public void Configure(ShieldVisualProfile settings, float height, float bodyRadius, Vector3 localCenter, Action finished = null)
        {
            BuildForProfile(settings);
            var enclosingRadius = Mathf.Sqrt(height * height * .25f + bodyRadius * bodyRadius);
            _radius = Mathf.Max(.35f, enclosingRadius * profile.HeightScale, height * profile.RadiusPerHeight);
            transform.localPosition = localCenter;
            transform.localRotation = Quaternion.identity;
            var parentScale = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
            transform.localScale = new Vector3(1 / Mathf.Max(.001f, Mathf.Abs(parentScale.x)),
                1 / Mathf.Max(.001f, Mathf.Abs(parentScale.y)), 1 / Mathf.Max(.001f, Mathf.Abs(parentScale.z)));
            _configured = true; _hidden = false; _finished = finished;
            Capacity = 0; Phase = ShieldVisualPhase.Dormant; _pulseStarted = -100; _directionalPulse = false;
            geometry.gameObject.SetActive(true);
            StopParticles();
        }

        public void Synchronize(int capacity, bool grantFeedback, bool damageFeedback, float now)
        {
            capacity = Mathf.Max(0, capacity);
            var previous = Capacity;
            Capacity = capacity;
            if (capacity > 0)
            {
                if (previous == 0 || IsExiting || Phase == ShieldVisualPhase.Dormant)
                {
                    _phaseStarted = now;
                    _directionalPulse = false;
                    Phase = grantFeedback ? ShieldVisualPhase.Entering : ShieldVisualPhase.Active;
                    geometry.gameObject.SetActive(!_hidden);
                    if (grantFeedback) { Sound(SFXLibrary.Load()?.shieldEntry ?? default); Burst(10, false); }
                    if (!_hidden && Application.isPlaying) motes.Play(false);
                }
                else if (grantFeedback && capacity > previous)
                {
                    _directionalPulse = false; Pulse(now, profile.RefreshDuration, .75f); Sound(SFXLibrary.Load()?.shieldRefresh ?? default); Burst(3, false);
                }
                else if (damageFeedback && capacity < previous)
                {
                    _directionalPulse = true; Pulse(now, profile.HitDuration, 1.15f); Sound(SFXLibrary.Load()?.shieldHit ?? default); Burst(2, false);
                }
            }
            else if (previous > 0)
            {
                _phaseStarted = now;
                _directionalPulse = false;
                Phase = damageFeedback ? ShieldVisualPhase.Breaking : ShieldVisualPhase.Expiring;
                if (Application.isPlaying) motes.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                var sfx = SFXLibrary.Load();
                Sound(sfx != null ? (damageFeedback ? sfx.shieldBreak : sfx.shieldExpiry) : default);
                Burst(damageFeedback ? 18 : 5, damageFeedback);
            }
            EvaluateAt(now);
        }

        public void SetHidden(bool hidden)
        {
            _hidden = hidden;
            if (hidden && IsEntering) Phase = ShieldVisualPhase.Active;
            if (geometry != null) geometry.gameObject.SetActive(!hidden && Phase != ShieldVisualPhase.Dormant);
            if (hidden) { StopParticles(); if (audioSource != null) audioSource.Stop(); }
            else if (Capacity > 0 && Application.isPlaying) motes.Play(false);
        }

        public void ResetForPool()
        {
            Capacity = 0; Phase = ShieldVisualPhase.Dormant; _configured = false; _finished = null;
            StopParticles(); if (audioSource != null) audioSource.Stop();
            gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            if (_configured) EvaluateAt(Time.unscaledTime);
        }

        private void Pulse(float now, float duration, float strength)
        { _pulseStarted = now; _pulseDuration = duration; _pulseStrength = strength; }

        public void ImpactFrom(Vector3 worldPosition)
        {
            var direction = worldPosition - transform.position;
            if (direction.sqrMagnitude > .001f) _impactDirection = direction.normalized;
        }

        public void EvaluateAt(float now)
        {
            if (!_configured || geometry == null || profile == null) return;
            var opacity = 1f; var reveal = 1f; var expansion = 1f; var scatter = 0f;
            var age = Mathf.Max(0, now - _phaseStarted);
            var flash = Mathf.Sin(Mathf.Clamp01((now - _pulseStarted) / Mathf.Max(.01f, _pulseDuration)) * Mathf.PI) * _pulseStrength;
            if (Phase == ShieldVisualPhase.Entering)
            {
                var progress = Mathf.Clamp01(age / profile.EntryDuration);
                reveal = profile.EntryCurve.Evaluate(progress);
                expansion = Mathf.Lerp(.78f, 1, Mathf.Sin(reveal * Mathf.PI * .5f));
                flash += Mathf.Sin(progress * Mathf.PI) * .9f;
                if (progress >= 1) Phase = ShieldVisualPhase.Active;
            }
            else if (IsExiting)
            {
                var broken = Phase == ShieldVisualPhase.Breaking;
                var progress = Mathf.Clamp01(age / (broken ? profile.BreakDuration : profile.ExpiryDuration));
                var curve = profile.ExitCurve.Evaluate(progress);
                opacity = 1 - curve;
                scatter = curve * (broken ? .75f : .1f);
                reveal = broken ? 1 : 1 - curve;
                flash += broken ? Mathf.Sin(progress * Mathf.PI) * 1.4f : 0;
                if (progress >= 1)
                {
                    Phase = ShieldVisualPhase.Dormant; StopParticles();
                    geometry.gameObject.SetActive(false);
                    var finished = _finished; _finished = null; finished?.Invoke();
                    return;
                }
            }
            if (Phase == ShieldVisualPhase.Dormant) opacity = 0;
            geometry.localScale = Vector3.one * (_radius * expansion);
            geometry.localRotation = Quaternion.Euler(0, now * profile.OrbitDegreesPerSecond, 0);
            SetMaterial(shell, opacity, reveal, flash, now, 0, profile.SurfaceOpacity, profile.ShellEdgeOpacity);
            for (var i = 0; i < facets.Count; i++)
            {
                var phase = (i + .5f) / facets.Count;
                var angle = phase * Mathf.PI * 2;
                var direction = new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle));
                var bob = Mathf.Sin(now * .9f + i * 1.7f) * .025f;
                facets[i].localPosition = direction * (1.02f + scatter) + Vector3.up * (bob + scatter * ((i % 3 - 1) * .2f));
                facets[i].localRotation = Quaternion.LookRotation(direction) * Quaternion.Euler(scatter * (i % 2 == 0 ? 40 : -40), 0, i % 2 == 0 ? 8 : -8);
                facets[i].localScale = new Vector3(1.15f, .6f + (i % 2) * .08f, .7f);
                SetMaterial(facets[i].GetComponent<MeshRenderer>(), opacity, reveal, flash, now, phase,
                    profile.FacetOpacity, profile.EdgeOpacity * 1.2f);
            }
            if (motes != null) SetMaterial(motes.GetComponent<Renderer>(), opacity, 1, flash, now, 0, .2f, .7f);
            if (fragments != null) SetMaterial(fragments.GetComponent<Renderer>(), opacity, 1, flash, now, 0, .3f, .8f);
        }

        private void SetMaterial(Renderer renderer, float opacity, float reveal, float flash, float now, float phase, float face, float edge)
        {
            if (renderer == null) return;
            if (_block == null) _block = new MaterialPropertyBlock();
            _block.Clear(); _block.SetColor("_Tint", profile.Tint); _block.SetColor("_EdgeTint", profile.EdgeTint);
            _block.SetFloat("_Opacity", _hidden ? 0 : opacity); _block.SetFloat("_Reveal", reveal);
            _block.SetFloat("_Flash", flash); _block.SetFloat("_Clock", now); _block.SetFloat("_Phase", phase);
            _block.SetFloat("_FaceOpacity", face); _block.SetFloat("_EdgeOpacity", edge);
            _block.SetVector("_ShieldCenter", transform.position);
            _block.SetVector("_ImpactDirection", new Vector4(_impactDirection.x, _impactDirection.y, _impactDirection.z, _directionalPulse ? 1 : 0));
            renderer.SetPropertyBlock(_block);
        }

        private MeshRenderer MeshPart(string label, Mesh mesh, Transform parent)
        {
            var part = new GameObject(label); part.transform.SetParent(parent, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>(); renderer.sharedMaterial = profile.Material;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off; renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return renderer;
        }

        private ParticleSystem Particles(string label, Transform parent, bool burst)
        {
            var part = new GameObject(label); part.transform.SetParent(parent, false);
            var ps = part.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); var main = ps.main;
            main.playOnAwake = false; main.loop = !burst; main.duration = 2;
            main.startLifetime = burst ? .45f : 1.1f; main.startSpeed = burst ? .7f : .045f;
            main.startSize = burst ? .07f : .025f; main.maxParticles = burst ? 32 : 18;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startRotation3D = true; main.startRotationX = new ParticleSystem.MinMaxCurve(0, Mathf.PI);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0, Mathf.PI);
            var emission = ps.emission; emission.rateOverTime = burst ? 0 : profile.ParticleDensity * 5;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = 1; shape.radiusThickness = .05f;
            var color = ps.colorOverLifetime; color.enabled = true;
            var gradient = new Gradient(); gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(.8f, .12f), new GradientAlphaKey(0, 1) }); color.color = gradient;
            var size = ps.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, .25f, 1, 0));
            var renderer = ps.GetComponent<ParticleSystemRenderer>(); renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = profile.ShardMesh; renderer.sharedMaterial = profile.Material;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            return ps;
        }

        private void Burst(int count, bool outward)
        {
            if (_hidden || !Application.isPlaying || fragments == null) return;
            var main = fragments.main; main.startSpeed = outward ? 1.3f : .25f;
            fragments.Emit(count);
        }
        private void StopParticles()
        {
            if (motes != null) motes.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (fragments != null) fragments.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
        private void Sound(SfxEntry entry)
        {
            if (_hidden || !Application.isPlaying || !entry.HasClip || audioSource == null) return;
            SFXLibrary.Load()?.ApplyChannel(audioSource, AudioChannel.SFX);
            entry.PlayOneShot(audioSource, ((_audioVariation++ % 3) - 1) * .035f);
        }
        private static void ReleaseObject(UnityEngine.Object target)
        { if (Application.isPlaying) Destroy(target); else DestroyImmediate(target); }
    }
}
