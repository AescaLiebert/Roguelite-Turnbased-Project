using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;

internal static partial class Program
{
    private static string GeoJsonDiff(JToken before, JToken after, string path = "$")
    {
        if (JToken.DeepEquals(before, after)) return string.Empty;
        if (before is JObject left && after is JObject right)
        {
            foreach (var name in left.Properties().Select(p => p.Name).Union(right.Properties().Select(p => p.Name)))
            {
                var difference = GeoJsonDiff(left[name], right[name], path + "." + name);
                if (difference.Length > 0) return difference;
            }
        }
        else if (before is JArray leftArray && after is JArray rightArray)
        {
            for (var i = 0; i < Math.Max(leftArray.Count, rightArray.Count); i++)
            {
                var difference = GeoJsonDiff(i < leftArray.Count ? leftArray[i] : null,
                    i < rightArray.Count ? rightArray[i] : null, path + "[" + i + "]");
                if (difference.Length > 0) return difference;
            }
        }
        return path + ": " + (before?.ToString(Newtonsoft.Json.Formatting.None) ?? "<missing>") + " -> " +
            (after?.ToString(Newtonsoft.Json.Formatting.None) ?? "<missing>");
    }

    private static IEnumerable<PassiveCommandDefinition> GeoCommands(IEnumerable<PassiveActionDefinition> actions)
    {
        foreach (var action in actions)
        {
            foreach (var command in action.Commands) yield return command;
            foreach (var command in GeoCommands(action.Children)) yield return command;
            foreach (var command in GeoCommands(action.ElseChildren)) yield return command;
        }
    }

    private static CharacterDefinition NativeGeo(string slug)
    {
        var folder = "Assets/Project/Data/Character/Pre-Release_Phase/PR_Genshin-Impact/" + slug;
        var kit = ReadAsset<CharacterDefinition>(folder + ".asset", "studioMetadataJson");
        kit.Skills = new List<SkillDefinition> { ReadAsset<SkillDefinition>(folder + "_skilldata1.asset", "studioDefinitionJson"),
            ReadAsset<SkillDefinition>(folder + "_skilldata2.asset", "studioDefinitionJson") };
        kit.UltimateTiers = ReadAsset<List<UltimateTierDefinition>>(folder + "_ultdata1.asset", "studioDefinitionJson");
        kit.Passive = ReadAsset<PassiveDefinition>(folder + "_Passive.asset", "studioDefinitionJson");
        return kit;
    }

    private static CharacterDefinition StableGeo(string slug)
    {
        var kit = NativeGeo(slug);
        kit.BaseStats = new StatBlock { MaxHealth = 10000, Attack = 100, Defense = 100 };
        kit.AttributeId = "attribute.speed";
        return kit;
    }

    private static BattleState GeoBattle(params CharacterDefinition[] team) => BattleEngine.Create("geo-kit-checks", team, null,
        new[] { Character("geo-enemy", 100000) }, null, 917, TeamSide.Player);

    private static BattleState GeoUltimate(BattleState state, int tier = 0)
    {
        var actor = state.Player.Fighters[0]; actor.PowerGauge = 5; actor.ConstellationTier = tier;
        var card = new CardState { Id = "geo-ultimate", OwnerFighterId = actor.Id, Kind = CardKind.Ultimate,
            UltimateTier = tier, Category = CardCategory.Ultimate, EffectCategory = CardCategory.Attack,
            TargetScope = actor.Definition.UltimateTargetScope, Rank = 1 };
        state.Player.Hand.Clear(); state.Player.Hand.Add(card);
        Check(BattleEngine.TryResolvePlan(state, new TurnPlan { RequestId = "geo-ultimate-" + state.Revision, ExpectedRevision = state.Revision, Actions = new List<PlannedAction> {
            new PlannedAction { CardId = card.Id, TargetFighterId = state.Opponent.Fighters[0].Id } } }, out var next, out var error), error);
        return next;
    }

    private static void GeoReplay(BattleState before, BattleState after, int start)
    {
        foreach (var evt in after.Events.Skip(start)) BattlePlaybackState.Apply(before, evt);
        foreach (var fighter in after.Player.Fighters.Concat(after.Opponent.Fighters))
        {
            var replay = before.Team(fighter.Side).FindFighter(fighter.Id);
            Check(replay.Shield == fighter.Shield && replay.Health == fighter.Health && Json(replay.Statuses) == Json(fighter.Statuses),
                "Geo status/shield/HP playback reconstructs " + fighter.Id);
        }
        Check(Json(before.Entities) == Json(after.Entities), "Geo construct playback reconstructs capacity and lifetime.");
    }

    private static void GeoKitChecks()
    {
        foreach (var slug in new[] { "ningguang", "noelle" })
        {
            var kit = NativeGeo(slug);
            var compiled = StudioCompiler.Compile(StudioDocumentService.ImportCharacter(kit));
            Check(compiled.Success, slug + " persisted package compiles: " + string.Join(";", compiled.Diagnostics));
            var assetPath = "Assets/Project/Data/Character/Pre-Release_Phase/PR_Genshin-Impact/" + slug + ".asset";
            var editable = ReadAsset<StudioDocument>(assetPath, "studioAuthoringJson");
            var library = ReadAsset<DescriptionLibrary>(assetPath, "studioLibraryJson");
            editable.LegacyCharacter = kit.Clone();
            editable.AuthoredCharacter = StudioPassiveEditing.RemoveGenerated(kit, editable);
            StudioPassiveEditing.Normalize(editable);
            StudioPassiveEditing.ImportReactions(editable, library);
            Check(editable.Rules.Any(r => r.Id == kit.Id + (slug == "noelle" ? ".shielded-healing" : ".passive.star-jade")),
                slug + " passive is editable: " + string.Join(";", editable.CompatibilityReasons.Select(p => p.Key + ": " + p.Value)));
            if (slug == "noelle")
            {
                Check(new[] { ".shielded-healing", ".low-health-team-barrier" }.All(suffix =>
                    StudioPassiveView.Mechanics(editable).Any(m => m.Id == kit.Id + suffix && m.Kind == "Event rule" && m.State == "Supported")),
                    "Shielded healing and the emergency barrier appear as supported editable event rules.");
                var heal = editable.Actions.Select(a => a.Command).Single(c => c?.Effect?.Id == kit.Id + ".shielded-healing.team");
                var summary = StudioAuthoringCatalog.Summary(editable.Actions.Single(a => a.Command == heal));
                Check(summary.Contains("10% damage dealt") && summary.Contains("25% source Defense"),
                    "The healing action summary shows its actual damage-plus-DEF formula instead of zero fixed healing.");
                Check(heal.Effect.TargetQuery.Filter == null && heal.Effect.TargetQuery.Anchor == TargetQueryAnchor.Owner &&
                    heal.ScalingCoefficientBp == 1000 && heal.Effect.Value.AdditiveSourceStatCoefficientBp == 2500,
                    "Unfiltered owner-relative selectors import without losing the 10% damage plus 25% DEF recovery formula.");
                heal.ScalingCoefficientBp = 1200; heal.Effect.Value.AdditiveSourceStatCoefficientBp = 3000;
                var edited = StudioCompiler.Compile(editable, library);
                Check(edited.Success, "Edited healing compiles: " + string.Join(";", edited.Diagnostics));
                var reaction = edited.Character.Passive.Reactions.Single(r => r.Id == kit.Id + ".shielded-healing");
                var editedHeal = GeoCommands(reaction.Actions).Concat(reaction.Commands).Single(c => c.Effect?.Kind == CardEffectOperationKind.Heal);
                Check(editedHeal.ScalingCoefficientBp == 1200 && editedHeal.Effect.Value.AdditiveSourceStatCoefficientBp == 3000,
                    "Studio publishes both edited healing coefficients into the executable passive program.");
            }
            else
            {
                var star = editable.Rules.Single(r => r.Id == kit.Id + ".passive.star-jade");
                Check(star.Settings.DamageTiming == PassiveDamageTiming.AfterAction &&
                    star.Settings.LimitScope == PassiveLimitScope.RootActionTarget && star.Settings.MaximumActivations == 1,
                    "The saved Studio rule preserves after-action timing and one activation per enemy hit.");
                Check(editable.Actions.Where(a => a.Command?.Effect?.Status?.StatusRecipeId == GenshinSummonKits.StarJadeRecipeId)
                    .All(a => a.Command.Effect.Target == EffectTargetScope.StatusOwner),
                    "Reopening the saved Studio graph grants Star Jade to its owner, including allied attacks.");
            }
            var migrated = kit.Clone(); GenshinGeoKits.Upgrade(migrated);
            var afterFirstMigration = Json(migrated); GenshinGeoKits.Upgrade(migrated);
            Check(Json(migrated) == afterFirstMigration, slug + " migration is stable after its first application.");
            Check(kit.Skills.All(s => s.Ranks.Count == 3) && kit.UltimateTiers.Count == 6, slug + " retains all ranks and tiers.");
            if (slug == "noelle")
            {
                var skill2 = kit.Skills.Single(s => s.Slot == 2);
                Check(skill2.Ranks.All(rank => rank.Effect.Sequence.Any(step =>
                    step.Effect?.Id == kit.Id + ".skill2-entry-geo.r" + rank.Rank &&
                    step.Timing == CardEffectTiming.AfterAction && step.Effect.DamageRecipe?.DamageElement == ElementId.Geo &&
                    step.Effect.DamageRecipe.CoefficientBp == rank.Rank * 10000)),
                    "Saved Noelle Skill 2 has a matching after-action Geo packet for every rank.");
            }
            else
            {
                var rule = kit.Passive.Reactions.Single(r => r.Id == kit.Id + ".passive.star-jade");
                Check(rule.ActorRelation == PassiveRelation.Allies && rule.DamageTiming == PassiveDamageTiming.AfterAction &&
                    rule.LimitScope == PassiveLimitScope.RootActionTarget && rule.MaximumActivations == 1 &&
                    GeoCommands(rule.Actions)
                        .Any(c => c.Effect?.Status?.StatusRecipeId == GenshinSummonKits.StarJadeRecipeId &&
                            c.Effect.Target == EffectTargetScope.StatusOwner &&
                            c.Effect.Status.InlineRecipe.ElementalModifiers.Any(m => m.Element == ElementId.Geo && m.DamageDealtBp == 800)),
                    "Saved Ningguang Star Jade accepts allies, grants to its owner after action, and carries the 8% stack modifier.");
            }
        }
        var aoe = Character("allied-geo");
        aoe.Skills[0].TargetScope = EffectTargetScope.AllEnemies;
        foreach (var rank in aoe.Skills[0].Ranks) { rank.Effect.DamageElement = ElementId.Geo; rank.Effect.Target = EffectTargetScope.AllEnemies; }
        var ning = StableGeo("ningguang");
        var area = BattleEngine.Create("allied-geo-aoe", new[] { aoe, ning }, null,
            new[] { Character("a", 100000), Character("b", 100000), Character("c", 100000) }, null, 917, TeamSide.Player);
        var areaBefore = Copy(area); var areaStart = area.Events.Count;
        area = Play(area, 1);
        var jadeOwner = area.Player.Fighters[1];
        Check(StatusSystem.Count(jadeOwner, recipeId: GenshinSummonKits.StarJadeRecipeId) == 3, "An ally's three-target Geo AoE grants three Star Jade. Actual=" + StatusSystem.Count(jadeOwner, recipeId: GenshinSummonKits.StarJadeRecipeId) + "; " + string.Join("|", area.Events.Skip(areaStart).Select(e => e.Kind + ":" + e.SourceId + ":" + e.TargetId + ":" + e.DamageElement + ":" + e.StatusRecipeId)));
        var geoPolicy = new DamagePolicy();
        ElementalReactionRules.ApplyElementPolicy(geoPolicy, ElementId.Geo, jadeOwner, area.Opponent.Fighters[0], area.ElementalRules);
        Check(geoPolicy.ElementFactorBp == 12400, "Three Star Jade give exactly 24% Geo damage.");
        var fullStackOwner = Copy(jadeOwner);
        StatusSystem.Apply(fullStackOwner, fullStackOwner.Id, fullStackOwner.Side,
            GenshinSummonKits.CreateStarJade(), "full-stack-jade", null, 1, stackCount: 10);
        var fullStackPolicy = new DamagePolicy();
        ElementalReactionRules.ApplyElementPolicy(fullStackPolicy, ElementId.Geo, fullStackOwner,
            area.Opponent.Fighters[0], area.ElementalRules);
        Check(fullStackPolicy.ElementFactorBp == 18000, "Ten Star Jade increase all Geo damage by exactly 80%.");
        GeoReplay(areaBefore, area, areaStart);
        aoe.Skills[0].DamageAnimation = new DamageAttackDefinition { HitCount = 2 };
        foreach (var rank in aoe.Skills[0].Ranks) rank.Effect.Attack = new DamageAttackDefinition { HitCount = 2 };
        area = BattleEngine.Create("allied-geo-multihit", new[] { aoe, StableGeo("ningguang") }, null,
            new[] { Character("a", 100000), Character("b", 100000), Character("c", 100000) }, null, 917, TeamSide.Player);
        area = Play(area, 1);
        Check(StatusSystem.Count(area.Player.Fighters[1], recipeId: GenshinSummonKits.StarJadeRecipeId) == 3,
            "Two Geo hits against three targets grant three Star Jade, once per enemy per action.");
        var areaFacts = area.Events.Where(e => e.CardId != null).ToList();
        var firstGrant = areaFacts.FindIndex(e => e.Kind == BattleEventKind.StatusApplied && e.StatusRecipeId == GenshinSummonKits.StarJadeRecipeId);
        Check(firstGrant > areaFacts.FindLastIndex(e => e.Kind == BattleEventKind.DamageApplied) &&
            firstGrant > areaFacts.FindIndex(e => e.Kind == BattleEventKind.ActionTiming && e.Timing == CardEffectTiming.AfterAction),
            "Star Jade is granted after all damage and the After Action boundary.");
        Check(area.PendingAfterActionDamageFacts.Count == 0, "Completed actions leave no queued after-action damage facts.");
        foreach (var rank in aoe.Skills[0].Ranks)
            rank.Effect.Sequence.Add(new CardEffectStep { Timing = CardEffectTiming.AfterAction,
                Effect = new EffectStepDefinition { Id = "extra-geo-packet", Kind = EffectKind.Damage, Target = EffectTargetScope.AllEnemies,
                    DamageRecipe = new DamageEffectRecipe { Family = DamageFamily.Normal, DamageElement = ElementId.Geo,
                        Scaling = StatScaling.Fixed, FixedAmount = 10 } } });
        area = BattleEngine.Create("allied-geo-extra-packets", new[] { aoe, StableGeo("ningguang") }, null,
            new[] { Character("a", 100000), Character("b", 100000), Character("c", 100000) }, null, 917, TeamSide.Player);
        area = Play(area, 1);
        Check(StatusSystem.Count(area.Player.Fighters[1], recipeId: GenshinSummonKits.StarJadeRecipeId) == 3,
            "Extra Geo packets in one action count each enemy once.");
        areaFacts = area.Events.Where(e => e.CardId != null).ToList();
        Check(areaFacts.FindIndex(e => e.Kind == BattleEventKind.StatusApplied && e.StatusRecipeId == GenshinSummonKits.StarJadeRecipeId) >
            areaFacts.FindLastIndex(e => e.Kind == BattleEventKind.DamageApplied),
            "After-action Geo damage packets complete before Star Jade is granted.");
        aoe.Skills[0].TargetScope = EffectTargetScope.SelectedEnemy;
        foreach (var rank in aoe.Skills[0].Ranks) { rank.Effect.Target = EffectTargetScope.SelectedEnemy; rank.Effect.Sequence.Clear(); }
        area = BattleEngine.Create("allied-geo-single-multihit", new[] { aoe, StableGeo("ningguang") }, null,
            new[] { Character("a", 100000) }, null, 917, TeamSide.Player);
        area = Play(area, 1);
        Check(StatusSystem.Count(area.Player.Fighters[1], recipeId: GenshinSummonKits.StarJadeRecipeId) == 1,
            "A multi-hit single-target Geo action grants one Star Jade.");
        area = Pass(area); area = Play(area, 1);
        Check(StatusSystem.Count(area.Player.Fighters[1], recipeId: GenshinSummonKits.StarJadeRecipeId) == 2,
            "A separate action against the same enemy grants another Star Jade.");
        var mixed = GeoBattle(StableGeo("ningguang"));
        foreach (var family in new[] { DamageFamily.Normal, DamageFamily.Additional })
        {
            mixed.Events.Add(new BattleEvent { Kind = BattleEventKind.DamageApplied, SourceId = mixed.Player.Fighters[0].Id,
                TargetId = mixed.Opponent.Fighters[0].Id, CardId = "mixed-packets", DamageElement = ElementId.Geo,
                DamageOrigin = ElementalDamageOrigin.Card });
            CharacterPassiveRuntime.NotifyDamageResolved(mixed, mixed.Player.Fighters[0], mixed.Opponent.Fighters[0], 10,
                "mixed-packets", cardOrigin: true, family: family);
        }
        Check(StatusSystem.Count(mixed.Player.Fighters[0], recipeId: GenshinSummonKits.StarJadeRecipeId) == 0,
            "Different damage families cannot grant Star Jade before action completion.");
        var queuedCopy = Copy(mixed);
        Check(queuedCopy.PendingAfterActionDamageFacts.Count == 2 &&
            !ReferenceEquals(queuedCopy.PendingAfterActionDamageFacts[0], mixed.PendingAfterActionDamageFacts[0]),
            "Queued after-action facts survive serialization and remain isolated across state copies.");
        CharacterPassiveRuntime.ResolveAfterActionDamageReactions(queuedCopy, "mixed-packets");
        Check(StatusSystem.Count(queuedCopy.Player.Fighters[0], recipeId: GenshinSummonKits.StarJadeRecipeId) == 1 &&
            queuedCopy.PendingAfterActionDamageFacts.Count == 0,
            "Normal plus Additional Geo damage grants only one layer for the same enemy at action completion.");
        foreach (var dot in new[] { 0, 5000, 10000 })
        {
            ning = StableGeo("ningguang"); ning.BaseStats.Defense = 0; ning.BaseStats.DamageOverTimeDealtBp = dot;
            ning.Passive.Auras.Clear(); ning.Skills[1].Ranks[0].Effect.CoefficientBp = 35000;
            ning.Skills[1].DamageAnimation = new DamageAttackDefinition(); ning.Skills[1].Ranks[0].Effect.Attack = new DamageAttackDefinition();
            var state = GeoBattle(ning); var owner = state.Player.Fighters[0];
            StatusSystem.Apply(owner, owner.Id, owner.Side, GenshinSummonKits.CreateStarJade(), "stack-formula", null, 1, stackCount: 3);
            var start = state.Events.Count; state = Play(state, 2);
            var stackBonusBp = 3L * 4000 * (10000L + dot) / 10000;
            var effectiveCoefficientBp = 35000L * (10000L + stackBonusBp) / 10000;
            var expected = (int)(effectiveCoefficientBp * 100 * 12400 / 100000000);
            Check(state.Events.Skip(start).Where(e => e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.Card).Sum(e => e.Amount) == expected,
                "The per-layer multiplier is scaled by (1 + explicit DOT Dealt) " + dot + "; expected " + expected + "; actual " + state.Events.Skip(start).Where(e => e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.Card).Sum(e => e.Amount) + "; base " + ning.Skills[1].Ranks[0].Effect.CoefficientBp);
            Check(StatusSystem.Count(state.Player.Fighters[0], recipeId: GenshinSummonKits.StarJadeRecipeId) == 0, "Skill 2 consumes old and newly earned layers.");
        }
        for (var tier = 0; tier <= 5; tier++)
        {
            ning = StableGeo("ningguang"); ning.BaseStats.DamageOverTimeDealtBp = 5000;
            ning.Passive.Auras.Clear(); ning.UltimateTiers[tier].Effect.CoefficientBp = 50000;
            ning.UltimateDamageAnimation = new DamageAttackDefinition(); ning.UltimateTiers[tier].Effect.Attack = new DamageAttackDefinition();
            var state = GeoBattle(ning); var start = state.Events.Count; state = GeoUltimate(state, tier);
            var facts = state.Events.Skip(start).ToList();
            Check(facts.Any(e => e.Kind == BattleEventKind.StatusApplied && e.StatusRecipeId == GenshinSummonKits.StarJadeRecipeId && e.Amount == 10), "Ultimate C" + tier + " grants ten layers.");
            Check(StatusSystem.Count(state.Player.Fighters[0], recipeId: GenshinSummonKits.StarJadeRecipeId) == 0, "Ultimate C" + tier + " consumes layers.");
            var ultimateDamage = facts.Where(e => e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.Card).Sum(e => e.Amount);
            Check(ultimateDamage == 6300,
                "Ultimate applies the ten-layer multiplier scaled by (1 + 50% DOT), then the 80% Geo bonus: (500% × (1 + 10 × 40% × 150%)) × 180% = 6,300 damage at 100 ATK; actual=" + ultimateDamage +
                "; StarJade=" + string.Join(";", facts.Where(e => e.Kind == BattleEventKind.StatusApplied &&
                    e.StatusRecipeId == GenshinSummonKits.StarJadeRecipeId).Select(e => string.Join(",", e.StatusesAfter.Where(s => s.RecipeId == GenshinSummonKits.StarJadeRecipeId)
                        .Select(s => "stack=" + s.StackCount + "/policy=" + s.Recipe.Stacking + "/mod=" + s.Recipe.ElementalModifiers.SingleOrDefault(m => m.Element == ElementId.Geo)?.DamageDealtBp)))));
        }
        NingguangSkill2FormulaAudit();
        GeoShieldChecks();
        GeoNoelleChecks();
        GeoStanceEntryChecks();
    }

    private static void StarJadeHitEligibilityChecks()
    {
        var blocked = GeoBattle(StableGeo("ningguang"));
        var blocker = blocked.Opponent.Fighters[0];
        blocker.Definition.BaseStats.BlockChanceBp = 10000;
        blocker.Definition.BaseStats.BlockPowerBp = 5000;
        var start = blocked.Events.Count;
        blocked = Play(blocked, 1);
        Check(blocked.Events.Skip(start).Any(e => e.Kind == BattleEventKind.DamageApplied && e.WasBlocked && e.Amount > 0),
            "The blocked-hit case produces a reduced but nonzero damage contact.");
        Check(StatusSystem.Count(blocked.Player.Fighters[0], requiredTag: "resource.star-jade") == 1,
            "A blocked Geo hit that still deals damage is successful and grants one Star Jade.");

        var patienceNing = StableGeo("ningguang");
        patienceNing.BaseStats.PierceBp = 0;
        foreach (var rank in patienceNing.Skills.Single(s => s.Slot == 1).Ranks)
            rank.Effect.CoefficientBp = 0;
        var patience = GeoBattle(patienceNing);
        start = patience.Events.Count;
        patience = Play(patience, 1);
        Check(patience.Events.Skip(start).Any(e => e.Kind == BattleEventKind.DamageApplied && e.WasEndured && e.Amount == 0) &&
            StatusSystem.Count(patience.Player.Fighters[0], requiredTag: "resource.star-jade") == 0,
            "A Patience/endured zero-damage contact grants no Star Jade.");

        var evaded = GeoBattle(StableGeo("ningguang"));
        var evadeTarget = evaded.Opponent.Fighters[0];
        StatusSystem.Apply(evadeTarget, "evade", TeamSide.Opponent,
            new StatusRecipeDefinition { Id = "fixture.star-jade-evade", Polarity = StatusPolarity.Buff,
                EvadeAttacks = true }, "star-jade-evade", "setup", 1);
        start = evaded.Events.Count;
        evaded = Play(evaded, 1);
        Check(evaded.Events.Skip(start).Any(e => e.Kind == BattleEventKind.AttackEvaded) &&
            StatusSystem.Count(evaded.Player.Fighters[0], requiredTag: "resource.star-jade") == 0,
            "An evaded Geo attack grants no Star Jade.");

        var landed = GeoBattle(StableGeo("ningguang"));
        start = landed.Events.Count;
        landed = Play(landed, 1);
        var landedDamage = landed.Events.Skip(start).Where(e => e.Kind == BattleEventKind.DamageApplied).ToList();
        var jadeCount = StatusSystem.Count(landed.Player.Fighters[0], requiredTag: "resource.star-jade");
        Check(landedDamage.Any(e => !e.WasBlocked && e.Amount > 0) && jadeCount == 1,
            "A landed unblocked Geo hit still grants one Star Jade.");
    }

    private static void NingguangSkill2FormulaAudit()
    {
        var ning = NativeGeo("ningguang");
        // Isolate the card formula from the passive's separate Jade Screen and stack-grant triggers.
        ning.Passive = new PassiveDefinition { Id = ning.Id + ".formula-audit-passive" };
        ning.BaseStats.PierceBp = 0;
        ning.BaseStats.CritChanceBp = 0;
        var skill = ning.Skills.Single(s => s.Slot == 2);
        var effect = skill.Ranks.Single(r => r.Rank == 1).Effect;
        Check(skill.Ranks.Select(r => r.Effect.CoefficientBp).SequenceEqual(new[] { 15000, 24000, 35000 }),
            "Saved Ningguang Skill 2 base coefficients are 150%, 240%, and 350% across its three ranks.");
        Check(effect.CoefficientBp == 15000 && effect.DamageElement == ElementId.Geo && effect.DamageHitCount == 3,
            "Rank 1 is Geo damage with a 150% total coefficient split into three hits.");
        Check(effect.SourceStackRecipeId == GenshinSummonKits.StarJadeRecipeId &&
            effect.SourceStackDamageBp == 4000 && effect.SourceStackDotScaleBp == 10000 && effect.ConsumeSourceStacks,
            "Saved Skill 2 looks up the same Star Jade ID that the passive grants, consumes all layers, and applies a 40%-per-layer multiplier scaled by (1 + explicit DOT Dealt).");
        Check(ning.BaseStats.DamageOverTimeDealtBp == 0,
            "The saved Ningguang definition has 0% DOT Dealt, which preserves the baseline 40%-per-layer multiplier.");

        var state = GeoBattle(ning);
        var noStackState = Play(Copy(state), 2, rank: 1);
        var noStackHits = noStackState.Events.Where(e => e.Kind == BattleEventKind.DamageApplied &&
            e.DamageOrigin == ElementalDamageOrigin.Card).Select(e => e.Amount).ToList();
        var stackedState = Copy(state);
        var owner = stackedState.Player.Fighters[0];
        StatusSystem.Apply(owner, owner.Id, owner.Side, GenshinSummonKits.CreateStarJade(),
            "skill2-formula-audit", null, 1, stackCount: 10);
        var fullStackState = Play(stackedState, 2, rank: 1);
        var fullStackHits = fullStackState.Events.Where(e => e.Kind == BattleEventKind.DamageApplied &&
            e.DamageOrigin == ElementalDamageOrigin.Card).Select(e => e.Amount).ToList();
        var baseline = noStackHits.Sum();
        var boosted = fullStackHits.Sum();
        var expected = (int)((long)baseline * 5 * 18000 / 10000);
        Check(Math.Abs(boosted - expected) <= Math.Max(3, fullStackHits.Count),
            "With 10 layers and 0% DOT Dealt, Skill 2 keeps the 400% layer bonus (5x card coefficient) plus 80% Geo DMG: base=" + baseline +
            "; boosted=" + boosted + "; expected=" + expected + "; packets=" + string.Join(",", fullStackHits));
        Check(fullStackHits.Count == 3 && fullStackHits[0] < boosted &&
            StatusSystem.Count(fullStackState.Player.Fighters[0], recipeId: GenshinSummonKits.StarJadeRecipeId) == 0,
            "Damage is shown as three smaller hit packets, then Skill 2 consumes all ten layers.");
        var dotNing = NativeGeo("ningguang");
        dotNing.Passive = new PassiveDefinition { Id = dotNing.Id + ".formula-audit-passive" };
        dotNing.BaseStats.DamageOverTimeDealtBp = 10000;
        dotNing.BaseStats.PierceBp = 0;
        dotNing.BaseStats.CritChanceBp = 0;
        var dotState = GeoBattle(dotNing);
        var dotBaseline = Play(Copy(dotState), 2, rank: 1).Events.Where(e => e.Kind == BattleEventKind.DamageApplied &&
            e.DamageOrigin == ElementalDamageOrigin.Card).Sum(e => e.Amount);
        var dotStacked = Copy(dotState);
        var dotOwner = dotStacked.Player.Fighters[0];
        StatusSystem.Apply(dotOwner, dotOwner.Id, dotOwner.Side, GenshinSummonKits.CreateStarJade(),
            "skill2-formula-audit-dot", null, 1, stackCount: 10);
        var dotBoostedState = Play(dotStacked, 2, rank: 1);
        var dotBoosted = dotBoostedState.Events.Where(e => e.Kind == BattleEventKind.DamageApplied &&
            e.DamageOrigin == ElementalDamageOrigin.Card).Sum(e => e.Amount);
        var dotAttack = StatusSystem.GetEffectiveStats(dotOwner).Attack;
        var dotExpected = (int)((long)dotAttack * 135000 * 18000 / 100000000); // 150% × (1 + 10 × 40% × 200%) × 180% Geo.
        Console.WriteLine("Skill 2 R1 sample at 490 ATK vs 0 DEF: no layers=" + baseline + " [" + string.Join(",", noStackHits) +
            "], 10 layers/0% DOT=" + boosted + " [" + string.Join(",", fullStackHits) +
            "], 10 layers/100% DOT=" + dotBoosted + " [" + string.Join(",", dotBoostedState.Events
                .Where(e => e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.Card).Select(e => e.Amount)) + "].");
        Check(Math.Abs(dotBoosted - dotExpected) <= Math.Max(3, dotBoostedState.Events.Count(e =>
            e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.Card)),
            "At 100% DOT Dealt, ten layers double their 400% stack multiplier before applying it to the card coefficient: base=" + dotBaseline +
            "; boosted=" + dotBoosted + "; expected=" + dotExpected + "; packets=" + string.Join(",", dotBoostedState.Events
                .Where(e => e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.Card).Select(e => e.Amount)) + ".");

        var halfDotNing = NativeGeo("ningguang");
        halfDotNing.Passive = new PassiveDefinition { Id = halfDotNing.Id + ".formula-audit-passive" };
        halfDotNing.BaseStats.DamageOverTimeDealtBp = 5000;
        halfDotNing.BaseStats.PierceBp = 0;
        halfDotNing.BaseStats.CritChanceBp = 0;
        halfDotNing.BaseStats.ElementalModifiers ??= new List<ElementalModifierDefinition>();
        halfDotNing.BaseStats.ElementalModifiers.RemoveAll(m => m.Element == ElementId.Geo);
        halfDotNing.BaseStats.ElementalModifiers.Add(new ElementalModifierDefinition { Element = ElementId.Geo, DamageDealtBp = 1200 });
        var halfDotState = GeoBattle(halfDotNing);
        var halfDotOwner = halfDotState.Player.Fighters[0];
        StatusSystem.Apply(halfDotOwner, halfDotOwner.Id, halfDotOwner.Side, GenshinSummonKits.CreateStarJade(),
            "skill2-formula-audit-half-dot", null, 1, stackCount: 8);
        var halfDotResult = Play(halfDotState, 2, rank: 1);
        var halfDotDamage = halfDotResult.Events.Where(e => e.Kind == BattleEventKind.DamageApplied &&
            e.DamageOrigin == ElementalDamageOrigin.Card).Sum(e => e.Amount);
        var halfDotExpected = (int)((long)StatusSystem.GetEffectiveStats(halfDotOwner).Attack * 87000 * 17600 / 100000000);
        Check(halfDotDamage == halfDotExpected,
            "At 8 layers and 50% DOT Dealt, Skill 2 uses 150% × (1 + 8 × 40% × 150%) × 176% Geo; expected=" + halfDotExpected + "; actual=" + halfDotDamage + ".");

        var dotUltimateNing = NativeGeo("ningguang");
        dotUltimateNing.Passive = new PassiveDefinition { Id = dotUltimateNing.Id + ".formula-audit-passive" };
        dotUltimateNing.BaseStats.DamageOverTimeDealtBp = 5000;
        dotUltimateNing.BaseStats.PierceBp = 0;
        dotUltimateNing.BaseStats.CritChanceBp = 0;
        var dotUltimateState = GeoUltimate(GeoBattle(dotUltimateNing));
        var dotUltimateDamage = dotUltimateState.Events.Where(e => e.Kind == BattleEventKind.DamageApplied &&
            e.DamageOrigin == ElementalDamageOrigin.Card).Sum(e => e.Amount);
        var dotUltimateAttack = StatusSystem.GetEffectiveStats(dotUltimateState.Player.Fighters[0]).Attack;
        var dotUltimateExpected = (int)((long)dotUltimateAttack * 350000 * 18000 / 100000000);
        Check(dotUltimateDamage == dotUltimateExpected,
            "The ten-stack Ultimate applies its 500% base coefficient × (1 + 10 × 40% × 150%) × 180% Geo; expected=" + dotUltimateExpected + "; actual=" + dotUltimateDamage + ".");
    }

    private static void GeoStanceEntryChecks()
    {
        for (var rank = 1; rank <= 3; rank++)
        {
            var noelle = StableGeo("noelle"); noelle.BaseStats.Attack = 9000;
            var ning = StableGeo("ningguang");
            var enemies = new[] { Character("entry-a", 100000), Character("entry-b", 100000), Character("entry-c", 100000) };
            var state = BattleEngine.Create("stance-entry-r" + rank, new[] { noelle, ning }, null, enemies, null, 917, TeamSide.Player);
            state.Player.Fighters.ForEach(f => f.Health = 5000);
            var before = Copy(state); var start = state.Events.Count;
            state = Play(state, 2, rank, state.Player.Fighters[0].Id);
            var entryId = noelle.Id + ".skill2-entry-geo.r" + rank;
            var hits = state.Events.Skip(start).Where(e => e.Kind == BattleEventKind.DamageApplied && e.EffectId == entryId).ToList();
            Check(hits.Count == 3 && hits.Select(e => e.TargetId).Distinct().Count() == 3,
                "Stance entry R" + rank + " hits each of three enemies exactly once.");
            Check(hits.All(e => e.Amount == rank * 100 && e.DamageElement == ElementId.Geo && e.DamageOrigin == ElementalDamageOrigin.Card),
                "Stance entry R" + rank + " scales from 100 DEF at " + rank * 100 + "% rather than 9000 ATK.");
            Check(state.Player.Fighters.All(f => f.Shield == 600), "Stance shields are already active for entry damage.");
            Check(StatusSystem.Count(state.Player.Fighters[1], recipeId: GenshinSummonKits.StarJadeRecipeId) == 3,
                "Noelle's stance-entry AoE grants Ningguang three Star Jade.");
            Check(state.Events.Skip(start).Count(e => e.Kind == BattleEventKind.HealApplied && e.SourceId == state.Player.Fighters[0].Id) == 6,
                "Stance-entry hits activate shielded team healing once per target.");
            GeoReplay(before, state, start);
            start = state.Events.Count; state = Pass(state);
            Check(!state.Events.Skip(start).Any(e => e.Kind == BattleEventKind.DamageApplied && e.EffectId == entryId),
                "The stance-entry AoE never repeats on turn ticks.");
            start = state.Events.Count; state = Play(state, 2, rank, state.Player.Fighters[0].Id);
            Check(state.Events.Skip(start).Count(e => e.Kind == BattleEventKind.DamageApplied && e.EffectId == entryId) == 3 &&
                state.Player.Fighters.All(f => f.Shield == 600), "Recasting fires one new AoE and replaces linked shields without duplicating capacity. Hits=" + state.Events.Skip(start).Count(e => e.Kind == BattleEventKind.DamageApplied && e.EffectId == entryId) + "; shields=" + string.Join(",", state.Player.Fighters.Select(f => f.Shield + ":" + string.Join("/", f.Statuses.Instances.Select(s => s.RecipeId + "=" + s.ShieldRemaining)))));
        }
        var lethal = BattleEngine.Create("stance-entry-lethal", new[] { StableGeo("noelle") }, null,
            new[] { Character("entry-fragile", 50) }, null, 917, TeamSide.Player);
        lethal = Play(lethal, 2, targetId: lethal.Player.Fighters[0].Id);
        Check(lethal.Winner == TeamSide.Player && !lethal.Opponent.Fighters[0].IsAlive,
            "Damage attached to a stance finalizes defeat and battle outcome.");
        var crystal = GeoBattle(StableGeo("noelle"));
        crystal.Opponent.Fighters[0].ElementStatuses.Apply(ElementId.Hydro, crystal.Player.Fighters[0].Id, "entry-hydro");
        crystal = Play(crystal, 2, targetId: crystal.Player.Fighters[0].Id);
        Check(crystal.Player.Fighters[0].Shield == 630 && crystal.Events.Any(e => e.Kind == BattleEventKind.ElementalReactionTriggered &&
            e.ElementalReaction == ElementalReactionId.Crystallize), "Stance-entry Geo uses the shared Crystallize reaction and adds its shield.");
    }

    private static void JadeScreenEfficiencyCheck()
    {
        var state = GeoBattle(StableGeo("ningguang"), StableGeo("noelle"));
        var owner = state.Player.Fighters[0]; var target = state.Player.Fighters[1];
        Check(StatusSystem.GetShieldEfficiencyBp(owner) == 15000 && StatusSystem.GetShieldEfficiencyBp(target) == 15000, "Noelle grants team +50% shield efficiency.");
        var screen = state.Entities.Single(); var capacity = screen.Capacity;
        var policy = StatusSystem.BuildDamagePolicy(state.Opponent.Fighters[0], target, DamageFamily.Normal);
        var result = Contact(state, state.Opponent.Fighters[0], target, capacity * 3 / 2 + 100, policy);
        Check(result.ConstructAbsorbed == capacity * 3 / 2 && result.HealthLost == 100 && state.Entities.Count == 0, "Jade Screen spends capacity at 150% efficiency with exact overflow.");
        Check(owner.Statuses.Instances.Any(s => s.RecipeId == screen.Definition.DepletedStatus.Id), "Shield depletion grants Geo reward.");
    }

    private static void GeoShieldChecks()
    {
        JadeScreenEfficiencyCheck();
        var state = GeoBattle(StableGeo("ningguang"), StableGeo("noelle"));
        var screen = state.Entities.Single();
        var result = default(DamageResult);
        foreach (var cause in new[] { BattleEntityRemovalCause.Expired, BattleEntityRemovalCause.Replaced, BattleEntityRemovalCause.OwnerDefeated })
        {
            state = GeoBattle(StableGeo("ningguang"), StableGeo("noelle"), Character("non-geo"));
            var before = Copy(state); var start = state.Events.Count; screen = state.Entities.Single();
            BattleEntitySystem.Remove(state, screen.Id, cause);
            Check(state.Player.Fighters.Take(2).All(f => f.Statuses.Instances.Any(s => s.RecipeId == screen.Definition.DepletedStatus.Id) == (cause == BattleEntityRemovalCause.Expired)),
                "Configured reward removal cause " + cause);
            Check(!state.Player.Fighters[2].Statuses.Instances.Any(s => s.RecipeId == screen.Definition.DepletedStatus.Id), "Non-Geo ally never receives Geo expiry reward.");
            GeoReplay(before, state, start);
        }
        state = GeoBattle(StableGeo("noelle")); var target = state.Player.Fighters[0];
        target.Shield = 100;
        result = DamageResolver.Resolve(new DamagePacket { BaseAmount = 160, Policy = StatusSystem.BuildDamagePolicy(state.Opponent.Fighters[0], target, DamageFamily.Normal) },
            new StatBlock(), new StatBlock(), target.Health, target.Shield, 9999, 9999);
        Check(result.ShieldLost == 100 && result.ShieldAbsorbed == 150 && result.HealthLost == 10, "Personal shield efficiency shares exact allocation semantics.");
    }

    private static void GeoNoelleChecks()
    {
        var state = GeoBattle(StableGeo("noelle"), Character("heal-ally"));
        state.Player.Fighters.ForEach(f => f.Health = 5000);
        var before = Copy(state); var start = state.Events.Count; state = Play(state, 2, targetId: state.Player.Fighters[0].Id);
        Check(state.Player.Fighters.All(f => f.Shield == 600 && f.Statuses.Instances.Any(s => !string.IsNullOrEmpty(s.ParentInstanceId))), "Skill 2 grants team shields linked to owner's stance.");
        GeoReplay(before, state, start);
        var owner = state.Player.Fighters[0];
        var cancel = state.Opponent.Fighters[0].Definition.Skills[0]; cancel.Category = CardCategory.Debuff;
        foreach (var rank in cancel.Ranks) rank.Effect = new EffectDefinition { Kind = EffectKind.RemoveStance, Target = EffectTargetScope.SelectedEnemy };
        before = Copy(state); start = state.Events.Count;
        state = Play(state, 1, targetId: owner.Id);
        Check(state.Player.Fighters.All(f => f.Shield == 0 && !f.Statuses.Instances.Any(s => s.RecipeId.EndsWith("stance-team-shield"))), "Breaking owner stance removes the entire team's child shields. " + string.Join("|", state.Player.Fighters.Select(f => f.Id + ":shield=" + f.Shield + ":" + string.Join(",", f.Statuses.Instances.Select(s => s.RecipeId + ":" + s.ParentFighterId + ":" + s.ParentInstanceId)))) + "; " + string.Join("|", state.Events.Skip(start).Select(e => e.Kind + ":" + e.SourceId + ":" + e.TargetId + ":" + e.Message)));
        Check(!state.Events.Skip(start).Any(e => e.Kind == BattleEventKind.StatusRemoved && e.Message == "Parent stance ended."),
            "Linked status cleanup no longer emits the floating 'Parent Ended' label.");
        GeoReplay(before, state, start);

        state = GeoBattle(StableGeo("noelle"), Character("heal-ally"));
        state.Player.Fighters.ForEach(f => f.Health = 5000); state.Player.Fighters[0].Shield = 1000;
        start = state.Events.Count; state = Play(state, 1);
        var damage = state.Events.Skip(start).Where(e => e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.Card).Sum(e => e.Amount);
        var heals = state.Events.Skip(start).Where(e => e.Kind == BattleEventKind.HealApplied).ToList();
        Check(heals.Count == 2 && heals.All(e => e.Amount == damage / 10 + 25), "One combined heal per ally: 10% action damage + 25% source DEF, including a multi-hit card.");
        state = GeoBattle(StableGeo("noelle"), Character("unshielded-ally"));
        state.Player.Fighters.ForEach(f => f.Health = 5000); start = state.Events.Count; state = Play(state, 1);
        Check(!state.Events.Skip(start).Any(e => e.Kind == BattleEventKind.HealApplied), "Unshielded attacks never activate the shielded heal.");
        state = GeoBattle(StableGeo("noelle"), StableGeo("ningguang"));
        state.Player.Fighters.ForEach(f => f.Health = 5000); start = state.Events.Count; state = Play(state, 1);
        Check(state.Player.Fighters[0].Shield == 0 && state.Events.Skip(start).Count(e => e.Kind == BattleEventKind.HealApplied) == 2,
            "An active Jade Screen qualifies as a shield for Noelle's healing even without a personal barrier.");

        var enemy = Character("threshold-enemy", 100000); enemy.BaseStats.Attack = 1100;
        state = BattleEngine.Create("threshold", new[] { StableGeo("noelle"), Character("threshold-ally") }, null,
            new[] { enemy }, null, 917, TeamSide.Opponent);
        state.Player.Fighters[1].Health = 5000;
        before = Copy(state); start = state.Events.Count; state = Play(state, 1, targetId: state.Player.Fighters[1].Id);
        Check(state.Player.Fighters[1].Health == 3900 && state.Player.Fighters.All(f => f.Shield == 300), "Crossing 40% HP during an attack activates source-DEF team barrier immediately.");
        GeoReplay(before, state, start);
        state = Pass(state); start = state.Events.Count; state = Play(state, 1, targetId: state.Player.Fighters[1].Id);
        Check(!state.Events.Skip(start).Any(e => e.Kind == BattleEventKind.StatusApplied && e.StatusRecipeId.EndsWith("passive-team-barrier")), "Emergency barrier is once per battle.");

        enemy = Character("multi-threshold", 100000); enemy.BaseStats.Attack = 1200;
        enemy.Skills[0].DamageAnimation = new DamageAttackDefinition { HitCount = 2 };
        foreach (var rank in enemy.Skills[0].Ranks) rank.Effect.Attack = new DamageAttackDefinition { HitCount = 2 };
        state = BattleEngine.Create("multi-threshold", new[] { StableGeo("noelle"), Character("threshold-ally") }, null,
            new[] { enemy }, null, 917, TeamSide.Opponent);
        state.Player.Fighters[1].Health = 4500;
        state = Play(state, 1, targetId: state.Player.Fighters[1].Id);
        Check(state.Player.Fighters[1].Health == 3750 && state.Player.Fighters[1].Shield == 0 && state.Player.Fighters[0].Shield == 300,
            "Emergency barrier activates between hits at 3900 HP and absorbs 450 of the next 600 damage.");
        enemy = Character("fatal-threshold", 100000); enemy.BaseStats.Attack = 5000;
        state = BattleEngine.Create("fatal-threshold", new[] { StableGeo("noelle"), Character("threshold-ally") }, null,
            new[] { enemy }, null, 917, TeamSide.Opponent);
        state.Player.Fighters[1].Health = 4500; state = Play(state, 1, targetId: state.Player.Fighters[1].Id);
        Check(!state.Player.Fighters[1].IsAlive && state.Player.Fighters[0].Shield == 0,
            "An already fatal hit does not grant a posthumous low-HP barrier.");

        state = GeoBattle(StableGeo("noelle")); start = state.Events.Count; state = GeoUltimate(state);
        var ultimateDamage = state.Events.Skip(start).Where(e => e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.Card).ToList();
        Check(ultimateDamage.Count > 0 && ultimateDamage.All(e => e.DamageElement == ElementId.Geo), "Execution Girl infuses Ultimate damage before its first hit.");
        Check(ultimateDamage.Sum(e => e.Amount) == 360 && StatusSystem.GetEffectiveStats(state.Player.Fighters[0]).Attack == 200,
            "Execution Girl grants 100 DEF as flat ATK; the authored DEF-scaled Ultimate receives +20% Geo damage. Damage=" + ultimateDamage.Sum(e => e.Amount) +
            "; ATK=" + StatusSystem.GetEffectiveStats(state.Player.Fighters[0]).Attack);
        state = Pass(state); start = state.Events.Count; state = Play(state, 1);
        Check(state.Events.Skip(start).Where(e => e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.Card).All(e => e.DamageElement == ElementId.Geo), "Execution Girl infuses subsequent originally physical attacks.");
        var jsonCopy = Copy(state);
        Check(StatusSystem.ResolveDamageElement(jsonCopy.Player.Fighters[0], ElementId.Pyro) == ElementId.Geo, "Infusion survives snapshot serialization and replaces an authored element.");
        for (var turns = 0; turns < 8 && StatusSystem.ResolveDamageElement(state.Player.Fighters[0], ElementId.None) == ElementId.Geo; turns++) state = Pass(state);
        Check(StatusSystem.ResolveDamageElement(state.Player.Fighters[0], ElementId.None) == ElementId.None, "Infusion ends with the authored status lifetime.");

        state = GeoBattle(StableGeo("noelle"));
        state.Opponent.Fighters[0].ElementStatuses.Apply(ElementId.Hydro, state.Player.Fighters[0].Id, "crystal-fuel");
        state = GeoUltimate(state);
        owner = state.Player.Fighters[0];
        var crystalShield = state.Events.First(e => e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.Card).HealthLost * 3 / 10;
        Check(owner.Shield == crystalShield && crystalShield > 0 && owner.Statuses.Instances.Any(s => s.RecipeId == "status.reaction.crystallize"), "Infused Geo triggers Crystallize through the existing reaction definition.");
        var crystalHit = Contact(state, state.Opponent.Fighters[0], owner, crystalShield * 3 / 2,
            StatusSystem.BuildDamagePolicy(state.Opponent.Fighters[0], owner, DamageFamily.Normal));
        Check(crystalHit.ShieldLost == crystalShield && crystalHit.HealthLost == 0, "Noelle's efficiency increases Crystallize absorption by 50%.");

        var invalid = GenshinSummonKits.CreateStarJade(); invalid.DamageInfusionElement = (ElementId)999;
        Check(EffectRecipeValidator.Validate(new[] { invalid }, null).Count > 0, "Invalid infusion authoring is rejected.");
        Check(EffectRecipeValidator.ValidateValue(new EffectValueDefinition { AdditiveSourceStatCoefficientBp = -1 }).Count > 0,
            "Invalid additive healing coefficients are rejected.");
    }
}
