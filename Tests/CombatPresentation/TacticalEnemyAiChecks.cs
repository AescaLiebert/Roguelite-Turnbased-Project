using System;
using System.Linq;
using System.Reflection;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Combat.AI;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;

internal static partial class BattlePlaybackChecks
{
    private static void TacticalEnemyAiChecks()
    {
        TacticalReadyUltimateDenial();
        TacticalBuffedThreat();
        TacticalPlayCreatedMerge();
        TacticalWeakpointSetup();
        TacticalContextualLearning();
    }

    private static void TacticalReadyUltimateDenial()
    {
        var state = BattleEngine.Create("tactical-denial",
            new[] { Fighter("tactical-soft", 1000, 40), Fighter("tactical-carry", 1200, 350), Fighter("tactical-third", 1300, 100) },
            null, new[] { Fighter("tactical-drainer", 1200, 100) }, null, 827, TeamSide.Opponent);
        state.ActionBudget = 1;
        state.Opponent.Hand.Clear();
        state.Player.DeployReserveAfterDefeat = true;
        var softTarget = state.Player.Fighters[0];
        var carry = state.Player.Fighters[1];
        softTarget.Health = 400;
        carry.PowerGauge = CardRules.UltimateGaugeCost;
        var drain = AiCard(state, 1, new EffectDefinition { Kind = EffectKind.Damage, Scaling = StatScaling.Attack,
            CoefficientBp = 8500, PowerGaugeAmount = -3 });
        AiCard(state, 2, new EffectDefinition { Kind = EffectKind.Damage, Scaling = StatScaling.Attack, CoefficientBp = 10000 });
        var profile = new AiPersonalityProfile { NoisePercent = 0 };
        var before = SnapshotJson.Serialize(state);

        var plan = EnemyAiPlanner.CreatePlan(state, profile);
        Check(plan?.Actions.Count == 1 && !plan.Actions[0].IsMove && plan.Actions[0].CardId == drain.Id &&
            plan.Actions[0].TargetFighterId == carry.Id, "AI preferred Pos1 chip damage to denying a dangerous Pos2 ultimate.");
        Check(SnapshotJson.Serialize(state) == before, "Planning mutated committed combat state.");
        Check(BattleEngine.TryResolvePlan(state, plan, out var result, out var error), "Tactical denial plan failed to resolve: " + error);
        Check(result.Player.FindFighter(carry.Id).PowerGauge < CardRules.UltimateGaugeCost, "The chosen play did not deny readiness.");

        var hidden = state.Clone();
        var concealedFighter = hidden.Player.FindFighter(carry.Id);
        concealedFighter.AbilityVariants.Add(new AbilityVariantState { SkillId = "hidden", VariantId = "hidden", Unlocked = true });
        hidden.Player.Hand.Clear();
        hidden.Player.NextCardSequence += 99;
        hidden.RngState += 77;
        hidden.CardRngState += 31;
        var observed = AiPlanningObservation.Create(hidden);
        Check(observed.Player.DeployReserveAfterDefeat, "Planning lost the encounter's reserve deployment rule.");
        Check(observed.Player.Hand.Count == 0 && observed.Player.NextCardSequence == 0 &&
            observed.Player.FindFighter(carry.Id).AbilityVariants.Count == 0, "Planning copied concealed hand or variant state.");
        var privatePermutationPlan = EnemyAiPlanner.CreatePlan(hidden, profile);
        Check(privatePermutationPlan.Actions.Count == 1 && privatePermutationPlan.Actions[0].CardId == plan.Actions[0].CardId &&
            privatePermutationPlan.Actions[0].TargetFighterId == plan.Actions[0].TargetFighterId,
            "Private state and live RNG changed the chosen plan.");

        var expert = new LocalBattleSession(state, passiveOpponent: false, expertOpponent: true).GetSnapshot();
        Check(expert.Events.Any(item => item.Kind == BattleEventKind.CardPlayed && item.CardId == drain.Id && item.TargetId == carry.Id),
            "The Expert session did not commit an immediate answer to the visible ultimate threat.");
    }

    private static void TacticalBuffedThreat()
    {
        var state = BattleEngine.Create("tactical-buffed-target",
            new[] { Fighter("quiet-front", 1000, 100), Fighter("quiet-middle", 1000, 100), Fighter("buffed-threat", 1000, 100) },
            null, new[] { Fighter("threat-reader", 1200, 100) }, null, 830, TeamSide.Opponent);
        state.ActionBudget = 1;
        state.Opponent.Hand.Clear();
        var front = state.Player.Fighters[0];
        var threat = state.Player.Fighters[2];
        front.Health = 750;
        StatusSystem.Apply(threat, threat.Id, threat.Side, new StatusRecipeDefinition
        {
            Id = "test.buffed-threat", Polarity = StatusPolarity.Buff, Behavior = StatusBehavior.Stat,
            DefaultDuration = 3,
            Modifiers = { new StatModifierDefinition { Stat = StatId.Attack, Amount = 160 } }
        }, "test.buffed-threat", null, 1);

        AiCard(state, 1, new EffectDefinition { Kind = EffectKind.Damage, Scaling = StatScaling.Attack, CoefficientBp = 10000 });
        var plan = EnemyAiPlanner.CreatePlan(state, new AiPersonalityProfile { NoisePercent = 0 });
        Check(plan?.Actions.Count == 1 && plan.Actions[0].TargetFighterId == threat.Id,
            "AI preferred Pos1 chip damage to pressure on the visibly buffed Pos3 carry.");
    }

    private static void TacticalPlayCreatedMerge()
    {
        var state = BattleEngine.Create("tactical-merge", new[] { Fighter("tactical-merge-victim", 1400, 80) }, null,
            new[] { Fighter("tactical-merge-owner", 1200, 100) }, null, 841, TeamSide.Opponent);
        state.ActionBudget = 2;
        state.Opponent.Hand.Clear();
        var payoff = AiCard(state, 1, new EffectDefinition { Kind = EffectKind.Damage,
            Scaling = StatScaling.Attack, CoefficientBp = 10000 });
        payoff.Rank = 2;
        state.Opponent.Fighters[0].Definition.Skills[0].Ranks[2].Effect.CoefficientBp = 100000;
        var left = payoff.Clone();
        left.Id = "tactical-merge-left";
        left.Rank = 1;
        state.Opponent.Hand.Add(left);
        var separator = AiCard(state, 2, new EffectDefinition { Kind = EffectKind.Damage,
            Scaling = StatScaling.Attack, CoefficientBp = 6000 });
        var right = left.Clone();
        right.Id = "tactical-merge-right";
        state.Opponent.Hand.Add(right);

        var plan = EnemyAiPlanner.CreatePlan(state, new AiPersonalityProfile { NoisePercent = 0 });
        Check(plan?.Actions.Count == 2 && !plan.Actions[0].IsMove && plan.Actions[0].CardId == separator.Id &&
            !plan.Actions[1].IsMove && plan.Actions[1].CardId == payoff.Id,
            "AI should spend the separator instead of paying for a move and then use the surviving rank-three card.");
        Check(BattleEngine.TryResolvePlan(state, plan, out var result, out var error), "Play-created merge plan failed: " + error);
        Check(result.Events.Any(item => item.Kind == BattleEventKind.CardPlayed && item.CardId == payoff.Id && item.Card.Rank == 3),
            "The second action failed to resolve at the rank created by the first action.");
    }

    private static void TacticalWeakpointSetup()
    {
        var state = BattleEngine.Create("tactical-weakpoint", new[] { Fighter("tactical-weakpoint-victim", 1600, 80) }, null,
            new[] { Fighter("tactical-weakpoint-owner", 1200, 125) }, null, 853, TeamSide.Opponent);
        state.ActionBudget = 2;
        state.Opponent.Hand.Clear();
        var payoff = AiCard(state, 1, new EffectDefinition { Kind = EffectKind.Damage, Scaling = StatScaling.Attack,
            CoefficientBp = 10000, KeywordId = "attack.weakpoint" });
        var setup = AiCard(state, 2, new EffectDefinition { Kind = EffectKind.ApplyStatus, Target = EffectTargetScope.SelectedEnemy,
            StatusRecipe = new StatusRecipeDefinition { Id = "test.tactical.mark", Polarity = StatusPolarity.Debuff, DefaultDuration = 2 } },
            CardCategory.Debuff);

        var plan = EnemyAiPlanner.CreatePlan(state, new AiPersonalityProfile { NoisePercent = 0 });
        Check(plan?.Actions.Count == 2 && plan.Actions[0].CardId == setup.Id && plan.Actions[1].CardId == payoff.Id,
            "AI should apply a qualifying debuff before Weakpoint.");
    }

    private static void TacticalContextualLearning()
    {
        var state = BattleEngine.Create("tactical-memory", new[] { Fighter("memory-target", 2000, 80) }, null,
            new[] { Fighter("memory-owner", 1200, 200) }, null, 861, TeamSide.Opponent);
        state.ActionBudget = 1;
        state.Opponent.Hand.Clear();
        var card = AiCard(state, 1, new EffectDefinition { Kind = EffectKind.Damage, Scaling = StatScaling.Attack, CoefficientBp = 10000 });
        var plan = AiCandidate((card, state.Player.Fighters[0].Id));
        var command = new TurnPlan { Actions = plan.Actions, RequestId = "memory-attack", ExpectedRevision = state.Revision };
        Check(BattleEngine.TryResolvePlan(state, command, out var underperforming, out var error), error);
        var observedHit = underperforming.Events.Skip(state.Events.Count).First(item => item.Kind == BattleEventKind.DamageApplied);
        // Model an impact that dealt substantially less damage than the planner's observation could explain.
        var lostDamage = observedHit.HealthLost / 2;
        observedHit.HealthLost -= lostDamage;
        observedHit.HealthAfter += lostDamage;
        var memoryType = typeof(EnemyAiPlanner).Assembly.GetType("FightingAllstar.Core.Combat.AI.TacticalAdaptation", throwOnError: true);
        var memory = Activator.CreateInstance(memoryType, nonPublic: true);
        const BindingFlags InstanceMethod = BindingFlags.Instance | BindingFlags.NonPublic;
        var observe = memoryType.GetMethod("Observe", InstanceMethod);
        var adjust = memoryType.GetMethod("ScoreAdjustment", InstanceMethod);
        observe.Invoke(memory, new object[] { state, command, underperforming });
        observe.Invoke(memory, new object[] { state, command, underperforming });

        double ForecastAdjustment(BattleState source)
        {
            var observation = AiPlanningObservation.Create(source);
            Check(BattleEngine.TryResolvePlan(observation, command, out var forecast, out var forecastError), forecastError);
            return (double)adjust.Invoke(memory, new object[] { observation, forecast, source.ActingSide });
        }

        Check(ForecastAdjustment(state) < 0, "Repeated comparable underperformance did not lower the contact's value.");
        var owner = state.Opponent.Fighters[0];
        StatusSystem.Apply(owner, owner.Id, owner.Side, new StatusRecipeDefinition
        {
            Id = "test.memory-attack-change", Polarity = StatusPolarity.Buff, Behavior = StatusBehavior.Stat,
            DefaultDuration = 2,
            Modifiers = { new StatModifierDefinition { Stat = StatId.Attack, Amount = 100 } }
        }, "test.memory-attack-change", null, 1);
        Check(ForecastAdjustment(state) == 0, "A new effective-attack context inherited an unrelated penalty.");
    }
}
