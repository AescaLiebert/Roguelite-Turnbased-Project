using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Meta.Rl;
using UnityEngine;

namespace FightingAllstar.Runtime.MlAgents
{
    /// <summary>
    /// Hosts one symmetric self-play battle shared by two BattleArenaMlAgent instances (Player & Opponent).
    /// Both agents use the exact same live PPO policy, both receive win/loss/dense rewards,
    /// and both teams are fairly scored in MlAgentsTrainingCoordinator with zero heuristic overhead.
    /// </summary>
    public sealed class SelfPlayBattleArena : MonoBehaviour
    {
        [SerializeField] private MlAgentsTrainingCoordinator coordinator;
        [SerializeField] private BattleArenaMlAgent playerAgent;
        [SerializeField] private BattleArenaMlAgent opponentAgent;

        private BattleRlEnvironment _env;
        private string _playerTeamKey;
        private string _opponentTeamKey;
        private bool _playerReady;
        private bool _opponentReady;
        private bool _episodeActive;

        public void Configure(MlAgentsTrainingCoordinator owner, BattleArenaMlAgent player, BattleArenaMlAgent opponent)
        {
            coordinator = owner;
            playerAgent = player;
            opponentAgent = opponent;
        }

        public void NotifyAgentEpisodeBegin(BattleArenaMlAgent agent)
        {
            if (agent == null) return;
            if (coordinator == null)
                coordinator = FindFirstObjectByType<MlAgentsTrainingCoordinator>();
            if (coordinator == null)
            {
                Debug.LogError("[ML-Agents] SelfPlayBattleArena could not find MlAgentsTrainingCoordinator in the scene.", this);
                return;
            }

            if (agent == playerAgent) _playerReady = true;
            else if (agent == opponentAgent) _opponentReady = true;

            if (_playerReady && _opponentReady && !_episodeActive)
            {
                StartSharedEpisode();
            }
        }

        public float[] EncodeObservation(BattleArenaMlAgent agent)
        {
            if (_env == null || !_episodeActive)
                return new float[BattleRlEnvironment.ObservationSize];
            return _env.EncodeObservation();
        }

        public bool[] GetActionMask(BattleArenaMlAgent agent)
        {
            if (_env == null || !_episodeActive)
            {
                var fallback = new bool[BattleRlEnvironment.FlatActionCount];
                fallback[BattleRlEnvironment.PassActionIndex] = true;
                return fallback;
            }
            return _env.GetActionMask();
        }

        public void SubmitAction(BattleArenaMlAgent sender, int discreteAction)
        {
            if (!_episodeActive || _env == null || sender == null)
                return;

            if (_env.IsDone)
            {
                FinishEpisode(null, isDraw: true, sender, 0f);
                return;
            }

            if (sender.ControlledSide != _env.ActingSide)
            {
                // Safety handoff if an out-of-turn decision ever arrives
                ActiveAgent()?.RequestDecision();
                return;
            }

            var step = _env.Step(discreteAction);
            if (step.Done)
            {
                FinishEpisode(step.Winner, step.IsDraw, sender, step.Reward);
            }
            else
            {
                if (step.Reward != 0f) sender.AddReward(step.Reward);
                ActiveAgent()?.RequestDecision();
            }
        }

        private void StartSharedEpisode()
        {
            _env ??= new BattleRlEnvironment();
            var battle = coordinator.CreateEpisode(out _playerTeamKey, out _opponentTeamKey);
            _env.Reset(battle, TeamSide.Player, selfPlayMode: true);
            _episodeActive = true;
            _playerReady = false;
            _opponentReady = false;

            ActiveAgent()?.RequestDecision();
        }

        private void FinishEpisode(TeamSide? winner, bool isDraw, BattleArenaMlAgent actingAgent, float actingStepReward)
        {
            _episodeActive = false;
            var otherAgent = actingAgent == playerAgent ? opponentAgent : playerAgent;

            if (actingAgent != null)
                actingAgent.AddReward(actingStepReward);

            if (otherAgent != null)
            {
                var otherTerminal = isDraw || !winner.HasValue
                    ? BattleRlRewardConfig.Default.DrawReward
                    : winner.Value == otherAgent.ControlledSide
                        ? BattleRlRewardConfig.Default.WinReward
                        : BattleRlRewardConfig.Default.LossReward;
                otherAgent.AddReward(otherTerminal);
            }

            var metrics = _env != null
                ? _env.GetFinalMetrics()
                : new BattleEpisodeMetrics(winner, isDraw, 0, 0, 0, false, false);
            coordinator?.RecordEpisodeOutcome(_playerTeamKey, _opponentTeamKey, metrics);

            playerAgent?.EndEpisode();
            opponentAgent?.EndEpisode();
        }

        private BattleArenaMlAgent ActiveAgent()
        {
            if (_env == null) return playerAgent;
            return _env.ActingSide == TeamSide.Player ? playerAgent : opponentAgent;
        }
    }
}
