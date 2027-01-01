using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;

namespace FightingAllstar.Core.Combat
{
    public static partial class BattleEngine
    {
        public const int MaximumCompletedTurns = 40;
        public const int DamageVarianceMinBp = 9000;
        public const int DamageVarianceMaxBp = 11000;
        private static readonly List<AttackEffectRecipeDefinition> StandardAttackEffects = StandardEffectDatabase.CreateAttackEffects();

        private static int RollDamageVarianceBp(DeterministicRandom rng, DamageFamily family)
        {
            if (rng == null) return 10000;
            if (family != DamageFamily.Normal && family != DamageFamily.True && family != DamageFamily.Destructive)
                return 10000;
            return DamageVarianceMinBp + rng.Next(DamageVarianceMaxBp - DamageVarianceMinBp + 1);
        }

        private sealed class PendingFatalDamage
        {
            public FighterState Source;
            public FighterState Target;
            public DamageResult Damage;
            public CombatPolicyReceipt Receipt;
            public string RootActionId;
        }

        private sealed class ActionResolutionContext
        {
            public int EventStart;
            public CardState Card;
            public EffectDefinition AbilityEffect;
            public FighterState Source;
            public EffectDefinition Effect;
            public long ImpactBatchId;
            public int ImpactEventStart;
            public int HitIndex;
            public bool ImpactSealed;
            public bool DeferFatalDamage;
            public readonly List<PendingFatalDamage> PendingFatalDamages = new List<PendingFatalDamage>();
            public readonly Dictionary<string, SpreadContact> DirectContacts = new Dictionary<string, SpreadContact>();
            public readonly Dictionary<string, SpreadContact> AdditionalContacts = new Dictionary<string, SpreadContact>();
            public readonly Dictionary<string, SpreadContact> HitContacts = new Dictionary<string, SpreadContact>();
            public readonly HashSet<string> FinalDamageSteps = new HashSet<string>(StringComparer.Ordinal);
            public readonly List<FighterState> PendingDefeats = new List<FighterState>();
            public readonly List<Action> FinalImpactFollowUps = new List<Action>();
            public readonly HashSet<string> CriticalTargets = new HashSet<string>();
            public readonly Dictionary<string, int> CritChanceByCriticalTarget = new Dictionary<string, int>(StringComparer.Ordinal);
            public readonly Dictionary<string, int> FreezeBreakBonusByTarget = new Dictionary<string, int>(StringComparer.Ordinal);
            public readonly HashSet<string> BlockedTargets = new HashSet<string>();
            public readonly ElementalActionContext Elemental = new ElementalActionContext();
            public bool RequiresSuccessfulHit;
            public bool HitsResolved;
            public bool DeferEntityFollowUps;
            public readonly HashSet<string> AttackTargets = new HashSet<string>(StringComparer.Ordinal);
            public readonly HashSet<string> SuccessfulHitTargets = new HashSet<string>(StringComparer.Ordinal);
            public bool HitAttributeAdvantage;
            public readonly Dictionary<string, bool> BatchRolls = new Dictionary<string, bool>(StringComparer.Ordinal);
            public readonly Dictionary<string, bool> StatEvadeByTarget = new Dictionary<string, bool>(StringComparer.Ordinal);
            public int TotalRemovedStatusCount;
            public readonly Dictionary<string, int> RemovedStatusCountByTarget = new Dictionary<string, int>(StringComparer.Ordinal);
            public readonly List<Action> FirstHitEffects = new List<Action>();
            public readonly List<Action> DeferredHitEffects = new List<Action>();
            public readonly Dictionary<string, long> HealthDamageBySource = new Dictionary<string, long>(StringComparer.Ordinal);
            public readonly Dictionary<(string ReflectorId, string AttackerId), long> ReflectNumerators =
                new Dictionary<(string ReflectorId, string AttackerId), long>();

            public void Record(FighterState source, FighterState target, int healthLost, int incomingDamage, int reflectDamageBp)
            {
                if (incomingDamage > 0 && target != null)
                {
                    SuccessfulHitTargets.Add(target.Id);
                    if (AttributeRules.GetAffinity(source?.Definition?.AttributeId, target.Definition?.AttributeId) == AttributeAffinity.Advantage)
                        HitAttributeAdvantage = true;
                }
                if (healthLost > 0 && source != null)
                    HealthDamageBySource[source.Id] = Math.Min(long.MaxValue, HealthDamageBySource.GetValueOrDefault(source.Id) + healthLost);
                if (incomingDamage > 0 && source != null && target != null && reflectDamageBp > 0)
                {
                    var pair = (target.Id, source.Id);
                    var addition = (long)incomingDamage * reflectDamageBp;
                    ReflectNumerators[pair] = Math.Min(long.MaxValue - addition, ReflectNumerators.GetValueOrDefault(pair)) + addition;
                }
            }
        }

        public static BattleState Create(string matchId, IReadOnlyList<CharacterDefinition> player,
            IReadOnlyList<int> playerTiers, IReadOnlyList<CharacterDefinition> opponent, IReadOnlyList<int> opponentTiers,
            ulong seed, TeamSide firstSide = TeamSide.Player, IReadOnlyList<RunBoonDefinition> runBoons = null,
            IReadOnlyList<int> playerHealth = null, IReadOnlyList<int> opponentHealth = null,
            BattleModeMask mode = BattleModeMask.PvE, ulong? cardDrawSeed = null, bool training = false,
            ElementalRuleSet elementalRules = null, bool capturePassiveTrace = false,
            IReadOnlyList<int> playerLevels = null, IReadOnlyList<int> opponentLevels = null,
            IReadOnlyList<int> playerPositions = null, IReadOnlyList<int> opponentPositions = null)
        {
            if (string.IsNullOrWhiteSpace(matchId)) throw new ArgumentException("A stable match id is required.", nameof(matchId));
            if (mode != BattleModeMask.PvE && mode != BattleModeMask.PvP) throw new ArgumentOutOfRangeException(nameof(mode));
            var state = new BattleState { MatchId = matchId, Revision = 1, TurnNumber = 1, ActingSide = firstSide, Phase = BattlePhase.Setup, Mode = mode,
                CapturePassiveTrace = capturePassiveTrace };
            using var openingResolution = CharacterPassiveRuntime.BeginRootResolution(state, matchId + ":opening");
            AddTeam(state.Player, player, playerTiers, playerHealth, playerPositions);
            AddTeam(state.Opponent, opponent, opponentTiers, opponentHealth, opponentPositions);
            foreach (var fighter in state.Player.Fighters) fighter.Level = playerLevels != null && fighter.TeamIndex < playerLevels.Count ? Math.Max(1, playerLevels[fighter.TeamIndex]) : 1;
            foreach (var fighter in state.Opponent.Fighters) fighter.Level = opponentLevels != null && fighter.TeamIndex < opponentLevels.Count ? Math.Max(1, opponentLevels[fighter.TeamIndex]) : 1;
            var rng = new DeterministicRandom(seed);
            state.ActiveRandom = rng;
            state.RngState = rng.State;
            InitializeElementalRules(state, elementalRules ?? ElementalRuleSet.CreateDefault());
            if (training)
            {
                if (player.Count != 1 || opponent.Count != 1) throw new ArgumentException("Training requires one fighter on each side.");
                state.IsTraining = true;
                state.Player.TrainingDeck = true;
                state.Player.Fighters[0].CannotDie = true;
                state.Opponent.Fighters[0].CannotDie = true;
                state.Opponent.Fighters[0].PowerGaugeDisabled = true;
            }
            state.Player.HandCapacity = CardRules.GetHandCapacity(state.Player);
            state.Opponent.HandCapacity = CardRules.GetHandCapacity(state.Opponent);
            AddEvent(state, BattleEventKind.BattleStarted, null, null, null, 0, "Battle initialized.");
            var fullHealth = new HashSet<string>(StringComparer.Ordinal);
            foreach (var fighter in state.Player.Fighters)
                if (playerHealth == null || fighter.TeamIndex >= playerHealth.Count) fullHealth.Add(fighter.Id);
            foreach (var fighter in state.Opponent.Fighters)
                if (opponentHealth == null || fighter.TeamIndex >= opponentHealth.Count) fullHealth.Add(fighter.Id);
            CharacterPassiveRuntime.Refresh(state, fullHealth);
            CharacterPassiveRuntime.Notify(state, PassiveEventKind.BattleStarted);
            ApplySupportOpening(state);
            var secondSide = firstSide == TeamSide.Player ? TeamSide.Opponent : TeamSide.Player;
            var secondTeam = state.Team(secondSide);
            foreach (var fighter in secondTeam.Fighters)
            {
                if (fighter.IsAlive && !fighter.PowerGaugeDisabled)
                {
                    var previousGauge = fighter.PowerGauge;
                    var previousRemainderBp = fighter.PowerGaugeRemainderBp;
                    fighter.PowerGauge = Math.Min(PowerGaugeRules.GetUltimateCost(fighter), fighter.PowerGauge + 1);
                    CharacterPassiveRuntime.NotifyPowerGaugeChanged(state, null, fighter, previousGauge,
                        previousRemainderBp, message: "Going second starting gauge.");
                }
            }
            if (runBoons != null)
                foreach (var boon in runBoons)
                {
                    state.RunBoons.Add(boon.Clone());
                    if (boon.EffectKind == RunBoonEffectKind.StartPowerGauge
                        && firstSide != TeamSide.Player && state.Player.LivingActive().Count > 0)
                    {
                        var first = state.Player.LivingActive()[0];
                        var previousGauge = first.PowerGauge;
                        var previousRemainderBp = first.PowerGaugeRemainderBp;
                        first.PowerGauge = Math.Min(PowerGaugeRules.GetUltimateCost(first), first.PowerGauge + Math.Max(0, boon.MagnitudePoints));
                        CharacterPassiveRuntime.NotifyPowerGaugeChanged(state, null, first, previousGauge,
                            previousRemainderBp, message: "Opening Plan boon.");
                    }
                }
            var cardRng = new DeterministicRandom(cardDrawSeed ?? seed);
            DrawOpeningHand(state, state.Player, cardRng);
            DrawOpeningHand(state, state.Opponent, cardRng);
            BeginTurn(state, firstSide, cardRng, false);
            state.RngState = rng.State;
            state.RngDrawCount = rng.DrawCount;
            state.CardRngState = cardRng.State;
            state.CardRngDrawCount = cardRng.DrawCount;
            AbilityVariantSystem.RefreshCards(state);
            state.ActiveRandom = null;
            return state;
        }

        public static bool TryResolvePlan(BattleState current, TurnPlan plan, out BattleState next, out string error)
        {
            try { return TryResolvePlanCore(current, plan, out next, out error); }
            catch (PassiveExecutionException exception)
            { next = null; error = "Rule resolution rejected atomically: " + exception.Message; return false; }
        }

        /// <summary>Deterministically completes an active battle by surrender or timeout forfeit.</summary>
        public static bool TryForfeit(BattleState current, TeamSide forfeitingSide, string reason, out BattleState next, out string error)
        {
            next = null;
            error = null;
            if (current == null) { error = "Battle is missing."; return false; }
            if (current.Phase == BattlePhase.Complete || current.Winner.HasValue || current.IsDraw)
            {
                error = "The battle is already complete.";
                return false;
            }

            next = current.Clone();
            next.Revision = current.Revision + 1;
            next.Phase = BattlePhase.Complete;
            next.IsDraw = false;
            next.Winner = forfeitingSide == TeamSide.Player ? TeamSide.Opponent : TeamSide.Player;
            next.ActionBudget = 0;
            next.Execution = null;
            BattleEntitySystem.RemoveAll(next);
            BattleFieldSystem.RemoveAll(next);
            var message = string.IsNullOrWhiteSpace(reason)
                ? forfeitingSide + " forfeited the battle."
                : reason.Trim();
            AddEvent(next, BattleEventKind.BattleCompleted, null, null, null, 0, message);
            return true;
        }

        private static bool TryResolvePlanCore(BattleState current, TurnPlan plan, out BattleState next, out string error)
        {
            next = null;
            error = null;
            if (current == null || plan == null) { error = "Battle or plan is missing."; return false; }
            if (!TryPreparePlanState(ref current, out error)) return false;
            return TryExecutePreparedPlan(current, plan, out next, out error, completeTurn: true);
        }

        private static bool TryPreparePlanState(ref BattleState current, out string error)
        {
            error = null;
            try { BattleEntitySystem.ValidateSnapshot(current); }
            catch (InvalidOperationException exception)
            { error = "Invalid entity snapshot: " + exception.Message; return false; }
            if (current.ElementalSchemaVersion == 1 && current.ElementalRules != null)
            {
                current = current.Clone();
                var migrated = ElementalRuleSet.CreateDefault();
                migrated.ReactionDamageCap = current.ElementalRules.ReactionDamageCap;
                current.ElementalRules = migrated;
                current.ElementalSchemaVersion = ElementalRuleSet.CurrentSchemaVersion;
            }
            // Upgrade the previous shipped default without changing deliberately customized reaction rules.
            if (current.ElementalSchemaVersion == ElementalRuleSet.CurrentSchemaVersion &&
                current.ElementalRules?.NeedsDefaultUpgrade() == true)
            {
                var previousContentVersion = current.ElementalRules.ContentVersion;
                var upgradeDamageScale = previousContentVersion != ElementalRuleSet.PreviousShieldClockContentVersion &&
                    previousContentVersion != ElementalRuleSet.PreviousReactionBaseContentVersion &&
                    previousContentVersion != ElementalRuleSet.PreviousBurningLevelContentVersion;
                var previousReactionScale = previousContentVersion == ElementalRuleSet.PreviousContentVersion
                    ? ElementalRuleSet.PreviousReactionDamagePerLevel
                    : ElementalRuleSet.LegacyReactionDamagePerLevel;
                current = current.Clone();
                current.ElementalRules.UpgradeLegacyDefaults();
                foreach (var migratedTeam in new[] { current.Player, current.Opponent })
                    foreach (var fighter in migratedTeam.Fighters)
                    {
                        foreach (var reactionStatus in fighter.ElementStatuses?.ReactionStatuses ?? new List<ElementalReactionStatusInstance>())
                        {
                            if (reactionStatus == null) continue;
                            var reactionRule = current.ElementalRules.GetReactionOrDefault(reactionStatus.Reaction);
                            if (upgradeDamageScale && reactionStatus.Reaction == ElementalReactionId.ElectroCharged && reactionStatus.FixedDamageSnapshot > 0)
                                reactionStatus.FixedDamageSnapshot = (int)((long)reactionStatus.FixedDamageSnapshot *
                                    ElementalRuleSet.DefaultReactionDamagePerLevel / previousReactionScale);
                            if (reactionStatus.Reaction == ElementalReactionId.ElectroCharged &&
                                (reactionStatus.DamageCoefficientBp == 0 || reactionStatus.DamageCoefficientBp == 10000 || reactionStatus.DamageCoefficientBp == 15000))
                                reactionStatus.DamageCoefficientBp = reactionRule.AttackCoefficientBp;
                            if (reactionStatus.Reaction == ElementalReactionId.Burning)
                            {
                                var burningOwner = FindFighter(current, reactionStatus.SourceFighterId);
                                reactionStatus.FixedDamageSnapshot = burningOwner == null ? 0 :
                                    ElementalReactionRules.LevelDamage(burningOwner, current.ElementalRules);
                                reactionStatus.SourceAttackSnapshot = 0;
                                reactionStatus.DamageCoefficientBp = reactionRule.AttackCoefficientBp;
                            }
                        }
                        foreach (var status in fighter.Statuses.Instances)
                        {
                            if (status.RecipeId == GenshinStatusRecipes.CrystallizeRecipeId && status.Recipe?.DurationClock == StatusDurationClock.TargetTurnEnd)
                            {
                                status.Recipe.DurationClock = StatusDurationClock.TargetTurnStart;
                                status.SkipNextDurationClock = false;
                            }
                            else if (status.RecipeId == "status.reaction.charged" &&
                                     (status.Recipe?.PeriodicDamage?.CoefficientBp == 10000 || status.Recipe?.PeriodicDamage?.CoefficientBp == 15000))
                                status.Recipe.PeriodicDamage.CoefficientBp = current.ElementalRules.GetReactionOrDefault(ElementalReactionId.ElectroCharged).AttackCoefficientBp;
                            else if (upgradeDamageScale && status.RecipeId == "status.reaction.burning" && status.Recipe?.PeriodicDamage?.CoefficientBp == 10000)
                                status.Recipe.PeriodicDamage.CoefficientBp = 30000;
                        }
                    }
            }
            if (current.ElementalSchemaVersion != 0 && current.ElementalSchemaVersion != ElementalRuleSet.CurrentSchemaVersion ||
                current.ElementalSchemaVersion == ElementalRuleSet.CurrentSchemaVersion && current.ElementalRules == null ||
                current.ElementalSchemaVersion == 0 && current.ElementalRules != null)
            { error = "Unsupported or incomplete elemental snapshot version."; return false; }
            var elementalErrors = ElementalContentValidator.Validate(current.ElementalRules);
            foreach (var elementalTeam in new[] { current.Player, current.Opponent })
                foreach (var fighter in elementalTeam.Fighters)
                {
                    elementalErrors.AddRange(ElementalContentValidator.Validate(fighter.Definition, current.ElementalRules));
                    elementalErrors.AddRange(AbilityVariantValidator.Validate(fighter.Definition));
                }
            if (elementalErrors.Count > 0) { error = string.Join("; ", elementalErrors); return false; }
            return true;
        }

        private static bool TryExecutePreparedPlan(BattleState current, TurnPlan plan, out BattleState next, out string error,
            bool completeTurn, ulong? simulationCombatSeed = null, ulong? simulationCardSeed = null)
        {
            next = null;
            error = null;
            if (current.Phase != BattlePhase.Planning || current.Winner.HasValue || current.IsDraw) { error = "The battle is not accepting a plan."; return false; }
            if (plan.ExpectedRevision != current.Revision) { error = "Battle revision is stale."; return false; }
            if (string.IsNullOrWhiteSpace(plan.RequestId)) { error = "Plan requires an idempotency request id."; return false; }
            if (plan.Actions == null || plan.Actions.Count > current.ActionBudget) { error = "Plan exceeds the frozen action budget."; return false; }
            var isSimulation = simulationCombatSeed.HasValue;

            var work = current.Clone(shareDefinitions: isSimulation);
            using var ruleResolution = CharacterPassiveRuntime.BeginRootResolution(work, plan.RequestId);
            MigrateLegacyElementalReactionStatuses(work);
            CharacterPassiveRuntime.Refresh(work);
            var team = work.Team(work.ActingSide);
            var plannedOwners = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var card in team.Hand)
                if (card != null && !string.IsNullOrEmpty(card.Id)) plannedOwners[card.Id] = card.OwnerFighterId;
            var rng = simulationCombatSeed.HasValue ? new DeterministicRandom(simulationCombatSeed.Value)
                : DeterministicRandom.Restore(work.RngState, work.RngDrawCount);
            work.ActiveRandom = rng;
            var cardRng = simulationCardSeed.HasValue ? new DeterministicRandom(simulationCardSeed.Value)
                : work.CardRngState == 0 && work.CardRngDrawCount == 0 ? new DeterministicRandom(BattleEntropy.CreateSeed())
                : DeterministicRandom.Restore(work.CardRngState, work.CardRngDrawCount);
            AddEvent(work, BattleEventKind.TurnPlanCommitted, work.ActingSide.ToString(), null, null,
                plan.Actions.Count, "Turn plan committed.");
            var committedPlan = work.Events[work.Events.Count - 1];
            var draftEventStart = work.Events.Count;
            // Draft the hand in selection order so gauge gains and their reactions settle before any card plays.
            // Execution still uses the live hand to recheck ranks, targets and card availability at each action.
            var executionHand = team.Hand;
            team.Hand = executionHand.ConvertAll(card => card.Clone());
            if (!TurnExecutionState.TryCreate(current, plan, new PlanDraft(current, work), out var execution, out error,
                captureDraftEvents: completeTurn && work.ActingSide == TeamSide.Opponent)) return false;
            for (var i = draftEventStart; i < work.Events.Count; i++)
            {
                var item = work.Events[i];
                item.ResolvedInDraft = true;
                if (item.Kind == BattleEventKind.CardRemoved)
                    executionHand.RemoveAll(card => card.Id == item.CardId);
            }
            team.Hand = executionHand;
            AbilityVariantSystem.RefreshCards(work);
            if (!work.Winner.HasValue && !work.IsDraw) work.Phase = BattlePhase.Resolving;
            work.Execution = execution;
            committedPlan.Plan = execution.Clone();
            for (var actionIndex = 0; actionIndex < execution.Actions.Count && !work.Winner.HasValue && !work.IsDraw; actionIndex++)
            {
                execution.CurrentIndex = actionIndex;
                var queued = execution.Actions[actionIndex];
                queued.State = PlannedActionState.Executing;
                var action = queued.Action;
                var eventStart = work.Events.Count;
                if (!ApplyAction(work, team, action, queued.Card, rng, plannedOwners, out error)) return false;
                queued.State = PlannedActionState.Completed;
                for (var eventIndex = eventStart; eventIndex < work.Events.Count; eventIndex++)
                    if (work.Events[eventIndex].Kind == BattleEventKind.ActionFizzled && work.Events[eventIndex].CardId == action.CardId)
                        queued.State = PlannedActionState.Fizzled;
                AdvanceActionClock(work);
            }
            foreach (var queued in execution.Actions)
                if (queued.State == PlannedActionState.Pending) queued.State = PlannedActionState.Cancelled;
            if (completeTurn)
            {
                if (!work.Winner.HasValue && !work.IsDraw) EndTurn(work, cardRng, rng);
                work.Revision++;
            }
            work.RngState = rng.State;
            work.RngDrawCount = rng.DrawCount;
            work.CardRngState = cardRng.State;
            work.CardRngDrawCount = cardRng.DrawCount;
            work.ActiveRandom = null;
            next = work;
            return true;
        }

        internal static void ResolveDraftGaugeGain(BattleState state, FighterState owner, BattleEventKind handChange)
        {
            if (owner == null || !owner.IsAlive || owner.IsReserve) return;
            var root = state.MatchId + ":draft:" + state.TurnNumber + ":" + state.PassiveEventSequence;
            var handEventKind = handChange == BattleEventKind.CardMoved
                ? PassiveEventKind.CardMoved
                : handChange == BattleEventKind.CardsMerged ? PassiveEventKind.CardMerged : (PassiveEventKind?)null;
            if (!owner.PowerGaugeDisabled && owner.PowerGauge < PowerGaugeRules.GetUltimateCost(owner))
            {
                var previousGauge = owner.PowerGauge;
                var previousRemainder = owner.PowerGaugeRemainderBp;
                PowerGaugeRules.GainForAction(owner);
                if (owner.PowerGauge != previousGauge || owner.PowerGaugeRemainderBp != previousRemainder)
                {
                    CharacterPassiveRuntime.NotifyPowerGaugeChanged(state, owner, owner, previousGauge, previousRemainder,
                        root, message: handChange == BattleEventKind.CardMoved ? "Card move gauge gain." : "Card merge gauge gain.");
                }
            }
            if (handEventKind.HasValue)
                CharacterPassiveRuntime.NotifyCardHandChange(state, owner, handEventKind.Value, root);
            ResolveCompletedActionOutputs(state, root);
        }

        private static bool ApplyAction(BattleState state, BattleTeamState team, PlannedAction action, CardState plannedCard,
            DeterministicRandom rng, Dictionary<string, string> plannedOwners, out string error)
        {
            error = null;
            var index = team.Hand.FindIndex(c => c.Id == action.CardId);
            if (index < 0)
            {
                var plannedOwnerId = plannedOwners != null && plannedOwners.TryGetValue(action.CardId ?? string.Empty, out var ownerId)
                    ? ownerId : plannedCard?.OwnerFighterId;
                var plannedOwner = FindFighter(state, plannedOwnerId);
                var reason = plannedOwner != null && !plannedOwner.IsAlive
                    ? "The card owner was defeated before this action."
                    : "The planned card is no longer available.";
                Fizzle(state, action, plannedOwnerId, reason);
                if (!action.IsMove && plannedOwner != null && plannedOwner.IsAlive && !plannedOwner.IsReserve)
                    GrantFizzledCardGauge(state, plannedOwner, action.CardId, plannedCard?.Kind == CardKind.Ultimate,
                        "Fizzled card action gauge gain.");
                return true;
            }
            var card = team.Hand[index];
            var owner = team.FindFighter(card.OwnerFighterId);
            if (owner == null || !owner.IsAlive || owner.IsReserve)
            { Fizzle(state, action, card.OwnerFighterId, "The card owner is no longer active."); return true; }
            if (action.IsMove)
            {
                var timeline = new List<BattleEvent>();
                if (!CardRules.TryMove(team, index, action.DestinationIndex, false, out error, null, timeline))
                { Fizzle(state, action, owner.Id, error); error = null; return true; }
                AppendTimeline(state, timeline);
                return true;
            }

            EffectDefinition effect;
            var found = AbilityVariantSystem.TryResolve(owner, card, out effect);
            if (!found)
            {
                FizzleAndDiscardCard(state, team, action, owner, index, card,
                    "The planned card has no runtime effect definition.", "Card discarded.",
                    "Discarding a fizzled card.");
                return true;
            }
            var category = CardRules.GetEffectCategory(card);
            var disabled = StatusSystem.IsCardUseBlocked(owner, category, card.Rank, card.Kind == CardKind.Ultimate,
                effect.Sequence != null && effect.Sequence.Count > 0);
            if (disabled)
            {
                FizzleAndDiscardCard(state, team, action, owner, index, card,
                    "Disabled card discarded; gained 1 PG.", "Disabled card discarded.",
                    "Discarding a disabled card.");
                return true;
            }
            if (card.Kind == CardKind.Ultimate && owner.PowerGauge < PowerGaugeRules.GetUltimateCost(owner) && !state.Team(owner.Side).TrainingDeck)
            {
                FizzleAndDiscardCard(state, team, action, owner, index, card,
                    "Ultimate lost readiness before it resolved.", "Fizzled card discarded.",
                    "Discarding a fizzled card.");
                return true;
            }
            var targets = ResolveActionTargets(state, owner, card, action.TargetFighterId, rng);
            if (targets.Count == 0)
            {
                FizzleAndDiscardCard(state, team, action, owner, index, card,
                    "No living active target remained.", "Fizzled card discarded.",
                    "Discarding a fizzled card.");
                return true;
            }
            var target = targets[0];
            var resolution = new ActionResolutionContext {
                EventStart = state.Events.Count, Card = card, AbilityEffect = effect,
                RequiresSuccessfulHit = effect.Kind == EffectKind.Damage && IsAttack(category) };
            var deferStanceGroup = HasDeferredStanceGroup(effect);
            var stanceRootsByTarget = deferStanceGroup ? new Dictionary<string, string>(StringComparer.Ordinal) : null;
            resolution.AttackTargets.UnionWith(targets.ConvertAll(item => item.Id));
            AddEvent(state, BattleEventKind.CardPlayed, owner.Id, target.Id, card.Id, card.Rank, "Card played.");
            var played = state.Events[state.Events.Count - 1];
            played.Card = card.Clone();
            played.TargetIds = targets.ConvertAll(item => item.Id);
            SetAttackFacts(played, effect, IsAttack(category));
            AddActionTimingEvent(state, owner, card, CardEffectTiming.BeforeAction);
            if (!AbilityVariantSystem.CommitUse(state, owner, card))
            {
                state.Events.RemoveRange(resolution.EventStart, state.Events.Count - resolution.EventStart);
                FizzleAndDiscardCard(state, team, action, owner, index, card,
                    "The selected ability variant lost its resource readiness.", "Fizzled card discarded.",
                    "Discarding a fizzled card.");
                return true;
            }
            using var impactScope = resolution.RequiresSuccessfulHit ? OpenImpact(state, resolution, owner, card, effect) : null;
            PrepareSupportAction(state, owner, card, effect, targets, resolution, rng);
            team.Hand.Remove(card);
            var previousActionGauge = owner.PowerGauge;
            var previousActionRemainderBp = owner.PowerGaugeRemainderBp;
            if (card.Kind == CardKind.Ultimate) PowerGaugeRules.SpendUltimate(owner);
            else PowerGaugeRules.GainForAction(owner);
            CharacterPassiveRuntime.NotifyPowerGaugeChanged(state, owner, owner, previousActionGauge,
                previousActionRemainderBp, card.Id, cardOrigin: true, isUltimate: card.Kind == CardKind.Ultimate,
                message: card.Kind == CardKind.Ultimate ? "Ultimate gauge spent." : "Power gauge gained for action.");
            NotifyActionTiming(state, owner, card, CardEffectTiming.BeforeAction);
            ApplyCardEffectSteps(state, rng, owner, target, effect, card.Id, CardEffectTiming.BeforeAction,
                card.Kind == CardKind.Ultimate, resolution: resolution, deferStanceGroup: deferStanceGroup,
                stanceRootsByTarget: stanceRootsByTarget);
            CharacterPassiveRuntime.Refresh(state);
            EmitActionTiming(state, owner, card, CardEffectTiming.Damaging);
            foreach (var actionTarget in targets)
                ApplyCardEffectSteps(state, rng, owner, actionTarget, effect, card.Id, CardEffectTiming.Damaging,
                    card.Kind == CardKind.Ultimate, includeGroupEffects: actionTarget == targets[0],
                    resolution: resolution, deferStanceGroup: deferStanceGroup, stanceRootsByTarget: stanceRootsByTarget);
            CharacterPassiveRuntime.Refresh(state);
            var mergedAfterPlay = new List<BattleEvent>();
            CardRules.MergeAdjacent(team, null, mergedAfterPlay, grantGauge: false);
            foreach (var merge in mergedAfterPlay) merge.HandRealignActionId = card.Id;
            AppendTimeline(state, mergedAfterPlay);
            if (effect.Kind != EffectKind.Damage || !IsAttack(category))
            {
                if (!deferStanceGroup && !IsActionCardEffectsDisabled(owner, card))
                    foreach (var utilityTarget in targets)
                        ApplyCardUtilityEffectSingle(state, rng, owner, utilityTarget, effect, card.Id, card.Kind == CardKind.Ultimate, resolution: resolution);
                EmitActionTiming(state, owner, card, CardEffectTiming.AfterDamage);
                foreach (var supportTarget in targets)
                {
                    ApplyCardEffectSteps(state, rng, owner, supportTarget, effect, card.Id, CardEffectTiming.AfterDamage,
                        card.Kind == CardKind.Ultimate, includeGroupEffects: supportTarget == targets[0], resolution: resolution,
                        deferStanceGroup: deferStanceGroup, stanceRootsByTarget: stanceRootsByTarget);
                }
                EmitActionTiming(state, owner, card, CardEffectTiming.AfterAction);
                foreach (var supportTarget in targets)
                    ApplyCardEffectSteps(state, rng, owner, supportTarget, effect, card.Id, CardEffectTiming.AfterAction,
                        card.Kind == CardKind.Ultimate, includeGroupEffects: supportTarget == targets[0], resolution: resolution,
                        deferStanceGroup: deferStanceGroup, stanceRootsByTarget: stanceRootsByTarget);
                var damagedHostiles = CollectDamagedHostiles(state, resolution.EventStart, owner, card.Id);
                if (damagedHostiles.Count > 0)
                {
                    FinalizeAllPendingDefeats(state, damagedHostiles, resolution.PendingDefeats, card.Id, owner, card);
                    ResolveStanceCounters(state, owner, damagedHostiles, card, rng, triggeredByDamage: true);
                    FinalizeAllPendingDefeats(state, damagedHostiles, resolution.PendingDefeats, card.Id, owner, card);
                }
                ResolvePendingPassiveEffects(state, card.Id);
                ResolveCompletedActionOutputs(state, card.Id);
                AddEvent(state, BattleEventKind.ActionCompleted, owner.Id, null, card.Id, 0, "Action complete.");
                FinalizeAllPendingDefeats(state, targets, resolution.PendingDefeats, card.Id, owner, card);
                CheckOutcome(state);
                return true;
            }
            ResolveCardActionBody(state, owner, targets, card, effect, rng, resolution,
                dealsDamage: true, allowCounter: true, consumeSourceStacks: true);
            AddEvent(state, BattleEventKind.ActionCompleted, owner.Id, null, card.Id, 0, "Action complete.");
            CheckOutcome(state);
            return true;
        }

        private static List<FighterState> CollectDamagedHostiles(BattleState state, int eventStart, FighterState owner, string cardId)
        {
            var result = new List<FighterState>();
            if (state == null || owner == null) return result;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var i = Math.Max(0, eventStart); i < state.Events.Count; i++)
            {
                var evt = state.Events[i];
                if (evt.Kind != BattleEventKind.DamageApplied || evt.SourceId != owner.Id) continue;
                if (!string.IsNullOrEmpty(evt.EntityId)) continue;
                if (evt.DamageOrigin == ElementalDamageOrigin.Reflection) continue;
                if (evt.CardId != cardId && evt.RootActionId != cardId) continue;
                var target = FindFighter(state, evt.TargetId);
                if (target != null && target.Side != owner.Side && seen.Add(target.Id))
                    result.Add(target);
            }
            return result;
        }

        private static void ResolveCardActionBody(BattleState state, FighterState owner, List<FighterState> targets,
            CardState card, EffectDefinition effect, DeterministicRandom rng, ActionResolutionContext resolution,
            bool dealsDamage, bool allowCounter, bool consumeSourceStacks)
        {
            resolution.DeferEntityFollowUps = true;
            var previousDeferRedirect = state.DeferRedirectDamage;
            state.DeferRedirectDamage = true;
            var pendingDefeats = resolution.PendingDefeats;
            try
            {
                if (dealsDamage)
                {
                    var previousBreakScope = state.ActiveActionBreakScopeId;
                    state.ActiveActionBreakScopeId = card.Id;
                    try
                    {
                        pendingDefeats = ResolveDamageHits(state, owner, targets, card, effect, rng, resolution);
                    }
                    finally
                    {
                        state.ActiveActionBreakScopeId = previousBreakScope;
                    }
                    CombatPolicySystem.FlushPendingOnDamageTakenBreaks(state, card.Id);
                    ResolveFinalImpact(state, owner, targets, card, effect, rng, resolution);
                    if (!IsActionCardEffectsDisabled(owner, card))
                        ResolveDotExplosion(state, owner, targets, card, effect, resolution, pendingDefeats);
                    ResolveOnDamageTakenStatusTicks(state, targets, card, resolution, pendingDefeats);
                    FinalizeAllPendingDefeats(state, targets, pendingDefeats, card.Id, owner, card);
                }
                else if (!IsActionCardEffectsDisabled(owner, card))
                {
                    foreach (var target in targets)
                        ApplyCardUtilityEffectSingle(state, rng, owner, target, effect, card.Id, card.Kind == CardKind.Ultimate, resolution: resolution);
                }
                EmitActionTiming(state, owner, card, CardEffectTiming.AfterDamage);
                ResolveDeferredHitEffects(resolution);
                foreach (var actionTarget in targets)
                {
                    ApplyCardEffectSteps(state, rng, owner, actionTarget, effect, card.Id, CardEffectTiming.AfterDamage,
                        card.Kind == CardKind.Ultimate, CardHealthDamageTotal(state, card.Id, actionTarget.Id), actionTarget == targets[0],
                        (int)Math.Min(int.MaxValue, resolution.HealthDamageBySource.GetValueOrDefault(owner.Id)),
                        resolution: resolution);
                }
                FinalizeAllPendingDefeats(state, targets, pendingDefeats, card.Id, owner, card);
                CharacterPassiveRuntime.Refresh(state);
                AddActionTimingEvent(state, owner, card, CardEffectTiming.AfterAction);
                foreach (var actionTarget in targets)
                {
                    ApplyCardEffectSteps(state, rng, owner, actionTarget, effect, card.Id, CardEffectTiming.AfterAction,
                        card.Kind == CardKind.Ultimate, CardHealthDamageTotal(state, card.Id, actionTarget.Id), includeGroupEffects: actionTarget == targets[0],
                        actualHealthDamage: (int)Math.Min(int.MaxValue, resolution.HealthDamageBySource.GetValueOrDefault(owner.Id)),
                        resolution: resolution, afterActionFollowUpOnly: true);
                }
                FlushEntityReactionFollowUps(state, rng, pendingDefeats);
                ResolvePendingPassiveFollowUpEffects(state, card.Id);
                FinalizeAllPendingDefeats(state, targets, pendingDefeats, card.Id, owner, card);
                if (allowCounter)
                {
                    ResolveStanceCounters(state, owner, targets, card, rng);
                    FinalizeAllPendingDefeats(state, targets, pendingDefeats, card.Id, owner, card);
                    ResolvePendingPassiveCastAbilities(state, card.Id);
                    FinalizeAllPendingDefeats(state, targets, pendingDefeats, card.Id, owner, card);
                }
                NotifyActionTiming(state, owner, card, CardEffectTiming.AfterAction);
                if (dealsDamage)
                    EmitStatusRemoval(state, owner, owner, StatusPolarity.Debuff, true, card.Id,
                        recipeId: "status.debuff.confusion");
                if (owner.IsAlive && owner.Health > 0)
                {
                    foreach (var actionTarget in targets)
                    {
                        ApplyCardEffectSteps(state, rng, owner, actionTarget, effect, card.Id, CardEffectTiming.AfterAction,
                            card.Kind == CardKind.Ultimate, CardHealthDamageTotal(state, card.Id, actionTarget.Id), includeGroupEffects: actionTarget == targets[0],
                            actualHealthDamage: (int)Math.Min(int.MaxValue, resolution.HealthDamageBySource.GetValueOrDefault(owner.Id)),
                            resolution: resolution, skipAfterActionFollowUps: true);
                    }
                }
                FinishSupportAction(state, owner, card, effect, targets, rng, resolution);
                CharacterPassiveRuntime.ResolveActionDamageReactions(state, card.Id);
                ResolvePendingPassiveEffects(state, card.Id);
                ResolveCompletedActionOutputs(state, card.Id);
                FinalizeAllPendingDefeats(state, targets, pendingDefeats, card.Id, owner, card);
                if (consumeSourceStacks && !IsActionCardEffectsDisabled(owner, card)) ConsumeSourceStackLayers(state, owner, effect, card.Id);
                if (dealsDamage) ResolveActionLifesteal(state, resolution, card.Id);
                FinalizeAllPendingDefeats(state, targets, pendingDefeats, card.Id, owner, card);
                if (dealsDamage) ResolveAuthoredRetaliations(state, owner, targets, card, rng);
                if (dealsDamage) ResolveActionReflect(state, resolution, card.Id);
            }
            finally { state.DeferRedirectDamage = previousDeferRedirect; }
            foreach (var defeatedProtector in CombatPolicySystem.FlushPendingRedirectDamages(state, card.Id))
                if (!pendingDefeats.Contains(defeatedProtector)) pendingDefeats.Add(defeatedProtector);
            ResolveDeferredFreezes(state, owner, card, resolution.Elemental);
            ResolveCompletedActionOutputs(state, card.Id);
            FinalizeAllPendingDefeats(state, targets, pendingDefeats, card.Id, owner, card);
        }

        private static void EmitActionTiming(BattleState state, FighterState owner, CardState card, CardEffectTiming timing)
        {
            AddActionTimingEvent(state, owner, card, timing);
            if (timing == CardEffectTiming.BeforeAction || timing == CardEffectTiming.AfterAction)
                NotifyActionTiming(state, owner, card, timing);
        }

        private static void AddActionTimingEvent(BattleState state, FighterState owner, CardState card, CardEffectTiming timing)
        {
            AddEvent(state, BattleEventKind.ActionTiming, owner.Id, null, card.Id, 0, timing.ToString());
            state.Events[state.Events.Count - 1].Timing = timing;
        }

        private static void NotifyActionTiming(BattleState state, FighterState owner, CardState card, CardEffectTiming timing)
        {
            var committed = state.Events.FindLast(e => (e.Kind == BattleEventKind.CardPlayed || e.Kind == BattleEventKind.CounterStarted) && e.CardId == card.Id);
            if (timing == CardEffectTiming.BeforeAction && committed?.Kind == BattleEventKind.CardPlayed)
            {
                var before = owner.Statuses.Instances.ConvertAll(s => s.Clone());
                var oldMaximum = Math.Max(1, StatusSystem.GetEffectiveStats(owner).MaxHealth);
                foreach (var status in before)
                    if (status.Recipe?.BreakRule == StatusBreakRule.OnCardUsed) owner.Statuses.RemoveInstance(status.InstanceId);
                if (before.Count != owner.Statuses.Instances.Count)
                {
                    StatusSystem.RescaleCurrentHealthForMaxHealthChange(owner, oldMaximum);
                    var shieldRemoved = RemoveExpiredBarrierShield(owner, before);
                    AddEvent(state, BattleEventKind.StatusRemoved, owner.Id, owner.Id, card.Id,
                        before.Count - owner.Statuses.Instances.Count, "Statuses broken by card use.");
                    var removal = state.Events[state.Events.Count - 1];
                    removal.StatusesAfter = owner.Statuses.Instances.ConvertAll(s => s.Clone());
                    if (shieldRemoved > 0) { removal.ShieldAfter = owner.Shield; removal.ShieldChanged = true; }
                    CharacterPassiveRuntime.RecordStatusRemovals(state, owner, owner, before, StatusRemovalReason.Broken, card.Id, true);
                }
            }
            var skillSlot = card.Kind == CardKind.Ultimate ? 0
                : owner?.Definition?.Skills?.Find(s => s != null && s.Id == card.SkillId)?.Slot ?? 0;
            var damageElement = ElementId.None;
            if (owner != null && card != null && AbilityVariantSystem.TryResolve(owner, card, out var resolvedCardEff) &&
                resolvedCardEff.Kind == EffectKind.Damage)
                damageElement = StatusSystem.ResolveDamageElement(owner, resolvedCardEff.DamageElement);
            CharacterPassiveRuntime.NotifyAction(state, timing == CardEffectTiming.BeforeAction ? PassiveEventKind.BeforeAction : PassiveEventKind.AfterAction,
                owner, FindFighter(state, committed?.TargetId), card.Id, true,
                card.Kind == CardKind.Ultimate, CardRules.GetEffectCategory(card), card.Rank, skillSlot,
                isSingleTargetCard: card.TargetScope == EffectTargetScope.SelectedEnemy,
                isCounter: card.Id?.Contains(":counter:") == true || card.Id?.Contains(":cast:") == true,
                damageElement: damageElement);
        }

        private static bool IsAttack(CardCategory category) => category == CardCategory.Attack || category == CardCategory.AttackDebuff;

        private static bool IsActionCardEffectsDisabled(FighterState owner, CardState card) =>
            owner != null && card != null &&
            (card.Id == null || !card.Id.Contains(":counter:")) &&
            StatusSystem.IsCardEffectDisabled(owner, CardRules.GetEffectCategory(card), card.Kind == CardKind.Ultimate);

        private static EffectTargetScope ResolveCounterTargetScope(StatusRecipeDefinition recipe)
        {
            var declared = recipe?.CounterTarget ?? EffectTargetScope.SelectedEnemy;
            var effectTarget = recipe?.CounterEffect?.Target ?? declared;
            if (declared == EffectTargetScope.AllEnemies || effectTarget == EffectTargetScope.AllEnemies)
                return EffectTargetScope.AllEnemies;
            if (declared == EffectTargetScope.SelectedEnemy ||
                declared == EffectTargetScope.TriggerActor ||
                declared == EffectTargetScope.TriggerTarget)
                return EffectTargetScope.SelectedEnemy;
            return declared;
        }

        private static void ResolveStanceCounters(BattleState state, FighterState attacker,
            List<FighterState> defenders, CardState attackingCard, DeterministicRandom rng,
            bool triggeredByDamage = false)
        {
            if (attacker == null || !attacker.IsAlive || defenders == null || defenders.Count == 0 || attackingCard == null) return;
            if (attackingCard.Kind == CardKind.Ultimate) return;
            if (attackingCard.Id != null && attackingCard.Id.Contains(":counter:")) return;
            if (!triggeredByDamage && !IsAttack(CardRules.GetEffectCategory(attackingCard))) return;
            var hostileDefenders = new List<FighterState>();
            foreach (var d in defenders)
                if (d != null && d.Side != attacker.Side) hostileDefenders.Add(d);
            if (hostileDefenders.Count == 0) return;

            var counterCandidates = new List<(FighterState Defender, bool DirectlyTargeted)>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var d in hostileDefenders)
                if (seen.Add(d.Id)) counterCandidates.Add((d, true));
            foreach (var teammate in state.OtherTeam(attacker.Side).LivingActive())
                if (seen.Add(teammate.Id)) counterCandidates.Add((teammate, false));

            foreach (var (defender, directlyTargeted) in counterCandidates)
            {
                if (!attacker.IsAlive || !defender.IsAlive || defender.Health <= 0) continue;
                if (StatusSystem.BlocksNonGreyStatuses(defender) || StatusSystem.IsCounterOrFollowUpBlocked(defender) ||
                    StatusSystem.IsCardUseBlocked(defender, CardCategory.Attack, 1, false, false)) continue;
                var counters = new List<StatusInstance>(defender.Statuses.Instances);
                foreach (var stance in counters)
                {
                    if (!attacker.IsAlive || !defender.IsAlive || stance.Recipe?.CounterEnabled != true || stance.Recipe.CounterEffect == null ||
                        !defender.Statuses.Instances.Contains(stance)) continue;
                    if (!directlyTargeted && !stance.Recipe.CounterTriggersOnAllyAttacked) continue;
                    var recipe = stance.Recipe;
                    var counterContext = new CardEffectContext
                    {
                        Battle = state,
                        EffectOwner = defender,
                        Actor = attacker,
                        SelectedTarget = defender,
                        RootActionId = attackingCard.Id,
                        CardCategory = CardRules.GetEffectCategory(attackingCard),
                        CardRank = attackingCard.Rank,
                        IsUltimate = attackingCard.Kind == CardKind.Ultimate
                    };
                    if (!CardEffectSystem.ConditionsPass(recipe.CounterConditions, counterContext, attacker)) continue;
                    var counterTargetScope = ResolveCounterTargetScope(recipe);
                    var counter = new CardState
                    {
                        Id = attackingCard.Id + ":counter:" + stance.InstanceId,
                        OwnerFighterId = defender.Id,
                        Kind = CardKind.Skill,
                        Category = recipe.CounterCategory,
                        EffectCategory = recipe.CounterCategory,
                        TargetScope = counterTargetScope,
                        Rank = 1
                    };
                    var targets = counter.TargetScope == EffectTargetScope.SelectedEnemy
                        ? new List<FighterState> { attacker } : ResolveActionTargets(state, defender, counter, attacker.Id, rng);
                    if (targets.Count == 0) continue;
                    var effect = recipe.CounterEffect.ToRuntimeEffect();
                    effect.Target = counterTargetScope;
                    var counterDealsDamage = IsAttack(counter.Category) && effect.Kind == EffectKind.Damage;
                    var resolution = new ActionResolutionContext { EventStart = state.Events.Count, Card = counter, RequiresSuccessfulHit = counterDealsDamage, AbilityEffect = effect, DeferEntityFollowUps = true };
                    using var counterImpact = counterDealsDamage ? OpenImpact(state, resolution, defender, counter, effect) : null;
                    PrepareSupportAction(state, defender, counter, effect, targets, resolution, rng);
                    resolution.AttackTargets.UnionWith(targets.ConvertAll(item => item.Id));
                    AddEvent(state, BattleEventKind.CounterStarted, defender.Id, targets[0].Id, counter.Id, 0, "COUNTER");
                    var started = state.Events[state.Events.Count - 1];
                    started.Card = counter.Clone();
                    started.TargetIds = targets.ConvertAll(f => f.Id);
                    started.CounterIsTeamWide = !directlyTargeted || targets.Count > 1 || counter.TargetScope == EffectTargetScope.AllEnemies;
                    started.CounterAnimation = recipe.CounterEffect.CounterAnimation?.Clone() ?? new CounterAnimationDefinition();
                    SetAttackFacts(started, effect, counterDealsDamage);
                    EmitActionTiming(state, defender, counter, CardEffectTiming.BeforeAction);
                    ApplyCardEffectSteps(state, rng, defender, targets[0], effect, counter.Id, CardEffectTiming.BeforeAction,
                        resolution: resolution);
                    CharacterPassiveRuntime.Refresh(state);
                    EmitActionTiming(state, defender, counter, CardEffectTiming.Damaging);
                    foreach (var target in targets)
                        ApplyCardEffectSteps(state, rng, defender, target, effect, counter.Id, CardEffectTiming.Damaging,
                            includeGroupEffects: target == targets[0], resolution: resolution);
                    CharacterPassiveRuntime.Refresh(state);
                    ResolveCardActionBody(state, defender, targets, counter, effect, rng, resolution,
                        dealsDamage: counterDealsDamage, allowCounter: false, consumeSourceStacks: false);
                    AddEvent(state, BattleEventKind.CounterEnded, defender.Id, attacker.Id, counter.Id, 0, "Counter complete.");
                    if (recipe.CounterMaxTriggers > 0 && defender.Statuses.Instances.Contains(stance))
                    {
                        stance.CounterTriggersRemaining--;
                        if (stance.CounterTriggersRemaining <= 0)
                        {
                            var beforeConsume = defender.Statuses.Instances.ConvertAll(s => s.Clone());
                            var oldMax = Math.Max(1, StatusSystem.GetEffectiveStats(defender).MaxHealth);
                            var removeId = !string.IsNullOrEmpty(stance.ParentInstanceId) ? stance.ParentInstanceId : stance.InstanceId;
                            defender.Statuses.RemoveInstance(removeId);
                            StatusSystem.RescaleCurrentHealthForMaxHealthChange(defender, oldMax);
                            var shieldRemoved = RemoveExpiredBarrierShield(defender, beforeConsume);
                            AddEvent(state, BattleEventKind.StatusRemoved, defender.Id, defender.Id, counter.Id,
                                beforeConsume.Count - defender.Statuses.Instances.Count, null);
                            var removedEvt = state.Events[state.Events.Count - 1];
                            removedEvt.StatusesAfter = defender.Statuses.Instances.ConvertAll(s => s.Clone());
                            if (shieldRemoved > 0) { removedEvt.ShieldAfter = defender.Shield; removedEvt.ShieldChanged = true; }
                            CharacterPassiveRuntime.RecordStatusRemovals(state, defender, defender, beforeConsume,
                                StatusRemovalReason.Consumed, counter.Id, false);
                            CharacterPassiveRuntime.Refresh(state);
                        }
                    }
                    if (state.Team(attacker.Side).LivingActive().Count == 0 || state.Team(defender.Side).LivingActive().Count == 0) return;
                }
            }
        }

        private static List<FighterState> ResolveActionTargets(BattleState state, FighterState owner,
            CardState card, string requestedTargetId, DeterministicRandom rng)
        {
            var result = new List<FighterState>();
            var friendly = state.Team(owner.Side);
            var enemy = state.OtherTeam(owner.Side);
            switch (card.TargetScope)
            {
                case EffectTargetScope.Self:
                    if (owner.IsAlive && !owner.IsReserve) result.Add(owner);
                    break;
                case EffectTargetScope.SelectedAlly:
                    var ally = friendly.FindFighter(requestedTargetId);
                    if (ally != null && ally.IsAlive && !ally.IsReserve) result.Add(ally);
                    break;
                case EffectTargetScope.AllAllies:
                    result.AddRange(friendly.LivingActive());
                    break;
                case EffectTargetScope.AllEnemies:
                {
                    var forced = CardTargetingSystem.GetForcedTarget(state, owner, card);
                    if (forced != null) result.Add(forced);
                    else result.AddRange(enemy.LivingActive());
                    break;
                }
                default:
                {
                    var forced = CardTargetingSystem.GetForcedTarget(state, owner, card);
                    if (forced != null) { result.Add(forced); break; }
                    var autoLowest = CardTargetingSystem.GetAutoTargetLowestHealthEnemy(state, owner, card);
                    if (autoLowest != null) { result.Add(autoLowest); break; }
                    var target = enemy.FindFighter(requestedTargetId);
                    var taunter = CardTargetingSystem.GetActiveTaunter(enemy);
                    if (!CardTargetingSystem.IgnoresTaunt(state, owner, card, target) && taunter != null) target = taunter;
                    if (target == null || !target.IsAlive || target.IsReserve) target = RandomValidTarget(enemy, rng);
                    if (target != null) result.Add(target);
                    break;
                }
            }
            return result;
        }

        private static void SetAttackFacts(BattleEvent item, EffectDefinition effect, bool isAttack)
        {
            if (!isAttack || effect.Kind != EffectKind.Damage) return;
            item.HitCount = effect.DamageHitCount;
            item.AttackRange = effect.Attack?.Range ?? AttackRange.Close;
        }

        private static List<FighterState> ResolveDamageHits(BattleState state, FighterState owner,
            List<FighterState> targets, CardState card, EffectDefinition effect, DeterministicRandom rng,
            ActionResolutionContext resolution)
        {
            resolution.DeferFatalDamage = true;
            var hitCount = effect.DamageHitCount;
            var pendingDefeats = resolution.PendingDefeats;
            // Hit-major ordering lets every AOE recipient react together, then advances the combo.
            for (var hitIndex = 1; hitIndex <= hitCount; hitIndex++)
            {
                // HP reaching zero does not interrupt this card's sequence. Defeat is finalized
                // at the action boundary, after every original recipient receives every hit.
                if (!owner.IsAlive) break;
                AddEvent(state, BattleEventKind.HitStarted, owner.Id, targets[0].Id, card.Id, 0, "Hit " + hitIndex + "/" + hitCount);
                var marker = state.Events[state.Events.Count - 1];
                resolution.HitIndex = hitIndex;
                resolution.ImpactBatchId = marker.Id;
                resolution.ImpactEventStart = state.Events.Count;
                marker.ImpactBatchId = marker.Id;
                resolution.HitContacts.Clear();
                SetAttackFacts(marker, effect, true);
                marker.HitIndex = hitIndex;
                foreach (var target in targets)
                {
                    // A fighter reduced to zero HP remains in the action until its final hit.
                    // Keep it in each hit marker so playback can show the usual FCT and hurt beat.
                    if (!target.IsAlive) continue;
                    marker.TargetIds.Add(target.Id);
                    if (ResolveCardDamage(state, owner, target, card, effect, rng,
                        target == targets[0], resolution, hitIndex, hitCount) && !pendingDefeats.Contains(target))
                        pendingDefeats.Add(target);
                }
                if (hitIndex == 1 && resolution != null && resolution.FirstHitEffects.Count > 0)
                {
                    foreach (var apply in resolution.FirstHitEffects) apply();
                    resolution.FirstHitEffects.Clear();
                }
                CommitElementalHitBatch(state, owner, card, resolution, rng, pendingDefeats);
                if (!IsActionCardEffectsDisabled(owner, card) && effect.Spread?.Timing == SpreadTiming.Normal)
                    ResolveSpread(state, resolution, resolution.HitContacts.Values);
                StampImpactEvents(state, resolution, resolution.ImpactEventStart);
            }
            return pendingDefeats;
        }

        private static bool ResolveCardDamage(BattleState state, FighterState owner,
            FighterState target, CardState card, EffectDefinition effect, DeterministicRandom rng,
            bool includeGroupEffects = true, ActionResolutionContext resolution = null, int hitIndex = 1, int hitCount = 1)
        {
            if (target == null || !target.IsAlive) return false;
            if (!EffectConditionsPass(state, owner, target, effect, card?.Id, card?.Kind == CardKind.Ultimate,
                card == null ? CardCategory.Attack : CardRules.GetEffectCategory(card), card?.Rank ?? 0)) return false;
            var cardEffectsDisabled = IsActionCardEffectsDisabled(owner, card);
            var attackEffect = cardEffectsDisabled ? null : FindAttackEffect(effect.KeywordId);
            if (effect.Family != DamageFamily.Additional && attackEffect != null)
            {
                if (attackEffect.Kind == AttackEffectKind.RemoveBuff)
                    EmitStatusRemoval(state, owner, target, StatusPolarity.Buff, true, card.Id);
                if (attackEffect.Kind == AttackEffectKind.CancelStance)
                    RemoveStances(state, owner, target, card.Id);
            }
            var calculation = AttackEffectSystem.Prepare(attackEffect, state, owner, target, effect.Family, card, dotType: effect.DotType);
            if (!cardEffectsDisabled && effect.Family != DamageFamily.Additional)
                AttackCommandSystem.ApplyAbilityCommands(resolution?.AbilityEffect ?? effect,
                    CreateSequenceContext(state, owner, target, card.Id, card.Kind == CardKind.Ultimate, resolution), calculation);
            ApplySupportHit(state, owner, target, effect, resolution, calculation);
            var isUltimateCard = card?.Kind == CardKind.Ultimate;
            var isDamageImmune = CombatPolicySystem.IsDamageImmune(target);
            var isEvaded = !isUltimateCard && target.Statuses.Instances.Exists(s => s.Recipe?.EvadeAttacks == true);
            if (!isUltimateCard && !isDamageImmune && !isEvaded)
            {
                if (resolution != null && resolution.StatEvadeByTarget.TryGetValue(target.Id, out var cachedEvade))
                    isEvaded = cachedEvade;
                else
                {
                    var evadeBp = Math.Max(0, calculation.Defender.EvadeBp);
                    var statEvaded = false;
                    if (evadeBp > 0 && rng != null)
                    {
                        var perceptionOffset = calculation.Attacker.PerceptionBp - 10000;
                        var evadeChanceBp = Math.Max(0, Math.Min(10000, evadeBp - perceptionOffset));
                        statEvaded = evadeChanceBp >= 10000 || (evadeChanceBp > 0 && rng.NextBasisPoints() < evadeChanceBp);
                    }
                    if (resolution != null) resolution.StatEvadeByTarget[target.Id] = statEvaded;
                    isEvaded = statEvaded;
                }
            }
            if (isDamageImmune || isEvaded)
            {
                AddEvent(state, BattleEventKind.AttackEvaded, owner.Id, target.Id, card.Id, 0,
                    isDamageImmune ? "Invincible" : "Evade");
                state.Events[state.Events.Count - 1].HitIndex = hitIndex;
                state.Events[state.Events.Count - 1].HitCount = hitCount;
                state.Events[state.Events.Count - 1].AttackRange = effect.Attack?.Range ?? AttackRange.Close;
                RecordSupportIncomingAttack(state, owner, target, card);
                if (isEvaded && hitIndex == 1)
                    CharacterPassiveRuntime.NotifyAttackEvaded(state, owner, target, card.Id, cardOrigin: true, isUltimate: false);
                return false;
            }
            foreach (var passiveId in calculation.TriggeredPassiveReactionIds)
                AddEvent(state, BattleEventKind.PassiveTriggered, owner.Id, target.Id, card.Id, 0,
                    "Passive Trigger: " + passiveId);
            if (!cardEffectsDisabled && effect.AttributeAdvantageDamageBonusBp > 0 &&
                AttributeRules.GetAffinity(owner.Definition?.AttributeId, target.Definition?.AttributeId) == AttributeAffinity.Advantage)
                calculation.Policy.OutgoingIncreaseBp = (int)Math.Min(int.MaxValue,
                    (long)calculation.Policy.OutgoingIncreaseBp + effect.AttributeAdvantageDamageBonusBp);
            var attacker = calculation.Attacker;
            var defender = calculation.Defender;
            var baseAmount = effect.Scaling switch
            {
                StatScaling.Attack => attacker.Attack,
                StatScaling.Defense => attacker.Defense,
                StatScaling.MaxHealth => attacker.MaxHealth,
                StatScaling.CurrentHealth => Math.Max(0, target.Health),
                StatScaling.MissingHealth => Math.Max(0, attacker.MaxHealth - owner.Health),
                StatScaling.SpecificStat => attacker.Get(effect.ScalingStat),
                _ => effect.Magnitude
            };
            if (effect.Scaling == StatScaling.Fixed) baseAmount = effect.Magnitude;
            var damageStatusesBefore = target.Statuses.Instances.ConvertAll(s => s.Clone());
            var freezeBreakBonusBp = 0;
            var freezeBroken = !CombatPolicySystem.IsDamageFamilyImmune(target, effect.Family) &&
                StatusSystem.BreakFreezeOnAttack(target, out freezeBreakBonusBp);
            if (freezeBroken && freezeBreakBonusBp > 0 && resolution != null)
                resolution.FreezeBreakBonusByTarget[target.Id] = freezeBreakBonusBp;
            var activeFreezeBonusBp = freezeBreakBonusBp > 0 ? freezeBreakBonusBp
                : (resolution != null && resolution.FreezeBreakBonusByTarget.TryGetValue(target.Id, out var storedFreezeBonusBp)
                    ? storedFreezeBonusBp : 0);
            if (activeFreezeBonusBp > 0)
                calculation.Policy.FinalTakenIncreaseBp = (int)Math.Min(int.MaxValue,
                    (long)calculation.Policy.FinalTakenIncreaseBp + activeFreezeBonusBp);
            var keywordFactor = cardEffectsDisabled ? 10000 : (int)Math.Min(int.MaxValue,
                (long)Math.Max(0, effect.KeywordFactorBp) * Math.Max(0, calculation.KeywordFactorBp) / 10000);
            var coefficientBp = cardEffectsDisabled ? effect.CoefficientBp : SourceStackCoefficient(owner, effect, resolution);
            var packet = new DamagePacket { BaseAmount = baseAmount, CoefficientBp = coefficientBp,
                KeywordFactorBp = keywordFactor, VarianceBp = RollDamageVarianceBp(rng, effect.Family),
                Policy = calculation.Policy, HitIndex = hitIndex, HitCount = hitCount };
            if (!cardEffectsDisabled)
                CombatPolicySystem.ApplyProfile(packet.Policy, effect.DamageProfile);
            var critRoll = -1;
            var blockRoll = -1;
            if (effect.Family != DamageFamily.Destructive)
            {
                critRoll = rng.NextBasisPoints();
                var critChance = Math.Max(0, Math.Min(10000, attacker.CritChanceBp - defender.CritResistanceBp));
                if (calculation.Policy.CannotCrit || !calculation.Policy.GuaranteedCritical && critRoll >= critChance) blockRoll = rng.NextBasisPoints();
            }
            var damage = DamageResolver.Resolve(packet, attacker, defender, target.Health, target.Shield, critRoll, blockRoll);
            if (damage.WasCritical && resolution != null)
            {
                resolution.CriticalTargets.Add(target.Id);
                resolution.CritChanceByCriticalTarget[target.Id] = attacker.CritChanceBp;
            }
            if (damage.WasBlocked) resolution?.BlockedTargets.Add(target.Id);
            var elementalContact = PrepareElementalContact(state, owner, target, effect, resolution, packet, attacker, hitIndex);
            if (packet.Policy.Element != ElementId.None || effect.ElementalApplication != null)
                damage = DamageResolver.Resolve(packet, attacker, defender, target.Health, target.Shield, critRoll, blockRoll);
            var policyReceipt = CombatPolicySystem.PrepareIncomingDamage(state, owner, target, damage, packet.Policy, card.Id,
                new CardEffectContext { CardCategory = CardRules.GetEffectCategory(card), CardRank = card.Rank,
                    IsUltimate = card.Kind == CardKind.Ultimate, HitIndex = hitIndex, HitCount = hitCount });
            if (!target.CannotDie) target.Health = damage.RemainingHealth;
            target.Shield = damage.RemainingShield;
            var barrierBroken = ConsumeBarrierShield(target, damage.ShieldLost);
            AddEvent(state, BattleEventKind.DamageApplied, owner.Id, target.Id, card.Id, damage.CalculatedDamage,
                (damage.WasCritical ? "Critical. " : string.Empty) + (damage.WasBlocked ? "Blocked. " : string.Empty));
            state.Events[state.Events.Count - 1].HealthAfter = target.Health;
            state.Events[state.Events.Count - 1].ShieldAfter = target.Shield;
            state.Events[state.Events.Count - 1].WasCritical = damage.WasCritical;
            state.Events[state.Events.Count - 1].WasBlocked = damage.WasBlocked;
            state.Events[state.Events.Count - 1].WasEndured = damage.WasEndured;
            state.Events[state.Events.Count - 1].WasDamageImmune |= damage.WasDamageImmune;
            state.Events[state.Events.Count - 1].Affinity = AttributeRules.GetAffinity(owner.Definition?.AttributeId, target.Definition?.AttributeId);
            state.Events[state.Events.Count - 1].ShieldLost = damage.ShieldLost;
            state.Events[state.Events.Count - 1].FormulaDamage = damage.FormulaDamage;
            state.Events[state.Events.Count - 1].ConstructAbsorbed = damage.ConstructAbsorbed;
            state.Events[state.Events.Count - 1].HealthLost = target.CannotDie ? 0 : damage.HealthLost;
            if (barrierBroken || freezeBroken)
                state.Events[state.Events.Count - 1].StatusesAfter = target.Statuses.Instances.ConvertAll(s => s.Clone());
            state.Events[state.Events.Count - 1].HitIndex = hitIndex;
            state.Events[state.Events.Count - 1].HitCount = hitCount;
            state.Events[state.Events.Count - 1].AttackRange = effect.Attack?.Range ?? AttackRange.Close;
            var hitEvent = state.Events[state.Events.Count - 1];
            if (freezeBroken) QueueShatter(state, target, hitEvent, resolution?.Elemental);
            hitEvent.DamageOrigin = ElementalDamageOrigin.Card;
            hitEvent.DamageElement = packet.Policy.Element;
            hitEvent.DamageFamily = packet.Policy.Family;
            hitEvent.DotType = packet.Policy.Family == DamageFamily.DamageOverTime ? effect.DotType : DotType.None;
            if (packet.Policy.Element != ElementId.None) hitEvent.RootActionId = card.Id;
            if (elementalContact != null && damage.CalculatedDamage > 0 && resolution?.Elemental != null &&
                resolution.Elemental.Applications.Add(target.Id))
            {
                resolution.Elemental.AmplificationByTarget[target.Id] = packet.Policy.AmplificationBp;
                hitEvent.RootActionId = card.Id;
                hitEvent.ElementalReaction = elementalContact.Decision?.Reaction.Id ?? ElementalReactionId.None;
                elementalContact.ParentEventId = hitEvent.Id;
                elementalContact.HealthDamage = target.CannotDie ? 0 : damage.HealthLost;
                elementalContact.ShieldDamage = damage.ShieldLost;
                resolution.Elemental.Pending.Add(elementalContact);
            }
            hitEvent.HasHitReaction = true;
            RecordImpactDamage(resolution, target, damage, hitEvent);
            var inStance = HitReactionRules.IsInStance(target);
            hitEvent.Reaction = HitReactionRules.Resolve(effect.Attack, inStance, hitIndex, hitCount,
                damage.WasEndured, WasStanceCancelledThisAction(state, card.Id, target.Id));
            hitEvent.WasReactionResisted = inStance && !damage.WasEndured && effect.Attack?.Reaction != HitReaction.None;
            CharacterPassiveRuntime.RecordStatusRemovals(state, owner, target, damageStatusesBefore,
                StatusRemovalReason.Broken, card.Id);
            CombatPolicySystem.NotifyDamageCommitted(state, owner, target, damage, policyReceipt, card.Id);
            foreach (var status in target.Statuses.Instances)
                if (status.Recipe?.RecoverDamageTakenBp > 0)
                    status.DamageTaken = (int)Math.Min(int.MaxValue, (long)status.DamageTaken + damage.HealthLost);
            resolution?.Record(owner, target, damage.HealthLost, damage.CalculatedDamage,
                Math.Max(0, StatusSystem.GetEffectiveStats(target).ReflectDamageBp));
            CharacterPassiveRuntime.NotifyDamageResolved(state, owner, target, damage.CalculatedDamage, card.Id,
                cardOrigin: true, isUltimate: card.Kind == CardKind.Ultimate, family: packet.Policy.Family,
                category: CardRules.GetEffectCategory(card), cardRank: card.Rank, wasCritical: damage.WasCritical,
                wasBlocked: damage.WasBlocked, hitIndex: hitIndex, hitCount: hitCount, deferUntilActionResolved: true);
            RecordSupportIncomingAttack(state, owner, target, card);

            var hasSequenceGaugeDrain = effect?.Sequence != null && effect.Sequence.Exists(s => s?.Effect?.Kind == EffectKind.ChangePowerGauge);
            if (!cardEffectsDisabled && hitIndex == hitCount && !hasSequenceGaugeDrain && target.IsAlive && target.Health > 0 &&
                (resolution?.SuccessfulHitTargets.Contains(target.Id) ?? damage.CalculatedDamage > 0))
            {
                var drain = 0;
                if (effect.PowerGaugeAmount < 0) drain = -effect.PowerGaugeAmount;
                else if (string.Equals(effect.KeywordId, "Depletes", StringComparison.OrdinalIgnoreCase))
                {
                    drain = card.Kind == CardKind.Ultimate
                        ? (owner.Definition?.Id == "fighter.king94" ? 3 : 5)
                        : card.Rank;
                }
                else if (attackEffect?.Kind == AttackEffectKind.Clash &&
                    owner.PowerGauge >= (attackEffect.SecondaryValue > 0 ? attackEffect.SecondaryValue : 4))
                {
                    drain = 1;
                }
                if (drain > 0)
                {
                    CharacterPassiveRuntime.ChangePowerGauge(state, owner, target, -drain, card.Id, cardOrigin: true, isUltimate: card.Kind == CardKind.Ultimate);
                }
            }
            var isDefeated = !target.CannotDie && (damage.Executed || target.Health <= 0);
            if (isDefeated)
            {
                target.Health = 0;
            }
            return isDefeated;
        }

        private static void FinalizeAllPendingDefeats(BattleState state, IReadOnlyList<FighterState> targets,
            List<FighterState> pendingDefeats, string cardId, FighterState source = null, CardState card = null)
        {
            if (state == null) return;
            pendingDefeats ??= new List<FighterState>();
            if (targets != null)
                foreach (var recipient in targets)
                    if (recipient != null && recipient.IsAlive && recipient.Health <= 0 && !recipient.CannotDie &&
                        !pendingDefeats.Contains(recipient))
                        pendingDefeats.Add(recipient);
            foreach (var team in new[] { state.Player, state.Opponent })
            foreach (var fighter in team.Fighters)
                if (fighter != null && fighter.IsAlive && fighter.Health <= 0 && !fighter.CannotDie &&
                    !pendingDefeats.Contains(fighter))
                    pendingDefeats.Add(fighter);
            ApplyPendingDefeats(state, pendingDefeats, cardId, source, card);
        }

        private static void FinalizePendingDefeats(BattleState state, IReadOnlyList<FighterState> targets,
            List<FighterState> pendingDefeats, string cardId, FighterState source = null, CardState card = null)
        {
            if (pendingDefeats == null) return;
            if (targets != null)
                foreach (var recipient in targets)
                    if (recipient != null && recipient.IsAlive && recipient.Health <= 0 && !recipient.CannotDie &&
                        !pendingDefeats.Contains(recipient))
                        pendingDefeats.Add(recipient);
            ApplyPendingDefeats(state, pendingDefeats, cardId, source, card);
        }

        private static void ApplyPendingDefeats(BattleState state, List<FighterState> pendingDefeats,
            string cardId, FighterState source = null, CardState card = null)
        {
            if (pendingDefeats == null || pendingDefeats.Count == 0) return;
            var defeatedAny = false;
            // Drain via snapshots so chain defeats triggered by on-defeat passives resolve safely without modifying an active iterator.
            while (pendingDefeats.Count > 0)
            {
                var batch = new List<FighterState>(pendingDefeats);
                pendingDefeats.Clear();
                foreach (var target in batch)
                {
                    if (target == null || !target.IsAlive || target.Health > 0 || target.CannotDie) continue;
                    BattleEvent entityLethalContact = null;
                    BattleEvent lethalContact = null;
                    // A deferred defeat may have been caused by an allied entity rather than this card's caster.
                    // Stop at the latest real lethal contact so an earlier summon hit cannot steal later card credit.
                    for (var eventIndex = state.Events.Count - 1; eventIndex >= 0; eventIndex--)
                    {
                        var fact = state.Events[eventIndex];
                        if (fact.Kind != BattleEventKind.DamageApplied || fact.TargetId != target.Id ||
                            fact.HealthAfter != 0 || fact.HealthLost <= 0) continue;
                        lethalContact = fact;
                        if (!string.IsNullOrEmpty(fact.EntityId) && fact.SourceId == fact.EntityOwnerFighterId)
                            entityLethalContact = fact;
                        break;
                    }
                    target.Health = 0;
                    target.IsAlive = false;
                    target.PowerGauge = 0;
                    if (entityLethalContact == null)
                    {
                        var killerId = lethalContact?.ReflectionContributions?.FindLast(contribution => contribution.HealthLost > 0)?.SourceId
                            ?? lethalContact?.SourceId;
                        var killer = FindFighter(state, killerId) ?? source;
                        ApplyFighterDefeat(state, target, cardId, killer, killer?.Id == source?.Id ? card : null);
                    }
                    else
                    {
                        var defeatEventIndex = state.Events.Count;
                        ApplyFighterDefeat(state, target, entityLethalContact.RootActionId ?? entityLethalContact.CardId,
                            FindFighter(state, entityLethalContact.SourceId));
                        var defeat = state.Events[defeatEventIndex];
                        defeat.EntityId = entityLethalContact.EntityId;
                        defeat.EntityOwnerFighterId = entityLethalContact.EntityOwnerFighterId;
                        defeat.EntityDefinitionId = entityLethalContact.EntityDefinitionId;
                        defeat.ParentEventId = entityLethalContact.Id;
                    }
                    defeatedAny = true;
                }
            }
            if (defeatedAny) CharacterPassiveRuntime.Refresh(state);
        }

        private static void ApplyFighterDefeat(BattleState state, FighterState target, string cardId,
            FighterState source = null, CardState sourceCard = null)
        {
            var team = state.Team(target.Side);
            var removedCards = team.Hand.FindAll(card => card.OwnerFighterId == target.Id);
            foreach (var card in removedCards) team.Hand.Remove(card);
            AddEvent(state, BattleEventKind.FighterDefeated, target.Id, null, cardId, 0, "Fighter defeated.");
            CharacterPassiveRuntime.NotifyFighterDefeated(state, target, source, cardId,
                cardOrigin: sourceCard != null, isUltimate: sourceCard?.Kind == CardKind.Ultimate,
                category: sourceCard == null ? CardCategory.Attack : CardRules.GetEffectCategory(sourceCard),
                cardRank: sourceCard?.Rank ?? 0);
            MarkTriggeredReviveAndClearDefeatedState(target);
            foreach (var card in removedCards)
            {
                AddEvent(state, BattleEventKind.CardRemoved, target.Id, target.Id, cardId, 0, "Owner defeated.");
                state.Events[state.Events.Count - 1].CardId = card.Id;
                state.Events[state.Events.Count - 1].Card = card.Clone();
            }
            var mergedAfterDeath = new List<BattleEvent>();
            CardRules.MergeAdjacent(team, null, mergedAfterDeath, gaugeChanged:
                GaugeChangeHandler(state, message: "Card merge gauge gain."));
            AppendTimeline(state, mergedAfterDeath, notifyMerges: true);
        }

        private static AttackEffectRecipeDefinition FindAttackEffect(string keywordId)
        {
            if (string.IsNullOrWhiteSpace(keywordId)) return null;
            var raw = keywordId.Trim().ToLowerInvariant();
            if (raw == "remove-stance" || raw == "cancelstance" || raw == "removestance") raw = "attack.cancel-stance";
            var stripped = raw.Replace("-", "").Replace("_", "").Replace(".", "").Replace(" ", "");
            if (stripped.StartsWith("attack")) stripped = stripped.Substring("attack".Length);
            return StandardAttackEffects.Find(item =>
            {
                if (item == null) return false;
                var itemStripped = item.Id.Replace("-", "").Replace("_", "").Replace(".", "").Replace(" ", "").ToLowerInvariant();
                if (itemStripped.StartsWith("attack")) itemStripped = itemStripped.Substring("attack".Length);
                return string.Equals(stripped, itemStripped, StringComparison.OrdinalIgnoreCase);
            });
        }

        private static void AdvanceActionClock(BattleState state)
        {
            var previousMaxHealth = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var fighter in state.Player.Fighters)
                AdvanceStatuses(state, fighter, StatusDurationClock.ActionEnd, null, previousMaxHealth);
            foreach (var fighter in state.Opponent.Fighters)
                AdvanceStatuses(state, fighter, StatusDurationClock.ActionEnd, null, previousMaxHealth);
            CharacterPassiveRuntime.Refresh(state, previousMaxHealthOverrides: previousMaxHealth);
        }

        private static bool IsStanceStatus(EffectOperationDefinition effect) => effect?.Kind == EffectKind.ApplyStatus &&
            effect.StatusRecipe != null && ((effect.StatusRecipe.Behavior & StatusBehavior.Stance) != 0 ||
            effect.StatusRecipe.Tags?.Contains(CombatTags.Stance) == true);

        private static bool HasDeferredStanceGroup(EffectDefinition effect) => IsStanceStatus(effect) &&
            effect.Sequence?.Exists(step => IsStanceStatus(step?.Effect)) == true;

        private static CardEffectTiming FirstStanceSequenceTiming(EffectDefinition effect)
        {
            foreach (var step in effect?.Sequence ?? new List<CardEffectStep>())
                if (IsStanceStatus(step?.Effect)) return step.Timing;
            return CardEffectTiming.AfterAction;
        }

        private static void ApplyCardEffectSteps(BattleState state, DeterministicRandom rng, FighterState owner, FighterState target,
            EffectDefinition rootEffect, string cardId, CardEffectTiming timing, bool isUltimate = false, int triggeringDamage = 0,
            bool includeGroupEffects = true, int actualHealthDamage = 0,
            ActionResolutionContext resolution = null, bool deferStanceGroup = false,
            Dictionary<string, string> stanceRootsByTarget = null, bool finalImpactDamageOnly = false,
            bool afterActionFollowUpOnly = false, bool skipAfterActionFollowUps = false)
        {
            if (rootEffect?.Sequence == null) return;
            if (IsActionCardEffectsDisabled(owner, resolution?.Card)) return;
            var stanceGroupTiming = deferStanceGroup ? FirstStanceSequenceTiming(rootEffect) : CardEffectTiming.AfterAction;
            if (deferStanceGroup && timing == stanceGroupTiming && includeGroupEffects && stanceRootsByTarget != null)
            {
                foreach (var rootTarget in ResolveUtilityTargets(state, owner, target, rootEffect.Target, resolution?.Card))
                {
                    if (stanceRootsByTarget.ContainsKey(rootTarget.Id)) continue;
                    var eventStart = state.Events.Count;
                    ApplyCardUtilityEffectSingle(state, rng, owner, rootTarget, rootEffect, cardId, isUltimate);
                    string rootInstanceId = null;
                    for (var eventIndex = eventStart; eventIndex < state.Events.Count; eventIndex++)
                    {
                        var statusEvent = state.Events[eventIndex];
                        if (statusEvent.Kind != BattleEventKind.StatusApplied || statusEvent.TargetId != rootTarget.Id ||
                            statusEvent.StatusRecipeId != rootEffect.StatusRecipe?.Id) continue;
                        rootInstanceId = statusEvent.StatusInstanceId;
                        break;
                    }
                    stanceRootsByTarget[rootTarget.Id] = rootInstanceId ?? string.Empty;
                }
            }
            foreach (var step in rootEffect.Sequence)
            {
                if (step?.Effect == null) continue;
                var isStanceChildStep = deferStanceGroup && IsStanceStatus(step.Effect);
                if (step.Timing != timing && !(isStanceChildStep && timing == stanceGroupTiming)) continue;
                var isAfterActionFollowUp = step.Effect.Kind == EffectKind.Damage && step.Effect.DamageRecipe?.AfterActionFollowUp == true;
                if (afterActionFollowUpOnly && !isAfterActionFollowUp) continue;
                if (skipAfterActionFollowUps && isAfterActionFollowUp) continue;
                if (isAfterActionFollowUp && StatusSystem.IsCounterOrFollowUpBlocked(owner)) continue;
                var impactDamage = step.Effect.Kind == EffectKind.Damage &&
                    SequenceDamage(step.Effect.ToEffectDefinition()).Family == DamageFamily.Additional &&
                    step.Effect.DamageRecipe?.AfterActionFollowUp != true;
                if (finalImpactDamageOnly && !impactDamage) continue;
                if (!includeGroupEffects && (step.Effect.Target == EffectTargetScope.AllAllies ||
                    step.Effect.Target == EffectTargetScope.Self || step.Effect.Target == EffectTargetScope.AllEnemies)) continue;
                var resolvedEffect = step.Effect.ToEffectDefinition();
                var batch = string.IsNullOrWhiteSpace(step.BatchId) ? null :
                    rootEffect.Batches?.Find(item => item?.Id == step.BatchId);
                if (!string.IsNullOrWhiteSpace(step.BatchId) && batch == null) continue;
                var hostileBatch = batch != null && rootEffect.Sequence.Exists(member =>
                    member?.BatchId == batch.Id && IsHarmfulEffect(member.Effect) &&
                    member.Effect.Target != EffectTargetScope.Self && member.Effect.Target != EffectTargetScope.AllAllies &&
                    member.Effect.Target != EffectTargetScope.SelectedAlly);
                foreach (var effectTarget in SequenceTargets(state, owner, target, resolvedEffect, resolution))
                {
                    var damageStepKey = rootEffect.Sequence.IndexOf(step) + "\0" + effectTarget.Id;
                    if (resolution?.FinalDamageSteps.Contains(damageStepKey) == true) continue;
                    if (finalImpactDamageOnly) resolution.FinalDamageSteps.Add(damageStepKey);
                    string parentStanceInstanceId = null;
                    if (isStanceChildStep && stanceRootsByTarget != null &&
                        stanceRootsByTarget.TryGetValue(effectTarget.Id, out var stanceRootInstanceId))
                    {
                        if (string.IsNullOrEmpty(stanceRootInstanceId)) continue;
                        parentStanceInstanceId = stanceRootInstanceId;
                    }
                    // Spread effects follow the selected attack's hit. Directly attacked recipients
                    // still need their own successful hit, including each target of an area attack.
                    var hitTarget = effectTarget.Side != owner.Side &&
                        resolution?.AttackTargets.Contains(effectTarget.Id) == true ? effectTarget : target;
                    // An authored BeforeAction step must take effect before this attack is
                    // calculated. Hit-gating it would defer a defense debuff until after
                    // all hits, silently overriding its configured timing.
                    var requiresHit = resolution?.RequiresSuccessfulHit == true &&
                        timing != CardEffectTiming.BeforeAction &&
                        (IsHarmfulEffect(resolvedEffect) && effectTarget.Side != owner.Side || hostileBatch);
                    void ApplyStep()
                    {
                        if (resolvedEffect.Kind != EffectKind.CastAbility &&
                            (!effectTarget.IsAlive || effectTarget.Health <= 0 && resolvedEffect.Kind != EffectKind.Damage)) return;
                        if (requiresHit && (hitTarget == null || !resolution.SuccessfulHitTargets.Contains(hitTarget.Id))) return;
                        var stepContext = CreateSequenceContext(state, owner, effectTarget, cardId, isUltimate, resolution);
                        stepContext.ActionTarget = target;
                        stepContext.Phase = timing;
                        if (state.CapturePassiveTrace) stepContext.ConditionTrace = new List<PassiveConditionTrace>();
                        var conditionsPassed = CardEffectSystem.ConditionsPass(resolvedEffect.Conditions, stepContext, effectTarget);
                        var stepTrace = state.CapturePassiveTrace ? new PassiveRuleTrace {
                            Trigger = timing.ToString(), OwnerId = owner.Id, ActorId = owner.Id, EventTargetId = target?.Id,
                            OperationTargetId = effectTarget.Id, RuleId = resolvedEffect.Id, RootActionId = cardId,
                            ConditionsPassed = conditionsPassed, Fired = false, Outcome = conditionsPassed ? "Eligible" : "Skipped",
                            Reason = "Skill " + stepContext.SkillId + " rank " + stepContext.CardRank + " tier " + stepContext.UltimateTier,
                            FirstEventIndex = state.Events.Count, Conditions = stepContext.ConditionTrace } : null;
                        if (stepTrace != null) state.PassiveTrace.Add(stepTrace);
                        void CompleteTrace()
                        {
                            if (stepTrace == null) return;
                            stepTrace.EventCount = state.Events.Count - stepTrace.FirstEventIndex;
                            stepTrace.Fired = stepTrace.EventCount > 0;
                            stepTrace.Outcome = stepTrace.Fired ? "Executed" : "No applied effect";
                        }
                        if (!conditionsPassed) return;
                        if (batch != null)
                        {
                            // Batch chance belongs to the recipient, independently of the hit trigger.
                            var chanceTarget = hostileBatch && effectTarget.Side == owner.Side ? target : effectTarget;
                            if (chanceTarget == null || resolution == null) return;
                            var key = batch.Id + "\0" + chanceTarget.Id;
                            if (!resolution.BatchRolls.TryGetValue(key, out var won))
                            {
                                var chance = ResolveStatusApplyChanceBp(batch.ApplyChanceBp,
                                    StatusSystem.GetEffectiveStats(owner).ControlBp,
                                    StatusSystem.GetEffectiveStats(chanceTarget).AvoidanceBp, hostileBatch);
                                won = chance >= 10000 || chance > 0 && rng != null && rng.NextBasisPoints() < chance;
                                resolution.BatchRolls.Add(key, won);
                            }
                            if (!won) { if (stepTrace != null) stepTrace.Outcome = "Batch chance failed"; return; }
                        }
                        if (resolvedEffect.Kind == EffectKind.Damage)
                        {
                            ApplyPassiveDamageOperation(state, owner, effectTarget, SequenceDamage(resolvedEffect), cardId,
                                finalizeDefeat: resolution == null, origin: stepContext, effectId: resolvedEffect.Id,
                                eligibleForSpread: impactDamage, cardOrigin: true);
                            CompleteTrace();
                            return;
                        }
                        var damageTarget = requiresHit ? hitTarget : effectTarget;
                        ApplyCardUtilityEffectSingle(state, rng, owner, effectTarget, resolvedEffect, cardId, isUltimate,
                            resolution?.HitsResolved == true ? CardHealthDamageTotal(state, cardId, damageTarget.Id) : triggeringDamage,
                            resolution?.HitsResolved == true
                                ? (int)Math.Min(int.MaxValue, resolution.HealthDamageBySource.GetValueOrDefault(owner.Id)) : actualHealthDamage,
                            skipApplyChance: batch != null, parentStanceInstanceId: parentStanceInstanceId, actionContext: stepContext,
                            resolution: resolution);
                        CompleteTrace();
                    }
                    // Contact effects authored before damage wait for a successful damage hit.
                    if (requiresHit && !resolution.HitsResolved)
                    {
                        if (timing == CardEffectTiming.Damaging && resolvedEffect.Kind == EffectKind.RemoveStance)
                            resolution.FirstHitEffects.Add(ApplyStep);
                        else
                            resolution.DeferredHitEffects.Add(ApplyStep);
                    }
                    else ApplyStep();
                }
            }
        }

        private static bool IsHarmfulEffect(EffectOperationDefinition effect) => effect != null &&
            (effect.Kind == EffectKind.Damage || effect.Kind == EffectKind.ApplyStatus && effect.StatusRecipe?.Polarity == StatusPolarity.Debuff ||
             effect.Kind == EffectKind.RemoveBuffs || effect.Kind == EffectKind.RemoveStance ||
             effect.Kind == EffectKind.TransferStats ||
             effect.Kind == EffectKind.ChangePowerGauge && effect.PowerGaugeAmount < 0 ||
             effect.Kind == EffectKind.ModifyCardRank && effect.Magnitude < 0 ||
             effect.Kind == EffectKind.RemoveCard);

        private static void ResolveDeferredHitEffects(ActionResolutionContext resolution)
        {
            resolution.HitsResolved = true;
            foreach (var apply in resolution.DeferredHitEffects) apply();
            resolution.DeferredHitEffects.Clear();
        }

        private static int CardHealthDamageTotal(BattleState state, string cardId, string targetId)
        {
            if (string.IsNullOrEmpty(cardId)) return 0;
            long total = 0;
            for (var i = state.Events.Count - 1; i >= 0; i--)
            {
                var item = state.Events[i];
                if (item.CardId != cardId) continue;
                if (item.Kind == BattleEventKind.CardPlayed || item.Kind == BattleEventKind.CounterStarted) break;
                if (item.Kind == BattleEventKind.DamageApplied && item.TargetId == targetId &&
                    item.DamageOrigin != ElementalDamageOrigin.Reaction)
                    total += Math.Max(0, item.HealthLost);
            }
            return (int)Math.Min(int.MaxValue, total);
        }

        private static List<FighterState> ResolveUtilityTargets(BattleState state, FighterState owner,
            FighterState selectedTarget, EffectTargetScope targetScope, CardState card = null)
        {
            var result = new List<FighterState>();
            switch (targetScope)
            {
                case EffectTargetScope.Self:
                    if (owner != null && owner.IsAlive && owner.Health > 0) result.Add(owner);
                    break;
                case EffectTargetScope.SelectedAlly:
                    if (selectedTarget != null && selectedTarget.Side == owner?.Side && selectedTarget.IsAlive && selectedTarget.Health > 0)
                        result.Add(selectedTarget);
                    else if (owner != null && owner.IsAlive && owner.Health > 0)
                        result.Add(owner);
                    break;
                case EffectTargetScope.AllAllies:
                    if (owner != null) result.AddRange(state.Team(owner.Side).LivingActive());
                    break;
                case EffectTargetScope.AllEnemies:
                    if (owner != null)
                    {
                        var forced = CardTargetingSystem.GetForcedTarget(state, owner, card);
                        if (forced != null) result.Add(forced);
                        else result.AddRange(state.OtherTeam(owner.Side).LivingActive());
                    }
                    break;
                case EffectTargetScope.SelectedEnemy:
                default:
                    if (selectedTarget != null && selectedTarget.IsAlive && selectedTarget.Health > 0)
                        result.Add(selectedTarget);
                    break;
            }
            return result;
        }

        private static void ApplyCardUtilityEffectSingle(BattleState state, DeterministicRandom rng, FighterState owner, FighterState effectTarget,
            EffectDefinition effect, string cardId, bool isUltimate, int triggeringDamage = 0, int actualHealthDamage = 0,
            bool skipApplyChance = false, int? contactSnapshotDamage = null, string parentStanceInstanceId = null,
            bool allowPendingDefeat = false, bool cardOrigin = true, CardEffectContext actionContext = null,
            string parentStanceFighterId = null, ActionResolutionContext resolution = null)
        {
            if (effect.Kind != EffectKind.CastAbility &&
                (effectTarget == null || !effectTarget.IsAlive || effectTarget.Health <= 0 && !allowPendingDefeat)) return;
            actionContext = actionContext ?? CreateSequenceContext(state, owner, effectTarget, cardId, isUltimate, resolution);
            if (!CardEffectSystem.ConditionsPass(effect.Conditions, actionContext, effectTarget)) return;
            var targetStats = effectTarget != null ? StatusSystem.GetEffectiveStats(effectTarget) : new StatBlock();
            var previousMaxHealth = new Dictionary<string, int>(StringComparer.Ordinal);
            if (effect.Kind == EffectKind.ApplyStatus || effect.Kind == EffectKind.Cleanse ||
                effect.Kind == EffectKind.RemoveDebuffs || effect.Kind == EffectKind.RemoveStance ||
                effect.Kind == EffectKind.RemoveBuffs)
                previousMaxHealth[effectTarget.Id] = targetStats.MaxHealth;
            switch (effect.Kind)
            {
                case EffectKind.Damage:
                    var seqDamage = effect.DamageRecipe?.Clone() ?? new DamageEffectRecipe
                    {
                        DamageElement = effect.DamageElement,
                        Family = effect.Family,
                        DotType = effect.DotType,
                        Scaling = effect.Scaling,
                        StatSource = effect.Target == EffectTargetScope.Self ? DamageStatSource.Target : DamageStatSource.EffectOwner,
                        ScalingStat = effect.ScalingStat,
                        FixedAmount = effect.Magnitude,
                        CoefficientBp = effect.CoefficientBp,
                        KeywordFactorBp = effect.KeywordFactorBp,
                        AttackEffectId = effect.KeywordId,
                        Profile = effect.DamageProfile?.Clone()
                    };
                    ApplyPassiveDamageOperation(state, owner, effectTarget, seqDamage, cardId,
                        effectId: effect.Id);
                    break;
                case EffectKind.Summon:
                    BattleEntitySystem.CreateOrReplace(state, owner, effect.Summon, cardId, isUltimateOrigin: isUltimate);
                    break;
                case EffectKind.ApplyField:
                    BattleFieldSystem.CreateOrReplace(state, owner, effect.Field, cardId);
                    break;
                case EffectKind.TransferStats:
                    ApplyPassiveStatTransfer(state, owner, effectTarget, effect.StatTransfer, cardId);
                    break;
                case EffectKind.ApplyStatus:
                    var statusOrigin = actionContext?.Provenance?.Origin ?? (cardOrigin ? EffectOrigin.Skill : EffectOrigin.Unspecified);
                    if (owner?.IsAlive == false && StatusSystem.EndsOnOwnerDefeat(effect.StatusRecipe, statusOrigin)) break;
                    if (effect.StatusRecipe != null && effect.StatusRecipe.Polarity == StatusPolarity.Debuff &&
                        !effect.StatusRecipe.BypassDebuffImmunity &&
                        BattleFieldSystem.IsImmuneToStatusTags(state, effectTarget, effect.StatusRecipe.Tags))
                    {
                        AddEvent(state, BattleEventKind.StatusImmuned, owner?.Id, effectTarget.Id, cardId, 0,
                            "Field immunity blocked status: " + (effect.StatusRecipe.NameKey ?? effect.StatusRecipe.Id));
                        break;
                    }
                    var statusInstanceId = NextStatusInstanceId(state);
                    var ownerStats = owner != null ? StatusSystem.GetEffectiveStats(owner) : new StatBlock();
                    var appliedRecipe = effect.StatusRecipe;
                    // All-damage protection keeps its explicitly authored clock so a reactive
                    // one-turn shield can cover the protected unit's next complete turn.
                    if (appliedRecipe != null && !appliedRecipe.DamageImmunity && (appliedRecipe.Behavior & StatusBehavior.Stance) == 0 &&
                        (appliedRecipe.DurationClock == StatusDurationClock.TargetTurnStart ||
                         appliedRecipe.DurationClock == StatusDurationClock.TargetTurnEnd))
                    {
                        appliedRecipe = appliedRecipe.Clone();
                        appliedRecipe.DurationClock = effectTarget.Side == owner.Side
                            ? StatusDurationClock.TargetTurnStart
                            : StatusDurationClock.TargetTurnEnd;
                    }
                    var targetHealthDamage = CardHealthDamageTotal(state, cardId, effectTarget.Id);
                    var resolvedTriggeringDamage = contactSnapshotDamage ??
                        (targetHealthDamage > 0 ? targetHealthDamage : Math.Max(0, triggeringDamage));
                    var snapshot = new StatusSnapshot
                    {
                        GrantingAbilityId = actionContext.Provenance?.AbilityId ?? actionContext.SkillId,
                        GrantingRank = actionContext.Provenance?.Rank ?? actionContext.CardRank,
                        GrantingTier = actionContext.Provenance?.Tier ?? actionContext.UltimateTier,
                        SourceAttack = ownerStats.Attack,
                        SourceDefense = ownerStats.Defense,
                        SourceMaxHealth = ownerStats.MaxHealth,
                        SourceStats = ownerStats.Clone(),
                        TargetMaxHealth = targetStats.MaxHealth,
                        TriggeringHealthDamage = resolvedTriggeringDamage,
                        FixedAmount = effect.Magnitude
                    };
                    var isDebuff = appliedRecipe != null && appliedRecipe.Polarity == StatusPolarity.Debuff;
                    var hasEvade = !isUltimate && effectTarget.Statuses.Instances.Exists(s => s.Recipe?.EvadeAttacks == true);
                    if (isDebuff && hasEvade)
                    {
                        var alreadyEvaded = state.Events.Exists(e => e.Kind == BattleEventKind.AttackEvaded && e.CardId == cardId && e.TargetId == effectTarget.Id);
                        if (!alreadyEvaded)
                        {
                            AddEvent(state, BattleEventKind.AttackEvaded, owner?.Id, effectTarget.Id, cardId, 0, "Evade");
                        }
                        break;
                    }
                    var authoredApplyChanceBp = effect.StatusApplyChanceBp;
                    if (effect.StatusApplyChanceBonusCoefficientBp != 0)
                    {
                        var sourceStat = effect.StatusApplyChanceBonusStat == StatId.CritChance && actionContext.ActionCritChanceBp.HasValue
                            ? actionContext.ActionCritChanceBp.Value : ownerStats.Get(effect.StatusApplyChanceBonusStat);
                        var bonusStat = Math.Max(0, sourceStat);
                        var bonusBp = (BigInteger)bonusStat * effect.StatusApplyChanceBonusCoefficientBp / 10000;
                        authoredApplyChanceBp = (int)BigInteger.Min(10000,
                            BigInteger.Max(0, (BigInteger)authoredApplyChanceBp + bonusBp));
                    }
                    var applyChanceBp = ResolveStatusApplyChanceBp(authoredApplyChanceBp, ownerStats.ControlBp,
                        targetStats.AvoidanceBp, isDebuff);
                    if (!skipApplyChance && applyChanceBp < 10000 &&
                        (applyChanceBp <= 0 || rng == null || rng.NextBasisPoints() >= applyChanceBp))
                        break;

                    var resolvedStackCount = Math.Max(1, effect.StatusStackCount);
                    var resolvedPotencyBp = effect.StatusPotencyBp;
                    if (effect.ScaleStacksByRemovedCount || effect.ScalePotencyByRemovedCount)
                    {
                        var removedBasis = resolution == null ? 0
                            : effect.UseTotalActionRemovedCount
                                ? resolution.TotalRemovedStatusCount
                                : resolution.RemovedStatusCountByTarget.GetValueOrDefault(effectTarget.Id);
                        if (removedBasis <= 0) break;
                        if (effect.ScaleStacksByRemovedCount)
                            resolvedStackCount = (int)Math.Min(int.MaxValue, (long)resolvedStackCount * removedBasis);
                        if (effect.ScalePotencyByRemovedCount)
                            resolvedPotencyBp = (int)Math.Min(int.MaxValue, (long)resolvedPotencyBp * removedBasis);
                    }
                    var expandedRecipes = appliedRecipe != null
                        ? StatusSystem.ExpandBasicStatBundle(appliedRecipe, resolvedPotencyBp)
                        : null;
                    if (expandedRecipes != null && expandedRecipes.Count > 0)
                    {
                        for (var partIndex = 0; partIndex < expandedRecipes.Count; partIndex++)
                        {
                            var partRecipe = expandedRecipes[partIndex];
                            var partInstanceId = partIndex == 0 ? statusInstanceId : NextStatusInstanceId(state);
                            var shieldBeforeStatus = effectTarget.Shield;
                            var statusesBeforeApplication = effectTarget.Statuses.Instances.ConvertAll(s => s.Clone());
                            var hadElementStatuses = effectTarget.ElementStatuses?.HasAny == true;
                            var applyResult = StatusSystem.Apply(effectTarget, owner?.Id, owner?.Side ?? TeamSide.Player, partRecipe, partInstanceId,
                                cardId, state.Events.Count + 1, snapshot: snapshot, potencyBp: resolvedPotencyBp,
                                stackCount: resolvedStackCount,
                                duration: effect.StatusDurationOverride,
                                skipNextDurationClock: (partRecipe.SkipApplyingTurnEnd || (effect.StatusRecipe.Behavior & StatusBehavior.Stance) != 0) &&
                                    partRecipe.DurationClock == StatusDurationClock.TargetTurnEnd && effectTarget.Side == state.ActingSide,
                                origin: statusOrigin);
                            if (applyResult != null && applyResult.Accepted)
                            {
                                if (IsStanceStatus(effect) && !string.IsNullOrEmpty(parentStanceInstanceId))
                                {
                                    var oldMaximum = Math.Max(1, StatusSystem.GetEffectiveStats(effectTarget).MaxHealth);
                                    foreach (var previousChild in statusesBeforeApplication)
                                        if (previousChild.ParentInstanceId == parentStanceInstanceId &&
                                            previousChild.ParentFighterId == parentStanceFighterId && previousChild.RecipeId == partRecipe.Id)
                                            effectTarget.Statuses.RemoveInstance(previousChild.InstanceId);
                                    StatusSystem.RescaleCurrentHealthForMaxHealthChange(effectTarget, oldMaximum);
                                    applyResult.Instance.ParentInstanceId = parentStanceInstanceId;
                                    applyResult.Instance.ParentFighterId = parentStanceFighterId;
                                }
                                RemoveExpiredBarrierShield(effectTarget, statusesBeforeApplication);
                                var barrier = GrantBarrierShield(effectTarget, partRecipe, applyResult.Instance);
                                foreach (var localChild in effectTarget.Statuses.Instances)
                                    if (localChild.ParentInstanceId == applyResult.Instance.InstanceId)
                                        barrier += GrantBarrierShield(effectTarget, localChild.Recipe, localChild);
                                var recipeId = partRecipe.Id;
                                AddEvent(state, BattleEventKind.StatusApplied, owner?.Id, effectTarget.Id, cardId, Math.Max(1, effect.StatusStackCount),
                                    recipeId);
                                var statusEvt = state.Events[state.Events.Count - 1];
                                statusEvt.StatusInstanceId = applyResult.Instance.InstanceId;
                                statusEvt.StatusRecipeId = recipeId;
                                statusEvt.StatusOutcome = applyResult.Outcome;
                                statusEvt.StatusesAfter = effectTarget.Statuses.Instances.ConvertAll(s => s.Clone());
                                if (hadElementStatuses && effectTarget.ElementStatuses?.HasAny != true)
                                {
                                    statusEvt.ElementStatusesAfter = effectTarget.ElementStatuses.Instances.ConvertAll(s => s.Clone());
                                    statusEvt.ElementalReactionStatusesAfter = effectTarget.ElementStatuses.ReactionStatuses.ConvertAll(s => s.Clone());
                                }
                                if (barrier != 0 || shieldBeforeStatus != effectTarget.Shield)
                                {
                                    statusEvt.ShieldAfter = effectTarget.Shield;
                                    statusEvt.ShieldChanged = true;
                                }
                                CharacterPassiveRuntime.RecordStatusRemovals(state, owner, effectTarget, statusesBeforeApplication,
                                    StatusRemovalReason.Replaced, cardId, cardOrigin);
                                CharacterPassiveRuntime.NotifyStatusApplied(state, owner, effectTarget, applyResult.Instance, cardId, cardOrigin);
                                ApplyExternalStanceChildren(state, rng, owner, effectTarget, applyResult.Instance, cardId, isUltimate, cardOrigin);
                            }
                            else if (applyResult?.Outcome == StatusApplyOutcome.IgnoredWeaker)
                            {
                                AddEvent(state, BattleEventKind.StatusWeaker, owner?.Id, effectTarget.Id, cardId, 0, null);
                                var weakerEvent = state.Events[state.Events.Count - 1];
                                weakerEvent.StatusRecipeId = partRecipe?.Id ?? effect.StatusRecipe?.Id;
                                weakerEvent.StatusOutcome = applyResult.Outcome;
                            }
                            else if (isDebuff)
                            {
                                var alreadyImmuned = state.Events.Exists(e => e.Kind == BattleEventKind.StatusImmuned && e.CardId == cardId && e.TargetId == effectTarget.Id);
                                if (!alreadyImmuned)
                                {
                                    AddEvent(state, BattleEventKind.StatusImmuned, owner?.Id, effectTarget.Id, cardId, 0, "Immunity");
                                }
                            }
                        }
                    }
                    break;
                case EffectKind.Cleanse:
                case EffectKind.RemoveDebuffs:
                {
                    var removedCount = EmitStatusRemoval(state, owner, effectTarget, StatusPolarity.Debuff, !effect.RemoveSingle, cardId,
                        recipeId: string.IsNullOrWhiteSpace(effect.StatusRecipe?.Id) ? null : effect.StatusRecipe.Id,
                        cardOrigin: cardOrigin,
                        requiredTag: string.IsNullOrWhiteSpace(effect.RemoveStatusTag) ? null : effect.RemoveStatusTag);
                    if (resolution != null && removedCount > 0)
                    {
                        resolution.TotalRemovedStatusCount += removedCount;
                        resolution.RemovedStatusCountByTarget[effectTarget.Id] =
                            resolution.RemovedStatusCountByTarget.GetValueOrDefault(effectTarget.Id) + removedCount;
                    }
                    break;
                }
                case EffectKind.RemoveStance:
                    RemoveStances(state, owner, effectTarget, cardId, cardOrigin);
                    break;
                case EffectKind.RemoveBuffs:
                {
                    var removedCount = EmitStatusRemoval(state, owner, effectTarget, StatusPolarity.Buff, !effect.RemoveSingle, cardId,
                        recipeId: string.IsNullOrWhiteSpace(effect.StatusRecipe?.Id) ? null : effect.StatusRecipe.Id,
                        cardOrigin: cardOrigin,
                        requiredTag: string.IsNullOrWhiteSpace(effect.RemoveStatusTag) ? null : effect.RemoveStatusTag);
                    if (resolution != null && removedCount > 0)
                    {
                        resolution.TotalRemovedStatusCount += removedCount;
                        resolution.RemovedStatusCountByTarget[effectTarget.Id] =
                            resolution.RemovedStatusCountByTarget.GetValueOrDefault(effectTarget.Id) + removedCount;
                    }
                    break;
                }
                case EffectKind.Heal:
                    // targetStats is already computed at method scope
                    var requested = 0;
                    if (effect.HealValue != null)
                    {
                        var healContext = new CardEffectContext { Battle = state, EffectOwner = owner, Actor = owner,
                            SelectedTarget = effectTarget, ActualHealthDamage = actualHealthDamage };
                        var raw = CardEffectSystem.ResolveValue(effect.HealValue, healContext, effectTarget);
                        requested = (int)BigInteger.Min(int.MaxValue,
                            BigInteger.Divide(new BigInteger(Math.Max(0, raw)) * Math.Max(0, targetStats.RecoveryBp), 10000));
                    }
                    else
                    {
                        var sourceValue = StatusSystem.GetEffectiveStats(owner).Get(effect.HealScalingStat);
                        requested = (int)BigInteger.Min(int.MaxValue,
                            BigInteger.Divide(new BigInteger(Math.Max(0, sourceValue)) * Math.Max(0, effect.HealCoefficientBp) *
                                Math.Max(0, targetStats.RecoveryBp), 100000000));
                    }
                    TryApplyRecovery(state, owner, effectTarget, requested, targetStats.MaxHealth, cardId, "Card effect.", allowPendingDefeat, cardOrigin);
                    break;
                case EffectKind.ChangePowerGauge:
                    CharacterPassiveRuntime.ChangePowerGauge(state, owner, effectTarget, effect.PowerGaugeAmount,
                        cardId, cardOrigin: true, isUltimate: isUltimate);
                    break;
                case EffectKind.ModifyCardRank:
                    var rankTeam = state.Team(effectTarget.Side);
                    var rankChange = effect.Magnitude == 0 ? 1 : effect.Magnitude;
                    var totalRanksReduced = 0;
                    foreach (var handCard in rankTeam.Hand)
                    {
                        if (handCard == null || handCard.OwnerFighterId != effectTarget.Id || handCard.Kind != CardKind.Skill)
                            continue;
                        var updatedRank = Math.Max(1, Math.Min(3, handCard.Rank + rankChange));
                        if (updatedRank == handCard.Rank) continue;
                        var oldRank = handCard.Rank;
                        if (updatedRank < oldRank) totalRanksReduced += oldRank - updatedRank;
                        handCard.Rank = updatedRank;
                        CardRules.RefreshCardKind(handCard, effectTarget.Definition);
                        AddEvent(state, BattleEventKind.CardRankChanged, owner.Id, effectTarget.Id, handCard.Id,
                            updatedRank, updatedRank > oldRank ? "Card rank increased." : "Card rank decreased.");
                        var rankEvent = state.Events[state.Events.Count - 1];
                        rankEvent.Card = handCard.Clone();
                        rankEvent.RootActionId = cardId;
                        state.Execution?.ApplyRankChange(rankEvent);
                    }
                    if (effect.DrainGaugePerRankReduced && totalRanksReduced > 0)
                        CharacterPassiveRuntime.ChangePowerGauge(state, owner, effectTarget, -totalRanksReduced, cardId, cardOrigin: cardOrigin, isUltimate: isUltimate);
                    break;
                case EffectKind.CastAbility:
                    ExecuteGeneratedAbilityCast(state, owner, effectTarget, effect.CastMode,
                        effect.CastSkillSlot, effect.CastCardRank, effect.CastConsumePowerGauge, cardId, rng,
                        disallowNested: effect.CastDisallowNested, asCounter: effect.CastAsCounter);
                    break;
                case EffectKind.GrantRevive:
                    ApplyGrantRevive(effectTarget, effect, rng);
                    break;
                case EffectKind.RemoveCard:
                {
                    var removeTeam = state.Team(effectTarget.Side);
                    var toRemove = Math.Max(1, effect.Magnitude);
                    var removedCount = 0;
                    var removedUltimate = false;
                    for (var i = 0; i < toRemove; i++)
                    {
                        // Prioritize normal skill cards first; remove Ultimate (and its gauge) only as last choice.
                        var candidates = removeTeam.Hand.FindAll(c => c != null && c.OwnerFighterId == effectTarget.Id && c.Kind == CardKind.Skill);
                        if (candidates.Count == 0)
                            candidates = removeTeam.Hand.FindAll(c => c != null && c.OwnerFighterId == effectTarget.Id && c.Kind == CardKind.Ultimate);
                        if (candidates.Count == 0) break;
                        var pick = rng != null ? candidates[rng.Next(candidates.Count)] : candidates[candidates.Count - 1];
                        removeTeam.Hand.Remove(pick);
                        removedCount++;
                        if (pick.Kind == CardKind.Ultimate) removedUltimate = true;
                        AddEvent(state, BattleEventKind.CardRemoved, owner?.Id, effectTarget.Id, pick.Id, 0, "Card removed.");
                        var removeEvt = state.Events[state.Events.Count - 1];
                        removeEvt.Card = pick.Clone();
                        removeEvt.RootActionId = cardId;
                    }
                    if (removedCount > 0)
                    {
                        var merges = new List<BattleEvent>();
                        CardRules.MergeAdjacent(removeTeam, null, merges, grantGauge: false);
                        foreach (var merge in merges) merge.RootActionId = cardId;
                        AppendTimeline(state, merges, notifyMerges: true);
                        var gaugeDrain = effect.DrainGaugePerCardRemoved ? removedCount : (removedUltimate ? 1 : 0);
                        if (gaugeDrain > 0)
                            CharacterPassiveRuntime.ChangePowerGauge(state, owner, effectTarget, -gaugeDrain, cardId, cardOrigin: cardOrigin, isUltimate: isUltimate);
                    }
                    break;
                }
            }
            CharacterPassiveRuntime.Refresh(state, previousMaxHealthOverrides: previousMaxHealth);
        }

        private static CardEffectContext CreateSequenceContext(BattleState state, FighterState owner, FighterState target,
            string cardId, bool isUltimate, ActionResolutionContext resolution)
        {
            var card = resolution?.Card ?? state.Events.FindLast(e => e.CardId == cardId &&
                (e.Kind == BattleEventKind.CardPlayed || e.Kind == BattleEventKind.CounterStarted))?.Card;
            int? actionCritChanceBp = null;
            if (target != null && resolution?.CritChanceByCriticalTarget.TryGetValue(target.Id, out var resolvedCritChanceBp) == true)
                actionCritChanceBp = resolvedCritChanceBp;
            return new CardEffectContext { Battle = state, EffectOwner = owner, Actor = owner,
                SelectedTarget = target, RootActionId = cardId, SkillId = card?.SkillId ?? (isUltimate ? owner.Definition.Id + ".ultimate" : null),
                CardRank = card?.Rank ?? 0, UltimateTier = card?.UltimateTier ?? 0,
                CardCategory = card == null ? CardCategory.Attack : CardRules.GetEffectCategory(card), IsUltimate = isUltimate,
                ActionCritChanceBp = actionCritChanceBp,
                ActionHitAttributeAdvantage = resolution?.HitAttributeAdvantage == true,
                WasCritical = target != null && resolution?.CriticalTargets.Contains(target.Id) == true,
                WasBlocked = target != null && resolution?.BlockedTargets.Contains(target.Id) == true };
        }

        private static bool EffectConditionsPass(BattleState state, FighterState owner, FighterState target,
            EffectDefinition effect, string rootActionId, bool isUltimate, CardCategory category = CardCategory.Attack,
            int cardRank = 0)
        {
            var context = CreateSequenceContext(state, owner, target, rootActionId, isUltimate, null);
            context.CardCategory = category; context.CardRank = cardRank;
            return CardEffectSystem.ConditionsPass(effect?.Conditions, context, target);
        }

        private static List<FighterState> SequenceTargets(BattleState state, FighterState owner, FighterState target,
            EffectDefinition effect, ActionResolutionContext resolution)
        {
            if (effect.TargetQuery != null)
            {
                var queryCtx = new CardEffectContext { Battle = state, EffectOwner = owner, Actor = owner, SelectedTarget = target, ActionTarget = target };
                return TargetQuerySystem.Resolve(effect.TargetQuery, queryCtx, state.ActiveRandom);
            }
            if ((effect.Kind == EffectKind.Damage || effect.Kind == EffectKind.CastAbility) && target != null &&
                (effect.Kind == EffectKind.CastAbility || target.IsAlive) &&
                (effect.Target == EffectTargetScope.SelectedEnemy || effect.Target == EffectTargetScope.OperationTarget))
                return new List<FighterState> { target };
            if (effect.Kind == EffectKind.Damage && effect.Target == EffectTargetScope.AllEnemies && resolution != null)
            {
                var forced = CardTargetingSystem.GetForcedTarget(state, owner, resolution.Card);
                if (forced != null) return new List<FighterState> { forced };
                return state.OtherTeam(owner.Side).Fighters.FindAll(f => f.IsAlive && (f.Health > 0 || resolution.AttackTargets.Contains(f.Id)));
            }
            return ResolveUtilityTargets(state, owner, target, effect.Target, resolution?.Card);
        }

        private static DamageEffectRecipe SequenceDamage(EffectOperationDefinition effect)
        {
            var recipe = effect.DamageRecipe?.Clone() ?? new DamageEffectRecipe { Family = effect.Family, DotType = effect.DotType, Scaling = effect.Scaling, ScalingStat = effect.ScalingStat,
                FixedAmount = effect.Magnitude, CoefficientBp = effect.CoefficientBp, Profile = effect.DamageProfile,
                KeywordFactorBp = effect.KeywordFactorBp, AttackEffectId = effect.KeywordId };
            if (effect.DamageElement != ElementId.None) recipe.DamageElement = effect.DamageElement;
            return recipe;
        }

        /// <summary>Resolves supported effect operations emitted by passive reactions against their authored targets.</summary>
        internal static void ExecutePassiveOperation(BattleState state, FighterState effectOwner,
            CardEffectContext triggerContext, CardEffectOperationDefinition operation, string rootActionId,
            string reactionId = null)
        {
            if (state == null || effectOwner == null || triggerContext == null || operation == null) return;
            if (operation.Kind == CardEffectOperationKind.ReduceCurrentDamage)
            {
                var fact = triggerContext.EventFact;
                var contact = fact?.PendingDamage;
                var target = operation.Target == EffectTargetScope.Self ? effectOwner : triggerContext.SelectedTarget;
                if (fact?.Kind != PassiveEventKind.BeforeDamageCommit || contact == null || target?.Id != fact.TargetId ||
                    !CardEffectSystem.ConditionsPass(operation.Conditions, triggerContext, target)) return;
                var before = contact.FormulaDamage;
                contact.FormulaDamage = (int)((long)before * (10000 - Math.Max(0, Math.Min(10000, operation.Magnitude))) / 10000);
                contact.CalculatedDamage = contact.FormulaDamage;
                contact.WasEndured = contact.FormulaDamage == 0;
                AddEvent(state, BattleEventKind.PassiveTriggered, effectOwner.Id, target.Id, rootActionId,
                    before - contact.FormulaDamage, "Current damage reduced: " + (reactionId ?? operation.Id));
                return;
            }
            rootActionId = rootActionId ?? triggerContext.RootActionId;
            var isAdditionalDamageOnFinalHit = operation.Kind == CardEffectOperationKind.Damage &&
                (operation.Damage?.Family == DamageFamily.Additional || operation.Damage?.Family == DamageFamily.DamageOverTime) &&
                operation.Damage.AfterActionFollowUp == false && triggerContext.IsFinalHit;
            var isGaugeGain = triggerContext.EventFact?.Kind == PassiveEventKind.GaugeChanged &&
                triggerContext.EventFact.GaugeDeltaBp > 0;
            var deferHitHeal = operation.Kind == CardEffectOperationKind.Heal &&
                operation.Window == CardEffectWindow.AfterAction &&
                triggerContext.EventFact?.Kind == PassiveEventKind.DamageResolved &&
                triggerContext.EventFact.CardOrigin;
            var deferCastAbility = operation.Kind == CardEffectOperationKind.CastAbility &&
                !string.IsNullOrEmpty(rootActionId);
            if ((deferHitHeal || deferCastAbility || operation.Damage?.AfterActionFollowUp == true ||
                triggerContext.ExecutionVersion == 0 && operation.Window == CardEffectWindow.AfterAction &&
                    !isAdditionalDamageOnFinalHit && !isGaugeGain) &&
                !string.IsNullOrEmpty(rootActionId))
            {
                if (state.PendingPassiveEffects == null) state.PendingPassiveEffects = new List<PendingPassiveEffect>();
                var pending = new PendingPassiveEffect {
                    Provenance = triggerContext.Provenance?.Clone(),
                    EffectOwnerId = effectOwner.Id, ActorId = triggerContext.Actor?.Id,
                    SelectedTargetId = triggerContext.SelectedTarget?.Id,
                    EventFactTargetId = triggerContext.EventFact?.TargetId,
                    RootActionId = rootActionId,
                    CardCategory = triggerContext.CardCategory, CardRank = triggerContext.CardRank,
                    IsUltimate = triggerContext.IsUltimate, DamageFamily = triggerContext.DamageFamily,
                    WasCritical = triggerContext.WasCritical, WasBlocked = triggerContext.WasBlocked,
                    Operation = operation.Clone(),
                    SourceStatsOverride = triggerContext.SourceStatsOverride?.Clone() };
                var combineSelfHeal = deferHitHeal && operation.Target == EffectTargetScope.Self &&
                    operation.TargetQuery == null && (operation.Conditions?.Count ?? 0) == 0 &&
                    operation.Value?.Source == EffectValueSource.Fixed && operation.Value.CoefficientBp == 10000 &&
                    operation.Value.AdditiveSourceStatCoefficientBp == 0 && operation.Value.MaximumAmount == int.MaxValue;
                var existing = state.PendingPassiveEffects.Find(item => item != null &&
                    item.RootActionId == pending.RootActionId && item.EffectOwnerId == pending.EffectOwnerId &&
                    item.ActorId == pending.ActorId && (combineSelfHeal || item.SelectedTargetId == pending.SelectedTargetId) &&
                    item.Operation?.Id == operation.Id && item.ReactionId == reactionId);
                if (combineSelfHeal && existing?.Operation?.Value != null)
                {
                    existing.Operation.Value.FixedAmount = (int)Math.Min(int.MaxValue,
                        (long)existing.Operation.Value.FixedAmount + operation.Value.FixedAmount);
                }
                else if (deferHitHeal || existing == null)
                {
                    pending.ReactionId = reactionId;
                    state.PendingPassiveEffects.Add(pending);
                }
                return;
            }
            ExecutePassiveOperationNow(state, effectOwner, triggerContext, operation, rootActionId);
        }

        private static void ResolvePendingPassiveFollowUpEffects(BattleState state, string rootActionId)
        {
            if (state?.PendingPassiveEffects == null || string.IsNullOrEmpty(rootActionId)) return;
            var processed = 0;
            while (true)
            {
                var index = state.PendingPassiveEffects.FindIndex(item => item != null &&
                    item.RootActionId == rootActionId &&
                    item.Operation?.Kind == CardEffectOperationKind.Damage &&
                    item.Operation.Damage?.AfterActionFollowUp == true);
                if (index < 0) break;
                if (++processed > 256)
                    throw new PassiveExecutionException("Deferred passive follow-up chain exceeds the deterministic event budget.");
                var pending = state.PendingPassiveEffects[index];
                state.PendingPassiveEffects.RemoveAt(index);
                var effectOwner = FindFighter(state, pending.EffectOwnerId);
                if (effectOwner == null || !effectOwner.IsAlive || pending.Operation == null ||
                    StatusSystem.IsCounterOrFollowUpBlocked(effectOwner)) continue;
                var context = new CardEffectContext {
                    Provenance = pending.Provenance?.Clone(),
                    Battle = state, EffectOwner = effectOwner, Actor = FindFighter(state, pending.ActorId) ?? effectOwner,
                    SelectedTarget = FindFighter(state, pending.SelectedTargetId) ?? effectOwner,
                    RootActionId = pending.RootActionId, CardCategory = pending.CardCategory,
                    CardRank = pending.CardRank, IsUltimate = pending.IsUltimate,
                    DamageFamily = pending.DamageFamily, WasCritical = pending.WasCritical,
                    WasBlocked = pending.WasBlocked,
                    SourceStatsOverride = pending.SourceStatsOverride?.Clone() };
                ExecutePassiveOperationNow(state, effectOwner, context, pending.Operation, pending.RootActionId);
            }
        }

        private static void ResolvePendingPassiveCastAbilities(BattleState state, string rootActionId)
        {
            if (state?.PendingPassiveEffects == null || string.IsNullOrEmpty(rootActionId)) return;
            var processed = 0;
            while (true)
            {
                var index = state.PendingPassiveEffects.FindIndex(item => item != null &&
                    item.RootActionId == rootActionId &&
                    item.Operation?.Kind == CardEffectOperationKind.CastAbility);
                if (index < 0) break;
                if (++processed > 256)
                    throw new PassiveExecutionException("Deferred passive cast-ability chain exceeds the deterministic event budget.");
                var pending = state.PendingPassiveEffects[index];
                state.PendingPassiveEffects.RemoveAt(index);
                var effectOwner = FindFighter(state, pending.EffectOwnerId);
                if (effectOwner == null || !effectOwner.IsAlive || pending.Operation == null) continue;
                var context = new CardEffectContext {
                    Provenance = pending.Provenance?.Clone(),
                    EventFact = !string.IsNullOrEmpty(pending.EventFactTargetId) ? new PassiveFact { TargetId = pending.EventFactTargetId } : null,
                    Battle = state, EffectOwner = effectOwner, Actor = FindFighter(state, pending.ActorId) ?? effectOwner,
                    SelectedTarget = FindFighter(state, pending.SelectedTargetId) ?? effectOwner,
                    RootActionId = pending.RootActionId, CardCategory = pending.CardCategory,
                    CardRank = pending.CardRank, IsUltimate = pending.IsUltimate,
                    DamageFamily = pending.DamageFamily, WasCritical = pending.WasCritical,
                    WasBlocked = pending.WasBlocked,
                    SourceStatsOverride = pending.SourceStatsOverride?.Clone() };
                ExecutePassiveOperationNow(state, effectOwner, context, pending.Operation, pending.RootActionId);
            }
        }

        private static void ResolvePendingPassiveEffects(BattleState state, string rootActionId, bool includeCastAbility = true)
        {
            if (state?.PendingPassiveEffects == null || string.IsNullOrEmpty(rootActionId)) return;
            var processed = 0;
            while (true)
            {
                var index = state.PendingPassiveEffects.FindIndex(item => item != null &&
                    item.RootActionId == rootActionId &&
                    (includeCastAbility || item.Operation?.Kind != CardEffectOperationKind.CastAbility));
                if (index < 0) break;
                if (++processed > 256)
                    throw new PassiveExecutionException("Deferred passive effect chain exceeds the deterministic event budget.");
                var pending = state.PendingPassiveEffects[index];
                state.PendingPassiveEffects.RemoveAt(index);
                var effectOwner = FindFighter(state, pending.EffectOwnerId);
                if (effectOwner == null || !effectOwner.IsAlive || pending.Operation == null) continue;
                var context = new CardEffectContext {
                    Provenance = pending.Provenance?.Clone(),
                    EventFact = !string.IsNullOrEmpty(pending.EventFactTargetId) ? new PassiveFact { TargetId = pending.EventFactTargetId } : null,
                    Battle = state, EffectOwner = effectOwner, Actor = FindFighter(state, pending.ActorId) ?? effectOwner,
                    SelectedTarget = FindFighter(state, pending.SelectedTargetId) ?? effectOwner,
                    RootActionId = pending.RootActionId, CardCategory = pending.CardCategory,
                    CardRank = pending.CardRank, IsUltimate = pending.IsUltimate,
                    DamageFamily = pending.DamageFamily, WasCritical = pending.WasCritical,
                    WasBlocked = pending.WasBlocked,
                    SourceStatsOverride = pending.SourceStatsOverride?.Clone() };
                ExecutePassiveOperationNow(state, effectOwner, context, pending.Operation, pending.RootActionId);
            }
        }

        private static void ExecutePassiveOperationNow(BattleState state, FighterState effectOwner,
            CardEffectContext triggerContext, CardEffectOperationDefinition operation, string rootActionId)
        {
            var eventStart = state.Events.Count;
            var recipe = new CardEffectRecipeDefinition { Id = "passive:" + operation.Id };
            recipe.Operations.Add(operation);
            List<ResolvedCardEffect> resolved;
            var triggeringTarget = CardEffectSystem.EventTarget(triggerContext);
            if (operation.Kind == CardEffectOperationKind.Damage &&
                operation.Target == EffectTargetScope.TriggerTarget && triggeringTarget != null)
            {
                // A damage reaction follows the hit that triggered it. Keep that target even
                // when the primary hit reduced HP to zero so uncapped follow-up damage resolves.
                resolved = CardEffectSystem.ConditionsPass(operation.Conditions, triggerContext,
                    triggeringTarget)
                    ? new List<ResolvedCardEffect> { new ResolvedCardEffect {
                        Operation = operation.Clone(), Target = triggeringTarget } }
                    : new List<ResolvedCardEffect>();
            }
            else
            {
                resolved = CardEffectSystem.ResolveWindow(recipe, operation.Window, triggerContext);
            }
            var totalStatusRemoved = 0;
            foreach (var item in resolved)
            {
                var target = item.Target;
                var pendingDefeat = triggerContext.EventFact?.Kind == PassiveEventKind.BeforeDefeat &&
                    target?.Id == triggerContext.EventFact.TargetId;
                if (target == null || !target.IsAlive && item.Operation.Kind != CardEffectOperationKind.Damage ||
                    target.Health <= 0 && item.Operation.Kind != CardEffectOperationKind.Damage && !pendingDefeat) continue;
                if (item.Operation.ProcChanceBp < 10000 &&
                    (item.Operation.ProcChanceBp <= 0 || state.ActiveRandom == null ||
                     state.ActiveRandom.NextBasisPoints() >= item.Operation.ProcChanceBp)) continue;
                var effect = new EffectDefinition { Target = EffectTargetScope.Self };
                switch (item.Operation.Kind)
                {
                    case CardEffectOperationKind.Summon:
                        BattleEntitySystem.CreateOrReplace(state, effectOwner, item.Operation.Summon, rootActionId, isUltimateOrigin: triggerContext.IsUltimate);
                        continue;
                    case CardEffectOperationKind.ApplyField:
                        BattleFieldSystem.CreateOrReplace(state, effectOwner, item.Operation.Field, rootActionId);
                        continue;
                    case CardEffectOperationKind.ApplyElementalAura:
                        if (item.Operation.Element >= ElementId.Pyro && item.Operation.Element <= ElementId.Dendro)
                            ApplyElementStatus(state, effectOwner, target, item.Operation.Element, rootActionId, 0, bypassTeamRequirement: true);
                        continue;
                    case CardEffectOperationKind.CastAbility:
                        ExecuteGeneratedAbilityCast(state, effectOwner, target, item.Operation.CastMode,
                            item.Operation.CastSkillSlot, item.Operation.CastCardRank, item.Operation.CastConsumePowerGauge,
                            rootActionId, state.ActiveRandom, disallowNested: item.Operation.CastDisallowNested,
                            asCounter: item.Operation.CastAsCounter,
                            counterIsTeamWide: triggerContext.EventFact != null &&
                                !string.Equals(triggerContext.EventFact.TargetId, effectOwner?.Id, StringComparison.Ordinal));
                        continue;
                    case CardEffectOperationKind.TransferStats:
                        ApplyPassiveStatTransfer(state, effectOwner, target, item.Operation.StatTransfer, rootActionId);
                        continue;
                    case CardEffectOperationKind.Damage:
                        if (!string.IsNullOrEmpty(item.Operation.Damage?.ActingEntityKey))
                        {
                            ResolvePassiveEntityDamage(state, effectOwner, target, item.Operation.Damage, triggerContext, rootActionId);
                            continue;
                        }
                        ApplyPassiveDamageOperation(state, effectOwner, target, item.Operation.Damage, rootActionId,
                            triggerContext.HitIndex, triggerContext.HitCount,
                            effectId: item.Operation.Id,
                            eligibleForSpread: triggerContext.IsFinalHit && triggerContext.EventFact?.CardOrigin == true);
                        continue;
                    case CardEffectOperationKind.ApplyStatus:
                        effect.Kind = EffectKind.ApplyStatus;
                        effect.StatusRecipe = item.Operation.Status?.InlineRecipe?.Clone();
                        if (effect.StatusRecipe == null && !string.IsNullOrWhiteSpace(item.Operation.Status?.StatusRecipeId))
                            effect.StatusRecipe = StandardEffectDatabase.CreateStatusRecipes()
                                .Find(status => status?.Id == item.Operation.Status.StatusRecipeId)?.Clone();
                        if (effect.StatusRecipe == null) continue;
                        effect.StatusApplyChanceBp = item.Operation.Status.ProcChanceBp;
                        effect.StatusDurationOverride = item.Operation.Status.DurationOverride;
                        effect.StatusStackCount = item.Operation.Status.StackCount;
                        effect.StatusPotencyBp = ResolvePassiveStatusPotency(
                            item.Operation.Status, triggerContext, target);
                        break;
                    case CardEffectOperationKind.Cleanse:
                        totalStatusRemoved += EmitStatusRemoval(state, effectOwner, target, StatusPolarity.Debuff,
                            item.Operation.RemoveAll, rootActionId, item.Operation.RemoveRecipeId, false, item.Operation.RemoveTag,
                            item.Operation.RemoveMaxCount);
                        continue;
                    case CardEffectOperationKind.RemoveStatus:
                        totalStatusRemoved += EmitStatusRemoval(state, effectOwner, target, item.Operation.RemovePolarity,
                            item.Operation.RemoveAll, rootActionId, item.Operation.RemoveRecipeId, false, item.Operation.RemoveTag,
                            item.Operation.RemoveMaxCount);
                        continue;
                    case CardEffectOperationKind.Heal:
                        effect.Kind = EffectKind.Heal;
                        effect.HealValue = item.Operation.Value?.Clone();
                        break;
                    case CardEffectOperationKind.ChangePowerGauge:
                        // A passive operation is not a card-origin gauge change. Preserve the
                        // origin boundary used by gauge-loss reactions and by legacy support.
                        CharacterPassiveRuntime.ChangePowerGauge(state, effectOwner, target,
                            item.Operation.Magnitude, rootActionId, cardOrigin: false,
                            isUltimate: triggerContext.IsUltimate);
                        continue;
                    case CardEffectOperationKind.ModifyCardRank:
                        effect.Kind = EffectKind.ModifyCardRank;
                        effect.Magnitude = item.Operation.Magnitude;
                        break;
                    case CardEffectOperationKind.RemoveCard:
                        effect.Kind = EffectKind.RemoveCard;
                        effect.Magnitude = item.Operation.Magnitude;
                        effect.DrainGaugePerCardRemoved = item.Operation.DrainGaugePerCardRemoved;
                        break;
                    case CardEffectOperationKind.GrantRevive:
                        effect.Kind = EffectKind.GrantRevive;
                        effect.ReviveRecipe = item.Operation.Revive?.Clone();
                        effect.StatusApplyChanceBp = item.Operation.ProcChanceBp;
                        break;
                    default:
                        continue;
                }
                ApplyCardUtilityEffectSingle(state, state.ActiveRandom, effectOwner, target, effect, rootActionId,
                    isUltimate: triggerContext.IsUltimate, allowPendingDefeat: pendingDefeat, cardOrigin: false, actionContext: triggerContext);
            }
            if ((operation.Kind == CardEffectOperationKind.RemoveStatus || operation.Kind == CardEffectOperationKind.Cleanse) &&
                !string.IsNullOrWhiteSpace(operation.ResultBinding))
                triggerContext.Values[operation.ResultBinding] = totalStatusRemoved;
            StampEffectEvents(state, eventStart, triggerContext.Provenance);
        }

        private static void ApplyPassiveStatTransfer(BattleState state, FighterState source,
            FighterState target, StatTransferRecipeDefinition transfer, string rootActionId)
        {
            if (state == null || source == null || target == null || source == target ||
                !source.IsAlive || !target.IsAlive || target.Health <= 0 || transfer == null ||
                transfer.CoefficientBp <= 0 || transfer.Stats == null || transfer.Stats.Count == 0 ||
                string.IsNullOrWhiteSpace(transfer.SourceStatus?.Id) ||
                string.IsNullOrWhiteSpace(transfer.TargetStatus?.Id)) return;
            var targetStats = StatusSystem.GetEffectiveStats(target);
            var targetRecipe = transfer.TargetStatus.Clone();
            var sourceRecipe = transfer.SourceStatus.Clone();
            targetRecipe.Modifiers.Clear();
            sourceRecipe.Modifiers.Clear();
            targetRecipe.Behavior |= StatusBehavior.Stat;
            sourceRecipe.Behavior |= StatusBehavior.Stat;
            var visited = new HashSet<StatId>();
            foreach (var stat in transfer.Stats)
            {
                if (!visited.Add(stat)) continue;
                var amount = (int)Math.Min(int.MaxValue,
                    (long)Math.Max(0, targetStats.Get(stat)) * transfer.CoefficientBp / 10000);
                if (amount <= 0) continue;
                targetRecipe.Modifiers.Add(new StatModifierDefinition
                {
                    Target = ModifierTarget.Stat, Stat = stat, Operation = ModifierOperation.Flat,
                    Amount = -amount, ApplyAfterModifiers = true
                });
                sourceRecipe.Modifiers.Add(new StatModifierDefinition
                {
                    Target = ModifierTarget.Stat, Stat = stat, Operation = ModifierOperation.Flat,
                    Amount = amount, ApplyAfterModifiers = true
                });
            }
            var transferEventStart = state.Events.Count;
            var targetResult = ApplyPassiveTransferStatus(state, source, target, targetRecipe,
                targetRecipe.DefaultDuration, rootActionId);
            if (targetResult == null || !targetResult.Accepted) return;
            var sourceResult = ApplyPassiveTransferStatus(state, source, source, sourceRecipe, sourceRecipe.DefaultDuration, rootActionId);
            if (sourceResult?.Accepted == true)
            {
                LinkTransferStatus(sourceResult.Instance, target, targetResult.Instance);
                LinkTransferStatus(targetResult.Instance, source, sourceResult.Instance);
                // Both application events must carry the links for snapshots and playback.
                for (var i = transferEventStart; i < state.Events.Count; i++)
                {
                    var statusEvent = state.Events[i];
                    if (statusEvent.Kind != BattleEventKind.StatusApplied) continue;
                    var recipient = statusEvent.TargetId == source.Id ? source : target;
                    statusEvent.StatusesAfter = recipient.Statuses.Instances.ConvertAll(status => status.Clone());
                }
            }
            CharacterPassiveRuntime.Refresh(state);
        }

        private static void LinkTransferStatus(StatusInstance status, FighterState partner, StatusInstance partnerStatus)
        {
            if (status.TransferLinks == null) status.TransferLinks = new List<StatusTransferLink>();
            if (!status.TransferLinks.Exists(link => link.FighterId == partner.Id && link.InstanceId == partnerStatus.InstanceId))
                status.TransferLinks.Add(new StatusTransferLink { FighterId = partner.Id, InstanceId = partnerStatus.InstanceId });
        }

        private static StatusApplyResult ApplyPassiveTransferStatus(BattleState state, FighterState source,
            FighterState target, StatusRecipeDefinition recipe, int duration, string rootActionId)
        {
            var instanceId = NextStatusInstanceId(state);
            var shieldBefore = target.Shield;
            var hadElementStatuses = target.ElementStatuses?.HasAny == true;
            var result = StatusSystem.Apply(target, source.Id, source.Side, recipe, instanceId,
                rootActionId, state.Events.Count + 1, duration: duration, origin: EffectOrigin.CharacterPassive);
            if (!result.Accepted)
            {
                if (result.Outcome == StatusApplyOutcome.IgnoredWeaker ||
                    recipe.Polarity == StatusPolarity.Debuff && result.Reason == "Debuff immunity.")
                {
                    var kind = result.Outcome == StatusApplyOutcome.IgnoredWeaker
                        ? BattleEventKind.StatusWeaker : BattleEventKind.StatusImmuned;
                    AddEvent(state, kind, source.Id, target.Id, rootActionId, 0, result.Reason);
                    var rejectedEvent = state.Events[state.Events.Count - 1];
                    rejectedEvent.StatusRecipeId = recipe.Id;
                    rejectedEvent.StatusOutcome = result.Outcome;
                }
                return result;
            }
            AddEvent(state, BattleEventKind.StatusApplied, source.Id, target.Id, rootActionId, 1, recipe.Id);
            var statusEvent = state.Events[state.Events.Count - 1];
            statusEvent.StatusInstanceId = result.Instance.InstanceId;
            statusEvent.StatusRecipeId = recipe.Id;
            statusEvent.StatusOutcome = result.Outcome;
            statusEvent.StatusesAfter = target.Statuses.Instances.ConvertAll(status => status.Clone());
            if (hadElementStatuses && target.ElementStatuses?.HasAny != true)
            {
                statusEvent.ElementStatusesAfter = target.ElementStatuses.Instances.ConvertAll(s => s.Clone());
                statusEvent.ElementalReactionStatusesAfter = target.ElementStatuses.ReactionStatuses.ConvertAll(s => s.Clone());
            }
            if (target.Shield != shieldBefore) { statusEvent.ShieldAfter = target.Shield; statusEvent.ShieldChanged = true; }
            return result;
        }

        private static void ApplyPassiveDamageOperation(BattleState state, FighterState source,
            FighterState target, DamageEffectRecipe recipe, string rootActionId, int hitIndex = 0, int hitCount = 0,
            bool finalizeDefeat = true, CardEffectContext origin = null, string effectId = null, bool eligibleForSpread = false,
            bool cardOrigin = false)
        {
            if (state == null || source == null || target == null || recipe == null ||
                !source.IsAlive) return;
            if (recipe.ProcChanceBp < 10000 &&
                (recipe.ProcChanceBp <= 0 || state.ActiveRandom.NextBasisPoints() >= recipe.ProcChanceBp))
                return;

            var grantingCard = cardOrigin
                ? state.Events.FindLast(e => (e.Kind == BattleEventKind.CardPlayed || e.Kind == BattleEventKind.CounterStarted) && e.CardId == rootActionId)?.Card
                : null;
            var dotType = StandardDotRules.TypeFor(recipe, effectId);
            var calculation = AttackEffectSystem.Prepare(origin == null ? null : FindAttackEffect(recipe.AttackEffectId), state, source, target, recipe.Family,
                singleTargetCard: grantingCard?.TargetScope == EffectTargetScope.SelectedEnemy, dotType: dotType);
            var attacker = calculation.Attacker;
            var defender = calculation.Defender;
            var packet = CardEffectSystem.CreateDamagePacket(recipe, calculation, source, target);
            var damageElement = StatusSystem.ResolveDamageElement(source, recipe.DamageElement);
            ElementalReactionRules.ApplyElementPolicy(packet.Policy, damageElement,
                source, target, state.ElementalRules);
            // Additional packets are real elemental contacts too (for example Oz's passive).
            // Periodic/reaction damage remains terminal and does not reapply its display element.
            var elementalContact = recipe.Family == DamageFamily.Normal || recipe.Family == DamageFamily.Additional;
            var reaction = elementalContact && state.Team(source.Side).ElementalReactionsEnabled
                ? ElementalReactionRules.Evaluate(state.ElementalRules, target, damageElement) : null;
            var amplifyNullified = reaction != null &&
                ElementalRuleSet.IsAmplifying(reaction.Reaction.Id) &&
                CombatPolicySystem.IsAdditionalDamageImmune(target);
            packet.Policy.AmplificationBp = amplifyNullified ? 10000 : reaction?.Reaction.AmplificationBp ?? 10000;
            if (reaction != null && !amplifyNullified)
                ElementalReactionRules.ApplyAmplificationDotScaling(packet.Policy,
                    AmplificationDotDealtBp(state, source, target, reaction), reaction.Reaction.Id, source);
            var pendingFreezeBonusBp = !CombatPolicySystem.IsDamageFamilyImmune(target, recipe.Family) && packet.BaseAmount > 0
                ? StatusSystem.GetFreezeBreakBonusBp(target) : 0;
            if (pendingFreezeBonusBp > 0)
                packet.Policy.FinalTakenIncreaseBp = (int)Math.Min(int.MaxValue,
                    (long)packet.Policy.FinalTakenIncreaseBp + pendingFreezeBonusBp);
            var critRoll = origin != null && !packet.Policy.CannotCrit ? state.ActiveRandom.NextBasisPoints() : -1;
            var critChance = Math.Max(0, Math.Min(10000, attacker.CritChanceBp - defender.CritResistanceBp));
            var blockRoll = origin != null && !packet.Policy.CannotBlock && (!packet.Policy.GuaranteedCritical || packet.Policy.CannotCrit) && (critRoll < 0 || critRoll >= critChance)
                ? state.ActiveRandom.NextBasisPoints() : -1;
            if (state.ActiveRandom != null)
                packet.VarianceBp = RollDamageVarianceBp(state.ActiveRandom, recipe.Family);
            var damage = DamageResolver.Resolve(packet, attacker, defender, target.Health, target.Shield, critRoll, blockRoll);
            var policyReceipt = CombatPolicySystem.PrepareIncomingDamage(state, source, target, damage, packet.Policy, rootActionId, origin);
            var damageStatusesBefore = target.Statuses.Instances.ConvertAll(s => s.Clone());
            var freezeBroken = damage.CalculatedDamage > 0 && StatusSystem.BreakFreezeOnAttack(target);
            if (!target.CannotDie) target.Health = damage.RemainingHealth;
            target.Shield = damage.RemainingShield;
            var barrierBroken = ConsumeBarrierShield(target, damage.ShieldLost);
            AddEvent(state, BattleEventKind.DamageApplied, source.Id, target.Id, rootActionId,
                damage.CalculatedDamage, origin == null ? "Passive additional damage." : "Skill follow-up damage.");
            var damageEvent = state.Events[state.Events.Count - 1];
            damageEvent.WasCritical = damage.WasCritical; damageEvent.WasBlocked = damage.WasBlocked;
            if (origin != null)
            {
                damageEvent.EffectOrigin = EffectOrigin.Skill; damageEvent.EffectId = effectId;
                damageEvent.GrantingAbilityId = origin.SkillId; damageEvent.GrantingRank = origin.CardRank;
                damageEvent.GrantingTier = origin.UltimateTier;
            }
            if (hitIndex > 0 && hitCount > 0)
            {
                damageEvent.HitIndex = hitIndex;
                damageEvent.HitCount = hitCount;
            }
            damageEvent.HealthAfter = target.Health;
            damageEvent.ShieldAfter = target.Shield;
            damageEvent.ShieldLost = damage.ShieldLost;
            damageEvent.FormulaDamage = damage.FormulaDamage;
            damageEvent.ConstructAbsorbed = damage.ConstructAbsorbed;
            damageEvent.HealthLost = target.CannotDie ? 0 : damage.HealthLost;
            if (barrierBroken || freezeBroken)
                damageEvent.StatusesAfter = target.Statuses.Instances.ConvertAll(s => s.Clone());
            damageEvent.WasEndured = damage.WasEndured;
            damageEvent.WasDamageImmune |= damage.WasDamageImmune;
            damageEvent.DamageFamily = recipe.Family;
            damageEvent.IsFollowUpDamage = recipe.AfterActionFollowUp;
            damageEvent.DotType = dotType;
            damageEvent.DamageElement = packet.Policy.Element;
            if (cardOrigin) { damageEvent.DamageOrigin = ElementalDamageOrigin.Card; damageEvent.RootActionId = rootActionId; }
            var impact = CurrentImpact(state, rootActionId);
            if (impact != null && !impact.ImpactSealed && eligibleForSpread && recipe.Family == DamageFamily.Additional &&
                source.Side == impact.Source.Side && target.Side != impact.Source.Side)
            {
                RecordImpactDamage(impact, target, damage, damageEvent, additional: true);
                SetImpactReaction(state, impact, target, damageEvent);
                finalizeDefeat = false;
            }
            damageEvent.Affinity = AttributeRules.GetAffinity(source.Definition?.AttributeId,
                target.Definition?.AttributeId);
            CharacterPassiveRuntime.RecordStatusRemovals(state, source, target, damageStatusesBefore,
                StatusRemovalReason.Broken, rootActionId);
            CombatPolicySystem.NotifyDamageCommitted(state, source, target, damage, policyReceipt, rootActionId);
            if (impact != null && target.Health <= 0 && !target.CannotDie && !impact.PendingDefeats.Contains(target))
                impact.PendingDefeats.Add(target);
            if (freezeBroken)
            {
                var shatterContext = impact?.Elemental ?? new ElementalActionContext();
                QueueShatter(state, target, damageEvent, shatterContext);
                ResolvePendingShatters(state, source, new CardState { Id = rootActionId }, shatterContext,
                    new List<FighterState>());
            }
            CharacterPassiveRuntime.NotifyDamageResolved(state, source, target, damage.CalculatedDamage,
                rootActionId, cardOrigin: cardOrigin, family: recipe.Family,
                category: origin?.CardCategory ?? CardCategory.Attack, cardRank: origin?.CardRank ?? 0,
                isUltimate: origin?.IsUltimate ?? false);
            if (elementalContact && damageElement != ElementId.None && damage.CalculatedDamage > 0)
                ResolvePacketElementalContact(state, source, target, rootActionId, damageElement, reaction, damage, damageEvent, attacker.Attack);

            if (finalizeDefeat && impact == null && !target.CannotDie && target.Health <= 0 && target.IsAlive)
            {
                target.Health = 0;
                target.IsAlive = false;
                target.PowerGauge = 0;
                ApplyFighterDefeat(state, target, rootActionId, source);
                CharacterPassiveRuntime.Refresh(state);
            }
        }

        private static int ResolvePassiveStatusPotency(StatusApplicationRecipe application,
            CardEffectContext context, FighterState operationTarget)
        {
            if (application == null || application.PotencySource == StatusPotencySource.Authored)
                return application?.PotencyBp ?? 0;

            // Snapshot the owner's current DEF; the status modifier supplies the conversion ratio.
            if (application.PotencySource == StatusPotencySource.EffectOwnerDefense)
                return context?.EffectOwner == null ? 0 : StatusSystem.GetEffectiveStats(context.EffectOwner).Defense;

            var source = application.PotencySource switch
            {
                StatusPotencySource.EffectOwnerStatus => context?.EffectOwner,
                StatusPotencySource.TriggerActorStatus => context?.Actor,
                StatusPotencySource.TriggerTargetStatus => context?.SelectedTarget,
                StatusPotencySource.OperationTargetStatus => operationTarget,
                _ => null
            };
            var recipeId = string.IsNullOrWhiteSpace(application.PotencySourceRecipeId)
                ? application.StatusRecipeId
                : application.PotencySourceRecipeId;
            if (source?.Statuses?.Instances == null || string.IsNullOrWhiteSpace(recipeId))
                return application.PotencyBp;

            var resolved = application.PotencyBp;
            foreach (var status in source.Statuses.Instances)
                if (status != null && string.Equals(status.RecipeId, recipeId, StringComparison.Ordinal))
                    resolved = Math.Max(resolved, status.PotencyBp);
            return resolved;
        }

        private static int ResolveStatusApplyChanceBp(int authoredChanceBp, int controlBp, int avoidanceBp, bool targetIsDebuff)
        {
            var baseChance = Math.Max(0, Math.Min(10000, authoredChanceBp));
            if (!targetIsDebuff) return baseChance;
            if (controlBp <= 0) return 0;
            // Avoidance is a divisor: 100% is neutral and lower values raise the chance.
            // Zero means no avoidance, so keep the neutral divisor instead of guaranteeing application.
            var effectiveAvoidanceBp = avoidanceBp > 0 ? avoidanceBp : 10000;
            var chance = new BigInteger(baseChance) * controlBp / effectiveAvoidanceBp;
            return (int)BigInteger.Min(10000, BigInteger.Max(0, chance));
        }

        private static void RemoveStances(BattleState state, FighterState owner, FighterState target, string cardId, bool cardOrigin = true)
        {
            var statuses = new List<StatusInstance>(target.Statuses.Instances);
            var oldMaximum = Math.Max(1, StatusSystem.GetEffectiveStats(target).MaxHealth);
            foreach (var status in statuses)
                if (status.Recipe != null && ((status.Recipe.Behavior & StatusBehavior.Stance) != 0 ||
                    status.Recipe.Tags.Contains(CombatTags.Stance)))
                    target.Statuses.RemoveInstance(status.InstanceId);
            if (statuses.Count == target.Statuses.Instances.Count) return;
            StatusSystem.RescaleCurrentHealthForMaxHealthChange(target, oldMaximum);
            var shieldRemoved = RemoveExpiredBarrierShield(target, statuses);
            AddEvent(state, BattleEventKind.StatusRemoved, owner.Id, target.Id, cardId, 0, "Stance removed.");
            state.Events[state.Events.Count - 1].StatusesAfter = target.Statuses.Instances.ConvertAll(s => s.Clone());
            var cancelled = state.Events[state.Events.Count - 1];
            if (shieldRemoved > 0) { cancelled.ShieldAfter = target.Shield; cancelled.ShieldChanged = true; }
            cancelled.HasHitReaction = true;
            cancelled.Reaction = HitReaction.KnockBack;
            cancelled.WasStanceCancelled = true;
            CharacterPassiveRuntime.RecordStatusRemovals(state, owner, target, statuses, StatusRemovalReason.Dispelled, cardId, cardOrigin);
        }

        private static bool WasStanceCancelledThisAction(BattleState state, string cardId, string targetId)
        {
            for (var i = state.Events.Count - 1; i >= 0; i--)
            {
                var item = state.Events[i];
                if (item.CardId != cardId) continue;
                if (item.WasStanceCancelled && item.TargetId == targetId) return true;
                if (item.Kind == BattleEventKind.ActionTiming && item.Timing == CardEffectTiming.BeforeAction) break;
            }
            return false;
        }

        private static int EmitStatusRemoval(BattleState state, FighterState owner, FighterState target,
            StatusPolarity polarity, bool removeAll, string cardId, string recipeId = null, bool cardOrigin = true,
            string requiredTag = null, int maxCount = 0)
        {
            var previous = new List<StatusInstance>(target.Statuses.Instances);
            var previousAuraCount = target.ElementStatuses?.Instances?.Count ?? 0;
            var previousReactionCount = target.ElementStatuses?.ReactionStatuses?.Count ?? 0;
            var limit = removeAll ? int.MaxValue : maxCount > 0 ? maxCount : 1;
            var removed = StatusSystem.Remove(target, polarity, limit, recipeId, requiredTag);
            var removedBarrierShield = RemoveExpiredBarrierShield(target, previous);
            var elementalChanged = (target.ElementStatuses?.Instances?.Count ?? 0) != previousAuraCount ||
                (target.ElementStatuses?.ReactionStatuses?.Count ?? 0) != previousReactionCount;
            if (removed > 0) AddEvent(state, BattleEventKind.StatusRemoved, owner.Id, target.Id, cardId, removed,
                polarity == StatusPolarity.Buff ? "Buffs removed." : "Debuffs cleansed.");
            if (removed > 0)
            {
                var statusEvent = state.Events[state.Events.Count - 1];
                statusEvent.StatusesAfter = target.Statuses.Instances.ConvertAll(s => s.Clone());
                if (elementalChanged)
                {
                    statusEvent.ElementStatusesAfter = target.ElementStatuses.Instances.ConvertAll(s => s.Clone());
                    statusEvent.ElementalReactionStatusesAfter = target.ElementStatuses.ReactionStatuses.ConvertAll(s => s.Clone());
                }
                if (removedBarrierShield > 0)
                {
                    statusEvent.ShieldAfter = target.Shield;
                    statusEvent.ShieldChanged = true;
                }
                CharacterPassiveRuntime.RecordStatusRemovals(state, owner, target, previous,
                    polarity == StatusPolarity.Debuff ? StatusRemovalReason.Cleansed : StatusRemovalReason.Dispelled, cardId, cardOrigin);
            }
            return removed;
        }

        private static int GrantBarrierShield(FighterState target, StatusRecipeDefinition recipe,
            StatusInstance instance)
        {
            recipe = instance?.Recipe ?? recipe;
            if (target == null || recipe == null || instance == null ||
                (recipe.Behavior & StatusBehavior.Barrier) == 0) return 0;
            var amount = StatusContainer.BarrierCapacity(instance);
            var previousShield = Math.Max(0, target.Shield);
            var currentCapacity = Math.Max(0, instance.ShieldRemaining);
            var nextCapacity = recipe.BarrierAmountPolicy == BarrierAmountPolicy.Accumulate
                ? (int)Math.Min(int.MaxValue, (long)currentCapacity + amount)
                : amount;
            if (recipe.BarrierMaxHealthCapBp > 0)
                nextCapacity = (int)Math.Min(nextCapacity,
                    (long)StatusSystem.GetEffectiveStats(target).MaxHealth * recipe.BarrierMaxHealthCapBp / 10000);
            target.Shield = (int)Math.Min(int.MaxValue,
                Math.Max(0L, (long)previousShield - currentCapacity) + nextCapacity);
            instance.ShieldRemaining = nextCapacity;
            return target.Shield - previousShield;
        }

        internal static bool ConsumeBarrierShield(FighterState target, int amount)
        {
            var remaining = Math.Max(0, amount);
            if (target?.Statuses?.Instances == null || remaining == 0) return false;
            var oldMaximum = Math.Max(1, StatusSystem.GetEffectiveStats(target).MaxHealth);
            var depletedBarrierIds = new List<string>();
            foreach (var status in target.Statuses.Instances)
            {
                if (status == null || status.ShieldRemaining <= 0) continue;
                var consumed = Math.Min(status.ShieldRemaining, remaining);
                status.ShieldRemaining -= consumed;
                remaining -= consumed;
                if (consumed > 0 && status.ShieldRemaining == 0 && status.Recipe != null &&
                    (status.Recipe.Behavior & StatusBehavior.Barrier) != 0)
                    depletedBarrierIds.Add(status.InstanceId);
                if (remaining == 0) break;
            }
            foreach (var instanceId in depletedBarrierIds)
                target.Statuses.RemoveInstance(instanceId);
            if (depletedBarrierIds.Count > 0) StatusSystem.RescaleCurrentHealthForMaxHealthChange(target, oldMaximum);
            return depletedBarrierIds.Count > 0;
        }

        internal static int RemoveExpiredBarrierShield(FighterState target, List<StatusInstance> previous)
        {
            if (target == null || previous == null) return 0;
            long removedShield = 0;
            foreach (var status in previous)
            {
                if (status?.ShieldRemaining <= 0 || target.Statuses.Instances.Exists(active => active.InstanceId == status.InstanceId))
                    continue;
                removedShield += status.ShieldRemaining;
            }
            var removed = (int)Math.Min(Math.Max(0, target.Shield), removedShield);
            target.Shield -= removed;
            return removed;
        }

        private sealed class ReflectionHit
        {
            public FighterState Attacker;
            public FighterState Source;
            public DamagePolicy Policy;
            public DamageResult Damage;
            public CombatPolicyReceipt Receipt;
            public List<ReflectionDamageContribution> Contributions;
            public List<StatusInstance> BrokenBarrierStatuses;
            public FighterState LethalSource;
        }

        private static void ResolveActionReflect(BattleState state, ActionResolutionContext resolution, string rootActionId)
        {
            if (resolution == null || resolution.ReflectNumerators.Count == 0) return;
            var contacts = new List<(FighterState Reflector, FighterState Attacker, DamagePolicy Policy, int Amount)>();
            foreach (var entry in resolution.ReflectNumerators)
            {
                var reflector = FindFighter(state, entry.Key.ReflectorId);
                var attacker = FindFighter(state, entry.Key.AttackerId);
                if (reflector == null || !reflector.IsAlive || reflector.Health <= 0 ||
                    attacker == null || !attacker.IsAlive || attacker.Health <= 0) continue;
                var reflected = (int)Math.Min(int.MaxValue, entry.Value / 10000);
                if (reflected <= 0) continue;
                var policy = new DamagePolicy { ShieldEfficiencyBp = StatusSystem.GetShieldEfficiencyBp(attacker) };
                ElementalReactionRules.ApplyElementPolicy(policy, StatusSystem.ResolveDamageElement(reflector, ElementId.None),
                    reflector, attacker, state.ElementalRules);
                reflected = (int)BigInteger.Min(int.MaxValue, new BigInteger(reflected) * policy.ElementFactorBp *
                    policy.ElementResistanceFactorBp / 100000000);
                if (reflected <= 0) continue;
                contacts.Add((reflector, attacker, policy, reflected));
            }

            // Apply incoming policies to the combined hit. Reserve HP and shield across damage
            // types while all interception rules still see pre-reflection health.
            var groups = contacts.GroupBy(contact => (contact.Attacker, contact.Policy.Family, contact.Policy.Element));
            var firstEvent = state.Events.Count;
            var batch = (long)firstEvent + 1;
            var remaining = new Dictionary<string, (int Health, int Shield)>(StringComparer.Ordinal);
            var hits = new List<ReflectionHit>();
            foreach (var group in groups)
            {
                var attacker = group.Key.Attacker;
                var first = group.First();
                if (!remaining.TryGetValue(attacker.Id, out var available))
                    available = (attacker.Health, attacker.Shield);
                var totalWeight = group.Sum(contact => (long)contact.Amount);
                var amount = (int)Math.Min(int.MaxValue, totalWeight);
                var damage = new DamageResult { FormulaDamage = amount, CalculatedDamage = amount };
                DamageResolver.Allocate(damage, first.Policy, available.Health, available.Shield);
                var receipt = CombatPolicySystem.PrepareIncomingDamage(state, first.Reflector, attacker, damage,
                    first.Policy, rootActionId, origin: null, available: available);
                remaining[attacker.Id] = (attacker.CannotDie ? available.Health : damage.RemainingHealth, damage.RemainingShield);
                if (damage.CalculatedDamage <= 0) continue;

                var contributions = AttributeReflectedHit(group.Select(contact => (contact.Reflector.Id, contact.Amount)).ToList(),
                    damage, attacker.CannotDie);
                hits.Add(new ReflectionHit { Attacker = attacker, Source = first.Reflector, Policy = first.Policy,
                    Damage = damage, Receipt = receipt, Contributions = contributions });
            }

            var pendingDefeats = new List<FighterState>();
            foreach (var hit in hits)
            {
                var attacker = hit.Attacker;
                var damage = hit.Damage;
                attacker.Shield = damage.RemainingShield;
                if (!attacker.CannotDie) attacker.Health = damage.RemainingHealth;
                var singleSource = hit.Contributions.Count == 1 ? hit.Source.Id : null;
                AddEvent(state, BattleEventKind.DamageApplied, singleSource, attacker.Id, rootActionId, damage.CalculatedDamage, "Reflected damage.");
                var evt = state.Events[state.Events.Count - 1];
                evt.RootActionId = rootActionId;
                evt.DamageOrigin = ElementalDamageOrigin.Reflection;
                evt.ImpactBatchId = batch;
                evt.ImpactOriginId = hit.Source.Id;
                evt.DamageFamily = hit.Policy.Family;
                evt.DamageElement = hit.Policy.Element;
                evt.Timing = CardEffectTiming.AfterAction;
                evt.ReflectionContributions = hit.Contributions;
                evt.HealthAfter = attacker.Health;
                evt.ShieldAfter = attacker.Shield;
                evt.ShieldLost = damage.ShieldLost;
                evt.HealthLost = attacker.CannotDie ? 0 : damage.HealthLost;
                evt.FormulaDamage = damage.FormulaDamage;
                evt.ConstructAbsorbed = damage.ConstructAbsorbed;
                if (evt.ShieldLost > 0)
                {
                    var statusesBefore = attacker.Statuses.Instances.ConvertAll(status => status.Clone());
                    if (ConsumeBarrierShield(attacker, evt.ShieldLost))
                    {
                        hit.BrokenBarrierStatuses = statusesBefore;
                        evt.StatusesAfter = attacker.Statuses.Instances.ConvertAll(status => status.Clone());
                    }
                }
                if (evt.HealthAfter == 0 && evt.HealthLost > 0)
                {
                    hit.LethalSource = FindFighter(state, hit.Contributions.FindLast(contribution => contribution.HealthLost > 0).SourceId);
                    pendingDefeats.Add(attacker);
                }
            }
            for (var i = firstEvent; i < state.Events.Count; i++)
                if (state.Events[i].ImpactBatchId == 0)
                {
                    state.Events[i].ImpactBatchId = batch;
                    if (state.Events[i].DamageOrigin == ElementalDamageOrigin.Unspecified)
                        state.Events[i].DamageOrigin = ElementalDamageOrigin.Reflection;
                }

            foreach (var hit in hits)
            {
                if (hit.BrokenBarrierStatuses != null)
                    CharacterPassiveRuntime.RecordStatusRemovals(state, hit.Source, hit.Attacker,
                        hit.BrokenBarrierStatuses, StatusRemovalReason.Broken, rootActionId);
                CombatPolicySystem.ApplyDamageCommitEffects(state, hit.Source, hit.Attacker, hit.Damage, hit.Receipt, rootActionId, breaksOnDamageTaken: false);
            }
            foreach (var hit in hits)
                if (hit.LethalSource != null)
                    CombatPolicySystem.ResolveFatalDamage(state, hit.LethalSource, hit.Attacker, hit.Damage, hit.Receipt, rootActionId);
            foreach (var hit in hits)
                CharacterPassiveRuntime.NotifyReflectionResolved(state, hit.Attacker, hit.Contributions,
                    hit.Damage.CalculatedDamage, hit.Policy.Family, hit.Policy.Element, rootActionId);
            ApplyPendingDefeats(state, pendingDefeats, rootActionId);
        }

        private static List<ReflectionDamageContribution> AttributeReflectedHit(
            IReadOnlyList<(string SourceId, int Amount)> amounts, DamageResult damage, bool cannotDie)
        {
            var contributions = new List<ReflectionDamageContribution>(amounts.Count);
            var totalWeight = amounts.Sum(source => (long)source.Amount);
            long weight = 0;
            var creditedAmount = 0;
            foreach (var source in amounts)
            {
                var nextWeight = weight + source.Amount;
                var sourceAmount = ReflectionShare(damage.CalculatedDamage, weight, nextWeight, totalWeight);
                var nextCreditedAmount = creditedAmount + sourceAmount;
                contributions.Add(new ReflectionDamageContribution {
                    SourceId = source.SourceId, Amount = sourceAmount,
                    FormulaDamage = ReflectionShare(damage.FormulaDamage, weight, nextWeight, totalWeight),
                    ConstructAbsorbed = ReflectionShare(damage.ConstructAbsorbed, weight, nextWeight, totalWeight),
                    ShieldLost = ReflectionShare(damage.ShieldLost, weight, nextWeight, totalWeight),
                    HealthLost = cannotDie ? 0 :
                        ReflectionShare(damage.HealthLost, creditedAmount, nextCreditedAmount, damage.CalculatedDamage)
                });
                weight = nextWeight;
                creditedAmount = nextCreditedAmount;
            }
            return contributions;
        }

        private static int ReflectionShare(int total, long start, long end, long weight) =>
            weight == 0 ? 0 : (int)((BigInteger)total * end / weight - (BigInteger)total * start / weight);

        private static void ResolveActionLifesteal(BattleState state, ActionResolutionContext resolution, string rootActionId)
        {
            if (resolution == null) return;
            foreach (var entry in resolution.HealthDamageBySource)
            {
                var owner = FindFighter(state, entry.Key);
                ApplyLifesteal(state, owner, owner == null ? null : StatusSystem.GetEffectiveStats(owner), entry.Value, rootActionId);
            }
        }

        private static void ApplyLifesteal(BattleState state, FighterState owner, StatBlock stats, long actualHealthLost, string rootActionId)
        {
            if (owner == null || stats == null || !owner.IsAlive || owner.Health <= 0 || actualHealthLost <= 0 ||
                stats.LifeStealBp <= 0 || stats.RecoveryBp <= 0) return;

            var numerator = new BigInteger(actualHealthLost) * stats.LifeStealBp * stats.RecoveryBp;
            var requestedHeal = (int)BigInteger.Min(int.MaxValue, BigInteger.Divide(numerator, 100000000));
            TryApplyRecovery(state, owner, owner, requestedHeal, stats.MaxHealth, rootActionId, "Lifesteal.");
        }

        private static bool TryApplyRecovery(BattleState state, FighterState source, FighterState target,
            int requestedAmount, int maximumHealth, string cardId, string message, bool allowPendingDefeat = false, bool cardOrigin = false)
        {
            if (target == null || !target.IsAlive || target.Health <= 0 && !allowPendingDefeat || requestedAmount < 0) return false;
            if (StatusSystem.IsRecoveryBlocked(target))
            {
                AddEvent(state, BattleEventKind.RecoveryBlocked, source?.Id, target.Id, cardId, 0,
                    StatusSystem.RecoveryBlockedMessage);
                return false;
            }

            var healthBeforeRecovery = target.Health;
            target.Health = (int)Math.Min(Math.Max(1, maximumHealth), (long)target.Health + requestedAmount);
            AddEvent(state, BattleEventKind.HealApplied, source?.Id, target.Id, cardId, requestedAmount, message);
            state.Events[state.Events.Count - 1].HealthAfter = target.Health;
            var restored = target.Health - healthBeforeRecovery;
            state.Events[state.Events.Count - 1].HealthRestored = Math.Max(0, restored);
            CharacterPassiveRuntime.NotifyHealed(state, source, target, restored, cardId, cardOrigin);
            return true;
        }

        private static void FizzleAndDiscardCard(BattleState state, BattleTeamState team, PlannedAction action,
            FighterState owner, int handIndex, CardState card, string fizzleReason, string removeMessage, string gaugeMessage)
        {
            Fizzle(state, action, owner.Id, fizzleReason);
            if (handIndex >= 0 && handIndex < team.Hand.Count && team.Hand[handIndex] == card)
            {
                team.Hand.RemoveAt(handIndex);
                AddEvent(state, BattleEventKind.CardRemoved, owner.Id, owner.Id, card.Id, 0, removeMessage);
                state.Events[state.Events.Count - 1].Card = card.Clone();
            }
            GrantFizzledCardGauge(state, owner, card.Id, card.Kind == CardKind.Ultimate, gaugeMessage);
            var mergedAfterDiscard = new List<BattleEvent>();
            CardRules.MergeAdjacent(team, null, mergedAfterDiscard, grantGauge: false);
            AppendTimeline(state, mergedAfterDiscard);
        }

        private static void GrantFizzledCardGauge(BattleState state, FighterState owner, string cardId,
            bool isUltimate, string message)
        {
            if (owner == null || !owner.IsAlive || owner.IsReserve || owner.PowerGaugeDisabled) return;
            var previousGauge = owner.PowerGauge;
            var previousRemainderBp = owner.PowerGaugeRemainderBp;
            PowerGaugeRules.GainForAction(owner);
            CharacterPassiveRuntime.NotifyPowerGaugeChanged(state, owner, owner, previousGauge,
                previousRemainderBp, cardId, cardOrigin: true, isUltimate: isUltimate, message: message);
        }

        private static void Fizzle(BattleState state, PlannedAction action, string sourceId, string reason) =>
            AddEvent(state, BattleEventKind.ActionFizzled, sourceId, action?.TargetFighterId, action?.CardId, 0, reason);

        private static FighterState RandomValidTarget(BattleTeamState team, DeterministicRandom rng)
        {
            var targets = team.LivingActive();
            return targets.Count == 0 ? null : targets[rng.Next(targets.Count)];
        }

        private static void DrawOpeningHand(BattleState state, BattleTeamState team, DeterministicRandom rng)
        {
            var timeline = new List<BattleEvent>();
            CardRules.DrawOpeningHand(team, rng, timeline: timeline,
                gaugeChanged: GaugeChangeHandler(state, message: "Card merge gauge gain."));
            AppendTimeline(state, timeline, notifyMerges: true);
        }

        private static Action<FighterState, int, int> GaugeChangeHandler(BattleState state, string rootActionId = null,
            bool cardOrigin = false, bool isUltimate = false, string message = "Power gauge changed.") =>
            (fighter, previousGauge, previousRemainderBp) => CharacterPassiveRuntime.NotifyPowerGaugeChanged(state,
                fighter, fighter, previousGauge, previousRemainderBp, rootActionId, cardOrigin, isUltimate, message);

        private static void AppendTimeline(BattleState state, List<BattleEvent> timeline, bool notifyMerges = false)
        {
            foreach (var item in timeline)
            {
                item.Id = state.Events.Count + 1;
                state.Events.Add(item);
                if (item.Kind == BattleEventKind.ReserveEntered)
                    CharacterPassiveRuntime.NotifyReserveEntered(state, FindFighter(state, item.SourceId));
                else if (notifyMerges && item.Kind == BattleEventKind.CardsMerged)
                    CharacterPassiveRuntime.NotifyCardHandChange(state, FindFighter(state, item.SourceId),
                        PassiveEventKind.CardMerged, item.RootActionId);
            }
        }

        private static void AddTeam(BattleTeamState team, IReadOnlyList<CharacterDefinition> characters,
            IReadOnlyList<int> tiers, IReadOnlyList<int> health, IReadOnlyList<int> positions)
        {
            if (characters == null || characters.Count < 1 || characters.Count > 4) throw new ArgumentException("A team must contain one to four fighters.");
            ValidateFormationPositions(positions, characters.Count);
            team.DeployReserveAfterDefeat = positions != null;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < characters.Count; i++)
            {
                var definition = characters[i];
                if (definition == null || !ids.Add(definition.Id)) throw new ArgumentException("Team has a missing or duplicate fighter definition.");
                var tier = tiers != null && i < tiers.Count ? tiers[i] : 0;
                if (tier < 0 || tier > 5) throw new ArgumentOutOfRangeException(nameof(tiers), "Constellation tier must be 0-5.");
                var initialHealth = health != null && i < health.Count ? health[i] : definition.BaseStats.MaxHealth;
                var frozen = definition.Clone();
                CombatClassRules.ApplyConstellationBonus(frozen.BaseStats, tier);
                var passiveErrors = PassiveRuleValidator.Validate(frozen.Passive);
                passiveErrors.AddRange(AbilityVariantValidator.Validate(frozen));
                if (passiveErrors.Count > 0) throw new ArgumentException(string.Join("; ", passiveErrors), nameof(characters));
                var position = positions == null ? i : positions[i];
                team.Fighters.Add(new FighterState { Id = team.Side + ":" + i + ":" + definition.Id, Side = team.Side, Definition = frozen,
                    TeamIndex = i, FormationSlot = Math.Min(position, 2), IsReserve = position == 3,
                    Health = Math.Max(0, initialHealth), IsAlive = initialHealth > 0, ConstellationTier = tier });
            }
        }

        public static void ValidateFormationPositions(IReadOnlyList<int> positions, int fighterCount)
        {
            if (positions == null) return;
            if (positions.Count != fighterCount) throw new ArgumentException("Choose one position per fighter.", nameof(positions));
            var used = new HashSet<int>();
            foreach (var position in positions)
                if (position < 0 || position > 3 || !used.Add(position))
                    throw new ArgumentException("Use a unique position from POS 1 through SUB for each fighter.", nameof(positions));
            if (used.Count == 1 && used.Contains(3))
                throw new ArgumentException("Choose at least one active fighter per team.", nameof(positions));
        }

        private static void BeginTurn(BattleState state, TeamSide side, DeterministicRandom cardRng, bool drawTurnCards = true)
        {
            // This occurrence ages only statuses carried into it. On the opening turn, BattleStarted
            // and Turn-1 start grants all bypass the first start tick/clock without setting skip flags,
            // so the second-going side ticks normally on its own Turn 1 and the first-going side ticks on Turn 2.
            var durationCutoff = state.CompletedTurnCount == 0 ? 0 : state.Events.Count;
            var team = state.Team(side);
            var triggeredReviveCount = team.Fighters.Count(f => f != null && f.HasTriggeredRevive);
            var projectedActive = Math.Min(3, team.LivingActive().Count + triggeredReviveCount);
            if (projectedActive < 3 && HasDeployableReserve(team)) projectedActive++;
            if (projectedActive == 0) { CheckOutcome(state); return; }
            state.ActingSide = side;
            state.Phase = BattlePhase.TurnStart;
            state.ActionBudget = ComputeActionBudget(state, projectedActive);
            AddEvent(state, BattleEventKind.TurnStarted, side.ToString(), null, null, state.ActionBudget, "Turn started.");
            ApplyLateGameWarningIfNeeded(state, side);
            AddEvent(state, BattleEventKind.StatusResolutionStarted, side.ToString(), null, null, 0, "Turn-start status resolution.");
            // Pre-draft revive runs BEFORE reserve deployment so revived fighters reclaim their original positions.
            var revivedFighterIds = new HashSet<string>(StringComparer.Ordinal);
            var revivedAny = ResolvePendingRevives(state, team, revivedFighterIds);
            var reserveEntry = team.LivingActive().Count < 3 ? DeployReserve(team) : null;
            var reserveEntered = reserveEntry != null;
            if (reserveEntry != null) AppendTimeline(state, new List<BattleEvent> { reserveEntry });
            CharacterPassiveRuntime.Refresh(state);
            CharacterPassiveRuntime.Notify(state, PassiveEventKind.TeamTurnStarted);
            ApplyStatusTicks(state, team, StatusTickTiming.TargetTurnStart, durationCutoff);
            ApplyStanceRecovery(state, team);
            // Resolve turn-start heals while their statuses are still active. A status whose
            // duration reaches zero on this clock still gets its final scheduled tick.
            ApplyTurnStartRecovery(state, team, durationCutoff, revivedFighterIds);
            var previousMaxHealth = new Dictionary<string, int>(StringComparer.Ordinal);
            var expiryTicks = new List<(FighterState target, StatusTick tick, bool isExplosion)>();
            foreach (var fighter in team.Fighters)
                AdvanceStatuses(state, fighter, StatusDurationClock.TargetTurnStart, null, previousMaxHealth,
                    expiryTicks: expiryTicks, maximumAppliedOrder: durationCutoff);
            // Structural entity markers share this target-turn-start clock. Remove an entity as
            // soon as its marker expires so it cannot supply an aura or intercept damage during
            // the planning phase that follows.
            BattleEntitySystem.Reconcile(state);
            if (expiryTicks.Count > 0) ResolveStatusTicks(state, expiryTicks);
            BattleFieldSystem.AdvanceOwnerTurnStart(state, side);
            CharacterPassiveRuntime.Refresh(state, previousMaxHealthOverrides: previousMaxHealth);
            if (ResolvePendingRevives(state, team)) revivedAny = true;
            if (team.LivingActive().Count < 3)
            {
                var entry = DeployReserve(team);
                if (entry != null)
                {
                    AppendTimeline(state, new List<BattleEvent> { entry });
                    reserveEntered = true;
                }
            }
            CharacterPassiveRuntime.Refresh(state);
            team.HandCapacity = CardRules.GetHandCapacity(team);
            AddEvent(state, BattleEventKind.StatusResolutionEnded, side.ToString(), null, null, 0, "Turn-start statuses settled.");
            CheckOutcome(state);
            if (state.Winner.HasValue || state.IsDraw) return;
            // The normal refill is performed at the owner's previous turn end. If a fighter
            // is defeated during the opposing turn, those cards are removed after that refill.
            // Refill once more after revive or SUB deployment so newly active fighters are draw-eligible.
            if (drawTurnCards || reserveEntered || revivedAny || team.Hand.Count < CardRules.GetHandCapacity(team))
            {
                var timeline = new List<BattleEvent>();
                CardRules.StartTurn(team, cardRng, timeline: timeline,
                    gaugeChanged: GaugeChangeHandler(state, message: "Card merge gauge gain."));
                AppendTimeline(state, timeline, notifyMerges: true);
            }
            // Action slots match living active fighters, clamped to 1–3 (1 in training).
            state.ActionBudget = ComputeActionBudget(state, team.LivingActive().Count);
            state.Phase = BattlePhase.Planning;
        }

        private static int ComputeActionBudget(BattleState state, int activeCount) =>
            state.IsTraining ? 1 : Math.Max(1, Math.Min(3, activeCount));

        private static void ApplyStanceRecovery(BattleState state, BattleTeamState team)
        {
            foreach (var fighter in team.LivingActive())
                foreach (var status in fighter.Statuses.Instances)
                {
                    if (status.Recipe?.RecoverDamageTakenBp <= 0 || status.DamageTaken <= 0) continue;
                    var amount = (int)Math.Min(int.MaxValue, (long)status.DamageTaken * status.Recipe.RecoverDamageTakenBp / 10000);
                    status.DamageTaken = 0;
                    if (amount <= 0) continue;
                    var maxHealth = StatusSystem.GetEffectiveStats(fighter).MaxHealth;
                    TryApplyRecovery(state, fighter, fighter, amount, maxHealth, null, "Stance recovery.");
                }
        }

        private static void AdvanceStatuses(BattleState state, FighterState fighter, StatusDurationClock clock,
            string source = null, Dictionary<string, int> previousMaxHealthOverrides = null,
            List<StatusInstance> naturalExpiryAttacks = null,
            List<(FighterState target, StatusTick tick, bool isExplosion)> expiryTicks = null,
            long maximumAppliedOrder = long.MaxValue)
        {
            if (fighter?.Statuses == null) return;
            var advances = fighter.Statuses.Instances.Exists(s => s.Recipe?.DurationClock == clock &&
                Math.Max(s.AppliedOrder, s.LastAppliedOrder) <= maximumAppliedOrder &&
                (clock != StatusDurationClock.SourceTurnEnd || s.SourceFighterId == source));
            if (advances && previousMaxHealthOverrides != null && !previousMaxHealthOverrides.ContainsKey(fighter.Id))
                previousMaxHealthOverrides.Add(fighter.Id, StatusSystem.GetEffectiveStats(fighter).MaxHealth);
            var oldMaximum = Math.Max(1, StatusSystem.GetEffectiveStats(fighter).MaxHealth);
            var expired = fighter.Statuses.Advance(clock, source, maximumAppliedOrder);
            if (expired.Count > 0) StatusSystem.RescaleCurrentHealthForMaxHealthChange(fighter, oldMaximum);
            foreach (var status in expired)
            {
                if (status?.Recipe?.NaturalExpiryAttack != null) naturalExpiryAttacks?.Add(status);
                if (expiryTicks != null && status?.Recipe?.PeriodicDamage != null &&
                    status.Recipe.PeriodicDamage.Timing == StatusTickTiming.OnExpire &&
                    (status.Recipe.Behavior & (StatusBehavior.DamageOverTime | StatusBehavior.Triggered)) != 0)
                {
                    var periodic = status.Recipe.PeriodicDamage;
                    var totalAmount = StatusContainer.ComputeTickAmount(status);
                    if (totalAmount > 0)
                    {
                        var isExplosion = string.Equals(status.RecipeId, "status.debuff.explosion", StringComparison.OrdinalIgnoreCase) ||
                            status.Recipe.Tags?.Contains(CombatTags.Explosion) == true;
                        expiryTicks.Add((fighter, new StatusTick
                        {
                            StatusInstanceId = status.InstanceId,
                            RecipeId = status.RecipeId,
                            SourceFighterId = status.SourceFighterId,
                            TargetFighterId = status.TargetFighterId,
                            Family = periodic.Family,
                            Element = periodic.Element,
                            DotType = StandardDotRules.TypeFor(status.Recipe),
                            Amount = totalAmount,
                            ConsumeOnTrigger = false
                        }, isExplosion));
                    }
                }
            }
            if (!advances) return;
            var expiredBarrierShield = 0L;
            foreach (var status in expired)
                if ((status?.Recipe?.Behavior & StatusBehavior.Barrier) != 0)
                    expiredBarrierShield += Math.Max(0, status.ShieldRemaining);
            var shieldRemoved = (int)Math.Min(Math.Max(0, fighter.Shield), expiredBarrierShield);
            fighter.Shield -= shieldRemoved;
            AddEvent(state, expired.Count > 0 ? BattleEventKind.StatusRemoved : BattleEventKind.StatusesChanged,
                fighter.Id, fighter.Id, null, expired.Count, expired.Count > 0 ? "Status expired." : null);
            var statusEvent = state.Events[state.Events.Count - 1];
            statusEvent.StatusesAfter = fighter.Statuses.Instances.ConvertAll(s => s.Clone());
            if (shieldRemoved > 0)
            {
                statusEvent.ShieldAfter = fighter.Shield;
                statusEvent.ShieldChanged = true;
            }
            if (expired.Count > 0)
                CharacterPassiveRuntime.RecordStatusRemovals(state, FindFighter(state, source), fighter, expired, StatusRemovalReason.Expired);
        }

        private static void ApplyTurnStartRecovery(BattleState state, BattleTeamState team, long maximumAppliedOrder = long.MaxValue,
            HashSet<string> skipNaturalRecoveryIds = null)
        {
            foreach (var fighter in team.Fighters)
            {
                var stats = StatusSystem.GetEffectiveStats(fighter);
                if (fighter == null || !fighter.IsAlive || fighter.Health <= 0 || stats == null) continue;
                if (skipNaturalRecoveryIds != null && skipNaturalRecoveryIds.Contains(fighter.Id)) continue;

                var turnStartRecovery = 0;
                var missingHealth = Math.Max(0, stats.MaxHealth - fighter.Health);
                if (missingHealth > 0 && stats.RegenerationBp > 0 && stats.RecoveryBp > 0)
                {
                    // 0.3x tuning factor to lower turn-start recovery to a healthy sustain rate
                    var numerator = new BigInteger(missingHealth) * stats.RegenerationBp * stats.RecoveryBp * 30;
                    turnStartRecovery = (int)BigInteger.Min(int.MaxValue, BigInteger.Divide(numerator, 10000000000L));
                    if (turnStartRecovery > 0)
                    {
                        TryApplyRecovery(state, fighter, fighter, turnStartRecovery, stats.MaxHealth, null, "Turn-start Recovery.");
                    }
                }

                ApplyStatusHealing(state, fighter, stats, turnStartRecovery, StatusTickTiming.TargetTurnStart, maximumAppliedOrder);
            }
        }

        private static void ApplyStatusHealing(BattleState state, FighterState target, StatBlock targetStats,
            int turnStartRecovery, StatusTickTiming timing, long maximumAppliedOrder = long.MaxValue)
        {
            var statuses = target?.Statuses?.Instances;
            if (statuses == null) return;
            foreach (var status in statuses)
            {
                var recipe = status?.Recipe;
                var healing = recipe?.PeriodicHealing;
                if (recipe == null || (recipe.Behavior & StatusBehavior.Heal) == 0 || healing == null ||
                    healing.Timing != timing ||
                    (timing == StatusTickTiming.TargetTurnStart &&
                        Math.Max(status.AppliedOrder, status.LastAppliedOrder) > maximumAppliedOrder)) continue;

                var source = FindFighter(state, status.SourceFighterId);
                var basis = healing.Scaling switch
                {
                    StatusHealScaling.SourceAttack => source == null ? 0 : StatusSystem.GetEffectiveStats(source).Attack,
                    StatusHealScaling.SourceMaxHealth => status.Snapshot?.SourceMaxHealth ?? 0,
                    StatusHealScaling.TargetMaxHealth => targetStats.MaxHealth,
                    StatusHealScaling.TurnStartRecovery => turnStartRecovery,
                    StatusHealScaling.TargetMissingHealth => Math.Max(0, targetStats.MaxHealth - target.Health),
                    _ => healing.FixedAmount
                };
                var amount = (int)BigInteger.Min(int.MaxValue,
                    BigInteger.Divide(new BigInteger(Math.Max(0, basis)) * Math.Max(0, healing.CoefficientBp), 10000));
                var stacks = recipe.Stacking == StatusStackingPolicy.AddStacks ? Math.Max(1, status.StackCount) : 1;
                amount = (int)Math.Min(int.MaxValue, (long)amount * stacks);
                TryApplyRecovery(state, source ?? target, target, amount, targetStats.MaxHealth, null,
                    string.IsNullOrWhiteSpace(recipe.NameKey) ? recipe.Id : recipe.NameKey);
            }
        }

        private static void EndTurn(BattleState state, DeterministicRandom cardRng, DeterministicRandom rng)
        {
            state.Phase = BattlePhase.TurnEnd;
            state.EntityTurnOccurrence++;
            var actingTeam = state.Team(state.ActingSide);
            AddEvent(state, BattleEventKind.StatusResolutionStarted, state.ActingSide.ToString(), null, null, 0, "Turn-end status resolution.");
            ApplyStatusTicks(state, actingTeam, StatusTickTiming.TargetTurnEnd);
            ApplyLateGamePunishment(state, actingTeam);
            foreach (var fighter in actingTeam.Fighters)
                if (fighter != null && fighter.IsAlive && fighter.Health > 0)
                    ApplyStatusHealing(state, fighter, StatusSystem.GetEffectiveStats(fighter), 0, StatusTickTiming.TargetTurnEnd);
            CheckOutcome(state);
            if (state.Winner.HasValue || state.IsDraw)
            {
                AddEvent(state, BattleEventKind.StatusResolutionEnded, state.ActingSide.ToString(), null, null, 0, "Statuses settled.");
                return;
            }
            var entityJobs = BattleEntitySystem.CollectTurnEndJobs(state, state.ActingSide, state.EntityTurnOccurrence);
            CharacterPassiveRuntime.Notify(state, PassiveEventKind.TeamTurnEnded);
            ResolveTurnEndEntities(state, entityJobs, rng);
            if (state.Winner.HasValue || state.IsDraw)
            {
                AddEvent(state, BattleEventKind.StatusResolutionEnded, state.ActingSide.ToString(), null, null, 0, "Statuses settled.");
                return;
            }
            var naturalExpiryAttacks = new List<StatusInstance>();
            var expiryTicks = new List<(FighterState target, StatusTick tick, bool isExplosion)>();
            var previousMaxHealth = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var fighter in actingTeam.Fighters)
                if (fighter != null && fighter.IsAlive)
                {
                    fighter.OwnerTurnsCompleted++;
                    AdvanceElementStatuses(state, fighter);
                    AdvanceStatuses(state, fighter, StatusDurationClock.TargetTurnEnd, null, previousMaxHealth, naturalExpiryAttacks, expiryTicks);
                }
            foreach (var source in actingTeam.Fighters)
            {
                if (source == null) continue;
                foreach (var target in state.Player.Fighters)
                    AdvanceStatuses(state, target, StatusDurationClock.SourceTurnEnd, source.Id, previousMaxHealth, naturalExpiryAttacks, expiryTicks);
                foreach (var target in state.Opponent.Fighters)
                    AdvanceStatuses(state, target, StatusDurationClock.SourceTurnEnd, source.Id, previousMaxHealth, naturalExpiryAttacks, expiryTicks);
            }
            BattleEntitySystem.Reconcile(state);
            if (expiryTicks.Count > 0) ResolveStatusTicks(state, expiryTicks);
            ResolveNaturalExpiryAttacks(state, naturalExpiryAttacks, rng);
            CheckOutcome(state);
            if (state.Winner.HasValue || state.IsDraw)
            {
                AddEvent(state, BattleEventKind.StatusResolutionEnded, state.ActingSide.ToString(), null, null, 0, "Statuses settled.");
                return;
            }
            CharacterPassiveRuntime.Refresh(state, previousMaxHealthOverrides: previousMaxHealth);
            AddEvent(state, BattleEventKind.StatusResolutionEnded, state.ActingSide.ToString(), null, null, 0, "Turn-end statuses settled.");
            // The outgoing team's ticks, recovery and duration changes have all settled.
            // Playback can now switch the camera/banner before any incoming start effects.
            AddEvent(state, BattleEventKind.TurnEnded, state.ActingSide.ToString(), null, null, 0, "Turn ended.");
            state.CompletedTurnCount++;
            if (!state.IsTraining && state.CompletedTurnCount >= MaximumCompletedTurns)
            {
                state.Phase = BattlePhase.Complete;
                state.IsDraw = true;
                BattleEntitySystem.RemoveAll(state);
            BattleFieldSystem.RemoveAll(state);
                state.ActionBudget = 0;
                AddEvent(state, BattleEventKind.BattleCompleted, null, null, null, 0, "Battle reached the 40-turn limit and ended in a draw.");
                return;
            }
            // If an acting-side fighter died on their own turn (counter/reflect/DoT) with a triggered revive,
            // revive them right before hand refill and the next team's Draft mode.
            ResolvePendingRevives(state, actingTeam);
            if (state.ActingSide == TeamSide.Player)
            {
                var timeline = new List<BattleEvent>();
                CardRules.StartTurn(state.Player, cardRng, timeline: timeline,
                    gaugeChanged: GaugeChangeHandler(state, message: "Card merge gauge gain."));
                AppendTimeline(state, timeline, notifyMerges: true);
            }
            else
            {
                var timeline = new List<BattleEvent>();
                CardRules.StartTurn(state.Opponent, cardRng, timeline: timeline,
                    gaugeChanged: GaugeChangeHandler(state, message: "Card merge gauge gain."));
                AppendTimeline(state, timeline, notifyMerges: true);
            }
            var next = state.ActingSide == TeamSide.Player ? TeamSide.Opponent : TeamSide.Player;
            if (state.ActingSide == TeamSide.Player) state.TurnNumber++;
            BeginTurn(state, next, cardRng, drawTurnCards: false);
        }

        private static void ApplyStatusTicks(BattleState state, BattleTeamState team, StatusTickTiming timing,
            long maximumAppliedOrder = long.MaxValue)
        {
            if (team?.Fighters == null) return;
            if (timing == StatusTickTiming.TargetTurnEnd)
                foreach (var target in team.LivingActive())
                    foreach (var status in target.Statuses.Instances)
                        if (status?.Recipe?.EndTurnPowerGaugeLoss > 0)
                            CharacterPassiveRuntime.ChangePowerGauge(state, FindFighter(state, status.SourceFighterId), target,
                                -status.Recipe.EndTurnPowerGaugeLoss, status.RootActionId);
            var allTicks = new List<(FighterState target, StatusTick tick, bool isExplosion)>();
            foreach (var target in team.Fighters)
            {
                if (target == null || !target.IsAlive || target.Statuses == null) continue;
                var ticks = target.Statuses.CollectTicks(timing, maximumAppliedOrder);
                foreach (var tick in ticks)
                {
                    var isExplosion = string.Equals(tick.RecipeId, "status.debuff.explosion", StringComparison.OrdinalIgnoreCase) ||
                        target.Statuses.Instances.Exists(s => s?.InstanceId == tick.StatusInstanceId && s.Recipe?.Tags?.Contains(CombatTags.Explosion) == true);
                    allTicks.Add((target, tick, isExplosion));
                }
                if (timing != StatusTickTiming.TargetTurnEnd || target.ElementStatuses?.ReactionStatuses == null) continue;
                foreach (var status in target.ElementStatuses.ReactionStatuses)
                {
                    if (status == null || status.RemainingDuration <= 0 ||
                        (status.Reaction != ElementalReactionId.ElectroCharged && status.Reaction != ElementalReactionId.Burning)) continue;
                    var basis = status.FixedDamageSnapshot;
                    var coefficient = status.DamageCoefficientBp;
                    var amount = (int)Math.Min(int.MaxValue, (long)Math.Max(0, basis) * Math.Max(0, coefficient) / 10000);
                    if (amount <= 0) continue;
                    allTicks.Add((target, new StatusTick { StatusInstanceId = status.InstanceId,
                        RecipeId = status.RecipeId, SourceFighterId = status.SourceFighterId,
                        TargetFighterId = target.Id, Family = DamageFamily.ElementalReaction,
                        Element = status.DamageElement, Amount = amount }, false));
                }
            }

            ResolveStatusTicks(state, allTicks);
        }

        private static void ResolveStatusTicks(BattleState state, List<(FighterState target, StatusTick tick, bool isExplosion)> allTicks)
        {
            var defeatedFromTicks = new List<(FighterState target, StatusTick tick)>();
            var ownedTickDamage = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (var (target, tick, isExplosion) in allTicks)
            {
                if (!target.IsAlive) continue;
                var source = FindFighter(state, tick.SourceFighterId);
                var attacker = source == null ? new StatBlock() : StatusSystem.GetEffectiveStats(source);
                var defender = StatusSystem.GetEffectiveStats(target);
                var policy = StatusSystem.BuildDamagePolicy(source, target, tick.Family, dotType: tick.DotType, ignoreOnDamageTaken: true);
                policy.CannotCrit = true;
                policy.CannotBlock = true;
                if (isExplosion)
                    policy.ExplosionFactorBp = TeamExplosionFactor(state, source);
                if (tick.Family == DamageFamily.ElementalReaction)
                    policy.DamageCap = state.ElementalRules?.ReactionDamageCap ?? int.MaxValue;
                if (tick.RecipeId == "status.reaction.charged" || tick.RecipeId == "status.reaction.burning")
                    ElementalReactionRules.ConfigureReactionDamagePolicy(policy,
                        tick.RecipeId == "status.reaction.burning" ? ElementalReactionId.Burning : ElementalReactionId.ElectroCharged);
                var tickElement = StatusSystem.ResolveDamageElement(source, tick.Element);
                ElementalReactionRules.ApplyElementPolicy(policy, tickElement, source, target, state.ElementalRules);
                var packetBase = tick.Amount;
                var packetCoeff = 10000;
                if (tick.RecipeId == "status.reaction.charged" || tick.RecipeId == "status.reaction.burning")
                {
                    var reactionStatus = target.ElementStatuses.ReactionStatuses?.Find(status => status.InstanceId == tick.StatusInstanceId);
                    if (reactionStatus?.DotDamageDealtSnapshotBp >= 0)
                        ElementalReactionRules.ApplyReactionDotSnapshot(policy, reactionStatus.DotDamageDealtSnapshotBp);
                    else ElementalReactionRules.ApplyOwnReactionBonus(policy, source);
                    if (reactionStatus != null)
                    {
                        packetBase = Math.Max(0, reactionStatus.FixedDamageSnapshot);
                        packetCoeff = ElementalReactionRules.ScaleReactionCoefficientBp(
                            reactionStatus.DamageCoefficientBp, source, reactionStatus.Reaction);
                    }
                }
                var damage = DamageResolver.Resolve(new DamagePacket { BaseAmount = packetBase, CoefficientBp = packetCoeff, Policy = policy },
                    attacker, defender, target.Health, target.Shield, -1, -1);
                var policyReceipt = CombatPolicySystem.PrepareIncomingDamage(state, source, target, damage, policy);
                if (!target.CannotDie) target.Health = damage.RemainingHealth;
                target.Shield = damage.RemainingShield;
                var damageStatusesBefore = target.Statuses.Instances.ConvertAll(s => s.Clone());
                var barrierBroken = ConsumeBarrierShield(target, damage.ShieldLost);
                foreach (var status in target.Statuses.Instances)
                    if (status.Recipe?.RecoverDamageTakenBp > 0)
                        status.DamageTaken = (int)Math.Min(int.MaxValue, (long)status.DamageTaken + damage.HealthLost);
                AddEvent(state, BattleEventKind.DamageApplied, tick.SourceFighterId, target.Id, null,
                    damage.CalculatedDamage, "Status tick: " + tick.RecipeId);
                var battleEvent = state.Events[state.Events.Count - 1];
                battleEvent.DamageOrigin = ElementalDamageOrigin.DamageOverTime;
                battleEvent.DamageElement = tickElement;
                battleEvent.DamageFamily = tick.Family;
                battleEvent.DotType = tick.DotType;
                battleEvent.StatusInstanceId = tick.StatusInstanceId;
                battleEvent.StatusRecipeId = tick.RecipeId;
                battleEvent.HealthAfter = target.Health;
                battleEvent.ShieldAfter = target.Shield;
                battleEvent.ShieldLost = damage.ShieldLost;
                battleEvent.FormulaDamage = damage.FormulaDamage;
                battleEvent.ConstructAbsorbed = damage.ConstructAbsorbed;
                battleEvent.HealthLost = target.CannotDie ? 0 : damage.HealthLost;
                if (tick.RecipeId == "status.reaction.charged" && source != null && target.Health > 0 && !damage.WasDamageImmune)
                {
                    var charged = target.ElementStatuses.ReactionStatuses?.Find(status => status.InstanceId == tick.StatusInstanceId);
                    SpreadElectroCharged(state, source, target, new CardState { Id = "charged:" + tick.StatusInstanceId },
                        new ElementalContactCommit { Target = target, SourceAttack = attacker.Attack, ParentEventId = battleEvent.Id,
                            CombinedDotDamageDealtSnapshotBp = charged?.DotDamageDealtSnapshotBp ?? 0,
                            DotDamageSnapshotCaptured = charged?.DotDamageDealtSnapshotBp >= 0 });
                }
                if (source != null) ownedTickDamage[source.Id] = ownedTickDamage.GetValueOrDefault(source.Id) + battleEvent.HealthLost;
                if (barrierBroken)
                    battleEvent.StatusesAfter = target.Statuses.Instances.ConvertAll(s => s.Clone());
                battleEvent.WasEndured = damage.WasEndured;
                battleEvent.WasDamageImmune |= damage.WasDamageImmune;
                CharacterPassiveRuntime.RecordStatusRemovals(state, source, target, damageStatusesBefore,
                    StatusRemovalReason.Broken);
                CombatPolicySystem.NotifyDamageCommitted(state, source, target, damage, policyReceipt, breaksOnDamageTaken: false);
                CharacterPassiveRuntime.NotifyDamageResolved(state, source, target, damage.CalculatedDamage,
                    family: tick.Family);
                if (tick.ConsumeOnTrigger && target.Statuses.Instances.Exists(s => s?.InstanceId == tick.StatusInstanceId))
                {
                    var consumedStatusesBefore = target.Statuses.Instances.ConvertAll(s => s.Clone());
                    var oldMaximum = Math.Max(1, StatusSystem.GetEffectiveStats(target).MaxHealth);
                    target.Statuses.RemoveInstance(tick.StatusInstanceId);
                    StatusSystem.RescaleCurrentHealthForMaxHealthChange(target, oldMaximum);
                    AddEvent(state, BattleEventKind.StatusRemoved, tick.SourceFighterId, target.Id, null, 1,
                        "Status expired: " + tick.RecipeId);
                    var removeEvt = state.Events[state.Events.Count - 1];
                    removeEvt.StatusInstanceId = tick.StatusInstanceId;
                    removeEvt.StatusRecipeId = tick.RecipeId;
                    removeEvt.StatusesAfter = target.Statuses.Instances.ConvertAll(s => s.Clone());
                    CharacterPassiveRuntime.RecordStatusRemovals(state, source, target, consumedStatusesBefore,
                        StatusRemovalReason.Consumed);
                }
                if (target.Health <= 0 && !target.CannotDie && !defeatedFromTicks.Exists(d => d.target.Id == target.Id))
                    defeatedFromTicks.Add((target, tick));
            }

            foreach (var (target, tick) in defeatedFromTicks)
            {
                DefeatFromStatus(state, target, tick);
            }
            foreach (var pair in ownedTickDamage)
            {
                var source = FindFighter(state, pair.Key);
                if (source != null) HealLowestAllyFromDamage(state, source, pair.Value, null);
            }
        }

        private static void DefeatFromStatus(BattleState state, FighterState target, StatusTick tick)
        {
            if (target?.CannotDie == true) return;
            target.Health = 0;
            target.IsAlive = false;
            target.PowerGauge = 0;
            var team = state.Team(target.Side);
            var removedCards = team.Hand.FindAll(card => card.OwnerFighterId == target.Id);
            foreach (var card in removedCards) team.Hand.Remove(card);
            var defeatedEventIndex = state.Events.Count;
            AddEvent(state, BattleEventKind.FighterDefeated, target.Id, null, null, 0, "Fighter defeated by status.");
            state.Events[defeatedEventIndex].StatusInstanceId = tick.StatusInstanceId;
            state.Events[defeatedEventIndex].StatusRecipeId = tick.RecipeId;
            CharacterPassiveRuntime.NotifyFighterDefeated(state, target);
            MarkTriggeredReviveAndClearDefeatedState(target);
            foreach (var card in removedCards)
            {
                AddEvent(state, BattleEventKind.CardRemoved, target.Id, target.Id, null, 0, "Owner defeated.");
                state.Events[state.Events.Count - 1].CardId = card.Id;
                state.Events[state.Events.Count - 1].Card = card.Clone();
            }
            var merged = new List<BattleEvent>();
            CardRules.MergeAdjacent(team, null, merged, gaugeChanged:
                GaugeChangeHandler(state, message: "Card merge gauge gain."));
            AppendTimeline(state, merged);
            CharacterPassiveRuntime.Refresh(state);
        }

        private static FighterState FindFighter(BattleState state, string fighterId)
        {
            if (string.IsNullOrEmpty(fighterId)) return null;
            return state.Player.FindFighter(fighterId) ?? state.Opponent.FindFighter(fighterId);
        }

        private static BattleEvent DeployReserve(BattleTeamState team)
        {
            var reserve = team.Fighters.Find(f => f.IsAlive && f.IsReserve);
            if (reserve == null) return null;
            var openSlot = -1;
            for (var slot = 0; slot < 3; slot++)
            {
                if (team.Fighters.Exists(f => (f.IsAlive || f.HasTriggeredRevive) && !f.IsReserve && f.FormationSlot == slot)) continue;
                if (team.DeployReserveAfterDefeat && !team.Fighters.Exists(f => !f.IsAlive && !f.HasTriggeredRevive && !f.IsReserve && f.FormationSlot == slot)) continue;
                openSlot = slot;
                break;
            }
            if (openSlot < 0) return null;
            reserve.IsReserve = false;
            reserve.FormationSlot = openSlot;
            return new BattleEvent { Kind = BattleEventKind.ReserveEntered, SourceId = reserve.Id,
                DestinationIndex = openSlot, Message = "Reserve entered the open formation slot." };
        }

        private static void CheckOutcome(BattleState state)
        {
            var playerAlive = state.Player.Fighters.Exists(f => f.IsAlive || f.HasTriggeredRevive);
            var opponentAlive = state.Opponent.Fighters.Exists(f => f.IsAlive || f.HasTriggeredRevive);
            if (playerAlive && opponentAlive) return;
            state.Phase = BattlePhase.Complete;
            if (!playerAlive && !opponentAlive) state.IsDraw = true;
            else state.Winner = playerAlive ? TeamSide.Player : TeamSide.Opponent;
            BattleEntitySystem.RemoveAll(state);
            BattleFieldSystem.RemoveAll(state);
            AddEvent(state, BattleEventKind.BattleCompleted, null, null, null, 0,
                state.IsDraw ? "Battle ended in a draw." : "Battle completed.");
        }

        private static void AddEvent(BattleState state, BattleEventKind kind, string source, string target, string card, int amount, string message)
        {
            state.Events.Add(new BattleEvent { Id = state.Events.Count + 1, Kind = kind, SourceId = source,
                TargetId = target, CardId = card, Amount = amount, Message = message, EntityOccurrence = state.EntityTurnOccurrence,
                WasDamageImmune = kind == BattleEventKind.DamageApplied && amount == 0 &&
                    CombatPolicySystem.IsDamageImmune(FindFighter(state, target)) });
        }
    }
}
