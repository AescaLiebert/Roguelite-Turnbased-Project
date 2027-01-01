using System;
using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    [Serializable]
    public sealed class PendingReactionBarrier
    {
        public string RootActionId, SourceId;
        public int EventStart;
        public long ParentEventId;
        public ElementalReactionDefinition Reaction;
        public List<string> Targets = new List<string>();
        public List<string> SourceInstanceIds = new List<string>();
        public List<string> ConsumedInstanceIds = new List<string>();
        public string Receipt => EventStart + ":" + RootActionId + ":" + SourceId + ":" + Reaction?.AfterActionBarrier?.Id;
        public PendingReactionBarrier Clone()
        {
            var copy = (PendingReactionBarrier)MemberwiseClone();
            copy.Reaction = Reaction?.Clone(); copy.Targets = new List<string>(Targets);
            copy.SourceInstanceIds = new List<string>(SourceInstanceIds);
            copy.ConsumedInstanceIds = new List<string>(ConsumedInstanceIds);
            return copy;
        }
    }

    public static partial class BattleEngine
    {
        private static void ResolveCompletedActionOutputs(BattleState state, string rootActionId, bool includeCastAbility = true)
        {
            using (CharacterPassiveRuntime.BeginRootResolution(state, rootActionId))
            {
                do
                {
                    CharacterPassiveRuntime.ResolveAfterActionDamageReactions(state, rootActionId);
                    ResolvePendingPassiveEffects(state, rootActionId, includeCastAbility);
                }
                while (state.PendingAfterActionDamageFacts.Exists(f => f.RootActionId == rootActionId) ||
                    state.PendingPassiveEffects.Exists(e => e.RootActionId == rootActionId &&
                        (includeCastAbility || e.Operation?.Kind != CardEffectOperationKind.CastAbility)));
                ResolveActionReactionBarriers(state, rootActionId);
                FlushCompletedElementalPassives(state, rootActionId);
                FinalizeAllPendingDefeats(state, null, null, rootActionId);
            }
        }

        private static int ReactionActionStart(BattleState state, string root)
        {
            var firstDamage = state.Events.Count;
            for (var i = state.Events.Count - 1; i >= 0; i--)
            {
                var item = state.Events[i];
                if (item.Kind == BattleEventKind.StatusResolutionStarted || item.Kind == BattleEventKind.TurnStarted)
                    return Math.Min(firstDamage, i + 1);
                if (item.CardId != root && item.RootActionId != root) continue;
                if (item.Kind == BattleEventKind.CardPlayed || item.Kind == BattleEventKind.EntityActionStarted ||
                    item.Kind == BattleEventKind.CounterStarted || item.Kind == BattleEventKind.ActionTiming && item.Timing == CardEffectTiming.BeforeAction)
                    return i;
                if (item.Kind == BattleEventKind.ActionCompleted || item.Kind == BattleEventKind.EntityActionEnded || item.Kind == BattleEventKind.CounterEnded)
                    return i + 1;
                if (item.Kind == BattleEventKind.DamageApplied) firstDamage = i;
            }
            return Math.Min(firstDamage, state.Events.Count);
        }

        private static void QueueReactionBarrier(BattleState state, FighterState source, CardState card, ElementalContactCommit contact)
        {
            var reaction = contact.Decision?.Reaction;
            if (reaction?.AfterActionBarrier == null || source == null || card == null) return;
            var start = ReactionActionStart(state, card.Id);
            var pending = state.PendingReactionBarriers.Find(p => p.RootActionId == card.Id && p.SourceId == source.Id &&
                p.EventStart == start && p.Reaction.AfterActionBarrier.Id == reaction.AfterActionBarrier.Id);
            if (pending == null)
            {
                pending = new PendingReactionBarrier { RootActionId = card.Id, SourceId = source.Id, EventStart = start,
                    ParentEventId = contact.ParentEventId, Reaction = reaction.Clone(),
                    SourceInstanceIds = new List<string>(contact.Decision.SourceInstanceIds),
                    ConsumedInstanceIds = new List<string>(contact.Decision.ConsumedInstanceIds) };
                if (state.ReactionBarrierReceipts.Contains(pending.Receipt)) return;
                state.PendingReactionBarriers.Add(pending);
            }
            if (!pending.Targets.Contains(contact.Target.Id)) pending.Targets.Add(contact.Target.Id);
        }

        /// <summary>Commit one reaction barrier per source and action using damage to reaction targets only.</summary>
        private static void ResolveActionReactionBarriers(BattleState state, string rootActionId)
        {
            var pending = state.PendingReactionBarriers.FindAll(p => p.RootActionId == rootActionId);
            state.PendingReactionBarriers.RemoveAll(p => p.RootActionId == rootActionId);
            foreach (var output in pending)
            {
                if (state.ReactionBarrierReceipts.Contains(output.Receipt)) continue;
                state.ReactionBarrierReceipts.Add(output.Receipt);
                var source = FindFighter(state, output.SourceId);
                if (source == null || !source.IsAlive || source.Health <= 0) continue;
                long total = 0;
                for (var i = output.EventStart; i < state.Events.Count; i++)
                {
                    var item = state.Events[i];
                    if (item.Kind != BattleEventKind.DamageApplied || item.SourceId != source.Id || item.Amount <= 0 ||
                        item.CardId != rootActionId && item.RootActionId != rootActionId || item.DamageOrigin == ElementalDamageOrigin.Reflection ||
                        !output.Targets.Contains(item.TargetId)) continue;
                    var enemy = FindFighter(state, item.TargetId);
                    if (enemy == null || enemy.Side == source.Side) continue;
                    total += item.Amount;
                }
                if (total <= 0) continue;
                var target = output.Targets.Count > 0 ? FindFighter(state, output.Targets[0]) : null;
                if (target == null) continue;
                var card = new CardState { Id = rootActionId, OwnerFighterId = source.Id };
                var contact = new ElementalContactCommit { Target = target, IncomingElement = output.Reaction.IncomingElement,
                    ParentEventId = output.ParentEventId, HitIndex = 1, HitCount = 1,
                    Decision = new ElementalReactionDecision { Reaction = output.Reaction, IncomingElement = output.Reaction.IncomingElement,
                        SourceInstanceIds = output.SourceInstanceIds, ConsumedInstanceIds = output.ConsumedInstanceIds } };
                EmitReactionTrigger(state, source, card, contact, output.Targets);
                state.Events[state.Events.Count - 1].TargetIds.AddRange(output.Targets);
                ApplyReactionStatus(state, source, source, card, contact, output.Reaction.AfterActionBarrier, total);
            }
        }
    }
}
