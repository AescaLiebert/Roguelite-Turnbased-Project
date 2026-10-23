using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;
using FightingAllstar.Core.Studio;

internal static partial class BattlePlaybackChecks
{
    private static BattleState SpreadFixture(TeamSide side = TeamSide.Player, bool additional = true)
    {
        var state = ElementFixture(side: side);
        foreach (var fighter in state.Player.Fighters.Concat(state.Opponent.Fighters))
            fighter.Definition.BaseStats = new StatBlock { Attack = 100, MaxHealth = 100000, CritDamageBp = 15000 };
        if (additional)
            state.Team(side).Fighters[0].Definition.Passive = new PassiveDefinition { Id = "spread.additional",
                Reactions = new List<PassiveReactionDefinition> { new PassiveReactionDefinition {
                    Id = "spread.additional.final", Trigger = PassiveEventKind.DamageResolved,
                    DamageTiming = PassiveDamageTiming.EachHit, ActorRelation = PassiveRelation.Self,
                    TargetRelation = PassiveRelation.Enemies, CardOriginOnly = true,
                    LimitScope = PassiveLimitScope.RootActionTarget,
                    Commands = new List<PassiveCommandDefinition> { new PassiveCommandDefinition {
                        Kind = PassiveCommandKind.ExecuteEffect, Effect = new CardEffectOperationDefinition {
                            Id = "spread.additional.packet", Kind = CardEffectOperationKind.Damage,
                            Window = CardEffectWindow.AfterAction, Target = EffectTargetScope.TriggerTarget,
                            Damage = new DamageEffectRecipe { Family = DamageFamily.Additional, Scaling = StatScaling.Fixed,
                                FixedAmount = 120, CannotCrit = true, CannotBlock = true } } } } } } };
        return state;
    }

    private static EffectDefinition SpreadAttack(SpreadTiming timing, int hits = 3) => new EffectDefinition {
        Kind = EffectKind.Damage, Scaling = StatScaling.Fixed, Magnitude = 600,
        Target = EffectTargetScope.SelectedEnemy, Attack = new DamageAttackDefinition { HitCount = hits, Reaction = HitReaction.KnockUp },
        Spread = new SpreadDefinition { Timing = timing, RatioBp = 5000 } };

    private static void SpreadAndFinalImpactChecks()
    {
        var start = _assertions;
        foreach (var side in new[] { TeamSide.Player, TeamSide.Opponent })
        foreach (var hits in new[] { 1, 3, 7, 10 })
        foreach (var timing in new[] { SpreadTiming.Normal, SpreadTiming.Final })
        {
            var before = SpreadFixture(side);
            var origin = before.OtherTeam(side).Fighters[1];
            var next = PlayKind(before, CardCategory.Attack, EffectTargetScope.SelectedEnemy, SpreadAttack(timing, hits), origin.Id);
            var events = next.Events.Skip(before.Events.Count).ToList();
            var splash = events.Where(e => e.DamageOrigin == ElementalDamageOrigin.Spread).ToList();
            var extra = events.Where(e => e.Message == "Passive additional damage.").ToList();
            Check(extra.Count == 1 && extra[0].Amount == 120, "Legacy EachHit additional must resolve once at final contact.");
            Check(splash.Count == (timing == SpreadTiming.Final ? 2 : hits * 2), "Spread packet count or neighbors incorrect.");
            Check(splash.All(e => e.TargetId != origin.Id && e.ImpactOriginId == origin.Id && e.DamageFamily == DamageFamily.Spread), "Spread origin/provenance incorrect.");
            if (timing == SpreadTiming.Final)
                Check(splash.All(e => e.Amount == 360 && e.SpreadBasisAmount == 720), "Final Spread must include direct 600 + additional 120 once.");
            else Check(splash.GroupBy(e => e.TargetId).All(g => g.Sum(e => e.Amount) <= 300), "Normal Spread included additional damage.");
            var last = events.Last(e => e.Kind == BattleEventKind.HitStarted);
            Check(extra[0].ImpactBatchId == last.Id && extra[0].HitIndex == hits, "Additional damage lacks final contact identity.");
            Check(splash.Where(e => e.HitIndex == hits).All(e => e.Reaction == HitReaction.KnockUp), "Final splash must share the authored strong reaction.");
            Check(splash.Where(e => e.HitIndex < hits).All(e => e.Reaction == HitReaction.Hit), "Interim splash must use light recoil.");
            var timeline = PresentationTimeline.Build(events);
            Check(timeline.Entries.Where(row => row.Fact.ImpactBatchId == last.Id).Select(row => row.Time).Distinct().Count() == 1,
                "Final direct/additional/splash feedback must share one timestamp.");
            Check(events.Where(e => e.ImpactBatchId == last.Id && e.Kind != BattleEventKind.HitStarted).All(ImpactPresentationRules.IsImpactMember),
                "A barrier split the simultaneous final impact.");
            var projection = BattleProjectionBuilder.Build(next, side, "spread-test");
            Check(splash.All(e => projection.Events.Any(v => v.EventId == e.Id && v.ImpactBatchId == e.ImpactBatchId && v.ImpactOriginId == origin.Id)),
                "Projection lost Spread contact identity.");
            var restored = SnapshotJson.Deserialize<BattleState>(SnapshotJson.Serialize(next));
            Check(restored.Events.Count(e => e.DamageOrigin == ElementalDamageOrigin.Spread) == splash.Count, "Spread snapshot roundtrip failed.");
            var display = before.Clone();
            foreach (var fact in events) BattlePlaybackState.Apply(display, fact);
            Check(next.OtherTeam(side).Fighters.All(f => display.OtherTeam(side).FindFighter(f.Id).Health == f.Health), "Playback/skip HP diverged.");
        }
        foreach (var shield in new[] { false, true })
        {
            var state = SpreadFixture();
            if (shield) state.Opponent.Fighters[1].Shield = 10000; else state.Opponent.Fighters[1].Health = 1;
            var next = PlayKind(state, CardCategory.Attack, EffectTargetScope.SelectedEnemy, SpreadAttack(SpreadTiming.Final), state.Opponent.Fighters[1].Id);
            Check(next.Events.Skip(state.Events.Count).Count(e => e.DamageOrigin == ElementalDamageOrigin.Spread && e.Amount == 360) == 2,
                "Shields or an origin defeated early must not erase the final explosion.");
        }
        foreach (var reverse in new[] { false, true })
        {
            var state = SpreadFixture(additional: false); if (reverse) state.Opponent.Fighters.Reverse();
            var effect = SpreadAttack(SpreadTiming.Final); effect.Target = EffectTargetScope.AllEnemies;
            var next = PlayKind(state, CardCategory.Attack, EffectTargetScope.AllEnemies, effect);
            var splash = next.Events.Skip(state.Events.Count).Where(e => e.DamageOrigin == ElementalDamageOrigin.Spread).ToList();
            Check(splash.Count == 3 && splash.All(e => e.Amount == 300), "AOE overlap must choose the strongest contribution independently of enumeration.");
        }
        var stance = SpreadFixture(); var protectedNeighbor = stance.Opponent.Fighters[0];
        StatusSystem.Apply(protectedNeighbor, protectedNeighbor.Id, protectedNeighbor.Side, new StatusRecipeDefinition {
            Id = "spread.stance", Behavior = StatusBehavior.Stance, DefaultDuration = 2 }, "spread.stance", "fixture", 1);
        var stanceNext = PlayKind(stance, CardCategory.Attack, EffectTargetScope.SelectedEnemy, SpreadAttack(SpreadTiming.Final), stance.Opponent.Fighters[1].Id);
        var resisted = stanceNext.Events.Skip(stance.Events.Count).Where(e => e.DamageOrigin == ElementalDamageOrigin.Spread).ToList();
        Check(resisted.Single(e => e.TargetId == protectedNeighbor.Id).Reaction == HitReaction.None &&
            resisted.Single(e => e.TargetId != protectedNeighbor.Id).Reaction == HitReaction.KnockUp, "Spread recipients must resist reactions independently.");
        var gap = SpreadFixture(additional: false); gap.Opponent.Fighters[1].IsAlive = false;
        var gapNext = PlayKind(gap, CardCategory.Attack, EffectTargetScope.SelectedEnemy, SpreadAttack(SpreadTiming.Final), gap.Opponent.Fighters[0].Id);
        Check(!gapNext.Events.Skip(gap.Events.Count).Any(e => e.DamageOrigin == ElementalDamageOrigin.Spread), "Empty slots must not compress adjacency.");
        var reduced = DamageResolver.Resolve(new DamagePacket { BaseAmount = 100, Policy = new DamagePolicy { Family = DamageFamily.Spread,
            OutgoingIncreaseBp = 90000, IncomingIncreaseBp = 90000, IncomingDecreaseBp = 2000, DamageReductionBp = 5000, FinalReductionBp = 5000 } },
            new StatBlock { Attack = 99999, PierceBp = 99999 }, new StatBlock { Defense = 99999, ResistanceBp = 99999 }, 1000, 5, 0, 0);
        Check(reduced.FormulaDamage == 20 && reduced.ShieldLost == 5 && reduced.HealthLost == 15 && !reduced.WasCritical,
            "Copied damage must apply recipient reductions/shields without rerunning offense or defense.");
        FinalElementalTimingChecks(); FinalSequenceAdditionalChecks(); SpreadBoundaryChecks();
        Console.WriteLine("PASS: " + (_assertions - start) + " Spread/final-impact accounting, timing, projection and replay assertions.");
    }

    private static void FinalElementalTimingChecks()
    {
        foreach (var pair in new[] {
            (ElementId.Electro, ElementId.Pyro, ElementalReactionId.Overload),
            (ElementId.Cryo, ElementId.Electro, ElementalReactionId.Superconduct),
            (ElementId.Hydro, ElementId.Electro, ElementalReactionId.ElectroCharged),
            (ElementId.Dendro, ElementId.Pyro, ElementalReactionId.Burning),
            (ElementId.None, ElementId.None, ElementalReactionId.Shatter) })
        {
            var state = SpreadFixture(); var target = state.Opponent.Fighters[1];
            if (pair.Item3 == ElementalReactionId.Shatter)
                StatusSystem.Apply(target, state.Player.Fighters[0].Id, TeamSide.Player,
                    GenshinStatusRecipes.CreateOutputs().Find(s => s.Id == StatusSystem.FreezeRecipeId), "frozen", "fixture", 1);
            else ElementAura(target, pair.Item1, "reaction-aura");
            var effect = SpreadAttack(SpreadTiming.Final); effect.DamageElement = pair.Item2;
            var next = PlayKind(state, CardCategory.Attack, EffectTargetScope.SelectedEnemy, effect, target.Id);
            var facts = next.Events.Skip(state.Events.Count).ToList(); var last = facts.Last(e => e.Kind == BattleEventKind.HitStarted);
            var reaction = facts.Single(e => e.Kind == BattleEventKind.ElementalReactionTriggered && e.TargetId == target.Id && e.ElementalReaction == pair.Item3);
            var afterDamage = facts.First(e => e.Kind == BattleEventKind.ActionTiming && e.Timing == CardEffectTiming.AfterDamage);
            Check(reaction.Id > last.Id && reaction.Id < afterDamage.Id && reaction.ImpactBatchId == last.Id && reaction.HitIndex == 3,
                pair.Item3 + " must resolve in final impact before After Damage.");
            Check(facts.Where(e => e.DamageOrigin == ElementalDamageOrigin.Spread).All(e => e.Amount == 360), pair.Item3 + " contaminated the sealed Spread basis.");
            Check(PresentationTimeline.Build(facts).Entries.Where(e => e.Fact.ImpactBatchId == last.Id).Select(e => e.Time).Distinct().Count() == 1,
                pair.Item3 + " was visually staggered from final damage.");
        }
    }

    private static void FinalSequenceAdditionalChecks()
    {
        var state = SpreadFixture(additional: false); var effect = SpreadAttack(SpreadTiming.Final);
        effect.Sequence.Add(new CardEffectStep { Timing = CardEffectTiming.AfterAction, Effect = new EffectOperationDefinition {
            Id = "final.sequence", Kind = EffectKind.Damage, Target = EffectTargetScope.SelectedEnemy,
            DamageRecipe = new DamageEffectRecipe { Family = DamageFamily.Additional, Scaling = StatScaling.Fixed,
                FixedAmount = 120, CannotCrit = true, CannotBlock = true } } });
        var next = PlayKind(state, CardCategory.Attack, EffectTargetScope.SelectedEnemy, effect, state.Opponent.Fighters[1].Id);
        var facts = next.Events.Skip(state.Events.Count).ToList(); var last = facts.Last(e => e.Kind == BattleEventKind.HitStarted);
        Check(facts.Count(e => e.Message == "Skill follow-up damage.") == 1 && facts.Where(e => e.DamageOrigin == ElementalDamageOrigin.Spread).All(e => e.Amount == 360),
            "AfterAction sequence additional must enter final impact once.");
        Check(facts.Single(e => e.Message == "Skill follow-up damage.").ImpactBatchId == last.Id, "Sequence additional lacks final impact identity.");
        var view = BattleProjectionBuilder.Build(state, TeamSide.Player, "forecast"); view.OwnTeam.ElementalReactionsEnabled = false;
        var forecast = ElementalForecast.Build(view, state.ElementalRules, new[] { new ElementalForecastAction { TargetId = state.Opponent.Fighters[1].Id, Effect = effect } });
        Check(forecast.SpreadLines.Count == 1 && forecast.SpreadLines[0].TargetIds.Count == 2, "Spread preview must work without elemental eligibility.");
        var cloned = effect.Clone(); cloned.Spread.RatioBp = 100;
        Check(effect.Spread.RatioBp == 5000 && SkillEffectValidator.Validate(state.Player.Fighters[0].Definition).Count == 0, "Spread validation/clone isolation failed.");
    }

    private static void SpreadBoundaryChecks()
    {
        var normal = SpreadFixture(); var normalEffect = SpreadAttack(SpreadTiming.Normal);
        normalEffect.Spread.IncludeAdditionalDamage = true;
        var normalNext = PlayKind(normal, CardCategory.Attack, EffectTargetScope.SelectedEnemy, normalEffect, normal.Opponent.Fighters[1].Id);
        Check(normalNext.Events.Skip(normal.Events.Count).Where(e => e.DamageOrigin == ElementalDamageOrigin.Spread).GroupBy(e => e.TargetId)
            .All(group => group.Count() == 4 && group.Sum(e => e.Amount) == 360), "Normal's explicit additional option must deliver its additional packet once.");
        foreach (var evade in new[] { false, true })
        {
            var state = SpreadFixture(); var effect = SpreadAttack(SpreadTiming.Final);
            if (evade) StatusSystem.Apply(state.Opponent.Fighters[1], "fixture", TeamSide.Opponent,
                new StatusRecipeDefinition { Id = "spread.evade", EvadeAttacks = true, DefaultDuration = 2 }, "evade", "fixture", 1);
            else effect.Magnitude = 0;
            var next = PlayKind(state, CardCategory.Attack, EffectTargetScope.SelectedEnemy, effect, state.Opponent.Fighters[1].Id);
            Check(!next.Events.Skip(state.Events.Count).Any(e => e.DamageOrigin == ElementalDamageOrigin.Spread), "Evaded/zero-damage contacts cannot spread.");
        }
        var frozen = SpreadFixture(); var neighbor = frozen.Opponent.Fighters[0];
        StatusSystem.Apply(neighbor, frozen.Player.Fighters[0].Id, TeamSide.Player,
            GenshinStatusRecipes.CreateOutputs().Find(s => s.Id == StatusSystem.FreezeRecipeId), "neighbor-shell", "fixture", 1);
        var frozenNext = PlayKind(frozen, CardCategory.Attack, EffectTargetScope.SelectedEnemy, SpreadAttack(SpreadTiming.Final), frozen.Opponent.Fighters[1].Id);
        var frozenFacts = frozenNext.Events.Skip(frozen.Events.Count).ToList();
        Check(frozenFacts.Count(e => e.Kind == BattleEventKind.DamageApplied && e.ElementalReaction == ElementalReactionId.Shatter && e.TargetId == neighbor.Id) == 1,
            "Spread must break a neighbor's existing shell once without reopening its damage total.");
        Check(frozenFacts.Where(e => e.DamageOrigin == ElementalDamageOrigin.Spread).All(e => e.Amount == 360), "Child Shatter fed back into Spread.");

        var delayed = SpreadFixture(additional: false); var delayedEffect = SpreadAttack(SpreadTiming.Final);
        delayedEffect.Sequence.Add(new CardEffectStep { Timing = CardEffectTiming.AfterAction, Effect = new EffectOperationDefinition {
            Id = "delayed.extra", Kind = EffectKind.Damage, Target = EffectTargetScope.SelectedEnemy,
            DamageRecipe = new DamageEffectRecipe { Family = DamageFamily.Additional, Scaling = StatScaling.Fixed, FixedAmount = 120,
                AfterActionFollowUp = true, CannotCrit = true, CannotBlock = true } } });
        var delayedNext = PlayKind(delayed, CardCategory.Attack, EffectTargetScope.SelectedEnemy, delayedEffect, delayed.Opponent.Fighters[1].Id);
        var delayedFacts = delayedNext.Events.Skip(delayed.Events.Count).ToList();
        Check(delayedFacts.Where(e => e.DamageOrigin == ElementalDamageOrigin.Spread).All(e => e.Amount == 300) &&
            delayedFacts.Single(e => e.Message == "Skill follow-up damage.").ImpactBatchId == 0, "Explicit delayed damage must remain outside the sealed final impact.");

        var counterState = SpreadFixture(additional: false); var defender = counterState.Opponent.Fighters[1];
        StatusSystem.Apply(defender, defender.Id, defender.Side, new StatusRecipeDefinition { Id = "spread.counter", DefaultDuration = 2,
            Behavior = StatusBehavior.Stance, CounterEnabled = true, CounterCategory = CardCategory.Attack,
            CounterTarget = EffectTargetScope.AllEnemies, CounterEffect = new CounterEffectDefinition { Kind = EffectKind.Damage,
                Target = EffectTargetScope.AllEnemies, Scaling = StatScaling.Fixed, Magnitude = 600,
                Attack = new DamageAttackDefinition { HitCount = 3, Reaction = HitReaction.KnockUp },
                Spread = new SpreadDefinition { Timing = SpreadTiming.Final, RatioBp = 5000 } } }, "counter", "fixture", 1);
        var counterNext = PlayKind(counterState, CardCategory.Attack, EffectTargetScope.SelectedEnemy, new EffectDefinition {
            Scaling = StatScaling.Fixed, Magnitude = 1 }, defender.Id);
        Check(counterNext.Events.Skip(counterState.Events.Count).Count(e => e.DamageOrigin == ElementalDamageOrigin.Spread && e.SourceId == defender.Id && e.Amount == 300) == 3,
            "Counter attacks must use the same final Spread resolver and overlap rule.");

        var physical = DamageResolver.Resolve(new DamagePacket { BaseAmount = 100, Policy = new DamagePolicy {
            Family = DamageFamily.Spread, PhysicalReceivedIncreaseBp = 4000 } }, new StatBlock(), new StatBlock(), 1000, 0, -1, -1);
        Check(physical.CalculatedDamage == 100, "Copied damage must not gain a second physical vulnerability multiplier.");

        var defensive = SpreadFixture(additional: false); var victim = defensive.Opponent.Fighters[1];
        victim.Definition.Passive = new PassiveDefinition { Id = "defensive.extra", Reactions = new List<PassiveReactionDefinition> {
            new PassiveReactionDefinition { Id = "defensive.hit", Trigger = PassiveEventKind.DamageResolved, CardOriginOnly = true,
                ActorRelation = PassiveRelation.Enemies, TargetRelation = PassiveRelation.Self,
                Commands = new List<PassiveCommandDefinition> { new PassiveCommandDefinition { Kind = PassiveCommandKind.ExecuteEffect,
                    Effect = new CardEffectOperationDefinition { Id = "defensive.packet", Kind = CardEffectOperationKind.Damage,
                        Window = CardEffectWindow.AfterDamage, Target = EffectTargetScope.TriggerActor,
                        Damage = new DamageEffectRecipe { Family = DamageFamily.Additional, Scaling = StatScaling.Fixed,
                            FixedAmount = 120, CannotCrit = true, CannotBlock = true } } } } } } };
        victim.Definition.Passive.Reactions.Add(new PassiveReactionDefinition { Id = "defensive.kill.credit", Trigger = PassiveEventKind.FighterDefeated,
            ActorRelation = PassiveRelation.Self, TargetRelation = PassiveRelation.Enemies,
            Commands = new List<PassiveCommandDefinition> { new PassiveCommandDefinition { Kind = PassiveCommandKind.IncrementCounter,
                CounterKey = "defensive-kills", Amount = 1 } } });
        defensive.Player.Fighters[0].Health = 1;
        var defensiveNext = PlayKind(defensive, CardCategory.Attack, EffectTargetScope.SelectedEnemy, SpreadAttack(SpreadTiming.Final), victim.Id);
        var defensiveSplash = defensiveNext.Events.Skip(defensive.Events.Count).Where(e => e.DamageOrigin == ElementalDamageOrigin.Spread).ToList();
        Check(defensiveSplash.Count == 2 && defensiveSplash.All(e => e.Amount == 300 && defensiveNext.Opponent.FindFighter(e.TargetId) != null),
            "Defensive additional damage must not enter the attacker's Spread total or splash their allies.");
        Check(defensiveNext.Opponent.FindFighter(victim.Id).PassiveCounters.Any(c => c.Key == "defensive-kills" && c.Value == 1),
            "Deferring defensive additional damage must preserve the actual killer's defeat credit.");

        var support = SpreadFixture(additional: false);
        var originalTargets = support.Opponent.LivingActive().Select(f => f.Id).ToList();
        foreach (var target in support.Opponent.LivingActive()) target.Health = 1;
        support.Player.Fighters[0].Definition.Passive = new PassiveDefinition { Id = "utility.damage", Reactions = new List<PassiveReactionDefinition> {
            new PassiveReactionDefinition { Id = "utility.before", ExecutionVersion = 1, Trigger = PassiveEventKind.BeforeAction, ActorRelation = PassiveRelation.Self,
                Commands = new List<PassiveCommandDefinition> { new PassiveCommandDefinition { Kind = PassiveCommandKind.ExecuteEffect,
                    Effect = new CardEffectOperationDefinition { Id = "utility.packet", Kind = CardEffectOperationKind.Damage,
                        Window = CardEffectWindow.BeforeAction, Target = EffectTargetScope.AllEnemies,
                        Damage = new DamageEffectRecipe { Family = DamageFamily.Additional, Scaling = StatScaling.Fixed,
                            FixedAmount = 120, CannotCrit = true, CannotBlock = true } } } } } } };
        var supportNext = PlayKind(support, CardCategory.Buff, EffectTargetScope.Self, new EffectDefinition { Kind = EffectKind.None, Target = EffectTargetScope.Self });
        Check(originalTargets.All(id => !supportNext.Opponent.FindFighter(id).IsAlive), "Utility cards must not strand passive-damage defeats in an unclosed impact scope.");
    }
}
