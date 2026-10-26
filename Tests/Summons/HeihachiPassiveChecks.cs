using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Combat.AI;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;

internal static partial class Program
{
    private static CharacterDefinition NativeHeihachi()
    {
        const string prefix = "Assets/Project/Data/Character/Pre-Release_Phase/PR_Tekken/heihachi-mishima";
        var kit = ReadAsset<CharacterDefinition>(prefix + ".asset", "studioMetadataJson");
        kit.Passive = ReadAsset<PassiveDefinition>(prefix + "_Passive.asset", "studioDefinitionJson");
        kit.Skills = new List<SkillDefinition> { ReadAsset<SkillDefinition>(prefix + "_skilldata1.asset", "studioDefinitionJson"),
            ReadAsset<SkillDefinition>(prefix + "_skilldata2.asset", "studioDefinitionJson") };
        kit.UltimateTiers = ReadAsset<List<UltimateTierDefinition>>(prefix + "_ultdata1.asset", "studioDefinitionJson");
        return kit;
    }

    private static BattleState HeihachiBattle(bool critical = true, int hits = 1, int enemies = 1)
    {
        var kit = NativeHeihachi(); kit.AttributeId = "attribute.speed";
        kit.BaseStats = new StatBlock { MaxHealth = 10000, Attack = 1000, Defense = 0,
            CritChanceBp = critical ? 10000 : 0, CritDamageBp = 20000 };
        kit.StatGrowth = new CharacterStatGrowth();
        foreach (var skill in kit.Skills)
        {
            skill.Category = CardCategory.Attack; skill.TargetScope = skill.Slot == 1 ? EffectTargetScope.SelectedEnemy : EffectTargetScope.AllEnemies;
            skill.DamageAnimation = new DamageAttackDefinition { HitCount = hits };
            foreach (var rank in skill.Ranks) rank.Effect = new EffectDefinition { Kind = EffectKind.Damage, Scaling = StatScaling.Attack,
                Target = skill.TargetScope, CoefficientBp = 10000, Attack = new DamageAttackDefinition { HitCount = hits } };
        }
        kit.UltimateCategory = CardCategory.Attack; kit.UltimateTargetScope = EffectTargetScope.SelectedEnemy;
        kit.UltimateDamageAnimation = new DamageAttackDefinition { HitCount = hits };
        foreach (var tier in kit.UltimateTiers) { tier.Category = CardCategory.Attack; tier.Effect = kit.Skills[0].Ranks[0].Effect.Clone(); }
        return BattleEngine.Create("heihachi-passive", new[] { kit }, null,
            Enumerable.Range(0, enemies).Select(i => Character("heihachi-target-" + i, 1000000)).ToArray(), null, 917, TeamSide.Player);
    }

    private static void HeihachiShock(BattleState state, int target = 0, string source = null, string alias = null)
    {
        var recipe = StandardEffectDatabase.CreateStatusRecipes().Single(s => s.Id == "status.debuff.shock").Clone();
        recipe.DefaultDuration = 5; if (alias != null) recipe.Id = alias;
        var fighter = state.Opponent.Fighters[target];
        StatusSystem.Apply(fighter, source ?? state.Player.Fighters[0].Id, TeamSide.Player, recipe,
            "heihachi-shock-" + fighter.Statuses.Instances.Count, "fixture-shock", state.Events.Count,
            snapshot: new StatusSnapshot { TriggeringHealthDamage = 100 });
    }

    private static BattleState HeihachiPlay(BattleState state, int slot = 1, bool ultimate = false)
    {
        if (state.ActingSide != TeamSide.Player) state = Pass(state);
        var owner = state.Player.Fighters[0]; var skill = owner.Definition.Skills.Single(s => s.Slot == slot);
        var card = new CardState { Id = "heihachi-card-" + state.Revision, OwnerFighterId = owner.Id, SkillId = skill.Id,
            Kind = ultimate ? CardKind.Ultimate : CardKind.Skill, Rank = 1, Category = ultimate ? CardCategory.Ultimate : skill.Category,
            EffectCategory = skill.Category, TargetScope = ultimate ? EffectTargetScope.SelectedEnemy : skill.TargetScope };
        if (ultimate) owner.PowerGauge = 5;
        state.Player.Hand.Clear(); state.Player.Hand.Add(card);
        var plan = new TurnPlan { RequestId = "heihachi-plan-" + state.Revision, ExpectedRevision = state.Revision,
            Actions = new List<PlannedAction> { new PlannedAction { CardId = card.Id, TargetFighterId = state.Opponent.Fighters[0].Id } } };
        Check(BattleEngine.TryResolvePlan(state, plan, out var next, out var error), error ?? "Heihachi attack resolves.");
        return next;
    }

    private static List<BattleEvent> HeihachiDots(BattleState state) => state.Events.Where(e =>
        e.Kind == BattleEventKind.DamageApplied && e.EffectId == HeihachiPassive.TriggerId && e.DamageFamily == DamageFamily.DamageOverTime).ToList();

    private static void HeihachiPassiveChecks()
    {
        var native = NativeHeihachi();
        Check(native.Passive.Reactions.Any(r => r.Id == HeihachiPassive.TriggerId && r.ExecutionVersion == 1),
            "The saved native kit uses the complete supported critical-Shock trigger.");
        Check(!native.Passive.Reactions.Any(r => r.Id.EndsWith(".shock-crit-bonus") || r.Id.EndsWith(".shock-crit-cleanse")),
            "The old unresolved-critical damage multiplier and broad cleanse are removed.");
        var doc = ReadAsset<StudioDocument>("Assets/Project/Data/Character/Pre-Release_Phase/PR_Tekken/heihachi-mishima.asset", "studioAuthoringJson");
        doc.LegacyCharacter = native.Clone(); doc.AuthoredCharacter = StudioPassiveEditing.RemoveGenerated(native, doc);
        var compiled = StudioCompiler.Compile(doc);
        Check(compiled.Success, "The saved Studio graph recompiles: " + string.Join(";", compiled.Diagnostics.Select(d => d.Message)));
        Check(Json(native.Skills) == Json(compiled.Character.Skills) && Json(native.UltimateTiers) == Json(compiled.Character.UltimateTiers),
            "The passive upgrade preserves skills and ultimate tiers.");

        foreach (var hits in new[] { 1, 3 })
        foreach (var ultimate in new[] { false, true })
        {
            var state = HeihachiBattle(hits: hits);
            HeihachiShock(state); HeihachiShock(state, source: "another-owner"); HeihachiShock(state, alias: "custom-shock-recipe");
            var enemy = state.Opponent.Fighters[0];
            StatusSystem.Apply(enemy, "another-owner", TeamSide.Player, new StatusRecipeDefinition {
                Id = "retained-debuff", Polarity = StatusPolarity.Debuff, Behavior = StatusBehavior.Stat, DefaultDuration = 5 },
                "retained-debuff-instance", "fixture", state.Events.Count);
            var before = state.Clone(); var start = state.Events.Count;
            state = HeihachiPlay(state, ultimate: ultimate);
            var dots = HeihachiDots(state);
            Check(dots.Count == 1 && dots[0].Amount == 500 && !dots[0].WasCritical,
                "A critical attack emits exactly one immediate DOT packet of 50% own ATK per target, including multi-hit/ultimate attacks.");
            Check(StatusSystem.Count(state.Opponent.Fighters[0], requiredTag: CombatTags.Shock) == 0,
                "All Shock instances, sources and tagged aliases are removed.");
            Check(state.Opponent.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "retained-debuff"),
                "The passive does not cleanse unrelated debuffs.");
            var stats = StatusSystem.GetEffectiveStats(state.Player.Fighters[0]);
            Check(stats.CritChanceBp == 10700 && stats.CritDamageBp == 20700,
                "One activation grants exactly seven percentage points to both crit stats.");
            var removal = state.Events.Skip(start).First(e => e.Kind == BattleEventKind.StatusRemoved && e.TargetId == enemy.Id);
            var growth = state.Events.Skip(start).First(e => e.Kind == BattleEventKind.PassiveTriggered && e.Message?.Contains(HeihachiPassive.CounterKey) == true);
            Check(dots[0].Id < removal.Id && removal.Id < growth.Id, "The complete trigger resolves damage, Shock removal, then crit growth in order.");
            foreach (var evt in state.Events.Skip(start)) BattlePlaybackState.Apply(before, evt);
            Check(before.Opponent.Fighters[0].Health == state.Opponent.Fighters[0].Health &&
                StatusSystem.Count(before.Opponent.Fighters[0], requiredTag: CombatTags.Shock) == 0 &&
                StatusSystem.GetEffectiveStats(before.Player.Fighters[0]).CritChanceBp == stats.CritChanceBp,
                "Battle replay reconstructs damage, Shock removal and crit growth.");
        }

        var miss = HeihachiBattle(critical: false); HeihachiShock(miss); miss = HeihachiPlay(miss);
        Check(HeihachiDots(miss).Count == 0 && StatusSystem.Count(miss.Opponent.Fighters[0], requiredTag: CombatTags.Shock) == 1 &&
            CharacterPassiveRuntime.Counter(miss.Player.Fighters[0], HeihachiPassive.CounterKey) == 0, "A non-critical hit triggers none of the package.");
        miss = HeihachiPlay(HeihachiBattle());
        Check(HeihachiDots(miss).Count == 0 && CharacterPassiveRuntime.Counter(miss.Player.Fighters[0], HeihachiPassive.CounterKey) == 0,
            "A critical hit without Shock does not activate the passive.");
        var newlyShocked = HeihachiBattle();
        newlyShocked.Player.Fighters[0].Definition.Skills[0].Ranks[0].Effect.Sequence.Add(new CardEffectStep {
            Timing = CardEffectTiming.AfterDamage, Effect = new EffectStepDefinition { Kind = EffectKind.ApplyStatus,
                Target = EffectTargetScope.SelectedEnemy, StatusRecipe = StandardEffectDatabase.CreateStatusRecipes().Single(s => s.Id == "status.debuff.shock").Clone(),
                StatusDurationOverride = 3 } });
        newlyShocked = HeihachiPlay(newlyShocked);
        Check(HeihachiDots(newlyShocked).Count == 0 && StatusSystem.Count(newlyShocked.Opponent.Fighters[0], requiredTag: CombatTags.Shock) == 1,
            "Shock applied after the hit cannot retroactively qualify that hit for the passive.");
        var generated = HeihachiBattle(); HeihachiShock(generated);
        CharacterPassiveRuntime.EmitFact(generated, new PassiveFact { Kind = PassiveEventKind.DamageResolved,
            ActorId = generated.Player.Fighters[0].Id, TargetId = generated.Opponent.Fighters[0].Id,
            WasCritical = true, DamageAmount = 500, DamageFamily = DamageFamily.DamageOverTime,
            DamageOrigin = ElementalDamageOrigin.DamageOverTime, CardOrigin = false, RootActionId = "generated-dot" });
        Check(HeihachiDots(generated).Count == 0 && CharacterPassiveRuntime.Counter(generated.Player.Fighters[0], HeihachiPassive.CounterKey) == 0,
            "Generated DOT cannot recursively trigger the critical-card passive.");
        var evaded = HeihachiBattle(); HeihachiShock(evaded);
        StatusSystem.Apply(evaded.Opponent.Fighters[0], "enemy", TeamSide.Opponent,
            new StatusRecipeDefinition { Id = "enemy-evade", Polarity = StatusPolarity.Buff, EvadeAttacks = true, DefaultDuration = 5 },
            "enemy-evade-instance", "fixture", 0);
        evaded = HeihachiPlay(evaded);
        Check(HeihachiDots(evaded).Count == 0 && CharacterPassiveRuntime.Counter(evaded.Player.Fighters[0], HeihachiPassive.CounterKey) == 0,
            "An evaded attack does not count as a landed critical hit.");

        var area = HeihachiBattle(hits: 3, enemies: 3); HeihachiShock(area, 0); HeihachiShock(area, 1);
        area = HeihachiPlay(area, slot: 2);
        Check(HeihachiDots(area).Count == 2 && HeihachiDots(area).All(e => e.Amount == 500) &&
            CharacterPassiveRuntime.Counter(area.Player.Fighters[0], HeihachiPassive.CounterKey) == 2,
            "AoE processes each Shocked critical target once without involving unshocked targets.");

        var stacked = HeihachiBattle();
        for (var i = 1; i <= 10; i++)
        {
            HeihachiShock(stacked); stacked = HeihachiPlay(stacked);
            var count = Math.Min(8, i); var owner = stacked.Player.Fighters[0]; var stats = StatusSystem.GetEffectiveStats(owner);
            Check(CharacterPassiveRuntime.Counter(owner, HeihachiPassive.CounterKey) == count &&
                stats.CritChanceBp == 10000 + 700 * count && stats.CritDamageBp == 20000 + 700 * count,
                "Both crit bonuses stack to eight activations (+56%) and stop there: " + i);
            Check(HeihachiDots(stacked).Count == i, "DOT damage continues to trigger even after the growth cap.");
        }
        foreach (var copy in new[] { stacked.Clone(), Copy(stacked), AiPlanningObservation.Create(stacked) })
        {
            var owner = copy.Player.Fighters[0]; CharacterPassiveRuntime.Refresh(copy);
            Check(CharacterPassiveRuntime.Counter(owner, HeihachiPassive.CounterKey) == 8 &&
                StatusSystem.GetEffectiveStats(owner).CritDamageBp == 25600, "Growth persists through clones, saved JSON and AI planning.");
        }
        var scaled = HeihachiBattle(); scaled.Player.Fighters[0].Definition.BaseStats.Attack = 2000;
        HeihachiShock(scaled); scaled = HeihachiPlay(scaled);
        Check(HeihachiDots(scaled).Single().Amount == 1000, "The packet scales from current own Attack, not dealt critical damage or target stats.");
    }
}
