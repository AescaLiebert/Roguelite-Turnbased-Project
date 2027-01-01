using System;
using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    public sealed partial class BattleState
    {
        [NonSerialized] internal List<EntityReactionJob> EntityReactionJobs = new List<EntityReactionJob>();
        [NonSerialized] internal bool ResolvingEntityReaction;
        [NonSerialized] internal List<PassiveFact> ElementalPassiveJobs = new List<PassiveFact>();
        [NonSerialized] internal List<BatchedPassiveEntityFollowUp> BatchedPassiveEntityFollowUps;
    }

    internal sealed class EntityReactionJob
    {
        public string EntityId;
        public string TargetId;
        public string RootActionId;
        public long ParentEventId;
    }

    internal sealed class BatchedPassiveEntityFollowUp
    {
        public string EntityId;
        public string OwnerId;
        public string TargetId;
        public DamageEffectRecipe Damage;
        public CardEffectContext Context;
        public string RootActionId;
        public long ParentEventId;
    }

    public static partial class BattleEngine
    {
        private static void ResolvePassiveEntityDamage(BattleState state, FighterState owner, FighterState target,
            DamageEffectRecipe damage, CardEffectContext context, string rootActionId)
        {
            var entity = state.Entities.Find(e => e.OwnerFighterId == owner.Id && BattleEntitySystem.IsAvailable(state, e) &&
                (e.Definition.Id == damage.ActingEntityKey || e.Definition.PresentationKey == damage.ActingEntityKey));
            if (entity == null || target == null) return;
            var entry = new BatchedPassiveEntityFollowUp
            {
                EntityId = entity.Id,
                OwnerId = owner.Id,
                TargetId = target.Id,
                Damage = damage.Clone(),
                Context = context,
                RootActionId = rootActionId,
                ParentEventId = context.EventFact?.ParentEventId ?? 0
            };
            if (state.BatchedPassiveEntityFollowUps != null)
            {
                var effectId = context?.Provenance?.EffectId;
                if (!state.BatchedPassiveEntityFollowUps.Exists(existing =>
                    existing.EntityId == entry.EntityId && existing.OwnerId == entry.OwnerId &&
                    existing.TargetId == entry.TargetId && existing.Context?.Provenance?.EffectId == effectId))
                    state.BatchedPassiveEntityFollowUps.Add(entry);
                return;
            }
            ExecuteBatchedPassiveEntityFollowUps(state, new List<BatchedPassiveEntityFollowUp> { entry }, null);
        }

        private static void ExecuteBatchedPassiveEntityFollowUps(BattleState state,
            List<BatchedPassiveEntityFollowUp> entries, List<FighterState> pendingDefeats)
        {
            if (entries == null || entries.Count == 0) return;
            var groups = new List<List<BatchedPassiveEntityFollowUp>>();
            var groupIndexByKey = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var entry in entries)
            {
                if (entry == null) continue;
                var key = entry.EntityId + "\0" + entry.OwnerId + "\0" + (entry.Context?.Provenance?.EffectId ?? string.Empty);
                if (!groupIndexByKey.TryGetValue(key, out var groupIndex))
                {
                    groupIndex = groups.Count;
                    groupIndexByKey[key] = groupIndex;
                    groups.Add(new List<BatchedPassiveEntityFollowUp>());
                }
                groups[groupIndex].Add(entry);
            }

            foreach (var group in groups)
            {
                var first = group[0];
                var entity = state.Entities.Find(e => e.Id == first.EntityId);
                var owner = FindFighter(state, first.OwnerId);
                if (entity == null || owner == null || !owner.IsAlive || !BattleEntitySystem.IsAvailable(state, entity)) continue;

                var validEntries = new List<(BatchedPassiveEntityFollowUp Entry, FighterState Target)>();
                var seenTargets = new HashSet<string>(StringComparer.Ordinal);
                foreach (var entry in group)
                {
                    if (!seenTargets.Add(entry.TargetId)) continue;
                    var target = FindFighter(state, entry.TargetId);
                    if (target == null || !target.IsAlive || target.Health <= 0) continue;
                    validEntries.Add((entry, target));
                }
                if (validEntries.Count == 0) continue;

                // A distinct action token lets an Oz reaction nest inside Oz's normal turn-end attack.
                var actionId = (first.RootActionId ?? entity.Id) + ":followup:" + (state.Events.Count + 1) + ":" + entity.Id;
                var parent = validEntries[0].Entry.ParentEventId;
                var envelopeStart = state.Events.Count;
                var started = BattleEntitySystem.Emit(state, BattleEventKind.EntityActionStarted, entity, actionId);
                started.TargetId = validEntries[0].Target.Id;
                foreach (var item in validEntries) started.TargetIds.Add(item.Target.Id);
                started.ParentEventId = parent;
                StampEffectEvents(state, envelopeStart, first.Context?.Provenance);

                var sharedImpactBatchId = started.Id;
                var localPendingDefeats = pendingDefeats ?? new List<FighterState>();
                foreach (var (entry, target) in validEntries)
                {
                    if (!BattleEntitySystem.IsAvailable(state, entity) || !owner.IsAlive) break;
                    if (!target.IsAlive || target.Health <= 0) continue;
                    var start = state.Events.Count;
                    ApplyPassiveDamageOperation(state, owner, target, entry.Damage, entry.RootActionId,
                        entry.Context.HitIndex, entry.Context.HitCount, finalizeDefeat: false,
                        eligibleForSpread: entry.Context.IsFinalHit && entry.Context.EventFact?.CardOrigin == true);
                    for (var index = start; index < state.Events.Count; index++)
                    {
                        var fact = state.Events[index];
                        if (fact.SourceId == owner.Id && string.IsNullOrEmpty(fact.EntityId))
                        {
                            fact.EntityId = entity.Id;
                            fact.EntityOwnerFighterId = owner.Id;
                            fact.EntityDefinitionId = entity.Definition.Id;
                            if (fact.ParentEventId == 0) fact.ParentEventId = parent;
                        }
                        if (fact.ImpactBatchId == 0 && ImpactPresentationRules.IsImpactMember(fact))
                            fact.ImpactBatchId = sharedImpactBatchId;
                    }
                    StampEffectEvents(state, start, entry.Context?.Provenance);
                    if (!target.CannotDie && target.Health <= 0 && target.IsAlive && !localPendingDefeats.Contains(target))
                        localPendingDefeats.Add(target);
                }

                FinalizeAllPendingDefeats(state, validEntries.ConvertAll(v => v.Target), localPendingDefeats,
                    first.RootActionId ?? actionId, owner);

                var endStart = state.Events.Count;
                var ended = BattleEntitySystem.Emit(state, BattleEventKind.EntityActionEnded, entity, actionId);
                ended.TargetId = validEntries[0].Target.Id;
                foreach (var item in validEntries) ended.TargetIds.Add(item.Target.Id);
                ended.ParentEventId = parent;
                if (!state.Entities.Exists(e => e.Id == entity.Id)) ended.Entity = null;
                StampEffectEvents(state, endStart, first.Context?.Provenance);

                var hostileTargets = new List<FighterState>();
                foreach (var item in validEntries)
                    if (item.Target != null && item.Target.Side != owner.Side) hostileTargets.Add(item.Target);
                var originActionId = first.RootActionId ?? actionId;
                var isUltimateOrigin = entity.IsUltimateOrigin || entity.Definition.IsUltimateOrigin ||
                    first.Context?.IsUltimate == true || IsUltimateRootAction(state, originActionId);
                if (owner.IsAlive && hostileTargets.Count > 0 && !originActionId.Contains(":counter:"))
                {
                    var entityCard = new CardState
                    {
                        Id = actionId,
                        OwnerFighterId = owner.Id,
                        Kind = isUltimateOrigin ? CardKind.Ultimate : CardKind.Skill,
                        Category = CardCategory.Attack,
                        EffectCategory = CardCategory.Attack,
                        TargetScope = hostileTargets.Count > 1 ? EffectTargetScope.AllEnemies : EffectTargetScope.SelectedEnemy,
                        Rank = 1
                    };
                    ResolveStanceCounters(state, owner, hostileTargets, entityCard, state.ActiveRandom, triggeredByDamage: true);
                    FinalizeAllPendingDefeats(state, hostileTargets, localPendingDefeats, originActionId, owner, entityCard);
                    ResolvePendingPassiveCastAbilities(state, originActionId);
                    FinalizeAllPendingDefeats(state, hostileTargets, localPendingDefeats, originActionId, owner, entityCard);
                }
            }
        }

        private static void ResolveTurnEndEntities(BattleState state, List<string> jobs, DeterministicRandom rng)
        {
            foreach (var id in jobs)
            {
                var entity = state.Entities.Find(e => e.Id == id);
                if (!BattleEntitySystem.IsAvailable(state, entity) || entity.LastActivationOccurrence == state.EntityTurnOccurrence) continue;
                entity.LastActivationOccurrence = state.EntityTurnOccurrence;
                var actionId = entity.Id + ":turn:" + state.EntityTurnOccurrence;
                ResolveEntityAttack(state, entity, entity.Definition.TurnEndAttack, null, actionId, 0, rng);
                if (state.Winner.HasValue || state.IsDraw) break;
            }
        }

        private static void ResolveEntityAttack(BattleState state, BattleEntityInstance entity,
            TriggeredElementalAttackDefinition attack, FighterState selectedTarget, string actionId, long parentEventId,
            DeterministicRandom rng, List<FighterState> sharedPendingDefeats = null, List<FighterState> explicitTargets = null)
        {
            if (attack == null || !BattleEntitySystem.IsAvailable(state, entity)) return;
            var owner = BattleEntitySystem.FindOwner(state, entity);
            var payload = attack.Clone();
            long passiveBonus = payload.DamageBonusBp;
            foreach (var contribution in owner.PassiveContributions)
                if (contribution?.Modifier?.ResolvedTarget == ModifierTarget.EntityDamageDealt &&
                    contribution.Modifier.EntityDefinitionId == entity.Definition.Id)
                    passiveBonus += contribution.Modifier.Amount;
            payload.DamageBonusBp = (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, passiveBonus));
            if (entity.Definition.AttackCoefficientPerDotDealtBp > 0)
                payload.DamageBonusBp = (int)Math.Min(int.MaxValue, (long)payload.DamageBonusBp +
                    (long)Math.Max(0, StatusSystem.GetExplicitFamilyDamageDealtBp(owner, DamageFamily.DamageOverTime)) *
                    entity.Definition.AttackCoefficientPerDotDealtBp / 10000);
            var sourceAttack = StatusSystem.GetEffectiveStats(owner).Attack;
            var targets = explicitTargets != null ? new List<FighterState>(explicitTargets)
                : selectedTarget != null ? new List<FighterState> { selectedTarget }
                : state.OtherTeam(owner.Side).LivingActive();
            if (explicitTargets == null && selectedTarget == null && entity.Definition.ActionTarget == EffectTargetScope.SelectedEnemy && targets.Count > 1)
                targets.RemoveRange(1, targets.Count - 1);
            targets.RemoveAll(t => t == null || !t.IsAlive || t.Health <= 0);
            if (targets.Count == 0) return;
            var started = BattleEntitySystem.Emit(state, BattleEventKind.EntityActionStarted, entity, actionId);
            started.TargetId = targets[0].Id;
            foreach (var t in targets) started.TargetIds.Add(t.Id);
            started.ParentEventId = parentEventId;
            var pending = sharedPendingDefeats ?? new List<FighterState>();
            var isUltimateEntity = entity.IsUltimateOrigin || entity.Definition.IsUltimateOrigin ||
                IsUltimateRootAction(state, actionId);
            var entityCardKind = isUltimateEntity ? CardKind.Ultimate : CardKind.Skill;
            var impactCard = new CardState { Id = actionId, OwnerFighterId = owner.Id, Kind = entityCardKind };
            var impact = new ActionResolutionContext { EventStart = state.Events.Count, ImpactEventStart = state.Events.Count, HitIndex = 1 };
            using var entityImpact = OpenImpact(state, impact, owner, impactCard, TriggeredImpactEffect(payload));
            var contacts = new List<Action>();
            var freezes = new List<Action>();
            foreach (var target in targets)
            {
                if (!BattleEntitySystem.IsAvailable(state, entity)) break;
                if (!target.IsAlive || target.Health <= 0) continue;
                var start = state.Events.Count;
                var card = new CardState { Id = actionId, OwnerFighterId = owner.Id, Kind = entityCardKind };
                var completionIndex = contacts.Count;
                ResolveTriggeredElementalAttack(state, owner, target, payload, card, sourceAttack, 0, parentEventId, rng, pending, contacts, freezes);
                var contacted = StampEntityFacts(state, entity, actionId, start, target.Id);
                if (contacts.Count > completionIndex)
                {
                    var complete = contacts[completionIndex];
                    contacts[completionIndex] = () =>
                    {
                        var childStart = state.Events.Count;
                        complete();
                        if (contacted && target.Health > 0 && BattleEntitySystem.IsAvailable(state, entity))
                            CharacterPassiveRuntime.NotifyEntityHit(state, owner, target, entity.Definition.Id, actionId);
                        if (contacted && target.Health > 0 && BattleEntitySystem.IsAvailable(state, entity))
                            foreach (var status in entity.Definition.OnHitStatuses ?? new List<StatusRecipeDefinition>())
                                if (status != null) ApplyCardUtilityEffectSingle(state, rng, owner, target,
                                    new EffectDefinition { Kind = EffectKind.ApplyStatus, StatusRecipe = status.Clone() }, actionId, isUltimateEntity, cardOrigin: false);
                        StampEntityFacts(state, entity, actionId, childStart);
                    };
                }
            }
            // Capture and commit the whole root hit batch before any reaction can alter a neighbour.
            foreach (var complete in contacts) complete();
            var impactStart = state.Events.Count;
            if (payload.Spread?.Timing == SpreadTiming.Normal) ResolveSpread(state, impact, impact.HitContacts.Values);
            ResolveFinalImpact(state, owner, targets, impactCard, impact.Effect, rng, impact);
            foreach (var defeated in impact.PendingDefeats) if (!pending.Contains(defeated)) pending.Add(defeated);
            StampEntityFacts(state, entity, actionId, impactStart);
            var freezeStart = state.Events.Count;
            foreach (var freeze in freezes) freeze();
            StampEntityFacts(state, entity, actionId, freezeStart);
            ResolveCompletedActionOutputs(state, actionId, includeCastAbility: false);
            if (sharedPendingDefeats == null)
            {
                ApplyPendingDefeats(state, pending, actionId, owner);
                CheckOutcome(state);
            }
            var ended = BattleEntitySystem.Emit(state, BattleEventKind.EntityActionEnded, entity, actionId);
            ended.ParentEventId = parentEventId;
            if (!state.Entities.Exists(e => e.Id == entity.Id)) ended.Entity = null;

            var hostileTargets = targets.FindAll(t => t != null && t.Side != owner.Side);
            if (owner.IsAlive && hostileTargets.Count > 0 && !actionId.Contains(":counter:"))
            {
                var entityCard = new CardState
                {
                    Id = actionId,
                    OwnerFighterId = owner.Id,
                    Kind = entityCardKind,
                    Category = CardCategory.Attack,
                    EffectCategory = CardCategory.Attack,
                    TargetScope = hostileTargets.Count > 1 || entity.Definition.ActionTarget == EffectTargetScope.AllEnemies
                        ? EffectTargetScope.AllEnemies : EffectTargetScope.SelectedEnemy,
                    Rank = 1
                };
                ResolveStanceCounters(state, owner, hostileTargets, entityCard, rng, triggeredByDamage: true);
                ResolvePendingPassiveCastAbilities(state, actionId);
                if (sharedPendingDefeats == null)
                {
                    FinalizeAllPendingDefeats(state, hostileTargets, pending, actionId, owner, entityCard);
                    CheckOutcome(state);
                }
            }
            else
            {
                ResolvePendingPassiveCastAbilities(state, actionId);
            }
        }

        private static bool IsUltimateRootAction(BattleState state, string actionId)
        {
            if (state == null || string.IsNullOrEmpty(actionId)) return false;
            var rootId = actionId;
            var followupIdx = rootId.IndexOf(":followup:", StringComparison.Ordinal);
            if (followupIdx > 0) rootId = rootId.Substring(0, followupIdx);
            return state.Events.FindLast(e => e.Kind == BattleEventKind.CardPlayed && e.CardId == rootId)?.Card?.Kind == CardKind.Ultimate;
        }

        private static bool StampEntityFacts(BattleState state, BattleEntityInstance entity, string actionId, int start, string targetId = null)
        {
            var contacted = false;
            for (var index = start; index < state.Events.Count; index++)
            {
                var fact = state.Events[index];
                if (fact.RootActionId == null) fact.RootActionId = actionId;
                if (string.IsNullOrEmpty(fact.EntityId))
                {
                    fact.EntityId = entity.Id;
                    fact.EntityOwnerFighterId = entity.OwnerFighterId;
                    fact.EntityDefinitionId = entity.Definition.Id;
                }
                if (fact.Kind == BattleEventKind.DamageApplied && fact.SourceId == entity.OwnerFighterId &&
                    fact.CardId == actionId && fact.DamageOrigin == ElementalDamageOrigin.TriggeredAttack && fact.EntityId == entity.Id)
                {
                    fact.DamageOrigin = ElementalDamageOrigin.Summon;
                    if (fact.TargetId == targetId && fact.Amount > 0) contacted = true;
                }
            }
            return contacted;
        }

        internal static void ApplyEntityDepletionReward(BattleState state, BattleEntityInstance entity, string rootActionId)
        {
            var owner = BattleEntitySystem.FindOwner(state, entity);
            var recipe = entity.Definition.DepletedStatus;
            if (owner == null || recipe == null) return;
            foreach (var target in state.Team(owner.Side).Fighters)
            {
                if (!EntityTargetMatches(owner, target, entity.Definition.DepletedTargets)) continue;
                ApplyCardUtilityEffectSingle(state, state.ActiveRandom, owner, target,
                    new EffectDefinition { Kind = EffectKind.ApplyStatus, StatusRecipe = recipe.Clone() }, rootActionId, false, cardOrigin: false);
            }
        }

        internal static bool EntityTargetMatches(FighterState owner, FighterState target, PassiveTargetFilter filter)
        {
            if (target == null || owner == null || filter == null || !target.IsAlive || target.Health <= 0 ||
                target.IsReserve && !filter.IncludeReserve || !filter.IncludeOwner && owner.Id == target.Id) return false;
            if (filter.Relation == PassiveRelation.Self && owner.Id != target.Id ||
                filter.Relation == PassiveRelation.Allies && owner.Side != target.Side ||
                filter.Relation == PassiveRelation.Enemies && owner.Side == target.Side) return false;
            return (string.IsNullOrEmpty(filter.AttributeId) || target.Definition.AttributeId == filter.AttributeId) &&
                (string.IsNullOrEmpty(filter.TraitId) || target.HasTrait(filter.TraitId)) &&
                (string.IsNullOrEmpty(filter.SeriesId) || target.Definition.SeriesId == filter.SeriesId) &&
                (string.IsNullOrEmpty(filter.FamilyId) || target.Definition.FamilyId == filter.FamilyId);
        }

        internal static void QueueEntityReactionFollowUps(BattleState state, FighterState source, FighterState target,
            string rootActionId, long parentEventId)
        {
            if (state == null || source == null || target == null || state.ResolvingEntityReaction) return;
            if (state.EntityReactionJobs == null) state.EntityReactionJobs = new List<EntityReactionJob>();
            foreach (var entity in state.Entities)
                if (entity.Side == source.Side && entity.Definition.ReactionFollowUp != null && BattleEntitySystem.IsAvailable(state, entity) &&
                    !state.EntityReactionJobs.Exists(j => j.EntityId == entity.Id && j.ParentEventId == parentEventId))
                    state.EntityReactionJobs.Add(new EntityReactionJob { EntityId = entity.Id, TargetId = target.Id,
                        RootActionId = rootActionId, ParentEventId = parentEventId });
        }

        internal static void FlushEntityReactionFollowUps(BattleState state, DeterministicRandom rng, List<FighterState> pendingDefeats)
        {
            if (state == null || state.ResolvingEntityReaction) return;
            var passiveJobs = new List<PassiveFact>(state.ElementalPassiveJobs);
            state.ElementalPassiveJobs.Clear();
            var jobs = new List<EntityReactionJob>(state.EntityReactionJobs);
            if (jobs.Count == 0 && passiveJobs.Count == 0) return;
            state.EntityReactionJobs.Clear();
            state.ResolvingEntityReaction = true;
            var previousBatch = state.BatchedPassiveEntityFollowUps;
            var batch = new List<BatchedPassiveEntityFollowUp>();
            state.BatchedPassiveEntityFollowUps = batch;
            try
            {
                foreach (var fact in passiveJobs) CharacterPassiveRuntime.NotifyElementalReaction(state, fact);
                state.BatchedPassiveEntityFollowUps = previousBatch;
                ExecuteBatchedPassiveEntityFollowUps(state, batch, pendingDefeats);

                // Group ReactionFollowUp jobs per entity so each summon attacks all qualifying targets once together.
                var entityGroups = new List<List<EntityReactionJob>>();
                var groupByEntity = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var job in jobs)
                {
                    if (!groupByEntity.TryGetValue(job.EntityId, out var idx))
                    {
                        idx = entityGroups.Count;
                        groupByEntity[job.EntityId] = idx;
                        entityGroups.Add(new List<EntityReactionJob>());
                    }
                    entityGroups[idx].Add(job);
                }
                foreach (var group in entityGroups)
                {
                    var first = group[0];
                    var entity = state.Entities.Find(e => e.Id == first.EntityId);
                    if (!BattleEntitySystem.IsAvailable(state, entity)) continue;
                    var targets = new List<FighterState>();
                    var seenTargets = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var job in group)
                    {
                        if (!seenTargets.Add(job.TargetId)) continue;
                        var target = state.Player.FindFighter(job.TargetId) ?? state.Opponent.FindFighter(job.TargetId);
                        if (target != null && target.IsAlive && target.Health > 0) targets.Add(target);
                    }
                    if (targets.Count == 0) continue;
                    ResolveEntityAttack(state, entity, entity.Definition.ReactionFollowUp, null,
                        (first.RootActionId ?? entity.Id) + ":followup:" + first.ParentEventId + ":" + entity.Id,
                        first.ParentEventId, rng, pendingDefeats, targets);
                }
            }
            finally
            {
                state.BatchedPassiveEntityFollowUps = previousBatch;
                state.ResolvingEntityReaction = false;
            }
        }

        private static void FlushCompletedElementalPassives(BattleState state, string rootActionId)
        {
            if (state.ResolvingEntityReaction) return;
            var jobs = state.ElementalPassiveJobs.FindAll(f => f.RootActionId == rootActionId);
            if (jobs.Count == 0) return;
            state.ElementalPassiveJobs.RemoveAll(f => f.RootActionId == rootActionId);
            state.ResolvingEntityReaction = true;
            var previousBatch = state.BatchedPassiveEntityFollowUps;
            var batch = new List<BatchedPassiveEntityFollowUp>();
            state.BatchedPassiveEntityFollowUps = batch;
            try
            {
                foreach (var fact in jobs) CharacterPassiveRuntime.NotifyElementalReaction(state, fact);
                state.BatchedPassiveEntityFollowUps = previousBatch;
                ExecuteBatchedPassiveEntityFollowUps(state, batch, null);
            }
            finally
            {
                state.BatchedPassiveEntityFollowUps = previousBatch;
                state.ResolvingEntityReaction = false;
            }
        }
    }
}
