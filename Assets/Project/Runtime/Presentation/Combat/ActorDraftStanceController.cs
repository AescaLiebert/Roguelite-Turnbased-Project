using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace FightingAllstar.Presentation.Combat
{
    public enum ActorDraftStance
    {
        Idle,
        SkillReady,
        UltimateReady
    }

    /// <summary>
    /// Drives a fighter's draft-mode animation state (Idle, Skill Stance-Ready, Ult Stance-Ready)
    /// and model flash feedback. Supports authored clips via PlayableGraph, Animator Controller
    /// triggers/states/parameters, and a distinct per-character procedural stance fallback for
    /// placeholder or unrigged models.
    /// </summary>
    public sealed class ActorDraftStanceController : MonoBehaviour
    {
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int TintColorId = Shader.PropertyToID("_TintColor");

        private sealed class RendererFlashState
        {
            public Renderer Renderer;
            public MaterialPropertyBlock OriginalBlock;
            public bool HadOriginalBlock;
            public Color BaseColor;
            public bool HasColorProp;
            public bool HasBaseColorProp;
            public bool HasEmissionProp;
        }

        private sealed class FlashGlowOverlay
        {
            public GameObject Root;
            public Renderer Renderer;
            public bool IsOuterHalo;
            public Vector3 BaseScale;
        }

        public ActorDraftStance CurrentStance { get; private set; } = ActorDraftStance.Idle;
        public bool IsSuspended { get; private set; }
        public bool IsFlashing => _flashRemaining > 0f;

        private string _definitionId;
        private ActorPresentationProfile _profile;
        private AnimationClip _idleClip;
        private AnimationClip _stanceReadyClip;
        private AnimationClip _ultStanceReadyClip;
        private Color _accentColor = new Color(.35f, .88f, 1f);

        private Transform _modelTransform;
        private Vector3 _baseLocalPosition;
        private Quaternion _baseLocalRotation;
        private Vector3 _baseLocalScale = Vector3.one;
        private bool _capturedBasePose;

        private Animator _animator;
        private PlayableGraph _clipGraph;
        private bool _clipGraphActive;
        private bool _usingAuthoredAnimation;

        // Deterministic per-character signature for unique procedural stances.
        private float _guardYawSign = 1f;
        private float _guardYawAngle = 16f;
        private float _leanPitch = 10f;
        private float _crouchScale = .93f;
        private float _stepForward = .12f;
        private float _phaseOffset;

        private float _stanceTime;
        private float _blendWeight;
        private ActorDraftStance _visualTargetStance = ActorDraftStance.Idle;

        private readonly List<RendererFlashState> _flashRenderers = new List<RendererFlashState>();
        private readonly List<FlashGlowOverlay> _flashOverlays = new List<FlashGlowOverlay>();
        private MaterialPropertyBlock _flashBlock;
        private Material _flashAdditiveMaterial;
        private float _flashDuration;
        private float _flashRemaining;
        private Color _flashColor = Color.white;
        private bool _flashIntense;

        private void Awake()
        {
            _flashBlock ??= new MaterialPropertyBlock();
        }

        public void Configure(string definitionId, ActorPresentationProfile profile,
            AnimationClip idleClip, AnimationClip stanceReadyClip, AnimationClip ultStanceReadyClip,
            Color accentColor)
        {
            _definitionId = definitionId ?? string.Empty;
            _profile = profile;
            _idleClip = idleClip;
            _stanceReadyClip = stanceReadyClip;
            _ultStanceReadyClip = ultStanceReadyClip;
            _accentColor = accentColor;
            ComputeCharacterSignature(_definitionId);
            EnsureModelAndAnimator();
            ApplyStanceAnimation(CurrentStance);
        }

        public void SetStance(ActorDraftStance stance, bool flashModel = false, Color? flashColor = null)
        {
            EnsureModelAndAnimator();
            var changed = CurrentStance != stance || IsSuspended;
            CurrentStance = stance;
            IsSuspended = false;

            if (changed)
            {
                _visualTargetStance = stance;
                _stanceTime = 0f;
                ApplyStanceAnimation(stance);
            }

            if (flashModel)
            {
                var intense = stance == ActorDraftStance.UltimateReady;
                var resolvedColor = flashColor ?? (intense
                    ? Color.Lerp(Color.white, new Color(1f, .92f, .52f), .35f)
                    : Color.white);
                TriggerModelFlash(resolvedColor, intense);
            }
        }

        public void TriggerModelFlash(Color color, bool intense = false)
        {
            RestoreFlashRenderers();
            CollectFlashRenderers();
            SpawnFlashGlowOverlays();
            _flashColor = color;
            _flashIntense = intense;
            _flashDuration = intense ? .46f : .36f;
            _flashRemaining = _flashDuration;
            ApplyFlash(1f, 0f);
        }

        public void SuspendForExecution()
        {
            IsSuspended = true;
            CurrentStance = ActorDraftStance.Idle;
            _visualTargetStance = ActorDraftStance.Idle;
            _blendWeight = 0f;
            StopClipGraph();
            RestoreModelBasePose();
            ClearAnimatorDraftFlags();
        }

        public void ResetImmediate()
        {
            IsSuspended = false;
            CurrentStance = ActorDraftStance.Idle;
            _visualTargetStance = ActorDraftStance.Idle;
            _blendWeight = 0f;
            _stanceTime = 0f;
            StopClipGraph();
            RestoreFlashRenderers();
            RestoreModelBasePose();
            ApplyStanceAnimation(ActorDraftStance.Idle);
        }

        private void Update()
        {
            var dt = Time.unscaledDeltaTime;
            if (_flashRemaining > 0f)
            {
                _flashRemaining -= dt;
                if (_flashRemaining <= 0f)
                {
                    _flashRemaining = 0f;
                    RestoreFlashRenderers();
                }
                else
                {
                    var progress = 1f - (_flashRemaining / Mathf.Max(.001f, _flashDuration));
                    // Fast crisp peak on the first 16% of the flash, then smooth luminous decay.
                    var intensity = progress < .16f
                        ? Mathf.Lerp(.6f, 1f, progress / .16f)
                        : Mathf.Pow(1f - (progress - .16f) / .84f, 1.55f);
                    ApplyFlash(intensity, progress);
                }
            }

            if (IsSuspended || _usingAuthoredAnimation || !_capturedBasePose || _modelTransform == null) return;

            _stanceTime += dt;
            var targetWeight = _visualTargetStance == ActorDraftStance.Idle ? 0f : 1f;
            _blendWeight = Mathf.MoveTowards(_blendWeight, targetWeight, dt * 8f);
            ApplyProceduralPose(_visualTargetStance, _blendWeight, _stanceTime);
        }

        private void ApplyStanceAnimation(ActorDraftStance stance)
        {
            StopClipGraph();
            _usingAuthoredAnimation = false;

            if (_animator != null && _animator.isActiveAndEnabled)
            {
                UpdateAnimatorParameters(stance);

                var clip = ResolveClip(stance);
                if (clip != null)
                {
                    StartClipGraph(clip);
                    _usingAuthoredAnimation = true;
                    RestoreModelBasePose();
                    return;
                }

                if (_animator.runtimeAnimatorController != null && TryPlayAnimatorState(stance))
                {
                    _usingAuthoredAnimation = true;
                    RestoreModelBasePose();
                    return;
                }
            }

            if (stance == ActorDraftStance.Idle && _blendWeight <= .001f)
                RestoreModelBasePose();
        }

        private AnimationClip ResolveClip(ActorDraftStance stance)
        {
            if (stance == ActorDraftStance.UltimateReady)
                return _profile?.Resolve(ActorPresentationProfile.RoleUltStanceReady, _animator)
                    ?? _ultStanceReadyClip
                    ?? _profile?.Resolve(ActorPresentationProfile.RoleStanceReady, _animator)
                    ?? _stanceReadyClip;

            if (stance == ActorDraftStance.SkillReady)
                return _profile?.Resolve(ActorPresentationProfile.RoleStanceReady, _animator)
                    ?? _stanceReadyClip;

            return _profile?.Resolve(ActorPresentationProfile.RoleIdle, _animator)
                ?? _idleClip;
        }

        private void UpdateAnimatorParameters(ActorDraftStance stance)
        {
            if (_animator == null || _animator.runtimeAnimatorController == null) return;
            foreach (var param in _animator.parameters)
            {
                if (param.type == AnimatorControllerParameterType.Bool)
                {
                    if (param.name == "IsStanceReady") _animator.SetBool(param.name, stance == ActorDraftStance.SkillReady);
                    else if (param.name == "IsUltStanceReady") _animator.SetBool(param.name, stance == ActorDraftStance.UltimateReady);
                }
                else if (param.type == AnimatorControllerParameterType.Int && param.name == "DraftStance")
                {
                    _animator.SetInteger(param.name, (int)stance);
                }
            }
        }

        private void ClearAnimatorDraftFlags()
        {
            if (_animator == null || !_animator.isActiveAndEnabled || _animator.runtimeAnimatorController == null) return;
            UpdateAnimatorParameters(ActorDraftStance.Idle);
        }

        private bool TryPlayAnimatorState(ActorDraftStance stance)
        {
            string[] candidates;
            string[] suffixes;
            switch (stance)
            {
                case ActorDraftStance.UltimateReady:
                    candidates = new[] { "UltStanceReady", "UltimateReady", "UltReady", "StanceReady" };
                    suffixes = new[] { "_ult_stance_ready", "_ult_ready", "_ult_stance", "_stance_ready" };
                    break;
                case ActorDraftStance.SkillReady:
                    candidates = new[] { "StanceReady", "SkillReady", "Ready" };
                    suffixes = new[] { "_stance_ready", "_ready", "_stance" };
                    break;
                default:
                    candidates = new[] { "Idle" };
                    suffixes = new[] { "_idle" };
                    break;
            }

            foreach (var name in candidates)
            {
                if (TryTriggerOrCrossFade(name)) return true;
            }

            var clips = _animator.runtimeAnimatorController.animationClips;
            if (clips != null)
            {
                foreach (var suffix in suffixes)
                {
                    foreach (var clip in clips)
                    {
                        if (clip != null && clip.name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) &&
                            _animator.HasState(0, Animator.StringToHash(clip.name)))
                        {
                            _animator.CrossFade(clip.name, .08f, 0, 0f);
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        private bool TryTriggerOrCrossFade(string stateOrTrigger)
        {
            foreach (var param in _animator.parameters)
            {
                if (param.type == AnimatorControllerParameterType.Trigger && param.name == stateOrTrigger)
                {
                    _animator.SetTrigger(stateOrTrigger);
                    return true;
                }
            }

            var hash = Animator.StringToHash(stateOrTrigger);
            if (_animator.HasState(0, hash))
            {
                _animator.CrossFade(hash, .08f, 0, 0f);
                return true;
            }

            return false;
        }

        private void StartClipGraph(AnimationClip clip)
        {
            if (_animator == null || clip == null) return;
            _clipGraph = PlayableGraph.Create("DraftStance_" + name);
            _clipGraph.SetTimeUpdateMode(DirectorUpdateMode.UnscaledGameTime);
            var playable = AnimationClipPlayable.Create(_clipGraph, clip);
            playable.SetApplyFootIK(false);
            var output = AnimationPlayableOutput.Create(_clipGraph, "DraftStanceOutput", _animator);
            output.SetSourcePlayable(playable);
            _clipGraph.Play();
            _clipGraphActive = true;
        }

        private void StopClipGraph()
        {
            if (!_clipGraphActive) return;
            _clipGraphActive = false;
            if (_clipGraph.IsValid()) _clipGraph.Destroy();
        }

        private void ApplyProceduralPose(ActorDraftStance stance, float weight, float time)
        {
            if (stance == ActorDraftStance.Idle && weight <= .001f)
            {
                // Subtle calm idle breathing on placeholder/unrigged models.
                var idleBreath = Mathf.Sin((Time.unscaledTime + _phaseOffset) * 2.1f);
                _modelTransform.localPosition = _baseLocalPosition;
                _modelTransform.localRotation = _baseLocalRotation;
                _modelTransform.localScale = Vector3.Scale(_baseLocalScale,
                    new Vector3(1f - .006f * idleBreath, 1f + .012f * idleBreath, 1f - .006f * idleBreath));
                return;
            }

            var isUlt = stance == ActorDraftStance.UltimateReady;
            var ease = weight * weight * (3f - 2f * weight);
            var snapPulse = Mathf.Exp(-time * 7.5f) * Mathf.Sin(time * 28f);

            var pitch = isUlt ? _leanPitch + 4.5f : _leanPitch;
            var yaw = _guardYawSign * (isUlt ? _guardYawAngle + 9f : _guardYawAngle);
            var roll = -_guardYawSign * (isUlt ? 5.5f : 3f);

            var breatheFreq = isUlt ? 5.4f : 3.2f;
            var breathe = Mathf.Sin(time * breatheFreq + _phaseOffset);
            var crouchY = isUlt ? _crouchScale - .04f : _crouchScale;
            var widenXZ = isUlt ? 1.07f : 1.035f;

            var yScale = Mathf.Lerp(1f, crouchY, ease) + (isUlt ? .024f : .014f) * breathe * ease - .03f * snapPulse;
            var xzScale = Mathf.Lerp(1f, widenXZ, ease) - (isUlt ? .012f : .007f) * breathe * ease + .02f * snapPulse;

            var forwardShift = (isUlt ? _stepForward + .08f : _stepForward) * ease;
            var liftY = isUlt ? (.06f + .03f * breathe) * ease : (-.04f + .015f * breathe) * ease;
            var tremorX = isUlt ? Mathf.Sin(time * 42f) * .018f * ease : 0f;

            // Actor root forward is +Z in local space; apply translation in actor-local space before model yaw offset.
            _modelTransform.localPosition = _baseLocalPosition + new Vector3(tremorX, liftY, forwardShift);
            _modelTransform.localRotation = _baseLocalRotation * Quaternion.Euler(
                pitch * ease + (isUlt ? 1.8f * breathe * ease : .9f * breathe * ease),
                yaw * ease,
                roll * ease);
            _modelTransform.localScale = Vector3.Scale(_baseLocalScale, new Vector3(xzScale, yScale, xzScale));
        }

        private void EnsureModelAndAnimator()
        {
            if (_modelTransform == null)
            {
                _modelTransform = transform.Find("Model");
                if (_modelTransform == null && transform.childCount > 0) _modelTransform = transform.GetChild(0);
            }

            if (!_capturedBasePose && _modelTransform != null)
            {
                _baseLocalPosition = _modelTransform.localPosition;
                _baseLocalRotation = _modelTransform.localRotation;
                _baseLocalScale = _modelTransform.localScale;
                _capturedBasePose = true;
            }

            if (_animator == null)
                _animator = GetComponentInChildren<Animator>(true);
        }

        private void RestoreModelBasePose()
        {
            if (!_capturedBasePose || _modelTransform == null) return;
            _modelTransform.localPosition = _baseLocalPosition;
            _modelTransform.localRotation = _baseLocalRotation;
            _modelTransform.localScale = _baseLocalScale;
        }

        private void CollectFlashRenderers()
        {
            _flashRenderers.Clear();
            foreach (var renderer in GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null || !renderer.enabled) continue;
                if (renderer is ParticleSystemRenderer || renderer is LineRenderer) continue;
                if (ActorVisualEffect.IsEffectRenderer(renderer) || BattleStagePresenter.IsShieldRenderer(renderer)) continue;
                if (IsDraftStanceEffectRenderer(renderer)) continue;

                var original = new MaterialPropertyBlock();
                var hadBlock = renderer.HasPropertyBlock();
                if (hadBlock) renderer.GetPropertyBlock(original);

                var mat = renderer.sharedMaterial;
                var hasColor = mat != null && mat.HasProperty(ColorId);
                var hasBaseColor = mat != null && mat.HasProperty(BaseColorId);
                var hasEmission = mat != null && mat.HasProperty(EmissionColorId);
                var baseColor = Color.white;
                if (hadBlock && hasBaseColor)
                {
                    var blockCol = original.GetColor(BaseColorId);
                    baseColor = blockCol.a > 0f ? blockCol : mat.GetColor(BaseColorId);
                }
                else if (hadBlock && hasColor)
                {
                    var blockCol = original.GetColor(ColorId);
                    baseColor = blockCol.a > 0f ? blockCol : mat.GetColor(ColorId);
                }
                else if (hasBaseColor) baseColor = mat.GetColor(BaseColorId);
                else if (hasColor) baseColor = mat.GetColor(ColorId);

                _flashRenderers.Add(new RendererFlashState
                {
                    Renderer = renderer,
                    OriginalBlock = original,
                    HadOriginalBlock = hadBlock,
                    BaseColor = baseColor,
                    HasColorProp = hasColor,
                    HasBaseColorProp = hasBaseColor,
                    HasEmissionProp = hasEmission
                });
            }
        }

        private void EnsureFlashAdditiveMaterial()
        {
            if (_flashAdditiveMaterial != null) return;
            var shader = Shader.Find("Legacy Shaders/Particles/Additive")
                ?? Shader.Find("Particles/Standard Unlit")
                ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Sprites/Default");
            if (shader == null) return;
            _flashAdditiveMaterial = new Material(shader) { name = "DraftStanceWhiteFlashGlow" };
            if (_flashAdditiveMaterial.HasProperty(TintColorId))
                _flashAdditiveMaterial.SetColor(TintColorId, Color.white);
            if (_flashAdditiveMaterial.HasProperty(ColorId))
                _flashAdditiveMaterial.SetColor(ColorId, Color.white);
            if (_flashAdditiveMaterial.HasProperty(BaseColorId))
                _flashAdditiveMaterial.SetColor(BaseColorId, Color.white);
        }

        private void SpawnFlashGlowOverlays()
        {
            EnsureFlashAdditiveMaterial();
            if (_flashAdditiveMaterial == null) return;

            for (var i = 0; i < _flashRenderers.Count; i++)
            {
                var source = _flashRenderers[i].Renderer;
                if (source == null) continue;

                if (source is SkinnedMeshRenderer skinned && skinned.sharedMesh != null)
                {
                    AddSkinnedGlowShell(skinned, isOuterHalo: false, scale: 1.03f);
                    AddSkinnedGlowShell(skinned, isOuterHalo: true, scale: 1.11f);
                }
                else if (source is MeshRenderer)
                {
                    var filter = source.GetComponent<MeshFilter>();
                    if (filter != null && filter.sharedMesh != null)
                    {
                        AddMeshGlowShell(source.transform, filter.sharedMesh, isOuterHalo: false, scale: 1.035f);
                        AddMeshGlowShell(source.transform, filter.sharedMesh, isOuterHalo: true, scale: 1.12f);
                    }
                }
            }
        }

        private void AddMeshGlowShell(Transform parent, Mesh mesh, bool isOuterHalo, float scale)
        {
            var go = new GameObject(isOuterHalo ? "DraftFlashOuterGlow" : "DraftFlashInnerGlow");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            var baseScale = Vector3.one * scale;
            go.transform.localScale = baseScale;

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _flashAdditiveMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            _flashOverlays.Add(new FlashGlowOverlay
            {
                Root = go,
                Renderer = mr,
                IsOuterHalo = isOuterHalo,
                BaseScale = baseScale
            });
        }

        private void AddSkinnedGlowShell(SkinnedMeshRenderer source, bool isOuterHalo, float scale)
        {
            var go = new GameObject(isOuterHalo ? "DraftFlashOuterGlow" : "DraftFlashInnerGlow");
            go.transform.SetParent(source.transform.parent, false);
            go.transform.localPosition = source.transform.localPosition;
            go.transform.localRotation = source.transform.localRotation;
            var baseScale = source.transform.localScale * scale;
            go.transform.localScale = baseScale;

            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = source.sharedMesh;
            smr.bones = source.bones;
            smr.rootBone = source.rootBone;
            smr.sharedMaterial = _flashAdditiveMaterial;
            smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            smr.receiveShadows = false;

            _flashOverlays.Add(new FlashGlowOverlay
            {
                Root = go,
                Renderer = smr,
                IsOuterHalo = isOuterHalo,
                BaseScale = baseScale
            });
        }

        private void ApplyFlash(float intensity, float progress)
        {
            _flashBlock ??= new MaterialPropertyBlock();
            var clamped = Mathf.Clamp01(intensity);
            var hdrBoost = _flashIntense ? 2.8f : 2.2f;
            var brightColor = new Color(
                Mathf.Lerp(_flashColor.r, 1f, .65f) * hdrBoost,
                Mathf.Lerp(_flashColor.g, 1f, .65f) * hdrBoost,
                Mathf.Lerp(_flashColor.b, 1f, .65f) * hdrBoost,
                1f);

            for (var i = 0; i < _flashRenderers.Count; i++)
            {
                var entry = _flashRenderers[i];
                if (entry.Renderer == null) continue;
                _flashBlock.Clear();
                if (entry.HadOriginalBlock)
                {
                    entry.Renderer.SetPropertyBlock(entry.OriginalBlock);
                    entry.Renderer.GetPropertyBlock(_flashBlock);
                }

                var tinted = Color.Lerp(entry.BaseColor, brightColor, clamped);
                tinted.a = entry.BaseColor.a > 0f ? entry.BaseColor.a : 1f;
                if (entry.HasColorProp) _flashBlock.SetColor(ColorId, tinted);
                if (entry.HasBaseColorProp) _flashBlock.SetColor(BaseColorId, tinted);
                if (entry.HasEmissionProp) _flashBlock.SetColor(EmissionColorId, _flashColor * (clamped * hdrBoost));
                entry.Renderer.SetPropertyBlock(_flashBlock);
            }

            var haloExpand = 1f + progress * (_flashIntense ? .18f : .13f);
            for (var i = 0; i < _flashOverlays.Count; i++)
            {
                var overlay = _flashOverlays[i];
                if (overlay.Root == null || overlay.Renderer == null) continue;
                var alpha = overlay.IsOuterHalo
                    ? clamped * (_flashIntense ? .62f : .48f)
                    : clamped * (_flashIntense ? .95f : .88f);
                var overlayColor = new Color(
                    Mathf.Lerp(_flashColor.r, 1f, overlay.IsOuterHalo ? .35f : .75f),
                    Mathf.Lerp(_flashColor.g, 1f, overlay.IsOuterHalo ? .35f : .75f),
                    Mathf.Lerp(_flashColor.b, 1f, overlay.IsOuterHalo ? .35f : .75f),
                    alpha);
                _flashBlock.Clear();
                _flashBlock.SetColor(TintColorId, overlayColor);
                _flashBlock.SetColor(ColorId, overlayColor);
                _flashBlock.SetColor(BaseColorId, overlayColor);
                overlay.Renderer.SetPropertyBlock(_flashBlock);
                if (overlay.IsOuterHalo)
                    overlay.Root.transform.localScale = overlay.BaseScale * haloExpand;
            }
        }

        private void RestoreFlashRenderers()
        {
            for (var i = 0; i < _flashRenderers.Count; i++)
            {
                var entry = _flashRenderers[i];
                if (entry.Renderer == null) continue;
                entry.Renderer.SetPropertyBlock(entry.HadOriginalBlock ? entry.OriginalBlock : null);
            }
            _flashRenderers.Clear();

            for (var i = 0; i < _flashOverlays.Count; i++)
            {
                var overlay = _flashOverlays[i];
                if (overlay.Root != null)
                {
                    if (Application.isPlaying) Destroy(overlay.Root);
                    else DestroyImmediate(overlay.Root);
                }
            }
            _flashOverlays.Clear();
            _flashRemaining = 0f;
        }

        private static bool IsDraftStanceEffectRenderer(Renderer renderer)
        {
            for (var current = renderer.transform; current != null; current = current.parent)
                if (current.name == "Draft Ready Aura" || current.name == "Ultimate Ready Aura" ||
                    current.name == "Stance Aura" || current.name == "Skill Energy" ||
                    current.name == "DraftFlashInnerGlow" || current.name == "DraftFlashOuterGlow" ||
                    current.name.StartsWith("AVE "))
                    return true;
            return false;
        }

        private void ComputeCharacterSignature(string id)
        {
            unchecked
            {
                var hash = 2166136261u;
                for (var i = 0; i < id.Length; i++)
                    hash = (hash ^ id[i]) * 16777619u;
                _guardYawSign = (hash & 1u) == 0u ? 1f : -1f;
                _guardYawAngle = 12f + ((hash >> 1) % 11u);
                _leanPitch = 8.5f + ((hash >> 5) % 6u);
                _crouchScale = .91f + ((hash >> 9) % 4u) * .01f;
                _stepForward = .10f + ((hash >> 12) % 5u) * .015f;
                _phaseOffset = ((hash >> 16) % 628u) * .01f;
            }
        }

        private void OnDisable()
        {
            StopClipGraph();
            RestoreFlashRenderers();
            RestoreModelBasePose();
        }

        private void OnDestroy()
        {
            StopClipGraph();
            RestoreFlashRenderers();
            if (_flashAdditiveMaterial != null)
            {
                if (Application.isPlaying) Destroy(_flashAdditiveMaterial);
                else DestroyImmediate(_flashAdditiveMaterial);
                _flashAdditiveMaterial = null;
            }
        }
    }
}
