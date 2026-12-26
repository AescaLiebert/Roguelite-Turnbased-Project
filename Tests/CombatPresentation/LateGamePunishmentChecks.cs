using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;

internal static partial class BattlePlaybackChecks
{
    private static void LateGamePunishmentChecks()
    {
        // 1. Pure rule curve: Turn 10 start warning; Turn 10 end = 10%, +10% per round up to 99%.
        Check(LateGamePunishmentRules.GetRoundNumber(0) == 1, "CompletedTurnCount 0 must be Round 1.");
        Check(LateGamePunishmentRules.GetRoundNumber(1) == 1, "CompletedTurnCount 1 must be Round 1.");
        Check(LateGamePunishmentRules.GetRoundNumber(18) == 10, "CompletedTurnCount 18 must be Round 10.");
        Check(LateGamePunishmentRules.GetRoundNumber(19) == 10, "CompletedTurnCount 19 must be Round 10.");
        Check(LateGamePunishmentRules.GetRoundNumber(20) == 11, "CompletedTurnCount 20 must be Round 11.");
        Check(LateGamePunishmentRules.GetRoundNumber(36) == 19, "CompletedTurnCount 36 must be Round 19.");
        Check(LateGamePunishmentRules.GetRoundNumber(38) == 20, "CompletedTurnCount 38 must be Round 20.");

        var expectedCurve = new[] { 0, 10, 20, 30, 40, 50, 60, 70, 80, 90, 99, 99 };
        for (var i = 0; i < expectedCurve.Length; i++)
        {
            var round = 9 + i;
            var actual = LateGamePunishmentRules.GetDamagePercentForRound(round);
            Check(actual == expectedCurve[i],
                $"Round {round} expected {expectedCurve[i]}% punishment, got {actual}%.");
        }

        // Minimum 1 HP calculation edge cases.
        Check(LateGamePunishmentRules.CalculateRawDamage(1000, 10) == 100, "10% of 1000 HP must be 100.");
        Check(LateGamePunishmentRules.CalculateRawDamage(1000, 99) == 990, "99% of 1000 HP must be 990.");
        Check(LateGamePunishmentRules.CalculateRawDamage(100, 99) == 99, "99% of 100 HP must be 99 (leaves 1 HP).");
        Check(LateGamePunishmentRules.CalculateRawDamage(5, 10) == 1, "5 HP at 10% must deal at least 1 damage.");
        Check(LateGamePunishmentRules.CalculateRawDamage(2, 99) == 1, "2 HP at 99% must leave 1 HP.");
        Check(LateGamePunishmentRules.CalculateRawDamage(1, 99) == 0, "1 HP fighter must take 0 punishment damage.");

        // 2. Full battle progression across both firstSide orientations (Player first & Opponent first).
        foreach (var firstSide in new[] { TeamSide.Player, TeamSide.Opponent })
        {
            var p1 = Fighter("lgp-p1", 100000, 10);
            var pSub = Fighter("lgp-psub", 100000, 10);
            var e1 = Fighter("lgp-e1", 100000, 10);
            var state = BattleEngine.Create("lgp-curve-" + firstSide,
                new[] { p1, pSub }, null, new[] { e1 }, null, 17, firstSide: firstSide,
                playerPositions: new[] { 0, 3 });

            var replayDisplay = state.Clone();
            var lastEventId = state.Events.Last().Id;
            var totalWarningEvents = 0;
            var punishmentHitsBySide = new Dictionary<TeamSide, int>
            {
                [TeamSide.Player] = 0,
                [TeamSide.Opponent] = 0
            };

            for (var step = 0; step < BattleEngine.MaximumCompletedTurns; step++)
            {
                if (state.Phase == BattlePhase.Complete) break;
                var actingBefore = state.ActingSide;
                var roundBefore = LateGamePunishmentRules.GetRoundNumber(state.CompletedTurnCount);
                var plan = new TurnPlan
                {
                    RequestId = $"lgp-{firstSide}-{step}",
                    ExpectedRevision = state.Revision
                };
                Check(BattleEngine.TryResolvePlan(state, plan, out var next, out var error),
                    "Empty pass turn failed: " + error);

                var delta = next.Events.Where(e => e.Id > lastEventId).ToList();
                foreach (var ev in delta) BattlePlaybackState.Apply(replayDisplay, ev);
                lastEventId = next.Events.Last().Id;

                var sawTurnEndPunishment = false;
                var turnEndedSeen = false;
                foreach (var ev in delta)
                {
                    if (ev.Kind == BattleEventKind.TurnEnded) turnEndedSeen = true;
                    if (ev.Kind == BattleEventKind.LateGameWarning)
                    {
                        Check(ev.Amount == 0 && ev.HitIndex == 10,
                            "Only Turn 10 start should emit LateGameWarning (Amount=0, HitIndex=10).");
                        totalWarningEvents++;
                    }
                    else if (ev.Kind == BattleEventKind.DamageApplied &&
                             ev.DamageOrigin == ElementalDamageOrigin.SystemPunishment)
                    {
                        Check(!turnEndedSeen, "System Punishment must occur at turn end before TurnEnded.");
                        Check(roundBefore >= 10, "System Punishment must not occur before Round 10 end.");
                        Check(ev.DamageFamily == DamageFamily.Destructive, "Punishment damage must use Destructive family.");
                        Check(ev.TargetId != state.Player.Fighters[1].Id, "Reserve (SUB) fighter must not take System Punishment.");
                        Check(ev.HealthAfter >= 1, "System Punishment must never reduce HP below 1.");
                        sawTurnEndPunishment = true;
                        punishmentHitsBySide[actingBefore]++;
                    }
                }

                if (roundBefore < 10)
                    Check(!sawTurnEndPunishment, $"No punishment expected before Round 10 end (round={roundBefore}).");
                else
                    Check(sawTurnEndPunishment || state.Team(actingBefore).LivingActive().All(f => f.Health <= 1),
                        $"Expected turn-end punishment on Round {roundBefore} for {actingBefore}.");

                Check(replayDisplay.CompletedTurnCount == next.CompletedTurnCount,
                    $"Playback CompletedTurnCount mismatch ({replayDisplay.CompletedTurnCount} vs {next.CompletedTurnCount}).");
                state = next;
            }

            Check(totalWarningEvents == 1,
                $"Expected exactly 1 LateGameWarning (Turn 10 start only) for firstSide={firstSide}, got {totalWarningEvents}.");
            Check(punishmentHitsBySide[TeamSide.Player] >= 10 && punishmentHitsBySide[TeamSide.Opponent] >= 10,
                $"Both teams must take escalating turn-end punishment from Round 10 onward (P={punishmentHitsBySide[TeamSide.Player]}, E={punishmentHitsBySide[TeamSide.Opponent]}).");
            Check(state.Player.Fighters[0].IsAlive && state.Player.Fighters[0].Health >= 1,
                "Active player fighter must survive System Punishment at >= 1 HP.");
            Check(state.Player.Fighters[1].Health == 100000,
                "Reserve player fighter must remain untouched by System Punishment.");
            Check(state.Opponent.Fighters[0].IsAlive && state.Opponent.Fighters[0].Health >= 1,
                "Active opponent fighter must survive System Punishment at >= 1 HP.");
        }

        // 3. Bypass Immunity, DEF, Resistance, Damage Reduction, and Incoming Damage Cap at Turn End;
        //    still allow Shield & Construct absorption, and survive at 1 HP.
        {
            var tank = Fighter("lgp-tank", 10000, 10);
            tank.BaseStats.Defense = 999999;
            tank.BaseStats.ResistanceBp = 10000;
            tank.Passive = new PassiveDefinition
            {
                Id = "passive.lgp-cap",
                Policies = new List<CombatPolicyDefinition>
                {
                    new CombatPolicyDefinition
                    {
                        Id = "policy.lgp-cap",
                        Kind = CombatPolicyKind.IncomingDamageCap,
                        MaximumHealthDamageBp = 1000, // 10% MaxHealth cap
                        Bypassable = true
                    }
                }
            };
            var dummy = Fighter("lgp-dummy", 10000, 10);
            var state = BattleEngine.Create("lgp-bypass", new[] { tank }, null, new[] { dummy }, null, 23);

            // Round 14 Player turn (CompletedTurnCount == 26 -> Round 14 = 50% at Player turn end).
            state.CompletedTurnCount = 26;
            state.TurnNumber = 14;
            state.ActingSide = TeamSide.Player;
            state.Phase = BattlePhase.Planning;

            var playerFighter = state.Player.Fighters[0];
            playerFighter.Health = 10000;
            playerFighter.Statuses.Instances.Add(new StatusInstance
            {
                InstanceId = "status.invincible",
                RecipeId = "status.invincible",
                TargetFighterId = playerFighter.Id,
                StackCount = 1,
                RemainingDuration = 5,
                Recipe = new StatusRecipeDefinition
                {
                    Id = "status.invincible",
                    NameKey = "Invincible",
                    Polarity = StatusPolarity.Buff,
                    DamageImmunity = true,
                    DurationClock = StatusDurationClock.TargetTurnEnd,
                    DefaultDuration = 5,
                    Modifiers = new List<StatModifierDefinition>
                    {
                        new StatModifierDefinition { Target = ModifierTarget.DamageTaken, Operation = ModifierOperation.PercentagePoints, Amount = -9000 },
                        new StatModifierDefinition { Target = ModifierTarget.FinalDamageTaken, Operation = ModifierOperation.PercentagePoints, Amount = -9000 },
                        new StatModifierDefinition { Target = ModifierTarget.FinalDamageReduction, Operation = ModifierOperation.PercentagePoints, Amount = 9000 }
                    }
                }
            });

            var lastId = state.Events.Last().Id;
            Check(BattleEngine.TryResolvePlan(state, new TurnPlan { RequestId = "lgp-bypass-1", ExpectedRevision = state.Revision },
                out var afterBypass, out var err), "Bypass test turn failed: " + err);
            var bypassDmg = afterBypass.Events.FirstOrDefault(e => e.Id > lastId &&
                e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.SystemPunishment &&
                e.TargetId == playerFighter.Id);
            Check(bypassDmg != null, "System Punishment must hit through Invincible/Immunity at turn end.");
            Check(bypassDmg.Amount == 5000, "Round 14 end (50%) must bypass DEF/RES/Reduction/Cap and deal exact 5000 (got " + bypassDmg.Amount + ").");
            Check(afterBypass.Player.Fighters[0].Health == 5000, "Tank health must drop from 10000 to 5000 (got " + afterBypass.Player.Fighters[0].Health + ").");
            Check(!afterBypass.Events.Any(e => e.Id > lastId && e.Kind == BattleEventKind.LateGameWarning),
                "No LateGameWarning event should emit on Round 14.");

            // Now verify Shield + Construct absorption before HP at Round 15 end (60% of 5000 = 3000)!
            var shieldState = afterBypass.Clone();
            shieldState.CompletedTurnCount = 28; // Round 15 Player turn -> 60% at Player turn end.
            shieldState.ActingSide = TeamSide.Player;
            shieldState.Phase = BattlePhase.Planning;
            var shieldedFighter = shieldState.Player.Fighters[0];
            shieldedFighter.Health = 5000;
            shieldedFighter.Shield = 1200;
            var screen = BattleEntitySystem.CreateOrReplace(shieldState, shieldedFighter, new BattleEntityDefinition
            {
                Id = "entity.lgp.screen",
                NameKey = "Test Screen",
                Category = BattleEntityCategory.GeoConstruct,
                Placement = BattleEntityPlacement.TeamFrontFixed,
                Duration = 3,
                CapacitySourceStat = StatId.MaxHealth,
                CapacityCoefficientBp = 800, // 8% of 10,000 MaxHealth = 800 capacity
                CapacityIsShield = true,
                ProtectionPriority = 1
            });
            Check(screen != null && screen.Capacity == 800, "Construct must initialize with 800 capacity.");

            var shieldLastId = shieldState.Events.Last().Id;
            Check(BattleEngine.TryResolvePlan(shieldState, new TurnPlan { RequestId = "lgp-shield-1", ExpectedRevision = shieldState.Revision },
                out var afterShield, out err), "Shield absorption turn failed: " + err);
            var shieldDmg = afterShield.Events.FirstOrDefault(e => e.Id > shieldLastId &&
                e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.SystemPunishment &&
                e.TargetId == shieldedFighter.Id);
            Check(shieldDmg != null, "Expected System Punishment damage event on shielded fighter.");
            Check(shieldDmg.FormulaDamage == 3000, "Expected 60% of 5000 = 3000 formula damage, got " + shieldDmg.FormulaDamage);
            Check(shieldDmg.ConstructAbsorbed == 800, "Expected Construct to absorb 800, got " + shieldDmg.ConstructAbsorbed);
            Check(shieldDmg.ShieldLost == 1200, "Expected Shield to absorb 1200, got " + shieldDmg.ShieldLost);
            Check(shieldDmg.HealthLost == 1000, "Expected remaining 1000 HP lost, got " + shieldDmg.HealthLost);
            Check(afterShield.Player.Fighters[0].Health == 4000, "Expected 4000 HP remaining, got " + afterShield.Player.Fighters[0].Health);
            Check(afterShield.Player.Fighters[0].Shield == 0, "Expected 0 Shield remaining.");

            // Verify Projection exports CompletedTurnCount and SystemPunishment cleanly (no extra warnings).
            var view = BattleProjectionBuilder.Build(afterShield, TeamSide.Player, "player-sub", shieldLastId);
            Check(view.CompletedTurnCount == afterShield.CompletedTurnCount, "BattleView must expose CompletedTurnCount.");
            Check(!view.Events.Any(e => e.Kind == BattleEventKind.LateGameWarning.ToString()),
                "BattleView must not include LateGameWarning after Round 10 start.");
            Check(view.Events.Any(e => e.Kind == BattleEventKind.DamageApplied.ToString() &&
                e.DamageOrigin == ElementalDamageOrigin.SystemPunishment.ToString()),
                "BattleView must include SystemPunishment DamageApplied event.");
        }

        // 4. Training mode must NEVER trigger Late Game Warning or Punishment.
        {
            var tp = Fighter("lgp-train-p", 10000, 10);
            var te = Fighter("lgp-train-e", 10000, 10);
            var train = BattleEngine.Create("lgp-train", new[] { tp }, null, new[] { te }, null, 99, training: true);
            train.CompletedTurnCount = 24;
            Check(!LateGamePunishmentRules.IsWarningTurnStart(train), "Training must not trigger warning.");
            Check(LateGamePunishmentRules.GetDamagePercent(train) == 0, "Training must have 0% punishment.");
            var lastTrainId = train.Events.Last().Id;
            Check(BattleEngine.TryResolvePlan(train, new TurnPlan { RequestId = "lgp-train-1", ExpectedRevision = train.Revision },
                out var afterTrain, out var err), "Training turn failed: " + err);
            Check(!afterTrain.Events.Any(e => e.Id > lastTrainId &&
                (e.Kind == BattleEventKind.LateGameWarning || e.DamageOrigin == ElementalDamageOrigin.SystemPunishment)),
                "Training must never emit Late Game Warning or System Punishment events.");
        }
    }
}
