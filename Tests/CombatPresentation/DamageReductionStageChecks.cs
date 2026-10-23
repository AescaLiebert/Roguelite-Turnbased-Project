using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;

internal static partial class BattlePlaybackChecks
{
    private static void DamageReductionStageChecks()
    {
        var attacker = new StatBlock { Attack = 1000, CritChanceBp = 10000, CritDamageBp = 20000 };
        var defender = new StatBlock();
        DamageResult Resolve(DamagePolicy policy, int amount = 1000, int crit = -1, int shield = 0) =>
            DamageResolver.Resolve(new DamagePacket { BaseAmount = amount, Policy = policy }, attacker, defender, 100000, shield, crit, -1);
        foreach (var bp in new[] { 3000, 5000, 8500 })
        {
            var policy = new DamagePolicy { DamageReductionBp = bp };
            Check(Resolve(policy).FormulaDamage == 1000 * (10000 - bp) / 10000, "Normal reduction uses basis-point percentages.");
            Check(Resolve(policy, 1000, 0).FormulaDamage == 2000 * (10000 - bp) / 10000 && !Resolve(policy, 1000, 0).WasEndured,
                "Critical damage remains positive at Chizuru's authored stance percentages.");
        }
        var combined = new DamagePolicy { DamageReductionBp = 3000, FinalReductionBp = 5000,
            ElementFactorBp = 15000, AmplificationBp = 20000, ExplosionFactorBp = 12500 };
        Check(Resolve(combined).FormulaDamage == 1312, "Normal and actual-final reductions multiply, with one final floor after elemental stages.");
        Check(Resolve(new DamagePolicy { FinalReductionBp = 5000, ElementFactorBp = 20000, DamageCap = 600 }).FormulaDamage == 600,
            "Actual final reduction runs before the damage cap: 1000 × 2 × 50% capped at 600 = 600, not 300.");
        Check(Resolve(new DamagePolicy { FinalReductionBp = 5000, ElementFactorBp = 20000, DamageCap = 1200 }).FormulaDamage == 1000,
            "Actual final reduction can bring the damage below the cap.");
        var shielded = Resolve(new DamagePolicy { DamageReductionBp = 3000, FinalReductionBp = 5000 }, shield: 100);
        Check(shielded.FormulaDamage == 350 && shielded.ShieldLost == 100 && shielded.HealthLost == 250,
            "Both formula reductions precede shield and HP allocation.");
        combined.AuthoredProfile = new DamageProfileDefinition { BypassFlatReduction = true };
        Check(Resolve(combined).FormulaDamage == 1875, "Normal reduction has its own independent bypass.");
        combined.AuthoredProfile = new DamageProfileDefinition { BypassFinalReduction = true };
        Check(Resolve(combined).FormulaDamage == 2625, "Actual final reduction has its own independent bypass.");
        foreach (var bp in new[] { 10000, 12000 })
            Check(Resolve(new DamagePolicy { DamageReductionBp = bp }).FormulaDamage == 0 &&
                Resolve(new DamagePolicy { FinalReductionBp = bp }).FormulaDamage == 0, "100% and excess reduction clamp to zero damage.");
        foreach (var family in new[] { DamageFamily.Normal, DamageFamily.Destructive, DamageFamily.True })
        {
            var policy = new DamagePolicy { Family = family, DamageReductionBp = 3000, FinalReductionBp = 5000 };
            if (family == DamageFamily.True) policy.AuthoredProfile = new DamageProfileDefinition { ExplicitTrueDamage = true, TrueDamageBonusBp = 0 };
            Check(Resolve(policy).FormulaDamage == 350, "Both reductions apply to eligible formula family " + family);
        }
        foreach (var family in new[] { DamageFamily.Additional, DamageFamily.DamageOverTime, DamageFamily.ElementalReaction })
            Check(Resolve(new DamagePolicy { Family = family, DamageReductionBp = 3000, FinalReductionBp = 5000 }).FormulaDamage == 1000,
                "Family-specific reductions remain authoritative for " + family);
        Check(Resolve(new DamagePolicy { Family = DamageFamily.True, DamageReductionBp = 10000, FinalReductionBp = 10000 }).FormulaDamage == 1300,
            "Legacy True damage retains its historical reduction bypass.");

        var skillAsset = File.ReadAllText("Assets/Project/Data/Character/Pre-Release_Phase/PR_KOF/chizuru96_skilldata2.asset");
        var payload = Regex.Match(skillAsset, "(?ms)^  studioDefinitionJson: (\".*?\"|'[^\\r\\n]*')(?=\\r?\\n  [A-Za-z]|\\z)").Groups[1].Value;
        payload = Regex.Replace(payload, @"\\\r?\n +", "");
        payload = Regex.Replace(payload, @"\r?\n +", " ");
        var json = payload.StartsWith("\"") ? SnapshotJson.Deserialize<string>(payload) : payload.Substring(1, payload.Length - 2).Replace("''", "'");
        var skill = SnapshotJson.Deserialize<SkillDefinition>(json);
        Check(skill.Ranks.Count == 3, "Read all three ranks from the production Chizuru skill.");
        for (var i = 0; i < skill.Ranks.Count; i++)
        {
            var source = Fighter("stance-source", 100000, 1000);
            var target = Fighter("stance-target", 100000, 1000);
            var state = BattleEngine.Create("stance-reduction", new[] { source }, null, new[] { target }, null, 73);
            var root = skill.Ranks[i].Effect.StatusRecipe;
            StatusSystem.Apply(state.Opponent.Fighters[0], state.Player.Fighters[0].Id, TeamSide.Player, root, "stance", "setup", 1);
            var policy = StatusSystem.BuildDamagePolicy(state.Player.Fighters[0], state.Opponent.Fighters[0], DamageFamily.Normal);
            Check(policy.DamageReductionBp == new[] { 3000, 5000, 8500 }[i], "Saved stance child feeds the normal percentage stage at rank " + (i + 1));
            Check(Resolve(policy, 1000, 0).FormulaDamage > 0, "Saved stance no longer subtracts thousands of flat damage at rank " + (i + 1));
        }
        var auraOwner = Fighter("reduction-aura", 100000, 1000);
        auraOwner.Passive = new PassiveDefinition { Id = "reduction-aura.passive" };
        auraOwner.Passive.Auras.Add(new PassiveAuraDefinition { Id = "normal-reduction", Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
            Modifiers = { new StatModifierDefinition { Target = ModifierTarget.FlatDamageReduction, Operation = ModifierOperation.PercentagePoints, Amount = 3000 } } });
        Check(PassiveRuleValidator.Validate(auraOwner.Passive).Count == 0, "Normal percentage reduction is supported in continuous rules.");
        var auraState = BattleEngine.Create("aura-reduction", new[] { auraOwner }, null, new[] { Fighter("aura-enemy") }, null, 73);
        Check(StatusSystem.BuildDamagePolicy(auraState.Opponent.Fighters[0], auraState.Player.Fighters[0], DamageFamily.Normal).DamageReductionBp == 3000,
            "Continuous normal reduction reaches the same formula stage as status modifiers.");
        MultiHitFormulaPartitionChecks();
        Console.WriteLine("PASS: " + _assertions + " damage-reduction stage assertions.");
    }
}
