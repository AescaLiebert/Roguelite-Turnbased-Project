using System;
using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    public static partial class BattleEngine
    {
        private static void ApplyExternalStanceChildren(BattleState state, DeterministicRandom rng,
            FighterState source, FighterState parentFighter, StatusInstance parent, string actionId, bool ultimate, bool cardOrigin)
        {
            foreach (var child in parent.Recipe.StanceChildren ?? new List<StanceChildDefinition>())
            {
                if (child == null || child.Target == EffectTargetScope.Self) continue;
                var context = new CardEffectContext { Battle = state, EffectOwner = parentFighter, Actor = parentFighter,
                    SelectedTarget = parentFighter };
                foreach (var recipient in CardEffectSystem.ResolveTargets(child.Target, context))
                {
                    if (!parentFighter.Statuses.Instances.Contains(parent)) return;
                    ApplyCardUtilityEffectSingle(state, rng, source, recipient,
                        new EffectDefinition { Kind = EffectKind.ApplyStatus, StatusRecipe = child.ToRecipe() }, actionId, ultimate,
                        parentStanceInstanceId: parent.InstanceId, parentStanceFighterId: parentFighter.Id, cardOrigin: cardOrigin);
                }
            }
        }

        // Cross-fighter stance children and transfer partners require battle-wide cleanup.
        // Repeat until linked removals have propagated across every fighter.
        internal static void ReconcileStanceLinks(BattleState state)
        {
            if (state == null) return;
            bool changed;
            do
            {
                changed = false;
                foreach (var team in new[] { state.Player, state.Opponent })
                foreach (var fighter in team.Fighters)
                {
                    var before = fighter.Statuses.Instances.ConvertAll(s => s.Clone());
                    var oldMaximum = Math.Max(1, StatusSystem.GetEffectiveStats(fighter).MaxHealth);
                    var removed = false;
                    foreach (var status in before)
                    {
                        if (status.TransferLinks?.Exists(link =>
                        {
                            var partner = FindFighter(state, link.FighterId);
                            return partner?.IsAlive != true || partner.Health <= 0 ||
                                !partner.Statuses.Instances.Exists(s => s.InstanceId == link.InstanceId);
                        }) == true)
                        {
                            removed |= fighter.Statuses.RemoveInstance(status.InstanceId);
                            continue;
                        }
                        if (string.IsNullOrEmpty(status.ParentFighterId)) continue;
                        var parentFighter = FindFighter(state, status.ParentFighterId);
                        if (parentFighter?.IsAlive == true && parentFighter.Health > 0 &&
                            parentFighter.Statuses.Instances.Exists(s => s.InstanceId == status.ParentInstanceId)) continue;
                        removed |= fighter.Statuses.RemoveInstance(status.InstanceId);
                    }
                    if (!removed) continue;
                    changed = true;
                    StatusSystem.RescaleCurrentHealthForMaxHealthChange(fighter, oldMaximum);
                    RemoveExpiredBarrierShield(fighter, before);
                    // The authoritative status snapshot below carries the cleanup. A diagnostic
                    // sentence here is surfaced as floating combat text by playback.
                    AddEvent(state, BattleEventKind.StatusRemoved, fighter.Id, fighter.Id, null, 0, null);
                    var fact = state.Events[state.Events.Count - 1];
                    fact.StatusesAfter = fighter.Statuses.Instances.ConvertAll(s => s.Clone());
                    fact.ShieldAfter = fighter.Shield;
                    fact.ShieldChanged = true;
                    CharacterPassiveRuntime.RecordStatusRemovals(state, fighter, fighter, before, StatusRemovalReason.Broken, null);
                }
            } while (changed);
        }
    }
}
