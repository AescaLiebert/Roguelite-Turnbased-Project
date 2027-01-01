using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;

internal static partial class Program
{
    private const string FischlReactionRule = "fighter.pre-release.fischl.passive.oz-electro-reaction";

    private static void SummonPassiveOwnershipChecks()
    {
        foreach (var slug in new[] { "xiangling", "fischl" })
        {
            var kit = Copy(Kit(slug));
            var compiled = StudioCompiler.Compile(StudioDocumentService.ImportCharacter(kit));
            Check(compiled.Success, "Summon passives survive clone/JSON/Studio compilation: " + slug + "; " + string.Join(";", compiled.Diagnostics));
            Check(Json(compiled.Character.Passive) == Json(kit.Passive), "Studio preserves all summon passive fields: " + slug);
        }
        XianglingPassiveChecks();
        FischlPassiveChecks();
        FischlElementContactChecks();
        ElementalContinuousChecks();
        FischlStudioMigrationChecks();
        PersistedFischlOverloadChecks();
    }

    private static void FischlStudioMigrationChecks()
    {
        var document = StudioDocumentService.ImportCharacter(Kit("fischl"));
        var library = DescriptionLibrary.CreateOpeningGaugeLibrary();
        StudioPassiveEditing.ImportReactions(document, library);
        var condition = document.Conditions.Single(c => c.Tag == "summon.oz");
        condition.Kind = EffectConditionKind.SourceHasStatusTag;
        var damage = document.Actions.Single(a => a.Command?.Effect?.Damage?.Family == DamageFamily.Additional).Command.Effect.Damage;
        damage.ActingEntityKey = null; damage.Profile = null; damage.CoefficientBp = 12345;
        Check(StudioPassiveEditing.UpgradeFischlOzReaction(document), "An old open Studio buffer is repaired before save/launch.");
        Check(condition.Kind == EffectConditionKind.TargetHasStatusTag && condition.Subject == ConditionSubject.Owner,
            "Studio migration checks Oz on Fischl, including teammate reactions.");
        var compiled = StudioCompiler.Compile(document, library);
        Check(compiled.Success, "Repaired Studio buffer compiles.");
        var saved = SnapshotJson.Deserialize<StudioDocument>(SnapshotJson.Serialize(document));
        Check(!StudioPassiveEditing.UpgradeFischlOzReaction(saved), "Fischl authoring repair is idempotent after save/reopen.");
        var reopened = StudioCompiler.Compile(saved, library);
        Check(reopened.Hashes.Bundle == compiled.Hashes.Bundle && damage.CoefficientBp == 12345,
            "Save/reopen retains the Oz action link and preserves custom authored damage values.");
    }

    private static void PersistedFischlOverloadChecks()
    {
        var folder = Path.Combine(Directory.GetCurrentDirectory(), "Assets/Project/Data/Character/Pre-Release_Phase/PR_Genshin-Impact");
        var metadataPath = Path.Combine(folder, "fischl.asset");
        var saved = ReadAsset<CharacterDefinition>(metadataPath, "studioMetadataJson");
        saved.Skills = new List<SkillDefinition> { ReadAsset<SkillDefinition>(Path.Combine(folder, "fischl_skilldata1.asset"), "studioDefinitionJson"),
            ReadAsset<SkillDefinition>(Path.Combine(folder, "fischl_skilldata2.asset"), "studioDefinitionJson") };
        saved.UltimateTiers = ReadAsset<List<UltimateTierDefinition>>(Path.Combine(folder, "fischl_ultdata1.asset"), "studioDefinitionJson");
        saved.Passive = ReadAsset<PassiveDefinition>(Path.Combine(folder, "fischl_Passive.asset"), "studioDefinitionJson");
        foreach (var reopen in new[] { false, true })
        {
            var character = saved.Clone();
            if (reopen)
            {
                var document = ReadAsset<StudioDocument>(metadataPath, "studioAuthoringJson");
                document.LegacyCharacter = character.Clone();
                document.AuthoredCharacter = StudioPassiveEditing.RemoveGenerated(character, document);
                var library = ReadAsset<DescriptionLibrary>(metadataPath, "studioLibraryJson");
                StudioPassiveEditing.Normalize(document); StudioPassiveEditing.ImportReactions(document, library);
                var compilation = StudioCompiler.Compile(document, library);
                Check(compilation.Success, "Actual saved Fischl Studio graph compiles: " + string.Join(";", compilation.Diagnostics));
                character = compilation.Character;
            }
            foreach (var actorMode in new[] { "ally", "fischl-skill", "fischl-ultimate" })
            {
                var actorIsFischl = actorMode != "ally";
                var ally = Character("overload-ally");
                foreach (var rank in ally.Skills[0].Ranks) rank.Effect.DamageElement = ElementId.Pyro;
                var state = BattleEngine.Create("saved-fischl-overload", new[] { character, ally }, null,
                    new[] { Character("saved-victim", 1000000) }, null, 917);
                var owner = state.Player.Fighters[0]; var actor = actorIsFischl ? owner : state.Player.Fighters[1];
                actor.FormationSlot = 0; if (!actorIsFischl) owner.FormationSlot = 1;
                var oz = owner.Definition.Skills.Single(s => s.Slot == 2).Ranks[0].Effect.Summon;
                BattleEntitySystem.CreateOrReplace(state, owner, oz);
                state.Opponent.Fighters[0].Stats.Defense = 50;
                state.Opponent.Fighters[0].Stats.ResistanceBp = 10000;
                state.Opponent.Fighters[0].Stats.ElementalModifiers.Add(new ElementalModifierDefinition {
                    Element = ElementId.Electro, ResistanceBp = 9000 });
                state.Opponent.Fighters[0].ElementStatuses.Apply(actorIsFischl ? ElementId.Pyro : ElementId.Electro,
                    owner.Id, "saved-overload-aura");
                var expectedDamage = StatusSystem.GetEffectiveStats(owner).Attack * 8000 / 10000;
                // Exercise the saved attacks unchanged, including Overload caused by Oz's own attack.
                var eventStart = state.Events.Count;
                var result = actorMode == "fischl-ultimate" ? GeoUltimate(state) : Play(state, 1);
                Check(result.Events.Any(e => e.Kind == BattleEventKind.ElementalReactionTriggered && e.ElementalReaction == ElementalReactionId.Overload),
                    "Actual saved kit triggers Overload; actor=" + (actorIsFischl ? "Fischl" : "ally"));
                var followups = result.Events.Where(e => e.Kind == BattleEventKind.DamageApplied && e.EffectId == FischlReactionRule).ToList();
                Check(followups.Count == 1, "Actual saved Fischl follows up Overload once; reopened=" + reopen + ", actor=" + (actorIsFischl ? "Fischl" : "ally") +
                    "; " + string.Join(" | ", result.Events.Where(e => e.Kind == BattleEventKind.DamageApplied || e.Kind == BattleEventKind.ElementalReactionTriggered)
                        .Select(e => e.Kind + ":" + e.CardId + ":" + e.EffectId + ":" + e.DamageFamily + ":" + e.FormulaDamage)));
                Check(followups[0].DamageFamily == DamageFamily.Additional && followups[0].DamageElement == ElementId.Electro &&
                    followups[0].FormulaDamage == expectedDamage, "Actual saved follow-up uses 80% Fischl ATK as Additional Electro damage.");
                CheckOzFollowupEnvelope(result, followups[0]);
                var electro = result.Events.SingleOrDefault(e => e.Kind == BattleEventKind.ElementStatusApplied &&
                    e.ParentEventId == followups[0].Id && e.DamageElement == ElementId.Electro);
                Check(electro != null && electro.TargetId == followups[0].TargetId && electro.EntityId == followups[0].EntityId,
                    "The saved Oz follow-up itself applies Electro after Overload, before the ordinary turn-end attack; actor=" + actorMode);
                var display = state.Clone();
                foreach (var fact in result.Events.Skip(eventStart).TakeWhile(e => e.Id <= electro.Id)) BattlePlaybackState.Apply(display, fact);
                Check(display.Opponent.FindFighter(electro.TargetId).ElementStatuses.Has(ElementId.Electro),
                    "Battle playback receives the Electro aura from Oz's follow-up event.");
            }
        }
    }

    private static void XianglingPassiveChecks()
    {
        foreach (var bonus in new[] { 0, 80, 800, 4000, -5000 })
        {
            var kit = Kit("xiangling");
            kit.BaseStats.DamageOverTimeDealtBp = bonus;
            var state = Start(kit); var owner = state.Player.Fighters[0];
            Check(owner.PassiveContributions.Any(c => c.Modifier.ResolvedTarget == ModifierTarget.ElementalDamageDealt &&
                c.Modifier.ResolvedElement == ElementId.Pyro && c.Modifier.Amount == 2000), "Pyro bonus is a continuous passive before summoning.");
            Check(!owner.Statuses.Instances.Any(s => s.RecipeId.Contains("passive-pyro")), "Pyro bonus creates no permanent status approximation.");
            BattleEntitySystem.CreateOrReplace(state, owner, GenshinSummonKits.CreateGuoba());
            var expectedBonus = Math.Max(0, bonus + 2000) * 12500 / 10000;
            var contribution = owner.PassiveContributions.FirstOrDefault(c => c.Modifier.ResolvedTarget == ModifierTarget.EntityDamageDealt);
            Check((contribution?.Modifier.Amount ?? 0) == expectedBonus,
                "Guoba gains 1% damage per 0.8% DOT, including its 20% passive DOT; input=" + bonus);
            Check(owner.PassiveContributions.All(c => c.RuleId.StartsWith(kit.Passive.Id + ":")), "All Guoba bonuses are character-passive contributions.");
            var result = Pass(state);
            var hit = result.Events.First(e => e.Kind == BattleEventKind.DamageApplied && e.EntityDefinitionId == GenshinSummonKits.GuobaId &&
                e.DamageOrigin == ElementalDamageOrigin.Summon);
            var expectedDamage = (int)(100L * 30000 * (10000 + expectedBonus) * 12000 / 1000000000000L);
            Check(hit.FormulaDamage == expectedDamage, "Guoba damage uses the scaled bonus exactly once: " + hit.FormulaDamage + " vs " + expectedDamage);
            Check(result.Events.Any(e => e.Kind == BattleEventKind.StatusApplied && e.EffectOrigin == EffectOrigin.CharacterPassive &&
                e.StatusRecipeId.EndsWith("guoba-pyro-resistance")), "Guoba hit's resistance reduction has passive ownership.");
            BattleEntitySystem.Remove(result, result.Entities.Single().Id, BattleEntityRemovalCause.ScriptedLifecycle);
            Check(!result.Player.Fighters[0].PassiveContributions.Any(c => c.RuleId.Contains(".passive.guoba-")), "Guoba bonuses end immediately on removal.");
            Check(result.Player.Fighters[0].PassiveContributions.Any(c => c.Modifier.ResolvedTarget == ModifierTarget.ElementalDamageDealt), "Pyro bonus persists after Guoba ends.");
        }
        var familyKit = Kit("xiangling");
        familyKit.Passive.Auras.Add(new PassiveAuraDefinition { Id = "fixture.dot-family", Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
            Modifiers = { new StatModifierDefinition { Target = ModifierTarget.DamageDealt, Family = DamageFamily.DamageOverTime,
                Operation = ModifierOperation.PercentagePoints, Amount = 800 } } });
        var familyState = Start(familyKit);
        BattleEntitySystem.CreateOrReplace(familyState, familyState.Player.Fighters[0], GenshinSummonKits.CreateGuoba());
        Check(familyState.Player.Fighters[0].PassiveContributions.Single(c => c.Modifier.ResolvedTarget == ModifierTarget.EntityDamageDealt).Modifier.Amount == 3500,
            "Guoba scaling includes explicit DOT family modifiers.");
        var bare = Start();
        BattleEntitySystem.CreateOrReplace(bare, bare.Player.Fighters[0], GenshinSummonKits.CreateGuoba());
        bare = Pass(bare);
        Check(bare.Player.Fighters[0].PassiveContributions.Count == 0 && bare.Opponent.Fighters.All(f =>
            !f.Statuses.Instances.Any(s => s.RecipeId.EndsWith("guoba-pyro-resistance"))), "Summoning Guoba alone does not grant Xiangling's passive.");
    }

    private static void FischlPassiveChecks()
    {
        foreach (var hostileDefenses in new[] { false, true })
        {
            var state = Start(Kit("fischl"), allies: 2);
            state.CapturePassiveTrace = true;
            var owner = state.Player.Fighters[0];
            owner.Stats.CritChanceBp = 10000; owner.Stats.CritDamageBp = 99999;
            BattleEntitySystem.CreateOrReplace(state, owner, GenshinSummonKits.CreateOz());
            // Have the ally cause the reaction, so follow-up scaling must use Fischl's ATK.
            var ally = state.Player.Fighters[1]; ally.Stats.Attack = 200;
            foreach (var rank in ally.Definition.Skills[0].Ranks) rank.Effect.DamageElement = ElementId.Pyro;
            var target = state.Opponent.Fighters[0];
            if (hostileDefenses)
            {
                target.Stats.Defense = 300; target.Stats.ResistanceBp = 10000;
                target.Stats.CritResistanceBp = 99999; target.Stats.CritDefenseBp = 99999;
                target.Stats.BlockChanceBp = 10000; target.Stats.BlockPowerBp = 9000;
                target.Stats.ElementalModifiers.Add(new ElementalModifierDefinition { Element = ElementId.Electro, ResistanceBp = 10000 });
                // Guarantee enough normal damage to trigger a reaction despite defensive stats.
                foreach (var rank in ally.Definition.Skills[0].Ranks) rank.Effect.CoefficientBp = 10000000;
                target.Health = target.Stats.MaxHealth = 1000000;
            }
            target.ElementStatuses.Apply(ElementId.Electro, owner.Id, "fixture-electro");
            // Play helper selects the first formation slot.
            ally.FormationSlot = 0; owner.FormationSlot = 1;
            var result = Play(state, 1);
            var followups = result.Events.Where(e => e.Kind == BattleEventKind.DamageApplied && e.EffectId == FischlReactionRule).ToList();
            Check(followups.Count == 1, "One passive follow-up for an allied Electro reaction; defended=" + hostileDefenses + "; " +
                string.Join(" | ", result.Events.Where(e => e.Kind == BattleEventKind.DamageApplied || e.Kind == BattleEventKind.ElementalReactionTriggered).Select(e => e.Kind + ":" + e.SourceId + ":" + e.DamageFamily + ":" + e.EffectId + ":" + e.FormulaDamage)) + "; trace=" + Json(result.PassiveTrace.Where(t => t.RuleId == FischlReactionRule)));
            Check(followups[0].FormulaDamage == 80 && !followups[0].WasCritical && !followups[0].WasBlocked,
                "Fischl deals 80% of her own ATK, ignoring Defense/Resistance/elemental RES/crit/block stats: " + followups[0].FormulaDamage);
            Check(followups[0].DamageFamily == DamageFamily.Additional && followups[0].DamageElement == ElementId.Electro &&
                followups[0].EffectOrigin == EffectOrigin.CharacterPassive, "Follow-up is passive-owned Additional Electro damage.");
            Check(followups[0].TargetId == target.Id && followups[0].SourceId == owner.Id, "Follow-up targets the reaction victim and credits Fischl.");
            CheckOzFollowupEnvelope(result, followups[0]);
            Check(Json(Play(Copy(state), 1)) == Json(result), "Follow-up replays deterministically after snapshot restore.");
        }
        foreach (var scenario in new[] { "no-oz", "no-passive", "non-electro", "enemy-reaction", "oz-expired" })
        {
            var state = Start(Kit("fischl")); var owner = state.Player.Fighters[0];
            if (scenario != "no-oz") BattleEntitySystem.CreateOrReplace(state, owner, GenshinSummonKits.CreateOz());
            if (scenario == "no-passive") owner.Definition.Passive.Reactions.Clear();
            if (scenario == "oz-expired") BattleEntitySystem.Remove(state, state.Entities.Single().Id, BattleEntityRemovalCause.Expired);
            if (scenario == "non-electro")
            {
                foreach (var rank in owner.Definition.Skills[0].Ranks) rank.Effect.DamageElement = ElementId.Pyro;
                state.Opponent.Fighters[0].ElementStatuses.Apply(ElementId.Hydro, owner.Id, "fixture-hydro");
            }
            else if (scenario == "enemy-reaction")
            {
                state.ActingSide = TeamSide.Opponent;
                foreach (var rank in state.Opponent.Fighters[0].Definition.Skills[0].Ranks) rank.Effect.DamageElement = ElementId.Pyro;
                owner.ElementStatuses.Apply(ElementId.Electro, owner.Id, "fixture-electro");
            }
            else state.Opponent.Fighters[0].ElementStatuses.Apply(ElementId.Pyro, owner.Id, "fixture-pyro");
            var result = Play(state, 1);
            Check(!result.Events.Any(e => e.Kind == BattleEventKind.DamageApplied && e.EffectId == FischlReactionRule), "No Fischl follow-up: " + scenario);
        }
        foreach (var incoming in new[] { ElementId.Pyro, ElementId.Hydro, ElementId.Cryo, ElementId.Anemo, ElementId.Geo })
        {
            var ally = Character("reaction-ally");
            foreach (var rank in ally.Skills[0].Ranks) rank.Effect.DamageElement = incoming;
            var state = BattleEngine.Create("reaction-kind", new[] { ally, Kit("fischl") }, null,
                new[] { Character("victim", 100000) }, null, 917);
            var owner = state.Player.Fighters[1]; var target = state.Opponent.Fighters[0];
            BattleEntitySystem.CreateOrReplace(state, owner, GenshinSummonKits.CreateOz());
            target.ElementStatuses.Apply(ElementId.Electro, owner.Id, "fixture-electro");
            var result = Play(state, 1);
            Check(result.Events.Any(e => e.Kind == BattleEventKind.ElementalReactionTriggered), "Electro reaction fixture resolves: " + incoming);
            Check(result.Events.Count(e => e.Kind == BattleEventKind.DamageApplied && e.EffectId == FischlReactionRule &&
                e.CardId == "fixture-card-" + state.Revision) == 1,
                "Fischl responds to every Electro-related reaction, including delayed barrier outputs: " + incoming);
            if (incoming == ElementId.Hydro)
            {
                var followup = result.Events.Single(e => e.Kind == BattleEventKind.DamageApplied && e.EffectId == FischlReactionRule &&
                    e.CardId == "fixture-card-" + state.Revision);
                Check(result.Events.Any(e => e.Kind == BattleEventKind.ElementalReactionTriggered &&
                    e.ParentEventId == followup.Id && e.ElementalReaction == ElementalReactionId.ElectroCharged),
                    "Oz's Additional Electro reacts with retained Hydro without recursively creating more Oz follow-ups.");
            }
            Check(result.Events.FindIndex(e => e.Kind == BattleEventKind.DamageApplied && e.EffectId == FischlReactionRule) <
                result.Events.FindIndex(e => e.Kind == BattleEventKind.EntityActionStarted && !e.RootActionId.Contains(":followup:")), "Reaction follow-up resolves before Oz's turn-end attack: " + incoming);
        }
    }

    private static void FischlElementContactChecks()
    {
        foreach (var scenario in new[] { "additional", "immune", "non-elemental", "dot", "reaction" })
        {
            var kit = Kit("fischl");
            var recipe = kit.Passive.Reactions.Single(r => r.Id == FischlReactionRule).Commands.Single().Effect.Damage;
            if (scenario == "non-elemental") recipe.DamageElement = ElementId.None;
            if (scenario == "dot") recipe.Family = DamageFamily.DamageOverTime;
            if (scenario == "reaction") recipe.Family = DamageFamily.ElementalReaction;
            var ally = Character("contact-ally");
            foreach (var rank in ally.Skills[0].Ranks) rank.Effect.DamageElement = ElementId.Pyro;
            var state = BattleEngine.Create("oz-element-contact", new[] { ally, kit }, null,
                new[] { Character("contact-target", 100000) }, null, 917);
            var owner = state.Player.Fighters[1]; var target = state.Opponent.Fighters[0];
            BattleEntitySystem.CreateOrReplace(state, owner, GenshinSummonKits.CreateOz());
            target.ElementStatuses.Apply(ElementId.Electro, owner.Id, "contact-electro");
            if (scenario == "immune") StatusSystem.Apply(target, target.Id, target.Side, new StatusRecipeDefinition {
                Id = "fixture.additional-immunity", DefaultDuration = 2, AdditionalDamageImmunity = true }, "fixture", "fixture", 1);
            var result = Play(state, 1);
            if (scenario == "immune")
            {
                Check(result.Events.Any(e => e.Kind == BattleEventKind.ElementalReactionTriggered &&
                    e.ElementalReaction == ElementalReactionId.Overload && e.ReactionOutputBlocked),
                    "Additional immunity nullifies Overload on the immune target.");
                Check(!result.Events.Any(e => e.Kind == BattleEventKind.DamageApplied && e.EffectId == FischlReactionRule),
                    "Nullified Overload does not trigger Oz's reaction follow-up.");
                continue;
            }
            var followup = result.Events.First(e => e.Kind == BattleEventKind.DamageApplied && e.EffectId == FischlReactionRule);
            Check(result.Events.Any(e => e.Kind == BattleEventKind.ElementStatusApplied && e.ParentEventId == followup.Id &&
                e.DamageElement == ElementId.Electro) == (scenario == "additional"),
                "Only a landed elemental Additional packet applies Electro; terminal families and immune packets do not: " + scenario);
        }
    }

    private static void CheckOzFollowupEnvelope(BattleState state, BattleEvent damage)
    {
        var hitIndex = state.Events.IndexOf(damage);
        var started = state.Events.Take(hitIndex).LastOrDefault(e => e.Kind == BattleEventKind.EntityActionStarted &&
            e.EntityId == damage.EntityId && e.RootActionId.Contains(":followup:"));
        Check(started != null && started.EffectOrigin == EffectOrigin.CharacterPassive && started.EffectId == FischlReactionRule,
            "Passive emits an Oz follow-up action start for the presenter to enter Acting.");
        var ended = state.Events.Skip(hitIndex + 1).FirstOrDefault(e => e.Kind == BattleEventKind.EntityActionEnded && e.RootActionId == started.RootActionId);
        Check(ended != null && ended.EntityId == started.EntityId && ended.EffectOrigin == EffectOrigin.CharacterPassive,
            "Oz's passive action has an independent balanced end event.");
        Check(started.ParentEventId == damage.ParentEventId && state.Events.Any(e => e.Id == started.ParentEventId && e.Kind == BattleEventKind.ElementalReactionTriggered),
            "Oz action and damage link to the exact triggering elemental reaction.");
    }

    private static void ElementalContinuousChecks()
    {
        var kit = Character("elemental-aura");
        var aura = new PassiveAuraDefinition { Id = "fixture.elemental", Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
            Modifiers = { new StatModifierDefinition { Target = ModifierTarget.ElementalDamageDealt, Element = ElementId.Pyro,
                Operation = ModifierOperation.PercentagePoints, Amount = 2000 },
                new StatModifierDefinition { Target = ModifierTarget.ElementalResistance, Element = ElementId.Electro,
                    Operation = ModifierOperation.PercentagePoints, Amount = -3000 } } };
        kit.Passive.Auras.Add(aura);
        Check(PassiveRuleValidator.Validate(kit.Passive).Count == 0, "Continuous elemental damage and resistance modifiers validate.");
        var state = Start(kit); var fighter = state.Player.Fighters[0]; var policy = new DamagePolicy();
        ElementalReactionRules.ApplyElementPolicy(policy, ElementId.Pyro, fighter, state.Opponent.Fighters[0], state.ElementalRules);
        Check(policy.ElementFactorBp == 12000, "Continuous Pyro damage is read by the elemental formula.");
        ElementalReactionRules.ApplyElementPolicy(policy, ElementId.Electro, state.Opponent.Fighters[0], fighter, state.ElementalRules);
        Check(policy.ElementResistanceFactorBp == 13000, "Continuous Electro resistance is read by the elemental formula.");
        fighter.Definition.Passive.Auras.Clear(); CharacterPassiveRuntime.Refresh(state);
        ElementalReactionRules.ApplyElementPolicy(policy, ElementId.Electro, state.Opponent.Fighters[0], fighter, state.ElementalRules);
        Check(policy.ElementResistanceFactorBp == 10000, "Removing an elemental aura immediately removes its modifier.");
        aura.Modifiers[0].Element = ElementId.None; kit.Passive.Auras.Add(aura);
        Check(PassiveRuleValidator.Validate(kit.Passive).Count > 0, "Elemental modifiers require a specific element.");
    }
}
