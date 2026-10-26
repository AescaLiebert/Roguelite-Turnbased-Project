using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;

internal static partial class Program
{
    private const string ArmorKingGrowthId = "fighter.pre-release.armorking.turn-start-growth";

    private static CharacterDefinition NativeArmorKing()
    {
        const string prefix = "Assets/Project/Data/Character/Pre-Release_Phase/PR_Tekken/armorking";
        var kit = ReadAsset<CharacterDefinition>(prefix + ".asset", "studioMetadataJson");
        kit.Passive = ReadAsset<PassiveDefinition>(prefix + "_Passive.asset", "studioDefinitionJson");
        kit.Skills = new List<SkillDefinition> { ReadAsset<SkillDefinition>(prefix + "_skilldata1.asset", "studioDefinitionJson"),
            ReadAsset<SkillDefinition>(prefix + "_skilldata2.asset", "studioDefinitionJson") };
        kit.UltimateTiers = ReadAsset<List<UltimateTierDefinition>>(prefix + "_ultdata1.asset", "studioDefinitionJson");
        return kit;
    }

    private static BattleState ArmorKingBattle(CharacterDefinition kit, TeamSide first)
    {
        kit = kit.Clone();
        kit.BaseStats = new StatBlock { MaxHealth = 10000, Attack = 1000, Defense = 100 };
        kit.StatGrowth = new CharacterStatGrowth();
        return BattleEngine.Create("armorking-passive", new[] { kit }, null,
            new[] { Character("armorking-target", 100000) }, null, 917, first);
    }

    private static void ArmorKingPassiveChecks()
    {
        TurnStartClockBoundaryChecks();
        var native = NativeArmorKing();
        var broken = native.Clone();
        var brokenRule = broken.Passive.Reactions.Single(r => r.Id == ArmorKingGrowthId);
        brokenRule.ActorRelation = brokenRule.TargetRelation = PassiveRelation.Self;
        var oldBattle = ArmorKingBattle(broken, TeamSide.Player);
        Check(oldBattle.Player.Fighters[0].Statuses.Instances.Count == 0,
            "Reproduces the bug: team-turn-start has no actor/target, so Self event filters reject the buff.");

        var state = ArmorKingBattle(native, TeamSide.Player); var owner = state.Player.Fighters[0];
        var stats = StatusSystem.GetEffectiveStats(owner);
        Check(stats.Attack == 1150 && stats.Defense == 115,
            "The saved native kit grants +15% ATK and DEF at its first allied turn start. Actual=" + stats.Attack + "/" + stats.Defense);
        Check(owner.Statuses.Instances.Count == 1 && owner.Statuses.Instances[0].RemainingDuration == 5,
            "The growth buff keeps its full five turns when applied at turn start.");
        Check(state.Events.Any(e => e.Kind == BattleEventKind.StatusApplied && e.TargetId == owner.Id),
            "The opening application emits the normal status/HUD feedback event.");
        Check(state.Opponent.Fighters[0].Statuses.Instances.Count == 0, "The buff is applied only to Armor King.");

        state = ArmorKingBattle(native, TeamSide.Opponent);
        Check(state.Player.Fighters[0].Statuses.Instances.Count == 0, "The enemy opening turn does not trigger growth.");
        var before = state.Clone(); var start = state.Events.Count;
        state = Pass(state); owner = state.Player.Fighters[0];
        Check(StatusSystem.GetEffectiveStats(owner).Attack == 1150 && StatusSystem.GetEffectiveStats(owner).Defense == 115,
            "The real enemy-to-allied turn transition applies the buff.");
        foreach (var evt in state.Events.Skip(start)) BattlePlaybackState.Apply(before, evt);
        Check(before.Player.Fighters[0].Statuses.Instances.Count == owner.Statuses.Instances.Count &&
            StatusSystem.GetEffectiveStats(before.Player.Fighters[0]).Attack == StatusSystem.GetEffectiveStats(owner).Attack,
            "Battle replay reconstructs the application and stats.");
        state = Pass(state);
        var enemyStart = state.Events.Count;
        state = Pass(state);
        Check(state.Events.Skip(enemyStart).Any(e => e.Kind == BattleEventKind.StatusApplied && e.TargetId == owner.Id),
            "A later allied turn reapplies the authored buff.");
        Check(state.Player.Fighters[0].Statuses.Instances.Single().RemainingDuration == 5,
            "A turn-start refresh also keeps all five turns.");
        state.Player.Fighters[0].Definition.Passive.Reactions.RemoveAll(r => r.Id == ArmorKingGrowthId);
        for (var remaining = 4; remaining >= 0; remaining--)
        {
            state = Pass(state); state = Pass(state);
            var statuses = state.Player.Fighters[0].Statuses.Instances;
            Check(remaining == 0 ? statuses.Count == 0 : statuses.Single().RemainingDuration == remaining,
                "Once reapplication stops, existing statuses advance once per later target turn start: " + remaining);
        }

        var document = ReadAsset<StudioDocument>("Assets/Project/Data/Character/Pre-Release_Phase/PR_Tekken/armorking.asset", "studioAuthoringJson");
        document.LegacyCharacter = native.Clone(); document.AuthoredCharacter = StudioPassiveEditing.RemoveGenerated(native, document);
        var compiled = StudioCompiler.Compile(document);
        Check(compiled.Success, "The saved Studio document recompiles without errors.");
        var recompiled = ArmorKingBattle(compiled.Character, TeamSide.Player);
        Check(StatusSystem.GetEffectiveStats(recompiled.Player.Fighters[0]).Attack == 1150,
            "Reopening/recompiling Studio retains the corrected rule filters.");
        Check(Json(native.Passive.Auras) == Json(compiled.Character.Passive.Auras), "The existing Rage Art aura is preserved.");
        Check(Json(native.Skills) == Json(compiled.Character.Skills) && Json(native.UltimateTiers) == Json(compiled.Character.UltimateTiers),
            "The passive fix preserves skill and ultimate data.");
    }

    private static void TurnStartClockBoundaryChecks()
    {
        var statuses = new StatusContainer();
        foreach (var id in new[] { "existing", "refreshed", "expires" })
            statuses.Apply(new StatusApplyRequest { TargetFighterId = "owner", InstanceId = id,
                AppliedOrder = 10, Recipe = new StatusRecipeDefinition { Id = id, DefaultDuration = id == "expires" ? 1 : 5,
                    DurationClock = StatusDurationClock.TargetTurnStart, Stacking = StatusStackingPolicy.RefreshDuration } });
        statuses.Apply(new StatusApplyRequest { TargetFighterId = "owner", InstanceId = "new",
            AppliedOrder = 101, Recipe = new StatusRecipeDefinition { Id = "new", DefaultDuration = 5,
                DurationClock = StatusDurationClock.TargetTurnStart } });
        statuses.Apply(new StatusApplyRequest { TargetFighterId = "owner", InstanceId = "refresh-request",
            AppliedOrder = 102, Recipe = new StatusRecipeDefinition { Id = "refreshed", DefaultDuration = 5,
                DurationClock = StatusDurationClock.TargetTurnStart, Stacking = StatusStackingPolicy.RefreshDuration } });
        Check(statuses.Instances.Single(s => s.RecipeId == "refreshed").AppliedOrder == 10,
            "Duration refresh tracking preserves the original passive/taunt ordering.");
        foreach (var copy in new[] { statuses, statuses.Clone(), Copy(statuses) })
        {
            var expired = copy.Advance(StatusDurationClock.TargetTurnStart, maximumAppliedOrder: 100);
            Check(expired.Count == 1 && expired[0].RecipeId == "expires", "A pre-existing final turn still expires at the boundary.");
            Check(copy.Instances.Single(s => s.RecipeId == "existing").RemainingDuration == 4,
                "Pre-existing statuses age at the current turn-start boundary.");
            foreach (var id in new[] { "new", "refreshed" })
                Check(copy.Instances.Single(s => s.RecipeId == id).RemainingDuration == 5,
                    "Same-occurrence applications and refreshes do not age, including cloned/JSON state: " + id);
            copy.Advance(StatusDurationClock.TargetTurnStart);
            Check(copy.Instances.Single(s => s.RecipeId == "new").RemainingDuration == 4 &&
                copy.Instances.Single(s => s.RecipeId == "refreshed").RemainingDuration == 4,
                "Fresh and refreshed statuses begin aging on the next eligible clock occurrence.");
        }
        var legacy = new StatusContainer { Instances = new List<StatusInstance> { new StatusInstance {
            InstanceId = "legacy", RecipeId = "legacy", AppliedOrder = 10, RemainingDuration = 2,
            Recipe = new StatusRecipeDefinition { Id = "legacy", DurationClock = StatusDurationClock.TargetTurnStart } } } };
        legacy.Advance(StatusDurationClock.TargetTurnStart, maximumAppliedOrder: 100);
        Check(legacy.Instances[0].RemainingDuration == 1, "Older saved statuses without refresh metadata still advance normally.");
    }
}
