using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;

internal static partial class Program
{
    private const string CrystalId = "status.reaction.crystallize";

    private static BattleState CrystalBattle(int hits = 1, bool area = false, bool extra = false, bool aura = true, bool followUp = false)
    {
        var geo = Character("crystal-actor", 10000);
        geo.BaseStats.Attack = 1000; geo.BaseStats.Defense = 0;
        var skill = geo.Skills[0];
        skill.TargetScope = area ? EffectTargetScope.AllEnemies : EffectTargetScope.SelectedEnemy;
        skill.DamageAnimation = new DamageAttackDefinition { HitCount = hits };
        foreach (var rank in skill.Ranks)
        {
            rank.Effect.CoefficientBp = 60000; rank.Effect.DamageElement = ElementId.Geo;
            rank.Effect.Attack = new DamageAttackDefinition { HitCount = hits };
            rank.Effect.Target = skill.TargetScope;
            if (extra) rank.Effect.Sequence.Add(new CardEffectStep { Timing = CardEffectTiming.AfterAction,
                Effect = new EffectStepDefinition { Kind = EffectKind.Damage, Target = skill.TargetScope,
                    DamageRecipe = new DamageEffectRecipe { Scaling = StatScaling.Fixed, FixedAmount = 1000,
                        DamageElement = ElementId.Geo, Family = DamageFamily.Normal } } });
        }
        if (followUp) geo.Passive.Reactions.Add(new PassiveReactionDefinition {
            Id = "crystal-delayed-damage", ExecutionVersion = 1, Trigger = PassiveEventKind.DamageResolved,
            DamageTiming = PassiveDamageTiming.AfterAction, ActorRelation = PassiveRelation.Self,
            TargetRelation = PassiveRelation.Enemies, LimitScope = PassiveLimitScope.RootAction,
            Commands = new List<PassiveCommandDefinition> { new PassiveCommandDefinition {
                Kind = PassiveCommandKind.ExecuteEffect, Effect = new CardEffectOperationDefinition {
                    Id = "crystal-delayed-packet", Kind = CardEffectOperationKind.Damage, Target = EffectTargetScope.TriggerTarget,
                    Damage = new DamageEffectRecipe { Scaling = StatScaling.Fixed, FixedAmount = 2000,
                        DamageElement = ElementId.Geo, AfterActionFollowUp = true, CannotCrit = true, CannotBlock = true } } } } });
        var enemies = new[] { Character("crystal-enemy-a", 100000), Character("crystal-enemy-b", 100000), Character("crystal-enemy-c", 100000) };
        foreach (var enemy in enemies) enemy.BaseStats.Defense = 0;
        var state = BattleEngine.Create("crystal-check", new[] { geo }, null, area ? enemies : new[] { enemies[0] }, null, 917, TeamSide.Player);
        if (aura) state.Opponent.Fighters[0].ElementStatuses.Apply(ElementId.Pyro, state.Player.Fighters[0].Id, "crystal-fuel");
        return state;
    }

    private static void CrystallizeChecks()
    {
        var crystalRecipe = GenshinStatusRecipes.CreateOutputs().Single(r => r.Id == CrystalId);
        Check(crystalRecipe.Polarity == StatusPolarity.Neutral && crystalRecipe.Color == StatusColor.Grey,
            "Crystallize is presented as a neutral, grey barrier status.");
        foreach (var hits in new[] { 1, 2, 6 })
        {
            var before = CrystalBattle(hits); var start = before.Events.Count;
            var state = Play(before, 1);
            var events = state.Events.Skip(start).ToList();
            var damage = events.Where(e => e.Kind == BattleEventKind.DamageApplied && e.SourceId == state.Player.Fighters[0].Id).Sum(e => (long)e.Amount);
            var barriers = events.Where(e => e.Kind == BattleEventKind.StatusApplied && e.StatusRecipeId == CrystalId).ToList();
            Check(damage == 6000 && state.Player.Fighters[0].Shield == 1800, "All " + hits + " hit slices contribute to the same 30% barrier.");
            Check(barriers.Count == 1 && events.Count(e => e.Kind == BattleEventKind.ElementalReactionTriggered && e.ElementalReaction == ElementalReactionId.Crystallize) == 1,
                "One Crystallize reaction and one barrier application per completed action.");
            var grantIndex = events.FindIndex(e => e.Kind == BattleEventKind.StatusApplied && e.StatusRecipeId == CrystalId);
            Check(grantIndex > events.FindLastIndex(e => e.Kind == BattleEventKind.DamageApplied) &&
                grantIndex > events.FindIndex(e => e.Kind == BattleEventKind.ActionTiming && e.Timing == CardEffectTiming.AfterAction), "Crystallize occurs after final damage and After Action.");
            var status = state.Player.Fighters[0].Statuses.Instances.Single(s => s.RecipeId == CrystalId);
            Check(status.Snapshot.ResolvedDamage == damage && status.Snapshot.SourceAttack == 1000 && status.Recipe.BarrierSourceStat == BarrierSourceStat.ResolvedDamage,
                "The barrier has an explicit resolved-damage basis and preserves the real ATK snapshot.");
            Check(state.PendingReactionBarriers.Count == 0, "No unfinished reaction barrier remains after the action.");
            GeoReplay(before, state, start);
        }
        var area = CrystalBattle(6, area: true, extra: true); var areaStart = area.Events.Count;
        area = Play(area, 1);
        Check(area.Player.Fighters[0].Shield == 6300, "One qualifying target enables 30% of all 21,000 final action damage, including AoE and After Action packets.");
        Check(area.Events.Skip(areaStart).Count(e => e.Kind == BattleEventKind.StatusApplied && e.StatusRecipeId == CrystalId) == 1,
            "Several qualifying contacts and extra Geo packets coalesce into one shield grant.");
        var delayed = Play(CrystalBattle(6, followUp: true), 1);
        Check(delayed.Player.Fighters[0].Shield == 2400 && delayed.PendingPassiveEffects.Count == 0 && delayed.PendingAfterActionDamageFacts.Count == 0,
            "Deferred damage from an After Action passive is drained before the one 30% grant.");
        var noelle = StableGeo("noelle");
        var native = BattleEngine.Create("crystal-native-noelle", new[] { noelle }, null,
            new[] { Character("native-a", 100000), Character("native-b", 100000), Character("native-c", 100000) }, null, 917, TeamSide.Player);
        native.Opponent.Fighters[0].ElementStatuses.Apply(ElementId.Hydro, native.Player.Fighters[0].Id, "native-fuel");
        var nativeStart = native.Events.Count; native = Play(native, 2);
        var nativeEvents = native.Events.Skip(nativeStart).ToList();
        var nativeTotal = nativeEvents.Where(e => e.Kind == BattleEventKind.DamageApplied && e.SourceId == native.Player.Fighters[0].Id).Sum(e => (long)e.Amount);
        var nativeCrystal = native.Player.Fighters[0].Statuses.Instances.Single(s => s.RecipeId == CrystalId);
        Check(nativeTotal > 0 && nativeCrystal.ShieldRemaining == nativeTotal * 3000 / 10000,
            "The currently authored Noelle stance AoE grants 30% of its real final total without overwriting its tuning.");
        Check(StatusSystem.GetShieldEfficiencyBp(native.Player.Fighters[0]) == 15000 && nativeCrystal.Snapshot.ResolvedDamage == nativeTotal,
            "Noelle's shield efficiency remains an absorption multiplier, with the real action total stored separately.");
        var empty = Play(CrystalBattle(6, aura: false), 1);
        Check(empty.Player.Fighters[0].Shield == 0, "An action without a qualifying elemental aura never creates Crystallize.");
        var lowHp = CrystalBattle(1); lowHp.Opponent.Fighters[0].Health = 50;
        lowHp = Play(lowHp, 1);
        Check(lowHp.Player.Fighters[0].Shield == 1800, "The approved final resolved damage basis includes overkill, rather than truncating to remaining HP.");
        var stacked = CrystalBattle(6);
        var owner = stacked.Player.Fighters[0];
        var recipe = GenshinStatusRecipes.CreateOutputs().Single(r => r.Id == CrystalId);
        var applied = StatusSystem.Apply(owner, owner.Id, owner.Side, recipe, "pre-existing", null, 1,
            new StatusSnapshot { ResolvedDamage = 30000 });
        owner.Shield = applied.Instance.ShieldRemaining = 9000;
        stacked = Play(stacked, 1);
        Check(stacked.Player.Fighters[0].Shield == 10000, "Accumulated Crystallize capacity remains capped at effective Max HP.");
        var copied = Copy(stacked);
        Check(copied.ReactionBarrierReceipts.Count == stacked.ReactionBarrierReceipts.Count && copied.Player.Fighters[0].Shield == 10000,
            "Reaction receipts and final capacity round-trip through snapshots.");
        var old = ElementalRuleSet.CreateDefault(); old.ContentVersion = "elemental-auras-v7-final-impact";
        foreach (var reaction in old.Reactions) reaction.AfterActionBarrier = null;
        old.UpgradeLegacyDefaults();
        Check(old.ContentVersion == ElementalRuleSet.CurrentContentVersion && old.Reactions.Where(r => r.Id == ElementalReactionId.Crystallize)
            .All(r => r.AfterActionBarrier?.BarrierSourceStat == BarrierSourceStat.ResolvedDamage), "Shipped version-seven defaults migrate to the new action barrier output.");
        var clone = old.Clone(); clone.Reactions.First(r => r.AfterActionBarrier != null).AfterActionBarrier.BarrierCoefficientBp = 5000;
        Check(old.Reactions.First(r => r.AfterActionBarrier != null).AfterActionBarrier.BarrierCoefficientBp == 3000,
            "Reaction output recipes are isolated across clones.");
    }
}
