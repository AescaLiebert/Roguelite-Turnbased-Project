using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    public static partial class BattleEngine
    {
        private static EffectDefinition TriggeredImpactEffect(TriggeredElementalAttackDefinition attack) => new EffectDefinition {
            Family = TriggeredDamageFamily(attack),
            DamageElement = attack.Element, Spread = attack.Spread?.Clone(), Attack = new DamageAttackDefinition {
                HitCount = 1, Reaction = attack.Attack?.Reaction ?? HitReaction.Hit,
                ReactionTiming = attack.Attack?.ReactionTiming ?? HitReactionTiming.LastHit } };
        private static void ResolveNaturalExpiryAttacks(BattleState state, List<StatusInstance> expired, DeterministicRandom rng)
        {
            var pending = new List<FighterState>();
            foreach (var status in expired)
            {
                var source = FindFighter(state, status.SourceFighterId);
                var target = FindFighter(state, status.TargetFighterId);
                if (source == null || target == null || !target.IsAlive || target.Health <= 0 || target.IsReserve) continue;
                var card = new CardState { Id = "expiry:" + status.InstanceId, OwnerFighterId = source.Id };
                ResolveTriggeredElementalAttack(state, source, target, status.Recipe.NaturalExpiryAttack, card,
                    status.Snapshot.SourceAttack, 0, 0, rng, pending);
                ResolveCompletedActionOutputs(state, card.Id);
            }
            ApplyPendingDefeats(state, pending, "natural-expiry", null, null);
        }

        private static void ResolveAuthoredRetaliations(BattleState state, FighterState attacker,
            List<FighterState> originalTargets, CardState hostileCard, DeterministicRandom rng)
        {
            if (attacker.Health <= 0) return;
            var retaliation = new List<RetaliationContact>();
            foreach (var victim in originalTargets)
            {
                if (victim.Health <= 0 || !victim.IsAlive ||
                    StatusSystem.IsCounterOrFollowUpBlocked(victim) ||
                    !victim.Statuses.Instances.Exists(status => status.Recipe?.Retaliation != null)) continue;
                long damageTaken = 0;
                long parent = 0;
                foreach (var evt in state.Events)
                    if (evt.Kind == BattleEventKind.DamageApplied && evt.CardId == hostileCard.Id &&
                        evt.TargetId == victim.Id && evt.SourceId == attacker.Id &&
                        (evt.DamageOrigin == ElementalDamageOrigin.Card || evt.DamageOrigin == ElementalDamageOrigin.Reaction))
                    { damageTaken += evt.HealthLost; parent = evt.Id; }
                if (damageTaken <= 0) continue;
                var sourceAttack = StatusSystem.GetEffectiveStats(victim).Attack;
                foreach (var status in victim.Statuses.Instances)
                {
                    var attack = status.Recipe?.Retaliation?.Clone();
                    if (attack == null) continue;
                    attack.Element = StatusSystem.ResolveDamageElement(victim, attack.Element);
                    retaliation.Add(new RetaliationContact { Source = victim, Attack = attack, InstanceId = status.InstanceId,
                        SourceAttack = sourceAttack, ReceivedDamage = (int)Math.Min(int.MaxValue, damageTaken), ParentEventId = parent });
                }
            }
            var pending = new List<FighterState>();
            foreach (var group in retaliation.GroupBy(contact => (contact.Attack.Element, Family: TriggeredDamageFamily(contact.Attack))))
            {
                if (attacker.Health <= 0) break;
                var contacts = group.ToList();
                var first = contacts[0];
                var card = new CardState { Id = hostileCard.Id + ":retaliation:" + first.InstanceId, OwnerFighterId = first.Source.Id };
                ResolveTriggeredElementalAttack(state, first.Source, attacker, first.Attack, card, first.SourceAttack,
                    first.ReceivedDamage, first.ParentEventId, rng, pending, retaliation: contacts);
                ResolveCompletedActionOutputs(state, card.Id);
            }
            ApplyPendingDefeats(state, pending, hostileCard.Id, null, null);
        }

        private sealed class RetaliationContact
        {
            public FighterState Source;
            public TriggeredElementalAttackDefinition Attack;
            public string InstanceId;
            public int SourceAttack;
            public int ReceivedDamage;
            public long ParentEventId;
        }

        private static DamageFamily TriggeredDamageFamily(TriggeredElementalAttackDefinition attack) =>
            attack.ReceivedDamageCoefficientBp > 0 ? DamageFamily.ElementalReaction : DamageFamily.Normal;

        private static (DamagePolicy Policy, DamageResult Damage) CalculateTriggeredDamage(BattleState state, FighterState source,
            FighterState target, TriggeredElementalAttackDefinition attack, int sourceAttack, int receivedDamage,
            ElementalReactionDecision decision, int damageCap)
        {
            var family = TriggeredDamageFamily(attack);
            var policy = StatusSystem.BuildDamagePolicy(source, target, family);
            policy.OutgoingIncreaseBp = (int)Math.Min(int.MaxValue, (long)policy.OutgoingIncreaseBp + attack.DamageBonusBp);
            policy.CannotCrit = policy.CannotBlock = true;
            policy.DamageCap = damageCap;
            var amplifyNullified = decision != null &&
                ElementalRuleSet.IsAmplifying(decision.Reaction.Id) &&
                CombatPolicySystem.IsAdditionalDamageImmune(target);
            policy.AmplificationBp = amplifyNullified ? 10000 : decision?.Reaction.AmplificationBp ?? 10000;
            if (decision != null && !amplifyNullified)
                ElementalReactionRules.ApplyAmplificationDotScaling(policy,
                    AmplificationDotDealtBp(state, source, target, decision), decision.Reaction.Id);
            if (attack.Explosion) policy.ExplosionFactorBp = TeamExplosionFactor(state, source);
            ElementalReactionRules.ApplyElementPolicy(policy, attack.Element, source, target, state.ElementalRules);
            var damage = DamageResolver.Resolve(new DamagePacket { BaseAmount = family == DamageFamily.Normal ? sourceAttack : receivedDamage,
                CoefficientBp = family == DamageFamily.Normal ? attack.AttackCoefficientBp : attack.ReceivedDamageCoefficientBp, Policy = policy },
                StatusSystem.GetEffectiveStats(source), StatusSystem.GetEffectiveStats(target), target.Health, target.Shield, -1, -1);
            return (policy, damage);
        }

        private static void ResolveTriggeredElementalAttack(BattleState state, FighterState source, FighterState target,
            TriggeredElementalAttackDefinition attack, CardState card, int sourceAttack, int receivedDamage,
            long parent, DeterministicRandom rng, List<FighterState> pendingDefeats,
            List<Action> deferredContacts = null, List<Action> deferredFreezes = null, IReadOnlyList<RetaliationContact> retaliation = null)
        {
            if (retaliation == null)
            {
                attack = attack.Clone();
                attack.Element = StatusSystem.ResolveDamageElement(source, attack.Element);
            }
            var activeImpact = CurrentImpact(state, card.Id);
            var ownsImpact = activeImpact == null;
            var impact = activeImpact ?? new ActionResolutionContext { EventStart = state.Events.Count,
                ImpactEventStart = state.Events.Count, HitIndex = 1 };
            using var triggeredImpact = ownsImpact ? OpenImpact(state, impact, source, card, TriggeredImpactEffect(attack)) : null;
            var isUltimateCard = card?.Kind == CardKind.Ultimate;
            var isDamageImmune = CombatPolicySystem.IsDamageImmune(target);
            var isEvaded = !isUltimateCard && target.Statuses.Instances.Exists(s => s.Recipe?.EvadeAttacks == true);
            if (isDamageImmune || isEvaded)
            {
                AddEvent(state, BattleEventKind.AttackEvaded, source.Id, target.Id, card.Id, 0,
                    isDamageImmune ? "Invincible" : "Evade");
                return;
            }
            var damageStatusesBefore = target.Statuses.Instances.ConvertAll(s => s.Clone());
            var freezeBroken = StatusSystem.BreakFreezeOnAttack(target);
            var decision = state.Team(source.Side).ElementalReactionsEnabled
                ? ElementalReactionRules.Evaluate(state.ElementalRules, target, attack.Element) : null;
            var family = TriggeredDamageFamily(attack);
            var cap = state.ElementalRules?.ReactionDamageCap ?? int.MaxValue;
            var combined = retaliation?.Count > 1;
            var (policy, damage) = CalculateTriggeredDamage(state, source, target, attack, sourceAttack, receivedDamage,
                decision, combined ? int.MaxValue : cap);
            List<(string SourceId, int Amount)> weights = null;
            if (retaliation != null)
            {
                weights = new List<(string SourceId, int Amount)>(retaliation.Count) { (source.Id, damage.FormulaDamage) };
                if (combined)
                {
                    // Each holder contributes its own damage calculation. The resulting
                    // hit interacts with the target once, including elemental reactions.
                    for (var i = 1; i < retaliation.Count; i++)
                    {
                        var part = retaliation[i];
                        var (_, contribution) = CalculateTriggeredDamage(state, part.Source, target, part.Attack, part.SourceAttack,
                            part.ReceivedDamage, decision, int.MaxValue);
                        weights.Add((part.Source.Id, contribution.FormulaDamage));
                    }
                    var total = weights.Sum(part => (long)part.Amount);
                    var formula = (int)Math.Min(Math.Max(0, cap), total);
                    damage = new DamageResult { CalculatedDamage = formula, FormulaDamage = formula,
                        WasCapped = total >= Math.Max(0, cap), WasEndured = formula == 0 };
                    DamageResolver.Allocate(damage, policy, target.Health, target.Shield);
                }
            }
            var policyReceipt = CombatPolicySystem.PrepareIncomingDamage(state, source, target, damage, policy, card.Id);
            var contributions = weights == null ? null : AttributeReflectedHit(weights, damage, target.CannotDie);
            if (!target.CannotDie) target.Health = damage.RemainingHealth;
            target.Shield = damage.RemainingShield;
            ConsumeBarrierShield(target, damage.ShieldLost);
            var hitLanded = damage.CalculatedDamage > 0;
            var contact = new ElementalContactCommit { Target = target, Decision = hitLanded ? decision : null, SourceAttack = sourceAttack,
                HealthDamage = target.CannotDie ? 0 : damage.HealthLost, ShieldDamage = damage.ShieldLost,
                HitIndex = 1, HitCount = 1, ParentEventId = parent };
            AddEvent(state, BattleEventKind.DamageApplied, combined ? null : source.Id, target.Id, card.Id,
                damage.CalculatedDamage, retaliation == null ? "Triggered elemental attack." : "Retaliation damage.");
            var evt = state.Events[state.Events.Count - 1];
            SetElementalFacts(evt, contact, card.Id);
            evt.DamageOrigin = ElementalDamageOrigin.TriggeredAttack;
            if (contributions != null)
            {
                evt.ReflectionContributions = contributions;
                evt.ImpactOriginId = source.Id;
            }
            if (impact.ImpactBatchId == 0) impact.ImpactBatchId = evt.Id;
            RecordImpactDamage(impact, target, damage, evt);
            SetImpactReaction(state, impact, target, evt);
            evt.DamageElement = attack.Element;
            evt.HealthAfter = target.Health;
            evt.ShieldAfter = target.Shield;
            evt.HealthLost = contact.HealthDamage;
            evt.ShieldLost = damage.ShieldLost;
            evt.FormulaDamage = damage.FormulaDamage;
            evt.ConstructAbsorbed = damage.ConstructAbsorbed;
            evt.WasEndured = damage.WasEndured;
            evt.WasDamageImmune |= damage.WasDamageImmune;
            evt.StatusesAfter = target.Statuses.Instances.ConvertAll(s => s.Clone());
            CharacterPassiveRuntime.RecordStatusRemovals(state, source, target, damageStatusesBefore,
                StatusRemovalReason.Broken, card.Id);
            CombatPolicySystem.NotifyDamageCommitted(state, source, target, damage, policyReceipt, card.Id);
            if (contributions == null)
                CharacterPassiveRuntime.NotifyDamageResolved(state, source, target, damage.CalculatedDamage, card.Id, family: family);
            else
                CharacterPassiveRuntime.NotifyReflectionResolved(state, target, contributions, damage.CalculatedDamage,
                    family, attack.Element, card.Id, ElementalDamageOrigin.TriggeredAttack);
            contact.ParentEventId = evt.Id;
            if (deferredContacts == null) ResolveContactEffects();
            else deferredContacts.Add(ResolveContactEffects);

            void ResolveContactEffects()
            {
                var childEventStart = state.Events.Count;
                var context = impact.Elemental;
                if (hitLanded && freezeBroken) QueueShatter(state, target, evt, context);
                if (hitLanded) ResolvePendingShatters(state, source, card, context, pendingDefeats);
                if (hitLanded && decision != null)
                {
                    if (decision.Reaction.Id == ElementalReactionId.Swirl)
                        ResolveSwirl(state, source, card, contact, context, rng, pendingDefeats);
                    else
                    {
                        CommitReactionFacts(state, source, card, contact, context);
                        ResolveReactionOutput(state, source, card, contact, context, pendingDefeats);
                    }
                }
                if (hitLanded && (decision == null || decision.Reaction.PreserveFuel) && target.Health > 0)
                    ApplyElementStatus(state, source, target, attack.Element, card.Id, evt.Id);
                if (retaliation == null)
                    ApplyTriggeredRiders(source, attack, contact.HealthDamage, hitLanded);
                else
                    for (var i = 0; i < retaliation.Count; i++)
                    {
                        var part = retaliation[i];
                        ApplyTriggeredRiders(part.Source, part.Attack, contributions[i].HealthLost, contributions[i].Amount > 0);
                    }
                // Preserve each contact's support-healing receipt after its deferred reaction children settle.
                impact.FinalImpactFollowUps.Add(() =>
                {
                    long ownedHealthDamage = contributions == null ? contact.HealthDamage : contributions[0].HealthLost;
                    var parents = new HashSet<long> { contact.ParentEventId };
                    var end = state.Events.Count;
                    for (var eventIndex = childEventStart; eventIndex < end; eventIndex++)
                    {
                        var item = state.Events[eventIndex];
                        if (item.CardId != card.Id || !parents.Contains(item.ParentEventId)) continue;
                        if (item.DamageOrigin == ElementalDamageOrigin.Spread) continue;
                        parents.Add(item.Id);
                        if (item.Kind == BattleEventKind.DamageApplied && item.SourceId == source.Id) ownedHealthDamage += item.HealthLost;
                    }
                    HealLowestAllyFromDamage(state, source, ownedHealthDamage, card.Id);
                    if (retaliation != null)
                        for (var i = 1; i < retaliation.Count; i++)
                            HealLowestAllyFromDamage(state, retaliation[i].Source, contributions[i].HealthLost, card.Id);
                });
                ResolvePendingShatters(state, source, card, context, pendingDefeats);
                if (ownsImpact)
                {
                    if (attack.Spread?.Timing == SpreadTiming.Normal) ResolveSpread(state, impact, impact.HitContacts.Values);
                    ResolveFinalImpact(state, source, new List<FighterState> { target }, card, impact.Effect, rng, impact);
                    foreach (var defeated in impact.PendingDefeats) if (!pendingDefeats.Contains(defeated)) pendingDefeats.Add(defeated);
                }
                if (deferredFreezes == null) ResolveDeferredFreezes(state, source, card, context);
                else deferredFreezes.Add(() => ResolveDeferredFreezes(state, source, card, context));
                if (target.Health <= 0 && !target.CannotDie && !pendingDefeats.Contains(target)) pendingDefeats.Add(target);
                // Generated attacks stop here: no card PG, generic reflect, stance counter or retaliation callback.
            }

            void ApplyTriggeredRiders(FighterState owner, TriggeredElementalAttackDefinition payload, int healthDamage, bool landed)
            {
                if (landed && target.Health > 0 && !string.IsNullOrEmpty(payload.StatusRecipeId))
                    ApplyCardUtilityEffectSingle(state, rng, owner, target, new EffectDefinition {
                        Kind = EffectKind.ApplyStatus, StatusRecipe = StandardEffectDatabase.CreateStatusRecipes().Find(r => r.Id == payload.StatusRecipeId),
                        StatusDurationOverride = payload.StatusDuration, StatusStackCount = Math.Max(1, payload.StatusStackCount) }, card.Id, false,
                        healthDamage, healthDamage, contactSnapshotDamage: healthDamage, cardOrigin: false);
                if (payload.SelfHealDamageBp > 0 && owner.Health > 0)
                    TryApplyRecovery(state, owner, owner, (int)((long)healthDamage * payload.SelfHealDamageBp / 10000),
                        StatusSystem.GetEffectiveStats(owner).MaxHealth, card.Id, "Retaliation recovery.");
            }
        }
    }
}
