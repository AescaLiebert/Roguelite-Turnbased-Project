using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Combat.AI;
using FightingAllstar.Core.Content;

internal static partial class BattlePlaybackChecks
{
    private static StatusRecipeDefinition PriorityTaunt() => new StatusRecipeDefinition {
        Id = "priority-taunt", Behavior = StatusBehavior.Stance | StatusBehavior.Taunt,
        DefaultDuration = 5, DurationClock = StatusDurationClock.TargetTurnEnd,
        Stacking = StatusStackingPolicy.RefreshDuration
    };

    private static BattleState PriorityBattle()
    {
        var state = BattleEngine.Create("taunt-priority", new[] { Fighter("attacker", 100000, 1000), Fighter("ally", 100000, 1000) }, null,
            new[] { Fighter("first", 100000), Fighter("second", 100000), Fighter("third", 100000), Fighter("reserve", 100000) }, null, 8642);
        state.Player.Hand.Clear();
        var owner = state.Player.Fighters[0];
        for (var i = 0; i < 2; i++) state.Player.Hand.Add(new CardState {
            Id = "priority-attack-" + i, OwnerFighterId = owner.Id, SkillId = owner.Definition.Skills[i].Id,
            Rank = 1, Category = CardCategory.Attack, EffectCategory = CardCategory.Attack,
            TargetScope = EffectTargetScope.SelectedEnemy
        });
        for (var i = 0; i < 3; i++) ApplyPriorityTaunt(state.Opponent.Fighters[i], i + 1);
        return state;
    }

    private static StatusApplyResult ApplyPriorityTaunt(FighterState fighter, long order, StatusRecipeDefinition recipe = null) =>
        StatusSystem.Apply(fighter, fighter.Id, fighter.Side, recipe ?? PriorityTaunt(), "priority-" + order, "setup", order);

    private static void TauntPriorityChecks()
    {
        var state = PriorityBattle();
        var team = state.Opponent;
        var first = team.Fighters[0]; var second = team.Fighters[1]; var third = team.Fighters[2];
        Check(CardTargetingSystem.GetActiveTaunter(team) == third, "Newest taunt must beat formation position.");
        Check(team.LivingActive().Select(f => f.Id).SequenceEqual(new[] { first.Id, second.Id, third.Id }), "Taunt must not reorder formation.");
        var restored = SnapshotJson.Deserialize<BattleState>(SnapshotJson.Serialize(state.Clone()));
        Check(CardTargetingSystem.GetActiveTaunter(restored.Opponent).Id == third.Id, "Clone and JSON must preserve taunt priority.");
        var view = BattleProjectionBuilder.Build(state, TeamSide.Player, "priority-check");
        Check(view.OpponentTeam.Fighters.Single(f => f.IsActiveTaunt).FighterId == third.Id &&
            view.OpponentTeam.Fighters.Count(f => f.HasTaunt) == 3, "Public view must distinguish active and waiting taunts.");
        var forecast = ElementalForecast.Build(view, null, new[] { new ElementalForecastAction {
            TargetId = first.Id, Effect = SpreadAttack(SpreadTiming.Normal)
        } });
        Check(forecast.SpreadLines.Single().OriginId == third.Id, "Spread preview must redirect even an older taunting target to the newest taunt.");
        var bypassForecast = ElementalForecast.Build(view, null, new[] { new ElementalForecastAction {
            TargetId = first.Id, IgnoresTaunt = true, Effect = SpreadAttack(SpreadTiming.Normal)
        } });
        Check(bypassForecast.SpreadLines.Single().OriginId == first.Id, "Ignore Taunt must preserve preview targets.");
        var draft = new PlanDraft(state);
        var card = state.Player.Hand[0];
        Check(draft.QueuePlay(card.Id, first.Id, out _), "An active taunt must allow the player to choose another fallback.");
        Check(draft.Actions[0].TargetFighterId == first.Id && draft.LastEvents[0].TargetId == third.Id,
            "Draft intent must keep the chosen target while the preview respects the active taunt.");
        draft.Reset();
        Check(draft.QueuePlay(card.Id, third.Id, out _), "Newest taunt must also be selectable.");
        var situation = BoardAnalyzer.Analyze(state);
        Check(situation.PlayerFighters.Single(f => f.IsActiveTaunt).FighterId == third.Id, "AI analysis must identify the newest taunt.");
        var aiPlan = EnemyAiPlanner.CreatePlan(state);
        Check(aiPlan.Actions.Any(a => !a.IsMove) && aiPlan.Actions.Where(a => !a.IsMove).All(a => a.TargetFighterId == third.Id), "AI attacks must choose only the newest taunt.");

        var refresh = ApplyPriorityTaunt(first, 4);
        Check(refresh.Outcome == StatusApplyOutcome.Refreshed && refresh.Instance.AppliedOrder == 4 &&
            CardTargetingSystem.GetActiveTaunter(team) == first, "Refreshing taunt must reclaim newest priority.");
        var ignored = PriorityTaunt(); ignored.Stacking = StatusStackingPolicy.IgnoreExisting;
        Check(!ApplyPriorityTaunt(third, 5, ignored).Accepted && CardTargetingSystem.GetActiveTaunter(team) == first,
            "Ignored taunts must not steal priority.");
        first.Statuses.RemoveInstance(refresh.Instance.InstanceId);
        Check(CardTargetingSystem.GetActiveTaunter(team) == third, "Removal must restore the previous taunt.");
        third.Statuses.Instances.Single().RemainingDuration = 1;
        StatusSystem.AdvanceOwnerTurn(third);
        Check(CardTargetingSystem.GetActiveTaunter(team) == second, "Expiry must restore the next taunt.");
        ApplyPriorityTaunt(team.Fighters[3], 100);
        Check(CardTargetingSystem.GetActiveTaunter(team) == second, "A reserve's taunt must not take priority.");
        second.Health = 0;
        Check(CardTargetingSystem.GetActiveTaunter(team) == null, "Zero-health fighters must not retain taunt.");

        var childState = PriorityBattle(); var childOwner = childState.Opponent.Fighters[0];
        var parent = new StatusRecipeDefinition { Id = "parent-stance", Behavior = StatusBehavior.Stance,
            DefaultDuration = 5, Stacking = StatusStackingPolicy.RefreshDuration,
            StanceChildren = new List<StanceChildDefinition> { new StanceChildDefinition { Id = "child-taunt", Taunt = true } } };
        var applied = ApplyPriorityTaunt(childOwner, 10, parent);
        Check(CardTargetingSystem.GetActiveTaunter(childState.Opponent) == childOwner, "Child taunts must use the parent's application order.");
        ApplyPriorityTaunt(childState.Opponent.Fighters[1], 11);
        ApplyPriorityTaunt(childOwner, 12, parent);
        Check(CardTargetingSystem.GetActiveTaunter(childState.Opponent) == childOwner, "Refreshing a parent stance must reprioritize child taunts.");
        childOwner.Statuses.RemoveInstance(applied.Instance.InstanceId);
        Check(CardTargetingSystem.GetActiveTaunter(childState.Opponent) == childState.Opponent.Fighters[1], "Removing a parent must remove child taunt priority.");
        ApplyPriorityTaunt(childState.Opponent.Fighters[2], 13);
        StatusSystem.Apply(childState.Opponent.Fighters[2], "attacker", TeamSide.Player,
            new StatusRecipeDefinition { Id = "stun", Polarity = StatusPolarity.Debuff, DefaultDuration = 1 }, "stun", "stun", 14);
        Check(CardTargetingSystem.GetActiveTaunter(childState.Opponent) == childState.Opponent.Fighters[1], "Stance cancellation must restore previous priority.");

        // A second queued hit must resolve against the previous taunt if the newest dies on the first.
        var combat = PriorityBattle(); combat.Opponent.Fighters[2].Health = 1;
        var combatDraft = new PlanDraft(combat);
        foreach (var attack in combat.Player.Hand) Check(combatDraft.QueuePlay(attack.Id, combat.Opponent.Fighters[2].Id, out _), "Both attacks must queue against the current taunt.");
        Check(BattleEngine.TryResolvePlan(combat, combatDraft.BuildPlan("taunt-death"), out var next, out var error), error);
        var hits = next.Events.Where(e => e.Kind == BattleEventKind.DamageApplied && e.SourceId == combat.Player.Fighters[0].Id).ToList();
        Check(hits.Count == 2 && hits[0].TargetId == combat.Opponent.Fighters[2].Id && hits[1].TargetId == combat.Opponent.Fighters[1].Id,
            "Authority must retarget the second hit to the previous living taunt.");
        var display = combat.Clone();
        foreach (var evt in next.Events.Skip(combat.Events.Count)) BattlePlaybackState.Apply(display, evt);
        Check(CardTargetingSystem.GetActiveTaunter(display.Opponent)?.Id == combat.Opponent.Fighters[1].Id, "Playback must agree with authority after taunt death.");

        SameTurnTauntOrderChecks();
        ChosenTargetAfterTauntChecks();
        AbilityOwnershipArchitectureChecks();
        Console.WriteLine("PASS: " + _assertions + " taunt priority, AI, forecast, playback and ability-bypass assertions.");
    }

    private static void ChosenTargetAfterTauntChecks()
    {
        foreach (var ending in new[] { "active", "death", "cancel", "remove" })
        {
            var state = PriorityBattle();
            state.Opponent.Fighters[0].Statuses.Instances.Clear();
            state.Opponent.Fighters[1].Statuses.Instances.Clear();
            var taunter = state.Opponent.Fighters[2];
            var chosen = state.Opponent.Fighters[0];
            var owner = state.Player.Fighters[0];
            if (ending == "death") taunter.Health = 1;
            if (ending == "cancel") owner.Definition.Skills[0].Ranks[0].Effect.KeywordId = "attack.cancel-stance";
            if (ending == "remove")
            {
                taunter.Statuses.Instances[0].Recipe.Behavior = StatusBehavior.Taunt;
                taunter.Statuses.Instances[0].Recipe.Polarity = StatusPolarity.Buff;
                owner.Definition.Skills[0].Ranks[0].Effect.Sequence.Add(new CardEffectStep {
                    Timing = CardEffectTiming.AfterDamage, Effect = new EffectDefinition {
                        Kind = EffectKind.RemoveBuffs, Target = EffectTargetScope.SelectedEnemy }
                });
            }
            var draft = new PlanDraft(state);
            foreach (var attack in state.Player.Hand)
                Check(draft.QueuePlay(attack.Id, chosen.Id, out _), ending + ": chosen fallback must queue despite taunt.");
            var restored = SnapshotJson.Deserialize<BattleState>(SnapshotJson.Serialize(state));
            var plan = SnapshotJson.Deserialize<TurnPlan>(SnapshotJson.Serialize(draft.BuildPlan("chosen-after-" + ending)));
            Check(plan.Actions.All(a => a.TargetFighterId == chosen.Id), ending + ": serialization must preserve the chosen target.");
            Check(BattleEngine.TryResolvePlan(restored, plan, out var next, out var error), error);
            var hits = next.Events.Skip(state.Events.Count).Where(e => e.Kind == BattleEventKind.DamageApplied && e.SourceId == owner.Id).ToList();
            Check(hits.Count == 2 && hits[0].TargetId == taunter.Id && hits[1].TargetId == (ending == "active" ? taunter.Id : chosen.Id),
                ending + ": taunt must override only while active; later actions must return to the chosen fallback.");
        }
    }

    private static void SameTurnTauntOrderChecks()
    {
        var definitions = new[] { Fighter("taunt-a", 100000), Fighter("taunt-b", 100000), Fighter("taunt-c", 100000) };
        foreach (var definition in definitions)
        foreach (var rank in definition.Skills[0].Ranks)
            rank.Effect = new EffectDefinition { Kind = EffectKind.ApplyStatus, Target = EffectTargetScope.Self, StatusRecipe = PriorityTaunt() };
        var state = BattleEngine.Create("same-turn-taunts", definitions, null, new[] { Fighter("enemy", 100000) }, null, 9753);
        state.Player.Hand.Clear();
        foreach (var slot in new[] { 2, 0, 1 })
        {
            var owner = state.Player.Fighters[slot];
            state.Player.Hand.Add(new CardState { Id = "taunt-card-" + slot, OwnerFighterId = owner.Id,
                SkillId = owner.Definition.Skills[0].Id, Rank = 1, Category = CardCategory.Stance, EffectCategory = CardCategory.Stance,
                TargetScope = EffectTargetScope.Self });
        }
        var draft = new PlanDraft(state);
        foreach (var card in state.Player.Hand) Check(draft.QueuePlay(card.Id, card.OwnerFighterId, out _), "Each self-taunt must queue in chosen order.");
        Check(BattleEngine.TryResolvePlan(state, draft.BuildPlan("three-taunts"), out var next, out var error), error);
        Check(CardTargetingSystem.GetActiveTaunter(next.Player)?.Id == state.Player.Fighters[1].Id, "The third taunt in one turn must win regardless of position.");
        next.Player.Fighters[1].Statuses.Instances.Clear();
        Check(CardTargetingSystem.GetActiveTaunter(next.Player)?.Id == state.Player.Fighters[0].Id, "The second taunt must resume when the last ends.");
        next.Player.Fighters[0].Statuses.Instances.Clear();
        Check(CardTargetingSystem.GetActiveTaunter(next.Player)?.Id == state.Player.Fighters[2].Id, "The first taunt must resume after the other two end.");
    }
}
