using System;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace FightingAllstar.Presentation.Navigation
{
    public enum MainMenuTimelineEase
    {
        OutExpo,
        OutBack,
        OutQuint,
        SlamOvershoot,
        FlashDecay,
        Linear
    }

    /// <summary>
    /// Unity Timeline clip animating a named UI Toolkit element on the Main Menu.
    /// Editable directly in Unity's Timeline Inspector for artist-driven timing & curves.
    /// </summary>
    [Serializable]
    public sealed class MainMenuElementClip : PlayableAsset, ITimelineClipAsset
    {
        [Header("Target")]
        public string elementName;

        [Header("Transform & Opacity")]
        public bool animateTranslate = true;
        public Vector2 fromOffset = Vector2.zero;
        public Vector2 toOffset = Vector2.zero;

        public bool animateScale = true;
        public Vector2 fromScale = Vector2.one;
        public Vector2 toScale = Vector2.one;

        public bool animateRotation;
        public float fromRotation;
        public float toRotation;

        public bool animateOpacity = true;
        [Range(0f, 1f)] public float fromOpacity = 0f;
        [Range(0f, 1f)] public float toOpacity = 1f;

        [Header("Motion Feel")]
        public MainMenuTimelineEase easing = MainMenuTimelineEase.OutExpo;
        [Tooltip("Overshoot strength used by OutBack and SlamOvershoot presets.")]
        [Range(0.4f, 3.2f)] public float overshoot = 1.45f;
        [Tooltip("Keep this element in its initial 'from' pose before the clip starts (prevents pre-entry pop).")]
        public bool holdBeforeStart = true;
        [Tooltip("Hold the 'to' pose after the clip ends until the Timeline finishes.")]
        public bool holdAfterEnd = true;

        public ClipCaps clipCaps => ClipCaps.None;

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            return ScriptPlayable<MainMenuElementBehaviour>.Create(graph);
        }

        public float EvaluateProgress(float normalizedTime)
        {
            var t = Mathf.Clamp01(normalizedTime);
            switch (easing)
            {
                case MainMenuTimelineEase.OutExpo:
                    return t >= 1f ? 1f : 1f - Mathf.Pow(2f, -10f * t);

                case MainMenuTimelineEase.OutQuint:
                    return 1f - Mathf.Pow(1f - t, 5f);

                case MainMenuTimelineEase.OutBack:
                {
                    var c1 = overshoot;
                    var c3 = c1 + 1f;
                    var u = t - 1f;
                    return 1f + c3 * u * u * u + c1 * u * u;
                }

                case MainMenuTimelineEase.SlamOvershoot:
                {
                    // Snappy ZZZ arcade punch: fast acceleration into crisp micro-overshoot settle.
                    if (t < 0.65f)
                    {
                        var p = t / 0.65f;
                        var fast = 1f - Mathf.Pow(1f - p, 4f);
                        return Mathf.LerpUnclamped(0f, 1f + 0.06f * overshoot, fast);
                    }
                    else
                    {
                        var p = (t - 0.65f) / 0.35f;
                        var settle = 1f - Mathf.Pow(1f - p, 3f);
                        return Mathf.LerpUnclamped(1f + 0.06f * overshoot, 1f, settle);
                    }
                }

                case MainMenuTimelineEase.FlashDecay:
                {
                    // Quick attack peak at 18%, then rapid expo fadeout (for slash/flash bands).
                    if (t < 0.18f) return Mathf.SmoothStep(0f, 1f, t / 0.18f);
                    var p = (t - 0.18f) / 0.82f;
                    return Mathf.Pow(1f - p, 3f);
                }

                default:
                    return t;
            }
        }
    }

    public sealed class MainMenuElementBehaviour : PlayableBehaviour
    {
    }
}
