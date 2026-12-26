using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;

internal static partial class BattlePlaybackChecks
{
    private static void ReactionBonus(FighterState source, ElementalReactionId reaction, int amount) =>
        StatusSystem.Apply(source, source.Id, source.Side,
            new StatusRecipeDefinition
            {
                Id = "fixture.reaction-bonus." + reaction,
                Polarity = StatusPolarity.Buff,
                DefaultDuration = 10,
                Modifiers = new List<StatModifierDefinition>
                {
                    new StatModifierDefinition
                    {
                        Target = ModifierTarget.ElementalReactionDamageDealt,
                        Reaction = reaction,
                        Operation = ModifierOperation.PercentagePoints,
                        Amount = amount
                    }
                }
            }, "reaction-bonus:" + reaction, "fixture", 1);

    private static void TransformativeRuleSetChecks()
    {
        var start = _assertions;
        var defaults = ElementalRuleSet.CreateDefault();
        Check(ElementalContentValidator.Validate(defaults, StandardEffectDatabase.CreateStatusRecipes()).Count == 0,
            "Default v14 ElementalRuleSet must validate with zero errors.");
        Check(defaults.ContentVersion == ElementalRuleSet.CurrentContentVersion,
            "Default ruleset must use current content version.");

        // 1. BypassResistance ignores positive elemental RES while preserving negative RES shred.
        foreach (var (existing, incoming, outputElement, coeffBp) in new[]
        {
            (ElementId.Pyro, ElementId.Electro, ElementId.Pyro, ElementalRuleSet.OverloadCoefficientBp),
            (ElementId.Cryo, ElementId.Electro, ElementId.Cryo, ElementalRuleSet.SuperconductCoefficientBp),
            (ElementId.Pyro, ElementId.Anemo, ElementId.Pyro, ElementalRuleSet.SwirlCoefficientBp)
        })
        {
            foreach (var resBp in new[] { 3000, -3000 })
            {
                var state = ElementFixture();
                var source = state.Player.Fighters[0];
                source.Level = 10;
                var target = incoming == ElementId.Anemo ? state.Opponent.Fighters[1] : state.Opponent.Fighters[0];
                target.Stats.ElementalModifiers.Add(new ElementalModifierDefinition { Element = outputElement, ResistanceBp = resBp });
                state.Opponent.Fighters[0].ElementStatuses.Apply(existing, "setup", "res-check:" + existing + ":" + incoming);
                var next = PlayKind(state, CardCategory.Attack, EffectTargetScope.SelectedEnemy, ElementAttack(incoming));
                var hit = next.Events.Skip(state.Events.Count)
                    .Single(e => e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.Reaction && e.TargetId == target.Id);
                var expectedFactor = resBp > 0 ? 10000L : 10000L - resBp;
                var expected = (int)(10L * 100 * coeffBp * expectedFactor / 100000000L);
                Check(hit.Amount == expected,
                    $"{incoming} on {existing} with RES={resBp}: expected {expected}, got {hit.Amount}.");
            }
        }

        // Electro-Charged tick RES shred & reaction bonus.
        foreach (var resBp in new[] { 3000, -3000 })
        {
            var state = ElementFixture();
            state.Player.Fighters[0].Level = 10;
            ReactionBonus(state.Player.Fighters[0], ElementalReactionId.ElectroCharged, 5000);
            state.Opponent.Fighters[0].Stats.ElementalModifiers.Add(new ElementalModifierDefinition { Element = ElementId.Electro, ResistanceBp = resBp });
            state.Opponent.Fighters[0].ElementStatuses.Apply(ElementId.Hydro, "setup", "ec-res:" + resBp);
            var applied = PlayKind(state, CardCategory.Attack, EffectTargetScope.SelectedEnemy, ElementAttack(ElementId.Electro));
            Check(BattleEngine.TryResolvePlan(applied, new PlanDraft(applied).BuildPlan("ec-tick:" + resBp), out var ticked, out var err), err);
            var tick = ticked.Events.Skip(applied.Events.Count).Single(e => e.Kind == BattleEventKind.DamageApplied && e.StatusRecipeId == "status.reaction.charged");
            var expectedFactor = resBp > 0 ? 10000L : 10000L - resBp;
            var expected = (int)(10L * 100 * ElementalRuleSet.ElectroChargedCoefficientBp * 15000L * expectedFactor / 1000000000000L);
            Check(tick.Amount == expected, $"Electro-Charged tick RES={resBp}: expected {expected}, got {tick.Amount}.");
        }

        // Burning tick RES shred & reaction bonus.
        {
            var state = ElementFixture();
            state.Player.Fighters[0].Level = 10;
            ReactionBonus(state.Player.Fighters[0], ElementalReactionId.Burning, 5000);
            state.Opponent.Fighters[0].Stats.ElementalModifiers.Add(new ElementalModifierDefinition { Element = ElementId.Pyro, ResistanceBp = -3000 });
            state.Opponent.Fighters[0].ElementStatuses.Apply(ElementId.Dendro, "setup", "burn-res");
            var applied = PlayKind(state, CardCategory.Attack, EffectTargetScope.SelectedEnemy, ElementAttack(ElementId.Pyro));
            Check(BattleEngine.TryResolvePlan(applied, new PlanDraft(applied).BuildPlan("burn-tick"), out var ticked, out var err), err);
            var tick = ticked.Events.Skip(applied.Events.Count).Single(e => e.Kind == BattleEventKind.DamageApplied && e.StatusRecipeId == "status.reaction.burning");
            var expected = (int)(10L * 100 * ElementalRuleSet.BurningCoefficientBp * 15000L * 13000L / 1000000000000L);
            Check(tick.Amount == expected, $"Burning tick with bonus and shred: expected {expected}, got {tick.Amount}.");
        }

        // 2. ElementalReactionDamageDealt wired into Overload, Superconduct, Shatter, Swirl, and Swirl child Melt.
        foreach (var (reactionId, existing, incoming, coeffBp) in new[]
        {
            (ElementalReactionId.Overload, ElementId.Pyro, ElementId.Electro, ElementalRuleSet.OverloadCoefficientBp),
            (ElementalReactionId.Superconduct, ElementId.Cryo, ElementId.Electro, ElementalRuleSet.SuperconductCoefficientBp),
            (ElementalReactionId.Swirl, ElementId.Pyro, ElementId.Anemo, ElementalRuleSet.SwirlCoefficientBp)
        })
        {
            var state = ElementFixture();
            var source = state.Player.Fighters[0];
            source.Level = 10;
            ReactionBonus(source, reactionId, 5000);
            state.Opponent.Fighters[0].ElementStatuses.Apply(existing, "setup", "bonus:" + reactionId);
            var next = PlayKind(state, CardCategory.Attack, EffectTargetScope.SelectedEnemy, ElementAttack(incoming));
            var targetId = reactionId == ElementalReactionId.Swirl ? state.Opponent.Fighters[1].Id : state.Opponent.Fighters[0].Id;
            var hit = next.Events.Skip(state.Events.Count)
                .Single(e => e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.Reaction && e.TargetId == targetId);
            var expected = (int)(10L * 100 * coeffBp * 15000L / 100000000L);
            Check(hit.Amount == expected, $"{reactionId} with +50% reaction bonus: expected {expected}, got {hit.Amount}.");
        }

        // Swirl ignores SourceAttack, uses LevelDamage + DOT bonus + child Melt reaction bonus.
        foreach (var atk in new[] { 10, 9999 })
        {
            var state = ElementFixture();
            var source = state.Player.Fighters[0];
            source.Level = 10;
            source.Stats.Attack = atk;
            DotBonus(source, 5000);
            ReactionBonus(source, ElementalReactionId.Swirl, 2000);
            ReactionBonus(source, ElementalReactionId.Melt, 3000);
            state.Opponent.Fighters[0].ElementStatuses.Apply(ElementId.Pyro, "setup", "swirl-src");
            state.Opponent.Fighters[1].ElementStatuses.Apply(ElementId.Cryo, "setup", "swirl-child");
            var next = PlayKind(state, CardCategory.Attack, EffectTargetScope.SelectedEnemy, ElementAttack(ElementId.Anemo));
            var hit = next.Events.Skip(state.Events.Count)
                .Single(e => e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.Reaction && e.TargetId == state.Opponent.Fighters[1].Id);
            // Base=1000, SwirlCoeff=1.0*1.2=1.2, DotBridge=1.5, Melt amp=2.0*(1+0.5+0.3)=3.6
            var expected = (int)(1000L * 12000L * 15000L * 36000L / 1000000000000L);
            Check(hit.Amount == expected, $"Swirl->Melt ATK={atk}: expected {expected}, got {hit.Amount}.");
        }

        // 3. Centralized ElementalRuleSet overrides drive all transformative reactions (no hardcoded overwrites).
        {
            var custom = ElementalRuleSet.CreateDefault();
            custom.FindReaction(ElementalReactionId.Shatter).AttackCoefficientBp = 60000;
            var ov = custom.Reactions.FindAll(r => r.Id == ElementalReactionId.Overload);
            foreach (var r in ov) r.ShieldEfficiencyBp = 5000;
            var sc = custom.Reactions.FindAll(r => r.Id == ElementalReactionId.Superconduct);
            foreach (var r in sc) { r.StatusDuration = 4; r.NonElementalDamageTakenBp = 6000; }
            var ec = custom.Reactions.FindAll(r => r.Id == ElementalReactionId.ElectroCharged);
            foreach (var r in ec) { r.AttackCoefficientBp = 35000; r.StatusDuration = 3; }
            var br = custom.Reactions.FindAll(r => r.Id == ElementalReactionId.Burning);
            foreach (var r in br) { r.AttackCoefficientBp = 40000; r.StatusDuration = 3; r.MaxStacks = 2; }
            Check(ElementalContentValidator.Validate(custom, StandardEffectDatabase.CreateStatusRecipes()).Count == 0,
                "Customized ElementalRuleSet must validate.");

            // Custom Shatter + reaction bonus
            var shatterState = ElementFixture(custom);
            shatterState.Player.Fighters[0].Level = 10;
            ReactionBonus(shatterState.Player.Fighters[0], ElementalReactionId.Shatter, 2500);
            StatusSystem.Apply(shatterState.Opponent.Fighters[0], "setup", TeamSide.Player,
                GenshinStatusRecipes.CreateOutputs().Find(s => s.Id == StatusSystem.FreezeRecipeId), "frozen", "fixture", 1);
            var shatterNext = PlayKind(shatterState, CardCategory.Attack, EffectTargetScope.SelectedEnemy, ElementAttack(ElementId.None));
            var shatterHit = shatterNext.Events.Skip(shatterState.Events.Count)
                .Single(e => e.Kind == BattleEventKind.DamageApplied && e.ElementalReaction == ElementalReactionId.Shatter);
            Check(shatterHit.Amount == 7500, $"Custom Shatter (6.0x * 1.25): expected 7500, got {shatterHit.Amount}.");

            // Custom Overload ShieldEfficiencyBp = 50%
            var ovState = ElementFixture(custom);
            ovState.Player.Fighters[0].Level = 10;
            ovState.Opponent.Fighters[0].Shield = 20000;
            ovState.Opponent.Fighters[0].ElementStatuses.Apply(ElementId.Pyro, "setup", "ov-custom");
            var ovNext = PlayKind(ovState, CardCategory.Attack, EffectTargetScope.SelectedEnemy, ElementAttack(ElementId.Electro));
            var ovHit = ovNext.Events.Skip(ovState.Events.Count)
                .Single(e => e.Kind == BattleEventKind.DamageApplied && e.TargetId == ovState.Opponent.Fighters[0].Id && e.DamageOrigin == ElementalDamageOrigin.Reaction);
            Check(ovHit.Amount == 3000 && ovHit.ShieldLost == 6000,
                $"Custom Overload shield efficiency 50%: expected dmg=3000 shieldLost=6000, got dmg={ovHit.Amount} shieldLost={ovHit.ShieldLost}.");

            // Custom Superconduct duration=4 & physical taken=60%
            var scState = ElementFixture(custom);
            scState.Player.Fighters[0].Level = 10;
            scState.Opponent.Fighters[0].ElementStatuses.Apply(ElementId.Cryo, "setup", "sc-custom");
            var scNext = PlayKind(scState, CardCategory.Attack, EffectTargetScope.SelectedEnemy, ElementAttack(ElementId.Electro));
            var scStatus = scNext.Opponent.Fighters[0].ElementStatuses.ReactionStatuses.Single(s => s.Reaction == ElementalReactionId.Superconduct);
            Check(scStatus.RemainingDuration == 4 && scStatus.NonElementalDamageTakenBp == 6000,
                $"Custom Superconduct rule not applied: dur={scStatus.RemainingDuration} phys={scStatus.NonElementalDamageTakenBp}.");

            // Custom Electro-Charged coeff=3.5x & duration=3 including spread
            var ecState = ElementFixture(custom);
            ecState.Player.Fighters[0].Level = 10;
            ecState.Opponent.Fighters[0].ElementStatuses.Apply(ElementId.Hydro, "setup", "ec0");
            ecState.Opponent.Fighters[1].ElementStatuses.Apply(ElementId.Hydro, "setup", "ec1");
            var ecNext = PlayKind(ecState, CardCategory.Attack, EffectTargetScope.SelectedEnemy, ElementAttack(ElementId.Electro));
            foreach (var f in ecNext.Opponent.Fighters.Take(2))
            {
                var ecStatus = f.ElementStatuses.ReactionStatuses.Single(s => s.Reaction == ElementalReactionId.ElectroCharged);
                Check(ecStatus.RemainingDuration == 3 && ecStatus.DamageCoefficientBp == 35000,
                    $"Custom EC rule not applied to {f.Id}: dur={ecStatus.RemainingDuration} coeff={ecStatus.DamageCoefficientBp}.");
            }

            // Custom Burning coeff=4.0x, duration=3, maxStacks=2
            var burnState = ElementFixture(custom);
            burnState.Player.Fighters[0].Level = 10;
            burnState.Opponent.Fighters[0].ElementStatuses.Apply(ElementId.Dendro, "setup", "b0");
            var burnNext = PlayKind(burnState, CardCategory.Attack, EffectTargetScope.SelectedEnemy, ElementAttack(ElementId.Pyro));
            var bStatus = burnNext.Opponent.Fighters[0].ElementStatuses.ReactionStatuses.Single(s => s.Reaction == ElementalReactionId.Burning);
            Check(bStatus.RemainingDuration == 3 && bStatus.DamageCoefficientBp == 40000 && bStatus.FixedDamageSnapshot == 1000,
                $"Custom Burning rule not applied: dur={bStatus.RemainingDuration} coeff={bStatus.DamageCoefficientBp} base={bStatus.FixedDamageSnapshot}.");
            var brRule = custom.FindReaction(ElementalReactionId.Burning);
            Check(burnNext.Opponent.Fighters[0].ElementStatuses.ApplyReaction(ElementalReactionId.Burning, "s", "b2", 0, 1000, rule: brRule),
                "Second Burning stack should be allowed with MaxStacks=2.");
            Check(!burnNext.Opponent.Fighters[0].ElementStatuses.ApplyReaction(ElementalReactionId.Burning, "s", "b3", 0, 1000, rule: brRule),
                "Third Burning stack should be blocked with MaxStacks=2.");
        }

        // 4. v13 -> v14 migration normalizes Burning snapshots and backfills centralized fields.
        {
            var v13 = ElementFixture();
            v13.Player.Fighters[0].Level = 10;
            v13.ElementalRules.ContentVersion = ElementalRuleSet.PreviousBurningLevelContentVersion;
            v13.ElementalRules.ReactionDamageCap = 7777;
            v13.ElementalRules.ReactionDamagePerLevel = 120;
            foreach (var r in v13.ElementalRules.Reactions)
            {
                if (r.Id == ElementalReactionId.ElectroCharged || r.Id == ElementalReactionId.Burning) r.AttackCoefficientBp = 0;
                if (r.Id == ElementalReactionId.Overload) r.ShieldEfficiencyBp = 10000;
                if (r.Id == ElementalReactionId.Superconduct) { r.StatusDuration = 0; r.NonElementalDamageTakenBp = 0; }
                if (r.Id == ElementalReactionId.Burning) { r.StatusDuration = 0; r.MaxStacks = 1; }
            }
            v13.Opponent.Fighters[0].ElementStatuses.AddLegacyReaction(new ElementalReactionStatusInstance
            {
                InstanceId = "v13-burn", Reaction = ElementalReactionId.Burning,
                SourceFighterId = v13.Player.Fighters[0].Id, RemainingDuration = 2,
                FixedDamageSnapshot = 2500, DamageCoefficientBp = 10000, DamageElement = ElementId.Pyro
            });
            Check(BattleEngine.TryResolvePlan(v13, new PlanDraft(v13).BuildPlan("v13-migrate"), out var migrated, out var err), err);
            Check(migrated.ElementalRules.ContentVersion == ElementalRuleSet.CurrentContentVersion &&
                migrated.ElementalRules.ReactionDamageCap == 7777 &&
                migrated.ElementalRules.ReactionDamagePerLevel == 120 &&
                migrated.ElementalRules.FindReaction(ElementalReactionId.Overload).ShieldEfficiencyBp == ElementalRuleSet.OverloadShieldEfficiencyBp &&
                migrated.ElementalRules.FindReaction(ElementalReactionId.Superconduct).NonElementalDamageTakenBp == ElementalRuleSet.SuperconductPhysicalDamageTakenBp &&
                migrated.ElementalRules.FindReaction(ElementalReactionId.ElectroCharged).AttackCoefficientBp == ElementalRuleSet.ElectroChargedCoefficientBp &&
                migrated.ElementalRules.FindReaction(ElementalReactionId.Burning).AttackCoefficientBp == ElementalRuleSet.BurningCoefficientBp &&
                migrated.ElementalRules.FindReaction(ElementalReactionId.Burning).MaxStacks == ElementalRuleSet.DefaultBurningMaxStacks,
                "v13->v14 ruleset migration failed to backfill centralized defaults or preserve custom cap/level scale.");
            var migratedBurn = migrated.Opponent.Fighters[0].ElementStatuses.ReactionStatuses.Single(s => s.InstanceId == "v13-burn");
            Check(migratedBurn.FixedDamageSnapshot == 1200 && migratedBurn.DamageCoefficientBp == ElementalRuleSet.BurningCoefficientBp,
                $"v13->v14 Burning status migration expected base=1200 coeff=25000, got base={migratedBurn.FixedDamageSnapshot} coeff={migratedBurn.DamageCoefficientBp}.");
        }

        Console.WriteLine("PASS: " + (_assertions - start) + " transformative RuleSet, RES-shred, reaction-bonus and Swirl assertions.");
    }
}
