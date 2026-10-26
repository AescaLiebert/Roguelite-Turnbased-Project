using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;

internal static partial class Program
{
    private static CharacterDefinition NativeYamazaki()
    {
        const string prefix = "Assets/Project/Data/Character/Pre-Release_Phase/PR_KOF/yamazaki97";
        var kit = ReadAsset<CharacterDefinition>(prefix + ".asset", "studioMetadataJson");
        kit.Skills = new List<SkillDefinition> { ReadAsset<SkillDefinition>(prefix + "_skilldata1.asset", "studioDefinitionJson"),
            ReadAsset<SkillDefinition>(prefix + "_skilldata2.asset", "studioDefinitionJson") };
        kit.Passive = ReadAsset<PassiveDefinition>(prefix + "_Passive.asset", "studioDefinitionJson");
        kit.UltimateTiers = ReadAsset<List<UltimateTierDefinition>>(prefix + "_ultdata1.asset", "studioDefinitionJson");
        return kit;
    }

    private static void YamazakiUltimateChecks()
    {
        var native = NativeYamazaki();
        var orochiId = native.UltimateTiers.Single(t => t.Tier == 5).Effect.Sequence
            .Single(s => s.Effect?.Id == YamazakiUltimate.EffectId).Effect.StatusRecipe.Id;
        var compiled = StudioCompiler.Compile(StudioDocumentService.ImportCharacter(native));
        Check(compiled.Success, "Saved Yamazaki package compiles: " + string.Join(";", compiled.Diagnostics.Select(d => d.Message)));
        foreach (var tier in native.UltimateTiers)
            Check(tier.Effect.Sequence.Count(s => s.Effect?.StatusRecipe?.Id == orochiId) == (tier.Tier == 5 ? 1 : 0),
                "Orochi Blood is present only at LV.5; tier=" + tier.Tier);
        var grant = native.UltimateTiers[5].Effect.Sequence.Single(s => s.Effect?.StatusRecipe?.Id == orochiId);
        Check(grant.Timing == CardEffectTiming.BeforeAction && grant.Effect.Target == EffectTargetScope.Self,
            "The ultimate applies Orochi Blood to its caster before action.");
        var buff = grant.Effect.StatusRecipe;
        Check(buff.DefaultDuration == 2 && buff.SkipApplyingTurnEnd && buff.Polarity == StatusPolarity.Buff,
            "Orochi Blood lasts two owner turns, preserving the casting turn.");
        foreach (var tier in new[] { 4, 5 })
        foreach (var targetAttribute in new[] { "attribute.yellow", "attribute.green", "attribute.red" })
        {
            var kit = native.Clone();
            kit.AttributeId = "attribute.green";
            kit.BaseStats = new StatBlock { MaxHealth = 10000, Attack = 1000, Defense = 0, CritChanceBp = 0, BlockChanceBp = 0 };
            kit.Passive = new PassiveDefinition { Id = kit.Id + ".test-passive" };
            // Keep the saved grant while isolating it from unrelated lifesteal and blue-target bonuses.
            foreach (var ult in kit.UltimateTiers)
            {
                ult.Effect.CoefficientBp = 10000; ult.Effect.Conditions.Clear();
                ult.Effect.DamageRecipe = null; ult.Effect.Attack = new DamageAttackDefinition();
                ult.Effect.Sequence.RemoveAll(s => s.Effect?.StatusRecipe?.Id != orochiId);
            }
            var enemy = Character("yamazaki-target", 1000000); enemy.AttributeId = targetAttribute;
            var state = BattleEngine.Create("yamazaki-ultimate", new[] { kit }, null, new[] { enemy }, null, 917, TeamSide.Player);
            state.Player.Fighters[0].Health = 5000;
            var before = state.Clone(); var start = state.Events.Count;
            state = GeoUltimate(state, tier);
            var actor = state.Player.Fighters[0]; var target = state.Opponent.Fighters[0];
            Check(StatusSystem.Count(actor, recipeId: orochiId) == (tier == 5 ? 1 : 0), "Actual ultimate is tier gated.");
            Check(StatusSystem.GetEffectiveStats(actor).Attack == (tier == 5 ? 1400 : 1000),
                "At 50% missing HP the LV.5 buff grants exactly +40% base Attack.");
            var advantage = targetAttribute == "attribute.yellow";
            Check(StatusSystem.BuildDamagePolicy(actor, target, DamageFamily.Normal).OutgoingIncreaseBp == (tier == 5 && advantage ? 6000 : 0),
                "The 60% damage bonus requires both LV.5 buff and attribute advantage.");
            Check(StatusSystem.BuildDamagePolicy(actor, target, DamageFamily.Additional).FamilyDealtIncreaseBp == (tier == 5 && advantage ? 6000 : 0),
                "The advantage bonus also follows existing Additional damage rules.");
            var events = state.Events.Skip(start).ToList();
            if (tier == 5)
            {
                Check(events.FindIndex(e => e.Kind == BattleEventKind.StatusApplied && e.StatusRecipeId == orochiId) <
                    events.FindIndex(e => e.Kind == BattleEventKind.DamageApplied), "Buff applies before the ultimate's damage packet.");
                var damage = events.Where(e => e.Kind == BattleEventKind.DamageApplied && e.SourceId == actor.Id).Sum(e => e.Amount);
                Check(damage == (advantage ? 2688 : targetAttribute == "attribute.red" ? 1120 : 1400),
                    "The ultimate itself uses both the missing-HP Attack and conditional advantage bonus. Actual=" + damage);
                foreach (var health in new[] { 10000, 7500, 2500, 1 })
                {
                    actor.Health = health;
                    var amountBp = (int)(80L * (10000 - health) * 10000 / (10000L * 100));
                    Check(StatusSystem.GetEffectiveStats(actor).Attack == 1000 + 1000 * amountBp / 10000,
                        "Attack updates with current HP, including healing/full HP and near defeat.");
                }
                actor.Health = 5000;
                var saved = Copy(state); var cloned = state.Clone();
                Check(StatusSystem.GetEffectiveStats(saved.Player.Fighters[0]).Attack == 1400 &&
                    StatusSystem.GetEffectiveStats(cloned.Player.Fighters[0]).Attack == 1400, "JSON and cloning preserve dynamic stat scaling.");
                GeoReplay(before, state, start);
                state = Pass(state); state = Pass(state);
                Check(StatusSystem.Count(state.Player.Fighters[0], recipeId: orochiId) == 1, "Buff remains after one complete owner turn.");
                state = Pass(state); state = Pass(state);
                Check(StatusSystem.Count(state.Player.Fighters[0], recipeId: orochiId) == 0 &&
                    StatusSystem.GetEffectiveStats(state.Player.Fighters[0]).Attack == 1000, "Both buffs end after two owner turns.");
            }
        }
        var temporary = Character("orochi-cleanup");
        var testState = Start(temporary); var owner = testState.Player.Fighters[0];
        StatusSystem.Apply(owner, owner.Id, owner.Side, buff, "orochi", null, 1);
        owner.Health = 5000;
        Check(StatusSystem.GetEffectiveStats(owner).Attack == 140, "The inline status carries its own Attack rule without a character passive.");
        StatusSystem.Remove(owner, StatusPolarity.Buff, true, orochiId);
        Check(StatusSystem.GetEffectiveStats(owner).Attack == 100, "Dispelling Orochi Blood immediately removes missing-HP Attack scaling.");
        var invalid = native.Clone();
        invalid.UltimateTiers[5].Effect.Sequence.Single(s => s.Effect?.StatusRecipe?.Id == orochiId)
            .Effect.StatusRecipe.Modifiers.Single(m => m.MissingHealthStepBp > 0).Stat = StatId.MaxHealth;
        Check(SkillEffectValidator.Validate(invalid).Any(), "Circular missing-HP/MaxHP scaling is rejected during authoring.");
    }
}
