using System;
using System.Linq;
using FightingAllstar.Adapters;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Run;
using FightingAllstar.Presentation.Navigation;
using FightingAllstar.Presentation.Route;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Combat
{
    public sealed partial class CoreBattleSceneController
    {
        private bool _battleRunResultApplied;
        private SummonSequenceView _rewardSequence;

        private bool TryPresentDungeonBattleResult()
        {
            if (_onlineMode || _battleLab || _trainingMode || LocalEncounterContext.IsPreview || _snapshot == null)
                return false;
            if (_rewardSequence != null || _battleRunResultApplied)
                return true;

            var store = new LocalRunStateStore();
            RunState activeRun = null;
            if (store.TryLoad(out var saved) && saved != null && saved.PendingBattleId == _snapshot.MatchId)
                activeRun = saved;
            else if (DungeonFlowContext.ActiveRun != null && DungeonFlowContext.ActiveRun.PendingBattleId == _snapshot.MatchId)
                activeRun = DungeonFlowContext.ActiveRun.Clone();

            if (activeRun == null) return false;

            var won = !_snapshot.IsDraw && _snapshot.Winner == TeamSide.Player;
            RunState nextRun = activeRun;

            if (!_battleRunResultApplied)
            {
                var results = RunBattleBridge.BuildRunResults(activeRun, _snapshot);
                var battleReceiptId = _snapshot.MatchId + ":result";
                if (!DungeonRunEngine.TryApplyBattleResult(activeRun, _snapshot.MatchId, battleReceiptId,
                    activeRun.Revision, activeRun.RunId + ":battle-result:" + battleReceiptId, won, results,
                    out nextRun, out var error))
                {
                    Debug.LogError("Could not apply battle result within Battle scene: " + error, this);
                    return false;
                }

                // Persist receipts before wallet writes so a crash safely retries unclaimed victories.
                store.Save(nextRun);
                DungeonFlowContext.BeginDungeonFlowForEncounter(
                    DungeonFlowContext.GetProfileForId(nextRun.ProfileId), nextRun, null);

                var inventory = PlayerInventoryService.Instance;
                if (inventory != null)
                {
                    try
                    {
                        foreach (var reward in nextRun.Rewards) inventory.GrantDungeonReward(reward);
                        if (nextRun.Status == RunStatus.Completed && !nextRun.RewardClaimed)
                        {
                            nextRun.RewardClaimed = true;
                            store.Save(nextRun);
                        }
                    }
                    catch (Exception exception)
                    {
                        Debug.LogException(exception, this);
                    }
                }

                _battleRunResultApplied = true;
                LocalEncounterContext.Clear();
            }

            if (won)
            {
                var victoryReceipt = nextRun.Rewards.FirstOrDefault(r =>
                    !r.CompletionBonus && !nextRun.PresentedRewardIds.Contains(r.Id));
                var root = battleDocument?.rootVisualElement;
                if (victoryReceipt != null && root != null &&
                    PlayerInventoryService.Instance?.Snapshot?.items?.ClaimedReceiptIds.Contains(victoryReceipt.Id) == true)
                {
                    PresentBattleVictoryRewardScreen(root, nextRun.RunId, victoryReceipt);
                    return true;
                }
            }

            // Defeat, draw, or victory fallback without an inventory-delivered receipt.
            if (_resultPanel != null)
            {
                ScreenMotion.ShowModal(_resultPanel);
                if (_resultTitle != null)
                    _resultTitle.text = _snapshot.IsDraw ? "DRAW" : won ? "YOU WIN" : "DEFEAT";
                var subtitle = _resultPanel.Q<Label>(className: "result-subtitle");
                if (subtitle != null)
                    subtitle.text = won ? "Stage cleared" :
                        "Stage not cleared. Defeated fighters are unavailable for this run.";
            }
            else
            {
                FinishBattle();
            }
            return true;
        }

        private void PresentBattleVictoryRewardScreen(VisualElement root, string runId, DungeonRewardReceipt receipt)
        {
            _rewardSequence?.Dispose();
            _rewardSequence = new SummonSequenceView(root);
            try
            {
                _rewardSequence.PlayItems(receipt, () =>
                {
                    _rewardSequence?.Dispose();
                    _rewardSequence = null;
                    AcknowledgeBattleReward(runId, receipt.Id);
                    ItemRewardView.CloseTooltip(root);
                    FinishBattle();
                }, victoryBanner: "YOU WIN", headerTitle: "REWARDS ACQUIRED", closeLabel: "TAP TO CONTINUE");
            }
            catch (Exception error)
            {
                _rewardSequence?.Dispose();
                _rewardSequence = null;
                Debug.LogException(error, this);
                if (_resultPanel != null)
                {
                    ScreenMotion.ShowModal(_resultPanel);
                    if (_resultTitle != null) _resultTitle.text = "YOU WIN";
                }
                else
                {
                    FinishBattle();
                }
            }
        }

        private void AcknowledgeBattleReward(string runId, string receiptId)
        {
            var store = new LocalRunStateStore();
            if (!store.TryLoad(out var current) || current == null || current.RunId != runId) return;
            if (!DungeonRunEngine.TryAcknowledgeReward(current, receiptId, current.Revision,
                current.RunId + ":battle-ui:reward-ack:" + current.Revision, out var acknowledged, out var error))
            {
                Debug.LogWarning("Could not acknowledge victory reward in Battle scene: " + error, this);
                return;
            }
            try
            {
                store.Save(acknowledged);
                DungeonFlowContext.BeginDungeonFlowForEncounter(
                    DungeonFlowContext.GetProfileForId(acknowledged.ProfileId), acknowledged, null);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
        }

        private void DisposeBattleRewardSequence()
        {
            _rewardSequence?.Dispose();
            _rewardSequence = null;
        }
    }
}
