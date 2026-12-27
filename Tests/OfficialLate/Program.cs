using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;
using FightingAllstar.Core.Studio;

internal static partial class Program
{
    private static int _assertions;

    private static int Main()
    {
        RunPhase0Checks();
        RunPhase1Checks();
        RunPhase2Checks();
        RunPhase3Checks();
        RunAssetAndRosterChecks();
        Console.WriteLine($"PASS: {_assertions} Official-Late assertions passed.");
        return 0;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("ASSERTION FAILED: " + message);
        _assertions++;
    }

    private static int CountStacks(FighterState f, string recipeId) =>
        f.Statuses.Instances.Where(s => s.RecipeId == recipeId).Sum(s => Math.Max(1, s.StackCount));

    private static CharacterDefinition MakeTestFighter(
        string id,
        string attribute = "attribute.red",
        string rarity = "rarity.ssr",
        int attack = 1000,
        int defense = 300,
        int maxHealth = 10000,
        int combatClass = 3000,
        int critChanceBp = 0,
        int critDamageBp = 15000,
        int evadeBp = 0,
        int perceptionBp = 10000,
        int controlBp = 10000,
        int avoidanceBp = 10000,
        List<string> traits = null,
        PassiveDefinition passive = null,
        EffectDefinition s1Effect = null,
        EffectDefinition s2Effect = null,
        EffectDefinition ultEffect = null,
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
                EvadeBp = evadeBp,
                PerceptionBp = perceptionBp,
                ControlBp = controlBp,
                AvoidanceBp = avoidanceBp,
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
            Category = CardCategory.Attack,
            HasAuthoredCategory = true,
            TargetScope = s1Effect?.Target ?? EffectTargetScope.SelectedEnemy,
            Ranks = new List<SkillRankDefinition>
            {
                new SkillRankDefinition { Rank = 1, HasCardKind = true, Category = CardCategory.Attack, TargetScope = s1Effect?.Target ?? EffectTargetScope.SelectedEnemy,
                    Effect = s1Effect ?? new EffectDefinition { Id = id + ".s1.e", Kind = EffectKind.Damage, Target = EffectTargetScope.SelectedEnemy, CoefficientBp = 10000 } }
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
                new SkillRankDefinition { Rank = 1, HasCardKind = true, Category = CardCategory.Attack, TargetScope = s2Effect?.Target ?? EffectTargetScope.SelectedEnemy,
                    Effect = s2Effect ?? new EffectDefinition { Id = id + ".s2.e", Kind = EffectKind.Damage, Target = EffectTargetScope.SelectedEnemy, CoefficientBp = 15000 } }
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

    // ══════════════════════════════════════════════════════════════
    // Phase 0: OPM Franchise, Custom DoT Coefficient, Uncapped Reflect
    // ══════════════════════════════════════════════════════════════
    private static void RunPhase0Checks()
    {
        Check(FranchiseTraits.MaterialSeriesId(new[] { "trait.opm" }) == "series.opm",
            "FranchiseTraits must map trait.opm -> series.opm.");
        Check(DungeonProfile.SeriesDisplayName("series.opm") == "One Punch Man",
            "DungeonProfile.SeriesDisplayName must recognize series.opm.");
        var opmRelic = ItemCatalog.Find(ItemCatalog.SeriesId("series.opm"));
        Check(opmRelic != null && opmRelic.SeriesId == "series.opm",
            "ItemCatalog must include an OPM series relic.");

        // Custom DoT coefficient preservation vs canonical Bleed 70%
        var canonical = StandardEffectDatabase.CreateStatusRecipes().Single(r => r.Id == "status.debuff.bleed").Clone();
        StandardDotRules.Normalize(canonical);
        Check(canonical.PeriodicDamage.CoefficientBp == 7000, "Canonical Bleed must normalize to 70% (7000 bp).");

        var customBleed = new StatusRecipeDefinition
        {
            Id = "status.custom.bleed-20",
            NameKey = "Bleed",
            Polarity = StatusPolarity.Debuff,
            Behavior = StatusBehavior.DamageOverTime,
            DefaultDuration = 2,
            Tags = new List<string> { CombatTags.Bleed, "status.dot" },
            PeriodicDamage = new PeriodicDamageDefinition
            {
                Timing = StatusTickTiming.TargetTurnEnd,
                Family = DamageFamily.DamageOverTime,
                DotType = DotType.Bleed,
                Scaling = StatusSnapshotScaling.TriggeringHealthDamage,
                CoefficientBp = 2000
            }
        };
        StandardDotRules.Normalize(customBleed);
        Check(customBleed.PeriodicDamage.CoefficientBp == 2000,
            $"Custom Bleed recipe must preserve 2000 bp, got {customBleed.PeriodicDamage.CoefficientBp}.");

        // Uncapped Reflect (>100% e.g. 200%)
        var attacker = MakeTestFighter("p0.atk", attack: 1000, maxHealth: 20000, defense: 0);
        var reflector = MakeTestFighter("p0.ref", attack: 500, maxHealth: 20000, defense: 0);
        var st = BattleEngine.Create("p0-reflect", new[] { attacker }, new[] { 0 }, new[] { reflector }, new[] { 0 }, 1001);
        var pAtk = st.Player.Fighters[0];
        var oRef = st.Opponent.Fighters[0];
        StatusSystem.Apply(oRef, oRef.Id, TeamSide.Opponent, new StatusRecipeDefinition
        {
            Id = "test.reflect-200",
            Polarity = StatusPolarity.Buff,
            Behavior = StatusBehavior.Stat,
            DefaultDuration = 2,
            Modifiers = { new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = StatId.ReflectDamage, Operation = ModifierOperation.PercentagePoints, Amount = 20000 } }
        }, "ref200", "init", 1);
        var card = InjectCard(st, pAtk, 1, 1);
        var after = PlaySingle(st, card, oRef.Id, "p0-ref-act");
        var dealt = 20000 - after.Opponent.Fighters[0].Health;
        var reflected = 20000 - after.Player.Fighters[0].Health;
        Check(dealt > 0 && reflected >= dealt * 19 / 10,
            $"200% Reflect expected ~2x dealt ({dealt * 2}), got reflected={reflected} vs dealt={dealt}.");
    }

    // ══════════════════════════════════════════════════════════════
    // Phase 1: Conditions, Scalings, RarityIds, AutoLowestHP, CannotCrit, EffectiveStat, Hydro Reaction
    // ══════════════════════════════════════════════════════════════
    private static void RunPhase1Checks()
    {
        var passive = new PassiveDefinition { Id = "p1.passive" };
        passive.Auras.Add(new PassiveAuraDefinition
        {
            Id = "p1.higher-cc",
            Gate = new PassiveGate { Presence = PassivePresence.LivingActive },
            Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
            Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.TeamCombatClassHigherThanEnemy, Subject = ConditionSubject.Owner } },
            Modifiers = { new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = StatId.Pierce, Operation = ModifierOperation.PercentagePoints, Amount = 4000 } }
        });
        passive.Auras.Add(new PassiveAuraDefinition
        {
            Id = "p1.rarity-filter",
            Gate = new PassiveGate { Presence = PassivePresence.LivingActive },
            Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, RarityIds = new List<string> { "rarity.r", "rarity.sr" } },
            Modifiers = { new StatModifierDefinition { Target = ModifierTarget.DamageDealt, Operation = ModifierOperation.PercentagePoints, Amount = 5500 } }
        });
        passive.Auras.Add(new PassiveAuraDefinition
        {
            Id = "p1.team-ult-lv",
            Gate = new PassiveGate { Presence = PassivePresence.LivingActive },
            Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
            Scaling = PassiveScaling.TeamUltimateLevel,
            ScalingRelation = PassiveRelation.Allies,
            MaximumUnits = 25,
            Modifiers = { new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = StatId.LifeSteal, Operation = ModifierOperation.PercentagePoints, Amount = 100 } }
        });
        passive.Auras.Add(new PassiveAuraDefinition
        {
            Id = "p1.hydro-react",
            Gate = new PassiveGate { Presence = PassivePresence.LivingActive },
            Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
            Modifiers = { new StatModifierDefinition { Target = ModifierTarget.ElementalReactionDamageDealt, Reaction = ElementalReactionId.None, Element = ElementId.Hydro, Operation = ModifierOperation.PercentagePoints, Amount = 1200 } }
        });
        var leader = MakeTestFighter("p1.leader", rarity: "rarity.ssr", combatClass: 5000, passive: passive);
        var srAlly = MakeTestFighter("p1.sr", rarity: "rarity.sr", combatClass: 3000);
        var enemy = MakeTestFighter("p1.enemy", rarity: "rarity.ssr", combatClass: 4000);

        // Team tiers: 2 -> Ult Lv 3, 4 -> Ult Lv 5 => Total Team Ultimate Level = 8 (8% Lifesteal)
        var st = BattleEngine.Create("p1-auras", new[] { leader, srAlly }, new[] { 2, 4 }, new[] { enemy }, new[] { 0 }, 1002);
        var effLeader = StatusSystem.GetEffectiveStats(st.Player.Fighters[0]);
        Check(effLeader.PierceBp == 4000, $"Expected +4000 Pierce when Team CC (8000) > Enemy CC (4000), got {effLeader.PierceBp}.");
        Check(effLeader.LifeStealBp == 800, $"Expected 800 LifestealBp for TeamUltLevel=8, got {effLeader.LifeStealBp}.");
        var srPol = StatusSystem.BuildDamagePolicy(st.Player.Fighters[1], st.Opponent.Fighters[0], DamageFamily.Normal);
        var ssrPol = StatusSystem.BuildDamagePolicy(st.Player.Fighters[0], st.Opponent.Fighters[0], DamageFamily.Normal);
        Check(srPol.OutgoingIncreaseBp == 5500, $"SR ally must receive RarityIds DamageDealt +5500, got {srPol.OutgoingIncreaseBp}.");
        Check(ssrPol.OutgoingIncreaseBp == 0, $"SSR leader must NOT receive R/SR bonus, got {ssrPol.OutgoingIncreaseBp}.");

        // Element-wide ElementalReactionDamageDealt (Hydro matches Vaporize, ElectroCharged, Freeze, NOT Melt)
        Check(ElementalReactionRules.GetReactionDamageBonusBp(st.Player.Fighters[0], ElementalReactionId.Vaporize) == 1200, "Hydro bonus matches Vaporize.");
        Check(ElementalReactionRules.GetReactionDamageBonusBp(st.Player.Fighters[0], ElementalReactionId.ElectroCharged) == 1200, "Hydro bonus matches ElectroCharged.");
        Check(ElementalReactionRules.GetReactionDamageBonusBp(st.Player.Fighters[0], ElementalReactionId.Freeze) == 1200, "Hydro bonus matches Freeze.");
        Check(ElementalReactionRules.GetReactionDamageBonusBp(st.Player.Fighters[0], ElementalReactionId.Melt) == 0, "Hydro bonus does NOT match Melt.");

        // AutoTargetLowestHealthEnemy
        var lowHpAtk = MakeTestFighter("p1.auto", attack: 1000, s1Effect: new EffectDefinition
        {
            Id = "p1.auto.s1",
            Kind = EffectKind.Damage,
            Target = EffectTargetScope.SelectedEnemy,
            CoefficientBp = 10000,
            TargetingRules = { new CardTargetingRuleDefinition { Id = "auto-low", Kind = CardTargetingRuleKind.AutoTargetLowestHealthEnemy } }
        });
        var eHigh = MakeTestFighter("p1.ehigh", maxHealth: 10000, defense: 0);
        var eLow = MakeTestFighter("p1.elow", maxHealth: 10000, defense: 0);
        var stAuto = BattleEngine.Create("p1-auto", new[] { lowHpAtk }, new[] { 0 }, new[] { eHigh, eLow }, new[] { 0, 0 }, 1003);
        stAuto.Opponent.Fighters[1].Health = 3000;
        var autoCard = InjectCard(stAuto, stAuto.Player.Fighters[0], 1, 1);
        var afterAuto = PlaySingle(stAuto, autoCard, stAuto.Opponent.Fighters[0].Id, "p1-auto-act");
        Check(afterAuto.Opponent.Fighters[0].Health == 10000 && afterAuto.Opponent.Fighters[1].Health < 3000,
            "AutoTargetLowestHealthEnemy must redirect attack from higher-HP enemy to lowest-HP enemy.");

        // CannotCrit + IncreaseCurrentDamageDealtByEffectiveStatPercent (CritChance = 100% -> +100% damage, never crits)
        var noCritEff = new EffectDefinition
        {
            Id = "p1.nocrit.s1",
            Kind = EffectKind.Damage,
            Target = EffectTargetScope.SelectedEnemy,
            CoefficientBp = 10000,
            DamageProfile = new DamageProfileDefinition { Id = "p1.nc", CannotCrit = true, CannotBlock = true },
            Sequence =
            {
                new CardEffectStep
                {
                    Timing = CardEffectTiming.BeforeDamage,
                    Effect = new EffectOperationDefinition
                    {
                        Id = "p1.crit-scale",
                        Kind = EffectKind.ExecuteCommand,
                        Command = new PassiveCommandDefinition
                        {
                            Kind = PassiveCommandKind.IncreaseCurrentDamageDealtByEffectiveStatPercent,
                            ScalingStat = StatId.CritChance,
                            ScalingCoefficientBp = 10000
                        }
                    }
                }
            }
        };
        var ncAttacker = MakeTestFighter("p1.nc.atk", attack: 1000, critChanceBp: 10000, critDamageBp: 25000, s1Effect: noCritEff);
        var ncTarget = MakeTestFighter("p1.nc.def", maxHealth: 20000, defense: 0);
        var stNc = BattleEngine.Create("p1-nc", new[] { ncAttacker }, new[] { 0 }, new[] { ncTarget }, new[] { 0 }, 1004);
        var ncCard = InjectCard(stNc, stNc.Player.Fighters[0], 1, 1);
        var afterNc = PlaySingle(stNc, ncCard, stNc.Opponent.Fighters[0].Id, "p1-nc-act");
        var ncEvt = afterNc.Events.First(e => e.Kind == BattleEventKind.DamageApplied);
        Check(!ncEvt.WasCritical, "DamageProfile.CannotCrit must prevent critical hits even at 100% CritChance.");
        Check(ncEvt.Amount >= 1800, $"IncreaseCurrentDamageDealtByEffectiveStatPercent expected ~2000 (+100% from 100% CritC), got {ncEvt.Amount}.");
    }

    // ══════════════════════════════════════════════════════════════
    // Phase 2: Evade vs Perception, Ult Bypass, Petrify, Broken Fracture, DotExplosion, DamageTakenDebuffPotency, StatusVisualData
    // ══════════════════════════════════════════════════════════════
    private static void RunPhase2Checks()
    {
        var evPassive = new PassiveDefinition { Id = "p2.ev.p" };
        evPassive.Reactions.Add(new PassiveReactionDefinition
        {
            Id = "p2.evade-electro",
            ExecutionVersion = 1,
            Trigger = PassiveEventKind.AttackEvaded,
            Gate = new PassiveGate { Presence = PassivePresence.LivingActive },
            TargetRelation = PassiveRelation.Self,
            Commands =
            {
                new PassiveCommandDefinition
                {
                    Kind = PassiveCommandKind.ExecuteEffect,
                    Effect = new CardEffectOperationDefinition
                    {
                        Id = "p2.apply-electro",
                        Kind = CardEffectOperationKind.ApplyElementalAura,
                        Target = EffectTargetScope.TriggerActor,
                        Element = ElementId.Electro
                    }
                }
            }
        });
        var attacker = MakeTestFighter("p2.atk", attack: 1000, perceptionBp: 10000);
        var evader = MakeTestFighter("p2.ev", maxHealth: 10000, evadeBp: 10000, passive: evPassive);
        var stEv = BattleEngine.Create("p2-ev", new[] { attacker }, new[] { 0 }, new[] { evader }, new[] { 0 }, 2001);
        var s1 = InjectCard(stEv, stEv.Player.Fighters[0], 1, 1);
        var afterSkill = PlaySingle(stEv, s1, stEv.Opponent.Fighters[0].Id, "p2-ev-skill");
        Check(afterSkill.Opponent.Fighters[0].Health == 10000, "100% Stat Evade must evade normal skill damage.");
        Check(afterSkill.Player.Fighters[0].ElementStatuses.Has(ElementId.Electro),
            "AttackEvaded + ApplyElementalAura must apply Electro aura to the attacker.");

        // Opponent passes so Player can act again, then Ultimate MUST bypass Stat Evade!
        var backToPlayer = PassTurn(afterSkill, "p2-ev-opp-pass");
        var ult = InjectCard(backToPlayer, backToPlayer.Player.Fighters[0], 0);
        var afterUlt = PlaySingle(backToPlayer, ult, backToPlayer.Opponent.Fighters[0].Id, "p2-ev-ult");
        Check(afterUlt.Opponent.Fighters[0].Health < 10000, "Ultimate MUST bypass Stat Evade.");

        // Petrify: purges non-grey statuses, blocks new non-grey statuses, disables cards, breaks on taking damage
        var petState = BattleEngine.Create("p2-pet", new[] { MakeTestFighter("p2.p1", attack: 500) }, new[] { 0 },
            new[] { MakeTestFighter("p2.p2", maxHealth: 10000, defense: 0) }, new[] { 0 }, 2002);
        var p1 = petState.Player.Fighters[0];
        var p2 = petState.Opponent.Fighters[0];
        StatusSystem.Apply(p2, p2.Id, TeamSide.Opponent, new StatusRecipeDefinition
        {
            Id = "test.normal-buff",
            Polarity = StatusPolarity.Buff,
            Color = StatusColor.Normal,
            Behavior = StatusBehavior.Stat,
            DefaultDuration = 3,
            Modifiers = { new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = StatId.Attack, Operation = ModifierOperation.PercentOfBase, Amount = 2000 } }
        }, "nb1", "init", 1);
        var petRecipe = StandardEffectDatabase.CreateStatusRecipes().Single(r => r.Id == "status.debuff.petrify");
        StatusSystem.Apply(p2, p1.Id, TeamSide.Player, petRecipe, "pet1", "init", 1);
        Check(!p2.Statuses.Instances.Any(s => s.RecipeId == "test.normal-buff"), "Petrify must purge non-grey statuses on apply.");
        Check(StatusSystem.BlocksNonGreyStatuses(p2), "Petrify must block new non-grey statuses while active.");
        Check(StatusSystem.IsCardUseBlocked(p2, CardCategory.Attack, 1, false), "Petrify must disable card usage.");
        var hitCard = InjectCard(petState, p1, 1, 1);
        var afterPetHit = PlaySingle(petState, hitCard, p2.Id, "p2-pet-break");
        Check(!afterPetHit.Opponent.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.debuff.petrify"),
            "Petrify must break upon taking damage.");

        // Broken Fracture: WhenTargetTakesDamage deals 120% of debuffer's ATK
        var debuffer = MakeTestFighter("p2.bf.deb", attack: 1000);
        var hitter = MakeTestFighter("p2.bf.hit", attack: 500);
        var bfTarget = MakeTestFighter("p2.bf.tgt", maxHealth: 20000, defense: 0);
        var stBf = BattleEngine.Create("p2-bf", new[] { debuffer, hitter }, new[] { 0, 0 }, new[] { bfTarget }, new[] { 0 }, 2003);
        var bfRecipe = StandardEffectDatabase.CreateStatusRecipes().Single(r => r.Id == "status.debuff.broken-fracture");
        StatusSystem.Apply(stBf.Opponent.Fighters[0], stBf.Player.Fighters[0].Id, TeamSide.Player, bfRecipe, "bf1", "init", 2);
        var bfCard = InjectCard(stBf, stBf.Player.Fighters[1], 1, 1);
        var afterBf = PlaySingle(stBf, bfCard, stBf.Opponent.Fighters[0].Id, "p2-bf-act");
        var bfEvent = afterBf.Events.FirstOrDefault(e => e.Kind == BattleEventKind.DamageApplied && e.StatusRecipeId == "status.debuff.broken-fracture");
        Check(bfEvent != null && bfEvent.Amount == 1200 && bfEvent.SourceId == stBf.Player.Fighters[0].Id,
            $"Broken Fracture expected 1200 dmg (120% of debuffer 1000 ATK), got amt={bfEvent?.Amount}, src={bfEvent?.SourceId}.");

        // DotExplosion (3x Shock)
        var expEff = new EffectDefinition
        {
            Id = "p2.dotexp",
            Kind = EffectKind.Damage,
            Target = EffectTargetScope.SelectedEnemy,
            CoefficientBp = 10000,
            KeywordId = "attack.dot-explosion",
            DotType = DotType.Shock,
            KeywordFactorBp = 30000
        };
        var dotExpUser = MakeTestFighter("p2.de.u", attack: 1000, s1Effect: expEff);
        var dotExpTarget = MakeTestFighter("p2.de.t", maxHealth: 20000, defense: 0);
        var stDe = BattleEngine.Create("p2-de", new[] { dotExpUser }, new[] { 0 }, new[] { dotExpTarget }, new[] { 0 }, 2004);
        var shockRecipe = StandardEffectDatabase.CreateStatusRecipes().Single(r => r.Id == "status.debuff.shock");
        StatusSystem.Apply(stDe.Opponent.Fighters[0], stDe.Player.Fighters[0].Id, TeamSide.Player, shockRecipe, "sh1", "init", 2,
            snapshot: new StatusSnapshot { SourceAttack = 1000, TriggeringHealthDamage = 1000 });
        var deCard = InjectCard(stDe, stDe.Player.Fighters[0], 1, 1);
        var afterDe = PlaySingle(stDe, deCard, stDe.Opponent.Fighters[0].Id, "p2-de-act");
        var deEvt = afterDe.Events.FirstOrDefault(e => e.Kind == BattleEventKind.DamageApplied && e.StatusRecipeId == "attack.dot-explosion");
        Check(deEvt != null && deEvt.Amount > 0, "DotExplosion must deal detonated Shock DoT damage.");
        Check(!afterDe.Opponent.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.debuff.shock"),
            "DotExplosion must consume Shock stacks on target.");

        // DamageTakenDebuffPotency (+100% -> doubles +20% Damage Taken debuff to +40% => IncomingDamageFactorBp = 14000)
        var ampPassive = new PassiveDefinition { Id = "p2.amp.p" };
        ampPassive.Auras.Add(new PassiveAuraDefinition
        {
            Id = "p2.amp.aura",
            Gate = new PassiveGate { Presence = PassivePresence.LivingActive },
            Targets = new PassiveTargetFilter { Relation = PassiveRelation.Enemies },
            Modifiers = { new StatModifierDefinition { Target = ModifierTarget.DamageTakenDebuffPotency, Operation = ModifierOperation.PercentagePoints, Amount = 10000 } }
        });
        var ampUser = MakeTestFighter("p2.amp", passive: ampPassive);
        var ampEnemy = MakeTestFighter("p2.amp.e");
        var stAmp = BattleEngine.Create("p2-amp", new[] { ampUser }, new[] { 0 }, new[] { ampEnemy }, new[] { 0 }, 2005);
        StatusSystem.Apply(stAmp.Opponent.Fighters[0], stAmp.Player.Fighters[0].Id, TeamSide.Player, new StatusRecipeDefinition
        {
            Id = "test.dt20",
            Polarity = StatusPolarity.Debuff,
            Behavior = StatusBehavior.Stat,
            DefaultDuration = 2,
            Modifiers = { new StatModifierDefinition { Target = ModifierTarget.DamageTaken, Operation = ModifierOperation.PercentagePoints, Amount = 2000 } }
        }, "dt20", "init", 1);
        var ampPol = StatusSystem.BuildDamagePolicy(stAmp.Player.Fighters[0], stAmp.Opponent.Fighters[0], DamageFamily.Normal);
        Check(ampPol.IncomingIncreaseBp == 4000,
            $"DamageTakenDebuffPotency +100% expected IncomingIncreaseBp=4000 (2x +20%), got {ampPol.IncomingIncreaseBp}.");

        // Verify all 5 new StatusVisualData assets exist
        var root = FindProjectRoot();
        foreach (var vis in new[] { "Petrify", "BrokenFracture", "Omen", "OPMFocus", "ElectroInfused" })
        {
            var p = Path.Combine(root, "Assets", "Project", "Data", "StatusData", vis + ".asset");
            Check(File.Exists(p) && File.Exists(p + ".meta"), $"Missing StatusVisualData asset/meta: {vis}");
        }
    }

    // ══════════════════════════════════════════════════════════════
    // Phase 3: Variable Ultimate Cost (3 PG) & Generated Ability Cast
    // ══════════════════════════════════════════════════════════════
    private static void RunPhase3Checks()
    {
        var p3Passive = new PassiveDefinition { Id = "p3.passive" };
        p3Passive.Policies.Add(new CombatPolicyDefinition
        {
            Id = "p3.ult3",
            Kind = CombatPolicyKind.UltimateGaugeCost,
            Gate = new PassiveGate { Presence = PassivePresence.LivingRoster },
            UltimateGaugeCost = 3
        });
        var cheapUlt = MakeTestFighter("p3.cheap", passive: p3Passive);
        var enemy = MakeTestFighter("p3.enemy", maxHealth: 20000);
        var st = BattleEngine.Create("p3-ult3", new[] { cheapUlt }, new[] { 0 }, new[] { enemy }, new[] { 0 }, 3001);
        var f = st.Player.Fighters[0];
        Check(PowerGaugeRules.GetUltimateCost(f) == 3, $"Expected Ultimate cost 3, got {PowerGaugeRules.GetUltimateCost(f)}.");
        f.PowerGauge = 2;
        var s1 = st.Player.Hand[0];
        var after = PlaySingle(st, s1, st.Opponent.Fighters[0].Id, "p3-gain");
        Check(after.Player.Fighters[0].PowerGauge == 3, "Fighter should reach 3 Power Gauge.");
        var nextPlayerTurn = PassTurn(after, "p3-opp-pass");
        Check(nextPlayerTurn.Player.Hand.Any(c => c.Kind == CardKind.Ultimate && c.OwnerFighterId == f.Id),
            "Reaching 3 Power Gauge with UltimateGaugeCost=3 must grant Ultimate card on next turn draw.");
    }
}
