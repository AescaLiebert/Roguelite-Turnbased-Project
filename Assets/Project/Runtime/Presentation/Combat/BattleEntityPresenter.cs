using System;
using System.Collections;
using System.Collections.Generic;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using UnityEngine;
using UnityEngine.UI;

namespace FightingAllstar.Presentation.Combat
{
    public enum BattleEntityVisualState { Appearing, Idle, Acting, Absorbing, Breaking, Despawning, Removed }

    /// <summary>Battle-owned, event-driven views. Clip completion gates playback, never combat authority.</summary>
    public sealed class BattleEntityPresenter : MonoBehaviour
    {
        private sealed class Playback
        {
            public string actionId;
            public AnimationClip clip;
            public BattleEntityVisualState state;
            public float elapsed, duration;
            public bool cancelled;
            public bool freezePose;
            public float startVisibility = 1;
        }
        private sealed class EntityView
        {
            public BattleEntityInstance entity;
            public BattleEntityPresentationProfile profile;
            public GameObject root, model;
            public Renderer[] renderers;
            public AudioSource audio;
            public ParticleSystem particles;
            public LineRenderer bolt;
            public Transform emit;
            public RectTransform capacityBar;
            public Image capacityFill;
            public BattleEntityVisualTimeline timeline;
            public Transform[] poseTransforms;
            public Vector3[] posePositions, poseScales;
            public Quaternion[] poseRotations;
            public float idleTime, effectTime, presentationTime, absorbElapsed, absorbDuration, lastVisibility = 1;
            public AnimationClip absorbClip;
            public AnimationClip lastSampledClip;
            public bool hasSampledPose;
            public BattleEntityVisualState visualState = BattleEntityVisualState.Removed;
            public bool removing;
            public readonly List<Playback> playback = new List<Playback>();
            public readonly Dictionary<AnimationClip, AnimationClip> clips = new Dictionary<AnimationClip, AnimationClip>();
        }
        private readonly Dictionary<string, EntityView> _views = new Dictionary<string, EntityView>();
        private readonly Dictionary<string, Playback> _actions = new Dictionary<string, Playback>();
        private MaterialPropertyBlock _properties;
        private BattleEntityPresentationCatalog _catalog;
        private BattleStagePresenter _stage;
        private BattleState _display;
        private Material _effectMaterial;
        private Sprite _capacitySprite;
        public float PlaybackSpeed { get; set; } = 1;
        public int LiveCount => _views.Count;
        public bool IsResolving => _actions.Count > 0;
        public BattleEntityVisualState StateOf(string id) => _views.TryGetValue(id, out var v) ? VisualState(v) : BattleEntityVisualState.Removed;
        private static BattleEntityVisualState VisualState(EntityView view) => view.playback.Count > 0
            ? view.playback[view.playback.Count - 1].state : view.absorbElapsed < view.absorbDuration
                ? BattleEntityVisualState.Absorbing : BattleEntityVisualState.Idle;

        public void Initialize(BattleStagePresenter stage)
        {
            if (_properties == null) _properties = new MaterialPropertyBlock();
            _stage = stage;
            _catalog = Resources.Load<BattleEntityPresentationCatalog>("BattleEntityPresentationCatalog");
        }

        public void Sync(BattleState state)
        {
            if (state == null) return;
            _display = state;
            foreach (var entity in state.Entities)
            {
                var view = Ensure(entity, state);
                if (view != null) { view.entity = entity.Clone(); UpdateCapacity(view); }
            }
            foreach (var id in new List<string>(_views.Keys))
                if (!state.Entities.Exists(e => e.Id == id) && !_views[id].removing) Release(id);
        }

        public IEnumerator Create(BattleEvent fact, BattleState display)
        {
            _display = display;
            var view = Ensure(fact.Entity, display);
            if (view == null || view.removing) yield break;
            var token = Push(view, null, view.profile?.spawn, BattleEntityVisualState.Appearing, .8f);
            Cue(view, sfx => sfx.spawn);
            yield return Wait(view, token, view.profile != null ? view.profile.revealTime : .28f);
            if (!token.cancelled) Emit(view, false);
            yield return Wait(view, token, token.duration);
            Pop(view, token);
        }

        public IEnumerator BeginAction(BattleEvent fact, BattleState display)
        {
            _display = display;
            var view = Ensure(fact.Entity, display);
            if (view == null || view.removing) yield break;
            // Layers choose the visible pose; every action retains an independent completion clock.
            var token = Push(view, fact.RootActionId, view.profile?.attack, BattleEntityVisualState.Acting, 1.25f);
            if (!string.IsNullOrEmpty(fact.RootActionId)) _actions[fact.RootActionId] = token;
            IReadOnlyList<string> explicitTargets = fact.TargetIds?.Count > 0 ? fact.TargetIds :
                (!string.IsNullOrEmpty(fact.TargetId) ? new[] { fact.TargetId } : null);
            view.timeline?.OnAction(ResolveActionTarget(view, explicitTargets), view.presentationTime);
            Cue(view, sfx => sfx.attack);
            yield return Wait(view, token, view.profile != null ? view.profile.emitTime : .48f);
            if (!token.cancelled) Emit(view, true, explicitTargets);
        }

        public IEnumerator EndAction(BattleEvent fact)
        {
            if (string.IsNullOrEmpty(fact.RootActionId) || !_actions.TryGetValue(fact.RootActionId, out var token)) yield break;
            if (_views.TryGetValue(fact.EntityId, out var view))
            {
                yield return Wait(view, token, token.duration);
                Pop(view, token);
            }
            if (_actions.TryGetValue(fact.RootActionId, out var current) && ReferenceEquals(current, token)) _actions.Remove(fact.RootActionId);
        }

        public IEnumerator Absorb(BattleEvent fact)
        {
            if (!_views.TryGetValue(fact.EntityId, out var view)) yield break;
            if (fact.Entity != null) view.entity = fact.Entity.Clone();
            else view.entity.Capacity = fact.EntityCapacityAfter;
            UpdateCapacity(view);
            // An absorption is a bounded overlay, never another pose layer above entry/removal.
            if (view.removing) yield break;
            view.absorbClip = view.profile?.absorbHit;
            view.absorbElapsed = 0;
            view.absorbDuration = Mathf.Clamp(view.absorbClip != null ? view.absorbClip.length : .42f, .05f, 10f);
            var hit = view.root.transform.position + Vector3.up * 1.2f;
            if (!string.IsNullOrEmpty(fact.TargetId) && _stage.TryFighterPosition(fact.TargetId, out var target)) hit = target + Vector3.up * 1.2f;
            view.timeline?.OnAbsorb(hit, view.presentationTime);
            Cue(view, sfx => sfx.absorb);
            view.effectTime = .42f;
            RefreshVisual(view);
            yield break;
        }

        public IEnumerator Remove(BattleEvent fact)
        {
            if (!_views.TryGetValue(fact.EntityId, out var view) || view.removing) yield break;
            var removalVisibility = view.lastVisibility;
            var interruptedEntry = view.timeline != null && VisualState(view) == BattleEntityVisualState.Appearing;
            Cancel(view);
            view.removing = true;
            var breaking = fact.EntityRemovalCause == BattleEntityRemovalCause.CapacityDepleted;
            var token = Push(view, null, breaking ? view.profile?.capacityBreak : view.profile?.despawn,
                breaking ? BattleEntityVisualState.Breaking : BattleEntityVisualState.Despawning, breaking ? .85f : .65f,
                interruptedEntry, removalVisibility);
            Cue(view, breaking ? (System.Func<EntitySfxSet, SfxEntry>)(sfx => sfx.capacityBreak) : sfx => sfx.despawn);
            if (breaking) Emit(view, false);
            yield return Wait(view, token, token.duration);
            // Skip/rebuild can reuse the authoritative ID while this cancelled coroutine
            // resumes. Its old visual envelope may only release its own view generation.
            if (_views.TryGetValue(fact.EntityId, out var current) && ReferenceEquals(current, view)) Release(fact.EntityId);
        }

        private EntityView Ensure(BattleEntityInstance entity, BattleState state)
        {
            if (entity == null) return null;
            if (_views.TryGetValue(entity.Id, out var old)) return old;
            var owner = BattleEntitySystem.FindOwner(state, entity);
            if (owner == null || _stage == null) return null;
            var profile = _catalog?.Find(entity.Definition.PresentationKey ?? entity.Definition.Id);
            if(!_stage.TryEntityPlacement(owner,profile,out var placement,entity.Definition.Placement))return null;
            if(entity.Definition.Placement==BattleEntityPlacement.TeamFrontFixed&&profile!=null&&profile.usableTeamWidth>0&&
                _stage.TryTeamFrontPlacement(owner.Side,out _,out var requiredWidth)&&profile.usableTeamWidth*profile.modelScale+.001f<requiredWidth)
                Debug.LogWarning("Team-front presentation '"+profile.name+"' requires an authored span variant: clear width "+
                    (profile.usableTeamWidth*profile.modelScale)+", required "+requiredWidth+". Ornamental geometry was not stretched.",this);
            var root = new GameObject(entity.Definition.NameKey + " · " + entity.Id);
            root.transform.SetParent(transform, false); root.transform.SetPositionAndRotation(placement.position, placement.rotation);
            var model = profile?.prefab != null ? Instantiate(profile.prefab, root.transform) : CreateFallback(entity, root.transform);
            model.name = "Model"; model.transform.localScale = Vector3.one * (profile != null ? profile.modelScale : .7f);
            model.transform.localRotation = Quaternion.Euler(0,profile != null ? profile.modelYaw : 0,0);
            var view = new EntityView { entity = entity.Clone(), profile = profile, root = root, model = model,
                renderers = model.GetComponentsInChildren<Renderer>(true), audio = root.AddComponent<AudioSource>() };
            view.audio.playOnAwake = false; view.audio.spatialBlend = .45f; view.audio.volume = .45f;
            foreach (var animator in model.GetComponentsInChildren<Animator>()) { animator.applyRootMotion = false; animator.enabled = false; }
            foreach (var renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>()) renderer.updateWhenOffscreen = true;
            foreach (var child in model.GetComponentsInChildren<Transform>()) if (child.name == "Emit") view.emit = child;
            if (view.emit == null) view.emit = model.transform;
            view.poseTransforms = model.GetComponentsInChildren<Transform>(true);
            view.posePositions = new Vector3[view.poseTransforms.Length]; view.poseScales = new Vector3[view.poseTransforms.Length];
            view.poseRotations = new Quaternion[view.poseTransforms.Length];
            for (var i = 0; i < view.poseTransforms.Length; i++)
            { view.posePositions[i] = view.poseTransforms[i].localPosition; view.poseScales[i] = view.poseTransforms[i].localScale; view.poseRotations[i] = view.poseTransforms[i].localRotation; }
            view.timeline = model.GetComponentInChildren<BattleEntityVisualTimeline>(true);
            view.timeline?.Initialize(view.renderers);
            AddEffects(view);
            if (entity.MaximumCapacity > 0) CreateCapacityBar(view);
            _views.Add(entity.Id, view);
            RefreshVisual(view);
            return view;
        }

        private GameObject CreateFallback(BattleEntityInstance entity, Transform parent)
        {
            var root = new GameObject("Missing presentation: " + entity.Definition.Id); root.transform.SetParent(parent, false);
            var body = GameObject.CreatePrimitive(PrimitiveType.Sphere); body.transform.SetParent(root.transform, false);
            body.transform.localPosition = Vector3.up; body.transform.localScale = Vector3.one * .5f;
            var collider = body.GetComponent<Collider>(); if (collider != null) DisposeOwned(collider);
            return root;
        }

        private void CreateCapacityBar(EntityView view)
        {
            if (_capacitySprite == null) _capacitySprite = Sprite.Create(Texture2D.whiteTexture,new Rect(0,0,2,2),new Vector2(.5f,.5f));
            var obj = new GameObject("Shared capacity", typeof(RectTransform), typeof(Canvas));
            obj.transform.SetParent(view.root.transform, false);
            obj.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var rect = obj.GetComponent<RectTransform>();view.capacityBar = rect;
            rect.sizeDelta = new Vector2(100, 8);rect.localScale = Vector3.one * .012f;
            rect.localPosition = Vector3.up * (view.profile != null ? view.profile.presentationBounds.max.y*view.profile.modelScale+.2f : 1.8f);
            foreach (var filled in new[] { false, true })
            {
                var child = new GameObject(filled ? "Fill" : "Background",typeof(RectTransform),typeof(CanvasRenderer),typeof(Image));
                child.transform.SetParent(rect,false);
                var r=child.GetComponent<RectTransform>();r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;
                r.offsetMin=filled ? new Vector2(2,2) : Vector2.zero;r.offsetMax=filled ? new Vector2(-2,-2) : Vector2.zero;
                var image=child.GetComponent<Image>();image.raycastTarget=false;
                image.sprite=_capacitySprite;
                image.color=filled ? new Color(1,.74f,.25f) : new Color(.08f,.08f,.10f,.9f);
                if(filled) { image.type=Image.Type.Filled;image.fillMethod=Image.FillMethod.Horizontal;view.capacityFill=image; }
            }
            UpdateCapacity(view);
        }
        private static void UpdateCapacity(EntityView view)
        {
            if (view.capacityFill != null) view.capacityFill.fillAmount = view.entity.MaximumCapacity > 0
                ? Mathf.Clamp01((float)view.entity.Capacity/view.entity.MaximumCapacity) : 0;
        }

        private Playback Push(EntityView view, string actionId, AnimationClip clip, BattleEntityVisualState state, float fallback,
            bool freezePose = false, float startVisibility = 1)
        {
            var token = new Playback { actionId = actionId, clip = clip, state = state,
                duration = Mathf.Clamp(clip != null ? clip.length : fallback, .05f, 10f),
                freezePose = freezePose, startVisibility = startVisibility };
            view.playback.Add(token); RefreshVisual(view); return token;
        }
        private IEnumerator Wait(EntityView view, Playback token, float until)
        {
            // A disabled/destroyed presenter cannot strand the controller coroutine.
            while (view.root != null && !token.cancelled && token.elapsed < Mathf.Min(until, token.duration))
            {
                if (!isActiveAndEnabled) { token.cancelled=true;yield break; }
                yield return null;
            }
        }
        private void Pop(EntityView view, Playback token)
        { view.playback.Remove(token); if (view.root != null) RefreshVisual(view); }
        private void Cancel(EntityView view)
        {
            foreach (var token in view.playback)
            {
                token.cancelled = true;
                if (token.actionId != null && _actions.TryGetValue(token.actionId, out var current) && ReferenceEquals(current, token)) _actions.Remove(token.actionId);
            }
            view.playback.Clear(); view.audio.Stop(); view.particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); view.bolt.enabled = false;
            view.absorbElapsed = view.absorbDuration = 0;
        }
        private void Sample(EntityView view, AnimationClip clip, float time)
        {
            // Restore omitted curves at clip transitions. A running clip already overwrites
            // its own curves; static architecture need not be reset on every frame.
            if (!view.hasSampledPose || view.lastSampledClip != clip)
            {
                for (var i = 0; i < view.poseTransforms.Length; i++)
                    if (view.poseTransforms[i] != null)
                    { view.poseTransforms[i].localPosition = view.posePositions[i]; view.poseTransforms[i].localRotation = view.poseRotations[i]; view.poseTransforms[i].localScale = view.poseScales[i]; }
                view.lastSampledClip = clip; view.hasSampledPose = true;
            }
            if (clip == null) return;
            if (!view.clips.TryGetValue(clip, out var safe))
            {
                safe = Instantiate(clip);
#if UNITY_EDITOR
                UnityEditor.AnimationUtility.SetAnimationEvents(safe, Array.Empty<AnimationEvent>());
#else
                safe.events = Array.Empty<AnimationEvent>();
#endif
                view.clips.Add(clip, safe);
            }
            safe.SampleAnimation(view.model, Mathf.Clamp(time, 0, clip.length));
        }
        private void Update() => Tick(Time.unscaledDeltaTime * (float.IsNaN(PlaybackSpeed) || float.IsInfinity(PlaybackSpeed) ? 1 : Mathf.Clamp(PlaybackSpeed, .1f, 8f)));

        // Explicit delta permits deterministic scrubbing/tests without reading authoritative clocks.
        public void Tick(float delta)
        {
            foreach (var view in _views.Values)
            {
                if (view.root == null) continue;
                delta = float.IsNaN(delta) || float.IsInfinity(delta) ? 0 : Mathf.Max(0,delta);
                view.idleTime += delta; view.presentationTime += delta; view.absorbElapsed += delta;
                if (view.capacityBar != null && Camera.main != null) view.capacityBar.rotation=Camera.main.transform.rotation;
                for(var i=view.playback.Count-1;i>=0;i--)
                {
                    var active=view.playback[i];active.elapsed+=delta;
                }
                if (view.entity.Definition.Placement == BattleEntityPlacement.OwnerFormationFollow && _display != null)
                {
                    var owner = BattleEntitySystem.FindOwner(_display, view.entity);
                    if (owner != null && _stage.TryEntityPlacement(owner, view.profile, out var placement,view.entity.Definition.Placement))
                        view.root.transform.SetPositionAndRotation(placement.position, placement.rotation);
                }
                RefreshVisual(view);
                view.effectTime -= delta;
                view.bolt.enabled = view.effectTime > 0 && view.profile?.definitionId == "summon.oz";
            }
        }

        private void RefreshVisual(EntityView view)
        {
            var state = VisualState(view); var visibility = 1f; var pulse = 0f;
            var elapsed = view.idleTime; var duration = 1f;
            if (view.absorbElapsed < view.absorbDuration) pulse = Mathf.Sin(Mathf.Clamp01(view.absorbElapsed / view.absorbDuration) * Mathf.PI);
            if (view.playback.Count > 0)
            {
                var token = view.playback[view.playback.Count - 1]; elapsed = token.elapsed; duration = token.duration;
                // Removal of a partially built entity retains that local pose. Rest-start
                // removal curves would otherwise snap the unfinished architecture upright.
                if (!token.freezePose) Sample(view, token.clip, elapsed);
                var t = Mathf.Clamp01(elapsed / duration);
                if (state == BattleEntityVisualState.Appearing) visibility = Mathf.Clamp01(t * 3);
                if (state == BattleEntityVisualState.Breaking || state == BattleEntityVisualState.Despawning)
                { visibility = token.startVisibility * (1 - t); pulse = 0; }
                if (token.clip == null && view.timeline == null)
                    view.model.transform.localScale = Vector3.one * (view.profile != null ? view.profile.modelScale : .7f) * Mathf.Max(.001f, visibility);
            }
            else if (state == BattleEntityVisualState.Absorbing && view.timeline == null)
            { elapsed = view.absorbElapsed; duration = view.absorbDuration; Sample(view, view.absorbClip, elapsed); }
            else Sample(view, view.profile?.idle, view.profile?.idle != null && view.profile.idle.length > 0 ? view.idleTime % view.profile.idle.length : 0);
            if (view.timeline != null) visibility = Mathf.Clamp01(view.timeline.EvaluateVisibility(state, elapsed, duration, visibility));
            foreach (var renderer in view.renderers)
            {
                if (renderer == null) continue;
                renderer.GetPropertyBlock(_properties); _properties.SetFloat("_Visibility", visibility);
                _properties.SetFloat("_Pulse", pulse); renderer.SetPropertyBlock(_properties);
            }
            if (view.visualState != state) { view.timeline?.OnState(state, view.presentationTime); view.visualState = state; }
            view.lastVisibility = visibility;
            view.timeline?.Sample(state, elapsed, duration, view.presentationTime, visibility, pulse);
        }

        private void AddEffects(EntityView view)
        {
            if (_effectMaterial == null)
            { _effectMaterial = new Material(Shader.Find("FightingAllstar/SummonPaint")); _effectMaterial.SetColor("_BaseColor", Color.white); }
            var fx = new GameObject("Entity visual effects");fx.transform.SetParent(view.emit, false);
            var ps = fx.AddComponent<ParticleSystem>();view.particles = ps;
            var main = ps.main;main.playOnAwake = false;main.loop = false;main.startLifetime = .4f;main.startSpeed = 4;
            main.startSize = .15f;main.startColor = view.profile != null ? view.profile.effectColor : Color.white;main.maxParticles = 48;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission;emission.enabled = false;
            var shape = ps.shape;shape.shapeType = ParticleSystemShapeType.Cone;shape.angle = 18;shape.radius = .06f;
            ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = _effectMaterial; ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var boltObject = new GameObject("Electro bolt");boltObject.transform.SetParent(view.root.transform, false);
            view.bolt = boltObject.AddComponent<LineRenderer>();view.bolt.sharedMaterial = _effectMaterial;
            view.bolt.startWidth = .055f;view.bolt.endWidth = .015f;view.bolt.positionCount = 7;view.bolt.enabled = false;
            view.bolt.startColor = view.profile != null ? view.profile.effectColor : Color.white;view.bolt.endColor = Color.white;
        }
        private Vector3 ResolveActionTarget(EntityView view, IReadOnlyList<string> explicitTargetIds)
        {
            var start = view.emit != null ? view.emit.position : view.root.transform.position;
            var end = start + view.root.transform.forward * 4f;
            if (_display == null) return end;
            var total = Vector3.zero;
            var count = 0;
            if (explicitTargetIds != null && explicitTargetIds.Count > 0)
            {
                foreach (var targetId in explicitTargetIds)
                    if (_stage.TryFighterPosition(targetId, out var p)) { total += p + Vector3.up; count++; }
            }
            if (count == 0)
            {
                var targets = _display.OtherTeam(view.entity.Side).LivingActive();
                foreach (var target in targets)
                    if (_stage.TryFighterPosition(target.Id, out var p)) { total += p + Vector3.up; count++; }
            }
            return count > 0 ? total / count : end;
        }

        private void Emit(EntityView view, bool attack, IReadOnlyList<string> explicitTargetIds = null)
        {
            if (view.timeline != null && !view.timeline.UsesPresenterEffects) return;
            var start = view.emit.position;
            var end = attack ? ResolveActionTarget(view, explicitTargetIds) : start + view.root.transform.forward * 4f;
            view.particles.transform.rotation = Quaternion.LookRotation((end-start).normalized, Vector3.up);
            view.particles.Emit(attack ? 26 : 16);view.effectTime = .28f;
            for (var i = 0; i < 7; i++)
                view.bolt.SetPosition(i, Vector3.Lerp(start,end,i/6f) + view.root.transform.right * (i==0||i==6 ? 0 : (i%2==0 ? .18f : -.18f)));
        }
        private static void Cue(EntityView view, System.Func<EntitySfxSet, SfxEntry> selector)
        {
            if (view?.audio == null || view.profile == null) return;
            var library = SFXLibrary.Load();
            if (library != null && library.TryGetEntitySfx(view.profile.definitionId, out var set))
            {
                library.ApplyChannel(view.audio, AudioChannel.SFX);
                selector(set).PlayOneShot(view.audio);
            }
        }
        public void CancelAndSync(BattleState state)
        {
            foreach (var id in new List<string>(_views.Keys)) Release(id);
            _actions.Clear();Sync(state);
        }
        private void Release(string id)
        {
            if (!_views.TryGetValue(id, out var view)) return;
            Cancel(view);view.timeline?.Clear();foreach (var clip in view.clips.Values) if (clip != null) DisposeOwned(clip);
            if (view.root != null) DisposeOwned(view.root);_views.Remove(id);
        }
        public void Clear()
        { foreach (var id in new List<string>(_views.Keys)) Release(id);_display = null; }
        private void OnDisable() => Clear();
        private static void DisposeOwned(UnityEngine.Object value)
        { if (value == null) return; if(Application.isPlaying) Destroy(value);else DestroyImmediate(value); }
        private void OnDestroy() { Clear(); DisposeOwned(_effectMaterial); DisposeOwned(_capacitySprite); }
    }
}
