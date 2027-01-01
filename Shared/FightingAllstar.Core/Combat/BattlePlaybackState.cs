using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    /// <summary>Display-only event reducer. Never submitted back to the battle authority.</summary>
    public static class BattlePlaybackState
    {
        public static BattleState BeforeOpeningDeal(BattleState initial)
        {
            var display = initial.Clone();
            display.Player.Hand.Clear();
            display.Opponent.Hand.Clear();
            display.Entities.Clear();
            BattleEntitySystem.SuppressUnavailableAuras(display);
            display.EntitySequence = display.EntityTurnOccurrence = 0;
            foreach (var fighter in display.Player.Fighters) ClearOpeningFighterState(fighter);
            foreach (var fighter in display.Opponent.Fighters) ClearOpeningFighterState(fighter);
            display.Events.Clear();
            return display;
        }

        private static void ClearOpeningFighterState(FighterState fighter)
        {
            fighter.PowerGauge = 0;
            fighter.PowerGaugeRemainderBp = 0;
            fighter.Shield = 0;
            var oldMaximum = System.Math.Max(1, StatusSystem.GetEffectiveStats(fighter).MaxHealth);
            fighter.Statuses?.Instances.Clear();
            fighter.ElementStatuses?.Instances.Clear();
            fighter.ElementStatuses?.ReactionStatuses.Clear();
            StatusSystem.RescaleCurrentHealthForMaxHealthChange(fighter, oldMaximum);
        }

        public static void Apply(BattleState display, BattleEvent item)
        {
            var source = display.Player.FindFighter(item.SourceId) ?? display.Opponent.FindFighter(item.SourceId);
            var target = display.Player.FindFighter(item.TargetId) ?? display.Opponent.FindFighter(item.TargetId);
            var team = source == null ? null : display.Team(source.Side);
            var oldMaximum = target == null ? 0 : System.Math.Max(1, StatusSystem.GetEffectiveStats(target).MaxHealth);
            ApplyEntityFact(display, item);
            ApplyQueueProgress(display.Execution, item);
            if (target != null && item.ElementStatusesAfter != null)
                target.ElementStatuses.Instances = item.ElementStatusesAfter.ConvertAll(status => status.Clone());
            if (target != null && item.ElementalReactionStatusesAfter != null)
                target.ElementStatuses.ReactionStatuses = item.ElementalReactionStatusesAfter.ConvertAll(status => status.Clone());
            if (target != null && item.ShieldChanged) target.Shield = item.ShieldAfter;
            if (target != null && !string.IsNullOrEmpty(item.PassiveCounterKey))
            {
                var counter = target.PassiveCounters.Find(c => c.Key == item.PassiveCounterKey);
                if (counter == null) target.PassiveCounters.Add(new PassiveCounterState { Key = item.PassiveCounterKey, Value = item.PassiveCounterValueAfter });
                else counter.Value = item.PassiveCounterValueAfter;
            }
            if (source != null && item.PowerGaugeAfter >= 0 && item.Kind != BattleEventKind.PowerGaugeChanged)
                source.PowerGauge = item.PowerGaugeAfter;
            if (source != null && item.PowerGaugeRemainderAfter >= 0 && item.Kind != BattleEventKind.PowerGaugeChanged)
                source.PowerGaugeRemainderBp = item.PowerGaugeRemainderAfter;
            switch (item.Kind)
            {
                case BattleEventKind.TurnPlanCommitted:
                    display.Execution = item.Plan?.Clone();
                    break;
                case BattleEventKind.PowerGaugeChanged:
                    if (target != null) target.PowerGauge = item.PowerGaugeAfter;
                    if (target != null && item.PowerGaugeRemainderAfter >= 0) target.PowerGaugeRemainderBp = item.PowerGaugeRemainderAfter;
                    break;
                case BattleEventKind.CardRemoved:
                    (target == null ? team : display.Team(target.Side))?.Hand.RemoveAll(c => c.Id == item.CardId);
                    break;
                case BattleEventKind.CardRankChanged:
                    var cardTeam = target == null ? team : display.Team(target.Side);
                    CardRules.ApplyRankChange(cardTeam?.Hand.Find(c => c.Id == item.CardId), item);
                    display.Execution?.ApplyRankChange(item);
                    break;
                case BattleEventKind.PassiveStatsChanged:
                    if (target != null)
                    {
                        target.Health = item.HealthAfter;
                        target.PassiveContributions.Clear();
                        foreach (var contribution in item.PassiveContributions) target.PassiveContributions.Add(contribution.Clone());
                    }
                    break;
                case BattleEventKind.TurnStarted:
                    display.ActingSide = item.SourceId == TeamSide.Player.ToString() ? TeamSide.Player : TeamSide.Opponent;
                    display.ActionBudget = item.Amount;
                    break;
                case BattleEventKind.TurnEnded:
                    // Duration changes arrive as authority snapshots, including skipped activation turns.
                    display.CompletedTurnCount++;
                    if (display.ActingSide == TeamSide.Player) display.TurnNumber++;
                    break;
                case BattleEventKind.StatusesChanged:
                    if (target != null && item.StatusesAfter != null)
                        target.Statuses.Instances = item.StatusesAfter.ConvertAll(status => status.Clone());
                    break;
                case BattleEventKind.CardDrawn:
                    if (team != null && item.Card != null && !team.Hand.Exists(c => c.Id == item.CardId))
                        team.Hand.Add(item.Card.Clone());
                    break;
                case BattleEventKind.CardMoved:
                    var moved = team?.Hand.Find(c => c.Id == item.CardId);
                    if (moved != null)
                    {
                        team.Hand.Remove(moved);
                        team.Hand.Insert(System.Math.Max(0, System.Math.Min(item.DestinationIndex, team.Hand.Count)), moved);
                    }
                    break;
                case BattleEventKind.CardPlayed:
                    team?.Hand.RemoveAll(c => c.Id == item.CardId);
                    break;
                case BattleEventKind.CardsMerged:
                    team?.Hand.RemoveAll(c => c.Id == item.ConsumedCardId);
                    var survivor = team?.Hand.Find(c => c.Id == item.CardId);
                    if (survivor != null)
                    { survivor.Rank = item.Amount; if (item.Card != null) { survivor.Category = item.Card.Category; survivor.EffectCategory = item.Card.EffectCategory; survivor.TargetScope = item.Card.TargetScope; } }
                    break;
                case BattleEventKind.DamageApplied:
                    if (item.Amount > 0 && item.DamageOrigin == ElementalDamageOrigin.Card)
                        TurnLedger.RecordAttackContact(display, source, item.TargetId, item.RootActionId ?? item.CardId);
                    if (target != null)
                    {
                        target.Health = item.HealthAfter;
                        target.Shield = item.ShieldAfter;
                        if (item.StatusesAfter != null)
                            target.Statuses.Instances = item.StatusesAfter.ConvertAll(status => status.Clone());
                    }
                    break;
                case BattleEventKind.HealApplied:
                    if (target != null) target.Health = item.HealthAfter;
                    break;
                case BattleEventKind.FighterDefeated:
                    if (source != null)
                    {
                        source.IsAlive = false;
                        source.Health = source.PowerGauge = source.PowerGaugeRemainderBp = source.Shield = 0;
                        source.Statuses?.Instances.Clear();
                        source.ElementStatuses?.Instances.Clear();
                        source.ElementStatuses?.ReactionStatuses.Clear();
                        source.PassiveContributions?.Clear();
                    }
                    break;
                case BattleEventKind.FighterRevived:
                    if (source != null)
                    {
                        source.IsAlive = true;
                        source.IsReserve = false;
                        if (item.DestinationIndex >= 0) source.FormationSlot = item.DestinationIndex;
                        source.Health = item.HealthAfter > 0 ? item.HealthAfter : item.Amount;
                        source.Shield = 0;
                        source.PowerGauge = 0;
                        source.PowerGaugeRemainderBp = 0;
                        source.Statuses?.Instances.Clear();
                        source.ElementStatuses?.Instances.Clear();
                        source.ElementStatuses?.ReactionStatuses.Clear();
                        source.PassiveContributions?.Clear();
                    }
                    break;
                case BattleEventKind.ReserveEntered:
                    if (source != null) { source.IsReserve = false; source.FormationSlot = item.DestinationIndex; }
                    break;
                case BattleEventKind.StatusApplied:
                    if (target != null && item.StatusesAfter != null)
                    { target.Statuses.Instances = item.StatusesAfter.ConvertAll(status => status.Clone()); break; }
                    if (target != null && target.Statuses != null)
                    {
                        var recipeId = item.StatusRecipeId ?? item.Message;
                        var recipe = StandardEffectDatabase.CreateStatusRecipes().Find(r => r.Id == recipeId);
                        var isIndependent = recipe != null && recipe.Stacking == StatusStackingPolicy.IndependentStacks;

                        StatusInstance existing = null;
                        if (!isIndependent && !string.IsNullOrEmpty(item.StatusInstanceId))
                        {
                            existing = target.Statuses.Instances.Find(x => x.InstanceId == item.StatusInstanceId);
                        }
                        else if (!isIndependent && !string.IsNullOrEmpty(recipeId))
                        {
                            existing = target.Statuses.Instances.Find(x => x.RecipeId == recipeId);
                        }

                        if (existing != null)
                        {
                            var addStacks = !isIndependent && (existing.Recipe == null || existing.Recipe.Stacking == StatusStackingPolicy.AddStacks);
                            if (addStacks)
                                existing.StackCount += System.Math.Max(1, item.Amount);
                            else
                                existing.StackCount = System.Math.Max(existing.StackCount, item.Amount);

                            if (existing.Recipe != null && existing.Recipe.MaxStacks > 0)
                                existing.StackCount = System.Math.Min(existing.Recipe.MaxStacks, existing.StackCount);
                            existing.RemainingDuration = existing.Recipe?.DefaultDuration ?? 2;
                        }
                        else
                        {
                            if (isIndependent && recipe != null && recipe.MaxStacks > 0)
                            {
                                var matches = target.Statuses.Instances.FindAll(x => x.RecipeId == recipeId);
                                while (matches.Count >= recipe.MaxStacks)
                                {
                                    target.Statuses.Instances.Remove(matches[0]);
                                    matches.RemoveAt(0);
                                }
                            }

                            target.Statuses.Instances.Add(new StatusInstance
                            {
                                InstanceId = item.StatusInstanceId ?? (target.Id + ":" + recipeId + ":" + (target.Statuses.Instances.Count + 1)),
                                RecipeId = recipeId,
                                Recipe = recipe,
                                SourceFighterId = item.SourceId,
                                TargetFighterId = item.TargetId,
                                StackCount = isIndependent ? 1 : System.Math.Max(1, item.Amount),
                                RemainingDuration = recipe?.DefaultDuration ?? 2
                            });
                        }
                    }
                    break;
                case BattleEventKind.StatusRemoved:
                    if (target != null && item.StatusesAfter != null)
                    { target.Statuses.Instances = item.StatusesAfter.ConvertAll(status => status.Clone()); break; }
                    if (target != null)
                    {
                        if (!string.IsNullOrEmpty(item.StatusInstanceId))
                            target.Statuses.Instances.RemoveAll(x => x.InstanceId == item.StatusInstanceId);
                        else if (item.Message == "Buffs removed.")
                            target.Statuses.Instances.RemoveAll(x => x.Recipe != null && x.Recipe.Polarity == StatusPolarity.Buff);
                        else if (item.Message == "Debuffs cleansed.")
                            target.Statuses.Instances.RemoveAll(x => x.Recipe != null && x.Recipe.Polarity == StatusPolarity.Debuff);
                        else if (!string.IsNullOrEmpty(item.StatusRecipeId))
                            target.Statuses.Instances.RemoveAll(x => x.RecipeId == item.StatusRecipeId);
                        else if (!string.IsNullOrEmpty(item.Message) && item.Message.StartsWith("Status expired: "))
                            target.Statuses.Instances.RemoveAll(x => x.RecipeId == item.Message.Substring("Status expired: ".Length));
                    }
                    break;
            }
            if (target != null && (item.Kind == BattleEventKind.StatusApplied ||
                item.Kind == BattleEventKind.StatusRemoved || item.Kind == BattleEventKind.StatusesChanged ||
                item.Kind == BattleEventKind.DamageApplied && item.StatusesAfter != null))
                StatusSystem.RescaleCurrentHealthForMaxHealthChange(target, oldMaximum);
        }

        private static void ApplyEntityFact(BattleState display, BattleEvent item)
        {
            display.EntityTurnOccurrence = System.Math.Max(display.EntityTurnOccurrence, item.EntityOccurrence);
            if (item.Kind != BattleEventKind.EntityCreated && item.Kind != BattleEventKind.EntityActionStarted &&
                item.Kind != BattleEventKind.EntityActionEnded && item.Kind != BattleEventKind.EntityAbsorbedDamage &&
                item.Kind != BattleEventKind.EntityRemoved) return;
            var entityId = item.EntityId ?? item.Entity?.Id;
            if (string.IsNullOrEmpty(entityId)) return;
            if (item.Entity != null) display.EntitySequence = System.Math.Max(display.EntitySequence, item.Entity.SpawnOrder);
            if (item.Kind == BattleEventKind.EntityRemoved)
            {
                var removed = display.Entities.Find(entity => entity.Id == entityId) ?? item.Entity;
                if (removed != null)
                {
                    var owner = display.Player.FindFighter(removed.OwnerFighterId) ?? display.Opponent.FindFighter(removed.OwnerFighterId);
                    owner?.Statuses?.Instances.RemoveAll(status => status.InstanceId == removed.MarkerStatusInstanceId);
                }
                display.Entities.RemoveAll(entity => entity.Id == entityId);
                return;
            }
            if (item.Entity != null)
            {
                var index = display.Entities.FindIndex(entity => entity.Id == entityId);
                if (index < 0) display.Entities.Add(item.Entity.Clone());
                else display.Entities[index] = item.Entity.Clone();
            }
            else if (item.Kind == BattleEventKind.EntityAbsorbedDamage)
            {
                var entity = display.Entities.Find(candidate => candidate.Id == entityId);
                if (entity != null)
                { entity.Capacity = item.EntityCapacityAfter; entity.MaximumCapacity = item.EntityMaximumCapacity; }
            }
        }

        private static void ApplyQueueProgress(TurnExecutionState execution, BattleEvent item)
        {
            if (execution == null) return;
            if (item.Kind == BattleEventKind.BattleCompleted)
            {
                foreach (var queued in execution.Actions)
                    if (queued.State == PlannedActionState.Pending) queued.State = PlannedActionState.Cancelled;
                return;
            }
            if (string.IsNullOrEmpty(item.CardId)) return;
            if (item.Kind == BattleEventKind.ActionCompleted)
            {
                if (execution.CurrentIndex >= 0 && execution.CurrentIndex < execution.Actions.Count)
                {
                    var current = execution.Actions[execution.CurrentIndex];
                    if (current.Action.CardId == item.CardId && current.State == PlannedActionState.Executing)
                        current.State = PlannedActionState.Completed;
                }
                return;
            }
            if (item.Kind != BattleEventKind.CardPlayed && item.Kind != BattleEventKind.CardMoved &&
                item.Kind != BattleEventKind.ActionFizzled) return;
            for (var i = execution.CurrentIndex + 1; i < execution.Actions.Count; i++)
            {
                var queued = execution.Actions[i];
                if (queued.Action.CardId != item.CardId) continue;
                execution.CurrentIndex = i;
                queued.State = item.Kind == BattleEventKind.ActionFizzled ? PlannedActionState.Fizzled :
                    item.Kind == BattleEventKind.CardMoved ? PlannedActionState.Completed : PlannedActionState.Executing;
                break;
            }
        }
    }
}
