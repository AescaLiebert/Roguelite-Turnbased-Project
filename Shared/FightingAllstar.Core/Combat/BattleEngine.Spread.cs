using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    public sealed partial class BattleState
    {
        // Actions resolve atomically on the detached working state. Never persist a live scope.
        [NonSerialized, Newtonsoft.Json.JsonIgnore] internal object ActiveImpactContext;
    }

    public static partial class BattleEngine
    {
        private sealed class SpreadContact
        {
            public FighterState Origin;
            public int Slot;
            public long Amount;
            public long ParentEventId;
        }

        private sealed class ImpactScope : IDisposable
        {
            private readonly BattleState state;
            private readonly ActionResolutionContext context;
            private readonly object previous;
            public ImpactScope(BattleState state, ActionResolutionContext context)
            { this.state = state; this.context = context; previous = state.ActiveImpactContext; state.ActiveImpactContext = context; }
            public void Dispose() { if (context != null) context.DeferFatalDamage = false; state.ActiveImpactContext = previous; }
        }

        internal static bool TryDeferFatalDamage(BattleState state, FighterState source, FighterState target,
            DamageResult damage, CombatPolicyReceipt receipt, string rootActionId)
        {
            if (state == null || target == null || damage == null) return false;
            if (target.CannotDie || target.Health > 0 || !target.IsAlive) return false;
            var context = state.ActiveImpactContext as ActionResolutionContext;
            if (context == null || !context.DeferFatalDamage) return false;

            var existing = context.PendingFatalDamages.Find(item => item.Target?.Id == target.Id);
            if (existing != null)
            {
                if (receipt?.BypassFatalSave == true)
                {
                    existing.Receipt ??= new CombatPolicyReceipt();
                    existing.Receipt.BypassFatalSave = true;
                }
                if (damage.Executed) existing.Damage.Executed = true;
                if (existing.Damage.HealthLost <= 0 && damage.HealthLost > 0)
                {
                    existing.Source = source ?? existing.Source;
                    existing.Damage = damage;
                }
            }
            else
            {
                context.PendingFatalDamages.Add(new PendingFatalDamage
                {
                    Source = source,
                    Target = target,
                    Damage = damage,
                    Receipt = receipt == null ? null : new CombatPolicyReceipt
                    {
                        CapReached = receipt.CapReached,
                        CapPolicyId = receipt.CapPolicyId,
                        CapAmount = receipt.CapAmount,
                        BypassFatalSave = receipt.BypassFatalSave
                    },
                    RootActionId = rootActionId
                });
            }
            if (!context.PendingDefeats.Contains(target))
                context.PendingDefeats.Add(target);
            return true;
        }

        private static void ResolveDeferredFatalDamages(BattleState state, ActionResolutionContext context)
        {
            if (state == null || context == null) return;
            context.DeferFatalDamage = false;
            if (context.PendingFatalDamages.Count == 0) return;
            var batch = new List<PendingFatalDamage>(context.PendingFatalDamages);
            context.PendingFatalDamages.Clear();
            foreach (var entry in batch)
            {
                if (entry?.Target == null || !entry.Target.IsAlive || entry.Target.Health > 0 || entry.Target.CannotDie)
                    continue;
                CombatPolicySystem.ResolveFatalDamage(state, entry.Source, entry.Target, entry.Damage, entry.Receipt, entry.RootActionId);
            }
        }

        private static IDisposable OpenImpact(BattleState state, ActionResolutionContext context,
            FighterState source, CardState card, EffectDefinition effect)
        {
            context.Card = card;
            context.Source = source;
            context.Effect = effect;
            context.Elemental.DeferOutputs = true;
            return new ImpactScope(state, context);
        }

        private static ActionResolutionContext CurrentImpact(BattleState state, string actionId)
        {
            var context = state.ActiveImpactContext as ActionResolutionContext;
            return context?.Card?.Id == actionId ? context : null;
        }

        private static int ContactBasis(DamageResult damage) => Math.Max(0,
            damage.CalculatedDamage - damage.ConstructAbsorbed);

        private static void AccumulateContact(Dictionary<string, SpreadContact> ledger,
            FighterState target, DamageResult damage, long eventId)
        {
            if (!ledger.TryGetValue(target.Id, out var item))
                ledger.Add(target.Id, item = new SpreadContact { Origin = target, Slot = target.FormationSlot });
            item.Amount += ContactBasis(damage);
            item.ParentEventId = eventId;
        }

        private static void RecordImpactDamage(ActionResolutionContext context, FighterState target,
            DamageResult damage, BattleEvent fact, bool additional = false)
        {
            if (context == null || context.ImpactSealed) return;
            fact.ImpactBatchId = context.ImpactBatchId;
            fact.HitIndex = context.HitIndex;
            fact.HitCount = context.Effect.DamageHitCount;
            fact.RootActionId = context.Card.Id;
            fact.DamageFamily = additional ? DamageFamily.Additional : context.Effect.Family;
            fact.SpreadBasisAmount = ContactBasis(damage);
            AccumulateContact(additional ? context.AdditionalContacts : context.DirectContacts, target, damage, fact.Id);
            if (!additional) AccumulateContact(context.HitContacts, target, damage, fact.Id);
            if (target.Health <= 0 && !target.CannotDie && !context.PendingDefeats.Contains(target))
                context.PendingDefeats.Add(target);
        }

        private static void ResolveSpread(BattleState state, ActionResolutionContext context,
            IEnumerable<SpreadContact> contacts)
        {
            var definition = context.Effect.Spread;
            if (definition?.IsConfigured != true) return;
            var winners = new Dictionary<string, (FighterState target, SpreadContact origin, int amount)>();
            // Origin ordering also makes equal-contribution ties stable.
            foreach (var contact in contacts.OrderBy(c => c.Slot).ThenBy(c => c.Origin.Id, StringComparer.Ordinal))
            {
                if (contact.Origin.Side == context.Source.Side) continue;
                if (definition.Conditions != null && definition.Conditions.Count > 0 &&
                    !CardEffectSystem.ConditionsPass(definition.Conditions,
                        new CardEffectContext { Battle = state, EffectOwner = context.Source, Actor = context.Source, SelectedTarget = contact.Origin, RootActionId = context.Card?.Id },
                        contact.Origin))
                    continue;
                var amount = (int)System.Numerics.BigInteger.Min(int.MaxValue,
                    new System.Numerics.BigInteger(contact.Amount) * Math.Max(0, definition.RatioBp) / 10000);
                if (amount <= 0) continue;
                foreach (var target in state.Team(contact.Origin.Side).LivingActive())
                {
                    if (target.Health <= 0 || target.Id == contact.Origin.Id || Math.Abs(target.FormationSlot - contact.Slot) != 1) continue;
                    if (!winners.TryGetValue(target.Id, out var previous) || amount > previous.amount)
                        winners[target.Id] = (target, contact, amount);
                }
            }
            foreach (var winner in winners.Values.OrderBy(w => w.target.FormationSlot).ThenBy(w => w.target.Id, StringComparer.Ordinal))
            {
                var target = winner.target;
                var policy = StatusSystem.BuildDamagePolicy(context.Source, target, DamageFamily.Spread);
                policy.ExplosionFactorBp = TeamExplosionFactor(state, context.Source);
                AddCadenceDamageBonus(policy, context.Elemental?.CadenceDamageBp ?? 0);
                policy.Element = StatusSystem.ResolveDamageElement(context.Source, context.Effect.DamageElement);
                policy.CannotCrit = policy.CannotBlock = true;
                var damage = DamageResolver.Resolve(new DamagePacket { BaseAmount = winner.amount, Policy = policy },
                    StatusSystem.GetEffectiveStats(context.Source), StatusSystem.GetEffectiveStats(target), target.Health, target.Shield, -1, -1);
                var receipt = CombatPolicySystem.PrepareIncomingDamage(state, context.Source, target, damage, policy, context.Card.Id);
                var before = target.Statuses.Instances.ConvertAll(s => s.Clone());
                var freezeBroken = damage.CalculatedDamage > 0 && StatusSystem.BreakFreezeOnAttack(target);
                if (!target.CannotDie) target.Health = damage.RemainingHealth;
                target.Shield = damage.RemainingShield;
                ConsumeBarrierShield(target, damage.ShieldLost);
                AddEvent(state, BattleEventKind.DamageApplied, context.Source.Id, target.Id, context.Card.Id,
                    damage.CalculatedDamage, definition.Timing == SpreadTiming.Final ? "Final Spread" : "Normal Spread");
                var fact = state.Events[state.Events.Count - 1];
                fact.DamageOrigin = ElementalDamageOrigin.Spread;
                fact.DamageElement = policy.Element;
                fact.DamageFamily = DamageFamily.Spread;
                fact.RootActionId = context.Card.Id;
                fact.ImpactBatchId = context.ImpactBatchId;
                fact.ImpactOriginId = winner.origin.Origin.Id;
                fact.ParentEventId = winner.origin.ParentEventId;
                fact.SpreadBasisAmount = winner.origin.Amount;
                fact.HitIndex = context.HitIndex;
                fact.HitCount = context.Effect.DamageHitCount;
                fact.FormulaDamage = damage.FormulaDamage;
                fact.ConstructAbsorbed = damage.ConstructAbsorbed;
                fact.HealthAfter = target.Health;
                fact.ShieldAfter = target.Shield;
                fact.HealthLost = target.CannotDie ? 0 : damage.HealthLost;
                fact.ShieldLost = damage.ShieldLost;
                fact.WasEndured = damage.WasEndured;
                fact.WasDamageImmune |= damage.WasDamageImmune;
                fact.StatusesAfter = target.Statuses.Instances.ConvertAll(s => s.Clone());
                SetImpactReaction(state, context, target, fact);
                CharacterPassiveRuntime.RecordStatusRemovals(state, context.Source, target, before, StatusRemovalReason.Broken, context.Card.Id);
                CombatPolicySystem.NotifyDamageCommitted(state, context.Source, target, damage, receipt, context.Card.Id);
                if (freezeBroken) QueueShatter(state, target, fact, context.Elemental);
                if (target.Health <= 0 && !target.CannotDie && !context.PendingDefeats.Contains(target)) context.PendingDefeats.Add(target);
            }
        }

        private static void SetImpactReaction(BattleState state, ActionResolutionContext context, FighterState target, BattleEvent fact)
        {
            var stance = HitReactionRules.IsInStance(target);
            fact.HasHitReaction = true;
            fact.Reaction = HitReactionRules.Resolve(context.Effect.Attack, stance, fact.HitIndex, fact.HitCount,
                fact.WasEndured, WasStanceCancelledThisAction(state, context.Card.Id, target.Id));
            fact.WasReactionResisted = stance && !fact.WasEndured && context.Effect.Attack?.Reaction != HitReaction.None;
        }

        private static void ResolveFinalImpact(BattleState state, FighterState source, List<FighterState> targets,
            CardState card, EffectDefinition effect, DeterministicRandom rng, ActionResolutionContext context)
        {
            ResolveDeferredHitEffects(context);
            CharacterPassiveRuntime.ResolveFinalHitDamageReactions(state, card.Id);
            // Additional damage authored for AfterDamage joins this contact. AfterAction damage
            // waits for the action's normal AfterAction window below the final impact resolver.
            foreach (var target in targets)
                ApplyCardEffectSteps(state, rng, source, target, effect, card.Id, CardEffectTiming.AfterDamage,
                    card.Kind == CardKind.Ultimate, CardHealthDamageTotal(state, card.Id, target.Id),
                    target == targets[0], resolution: context, finalImpactDamageOnly: true);
            context.ImpactSealed = true;
            if (!IsActionCardEffectsDisabled(source, card))
            {
                if (effect.Spread?.Timing == SpreadTiming.Final)
                {
                    var totals = context.DirectContacts.ToDictionary(p => p.Key, p => new SpreadContact {
                        Origin = p.Value.Origin, Slot = p.Value.Slot, Amount = p.Value.Amount, ParentEventId = p.Value.ParentEventId });
                    foreach (var pair in context.AdditionalContacts)
                    {
                        if (!totals.TryGetValue(pair.Key, out var total)) totals.Add(pair.Key, total = new SpreadContact {
                            Origin = pair.Value.Origin, Slot = pair.Value.Slot });
                        total.Amount += pair.Value.Amount;
                        total.ParentEventId = pair.Value.ParentEventId;
                    }
                    ResolveSpread(state, context, totals.Values);
                }
                else if (effect.Spread?.IncludeAdditionalDamage == true)
                    ResolveSpread(state, context, context.AdditionalContacts.Values);
            }

            var start = state.Events.Count;
            ResolveFinalElementalOutputs(state, source, card, context.Elemental, context.PendingDefeats, effect.DamageHitCount);
            // Reaction output packets use the last contact and the same authored per-recipient reaction rules.
            for (var i = start; i < state.Events.Count; i++)
            {
                var fact = state.Events[i];
                if (fact.CardId != card.Id || fact.ImpactBatchId != 0 && fact.ImpactBatchId != context.ImpactBatchId) continue;
                fact.ImpactBatchId = context.ImpactBatchId;
                fact.HitIndex = effect.DamageHitCount;
                fact.HitCount = effect.DamageHitCount;
                if (fact.Kind == BattleEventKind.DamageApplied && fact.DamageOrigin == ElementalDamageOrigin.Reaction)
                {
                    fact.DamageFamily = DamageFamily.ElementalReaction;
                    SetImpactReaction(state, context, FindFighter(state, fact.TargetId), fact);
                }
            }
            if (!context.DeferEntityFollowUps) FlushEntityReactionFollowUps(state, rng, context.PendingDefeats);
            foreach (var followUp in context.FinalImpactFollowUps) followUp();
            context.FinalImpactFollowUps.Clear();
            StampImpactEvents(state, context, context.ImpactEventStart);
            ResolveDeferredFatalDamages(state, context);
            // Dispatch reaction passives once their reaction packets are committed, before
            // card AfterDamage / AfterAction effects run. Entity follow-ups keep their own cadence.
            if (!context.DeferEntityFollowUps) FlushCompletedElementalPassives(state, card.Id);
        }

        private static void StampImpactEvents(BattleState state, ActionResolutionContext context, int start)
        {
            for (var i = start; i < state.Events.Count; i++)
            {
                var fact = state.Events[i];
                if (fact.ImpactBatchId != 0 || fact.CardId != context.Card.Id && fact.RootActionId != context.Card.Id) continue;
                fact.ImpactBatchId = context.ImpactBatchId;
            }
        }
    }
}
