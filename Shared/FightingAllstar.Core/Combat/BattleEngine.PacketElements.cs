using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    public static partial class BattleEngine
    {
        // Sequence/passive Normal and Additional packets use the same authored reactions as primary attacks.
        // They execute only when their action operation runs; no status turn tick is installed.
        private static void ResolvePacketElementalContact(BattleState state, FighterState source, FighterState target,
            string rootActionId, ElementId element, ElementalReactionDecision decision, DamageResult damage,
            BattleEvent damageEvent, int sourceAttack)
        {
            var card = new CardState { Id = rootActionId, OwnerFighterId = source.Id };
            var context = new ElementalActionContext();
            var pending = new List<FighterState>();
            var contact = new ElementalContactCommit { Target = target, IncomingElement = element,
                Decision = decision, SourceAttack = sourceAttack, ParentEventId = damageEvent.Id,
                HealthDamage = target.CannotDie ? 0 : damage.HealthLost, ShieldDamage = damage.ShieldLost, HitIndex = 1, HitCount = 1 };
            if (decision != null)
            {
                if (decision.Reaction.Id == ElementalReactionId.Swirl)
                    ResolveSwirl(state, source, card, contact, context, state.ActiveRandom, pending);
                else
                {
                    CommitReactionFacts(state, source, card, contact, context);
                    ResolveReactionOutput(state, source, card, contact, context, pending);
                }
            }
            if ((decision == null || decision.Reaction.PreserveFuel) && target.Health > 0)
                ApplyElementStatus(state, source, target, element, rootActionId, damageEvent.Id);
            ResolveDeferredFreezes(state, source, card, context);
            var impact = CurrentImpact(state, rootActionId);
            if (impact != null)
            {
                foreach (var fighter in pending) if (!impact.PendingDefeats.Contains(fighter)) impact.PendingDefeats.Add(fighter);
            }
            else ApplyPendingDefeats(state, pending, rootActionId, source);
        }
    }
}
