using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;

internal static partial class BattlePlaybackChecks
{
    private static void FinalDamageDefeatChecks()
    {
        // 1. Single-hit lethal attack must emit FighterDefeated right after Final Damage, before AfterDamage/AfterAction.
        var single = Create(9101);
        single.Opponent.Fighters[0].Health = 1;
        var singleAttack = new EffectDefinition { Kind = EffectKind.Damage, Target = EffectTargetScope.SelectedEnemy,
            Scaling = StatScaling.Fixed, Magnitude = 500, Attack = new DamageAttackDefinition { HitCount = 1, Reaction = HitReaction.KnockBack } };
        var singleNext = PlayKind(single, CardCategory.Attack, EffectTargetScope.SelectedEnemy, singleAttack, single.Opponent.Fighters[0].Id);
        var singleEvents = singleNext.Events.Skip(single.Events.Count).ToList();
        var singleLastDamage = singleEvents.FindLastIndex(e => e.Kind == BattleEventKind.DamageApplied);
        var singleDefeat = singleEvents.FindIndex(e => e.Kind == BattleEventKind.FighterDefeated);
        var singleAfterDamage = singleEvents.FindIndex(e => e.Kind == BattleEventKind.ActionTiming && e.Timing == CardEffectTiming.AfterDamage);
        var singleAfterAction = singleEvents.FindIndex(e => e.Kind == BattleEventKind.ActionTiming && e.Timing == CardEffectTiming.AfterAction);
        Check(singleLastDamage >= 0 && singleDefeat > singleLastDamage && singleDefeat < singleAfterDamage && singleAfterDamage < singleAfterAction,
            "Single-hit kill must finalize FighterDefeated right after Final Damage and before AfterDamage/AfterAction.");

        // 2. AOE simultaneous lethal attack must complete all AOE damages first, then emit defeats before AfterDamage.
        var aoe = Create(9102);
        foreach (var enemy in aoe.Opponent.LivingActive()) enemy.Health = 1;
        var aoeAttack = new EffectDefinition { Kind = EffectKind.Damage, Target = EffectTargetScope.AllEnemies,
            Scaling = StatScaling.Fixed, Magnitude = 500, Attack = new DamageAttackDefinition { HitCount = 2, Reaction = HitReaction.KnockUp } };
        var aoeNext = PlayKind(aoe, CardCategory.Attack, EffectTargetScope.AllEnemies, aoeAttack, aoe.Opponent.Fighters[0].Id);
        var aoeEvents = aoeNext.Events.Skip(aoe.Events.Count).ToList();
        var aoeLastDamage = aoeEvents.FindLastIndex(e => e.Kind == BattleEventKind.DamageApplied);
        var aoeFirstDefeat = aoeEvents.FindIndex(e => e.Kind == BattleEventKind.FighterDefeated);
        var aoeLastDefeat = aoeEvents.FindLastIndex(e => e.Kind == BattleEventKind.FighterDefeated);
        var aoeAfterDamage = aoeEvents.FindIndex(e => e.Kind == BattleEventKind.ActionTiming && e.Timing == CardEffectTiming.AfterDamage);
        Check(aoeFirstDefeat > aoeLastDamage && aoeLastDefeat < aoeAfterDamage &&
            aoeEvents.Count(e => e.Kind == BattleEventKind.FighterDefeated) == aoe.Opponent.LivingActive().Count,
            "AOE kill must finalize all defeats after the final AOE hit and before AfterDamage.");

        // 3. Explicit AfterActionFollowUp lethal damage still finalizes defeat cleanly before ActionCompleted.
        var late = Create(9103);
        late.Opponent.Fighters[0].Health = 150;
        var lateAttack = new EffectDefinition { Kind = EffectKind.Damage, Target = EffectTargetScope.SelectedEnemy,
            Scaling = StatScaling.Fixed, Magnitude = 100, Attack = new DamageAttackDefinition { HitCount = 1 } };
        lateAttack.Sequence.Add(new CardEffectStep { Timing = CardEffectTiming.AfterAction, Effect = new EffectOperationDefinition {
            Id = "late.followup", Kind = EffectKind.Damage, Target = EffectTargetScope.SelectedEnemy,
            DamageRecipe = new DamageEffectRecipe { Family = DamageFamily.Additional, Scaling = StatScaling.Fixed, FixedAmount = 100,
                AfterActionFollowUp = true, CannotCrit = true, CannotBlock = true } } });
        var lateNext = PlayKind(late, CardCategory.Attack, EffectTargetScope.SelectedEnemy, lateAttack, late.Opponent.Fighters[0].Id);
        var lateEvents = lateNext.Events.Skip(late.Events.Count).ToList();
        var lateDefeat = lateEvents.FindIndex(e => e.Kind == BattleEventKind.FighterDefeated);
        var lateCompleted = lateEvents.FindIndex(e => e.Kind == BattleEventKind.ActionCompleted);
        Check(!lateNext.Opponent.Fighters[0].IsAlive && lateDefeat >= 0 && lateDefeat < lateCompleted,
            "Late AfterActionFollowUp lethal damage must still finalize defeat before ActionCompleted.");
        Check(ImpactPresentationRules.FindDefeatImpacts(lateEvents).Single().DamageFamily == DamageFamily.Additional,
            "The lethal follow-up must be the finishing impact.");

        // 4. Stance counter lethal attack must emit FighterDefeated right after Counter's Final Damage, before Counter AfterDamage.
        var counterState = Create(9104);
        var defender = counterState.Opponent.Fighters[0];
        counterState.Player.Fighters[0].Health = 1;
        StatusSystem.Apply(defender, defender.Id, defender.Side, new StatusRecipeDefinition { Id = "lethal.counter", DefaultDuration = 2,
            Behavior = StatusBehavior.Stance, CounterEnabled = true, CounterCategory = CardCategory.Attack,
            CounterTarget = EffectTargetScope.SelectedEnemy, CounterEffect = new CounterEffectDefinition { Kind = EffectKind.Damage,
                Target = EffectTargetScope.SelectedEnemy, Scaling = StatScaling.Fixed, Magnitude = 500,
                Attack = new DamageAttackDefinition { HitCount = 1, Reaction = HitReaction.KnockDown } } }, "counter", "fixture", 1);
        var counterNext = PlayKind(counterState, CardCategory.Attack, EffectTargetScope.SelectedEnemy,
            new EffectDefinition { Kind = EffectKind.Damage, Target = EffectTargetScope.SelectedEnemy, Scaling = StatScaling.Fixed, Magnitude = 1 },
            defender.Id);
        var counterEvents = counterNext.Events.Skip(counterState.Events.Count).ToList();
        var counterStart = counterEvents.FindIndex(e => e.Kind == BattleEventKind.CounterStarted);
        var counterLastDamage = counterEvents.FindLastIndex(e => e.Kind == BattleEventKind.DamageApplied);
        var counterDefeat = counterEvents.FindIndex(counterStart, e => e.Kind == BattleEventKind.FighterDefeated);
        var counterAfterDamage = counterEvents.FindIndex(counterStart, e => e.Kind == BattleEventKind.ActionTiming && e.Timing == CardEffectTiming.AfterDamage);
        Check(counterStart >= 0 && counterDefeat > counterLastDamage && counterDefeat < counterAfterDamage,
            "Counter kill must finalize FighterDefeated right after Counter Final Damage and before Counter AfterDamage.");
        Check(ImpactPresentationRules.FindDefeatImpacts(counterEvents).Single() == counterEvents[counterLastDamage],
            "The lethal counter must be the finishing impact.");

        // 5. Multi-hit overkill must deliver all hits first, then emit FighterDefeated right after Final Damage (before AfterDamage/AfterAction).
        var multi = Create(9105);
        multi.Opponent.Fighters[0].Health = 1;
        var multiAttack = new EffectDefinition { Kind = EffectKind.Damage, Target = EffectTargetScope.SelectedEnemy,
            Scaling = StatScaling.Fixed, Magnitude = 500, Attack = new DamageAttackDefinition { HitCount = 5, Reaction = HitReaction.KnockUp } };
        var multiNext = PlayKind(multi, CardCategory.Attack, EffectTargetScope.SelectedEnemy, multiAttack, multi.Opponent.Fighters[0].Id);
        var multiEvents = multiNext.Events.Skip(multi.Events.Count).ToList();
        var multiDamages = multiEvents.FindAll(e => e.Kind == BattleEventKind.DamageApplied && e.TargetId == multi.Opponent.Fighters[0].Id);
        var multiLastDamage = multiEvents.FindLastIndex(e => e.Kind == BattleEventKind.DamageApplied);
        var multiDefeat = multiEvents.FindIndex(e => e.Kind == BattleEventKind.FighterDefeated);
        var multiAfterDamage = multiEvents.FindIndex(e => e.Kind == BattleEventKind.ActionTiming && e.Timing == CardEffectTiming.AfterDamage);
        var multiAfterAction = multiEvents.FindIndex(e => e.Kind == BattleEventKind.ActionTiming && e.Timing == CardEffectTiming.AfterAction);
        Check(multiDamages.Count == 5 && multiDefeat > multiLastDamage && multiDefeat < multiAfterDamage && multiAfterDamage < multiAfterAction,
            "Multi-hit overkill must emit FighterDefeated right after the final hit and before AfterDamage/AfterAction.");
        Check(ImpactPresentationRules.FindDefeatImpacts(multiEvents).Single() == multiDamages.Last(),
            "The final authored hit must carry the defeat after multi-hit overkill.");

        var periodic = BattleEngine.Create("periodic-ko", new[] { Fighter("victim") }, null,
            new[] { Fighter("source") }, null, 9106);
        var victim = periodic.Player.Fighters[0];
        victim.Health = 1;
        ApplyLethalTick(victim, periodic.Opponent.Fighters[0]);
        var periodicResult = PassDefeatCheck(periodic);
        var tick = ImpactPresentationRules.FindDefeatImpacts(periodicResult.Events).Single();
        Check(periodicResult.Winner == TeamSide.Opponent && tick.DamageOrigin == ElementalDamageOrigin.DamageOverTime,
            "The lethal status tick must be the finishing impact.");

        var summon = BattleEngine.Create("summon-ko", new[] { Fighter("summoner") }, null,
            new[] { Fighter("victim") }, null, 9107);
        summon.Opponent.Fighters[0].Health = 1;
        var entity = BattleEntitySystem.CreateOrReplace(summon, summon.Player.Fighters[0], GenshinSummonKits.CreateGuoba());
        Check(entity != null, "The finishing-impact fixture could not create Guoba.");
        var summonResult = PassDefeatCheck(summon);
        var summonImpact = ImpactPresentationRules.FindDefeatImpacts(summonResult.Events).Single();
        Check(summonResult.Winner == TeamSide.Player && summonImpact.DamageOrigin == ElementalDamageOrigin.Summon &&
            summonImpact.EntityId == entity.Id, "The lethal summon hit must be the finishing impact.");
    }

    private static void OwnerDefeatStatusChecks()
    {
        foreach (var ownerSide in new[] { TeamSide.Player, TeamSide.Opponent })
        {
            var state = Create(9110);
            var owner = state.Team(ownerSide).Fighters[0];
            var ally = state.Team(ownerSide).Fighters[1];
            var enemy = state.OtherTeam(ownerSide).Fighters[1];
            var killer = state.OtherTeam(ownerSide).Fighters[0];

            StatusInstance Add(FighterState source, FighterState target, StatusRecipeDefinition recipe, string id)
            {
                var result = StatusSystem.Apply(target, source.Id, source.Side, recipe, id, "fixture", 1);
                Check(result.Accepted, "Failed to arrange defeat status fixture " + id);
                return result.Instance;
            }

            var buff = new StatusRecipeDefinition { Id = "fixture.max-health", Polarity = StatusPolarity.Buff,
                Identity = StatusIdentityScope.RecipeAndSource, DurationClock = StatusDurationClock.Permanent,
                Modifiers = { new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = StatId.MaxHealth,
                    Operation = ModifierOperation.Flat, Amount = 200 } } };
            Add(owner, ally, buff, "owned-buff");
            Add(ally, ally, buff, "other-buff");
            Add(owner, enemy, new StatusRecipeDefinition { Id = "fixture.debuff", Polarity = StatusPolarity.Debuff,
                DurationClock = StatusDurationClock.Permanent }, "owned-debuff");
            Add(owner, owner, buff, "owned-self-buff");
            Add(owner, state.Team(ownerSide).Fighters[3], buff, "owned-reserve-buff");
            Add(owner, ally, new StatusRecipeDefinition { Id = "fixture.neutral", Polarity = StatusPolarity.Neutral,
                DurationClock = StatusDurationClock.Permanent }, "neutral");
            Add(owner, ally, new StatusRecipeDefinition { Id = "fixture.linked-neutral", Polarity = StatusPolarity.Neutral,
                BreakRule = StatusBreakRule.OnSourceDefeated, DurationClock = StatusDurationClock.Permanent }, "linked-neutral");
            Add(owner, ally, new StatusRecipeDefinition { Id = "fixture.barrier", Behavior = StatusBehavior.Barrier,
                Polarity = StatusPolarity.Buff, DurationClock = StatusDurationClock.Permanent }, "owned-shield").ShieldRemaining = 45;
            ally.Shield = 70;
            ally.Health = StatusSystem.GetEffectiveStats(ally).MaxHealth / 2;
            owner.Health = 1;

            BattleState resolved;
            if (ownerSide == TeamSide.Player)
            {
                ApplyLethalTick(owner, killer);
                resolved = PassDefeatCheck(state);
            }
            else
            {
                resolved = PlayKind(state, CardCategory.Attack, EffectTargetScope.SelectedEnemy,
                    new EffectDefinition { Kind = EffectKind.Damage, Target = EffectTargetScope.SelectedEnemy,
                        Scaling = StatScaling.Fixed, Magnitude = 10000 }, owner.Id);
            }

            var aliveAlly = resolved.Team(ownerSide).FindFighter(ally.Id);
            Check(!resolved.Team(ownerSide).FindFighter(owner.Id).IsAlive, "The source did not die.");
            Check(!resolved.Player.Fighters.Concat(resolved.Opponent.Fighters).SelectMany(f => f.Statuses.Instances)
                .Any(s => s.SourceFighterId == owner.Id && s.InstanceId != "neutral"),
                "A defeated owner's status survived on the field.");
            Check(aliveAlly.Statuses.Instances.Any(s => s.InstanceId == "other-buff") &&
                aliveAlly.Statuses.Instances.Any(s => s.InstanceId == "neutral"),
                "The cleanup removed a surviving owner's status or an unrelated neutral status.");
            Check(aliveAlly.Shield == 25 && aliveAlly.Health == StatusSystem.GetEffectiveStats(aliveAlly).MaxHealth / 2,
                "Shield ownership and max HP must be reflected immediately after removal.");
            var display = state.Clone();
            foreach (var item in resolved.Events.Skip(state.Events.Count)) BattlePlaybackState.Apply(display, item);
            var displayedAlly = display.Team(ownerSide).FindFighter(ally.Id);
            Check(displayedAlly.Health == aliveAlly.Health && displayedAlly.Shield == aliveAlly.Shield &&
                displayedAlly.Statuses.Instances.Select(s => s.InstanceId)
                    .SequenceEqual(aliveAlly.Statuses.Instances.Select(s => s.InstanceId)),
                "Status and shield removal must also replay on the battle HUD.");
        }
    }

    private static void ApplyLethalTick(FighterState target, FighterState source)
    {
        var recipe = new StatusRecipeDefinition { Id = "fixture.lethal-tick", Polarity = StatusPolarity.Debuff,
            Behavior = StatusBehavior.DamageOverTime, DefaultDuration = 3,
            PeriodicDamage = new PeriodicDamageDefinition { Timing = StatusTickTiming.TargetTurnEnd,
                Scaling = StatusSnapshotScaling.SourceAttack, CoefficientBp = 10000, Family = DamageFamily.DamageOverTime } };
        Check(StatusSystem.Apply(target, source.Id, source.Side, recipe, "lethal-tick", "fixture", 1,
            snapshot: new StatusSnapshot { SourceAttack = 5000 }).Accepted, "Failed to seed the lethal status tick.");
    }

    private static BattleState PassDefeatCheck(BattleState state)
    {
        Check(BattleEngine.TryResolvePlan(state, new TurnPlan { ExpectedRevision = state.Revision, RequestId = "defeat-pass" },
            out var result, out var error), error);
        return result;
    }
}
