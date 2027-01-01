using System.Collections;
using System.Collections.Generic;
using FightingAllstar.Core.Content;
using UnityEngine;
using UnityEngine.Rendering;

namespace FightingAllstar.Presentation.Combat
{
    public sealed partial class BattleStagePresenter
    {
        // Starting values; see Tests/CombatPresentation/ReferencePresentation.md for tuning checks.
        private readonly Dictionary<string, GameObject> _readyAuras = new Dictionary<string, GameObject>();
        private readonly HashSet<string> _suppressedPersistentEffects = new HashSet<string>();
        private readonly List<GameObject> _bursts = new List<GameObject>();
        private Material _energyMaterial;
        private AudioSource _cueSource;
        private SFXLibrary _sfxLibrary;
        private readonly Dictionary<SfxCue, float> _lastCue = new Dictionary<SfxCue, float>();
        private readonly Dictionary<ElementalReactionId, float> _lastReaction = new Dictionary<ElementalReactionId, float>();

        public IEnumerator EnterFromSky(string id)
        {
            yield return RecoverAttacker();
            if (!TryView(id, out var view)) yield break;

            var landingPose = new Pose(view.position, view.rotation);
            var landingScale = view.localScale;
            var modelHeight = 1f;
            foreach (var renderer in view.GetComponentsInChildren<Renderer>())
            {
                if (renderer is ParticleSystemRenderer || renderer is LineRenderer || ActorVisualEffect.IsEffectRenderer(renderer)) continue;
                modelHeight = Mathf.Max(modelHeight, renderer.bounds.size.y);
            }

            // Starting values: a model-relative drop keeps small and large fighters readable.
            // Validate by checking that all formation slots land clearly without slowing turn flow.
            var dropHeight = Mathf.Clamp(modelHeight * 2.4f, 4.5f, 7.5f);
            view.position = landingPose.position + Vector3.up * dropHeight;
            view.rotation = landingPose.rotation * Quaternion.Euler(-8f, 0f, 0f);
            view.localScale = landingScale * .92f;
            TriggerIfPresent(view, "Fall");

            yield return Tween(.48f, t =>
            {
                var fall = t * t;
                view.position = Vector3.LerpUnclamped(landingPose.position + Vector3.up * dropHeight,
                    landingPose.position, fall);
                view.rotation = Quaternion.Slerp(landingPose.rotation * Quaternion.Euler(-8f, 0f, 0f),
                    landingPose.rotation, fall);
                view.localScale = Vector3.Lerp(landingScale * .92f, landingScale, fall);
            }, smooth: false);

            PlayCue(SfxCue.FighterLanding);
            Pulse(id, new Color(.35f, .85f, 1f));
            TriggerIfPresent(view, "Land");
            yield return Tween(.1f, t => view.localScale = Vector3.Scale(landingScale,
                new Vector3(1f + .08f * t, 1f - .12f * t, 1f + .08f * t)));
            yield return Tween(.14f, t => view.localScale = Vector3.Lerp(
                Vector3.Scale(landingScale, new Vector3(1.08f, .88f, 1.08f)), landingScale, t));

            view.SetPositionAndRotation(landingPose.position, landingPose.rotation);
            view.localScale = landingScale;
            TriggerIfPresent(view, "Idle");
        }

        /// <summary>
        /// Restores a defeated fighter to their original formation slot with a one-shot golden wing VFX burst
        /// (no looping status aura) before Draft mode and SUB deployment.
        /// </summary>
        public IEnumerator ReviveAtOriginalPosition(string id, string vfxKey)
        {
            yield return RecoverAttacker();
            if (string.IsNullOrEmpty(id) || !TryView(id, out var view)) yield break;

            if (_defeatByFighter.TryGetValue(id, out var defeatRoutine))
            {
                if (defeatRoutine != null) StopCoroutine(defeatRoutine);
                _defeatByFighter.Remove(id);
            }
            _lethalReactionHandled.Remove(id);
            _lethalDeadTransforms.Remove(view);
            _reactionPoses.Remove(view);

            var targetScale = _scales.TryGetValue(id, out var savedScale) ? savedScale : Vector3.one;
            var targetPose = new Pose(view.position, view.rotation);
            view.gameObject.SetActive(true);
            foreach (var collider in view.GetComponentsInChildren<Collider>(includeInactive: true))
                collider.enabled = true;
            view.SetPositionAndRotation(targetPose.position, targetPose.rotation);
            view.localScale = targetScale;
            RememberPose(id);
            TriggerIfPresent(view, "Idle");

            // Play the one-shot golden wing revive VFX aura (no looping animation for state).
            var effectKind = ActorVisualEffectRules.ResolveReviveEffect(vfxKey);
            ActorEffects(id)?.Play(effectKind);
            PlayCue(SfxCue.PassiveTriggered);
            Pulse(id, new Color(1f, 0.84f, 0.16f));

            yield return Tween(0.85f, t =>
            {
                var rise = Mathf.Sin(t * Mathf.PI) * 0.16f;
                var scalePulse = 1f + 0.06f * Mathf.Sin(t * Mathf.PI);
                view.position = targetPose.position + Vector3.up * rise;
                view.localScale = targetScale * scalePulse;
            });

            view.SetPositionAndRotation(targetPose.position, targetPose.rotation);
            view.localScale = targetScale;
            TriggerIfPresent(view, "Idle");
        }

        private static float FighterRadius(Transform view)
        {
            return TryGetFighterBounds(view, out var bounds)
                ? Mathf.Max(.45f, Mathf.Max(bounds.extents.x, bounds.extents.z))
                : .45f;
        }

        public void SetUltimateReady(string id, bool ready)
        {
            if (_readyAuras.TryGetValue(id, out var existing))
            {
                if (ready && existing != null)
                {
                    existing.SetActive(!_suppressedPersistentEffects.Contains(id));
                    return;
                }
                if (existing != null) ActorVisualEffectGeometry.Release(existing);
                _readyAuras.Remove(id);
            }
            if (!ready || !TryView(id, out var view)) return;
            var aura = UltimateReadyAura.Create(view, FighterGroundPosition(view), FighterRadius(view), FighterHeight(view));
            aura.transform.SetParent(view, true);
            aura.SetActive(!_suppressedPersistentEffects.Contains(id));
            _readyAuras[id] = aura;
        }

        private readonly Dictionary<string, GameObject> _stanceAuras = new Dictionary<string, GameObject>();
        public void SetStance(string id, bool active)
        {
            if (_stanceAuras.TryGetValue(id, out var existing))
            {
                if (active && existing != null)
                {
                    existing.SetActive(!_suppressedPersistentEffects.Contains(id));
                    return;
                }
                if (existing != null) ActorVisualEffectGeometry.Release(existing);
                _stanceAuras.Remove(id);
            }
            if (!active || !TryView(id, out var view)) return;
            var aura = CreateEnergy(FighterGroundPosition(view), new Color(.2f, .8f, 1f), true, FighterRadius(view) + .1f);
            aura.name = "Stance Aura";
            aura.transform.SetParent(view, true);
            aura.SetActive(!_suppressedPersistentEffects.Contains(id));
            _stanceAuras[id] = aura;
        }

        private static float FighterHeight(Transform view)
        {
            return TryGetFighterBounds(view, out var bounds)
                ? Mathf.Clamp(bounds.size.y, 1.7f, 4.2f)
                : 2f;
        }

        private static Vector3 FighterGroundPosition(Transform view)
        {
            if (!TryGetFighterBounds(view, out var bounds)) return view.position;
            return new Vector3(view.position.x, bounds.min.y, view.position.z);
        }

        private static bool TryGetFighterBounds(Transform view, out Bounds bounds)
        {
            bounds = default;
            var foundRenderer = false;
            foreach (var renderer in view.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || renderer is ParticleSystemRenderer || renderer is LineRenderer ||
                    IsShieldRenderer(renderer) || ActorVisualEffect.IsEffectRenderer(renderer)) continue;
                if (!foundRenderer)
                {
                    bounds = renderer.bounds;
                    foundRenderer = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }
            return foundRenderer;
        }

        public IEnumerator WaitForActionEnd(string id)
        {
            if (!TryView(id, out var view)) yield break;
            var animator = view.GetComponentInChildren<Animator>();
            if (animator == null || animator.runtimeAnimatorController == null || !animator.isActiveAndEnabled) yield break;
            yield return null;
            // Starting watchdog; malformed action clips must not lock playback.
            var deadline = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < deadline)
            {
                var state = animator.GetCurrentAnimatorStateInfo(0);
                if (!animator.IsInTransition(0) && (state.IsName("Idle") || state.IsTag("Idle") ||
                    state.normalizedTime >= 1f)) break;
                yield return null;
            }
            TriggerIfPresent(view, "Idle");
        }

        public void Pulse(string id, Color color)
        {
            if (!TryView(id, out var view)) return;
            var burst = CreateEnergy(FighterGroundPosition(view), color, false, FighterRadius(view) + .25f);
            _bursts.Add(burst);
            if (Application.isPlaying) Destroy(burst, .85f);
            else DestroyImmediate(burst);
            _bursts.RemoveAll(item => item == null);
        }

        private GameObject CreateEnergy(Vector3 position, Color color, bool loop, float radius)
        {
            var root = new GameObject(loop ? "Ultimate Ready Aura" : "Skill Energy");
            root.transform.position = position + Vector3.up * .06f;
            EnsureEnergyMaterial();
            var ring = root.AddComponent<LineRenderer>();
            ring.sharedMaterial = _energyMaterial;
            ring.useWorldSpace = false;
            ring.loop = true;
            ring.positionCount = 48;
            ring.widthMultiplier = .055f;
            ring.startColor = ring.endColor = color;
            for (var i = 0; i < 48; i++)
            {
                var angle = i * Mathf.PI * 2 / 48;
                ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, 0, Mathf.Sin(angle) * radius));
            }
            var particles = root.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.loop = loop;
            main.duration = .7f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.3f, .7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3f);
            main.startSize = new ParticleSystem.MinMaxCurve(.035f, .09f);
            main.startColor = color;
            main.maxParticles = 80;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = radius;
            shape.rotation = new Vector3(-90, 0, 0);
            shape.randomDirectionAmount = .15f;
            var emission = particles.emission;
            emission.rateOverTime = loop ? 26 : 0;
            if (!loop) emission.SetBursts(new[] { new ParticleSystem.Burst(0, 28) });
            var velocity = particles.velocityOverLifetime;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = 0f;
            velocity.y = 1.2f;
            velocity.z = 0f;
            velocity.enabled = true;
            var fade = particles.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(color, 0), new GradientColorKey(color, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .12f), new GradientAlphaKey(0, 1) });
            fade.color = gradient;
            var renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _energyMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 3;
            particles.Play();
            return root;
        }

        private void EnsureEnergyMaterial()
        {
            if (_energyMaterial != null) return;
            var shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader != null) _energyMaterial = new Material(shader) { name = "Runtime Energy Lines" };
        }

        public void ClearAuras()
        {
            ClearDraftStances();
            ClearElectrifySpreads();
            ClearActorVisualEffects();
            foreach (var aura in _readyAuras.Values) if (aura != null) ActorVisualEffectGeometry.Release(aura);
            _readyAuras.Clear();
            foreach (var aura in _stanceAuras.Values) if (aura != null) ActorVisualEffectGeometry.Release(aura);
            _stanceAuras.Clear();
            foreach (var aura in _shieldAuras.Values) if (aura != null) DestroyShieldVisual(aura);
            _shieldAuras.Clear();
            _suppressedPersistentEffects.Clear();
            foreach (var burst in _bursts) if (burst != null) DestroyShieldVisual(burst);
            _bursts.Clear();
            if (_cueSource != null) _cueSource.Stop();
            _lastCue.Clear();
            _lastReaction.Clear();
            ClearHits();
        }

        public void PlayCue(SfxCue cue)
        {
            if (!Application.isPlaying || !isActiveAndEnabled) return;
            if (_sfxLibrary == null) _sfxLibrary = SFXLibrary.Load();
            if (_sfxLibrary == null) return;
            var entry = _sfxLibrary.GetCue(cue);
            if (!entry.HasClip) return;
            var now = Time.unscaledTime;
            if (_lastCue.TryGetValue(cue, out var last) && now - last < (cue == SfxCue.UltimateCutIn ? .95f : .078f)) return;
            _lastCue[cue] = now;
            PlayLibraryEntry(entry);
        }

        public void PlayReaction(ElementalReactionId reaction)
        {
            if (!Application.isPlaying || !isActiveAndEnabled) return;
            if (_sfxLibrary == null) _sfxLibrary = SFXLibrary.Load();
            if (_sfxLibrary == null) return;
            var entry = _sfxLibrary.GetReactionSfx(reaction);
            if (!entry.HasClip) return;
            var now = Time.unscaledTime;
            if (_lastReaction.TryGetValue(reaction, out var last) && now - last < .078f) return;
            _lastReaction[reaction] = now;
            PlayLibraryEntry(entry);
        }

        private void PlayLibraryEntry(in SfxEntry entry)
        {
            if (_cueSource == null)
            {
                _cueSource = gameObject.AddComponent<AudioSource>();
                _cueSource.playOnAwake = false;
                _cueSource.spatialBlend = 0;
                _cueSource.dopplerLevel = 0;
            }
            _sfxLibrary.ApplyChannel(_cueSource, AudioChannel.SFX);
            entry.PlayOneShot(_cueSource);
        }

        private void OnDestroy()
        {
            ClearAuras();
            if (_energyMaterial != null) ActorVisualEffectGeometry.Release(_energyMaterial);
            if (_electrifyWetMaterial != null) ActorVisualEffectGeometry.Release(_electrifyWetMaterial);
            if (_electrifyWetMesh != null) ActorVisualEffectGeometry.Release(_electrifyWetMesh);
            if (_shieldSurfaceMaterial != null) ActorVisualEffectGeometry.Release(_shieldSurfaceMaterial);
            if (_shieldNodeMaterial != null) ActorVisualEffectGeometry.Release(_shieldNodeMaterial);
            _sfxLibrary = null;
        }
    }
}
