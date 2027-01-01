using System.Collections.Generic;
using FightingAllstar.Presentation.VFX;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.VFX;

namespace FightingAllstar.Presentation.Combat
{
    public sealed partial class ActorVisualEffect
    {
        /// <summary>Slight upward +Y lift applied to all Model Status VFX for crisp stance framing.</summary>
        public const float ModelStatusVerticalLift = 0.20f;

        private static readonly int GlowBaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int GlowAlphaId = Shader.PropertyToID("_Alpha");

        private sealed class ModelStatusSlot
        {
            public ActorVisualEffectKind Kind;
            public Transform Root;
            public VisualEffect Vfx;
            public ModelStatusVfxPreset Preset;
            public bool IsOneShotTrigger;
            public bool Active;
            public bool Entering;
            public bool Exiting;
            public float EnterStarted;
            public float ExitStarted;
        }

        private sealed class ModelGlowOverlay
        {
            public GameObject Root;
            public Renderer Renderer;
        }

        private ModelStatusVfxCatalog _modelStatusCatalog;
        private Transform _modelStatusContainer;
        private readonly Dictionary<ActorVisualEffectKind, ModelStatusSlot> _modelStatuses =
            new Dictionary<ActorVisualEffectKind, ModelStatusSlot>();

        private Material _modelGlowMaterial;
        private MaterialPropertyBlock _modelGlowBlock;
        private readonly List<ModelGlowOverlay> _modelGlowOverlays = new List<ModelGlowOverlay>();
        private bool _modelGlowBuilt;

        public int ActiveModelStatusCount
        {
            get
            {
                var n = 0;
                foreach (var slot in _modelStatuses.Values)
                    if (slot != null && slot.Active && !slot.IsOneShotTrigger) n++;
                return n;
            }
        }

        public int ActiveTriggeredModelStatusCount
        {
            get
            {
                var n = _reviveFallbackActive ? 1 : 0;
                foreach (var slot in _modelStatuses.Values)
                    if (slot != null && slot.Active && slot.IsOneShotTrigger) n++;
                return n;
            }
        }

        public int ActiveModelStatusEnterCount
        {
            get
            {
                var n = 0;
                foreach (var slot in _modelStatuses.Values)
                    if (slot != null && slot.Active && slot.Entering && !slot.IsOneShotTrigger) n++;
                return n;
            }
        }

        public int ActiveModelDebuffCount
        {
            get
            {
                var n = 0;
                foreach (var slot in _modelStatuses.Values)
                    if (slot != null && slot.Active && !slot.IsOneShotTrigger &&
                        ActorVisualEffectRules.IsPersistentDebuff(slot.Kind)) n++;
                return n;
            }
        }

        public int ActiveModelDebuffEnterCount
        {
            get
            {
                var n = 0;
                foreach (var slot in _modelStatuses.Values)
                    if (slot != null && slot.Active && slot.Entering && !slot.IsOneShotTrigger &&
                        ActorVisualEffectRules.IsPersistentDebuff(slot.Kind)) n++;
                return n;
            }
        }

        public bool HasActiveModelGlow => _modelGlowOverlays.Count > 0 && _modelGlowOverlays[0]?.Root != null &&
                                          _modelGlowOverlays[0].Root.activeSelf;

        private bool HasModelStatusAsset(ActorVisualEffectKind kind)
        {
            if (!ActorVisualEffectRules.IsModelStatusVfx(kind)) return false;
            if (_modelStatusCatalog == null) _modelStatusCatalog = ModelStatusVfxCatalog.Load();
            var preset = _modelStatusCatalog?.FindPreset(kind);
            return preset != null && preset.vfxAsset != null;
        }

        private Transform EnsureModelStatusContainer()
        {
            if (_modelStatusContainer != null) return _modelStatusContainer;
            var go = new GameObject("AVE ModelStatuses " + name);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            go.transform.localScale = Vector3.one;
            _modelStatusContainer = go.transform;
            return _modelStatusContainer;
        }

        private ModelStatusSlot EnsureModelStatusSlot(ActorVisualEffectKind kind, out bool createdNow)
        {
            createdNow = false;
            if (_modelStatuses.TryGetValue(kind, out var existing)) return existing;

            if (_modelStatusCatalog == null) _modelStatusCatalog = ModelStatusVfxCatalog.Load();
            var preset = _modelStatusCatalog?.FindPreset(kind);
            if (preset == null || preset.vfxAsset == null) return null;

            var isOneShot = preset.isOneShotTrigger || ActorVisualEffectRules.IsTriggeredModelStatusVfx(kind);
            var root = new GameObject("AVE " + kind + " ModelVfx").transform;
            root.SetParent(EnsureModelStatusContainer(), false);
            root.localScale = Vector3.one;

            var vfx = root.gameObject.AddComponent<VisualEffect>();
            vfx.initialEventName = isOneShot ? "OnEnter" : "OnLoop";
            vfx.visualEffectAsset = preset.vfxAsset;
            _modelStatusCatalog.ApplyToEffect(vfx, preset, _height, _bodyRadius);

            var slot = new ModelStatusSlot
            {
                Kind = kind,
                Root = root,
                Vfx = vfx,
                Preset = preset,
                IsOneShotTrigger = isOneShot
            };
            _modelStatuses.Add(kind, slot);
            createdNow = true;
            return slot;
        }

        private void SynchronizeModelStatuses(HashSet<ActorVisualEffectKind> desired)
        {
            foreach (var kind in desired)
            {
                if (!ActorVisualEffectRules.IsPersistentModelStatusVfx(kind) || !HasModelStatusAsset(kind)) continue;
                var slot = EnsureModelStatusSlot(kind, out var createdNow);
                if (slot == null || slot.IsOneShotTrigger) continue;
                if (!slot.Active)
                {
                    slot.Active = true;
                    slot.Exiting = false;
                    slot.Entering = false;
                    PositionModelStatusRoot(slot, Camera.main);
                    if (!_hidden)
                    {
                        slot.Root.gameObject.SetActive(true);
                        slot.Vfx.initialEventName = "OnLoop";
                        _modelStatusCatalog.ApplyToEffect(slot.Vfx, slot.Preset, _height, _bodyRadius);
                        if (!createdNow) slot.Vfx.Reinit();
                    }
                    else
                    {
                        slot.Root.gameObject.SetActive(false);
                    }
                }
            }

            foreach (var slot in _modelStatuses.Values)
            {
                if (slot == null || slot.IsOneShotTrigger || desired.Contains(slot.Kind)) continue;
                if (slot.Active)
                {
                    slot.Active = false;
                    slot.Entering = false;
                    slot.Exiting = !_hidden && slot.Root != null && slot.Root.gameObject.activeSelf;
                    slot.ExitStarted = Time.unscaledTime;
                    if (slot.Exiting && slot.Vfx != null)
                        slot.Vfx.SendEvent(AnimeVfxIds.EventOnExit);
                    else if (slot.Root != null)
                        slot.Root.gameObject.SetActive(false);
                }
            }

            UpdateModelGlowOverlays(Time.unscaledTime);
        }

        private bool TryEnterModelStatus(ActorVisualEffectKind kind)
        {
            if (!ActorVisualEffectRules.IsPersistentModelStatusVfx(kind) || !HasModelStatusAsset(kind)) return false;
            var slot = EnsureModelStatusSlot(kind, out var createdNow);
            if (slot == null || slot.IsOneShotTrigger) return false;

            slot.Active = true;
            slot.Exiting = false;
            slot.Entering = true;
            slot.EnterStarted = Time.unscaledTime;
            PositionModelStatusRoot(slot, Camera.main);

            // Always show newly granted Enter burst immediately (even on a self-buff caster during execution)!
            slot.Root.gameObject.SetActive(true);
            slot.Vfx.initialEventName = "OnEnter";
            _modelStatusCatalog.ApplyToEffect(slot.Vfx, slot.Preset, _height, _bodyRadius);
            if (!createdNow) slot.Vfx.Reinit();

            UpdateModelGlowOverlays(Time.unscaledTime);
            return true;
        }

        private bool TryPlayTriggeredModelStatus(ActorVisualEffectKind kind)
        {
            if (!ActorVisualEffectRules.IsTriggeredModelStatusVfx(kind)) return false;
            if (!HasModelStatusAsset(kind))
            {
                if (kind == ActorVisualEffectKind.ReviveWings)
                {
                    PlayReviveWingsFallback();
                    return true;
                }
                return false;
            }
            var slot = EnsureModelStatusSlot(kind, out var createdNow);
            if (slot == null) return false;

            slot.IsOneShotTrigger = true;
            slot.Active = true;
            slot.Entering = true;
            slot.Exiting = false;
            slot.EnterStarted = Time.unscaledTime;
            PositionModelStatusRoot(slot, Camera.main);

            // One-shot trigger VFX (Resistance UP, Disable Chain Lock) stay visible immediately on grant,
            // just like Head Status bursts, and auto-deactivate cleanly with zero persistent loop.
            slot.Root.gameObject.SetActive(true);
            slot.Vfx.initialEventName = "OnEnter";
            _modelStatusCatalog.ApplyToEffect(slot.Vfx, slot.Preset, _height, _bodyRadius);
            if (!createdNow) slot.Vfx.Reinit();
            return true;
        }

        private void SetModelStatusesHidden(bool hidden)
        {
            foreach (var slot in _modelStatuses.Values)
            {
                if (slot?.Root == null || slot.Vfx == null || slot.IsOneShotTrigger) continue;
                if (hidden)
                {
                    slot.Entering = false;
                    slot.Exiting = false;
                    slot.Vfx.Stop();
                    slot.Root.gameObject.SetActive(false);
                }
                else if (slot.Active)
                {
                    PositionModelStatusRoot(slot, Camera.main);
                    slot.Root.gameObject.SetActive(true);
                    slot.Vfx.initialEventName = "OnLoop";
                    _modelStatusCatalog.ApplyToEffect(slot.Vfx, slot.Preset, _height, _bodyRadius);
                    slot.Vfx.Reinit();
                }
            }
            UpdateModelGlowOverlays(Time.unscaledTime);
        }

        private Vector3 ComputeFootAnchorWorld(ActorVisualEffectKind kind)
        {
            var lift = ShouldApplyVerticalLift(kind) ? ModelStatusVerticalLift : 0f;
            var found = false;
            var bounds = new Bounds();
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r is LineRenderer || r is ParticleSystemRenderer ||
                    r is VFXRenderer || IsEffectRenderer(r)) continue;
                if (!found) { bounds = r.bounds; found = true; } else bounds.Encapsulate(r.bounds);
            }
            if (found)
                return new Vector3(bounds.center.x, transform.position.y + _groundOffset + lift, bounds.center.z);
            return transform.position + _standingBoundsCenterOffset + Vector3.up * (_groundOffset + lift);
        }

        public static bool ShouldApplyVerticalLift(ActorVisualEffectKind kind) =>
            kind == ActorVisualEffectKind.DebuffImmunity ||
            kind == ActorVisualEffectKind.AdditionalDamageImmunity ||
            kind == ActorVisualEffectKind.Evade ||
            kind == ActorVisualEffectKind.CardDisable;

        private void PositionModelStatusRoot(ModelStatusSlot slot, Camera camera)
        {
            if (slot?.Root == null) return;
            var anchor = ComputeFootAnchorWorld(slot.Kind);
            var rot = Quaternion.identity;
            // Face the camera horizontally for front-centered padlock, speed-lines & golden revive wings!
            if (camera != null && (slot.Kind == ActorVisualEffectKind.CardDisable ||
                slot.Kind == ActorVisualEffectKind.Evade ||
                slot.Kind == ActorVisualEffectKind.ReviveWings))
            {
                var toward = Vector3.ProjectOnPlane(camera.transform.position - anchor, Vector3.up);
                if (toward.sqrMagnitude > 0.0001f)
                    rot = Quaternion.LookRotation(-toward.normalized, Vector3.up);
            }
            slot.Root.SetPositionAndRotation(anchor, rot);
            slot.Root.localScale = Vector3.one;
        }

        private void EvaluateModelStatuses(float now, Camera camera)
        {
            foreach (var slot in _modelStatuses.Values)
            {
                if (slot == null) continue;
                if (slot.IsOneShotTrigger)
                {
                    if (!slot.Active) continue;
                    PositionModelStatusRoot(slot, camera);
                    var dur = Mathf.Max(0.25f, slot.Preset != null ? slot.Preset.triggerDuration : 0.90f);
                    if (now - slot.EnterStarted >= dur)
                    {
                        slot.Active = false;
                        slot.Entering = false;
                        if (slot.Vfx != null) slot.Vfx.Stop();
                        if (slot.Root != null) slot.Root.gameObject.SetActive(false);
                    }
                    continue;
                }

                if (slot.Active)
                {
                    PositionModelStatusRoot(slot, camera);
                    if (slot.Entering && now - slot.EnterStarted >= slot.Preset.enterDuration)
                        slot.Entering = false;
                }
                else if (slot.Exiting)
                {
                    PositionModelStatusRoot(slot, camera);
                    if (now - slot.ExitStarted >= slot.Preset.exitTailDuration)
                    {
                        slot.Exiting = false;
                        if (slot.Vfx != null) slot.Vfx.Stop();
                        if (slot.Root != null) slot.Root.gameObject.SetActive(false);
                    }
                }
            }

            UpdateModelGlowOverlays(now);
            UpdateReviveWingsFallback(now, camera);
        }

        // ====================================================================
        // Soft Luminous Character Model Glow Shell (Debuff & Additional Damage Immunity)
        // ====================================================================

        private bool TryResolveActiveModelGlow(out Color glowColor, out float glowAlpha)
        {
            glowColor = Color.white;
            glowAlpha = 0f;
            if (_hidden) return false;

            ModelStatusVfxPreset best = null;
            foreach (var slot in _modelStatuses.Values)
            {
                if (slot == null || !slot.Active || slot.IsOneShotTrigger || slot.Preset == null || !slot.Preset.enableModelGlow)
                    continue;
                // Prioritize AdditionalDamageImmunity (purple) over generic DebuffImmunity (white) when both active
                if (best == null || slot.Kind == ActorVisualEffectKind.AdditionalDamageImmunity)
                    best = slot.Preset;
            }
            if (best == null) return false;
            glowColor = best.modelGlowColor;
            glowAlpha = best.modelGlowAlpha;
            return glowAlpha > 0.001f;
        }

        private Material ResolveModelGlowMaterial()
        {
            if (_modelStatusCatalog == null) _modelStatusCatalog = ModelStatusVfxCatalog.Load();
            if (_modelStatusCatalog != null && _modelStatusCatalog.softModelGlowMaterial != null)
                return _modelStatusCatalog.softModelGlowMaterial;

            if (_modelGlowMaterial == null)
            {
                var shader = Shader.Find("FightingAllstar/VFX/ModelStatusSoftGlow");
                if (shader != null)
                    _modelGlowMaterial = new Material(shader) { name = "AVE SoftModelRimGlow" };
            }
            return _modelGlowMaterial;
        }

        private void EnsureModelGlowOverlays()
        {
            if (_modelGlowBuilt) return;
            _modelGlowBuilt = true;
            _modelGlowBlock ??= new MaterialPropertyBlock();

            var glowMat = ResolveModelGlowMaterial();
            if (glowMat == null) return;

            var renderers = GetComponentsInChildren<Renderer>(includeInactive: false);
            for (var i = 0; i < renderers.Length; i++)
            {
                var source = renderers[i];
                if (source == null || !source.enabled || source is LineRenderer ||
                    source is ParticleSystemRenderer || source is VFXRenderer || IsEffectRenderer(source))
                    continue;

                if (source is SkinnedMeshRenderer skinned && skinned.sharedMesh != null)
                    AddSkinnedModelGlowShell(skinned, glowMat);
                else if (source is MeshRenderer)
                {
                    var filter = source.GetComponent<MeshFilter>();
                    if (filter != null && filter.sharedMesh != null)
                        AddMeshModelGlowShell(source.transform, filter.sharedMesh, glowMat);
                }
            }
        }

        private static Material[] FillSubmeshMaterials(Mesh mesh, Material mat)
        {
            var count = Mathf.Max(1, mesh != null ? mesh.subMeshCount : 1);
            var arr = new Material[count];
            for (var i = 0; i < count; i++) arr[i] = mat;
            return arr;
        }

        private void AddSkinnedModelGlowShell(SkinnedMeshRenderer source, Material glowMat)
        {
            var go = new GameObject("AVE ModelGlowShell");
            go.transform.SetParent(source.transform.parent, false);
            go.transform.localPosition = source.transform.localPosition;
            go.transform.localRotation = source.transform.localRotation;
            go.transform.localScale = source.transform.localScale;
            go.SetActive(false);

            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = source.sharedMesh;
            smr.bones = source.bones;
            smr.rootBone = source.rootBone;
            smr.sharedMaterials = FillSubmeshMaterials(source.sharedMesh, glowMat);
            smr.shadowCastingMode = ShadowCastingMode.Off;
            smr.receiveShadows = false;
            _modelGlowOverlays.Add(new ModelGlowOverlay { Root = go, Renderer = smr });
        }

        private void AddMeshModelGlowShell(Transform parent, Mesh mesh, Material glowMat)
        {
            var go = new GameObject("AVE ModelGlowShell");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            go.SetActive(false);

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = FillSubmeshMaterials(mesh, glowMat);
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            _modelGlowOverlays.Add(new ModelGlowOverlay { Root = go, Renderer = mr });
        }

        private void UpdateModelGlowOverlays(float now)
        {
            if (!TryResolveActiveModelGlow(out var baseColor, out var baseAlpha))
            {
                for (var i = 0; i < _modelGlowOverlays.Count; i++)
                    if (_modelGlowOverlays[i]?.Root != null && _modelGlowOverlays[i].Root.activeSelf)
                        _modelGlowOverlays[i].Root.SetActive(false);
                return;
            }

            EnsureModelGlowOverlays();
            if (_modelGlowOverlays.Count == 0) return;

            _modelGlowBlock ??= new MaterialPropertyBlock();
            var pulse = 0.88f + 0.12f * Mathf.Sin(now * 2.4f);
            var alpha = Mathf.Clamp01(baseAlpha * pulse);
            var c = new Color(baseColor.r, baseColor.g, baseColor.b, 1f);

            for (var i = 0; i < _modelGlowOverlays.Count; i++)
            {
                var overlay = _modelGlowOverlays[i];
                if (overlay?.Root == null || overlay.Renderer == null) continue;
                if (!overlay.Root.activeSelf) overlay.Root.SetActive(true);

                _modelGlowBlock.Clear();
                _modelGlowBlock.SetColor(GlowBaseColorId, c);
                _modelGlowBlock.SetFloat(GlowAlphaId, alpha);
                overlay.Renderer.SetPropertyBlock(_modelGlowBlock);
            }
        }

        private void ClearModelStatusEnters()
        {
            foreach (var slot in _modelStatuses.Values)
            {
                if (slot == null) continue;
                slot.Entering = false;
                if (slot.IsOneShotTrigger)
                {
                    slot.Active = false;
                    if (slot.Vfx != null) slot.Vfx.Stop();
                    if (slot.Root != null) slot.Root.gameObject.SetActive(false);
                }
            }
            StopReviveWingsFallback();
        }

        private void ClearModelStatuses()
        {
            foreach (var slot in _modelStatuses.Values)
            {
                if (slot == null) continue;
                slot.Active = false;
                slot.Entering = false;
                slot.Exiting = false;
                if (slot.Vfx != null) slot.Vfx.Stop();
                if (slot.Root != null) slot.Root.gameObject.SetActive(false);
            }
            StopReviveWingsFallback();
            for (var i = 0; i < _modelGlowOverlays.Count; i++)
                if (_modelGlowOverlays[i]?.Root != null) _modelGlowOverlays[i].Root.SetActive(false);
        }

        private void DisposeModelStatuses()
        {
            StopReviveWingsFallback(destroy: true);
            foreach (var slot in _modelStatuses.Values)
                if (slot?.Root != null) ActorVisualEffectGeometry.Release(slot.Root.gameObject);
            _modelStatuses.Clear();
            if (_modelStatusContainer != null)
            {
                ActorVisualEffectGeometry.Release(_modelStatusContainer.gameObject);
                _modelStatusContainer = null;
            }
            for (var i = 0; i < _modelGlowOverlays.Count; i++)
                if (_modelGlowOverlays[i]?.Root != null) ActorVisualEffectGeometry.Release(_modelGlowOverlays[i].Root);
            _modelGlowOverlays.Clear();
            _modelGlowBuilt = false;
            if (_modelGlowMaterial != null)
            {
                ActorVisualEffectGeometry.Release(_modelGlowMaterial);
                _modelGlowMaterial = null;
            }
        }
    }
}
