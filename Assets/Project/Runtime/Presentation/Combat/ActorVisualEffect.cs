using System.Collections.Generic;
using FightingAllstar.Presentation.VFX;
using UnityEngine;
using UnityEngine.VFX;

namespace FightingAllstar.Presentation.Combat
{
    /// <summary>Actor-owned lifetime and pooled VFX Graph + procedural AVE. Never changes combat state.</summary>
    [DisallowMultipleComponent]
    public sealed partial class ActorVisualEffect : MonoBehaviour
    {
        private sealed class Piece
        {
            public Transform Transform;
            public MeshRenderer[] Renderers;
            public Color Color;
            public Vector3 Position;
            public Quaternion Rotation;
            public float Scale;
        }

        private sealed class Burst
        {
            public ActorVisualEffectKind Kind;
            public Transform Root;
            public VisualEffect Vfx;
            public HeadStatusVfxPreset Preset;
            public float Started;
            public bool Active;
            public readonly List<Piece> Pieces = new List<Piece>();
        }

        private ActorVisualEffectGeometry _geometry;
        private TekkenRageArtStatusVisual _rageArt;
        private ActorVisualEffectSettings _settings;
        private HeadStatusVfxCatalog _headStatusCatalog;
        private AudioSource _headStatusSfx;
        private Transform _burstContainer;
        private Vector3 _standingBoundsCenterOffset;
        private bool _ownsSettings;
        private static float s_lastHeadStatusSfxTime = -10f;
        private readonly Dictionary<ActorVisualEffectKind, Burst> _bursts = new Dictionary<ActorVisualEffectKind, Burst>();
        private readonly List<Piece> _stars = new List<Piece>();
        private Transform _stunRoot;
        private Transform _model;
        private Vector3 _modelPosition;
        private Quaternion _modelRotation;
        private bool _poseCaptured;
        private bool _stunned;
        private bool _hidden;
        private float _flinchStarted = -100f;
        private float _stunStarted;
        private float _height = 2f;
        private float _groundOffset;
        private Animator _animator;
        private bool _hasStunBool;
        private bool _stunBoolBefore;
        private bool _stunBoolCaptured;
        private static readonly int StunnedParameter = Animator.StringToHash("Stunned");

        public bool IsStunned => _stunned;
        public float GrantDuration { get { Ensure(); return _settings.GrantDuration; } }
        public float FlinchDuration { get { Ensure(); return _settings.StunFlinchDuration; } }
        public int ActiveGrantCount
        {
            get { var count = ActiveTriggeredModelStatusCount; foreach (var b in _bursts.Values) if (b.Active) count++; return count; }
        }

        private void Ensure()
        {
            if (_geometry != null) return;
            _geometry = new ActorVisualEffectGeometry();
            _settings = Resources.Load<ActorVisualEffectSettings>("ActorVisualEffectSettings");
            if (_settings == null) { _settings = ScriptableObject.CreateInstance<ActorVisualEffectSettings>(); _ownsSettings = true; }
            _headStatusCatalog = HeadStatusVfxCatalog.Load();
            _model = transform.Find("Model");
            _animator = GetComponentInChildren<Animator>();
            if (_model == null && _animator != null && _animator.transform != transform) _model = _animator.transform;
            if (_animator != null && _animator.runtimeAnimatorController != null)
                foreach (var parameter in _animator.parameters)
                    if (parameter.nameHash == StunnedParameter && parameter.type == AnimatorControllerParameterType.Bool)
                        _hasStunBool = true;
            var found = false;
            var bounds = new Bounds();
            foreach (var renderer in GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || renderer is LineRenderer || renderer is ParticleSystemRenderer ||
                    renderer is VFXRenderer || IsEffectRenderer(renderer)) continue;
                if (!found) { bounds = renderer.bounds; found = true; } else bounds.Encapsulate(renderer.bounds);
            }
            if (found)
            {
                _height = Mathf.Clamp(bounds.size.y, 1.5f, 4.2f);
                _groundOffset = bounds.min.y - transform.position.y;
                _bodyRadius = Mathf.Clamp(Mathf.Max(bounds.extents.x, bounds.extents.z), .35f, 1.2f);
                _standingBoundsCenterOffset = new Vector3(
                    bounds.center.x - transform.position.x,
                    0f,
                    bounds.center.z - transform.position.z);
            }
        }

        public static bool IsEffectRenderer(Renderer renderer)
        {
            if (renderer is VFXRenderer) return true;
            if (renderer.GetComponentInParent<ActorShieldVisual>() != null) return true;
            for (var t = renderer.transform; t != null; t = t.parent)
                if (t.name.StartsWith("AVE ") || t.name.StartsWith("Shield ") ||
                    t.name == "Active Shield Aura" || t.name.EndsWith("Aura")) return true;
            return false;
        }

        public void Synchronize(bool stunned, bool hidden = false)
        {
            Ensure();
            SetHidden(hidden);
            if (_stunned == stunned) return;
            _stunned = stunned;
            if (stunned)
            {
                _stunStarted = Time.unscaledTime;
                CapturePose();
                if (_hasStunBool)
                {
                    _stunBoolBefore = _animator.GetBool(StunnedParameter); _stunBoolCaptured = true;
                    _animator.SetBool(StunnedParameter, true);
                }
                CreateStars();
                _stunRoot.gameObject.SetActive(!hidden);
            }
            else
            {
                if (!_paralyzed && !_frozen) RestorePose();
                else if (_stunBoolCaptured)
                { _animator.SetBool(StunnedParameter, _stunBoolBefore); _stunBoolCaptured = false; }
                if (_stunRoot != null) _stunRoot.gameObject.SetActive(false);
                _flinchStarted = -100f;
            }
        }

        public void SynchronizeRageArt(bool active)
        {
            if (active && _rageArt == null)
            {
                Ensure();
                _rageArt = TekkenRageArtStatusVisual.Create(transform, _height, _groundOffset, _bodyRadius);
            }
            _rageArt?.Synchronize(active, _hidden);
        }

        public void SetHidden(bool hidden)
        {
            _hidden = hidden;
            if (hidden) RestorePose(false);
            if (_stunRoot != null) _stunRoot.gameObject.SetActive(_stunned && !hidden);
            // Transient Head Status bursts (self-buffs / teamwide buffs granted during execution)
            // intentionally remain visible even while persistent auras/debuffs are hidden for execution!
            foreach (var effect in _debuffs.Values) effect.SetHidden(hidden);
            foreach (var effect in _cryo.Values) effect.SetHidden(hidden);
            _hydro?.SetHidden(hidden);
            SetModelStatusesHidden(hidden);
            _rageArt?.SetHidden(hidden);
            if (_artifactRoot != null) _artifactRoot.SetActive(_activeArtifact.HasValue && !hidden);
            GetComponentInChildren<ActorHealVisual>()?.SetHidden(hidden);
            UpdateFrozenAnimator();
        }

        public void Flinch()
        {
            if (!IsUnableToAct || !isActiveAndEnabled) return;
            _flinchStarted = Time.unscaledTime;
            if (_animator != null && _animator.runtimeAnimatorController != null)
                foreach (var parameter in _animator.parameters)
                    if (parameter.type == AnimatorControllerParameterType.Trigger && parameter.name == (_frozen ? "FreezeFlinch" : _stunned ? "StunFlinch" : "ParalyzeFlinch"))
                    { _animator.SetTrigger(parameter.nameHash); break; }
        }

        public void Play(ActorVisualEffectKind kind)
        {
            if (!isActiveAndEnabled) return;
            if (ActorVisualEffectRules.IsTriggeredModelStatusVfx(kind))
            {
                Ensure();
                TryPlayTriggeredModelStatus(kind);
                return;
            }
            if (!ActorVisualEffectRules.IsStatBurst(kind)) return;
            Ensure();
            var createdNow = false;
            if (!_bursts.TryGetValue(kind, out var burst))
            {
                burst = BuildBurst(kind);
                _bursts.Add(kind, burst);
                createdNow = true;
            }
            // Repeated grants in one event window coalesce cleanly via atomic Reinit().
            burst.Started = Time.unscaledTime;
            burst.Active = true;
            if (!burst.Root.gameObject.activeSelf)
                burst.Root.gameObject.SetActive(true);
            PositionBurstRoot(burst, ComputeBurstSlotOffset(burst), Camera.main);

            if (burst.Vfx != null && _headStatusCatalog != null && burst.Preset != null)
            {
                burst.Vfx.initialEventName = "OnPlay";
                _headStatusCatalog.ApplyPresetToEffect(burst.Vfx, burst.Preset, _settings.IconSize);
                // On brand-new creation, VisualEffect.OnEnable already schedules initialEventName ("OnPlay") atomically.
                // On reuse, Reinit() atomically clears previous particles AND triggers initialEventName ("OnPlay") with zero race!
                if (!createdNow)
                    burst.Vfx.Reinit();
            }
            else
            {
                UpdateLegacyBurst(burst, 0f, 0f);
            }

            PlayHeadStatusBurstSfx(kind);
        }

        private void PlayHeadStatusBurstSfx(ActorVisualEffectKind kind)
        {
            if (!Application.isPlaying) return;
            // Coalesce simultaneous teamwide buffs into one clean burst chime instead of stacking 3x volume.
            if (Time.unscaledTime - s_lastHeadStatusSfxTime < 0.08f) return;
            var library = SFXLibrary.Load();
            if (library == null) return;
            var entry = library.GetHeadStatusSfx(kind);
            if (!entry.HasClip) return;
            s_lastHeadStatusSfxTime = Time.unscaledTime;
            if (_headStatusSfx == null)
            {
                _headStatusSfx = gameObject.AddComponent<AudioSource>();
                _headStatusSfx.playOnAwake = false;
                _headStatusSfx.spatialBlend = 0f;
            }
            library.ApplyChannel(_headStatusSfx, AudioChannel.SFX);
            entry.PlayOneShot(_headStatusSfx);
        }

        private Transform EnsureBurstContainer()
        {
            if (_burstContainer != null) return _burstContainer;
            // Unparented world-scale (1,1,1) container so fighter localScale / SupportAction scale-pulses
            // never distort VFX size or pollute fighter bounds calculations.
            var go = new GameObject("AVE HeadBursts " + name);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            go.transform.localScale = Vector3.one;
            _burstContainer = go.transform;
            return _burstContainer;
        }

        private Burst BuildBurst(ActorVisualEffectKind kind)
        {
            var root = new GameObject("AVE " + kind).transform;
            var burst = new Burst { Kind = kind, Root = root };

            if (_headStatusCatalog == null) _headStatusCatalog = HeadStatusVfxCatalog.Load();
            var preset = _headStatusCatalog?.FindPreset(kind);
            if (_headStatusCatalog != null && _headStatusCatalog.headStatusVfxAsset != null && preset != null)
            {
                root.SetParent(EnsureBurstContainer(), false);
                root.localScale = Vector3.one;
                var vfx = root.gameObject.AddComponent<VisualEffect>();
                vfx.initialEventName = "OnPlay";
                vfx.visualEffectAsset = _headStatusCatalog.headStatusVfxAsset;
                _headStatusCatalog.ApplyPresetToEffect(vfx, preset, _settings.IconSize);
                burst.Vfx = vfx;
                burst.Preset = preset;
                return burst;
            }

            root.SetParent(transform, false);

            // Fallback procedural geometry only when HeadStatusVfxCatalog has not been built yet.
            var up = IsIncrease(kind);
            var color = up ? kind == ActorVisualEffectKind.AttackIncrease ? _settings.AttackUp :
                kind == ActorVisualEffectKind.DefenseIncrease ? _settings.DefenseUp :
                kind == ActorVisualEffectKind.BasicStatIncrease ? _settings.BasicStatUp :
                kind == ActorVisualEffectKind.DamageModifyIncrease ? _settings.DamageModUp :
                _settings.HealthUp : _settings.StatDown;
            if (kind == ActorVisualEffectKind.DefenseDecrease)
            {
                Add(burst, "Shield Left", color, Vector3.zero, 1);
                Add(burst, "Shield Right", color, Vector3.zero, 1);
            }
            else
            {
                var shape = kind == ActorVisualEffectKind.AttackIncrease || kind == ActorVisualEffectKind.AttackDecrease ? "Sword" :
                    kind == ActorVisualEffectKind.DefenseIncrease || kind == ActorVisualEffectKind.DamageModifyIncrease ||
                    kind == ActorVisualEffectKind.DamageModifyDecrease || kind == ActorVisualEffectKind.BasicStatIncrease ||
                    kind == ActorVisualEffectKind.BasicStatDecrease ? "Shield" : "Heart";
                Add(burst, shape, color, Vector3.zero, 1);
            }
            if (kind == ActorVisualEffectKind.DefenseIncrease) Add(burst, "Crest", Color.white, new Vector3(0,0,-.09f), .72f);
            if (kind == ActorVisualEffectKind.HealthIncrease) Add(burst, "Plus", Color.white, new Vector3(.37f,.24f,-.09f), .52f);
            var arrow = Add(burst, "Arrow", up ? new Color(.75f,1f,.86f) : new Color(1f,.5f,.63f), new Vector3(.64f,0,-.02f), .65f);
            if (!up) { arrow.Rotation = Quaternion.Euler(0,0,180); arrow.Transform.localRotation = arrow.Rotation; }
            for (var i = 0; i < 5; i++)
            {
                var angle = i * Mathf.PI * 2 / 5;
                Add(burst, "Spark", color, new Vector3(Mathf.Cos(angle)*.52f,Mathf.Sin(angle)*.52f,0), .12f);
            }
            return burst;
        }

        public void PlayHeal()
        {
            if (!isActiveAndEnabled) return;
            Ensure();
            ActorHealVisual.PlayOn(transform, _height, _bodyRadius, _groundOffset);
        }

        private Piece Add(Burst burst, string shape, Color color, Vector3 position, float scale)
        {
            var piece = MakePiece(burst.Root, shape, color, position, scale);
            burst.Pieces.Add(piece); return piece;
        }

        private Piece MakePiece(Transform parent, string shape, Color color, Vector3 position, float scale)
        {
            var t = _geometry.Shape(parent, shape, color, position, scale);
            return new Piece { Transform = t, Renderers = t.GetComponentsInChildren<MeshRenderer>(), Color = color,
                Position = position, Rotation = Quaternion.identity, Scale = scale };
        }

        private void CreateStars()
        {
            if (_stunRoot != null) return;
            _stunRoot = new GameObject("AVE Stun Stars").transform;
            _stunRoot.SetParent(transform, false);
            for (var i = 0; i < 3; i++)
                _stars.Add(MakePiece(_stunRoot, "Star", _settings.Stun, Vector3.zero, .38f));
        }

        private void LateUpdate()
        {
            Evaluate(Time.unscaledTime, Camera.main);
        }

#if UNITY_EDITOR
        /// <summary>Deterministic sampling for the editor preview and visual regression checks.</summary>
        public void SamplePreview(float elapsed, Camera camera)
        {
            foreach (var effect in _debuffs.Values) effect.SamplePreview(elapsed);
            foreach (var effect in _cryo.Values) effect.SamplePreview(elapsed);
            _detonation?.SamplePreview(elapsed);
            Evaluate(Time.unscaledTime + elapsed, camera, previewElapsed: elapsed);
        }
#endif

        private float ComputeBurstSlotOffset(Burst target)
        {
            var active = ActiveGrantCount;
            if (active <= 1) return 0f;
            var slot = 0;
            foreach (var b in _bursts.Values)
            {
                if (!b.Active) continue;
                if (b == target) return (slot - (active - 1) * .5f) * _settings.IconSize * 1.15f;
                slot++;
            }
            return 0f;
        }

        private Vector3 ComputeHeadAnchorWorld()
        {
            // Center horizontally over live body renderer bounds when available so off-pivot character rigs
            // always align dead-center above the fighter's head during teamwide buffs.
            var found = false;
            var bounds = new Bounds();
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r is LineRenderer || r is ParticleSystemRenderer ||
                    r is VFXRenderer || IsEffectRenderer(r)) continue;
                if (!found) { bounds = r.bounds; found = true; } else bounds.Encapsulate(r.bounds);
            }
            if (found)
            {
                var headTopY = Mathf.Max(bounds.max.y, transform.position.y + _groundOffset + _height);
                return new Vector3(bounds.center.x, headTopY + 0.44f, bounds.center.z);
            }
            return transform.position + _standingBoundsCenterOffset + Vector3.up * (_height + _groundOffset + 0.44f);
        }

        private void PositionBurstRoot(Burst burst, float slotOffset, Camera camera)
        {
            var anchor = ComputeHeadAnchorWorld();
            var right = camera != null ? camera.transform.right : Vector3.right;
            right.y = 0f;
            if (right.sqrMagnitude < 0.0001f) right = Vector3.right;
            else right.Normalize();
            var rotation = camera != null ? camera.transform.rotation : Quaternion.identity;
            burst.Root.SetPositionAndRotation(anchor + right * slotOffset, burst.Vfx != null ? Quaternion.identity : rotation);
            if (burst.Vfx != null) burst.Root.localScale = Vector3.one;
        }

        private void Evaluate(float now, Camera camera, float? previewElapsed = null)
        {
            if (_geometry == null) return;
            var rotation = camera != null ? camera.transform.rotation : Quaternion.identity;
            var anchor = transform.position + Vector3.up * (_height + _groundOffset);
            var active = ActiveGrantCount;
            var slot = 0;
            foreach (var burst in _bursts.Values)
            {
                if (!burst.Active) continue;
                var age = previewElapsed ?? (now - burst.Started);
                var t = Mathf.Clamp01(age / _settings.GrantDuration);
                if (t >= 1f)
                {
                    burst.Active = false;
                    if (burst.Vfx != null) burst.Vfx.Stop();
                    burst.Root.gameObject.SetActive(false);
                    continue;
                }
                var offset = (slot++ - (active - 1) * .5f) * _settings.IconSize * 1.15f;
                PositionBurstRoot(burst, offset, camera);
                if (burst.Vfx != null)
                {
                    if (previewElapsed.HasValue && _headStatusCatalog != null && burst.Preset != null)
                    {
                        burst.Vfx.initialEventName = "OnPlay";
                        _headStatusCatalog.ApplyPresetToEffect(burst.Vfx, burst.Preset, _settings.IconSize, deterministicSeed: 42u);
                        burst.Vfx.Reinit();
                        var steps = (uint)Mathf.Max(1, Mathf.RoundToInt(age * 60f));
                        burst.Vfx.Simulate(1f / 60f, steps);
                    }
                }
                else
                {
                    UpdateLegacyBurst(burst, t, offset);
                }
            }
            EvaluateDebuffs(now, camera);
            EvaluateArtifact(now);
            _rageArt?.Evaluate(now);
            if (!_stunned) return;
            if (!_poseCaptured) CapturePose();
            var elapsed = now - _stunStarted;
            var flinch = Mathf.Clamp01((now - _flinchStarted) / _settings.StunFlinchDuration);
            var kick = Mathf.Sin(flinch * Mathf.PI);
            var radius = Mathf.Clamp(_height * .26f, .45f, .8f);
            for (var i = 0; i < _stars.Count; i++)
            {
                var phase = elapsed * 3.3f + i * Mathf.PI * 2/3;
                var star = _stars[i];
                star.Transform.SetPositionAndRotation(anchor + new Vector3(Mathf.Cos(phase)*radius,
                    .23f + Mathf.Sin(phase*2)*.075f + kick*.1f, Mathf.Sin(phase)*radius*.55f),
                    rotation * Quaternion.Euler(0,0, Mathf.Sin(phase)*20));
                star.Transform.localScale = Vector3.one * (.38f + kick*.08f) * Mathf.Min(1,elapsed*7);
            }
            if (_model != null && _poseCaptured && !_hidden)
            {
                var entry = Mathf.Clamp01(elapsed * 5);
                var sway = Mathf.Sin(elapsed * 2.5f);
                _model.localPosition = _modelPosition + Vector3.down * (.025f*entry + .075f*kick);
                _model.localRotation = _modelRotation * Quaternion.Euler(6*entry + 9*kick,
                    Mathf.Sin(flinch*Mathf.PI*6)*kick*3, sway*1.5f + kick*3);
            }
        }

        private void UpdateLegacyBurst(Burst burst, float t, float slotOffset)
        {
            var up = IsIncrease(burst.Kind);
            var pop = Mathf.Sin(Mathf.Clamp01(t/.18f) * Mathf.PI * .5f);
            var alpha = Mathf.Clamp01(t/.07f) * (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.62f,1f,t)));
            // A quick engage, short readable hold, then lift/sink and dissolve.
            burst.Root.localScale = Vector3.one * _settings.IconSize * (pop * (1 + .12f*Mathf.Sin(t*Mathf.PI)));
            burst.Root.position += burst.Root.right * slotOffset + Vector3.up * ((up ? 1 : -1)*.5f*t);
            var fracture = Mathf.SmoothStep(0,1,Mathf.Clamp01((t-.2f)/.5f));
            for (var i = 0; i < burst.Pieces.Count; i++)
            {
                var p = burst.Pieces[i];
                p.Transform.localPosition = p.Position;
                p.Transform.localRotation = p.Rotation;
                p.Transform.localScale = Vector3.one*p.Scale;
                if (burst.Kind == ActorVisualEffectKind.DefenseDecrease && i < 2)
                {
                    var side = i == 0 ? -1 : 1;
                    p.Transform.localPosition += new Vector3(side*.3f*fracture,-.15f*fracture,0);
                    p.Transform.localRotation = Quaternion.Euler(0,0,-side*28*fracture);
                }
                else if (i == 0 && burst.Kind == ActorVisualEffectKind.AttackDecrease)
                {
                    p.Transform.localRotation = Quaternion.Euler(0,0,Mathf.Lerp(0,-42,fracture));
                    p.Transform.localScale *= 1-.18f*fracture;
                }
                else if (i == 0 && burst.Kind == ActorVisualEffectKind.HealthDecrease)
                    p.Transform.localRotation = Quaternion.Euler(0,0,-18*fracture);
                if (p.Transform.name == "Spark")
                {
                    p.Transform.localPosition = p.Position * (1 + t*1.2f) + Vector3.up*(up ? t*.3f : -t*.3f);
                    p.Transform.localScale *= 1-t;
                }
                foreach (var renderer in p.Renderers)
                {
                    var color = renderer.name == "Outline" ? new Color(.055f,.07f,.13f) : p.Color;
                    color.a = alpha; _geometry.Tint(renderer, color);
                }
            }
        }

        private static bool IsIncrease(ActorVisualEffectKind kind) => ActorVisualEffectRules.IsStatIncrease(kind);

        private void CapturePose()
        {
            if (_model == null || _poseCaptured) return;
            _modelPosition = _model.localPosition; _modelRotation = _model.localRotation; _poseCaptured = true;
        }

        private void RestorePose(bool restoreAnimator = true)
        {
            if (_model != null && _poseCaptured) { _model.localPosition = _modelPosition; _model.localRotation = _modelRotation; }
            _poseCaptured = false;
            if (restoreAnimator && _stunBoolCaptured)
            {
                if (_animator != null) _animator.SetBool(StunnedParameter, _stunBoolBefore);
                _stunBoolCaptured = false;
            }
        }

        public void ClearTransient(bool preserveImpact = false)
        {
            foreach (var burst in _bursts.Values)
            {
                burst.Active = false;
                if (burst.Vfx != null) burst.Vfx.Stop();
                if (burst.Root != null) burst.Root.gameObject.SetActive(false);
            }
            _flinchStarted = -100f;
            foreach (var effect in _debuffs.Values) effect.ClearEnter();
            foreach (var effect in _cryo.Values) effect.ClearEnter();
            _hydro?.ClearEnter();
            ClearModelStatusEnters();
            _artifactEntering = false;
            _rageArt?.ClearEnter();
            if (!preserveImpact) _detonation?.SetActive(false);
        }

        public void ClearAll(bool preserveImpact = false)
        {
            ClearTransient(preserveImpact); RestorePose(); _stunned = false; ClearDebuffs(preserveImpact);
            SynchronizeArtifact(null);
            SynchronizeRageArt(false);
            if (_stunRoot != null) _stunRoot.gameObject.SetActive(false);
            GetComponentInChildren<ActorHealVisual>()?.Stop();
        }

        private void OnDisable() { ClearAll(); }
        private void OnDestroy()
        {
            ClearAll();
            foreach (var burst in _bursts.Values) if (burst.Root != null) ActorVisualEffectGeometry.Release(burst.Root.gameObject);
            if (_burstContainer != null) ActorVisualEffectGeometry.Release(_burstContainer.gameObject);
            if (_stunRoot != null) ActorVisualEffectGeometry.Release(_stunRoot.gameObject);
            _geometry?.Dispose();
            foreach (var effect in _debuffs.Values) effect.Dispose();
            foreach (var effect in _cryo.Values) effect.Dispose();
            DisposeHydro();
            DisposeModelStatuses();
            DisposeArtifact();
            _rageArt?.Dispose();
            _detonation?.Dispose();
            if (_ownsSettings) ActorVisualEffectGeometry.Release(_settings);
        }
    }
}
