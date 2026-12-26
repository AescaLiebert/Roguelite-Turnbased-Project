using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Navigation
{
    /// <summary>
    /// Bridges Unity Timeline (PlayableDirector + MainMenuEnter.playable) to UI Toolkit
    /// VisualElements on the Main Menu screen. Supports both runtime playback and Edit Mode
    /// Timeline scrubbing.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(UIDocument))]
    [RequireComponent(typeof(PlayableDirector))]
    public sealed class MainMenuTimelineDriver : MonoBehaviour
    {
        [SerializeField] private TimelineAsset enterTimeline;
        [SerializeField] private bool playOnInitialize = true;

        private UIDocument _document;
        private PlayableDirector _director;
        private VisualElement _root;
        private readonly Dictionary<string, VisualElement> _elementCache = new Dictionary<string, VisualElement>(StringComparer.Ordinal);
        private readonly HashSet<string> _touchedElements = new HashSet<string>(StringComparer.Ordinal);
        private bool _isPlayingEnter;
        private bool _subscribed;
        private float _playStartUnscaledTime;

        public bool IsPlayingEnter => _isPlayingEnter;
        public TimelineAsset EnterTimeline
        {
            get => enterTimeline;
            set => enterTimeline = value;
        }

        private void Awake()
        {
            CacheComponents();
        }

        private void OnEnable()
        {
            CacheComponents();
            SubscribeDirector();
        }

        private void OnDisable()
        {
            UnsubscribeDirector();
            _isPlayingEnter = false;
            SetHeroMotionSuspended(false);
            _elementCache.Clear();
            _touchedElements.Clear();
        }

        private void Update()
        {
            if (!_isPlayingEnter || !Application.isPlaying) return;

            if (_director == null || _director.playableAsset == null)
            {
                FinalizeEnter();
                return;
            }

            var duration = _director.duration;
            var elapsed = Time.unscaledTime - _playStartUnscaledTime;

            // Safety net: ensure completion finalizes cleanly even if PlayableDirector stops silently.
            if (_director.state != PlayState.Playing || _director.time >= duration - 0.002d || elapsed > duration + 0.35f)
                FinalizeEnter();
        }

        private void CacheComponents()
        {
            if (_document == null) _document = GetComponent<UIDocument>();
            if (_director == null) _director = GetComponent<PlayableDirector>();
        }

        private void SubscribeDirector()
        {
            if (_subscribed || _director == null) return;
            _director.stopped += OnDirectorStopped;
            _subscribed = true;
        }

        private void UnsubscribeDirector()
        {
            if (!_subscribed || _director == null) return;
            _director.stopped -= OnDirectorStopped;
            _subscribed = false;
        }

        /// <summary>
        /// Binds the current UIDocument root and plays the ZZZ-style enter Timeline.
        /// Keeps controls interactive once settled and clears inline transform overrides on completion.
        /// </summary>
        public void PlayEnter(VisualElement root = null)
        {
            CacheComponents();
            SubscribeDirector();

            _root = root ?? _document?.rootVisualElement;
            _elementCache.Clear();
            _touchedElements.Clear();

            if (!playOnInitialize || _root == null || _director == null) return;

            var asset = enterTimeline != null ? enterTimeline : _director.playableAsset as TimelineAsset;
            if (asset == null) return;

            if (_director.playableAsset != asset)
                _director.playableAsset = asset;

            EnsureTrackBindings(asset);
            _director.timeUpdateMode = DirectorUpdateMode.UnscaledGameTime;
            _director.extrapolationMode = DirectorWrapMode.None;

            _isPlayingEnter = true;
            _playStartUnscaledTime = Time.unscaledTime;
            SetHeroMotionSuspended(true);

            _director.RebuildGraph();
            _director.time = 0d;
            _director.Evaluate();
            _director.Play();
        }

        /// <summary>Re-evaluates the enter timeline at an arbitrary time (used by previews/scrubbing).</summary>
        public void SampleAt(VisualElement root, double timeSeconds)
        {
            CacheComponents();
            _root = root ?? _document?.rootVisualElement;
            _elementCache.Clear();

            var asset = enterTimeline != null ? enterTimeline : _director?.playableAsset as TimelineAsset;
            if (_director == null || asset == null || _root == null) return;

            if (_director.playableAsset != asset) _director.playableAsset = asset;
            EnsureTrackBindings(asset);
            _director.time = Math.Max(0d, timeSeconds);
            _director.Evaluate();
        }

        public void SkipToEnd()
        {
            if (_director == null) return;
            if (_director.playableAsset != null)
            {
                _director.time = _director.playableAsset.duration;
                _director.Evaluate();
            }
            _director.Stop();
            FinalizeEnter();
        }

        internal double ResolvePlaybackTime(Playable mixerPlayable)
        {
            if (_director != null && _director.playableGraph.IsValid())
                return _director.time;

            var graph = mixerPlayable.GetGraph();
            if (graph.IsValid() && graph.GetRootPlayableCount() > 0)
                return graph.GetRootPlayable(0).GetTime();

            return mixerPlayable.GetTime();
        }

        internal void ApplyElementPose(
            string elementName,
            Vector2 translatePx,
            Vector2 scale,
            float rotationDeg,
            float opacity,
            bool applyTranslate,
            bool applyScale,
            bool applyRotation,
            bool applyOpacity)
        {
            var element = ResolveElement(elementName);
            if (element == null) return;

            _touchedElements.Add(elementName);

            if (applyTranslate)
                element.style.translate = new Translate(translatePx.x, translatePx.y);
            if (applyScale)
                element.style.scale = new Scale(new Vector3(scale.x, scale.y, 1f));
            if (applyRotation)
                element.style.rotate = new Rotate(new Angle(rotationDeg, AngleUnit.Degree));
            if (applyOpacity)
                element.style.opacity = Mathf.Clamp01(opacity);
        }

        private VisualElement ResolveElement(string elementName)
        {
            if (string.IsNullOrEmpty(elementName)) return null;

            if (_root == null || _root.panel == null)
            {
                CacheComponents();
                var liveRoot = _document != null ? _document.rootVisualElement : null;
                if (liveRoot != _root)
                {
                    _root = liveRoot;
                    _elementCache.Clear();
                }
            }

            if (_root == null) return null;

            if (_elementCache.TryGetValue(elementName, out var cached) && cached != null && cached.panel != null)
                return cached;

            var found = _root.Q(elementName);
            if (found != null) _elementCache[elementName] = found;
            return found;
        }

        private void EnsureTrackBindings(TimelineAsset asset)
        {
            foreach (var track in asset.GetOutputTracks())
            {
                if (track is MainMenuTimelineTrack)
                    _director.SetGenericBinding(track, this);
            }
        }

        private void OnDirectorStopped(PlayableDirector _)
        {
            if (!Application.isPlaying) return;
            FinalizeEnter();
        }

        private void FinalizeEnter()
        {
            _isPlayingEnter = false;

            // Release inline transform overrides so USS :hover/:active transitions and idle hero motion work freely.
            foreach (var name in _touchedElements)
            {
                var element = ResolveElement(name);
                if (element == null) continue;
                if (name == "intro-flash-band")
                {
                    element.style.opacity = 0f;
                    continue;
                }
                element.style.translate = StyleKeyword.Null;
                element.style.scale = StyleKeyword.Null;
                element.style.rotate = StyleKeyword.Null;
                element.style.opacity = StyleKeyword.Null;
            }

            _touchedElements.Clear();
            SetHeroMotionSuspended(false);
        }

        private void SetHeroMotionSuspended(bool suspended)
        {
        }
    }
}
