using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace FightingAllstar.Presentation.Navigation
{
    /// <summary>
    /// Custom Unity Timeline track that drives UI Toolkit Main Menu elements via MainMenuTimelineDriver.
    /// </summary>
    [TrackColor(0.812f, 0.847f, 0.027f)]
    [TrackClipType(typeof(MainMenuElementClip))]
    [TrackBindingType(typeof(MainMenuTimelineDriver))]
    public sealed class MainMenuTimelineTrack : TrackAsset
    {
        public override Playable CreateTrackMixer(PlayableGraph graph, GameObject go, int inputCount)
        {
            var mixerPlayable = ScriptPlayable<MainMenuTimelineMixer>.Create(graph, inputCount);
            var mixer = mixerPlayable.GetBehaviour();
            mixer.Clips.Clear();

            foreach (var clip in GetClips())
            {
                if (clip.asset is MainMenuElementClip elementClip)
                {
                    mixer.Clips.Add(new MainMenuTimelineMixer.Entry
                    {
                        Start = clip.start,
                        End = clip.end,
                        Asset = elementClip
                    });
                }
            }

            return mixerPlayable;
        }
    }

    public sealed class MainMenuTimelineMixer : PlayableBehaviour
    {
        public struct Entry
        {
            public double Start;
            public double End;
            public MainMenuElementClip Asset;
        }

        public readonly List<Entry> Clips = new List<Entry>();

        public override void ProcessFrame(Playable playable, FrameData info, object playerData)
        {
            var driver = playerData as MainMenuTimelineDriver;
            if (driver == null || Clips.Count == 0) return;

            var time = driver.ResolvePlaybackTime(playable);

            for (var i = 0; i < Clips.Count; i++)
            {
                var entry = Clips[i];
                var clip = entry.Asset;
                if (clip == null || string.IsNullOrEmpty(clip.elementName)) continue;

                if (time < entry.Start)
                {
                    if (!clip.holdBeforeStart) continue;
                    var preOpacity = clip.easing == MainMenuTimelineEase.FlashDecay ? 0f : clip.fromOpacity;
                    driver.ApplyElementPose(
                        clip.elementName,
                        clip.fromOffset,
                        clip.fromScale,
                        clip.fromRotation,
                        preOpacity,
                        clip.animateTranslate,
                        clip.animateScale,
                        clip.animateRotation,
                        clip.animateOpacity);
                    continue;
                }

                if (time >= entry.End)
                {
                    if (!clip.holdAfterEnd) continue;
                    var endOpacity = clip.easing == MainMenuTimelineEase.FlashDecay ? 0f : clip.toOpacity;
                    driver.ApplyElementPose(
                        clip.elementName,
                        clip.toOffset,
                        clip.toScale,
                        clip.toRotation,
                        endOpacity,
                        clip.animateTranslate,
                        clip.animateScale,
                        clip.animateRotation,
                        clip.animateOpacity);
                    continue;
                }

                var duration = Math.Max(0.0001d, entry.End - entry.Start);
                var normalized = (float)((time - entry.Start) / duration);
                var eased = clip.EvaluateProgress(normalized);

                var translate = Vector2.LerpUnclamped(clip.fromOffset, clip.toOffset, eased);
                var scale = Vector2.LerpUnclamped(clip.fromScale, clip.toScale, eased);
                var rotation = Mathf.LerpUnclamped(clip.fromRotation, clip.toRotation, eased);
                float opacity;
                if (clip.easing == MainMenuTimelineEase.FlashDecay)
                {
                    opacity = Mathf.Lerp(clip.fromOpacity, clip.toOpacity, eased);
                }
                else
                {
                    // Opacity always clamps cleanly to [0..1] even when position/scale overshoots.
                    opacity = Mathf.Lerp(clip.fromOpacity, clip.toOpacity, Mathf.Clamp01(eased));
                }

                driver.ApplyElementPose(
                    clip.elementName,
                    translate,
                    scale,
                    rotation,
                    opacity,
                    clip.animateTranslate,
                    clip.animateScale,
                    clip.animateRotation,
                    clip.animateOpacity);
            }
        }
    }
}
