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
            var policy = new DamagePolicy { IncomingDecreaseBp = bp };
            Check(Resolve(policy).FormulaDamage == 1000 * (10000 - bp) / 10000, "Normal reduction uses basis-point percentages.");
            Check(Resolve(policy, 1000, 0).FormulaDamage == 2000 * (10000 - bp) / 10000 && !Resolve(policy, 1000, 0).WasEndured,
                "Critical damage remains positive at Chizuru's authored stance percentages.");
        }
        // Two-tier multiplicative equation: (1 + Dealt) * (1 + Taken - NormalReduction) and (1 + FinalDealt) * (1 + FinalTaken - FinalReduction)
        var twoTier = new DamagePolicy
        {
            OutgoingIncreaseBp = 2000, IncomingIncreaseBp = 3000, IncomingDecreaseBp = 1000, // 1.2 * 1.2 = 1.44
            FinalDealtIncreaseBp = 2500, FinalTakenIncreaseBp = 1000, FinalReductionBp = 3000 // 1.25 * 0.8 = 1.00
        };
        Check(Resolve(twoTier).FormulaDamage == 1440, "Normal and Final tiers each multiply attacker dealt by target (1 + taken - reduction).");
        var combined = new DamagePolicy { IncomingDecreaseBp = 3000, FinalReductionBp = 5000,
            ElementFactorBp = 15000, AmplificationBp = 20000, ExplosionFactorBp = 12500 };
        Check(Resolve(combined).FormulaDamage == 1312, "Normal and final reductions multiply, with one final floor after elemental stages.");
        Check(Resolve(new DamagePolicy { FinalReductionBp = 5000, ElementFactorBp = 20000, DamageCap = 600 }).FormulaDamage == 600,
            "Final reduction runs before the damage cap: 1000 × 2 × 50% capped at 600 = 600, not 300.");
        Check(Resolve(new DamagePolicy { FinalReductionBp = 5000, ElementFactorBp = 20000, DamageCap = 1200 }).FormulaDamage == 1000,
            "Final reduction can bring the damage below the cap.");
        var shielded = Resolve(new DamagePolicy { IncomingDecreaseBp = 3000, FinalReductionBp = 5000 }, shield: 100);
        Check(shielded.FormulaDamage == 350 && shielded.ShieldLost == 100 && shielded.HealthLost == 250,
            "Both formula reductions precede shield and HP allocation.");
        combined.BypassGenericReduction = true;
        Check(Resolve(combined).FormulaDamage == 1875, "Normal reduction has its own independent bypass.");
        combined.BypassGenericReduction = false;
        combined.AuthoredProfile = new DamageProfileDefinition { BypassFinalReduction = true };
        Check(Resolve(combined).FormulaDamage == 2625, "Final reduction has its own independent bypass.");
        foreach (var bp in new[] { 10000, 12000 })
            Check(Resolve(new DamagePolicy { IncomingDecreaseBp = bp }).FormulaDamage == 0 &&
                Resolve(new DamagePolicy { FinalReductionBp = bp }).FormulaDamage == 0, "100% and excess reduction clamp to zero damage.");
        foreach (var family in new[] { DamageFamily.Normal, DamageFamily.Destructive, DamageFamily.True })
        {
            var policy = new DamagePolicy { Family = family, IncomingDecreaseBp = 3000, FinalReductionBp = 5000 };
            if (family == DamageFamily.True) policy.AuthoredProfile = new DamageProfileDefinition { ExplicitTrueDamage = true, TrueDamageBonusBp = 0 };
            Check(Resolve(policy).FormulaDamage == 350, "Both reductions apply to eligible formula family " + family);
        }
        foreach (var family in new[] { DamageFamily.Additional, DamageFamily.DamageOverTime, DamageFamily.ElementalReaction })
            Check(Resolve(new DamagePolicy { Family = family, IncomingDecreaseBp = 3000, FinalReductionBp = 5000 }).FormulaDamage == 500,
                "Final tier applies to all damage families including " + family);
        Check(Resolve(new DamagePolicy { Family = DamageFamily.True, IncomingDecreaseBp = 10000, FinalReductionBp = 10000 }).FormulaDamage == 1300,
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
            Check(policy.IncomingDecreaseBp == new[] { 3000, 5000, 8500 }[i], "Saved stance child feeds the normal percentage stage at rank " + (i + 1));
            Check(Resolve(policy, 1000, 0).FormulaDamage > 0, "Saved stance no longer subtracts thousands of flat damage at rank " + (i + 1));
        }
        var auraOwner = Fighter("reduction-aura", 100000, 1000);
        auraOwner.Passive = new PassiveDefinition { Id = "reduction-aura.passive" };
        auraOwner.Passive.Auras.Add(new PassiveAuraDefinition { Id = "normal-reduction", Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
            Modifiers = { new StatModifierDefinition { Target = ModifierTarget.NormalDamageReduction, Operation = ModifierOperation.PercentagePoints, Amount = 3000 } } });
        Check(PassiveRuleValidator.Validate(auraOwner.Passive).Count == 0, "Normal percentage reduction is supported in continuous rules.");
        var auraState = BattleEngine.Create("aura-reduction", new[] { auraOwner }, null, new[] { Fighter("aura-enemy") }, null, 73);
        Check(StatusSystem.BuildDamagePolicy(auraState.Opponent.Fighters[0], auraState.Player.Fighters[0], DamageFamily.Normal).IncomingDecreaseBp == 3000,
            "Continuous normal reduction reaches the same formula stage as status modifiers.");
        // 7DSGC-style subtractive DEF: low-ATK hits below DEF naturally endure (0 damage),
        // while high Card%/Crit/Outgoing multipliers naturally break through DEF and net Pierce
        // adds outside DEF subtraction.
        var lowAtk = new StatBlock { Attack = 300 };
        var highDef = new StatBlock { Defense = 370 };
        var lowAtkHit = DamageResolver.Resolve(new DamagePacket { BaseAmount = 300, CoefficientBp = 10000, Policy = new DamagePolicy() },
            lowAtk, highDef, 10000, 0, -1, -1);
        Check(lowAtkHit.WasEndured && lowAtkHit.FormulaDamage == 0,
            "Low-ATK hit below DEF must naturally endure (0 damage): got " + lowAtkHit.FormulaDamage);
        var pierceAttacker = new StatBlock { Attack = 6000, PierceBp = 4500 };
        var tankDefender = new StatBlock { Defense = 6400, ResistanceBp = 2000 };
        var advantage240 = DamageResolver.Resolve(
            new DamagePacket { BaseAmount = 6000, CoefficientBp = 24000, Policy = new DamagePolicy { AttributeFactorBp = AttributeRules.AdvantageFactorBp } },
            pierceAttacker, tankDefender, 200000, 0, -1, -1);
        // Skill: max(0, 6000 * 2.4 * 1.3 - 6400) = 12320; Pierce: 6000 * (45% - 20%) = 1500; Total = 13820
        Check(advantage240.FormulaDamage == 13820,
            $"240% advantage hit with subtractive DEF + separate Pierce must equal 13820, got {advantage240.FormulaDamage}.");
        var pierceOnlyHit = DamageResolver.Resolve(
            new DamagePacket { BaseAmount = 300, CoefficientBp = 10000, Policy = new DamagePolicy() },
            new StatBlock { Attack = 300, PierceBp = 4000 }, new StatBlock { Defense = 600, ResistanceBp = 1000 }, 10000, 0, -1, -1);
        Check(!pierceOnlyHit.WasEndured && pierceOnlyHit.FormulaDamage == 90,
            $"Net Pierce must bypass DEF even when skill offense endures (expected 90, got {pierceOnlyHit.FormulaDamage}).");
        // Excess Resistance (above Pierce) reduces damage via 10000 / (10000 + excessResBp), even when DEF = 0 (Charge).
        var sucroseAttacker = new StatBlock { Attack = 5000, PierceBp = 3700 };
        var chargePolicyAdvantage = new DamagePolicy { AttributeFactorBp = AttributeRules.AdvantageFactorBp };
        var chargePolicyNeutral = new DamagePolicy { AttributeFactorBp = AttributeRules.NeutralFactorBp };
        var hinakoChargeHit = DamageResolver.Resolve(new DamagePacket { BaseAmount = 5000, CoefficientBp = 37500, Policy = chargePolicyAdvantage },
            sucroseAttacker, new StatBlock { Defense = 0, ResistanceBp = 14000 }, 200000, 0, -1, -1);
        var shermieChargeHit = DamageResolver.Resolve(new DamagePacket { BaseAmount = 5000, CoefficientBp = 37500, Policy = chargePolicyNeutral },
            sucroseAttacker, new StatBlock { Defense = 0, ResistanceBp = 2000 }, 200000, 0, -1, -1);
        Check(hinakoChargeHit.FormulaDamage < shermieChargeHit.FormulaDamage,
            $"High Resistance (140%) must mitigate Charge damage below a Neutral low-Resistance target ({hinakoChargeHit.FormulaDamage} vs {shermieChargeHit.FormulaDamage}).");
        var bypassResPolicy = new DamagePolicy { AttributeFactorBp = AttributeRules.AdvantageFactorBp, BypassResistance = true };
        var shatterChargeHit = DamageResolver.Resolve(new DamagePacket { BaseAmount = 5000, CoefficientBp = 37500, Policy = bypassResPolicy },
            sucroseAttacker, new StatBlock { Defense = 0, ResistanceBp = 14000 }, 200000, 0, -1, -1);
        Check(shatterChargeHit.FormulaDamage > hinakoChargeHit.FormulaDamage,
            $"BypassResistance/Shatter must bypass excess Resistance mitigation ({shatterChargeHit.FormulaDamage} vs {hinakoChargeHit.FormulaDamage}).");
        // Damage variance (0.90x - 1.10x) scales deterministically via VarianceBp.
        var varBase = DamageResolver.Resolve(new DamagePacket { BaseAmount = 1000, CoefficientBp = 10000, VarianceBp = 10000, Policy = new DamagePolicy() },
            new StatBlock { Attack = 1000 }, new StatBlock { Defense = 500 }, 10000, 0, -1, -1).FormulaDamage;
        var varMin = DamageResolver.Resolve(new DamagePacket { BaseAmount = 1000, CoefficientBp = 10000, VarianceBp = BattleEngine.DamageVarianceMinBp, Policy = new DamagePolicy() },
            new StatBlock { Attack = 1000 }, new StatBlock { Defense = 500 }, 10000, 0, -1, -1).FormulaDamage;
        var varMax = DamageResolver.Resolve(new DamagePacket { BaseAmount = 1000, CoefficientBp = 10000, VarianceBp = BattleEngine.DamageVarianceMaxBp, Policy = new DamagePolicy() },
            new StatBlock { Attack = 1000 }, new StatBlock { Defense = 500 }, 10000, 0, -1, -1).FormulaDamage;
        Check(varBase == 500 && varMin == 450 && varMax == 550,
            $"Damage variance endpoints must match 0.90x-1.10x (got min={varMin}, base={varBase}, max={varMax}).");
        // Shared stance reduces damage for both allies and the owner, redirecting ownerShareBp only from non-owner hits.
        var protector = Fighter("redirect-protector", 100000, 1000);
        var allyTarget = Fighter("redirect-ally", 100000, 1000);
        var attackerUnit = Fighter("redirect-attacker", 100000, 1000);
        var redirectState = BattleEngine.Create("redirect-check", new[] { protector, allyTarget }, null, new[] { attackerUnit }, null, 73);
        var pFighter = redirectState.Player.Fighters[0];
        var aFighter = redirectState.Player.Fighters[1];
        var eFighter = redirectState.Opponent.Fighters[0];
        var redirectStance = new StatusRecipeDefinition
        {
            Id = "test.shared.guard",
            Polarity = StatusPolarity.Buff,
            Behavior = StatusBehavior.Stance,
            DefaultDuration = 2,
            AllyDamageRedirectReductionBp = 5000, // 50% reduced on allies (including owner)
            OwnerRedirectedDamageBp = 3500        // 35% of reduced (50% * 35% = 17.5%) when protecting another ally
        };
        StatusSystem.Apply(pFighter, pFighter.Id, pFighter.Side, redirectStance, "stance", "setup", 1);
        var allyHit = new DamageResult { FormulaDamage = 10000, CalculatedDamage = 10000 };
        CombatPolicySystem.PrepareIncomingDamage(redirectState, eFighter, aFighter, allyHit, new DamagePolicy(), "redirect-test");
        Check(allyHit.FormulaDamage == 5000 && pFighter.Health == 100000 - 1750,
            $"Redirect must apply owner share to reduced damage only (ally={allyHit.FormulaDamage}, protectorLost={100000 - pFighter.Health}).");
        var selfHit = new DamageResult { FormulaDamage = 10000, CalculatedDamage = 10000 };
        var protectorHpBeforeSelf = pFighter.Health;
        CombatPolicySystem.PrepareIncomingDamage(redirectState, eFighter, pFighter, selfHit, new DamagePolicy(), "redirect-self-test");
        Check(selfHit.FormulaDamage == 5000 && pFighter.Health == protectorHpBeforeSelf,
            $"Shared stance reduction must include the owner without redirecting damage onto themselves (selfHit={selfHit.FormulaDamage}, hpBefore={protectorHpBeforeSelf}, hpAfter={pFighter.Health}).");
        // Paralyze immunity buff (status.immune.paralyze) must not be mistaken for Paralyze or purge stances.
        var immuneParalyze = new StatusRecipeDefinition
        {
            Id = "status.immune.paralyze",
            Polarity = StatusPolarity.Buff,
            DefaultDuration = 2,
            ImmuneStatusTags = { CombatTags.Paralyze }
        };
        Check(StatusSystem.Apply(pFighter, pFighter.Id, pFighter.Side, immuneParalyze, "immune-paralyze", "setup", 2).Accepted,
            "Paralyze immunity buff must apply.");
        Check(pFighter.Statuses.Instances.Exists(s => s.RecipeId == "test.shared.guard"),
            "Applying status.immune.paralyze must not purge active stances.");
        MultiHitFormulaPartitionChecks();
        Console.WriteLine("PASS: " + _assertions + " damage-reduction stage assertions.");
    }
}
