using System;
using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace GenerateOfficialLate
{
    public static partial class OfficialLateRoster
    {
        // ──────────────────────────────────────────────────────────────
        // 3310: Iarian (Yellow SSR · OPM)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildIarian()
        {
            var id = "fighter.official.iarian";
            var c = BaseChar(3310, id, "notion:286e11f2024a4efdb0575f0a2050bbf3", "Iarian",
                "family.iarian", "series.opm", "attribute.yellow", "rarity.ssr", "Tanky Attacker",
                new[] { "trait.male", "trait.opm", "trait.opm-hero-team", "trait.opm-duelist" },
                Stats(3820, 485, 375, 6900, 25, 30, 15, 30, 155, 40, 50, blk: 15, blkp: 25),
                SsrGrowth(),
                "ศัตรูที่มีการเพิ่มดาเมจที่ได้รับเมื่อศัตรูดังกล่าวถูกโจมตีจะทำดาเมจเพิ่มเติม 150% ของพลังโจมตีตนเอง\nเมื่อตนเองถูกโจมตีจะลดดาเมจครั้งแรก 50% 1 ครั้งต่อเทิร์น\n[OPM : เมื่อเริ่มเทิร์นจะเพิ่มทุกเเสตท 5% (สะสมได้) เมื่อตนเองทำดาเมจจะใช้เเสตททั้งหมดและเพิ่มดาเมจโจมตีสกิลนั้น 10% ต่อเเสตทที่ลบ]",
                "When any ally attacks an enemy with a Damage Taken Up debuff, deal additional damage equal to <color=#FBBF24><b>150%</b></color> of Iarian's Attack.\nReduce the first hit Iarian takes each turn by <color=#FBBF24><b>50%</b></color>.\n[OPM] At turn start, gain 1 stack of OPM Focus (+5% All Stats). Damaging cards consume all stacks for <color=#FBBF24><b>+10%</b></color> damage per stack.");

            // User Q7: Iarian's 150% ATK additional damage is teamwide!
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "iarian-teamwide-dmg-taken-proc",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.FinalHit,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Allies,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                FilterDamageFamily = true,
                DamageFamily = DamageFamily.Normal,
                LimitScope = PassiveLimitScope.RootActionTarget,
                MaximumActivations = 1,
                Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.TargetHasDamageTakenDebuff, Subject = ConditionSubject.EventTarget } },
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "iarian.additional-150",
                        Kind = CardEffectOperationKind.Damage,
                        Target = EffectTargetScope.TriggerTarget,
                        Damage = new DamageEffectRecipe
                        {
                            Family = DamageFamily.Additional,
                            Scaling = StatScaling.Attack,
                            StatSource = DamageStatSource.EffectOwner,
                            CoefficientBp = 15000,
                            CannotCrit = true,
                            CannotBlock = true
                        }
                    })
                }
            });
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "iarian-first-hit-reduce-50",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.BeforeDamageCommit,
                Gate = Gate(PassivePresence.LivingActive),
                TargetRelation = PassiveRelation.Self,
                LimitScope = PassiveLimitScope.OwnerTurn,
                MaximumActivations = 1,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "iarian.reduce-50",
                        Kind = CardEffectOperationKind.ReduceCurrentDamage,
                        Target = EffectTargetScope.Self,
                        Magnitude = 5000
                    })
                }
            });
            AddOpmTrait(c, damagePerStackBp: 1000);

            c.Skills.Add(MakeSkill(id, 1, CardCategory.AttackDebuff, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r1", 12000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, TargetStatus(id + ".s1.dt1", "status.increase.damage-taken", "Damage Taken Up", StatusPolarity.Debuff, EffectTargetScope.SelectedEnemy, 2, DmgTakenMod(2000)))),
                    "ทำดาเมจ 120% เพิ่มดาเมจที่ศัตรูได้รับ 20% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>120%</b></color> of Attack and increase target's Damage Taken by <color=#FBBF24><b>20%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r2", 24000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, TargetStatus(id + ".s1.dt2", "status.increase.damage-taken", "Damage Taken Up", StatusPolarity.Debuff, EffectTargetScope.SelectedEnemy, 2, DmgTakenMod(3000)))),
                    "ทำดาเมจ 240% เพิ่มดาเมจที่ศัตรูได้รับ 30% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>240%</b></color> of Attack and increase target's Damage Taken by <color=#FBBF24><b>30%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r3", 36000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, TargetStatus(id + ".s1.dt3", "status.increase.damage-taken", "Damage Taken Up", StatusPolarity.Debuff, EffectTargetScope.SelectedEnemy, 2, DmgTakenMod(4000)))),
                    "ทำดาเมจ 360% เพิ่มดาเมจที่ศัตรูได้รับ 40% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>360%</b></color> of Attack and increase target's Damage Taken by <color=#FBBF24><b>40%</b></color> for <color=#FBBF24><b>2 turns</b></color>.")));

            c.Skills.Add(MakeAoeCharge325(id, 2));

            SetUltimate(c, CardCategory.AttackDebuff, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockUp), tier =>
            {
                var coeff = 35000 + tier * 5000;
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockUp), null,
                        Step(CardEffectTiming.BeforeAction, TargetStatus(id + ".ult.dt", "status.increase.damage-taken", "Damage Taken Up",
                            StatusPolarity.Debuff, EffectTargetScope.AllEnemies, 2, DmgTakenMod(4000)))),
                    $"เพิ่มดาเมจที่ศัตรูได้รับ 40% 2 เทิร์น ทำดาเมจหมู่ {coeff / 100}%",
                    $"Increase all enemies' Damage Taken by <color=#FBBF24><b>40%</b></color> for <color=#FBBF24><b>2 turns</b></color>, then inflict damage equal to <color=#FBBF24><b>{coeff / 100}%</b></color> of Attack on all enemies.");
            });

            return new RosterSpec { Slug = "iarian", Folder = "Official_OPM", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3311: Lightning Max (Yellow SR · OPM)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildLightningMax()
        {
            var id = "fighter.official.lightning-max";
            var c = BaseChar(3311, id, "notion:44bcc628215d4e8c940bea290d6c6ad7", "Lightning Max",
                "family.lightning-max", "series.opm", "attribute.yellow", "rarity.sr", "Debuffer",
                new[] { "trait.male", "trait.fire-elements", "trait.opm", "trait.opm-hero-team", "trait.opm-cyborg" },
                Stats(3180, 330, 215, 4600, 25, 15, 10, 30, 150, 25, 30, ctrl: 105),
                SrGrowth(),
                "เมื่อโจมตีศัตรูติดเผาไหม้จะเพิ่มดาเมจที่ตนเองทำได้ 30% และสุ่มกระจายดีบัพเผาไหม้ไปยังศัตรูอีก 1 ราย (จำกัด 1 ดีบัพ)\n[OPM : เมื่อเริ่มเทิร์นจะเพิ่มทุกเเสตท 5% (สะสมได้) เมื่อใช้การ์ดโจมตีจะใช้เเสตททั้งหมดและเพิ่มดาเมจสกิลนั้น 20% ต่อเเสตท]",
                "When attacking an <color=#38BDF8><b>Ignited</b></color> enemy, deal <color=#FBBF24><b>+30%</b></color> damage and spread 1 Ignite stack to 1 random other enemy.\n[OPM] At turn start, gain 1 stack of OPM Focus (+5% All Stats). Damaging cards consume all stacks for <color=#FBBF24><b>+20%</b></color> damage per stack.");

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "lmax-ignite-dmg-up",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.BeforeDamage,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                FilterDamageFamily = true,
                DamageFamily = DamageFamily.Normal,
                Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.TargetHasStatusTag, Subject = ConditionSubject.OperationTarget, Tag = CombatTags.Ignite, Threshold = 1 } },
                Commands = { new PassiveCommandDefinition { Kind = PassiveCommandKind.IncreaseCurrentDamageDealtPercent, Amount = 3000 } }
            });
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "lmax-spread-ignite",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.FinalHit,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                FilterDamageFamily = true,
                DamageFamily = DamageFamily.Normal,
                LimitScope = PassiveLimitScope.RootActionTarget,
                MaximumActivations = 1,
                Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.TargetHasStatusTag, Subject = ConditionSubject.EventTarget, Tag = CombatTags.Ignite, Threshold = 1 } },
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "lmax.spread-ignite-op",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.AllEnemies,
                        TargetQuery = new TargetQueryDefinition
                        {
                            BaseScope = EffectTargetScope.AllEnemies,
                            Anchor = TargetQueryAnchor.Owner,
                            ExcludeEventTarget = true,
                            SampleCount = 1,
                            Limit = 1
                        },
                        Status = new StatusApplicationRecipe { StatusRecipeId = "status.debuff.ignite", DurationOverride = 3, StackCount = 1, ProcChanceBp = 10000 }
                    })
                }
            });
            AddOpmTrait(c, damagePerStackBp: 2000);

            c.Skills.Add(MakeSkill(id, 1, CardCategory.AttackDebuff, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r1", 18000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s1.ig1", "status.debuff.ignite", EffectTargetScope.SelectedEnemy, 3, stacks: 1))),
                    "ทำดาเมจ 180% ติดเผาไหม้ 1 อัน 3 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>180%</b></color> of Attack and apply 1 <color=#38BDF8><b>Ignite</b></color> for <color=#FBBF24><b>3 turns</b></color>."),
                (2, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r2", 24000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.BeforeAction, new EffectOperationDefinition { Id = id + ".s1.rm2", Kind = EffectKind.RemoveBuffs, Target = EffectTargetScope.SelectedEnemy }),
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s1.ig2", "status.debuff.ignite", EffectTargetScope.SelectedEnemy, 3, stacks: 2))),
                    "ถอดบัพ ทำดาเมจ 240% ติดเผาไหม้ 2 อัน 3 เทิร์น",
                    "Remove Buffs, inflict damage equal to <color=#FBBF24><b>240%</b></color> of Attack, and apply 2 <color=#38BDF8><b>Ignite</b></color> for <color=#FBBF24><b>3 turns</b></color>."),
                (3, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r3", 30000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.BeforeAction, new EffectOperationDefinition { Id = id + ".s1.rm3", Kind = EffectKind.RemoveBuffs, Target = EffectTargetScope.SelectedEnemy }),
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s1.ig3", "status.debuff.ignite", EffectTargetScope.SelectedEnemy, 3, stacks: 3))),
                    "ถอดบัพ ทำดาเมจ 300% ติดเผาไหม้ 3 อัน 3 เทิร์น",
                    "Remove Buffs, inflict damage equal to <color=#FBBF24><b>300%</b></color> of Attack, and apply 3 <color=#38BDF8><b>Ignite</b></color> for <color=#FBBF24><b>3 turns</b></color>.")));

            EffectOperationDefinition FragileStunOp(string eid) => new()
            {
                Id = eid,
                Kind = EffectKind.ApplyStatus,
                Target = EffectTargetScope.SelectedEnemy,
                StatusDurationOverride = 1,
                Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.TargetHasStatusTag, Subject = ConditionSubject.OperationTarget, Tag = CombatTags.Ignite, Threshold = 1 } },
                StatusRecipe = new StatusRecipeDefinition
                {
                    Id = "status.lightning-max.fragile-stun",
                    NameKey = "Stun",
                    Polarity = StatusPolarity.Debuff,
                    Behavior = StatusBehavior.Disable,
                    DisableMask = CardCategoryMask.AllCards,
                    BreakRule = StatusBreakRule.OnDamageTaken,
                    DefaultDuration = 1,
                    Tags = new List<string> { CombatTags.Stun, "status.disable" }
                }
            };

            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s2.r1", 15000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.detonate",
                    Step(CardEffectTiming.AfterDamage, FragileStunOp(id + ".s2.stun1"))),
                    "ทำดาเมจ 150% ห่ำหั่น หากศัตรูติดเผาไหม้จะสตั้น 1 เทิร์น (ถูกล้างเมื่อโดนดาเมจ)",
                    "Inflict <color=#38BDF8><b>Detonate</b></color> damage equal to <color=#FBBF24><b>150%</b></color> of Attack. If target is Ignited, <color=#38BDF8><b>Stun</b></color> for 1 turn (breaks on damage)."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s2.r2", 24000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.detonate",
                    Step(CardEffectTiming.AfterDamage, FragileStunOp(id + ".s2.stun2"))),
                    "ทำดาเมจ 240% ห่ำหั่น หากศัตรูติดเผาไหม้จะสตั้น 1 เทิร์น (ถูกล้างเมื่อโดนดาเมจ)",
                    "Inflict <color=#38BDF8><b>Detonate</b></color> damage equal to <color=#FBBF24><b>240%</b></color> of Attack. If target is Ignited, <color=#38BDF8><b>Stun</b></color> for 1 turn (breaks on damage)."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s2.r3", 40000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.detonate",
                    Step(CardEffectTiming.AfterDamage, FragileStunOp(id + ".s2.stun3"))),
                    "ทำดาเมจ 400% ห่ำหั่น หากศัตรูติดเผาไหม้จะสตั้น 1 เทิร์น (ถูกล้างเมื่อโดนดาเมจ)",
                    "Inflict <color=#38BDF8><b>Detonate</b></color> damage equal to <color=#FBBF24><b>400%</b></color> of Attack. If target is Ignited, <color=#38BDF8><b>Stun</b></color> for 1 turn (breaks on damage).")));

            SetUltimate(c, CardCategory.AttackDebuff, EffectTargetScope.SelectedEnemy, HitAnim(5, HitReaction.KnockUp), tier =>
            {
                var coeff = 50000 + tier * 5000;
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.SelectedEnemy, HitAnim(5, HitReaction.KnockUp), null,
                        Step(CardEffectTiming.BeforeAction, new EffectOperationDefinition { Id = id + ".ult.rmbuff", Kind = EffectKind.RemoveBuffs, Target = EffectTargetScope.SelectedEnemy }),
                        Step(CardEffectTiming.Damaging, new EffectOperationDefinition { Id = id + ".ult.rmstance", Kind = EffectKind.RemoveStance, Target = EffectTargetScope.SelectedEnemy }),
                        Step(CardEffectTiming.AfterDamage, ApplyStandardStatus(id + ".ult.stun", "status.debuff.stun", EffectTargetScope.SelectedEnemy, 1))),
                    $"ถอดบัพและตั้งท่า ทำดาเมจ {coeff / 100}% สตั้นศัตรู 1 เทิร์น",
                    $"Remove Buffs and Cancel Stances, inflict damage equal to <color=#FBBF24><b>{coeff / 100}%</b></color> of Attack on one enemy, and <color=#38BDF8><b>Stun</b></color> for <color=#FBBF24><b>1 turn</b></color>.");
            });

            return new RosterSpec { Slug = "lightning-max", Folder = "Official_OPM", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3312: Lily (Blue SR · OPM)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildLily()
        {
            var id = "fighter.official.lily";
            var c = BaseChar(3312, id, "notion:3bea1ade2a614466974c3f85150b0e9d", "Lily",
                "family.lily", "series.opm", "attribute.blue", "rarity.sr", "Supporter",
                new[] { "trait.women", "trait.opm", "trait.opm-female-team", "trait.opm-duelist", "trait.opm-hero-team" },
                Stats(3090, 300, 255, 4900, 25, 25, 10, 25, 145, 35, 40, rec: 110),
                SrGrowth(),
                "เพิ่มความสามารถด้านพลังป้องกันกับทีม \"OPM หญิง\" 30%\nเมื่อจัดทีมนักสู้ \"OPM หญิง\" จะลดดาเมจที่ได้รับ -20% 3 เทิร์น\n[OPM : เมื่อเริ่มเทิร์นจะเพิ่มทุกเเสตท 5% (สะสมได้) เมื่อใช้การ์ดโจมตีจะใช้เเสตททั้งหมดและเพิ่มดาเมจสกิลนั้น 20% ต่อเเสตท]",
                "Increase <color=#60A5FA><b>OPM Female</b></color> allies' Defense-Related Stats by <color=#FBBF24><b>30%</b></color> (On-Field only).\nIf all active allies are <color=#60A5FA><b>OPM Female</b></color>, reduce allies' Damage Taken by <color=#FBBF24><b>20%</b></color> for <color=#FBBF24><b>3 turns</b></color> at battle start.\n[OPM] At turn start, gain 1 stack of OPM Focus (+5% All Stats). Damaging cards consume all stacks for <color=#FBBF24><b>+20%</b></color> damage per stack.",
                passiveSourceType: "On-Field");

            // User Q4: Lily is OPM Female and her passive is On-Field only (LivingActive)!
            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "lily-opm-female-def-rel",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = false, TraitId = "trait.opm-female-team" },
                Modifiers = { BundleMod(StatBundleKind.DefenseRelated, 3000) }
            });
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "lily-opm-female-opening-dr",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.BattleStarted,
                Gate = Gate(PassivePresence.LivingActive),
                Conditions =
                {
                    new EffectConditionDefinition
                    {
                        Kind = EffectConditionKind.AllAlliesMatchFilter,
                        Subject = ConditionSubject.Owner,
                        RosterFilter = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = false, TraitId = "trait.opm-female-team" }
                    }
                },
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "lily.opening-dr-20",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.AllAllies,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.reduce.damage-taken",
                            DurationOverride = 3,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.reduce.damage-taken",
                                NameKey = "Damage Taken Down",
                                Polarity = StatusPolarity.Buff,
                                Behavior = StatusBehavior.Stat,
                                DefaultDuration = 3,
                                Modifiers = { DmgTakenMod(-2000) }
                            }
                        }
                    })
                }
            });
            AddOpmTrait(c, damagePerStackBp: 2000);

            c.Skills.Add(MakeAoePierce250(id, 1));
            c.Skills.Add(MakeStSever450(id, 2));

            SetUltimate(c, CardCategory.Attack, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockUp), tier =>
            {
                var coeff = 75000 + tier * 5000;
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockUp), null),
                    $"ทำดาเมจหมู่ {coeff / 100}%",
                    $"Inflict damage equal to <color=#FBBF24><b>{coeff / 100}%</b></color> of Attack on all enemies.");
            });

            return new RosterSpec { Slug = "lily", Folder = "Official_OPM", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3313: Mizuki (Red SR · OPM)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildMizuki()
        {
            var id = "fighter.official.mizuki";
            var c = BaseChar(3313, id, "notion:2c9ac9641a86434a8058136082dbd9b9", "Mizuki",
                "family.mizuki", "series.opm", "attribute.red", "rarity.sr", "4th Slot Support (Sub)",
                new[] { "trait.women", "trait.opm", "trait.opm-female-team", "trait.opm-hero-team", "trait.opm-grappler" },
                Stats(3150, 335, 235, 4800, 30, 20, 10, 25, 150, 30, 35),
                SrGrowth(),
                "เพิ่มดาเมจที่นักสู้ \"R-SR\" ทำได้ 55%\n[OPM : เมื่อเริ่มเทิร์นจะเพิ่มทุกเเสตท 5% (สะสมได้) เมื่อใช้การ์ดโจมตีจะใช้เเสตททั้งหมดและเพิ่มดาเมจสกิลนั้น 20% ต่อเเสตท]",
                "Increase <color=#60A5FA><b>R and SR allies</b></color>' Damage Dealt by <color=#FBBF24><b>55%</b></color> (works On-Field and in SUB).\n[OPM] At turn start, gain 1 stack of OPM Focus (+5% All Stats). Damaging cards consume all stacks for <color=#FBBF24><b>+20%</b></color> damage per stack.",
                passiveSourceType: "Off-Field");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "mizuki-r-sr-dmg-up",
                Gate = Gate(PassivePresence.LivingRoster),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = false, RarityIds = new List<string> { "rarity.r", "rarity.sr" } },
                Modifiers = { DmgDealtMod(5500) }
            });
            AddOpmTrait(c, damagePerStackBp: 2000);

            c.Skills.Add(MakeSkill(id, 1, CardCategory.Attack, EffectTargetScope.AllEnemies, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s1.r1", 15000, EffectTargetScope.AllEnemies, HitAnim(3), null),
                    "ทำดาเมจหมู่ 150%", "Inflict damage equal to <color=#FBBF24><b>150%</b></color> of Attack on all enemies."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s1.r2", 15000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.BeforeAction, new EffectOperationDefinition { Id = id + ".s1.rmb2", Kind = EffectKind.RemoveBuffs, Target = EffectTargetScope.AllEnemies })),
                    "ถอดบัพ ทำดาเมจหมู่ 150%", "Remove Buffs and inflict damage equal to <color=#FBBF24><b>150%</b></color> of Attack on all enemies."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s1.r3", 25000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.BeforeAction, new EffectOperationDefinition { Id = id + ".s1.rmb3", Kind = EffectKind.RemoveBuffs, Target = EffectTargetScope.AllEnemies }),
                    Step(CardEffectTiming.Damaging, new EffectOperationDefinition { Id = id + ".s1.rms3", Kind = EffectKind.RemoveStance, Target = EffectTargetScope.AllEnemies })),
                    "ถอดบัพและตั้งท่า ทำดาเมจหมู่ 250%", "Remove Buffs, Cancel Stances, and inflict damage equal to <color=#FBBF24><b>250%</b></color> of Attack on all enemies.")));

            EffectDefinition TeamAtkBuff(string eid, int atkBp, int dur) => new()
            {
                Id = eid,
                Kind = EffectKind.ApplyStatus,
                Target = EffectTargetScope.AllAllies,
                StatusDurationOverride = dur,
                StatusRecipe = new StatusRecipeDefinition
                {
                    Id = "status.increase.attack",
                    NameKey = "Attack Up",
                    Polarity = StatusPolarity.Buff,
                    Behavior = StatusBehavior.Stat,
                    DefaultDuration = dur,
                    Modifiers = { StatMod(StatId.Attack, ModifierOperation.PercentOfBase, atkBp) }
                }
            };

            c.Skills.Add(MakeSkill(id, 2, CardCategory.Buff, EffectTargetScope.AllAllies, null,
                (1, CardCategory.Buff, TeamAtkBuff(id + ".s2.r1", 2000, 2),
                    "เพิ่มพลังโจมตีทีม 20% 2 เทิร์น", "Increase all allies' Attack by <color=#FBBF24><b>20%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.Buff, TeamAtkBuff(id + ".s2.r2", 4000, 2),
                    "เพิ่มพลังโจมตีทีม 40% 2 เทิร์น", "Increase all allies' Attack by <color=#FBBF24><b>40%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.Buff, TeamAtkBuff(id + ".s2.r3", 6000, 3),
                    "เพิ่มพลังโจมตีทีม 60% 3 เทิร์น", "Increase all allies' Attack by <color=#FBBF24><b>60%</b></color> for <color=#FBBF24><b>3 turns</b></color>.")));

            SetUltimate(c, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(5, HitReaction.KnockUp), tier =>
            {
                var coeff = 80000 + tier * 5000;
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.SelectedEnemy, HitAnim(5, HitReaction.KnockUp), "attack.pierce"),
                    $"ทำดาเมจ {coeff / 100}% เจาะเกราะ",
                    $"Inflict <color=#38BDF8><b>Pierce</b></color> damage equal to <color=#FBBF24><b>{coeff / 100}%</b></color> of Attack on one enemy.");
            });

            return new RosterSpec { Slug = "mizuki", Folder = "Official_OPM", PassiveSourceType = 2, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3314: Okamaitachi (Blue SR · OPM)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildOkamaitachi()
        {
            var id = "fighter.official.okamaitachi";
            var c = BaseChar(3314, id, "notion:46e58fd124e44da6b0702431b486b604", "Okamaitachi",
                "family.okamaitachi", "series.opm", "attribute.blue", "rarity.sr", "Debuffer",
                new[] { "trait.women", "trait.opm", "trait.opm-female-team", "trait.opm-duelist", "trait.opm-hero-team" },
                Stats(3210, 345, 210, 4500, 25, 15, 10, 35, 155, 25, 25),
                SrGrowth(),
                "เสริมเอฟเฟคเพิ่มดาเมจที่ศัตรูได้รับเพิ่มเป็น 2x เท่า\nเมื่อตนเองโจมตีจะดีบัพเพิ่มดาเมจที่ศัตรูได้รับ +20% 2 เทิร์น\n[OPM : เมื่อเริ่มเทิร์นจะเพิ่มทุกเเสตท 5% (สะสมได้) เมื่อใช้การ์ดโจมตีจะใช้เเสตททั้งหมดและเพิ่มดาเมจสกิลนั้น 20% ต่อเเสตท]",
                "Double (<color=#FBBF24><b>2x</b></color>) the potency of Damage Taken Up debuffs on all enemies.\nWhen attacking, apply a <color=#FBBF24><b>+20%</b></color> Damage Taken Up debuff for <color=#FBBF24><b>2 turns</b></color>.\n[OPM] At turn start, gain 1 stack of OPM Focus (+5% All Stats). Damaging cards consume all stacks for <color=#FBBF24><b>+20%</b></color> damage per stack.");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "okamaitachi-2x-dmg-taken-debuffs",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Enemies, IncludeReserve = false },
                Modifiers =
                {
                    new StatModifierDefinition
                    {
                        Target = ModifierTarget.DamageTakenDebuffPotency,
                        Operation = ModifierOperation.PercentagePoints,
                        Amount = 10000
                    }
                }
            });
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "okamaitachi-attack-dmg-taken",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.FinalHit,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                FilterDamageFamily = true,
                DamageFamily = DamageFamily.Normal,
                LimitScope = PassiveLimitScope.RootActionTarget,
                MaximumActivations = 1,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "okamaitachi.apply-dt-20",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.TriggerTarget,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.increase.damage-taken",
                            DurationOverride = 2,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.increase.damage-taken",
                                NameKey = "Damage Taken Up",
                                Polarity = StatusPolarity.Debuff,
                                Behavior = StatusBehavior.Stat,
                                DefaultDuration = 2,
                                Modifiers = { DmgTakenMod(2000) }
                            }
                        }
                    })
                }
            });
            AddOpmTrait(c, damagePerStackBp: 2000);

            c.Skills.Add(MakeSkill(id, 1, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s1.r1", 15000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, GaugeOp(id + ".s1.pg1", EffectTargetScope.SelectedEnemy, -1))),
                    "ทำดาเมจ 150% ลดเกจ 1 จุด", "Inflict damage equal to <color=#FBBF24><b>150%</b></color> of Attack and deplete <color=#FBBF24><b>1</b></color> Power Gauge."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s1.r2", 27000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, GaugeOp(id + ".s1.pg2", EffectTargetScope.SelectedEnemy, -1))),
                    "ทำดาเมจ 270% ลดเกจ 1 จุด", "Inflict damage equal to <color=#FBBF24><b>270%</b></color> of Attack and deplete <color=#FBBF24><b>1</b></color> Power Gauge."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s1.r3", 45000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, GaugeOp(id + ".s1.pg3", EffectTargetScope.SelectedEnemy, -3))),
                    "ทำดาเมจ 450% ลดเกจ 3 จุด", "Inflict damage equal to <color=#FBBF24><b>450%</b></color> of Attack and deplete <color=#FBBF24><b>3</b></color> Power Gauge.")));

            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s2.r1", 12000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.weakpoint"),
                    "ทำดาเมจ 120% จุดอ่อน", "Inflict <color=#38BDF8><b>Weakpoint</b></color> damage equal to <color=#FBBF24><b>120%</b></color> of Attack on one enemy."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s2.r2", 18000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.weakpoint"),
                    "ทำดาเมจ 180% จุดอ่อน", "Inflict <color=#38BDF8><b>Weakpoint</b></color> damage equal to <color=#FBBF24><b>180%</b></color> of Attack on one enemy."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s2.r3", 30000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.weakpoint"),
                    "ทำดาเมจ 300% จุดอ่อน", "Inflict <color=#38BDF8><b>Weakpoint</b></color> damage equal to <color=#FBBF24><b>300%</b></color> of Attack on one enemy.")));

            SetUltimate(c, CardCategory.Attack, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockUp), tier =>
            {
                var coeff = 30000 + tier * 5000;
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockUp), null,
                        Step(CardEffectTiming.BeforeAction, new EffectOperationDefinition { Id = id + ".ult.rmb", Kind = EffectKind.RemoveBuffs, Target = EffectTargetScope.AllEnemies }),
                        Step(CardEffectTiming.Damaging, new EffectOperationDefinition { Id = id + ".ult.rms", Kind = EffectKind.RemoveStance, Target = EffectTargetScope.AllEnemies })),
                    $"ถอดบัพและตั้งท่า ทำดาเมจหมู่ {coeff / 100}%",
                    $"Remove Buffs, Cancel Stances, and inflict damage equal to <color=#FBBF24><b>{coeff / 100}%</b></color> of Attack on all enemies.");
            });

            return new RosterSpec { Slug = "okamaitachi", Folder = "Official_OPM", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3315: Sneck (Red SR · OPM)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildSneck()
        {
            var id = "fighter.official.sneck";
            var c = BaseChar(3315, id, "notion:01a587a78a91408f8aac275e991f4bbb", "Sneck",
                "family.sneck", "series.opm", "attribute.red", "rarity.sr", "Tanker",
                new[] { "trait.male", "trait.opm", "trait.opm-hero-team", "trait.opm-grappler" },
                Stats(3240, 305, 310, 5600, 15, 30, 15, 20, 145, 40, 50, blk: 20, blkp: 30),
                SrGrowth(),
                "เพิ่มประสิทธิภาพโล่ให้ทีม 50%\nเมื่อโจมตีจะดีบัพลดความสามารถด้านพลังโจมตีศัตรูทั้งหมด 4% 3 เทิร์น\nเมื่อโล่ที่ตนเองแตกจะเคาน์เตอร์ด้วย \"สกิล 2\"\n[OPM : เมื่อเริ่มเทิร์นจะเพิ่มทุกเเสตท 5% (สะสมได้) เมื่อใช้การ์ดโจมตีจะใช้เเสตททั้งหมดและเพิ่มดาเมจสกิลนั้น 20% ต่อเเสตท]",
                "Increase all allies' Shield Efficiency by <color=#FBBF24><b>50%</b></color>.\nWhen attacking, decrease all enemies' Attack-Related Stats by <color=#FBBF24><b>4%</b></color> for <color=#FBBF24><b>3 turns</b></color>.\nWhen Sneck's Barrier breaks, counter-attack with <color=#38BDF8><b>Skill 2 (Rank 1)</b></color>.\n[OPM] At turn start, gain 1 stack of OPM Focus (+5% All Stats). Damaging cards consume all stacks for <color=#FBBF24><b>+20%</b></color> damage per stack.");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "sneck-team-shield-eff",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = false },
                Modifiers = { StatMod(StatId.ShieldEfficiency, ModifierOperation.PercentagePoints, 5000) }
            });
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "sneck-attack-atkrel-down",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.FinalHit,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                FilterDamageFamily = true,
                DamageFamily = DamageFamily.Normal,
                LimitScope = PassiveLimitScope.RootAction,
                MaximumActivations = 1,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "sneck.aoe-atkrel-down",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.AllEnemies,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.debuff.stat.attack-related",
                            DurationOverride = 3,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.debuff.stat.attack-related",
                                NameKey = "ATK-Related Down",
                                Polarity = StatusPolarity.Debuff,
                                Behavior = StatusBehavior.Stat,
                                Stacking = StatusStackingPolicy.IndependentStacks,
                                MaxStacks = 10,
                                DefaultDuration = 3,
                                Modifiers = { BundleMod(StatBundleKind.AttackRelated, -400) }
                            }
                        }
                    })
                }
            });
            // User Q7: Sneck shield-break counter uses Skill 2 Rank 1!
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "sneck-shield-break-counter",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.StatusRemoved,
                Gate = Gate(PassivePresence.LivingActive),
                TargetRelation = PassiveRelation.Self,
                FilterRemovalReason = true,
                RemovalReason = StatusRemovalReason.Broken,
                FilterStatusBehavior = true,
                RequiredStatusBehavior = StatusBehavior.Barrier,
                AllowReactionOrigin = true,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "sneck.counter-s2",
                        Kind = CardEffectOperationKind.CastAbility,
                        Target = EffectTargetScope.TriggerActor,
                        CastMode = CastAbilityMode.OwnSkill,
                        CastSkillSlot = 2,
                        CastCardRank = 1,
                        CastConsumePowerGauge = false,
                        CastAsCounter = true
                    })
                }
            });
            AddOpmTrait(c, damagePerStackBp: 2000);

            c.Skills.Add(MakeSkill(id, 1, CardCategory.AttackDebuff, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r1", 15000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, TargetStatus(id + ".s1.dd1", "status.sneck.dmg-dealt-down", "Damage Dealt Down", StatusPolarity.Debuff, EffectTargetScope.SelectedEnemy, 2, DmgDealtMod(-2000)))),
                    "ทำดาเมจ 150% ลดดาเมจที่ศัตรูทำได้ 20% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>150%</b></color> of Attack and decrease target's Damage Dealt by <color=#FBBF24><b>20%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r2", 27000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, TargetStatus(id + ".s1.dd2", "status.sneck.dmg-dealt-down", "Damage Dealt Down", StatusPolarity.Debuff, EffectTargetScope.SelectedEnemy, 2, DmgDealtMod(-3500)))),
                    "ทำดาเมจ 270% ลดดาเมจที่ศัตรูทำได้ 35% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>270%</b></color> of Attack and decrease target's Damage Dealt by <color=#FBBF24><b>35%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r3", 45000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, TargetStatus(id + ".s1.dd3", "status.sneck.dmg-dealt-down", "Damage Dealt Down", StatusPolarity.Debuff, EffectTargetScope.SelectedEnemy, 2, DmgDealtMod(-5000)))),
                    "ทำดาเมจ 450% ลดดาเมจที่ศัตรูทำได้ 50% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>450%</b></color> of Attack and decrease target's Damage Dealt by <color=#FBBF24><b>50%</b></color> for <color=#FBBF24><b>2 turns</b></color>.")));

            // User Q7: Sneck S2 20% Max HP additional damage scales from TARGET Max HP!
            EffectOperationDefinition TargetMaxHpAdd(string eid, int pctBp) => new()
            {
                Id = eid,
                Kind = EffectKind.Damage,
                Target = EffectTargetScope.SelectedEnemy,
                DamageRecipe = new DamageEffectRecipe
                {
                    Family = DamageFamily.Additional,
                    Scaling = StatScaling.MaxHealth,
                    StatSource = DamageStatSource.Target,
                    CoefficientBp = pctBp,
                    CannotCrit = true,
                    CannotBlock = true
                }
            };

            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s2.r1", 18000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterDamage, TargetMaxHpAdd(id + ".s2.add1", 1000))),
                    "ทำดาเมจ 180% ทำดาเมจเพิ่มเติมจาก Max HP ศัตรู 10%",
                    "Inflict damage equal to <color=#FBBF24><b>180%</b></color> of Attack plus additional damage equal to <color=#FBBF24><b>10%</b></color> of target's Max HP."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s2.r2", 27000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterDamage, TargetMaxHpAdd(id + ".s2.add2", 1500))),
                    "ทำดาเมจ 270% ทำดาเมจเพิ่มเติมจาก Max HP ศัตรู 15%",
                    "Inflict damage equal to <color=#FBBF24><b>270%</b></color> of Attack plus additional damage equal to <color=#FBBF24><b>15%</b></color> of target's Max HP."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s2.r3", 45000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterDamage, TargetMaxHpAdd(id + ".s2.add3", 2000))),
                    "ทำดาเมจ 450% ทำดาเมจเพิ่มเติมจาก Max HP ศัตรู 20%",
                    "Inflict damage equal to <color=#FBBF24><b>450%</b></color> of Attack plus additional damage equal to <color=#FBBF24><b>20%</b></color> of target's Max HP.")));

            SetUltimate(c, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(4, HitReaction.KnockUp), tier =>
            {
                var coeff = 50000 + tier * 5000;
                var shieldBp = 2000 + tier * 800; // 20% -> 60% own Max HP
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.SelectedEnemy, HitAnim(4, HitReaction.KnockUp), null,
                        Step(CardEffectTiming.AfterAction, new EffectOperationDefinition
                        {
                            Id = $"{id}.ult.barrier.t{tier}",
                            Kind = EffectKind.ApplyStatus,
                            Target = EffectTargetScope.Self,
                            StatusDurationOverride = 2,
                            StatusRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.buff.barrier",
                                NameKey = "Barrier",
                                Polarity = StatusPolarity.Buff,
                                Behavior = StatusBehavior.Barrier,
                                Stacking = StatusStackingPolicy.ReplaceAlways,
                                DefaultDuration = 2,
                                BarrierSourceStat = BarrierSourceStat.MaxHealth,
                                BarrierCoefficientBp = shieldBp
                            }
                        })),
                    $"ทำดาเมจ {coeff / 100}% มอบม่านป้องกันดาเมจจาก Max HP ของตนเอง {shieldBp / 100}% 2 เทิร์น",
                    $"Inflict damage equal to <color=#FBBF24><b>{coeff / 100}%</b></color> of Attack and grant a Barrier equal to <color=#FBBF24><b>{shieldBp / 100}%</b></color> of own Max HP for <color=#FBBF24><b>2 turns</b></color>.");
            });

            return new RosterSpec { Slug = "sneck", Folder = "Official_OPM", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3316: Stinger (Blue SR · OPM)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildStinger()
        {
            var id = "fighter.official.stinger";
            var c = BaseChar(3316, id, "notion:7a956f10e95340a3ab80ff5907204b39", "Stinger",
                "family.stinger", "series.opm", "attribute.blue", "rarity.sr", "Attacker",
                new[] { "trait.male", "trait.opm", "trait.opm-hero-team", "trait.opm-duelist" },
                Stats(3190, 345, 225, 4750, 30, 15, 10, 35, 160, 25, 30),
                SrGrowth(),
                "เมื่อเอฟเฟคระเบิดทำงานจะล้างดีบัพให้ทีม ฟื้นฟู HP จากดาเมจที่ทำได้ 100% และเพิ่มทุกเเสตททีม 5% (สะสมได้)\n[OPM : เมื่อเริ่มเทิร์นจะเพิ่มทุกเเสตท 5% (สะสมได้) เมื่อใช้การ์ดโจมตีจะใช้เเสตททั้งหมดและเพิ่มดาเมจสกิลนั้น 20% ต่อเเสตท]",
                "When an <color=#38BDF8><b>Explosion</b></color> debuff triggers, cleanse all allies, heal all allies for <color=#FBBF24><b>100%</b></color> of damage dealt, and grant stackable <color=#FBBF24><b>+5%</b></color> All Stats to all allies.\n[OPM] At turn start, gain 1 stack of OPM Focus (+5% All Stats). Damaging cards consume all stacks for <color=#FBBF24><b>+20%</b></color> damage per stack.");

            // User Q7: Team +5% All Stats is permanent & stackable!
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "stinger-on-explosion-trigger",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.DamageResolved,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Allies,
                TargetRelation = PassiveRelation.Enemies,
                EventStatusRecipeId = "status.debuff.explosion",
                AllowReactionOrigin = true,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "stinger.exp-cleanse",
                        Kind = CardEffectOperationKind.Cleanse,
                        Target = EffectTargetScope.AllAllies
                    }),
                    new PassiveCommandDefinition
                    {
                        Kind = PassiveCommandKind.ExecuteEffect,
                        ValueSource = PassiveValueSource.EventDamage,
                        EffectBinding = PassiveEffectBindingField.HealFixedAmount,
                        Amount = 1,
                        ScalingCoefficientBp = 10000,
                        Effect = new CardEffectOperationDefinition
                        {
                            Id = "stinger.exp-heal",
                            Kind = CardEffectOperationKind.Heal,
                            Target = EffectTargetScope.AllAllies,
                            Value = new EffectValueDefinition { Source = EffectValueSource.Fixed, FixedAmount = 0, CoefficientBp = 10000 }
                        }
                    },
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "stinger.exp-allstats",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.AllAllies,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.stinger.explosion-all-stats",
                            StackCount = 1,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.stinger.explosion-all-stats",
                                NameKey = "Explosion Boost",
                                Polarity = StatusPolarity.Buff,
                                Behavior = StatusBehavior.Stat,
                                Stacking = StatusStackingPolicy.AddStacks,
                                DurationClock = StatusDurationClock.Permanent,
                                MaxStacks = 99,
                                Modifiers = { BundleMod(StatBundleKind.AllStats, 500) }
                            }
                        }
                    })
                }
            });
            AddOpmTrait(c, damagePerStackBp: 2000);

            c.Skills.Add(MakeSkill(id, 1, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s1.r1", 15000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.breakthrough"),
                    "ทำดาเมจ 150% ทะลุทะลวง", "Inflict <color=#38BDF8><b>Breakthrough</b></color> damage equal to <color=#FBBF24><b>150%</b></color> of Attack on one enemy."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s1.r2", 24000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.breakthrough"),
                    "ทำดาเมจ 240% ทะลุทะลวง", "Inflict <color=#38BDF8><b>Breakthrough</b></color> damage equal to <color=#FBBF24><b>240%</b></color> of Attack on one enemy."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s1.r3", 45000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.breakthrough"),
                    "ทำดาเมจ 450% ทะลุทะลวง", "Inflict <color=#38BDF8><b>Breakthrough</b></color> damage equal to <color=#FBBF24><b>450%</b></color> of Attack on one enemy.")));

            c.Skills.Add(MakeSkill(id, 2, CardCategory.AttackDebuff, EffectTargetScope.AllEnemies, HitAnim(3),
                (1, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r1", 10000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s2.exp1", "status.debuff.explosion", EffectTargetScope.AllEnemies, 1))),
                    "ทำดาเมจหมู่ 100% ดีบัพระเบิด 1 เทิร์น (ทำดาเมจ 150% ของดาเมจที่ทำได้)",
                    "Inflict damage equal to <color=#FBBF24><b>100%</b></color> of Attack on all enemies and apply <color=#38BDF8><b>Explosion</b></color> (150% of damage dealt after 1 turn)."),
                (2, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r2", 15000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s2.exp2", "status.debuff.explosion", EffectTargetScope.AllEnemies, 1))),
                    "ทำดาเมจหมู่ 150% ดีบัพระเบิด 1 เทิร์น (ทำดาเมจ 150% ของดาเมจที่ทำได้)",
                    "Inflict damage equal to <color=#FBBF24><b>150%</b></color> of Attack on all enemies and apply <color=#38BDF8><b>Explosion</b></color> (150% of damage dealt after 1 turn)."),
                (3, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r3", 25000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s2.exp3", "status.debuff.explosion", EffectTargetScope.AllEnemies, 1))),
                    "ทำดาเมจหมู่ 250% ดีบัพระเบิด 1 เทิร์น (ทำดาเมจ 150% ของดาเมจที่ทำได้)",
                    "Inflict damage equal to <color=#FBBF24><b>250%</b></color> of Attack on all enemies and apply <color=#38BDF8><b>Explosion</b></color> (150% of damage dealt after 1 turn).")));

            SetUltimate(c, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(5, HitReaction.KnockUp), tier =>
            {
                var coeff = 50000 + tier * 5000;
                var reflectBp = 5000 + tier * 3000; // 50% -> 200%
                var eff = AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.SelectedEnemy, HitAnim(5, HitReaction.KnockUp), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".ult.reflect", "status.increase.reflection", "Reflect Up",
                        StatusPolarity.Buff, 2, StatMod(StatId.ReflectDamage, ModifierOperation.PercentagePoints, reflectBp))));
                eff.TargetingRules.Add(new CardTargetingRuleDefinition
                {
                    Id = "stinger.auto-lowest-hp",
                    Kind = CardTargetingRuleKind.AutoTargetLowestHealthEnemy
                });
                return (eff,
                    $"โจมตีศัตรูที่เลือดต่ำที่สุด ทำดาเมจ {coeff / 100}% เพิ่มอัตราสะท้อนตนเอง {reflectBp / 100}% 2 เทิร์น",
                    $"Automatically target the enemy with the lowest HP, inflict damage equal to <color=#FBBF24><b>{coeff / 100}%</b></color> of Attack, and increase own Reflect Damage by <color=#FBBF24><b>{reflectBp / 100}%</b></color> for <color=#FBBF24><b>2 turns</b></color>.");
            });

            return new RosterSpec { Slug = "stinger", Folder = "Official_OPM", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3317: Fukegao (Green R · OPM)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildFukegao()
        {
            var id = "fighter.official.fukegao";
            var c = BaseChar(3317, id, "notion:20a00f93858c4bf195b7ea675d448a44", "Fukegao",
                "family.fukegao", "series.opm", "attribute.green", "rarity.r", "Attacker",
                new[] { "trait.male", "trait.opm", "trait.opm-villain-team" },
                Stats(2680, 345, 135, 3600, 25, 5, 5, 30, 155, 15, 20, ls: 10),
                RGrowth(),
                "เพิ่มพลังโจมตีตนเอง 30% เมื่อมีศัตรูที่ติดดีบัพกระดูกหัก (สูงสุด 1 ครั้ง)\nเมื่อโจมตีมีโอกาส 30% ศัตรูติดดีบัพกระดูกหัก 2 เทิร์น\n[OPM : เมื่อเริ่มเทิร์นจะเพิ่มทุกเเสตท 5% (สะสมได้) เมื่อใช้การ์ดโจมตีจะใช้เเสตททั้งหมดและเพิ่มดาเมจสกิลนั้น 20% ต่อเเสตท]",
                "Increase own Attack by <color=#FBBF24><b>30%</b></color> while any enemy has <color=#38BDF8><b>Broken Fracture</b></color> (max 1 stack).\nOn attack, <color=#FBBF24><b>30%</b></color> chance to inflict <color=#38BDF8><b>Broken Fracture</b></color> for <color=#FBBF24><b>2 turns</b></color>.\n[OPM] At turn start, gain 1 stack of OPM Focus (+5% All Stats). Damaging cards consume all stacks for <color=#FBBF24><b>+20%</b></color> damage per stack.");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "fukegao-fracture-atk-up",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
                Scaling = PassiveScaling.FieldStatusStacks,
                ScalingKey = CombatTags.BrokenFracture,
                ScalingRelation = PassiveRelation.Enemies,
                MaximumUnits = 1,
                Modifiers = { StatMod(StatId.Attack, ModifierOperation.PercentOfBase, 3000) }
            });
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "fukegao-attack-fracture",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.FinalHit,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                FilterDamageFamily = true,
                DamageFamily = DamageFamily.Normal,
                LimitScope = PassiveLimitScope.RootActionTarget,
                MaximumActivations = 1,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "fukegao.apply-fracture",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.TriggerTarget,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.debuff.broken-fracture",
                            DurationOverride = 2,
                            StackCount = 1,
                            ProcChanceBp = 3000
                        }
                    })
                }
            });
            AddOpmTrait(c, damagePerStackBp: 2000);

            c.Skills.Add(MakeAoeCharge325(id, 1));

            EffectOperationDefinition SelfHealDamageOp(string eid, int pctBp) => new()
            {
                Id = eid,
                Kind = EffectKind.Heal,
                Target = EffectTargetScope.Self,
                HealValue = new EffectValueDefinition { Source = EffectValueSource.ActualHealthDamage, CoefficientBp = pctBp }
            };

            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.AllEnemies, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s2.r1", 14000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfHealDamageOp(id + ".s2.h1", 1500))),
                    "ทำดาเมจหมู่ 140% ฟื้นฟูเลือด 15% จากดาเมจที่ทำได้",
                    "Inflict damage equal to <color=#FBBF24><b>140%</b></color> of Attack on all enemies and heal self for <color=#FBBF24><b>15%</b></color> of damage dealt."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s2.r2", 21000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfHealDamageOp(id + ".s2.h2", 2000))),
                    "ทำดาเมจหมู่ 210% ฟื้นฟูเลือด 20% จากดาเมจที่ทำได้",
                    "Inflict damage equal to <color=#FBBF24><b>210%</b></color> of Attack on all enemies and heal self for <color=#FBBF24><b>20%</b></color> of damage dealt."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s2.r3", 35000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfHealDamageOp(id + ".s2.h3", 3000))),
                    "ทำดาเมจหมู่ 350% ฟื้นฟูเลือด 30% จากดาเมจที่ทำได้",
                    "Inflict damage equal to <color=#FBBF24><b>350%</b></color> of Attack on all enemies and heal self for <color=#FBBF24><b>30%</b></color> of damage dealt.")));

            SetUltimate(c, CardCategory.AttackDebuff, EffectTargetScope.AllEnemies, HitAnim(4, HitReaction.KnockUp), tier =>
            {
                var coeff = 30000 + tier * 5000;
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.AllEnemies, HitAnim(4, HitReaction.KnockUp), null,
                        Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".ult.frac", "status.debuff.broken-fracture", EffectTargetScope.AllEnemies, 3))),
                    $"ทำดาเมจหมู่ {coeff / 100}% ศัตรูทั้งหมดติดกระดูกหัก (เมื่อถูกโจมตีทำดาเมจเพิ่มเติม 120% ของพลังโจมตีตนเอง) 3 เทิร์น",
                    $"Inflict damage equal to <color=#FBBF24><b>{coeff / 100}%</b></color> of Attack on all enemies and apply <color=#38BDF8><b>Broken Fracture</b></color> (120% of Fukegao's Attack as additional damage when hit) for <color=#FBBF24><b>3 turns</b></color>.");
            });

            return new RosterSpec { Slug = "fukegao", Folder = "Official_OPM", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3318: Maiko Plasma (Blue R · OPM)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildMaikoPlasma()
        {
            var id = "fighter.official.maiko-plasma";
            var c = BaseChar(3318, id, "notion:196c743aca6c80e1b8aff8f68ed01023", "Maiko Plasma",
                "family.maiko-plasma", "series.opm", "attribute.blue", "rarity.r", "4th Slot Support (Sub)",
                new[] { "trait.women", "trait.opm", "trait.opm-female-team", "trait.opm-villain-team", "trait.opm-espers" },
                Stats(2640, 295, 180, 4400, 20, 15, 10, 20, 145, 25, 25, ctrl: 105),
                RGrowth(),
                "เพิ่มพลังชีวิตทีมสีฟ้า 30% เพิ่มดาเมจดอทของไฟช๊อต 50%\nเพิ่มเบสิกเเสตททีมต่อดีบัพไฟช๊อต 3% (สะสมได้)\nลดพลังโจมตีศัตรู -15% กับศัตรูที่ติดดีบัพไฟช๊อต\n[OPM : เมื่อเริ่มเทิร์นจะเพิ่มทุกเเสตท 5% (สะสมได้) เมื่อใช้การ์ดโจมตีจะใช้เเสตททั้งหมดและเพิ่มดาเมจสกิลนั้น 20% ต่อเเสตท]",
                "Increase <color=#38BDF8><b>Blue allies</b></color>' Max HP by <color=#FBBF24><b>30%</b></color> and all allies' <color=#38BDF8><b>Shock</b></color> DoT damage by <color=#FBBF24><b>50%</b></color> (works On-Field and in SUB).\nIncrease allies' Basic Stats by <color=#FBBF24><b>3%</b></color> per Shock on enemies; Shocked enemies have <color=#FBBF24><b>-15%</b></color> Attack.\n[OPM] At turn start, gain 1 stack of OPM Focus (+5% All Stats). Damaging cards consume all stacks for <color=#FBBF24><b>+20%</b></color> damage per stack.",
                passiveSourceType: "Off-Field");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "maiko-blue-hp",
                Gate = Gate(PassivePresence.LivingRoster),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = false, AttributeId = "attribute.blue" },
                Modifiers = { StatMod(StatId.MaxHealth, ModifierOperation.PercentOfBase, 3000) }
            });
            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "maiko-shock-dot-up",
                Gate = Gate(PassivePresence.LivingRoster),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = false },
                Modifiers = { new StatModifierDefinition { Target = ModifierTarget.DotTypeDamageDealt, DotType = DotType.Shock, Operation = ModifierOperation.PercentagePoints, Amount = 5000 } }
            });
            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "maiko-shock-team-basic",
                Gate = Gate(PassivePresence.LivingRoster),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = false },
                Scaling = PassiveScaling.FieldStatusStacks,
                ScalingKey = CombatTags.Shock,
                ScalingRelation = PassiveRelation.Enemies,
                MaximumUnits = 99,
                Modifiers = { BundleMod(StatBundleKind.BasicStats, 300) }
            });
            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "maiko-shock-enemy-atk-down",
                Gate = Gate(PassivePresence.LivingRoster),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Enemies, IncludeReserve = false },
                Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.TargetHasStatusTag, Subject = ConditionSubject.OperationTarget, Tag = CombatTags.Shock, Threshold = 1 } },
                Modifiers = { StatMod(StatId.Attack, ModifierOperation.PercentOfBase, -1500) }
            });
            AddOpmTrait(c, damagePerStackBp: 2000);

            c.Skills.Add(MakeSkill(id, 1, CardCategory.AttackDebuff, EffectTargetScope.AllEnemies, HitAnim(3),
                (1, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r1", 12000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s1.sh1", "status.debuff.shock", EffectTargetScope.AllEnemies, 2, stacks: 1))),
                    "ทำดาเมจหมู่ 120% ติดไฟช๊อต 1 อัน 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>120%</b></color> of Attack on all enemies and apply 1 <color=#38BDF8><b>Shock</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r2", 18000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s1.sh2", "status.debuff.shock", EffectTargetScope.AllEnemies, 2, stacks: 1))),
                    "ทำดาเมจหมู่ 180% ติดไฟช๊อต 1 อัน 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>180%</b></color> of Attack on all enemies and apply 1 <color=#38BDF8><b>Shock</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r3", 21000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s1.sh3", "status.debuff.shock", EffectTargetScope.AllEnemies, 3, stacks: 2))),
                    "ทำดาเมจหมู่ 210% ติดไฟช๊อต 2 อัน 3 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>210%</b></color> of Attack on all enemies and apply 2 <color=#38BDF8><b>Shock</b></color> for <color=#FBBF24><b>3 turns</b></color>.")));

            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(2),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s2.r1", 15000, EffectTargetScope.SelectedEnemy, HitAnim(2), null),
                    "ทำดาเมจ 150%", "Inflict damage equal to <color=#FBBF24><b>150%</b></color> of Attack on one enemy."),
                (2, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r2", 15000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.Damaging, new EffectOperationDefinition { Id = id + ".s2.rm2", Kind = EffectKind.RemoveStance, Target = EffectTargetScope.SelectedEnemy }),
                    Step(CardEffectTiming.AfterDamage, ApplyStandardStatus(id + ".s2.st2", "status.debuff.stun", EffectTargetScope.SelectedEnemy, 1))),
                    "ถอนตั้งท่า ทำดาเมจ 150% สตั้น 1 เทิร์น",
                    "Cancel Stances, inflict damage equal to <color=#FBBF24><b>150%</b></color> of Attack, and <color=#38BDF8><b>Stun</b></color> for <color=#FBBF24><b>1 turn</b></color>."),
                (3, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r3", 25000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.Damaging, new EffectOperationDefinition { Id = id + ".s2.rm3", Kind = EffectKind.RemoveStance, Target = EffectTargetScope.SelectedEnemy }),
                    Step(CardEffectTiming.AfterDamage, ApplyStandardStatus(id + ".s2.st3", "status.debuff.stun", EffectTargetScope.SelectedEnemy, 2))),
                    "ถอนตั้งท่า ทำดาเมจ 250% สตั้น 2 เทิร์น",
                    "Cancel Stances, inflict damage equal to <color=#FBBF24><b>250%</b></color> of Attack, and <color=#38BDF8><b>Stun</b></color> for <color=#FBBF24><b>2 turns</b></color>.")));

            // User Q7: Maiko Plasma Ult BeforeAction +50% Basic Stats (3t) is for HERSELF!
            SetUltimate(c, CardCategory.Attack, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockUp), tier =>
            {
                var coeff = 30000 + tier * 5000;
                var eff = AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockUp), "attack.dot-explosion",
                    Step(CardEffectTiming.BeforeAction, SelfStatus(id + ".ult.basic", "status.buff.stat.basic", "Basic Stats Up",
                        StatusPolarity.Buff, 3, BundleMod(StatBundleKind.BasicStats, 5000))));
                eff.DotType = DotType.Shock;
                eff.KeywordFactorBp = 30000; // 3x Shock DoT explosion
                return (eff,
                    $"เพิ่มเบสิกเเสตทตนเอง 50% 3 เทิร์น ทำดาเมจหมู่ {coeff / 100}% ระเบิดดอทไฟช๊อต (ทำดาเมจดอท 3 เท่าและลบไฟช๊อตออก)",
                    $"Increase own Basic Stats by <color=#FBBF24><b>50%</b></color> for <color=#FBBF24><b>3 turns</b></color>, inflict damage equal to <color=#FBBF24><b>{coeff / 100}%</b></color> of Attack on all enemies, and detonate all <color=#38BDF8><b>Shock</b></color> DoTs for <color=#FBBF24><b>3x</b></color> damage.");
            });

            return new RosterSpec { Slug = "maiko-plasma", Folder = "Official_OPM", PassiveSourceType = 2, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3319: Mumen Rider (Green R · OPM)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildMumenRider()
        {
            var id = "fighter.official.mumen-rider";
            var c = BaseChar(3319, id, "notion:91f62941291a4004a760b96ffb8f9a0e", "Mumen Rider",
                "family.mumen-rider", "series.opm", "attribute.green", "rarity.r", "Supporter",
                new[] { "trait.male", "trait.opm", "trait.opm-hero-team", "trait.opm-neo-hero", "trait.opm-grappler" },
                Stats(2580, 260, 230, 4900, 10, 25, 15, 15, 140, 35, 40, rec: 115),
                RGrowth(),
                "ตนเองสามารถใช้อันติได้ตั้งแต่ 3 เกจ\nเมื่อเริ่มเทิร์นตนเองจะใช้อันติให้เพื่อนที่พลังโจมตีสูงสุดได้ 1 ครั้ง (คูลดาวน์ 5 เทิร์น, ไม่ใช้เกจ)\n[OPM : เมื่อเริ่มเทิร์นจะเพิ่มทุกเเสตท 5% (สะสมได้) เมื่อใช้การ์ดโจมตีจะใช้เเสตททั้งหมดและเพิ่มดาเมจสกิลนั้น 20% ต่อเเสตท]",
                "Can use Ultimate at <color=#FBBF24><b>3 Power Gauge</b></color>.\nAt own turn start, cast own Ultimate for free on the highest-Attack ally (5-turn cooldown).\n[OPM] At turn start, gain 1 stack of OPM Focus (+5% All Stats). Damaging cards consume all stacks for <color=#FBBF24><b>+20%</b></color> damage per stack.");

            c.Passive.Policies.Add(new CombatPolicyDefinition
            {
                Id = "mumen-3-pg-ult",
                Kind = CombatPolicyKind.UltimateGaugeCost,
                Gate = Gate(PassivePresence.LivingRoster),
                UltimateGaugeCost = 3
            });
            // User Q7: Turn-start auto-Ult won't use PG!
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "mumen-turn-start-auto-ult",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.TeamTurnStarted,
                Gate = Gate(PassivePresence.LivingActive),
                OwnTeamTurnOnly = true,
                CooldownOwnerTurns = 5,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "mumen.auto-ult-highest-atk",
                        Kind = CardEffectOperationKind.CastAbility,
                        Target = EffectTargetScope.AllAllies,
                        TargetQuery = new TargetQueryDefinition
                        {
                            BaseScope = EffectTargetScope.AllAllies,
                            Anchor = TargetQueryAnchor.Owner,
                            ExcludeOwner = true,
                            Sort = TargetQuerySort.HighestAttack,
                            Limit = 1
                        },
                        CastMode = CastAbilityMode.OwnUltimate,
                        CastConsumePowerGauge = false
                    })
                }
            });
            AddOpmTrait(c, damagePerStackBp: 2000);

            c.Skills.Add(MakeSkill(id, 1, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s1.r1", 24000, EffectTargetScope.SelectedEnemy, HitAnim(3), null),
                    "ทำดาเมจ 240%", "Inflict damage equal to <color=#FBBF24><b>240%</b></color> of Attack on one enemy."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s1.r2", 36000, EffectTargetScope.SelectedEnemy, HitAnim(3), null),
                    "ทำดาเมจ 360%", "Inflict damage equal to <color=#FBBF24><b>360%</b></color> of Attack on one enemy."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s1.r3", 60000, EffectTargetScope.SelectedEnemy, HitAnim(3), null),
                    "ทำดาเมจ 600%", "Inflict damage equal to <color=#FBBF24><b>600%</b></color> of Attack on one enemy.")));

            EffectDefinition AtkRelBuff(string eid, int pctBp, int dur) => new()
            {
                Id = eid,
                Kind = EffectKind.ApplyStatus,
                Target = EffectTargetScope.AllAllies,
                StatusDurationOverride = dur,
                StatusRecipe = new StatusRecipeDefinition
                {
                    Id = "status.buff.stat.attack-related",
                    NameKey = "ATK-Related Up",
                    Polarity = StatusPolarity.Buff,
                    Behavior = StatusBehavior.Stat,
                    DefaultDuration = dur,
                    Modifiers = { BundleMod(StatBundleKind.AttackRelated, pctBp) }
                }
            };

            c.Skills.Add(MakeSkill(id, 2, CardCategory.Buff, EffectTargetScope.AllAllies, null,
                (1, CardCategory.Buff, AtkRelBuff(id + ".s2.r1", 1500, 2),
                    "เพิ่มความสามารถด้านพลังโจมตี 15% 2 เทิร์น", "Increase all allies' Attack-Related Stats by <color=#FBBF24><b>15%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.Buff, AtkRelBuff(id + ".s2.r2", 2000, 2),
                    "เพิ่มความสามารถด้านพลังโจมตี 20% 2 เทิร์น", "Increase all allies' Attack-Related Stats by <color=#FBBF24><b>20%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.Buff, AtkRelBuff(id + ".s2.r3", 3000, 3),
                    "เพิ่มความสามารถด้านพลังโจมตี 30% 3 เทิร์น", "Increase all allies' Attack-Related Stats by <color=#FBBF24><b>30%</b></color> for <color=#FBBF24><b>3 turns</b></color>.")));

            // User Q7: Ult buffs target ally (+20% Basic, +50% Dmg Dealt 2t, Rank +1) and ally auto-chases randomly with R1 S1/S2 or Ult!
            SetUltimate(c, CardCategory.Buff, EffectTargetScope.SelectedAlly, null, tier =>
            {
                var dmgDealtBp = 5000 + tier * 500;
                var eff = new EffectDefinition
                {
                    Id = $"{id}.ult.t{tier}",
                    Kind = EffectKind.ApplyStatus,
                    Target = EffectTargetScope.SelectedAlly,
                    StatusDurationOverride = 2,
                    StatusRecipe = new StatusRecipeDefinition
                    {
                        Id = "status.mumen.justice-cheer",
                        NameKey = "Justice Cheer",
                        Polarity = StatusPolarity.Buff,
                        Behavior = StatusBehavior.Stat,
                        DefaultDuration = 2,
                        Modifiers =
                        {
                            BundleMod(StatBundleKind.BasicStats, 2000),
                            DmgDealtMod(dmgDealtBp)
                        }
                    }
                };
                eff.Sequence.Add(Step(CardEffectTiming.AfterAction, new EffectOperationDefinition
                {
                    Id = $"{id}.ult.rankup.t{tier}",
                    Kind = EffectKind.ModifyCardRank,
                    Target = EffectTargetScope.SelectedAlly,
                    Magnitude = 1
                }));
                eff.Sequence.Add(Step(CardEffectTiming.AfterAction, new EffectOperationDefinition
                {
                    Id = $"{id}.ult.chase.t{tier}",
                    Kind = EffectKind.CastAbility,
                    Target = EffectTargetScope.SelectedAlly,
                    CastMode = CastAbilityMode.TargetAllyRandomAbility,
                    CastCardRank = 1,
                    CastConsumePowerGauge = false
                }));
                return (eff,
                    $"เพิ่มเบสิกเเสตท 20% เพิ่มดาเมจที่ทำได้ {dmgDealtBp / 100}% เพิ่มเเรงค์การ์ด 1 ขั้น ให้เพื่อน 1 คน 2 เทิร์น จากนั้นเพื่อนคนนั้นไล่โจมตีสุ่มด้วยสกิล 1/สกิล 2/อันติ",
                    $"Grant one ally <color=#FBBF24><b>+20%</b></color> Basic Stats, <color=#FBBF24><b>+{dmgDealtBp / 100}%</b></color> Damage Dealt (2 turns), and <color=#FBBF24><b>+1</b></color> Card Rank; that ally immediately follows up with a random Skill 1 (R1), Skill 2 (R1), or Ultimate against a random enemy.");
            });

            return new RosterSpec { Slug = "mumen-rider", Folder = "Official_OPM", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3320: Sky King (Green R · OPM) — User Q1: R rarity!
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildSkyKing()
        {
            var id = "fighter.official.sky-king";
            var c = BaseChar(3320, id, "notion:6ff2c548dbae4191aa3cd41a98a81b60", "Sky King",
                "family.sky-king", "series.opm", "attribute.green", "rarity.r", "4th Slot Support (Sub)",
                new[] { "trait.male", "trait.opm", "trait.opm-villain-team", "trait.opm-espers" },
                Stats(2660, 305, 175, 4100, 30, 15, 10, 25, 150, 25, 30),
                RGrowth(),
                "เพิ่มดาเมจที่ทำได้ให้ทีมอัตลักษณ์ \"ปีศาจ\" (OPM Villain Team) 30%\nเมื่อตนเองทำดาเมจได้จะลดดาเมจที่ศัตรูทำได้ -20% 2 เทิร์น\n[OPM : เมื่อเริ่มเทิร์นจะเพิ่มทุกเเสตท 5% (สะสมได้) เมื่อใช้การ์ดโจมตีจะใช้เเสตททั้งหมดและเพิ่มดาเมจสกิลนั้น 20% ต่อเเสตท]",
                "Increase <color=#60A5FA><b>OPM Villain Team</b></color> allies' Damage Dealt by <color=#FBBF24><b>30%</b></color> (works On-Field and in SUB).\nWhen dealing damage, decrease target's Damage Dealt by <color=#FBBF24><b>20%</b></color> for <color=#FBBF24><b>2 turns</b></color>.\n[OPM] At turn start, gain 1 stack of OPM Focus (+5% All Stats). Damaging cards consume all stacks for <color=#FBBF24><b>+20%</b></color> damage per stack.",
                passiveSourceType: "Off-Field");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "skyking-villain-dmg-up",
                Gate = Gate(PassivePresence.LivingRoster),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = false, TraitId = "trait.opm-villain-team" },
                Modifiers = { DmgDealtMod(3000) }
            });
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "skyking-on-dmg-weaken",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.FinalHit,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                FilterDamageFamily = true,
                DamageFamily = DamageFamily.Normal,
                LimitScope = PassiveLimitScope.RootActionTarget,
                MaximumActivations = 1,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "skyking.weaken-20",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.TriggerTarget,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.skyking.dmg-dealt-down",
                            DurationOverride = 2,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.skyking.dmg-dealt-down",
                                NameKey = "Damage Dealt Down",
                                Polarity = StatusPolarity.Debuff,
                                Behavior = StatusBehavior.Stat,
                                DefaultDuration = 2,
                                Modifiers = { DmgDealtMod(-2000) }
                            }
                        }
                    })
                }
            });
            AddOpmTrait(c, damagePerStackBp: 2000);

            c.Skills.Add(MakeStPierce450(id, 1));
            c.Skills.Add(MakeAoePgDrain250(id, 2));

            SetUltimate(c, CardCategory.AttackDebuff, EffectTargetScope.SelectedEnemy, HitAnim(5, HitReaction.KnockUp), tier =>
            {
                var coeff = 50000 + tier * 5000;
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.SelectedEnemy, HitAnim(5, HitReaction.KnockUp), null,
                        Step(CardEffectTiming.BeforeAction, new EffectOperationDefinition { Id = id + ".ult.rmb", Kind = EffectKind.RemoveBuffs, Target = EffectTargetScope.SelectedEnemy }),
                        Step(CardEffectTiming.Damaging, new EffectOperationDefinition { Id = id + ".ult.rms", Kind = EffectKind.RemoveStance, Target = EffectTargetScope.SelectedEnemy }),
                        Step(CardEffectTiming.AfterDamage, ApplyStandardStatus(id + ".ult.stun", "status.debuff.stun", EffectTargetScope.SelectedEnemy, 1))),
                    $"ถอดบัพและตั้งท่า ทำดาเมจ {coeff / 100}% สตั้นศัตรู 1 เทิร์น",
                    $"Remove Buffs and Cancel Stances, inflict damage equal to <color=#FBBF24><b>{coeff / 100}%</b></color> of Attack on one enemy, and <color=#38BDF8><b>Stun</b></color> for <color=#FBBF24><b>1 turn</b></color>.");
            });

            return new RosterSpec { Slug = "sky-king", Folder = "Official_OPM", PassiveSourceType = 2, PassiveRestriction = 1, Character = c };
        }
    }
}
