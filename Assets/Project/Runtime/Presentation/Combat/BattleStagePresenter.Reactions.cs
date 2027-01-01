using System.Collections;
using System.Collections.Generic;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using UnityEngine;

namespace FightingAllstar.Presentation.Combat
{
    public sealed partial class BattleStagePresenter
    {
        [Header("Target Reactions (starting values)")]
        [SerializeField, Min(.05f)] private float reactionDuration = .65f;
        [SerializeField, Min(0f)] private float knockBackDistance = 1.6f;
        [SerializeField, Min(0f)] private float knockBackHoldDuration = 1f;
        [SerializeField, Min(0f)] private float knockUpHeight = 2.4f;
        [SerializeField, Min(0f)] private float knockUpDistance = 1.8f;
        [SerializeField, Min(.05f)] private float knockUpDuration = 2f;
        [SerializeField, Range(.5f, 3f)] private float knockReactionSpeed = 1.35f;

        private sealed class ReactionPose
        {
            public string FighterId;
            public Transform Target;
            public Vector3 Position, Scale, Away, CenterOffset, FootOffset, BodySize;
            public Quaternion Rotation;
            public HitReaction Kind;
            public bool Fell, Recovering, Returning, Holding, Blending;
            public bool IsLethal, IsKoFinish, UseScaledTime, DeathTriggered;
            public float Duration, GroundCenterHeight, GroundY, Elapsed, BlendElapsed;
            public Vector3 BlendPosition, BlendScale;
            public Quaternion BlendRotation;
            public bool AnimatorSpeedModified;
            public float BaseAnimatorSpeed = 1f;
        }

        private readonly Dictionary<Transform, ReactionPose> _reactionPoses = new Dictionary<Transform, ReactionPose>();
        private readonly HashSet<string> _lethalReactionHandled = new HashSet<string>();
        private readonly HashSet<Transform> _lethalDeadTransforms = new HashSet<Transform>();
        public bool TargetsReady => _reactionPoses.Count == 0;
        public bool HasHandledLethalReaction(string id) => !string.IsNullOrEmpty(id) && _lethalReactionHandled.Contains(id);

        private float ReactionPlaybackSpeed(HitReaction kind) =>
            kind == HitReaction.KnockBack || kind == HitReaction.KnockUp ? Mathf.Max(.1f, knockReactionSpeed) : 1f;

        private Vector3 TargetHomePosition(Transform target) =>
            target != null && _reactionPoses.TryGetValue(target, out var pose) ? pose.Position :
            target != null ? target.position : Vector3.zero;

        /// <summary>Release held multi-hit responses without blocking the attacker or next card.</summary>
        public void ReleaseHeldTargetReactions()
        {
            foreach (var entry in _reactionPoses.Values) entry.Holding = false;
        }

        /// <summary>Snap an acting fighter out of any lingering non-lethal reaction before it attacks or counters.</summary>
        private void SettleReactionForActor(Transform actor)
        {
            if (actor == null || !_reactionPoses.TryGetValue(actor, out var entry) || entry.IsLethal) return;
            _reactionPoses.Remove(actor);
            RestoreReaction(entry);
            if (entry.Kind != HitReaction.Hit) PlayReactionAnimation(actor, "Idle");
        }

        private void ApplyReactionAnimatorSpeed(ReactionPose entry)
        {
            if (entry?.Target == null) return;
            var speed = ReactionPlaybackSpeed(entry.Kind);
            var animator = entry.Target.GetComponentInChildren<Animator>();
            if (animator == null) return;
            if (Mathf.Abs(speed - 1f) < .001f)
            {
                RestoreReactionAnimatorSpeed(entry);
                return;
            }
            if (!entry.AnimatorSpeedModified)
            {
                if (animator.speed <= .001f) return;
                entry.BaseAnimatorSpeed = animator.speed;
                entry.AnimatorSpeedModified = true;
            }
            if (animator.speed > .001f) animator.speed = entry.BaseAnimatorSpeed * speed;
        }

        private static void RestoreReactionAnimatorSpeed(ReactionPose entry)
        {
            if (entry == null || !entry.AnimatorSpeedModified) return;
            entry.AnimatorSpeedModified = false;
            var animator = entry.Target != null ? entry.Target.GetComponentInChildren<Animator>() : null;
            if (animator != null && animator.speed > .001f)
                animator.speed = entry.BaseAnimatorSpeed;
        }

        /// <summary>Release held multi-hit responses, then wait for fall/get-up before an action boundary.</summary>
        public IEnumerator WaitForTargetReactions()
        {
            ReleaseHeldTargetReactions();
            while (!TargetsReady) yield return null;
        }

        public IEnumerator React(BattleEvent item, float durationScale = 1f)
        {
            if (item == null) yield break;
            yield return ReactMultiple(new[] { item }, durationScale);
        }

        /// <summary>One parallel reaction per recipient; cancellation takes precedence over damage.</summary>
        public IEnumerator ReactMultiple(IReadOnlyList<BattleEvent> impacts, float durationScale = 1f,
            ISet<string> lethalTargetIds = null, bool isKoFinish = false, bool waitForCompletion = true)
        {
            if (impacts == null || impacts.Count == 0) yield break;
            var facts = new Dictionary<string, BattleEvent>();
            var hitProgress = new Dictionary<string, (int HitIndex, int HitCount)>();
            foreach (var item in impacts)
            {
                if (item == null || string.IsNullOrEmpty(item.TargetId)) continue;
                if (item.HitCount > 0 && (!hitProgress.TryGetValue(item.TargetId, out var prevProgress) ||
                    item.HitCount > prevProgress.HitCount || item.HitIndex > prevProgress.HitIndex))
                    hitProgress[item.TargetId] = (item.HitIndex, item.HitCount);
                if (!facts.TryGetValue(item.TargetId, out var existing) || item.WasStanceCancelled ||
                    !existing.WasStanceCancelled && HitReactionRules.ImpactPriority(item) > HitReactionRules.ImpactPriority(existing))
                    facts[item.TargetId] = item;
            }
            PresentHits(facts, impacts);
            if (ProfilePlayback?.LiveActive == true)
            {
                foreach (var fact in impacts) ProfilePlayback.Record(fact);
                yield return null;
                yield break;
            }
            var entries = new List<ReactionPose>();
            var feedbackDuration = .28f * Mathf.Clamp(durationScale, .1f, 1f);
            foreach (var item in facts.Values)
            {
                if (!TryView(item.TargetId, out var target) || !target.gameObject.activeInHierarchy) continue;
                // Legacy recordings/previews retain their hit response, including stance tolerance.
                var kind = item.HasHitReaction ? item.Reaction :
                    _stanceAuras.ContainsKey(item.TargetId) ? HitReaction.None : HitReaction.Hit;
                var isLethalTarget = lethalTargetIds != null && lethalTargetIds.Contains(item.TargetId);
                var isKoTarget = isKoFinish && isLethalTarget;
                if (isKoTarget && (kind == HitReaction.Hit || kind == HitReaction.None))
                    kind = item.WasCritical ? HitReaction.KnockUp : HitReaction.KnockBack;
                var lethalKnockDeath = isLethalTarget && (kind == HitReaction.KnockUp || kind == HitReaction.KnockBack || kind == HitReaction.KnockDown);
                var effectiveHitIndex = item.HitIndex;
                var effectiveHitCount = item.HitCount;
                if (effectiveHitCount <= 0 && hitProgress.TryGetValue(item.TargetId, out var progress))
                {
                    effectiveHitIndex = progress.HitIndex;
                    effectiveHitCount = progress.HitCount;
                }
                var moreHits = effectiveHitCount > 1 && effectiveHitIndex > 0 && effectiveHitIndex < effectiveHitCount && !isLethalTarget;
                if (_reactionPoses.TryGetValue(target, out var active))
                {
                    // Light recoil/None cannot reset a target already launched or knocked down.
                    // The final packet (even an endured/resisted one) releases that response.
                    if (!moreHits) active.Holding = false;
                    var activeCanLethalDeath = isLethalTarget && (lethalKnockDeath ||
                        active.Kind == HitReaction.KnockUp || active.Kind == HitReaction.KnockBack || active.Kind == HitReaction.KnockDown);
                    if (activeCanLethalDeath)
                    {
                        PromoteReactionToLethal(active, item.TargetId, isKoTarget);
                    }
                    if (kind == active.Kind && kind != HitReaction.Hit)
                    {
                        if (!active.IsLethal)
                        {
                            active.BlendPosition = target.position;
                            active.BlendRotation = target.rotation;
                            active.BlendScale = target.localScale;
                            active.Blending = true;
                            active.BlendElapsed = 0;
                            active.Elapsed = 0;
                            active.Duration = StrongReactionDuration(kind);
                            active.Fell = active.Recovering = active.Returning = false;
                            ApplyReactionAnimatorSpeed(active);
                        }
                        active.Holding = moreHits && !active.IsLethal;
                        TriggerReaction(target, kind);
                        entries.Add(active);
                        continue;
                    }
                    if (kind == HitReaction.Hit && active.Kind == HitReaction.Hit && !active.IsLethal)
                    {
                        active.Elapsed = 0;
                        active.Duration = feedbackDuration;
                        TriggerReaction(target, kind);
                        entries.Add(active);
                        continue;
                    }
                    if (kind == HitReaction.Hit && !active.IsLethal && (!active.Holding || active.Recovering || active.Returning))
                    {
                        active.BlendPosition = target.position;
                        active.BlendRotation = target.rotation;
                        active.BlendScale = target.localScale;
                        active.Blending = true;
                        active.BlendElapsed = 0;
                        active.Kind = HitReaction.Hit;
                        active.Elapsed = 0;
                        active.Fell = active.Recovering = active.Returning = false;
                        active.Duration = feedbackDuration;
                        active.Holding = false;
                        ApplyReactionAnimatorSpeed(active);
                        TriggerReaction(target, kind);
                        entries.Add(active);
                        continue;
                    }
                    if (kind == HitReaction.None || kind == HitReaction.Hit)
                    {
                        if (moreHits && !active.IsLethal && active.Kind == HitReaction.KnockBack)
                        {
                            active.Holding = true;
                            TriggerReaction(target, active.Kind);
                        }
                        else if (kind == HitReaction.Hit && !active.IsLethal)
                        {
                            TriggerReaction(target, kind);
                        }
                        entries.Add(active);
                        continue;
                    }
                    // A forced override changes direction smoothly without losing the home pose.
                    active.BlendPosition = target.position;
                    active.BlendRotation = target.rotation;
                    active.BlendScale = target.localScale;
                    active.Blending = true;
                    active.BlendElapsed = 0;
                    active.Kind = kind;
                    active.Elapsed = 0;
                    active.Fell = active.Recovering = active.Returning = active.DeathTriggered = false;
                    active.Duration = active.IsLethal ? LethalReactionDuration(kind) : StrongReactionDuration(kind);
                    active.Holding = moreHits && !active.IsLethal;
                    ApplyReactionAnimatorSpeed(active);
                    entries.Add(active);
                    TriggerReaction(target, kind);
                    continue;
                }
                if (kind == HitReaction.None) continue;
                var away = TryView(item.ImpactOriginId ?? item.SourceId, out var source) ? target.position - source.position : -target.forward;
                away = GroundDirection(away, -target.forward);
                var bounds = TryGetFighterBounds(target, out var visibleBounds) ? visibleBounds : FighterBounds(target);
                var entry = new ReactionPose { FighterId = item.TargetId, Target = target, Position = target.position, Rotation = target.rotation,
                    Scale = target.localScale, Away = away, Kind = kind,
                    CenterOffset = bounds.center - target.position,
                    FootOffset = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) - target.position,
                    BodySize = bounds.size,
                    GroundY = bounds.min.y,
                    GroundCenterHeight = Mathf.Max(.08f, Mathf.Min(bounds.extents.x, bounds.extents.z)),
                    IsLethal = lethalKnockDeath,
                    IsKoFinish = isKoTarget,
                    UseScaledTime = isKoTarget,
                    Duration = lethalKnockDeath ? LethalReactionDuration(kind) :
                        kind == HitReaction.Hit ? feedbackDuration : StrongReactionDuration(kind),
                    Holding = kind != HitReaction.Hit && moreHits && !lethalKnockDeath };
                if (lethalKnockDeath)
                {
                    _lethalReactionHandled.Add(item.TargetId);
                    _lethalDeadTransforms.Add(target);
                    ClearFighterAurasAndColliders(item.TargetId, target);
                }
                _reactionPoses[target] = entry;
                entries.Add(entry);
                ApplyReactionAnimatorSpeed(entry);
                TriggerReaction(target, kind);
                StartCoroutine(RunTargetReaction(entry));
            }
            if (entries.Count == 0 || !waitForCompletion) yield break;
            // Feedback does not move the held phase camera, even on critical impacts.
            yield return new WaitForSecondsRealtime(feedbackDuration);
            // Intermediate hits can continue while a strong response holds. A final hit
            // owns its complete recovery, rather than cutting it to the barrage interval.
            foreach (var entry in entries)
                while (!entry.Holding && entry.Target != null &&
                    _reactionPoses.TryGetValue(entry.Target, out var current) && current == entry)
                    yield return null;
        }

        private void PromoteReactionToLethal(ReactionPose active, string fighterId, bool isKoTarget)
        {
            if (active == null) return;
            active.FighterId = fighterId;
            active.IsLethal = true;
            active.IsKoFinish |= isKoTarget;
            active.UseScaledTime |= isKoTarget;
            active.Holding = false;
            var newDuration = LethalReactionDuration(active.Kind);
            if (active.Duration > newDuration)
                active.Elapsed = Mathf.Min(active.Elapsed, newDuration * 0.45f);
            active.Duration = newDuration;
            _lethalReactionHandled.Add(fighterId);
            if (active.Target != null) _lethalDeadTransforms.Add(active.Target);
            ClearFighterAurasAndColliders(fighterId, active.Target);
        }

        private void ClearFighterAurasAndColliders(string id, Transform view)
        {
            if (!string.IsNullOrEmpty(id))
            {
                if (_actorEffects.TryGetValue(id, out var effect) && effect != null) effect.ClearAll(preserveImpact: true);
                SetShieldAura(id, false);
                SetStance(id, false);
            }
            if (view != null)
                foreach (var collider in view.GetComponentsInChildren<Collider>()) collider.enabled = false;
        }

        private float LethalReactionDuration(HitReaction kind) =>
            kind == HitReaction.KnockUp ? 1.25f :
            kind == HitReaction.KnockBack ? 0.85f : 0.72f;

        private static void TriggerReaction(Transform target, HitReaction kind) =>
            TriggerIfPresent(target, kind == HitReaction.KnockBack ? "KnockBack" :
                kind == HitReaction.KnockDown ? "KnockDown" : kind == HitReaction.KnockUp ? "KnockUp" : "Hurt");

        private float StrongReactionDuration(HitReaction kind) =>
            Mathf.Max(.05f, kind == HitReaction.KnockUp ? knockUpDuration :
                kind == HitReaction.KnockBack ? .7f + knockBackHoldDuration : reactionDuration);

        private void SnapshotReactionPath(string sourceId, IReadOnlyList<string> targetIds, HitReaction kind)
        {
            if (_execution == null) return;
            // Reserve displacement before entering Attack. No damage/recovery event can
            // change the camera shot afterwards. Snapshot formation, not live reaction poses.
            foreach (var target in ResolveViews(targetIds))
            {
                if (!TryView(sourceId, out var source) || target == source) continue;
                ReactionPose entry;
                Bounds bounds;
                if (_reactionPoses.TryGetValue(target, out var active))
                {
                    var homeCenter = active.Position + active.CenterOffset;
                    bounds = new Bounds(homeCenter, active.BodySize);
                    entry = new ReactionPose { Position = active.Position,
                        Away = GroundDirection(active.Position - source.position, -(active.Rotation * Vector3.forward)),
                        CenterOffset = active.CenterOffset, FootOffset = active.FootOffset,
                        BodySize = active.BodySize, GroundCenterHeight = active.GroundCenterHeight };
                }
                else
                {
                    bounds = FighterBounds(target);
                    entry = new ReactionPose { Position = target.position,
                        Away = GroundDirection(target.position - source.position, -target.forward),
                        CenterOffset = bounds.center - target.position,
                        FootOffset = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) - target.position,
                        BodySize = bounds.size, GroundCenterHeight = Mathf.Max(.08f, Mathf.Min(bounds.extents.x, bounds.extents.z)) };
                }
                // Stance cancellation can always force a knockback, so reserve it too.
                _execution.TargetBounds.Encapsulate(new Bounds(bounds.center + entry.Away * knockBackDistance, bounds.size));
                if (kind == HitReaction.KnockUp) EncapsulateKnockUpPath(entry);
            }
        }

        private void EncapsulateKnockUpPath(ReactionPose entry)
        {
            var apex = entry.Position + entry.CenterOffset + entry.Away * (knockUpDistance * .5f) + Vector3.up * knockUpHeight;
            _execution.TargetBounds.Encapsulate(new Bounds(apex, entry.BodySize));
            var side = Vector3.Cross(Vector3.up, entry.Away);
            var width = Mathf.Max(entry.BodySize.x, entry.BodySize.z);
            var groundSize = new Vector3(Mathf.Abs(entry.Away.x) * entry.BodySize.y + Mathf.Abs(side.x) * width,
                entry.GroundCenterHeight * 2, Mathf.Abs(entry.Away.z) * entry.BodySize.y + Mathf.Abs(side.z) * width);
            var landingCenter = entry.Position + entry.FootOffset + entry.Away * (knockUpDistance + entry.BodySize.y * .5f)
                + Vector3.up * entry.GroundCenterHeight;
            _execution.TargetBounds.Encapsulate(new Bounds(landingCenter, groundSize));
        }

        private IEnumerator RunTargetReaction(ReactionPose entry)
        {
            while (entry.Target != null && entry.Target.gameObject.activeInHierarchy &&
                _reactionPoses.TryGetValue(entry.Target, out var current) && current == entry &&
                entry.Elapsed < entry.Duration)
            {
                var dt = entry.UseScaledTime ? Time.deltaTime : Time.unscaledDeltaTime;
                entry.Elapsed += dt * ReactionPlaybackSpeed(entry.Kind);
                // Pause before descent/recovery, preserving the original snapshot across hits.
                var holdAt = entry.Kind == HitReaction.KnockUp ? .35f :
                    entry.Kind == HitReaction.KnockBack ? .2f / entry.Duration : .32f;
                if (entry.Holding) entry.Elapsed = Mathf.Min(entry.Elapsed, entry.Duration * holdAt);
                var t = Mathf.Clamp01(entry.Elapsed / entry.Duration);
                if (entry.IsLethal) AnimateLethalReaction(entry, t);
                else AnimateReaction(entry, t);
                if (entry.Blending)
                {
                    // Blend time keeps advancing even while a combo holds its pose.
                    entry.BlendElapsed += dt;
                    var blend = Mathf.SmoothStep(0, 1, Mathf.Clamp01(entry.BlendElapsed / .16f));
                    entry.Target.SetPositionAndRotation(Vector3.Lerp(entry.BlendPosition, entry.Target.position, blend),
                        Quaternion.Slerp(entry.BlendRotation, entry.Target.rotation, blend));
                    entry.Target.localScale = Vector3.Lerp(entry.BlendScale, entry.Target.localScale, blend);
                    if (blend >= 1) entry.Blending = false;
                }
                yield return null;
            }
            if (entry.Target == null || !_reactionPoses.TryGetValue(entry.Target, out var active) || active != entry)
                yield break;
            if (entry.Target != null)
            {
                if (entry.IsLethal)
                {
                    RestoreReactionAnimatorSpeed(entry);
                    // Lethal KnockUp/KnockBack/KnockDown stays downed: never stand back up or run home.
                    if (!entry.IsKoFinish && entry.Target.gameObject.activeInHierarchy)
                    {
                        var deadPos = entry.Target.position;
                        var deadScale = entry.Target.localScale;
                        yield return Tween(.22f, t =>
                        {
                            if (entry.Target == null) return;
                            entry.Target.position = deadPos + Vector3.down * (.25f * t);
                            entry.Target.localScale = deadScale * Mathf.Lerp(1f, .72f, t * t);
                        });
                        if (entry.Target != null) entry.Target.gameObject.SetActive(false);
                    }
                }
                else
                {
                    RestoreReaction(entry);
                    if (entry.Kind != HitReaction.Hit) PlayReactionAnimation(entry.Target, "Idle");
                }
            }
            if (_reactionPoses.TryGetValue(entry.Target, out var finished) && finished == entry)
                _reactionPoses.Remove(entry.Target);
        }

        private void AnimateLethalReaction(ReactionPose entry, float t)
        {
            var target = entry.Target;
            var homeFoot = entry.Position + entry.FootOffset;
            if (entry.Kind == HitReaction.KnockUp)
            {
                if (t < .66f)
                {
                    var rise = Mathf.Clamp01(t / .30f);
                    var drop = Mathf.Clamp01(Mathf.InverseLerp(.42f, .66f, t));
                    var lift = knockUpHeight * 1.08f * (1f - (1f - rise) * (1f - rise)) * (1f - drop * drop);
                    var travel = t < .30f ? .48f * rise : t < .42f ? Mathf.Lerp(.48f, .60f, (t - .30f) / .12f) : Mathf.Lerp(.60f, 1f, drop);
                    var airborneTilt = Mathf.Lerp(18f, 65f, Mathf.Clamp01(t / .66f));
                    SetFootAnchoredPose(entry, homeFoot + entry.Away * (knockUpDistance * 1.15f * travel) + Vector3.up * lift,
                        airborneTilt, false);
                    return;
                }
                if (!entry.Fell)
                {
                    entry.Fell = true;
                    TriggerIfPresent(target, "KnockFall");
                    PlayCue(SfxCue.KnockLandSlam);
                }
                if (!entry.DeathTriggered && t >= .70f)
                {
                    entry.DeathTriggered = true;
                    TriggerIfPresent(target, "Death");
                }
                var slam = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.66f, .84f, t));
                var bounce = Mathf.Sin(Mathf.Clamp01(Mathf.InverseLerp(.66f, .84f, t)) * Mathf.PI) * .16f;
                var slide = Mathf.Lerp(1.15f, 1.28f, slam);
                SetFootAnchoredPose(entry, homeFoot + entry.Away * (knockUpDistance * slide) + Vector3.up * bounce,
                    Mathf.Lerp(65f, 90f, slam), bounce <= .01f);
                return;
            }
            if (entry.Kind == HitReaction.KnockBack)
            {
                var push = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / .55f), 2f);
                var hop = Mathf.Sin(Mathf.Clamp01(t / .55f) * Mathf.PI) * .48f;
                var fallAngle = Mathf.SmoothStep(0f, 90f, Mathf.Clamp01(t / .60f));
                if (!entry.Fell && t >= .54f)
                {
                    entry.Fell = true;
                    TriggerIfPresent(target, "KnockFall");
                    PlayCue(SfxCue.KnockLandSlam);
                }
                if (!entry.DeathTriggered && t >= .56f)
                {
                    entry.DeathTriggered = true;
                    TriggerIfPresent(target, "Death");
                }
                SetFootAnchoredPose(entry, homeFoot + entry.Away * (knockBackDistance * 1.35f * push) + Vector3.up * hop,
                    fallAngle, hop <= .01f);
                return;
            }
            // KnockDown death: slam straight down to prone and remain defeated.
            var down = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / .48f));
            if (!entry.Fell && t >= .44f)
            {
                entry.Fell = true;
                TriggerIfPresent(target, "KnockFall");
                PlayCue(SfxCue.KnockLandSlam);
            }
            if (!entry.DeathTriggered && t >= .48f)
            {
                entry.DeathTriggered = true;
                TriggerIfPresent(target, "Death");
            }
            SetPronePose(entry, 90f * down, down);
        }

        private void AnimateReaction(ReactionPose entry, float t)
        {
            var target = entry.Target;
            if (entry.Kind == HitReaction.Hit)
            {
                var pulse = Mathf.Sin(t * Mathf.PI);
                target.position = entry.Position + entry.Away * (.25f * pulse);
                target.rotation = entry.Rotation * Quaternion.Euler(-12f * pulse, 0, 6f * pulse);
                target.localScale = Vector3.Scale(entry.Scale, new Vector3(1 + pulse * .05f, 1 - pulse * .08f, 1));
                return;
            }
            if (entry.Kind == HitReaction.KnockUp)
            {
                AnimateKnockUp(entry, t);
                return;
            }
            if (entry.Kind == HitReaction.KnockBack)
            {
                AnimateKnockBack(entry, t);
                return;
            }
            // Recovery is part of this response, keeping original formation and target facing.
            var recover = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.68f, 1f, t));
            if (!entry.Recovering && t >= .68f)
            {
                entry.Recovering = true;
                TriggerIfPresent(target, "GetUp");
            }
            if (entry.Kind == HitReaction.KnockDown)
            {
                var trip = Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / .3f)) * (1 - recover);
                SetPronePose(entry, 90f * trip, trip);
                return;
            }
        }

        private void AnimateKnockBack(ReactionPose entry, float t)
        {
            var elapsed = t * entry.Duration;
            var pushed = Mathf.Sin(Mathf.Clamp01(elapsed / .2f) * Mathf.PI * .5f);
            var recoverAt = .2f + knockBackHoldDuration;
            var stand = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(recoverAt, recoverAt + .15f, elapsed));
            var run = Mathf.Clamp01(Mathf.InverseLerp(recoverAt + .15f, entry.Duration, elapsed));
            if (!entry.Recovering && elapsed >= recoverAt)
            {
                entry.Recovering = true;
                TriggerIfPresent(entry.Target, "GetUp");
            }
            BeginReactionReturn(entry, run > 0);
            SetFootAnchoredPose(entry, entry.Position + entry.FootOffset + entry.Away * (knockBackDistance * pushed * (1 - run)),
                22f * pushed * (1 - stand), true);
        }

        private static void BeginReactionReturn(ReactionPose entry, bool returning)
        {
            if (!returning || entry.Returning) return;
            entry.Returning = true;
            PlayReactionAnimation(entry.Target, "Run");
        }

        private static void PlayReactionAnimation(Transform target, string name)
        {
            var animator = target.GetComponentInChildren<Animator>();
            if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null) return;
            foreach (var parameter in animator.parameters)
                if (parameter.type == AnimatorControllerParameterType.Trigger && parameter.name == name)
                { animator.SetTrigger(name); return; }
            var hash = Animator.StringToHash(name);
            if (animator.HasState(0, hash)) { animator.CrossFade(hash, .05f, 0, 0); return; }
            foreach (var clip in animator.runtimeAnimatorController.animationClips)
                if (clip.name.EndsWith("_" + name, System.StringComparison.OrdinalIgnoreCase) &&
                    animator.HasState(0, Animator.StringToHash(clip.name)))
                { animator.CrossFade(clip.name, .05f, 0, 0); return; }
        }

        private void AnimateKnockUp(ReactionPose entry, float t)
        {
            var homeFoot = entry.Position + entry.FootOffset;
            if (t < .62f)
            {
                // A decelerating rise, readable apex, then accelerating fall. The visible
                // feet follow the arc; a centre-pivot prefab never orbits its own root.
                var rise = Mathf.Clamp01(t / .3f);
                var drop = Mathf.Clamp01(Mathf.InverseLerp(.4f, .62f, t));
                var lift = knockUpHeight * (1 - (1 - rise) * (1 - rise)) * (1 - drop * drop);
                var travel = t < .3f ? .45f * rise : t < .4f ? Mathf.Lerp(.45f, .55f, (t - .3f) / .1f) : Mathf.Lerp(.55f, 1, drop);
                SetFootAnchoredPose(entry, homeFoot + entry.Away * (knockUpDistance * travel) + Vector3.up * lift,
                    12f * Mathf.Sin(t / .62f * Mathf.PI), false);
                return;
            }
            if (!entry.Fell)
            {
                entry.Fell = true;
                TriggerIfPresent(entry.Target, "KnockFall");
                PlayCue(SfxCue.KnockLandSlam);
            }
            if (!entry.Recovering && t >= .76f)
            {
                entry.Recovering = true;
                TriggerIfPresent(entry.Target, "GetUp");
            }
            var fall = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.62f, .72f, t));
            var stand = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.76f, .89f, t));
            // Stand where the actor landed before returning to formation, never drag a
            // prone body home or snap it back as soon as the damage window ends.
            var returnHome = Mathf.Clamp01(Mathf.InverseLerp(.89f, 1f, t));
            BeginReactionReturn(entry, returnHome > 0);
            SetFootAnchoredPose(entry, homeFoot + entry.Away * (knockUpDistance * (1 - returnHome)),
                90f * fall * (1 - stand), true);
        }

        private static void SetFootAnchoredPose(ReactionPose entry, Vector3 foot, float angle, bool grounded)
        {
            var delta = Quaternion.AngleAxis(angle, Vector3.Cross(Vector3.up, entry.Away));
            entry.Target.SetPositionAndRotation(foot - delta * entry.FootOffset, delta * entry.Rotation);
            if (grounded && TryGetFighterBounds(entry.Target, out var bounds))
                entry.Target.position += Vector3.up * (entry.GroundY - bounds.min.y);
        }

        private static void SetPronePose(ReactionPose entry, float angle, float amount)
        {
            var tilt = entry.Rotation * Quaternion.Euler(angle, 0, 0);
            var delta = tilt * Quaternion.Inverse(entry.Rotation);
            // Rotate about the visible body's center, then lower it to the ground. Its
            // horizontal center stays at the same place for a face-down trip or back fall.
            var center = entry.Position + entry.CenterOffset;
            center.y = Mathf.Lerp(center.y, entry.GroundY + entry.GroundCenterHeight, amount);
            entry.Target.SetPositionAndRotation(center - delta * entry.CenterOffset, tilt);
        }

        private static void RestoreReaction(ReactionPose entry)
        {
            RestoreReactionAnimatorSpeed(entry);
            if (entry.Target == null) return;
            entry.Target.SetPositionAndRotation(entry.Position, entry.Rotation);
            entry.Target.localScale = entry.Scale;
        }

        private void RestoreTargetReactions()
        {
            foreach (var entry in _reactionPoses.Values)
            {
                RestoreReaction(entry);
                if (entry.Target != null && entry.Kind != HitReaction.Hit) PlayReactionAnimation(entry.Target, "Idle");
            }
            _reactionPoses.Clear();
        }
    }
}
