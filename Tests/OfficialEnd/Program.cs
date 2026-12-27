using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;

internal static partial class Program
{
    private static int _assertions;

    private static int Main()
    {
        RunEngineExtensionChecks();
        RunAssetAndRosterChecks();
        Console.WriteLine($"PASS: {_assertions} Official-End assertions passed.");
        return 0;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("ASSERTION FAILED: " + message);
        _assertions++;
    }

    private static int CountStacks(FighterState f, string recipeId) =>
        f.Statuses.Instances.Where(s => s.RecipeId == recipeId).Sum(s => Math.Max(1, s.StackCount));

    private static IEnumerable<BattleEvent> NewEvents(BattleState before, BattleState after) =>
        after.Events.Skip(before.Events.Count);

    private static CharacterDefinition MakeTestFighter(
        string id,
        string attribute = "attribute.red",
        string rarity = "rarity.ssr",
        int attack = 1000,
        int defense = 300,
        int maxHealth = 20000,
        int combatClass = 3000,
        int critChanceBp = 0,
        int critDamageBp = 15000,
        int critResistBp = 0,
        int critDefenseBp = 0,
        int pierceBp = 0,
        int resistanceBp = 0,
        int blockChanceBp = 0,
        int blockPowerBp = 3000,
        int evadeBp = 0,
        int perceptionBp = 10000,
        List<string> traits = null,
        PassiveDefinition passive = null,
        EffectDefinition s1Effect = null,
        EffectDefinition s2Effect = null,
        EffectDefinition ultEffect = null,
        CardCategory s1Category = CardCategory.Attack,
        CardCategory ultCategory = CardCategory.Attack,
        EffectTargetScope ultScope = EffectTargetScope.SelectedEnemy)
    {
        var c = new CharacterDefinition
        {
            Id = id,
            SourceId = "test:" + id,
            DisplayName = id,
            FamilyId = "family." + id,
            SeriesId = "series.kof97",
            AttributeId = attribute,
            RarityId = rarity,
            RuntimeReady = true,
            TraitIds = traits ?? new List<string>(),
            BaseStats = new StatBlock
            {
                Attack = attack,
                Defense = defense,
                MaxHealth = maxHealth,
                CombatClass = combatClass,
                CritChanceBp = critChanceBp,
                CritDamageBp = critDamageBp,
                CritResistanceBp = critResistBp,
                CritDefenseBp = critDefenseBp,
                PierceBp = pierceBp,
                ResistanceBp = resistanceBp,
                BlockChanceBp = blockChanceBp,
                BlockPowerBp = blockPowerBp,
                EvadeBp = evadeBp,
                PerceptionBp = perceptionBp,
                ControlBp = 10000,
                AvoidanceBp = 10000,
                RecoveryBp = 10000
            },
            PassiveId = id + ".passive",
            Passive = passive ?? new PassiveDefinition { Id = id + ".passive" },
            HasUltimateCardSettings = true,
            UltimateCategory = ultCategory,
            UltimateTargetScope = ultScope
        };
        c.Skills.Add(new SkillDefinition
        {
            Id = id + ".s1",
            Slot = 1,
            Category = s1Category,
            HasAuthoredCategory = true,
            TargetScope = s1Effect?.Target ?? EffectTargetScope.SelectedEnemy,
            Ranks = new List<SkillRankDefinition>
            {
                new SkillRankDefinition
                {
                    Rank = 1,
                    HasCardKind = true,
                    Category = s1Category,
                    TargetScope = s1Effect?.Target ?? EffectTargetScope.SelectedEnemy,
                    Effect = s1Effect ?? new EffectDefinition { Id = id + ".s1.e", Kind = EffectKind.Damage, Target = EffectTargetScope.SelectedEnemy, CoefficientBp = 10000 }
                }
            }
        });
        c.Skills.Add(new SkillDefinition
        {
            Id = id + ".s2",
            Slot = 2,
            Category = CardCategory.Attack,
            HasAuthoredCategory = true,
            TargetScope = s2Effect?.Target ?? EffectTargetScope.SelectedEnemy,
            Ranks = new List<SkillRankDefinition>
            {
                new SkillRankDefinition
                {
                    Rank = 1,
                    HasCardKind = true,
                    Category = CardCategory.Attack,
                    TargetScope = s2Effect?.Target ?? EffectTargetScope.SelectedEnemy,
                    Effect = s2Effect ?? new EffectDefinition { Id = id + ".s2.e", Kind = EffectKind.Damage, Target = EffectTargetScope.SelectedEnemy, CoefficientBp = 15000 }
                }
            }
        });
        for (var t = 0; t <= 5; t++)
        {
            c.UltimateTiers.Add(new UltimateTierDefinition
            {
                Tier = t,
                Category = ultCategory,
                Effect = ultEffect?.Clone() ?? new EffectDefinition { Id = id + ".ult.e" + t, Kind = EffectKind.Damage, Target = ultScope, CoefficientBp = 30000 + t * 5000 }
            });
        }
        return c;
    }

    private static BattleState PlaySingle(BattleState state, CardState card, string targetId, string reqId)
    {
        var plan = new TurnPlan
        {
            RequestId = reqId,
            ExpectedRevision = state.Revision,
            Actions = new List<PlannedAction> { new PlannedAction { CardId = card.Id, TargetFighterId = targetId } }
        };
        Check(BattleEngine.TryResolvePlan(state, plan, out var next, out var error), $"Plan {reqId} failed: {error}");
        return next;
    }

    private static BattleState PassTurn(BattleState state, string reqId)
    {
        var plan = new TurnPlan
        {
            RequestId = reqId,
            ExpectedRevision = state.Revision,
            Actions = new List<PlannedAction>()
        };
        Check(BattleEngine.TryResolvePlan(state, plan, out var next, out var error), $"PassTurn {reqId} failed: {error}");
        return next;
    }

    private static void RunEngineExtensionChecks()
    {
        // 1. Franchise, phase roadmap, series relic, display name wiring
        Check(CharacterPhaseRules.TryParseRoadmap("OFFICIAL-END", out var mainP, out var subP)
              && mainP == CharacterMainPhase.OfficialRelease && subP == CharacterSubPhase.META,
            "OFFICIAL-END roadmap must map to OfficialRelease/META.");
        Check(CharacterPhaseRules.TryParseRoadmap("OFFICIAL-LATE", out mainP, out subP)
              && mainP == CharacterMainPhase.OfficialRelease && subP == CharacterSubPhase.Late,
            "OFFICIAL-LATE roadmap must map to OfficialRelease/Late.");
        Check(FranchiseTraits.MaterialSeriesId(new[] { "trait.doa" }) == "series.doa", "trait.doa -> series.doa");
        Check(FranchiseTraits.MaterialSeriesId(new[] { "trait.street-fighter" }) == "series.street-fighter", "trait.street-fighter -> series.street-fighter");
        Check(FranchiseTraits.MaterialSeriesId(new[] { "trait.guilty-gear" }) == "series.guilty-gear", "trait.guilty-gear -> series.guilty-gear");
        Check(DungeonProfile.SeriesDisplayName("series.doa") == "Dead or Alive", "DOA series display name");
        Check(DungeonProfile.SeriesDisplayName("series.street-fighter") == "Street Fighter", "Street Fighter series display name");
        Check(DungeonProfile.SeriesDisplayName("series.guilty-gear") == "Guilty Gear", "Guilty Gear series display name");
        foreach (var series in new[] { "series.doa", "series.street-fighter", "series.guilty-gear" })
        {
            var relic = ItemCatalog.Find(ItemCatalog.SeriesId(series));
            Check(relic != null && relic.SeriesId == series, $"Missing series relic for {series}");
        }

        // 2. BaseDamageReductionBp = 10000: plain hit deals 0, Crit / Outgoing Bonus / Pierce still deal damage
        var plainAtk = MakeTestFighter("ext.plain", attack: 1000, defense: 0, critChanceBp: 0, pierceBp: 0);
        var critAtk = MakeTestFighter("ext.crit", attack: 1000, defense: 0, critChanceBp: 10000, critDamageBp: 20000, pierceBp: 0);
        var pierceAtk = MakeTestFighter("ext.pierce", attack: 1000, defense: 0, critChanceBp: 0, pierceBp: 5000);
        var barrierDef = MakeTestFighter("ext.bdef", attack: 500, defense: 0, maxHealth: 20000, resistanceBp: 0, critResistBp: 0);
        var stBar = BattleEngine.Create("ext-bar", new[] { plainAtk, critAtk, pierceAtk }, new[] { 0, 0, 0 }, new[] { barrierDef }, new[] { 0 }, 9001);
        var bRecipe = new StatusRecipeDefinition
        {
            Id = "test.base-red-barrier",
            Polarity = StatusPolarity.Buff,
            Behavior = StatusBehavior.Barrier,
            DefaultDuration = 3,
            BaseDamageReductionBp = 10000,
            BarrierSourceStat = BarrierSourceStat.Attack,
            BarrierCoefficientBp = 50000
        };
        StatusSystem.Apply(stBar.Opponent.Fighters[0], stBar.Opponent.Fighters[0].Id, TeamSide.Opponent, bRecipe, "bar", "init", 1,
            snapshot: new StatusSnapshot { SourceAttack = 500 });

        var plainCard = InjectCard(stBar, stBar.Player.Fighters[0], 1, 1);
        var afterPlain = PlaySingle(stBar, plainCard, stBar.Opponent.Fighters[0].Id, "ext-plain-hit");
        var plainEvt = NewEvents(stBar, afterPlain).First(e => e.Kind == BattleEventKind.DamageApplied);
        Check(plainEvt.Amount == 0, $"BaseDamageReductionBp=10000 must reduce plain non-crit/0-pierce hit to 0, got {plainEvt.Amount}.");

        var backToP1 = PassTurn(afterPlain, "ext-bar-p2");
        var critCard = InjectCard(backToP1, backToP1.Player.Fighters[1], 1, 1);
        var afterCrit = PlaySingle(backToP1, critCard, backToP1.Opponent.Fighters[0].Id, "ext-crit-hit");
        var critEvt = NewEvents(backToP1, afterCrit).First(e => e.Kind == BattleEventKind.DamageApplied);
        Check(critEvt.WasCritical && critEvt.Amount > 0, $"Crit bonus damage must bypass BaseDamageReductionBp=10000, got amt={critEvt.Amount}, crit={critEvt.WasCritical}.");

        var backToP2 = PassTurn(afterCrit, "ext-bar-p3");
        var pierceCard = InjectCard(backToP2, backToP2.Player.Fighters[2], 1, 1);
        var afterPierce = PlaySingle(backToP2, pierceCard, backToP2.Opponent.Fighters[0].Id, "ext-pierce-hit");
        var pierceEvt = NewEvents(backToP2, afterPierce).First(e => e.Kind == BattleEventKind.DamageApplied);
        Check(pierceEvt.Amount > 0, $"Pierce bonus damage must bypass BaseDamageReductionBp=10000, got amt={pierceEvt.Amount}.");

        // 3. BasicStatRedistribution (DOA faction passive)
        var doaPassive = new PassiveDefinition { Id = "ext.doa.p" };
        doaPassive.Policies.Add(new CombatPolicyDefinition
        {
            Id = "ext.doa.redist",
            Kind = CombatPolicyKind.BasicStatRedistribution,
            Gate = new PassiveGate { Presence = PassivePresence.LivingActive },
            RedistributionStackBonusBp = 1000,
            RedistributionStackBudget = 3
        });
        var doaFighter = MakeTestFighter("ext.doa", attack: 1000, defense: 1000, maxHealth: 10000, passive: doaPassive);
        var dummyEnemy = MakeTestFighter("ext.doa.e", attack: 500, defense: 500, maxHealth: 10000);
        var stDoa = BattleEngine.Create("ext-doa", new[] { doaFighter }, new[] { 0 }, new[] { dummyEnemy }, new[] { 0 }, 9002);
        var d0 = StatusSystem.GetEffectiveStats(stDoa.Player.Fighters[0]);
        Check(d0.Attack == 1100 && d0.Defense == 1100 && d0.MaxHealth == 11000,
            $"DOA baseline must be +10%/+10%/+10% (1100/1100/11000), got {d0.Attack}/{d0.Defense}/{d0.MaxHealth}.");

        // Reduce ATK by -20%: 1 stack moves from HP to ATK -> ATK +20% (net 1000), DEF +10% (1100), HP +0% (10000)
        StatusSystem.Apply(stDoa.Player.Fighters[0], stDoa.Opponent.Fighters[0].Id, TeamSide.Opponent, new StatusRecipeDefinition
        {
            Id = "test.atk-down-20",
            Polarity = StatusPolarity.Debuff,
            Behavior = StatusBehavior.Stat,
            DefaultDuration = 2,
            Modifiers = { new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = StatId.Attack, Operation = ModifierOperation.PercentOfBase, Amount = -2000 } }
        }, "atk20", "init", 1);
        CharacterPassiveRuntime.Refresh(stDoa);
        var d1 = StatusSystem.GetEffectiveStats(stDoa.Player.Fighters[0]);
        Check(d1.Attack == 1000 && d1.Defense == 1100 && d1.MaxHealth == 10000,
            $"DOA -20% ATK expected 1000/1100/10000, got {d1.Attack}/{d1.Defense}/{d1.MaxHealth}.");

        // Also reduce DEF by -30% (larger deficit than ATK -20%): DEF has highest deficit (3 stacks needed) -> all 3 stacks move to DEF!
        StatusSystem.Apply(stDoa.Player.Fighters[0], stDoa.Opponent.Fighters[0].Id, TeamSide.Opponent, new StatusRecipeDefinition
        {
            Id = "test.def-down-30",
            Polarity = StatusPolarity.Debuff,
            Behavior = StatusBehavior.Stat,
            DefaultDuration = 2,
            Modifiers = { new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = StatId.Defense, Operation = ModifierOperation.PercentOfBase, Amount = -3000 } }
        }, "def30", "init", 1);
        CharacterPassiveRuntime.Refresh(stDoa);
        var d2 = StatusSystem.GetEffectiveStats(stDoa.Player.Fighters[0]);
        Check(d2.Defense == 1000 && d2.Attack == 800 && d2.MaxHealth == 10000,
            $"DOA -30% DEF + -20% ATK must prioritize highest reduced stat (DEF gets all 3 stacks -> 800/1000/10000), got {d2.Attack}/{d2.Defense}/{d2.MaxHealth}.");

        // 4. Clash: hero <4 orbs does NOT drain target PG; hero >=4 orbs drains 1 PG from target
        var clashEff = new EffectDefinition { Id = "ext.clash", Kind = EffectKind.Damage, Target = EffectTargetScope.SelectedEnemy, CoefficientBp = 10000, KeywordId = "attack.clash" };
        var clashUser = MakeTestFighter("ext.clash.u", attack: 1000, s1Effect: clashEff);
        var clashTarget = MakeTestFighter("ext.clash.t", maxHealth: 20000);
        var stCl = BattleEngine.Create("ext-clash", new[] { clashUser }, new[] { 0 }, new[] { clashTarget }, new[] { 0 }, 9003);
        stCl.Player.Fighters[0].PowerGauge = 2; // +1 from using card = 3 orbs (< 4)
        stCl.Opponent.Fighters[0].PowerGauge = 3;
        var clCard1 = InjectCard(stCl, stCl.Player.Fighters[0], 1, 1);
        var afterCl3 = PlaySingle(stCl, clCard1, stCl.Opponent.Fighters[0].Id, "ext-cl-3");
        Check(afterCl3.Opponent.Fighters[0].PowerGauge == 3, $"Clash must NOT drain target PG when hero has 3 orbs, got {afterCl3.Opponent.Fighters[0].PowerGauge}.");

        var stCl4 = PassTurn(afterCl3, "ext-cl-pass");
        stCl4.Player.Fighters[0].PowerGauge = 3; // +1 from using card = 4 orbs (>= 4)
        stCl4.Opponent.Fighters[0].PowerGauge = 4;
        var clCard2 = InjectCard(stCl4, stCl4.Player.Fighters[0], 1, 1);
        var afterCl4 = PlaySingle(stCl4, clCard2, stCl4.Opponent.Fighters[0].Id, "ext-cl-4");
        Check(afterCl4.Opponent.Fighters[0].PowerGauge == 3, $"Clash MUST drain 1 target PG when hero has 4+ orbs (4 -> 3), got {afterCl4.Opponent.Fighters[0].PowerGauge}.");

        // 5. RemoveCard skill-first priority, Ultimate-last fallback with PG drain
        var rmEff = new EffectDefinition
        {
            Id = "ext.rm",
            Kind = EffectKind.Damage,
            Target = EffectTargetScope.SelectedEnemy,
            CoefficientBp = 10000,
            Sequence =
            {
                new CardEffectStep
                {
                    Timing = CardEffectTiming.AfterAction,
                    Effect = new EffectOperationDefinition { Id = "ext.rm.op", Kind = EffectKind.RemoveCard, Target = EffectTargetScope.SelectedEnemy, Magnitude = 1, DrainGaugePerCardRemoved = true }
                }
            }
        };
        var rmUser = MakeTestFighter("ext.rm.u", attack: 500, s1Effect: rmEff);
        var rmVictim = MakeTestFighter("ext.rm.v", maxHealth: 20000);
        var stRm = BattleEngine.Create("ext-rm", new[] { rmUser }, new[] { 0 }, new[] { rmVictim }, new[] { 0 }, 9004);
        stRm.Opponent.Hand.Clear();
        var victimUlt = InjectCard(stRm, stRm.Opponent.Fighters[0], 0);
        var victimSkill = InjectCard(stRm, stRm.Opponent.Fighters[0], 1, 1);
        stRm.Opponent.Fighters[0].PowerGauge = 5;
        var rmCard1 = InjectCard(stRm, stRm.Player.Fighters[0], 1, 1);
        var afterRm1 = PlaySingle(stRm, rmCard1, stRm.Opponent.Fighters[0].Id, "ext-rm-1");
        var rmEvts1 = NewEvents(stRm, afterRm1).Where(e => e.Kind == BattleEventKind.CardRemoved && e.Message == "Card removed.").ToList();
        Check(rmEvts1.Count == 1 && rmEvts1[0].CardId == victimSkill.Id,
            $"RemoveCard must prioritize normal Skill cards before Ultimate cards (removed: {string.Join(",", rmEvts1.Select(e => e.CardId))}).");
        var drainEvt1 = NewEvents(stRm, afterRm1).FirstOrDefault(e => e.Kind == BattleEventKind.PowerGaugeChanged && e.RootActionId == rmCard1.Id && e.TargetId == stRm.Opponent.Fighters[0].Id && e.Amount < 0);
        Check(drainEvt1 != null && drainEvt1.Amount == -1 && drainEvt1.PowerGaugeAfter == 4,
            $"Removing 1 skill card must drain 1 PG (5 -> 4), got amt={drainEvt1?.Amount}, after={drainEvt1?.PowerGaugeAfter}.");

        // Now only Ultimate remains in victim hand -> RemoveCard must remove Ultimate AND drain PG as last choice
        var stRm2 = PassTurn(afterRm1, "ext-rm-pass");
        stRm2.Opponent.Hand.RemoveAll(c => c.Kind != CardKind.Ultimate);
        var onlyUlt = stRm2.Opponent.Hand.FirstOrDefault(c => c.Kind == CardKind.Ultimate) ?? InjectCard(stRm2, stRm2.Opponent.Fighters[0], 0);
        stRm2.Opponent.Fighters[0].PowerGauge = 5;
        var rmCard2 = InjectCard(stRm2, stRm2.Player.Fighters[0], 1, 1);
        var afterRm2 = PlaySingle(stRm2, rmCard2, stRm2.Opponent.Fighters[0].Id, "ext-rm-2");
        var rmEvts2 = NewEvents(stRm2, afterRm2).Where(e => e.Kind == BattleEventKind.CardRemoved && e.Message == "Card removed.").ToList();
        Check(rmEvts2.Count == 1 && rmEvts2[0].CardId == onlyUlt.Id,
            "RemoveCard must remove Ultimate card when no normal Skill cards exist.");
        var drainEvt2 = NewEvents(stRm2, afterRm2).FirstOrDefault(e => e.Kind == BattleEventKind.PowerGaugeChanged && e.RootActionId == rmCard2.Id && e.TargetId == stRm2.Opponent.Fighters[0].Id && e.Amount < 0);
        Check(drainEvt2 != null && drainEvt2.Amount == -1 && drainEvt2.PowerGaugeAfter == 4,
            $"Removing Ultimate as last choice must also drain PG (5 -> 4), got amt={drainEvt2?.Amount}, after={drainEvt2?.PowerGaugeAfter}.");

        // 6. StandardEffectDatabase includes status.debuff.disable-counter-followup
        Check(StandardEffectDatabase.CreateStatusRecipes().Any(r => r.Id == "status.debuff.disable-counter-followup"),
            "StandardEffectDatabase must include status.debuff.disable-counter-followup.");
    }
}
