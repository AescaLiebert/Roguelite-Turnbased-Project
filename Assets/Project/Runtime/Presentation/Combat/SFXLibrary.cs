using System;
using System.Collections.Generic;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using UnityEngine;
using UnityEngine.Audio;

namespace FightingAllstar.Presentation.Combat
{
    public enum AudioChannel { SFX, Music, Voice }

    /// <summary>State-based combat and UI sound cue identifiers (named by game state, not audio file).</summary>
    public enum SfxCue
    {
        // Match Flow & UI States
        MatchStartCcEnter,
        MatchStartCcLock,
        KoFinish,
        CardDraw,
        CardUltimateDraw,
        CardUiInteract,
        CardRemoved,
        CardRankUp,
        CardRankDown,
        CcIncrease,
        CcDecrease,

        // Combat Action & Stance States
        FighterLanding,
        KnockLandSlam,
        DraftReadyStance,
        MultiHitSwing,
        CounterActivate,
        CounterSwing,
        UltimateLeadIn,
        UltimateCutIn,
        UltimateReveal,
        SpreadPulse,
        SpreadFinalBurst,

        // Status, Heal & Passive States
        BuffApplied,
        DebuffApplied,
        HealApplied,
        ElementApplied,
        PassiveTriggered,
        StatusExplosion,
        ShieldBrokenBurst,
        HydroVolley,
        GenericFeedback,
        GaugeIncrease,

        // System Alerts
        LateGameWarning,
        LateGameEscalation
    }

    /// <summary>Randomized audio clip array with per-cue volume, base pitch, and random pitch variance.</summary>
    [Serializable]
    public struct SfxEntry
    {
        public AudioClip[] clips;
        [Range(0f, 1f)] public float volume;
        [Range(0.25f, 3f)] public float pitch;
        [Tooltip("Random +/- offset applied around pitch each time this sound plays.")]
        [Range(0f, 0.5f)] public float pitchVariance;

        public bool HasClip
        {
            get
            {
                if (clips == null) return false;
                for (var i = 0; i < clips.Length; i++)
                    if (clips[i] != null) return true;
                return false;
            }
        }

        public AudioClip FirstClip
        {
            get
            {
                if (clips == null) return null;
                for (var i = 0; i < clips.Length; i++)
                    if (clips[i] != null) return clips[i];
                return null;
            }
        }

        public float ResolvedPitch => pitch > 0.01f ? pitch : 1f;

        public SfxEntry(AudioClip clip, float volume = 1f, float pitch = 1f, float pitchVariance = 0.05f)
        {
            clips = clip != null ? new[] { clip } : Array.Empty<AudioClip>();
            this.volume = volume;
            this.pitch = pitch;
            this.pitchVariance = pitchVariance;
        }

        public AudioClip PickRandomClip()
        {
            if (clips == null || clips.Length == 0) return null;
            if (clips.Length == 1) return clips[0];

            var validCount = 0;
            for (var i = 0; i < clips.Length; i++)
                if (clips[i] != null) validCount++;
            if (validCount == 0) return null;

            var pick = UnityEngine.Random.Range(0, validCount);
            for (var i = 0; i < clips.Length; i++)
            {
                if (clips[i] == null) continue;
                if (pick == 0) return clips[i];
                pick--;
            }
            return FirstClip;
        }

        public float SamplePitch(float pitchOffset = 0f)
        {
            var jitter = pitchVariance > 0f ? UnityEngine.Random.Range(-pitchVariance, pitchVariance) : 0f;
            return Mathf.Clamp(ResolvedPitch + pitchOffset + jitter, 0.1f, 3f);
        }

        public AudioClip PlayOneShot(AudioSource source, float pitchOffset = 0f, float volumeScale = 1f)
        {
            if (source == null) return null;
            var clip = PickRandomClip();
            if (clip == null) return null;
            source.pitch = SamplePitch(pitchOffset);
            source.PlayOneShot(clip, Mathf.Clamp01(volume * volumeScale));
            return clip;
        }
    }

    /// <summary>Per-series hit and hit-reaction SFX so each franchise sounds distinct without hidden multi-hit swaps.</summary>
    [Serializable]
    public struct SeriesHitSfx
    {
        public HitStyle style;
        public SfxEntry normalHit;
        public SfxEntry knockUp;
        public SfxEntry knockBack;
        public SfxEntry knockDown;
        public SfxEntry blocked;
    }

    /// <summary>Audio cues for a summoned battle entity, matched by its definitionId.</summary>
    [Serializable]
    public struct EntitySfxSet
    {
        public string definitionId;
        public SfxEntry spawn;
        public SfxEntry attack;
        public SfxEntry absorb;
        public SfxEntry capacityBreak;
        public SfxEntry despawn;
    }

    /// <summary>Single source of truth for all imported combat, state, system, reaction, status, shield, and summon SFX.</summary>
    [CreateAssetMenu(fileName = "SFXLibrary", menuName = "Fighting Allstar/Audio/SFX Library")]
    public sealed class SFXLibrary : ScriptableObject
    {
        public const string ResourcesPath = "Audio/SFXLibrary";

        [Header("Audio Mixer Channels (optional)")]
        public AudioMixerGroup sfxChannel;
        public AudioMixerGroup musicChannel;
        public AudioMixerGroup voiceChannel;

        [Header("Global Hit Overrides & Fallbacks")]
        public SfxEntry hit = new SfxEntry(null, 0.55f, 1f, 0.05f);
        public SfxEntry criticalHit = new SfxEntry(null, 0.25f, 1f, 0.04f);
        public SfxEntry hitGuard = new SfxEntry(null, 0.55f, 1f, 0.05f);

        [Header("Series Hit & Hit-Reaction SFX")]
        public List<SeriesHitSfx> seriesHits = new List<SeriesHitSfx>();

        [Header("Match Flow & UI States")]
        public SfxEntry matchStartCcEnter = new SfxEntry(null, 0.26f, 1f, 0.03f);
        public SfxEntry matchStartCcLock = new SfxEntry(null, 0.63f, 1f, 0f);
        public SfxEntry koFinish = new SfxEntry(null, 0.63f, 1f, 0f);
        public SfxEntry cardDraw = new SfxEntry(null, 0.26f, 1f, 0.03f);
        public SfxEntry cardUltimateDraw = new SfxEntry(null, 0.32f, 1f, 0.04f);
        public SfxEntry cardUiInteract = new SfxEntry(null, 0.26f, 1f, 0.04f);
        public SfxEntry cardRemoved = new SfxEntry(null, 0.32f, 1f, 0.05f);
        public SfxEntry cardRankUp = new SfxEntry(null, 0.32f, 1f, 0.04f);
        public SfxEntry cardRankDown = new SfxEntry(null, 0.32f, 1f, 0.04f);
        public SfxEntry ccIncrease = new SfxEntry(null, 0.30f, 1f, 0.04f);
        public SfxEntry ccDecrease = new SfxEntry(null, 0.30f, 1f, 0.04f);

        [Header("Combat Action & Stance States")]
        public SfxEntry fighterLanding = new SfxEntry(null, 0.32f, 1f, 0.05f);
        public SfxEntry knockLandSlam = new SfxEntry(null, 0.32f, 1f, 0.05f);
        public SfxEntry draftReadyStance = new SfxEntry(null, 0.32f, 1f, 0.04f);
        public SfxEntry multiHitSwing = new SfxEntry(null, 0.32f, 1f, 0.04f);
        public SfxEntry counterActivate = new SfxEntry(null, 0.32f, 1f, 0.04f);
        public SfxEntry counterSwing = new SfxEntry(null, 0.26f, 1f, 0.04f);
        public SfxEntry ultimateLeadIn = new SfxEntry(null, 0.32f, 1f, 0.02f);
        public SfxEntry ultimateCutIn = new SfxEntry(null, 0.63f, 1f, 0f);
        public SfxEntry ultimateReveal = new SfxEntry(null, 0.32f, 1f, 0.02f);
        public SfxEntry spreadPulse = new SfxEntry(null, 0.32f, 1f, 0.04f);
        public SfxEntry spreadFinalBurst = new SfxEntry(null, 0.32f, 1f, 0.04f);

        [Header("Status, Heal & Passive States")]
        public SfxEntry buffApplied = new SfxEntry(null, 0.32f, 1f, 0.04f);
        public SfxEntry debuffApplied = new SfxEntry(null, 0.32f, 1f, 0.04f);
        public SfxEntry healApplied = new SfxEntry(null, 0.32f, 1f, 0.04f);
        public SfxEntry elementApplied = new SfxEntry(null, 0.32f, 1f, 0.04f);
        public SfxEntry passiveTriggered = new SfxEntry(null, 0.32f, 1f, 0.04f);
        public SfxEntry statusExplosion = new SfxEntry(null, 0.32f, 1f, 0.05f);
        public SfxEntry shieldBrokenBurst = new SfxEntry(null, 0.32f, 1f, 0.05f);
        public SfxEntry hydroVolley = new SfxEntry(null, 0.32f, 1f, 0.04f);
        public SfxEntry genericFeedback = new SfxEntry(null, 0.32f, 1f, 0.04f);
        public SfxEntry gaugeIncrease = new SfxEntry(null, 0.30f, 1.08f, 0.04f);
        public SfxEntry headStatusBuffBurst = new SfxEntry(null, 0.42f, 1f, 0.04f);
        public SfxEntry headStatusDebuffBurst = new SfxEntry(null, 0.42f, 1f, 0.04f);
        public SfxEntry tekkenRageArtActivate = new SfxEntry(null, 0.56f, 1f, 0f);

        [Header("System Damage & Alerts")]
        public SfxEntry dotDamage = new SfxEntry(null, 0.35f, 1f, 0.06f);
        public SfxEntry systemPunishmentDamage = new SfxEntry(null, 0.55f, 0.85f, 0.03f);
        public SfxEntry lateGameWarning = new SfxEntry(null, 0.63f, 1f, 0f);
        public SfxEntry lateGameEscalation = new SfxEntry(null, 0.45f, 1f, 0f);

        [Header("Elemental Reactions (by ElementalReactionId)")]
        public SfxEntry reactionDefault = new SfxEntry(null, 0.32f, 1f, 0.05f);
        public SfxEntry melt = new SfxEntry(null, 0.32f, 1f, 0.05f);
        public SfxEntry vaporize = new SfxEntry(null, 0.32f, 1f, 0.05f);
        public SfxEntry reverseMelt = new SfxEntry(null, 0.32f, 1f, 0.05f);
        public SfxEntry reverseVaporize = new SfxEntry(null, 0.32f, 1f, 0.05f);
        public SfxEntry overload = new SfxEntry(null, 0.32f, 1f, 0.05f);
        public SfxEntry swirl = new SfxEntry(null, 0.32f, 1f, 0.05f);
        public SfxEntry crystallize = new SfxEntry(null, 0.32f, 1f, 0.05f);
        public SfxEntry superconduct = new SfxEntry(null, 0.32f, 1f, 0.05f);
        public SfxEntry electroCharged = new SfxEntry(null, 0.32f, 1f, 0.05f);
        public SfxEntry freeze = new SfxEntry(null, 0.32f, 1f, 0.05f);
        public SfxEntry burning = new SfxEntry(null, 0.32f, 1f, 0.05f);
        public SfxEntry shatter = new SfxEntry(null, 0.32f, 1f, 0.05f);

        [Header("Crystallize Shield")]
        public SfxEntry shieldEntry = new SfxEntry(null, 0.20f, 1f, 0.04f);
        public SfxEntry shieldHit = new SfxEntry(null, 0.20f, 1f, 0.05f);
        public SfxEntry shieldRefresh = new SfxEntry(null, 0.20f, 1f, 0.04f);
        public SfxEntry shieldExpiry = new SfxEntry(null, 0.20f, 1f, 0.03f);
        public SfxEntry shieldBreak = new SfxEntry(null, 0.20f, 1f, 0.04f);

        [Header("Summons / Battle Entities")]
        public List<EntitySfxSet> entities = new List<EntitySfxSet>();

        private static SFXLibrary _cached;

        public static SFXLibrary Load()
        {
            if (_cached == null)
                _cached = Resources.Load<SFXLibrary>(ResourcesPath);
            return _cached;
        }

        public static void ClearCache() => _cached = null;

        public void ApplyChannel(AudioSource source, AudioChannel channel = AudioChannel.SFX)
        {
            if (source == null) return;
            var group = channel switch
            {
                AudioChannel.Music => musicChannel,
                AudioChannel.Voice => voiceChannel,
                _ => sfxChannel
            };
            if (group != null) source.outputAudioMixerGroup = group;
        }

        public bool TryGetSeriesHitSfx(HitStyle style, out SeriesHitSfx result)
        {
            if (seriesHits != null)
            {
                for (var i = 0; i < seriesHits.Count; i++)
                {
                    if (seriesHits[i].style == style)
                    {
                        result = seriesHits[i];
                        return true;
                    }
                }
            }
            result = default;
            return false;
        }

        public static bool IsSystemPunishment(BattleEvent hit) =>
            hit != null && hit.DamageOrigin == ElementalDamageOrigin.SystemPunishment;

        public static bool IsDotDamage(BattleEvent hit) =>
            hit != null && hit.DamageOrigin == ElementalDamageOrigin.DamageOverTime;

        /// <summary>
        /// Priority: System Punishment > DOT > Blocked > Critical > Series + HitReaction > Series Normal > Fallback Hit.
        /// </summary>
        public SfxEntry GetDamageSfx(HitStyle style, BattleEvent hit)
        {
            if (hit != null)
            {
                if (IsSystemPunishment(hit))
                    return systemPunishmentDamage.HasClip ? systemPunishmentDamage : this.hit;
                if (IsDotDamage(hit))
                    return dotDamage.HasClip ? dotDamage : this.hit;

                return GetHitSfx(style, hit.HasHitReaction ? hit.Reaction : HitReaction.Hit, hit.WasCritical, hit.WasBlocked);
            }
            return this.hit;
        }

        public SfxEntry GetHitSfx(HitStyle style, HitReaction reaction, bool critical, bool blocked)
        {
            var hasSeries = TryGetSeriesHitSfx(style, out var series);
            if (blocked)
                return hasSeries && series.blocked.HasClip ? series.blocked : hitGuard;

            if (critical && criticalHit.HasClip)
                return criticalHit;

            if (hasSeries)
            {
                var chosen = reaction switch
                {
                    HitReaction.KnockUp => series.knockUp,
                    HitReaction.KnockBack => series.knockBack,
                    HitReaction.KnockDown => series.knockDown,
                    _ => series.normalHit
                };
                if (chosen.HasClip) return chosen;
                if (series.normalHit.HasClip) return series.normalHit;
            }
            return hit;
        }

        public SfxEntry GetReactionSfx(ElementalReactionId reaction) => reaction switch
        {
            ElementalReactionId.Melt => melt,
            ElementalReactionId.Vaporize => vaporize,
            ElementalReactionId.ReverseMelt => reverseMelt,
            ElementalReactionId.ReverseVaporize => reverseVaporize,
            ElementalReactionId.Overload => overload,
            ElementalReactionId.Swirl => swirl,
            ElementalReactionId.Crystallize => crystallize,
            ElementalReactionId.Superconduct => superconduct,
            ElementalReactionId.ElectroCharged => electroCharged,
            ElementalReactionId.Freeze => freeze,
            ElementalReactionId.Burning => burning,
            ElementalReactionId.Shatter => shatter,
            _ => reactionDefault
        };

        public SfxEntry GetCue(SfxCue cue) => cue switch
        {
            SfxCue.MatchStartCcEnter => matchStartCcEnter,
            SfxCue.MatchStartCcLock => matchStartCcLock,
            SfxCue.KoFinish => koFinish,
            SfxCue.CardDraw => cardDraw,
            SfxCue.CardUltimateDraw => cardUltimateDraw,
            SfxCue.CardUiInteract => cardUiInteract,
            SfxCue.CardRemoved => cardRemoved,
            SfxCue.CardRankUp => cardRankUp,
            SfxCue.CardRankDown => cardRankDown,
            SfxCue.CcIncrease => ccIncrease,
            SfxCue.CcDecrease => ccDecrease,
            SfxCue.FighterLanding => fighterLanding,
            SfxCue.KnockLandSlam => knockLandSlam,
            SfxCue.DraftReadyStance => draftReadyStance,
            SfxCue.MultiHitSwing => multiHitSwing,
            SfxCue.CounterActivate => counterActivate,
            SfxCue.CounterSwing => counterSwing,
            SfxCue.UltimateLeadIn => ultimateLeadIn,
            SfxCue.UltimateCutIn => ultimateCutIn,
            SfxCue.UltimateReveal => ultimateReveal,
            SfxCue.SpreadPulse => spreadPulse,
            SfxCue.SpreadFinalBurst => spreadFinalBurst,
            SfxCue.BuffApplied => buffApplied,
            SfxCue.DebuffApplied => debuffApplied,
            SfxCue.HealApplied => healApplied,
            SfxCue.ElementApplied => elementApplied,
            SfxCue.PassiveTriggered => passiveTriggered,
            SfxCue.StatusExplosion => statusExplosion,
            SfxCue.ShieldBrokenBurst => shieldBrokenBurst,
            SfxCue.HydroVolley => hydroVolley,
            SfxCue.GenericFeedback => genericFeedback,
            SfxCue.GaugeIncrease => gaugeIncrease,
            SfxCue.LateGameWarning => lateGameWarning,
            SfxCue.LateGameEscalation => lateGameEscalation,
            _ => genericFeedback
        };

        public SfxEntry GetHeadStatusSfx(ActorVisualEffectKind kind) =>
            ActorVisualEffectRules.IsStatIncrease(kind) ? headStatusBuffBurst : headStatusDebuffBurst;

        public bool TryGetEntitySfx(string definitionId, out EntitySfxSet result)
        {
            if (!string.IsNullOrEmpty(definitionId) && entities != null)
            {
                for (var i = 0; i < entities.Count; i++)
                {
                    if (string.Equals(entities[i].definitionId, definitionId, StringComparison.Ordinal))
                    {
                        result = entities[i];
                        return true;
                    }
                }
            }
            result = default;
            return false;
        }
    }
}
