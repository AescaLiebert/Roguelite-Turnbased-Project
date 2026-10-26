using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;

internal static partial class Program
{
    private static StatusRecipeDefinition RazorSigil(CharacterDefinition kit)
    {
        var rule = kit.Passive.Reactions.Single(r => r.Id.EndsWith("electro-sigil-stack"));
        return rule.Commands.Concat(GeoCommands(rule.Actions)).Single(c =>
            c.Effect?.Kind == CardEffectOperationKind.ApplyStatus).Effect.Status.InlineRecipe;
    }

    private static CharacterDefinition Razor(bool critical = false, int hits = 1)
    {
        var kit = NativeGeo("razor");
        kit.BaseStats = new StatBlock { MaxHealth = 10000, Attack = 1000, Defense = 0,
            CritChanceBp = critical ? 10000 : 0, CritDamageBp = 20000, BlockChanceBp = 0 };
        kit.StatGrowth = new CharacterStatGrowth();
        kit.UltimateTargetScope = EffectTargetScope.Self;
        // Isolate the passive/form rules from the two existing skill multipliers and debuff riders.
        foreach (var skill in kit.Skills)
        {
            skill.Category = CardCategory.Attack;
            skill.TargetScope = EffectTargetScope.SelectedEnemy;
            skill.DamageAnimation = new DamageAttackDefinition { HitCount = hits };
            foreach (var rank in skill.Ranks) rank.Effect = new EffectDefinition { Kind = EffectKind.Damage,
                Target = EffectTargetScope.SelectedEnemy, Scaling = StatScaling.Attack, CoefficientBp = 10000,
                Attack = new DamageAttackDefinition { HitCount = hits } };
        }
        return kit;
    }

    private static BattleState RazorBattle(bool critical = false, int hits = 1) => BattleEngine.Create(
        "razor-checks", new[] { Razor(critical, hits) }, null, new[] { Character("target", 1000000) }, null, 917, TeamSide.Player);

    private static void RazorKitChecks()
    {
        const string prefix = "Assets/Project/Data/Character/Pre-Release_Phase/PR_Genshin-Impact/razor";
        var native = NativeGeo("razor");
        var editable = ReadAsset<StudioDocument>(prefix + ".asset", "studioAuthoringJson");
        editable.AuthoredCharacter = native.Clone(); editable.LegacyCharacter = native.Clone();
        var sigilId = RazorSigil(native).Id;
        var wolfId = native.UltimateTiers[0].Effect.StatusRecipe.Id;
        var physicalId = editable.Actions.Single(a => a.Kind == StudioActionKind.Command &&
            a.Command?.EffectBinding == PassiveEffectBindingField.StatusStackCount).Command.Effect.Status.InlineRecipe.Id;
        var compiled = StudioCompiler.Compile(editable);
        Check(compiled.Success, "Persisted Razor Studio document compiles: " + string.Join(";", compiled.Diagnostics.Select(d => d.Message)));
        var imported = StudioDocumentService.ImportCharacter(native);
        StudioDocumentService.BeginKitEditing(imported); StudioPassiveEditing.ImportReactions(imported);
        Check(imported.CompatibilityReasons.Count == 0 && imported.Rules.Count == 3,
            "All three character rules are editable without unsupported compatibility fallbacks.");
        Check(!native.ReviewNotes.Any(n => n.Contains("not exposed")), "Obsolete unsupported-kit review note is removed.");
        Check(!native.Passive.Auras.Any() && !native.Passive.Reactions.Any(r => r.Id.EndsWith("skill-heal")),
            "The old counter aura and unconditional heal are removed.");

        var state = RazorBattle();
        state.Player.Fighters[0].Health = 4000;
        state = Play(state, 1);
        Check(StatusSystem.Count(state.Player.Fighters[0], recipeId: sigilId) == 0,
            "Attacking a target without Electro grants no Sigil.");
        Check(state.Player.Fighters[0].Health == 4000, "Ordinary skills do not heal Razor outside wolf form.");

        foreach (var critical in new[] { false, true })
        {
            state = RazorBattle(critical, hits: 3);
            state.Opponent.Fighters[0].ElementStatuses.Apply(ElementId.Electro, "fixture", "electro");
            state = Play(state, 1);
            var actor = state.Player.Fighters[0];
            Check(StatusSystem.Count(actor, recipeId: sigilId) == 1,
                "A multi-hit attack against Electro grants exactly one Sigil. Actual=" + StatusSystem.Count(actor, recipeId: sigilId) +
                "; " + string.Join("|", state.Events.Where(e => e.Kind == BattleEventKind.StatusApplied).Select(e => e.StatusRecipeId + ":" + e.Message)));
            Check(StatusSystem.GetEffectiveStats(actor).Attack == 1100, "One Sigil grants +10% base Attack.");
            Check(state.Events.Count(e => e.Kind == BattleEventKind.PowerGaugeChanged &&
                e.EffectId == GenshinRazorKit.CharacterId + ".electro-critical-gauge") == (critical ? 1 : 0),
                "Only a critical Electro attack grants one passive gauge activation.");
            Check(state.Events.Where(e => e.Kind == BattleEventKind.PowerGaugeChanged &&
                e.EffectId == GenshinRazorKit.CharacterId + ".electro-critical-gauge").All(e => e.Amount == 1),
                "The critical passive grants exactly one gauge point per activation.");
        }

        // An existing aura qualifies even when this attack consumes it in a reaction.
        state = RazorBattle(true);
        state.Opponent.Fighters[0].ElementStatuses.Apply(ElementId.Electro, "fixture", "fuel");
        state.Player.Fighters[0].Definition.Skills[0].Ranks[0].Effect.DamageElement = ElementId.Pyro;
        state = Play(state, 1);
        Check(StatusSystem.Count(state.Player.Fighters[0], recipeId: sigilId) == 1,
            "Electro qualification is checked on contact before reaction fuel is consumed.");

        // Applying Electro for the first time does not pretend the target already had Electro.
        state = RazorBattle();
        state.Player.Fighters[0].Definition.Skills[0].Ranks[0].Effect.DamageElement = ElementId.Electro;
        state = Play(state, 1);
        Check(StatusSystem.Count(state.Player.Fighters[0], recipeId: sigilId) == 0,
            "A first Electro application does not retroactively trigger the passive.");

        foreach (var tier in Enumerable.Range(0, 6))
        {
            state = RazorBattle();
            var sigil = RazorSigil(native);
            var actor = state.Player.Fighters[0];
            StatusSystem.Apply(actor, actor.Id, actor.Side, sigil, "sigils", null, 1, stackCount: 12);
            Check(StatusSystem.GetEffectiveStats(actor).Attack == 2200, "Sigils have no undocumented ten-stack cap.");
            actor.Health = 4000;
            var replayBefore = state.Clone(); var eventStart = state.Events.Count;
            state = GeoUltimate(state, tier);
            actor = state.Player.Fighters[0];
            Check(StatusSystem.Count(actor, recipeId: sigilId) == 0, "Ultimate consumes every Electro Sigil.");
            Check(StatusSystem.GetEffectiveStats(actor).Attack == 1250 && StatusSystem.GetEffectiveStats(actor).MaxHealth == 12500,
                "Wolf form grants exactly +25% Basic Stats after Sigils are removed.");
            Check(actor.Health == (tier == 5 ? 6875 : 5000), "Only LV.5 heals once for 15% of current maximum HP on activation (Basic Stats preserves HP ratio). Actual=" + actor.Health + "; tier=" + tier);
            var physical = new DamagePolicy(); var electro = new DamagePolicy();
            ElementalReactionRules.ApplyElementPolicy(physical, ElementId.None, actor, state.Opponent.Fighters[0], state.ElementalRules);
            ElementalReactionRules.ApplyElementPolicy(electro, ElementId.Electro, actor, state.Opponent.Fighters[0], state.ElementalRules);
            Check(physical.ElementFactorBp == 34000 && electro.ElementFactorBp == 10000 &&
                StatusSystem.Count(actor, recipeId: physicalId) == 12,
                "Twelve consumed Sigils grant twelve +20% buffs (+240%), applying only to physical damage.");
            Check(actor.Statuses.Instances.Single(s => s.RecipeId == wolfId).RemainingDuration == 4,
                "Casting turn does not consume one of the four form turns.");
            GeoReplay(replayBefore, state, eventStart);
            var saved = Copy(state); var cloned = state.Clone();
            Check(saved.Player.Fighters[0].Statuses.Instances.Single(s => s.RecipeId == wolfId).Recipe.Reactions.Count == 1 &&
                cloned.Player.Fighters[0].Statuses.Instances.Single(s => s.RecipeId == wolfId).Recipe.CardDisableImmunityMask != CardCategoryMask.None,
                "Snapshots and clones preserve form reactions and immunity.");

            foreach (var mask in new[] { CardCategoryMask.Attack, CardCategoryMask.Debuff, CardCategoryMask.Buff,
                CardCategoryMask.Recovery, CardCategoryMask.Stance, CardCategoryMask.Ultimate,
                CardCategoryMask.RankTwoOrThree, CardCategoryMask.CardEffects, CardCategoryMask.AllCards })
            {
                var result = StatusSystem.Apply(actor, "enemy", TeamSide.Opponent,
                    new StatusRecipeDefinition { Id = "disable-" + mask, Polarity = StatusPolarity.Debuff,
                        Behavior = StatusBehavior.Disable, DisableMask = mask }, "disable", null, 10);
                Check(!result.Accepted, "Wolf form rejects card-disable mask " + mask);
            }
            Check(StatusSystem.Apply(actor, "enemy", TeamSide.Opponent, new StatusRecipeDefinition {
                Id = "ordinary-debuff", Polarity = StatusPolarity.Debuff, Behavior = StatusBehavior.Stat }, "debuff", null, 11).Accepted,
                "Wolf form does not grant blanket debuff immunity.");
            state = Pass(state); // Opponent turn -> player turn.
            eventStart = state.Events.Count; var health = state.Player.Fighters[0].Health;
            state = Play(state, 1);
            var packets = state.Events.Skip(eventStart).Where(e => e.Kind == BattleEventKind.DamageApplied &&
                e.SourceId == state.Player.Fighters[0].Id).ToList();
            var primary = packets.Where(e => e.DamageFamily == DamageFamily.Normal).Sum(e => e.Amount);
            var follow = packets.Where(e => e.DamageFamily == DamageFamily.Additional).ToList();
            Check(follow.Count == 1 && follow[0].DamageElement == ElementId.Electro && follow[0].Amount == primary * (tier == 5 ? 50 : 30) / 100,
                "Wolf attacks create one nonrecursive Electro packet at the correct tier percentage.");
            Check(state.Player.Fighters[0].Health == health, "Skills during wolf form do not repeat the ultimate heal.");
            Check(follow[0].EffectOrigin == EffectOrigin.SkillGrantedStatus, "The ultimate-granted status owns the Electro packet.");
            for (var turns = 0; turns < 3; turns++) { state = Pass(state); state = Pass(state); }
            Check(StatusSystem.Count(state.Player.Fighters[0], recipeId: wolfId) == 0 &&
                StatusSystem.Count(state.Player.Fighters[0], recipeId: physicalId) == 0,
                "Wolf form and physical bonus expire after four complete owner turns.");
            Check(StatusSystem.IsCardUseBlocked(state.Player.Fighters[0], CardCategory.Attack, 1, false) == false,
                "Expiry leaves no stale card lockout.");
            actor = state.Player.Fighters[0];
            Check(StatusSystem.Apply(actor, "enemy", TeamSide.Opponent, new StatusRecipeDefinition {
                Id = "expired-disable", Polarity = StatusPolarity.Debuff, Behavior = StatusBehavior.Disable,
                DisableMask = CardCategoryMask.Attack }, "expired-disable", null, 20).Accepted &&
                StatusSystem.IsCardUseBlocked(actor, CardCategory.Attack, 1, false),
                "Card-disable immunity ends with the form.");
        }

        foreach (var sigils in new[] { 0, 1, 3 })
        {
            state = RazorBattle();
            var actor = state.Player.Fighters[0];
            // Exercise the saved Studio action graph, including its consumed-layer binding.
            actor.Definition.Passive = compiled.Character.Passive.Clone();
            if (sigils > 0) StatusSystem.Apply(actor, actor.Id, actor.Side,
                RazorSigil(native),
                "conversion-sigils", null, 1, stackCount: sigils);
            var before = state.Clone(); var start = state.Events.Count;
            state = GeoUltimate(state);
            actor = state.Player.Fighters[0];
            var buffs = actor.Statuses.Instances.Where(s => s.RecipeId == physicalId).ToList();
            Check(buffs.Count == sigils && buffs.All(s => s.Recipe.PhysicalDamageDealtBp == 2000 && s.RemainingDuration == 4),
                sigils + " consumed Sigils grant exactly " + sigils + " independent +20% buffs for four turns.");
            var policy = new DamagePolicy();
            ElementalReactionRules.ApplyElementPolicy(policy, ElementId.None, actor, state.Opponent.Fighters[0], state.ElementalRules);
            Check(policy.ElementFactorBp == 10000 + sigils * 2000, "Physical bonus scales per consumed Sigil, including zero.");
            Check(StatusSystem.Count(actor, recipeId: sigilId) == 0, "Conversion removes all source Sigils.");
            var consumptionFeedback = state.Events.Skip(start).Where(e =>
                e.Kind == BattleEventKind.StatusRemoved && e.Amount == sigils).ToList();
            Check(sigils == 0 ? consumptionFeedback.Count == 0 :
                consumptionFeedback.Count == 1 && consumptionFeedback[0].Message == "Stack Consumed",
                "Electro Sigil consumption uses the same concise label as Star Jade, with no internal status ID.");
            GeoReplay(before, state, start);
        }

        state = RazorBattle();
        var disabledActor = state.Player.Fighters[0];
        var oldDisable = new StatusRecipeDefinition { Id = "pre-wolf-attack-disable", Polarity = StatusPolarity.Debuff,
            Behavior = StatusBehavior.Disable, DisableMask = CardCategoryMask.Attack, DefaultDuration = 3 };
        Check(StatusSystem.Apply(disabledActor, "enemy", TeamSide.Opponent, oldDisable,
            "existing-disable", null, 1).Accepted, "An Attack disable can be applied before wolf form.");
        Check(StatusSystem.IsCardUseBlocked(disabledActor, CardCategory.Attack, 1, false) &&
            !StatusSystem.IsCardUseBlocked(disabledActor, CardCategory.Ultimate, 1, true),
            "The existing Attack disable blocks attacks while still allowing the ultimate.");
        state = GeoUltimate(state);
        disabledActor = state.Player.Fighters[0];
        Check(StatusSystem.Count(disabledActor, recipeId: wolfId) == 1 &&
            StatusSystem.IsCardUseBlocked(disabledActor, CardCategory.Attack, 1, false),
            "Casting ultimate does not suppress an existing disable.");
        Check(disabledActor.Statuses.Instances.Single(s => s.RecipeId == oldDisable.Id).RemainingDuration == 2,
            "Existing disable duration advances normally on the casting turn.");
        Check(!StatusSystem.Apply(disabledActor, "enemy", TeamSide.Opponent, oldDisable,
            "new-disable", null, 2, duration: 8).Accepted &&
            disabledActor.Statuses.Instances.Single(s => s.RecipeId == oldDisable.Id).RemainingDuration == 2,
            "Wolf form rejects reapplication without refreshing an existing disable.");
        Check(StatusSystem.IsCardUseBlocked(Copy(state).Player.Fighters[0], CardCategory.Attack, 1, false),
            "Snapshots preserve an active disable alongside wolf immunity.");
        state = Pass(state); state = Pass(state); // One additional owner turn.
        Check(StatusSystem.IsCardUseBlocked(state.Player.Fighters[0], CardCategory.Attack, 1, false),
            "The existing disable still works before its final turn expires.");
        state = Pass(state); state = Pass(state); // Disable expires; wolf form remains.
        disabledActor = state.Player.Fighters[0];
        Check(StatusSystem.Count(disabledActor, recipeId: oldDisable.Id) == 0 &&
            StatusSystem.Count(disabledActor, recipeId: wolfId) == 1 &&
            !StatusSystem.IsCardUseBlocked(disabledActor, CardCategory.Attack, 1, false),
            "Attacks become available when the old disable expires while wolf form is still active.");

        var areaKit = Razor(hits: 3);
        areaKit.Skills[0].TargetScope = EffectTargetScope.AllEnemies;
        foreach (var rank in areaKit.Skills[0].Ranks) rank.Effect.Target = EffectTargetScope.AllEnemies;
        state = BattleEngine.Create("razor-area", new[] { areaKit }, null,
            new[] { Character("area-a", 1000000), Character("area-b", 1000000) }, null, 917, TeamSide.Player);
        state = GeoUltimate(state); state = Pass(state);
        foreach (var enemy in state.Opponent.Fighters) enemy.ElementStatuses.Apply(ElementId.Electro, "fixture", "area-" + enemy.Id);
        var areaBefore = state.Clone(); var areaStart = state.Events.Count;
        state = Play(state, 1);
        var areaEvents = state.Events.Skip(areaStart).ToList();
        Check(StatusSystem.Count(state.Player.Fighters[0], recipeId: sigilId) == 1,
            "A multi-target multi-hit attack grants one Sigil per action.");
        foreach (var enemy in state.Opponent.Fighters)
        {
            var packets = areaEvents.Where(e => e.Kind == BattleEventKind.DamageApplied && e.TargetId == enemy.Id).ToList();
            Check(packets.Count(e => e.DamageFamily == DamageFamily.Additional) == 1,
                "Each struck enemy receives one wolf packet regardless of hit count.");
            Check(packets.Single(e => e.DamageFamily == DamageFamily.Additional).Amount ==
                packets.Where(e => e.DamageFamily == DamageFamily.Normal).Sum(e => e.Amount) * 30 / 100,
                "Each wolf packet uses its own target's aggregate attack damage.");
        }
        GeoReplay(areaBefore, state, areaStart);

        var invalid = StudioDocumentService.Clone(editable);
        invalid.Conditions.First(c => c.Kind == EffectConditionKind.TargetHasElementalAura).StringValue = "Typo";
        Check(!StudioCompiler.Compile(invalid).Success, "Studio rejects invalid aura identities instead of saving a silent no-op.");
    }
}
