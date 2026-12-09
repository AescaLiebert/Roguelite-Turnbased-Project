using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Meta.Rl;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Sensors;
using UnityEngine;

namespace FightingAllstar.Runtime.MlAgents
{
    /// <summary>
    /// Unity ML-Agents 4.2 Agent wrapping headless BattleRlEnvironment (186 observations, 92 masked discrete actions).
    /// When linked to a SelfPlayBattleArena, two agents share one battle so both sides train and get scored fairly.
    /// </summary>
    public sealed class BattleArenaMlAgent : Agent
    {
        [SerializeField] private MlAgentsTrainingCoordinator coordinator;
        [SerializeField] private SelfPlayBattleArena selfPlayArena;
        [SerializeField] private TeamSide controlledSide = TeamSide.Player;
        [Tooltip("Only used in single-agent mode (when selfPlayArena is null).")]
        [SerializeField] private bool useExpertOpponent = false;

        private BattleRlEnvironment _env;
        private string _activePlayerTeamKey;
        private string _activeOpponentTeamKey;

        public TeamSide ControlledSide => controlledSide;

        private IBattlePolicy OpponentPolicy => useExpertOpponent
            ? (IBattlePolicy)EnemyAiBattlePolicy.Instance
            : FastHeuristicBattlePolicy.Instance;

        public override void Initialize()
        {
            if (selfPlayArena == null)
                selfPlayArena = GetComponentInParent<SelfPlayBattleArena>();

            if (selfPlayArena == null)
            {
                _env = new BattleRlEnvironment();
                if (coordinator == null)
                    coordinator = FindFirstObjectByType<MlAgentsTrainingCoordinator>();
            }
        }

        public override void OnEpisodeBegin()
        {
            if (selfPlayArena != null)
            {
                selfPlayArena.NotifyAgentEpisodeBegin(this);
                return;
            }

            _env ??= new BattleRlEnvironment();
            if (coordinator == null)
                coordinator = FindFirstObjectByType<MlAgentsTrainingCoordinator>();
            if (coordinator == null)
            {
                Debug.LogError("[ML-Agents] BattleArenaMlAgent could not find MlAgentsTrainingCoordinator in the scene.", this);
                return;
            }

            var battle = coordinator.CreateEpisode(out _activePlayerTeamKey, out _activeOpponentTeamKey);
            _env.Reset(battle, controlledSide, selfPlayMode: false, OpponentPolicy);
            RequestDecision();
        }

        public override void CollectObservations(VectorSensor sensor)
        {
            var obs = selfPlayArena != null
                ? selfPlayArena.EncodeObservation(this)
                : (_env != null ? _env.EncodeObservation() : new float[BattleRlEnvironment.ObservationSize]);
            sensor.AddObservation(obs);
        }

        public override void WriteDiscreteActionMask(IDiscreteActionMask actionMask)
        {
            var mask = selfPlayArena != null
                ? selfPlayArena.GetActionMask(this)
                : _env?.GetActionMask();
            if (mask == null) return;
            for (var i = 0; i < mask.Length; i++)
                actionMask.SetActionEnabled(0, i, mask[i]);
        }

        public override void OnActionReceived(ActionBuffers actions)
        {
            var discreteAction = actions.DiscreteActions[0];
            if (selfPlayArena != null)
            {
                selfPlayArena.SubmitAction(this, discreteAction);
                return;
            }

            if (_env == null || _env.IsDone)
            {
                EndEpisode();
                return;
            }

            var step = _env.Step(discreteAction, OpponentPolicy);
            AddReward(step.Reward);

            if (step.Done)
            {
                coordinator?.RecordEpisodeOutcome(_activePlayerTeamKey, _activeOpponentTeamKey, _env.GetFinalMetrics());
                EndEpisode();
            }
            else
            {
                RequestDecision();
            }
        }

        public override void Heuristic(in ActionBuffers actionsOut)
        {
            var mask = selfPlayArena != null
                ? selfPlayArena.GetActionMask(this)
                : _env?.GetActionMask();
            var chosen = BattleRlEnvironment.PassActionIndex;
            if (mask != null)
            {
                for (var i = 0; i < mask.Length; i++)
                {
                    if (mask[i]) { chosen = i; break; }
                }
            }
            actionsOut.DiscreteActions.Array[0] = chosen;
        }
    }
}
