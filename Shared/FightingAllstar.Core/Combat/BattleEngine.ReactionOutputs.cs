using System;
using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    public static partial class BattleEngine
    {
        private static void ResolveReactionOutput(BattleState state, FighterState source, CardState card,
            ElementalContactCommit contact, ElementalActionContext context, List<FighterState> pendingDefeats)
        {
            var id = contact.Decision?.Reaction.Id ?? ElementalReactionId.None;
            if (contact.Decision?.Reaction.AfterActionBarrier != null)
            {
                QueueReactionBarrier(state, source, card, contact);
                return;
            }
            if (context.DeferOutputs && IsFinalElementalOutput(id))
            {
                if (!context.FinalOutputs.Contains(contact)) context.FinalOutputs.Add(contact);
                return;
            }
            if (ElementalRuleSet.IsAdditionalDamageReaction(id) && CombatPolicySystem.IsAdditionalDamageImmune(contact.Target))
                return;
            switch (id)
            {
                case ElementalReactionId.Overload:
                    ResolveOverload(state, source, card, contact, context, pendingDefeats);
                    break;
                case ElementalReactionId.Shatter:
                    ResolveSingleReactionHit(state, source, card, contact, context, pendingDefeats);
                    break;
                case ElementalReactionId.Freeze:
                    if (!context.DeferredFreezes.Exists(item => item.Target.Id == contact.Target.Id))
                        context.DeferredFreezes.Add(contact);
                    break;
                case ElementalReactionId.ElectroCharged:
                    var electroChargedActive = ApplyElementalReactionStatus(state, source, contact.Target, card, contact, ElementalReactionId.ElectroCharged) ||
                        contact.Target.ElementStatuses.HasReaction(ElementalReactionId.ElectroCharged);
                    if (electroChargedActive)
                        SpreadElectroCharged(state, source, contact.Target, card, contact);
                    break;
                case ElementalReactionId.Burning:
                    ApplyElementalReactionStatus(state, source, contact.Target, card, contact, ElementalReactionId.Burning);
                    break;
                case ElementalReactionId.Superconduct:
                    foreach (var recipient in state.Team(contact.Target.Side).LivingActive())
                    {
                        if (recipient.Health <= 0 || Math.Abs(recipient.FormationSlot - contact.Target.FormationSlot) > 1 ||
                            !context.ReactionDamageRecipients.Add(recipient.Id + ":" + id)) continue;
                        var reaction = contact.Decision.Reaction;
                        var policy = StatusSystem.BuildDamagePolicy(source, recipient, DamageFamily.ElementalReaction);
                        ElementalReactionRules.ConfigureReactionDamagePolicy(policy, reaction.Id);
                        policy.CannotCrit = policy.CannotBlock = true;
                        policy.DamageCap = state.ElementalRules.ReactionDamageCap;
                        ElementalReactionRules.ApplyElementPolicy(policy, reaction.OutputElement, source, recipient, state.ElementalRules);
                        ApplyCadenceReactionBonuses(policy, source, context, contact);
                        var damage = DamageResolver.Resolve(new DamagePacket { BaseAmount = ElementalReactionRules.LevelDamage(source, state.ElementalRules),
                            CoefficientBp = ElementalReactionRules.ScaleReactionCoefficientBp(reaction.AttackCoefficientBp, source, reaction.Id), Policy = policy },
                            StatusSystem.GetEffectiveStats(source), StatusSystem.GetEffectiveStats(recipient),
                            recipient.Health, recipient.Shield, -1, -1);
                        var policyReceipt = CombatPolicySystem.PrepareIncomingDamage(state, source, recipient, damage, policy, card.Id);
                        if (!recipient.CannotDie) recipient.Health = damage.RemainingHealth;
                        recipient.Shield = damage.RemainingShield;
                        var damageStatusesBefore = recipient.Statuses.Instances.ConvertAll(s => s.Clone());
                        ConsumeBarrierShield(recipient, damage.ShieldLost);
                        var freezeBroken = damage.CalculatedDamage > 0 && StatusSystem.BreakFreezeOnAttack(recipient);
                        AddEvent(state, BattleEventKind.DamageApplied, source.Id, recipient.Id, card.Id, damage.CalculatedDamage, "Superconduct");
                        var evt = state.Events[state.Events.Count - 1];
                        SetElementalFacts(evt, contact, card.Id);
                        evt.DamageOrigin = ElementalDamageOrigin.Reaction;
                        evt.DamageElement = ElementId.Cryo;
                        evt.HealthAfter = recipient.Health;
                        evt.ShieldAfter = recipient.Shield;
                        evt.HealthLost = recipient.CannotDie ? 0 : damage.HealthLost;
                        evt.ShieldLost = damage.ShieldLost;
                        evt.FormulaDamage = damage.FormulaDamage;
                        evt.ConstructAbsorbed = damage.ConstructAbsorbed;
                        evt.WasEndured = damage.WasEndured;
                        evt.WasDamageImmune |= damage.WasDamageImmune;
                        evt.StatusesAfter = recipient.Statuses.Instances.ConvertAll(s => s.Clone());
                        CharacterPassiveRuntime.RecordStatusRemovals(state, source, recipient, damageStatusesBefore,
                            StatusRemovalReason.Broken, card.Id);
                        CombatPolicySystem.NotifyDamageCommitted(state, source, recipient, damage, policyReceipt, card.Id);
                        if (freezeBroken) QueueShatter(state, recipient, evt, context);
                        if (!damage.WasDamageImmune)
                            ApplyElementalReactionStatus(state, source, recipient, card, contact, ElementalReactionId.Superconduct);
                        if (recipient.Health <= 0 && !recipient.CannotDie && !pendingDefeats.Contains(recipient)) pendingDefeats.Add(recipient);
                    }
                    break;
            }
            CharacterPassiveRuntime.Refresh(state);
        }

        private static void ResolveSingleReactionHit(BattleState state, FighterState source, CardState card,
            ElementalContactCommit contact, ElementalActionContext context, List<FighterState> pendingDefeats)
        {
            var target = contact.Target;
            if (target.Health <= 0 || !target.IsAlive) return;
            var reaction = contact.Decision.Reaction;
            var policy = StatusSystem.BuildDamagePolicy(source, target, DamageFamily.ElementalReaction);
            ElementalReactionRules.ConfigureReactionDamagePolicy(policy, reaction.Id);
            policy.CannotCrit = policy.CannotBlock = true;
            policy.DamageCap = state.ElementalRules.ReactionDamageCap;
            ElementalReactionRules.ApplyElementPolicy(policy, reaction.OutputElement, source, target, state.ElementalRules);
            ApplyCadenceReactionBonuses(policy, source, context, contact);
            var scaledCoefficientBp = ElementalReactionRules.ScaleReactionCoefficientBp(reaction.AttackCoefficientBp, source, reaction.Id);
            var damage = DamageResolver.Resolve(new DamagePacket {
                BaseAmount = ElementalReactionRules.LevelDamage(source, state.ElementalRules),
                CoefficientBp = scaledCoefficientBp, Policy = policy },
                StatusSystem.GetEffectiveStats(source), StatusSystem.GetEffectiveStats(target),
                target.Health, target.Shield, -1, -1);
            var policyReceipt = CombatPolicySystem.PrepareIncomingDamage(state, source, target, damage, policy, card.Id);
            if (!target.CannotDie) target.Health = damage.RemainingHealth;
            target.Shield = damage.RemainingShield;
            var damageStatusesBefore = target.Statuses.Instances.ConvertAll(s => s.Clone());
            ConsumeBarrierShield(target, damage.ShieldLost);
            AddEvent(state, BattleEventKind.DamageApplied, source.Id, target.Id, card.Id, damage.CalculatedDamage, reaction.Id.ToString());
            var evt = state.Events[state.Events.Count - 1];
            SetElementalFacts(evt, contact, card.Id);
            evt.DamageOrigin = ElementalDamageOrigin.Reaction;
            evt.DamageElement = reaction.OutputElement;
            evt.HealthAfter = target.Health;
            evt.ShieldAfter = target.Shield;
            evt.HealthLost = target.CannotDie ? 0 : damage.HealthLost;
            evt.ShieldLost = damage.ShieldLost;
            evt.FormulaDamage = damage.FormulaDamage;
            evt.ConstructAbsorbed = damage.ConstructAbsorbed;
            evt.WasEndured = damage.WasEndured;
            evt.WasDamageImmune |= damage.WasDamageImmune;
            evt.StatusesAfter = target.Statuses.Instances.ConvertAll(s => s.Clone());
            CharacterPassiveRuntime.RecordStatusRemovals(state, source, target, damageStatusesBefore,
                StatusRemovalReason.Broken, card.Id);
            CombatPolicySystem.NotifyDamageCommitted(state, source, target, damage, policyReceipt, card.Id);
            if (target.Health <= 0 && !target.CannotDie && !pendingDefeats.Contains(target)) pendingDefeats.Add(target);
            // Terminal damage does not trigger lifesteal, reflect or another attack/reaction chain.
        }

        // Freeze settles only after every damage packet and authored/passive follow-up of this action.
        // Otherwise later hits in the same action immediately shatter the Freeze that they just triggered.
        private static void ResolveDeferredFreezes(BattleState state, FighterState source, CardState card, ElementalActionContext context)
        {
            if (context.DeferredFreezes.Count == 0) return;
            var previousMaxHealth = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var contact in context.DeferredFreezes)
            {
                if (!contact.Target.IsAlive || contact.Target.Health <= 0) continue;
                previousMaxHealth[contact.Target.Id] = StatusSystem.GetEffectiveStats(contact.Target).MaxHealth;
                ApplyReactionStatus(state, source, contact.Target, card, contact, StatusSystem.FreezeRecipeId);
            }
            context.DeferredFreezes.Clear();
            CharacterPassiveRuntime.Refresh(state, previousMaxHealthOverrides: previousMaxHealth);
        }

        private static void SpreadElectroCharged(BattleState state, FighterState source, FighterState start,
            CardState card, ElementalContactCommit contact)
        {
            var visited = new HashSet<string> { start.Id };
            var queue = new Queue<FighterState>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var origin = queue.Dequeue();
                foreach (var neighbor in state.Team(start.Side).LivingActive())
                {
                    if (neighbor.Health <= 0 || Math.Abs(neighbor.FormationSlot - origin.FormationSlot) != 1 ||
                        !neighbor.ElementStatuses.Has(ElementId.Hydro) || !visited.Add(neighbor.Id)) continue;
                    queue.Enqueue(neighbor);
                    var chargedRule = (state.ElementalRules ?? ElementalRuleSet.CreateDefault())
                        .GetReactionOrDefault(ElementalReactionId.ElectroCharged).Clone();
                    var spread = new ElementalContactCommit { Target = neighbor, SourceAttack = contact.SourceAttack,
                        ParentEventId = contact.ParentEventId, HitIndex = contact.HitIndex, HitCount = contact.HitCount,
                        CombinedDotDamageDealtSnapshotBp = contact.CombinedDotDamageDealtSnapshotBp,
                        DotDamageSnapshotCaptured = contact.DotDamageSnapshotCaptured,
                        Decision = new ElementalReactionDecision { IncomingElement = ElementId.Electro, Reaction = chargedRule } };
                    AddEvent(state, BattleEventKind.ElementalReactionTriggered, source.Id, neighbor.Id, card.Id, 10000, "Electro-Charged spread");
                    var evt = state.Events[state.Events.Count - 1];
                    spread.ReactionEventId = evt.Id;
                    evt.ElementalReactionStatusAlreadyActive = neighbor.ElementStatuses.HasReaction(ElementalReactionId.ElectroCharged);
                    SetElementalFacts(evt, spread, card.Id);
                    evt.SourceId = source.Id;
                    evt.TargetIds.Add(origin.Id); // Public animation origin for the electrify arc.
                    evt.DamageElement = ElementId.Hydro;
                    evt.TriggerElement = ElementId.Electro;
                    ApplyElementalReactionStatus(state, source, neighbor, card, spread, ElementalReactionId.ElectroCharged);
                }
            }
        }

        private static bool ApplyReactionStatus(BattleState state, FighterState source, FighterState target,
            CardState card, ElementalContactCommit contact, string recipeId) =>
            ApplyReactionStatus(state, source, target, card, contact, GenshinStatusRecipes.CreateOutputs().Find(r => r.Id == recipeId));

        private static bool ApplyReactionStatus(BattleState state, FighterState source, FighterState target,
            CardState card, ElementalContactCommit contact, StatusRecipeDefinition recipe, long resolvedDamage = 0)
        {
            if (target.Health <= 0) return false;
            if (recipe == null || !source.IsAlive && StatusSystem.EndsOnOwnerDefeat(recipe, EffectOrigin.Unspecified)) return false;
            var recipeId = recipe.Id;
            var order = state.Events.Count + 1;
            var shieldBefore = target.Shield;
            var hadElementStatuses = target.ElementStatuses?.HasAny == true;
            var sourceStats = StatusSystem.GetEffectiveStats(source);
            var result = StatusSystem.Apply(target, source.Id, source.Side, recipe, "reaction:" + order,
                card.Id, order, new StatusSnapshot { SourceAttack = sourceStats.Attack, ResolvedDamage = resolvedDamage,
                    FixedAmount = recipeId == "status.reaction.charged" ? ElementalReactionRules.LevelDamage(source, state.ElementalRules) : 0,
                    SourceDefense = sourceStats.Defense, SourceMaxHealth = sourceStats.MaxHealth, SourceStats = sourceStats,
                    TriggeringHealthDamage = contact.HealthDamage },
                skipNextDurationClock: recipe.DurationClock == StatusDurationClock.TargetTurnEnd && target.Side == state.ActingSide ||
                    recipe.DurationClock == StatusDurationClock.SourceTurnEnd && source.Side == state.ActingSide);
            if (!result.Accepted)
            {
                if (recipeId == "status.debuff.freeze")
                {
                    var reactionEvent = state.Events.FindLast(e => e.Kind == BattleEventKind.ElementalReactionTriggered &&
                        e.CardId == card.Id && e.TargetId == target.Id && e.ElementalReaction == ElementalReactionId.Freeze);
                    if (reactionEvent != null) reactionEvent.ReactionOutputBlocked = true;
                }
                AddEvent(state, BattleEventKind.StatusImmuned, source.Id, target.Id, card.Id, 0, result.Reason);
                return false;
            }
            var barrier = GrantBarrierShield(target, recipe, result.Instance);
            AddEvent(state, BattleEventKind.StatusApplied, source.Id, target.Id, card.Id, 1, recipeId);
            var evt = state.Events[state.Events.Count - 1];
            SetElementalFacts(evt, contact, card.Id);
            evt.StatusInstanceId = result.Instance.InstanceId;
            evt.StatusRecipeId = recipeId;
            evt.StatusOutcome = result.Outcome;
            evt.StatusesAfter = target.Statuses.Instances.ConvertAll(s => s.Clone());
            if (hadElementStatuses && target.ElementStatuses?.HasAny != true)
            {
                evt.ElementStatusesAfter = target.ElementStatuses.Instances.ConvertAll(s => s.Clone());
                evt.ElementalReactionStatusesAfter = target.ElementStatuses.ReactionStatuses.ConvertAll(s => s.Clone());
            }
            if (barrier != 0 || shieldBefore != target.Shield) { evt.ShieldAfter = target.Shield; evt.ShieldChanged = true; }
            return true;
        }

        private static bool ApplyElementalReactionStatus(BattleState state, FighterState source, FighterState target,
            CardState card, ElementalContactCommit contact, ElementalReactionId reaction)
        {
            if (target == null || target.Health <= 0 || source == null) return false;
            if (BattleFieldSystem.IsImmuneToReaction(state, target, reaction) ||
                CombatPolicySystem.IsAdditionalDamageImmune(target) ||
                target.Statuses.Instances.Exists(s => s?.Recipe != null &&
                    (s.Recipe.DebuffImmunity || s.Recipe.ImmuneReactions?.Contains(reaction) == true)))
            {
                if (contact?.ReactionEventId > 0)
                {
                    var reactionEvent = state.Events.Find(candidate => candidate.Id == contact.ReactionEventId);
                    if (reactionEvent != null) reactionEvent.ReactionOutputBlocked = true;
                }
                AddEvent(state, BattleEventKind.StatusImmuned, source.Id, target.Id, card?.Id, 0,
                    "Immune to elemental reaction: " + reaction);
                return false;
            }
            var order = state.Events.Count + 1;
            var instanceId = "reaction:" + order;
            var reactionRule = contact?.Decision?.Reaction?.Id == reaction
                ? contact.Decision.Reaction
                : (state.ElementalRules ?? ElementalRuleSet.CreateDefault()).GetReactionOrDefault(reaction);
            var levelBaseDamage = ElementalReactionRules.LevelDamage(source, state.ElementalRules);
            var fixedDamage = reaction == ElementalReactionId.ElectroCharged || reaction == ElementalReactionId.Burning
                ? levelBaseDamage : 0;
            var dotDamageDealtSnapshotBp = (reaction == ElementalReactionId.ElectroCharged || reaction == ElementalReactionId.Burning) &&
                contact?.DotDamageSnapshotCaptured == true
                ? (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, contact.CombinedDotDamageDealtSnapshotBp)) : -1;
            if (!target.ElementStatuses.ApplyReaction(reaction, source.Id, instanceId,
                contact?.SourceAttack ?? StatusSystem.GetEffectiveStats(source).Attack, fixedDamage,
                skipNextDurationClock: target.Side == state.ActingSide,
                dotDamageDealtSnapshotBp: dotDamageDealtSnapshotBp,
                rule: reactionRule)) return false;

            if (contact?.ReactionEventId > 0)
            {
                var reactionEvent = state.Events.Find(candidate => candidate.Id == contact.ReactionEventId);
                if (reactionEvent != null) reactionEvent.ElementalReactionStatusApplied = true;
            }

            AddEvent(state, BattleEventKind.ElementStatusesChanged, source.Id, target.Id, card?.Id, 0,
                "Elemental reaction status applied.");
            var evt = state.Events[state.Events.Count - 1];
            if (contact != null) SetElementalFacts(evt, contact, card?.Id);
            evt.StatusInstanceId = instanceId;
            evt.StatusRecipeId = target.ElementStatuses.ReactionStatuses.Find(status => status.InstanceId == instanceId)?.RecipeId;
            evt.ElementStatusesAfter = target.ElementStatuses.Instances.ConvertAll(s => s.Clone());
            evt.ElementalReactionStatusesAfter = target.ElementStatuses.ReactionStatuses.ConvertAll(s => s.Clone());
            return true;
        }
    }
}
