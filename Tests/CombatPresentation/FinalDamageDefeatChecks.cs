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
    }
}
