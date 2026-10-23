using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;

internal static partial class BattlePlaybackChecks
{
    private static void Ralf98UltimateChecks()
    {
        var asset = File.ReadAllText("Assets/Project/Data/Character/Pre-Release_Phase/PR_KOF/ralf98_ultdata1.asset");
        var payload = Regex.Match(asset, "(?ms)^  studioDefinitionJson: (\".*?\"|'.*?')(?=\\r?\\n(?:  [A-Za-z]|\\z)|\\z)").Groups[1].Value;
        payload = Regex.Replace(Regex.Replace(payload, @"\\\r?\n +", ""), @"\r?\n +", " ");
        payload = Regex.Replace(payload, @"(?<!\\)\\x([0-9a-fA-F]{2})", "\\u00$1");
        var json = payload.StartsWith("\"") ? SnapshotJson.Deserialize<string>(payload) : payload.Substring(1, payload.Length - 2).Replace("''", "'");
        var tiers = SnapshotJson.Deserialize<List<UltimateTierDefinition>>(json);
        Check(tiers.Select(t => t.Effect.CoefficientBp).SequenceEqual(new[] { 80000, 85000, 90000, 95000, 100000, 105000 }), "Ralf ultimate increases by 50 percentage points per level.");
        foreach (var tier in tiers)
        {
            Check(tier.Effect.Sequence.Count == 2, "Each tier has exactly the additional packet and conditional buff.");
            var packet = tier.Effect.Sequence[0]; var grant = tier.Effect.Sequence[1];
            Check(packet.Timing == CardEffectTiming.AfterDamage && packet.Effect.DamageRecipe.Family == DamageFamily.Additional &&
                packet.Effect.DamageRecipe.CoefficientBp == 14000, "The advantage follow-up is always 140% ATK Additional damage.");
            Check(grant.Timing == CardEffectTiming.AfterAction && grant.Effect.Conditions.Single().Kind == EffectConditionKind.ActionHitAttributeAdvantage &&
                grant.Effect.StatusRecipe.Modifiers.Single().ResolvedTarget == ModifierTarget.AttributeAdvantageDamageDealt &&
                grant.Effect.StatusRecipe.Modifiers.Single().Amount == 6000 && grant.Effect.StatusRecipe.DefaultDuration == 2,
                "Each tier grants a two-turn 60% advantage-only buff after a successful advantage hit.");
        }
        BattleState Fixture(string targetAttribute, int health = 100000, int hits = 1, bool area = false, bool evade = false, int shield = 0, int defense = 0)
        {
            var actor = Fighter("ralf-ultimate", 100000, 1000); actor.AttributeId = "attribute.green";
            actor.BaseStats.PierceBp = actor.BaseStats.CritChanceBp = 0;
            actor.UltimateTiers = tiers.ConvertAll(t => t.Clone());
            actor.HasUltimateCardSettings = true; actor.UltimateCategory = CardCategory.Attack;
            actor.UltimateTargetScope = area ? EffectTargetScope.AllEnemies : EffectTargetScope.SelectedEnemy;
            actor.Skills[0].TargetScope = actor.UltimateTargetScope;
            actor.UltimateDamageAnimation = new DamageAttackDefinition { HitCount = hits };
            foreach (var tier in actor.UltimateTiers) tier.Effect.Attack = actor.UltimateDamageAnimation.Clone();
            var target = Fighter("ultimate-target", health, 1); target.AttributeId = targetAttribute;
            target.BaseStats.Defense = defense; target.BaseStats.ResistanceBp = target.BaseStats.BlockChanceBp = 0;
            var second = Fighter("second-target", 100000, 1); second.AttributeId = "attribute.yellow";
            var state = BattleEngine.Create("ralf-ultimate", new[] { actor }, null, area ? new[] { target, second } : new[] { target }, null, 7103, capturePassiveTrace: true);
            state.Opponent.Fighters[0].Shield = shield;
            if (evade) StatusSystem.Apply(state.Opponent.Fighters[0], state.Opponent.Fighters[0].Id, TeamSide.Opponent,
                new StatusRecipeDefinition { Id = "test.evade", EvadeAttacks = true, DurationClock = StatusDurationClock.Permanent }, "evade", "setup", 1);
            return state;
        }
        var buffId = tiers[0].Effect.Sequence[1].Effect.StatusRecipe.Id;
        foreach (var attribute in new[] { "attribute.yellow", "attribute.red", "attribute.green", "attribute.light" })
        {
            var state = Fixture(attribute);
            var next = PlayOwned(state, TeamSide.Player, 1, 0, ultimate: true);
            var additional = next.Events.Where(e => e.Kind == BattleEventKind.DamageApplied && e.EffectOrigin == EffectOrigin.Skill).ToArray();
            var advantage = attribute == "attribute.yellow";
            Check(additional.Length == (advantage ? 1 : 0), "Additional damage follows real affinity, not a hardcoded Red target: " + attribute);
            Check(next.Player.Fighters[0].Statuses.Instances.Count(s => s.RecipeId == buffId) == (advantage ? 1 : 0), "Self-buff requires a landed advantage hit: " + attribute);
            if (!advantage) continue;
            Check(additional.Single().Amount == 1400, "Additional damage uses 140% effective ATK without the newly granted buff.");
            var buffEvent = next.Events.Single(e => e.Kind == BattleEventKind.StatusApplied && e.StatusRecipeId == buffId);
            var buffIndex = next.Events.IndexOf(buffEvent);
            Check(buffIndex > next.Events.FindLastIndex(e => e.Kind == BattleEventKind.DamageApplied) &&
                next.Events.Take(buffIndex).Any(e => e.Kind == BattleEventKind.ActionTiming && e.Timing == CardEffectTiming.AfterAction),
                "The buff is applied in AfterAction, after both damage packets.");
            var owner = next.Player.Fighters[0]; var target = next.Opponent.Fighters[0];
            Check(StatusSystem.BuildDamagePolicy(owner, target, DamageFamily.Normal).OutgoingIncreaseBp == 6000 &&
                StatusSystem.BuildDamagePolicy(owner, target, DamageFamily.Additional).FamilyDealtIncreaseBp == 6000,
                "Subsequent Normal and Additional damage gain 60% against advantage targets.");
            target.Definition.AttributeId = "attribute.red";
            Check(StatusSystem.BuildDamagePolicy(owner, target, DamageFamily.Normal).OutgoingIncreaseBp == 0, "Buff does not boost disadvantage damage.");
            target.Definition.AttributeId = "attribute.green";
            Check(StatusSystem.BuildDamagePolicy(owner, target, DamageFamily.Normal).OutgoingIncreaseBp == 0, "Buff does not boost neutral damage.");
        }
        foreach (var count in new[] { 1, 3, 10 })
        {
            var next = PlayOwned(Fixture("attribute.yellow", hits: count), TeamSide.Player, 1, 0, ultimate: true);
            Check(next.Events.Count(e => e.Kind == BattleEventKind.DamageApplied && e.EffectOrigin == EffectOrigin.Skill) == 1 &&
                next.Events.Count(e => e.Kind == BattleEventKind.StatusApplied && e.StatusRecipeId == buffId) == 1,
                "Multiple animation hits grant one additional packet and one buff: " + count);
        }
        var evaded = PlayOwned(Fixture("attribute.yellow", evade: true), TeamSide.Player, 1, 0, ultimate: true);
        Check(!evaded.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == buffId) &&
            !evaded.Events.Any(e => e.Kind == BattleEventKind.DamageApplied && e.EffectOrigin == EffectOrigin.Skill), "An evaded main attack grants neither effect.");
        var patience = PlayOwned(Fixture("attribute.yellow", defense: 1000000), TeamSide.Player, 1, 0, ultimate: true);
        Check(!patience.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == buffId), "Zero damage does not satisfy the successful-hit condition.");
        var shielded = PlayOwned(Fixture("attribute.yellow", shield: 100000), TeamSide.Player, 1, 0, ultimate: true);
        Check(shielded.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == buffId), "A hit absorbed by shields still satisfies the outcome.");
        var killed = PlayOwned(Fixture("attribute.yellow", health: 1), TeamSide.Player, 1, 0, ultimate: true);
        Check(killed.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == buffId), "The outcome survives a lethal hit on the target.");
        var mixed = PlayOwned(Fixture("attribute.green", area: true), TeamSide.Player, 1, 0, ultimate: true);
        Check(mixed.Player.Fighters[0].Statuses.Instances.Count(s => s.RecipeId == buffId) == 1 &&
            mixed.Events.Count(e => e.Kind == BattleEventKind.DamageApplied && e.EffectOrigin == EffectOrigin.Skill) == 1,
            "A mixed area action remembers any advantage hit even when its first target is neutral.");
        var context = new CardEffectContext { Actor = mixed.Player.Fighters[0], SelectedTarget = mixed.Player.Fighters[0], ActionTarget = mixed.Opponent.Fighters[1] };
        Check(CardEffectSystem.EventTarget(context) == mixed.Opponent.Fighters[1], "Self-targeted sequence recipients retain the original attack target.");
        var lasting = PlayOwned(Fixture("attribute.yellow"), TeamSide.Player, 1, 0, ultimate: true);
        var buffOwner = lasting.Player.Fighters[0];
        buffOwner.Statuses.Advance(StatusDurationClock.TargetTurnStart);
        Check(buffOwner.Statuses.Instances.Single(s => s.RecipeId == buffId).RemainingDuration == 1, "The buff remains after the next owner-turn clock.");
        buffOwner.Statuses.Advance(StatusDurationClock.TargetTurnStart);
        Check(!buffOwner.Statuses.Instances.Any(s => s.RecipeId == buffId), "The buff expires after two owner-turn clocks.");
        var invalid = Fighter("invalid-outcome"); invalid.UltimateTiers = tiers.ConvertAll(t => t.Clone());
        invalid.UltimateTiers[0].Effect.Conditions.Add(new EffectConditionDefinition { Kind = EffectConditionKind.ActionHitAttributeAdvantage });
        Check(SkillEffectValidator.Validate(invalid).Count > 0, "Hit outcome predicates cannot gate damage before the hit resolves.");
        Console.WriteLine("PASS: " + _assertions + " Ralf98 ultimate assertions.");
    }
}
