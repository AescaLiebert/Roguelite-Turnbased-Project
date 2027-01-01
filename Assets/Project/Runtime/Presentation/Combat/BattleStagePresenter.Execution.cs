using System.Collections;
using System.Collections.Generic;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using UnityEngine;

namespace FightingAllstar.Presentation.Combat
{
    public sealed partial class BattleStagePresenter
    {
        private sealed class CardExecution
        {
            public string SourceId;
            public ActorCardPresentation Actor;
            public int Rank;
            public bool Ultimate;
            public bool Area;
            public bool SelfTarget;
            public float ActorHeight;
            public float ActorRadius;
            public float ActorGroundOffset;
            public CardCategory Category;
            public bool Portrait;
            public bool CameraPrepared;
            public Bounds TargetBounds;
            public Vector3 Direction;
            public CameraShot WindUpShot;
            public CameraShot SupportShot;
            public readonly Dictionary<Transform, Quaternion> TargetRotations = new Dictionary<Transform, Quaternion>();
            public bool Support => Category == CardCategory.Buff || Category == CardCategory.Recovery;
        }

        public const float DefaultAttackSpeed = 1.10f;
        public const float DefaultUltimateSpeed = 1.35f;
        [Header("Animation Speed (starting values)")]
        [SerializeField, Range(.5f, 3f)] private float attackAnimationSpeed = DefaultAttackSpeed;
        [SerializeField, Range(.5f, 3f)] private float ultimateAnimationSpeed = DefaultUltimateSpeed;
        public float AttackAnimationSpeed => Mathf.Max(.1f, attackAnimationSpeed);
        public float UltimateAnimationSpeed => Mathf.Max(.1f, ultimateAnimationSpeed);
        private float ExecutionSpeedScale => _execution == null ? 1f :
            _execution.Ultimate ? UltimateAnimationSpeed :
            IsAcceleratedAttack(_execution) ? AttackAnimationSpeed : 1f;
        private static bool IsAcceleratedAttack(CardExecution execution) =>
            execution != null &&
            execution.Category != CardCategory.Buff &&
            execution.Category != CardCategory.Recovery &&
            execution.Category != CardCategory.Stance;

        private CardExecution _execution;
        private bool _cutFromSupport;
        private readonly Dictionary<string, TeamSide> _teams = new Dictionary<string, TeamSide>();
        private readonly HashSet<string> _formationMembers = new HashSet<string>();
        private readonly Dictionary<string, Bounds> _formationBounds = new Dictionary<string, Bounds>();
        public ActorCardPhase ExecutionPhase => _execution?.Actor.Phase ?? ActorCardPhase.Rest;

        private void RememberFormation(string id, Transform view)
        {
            if (!view.gameObject.activeInHierarchy) return;
            _formationMembers.Add(id);
            _formationBounds[id] = FighterBounds(view);
        }

        private bool SameTeam(string a, string b)
        {
            if (_teams.TryGetValue(a, out var first) && _teams.TryGetValue(b, out var second)) return first == second;
            // Standalone previews have no BattleState. Infer rows from remembered positions
            // and the arena axis, never from a fighter's current movement or rotation.
            if (!_poses.TryGetValue(a, out var pa) || !_poses.TryGetValue(b, out var pb)) return a == b;
            var axis = _planningRotation * Vector3.forward;
            axis.y = 0;
            return Vector3.Dot(pa.position - _arenaCenter, axis) * Vector3.Dot(pb.position - _arenaCenter, axis) >= 0;
        }

        private Bounds SnapshotTargets(string sourceId, IReadOnlyList<string> targetIds, bool wholeTeam, bool support)
        {
            var selected = ResolveViews(targetIds);
            TryView(sourceId, out var source);
            Bounds HomeBoundsFor(string id, Transform view) =>
                !string.IsNullOrEmpty(id) && _reactionPoses.ContainsKey(view) && _formationBounds.TryGetValue(id, out var home)
                    ? home : FighterBounds(view);
            var firstId = targetIds != null && targetIds.Count > 0 ? targetIds[0] : sourceId;
            var bounds = selected.Count > 0 ? HomeBoundsFor(firstId, selected[0]) : FighterBounds(source);
            if (wholeTeam || support)
            {
                var teamId = support ? sourceId : targetIds != null && targetIds.Count > 0 ? targetIds[0] : sourceId;
                var found = false;
                foreach (var id in _formationMembers)
                {
                    if (!SameTeam(teamId, id) || !_formationBounds.TryGetValue(id, out var formation)) continue;
                    // Keep vacant/dead formation slots in AoE framing. Reserves only become
                    // members when RememberPose is called after they enter the battlefield.
                    if (!found) { bounds = formation; found = true; } else bounds.Encapsulate(formation);
                }
                return bounds;
            }
            for (var i = 1; i < selected.Count; i++)
            {
                var id = targetIds != null && i < targetIds.Count ? targetIds[i] : null;
                bounds.Encapsulate(HomeBoundsFor(id, selected[i]));
            }
            return bounds;
        }

        private Bounds SnapshotOpposingFormation(string sourceId)
        {
            foreach (var id in _formationMembers)
                if (!SameTeam(sourceId, id))
                    return SnapshotTargets(sourceId, new[] { id }, true, false);
            // Standalone self-cast previews can contain only the actor.
            return SnapshotTargets(sourceId, new[] { sourceId }, false, false);
        }

        public IEnumerator BeginExecution(string sourceId, string targetId, int rank, bool ultimate,
            CardCategory category = CardCategory.Attack, IReadOnlyList<string> targetIds = null, bool area = false, bool? selfTarget = null,
            bool prepareBeforeAction = false)
        {
            yield return RecoverAttacker();
            EndExecutionContext();
            if (!TryView(sourceId, out var source) || !source.gameObject.activeInHierarchy) yield break;
            SettleReactionForActor(source);
            SuspendDraftStanceForExecution(sourceId);
            var actor = source.GetComponent<ActorCardPresentation>() ?? source.gameObject.AddComponent<ActorCardPresentation>();
            _execution = new CardExecution { SourceId = sourceId, Actor = actor, Rank = Mathf.Clamp(rank, 1, 3),
                Ultimate = ultimate, Category = category, Area = area,
                SelfTarget = selfTarget ?? (targetIds != null && targetIds.Count > 0
                    ? targetIds.Count == 1 && targetIds[0] == sourceId : targetId == sourceId) };
            var actorBounds = FighterBounds(source);
            _execution.ActorHeight = actorBounds.size.y;
            _execution.ActorRadius = FighterRadius(source);
            _execution.ActorGroundOffset = actorBounds.min.y - source.position.y;
            var preparedTargets = targetIds ?? new[] { targetId };
            var singleTargetUltimate = prepareBeforeAction && ultimate && !area && !_execution.SelfTarget;
            var actionBounds = SnapshotTargets(sourceId, preparedTargets, area,
                _execution.Support && !_execution.SelfTarget);
            _execution.TargetBounds = singleTargetUltimate && _execution.Support
                ? SnapshotTargets(sourceId, preparedTargets, false, false) : actionBounds;
            if (_execution.Support && _execution.SelfTarget)
                _execution.TargetBounds = SnapshotOpposingFormation(sourceId);
            _execution.Direction = _execution.SelfTarget || _execution.Support && !singleTargetUltimate ? Facing(source) :
                GroundDirection(_execution.TargetBounds.center - source.position, Facing(source));
            _attacker = sourceId;
            _animationTiming = null;
            _templateHits = _templateHit = 0;
            _templateTargets.Clear();
            actor.PhaseChanged += OnActorPhaseChanged;
            actor.SetPlaybackSpeed(ExecutionSpeedScale);

            if (!_execution.SelfTarget && (!_execution.Support || singleTargetUltimate))
                source.rotation = Quaternion.LookRotation(_execution.Direction);
            if (!_execution.Support && !_execution.SelfTarget)
            {
                foreach (var target in ResolveViews(preparedTargets))
                {
                    if (target == source) continue;
                    if (_reactionPoses.TryGetValue(target, out var activeReaction))
                    {
                        _execution.TargetRotations[target] = activeReaction.Rotation;
                    }
                    else
                    {
                        _execution.TargetRotations[target] = target.rotation;
                        target.rotation = Quaternion.LookRotation(GroundDirection(source.position - target.position, -_execution.Direction));
                    }
                }
            }
            _attackRoll = 0;
            _execution.WindUpShot = AttackShot(source, _execution.Direction);
            _execution.Portrait = (_execution.Rank >= 2 || ultimate) &&
                (!_execution.Support || _execution.SelfTarget || _execution.Rank == 2);
            if (_execution.Support)
            {
                _execution.SupportShot = _execution.SelfTarget
                    ? _execution.Portrait && _execution.Rank != 2 ? PortraitShot(source, _execution.Rank >= 3 || ultimate) : _execution.WindUpShot
                    : FrameBounds(actionBounds, -Facing(source) + Vector3.up * .45f, 48f, 0f, 1.4f);
            }

            if (prepareBeforeAction)
            {
                _execution.CameraPrepared = true;
                if (ultimate)
                {
                    yield return PrepareUltimateCamera(source);
                    yield break;
                }
                // Use the existing rear-camera travel for Rank 1 attacks. The other
                // preparations already use cuts, so they need no extra camera travel.
                if (_execution.Portrait || _execution.Support || _cutFromSupport)
                    CutToShot(_execution.WindUpShot);
                else
                    MoveToShot(_execution.WindUpShot, source.position, windUpCameraDuration / ExecutionSpeedScale);
                yield return WaitForCameraTransition();
                yield break;
            }
            yield return PlayWindUp();
        }

        internal IEnumerator PlayWindUp()
        {
            if (_execution == null || !TryView(_execution.SourceId, out var source)) yield break;
            var actor = _execution.Actor;
            var sourceId = _execution.SourceId;
            var rank = _execution.Rank;
            var ultimate = _execution.Ultimate;

            // Rank 1 support uses an immediate camera cut and skips actor anticipation.
            if (_execution.Support && _execution.Rank == 1 && !ultimate)
            {
                _cutFromSupport = true;
                if (!_execution.CameraPrepared) CutToShot(_execution.WindUpShot);
                yield break;
            }
            var cameraPrepared = _execution.CameraPrepared;
            var authored = actor.Enter(ActorCardPhase.WindUp);
            if (!cameraPrepared) yield return WaitForCameraTransition();
            if (!authored) TriggerIfPresent(source, ultimate ? "Ultimate" : "Charge");
            if (_execution.Portrait) Pulse(sourceId, ultimate ? new Color(1f, .55f, .08f) : new Color(.6f, .8f, 1f));
            var scale = source.localScale;
            var rotation = source.rotation;
            // Starting feedback timings: retain the ranked anticipation already used by the
            // project; short Rank 1 preparation can be tuned using ActorDrivenExecution.md.
            var windUpSpeed = ExecutionSpeedScale;
            yield return Tween((ultimate ? .8f : rank >= 3 ? .85f : rank >= 2 ? .65f : .18f) / windUpSpeed, t =>
            {
                if (authored) return;
                var pulse = Mathf.Sin(t * Mathf.PI);
                source.localScale = Vector3.Scale(scale, new Vector3(1 + .035f * pulse, 1 - .05f * pulse, 1));
                source.rotation = rotation * Quaternion.Euler(-7 * pulse, 0, 0);
            });
            source.localScale = scale;
            source.rotation = rotation;
            if (authored) yield return actor.WaitForAnimationEnd();
            if (ultimate)
            {
                yield return UltimateReveal(source);
            }
        }

        private void OnActorPhaseChanged(ActorCardPhase phase)
        {
            if (_execution?.CameraPrepared == true && (phase == ActorCardPhase.WindUp || phase == ActorCardPhase.Action))
            {
                var execution = _execution;
                execution.CameraPrepared = false;
                // Let the prepared shot show the effects on the frame the animation starts.
                // Only the next camera shot is deferred.
                StartCoroutine(ShowNextActorShot(execution, phase));
                return;
            }
            ApplyActorPhaseCamera(phase);
        }

        private IEnumerator ShowNextActorShot(CardExecution execution, ActorCardPhase phase)
        {
            yield return null;
            if (_execution == execution && execution.Actor.Phase == phase) ApplyActorPhaseCamera(phase);
        }

        private void ApplyActorPhaseCamera(ActorCardPhase phase)
        {
            if (_execution == null || !TryView(_execution.SourceId, out var source)) return;
            if (_execution.Support)
            {
                _attackRoll = 0;
                _cutFromSupport = true;
                if (phase == ActorCardPhase.WindUp && _execution.Portrait)
                    CutToShot(PortraitShot(source, _execution.Rank >= 3 || _execution.Ultimate));
                else if (phase == ActorCardPhase.WindUp || phase == ActorCardPhase.Action)
                    CutToShot(_execution.SupportShot);
                else if (phase == ActorCardPhase.Recovery && _execution.SelfTarget)
                    CutToShot(_execution.WindUpShot);
                // Rank 2 cuts from face WindUp to its Rank 1 shot at Action entry.
                // Rank 3 self support retains its face until Action finishes; team
                // support holds the Action team shot through Recovery.
                return;
            }
            if (phase == ActorCardPhase.WindUp)
            {
                _followAttackerCamera = false;
                if (_execution.Portrait)
                    CutToShot(PortraitShot(source, _execution.Rank >= 3 || _execution.Ultimate));
                else if (_cutFromSupport) CutToShot(_execution.WindUpShot);
                else MoveToShot(_execution.WindUpShot, source.position, windUpCameraDuration / ExecutionSpeedScale);
                _cutFromSupport = false;
            }
            else if (phase == ActorCardPhase.Action)
            {
                if (_execution.Portrait) CutToShot(_execution.WindUpShot);
                _followAttackerCamera = true;
                MoveToShot(AttackShot(source, _execution.Direction), source.position, attackCameraDuration / ExecutionSpeedScale);
            }
            else if (phase == ActorCardPhase.Recovery)
            { CancelCameraTransition(); _followAttackerCamera = false; }
        }

        private void CutToShot(CameraShot shot)
        {
            CancelCameraTransition();
            _followAttackerCamera = false;
            ApplyShot(shot);
        }

        private void ApplyShot(CameraShot shot)
        {
            if (_camera == null) return;
            _camera.transform.SetPositionAndRotation(shot.position, shot.rotation);
            _camera.fieldOfView = shot.fov;
        }

        private IEnumerator EnterAction(string sourceId, IReadOnlyList<string> targetIds, CardCategory category, bool area, string trigger,
            bool useAnimationTiming = false, HitReaction reaction = HitReaction.Hit)
        {
            // Public preview/legacy callers can still enter an action directly.
            if (_execution == null || _execution.SourceId != sourceId)
                yield return BeginExecution(sourceId, targetIds != null && targetIds.Count > 0 ? targetIds[0] : sourceId,
                    1, false, category, targetIds, area);
            if (_execution == null) yield break;
            // Legacy four-argument BeginExecution cannot know skill type/scope until action.
            // Production playback supplies both at entry, before any anticipation shot.
            if (_execution.Category != category || _execution.Area != area)
            {
                _execution.Category = category;
                _execution.Area = area;
                _execution.TargetBounds = SnapshotTargets(sourceId, targetIds, area, _execution.Support && !_execution.SelfTarget);
                if (_execution.Support && _execution.SelfTarget)
                    _execution.TargetBounds = SnapshotOpposingFormation(sourceId);
                if (TryView(sourceId, out var source))
                {
                    _execution.Direction = _execution.Support ? Facing(source) :
                        GroundDirection(_execution.TargetBounds.center - source.position, Facing(source));
                    _execution.WindUpShot = AttackShot(source, _execution.Direction);
                    if (_execution.Support)
                    {
                        _execution.Portrait = (_execution.Rank >= 2 || _execution.Ultimate) &&
                            (_execution.SelfTarget || _execution.Rank == 2);
                        _execution.SupportShot = _execution.SelfTarget
                            ? _execution.Portrait && _execution.Rank != 2 ? PortraitShot(source, _execution.Rank >= 3 || _execution.Ultimate) : _execution.WindUpShot
                            : FrameBounds(_execution.TargetBounds, -Facing(source) + Vector3.up * .45f, 48f, 0f, 1.4f);
                    }
                }
            }
            if (useAnimationTiming && TryView(sourceId, out var actionSource)) PrepareAnimationTiming(actionSource);
            _execution.Actor.SetPlaybackSpeed(ExecutionSpeedScale);
            if (!_execution.Support)
            {
                SnapshotReactionPath(sourceId, targetIds, reaction);
                _attackRoll = !_execution.SelfTarget && (_execution.Rank >= 3 || _execution.Ultimate) ? -7f : 0f;
            }
            _execution.Actor.Enter(ActorCardPhase.Action, trigger);
            // Camera travel overlaps the actor's approach/cast, rather than adding an
            // extra action pause. Impact synchronization still waits for the shot to settle.
        }

        public IEnumerator CompleteExecution(bool hasQueuedAction, TeamSide side)
        {
            yield return RecoverAttacker();
            if (!hasQueuedAction) yield return ReturnToPlanning(side);
        }

        private void EndExecutionContext()
        {
            _followAttackerCamera = false;
            if (_execution == null) return;
            if (_execution.Actor != null)
            {
                _execution.Actor.PhaseChanged -= OnActorPhaseChanged;
                _execution.Actor.ResetPlaybackSpeed();
                _execution.Actor.Enter(ActorCardPhase.Rest);
            }
            foreach (var target in _execution.TargetRotations)
            {
                if (target.Key == null || !target.Key.gameObject.activeInHierarchy || _lethalDeadTransforms.Contains(target.Key)) continue;
                if (_reactionPoses.TryGetValue(target.Key, out var activeReaction))
                    activeReaction.Rotation = target.Value;
                else
                    target.Key.rotation = target.Value;
            }
            _execution = null;
        }
    }
}
