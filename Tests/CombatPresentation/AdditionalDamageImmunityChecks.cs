using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;

internal static partial class BattlePlaybackChecks
{
    private static StatusRecipeDefinition AdditionalImmunityRecipe(string id = "fixture.additional-immunity", StatusColor color = StatusColor.Normal) =>
        new StatusRecipeDefinition
        {
            Id = id,
            Polarity = StatusPolarity.Buff,
            Color = color,
            DefaultDuration = 5,
            AdditionalDamageImmunity = true
        };

    private static StatusRecipeDefinition DebuffImmunityRecipe(string id = "fixture.debuff-immunity") =>
        new StatusRecipeDefinition
        {
            Id = id,
            Polarity = StatusPolarity.Buff,
            DefaultDuration = 5,
            DebuffImmunity = true
        };

    private static void AdditionalDamageImmunityChecks()
    {
        var start = _assertions;

        // 1. Additional damage packets (skill follow-up, status packet, card direct) are nullified
        //    with WasDamageImmune = true and WasEndured = false (never "Patience").
        {
            var attacker = Fighter("adi-owner", 20000, 100);
            var defender = Fighter("adi-target", 50000, 10);
            attacker.Skills[1].Ranks[0].Effect = OwnershipAttack(100);
            var state = BattleEngine.Create("adi-followup", new[] { attacker }, null, new[] { defender }, null, 421);
            var target = state.Opponent.Fighters[0];
            StatusSystem.Apply(target, target.Id, target.Side, AdditionalImmunityRecipe(), "adi-1", "fixture", 1);
            StatusSystem.Apply(target, state.Player.Fighters[0].Id, TeamSide.Player,
                new StatusRecipeDefinition
                {
                    Id = "fixture.fracture",
                    Polarity = StatusPolarity.Debuff,
                    Behavior = StatusBehavior.Triggered,
                    DefaultDuration = 3,
                    PeriodicDamage = new PeriodicDamageDefinition
                    {
                        Family = DamageFamily.Additional,
                        Timing = StatusTickTiming.WhenTargetTakesDamage,
                        Scaling = StatusSnapshotScaling.Fixed,
                        FixedAmount = 500,
                        CoefficientBp = 10000
                    }
                }, "adi-fracture", "fixture", 2);

            var next = PlayOwned(state, TeamSide.Player, 2, 1);
            var events = next.Events.Skip(state.Events.Count).ToList();
            var bonus = events.Single(e => e.Kind == BattleEventKind.DamageApplied && e.EffectId == "bonus");
            Check(bonus.Amount == 0 && bonus.WasDamageImmune && !bonus.WasEndured,
                $"Skill Additional damage must be immuned without Patience; amount={bonus.Amount}, immune={bonus.WasDamageImmune}, endured={bonus.WasEndured}.");
            var fracture = events.Single(e => e.Kind == BattleEventKind.DamageApplied && e.StatusRecipeId == "fixture.fracture");
            Check(fracture.Amount == 0 && fracture.WasDamageImmune && !fracture.WasEndured,
                $"Status-packet Additional damage must be immuned without Patience; amount={fracture.Amount}, immune={fracture.WasDamageImmune}, endured={fracture.WasEndured}.");
            Check(events.Any(e => e.Kind == BattleEventKind.StatusImmuned && e.TargetId == target.Id),
                "Additional damage immunity must emit StatusImmuned feedback.");
        }

        // 2. Normal 0-damage hit on non-immune target still sets WasEndured = true, WasDamageImmune = false ("Patience").
        {
            var state = ElementFixture();
            var zeroHit = ElementAttack(ElementId.None);
            zeroHit.CoefficientBp = 0;
            var next = PlayKind(state, CardCategory.Attack, EffectTargetScope.SelectedEnemy, zeroHit);
            var hit = next.Events.Skip(state.Events.Count).Single(e => e.Kind == BattleEventKind.DamageApplied);
            Check(hit.Amount == 0 && hit.WasEndured && !hit.WasDamageImmune,
                "Legitimate zero-damage hit without immunity must retain WasEndured (Patience).");
        }

        // 3. Amplifying reactions (Melt, Vaporize, ReverseMelt, ReverseVaporize) are nullified on AdditionalDamageImmune owner.
        foreach (var (existing, incoming, reactionId) in new[]
        {
            (ElementId.Cryo, ElementId.Pyro, ElementalReactionId.Melt),
            (ElementId.Pyro, ElementId.Hydro, ElementalReactionId.Vaporize),
            (ElementId.Pyro, ElementId.Cryo, ElementalReactionId.ReverseMelt),
            (ElementId.Hydro, ElementId.Pyro, ElementalReactionId.ReverseVaporize)
        })
        foreach (var hits in new[] { 1, 3 })
        {
            var baselineState = ElementFixture();
            baselineState.Player.Fighters[0].Stats.Attack = 1000;
            DotBonus(baselineState.Player.Fighters[0], 5000);
            var baselineNext = PlayKind(baselineState, CardCategory.Attack, EffectTargetScope.SelectedEnemy, ElementAttack(incoming, hits));
            var unamplifiedTotal = baselineNext.Events.Skip(baselineState.Events.Count)
                .Where(e => e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.Card)
                .Sum(e => e.Amount);

            var ampState = ElementFixture();
            ampState.Player.Fighters[0].Stats.Attack = 1000;
            DotBonus(ampState.Player.Fighters[0], 5000);
            ampState.Opponent.Fighters[0].ElementStatuses.Apply(existing, "setup", "amp:" + reactionId);
            var ampNext = PlayKind(ampState, CardCategory.Attack, EffectTargetScope.SelectedEnemy, ElementAttack(incoming, hits));
            var amplifiedTotal = ampNext.Events.Skip(ampState.Events.Count)
                .Where(e => e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.Card)
                .Sum(e => e.Amount);
            Check(amplifiedTotal > unamplifiedTotal, $"Baseline {reactionId} must amplify damage: {amplifiedTotal} vs {unamplifiedTotal}.");

            var immuneState = ElementFixture();
            immuneState.Player.Fighters[0].Stats.Attack = 1000;
            DotBonus(immuneState.Player.Fighters[0], 5000);
            immuneState.Opponent.Fighters[0].ElementStatuses.Apply(existing, "setup", "amp-immune:" + reactionId);
            StatusSystem.Apply(immuneState.Opponent.Fighters[0], "immune", TeamSide.Opponent,
                AdditionalImmunityRecipe(), "adi-amp", "fixture", 1);
            var immuneNext = PlayKind(immuneState, CardCategory.Attack, EffectTargetScope.SelectedEnemy, ElementAttack(incoming, hits));
            var immuneEvents = immuneNext.Events.Skip(immuneState.Events.Count).ToList();
            var immuneTotal = immuneEvents
                .Where(e => e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.Card)
                .Sum(e => e.Amount);
            Check(immuneTotal == unamplifiedTotal,
                $"AdditionalDamageImmunity must nullify {reactionId} ({hits} hits): expected unamplified {unamplifiedTotal}, got {immuneTotal}.");
            var trig = immuneEvents.Single(e => e.Kind == BattleEventKind.ElementalReactionTriggered && e.ElementalReaction == reactionId);
            Check(trig.ReactionOutputBlocked && trig.Amount == 10000,
                $"Blocked {reactionId} must set ReactionOutputBlocked and neutral amplification.");
            Check(immuneEvents.Any(e => e.Kind == BattleEventKind.StatusImmuned && e.TargetId == immuneState.Opponent.Fighters[0].Id),
                $"Blocked {reactionId} must emit StatusImmuned.");
        }

        // 4. Transformative Overload: nullified on owner (direct) AND on adjacent immune neighbor (splash) without Patience.
        {
            var direct = ElementFixture();
            direct.Player.Fighters[0].Level = 10;
            direct.Opponent.Fighters[0].ElementStatuses.Apply(ElementId.Pyro, "setup", "ov-direct");
            StatusSystem.Apply(direct.Opponent.Fighters[0], "immune", TeamSide.Opponent, AdditionalImmunityRecipe(), "adi-ov", "fixture", 1);
            var directNext = PlayKind(direct, CardCategory.Attack, EffectTargetScope.SelectedEnemy, ElementAttack(ElementId.Electro));
            var directEvents = directNext.Events.Skip(direct.Events.Count).ToList();
            Check(!directEvents.Any(e => e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.Reaction),
                "Overload triggered on AdditionalDamageImmune owner must deal no reaction damage.");
            Check(directEvents.Any(e => e.Kind == BattleEventKind.ElementalReactionTriggered &&
                e.ElementalReaction == ElementalReactionId.Overload && e.ReactionOutputBlocked),
                "Overload on AdditionalDamageImmune owner must be marked ReactionOutputBlocked.");

            var splash = ElementFixture();
            splash.Player.Fighters[0].Level = 10;
            splash.Opponent.Fighters[0].ElementStatuses.Apply(ElementId.Pyro, "setup", "ov-splash");
            StatusSystem.Apply(splash.Opponent.Fighters[1], "immune", TeamSide.Opponent, AdditionalImmunityRecipe(), "adi-ov-adj", "fixture", 1);
            var splashNext = PlayKind(splash, CardCategory.Attack, EffectTargetScope.SelectedEnemy, ElementAttack(ElementId.Electro));
            var splashEvents = splashNext.Events.Skip(splash.Events.Count).ToList();
            var primaryOv = splashEvents.Single(e => e.Kind == BattleEventKind.DamageApplied &&
                e.DamageOrigin == ElementalDamageOrigin.Reaction && e.TargetId == splash.Opponent.Fighters[0].Id);
            var immuneAdjOv = splashEvents.Single(e => e.Kind == BattleEventKind.DamageApplied &&
                e.DamageOrigin == ElementalDamageOrigin.Reaction && e.TargetId == splash.Opponent.Fighters[1].Id);
            Check(primaryOv.Amount > 0, "Non-immune Overload target must still take Overload damage.");
            Check(immuneAdjOv.Amount == 0 && immuneAdjOv.WasDamageImmune && !immuneAdjOv.WasEndured &&
                splashNext.Opponent.Fighters[1].Health == splash.Opponent.Fighters[1].Health,
                "Adjacent AdditionalDamageImmune ally must nullify Overload splash with WasDamageImmune=true and no Patience.");
        }

        // 5. Transformative Superconduct: nullified direct, nullified splash, and existing Superconduct +40% physical negated while immune.
        {
            var direct = ElementFixture();
            direct.Player.Fighters[0].Level = 10;
            direct.Opponent.Fighters[0].ElementStatuses.Apply(ElementId.Cryo, "setup", "sc-direct");
            StatusSystem.Apply(direct.Opponent.Fighters[0], "immune", TeamSide.Opponent, AdditionalImmunityRecipe(), "adi-sc", "fixture", 1);
            var directNext = PlayKind(direct, CardCategory.Attack, EffectTargetScope.SelectedEnemy, ElementAttack(ElementId.Electro));
            var directEvents = directNext.Events.Skip(direct.Events.Count).ToList();
            Check(!directEvents.Any(e => e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.Reaction) &&
                !directNext.Opponent.Fighters[0].ElementStatuses.HasReaction(ElementalReactionId.Superconduct),
                "Superconduct on AdditionalDamageImmune owner must deal no reaction damage and apply no Superconduct status.");

            var splash = ElementFixture();
            splash.Player.Fighters[0].Level = 10;
            splash.Opponent.Fighters[0].ElementStatuses.Apply(ElementId.Cryo, "setup", "sc-splash");
            StatusSystem.Apply(splash.Opponent.Fighters[1], "immune", TeamSide.Opponent, AdditionalImmunityRecipe(), "adi-sc-adj", "fixture", 1);
            var splashNext = PlayKind(splash, CardCategory.Attack, EffectTargetScope.SelectedEnemy, ElementAttack(ElementId.Electro));
            var splashEvents = splashNext.Events.Skip(splash.Events.Count).ToList();
            var adjSc = splashEvents.Single(e => e.Kind == BattleEventKind.DamageApplied &&
                e.DamageOrigin == ElementalDamageOrigin.Reaction && e.TargetId == splash.Opponent.Fighters[1].Id);
            Check(adjSc.Amount == 0 && adjSc.WasDamageImmune && !adjSc.WasEndured &&
                !splashNext.Opponent.Fighters[1].ElementStatuses.HasReaction(ElementalReactionId.Superconduct),
                "Adjacent AdditionalDamageImmune ally must nullify Superconduct damage and status without Patience.");

            // Existing Superconduct +40% physical vulnerability is ignored while AdditionalDamageImmunity is active.
            var existingSc = ElementFixture();
            var victim = existingSc.Opponent.Fighters[0];
            victim.ElementStatuses.ApplyReaction(ElementalReactionId.Superconduct, existingSc.Player.Fighters[0].Id, "sc-existing", 0, 0);
            var withoutAdi = StatusSystem.BuildDamagePolicy(existingSc.Player.Fighters[0], victim, DamageFamily.Normal);
            Check(withoutAdi.PhysicalReceivedIncreaseBp == ElementalRuleSet.SuperconductPhysicalDamageTakenBp,
                "Baseline Superconduct must add +40% physical damage taken.");
            StatusSystem.Apply(victim, victim.Id, victim.Side, AdditionalImmunityRecipe(), "adi-sc-exist", "fixture", 1);
            var withAdi = StatusSystem.BuildDamagePolicy(existingSc.Player.Fighters[0], victim, DamageFamily.Normal);
            Check(withAdi.PhysicalReceivedIncreaseBp == 0,
                "AdditionalDamageImmunity must nullify existing Superconduct physical damage amplification.");
        }

        // 6. Transformative Electro-Charged & Burning: blocked on apply AND existing ticks nullified without Patience.
        {
            var ecApply = ElementFixture();
            ecApply.Player.Fighters[0].Level = 10;
            ecApply.Opponent.Fighters[0].ElementStatuses.Apply(ElementId.Hydro, "setup", "ec-h0");
            ecApply.Opponent.Fighters[1].ElementStatuses.Apply(ElementId.Hydro, "setup", "ec-h1");
            StatusSystem.Apply(ecApply.Opponent.Fighters[0], "immune", TeamSide.Opponent, AdditionalImmunityRecipe(), "adi-ec", "fixture", 1);
            var ecApplyNext = PlayKind(ecApply, CardCategory.Attack, EffectTargetScope.SelectedEnemy, ElementAttack(ElementId.Electro));
            Check(!ecApplyNext.Opponent.Fighters[0].ElementStatuses.HasReaction(ElementalReactionId.ElectroCharged) &&
                !ecApplyNext.Opponent.Fighters[1].ElementStatuses.HasReaction(ElementalReactionId.ElectroCharged),
                "AdditionalDamageImmunity on target must block Electro-Charged application and spread.");

            // Existing Electro-Charged & Burning ticks are nullified after target gains AdditionalDamageImmunity.
            var tickState = ElementFixture();
            tickState.Player.Fighters[0].Level = 10;
            var victim = tickState.Opponent.Fighters[0];
            victim.ElementStatuses.ApplyReaction(ElementalReactionId.ElectroCharged, tickState.Player.Fighters[0].Id, "ec-tick", 0, 1000);
            victim.ElementStatuses.ApplyReaction(ElementalReactionId.Burning, tickState.Player.Fighters[0].Id, "burn-tick", 0, 1000);
            tickState.Opponent.Fighters[1].ElementStatuses.Apply(ElementId.Hydro, "setup", "ec-neighbor-hydro");
            StatusSystem.Apply(victim, victim.Id, victim.Side, AdditionalImmunityRecipe(), "adi-ticks", "fixture", 1);
            // Pass player turn then opponent turn so opponent turn-end ticks fire.
            Check(BattleEngine.TryResolvePlan(tickState, new PlanDraft(tickState).BuildPlan("adi-tick-p"), out var afterPlayer, out var err), err);
            var hpBeforeOppEnd = afterPlayer.Opponent.Fighters[0].Health;
            Check(BattleEngine.TryResolvePlan(afterPlayer, new PlanDraft(afterPlayer).BuildPlan("adi-tick-o"), out var afterOpp, out err), err);
            var tickEvents = afterOpp.Events.Skip(afterPlayer.Events.Count)
                .Where(e => e.Kind == BattleEventKind.DamageApplied &&
                    (e.StatusRecipeId == "status.reaction.charged" || e.StatusRecipeId == "status.reaction.burning")).ToList();
            Check(tickEvents.Count == 2 && tickEvents.All(e => e.Amount == 0 && e.WasDamageImmune && !e.WasEndured) &&
                afterOpp.Opponent.Fighters[0].Health == hpBeforeOppEnd &&
                !afterOpp.Opponent.Fighters[1].ElementStatuses.HasReaction(ElementalReactionId.ElectroCharged),
                "Existing Electro-Charged and Burning ticks must be nullified with WasDamageImmune=true, no Patience, and no spread.");
        }

        // 7. Transformative Swirl & Shatter: nullified on AdditionalDamageImmune owner without Patience.
        {
            var swirlDirect = ElementFixture();
            swirlDirect.Player.Fighters[0].Level = 10;
            swirlDirect.Opponent.Fighters[0].ElementStatuses.Apply(ElementId.Pyro, "setup", "sw-direct");
            StatusSystem.Apply(swirlDirect.Opponent.Fighters[0], "immune", TeamSide.Opponent, AdditionalImmunityRecipe(), "adi-sw", "fixture", 1);
            var swirlDirectNext = PlayKind(swirlDirect, CardCategory.Attack, EffectTargetScope.SelectedEnemy, ElementAttack(ElementId.Anemo));
            Check(!swirlDirectNext.Events.Skip(swirlDirect.Events.Count).Any(e => e.Kind == BattleEventKind.DamageApplied &&
                e.DamageOrigin == ElementalDamageOrigin.Reaction),
                "Swirl triggered on AdditionalDamageImmune owner must not splash reaction damage.");

            var swirlAdj = ElementFixture();
            swirlAdj.Player.Fighters[0].Level = 10;
            swirlAdj.Opponent.Fighters[0].ElementStatuses.Apply(ElementId.Pyro, "setup", "sw-src");
            swirlAdj.Opponent.Fighters[1].ElementStatuses.Apply(ElementId.Cryo, "setup", "sw-child");
            StatusSystem.Apply(swirlAdj.Opponent.Fighters[1], "immune", TeamSide.Opponent, AdditionalImmunityRecipe(), "adi-sw-adj", "fixture", 1);
            var swirlAdjNext = PlayKind(swirlAdj, CardCategory.Attack, EffectTargetScope.SelectedEnemy, ElementAttack(ElementId.Anemo));
            var adjSwirlHit = swirlAdjNext.Events.Skip(swirlAdj.Events.Count).Single(e =>
                e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.Reaction &&
                e.TargetId == swirlAdj.Opponent.Fighters[1].Id);
            Check(adjSwirlHit.Amount == 0 && adjSwirlHit.WasDamageImmune && !adjSwirlHit.WasEndured &&
                swirlAdjNext.Opponent.Fighters[1].Health == swirlAdj.Opponent.Fighters[1].Health &&
                swirlAdjNext.Opponent.Fighters[1].ElementStatuses.Has(ElementId.Cryo),
                "Adjacent AdditionalDamageImmune ally must nullify Swirl damage and Swirl child reaction without Patience.");

            var shatterState = ElementFixture();
            shatterState.Player.Fighters[0].Level = 10;
            var freeze = GenshinStatusRecipes.CreateOutputs().Single(r => r.Id == StatusSystem.FreezeRecipeId);
            StatusSystem.Apply(shatterState.Opponent.Fighters[0], "setup", TeamSide.Player, freeze, "shatter-frz", "fixture", 1);
            StatusSystem.Apply(shatterState.Opponent.Fighters[0], "immune", TeamSide.Opponent,
                AdditionalImmunityRecipe("adi-grey", StatusColor.Grey), "adi-shatter", "fixture", 2);
            var zeroHit = ElementAttack(ElementId.None); zeroHit.CoefficientBp = 0;
            var shatterNext = PlayKind(shatterState, CardCategory.Attack, EffectTargetScope.SelectedEnemy, zeroHit);
            var shatterEvents = shatterNext.Events.Skip(shatterState.Events.Count).ToList();
            Check(!shatterEvents.Any(e => e.Kind == BattleEventKind.DamageApplied && e.ElementalReaction == ElementalReactionId.Shatter) &&
                shatterEvents.Any(e => e.Kind == BattleEventKind.ElementalReactionTriggered &&
                    e.ElementalReaction == ElementalReactionId.Shatter && e.ReactionOutputBlocked),
                "Shatter on AdditionalDamageImmune owner must be nullified without reaction damage or Patience.");
        }

        // 8. Debuff Immunity removes existing Elemental Auras & Elemental Reaction Effects on apply AND blocks new ones.
        {
            var state = ElementFixture();
            var ally = state.Player.Fighters[0];
            ally.ElementStatuses.Apply(ElementId.Pyro, "enemy", "aura-pyro");
            ally.ElementStatuses.Apply(ElementId.Hydro, "enemy", "aura-hydro");
            ally.ElementStatuses.ApplyReaction(ElementalReactionId.Burning, "enemy", "react-burn", 0, 1000);
            ally.ElementStatuses.ApplyReaction(ElementalReactionId.ElectroCharged, "enemy", "react-ec", 0, 1000);
            ally.ElementStatuses.ApplyReaction(ElementalReactionId.Superconduct, "enemy", "react-sc", 0, 0);

            var buffEffect = new EffectDefinition
            {
                Kind = EffectKind.ApplyStatus,
                Target = EffectTargetScope.Self,
                StatusRecipe = DebuffImmunityRecipe()
            };
            var next = PlayKind(state, CardCategory.Buff, EffectTargetScope.Self, buffEffect);
            var afterAlly = next.Player.Fighters[0];
            Check(afterAlly.ElementStatuses.Instances.Count == 0 && afterAlly.ElementStatuses.ReactionStatuses.Count == 0,
                "Applying Debuff Immunity must remove all existing Elemental Auras and Elemental Reaction Effects.");

            var replay = state.Clone();
            foreach (var evt in next.Events.Skip(state.Events.Count)) BattlePlaybackState.Apply(replay, evt);
            Check(replay.Player.Fighters[0].ElementStatuses.Instances.Count == 0 &&
                replay.Player.Fighters[0].ElementStatuses.ReactionStatuses.Count == 0,
                "Playback replay must synchronize Elemental Aura & Reaction removal when Debuff Immunity is applied.");

            // While Debuff Immunity is active, incoming elemental attack cannot apply aura.
            var afterHit = PlayKind(next, CardCategory.Attack, EffectTargetScope.SelectedEnemy, ElementAttack(ElementId.Electro));
            Check(afterHit.Player.Fighters[0].ElementStatuses.Instances.Count == 0 &&
                afterHit.Events.Skip(next.Events.Count).Any(e => e.Kind == BattleEventKind.StatusImmuned && e.TargetId == ally.Id),
                "Active Debuff Immunity must block new Elemental Aura applications.");
        }

        // 9. Cleanse Effect removes Elemental Auras & Elemental Reaction Effects (both full cleanse and single cleanse),
        //    synchronizes playback, and Buff removal does NOT touch them.
        {
            var state = ElementFixture();
            var ally = state.Player.Fighters[0];
            ally.ElementStatuses.Apply(ElementId.Cryo, "enemy", "cleanse-cryo");
            ally.ElementStatuses.Apply(ElementId.Electro, "enemy", "cleanse-electro");
            ally.ElementStatuses.ApplyReaction(ElementalReactionId.Burning, "enemy", "cleanse-burn", 0, 1000);
            ally.ElementStatuses.ApplyReaction(ElementalReactionId.Superconduct, "enemy", "cleanse-sc", 0, 0);

            // Buff removal must NOT touch elemental auras or elemental reaction effects.
            Check(StatusSystem.Remove(ally, StatusPolarity.Buff, true) == 0 &&
                ally.ElementStatuses.Instances.Count == 2 && ally.ElementStatuses.ReactionStatuses.Count == 2,
                "Buff removal must not remove Elemental Auras or Elemental Reaction Effects.");

            // Single cleanse removes exactly 1 elemental reaction effect first.
            var singleState = state.Clone();
            var singleCleanse = new EffectDefinition { Kind = EffectKind.Cleanse, Target = EffectTargetScope.Self, RemoveSingle = true };
            var singleNext = PlayKind(singleState, CardCategory.Buff, EffectTargetScope.Self, singleCleanse);
            Check(singleNext.Player.Fighters[0].ElementStatuses.ReactionStatuses.Count == 1 &&
                singleNext.Player.Fighters[0].ElementStatuses.Instances.Count == 2,
                "Single cleanse must remove one elemental reaction status without wiping everything.");

            // Full cleanse card removes ALL elemental auras and elemental reaction effects even with 0 ordinary debuffs.
            var fullCleanse = new EffectDefinition { Kind = EffectKind.Cleanse, Target = EffectTargetScope.Self };
            var fullNext = PlayKind(state, CardCategory.Buff, EffectTargetScope.Self, fullCleanse);
            var cleansedAlly = fullNext.Player.Fighters[0];
            Check(cleansedAlly.ElementStatuses.Instances.Count == 0 && cleansedAlly.ElementStatuses.ReactionStatuses.Count == 0,
                "Cleanse must remove all Elemental Auras and Elemental Reaction Effects.");
            var removedEvt = fullNext.Events.Skip(state.Events.Count)
                .Single(e => e.Kind == BattleEventKind.StatusRemoved && e.TargetId == ally.Id);
            Check(removedEvt.Amount == 4 && removedEvt.ElementStatusesAfter != null && removedEvt.ElementalReactionStatusesAfter != null,
                "Cleanse removing elemental statuses must emit StatusRemoved with Elemental status snapshots.");

            var replay = state.Clone();
            foreach (var evt in fullNext.Events.Skip(state.Events.Count)) BattlePlaybackState.Apply(replay, evt);
            Check(replay.Player.Fighters[0].ElementStatuses.Instances.Count == 0 &&
                replay.Player.Fighters[0].ElementStatuses.ReactionStatuses.Count == 0,
                "Playback replay must clear Elemental Auras and Elemental Reaction Effects after Cleanse.");
        }

        Console.WriteLine("PASS: " + (_assertions - start) + " Additional Damage Immunity, Patience, Debuff Immunity & Elemental Cleanse assertions.");
    }
}
