using System.Collections.Generic;
using FightingAllstar.Core.Combat;
using UnityEngine;

namespace FightingAllstar.Presentation.Combat
{
    /// <summary>Plays randomized, pitch-jittered combat SFX from SFXLibrary on a small AudioSource pool.</summary>
    [DisallowMultipleComponent]
    public sealed class SFXPlayer : MonoBehaviour
    {
        private const int PoolSize = 4;
        private readonly List<AudioSource> _sources = new List<AudioSource>(PoolSize);
        private int _nextSource;
        private SFXLibrary _library;

        public void Initialize(SFXLibrary library = null)
        {
            _library = library != null ? library : SFXLibrary.Load();
            if (_sources.Count == 0)
            {
                var existing = GetComponent<AudioSource>();
                var primary = existing != null ? existing : gameObject.AddComponent<AudioSource>();
                Configure(primary);
                _sources.Add(primary);
            }
            for (var i = 0; i < _sources.Count; i++)
                _library?.ApplyChannel(_sources[i], AudioChannel.SFX);
        }

        public void PlayDamage(HitStyle style, BattleEvent hit)
        {
            if (!Application.isPlaying || hit == null) return;
            if (_sources.Count == 0 || _library == null) Initialize();
            if (_library == null) return;
            var entry = _library.GetDamageSfx(style, hit);
            entry.PlayOneShot(NextSource());
        }

        public void Play(in SfxEntry entry, float pitchOffset = 0f, float volumeScale = 1f)
        {
            if (!Application.isPlaying) return;
            if (_sources.Count == 0) Initialize();
            entry.PlayOneShot(NextSource(), pitchOffset, volumeScale);
        }

        private AudioSource NextSource()
        {
            // Reuse a finished source first so overlapping randomized pitches do not warp one another.
            for (var i = 0; i < _sources.Count; i++)
            {
                var src = _sources[i];
                if (src != null && !src.isPlaying)
                {
                    _library?.ApplyChannel(src, AudioChannel.SFX);
                    return src;
                }
            }
            if (_sources.Count < PoolSize)
            {
                var added = gameObject.AddComponent<AudioSource>();
                Configure(added);
                _sources.Add(added);
                return added;
            }
            var recycled = _sources[_nextSource];
            _nextSource = (_nextSource + 1) % _sources.Count;
            _library?.ApplyChannel(recycled, AudioChannel.SFX);
            return recycled;
        }

        private void Configure(AudioSource source)
        {
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0f;
            source.dopplerLevel = 0f;
            source.priority = 96;
            _library?.ApplyChannel(source, AudioChannel.SFX);
        }

        public void StopAll()
        {
            for (var i = 0; i < _sources.Count; i++)
                if (_sources[i] != null) _sources[i].Stop();
        }

        private void OnDestroy() => StopAll();
    }
}
