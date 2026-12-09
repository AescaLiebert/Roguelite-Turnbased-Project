using System;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;

internal static partial class BattlePlaybackChecks
{
    private static CardState QueueCardFixture(string id, FighterState owner, int slot, int rank = 1) =>
        new CardState { Id = id, OwnerFighterId = owner.Id, SkillId = owner.Definition.Skills[slot - 1].Id,
            Kind = CardKind.Skill, Rank = rank, Category = CardCategory.Attack, EffectCategory = CardCategory.Attack };

    private static void DeckFeedbackQueueChecks()
    {
        FizzledGaugeAndCleanseBypassChecks();
        DisabledCardCheckpointChecks();
        EnemyPlayRealignmentChecks();
        foreach (var side in new[] { TeamSide.Player, TeamSide.Opponent })
        {
            var state = Create(3101, side);
            var team = state.Team(side);
            var expectedOwners = team.LivingActive().AsEnumerable().Reverse()
                .SelectMany(fighter => new[] { fighter.Id, fighter.Id }).ToArray();
            var openingDraws = state.Events.Where(item => item.Kind == BattleEventKind.CardDrawn &&
                team.FindFighter(item.SourceId) != null).Take(expectedOwners.Length).ToList();
            Check(openingDraws.Select(item => item.SourceId).SequenceEqual(expectedOwners),
                "Opening hand must deal Pos3, then Pos2, then Pos1 on both sides.");
            var openingDisplay = BattlePlaybackState.BeforeOpeningDeal(state);
            foreach (var item in state.Events) BattlePlaybackState.Apply(openingDisplay, item);
            Check(openingDisplay.Team(side).Hand.Select(card => card.Id).SequenceEqual(team.Hand.Select(card => card.Id)),
                "Inverted opening order must survive event playback and intervening merges.");
            var owner = team.Fighters[0];
            var other = team.Fighters[1];
            var target = state.OtherTeam(side).Fighters[0];
            team.Hand.Clear();
            team.Hand.Add(QueueCardFixture("queue-first", owner, 2));
            team.Hand.Add(QueueCardFixture("queue-blocked", owner, 1));
            team.Hand.Add(QueueCardFixture("queue-continues", other, 2));
            state.ActionBudget = 3;
            owner.Definition.Skills[1].Ranks[0].Effect.Sequence.Add(new CardEffectStep {
                Timing = CardEffectTiming.AfterAction,
                Effect = new EffectStepDefinition { Kind = EffectKind.ApplyStatus, Target = EffectTargetScope.Self,
                    StatusRecipe = new StatusRecipeDefinition { Id = "queue.stun", Behavior = StatusBehavior.Disable,
                        Polarity = StatusPolarity.Debuff, DisableMask = CardCategoryMask.AllCards, DefaultDuration = 2 } } });
            var draft = new PlanDraft(state);
            foreach (var card in team.Hand)
                Check(draft.QueuePlay(card.Id, target.Id, out var draftError), draftError);
            var plan = draft.BuildPlan("queue-stun:" + side);
            Check(TurnExecutionState.TryCreate(state, plan, out var frozen, out var freezeError), freezeError);
            plan.Actions[0].CardId = "mutated-input";
            Check(frozen.Actions[0].Action.CardId == "queue-first", "Frozen queue aliases caller actions.");
            plan = draft.BuildPlan("queue-stun:" + side);
            var firstEventId = state.Events.Count;
            Check(BattleEngine.TryResolvePlan(state, plan, out var next, out var error), error);
            var events = next.Events.Skip(firstEventId).ToList();
            Check(events[0].Kind == BattleEventKind.TurnPlanCommitted && events[0].Plan.Actions.Count == 3,
                "Both sides must emit the entire frozen plan before resolving the first action.");
            Check(events[0].Plan.Actions.All(action => action.State == PlannedActionState.Pending),
                "Committed plan event changed while its actions executed.");
            Check(next.Execution.Actions.Select(action => action.State).SequenceEqual(new[] {
                PlannedActionState.Completed, PlannedActionState.Fizzled, PlannedActionState.Completed }),
                "Stun must fizzle the blocked action and allow another fighter's next action.");
            Check(events.Any(item => item.Kind == BattleEventKind.CardRemoved && item.CardId == "queue-blocked") &&
                !events.Any(item => item.Kind == BattleEventKind.CardPlayed && item.CardId == "queue-blocked"),
                "A mid-turn disabled card must be discarded instead of executing.");
            var replay = state.Clone();
            foreach (var item in events) BattlePlaybackState.Apply(replay, item);
            Check(replay.Execution.Actions.Select(action => action.State).SequenceEqual(next.Execution.Actions.Select(action => action.State)),
                "Display queue progress disagrees with authority after stun.");
            var eventCopy = events[0].Clone();
            eventCopy.Plan.Actions[0].Card.Rank = 99;
            eventCopy.Plan.Actions[0].Action.CardId = "changed-copy";
            Check(events[0].Plan.Actions[0].Card.Rank == 1 && events[0].Plan.Actions[0].Action.CardId == "queue-first",
                "Cloned plan event aliases cards or actions.");

            // A rank effect can merge away a committed card. This exercises the same missing-card
            // boundary needed by future direct card deletion effects, without inventing a new effect.
            state = Create(3102, side);
            team = state.Team(side); owner = team.Fighters[0]; target = state.OtherTeam(side).Fighters[0];
            team.Hand.Clear();
            team.Hand.Add(QueueCardFixture("delete-trigger", owner, 2));
            team.Hand.Add(QueueCardFixture("merge-survivor", owner, 1, 1));
            team.Hand.Add(QueueCardFixture("deleted-queued", owner, 1, 2));
            state.ActionBudget = 2;
            owner.Definition.Skills[1].Ranks[0].Effect.Sequence.Add(new CardEffectStep {
                Timing = CardEffectTiming.Damaging, Effect = new EffectStepDefinition {
                    Kind = EffectKind.ModifyCardRank, Target = EffectTargetScope.Self, Magnitude = -1 } });
            draft = new PlanDraft(state);
            Check(draft.QueuePlay("delete-trigger", target.Id, out error), error);
            Check(draft.QueuePlay("deleted-queued", target.Id, out error), error);
            firstEventId = state.Events.Count;
            Check(BattleEngine.TryResolvePlan(state, draft.BuildPlan("queue-delete:" + side), out next, out error), error);
            Check(next.Execution.Actions[1].State == PlannedActionState.Fizzled &&
                next.Events.Skip(firstEventId).Any(item => item.Kind == BattleEventKind.ActionFizzled && item.CardId == "deleted-queued"),
                "A committed card removed by a preceding effect must fizzle without rejecting the whole turn.");
            var committed = next.Events[firstEventId];
            Check(committed.Plan.Actions[1].Card.Rank == 2, "A queued card's draft rank must survive its later deletion.");
            Check(state.Team(side).Hand.Count == 3 && state.Execution == null,
                "Execution mutated the captured planning snapshot.");

            var victor = Fighter("queue-victor", 1000, 2000);
            victor.Skills[0].Ranks[0].Effect.Attack = new DamageAttackDefinition { HitCount = 10 };
            var victim = Fighter("queue-victim", 100, 1);
            state = BattleEngine.Create("queue-victory:" + side,
                new[] { side == TeamSide.Player ? victor : victim }, null,
                new[] { side == TeamSide.Opponent ? victor : victim }, null, 3103, side, cardDrawSeed: 3103);
            team = state.Team(side); owner = team.Fighters[0]; target = state.OtherTeam(side).Fighters[0];
            team.Hand.Clear();
            team.Hand.Add(QueueCardFixture("victory-first", owner, 1));
            team.Hand.Add(QueueCardFixture("victory-pending", owner, 2));
            state.ActionBudget = 2;
            draft = new PlanDraft(state);
            Check(draft.QueuePlay("victory-first", target.Id, out error), error);
            Check(draft.QueuePlay("victory-pending", target.Id, out error), error);
            firstEventId = state.Events.Count;
            Check(BattleEngine.TryResolvePlan(state, draft.BuildPlan("queue-victory:" + side), out next, out error), error);
            Check(next.Winner == side && next.Execution.Actions[1].State == PlannedActionState.Cancelled,
                "Victory must cancel remaining committed actions.");
            var victoryEvents = next.Events.Skip(firstEventId).ToList();
            Check(victoryEvents.Count(item => item.Kind == BattleEventKind.DamageApplied && item.CardId == "victory-first") == 10 &&
                victoryEvents.FindIndex(item => item.Kind == BattleEventKind.BattleCompleted) >
                    victoryEvents.FindLastIndex(item => item.Kind == BattleEventKind.DamageApplied),
                "Defeating the final enemy on the first hit must finish all ten hits before declaring victory.");
            replay = state.Clone();
            foreach (var item in next.Events.Skip(firstEventId)) BattlePlaybackState.Apply(replay, item);
            Check(replay.Execution.Actions[1].State == PlannedActionState.Cancelled,
                "Playback must cancel the pending queue when battle completes.");
        }
        Console.WriteLine("PASS: shared player/enemy frozen queue, mid-turn stun, removed queued cards, event isolation and queue replay.");
    }

    private static void EnemyPlayRealignmentChecks()
    {
        var state = Create(3104, TeamSide.Opponent);
        var team = state.Opponent;
        var mergeOwner = team.Fighters[0];
        var separatorOwner = team.Fighters[1];
        var target = state.Player.Fighters[0];
        mergeOwner.PowerGauge = separatorOwner.PowerGauge = 0;
        mergeOwner.PowerGaugeRemainderBp = separatorOwner.PowerGaugeRemainderBp = 0;
        state.ActionBudget = 2;
        team.Hand.Clear();
        team.Hand.Add(QueueCardFixture("realign-r2", mergeOwner, 1, 2));
        team.Hand.Add(QueueCardFixture("realign-r1-left", mergeOwner, 1));
        team.Hand.Add(QueueCardFixture("realign-separator", separatorOwner, 1));
        team.Hand.Add(QueueCardFixture("realign-r1-right", mergeOwner, 1));
        team.Hand.Add(QueueCardFixture("realign-tail", separatorOwner, 2));

        var draft = new PlanDraft(state);
        Check(draft.QueuePlay("realign-separator", target.Id, out var error), error);
        Check(draft.Preview.Hand.Select(card => (card.Id, card.Rank)).SequenceEqual(
            new[] { ("realign-r2", 3), ("realign-tail", 1) }), "Draft realignment must settle the chained survivor and tail in order.");
        Check(draft.QueuePlay("realign-r2", target.Id, out error), error);
        Check(BattleEngine.TryResolvePlan(state, draft.BuildPlan("realign-chain"), out var next, out error), error);

        var events = next.Events.Skip(state.Events.Count).ToList();
        var merges = events.Where(item => item.Kind == BattleEventKind.CardsMerged && item.SourceId == mergeOwner.Id).ToList();
        Check(merges.Select(item => (item.CardId, item.ConsumedCardId, item.Amount)).SequenceEqual(new[] {
            ("realign-r1-left", "realign-r1-right", 2), ("realign-r2", "realign-r1-left", 3) }),
            "Authority must record the chain in collision order with stable survivor IDs.");
        Check(merges.All(item => item.Clone().HandRealignActionId == "realign-separator"),
            "Both merge facts must retain the consumed card's action ID in playback.");
        var played = events.Where(item => item.Kind == BattleEventKind.CardPlayed).ToList();
        Check(played.Count == 2 && played[1].CardId == "realign-r2" && played[1].Card.Rank == 3 &&
            played[0].Id < merges[0].Id && merges[1].Id < played[1].Id,
            "The same committed queue must play the upgraded survivor after the chain.");
        var actionEvents = events.TakeWhile(item => item.Kind != BattleEventKind.TurnEnded).ToList();
        Check(actionEvents.All(item => item.Kind != BattleEventKind.CardDrawn),
            "Enemy realignment must not trigger an immediate draw.");

        var display = state.Clone();
        foreach (var item in actionEvents) BattlePlaybackState.Apply(display, item);
        Check(display.Opponent.FindFighter(mergeOwner.Id).PowerGauge == 3 &&
            display.Opponent.FindFighter(separatorOwner.Id).PowerGauge == 1, "Realignment must preserve the existing play and merge PG.");
        foreach (var item in events.Skip(actionEvents.Count)) BattlePlaybackState.Apply(display, item);
        EqualDisplay(display, next);
    }

    private static void DisabledCardCheckpointChecks()
    {
        foreach (var side in new[] { TeamSide.Player, TeamSide.Opponent })
        {
            foreach (var ultimate in new[] { false, true })
            {
                var state = Create(3110, side);
                var team = state.Team(side);
                var owner = team.Fighters[0];
                var other = team.Fighters[1];
                var target = state.OtherTeam(side).Fighters[0];
                owner.PowerGauge = ultimate ? 2 : 0;
                var initialGauge = owner.PowerGauge;
                var blocked = ultimate
                    ? new CardState { Id = "checkpoint-blocked", OwnerFighterId = owner.Id,
                        Kind = CardKind.Ultimate, Category = CardCategory.Ultimate, EffectCategory = CardCategory.Attack }
                    : QueueCardFixture("checkpoint-blocked", owner, 1);
                team.Hand.Clear();
                team.Hand.Add(blocked);
                team.Hand.Add(QueueCardFixture("checkpoint-following", other, 2));
                state.ActionBudget = 2;
                var disable = new StatusRecipeDefinition { Id = "checkpoint.disable", Polarity = StatusPolarity.Debuff,
                    Behavior = StatusBehavior.Disable, DisableMask = ultimate ? CardCategoryMask.Ultimate : CardCategoryMask.Attack,
                    DefaultDuration = 3 };
                Check(StatusSystem.Apply(owner, target.Id, target.Side, disable, "checkpoint-status", null, 1).Accepted,
                    "Checkpoint disable fixture did not apply.");

                var draft = new PlanDraft(state);
                Check(draft.QueuePlay(blocked.Id, target.Id, out var error), error);
                Check(draft.RemainingActions == 1 && draft.Preview.FindFighter(owner.Id).PowerGauge == initialGauge + 1,
                    "Disabled skill/ultimate must consume a draft slot and forecast +1 PG without paying ultimate cost.");
                Check(draft.QueuePlay("checkpoint-following", target.Id, out error), error);
                Check(draft.UndoLast() && draft.Preview.FindFighter(owner.Id).PowerGauge == initialGauge + 1,
                    "Undo/rebuild lost a disabled card's PG forecast.");
                draft.Reset();
                Check(draft.Actions.Count == 0 && draft.Preview.FindFighter(owner.Id).PowerGauge == initialGauge,
                    "Reset did not restore gauge before the disabled card was queued.");
                Check(draft.QueuePlay(blocked.Id, target.Id, out error), error);
                Check(draft.QueuePlay("checkpoint-following", target.Id, out error), error);
                var start = state.Events.Count;
                Check(BattleEngine.TryResolvePlan(state, draft.BuildPlan("checkpoint-discard:" + side + ultimate),
                    out var next, out error), error);
                var events = next.Events.Skip(start).ToList();
                Check(next.Execution.Actions.Select(action => action.State).SequenceEqual(new[] {
                    PlannedActionState.Fizzled, PlannedActionState.Completed }),
                    "A card disabled at planning must waste only its own slot and let the following action execute.");
                Check(events.Any(item => item.Kind == BattleEventKind.CardRemoved && item.CardId == blocked.Id) &&
                    !events.Any(item => item.Kind == BattleEventKind.CardPlayed && item.CardId == blocked.Id),
                    "Disabled card must be consumed without executing its effects.");
                Check(events.Any(item => item.Kind == BattleEventKind.PowerGaugeChanged && item.TargetId == owner.Id &&
                    item.Amount == 1 && item.PowerGaugeAfter == initialGauge + 1) &&
                    next.Team(side).FindFighter(owner.Id).PowerGauge == initialGauge + 1,
                    "Disabled card checkpoint must grant exactly +1 PG, including an unready disabled ultimate.");
                var replay = state.Clone();
                foreach (var item in events) BattlePlaybackState.Apply(replay, item);
                EqualDisplay(replay, next);
                Check(owner.PowerGauge == initialGauge && team.Hand.Count == 2,
                    "Draft/execution modified the captured planning state.");
            }

            foreach (var cleanseFirst in new[] { true, false })
            {
                var state = Create(3111, side);
                var team = state.Team(side);
                var owner = team.Fighters[0];
                var cleanser = team.Fighters[1];
                var target = state.OtherTeam(side).Fighters[0];
                owner.PowerGauge = 0;
                Check(StatusSystem.Apply(owner, target.Id, target.Side,
                    new StatusRecipeDefinition { Id = "checkpoint.disable-attack", Polarity = StatusPolarity.Debuff,
                        Behavior = StatusBehavior.Disable, DisableMask = CardCategoryMask.Attack, DefaultDuration = 3 },
                    "checkpoint-cleanse-status", null, 1).Accepted, "Cleanse checkpoint fixture did not apply.");
                cleanser.Definition.Skills[1].Ranks[0].Effect = new EffectDefinition {
                    Kind = EffectKind.Cleanse, Target = EffectTargetScope.SelectedAlly };
                var cleanse = QueueCardFixture("checkpoint-cleanse", cleanser, 2);
                cleanse.Category = cleanse.EffectCategory = CardCategory.Buff;
                cleanse.TargetScope = EffectTargetScope.SelectedAlly;
                var attack = QueueCardFixture("checkpoint-attack", owner, 1);
                team.Hand.Clear(); team.Hand.Add(cleanse); team.Hand.Add(attack);
                state.ActionBudget = 2;
                var draft = new PlanDraft(state);
                foreach (var card in cleanseFirst ? new[] { cleanse, attack } : new[] { attack, cleanse })
                    Check(draft.QueuePlay(card.Id, card == cleanse ? owner.Id : target.Id, out var reason), reason);
                var start = state.Events.Count;
                Check(BattleEngine.TryResolvePlan(state, draft.BuildPlan("checkpoint-cleanse:" + side + cleanseFirst),
                    out var next, out var error), error);
                var events = next.Events.Skip(start).ToList();
                var queuedAttack = next.Execution.Actions.First(action => action.Card.Id == attack.Id);
                Check(queuedAttack.State == (cleanseFirst ? PlannedActionState.Completed : PlannedActionState.Fizzled),
                    "Card availability must be checked at its execution checkpoint using prior cleanse effects.");
                Check(events.Any(item => item.Kind == BattleEventKind.DamageApplied && item.CardId == attack.Id) == cleanseFirst,
                    "Cleanse-before must unlock the queued card; cleanse-after must not replay a wasted slot.");
                Check(next.Team(side).FindFighter(owner.Id).PowerGauge == 1,
                    "Both an unlocked skill and a discarded disabled skill must grant +1 PG.");
                if (cleanseFirst)
                    Check(events.FindIndex(item => item.Kind == BattleEventKind.StatusRemoved && item.TargetId == owner.Id) <
                        events.FindIndex(item => item.Kind == BattleEventKind.CardPlayed && item.CardId == attack.Id),
                        "Cleanse removal must precede the unlocked card's execution.");
                var replay = state.Clone();
                foreach (var item in events) BattlePlaybackState.Apply(replay, item);
                EqualDisplay(replay, next);
            }
        }
    }

    private static void FizzledGaugeAndCleanseBypassChecks()
    {
        // 1. Fizzled card whose planned card disappeared (merged/removed while owner alive) grants +1 PG.
        {
            var state = Create(3120, TeamSide.Player);
            var team = state.Player;
            var owner = team.Fighters[0];
            var target = state.Opponent.Fighters[0];
            owner.PowerGauge = 0;
            owner.PowerGaugeRemainderBp = 0;
            team.Hand.Clear();
            team.Hand.Add(QueueCardFixture("fizzle-trigger", owner, 2));
            team.Hand.Add(QueueCardFixture("fizzle-survivor", owner, 1, 1));
            team.Hand.Add(QueueCardFixture("fizzle-deleted", owner, 1, 2));
            state.ActionBudget = 2;
            owner.Definition.Skills[1].Ranks[0].Effect.Sequence.Add(new CardEffectStep {
                Timing = CardEffectTiming.Damaging, Effect = new EffectStepDefinition {
                    Kind = EffectKind.ModifyCardRank, Target = EffectTargetScope.Self, Magnitude = -1 } });
            var draft = new PlanDraft(state);
            Check(draft.QueuePlay("fizzle-trigger", target.Id, out var error), error);
            Check(draft.QueuePlay("fizzle-deleted", target.Id, out error), error);
            var start = state.Events.Count;
            Check(BattleEngine.TryResolvePlan(state, draft.BuildPlan("fizzle-deleted-pg"), out var next, out error), error);
            var events = next.Events.Skip(start).ToList();
            Check(next.Execution.Actions[1].State == PlannedActionState.Fizzled,
                "Deleted queued card must still fizzle.");
            // +1 PG from fizzle-trigger, +1 PG from fizzled fizzle-deleted (merge during execution has grantGauge:false or +1 from rank merge).
            var fizzleGaugeEvents = events.Where(e => e.Kind == BattleEventKind.PowerGaugeChanged &&
                e.TargetId == owner.Id && e.RootActionId == "fizzle-deleted").ToList();
            Check(fizzleGaugeEvents.Count == 1 && fizzleGaugeEvents[0].Amount == 1,
                "Fizzled card whose owner is alive must grant +1 PG even when card was already removed.");
            var replay = state.Clone();
            foreach (var item in events) BattlePlaybackState.Apply(replay, item);
            EqualDisplay(replay, next);
        }

        // 2. Ultimate that loses readiness before resolution discards and grants +1 PG.
        {
            var state = Create(3121, TeamSide.Player);
            var team = state.Player;
            var drainer = team.Fighters[1];
            var owner = team.Fighters[0];
            var target = state.Opponent.Fighters[0];
            owner.PowerGauge = CardRules.UltimateGaugeCost;
            owner.PowerGaugeRemainderBp = 0;
            drainer.Definition.Skills[0].Ranks[0].Effect = new EffectDefinition {
                Kind = EffectKind.ChangePowerGauge, Target = EffectTargetScope.SelectedAlly, PowerGaugeAmount = -2 };
            var drainCard = QueueCardFixture("drain-self-ally", drainer, 1);
            drainCard.Category = drainCard.EffectCategory = CardCategory.Buff;
            drainCard.TargetScope = EffectTargetScope.SelectedAlly;
            var ultCard = new CardState { Id = "unready-ult", OwnerFighterId = owner.Id,
                Kind = CardKind.Ultimate, Category = CardCategory.Ultimate, EffectCategory = CardCategory.Attack,
                TargetScope = EffectTargetScope.SelectedEnemy };
            team.Hand.Clear();
            team.Hand.Add(drainCard);
            team.Hand.Add(ultCard);
            state.ActionBudget = 2;
            var draft = new PlanDraft(state);
            Check(draft.QueuePlay(drainCard.Id, owner.Id, out var error), error);
            Check(draft.QueuePlay(ultCard.Id, target.Id, out error), error);
            var start = state.Events.Count;
            Check(BattleEngine.TryResolvePlan(state, draft.BuildPlan("fizzle-unready-ult"), out var next, out error), error);
            var events = next.Events.Skip(start).ToList();
            Check(next.Execution.Actions[1].State == PlannedActionState.Fizzled,
                "Unready ultimate must fizzle.");
            // Owner started at 5, drained -2 to 3 (CommitGauge removes ult card), then fizzled action grants +1 -> 4 PG.
            Check(next.Player.FindFighter(owner.Id).PowerGauge == 4,
                "Fizzled unready ultimate must grant +1 PG to its living owner (expected 4, got " + next.Player.FindFighter(owner.Id).PowerGauge + ").");
            var replay = state.Clone();
            foreach (var item in events) BattlePlaybackState.Apply(replay, item);
            EqualDisplay(replay, next);
        }

        // 3. Queued-cleanse unlock detection for Hand and CardActionSlot light-leak feedback.
        {
            var state = Create(3122, TeamSide.Player);
            var team = state.Player;
            var disabledOwner = team.Fighters[0];
            var cleanser = team.Fighters[1];
            var thirdAlly = team.Fighters[2];
            var enemy = state.Opponent.Fighters[0];

            var attackDisable = new StatusRecipeDefinition {
                Id = "bypass.disable-attack", Polarity = StatusPolarity.Debuff,
                Behavior = StatusBehavior.Disable, DisableMask = CardCategoryMask.Attack, DefaultDuration = 2 };
            Check(StatusSystem.Apply(disabledOwner, enemy.Id, TeamSide.Opponent, attackDisable, "d1", null, 1).Accepted,
                "Disable debuff must apply.");

            cleanser.Definition.Skills[1].Ranks[0].Effect = new EffectDefinition {
                Kind = EffectKind.Cleanse, Target = EffectTargetScope.SelectedAlly };
            var singleCleanse = QueueCardFixture("single-cleanse", cleanser, 2);
            singleCleanse.Category = singleCleanse.EffectCategory = CardCategory.Buff;
            singleCleanse.TargetScope = EffectTargetScope.SelectedAlly;

            thirdAlly.Definition.Skills[1].Ranks[0].Effect = new EffectDefinition {
                Kind = EffectKind.Heal, Target = EffectTargetScope.AllAllies,
                Sequence = new System.Collections.Generic.List<CardEffectStep> {
                    new CardEffectStep { Timing = CardEffectTiming.BeforeAction,
                        Effect = new EffectStepDefinition { Kind = EffectKind.Cleanse, Target = EffectTargetScope.AllAllies } } } };
            var allAlliesCleanse = QueueCardFixture("team-cleanse", thirdAlly, 2);
            allAlliesCleanse.Category = allAlliesCleanse.EffectCategory = CardCategory.Recovery;
            allAlliesCleanse.TargetScope = EffectTargetScope.AllAllies;

            var attack = QueueCardFixture("disabled-attack", disabledOwner, 1);

            Check(!StatusSystem.WillPriorCleanseUnlockCard(team, attack, disabledOwner,
                System.Array.Empty<(CardState, string)>()),
                "Without a prior cleanse, a disabled card must not report cleanse bypass.");
            Check(!StatusSystem.WillPriorCleanseUnlockCard(team, attack, disabledOwner,
                new[] { (singleCleanse, thirdAlly.Id) }),
                "Single-ally cleanse targeting another ally must not unlock disabledOwner.");
            Check(StatusSystem.WillPriorCleanseUnlockCard(team, attack, disabledOwner,
                new[] { (singleCleanse, disabledOwner.Id) }),
                "Single-ally cleanse targeting disabledOwner must unlock its disabled card.");
            Check(StatusSystem.WillPriorCleanseUnlockCard(team, attack, disabledOwner,
                new[] { (allAlliesCleanse, thirdAlly.Id) }),
                "All-allies BeforeAction cleanse step must unlock disabledOwner's disabled card.");

            // If the cleanser itself is stunned and not cleansed first, it cannot unlock later cards.
            var stun = new StatusRecipeDefinition {
                Id = "bypass.stun", Polarity = StatusPolarity.Debuff,
                Behavior = StatusBehavior.Disable, DisableMask = CardCategoryMask.AllCards, DefaultDuration = 2 };
            Check(StatusSystem.Apply(thirdAlly, enemy.Id, TeamSide.Opponent, stun, "stun-third", null, 2).Accepted,
                "Stun must apply to thirdAlly.");
            Check(!StatusSystem.WillPriorCleanseUnlockCard(team, attack, disabledOwner,
                new[] { (allAlliesCleanse, thirdAlly.Id) }),
                "A stunned cleanser with no prior cleanse must not falsely unlock later cards.");
            // Chain cleanse: Slot 1 cleanses thirdAlly, Slot 2 thirdAlly cleanses AllAllies -> unlocks disabledOwner!
            Check(StatusSystem.WillPriorCleanseUnlockCard(team, attack, disabledOwner,
                new[] { (singleCleanse, thirdAlly.Id), (allAlliesCleanse, thirdAlly.Id) }),
                "Chained cleanse must unlock both the stunned cleanser and downstream disabled cards.");

            // Grey uncleansable disable must NOT report cleanse bypass.
            var greyDisable = new StatusRecipeDefinition {
                Id = "bypass.grey-disable", Polarity = StatusPolarity.Debuff, Color = StatusColor.Grey,
                Behavior = StatusBehavior.Disable, DisableMask = CardCategoryMask.Attack, DefaultDuration = 2 };
            Check(StatusSystem.Apply(disabledOwner, enemy.Id, TeamSide.Opponent, greyDisable, "d-grey", null, 3).Accepted,
                "Grey disable must apply.");
            Check(!StatusSystem.WillPriorCleanseUnlockCard(team, attack, disabledOwner,
                new[] { (singleCleanse, disabledOwner.Id) }),
                "An uncleansable grey disable must not falsely report cleanse bypass.");
        }
        Console.WriteLine("PASS: fizzled card PG gain and queued-cleanse unlock detection.");
    }
}
