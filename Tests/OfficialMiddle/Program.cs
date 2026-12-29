using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Combat.AI;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;

internal static partial class Program
{
    private static int assertions;

    private static void Check(bool condition, string reason)
    {
        assertions++;
        if (!condition) throw new InvalidOperationException("ASSERTION FAILED: " + reason);
    }

    public static void Main(string[] args)
    {
        try
        {
            RunCoreMechanicChecks();
            if (args.Contains("--include-assets") || HasOfficialMiddleAssets())
            {
                RunAssetAndRosterChecks();
            }
            Console.WriteLine($"PASS: {assertions} Official-Middle assertions passed.");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL: " + ex);
            Environment.ExitCode = 1;
        }
    }

    private static void RunCoreMechanicChecks()
    {
        TestB1_DisablePowerGaugeGain();
        TestB2_ConfusionForceTargetSourceAndLowAtk();
        TestB3_FreezeBreakDamageBonus();
        TestB4_RemoveCardAndDrainGauge();
        TestB5_ReactionFilters_SingleTarget_DotType_Counter();
        TestB6_HighestCombatClassAndAllAlliesMatchFilter();
        TestB8_TargetQueryLowestHealthRatio();
        TestB9_MissingHealthDamageTakenModifier();
        TestB10_SurviveLethalChargesAndLethalSaveTriggered();
        TestB11_CounterMaxTriggers_Element_MissingHealth();
        TestB12_TeamElementalAuraCountAtLeast();
        TestB13_OperationProcChanceBp();
        TestBonus_RedirectShieldBreakFiresStatusRemoved();
        TestB14_DisableCardEffect();
        TestB15_EvilFlame();
        Console.WriteLine("Core mechanics B1-B15 + Redirect Shield Break verified.");
    }

    private static CharacterDefinition MakeTestFighter(
        string id,
        int attack = 500,
        int defense = 300,
        int maxHealth = 10000,
        int combatClass = 3500,
        string attribute = "attribute.blue",
        List<string> traits = null,
        EffectDefinition s1Effect = null,
        EffectDefinition s2Effect = null,
        EffectDefinition ultEffect = null,
        CardCategory s1Category = CardCategory.Attack,
        CardCategory s2Category = CardCategory.Attack,
        CardCategory ultCategory = CardCategory.Attack,
        EffectTargetScope s1Scope = EffectTargetScope.SelectedEnemy,
        EffectTargetScope s2Scope = EffectTargetScope.SelectedEnemy,
        EffectTargetScope ultScope = EffectTargetScope.SelectedEnemy,
        PassiveDefinition passive = null)
    {
        s1Effect ??= new EffectDefinition { Id = id + ".s1.r1", Kind = EffectKind.Damage, Target = s1Scope, CoefficientBp = 20000 };
        s2Effect ??= new EffectDefinition { Id = id + ".s2.r1", Kind = EffectKind.Damage, Target = s2Scope, CoefficientBp = 15000 };
        ultEffect ??= new EffectDefinition { Id = id + ".ult.t0", Kind = EffectKind.Damage, Target = ultScope, CoefficientBp = 40000 };

        var c = new CharacterDefinition
        {
            Id = id,
            SourceId = "test:" + id,
            DisplayName = id,
            FamilyId = "family." + id,
            SeriesId = "series.kof97",
            AttributeId = attribute,
            RarityId = "rarity.ssr",
            RuntimeReady = true,
            TraitIds = traits ?? new List<string> { "trait.kof" },
            BaseStats = new StatBlock
            {
                Attack = attack,
                Defense = defense,
                MaxHealth = maxHealth,
                CombatClass = combatClass,
                CritChanceBp = 0,
                CritDamageBp = 15000,
                BlockChanceBp = 0,
                RecoveryBp = 10000,
                ControlBp = 10000,
                AvoidanceBp = 10000,
                PerceptionBp = 10000
            },
            PassiveId = id + ".passive",
            Passive = passive ?? new PassiveDefinition { Id = id + ".passive" },
            HasUltimateCardSettings = true,
            UltimateCategory = ultCategory,
            UltimateTargetScope = ultScope
        };

        var skill1 = new SkillDefinition
        {
            Id = id + ".skill.1",
            Slot = 1,
            Category = s1Category,
            HasAuthoredCategory = true,
            TargetScope = s1Scope,
            Ranks = new List<SkillRankDefinition>()
        };
        var skill2 = new SkillDefinition
        {
            Id = id + ".skill.2",
            Slot = 2,
            Category = s2Category,
            HasAuthoredCategory = true,
            TargetScope = s2Scope,
            Ranks = new List<SkillRankDefinition>()
        };
        for (var r = 1; r <= 3; r++)
        {
            skill1.Ranks.Add(new SkillRankDefinition { Rank = r, HasCardKind = true, Category = s1Category, TargetScope = s1Scope, Effect = s1Effect.Clone() });
            skill2.Ranks.Add(new SkillRankDefinition { Rank = r, HasCardKind = true, Category = s2Category, TargetScope = s2Scope, Effect = s2Effect.Clone() });
        }
        c.Skills.Add(skill1);
        c.Skills.Add(skill2);
        for (var t = 0; t < 6; t++)
            c.UltimateTiers.Add(new UltimateTierDefinition { Tier = t, Category = ultCategory, Effect = ultEffect.Clone() });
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

    private static void TestB1_DisablePowerGaugeGain()
    {
        var f1 = MakeTestFighter("test.b1.hero", s1Effect: new EffectDefinition
        {
            Id = "b1.s1",
            Kind = EffectKind.Damage,
            Target = EffectTargetScope.SelectedEnemy,
            CoefficientBp = 10000,
            Sequence = new List<CardEffectStep>
            {
                new CardEffectStep
                {
                    Timing = CardEffectTiming.AfterAction,
                    Effect = new EffectOperationDefinition
                    {
                        Id = "b1.self-gauge",
                        Kind = EffectKind.ChangePowerGauge,
                        Target = EffectTargetScope.Self,
                        PowerGaugeAmount = 2
                    }
                }
            }
        });
        var f2 = MakeTestFighter("test.b1.enemy");
        var state = BattleEngine.Create("b1", new[] { f1 }, new[] { 0 }, new[] { f2 }, new[] { 0 }, 101, TeamSide.Player);
        var hero = state.Player.Fighters[0];
        var enemy = state.Opponent.Fighters[0];
        hero.PowerGauge = 2;

        var disableGauge = StandardEffectDatabase.CreateStatusRecipes().Find(r => r.Id == "status.debuff.disable-gauge-gain").Clone();
        var apply = StatusSystem.Apply(hero, enemy.Id, enemy.Side, disableGauge, "b1:dis", "init", 1, duration: 2);
        Check(apply.Accepted, "B1: disable-gauge-gain should apply.");
        Check(StatusSystem.IsPowerGaugeGainBlocked(hero), "B1: IsPowerGaugeGainBlocked should be true.");

        // Action gain + AfterAction +2 PG should both be blocked
        var card = state.Player.Hand.First(c => c.OwnerFighterId == hero.Id && c.SkillId == f1.Skills[0].Id);
        var next = PlaySingle(state, card, enemy.Id, "b1-act");
        var heroAfter = next.Player.FindFighter(hero.Id);
        Check(heroAfter.PowerGauge == 2, $"B1: Expected PG to stay 2 under disable-gauge-gain, got {heroAfter.PowerGauge}.");

        // Negative drain MUST still work
        var drained = CharacterPassiveRuntime.ChangePowerGauge(next, next.Opponent.Fighters[0], heroAfter, -1, "b1-drain");
        Check(drained == -1 && heroAfter.PowerGauge == 1, $"B1: Drain should still reduce PG to 1, got {heroAfter.PowerGauge}.");

        // Combined Ultimate | GainPowerGauge (Kula S2)
        var kulaDebuff = new StatusRecipeDefinition
        {
            Id = "status.test.kula-seal",
            Polarity = StatusPolarity.Debuff,
            Behavior = StatusBehavior.Disable,
            DisableMask = CardCategoryMask.Ultimate | CardCategoryMask.GainPowerGauge,
            DefaultDuration = 2
        };
        StatusSystem.Apply(enemy, hero.Id, hero.Side, kulaDebuff, "b1:kula", "init", 2, duration: 2);
        Check(StatusSystem.IsPowerGaugeGainBlocked(enemy), "B1: Kula debuff blocks gauge gain.");
        Check(StatusSystem.IsCardUseBlocked(enemy, CardCategory.Ultimate, 1, true), "B1: Kula debuff blocks Ultimate.");
        Check(!StatusSystem.IsCardUseBlocked(enemy, CardCategory.Attack, 1, false), "B1: Kula debuff allows regular Attack.");
    }

    private static void TestB2_ConfusionForceTargetSourceAndLowAtk()
    {
        var taunter = MakeTestFighter("test.b2.taunter", maxHealth: 20000);
        var debuffer = MakeTestFighter("test.b2.debuffer", maxHealth: 20000);
        var bystander = MakeTestFighter("test.b2.bystander", maxHealth: 20000);
        var enemy = MakeTestFighter("test.b2.enemy", attack: 1000, maxHealth: 20000,
            s1Scope: EffectTargetScope.SelectedEnemy,
            s2Scope: EffectTargetScope.AllEnemies);

        var state = BattleEngine.Create("b2",
            new[] { taunter, debuffer, bystander }, new[] { 0, 0, 0 },
            new[] { enemy }, new[] { 0 }, 202, TeamSide.Opponent);

        var pTaunt = state.Player.Fighters[0];
        var pDebuff = state.Player.Fighters[1];
        var pBystand = state.Player.Fighters[2];
        var oEnemy = state.Opponent.Fighters[0];

        // Put taunt on slot 0
        StatusSystem.Apply(pTaunt, pTaunt.Id, pTaunt.Side, new StatusRecipeDefinition
        {
            Id = "test.taunt", Polarity = StatusPolarity.Neutral, Behavior = StatusBehavior.Stance | StatusBehavior.Taunt, DefaultDuration = 2
        }, "b2:taunt", "init", 1);

        // Apply Confusion from slot 1 (debuffer) onto enemy
        var confusion = StandardEffectDatabase.CreateStatusRecipes().Find(r => r.Id == "status.debuff.confusion").Clone();
        var applied = StatusSystem.Apply(oEnemy, pDebuff.Id, pDebuff.Side, confusion, "b2:conf", "init", 2, duration: 2);
        Check(applied.Accepted, "B2: Confusion should apply.");
        Check(StatusSystem.GetEffectiveStats(oEnemy).Attack == 250,
            $"B2: Confusion should reduce ATK by 75% (1000 -> 250), got {StatusSystem.GetEffectiveStats(oEnemy).Attack}.");
        Check(CardTargetingSystem.GetForcedTarget(state, oEnemy)?.Id == pDebuff.Id,
            "B2: GetForcedTarget should return debuffer.");

        // 1) ST card aimed at bystander MUST hit debuffer (overriding both request and taunt!)
        var stCard = state.Opponent.Hand.First(c => c.SkillId == enemy.Skills[0].Id);
        var draft = new PlanDraft(state);
        Check(draft.QueuePlay(stCard.Id, pBystand.Id, out _), "B2: PlanDraft should accept play.");
        Check(draft.LastEvents.First(e => e.Kind == BattleEventKind.CardPlayed).TargetId == pDebuff.Id,
            "B2: PlanDraft preview target should be forced to debuffer.");

        var afterSt = PlaySingle(state, stCard, pBystand.Id, "b2-st");
        Check(afterSt.Player.FindFighter(pDebuff.Id).Health < 20000, "B2: ST attack hit debuffer.");
        Check(afterSt.Player.FindFighter(pTaunt.Id).Health == 20000, "B2: Taunter took no damage under confusion.");
        Check(afterSt.Player.FindFighter(pBystand.Id).Health == 20000, "B2: Bystander took no damage under confusion.");

        // 2) AoE card MUST ALSO hit ONLY debuffer
        var aoeCard = state.Opponent.Hand.First(c => c.SkillId == enemy.Skills[1].Id);
        var afterAoe = PlaySingle(state, aoeCard, pBystand.Id, "b2-aoe");
        Check(afterAoe.Player.FindFighter(pDebuff.Id).Health < 20000, "B2: AoE attack hit debuffer.");
        Check(afterAoe.Player.FindFighter(pTaunt.Id).Health == 20000, "B2: AoE under confusion did not hit slot 0.");
        Check(afterAoe.Player.FindFighter(pBystand.Id).Health == 20000, "B2: AoE under confusion did not hit slot 2.");
    }

    private static void TestB3_FreezeBreakDamageBonus()
    {
        var multiHit = new EffectDefinition
        {
            Id = "b3.s1",
            Kind = EffectKind.Damage,
            Target = EffectTargetScope.SelectedEnemy,
            CoefficientBp = 30000,
            Attack = new DamageAttackDefinition { HitCount = 3 }
        };
        var attacker = MakeTestFighter("test.b3.atk", attack: 600, s1Effect: multiHit);
        var defender = MakeTestFighter("test.b3.def", defense: 200, maxHealth: 50000);

        int RunWithFreezeBonus(int bonusBp)
        {
            var st = BattleEngine.Create("b3-" + bonusBp, new[] { attacker }, new[] { 0 }, new[] { defender }, new[] { 0 }, 303, TeamSide.Player);
            var freeze = StandardEffectDatabase.CreateStatusRecipes().Find(r => r.Id == StatusSystem.FreezeRecipeId).Clone();
            freeze.BreakDamageBonusBp = bonusBp;
            StatusSystem.Apply(st.Opponent.Fighters[0], st.Player.Fighters[0].Id, TeamSide.Player, freeze, "b3:frz", "init", 1, duration: 2);
            var card = st.Player.Hand.First(c => c.SkillId == attacker.Skills[0].Id);
            var next = PlaySingle(st, card, st.Opponent.Fighters[0].Id, "b3-hit");
            Check(!StatusSystem.IsFrozen(next.Opponent.Fighters[0]), "B3: Freeze should break on attack.");
            var cardDamage = next.Events
                .Where(e => e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.Card)
                .Sum(e => e.Amount);
            return cardDamage;
        }

        var dmg0 = RunWithFreezeBonus(0);
        var dmg80 = RunWithFreezeBonus(8000);
        var dmg200 = RunWithFreezeBonus(20000);
        Check(dmg0 > 0, "B3: Base damage must be positive.");
        Check(Math.Abs(dmg80 - (int)(dmg0 * 1.8)) <= 5, $"B3: R2 +80% freeze shatter expected ~{(int)(dmg0 * 1.8)}, got {dmg80} (base {dmg0}).");
        Check(Math.Abs(dmg200 - dmg0 * 3) <= 5, $"B3: R3 +200% freeze shatter expected ~{dmg0 * 3}, got {dmg200} (base {dmg0}).");
    }

    private static void TestB4_RemoveCardAndDrainGauge()
    {
        var removeEffect = new EffectDefinition
        {
            Id = "b4.s1",
            Kind = EffectKind.Damage,
            Target = EffectTargetScope.SelectedEnemy,
            CoefficientBp = 20000,
            Sequence = new List<CardEffectStep>
            {
                new CardEffectStep
                {
                    Timing = CardEffectTiming.AfterAction,
                    Effect = new EffectOperationDefinition
                    {
                        Id = "b4.remove",
                        Kind = EffectKind.RemoveCard,
                        Target = EffectTargetScope.SelectedEnemy,
                        Magnitude = 2,
                        DrainGaugePerCardRemoved = true
                    }
                }
            }
        };
        var hero = MakeTestFighter("test.b4.hero", s1Effect: removeEffect);
        var enemy = MakeTestFighter("test.b4.enemy");
        var state = BattleEngine.Create("b4", new[] { hero }, new[] { 0 }, new[] { enemy }, new[] { 0 }, 404, TeamSide.Player);
        var oEnemy = state.Opponent.Fighters[0];
        oEnemy.PowerGauge = 4;
        var enemyHandBefore = state.Opponent.Hand.Count(c => c.OwnerFighterId == oEnemy.Id && c.Kind == CardKind.Skill);
        Check(enemyHandBefore >= 3, "B4: Enemy starts with at least 3 skill cards.");

        var card = state.Player.Hand.First(c => c.SkillId == hero.Skills[0].Id);
        var next = PlaySingle(state, card, oEnemy.Id, "b4-play");
        var removedEvents = next.Events.Count(e => e.Kind == BattleEventKind.CardRemoved && e.TargetId == oEnemy.Id);
        Check(removedEvents == 2, $"B4: Expected 2 CardRemoved events, got {removedEvents}.");
        // Note: Turn ended and opponent started their turn (which refills hand), so check PG right after action before turn-end/start!
        var pgEvents = next.Events.Where(e => e.Kind == BattleEventKind.PowerGaugeChanged && e.TargetId == oEnemy.Id && e.RootActionId == card.Id).ToList();
        Check(pgEvents.Sum(e => e.Amount) == -2, $"B4: Expected -2 PG drained by removing 2 cards, got {pgEvents.Sum(e => e.Amount)}.");
    }

    private static void TestB5_ReactionFilters_SingleTarget_DotType_Counter()
    {
        var passive = new PassiveDefinition
        {
            Id = "test.b5.passive",
            Reactions = new List<PassiveReactionDefinition>
            {
                new PassiveReactionDefinition
                {
                    Id = "st-only",
                    ExecutionVersion = 1,
                    Trigger = PassiveEventKind.DamageResolved,
                    DamageTiming = PassiveDamageTiming.FinalHit,
                    ActorRelation = PassiveRelation.Self,
                    TargetRelation = PassiveRelation.Enemies,
                    CardOriginOnly = true,
                    SingleTargetCardOnly = true,
                    LimitScope = PassiveLimitScope.RootActionTarget,
                    Commands = new List<PassiveCommandDefinition>
                    {
                        new PassiveCommandDefinition { Kind = PassiveCommandKind.IncrementCounter, CounterKey = "st_hits", Amount = 1 }
                    }
                },
                new PassiveReactionDefinition
                {
                    Id = "shock-dot-heal",
                    ExecutionVersion = 1,
                    Trigger = PassiveEventKind.DamageResolved,
                    ActorRelation = PassiveRelation.Self,
                    TargetRelation = PassiveRelation.Enemies,
                    FilterDamageFamily = true,
                    DamageFamily = DamageFamily.DamageOverTime,
                    RequiredDotType = DotType.Shock,
                    Commands = new List<PassiveCommandDefinition>
                    {
                        new PassiveCommandDefinition
                        {
                            Kind = PassiveCommandKind.ExecuteEffect,
                            ValueSource = PassiveValueSource.EventDamage,
                            EffectBinding = PassiveEffectBindingField.HealFixedAmount,
                            Amount = 1,
                            ScalingCoefficientBp = 25000,
                            Effect = new CardEffectOperationDefinition
                            {
                                Id = "heal-shock",
                                Kind = CardEffectOperationKind.Heal,
                                Target = EffectTargetScope.Self,
                                Value = new EffectValueDefinition { Source = EffectValueSource.Fixed, FixedAmount = 0, CoefficientBp = 10000 }
                            }
                        }
                    }
                }
            }
        };
        var hero = MakeTestFighter("test.b5.hero", maxHealth: 20000, passive: passive,
            s1Scope: EffectTargetScope.SelectedEnemy,
            s2Scope: EffectTargetScope.AllEnemies);
        var enemy = MakeTestFighter("test.b5.enemy", maxHealth: 20000);
        var state = BattleEngine.Create("b5", new[] { hero }, new[] { 0 }, new[] { enemy }, new[] { 0 }, 505, TeamSide.Player);
        var pHero = state.Player.Fighters[0];
        var oEnemy = state.Opponent.Fighters[0];

        // AoE attack must NOT increment st_hits
        var aoeCard = state.Player.Hand.First(c => c.SkillId == hero.Skills[1].Id);
        var afterAoe = PlaySingle(state, aoeCard, oEnemy.Id, "b5-aoe");
        Check(CharacterPassiveRuntime.Counter(afterAoe.Player.Fighters[0], "st_hits") == 0,
            "B5: SingleTargetCardOnly must NOT trigger on AoE card.");

        // ST attack MUST increment st_hits
        var stCard = state.Player.Hand.First(c => c.SkillId == hero.Skills[0].Id);
        var afterSt = PlaySingle(state, stCard, oEnemy.Id, "b5-st");
        Check(CharacterPassiveRuntime.Counter(afterSt.Player.Fighters[0], "st_hits") == 1,
            "B5: SingleTargetCardOnly MUST trigger on ST card.");

        // Shock DOT tick heals hero 250%, Bleed DOT tick does NOT
        var stateDot = BattleEngine.Create("b5-dot", new[] { hero }, new[] { 0 }, new[] { enemy }, new[] { 0 }, 506, TeamSide.Opponent);
        var hDot = stateDot.Player.Fighters[0];
        var eDot = stateDot.Opponent.Fighters[0];
        hDot.Health = 10000;
        var bleed = StandardEffectDatabase.CreateStatusRecipes().Find(r => r.Id == "status.debuff.bleed").Clone();
        StatusSystem.Apply(eDot, hDot.Id, TeamSide.Player, bleed, "b5:bleed", "init", 1,
            snapshot: new StatusSnapshot { TriggeringHealthDamage = 1000 }, duration: 2);
        var endBleed = PlaySingle(stateDot, stateDot.Opponent.Hand[0], hDot.Id, "b5-bleed-end");
        var healOnBleed = endBleed.Events.Any(e => e.Kind == BattleEventKind.HealApplied && e.TargetId == hDot.Id);
        Check(!healOnBleed, "B5: RequiredDotType=Shock must NOT trigger on Bleed tick.");

        var stateShock = BattleEngine.Create("b5-shock", new[] { hero }, new[] { 0 }, new[] { enemy }, new[] { 0 }, 507, TeamSide.Opponent);
        var hShock = stateShock.Player.Fighters[0];
        var eShock = stateShock.Opponent.Fighters[0];
        hShock.Health = 10000;
        var shock = StandardEffectDatabase.CreateStatusRecipes().Find(r => r.Id == "status.debuff.shock").Clone();
        StatusSystem.Apply(eShock, hShock.Id, TeamSide.Player, shock, "b5:shock", "init", 1,
            snapshot: new StatusSnapshot { TriggeringHealthDamage = 1000 }, duration: 2);
        var endShock = PlaySingle(stateShock, stateShock.Opponent.Hand[0], hShock.Id, "b5-shock-end");
        var shockTickDmg = endShock.Events.First(e => e.Kind == BattleEventKind.DamageApplied && e.DotType == DotType.Shock).Amount;
        var shockHeal = endShock.Events.FirstOrDefault(e => e.Kind == BattleEventKind.HealApplied && e.TargetId == hShock.Id);
        Check(shockHeal != null && shockHeal.Amount == shockTickDmg * 25 / 10,
            $"B5: Shock DOT tick ({shockTickDmg}) should heal hero for 250% ({shockTickDmg * 25 / 10}), got {shockHeal?.Amount}.");
    }

    private static void TestB6_HighestCombatClassAndAllAlliesMatchFilter()
    {
        var ioriPassive = new PassiveDefinition
        {
            Id = "test.b6.passive",
            Auras = new List<PassiveAuraDefinition>
            {
                new PassiveAuraDefinition
                {
                    Id = "highest-cc-atk",
                    Gate = new PassiveGate { Presence = PassivePresence.LivingActive },
                    Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
                    Conditions = new List<EffectConditionDefinition>
                    {
                        new EffectConditionDefinition { Kind = EffectConditionKind.OwnerHasHighestCombatClass }
                    },
                    Modifiers = new List<StatModifierDefinition>
                    {
                        new StatModifierDefinition { Target = ModifierTarget.StatBundle, Bundle = StatBundleKind.AttackRelated, Amount = 3000 }
                    }
                }
            },
            Reactions = new List<PassiveReactionDefinition>
            {
                new PassiveReactionDefinition
                {
                    Id = "highest-cc-pg",
                    ExecutionVersion = 1,
                    Trigger = PassiveEventKind.BattleStarted,
                    Gate = new PassiveGate { Presence = PassivePresence.LivingActive },
                    Conditions = new List<EffectConditionDefinition>
                    {
                        new EffectConditionDefinition { Kind = EffectConditionKind.OwnerHasHighestCombatClass }
                    },
                    Commands = new List<PassiveCommandDefinition>
                    {
                        new PassiveCommandDefinition { Kind = PassiveCommandKind.ChangePowerGauge, Amount = 1 }
                    }
                }
            }
        };

        var iori = MakeTestFighter("test.b6.iori", attack: 1000, combatClass: 4651,
            traits: new List<string> { "trait.orochi-blood" }, passive: ioriPassive);
        var weakEnemy = MakeTestFighter("test.b6.weak", combatClass: 3500);
        var strongEnemy = MakeTestFighter("test.b6.strong", combatClass: 5000);

        var sWin = BattleEngine.Create("b6-win", new[] { iori }, new[] { 0 }, new[] { weakEnemy }, new[] { 0 }, 601, TeamSide.Player);
        Check(sWin.Player.Fighters[0].PowerGauge == 1, $"B6: Highest CC should gain +1 PG at start, got {sWin.Player.Fighters[0].PowerGauge}.");
        Check(StatusSystem.GetEffectiveStats(sWin.Player.Fighters[0]).Attack == 1300, "B6: Highest CC should boost ATK by +30% (1000 -> 1300).");

        var sLose = BattleEngine.Create("b6-lose", new[] { iori }, new[] { 0 }, new[] { strongEnemy }, new[] { 0 }, 602, TeamSide.Player);
        Check(sLose.Player.Fighters[0].PowerGauge == 0, "B6: Lower CC should NOT gain +1 PG.");
        Check(StatusSystem.GetEffectiveStats(sLose.Player.Fighters[0]).Attack == 1000, "B6: Lower CC should NOT boost ATK.");

        // AllAlliesMatchFilter: passes with 3 Orochi allies, fails when 1 lacks trait
        var allyO1 = MakeTestFighter("test.b6.o1", traits: new List<string> { "trait.orochi-blood" });
        var allyO2 = MakeTestFighter("test.b6.o2", traits: new List<string> { "trait.orochi-blood" });
        var allyNonO = MakeTestFighter("test.b6.nono", traits: new List<string> { "trait.kof" });
        var cond = new EffectConditionDefinition
        {
            Kind = EffectConditionKind.AllAlliesMatchFilter,
            RosterFilter = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = true, TraitId = "trait.orochi-blood" }
        };

        var fullOrochi = BattleEngine.Create("b6-full", new[] { iori, allyO1, allyO2 }, new[] { 0, 0, 0 }, new[] { weakEnemy }, new[] { 0 }, 603, TeamSide.Player);
        Check(CardEffectSystem.ConditionsPass(new List<EffectConditionDefinition> { cond },
            new CardEffectContext { Battle = fullOrochi, EffectOwner = fullOrochi.Player.Fighters[0], Actor = fullOrochi.Player.Fighters[0] },
            fullOrochi.Player.Fighters[0]), "B6: AllAlliesMatchFilter should pass for 3/3 Orochi team.");

        var mixed = BattleEngine.Create("b6-mix", new[] { iori, allyO1, allyNonO }, new[] { 0, 0, 0 }, new[] { weakEnemy }, new[] { 0 }, 604, TeamSide.Player);
        Check(!CardEffectSystem.ConditionsPass(new List<EffectConditionDefinition> { cond },
            new CardEffectContext { Battle = mixed, EffectOwner = mixed.Player.Fighters[0], Actor = mixed.Player.Fighters[0] },
            mixed.Player.Fighters[0]), "B6: AllAlliesMatchFilter should fail when 1 ally lacks Orochi trait.");
    }

    private static void TestB8_TargetQueryLowestHealthRatio()
    {
        var tank = MakeTestFighter("test.b8.tank", maxHealth: 10000);
        var squishy = MakeTestFighter("test.b8.squishy", maxHealth: 5000);
        var enemy = MakeTestFighter("test.b8.enemy");
        var state = BattleEngine.Create("b8", new[] { tank, squishy }, new[] { 0, 0 }, new[] { enemy }, new[] { 0 }, 801, TeamSide.Player);
        state.Player.Fighters[0].Health = 4000;    // 40% HP
        state.Player.Fighters[1].Health = 3500;    // 70% HP

        var ctx = new CardEffectContext { Battle = state, EffectOwner = state.Player.Fighters[0], Actor = state.Player.Fighters[0] };
        var byFlat = TargetQuerySystem.Resolve(new TargetQueryDefinition
        {
            BaseScope = EffectTargetScope.AllAllies, Sort = TargetQuerySort.LowestHealth, Limit = 1
        }, ctx);
        var byRatio = TargetQuerySystem.Resolve(new TargetQueryDefinition
        {
            BaseScope = EffectTargetScope.AllAllies, Sort = TargetQuerySort.LowestHealthRatio, Limit = 1
        }, ctx);
        Check(byFlat[0].Id == state.Player.Fighters[1].Id, "B8: LowestHealth should pick squishy (3500 < 4000).");
        Check(byRatio[0].Id == state.Player.Fighters[0].Id, "B8: LowestHealthRatio should pick tank (40% < 70%).");
    }

    private static void TestB9_MissingHealthDamageTakenModifier()
    {
        var revivalist = new StatusRecipeDefinition
        {
            Id = "status.test.revivalist",
            Polarity = StatusPolarity.Buff,
            Behavior = StatusBehavior.Stat,
            DefaultDuration = 2,
            Modifiers = new List<StatModifierDefinition>
            {
                new StatModifierDefinition
                {
                    Target = ModifierTarget.DamageTaken,
                    Operation = ModifierOperation.PercentagePoints,
                    Amount = -40,
                    MissingHealthStepBp = 100
                }
            }
        };
        var errs = EffectRecipeValidator.Validate(new[] { revivalist }, null);
        Check(errs.Count == 0, "B9: EffectRecipeValidator should accept MissingHealthStepBp on DamageTaken: " + string.Join("; ", errs));

        var hero = MakeTestFighter("test.b9.hero", maxHealth: 10000);
        var enemy = MakeTestFighter("test.b9.enemy", attack: 500);
        var state = BattleEngine.Create("b9", new[] { hero }, new[] { 0 }, new[] { enemy }, new[] { 0 }, 901, TeamSide.Player);
        var pHero = state.Player.Fighters[0];
        var oEnemy = state.Opponent.Fighters[0];
        StatusSystem.Apply(pHero, pHero.Id, TeamSide.Player, revivalist, "b9:rev", "init", 1, duration: 2);

        pHero.Health = 10000;
        var polFull = StatusSystem.BuildDamagePolicy(oEnemy, pHero, DamageFamily.Normal);
        Check(polFull.IncomingDecreaseBp == 0, $"B9: At full HP reduction should be 0, got {polFull.IncomingDecreaseBp}.");

        pHero.Health = 5000; // 50% missing -> -40 * 50 = -2000 bp (20% reduction)
        var polHalf = StatusSystem.BuildDamagePolicy(oEnemy, pHero, DamageFamily.Normal);
        Check(polHalf.IncomingDecreaseBp == 2000, $"B9: At 50% missing HP reduction should be 2000 bp, got {polHalf.IncomingDecreaseBp}.");
    }

    private static void TestB10_SurviveLethalChargesAndLethalSaveTriggered()
    {
        var lethalPassive = new PassiveDefinition
        {
            Id = "test.b10.passive",
            Reactions = new List<PassiveReactionDefinition>
            {
                new PassiveReactionDefinition
                {
                    Id = "on-lethal-save",
                    ExecutionVersion = 1,
                    Trigger = PassiveEventKind.LethalSaveTriggered,
                    TargetRelation = PassiveRelation.Allies,
                    EventStatusRecipeId = "status.test.revivalist",
                    Commands = new List<PassiveCommandDefinition>
                    {
                        new PassiveCommandDefinition
                        {
                            Kind = PassiveCommandKind.ExecuteEffect,
                            Effect = new CardEffectOperationDefinition
                            {
                                Id = "atk-buff",
                                Kind = CardEffectOperationKind.ApplyStatus,
                                Target = EffectTargetScope.TriggerTarget,
                                Status = new StatusApplicationRecipe
                                {
                                    StatusRecipeId = "status.test.save-atk",
                                    InlineRecipe = new StatusRecipeDefinition
                                    {
                                        Id = "status.test.save-atk",
                                        Polarity = StatusPolarity.Buff,
                                        Behavior = StatusBehavior.Stat,
                                        DefaultDuration = 2,
                                        Modifiers = new List<StatModifierDefinition>
                                        {
                                            new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = StatId.Attack, Operation = ModifierOperation.PercentOfBase, Amount = 4000 }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        };

        var hero = MakeTestFighter("test.b10.hero", attack: 500, maxHealth: 1000, passive: lethalPassive);
        var killer = MakeTestFighter("test.b10.killer", attack: 5000, s1Effect: new EffectDefinition
        {
            Id = "b10.kill",
            Kind = EffectKind.Damage,
            Target = EffectTargetScope.SelectedEnemy,
            CoefficientBp = 50000,
            Attack = new DamageAttackDefinition { HitCount = 3 }
        });
        var state = BattleEngine.Create("b10", new[] { hero }, new[] { 0 }, new[] { killer }, new[] { 0 }, 1001, TeamSide.Opponent);
        var pHero = state.Player.Fighters[0];
        var saver = new StatusRecipeDefinition
        {
            Id = "status.test.revivalist",
            Polarity = StatusPolarity.Buff,
            Behavior = StatusBehavior.Stat,
            DefaultDuration = 3,
            SurviveLethalCharges = 1
        };
        StatusSystem.Apply(pHero, pHero.Id, TeamSide.Player, saver, "b10:save", "init", 1, duration: 3);

        // Card 1 (3 lethal hits): hero survives at 1 HP across all 3 hits, triggers ATK +40% once!
        var card1 = state.Opponent.Hand.First(c => c.SkillId == killer.Skills[0].Id);
        var after1 = PlaySingle(state, card1, pHero.Id, "b10-hit1");
        var h1 = after1.Player.Fighters[0];
        Check(h1.IsAlive && h1.Health == 1, $"B10: Hero should survive multi-hit lethal card at 1 HP, got alive={h1.IsAlive}, hp={h1.Health}.");
        Check(StatusSystem.Count(h1, recipeId: "status.test.save-atk") == 1, "B10: LethalSaveTriggered should grant +40% ATK buff.");
        Check(StatusSystem.GetEffectiveStats(h1).Attack == 700, $"B10: Hero ATK should be 700 (+40%), got {StatusSystem.GetEffectiveStats(h1).Attack}.");
        var saveEvents = after1.Events.Count(e => e.Kind == BattleEventKind.PassiveTriggered && e.Message == "LethalSave: status.test.revivalist");
        Check(saveEvents == 1, $"B10: Lethal save charge should fire exactly once on multi-hit card, fired {saveEvents}.");

        // Next enemy turn: second lethal card MUST defeat hero because charge is spent
        var skipPlayer = PlaySingle(after1, after1.Player.Hand[0], after1.Opponent.Fighters[0].Id, "b10-skip");
        var card2 = skipPlayer.Opponent.Hand.First(c => c.SkillId == killer.Skills[0].Id);
        var after2 = PlaySingle(skipPlayer, card2, h1.Id, "b10-hit2");
        Check(!after2.Player.Fighters[0].IsAlive, "B10: Second lethal card should defeat hero once charge is spent.");
    }

    private static void TestB11_CounterMaxTriggers_Element_MissingHealth()
    {
        var beidouStance = new EffectDefinition
        {
            Id = "b11.stance",
            Kind = EffectKind.ApplyStatus,
            Target = EffectTargetScope.Self,
            StatusRecipe = new StatusRecipeDefinition
            {
                Id = "status.test.beidou-counter",
                Polarity = StatusPolarity.Neutral,
                Behavior = StatusBehavior.Stance,
                DefaultDuration = 2,
                CounterEnabled = true,
                CounterMaxTriggers = 1,
                CounterCategory = CardCategory.Attack,
                CounterTarget = EffectTargetScope.AllEnemies,
                CounterEffect = new CounterEffectDefinition
                {
                    Kind = EffectKind.Damage,
                    Target = EffectTargetScope.AllEnemies,
                    DamageElement = ElementId.Electro,
                    Scaling = StatScaling.MissingHealth,
                    CoefficientBp = 25000
                }
            }
        };
        var beidou = MakeTestFighter("test.b11.beidou", attack: 300, defense: 300, maxHealth: 10000,
            traits: new List<string> { "trait.genshin-impact", "trait.genshin-electro" },
            s2Category: CardCategory.Stance, s2Scope: EffectTargetScope.Self, s2Effect: beidouStance);
        var e1 = MakeTestFighter("test.b11.e1", attack: 200, maxHealth: 20000);
        var e2 = MakeTestFighter("test.b11.e2", attack: 200, maxHealth: 20000);

        var state = BattleEngine.Create("b11", new[] { beidou }, new[] { 0 }, new[] { e1, e2 }, new[] { 0, 0 }, 1101, TeamSide.Opponent);
        var pBeidou = state.Player.Fighters[0];
        pBeidou.Health = 6000; // 4000 missing HP
        StatusSystem.Apply(pBeidou, pBeidou.Id, TeamSide.Player, beidouStance.StatusRecipe.Clone(), "b11:ctr", "init", 1, duration: 2);

        // Queue TWO enemy attacks in one turn!
        var c1 = state.Opponent.Hand.First(c => c.OwnerFighterId == state.Opponent.Fighters[0].Id);
        var c2 = state.Opponent.Hand.First(c => c.OwnerFighterId == state.Opponent.Fighters[1].Id);
        var plan = new TurnPlan
        {
            RequestId = "b11-two-attacks",
            ExpectedRevision = state.Revision,
            Actions = new List<PlannedAction>
            {
                new PlannedAction { CardId = c1.Id, TargetFighterId = pBeidou.Id },
                new PlannedAction { CardId = c2.Id, TargetFighterId = pBeidou.Id }
            }
        };
        Check(BattleEngine.TryResolvePlan(state, plan, out var next, out var err), "B11 plan failed: " + err);
        var counterStarts = next.Events.Count(e => e.Kind == BattleEventKind.CounterStarted);
        Check(counterStarts == 1, $"B11: CounterMaxTriggers=1 should counter exactly ONCE across 2 attacks, got {counterStarts}.");
        Check(StatusSystem.Count(next.Player.Fighters[0], recipeId: "status.test.beidou-counter") == 0,
            "B11: Counter stance should be consumed and removed after 1 trigger.");
        var consumeRemoved = next.Events.LastOrDefault(e => e.Kind == BattleEventKind.StatusRemoved && e.TargetId == pBeidou.Id);
        Check(consumeRemoved != null && string.IsNullOrEmpty(consumeRemoved.Message),
            "B11: Consumed counter stance StatusRemoved event must not carry a floating label message.");

        var counterDamages = next.Events.Where(e => e.Kind == BattleEventKind.DamageApplied && e.SourceId == pBeidou.Id).ToList();
        Check(counterDamages.Count == 2, $"B11: AoE counter should hit both enemies, got {counterDamages.Count} hits.");
        Check(counterDamages.All(e => e.DamageElement == ElementId.Electro), "B11: Counter hits must carry ElementId.Electro.");
        Check(next.Opponent.Fighters.All(f => f.ElementStatuses.Has(ElementId.Electro)),
            "B11: Genshin team Electro counter should apply Electro aura to all hit enemies.");
        // Missing HP was >= 4000 (plus e1's attack), 250% scaling produces big damage (> 1000) vs 300 ATK!
        Check(counterDamages[0].Amount > 1000, $"B11: MissingHealth 250% scaling expected > 1000 dmg, got {counterDamages[0].Amount}.");
    }

    private static void TestB12_TeamElementalAuraCountAtLeast()
    {
        var beidouPassive = new PassiveDefinition
        {
            Id = "test.b12.passive",
            Auras = new List<PassiveAuraDefinition>
            {
                new PassiveAuraDefinition
                {
                    Id = "electro-3-aura",
                    Gate = new PassiveGate { Presence = PassivePresence.LivingActive },
                    Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies },
                    Conditions = new List<EffectConditionDefinition>
                    {
                        new EffectConditionDefinition
                        {
                            Kind = EffectConditionKind.TeamElementalAuraCountAtLeast,
                            StringValue = "Electro",
                            Threshold = 3,
                            RosterFilter = new PassiveTargetFilter { Relation = PassiveRelation.Enemies }
                        }
                    },
                    Modifiers = new List<StatModifierDefinition>
                    {
                        new StatModifierDefinition
                        {
                            Target = ModifierTarget.ElementalDamageDealt,
                            Element = ElementId.Electro,
                            Operation = ModifierOperation.PercentagePoints,
                            Amount = 1500
                        }
                    }
                }
            }
        };
        var hero = MakeTestFighter("test.b12.hero", passive: beidouPassive);
        var e1 = MakeTestFighter("test.b12.e1");
        var e2 = MakeTestFighter("test.b12.e2");
        var e3 = MakeTestFighter("test.b12.e3");
        var state = BattleEngine.Create("b12", new[] { hero }, new[] { 0 }, new[] { e1, e2, e3 }, new[] { 0, 0, 0 }, 1201, TeamSide.Player);

        state.Opponent.Fighters[0].ElementStatuses.Apply(ElementId.Electro, state.Player.Fighters[0].Id, "e1", 0);
        state.Opponent.Fighters[1].ElementStatuses.Apply(ElementId.Electro, state.Player.Fighters[0].Id, "e2", 0);
        CharacterPassiveRuntime.Refresh(state);
        Check(!state.Player.Fighters[0].PassiveContributions.Any(c => c.Modifier.ResolvedTarget == ModifierTarget.ElementalDamageDealt),
            "B12: 2 Electro enemies should NOT activate threshold-3 aura.");

        state.Opponent.Fighters[2].ElementStatuses.Apply(ElementId.Electro, state.Player.Fighters[0].Id, "e3", 0);
        CharacterPassiveRuntime.Refresh(state);
        Check(state.Player.Fighters[0].PassiveContributions.Any(c =>
            c.Modifier.ResolvedTarget == ModifierTarget.ElementalDamageDealt && c.Modifier.ResolvedElement == ElementId.Electro && c.Modifier.Amount == 1500),
            "B12: 3 Electro enemies MUST activate +15% Electro damage aura.");
    }

    private static void TestB13_OperationProcChanceBp()
    {
        int CountDrains(int chanceBp, int trials)
        {
            var passive = new PassiveDefinition
            {
                Id = "test.b13.passive",
                Reactions = new List<PassiveReactionDefinition>
                {
                    new PassiveReactionDefinition
                    {
                        Id = "chance-drain",
                        ExecutionVersion = 1,
                        Trigger = PassiveEventKind.DamageResolved,
                        DamageTiming = PassiveDamageTiming.FinalHit,
                        ActorRelation = PassiveRelation.Self,
                        TargetRelation = PassiveRelation.Enemies,
                        LimitScope = PassiveLimitScope.RootActionTarget,
                        Commands = new List<PassiveCommandDefinition>
                        {
                            new PassiveCommandDefinition
                            {
                                Kind = PassiveCommandKind.ExecuteEffect,
                                Effect = new CardEffectOperationDefinition
                                {
                                    Id = "drain",
                                    Kind = CardEffectOperationKind.ChangePowerGauge,
                                    Target = EffectTargetScope.TriggerTarget,
                                    Magnitude = -1,
                                    ProcChanceBp = chanceBp
                                }
                            }
                        }
                    }
                }
            };
            var hero = MakeTestFighter("test.b13.hero", passive: passive);
            var enemy = MakeTestFighter("test.b13.enemy");
            var drained = 0;
            for (var seed = 1; seed <= trials; seed++)
            {
                var st = BattleEngine.Create("b13-" + chanceBp + "-" + seed, new[] { hero }, new[] { 0 }, new[] { enemy }, new[] { 0 }, (ulong)(1300 + seed), TeamSide.Player);
                st.Opponent.Fighters[0].PowerGauge = 3;
                var card = st.Player.Hand.First(c => c.OwnerFighterId == st.Player.Fighters[0].Id);
                var next = PlaySingle(st, card, st.Opponent.Fighters[0].Id, "b13-play");
                if (next.Opponent.Fighters[0].PowerGauge == 2) drained++;
            }
            return drained;
        }

        Check(CountDrains(0, 10) == 0, "B13: ProcChanceBp=0 must never drain.");
        Check(CountDrains(10000, 10) == 10, "B13: ProcChanceBp=10000 must always drain.");
        var mid = CountDrains(4000, 40);
        Check(mid > 5 && mid < 35, $"B13: ProcChanceBp=4000 expected ~16/40 drains, got {mid}/40.");
    }

    private static void TestBonus_RedirectShieldBreakFiresStatusRemoved()
    {
        var shieldBrokenPassive = new PassiveDefinition
        {
            Id = "test.redir.passive",
            Reactions = new List<PassiveReactionDefinition>
            {
                new PassiveReactionDefinition
                {
                    Id = "on-shield-broken",
                    ExecutionVersion = 1,
                    Trigger = PassiveEventKind.StatusRemoved,
                    TargetRelation = PassiveRelation.Self,
                    EventStatusRecipeId = "status.test.opening-shield",
                    FilterRemovalReason = true,
                    RemovalReason = StatusRemovalReason.Broken,
                    Commands = new List<PassiveCommandDefinition>
                    {
                        new PassiveCommandDefinition { Kind = PassiveCommandKind.IncrementCounter, CounterKey = "shield_broken", Amount = 1 }
                    }
                }
            }
        };
        var protector = MakeTestFighter("test.redir.prot", defense: 300, maxHealth: 20000, passive: shieldBrokenPassive);
        var ally = MakeTestFighter("test.redir.ally", maxHealth: 20000);
        var enemy = MakeTestFighter("test.redir.enemy", attack: 2000);

        var state = BattleEngine.Create("redir", new[] { protector, ally }, new[] { 0, 0 }, new[] { enemy }, new[] { 0 }, 1401, TeamSide.Opponent);
        var pProt = state.Player.Fighters[0];
        var pAlly = state.Player.Fighters[1];

        // Protector has redirect stance AND a small 200-HP barrier status
        StatusSystem.Apply(pProt, pProt.Id, TeamSide.Player, new StatusRecipeDefinition
        {
            Id = "status.test.redir", Polarity = StatusPolarity.Neutral, Behavior = StatusBehavior.Stance,
            DefaultDuration = 2, AllyDamageRedirectReductionBp = 5000, OwnerRedirectedDamageBp = 10000
        }, "r:stance", "init", 1);
        var barrierRecipe = new StatusRecipeDefinition
        {
            Id = "status.test.opening-shield", Polarity = StatusPolarity.Buff, Behavior = StatusBehavior.Barrier,
            DurationClock = StatusDurationClock.Permanent, BarrierSourceStat = BarrierSourceStat.Defense, BarrierCoefficientBp = 5000
        };
        var barrierRes = StatusSystem.Apply(pProt, pProt.Id, TeamSide.Player, barrierRecipe, "r:shield", "init", 2,
            snapshot: new StatusSnapshot { SourceDefense = 300 });
        barrierRes.Instance.ShieldRemaining = 150;
        pProt.Shield = 150;

        var card = state.Opponent.Hand.First(c => c.OwnerFighterId == state.Opponent.Fighters[0].Id);
        var next = PlaySingle(state, card, pAlly.Id, "redir-hit");
        var protAfter = next.Player.FindFighter(pProt.Id);
        Check(protAfter.Shield == 0, "Redirect: Protector shield should be depleted.");
        Check(StatusSystem.Count(protAfter, recipeId: "status.test.opening-shield") == 0, "Redirect: Depleted barrier status should be removed.");
        Check(CharacterPassiveRuntime.Counter(protAfter, "shield_broken") == 1,
            "Redirect: Depleted barrier status MUST fire StatusRemoved(Broken) reaction.");
    }

    private static void TestB14_DisableCardEffect()
    {
        var disableCardEffect = StandardEffectDatabase.CreateStatusRecipes()
            .Single(r => r.Id == "status.debuff.disable-card-effect");
        var disableExceptStanceRecovery = new StatusRecipeDefinition
        {
            Id = "status.disable.card-effect",
            NameKey = "Disable Card Effect",
            Polarity = StatusPolarity.Debuff,
            Behavior = StatusBehavior.Disable,
            DisableMask = CardCategoryMask.CardEffectsExceptStanceAndRecovery,
            DefaultDuration = 2,
            Tags = new List<string> { "disable.card-effect", "status.disable" }
        };
        var sampleBuff = new StatusRecipeDefinition
        {
            Id = "status.test.b14-buff",
            NameKey = "B14 Buff",
            Polarity = StatusPolarity.Buff,
            Behavior = StatusBehavior.Stat,
            DefaultDuration = 2
        };
        var sampleDebuff = new StatusRecipeDefinition
        {
            Id = "status.test.b14-debuff",
            NameKey = "B14 Debuff",
            Polarity = StatusPolarity.Debuff,
            Behavior = StatusBehavior.Stat,
            DefaultDuration = 2
        };
        var sampleStance = new StatusRecipeDefinition
        {
            Id = "status.test.b14-stance",
            NameKey = "B14 Stance",
            Polarity = StatusPolarity.Neutral,
            Behavior = StatusBehavior.Stance,
            DefaultDuration = 2
        };

        // 1. Attack card with Weakpoint keyword (3x vs debuffed) + AfterAction buff + AfterAction debuff
        var atkWithKeywordAndSteps = new EffectDefinition
        {
            Id = "b14.atk",
            Kind = EffectKind.Damage,
            Target = EffectTargetScope.SelectedEnemy,
            Scaling = StatScaling.Attack,
            CoefficientBp = 10000,
            KeywordId = "attack.weakpoint",
            Sequence = new List<CardEffectStep>
            {
                new CardEffectStep
                {
                    Timing = CardEffectTiming.AfterAction,
                    Effect = new EffectOperationDefinition
                    {
                        Id = "b14.atk.buff",
                        Kind = EffectKind.ApplyStatus,
                        Target = EffectTargetScope.Self,
                        StatusRecipe = sampleBuff.Clone()
                    }
                },
                new CardEffectStep
                {
                    Timing = CardEffectTiming.AfterAction,
                    Effect = new EffectOperationDefinition
                    {
                        Id = "b14.atk.debuff",
                        Kind = EffectKind.ApplyStatus,
                        Target = EffectTargetScope.SelectedEnemy,
                        StatusRecipe = sampleDebuff.Clone()
                    }
                }
            }
        };
        // 2. Buff card
        var buffEffect = new EffectDefinition
        {
            Id = "b14.buff",
            Kind = EffectKind.ApplyStatus,
            Target = EffectTargetScope.Self,
            StatusRecipe = sampleBuff.Clone()
        };
        // 3. Ultimate with Weakpoint + AfterAction buff (must NOT be disabled)
        var ultEffect = atkWithKeywordAndSteps.Clone();
        ultEffect.Id = "b14.ult";

        var hero = MakeTestFighter("test.b14.hero", attack: 1000, defense: 0, maxHealth: 20000,
            s1Category: CardCategory.AttackDebuff, s1Scope: EffectTargetScope.SelectedEnemy, s1Effect: atkWithKeywordAndSteps,
            s2Category: CardCategory.Buff, s2Scope: EffectTargetScope.Self, s2Effect: buffEffect,
            ultCategory: CardCategory.Attack, ultScope: EffectTargetScope.SelectedEnemy, ultEffect: ultEffect);
        var enemy = MakeTestFighter("test.b14.enemy", attack: 200, defense: 0, maxHealth: 50000);

        // Baseline without Disable Card Effect: Weakpoint triggers on debuffed enemy + buff & debuff apply.
        var baseState = BattleEngine.Create("b14-base", new[] { hero }, new[] { 0 }, new[] { enemy }, new[] { 0 }, 1410, TeamSide.Player);
        StatusSystem.Apply(baseState.Opponent.Fighters[0], baseState.Player.Fighters[0].Id, TeamSide.Player,
            new StatusRecipeDefinition { Id = "status.test.b14-predebuff", Polarity = StatusPolarity.Debuff, Behavior = StatusBehavior.Stat, DefaultDuration = 2 },
            "b14:pre", "init", 1);
        var baseAtkCard = new CardState
        {
            Id = "b14.card.atk", OwnerFighterId = baseState.Player.Fighters[0].Id, Kind = CardKind.Skill,
            SkillId = hero.Skills[0].Id, Rank = 1, Category = CardCategory.AttackDebuff, EffectCategory = CardCategory.AttackDebuff,
            TargetScope = EffectTargetScope.SelectedEnemy
        };
        baseState.Player.Hand.Add(baseAtkCard);
        var baseAfter = PlaySingle(baseState, baseAtkCard, baseState.Opponent.Fighters[0].Id, "b14-base-atk");
        var baseDmg = baseAfter.Events.Where(e => e.Kind == BattleEventKind.DamageApplied && e.CardId == baseAtkCard.Id).Sum(e => e.Amount);
        Check(StatusSystem.Count(baseAfter.Player.Fighters[0], recipeId: sampleBuff.Id) == 1, "B14 baseline: buff applies.");
        Check(StatusSystem.Count(baseAfter.Opponent.Fighters[0], recipeId: sampleDebuff.Id) == 1, "B14 baseline: debuff applies.");

        // With Disable Card Effect: card is NOT blocked, resolves base damage WITHOUT Weakpoint multiplier, and skips buff/debuff.
        var disState = BattleEngine.Create("b14-dis", new[] { hero }, new[] { 0 }, new[] { enemy }, new[] { 0 }, 1410, TeamSide.Player);
        StatusSystem.Apply(disState.Opponent.Fighters[0], disState.Player.Fighters[0].Id, TeamSide.Player,
            new StatusRecipeDefinition { Id = "status.test.b14-predebuff", Polarity = StatusPolarity.Debuff, Behavior = StatusBehavior.Stat, DefaultDuration = 2 },
            "b14:pre", "init", 1);
        StatusSystem.Apply(disState.Player.Fighters[0], disState.Opponent.Fighters[0].Id, TeamSide.Opponent,
            disableCardEffect.Clone(), "b14:dce", "init", 2, duration: 2);

        Check(!StatusSystem.IsCardUseBlocked(disState.Player.Fighters[0], CardCategory.AttackDebuff, 1, false, true),
            "B14: Disable Card Effect must NOT block using AttackDebuff card.");
        Check(!StatusSystem.IsCardUseBlocked(disState.Player.Fighters[0], CardCategory.Buff, 1, false, true),
            "B14: Disable Card Effect must NOT block using Buff card.");
        Check(StatusSystem.IsCardEffectDisabled(disState.Player.Fighters[0], CardCategory.AttackDebuff, false),
            "B14: AttackDebuff card effects must be disabled.");
        Check(StatusSystem.IsCardEffectDisabled(disState.Player.Fighters[0], CardCategory.Buff, false),
            "B14: Buff card effects must be disabled.");
        Check(StatusSystem.IsCardEffectDisabled(disState.Player.Fighters[0], CardCategory.Stance, false),
            "B14: Stance card effects must be disabled under CardEffects.");
        Check(!StatusSystem.IsCardEffectDisabled(disState.Player.Fighters[0], CardCategory.Recovery, false),
            "B14: Healing (Recovery) card effects must NOT be disabled.");
        Check(!StatusSystem.IsCardEffectDisabled(disState.Player.Fighters[0], CardCategory.Attack, true),
            "B14: Ultimate card effects must NOT be disabled.");

        var disAtkCard = baseAtkCard.Clone();
        disState.Player.Hand.Add(disAtkCard);
        var disAfterAtk = PlaySingle(disState, disAtkCard, disState.Opponent.Fighters[0].Id, "b14-dis-atk");
        Check(disAfterAtk.Events.Any(e => e.Kind == BattleEventKind.CardPlayed && e.CardId == disAtkCard.Id),
            "B14: Attack card must play normally under Disable Card Effect.");
        Check(!disAfterAtk.Events.Any(e => e.Kind == BattleEventKind.ActionFizzled && e.CardId == disAtkCard.Id),
            "B14: Attack card must NOT fizzle under Disable Card Effect.");
        var disDmg = disAfterAtk.Events.Where(e => e.Kind == BattleEventKind.DamageApplied && e.CardId == disAtkCard.Id).Sum(e => e.Amount);
        Check(disDmg > 0 && disDmg * 2 < baseDmg,
            $"B14: Disabled attack card must deal normal damage without Weakpoint multiplier (base={baseDmg}, disabled={disDmg}).");
        Check(StatusSystem.Count(disAfterAtk.Player.Fighters[0], recipeId: sampleBuff.Id) == 0,
            "B14: Attack card AfterAction buff must NOT apply under Disable Card Effect.");
        Check(StatusSystem.Count(disAfterAtk.Opponent.Fighters[0], recipeId: sampleDebuff.Id) == 0,
            "B14: Attack card AfterAction debuff must NOT apply under Disable Card Effect.");

        // Buff card under Disable Card Effect: plays normally, gains PG, applies NO buff.
        var disBuffState = BattleEngine.Create("b14-buff", new[] { hero }, new[] { 0 }, new[] { enemy }, new[] { 0 }, 1411, TeamSide.Player);
        StatusSystem.Apply(disBuffState.Player.Fighters[0], disBuffState.Opponent.Fighters[0].Id, TeamSide.Opponent,
            disableCardEffect.Clone(), "b14:dce-b", "init", 2, duration: 2);
        var disBuffCard = new CardState
        {
            Id = "b14.card.buff", OwnerFighterId = disBuffState.Player.Fighters[0].Id, Kind = CardKind.Skill,
            SkillId = hero.Skills[1].Id, Rank = 1, Category = CardCategory.Buff, EffectCategory = CardCategory.Buff,
            TargetScope = EffectTargetScope.Self
        };
        disBuffState.Player.Hand.Add(disBuffCard);
        var pgBeforeBuff = disBuffState.Player.Fighters[0].PowerGauge;
        var disAfterBuff = PlaySingle(disBuffState, disBuffCard, disBuffState.Player.Fighters[0].Id, "b14-dis-buff");
        Check(disAfterBuff.Events.Any(e => e.Kind == BattleEventKind.CardPlayed && e.CardId == disBuffCard.Id),
            "B14: Buff card must play normally under Disable Card Effect.");
        Check(disAfterBuff.Player.Fighters[0].PowerGauge > pgBeforeBuff,
            "B14: Buff card must still grant PG when played.");
        Check(StatusSystem.Count(disAfterBuff.Player.Fighters[0], recipeId: sampleBuff.Id) == 0,
            "B14: Buff card must NOT apply its buff under Disable Card Effect.");

        // Ultimate card under Disable Card Effect: NOT disabled (Weakpoint + AfterAction buff + debuff ALL apply).
        var disUltState = BattleEngine.Create("b14-ult", new[] { hero }, new[] { 0 }, new[] { enemy }, new[] { 0 }, 1410, TeamSide.Player);
        StatusSystem.Apply(disUltState.Opponent.Fighters[0], disUltState.Player.Fighters[0].Id, TeamSide.Player,
            new StatusRecipeDefinition { Id = "status.test.b14-predebuff", Polarity = StatusPolarity.Debuff, Behavior = StatusBehavior.Stat, DefaultDuration = 2 },
            "b14:pre-u", "init", 1);
        StatusSystem.Apply(disUltState.Player.Fighters[0], disUltState.Opponent.Fighters[0].Id, TeamSide.Opponent,
            disableCardEffect.Clone(), "b14:dce-u", "init", 2, duration: 2);
        disUltState.Player.Fighters[0].PowerGauge = 5;
        var disUltCard = new CardState
        {
            Id = "b14.card.ult", OwnerFighterId = disUltState.Player.Fighters[0].Id, Kind = CardKind.Ultimate,
            UltimateTier = 0, Category = CardCategory.Ultimate, EffectCategory = CardCategory.Attack,
            TargetScope = EffectTargetScope.SelectedEnemy
        };
        disUltState.Player.Hand.Add(disUltCard);
        var disAfterUlt = PlaySingle(disUltState, disUltCard, disUltState.Opponent.Fighters[0].Id, "b14-dis-ult");
        var ultDmg = disAfterUlt.Events.Where(e => e.Kind == BattleEventKind.DamageApplied && e.CardId == disUltCard.Id).Sum(e => e.Amount);
        Check(ultDmg > disDmg * 2,
            $"B14: Ultimate must keep its Weakpoint multiplier under Disable Card Effect (ult={ultDmg}, disabledAtk={disDmg}).");
        Check(StatusSystem.Count(disAfterUlt.Player.Fighters[0], recipeId: sampleBuff.Id) == 1,
            "B14: Ultimate AfterAction buff must still apply under Disable Card Effect.");
        Check(StatusSystem.Count(disAfterUlt.Opponent.Fighters[0], recipeId: sampleDebuff.Id) == 1,
            "B14: Ultimate AfterAction debuff must still apply under Disable Card Effect.");

        // Healing (Recovery) card & Stance card under Disable Card Effect vs ExceptStanceAndRecovery.
        var healEffect = new EffectDefinition
        {
            Id = "b14.heal", Kind = EffectKind.Heal, Target = EffectTargetScope.Self,
            HealScalingStat = StatId.Attack, HealCoefficientBp = 20000
        };
        var stanceEffect = new EffectDefinition
        {
            Id = "b14.stance", Kind = EffectKind.ApplyStatus, Target = EffectTargetScope.Self,
            StatusRecipe = sampleStance.Clone()
        };
        var supportHero = MakeTestFighter("test.b14.sup", attack: 1000, defense: 0, maxHealth: 20000,
            s1Category: CardCategory.Recovery, s1Scope: EffectTargetScope.Self, s1Effect: healEffect,
            s2Category: CardCategory.Stance, s2Scope: EffectTargetScope.Self, s2Effect: stanceEffect);

        var supState = BattleEngine.Create("b14-sup", new[] { supportHero }, new[] { 0 }, new[] { enemy }, new[] { 0 }, 1411, TeamSide.Player);
        supState.Player.Fighters[0].Health = 10000;
        StatusSystem.Apply(supState.Player.Fighters[0], supState.Opponent.Fighters[0].Id, TeamSide.Opponent,
            disableCardEffect.Clone(), "b14:dce-sup", "init", 1, duration: 2);
        var healCard = new CardState
        {
            Id = "b14.card.heal", OwnerFighterId = supState.Player.Fighters[0].Id, Kind = CardKind.Skill,
            SkillId = supportHero.Skills[0].Id, Rank = 1, Category = CardCategory.Recovery, EffectCategory = CardCategory.Recovery,
            TargetScope = EffectTargetScope.Self
        };
        supState.Player.Hand.Add(healCard);
        var afterHeal = PlaySingle(supState, healCard, supState.Player.Fighters[0].Id, "b14-heal");
        Check(afterHeal.Player.Fighters[0].Health > 10000,
            "B14: Healing (Recovery) card must still heal under Disable Card Effect.");

        var stanceState = BattleEngine.Create("b14-st", new[] { supportHero }, new[] { 0 }, new[] { enemy }, new[] { 0 }, 1412, TeamSide.Player);
        StatusSystem.Apply(stanceState.Player.Fighters[0], stanceState.Opponent.Fighters[0].Id, TeamSide.Opponent,
            disableCardEffect.Clone(), "b14:dce-st", "init", 1, duration: 2);
        var stanceCard = new CardState
        {
            Id = "b14.card.stance", OwnerFighterId = stanceState.Player.Fighters[0].Id, Kind = CardKind.Skill,
            SkillId = supportHero.Skills[1].Id, Rank = 1, Category = CardCategory.Stance, EffectCategory = CardCategory.Stance,
            TargetScope = EffectTargetScope.Self
        };
        stanceState.Player.Hand.Add(stanceCard);
        var afterStanceBlocked = PlaySingle(stanceState, stanceCard, stanceState.Player.Fighters[0].Id, "b14-stance-dis");
        Check(StatusSystem.Count(afterStanceBlocked.Player.Fighters[0], recipeId: sampleStance.Id) == 0,
            "B14: Stance card must NOT apply stance under CardEffects.");

        // Under CardEffectsExceptStanceAndRecovery, Stance card STILL applies stance.
        var supState2 = BattleEngine.Create("b14-sup2", new[] { supportHero }, new[] { 0 }, new[] { enemy }, new[] { 0 }, 1412, TeamSide.Player);
        StatusSystem.Apply(supState2.Player.Fighters[0], supState2.Opponent.Fighters[0].Id, TeamSide.Opponent,
            disableExceptStanceRecovery.Clone(), "b14:dce-exc", "init", 1, duration: 2);
        var stanceCard2 = stanceCard.Clone();
        stanceCard2.Id = "b14.card.stance2";
        supState2.Player.Hand.Add(stanceCard2);
        var afterStanceAllowed = PlaySingle(supState2, stanceCard2, supState2.Player.Fighters[0].Id, "b14-stance-ok");
        Check(StatusSystem.Count(afterStanceAllowed.Player.Fighters[0], recipeId: sampleStance.Id) == 1,
            "B14: Stance card must still apply stance under CardEffectsExceptStanceAndRecovery.");
    }

    private static void TestB15_EvilFlame()
    {
        var evilFlame = StandardEffectDatabase.CreateStatusRecipes()
            .Single(r => r.Id == "status.debuff.evil-flame");
        Check(evilFlame.Id != "status.debuff.ignite" && evilFlame.NameKey == "Evil Flame",
            "B15: Evil Flame must be distinct from Ignite.");
        Check((evilFlame.Behavior & StatusBehavior.DamageOverTime) != 0,
            "B15: Evil Flame must be a DoT type debuff.");
        Check(evilFlame.Tags.Contains(CombatTags.Ignite),
            "B15: Evil Flame must carry CombatTags.Ignite so Ignite passives work.");
        Check(evilFlame.EndTurnPowerGaugeLoss == 1,
            "B15: Evil Flame must reduce Power Gauge by 1 at target turn end.");
        Check(evilFlame.PeriodicDamage?.CoefficientBp == 4500 &&
              evilFlame.PeriodicDamage.Timing == StatusTickTiming.TargetTurnEnd &&
              evilFlame.PeriodicDamage.Scaling == StatusSnapshotScaling.TriggeringHealthDamage,
            "B15: Evil Flame must deal 45% of triggering damage at target turn end.");

        // Passive mimicking Orochi Chris: on Crit FinalHit, apply 1 stack of Evil Flame for 2 turns.
        // Plus a second passive reaction that requires TargetHasStatusTag(CombatTags.Ignite) to verify Ignite compatibility.
        var chrisPassive = new PassiveDefinition
        {
            Id = "test.b15.chris-passive",
            Reactions = new List<PassiveReactionDefinition>
            {
                new PassiveReactionDefinition
                {
                    Id = "crit-apply-evil-flame",
                    ExecutionVersion = 1,
                    Gate = new PassiveGate { Presence = PassivePresence.LivingActive },
                    Trigger = PassiveEventKind.DamageResolved,
                    DamageTiming = PassiveDamageTiming.FinalHit,
                    ActorRelation = PassiveRelation.Self,
                    TargetRelation = PassiveRelation.Enemies,
                    CardOriginOnly = true,
                    RequireCritical = true,
                    LimitScope = PassiveLimitScope.RootActionTarget,
                    MaximumActivations = 1,
                    Commands = new List<PassiveCommandDefinition>
                    {
                        new PassiveCommandDefinition
                        {
                            Kind = PassiveCommandKind.ExecuteEffect,
                            Effect = new CardEffectOperationDefinition
                            {
                                Id = "apply-evil-flame",
                                Kind = CardEffectOperationKind.ApplyStatus,
                                Target = EffectTargetScope.TriggerTarget,
                                Status = new StatusApplicationRecipe
                                {
                                    StatusRecipeId = "status.debuff.evil-flame",
                                    DurationOverride = 2,
                                    StackCount = 1,
                                    ProcChanceBp = 10000
                                }
                            }
                        }
                    }
                },
                new PassiveReactionDefinition
                {
                    Id = "ignite-synergy-check",
                    ExecutionVersion = 1,
                    Gate = new PassiveGate { Presence = PassivePresence.LivingActive },
                    Trigger = PassiveEventKind.AfterAction,
                    ActorRelation = PassiveRelation.Self,
                    TargetRelation = PassiveRelation.Enemies,
                    CardOriginOnly = true,
                    Conditions = new List<EffectConditionDefinition>
                    {
                        new EffectConditionDefinition
                        {
                            Kind = EffectConditionKind.TargetHasStatusTag,
                            Subject = ConditionSubject.EventTarget,
                            Tag = CombatTags.Ignite,
                            Threshold = 1
                        }
                    },
                    Commands = new List<PassiveCommandDefinition>
                    {
                        new PassiveCommandDefinition
                        {
                            Kind = PassiveCommandKind.IncrementCounter,
                            CounterKey = "ignite_passive_triggered",
                            Amount = 1
                        }
                    }
                }
            }
        };

        var guaranteedCritAtk = new EffectDefinition
        {
            Id = "b15.crit-atk",
            Kind = EffectKind.Damage,
            Target = EffectTargetScope.SelectedEnemy,
            Scaling = StatScaling.Attack,
            CoefficientBp = 10000,
            DamageProfile = new DamageProfileDefinition { GuaranteedCritical = true, CannotBlock = true }
        };
        var hero = MakeTestFighter("test.b15.chris", attack: 1000, defense: 0, maxHealth: 20000,
            s1Category: CardCategory.Attack, s1Scope: EffectTargetScope.SelectedEnemy, s1Effect: guaranteedCritAtk,
            passive: chrisPassive);
        var enemy = MakeTestFighter("test.b15.enemy", attack: 200, defense: 0, maxHealth: 50000);

        var state = BattleEngine.Create("b15", new[] { hero }, new[] { 0 }, new[] { enemy }, new[] { 0 }, 1501, TeamSide.Player);
        state.Opponent.Fighters[0].PowerGauge = 3;
        var card = new CardState
        {
            Id = "b15.card.s1", OwnerFighterId = state.Player.Fighters[0].Id, Kind = CardKind.Skill,
            SkillId = hero.Skills[0].Id, Rank = 1, Category = CardCategory.Attack, EffectCategory = CardCategory.Attack,
            TargetScope = EffectTargetScope.SelectedEnemy
        };
        state.Player.Hand.Add(card);

        var afterHit = PlaySingle(state, card, state.Opponent.Fighters[0].Id, "b15-hit");
        var targetAfterHit = afterHit.Opponent.Fighters[0];
        var hitHealthLoss = afterHit.Events
            .Where(e => e.Kind == BattleEventKind.DamageApplied && e.CardId == card.Id && e.TargetId == targetAfterHit.Id)
            .Sum(e => e.HealthLost);
        Check(hitHealthLoss > 0, "B15: Crit attack must deal health damage.");
        Check(StatusSystem.Count(targetAfterHit, recipeId: "status.debuff.evil-flame") == 1,
            "B15: Crit passive must apply 1 stack of Evil Flame.");
        Check(StatusSystem.Count(targetAfterHit, recipeId: "status.debuff.ignite") == 0,
            "B15: Evil Flame must NOT be applied as status.debuff.ignite.");
        Check(StatusSystem.Count(targetAfterHit, requiredTag: CombatTags.Ignite) == 1,
            "B15: Evil Flame must be counted as Ignite tag.");
        Check(CharacterPassiveRuntime.Counter(afterHit.Player.Fighters[0], "ignite_passive_triggered") == 1,
            "B15: Passive requiring CombatTags.Ignite must trigger when target has Evil Flame.");

        // End Opponent's turn -> Evil Flame ticks: -1 Power Gauge and 45% of triggering health damage as DoT.
        var hpBeforeEnd = targetAfterHit.Health;
        var pgBeforeEnd = targetAfterHit.PowerGauge;
        var endOpponentPlan = new TurnPlan { RequestId = "b15-opp-pass", ExpectedRevision = afterHit.Revision, Actions = new List<PlannedAction>() };
        Check(BattleEngine.TryResolvePlan(afterHit, endOpponentPlan, out var afterOppEnd, out var err), "B15 pass failed: " + err);
        var targetAfterEnd = afterOppEnd.Opponent.Fighters[0];
        Check(targetAfterEnd.PowerGauge == pgBeforeEnd - 1,
            $"B15: Evil Flame must reduce target Power Gauge by 1 at turn end (before={pgBeforeEnd}, after={targetAfterEnd.PowerGauge}).");
        var dotDamage = hpBeforeEnd - targetAfterEnd.Health;
        var expectedDot = (int)((long)hitHealthLoss * 4500 / 10000);
        Check(Math.Abs(dotDamage - expectedDot) <= 2,
            $"B15: Evil Flame must deal ~45% of triggering damage at turn end (expected~={expectedDot}, got={dotDamage}).");
    }

    private static bool HasOfficialMiddleAssets() =>
        System.IO.File.Exists(System.IO.Path.Combine(FindProjectRoot(), "Assets", "Project", "Data", "Character", "Official_Phase", "Official_KOF", "maylee01.asset"));
}
