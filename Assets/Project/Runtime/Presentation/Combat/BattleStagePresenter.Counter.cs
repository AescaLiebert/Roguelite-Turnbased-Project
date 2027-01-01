using System.Collections;
using System.Collections.Generic;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using UnityEngine;

namespace FightingAllstar.Presentation.Combat
{
    public sealed partial class BattleStagePresenter
    {
        [Header("Counter Animation (starting values)")]
        [SerializeField, Min(.05f)] private float counterApproachDuration = .22f;
        [SerializeField, Min(.05f)] private float counterStrikeDuration = .32f;
        [SerializeField, Min(.05f)] private float counterRecoverDuration = .24f;
        [SerializeField, Min(0f)] private float counterLungeDistance = 1.15f;

        private sealed class CounterExecution
        {
            public string SourceId;
            public List<string> TargetIds = new List<string>();
            public readonly List<Transform> Targets = new List<Transform>();
            public bool IsTeamWide;
            public CounterAnimationDefinition Animation = new CounterAnimationDefinition();
            public AttackRange Range;
            public CardCategory Category;
            public int Hits;
            public int HitIndex;
            public Pose HomePose;
            public Vector3 HomeScale;
            public Vector3 Anchor;
            public Vector3 Direction;
            public Quaternion Facing;
        }

        private CounterExecution _counterExecution;
        public bool IsCounterActive => _counterExecution != null;

        /// <summary>
        /// Prepares a dedicated counter presentation without overriding into actor card execution
        /// or attack-camera tracking. Self counters keep the current camera looking at the defending
        /// side; team-wide counters (ally-protected or AoE) pull back to the team-wide rest camera.
        /// </summary>
        public IEnumerator BeginCounter(string sourceId, IReadOnlyList<string> targetIds, bool isTeamWide,
            CounterAnimationDefinition animation, AttackRange range, CardCategory category, int hits, TeamSide actingSide)
        {
            yield return RecoverCounter();
            if (!TryView(sourceId, out var source) || !source.gameObject.activeInHierarchy) yield break;
            SettleReactionForActor(source);
            SuspendDraftStanceForExecution(sourceId);

            if (isTeamWide && _camera != null)
            {
                _followAttackerCamera = false;
                MoveToShot(PlanningShot(actingSide), _arenaCenter, restCameraDuration);
                yield return WaitForCameraTransition();
            }

            var resolvedIds = targetIds != null && targetIds.Count > 0
                ? new List<string>(targetIds)
                : new List<string>();
            var resolvedTargets = ResolveViews(resolvedIds);
            var homePose = _poses.TryGetValue(sourceId, out var savedPose)
                ? savedPose : new Pose(source.position, source.rotation);
            var homeScale = _scales.TryGetValue(sourceId, out var savedScale)
                ? savedScale : source.localScale;
            var targetCenter = resolvedTargets.Count > 0
                ? SnapshotTargets(sourceId, resolvedIds, isTeamWide && resolvedIds.Count > 1, false).center
                : source.position + Facing(source) * 2f;
            var direction = GroundDirection(targetCenter - source.position, Facing(source));

            _counterExecution = new CounterExecution
            {
                SourceId = sourceId,
                TargetIds = resolvedIds,
                IsTeamWide = isTeamWide,
                Animation = animation?.Clone() ?? new CounterAnimationDefinition(),
                Range = range,
                Category = category,
                Hits = Mathf.Max(0, Mathf.Min(10, hits)),
                HitIndex = 0,
                HomePose = homePose,
                HomeScale = homeScale,
                Anchor = source.position,
                Direction = direction,
                Facing = Quaternion.LookRotation(direction)
            };
            _counterExecution.Targets.AddRange(resolvedTargets);
        }

        public IEnumerator PlayCounterAction()
        {
            if (_counterExecution == null || !TryView(_counterExecution.SourceId, out var source) || !source.gameObject.activeInHierarchy)
                yield break;

            var counter = _counterExecution;
            counter.Targets.Clear();
            counter.Targets.AddRange(ResolveViews(counter.TargetIds));
            var anim = counter.Animation ?? new CounterAnimationDefinition();
            var trigger = string.IsNullOrWhiteSpace(anim.TriggerName) ? "Counter" : anim.TriggerName;
            var dealsDamage = counter.Hits > 0;
            var stepIn = dealsDamage && counter.Range == AttackRange.Close && anim.StepIn &&
                anim.Style != CounterAnimationStyle.EnergyBurst && counter.Targets.Count > 0;

            var end = source.position;
            if (stepIn)
            {
                var separation = FighterRadius(source) + .55f;
                foreach (var target in counter.Targets)
                    separation = Mathf.Max(separation, FighterRadius(source) + FighterRadius(target) + .45f);
                var travel = float.MaxValue;
                foreach (var target in counter.Targets)
                    travel = Mathf.Min(travel, Vector3.Dot(TargetHomePosition(target) - source.position, counter.Direction) - separation);
                if (travel < float.MaxValue)
                    end += counter.Direction * Mathf.Max(0f, travel);
            }

            var startPos = source.position;
            var startRot = source.rotation;
            var speed = AttackAnimationSpeed;
            if (Vector3.Distance(startPos, end) > .01f)
            {
                PlayCounterAnimator(source, trigger);
                yield return Tween(counterApproachDuration / speed, t =>
                {
                    if (source == null) return;
                    source.position = Vector3.Lerp(startPos, end, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * .12f);
                    source.rotation = Quaternion.Slerp(startRot, counter.Facing, t);
                });
            }
            else
            {
                source.rotation = counter.Facing;
            }
            counter.Anchor = source.position;

            if (dealsDamage)
            {
                yield return CounterHit(1);
            }
            else
            {
                PlayCounterAnimator(source, trigger);
                PlayCue(SfxCue.CounterActivate);
                Pulse(counter.SourceId, new Color(1f, .78f, .28f));
                var scale = source.localScale;
                yield return Tween(counterStrikeDuration / speed, t =>
                {
                    if (source == null) return;
                    var pulse = Mathf.Sin(t * Mathf.PI);
                    source.localScale = scale * (1f + .06f * pulse);
                    source.position = counter.Anchor + counter.Direction * (.22f * pulse);
                });
                if (source != null)
                {
                    source.localScale = scale;
                    source.position = counter.Anchor;
                }
            }
        }

        public IEnumerator CounterHit(int index, IReadOnlyList<string> remainingTargets = null)
        {
            if (_counterExecution == null || index <= _counterExecution.HitIndex ||
                !TryView(_counterExecution.SourceId, out var source) || !source.gameObject.activeInHierarchy)
                yield break;

            var counter = _counterExecution;
            if (remainingTargets != null)
            {
                counter.Targets.Clear();
                counter.Targets.AddRange(ResolveViews(remainingTargets));
            }
            counter.HitIndex = index;

            var anim = counter.Animation ?? new CounterAnimationDefinition();
            var trigger = string.IsNullOrWhiteSpace(anim.TriggerName) ? "Counter" : anim.TriggerName;
            var style = anim.Style;
            var ranged = counter.Range == AttackRange.Long || style == CounterAnimationStyle.EnergyBurst;
            var hitCount = Mathf.Max(1, counter.Hits);
            var speed = AttackAnimationSpeed;
            var duration = (hitCount == 1 ? counterStrikeDuration : Mathf.Clamp(.6f / hitCount, .12f, counterStrikeDuration)) / speed;
            var side = Vector3.Cross(Vector3.up, counter.Direction);
            var sign = index % 2 == 1 ? 1f : -1f;

            PlayCounterAnimator(source, trigger);
            PlayCue(SfxCue.CounterSwing);

            var begin = source.position;
            var beginRot = source.rotation;
            var baseScale = counter.HomeScale;
            var lunge = ranged ? .24f : Mathf.Min(counterLungeDistance, .45f);

            yield return Tween(duration, t =>
            {
                if (source == null) return;
                var arc = Mathf.Sin(t * Mathf.PI);
                var snap = Mathf.Sin(Mathf.Clamp01(t * 1.4f) * Mathf.PI);
                switch (style)
                {
                    case CounterAnimationStyle.Slash:
                        source.position = Vector3.Lerp(begin, counter.Anchor, t) + counter.Direction * (lunge * arc) + side * (sign * .22f * arc);
                        source.rotation = Quaternion.Slerp(beginRot, counter.Facing, t) * Quaternion.Euler(-10f * arc, sign * 42f * arc, sign * 10f * arc);
                        break;
                    case CounterAnimationStyle.Thrust:
                        source.position = Vector3.Lerp(begin, counter.Anchor, t) + counter.Direction * (lunge * 1.45f * snap);
                        source.rotation = Quaternion.Slerp(beginRot, counter.Facing, t) * Quaternion.Euler(14f * snap, 0f, 0f);
                        break;
                    case CounterAnimationStyle.HeavyBlow:
                        source.position = Vector3.Lerp(begin, counter.Anchor, t) + counter.Direction * (lunge * arc) + Vector3.up * (.55f * arc);
                        source.rotation = Quaternion.Slerp(beginRot, counter.Facing, t) * Quaternion.Euler(-22f * arc, 0f, 0f);
                        break;
                    case CounterAnimationStyle.EnergyBurst:
                        source.position = counter.Anchor + counter.Direction * (.16f * arc);
                        source.localScale = baseScale * (1f + .08f * arc);
                        source.rotation = counter.Facing * Quaternion.Euler(-8f * arc, 0f, 0f);
                        break;
                    default: // QuickStrike
                        source.position = Vector3.Lerp(begin, counter.Anchor, t) + counter.Direction * (lunge * snap) + Vector3.up * (.12f * arc);
                        source.rotation = Quaternion.Slerp(beginRot, counter.Facing, t) * Quaternion.Euler(-14f * snap, sign * 16f * arc, 0f);
                        break;
                }
            });

            if (source != null)
            {
                source.SetPositionAndRotation(counter.Anchor, counter.Facing);
                source.localScale = baseScale;
            }

            var color = style == CounterAnimationStyle.EnergyBurst
                ? new Color(.35f, .88f, 1f)
                : style == CounterAnimationStyle.HeavyBlow
                    ? new Color(1f, .45f, .18f)
                    : new Color(1f, .82f, .24f);

            if (ranged)
            {
                var projectiles = new List<(LineRenderer line, Vector3 from, Vector3 to)>();
                foreach (var target in counter.Targets)
                {
                    if (target == null || !target.gameObject.activeInHierarchy) continue;
                    var from = FighterBounds(source).center + side * (sign * .25f);
                    var to = FighterBounds(target).center;
                    projectiles.Add((CreateStrikeLine(color, style == CounterAnimationStyle.EnergyBurst ? .15f : .1f), from, to));
                }
                var projectileDuration = (hitCount == 1 ? .18f : Mathf.Clamp(.36f / hitCount, .08f, .18f)) / speed;
                yield return Tween(projectileDuration, t =>
                {
                    foreach (var bolt in projectiles)
                    {
                        var head = Vector3.Lerp(bolt.from, bolt.to, t);
                        var tail = Vector3.Lerp(bolt.from, bolt.to, Mathf.Max(0f, t - .22f));
                        bolt.line.SetPosition(0, tail);
                        bolt.line.SetPosition(1, head);
                    }
                }, false);
                foreach (var bolt in projectiles)
                    if (bolt.line != null) Destroy(bolt.line.gameObject);
            }

            foreach (var target in counter.Targets)
            {
                if (target == null || !target.gameObject.activeInHierarchy) continue;
                var center = FighterBounds(target).center;
                if (style == CounterAnimationStyle.HeavyBlow || style == CounterAnimationStyle.EnergyBurst)
                {
                    var burst = CreateEnergy(target.position, color, false, FighterRadius(target) + .4f);
                    TrackStrike(burst);
                }
                var slash = CreateStrikeLine(color, style == CounterAnimationStyle.HeavyBlow ? .12f : .08f);
                var radius = FighterRadius(target) + .35f;
                var screenRight = _camera != null ? _camera.transform.right : side;
                var diagonal = style == CounterAnimationStyle.Thrust
                    ? counter.Direction
                    : style == CounterAnimationStyle.HeavyBlow
                        ? Vector3.up
                        : (screenRight * sign + Vector3.up * .6f).normalized;
                if (_camera != null)
                    center += (_camera.transform.position - center).normalized * (FighterRadius(target) + .12f);
                slash.SetPosition(0, center - diagonal * radius);
                slash.SetPosition(1, center + diagonal * radius);
            }
        }

        public IEnumerator RecoverCounter()
        {
            if (_counterExecution == null) yield break;
            var counter = _counterExecution;
            ReleaseHeldTargetReactions();
            if (TryView(counter.SourceId, out var source) && source.gameObject.activeInHierarchy && !_lethalDeadTransforms.Contains(source))
            {
                var startPos = source.position;
                var startRot = source.rotation;
                var startScale = source.localScale;
                if (Vector3.Distance(startPos, counter.HomePose.position) > .005f ||
                    Quaternion.Angle(startRot, counter.HomePose.rotation) > .5f)
                {
                    yield return Tween(counterRecoverDuration / AttackAnimationSpeed, t =>
                    {
                        if (source == null) return;
                        source.SetPositionAndRotation(
                            Vector3.Lerp(startPos, counter.HomePose.position, t),
                            Quaternion.Slerp(startRot, counter.HomePose.rotation, t));
                        source.localScale = Vector3.Lerp(startScale, counter.HomeScale, t);
                    });
                }
                if (source != null)
                {
                    source.SetPositionAndRotation(counter.HomePose.position, counter.HomePose.rotation);
                    source.localScale = counter.HomeScale;
                    PlayReactionAnimation(source, "Idle");
                }
            }
            if (_counterExecution == counter) _counterExecution = null;
        }

        private void RestoreCounterImmediate()
        {
            if (_counterExecution == null) return;
            var counter = _counterExecution;
            _counterExecution = null;
            if (TryView(counter.SourceId, out var source) && source.gameObject.activeSelf)
            {
                source.SetPositionAndRotation(counter.HomePose.position, counter.HomePose.rotation);
                source.localScale = counter.HomeScale;
                PlayReactionAnimation(source, "Idle");
            }
        }

        private static void PlayCounterAnimator(Transform source, string triggerName)
        {
            if (source == null || string.IsNullOrWhiteSpace(triggerName)) return;
            var animator = source.GetComponentInChildren<Animator>();
            if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null) return;
            foreach (var parameter in animator.parameters)
                if (parameter.type == AnimatorControllerParameterType.Trigger && parameter.name == triggerName)
                { animator.SetTrigger(triggerName); return; }
            var hash = Animator.StringToHash(triggerName);
            if (animator.HasState(0, hash)) { animator.CrossFade(hash, .06f, 0, 0f); return; }
            foreach (var clip in animator.runtimeAnimatorController.animationClips)
                if (clip.name.EndsWith("_" + triggerName, System.StringComparison.OrdinalIgnoreCase) &&
                    animator.HasState(0, Animator.StringToHash(clip.name)))
                { animator.CrossFade(clip.name, .06f, 0, 0f); return; }
        }
    }
}
