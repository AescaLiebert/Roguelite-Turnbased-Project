using System;
using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace GenerateOfficialLate
{
    public static partial class OfficialLateRoster
    {
        // ──────────────────────────────────────────────────────────────
        // 3301: [SCIII] Ivy (Yellow SSR · Soul Calibur)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildSc3Ivy()
        {
            var id = "fighter.official.sciii-ivy";
            var c = BaseChar(3301, id, "notion:bf2bdc29f8bf44e8b70d466fe199322f", "[SCIII] Ivy",
                "family.ivy", "series.soulcalibur", "attribute.yellow", "rarity.ssr", "4th Slot Support (Sub)",
                new[] { "trait.women", "trait.soul-calibur" },
                Stats(3720, 455, 350, 6400, 35, 20, 10, 25, 150, 35, 45, rec: 105),
                SsrGrowth(),
                "[เฉพาะ PVP] เพิ่มเจาะเกราะทีม \"Soul Calibur\" เมื่อ CC สูงกว่าศัตรู 40% หาก CC น้อยกว่าศัตรูจะเพิ่มป้องกันคริ 30%\n[เฉพาะ PVE] เพิ่มเบสิกเเสตททีม \"Soul Calibur\" 20%\n[Soul Calibur : เพิ่มพลังชีวิตตนเอง 10% เเละป้องกันคริติคอล 10% เมื่อโจมตีจะเพิ่มพลังโจมตี 12%]",
                "[PVP Only] If team CC is higher than the enemy team, increase <color=#60A5FA><b>Soul Calibur</b></color> allies' Pierce by <color=#FBBF24><b>40%</b></color>; if lower, increase Crit Defense by <color=#FBBF24><b>30%</b></color>.\n[PVE Only] Increase <color=#60A5FA><b>Soul Calibur</b></color> allies' Basic Stats by <color=#FBBF24><b>20%</b></color>.\n[Soul Calibur] Increase own Max HP by <color=#FBBF24><b>10%</b></color>, Crit Resistance by <color=#FBBF24><b>10%</b></color>, and Attack by <color=#FBBF24><b>12%</b></color> when attacking.",
                passiveSourceType: "Off-Field");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "ivy-pvp-higher-cc-pierce",
                Gate = Gate(PassivePresence.LivingRoster, BattleModeMask.PvP),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = false, TraitId = "trait.soul-calibur" },
                Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.TeamCombatClassHigherThanEnemy, Subject = ConditionSubject.Owner } },
                Modifiers = { StatMod(StatId.Pierce, ModifierOperation.PercentagePoints, 4000) }
            });
            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "ivy-pvp-lower-cc-critdef",
                Gate = Gate(PassivePresence.LivingRoster, BattleModeMask.PvP),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = false, TraitId = "trait.soul-calibur" },
                Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.TeamCombatClassLowerThanEnemy, Subject = ConditionSubject.Owner } },
                Modifiers = { StatMod(StatId.CritDefense, ModifierOperation.PercentagePoints, 3000) }
            });
            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "ivy-pve-basic-stats",
                Gate = Gate(PassivePresence.LivingRoster, BattleModeMask.PvE),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = false, TraitId = "trait.soul-calibur" },
                Modifiers = { BundleMod(StatBundleKind.BasicStats, 2000) }
            });
            AddSoulCaliburTrait(c);

            c.Skills.Add(MakeAoePierce250(id, 1));
            c.Skills.Add(MakeSkill(id, 2, CardCategory.AttackDebuff, EffectTargetScope.AllEnemies, HitAnim(3, range: AttackRange.Long),
                (1, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r1", 12000, EffectTargetScope.AllEnemies, HitAnim(3, range: AttackRange.Long), null,
                    Step(CardEffectTiming.AfterAction, new EffectOperationDefinition { Id = id + ".s2.rank1", Kind = EffectKind.ModifyCardRank, Target = EffectTargetScope.AllEnemies, Magnitude = -1 })),
                    "ทำดาเมจหมู่ 120% ลดเเรงค์การ์ด 1 ขั้น",
                    "Inflict damage equal to <color=#FBBF24><b>120%</b></color> of Attack on all enemies and reduce skill ranks by <color=#FBBF24><b>1</b></color>."),
                (2, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r2", 17000, EffectTargetScope.AllEnemies, HitAnim(3, range: AttackRange.Long), null,
                    Step(CardEffectTiming.AfterAction, new EffectOperationDefinition { Id = id + ".s2.rank2", Kind = EffectKind.ModifyCardRank, Target = EffectTargetScope.AllEnemies, Magnitude = -1 })),
                    "ทำดาเมจหมู่ 170% ลดเเรงค์การ์ด 1 ขั้น",
                    "Inflict damage equal to <color=#FBBF24><b>170%</b></color> of Attack on all enemies and reduce skill ranks by <color=#FBBF24><b>1</b></color>."),
                (3, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r3", 21000, EffectTargetScope.AllEnemies, HitAnim(3, range: AttackRange.Long), null,
                    Step(CardEffectTiming.AfterAction, new EffectOperationDefinition { Id = id + ".s2.rank3", Kind = EffectKind.ModifyCardRank, Target = EffectTargetScope.AllEnemies, Magnitude = -2 })),
                    "ทำดาเมจหมู่ 210% ลดเเรงค์การ์ด 2 ขั้น",
                    "Inflict damage equal to <color=#FBBF24><b>210%</b></color> of Attack on all enemies and reduce skill ranks by <color=#FBBF24><b>2</b></color>.")));

            SetUltimate(c, CardCategory.AttackDebuff, EffectTargetScope.SelectedEnemy, HitAnim(5, HitReaction.KnockUp, AttackRange.Long), tier =>
            {
                var coeff = 50000 + tier * 5000;
                var pct = coeff / 100;
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.SelectedEnemy, HitAnim(5, HitReaction.KnockUp, AttackRange.Long), null,
                        Step(CardEffectTiming.AfterAction, new EffectOperationDefinition
                        {
                            Id = id + ".ult.extort",
                            Kind = EffectKind.TransferStats,
                            Target = EffectTargetScope.SelectedEnemy,
                            StatTransfer = new StatTransferRecipeDefinition
                            {
                                CoefficientBp = 5000,
                                Stats = new List<StatId> { StatId.Attack, StatId.Defense },
                                SourceStatus = new StatusRecipeDefinition { Id = "status.buff.extort", NameKey = "Extort", Polarity = StatusPolarity.Buff, Behavior = StatusBehavior.Stat, Stacking = StatusStackingPolicy.RefreshDuration, DurationClock = StatusDurationClock.TargetTurnEnd, DefaultDuration = 2 },
                                TargetStatus = new StatusRecipeDefinition { Id = "status.debuff.extort", NameKey = "Extort", Polarity = StatusPolarity.Debuff, Behavior = StatusBehavior.Stat, Stacking = StatusStackingPolicy.RefreshDuration, DurationClock = StatusDurationClock.TargetTurnEnd, DefaultDuration = 2 }
                            }
                        })),
                    $"ทำดาเมจ {pct}% ขโมยพลังโจมตีเเละพลังป้องกันศัตรู 50% 2 เทิร์น",
                    $"Inflict damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on one enemy and <color=#38BDF8><b>Extort</b></color> <color=#FBBF24><b>50%</b></color> Attack and Defense for <color=#FBBF24><b>2 turns</b></color>.");
            });

            return new RosterSpec { Slug = "sciii-ivy", Folder = "Official_Soul-Calibur", PassiveSourceType = 2, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3302: [SCIII] Tira (Green SSR · Soul Calibur)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildSc3Tira()
        {
            var id = "fighter.official.sciii-tira";
            var c = BaseChar(3302, id, "notion:abf2955e30eb43169e70ba2064bcab53", "[SCIII] Tira",
                "family.tira", "series.soulcalibur", "attribute.green", "rarity.ssr", "Debuffer",
                new[] { "trait.women", "trait.soul-calibur" },
                Stats(3760, 495, 315, 5900, 25, 15, 10, 45, 170, 25, 30, ls: 10),
                SsrGrowth(),
                "ศัตรูที่ติดดีบัพเลือดไหลจะลดอัตราเจาะเกราะ, อัตราคริ, ดาเมจคริลง 30%\nเมื่อตนเองโจมตีติดคริติคอลจะดีบัพเลือดไหล 20% ของดาเมจที่ทำได้ 2 เทิร์น\n[Soul Calibur : เพิ่มพลังชีวิตตนเอง 10% เเละป้องกันคริติคอล 10% เมื่อโจมตีจะเพิ่มพลังโจมตี 12%]",
                "Enemies afflicted with <color=#38BDF8><b>Bleed</b></color> have Pierce, Crit Chance, and Crit Damage decreased by <color=#FBBF24><b>30%</b></color>.\nOn Critical Hit, inflict <color=#38BDF8><b>Bleed</b></color> (20% of damage dealt) for <color=#FBBF24><b>2 turns</b></color>.\n[Soul Calibur] Increase own Max HP by <color=#FBBF24><b>10%</b></color>, Crit Resistance by <color=#FBBF24><b>10%</b></color>, and Attack by <color=#FBBF24><b>12%</b></color> when attacking.");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "tira-bleed-enemy-debuff",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Enemies, IncludeReserve = false },
                Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.TargetHasStatusTag, Subject = ConditionSubject.OperationTarget, Tag = CombatTags.Bleed, Threshold = 1 } },
                Modifiers =
                {
                    StatMod(StatId.Pierce, ModifierOperation.PercentagePoints, -3000),
                    StatMod(StatId.CritChance, ModifierOperation.PercentagePoints, -3000),
                    StatMod(StatId.CritDamage, ModifierOperation.PercentagePoints, -3000)
                }
            });
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "tira-crit-bleed",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.FinalHit,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                RequireCritical = true,
                LimitScope = PassiveLimitScope.RootActionTarget,
                MaximumActivations = 1,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "tira.apply-bleed20",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.TriggerTarget,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.tira.bleed-20",
                            InlineRecipe = Bleed20Recipe("status.tira.bleed-20", stackable: false),
                            DurationOverride = 2,
                            StackCount = 1,
                            ProcChanceBp = 10000
                        }
                    })
                }
            });
            AddSoulCaliburTrait(c);

            c.Skills.Add(MakeAoePgDrain250(id, 1));
            c.Skills.Add(MakeStSever450(id, 2));

            SetUltimate(c, CardCategory.Attack, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockUp), tier =>
            {
                var coeff = 30000 + tier * 5000;
                var allStatsBp = 500 + tier * 500; // 5% -> 30%
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockUp), null,
                        Step(CardEffectTiming.BeforeAction, SelfStatus(id + ".ult.allstats", "status.increase.all-stat", "All Stats Up",
                            StatusPolarity.Buff, 2, BundleMod(StatBundleKind.AllStats, allStatsBp)))),
                    $"เพิ่มทุกเเสตทตนเอง {allStatsBp / 100}% 2 เทิร์น ทำดาเมจหมู่ {coeff / 100}%",
                    $"Increase own All Stats by <color=#FBBF24><b>{allStatsBp / 100}%</b></color> for <color=#FBBF24><b>2 turns</b></color>, then inflict damage equal to <color=#FBBF24><b>{coeff / 100}%</b></color> of Attack on all enemies.");
            });

            return new RosterSpec { Slug = "sciii-tira", Folder = "Official_Soul-Calibur", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3303: Coat Krizalid 99' (Yellow SSR · KOF '99)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildCoatKrizalid99()
        {
            var id = "fighter.official.coat-krizalid99";
            var c = BaseChar(3303, id, "notion:6d8744b8d32c4636880bd65dfcdf2197", "Coat Krizalid 99'",
                "family.krizalid", "series.kof99", "attribute.yellow", "rarity.ssr", "Tanky Attacker",
                new[] { "trait.male", "trait.kof", "trait.fire-elements", "trait.nests", "trait.boss-syndrome" },
                Stats(3880, 470, 410, 7100, 20, 35, 15, 25, 150, 45, 55, blk: 20, blkp: 30),
                SsrGrowth(),
                "เพิ่มพลังโจมตีจากพลังป้องกัน 50%\nเมื่อตนเองโจมตีจะทำดาเมจเพิ่มเติมจาก Max HP ศัตรู 8%",
                "Increase own Attack by <color=#FBBF24><b>50%</b></color> of own Defense.\nWhen attacking, deal additional damage equal to <color=#FBBF24><b>8%</b></color> of the target's Max HP.");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "krizalid-def-to-atk",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
                Scaling = PassiveScaling.OwnerStat,
                SourceStat = StatId.Defense,
                MaximumUnits = int.MaxValue,
                Modifiers = { StatMod(StatId.Attack, ModifierOperation.Flat, 5000) }
            });
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "krizalid-maxhp-additional",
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
                        Id = "krizalid.maxhp-add-dmg",
                        Kind = CardEffectOperationKind.Damage,
                        Target = EffectTargetScope.TriggerTarget,
                        Damage = new DamageEffectRecipe
                        {
                            Family = DamageFamily.Additional,
                            Scaling = StatScaling.MaxHealth,
                            StatSource = DamageStatSource.Target,
                            CoefficientBp = 800,
                            CannotCrit = true,
                            CannotBlock = true
                        }
                    })
                }
            });

            c.Skills.Add(MakeSkill(id, 1, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s1.r1", 18000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s1.buff1", "status.increase.all-stat", "All Stats Up", StatusPolarity.Buff, 2, BundleMod(StatBundleKind.AllStats, 1000)))),
                    "ทำดาเมจ 180% เพิ่มทุกเเสตทตนเอง 10% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>180%</b></color> of Attack on one enemy, then increase own All Stats by <color=#FBBF24><b>10%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s1.r2", 27000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s1.buff2", "status.increase.all-stat", "All Stats Up", StatusPolarity.Buff, 2, BundleMod(StatBundleKind.AllStats, 1500)))),
                    "ทำดาเมจ 270% เพิ่มทุกเเสตทตนเอง 15% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>270%</b></color> of Attack on one enemy, then increase own All Stats by <color=#FBBF24><b>15%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s1.r3", 45000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s1.buff3", "status.increase.all-stat", "All Stats Up", StatusPolarity.Buff, 2, BundleMod(StatBundleKind.AllStats, 2000)))),
                    "ทำดาเมจ 450% เพิ่มทุกเเสตทตนเอง 20% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>450%</b></color> of Attack on one enemy, then increase own All Stats by <color=#FBBF24><b>20%</b></color> for <color=#FBBF24><b>2 turns</b></color>.")));

            c.Skills.Add(MakeSkill(id, 2, CardCategory.AttackDebuff, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r1", 15000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, TargetStatus(id + ".s2.def1", "status.decrease.defense-related", "DEF-Related Down", StatusPolarity.Debuff, EffectTargetScope.SelectedEnemy, 2, BundleMod(StatBundleKind.DefenseRelated, -2000)))),
                    "ทำดาเมจ 150% ลดความสามารถด้านพลังป้องกันศัตรู 20% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>150%</b></color> of Attack on one enemy and decrease Defense-Related Stats by <color=#FBBF24><b>20%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r2", 22000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, TargetStatus(id + ".s2.def2", "status.decrease.defense-related", "DEF-Related Down", StatusPolarity.Debuff, EffectTargetScope.SelectedEnemy, 2, BundleMod(StatBundleKind.DefenseRelated, -3000)))),
                    "ทำดาเมจ 220% ลดความสามารถด้านพลังป้องกันศัตรู 30% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>220%</b></color> of Attack on one enemy and decrease Defense-Related Stats by <color=#FBBF24><b>30%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r3", 30000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, TargetStatus(id + ".s2.def3", "status.decrease.defense-related", "DEF-Related Down", StatusPolarity.Debuff, EffectTargetScope.SelectedEnemy, 2, BundleMod(StatBundleKind.DefenseRelated, -4000)))),
                    "ทำดาเมจ 300% ลดความสามารถด้านพลังป้องกันศัตรู 40% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>300%</b></color> of Attack on one enemy and decrease Defense-Related Stats by <color=#FBBF24><b>40%</b></color> for <color=#FBBF24><b>2 turns</b></color>.")));

            // Ult: Debuff Immunity + DEF Barrier (350% -> 900%) that lasts lifetime until barrier breaks (User Q4).
            SetUltimate(c, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(5, HitReaction.KnockUp), tier =>
            {
                var coeff = 65000 + tier * 5000;
                var barrierBp = 35000 + tier * 11000; // 350% -> 900%
                var barrierStep = new EffectOperationDefinition
                {
                    Id = $"{id}.ult.barrier.t{tier}",
                    Kind = EffectKind.ApplyStatus,
                    Target = EffectTargetScope.Self,
                    StatusRecipe = new StatusRecipeDefinition
                    {
                        Id = "status.krizalid99.coat-barrier",
                        NameKey = "Coat Barrier",
                        Polarity = StatusPolarity.Buff,
                        Behavior = StatusBehavior.Barrier,
                        Stacking = StatusStackingPolicy.ReplaceAlways,
                        DurationClock = StatusDurationClock.Permanent,
                        BarrierSourceStat = BarrierSourceStat.Defense,
                        BarrierCoefficientBp = barrierBp,
                        DebuffImmunity = true
                    }
                };
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.SelectedEnemy, HitAnim(5, HitReaction.KnockUp), null,
                        Step(CardEffectTiming.BeforeAction, barrierStep)),
                    $"มอบบัพคุ้มกันดีบัพทั้งหมดและโล่ป้องกัน {barrierBp / 100}% จากพลังป้องกัน (จนกว่าโล่จะแตก) ทำดาเมจ {coeff / 100}%",
                    $"Grant <color=#38BDF8><b>Debuff Immunity</b></color> and a Barrier equal to <color=#FBBF24><b>{barrierBp / 100}%</b></color> of Defense until the Barrier breaks, then inflict damage equal to <color=#FBBF24><b>{coeff / 100}%</b></color> of Attack on one enemy.");
            });

            return new RosterSpec { Slug = "coat-krizalid99", Folder = "Official_KOF", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3304: Goenitz 96 (Green SSR · KOF '96)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildGoenitz96()
        {
            var id = "fighter.official.goenitz96";
            var c = BaseChar(3304, id, "notion:d0fe85788e1b4ee5a56b8b2ed68337fe", "Goenitz 96",
                "family.goenitz", "series.kof96", "attribute.green", "rarity.ssr", "Glass Attacker",
                new[] { "trait.male", "trait.kof", "trait.orochi-blood", "trait.boss-syndrome" },
                Stats(3890, 540, 305, 5800, 30, 15, 10, 50, 175, 25, 25, ls: 15),
                SsrGrowth(),
                "เมื่อตนเองตีติดคริติคอลจะสร้างดีบัพเลือดไหล 20% จากดาเมจที่ทำได้ 2 เทิร์น (สะสมได้)\nเพิ่มดาเมจที่ตนเองสร้าง 30% กับศัตรูที่ติดดีบัพ",
                "On Critical Hit, inflict stackable <color=#38BDF8><b>Bleed</b></color> (20% of damage dealt) for <color=#FBBF24><b>2 turns</b></color>.\nIncrease own damage dealt by <color=#FBBF24><b>30%</b></color> against debuffed enemies.");

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "goenitz-crit-bleed",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.FinalHit,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                RequireCritical = true,
                LimitScope = PassiveLimitScope.RootActionTarget,
                MaximumActivations = 1,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "goenitz.apply-bleed20",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.TriggerTarget,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.goenitz96.bleed-20",
                            InlineRecipe = Bleed20Recipe("status.goenitz96.bleed-20", stackable: true),
                            DurationOverride = 2,
                            StackCount = 1,
                            ProcChanceBp = 10000
                        }
                    })
                }
            });
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "goenitz-debuffed-dmg-up",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.BeforeDamage,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                FilterDamageFamily = true,
                DamageFamily = DamageFamily.Normal,
                Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.TargetHasDebuff, Subject = ConditionSubject.OperationTarget, Threshold = 1 } },
                Commands = { new PassiveCommandDefinition { Kind = PassiveCommandKind.IncreaseCurrentDamageDealtPercent, Amount = 3000 } }
            });

            EffectDefinition GoenitzS1(string eid, int coeff, int critBp)
            {
                var eff = AttackWithSteps(eid, coeff, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(eid + ".crit", "status.increase.crit-chance", "Crit Chance Up",
                        StatusPolarity.Buff, 2, StatMod(StatId.CritChance, ModifierOperation.PercentagePoints, critBp))),
                    Step(CardEffectTiming.AfterAction, GaugeOp(eid + ".self-pg", EffectTargetScope.Self, 1), batchId: "pg-batch"),
                    Step(CardEffectTiming.AfterAction, new EffectOperationDefinition
                    {
                        Id = eid + ".ally-pg",
                        Kind = EffectKind.ChangePowerGauge,
                        Target = EffectTargetScope.AllAllies,
                        PowerGaugeAmount = 1,
                        TargetQuery = new TargetQueryDefinition
                        {
                            BaseScope = EffectTargetScope.AllAllies,
                            Anchor = TargetQueryAnchor.Owner,
                            ExcludeOwner = true,
                            Sort = TargetQuerySort.LowestPowerGauge,
                            Limit = 1
                        }
                    }, batchId: "pg-batch"));
                eff.Batches.Add(new CardEffectBatchDefinition { Id = "pg-batch", ApplyChanceBp = 4000 });
                return eff;
            }

            c.Skills.Add(MakeSkill(id, 1, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, GoenitzS1(id + ".s1.r1", 18000, 2000),
                    "ทำดาเมจ 180% เพิ่มอัตราคริตนเอง 20% 2 เทิร์น มีโอกาส 40% เพิ่มเกจตนเอง 1 จุดและเพื่อนที่เกจน้อยที่สุด 1 จุด",
                    "Inflict damage equal to <color=#FBBF24><b>180%</b></color> of Attack, increase own Crit Chance by <color=#FBBF24><b>20%</b></color> for <color=#FBBF24><b>2 turns</b></color>, with a <color=#FBBF24><b>40%</b></color> chance to grant +1 Power Gauge to self and the lowest-Gauge ally."),
                (2, CardCategory.Attack, GoenitzS1(id + ".s1.r2", 27000, 3000),
                    "ทำดาเมจ 270% เพิ่มอัตราคริตนเอง 30% 2 เทิร์น มีโอกาส 40% เพิ่มเกจตนเอง 1 จุดและเพื่อนที่เกจน้อยที่สุด 1 จุด",
                    "Inflict damage equal to <color=#FBBF24><b>270%</b></color> of Attack, increase own Crit Chance by <color=#FBBF24><b>30%</b></color> for <color=#FBBF24><b>2 turns</b></color>, with a <color=#FBBF24><b>40%</b></color> chance to grant +1 Power Gauge to self and the lowest-Gauge ally."),
                (3, CardCategory.Attack, GoenitzS1(id + ".s1.r3", 45000, 4000),
                    "ทำดาเมจ 450% เพิ่มอัตราคริตนเอง 40% 2 เทิร์น มีโอกาส 40% เพิ่มเกจตนเอง 1 จุดและเพื่อนที่เกจน้อยที่สุด 1 จุด",
                    "Inflict damage equal to <color=#FBBF24><b>450%</b></color> of Attack, increase own Crit Chance by <color=#FBBF24><b>40%</b></color> for <color=#FBBF24><b>2 turns</b></color>, with a <color=#FBBF24><b>40%</b></color> chance to grant +1 Power Gauge to self and the lowest-Gauge ally.")));

            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.AllEnemies, HitAnim(4),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s2.r1", 12000, EffectTargetScope.AllEnemies, HitAnim(4), "attack.sever"),
                    "ทำดาเมจหมู่ 120% สะบั้น", "Inflict <color=#38BDF8><b>Sever</b></color> damage equal to <color=#FBBF24><b>120%</b></color> of Attack on all enemies."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s2.r2", 18000, EffectTargetScope.AllEnemies, HitAnim(4), "attack.sever"),
                    "ทำดาเมจหมู่ 180% สะบั้น", "Inflict <color=#38BDF8><b>Sever</b></color> damage equal to <color=#FBBF24><b>180%</b></color> of Attack on all enemies."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s2.r3", 27500, EffectTargetScope.AllEnemies, HitAnim(4), "attack.sever"),
                    "ทำดาเมจหมู่ 275% สะบั้น", "Inflict <color=#38BDF8><b>Sever</b></color> damage equal to <color=#FBBF24><b>275%</b></color> of Attack on all enemies.")));

            SetUltimate(c, CardCategory.Attack, EffectTargetScope.AllEnemies, HitAnim(6, HitReaction.KnockUp), tier =>
            {
                var coeff = 35000 + tier * 5000;
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.AllEnemies, HitAnim(6, HitReaction.KnockUp), null,
                        Step(CardEffectTiming.BeforeAction, new EffectOperationDefinition { Id = id + ".ult.cleanse", Kind = EffectKind.Cleanse, Target = EffectTargetScope.AllAllies }),
                        Step(CardEffectTiming.BeforeDamage, new EffectOperationDefinition
                        {
                            Id = id + ".ult.vs-yellow",
                            Kind = EffectKind.ExecuteCommand,
                            Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.TargetAttributeIs, Subject = ConditionSubject.OperationTarget, StringValue = "attribute.yellow" } },
                            Command = new PassiveCommandDefinition { Kind = PassiveCommandKind.IncreaseCurrentDamageDealtPercent, Amount = 6000 }
                        })),
                    $"ล้างดีบัพให้ทีมทั้งหมด ทำดาเมจหมู่ {coeff / 100}% หากโดนศัตรูสีเหลืองความเเรงเพิ่มขึ้น 60%",
                    $"Remove debuffs from all allies and inflict damage equal to <color=#FBBF24><b>{coeff / 100}%</b></color> of Attack on all enemies (<color=#FBBF24><b>+60%</b></color> damage against Yellow enemies).");
            });

            return new RosterSpec { Slug = "goenitz96", Folder = "Official_KOF", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3305: Kasumi Todoh 2000 (Red SSR · KOF 2000)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildKasumiTodoh2000()
        {
            var id = "fighter.official.kasumi-todoh2000";
            var c = BaseChar(3305, id, "notion:b244a2c17bdf4df5a5200f3fcff4d4c7", "Kasumi Todoh 2000",
                "family.kasumi-todoh", "series.kof2000", "attribute.red", "rarity.ssr", "Supporter",
                new[] { "trait.women", "trait.kof", "trait.japan", "trait.women-fighter-team", "trait.anti-hero-team", "trait.art-of-fighting" },
                Stats(3710, 440, 355, 6600, 15, 30, 15, 20, 145, 45, 50, rec: 115, ctrl: 110),
                SsrGrowth(),
                "ต่อ 1 เกจของทีมฝั่งตรงข้ามจะลดพลังโจมตีศัตรูทั้งหมด 4%",
                "Decrease all enemies' Attack by <color=#FBBF24><b>4%</b></color> for each Power Gauge orb on the opposing team.");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "kasumi-enemy-pg-atk-down",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Enemies, IncludeReserve = false },
                Scaling = PassiveScaling.TeamPowerGauge,
                ScalingRelation = PassiveRelation.Enemies,
                MaximumUnits = 20,
                Modifiers = { StatMod(StatId.Attack, ModifierOperation.PercentOfBase, -400) }
            });

            EffectOperationDefinition PgDecelOp(string eid, int decelBp, int dur) => new()
            {
                Id = eid,
                Kind = EffectKind.ApplyStatus,
                Target = EffectTargetScope.SelectedEnemy,
                StatusDurationOverride = dur,
                StatusRecipe = new StatusRecipeDefinition
                {
                    Id = "status.debuff.gauge-deceleration",
                    NameKey = "Gauge Deceleration",
                    Polarity = StatusPolarity.Debuff,
                    Behavior = StatusBehavior.Stat,
                    Stacking = StatusStackingPolicy.RefreshDuration,
                    DefaultDuration = dur,
                    PowerGaugeGainBp = -decelBp,
                    Tags = new List<string> { "status.power-gauge" }
                }
            };

            c.Skills.Add(MakeSkill(id, 1, CardCategory.AttackDebuff, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r1", 12000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, PgDecelOp(id + ".s1.decel1", 3000, 2))),
                    "ทำดาเมจ 120% ลดอัตราเร่งเกจศัตรู 30% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>120%</b></color> of Attack and decrease target's Power Gauge gain rate by <color=#FBBF24><b>30%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r2", 24000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, PgDecelOp(id + ".s1.decel2", 4000, 2))),
                    "ทำดาเมจ 240% ลดอัตราเร่งเกจศัตรู 40% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>240%</b></color> of Attack and decrease target's Power Gauge gain rate by <color=#FBBF24><b>40%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r3", 36000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, PgDecelOp(id + ".s1.decel3", 5000, 3))),
                    "ทำดาเมจ 360% ลดอัตราเร่งเกจศัตรู 50% 3 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>360%</b></color> of Attack and decrease target's Power Gauge gain rate by <color=#FBBF24><b>50%</b></color> for <color=#FBBF24><b>3 turns</b></color>.")));

            EffectDefinition KasumiS2Buff(string eid, int basicBp, int dur, bool immunity)
            {
                var eff = new EffectDefinition { Id = eid, Kind = EffectKind.Cleanse, Target = EffectTargetScope.AllAllies };
                if (basicBp > 0)
                    eff.Sequence.Add(Step(CardEffectTiming.AfterAction, TargetStatus(eid + ".basic", "status.kasumi2000.basic-up", "Basic Stats Up",
                        StatusPolarity.Buff, EffectTargetScope.AllAllies, dur, BundleMod(StatBundleKind.BasicStats, basicBp))));
                if (immunity)
                    eff.Sequence.Add(Step(CardEffectTiming.AfterAction, new EffectOperationDefinition
                    {
                        Id = eid + ".immune",
                        Kind = EffectKind.ApplyStatus,
                        Target = EffectTargetScope.AllAllies,
                        StatusDurationOverride = dur,
                        StatusRecipe = new StatusRecipeDefinition
                        {
                            Id = "status.buff.debuffimmunity",
                            NameKey = "Debuff Immunity",
                            Polarity = StatusPolarity.Buff,
                            Behavior = StatusBehavior.Stat,
                            DefaultDuration = dur,
                            DebuffImmunity = true
                        }
                    }));
                return eff;
            }

            c.Skills.Add(MakeSkill(id, 2, CardCategory.Buff, EffectTargetScope.AllAllies, null,
                (1, CardCategory.Buff, KasumiS2Buff(id + ".s2.r1", 1500, 2, false),
                    "ล้างดีบัพให้ทีมทั้งหมดและเพิ่มเบสิกเเสตท 15% 2 เทิร์น",
                    "Remove debuffs from all allies and increase Basic Stats by <color=#FBBF24><b>15%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.Buff, KasumiS2Buff(id + ".s2.r2", 2000, 2, true),
                    "ล้างดีบัพให้ทีมทั้งหมด เพิ่มเบสิกเเสตท 20% และคุ้มกันดีบัพ 2 เทิร์น",
                    "Remove debuffs from all allies, increase Basic Stats by <color=#FBBF24><b>20%</b></color>, and grant <color=#38BDF8><b>Debuff Immunity</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.Buff, KasumiS2Buff(id + ".s2.r3", 3000, 3, true),
                    "ล้างดีบัพให้ทีมทั้งหมด เพิ่มเบสิกเเสตท 30% และคุ้มกันดีบัพ 3 เทิร์น",
                    "Remove debuffs from all allies, increase Basic Stats by <color=#FBBF24><b>30%</b></color>, and grant <color=#38BDF8><b>Debuff Immunity</b></color> for <color=#FBBF24><b>3 turns</b></color>.")));

            SetUltimate(c, CardCategory.Attack, EffectTargetScope.AllEnemies, HitAnim(4, HitReaction.KnockUp), tier =>
            {
                var coeff = 35000 + tier * 5000;
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.AllEnemies, HitAnim(4, HitReaction.KnockUp), null,
                        Step(CardEffectTiming.BeforeAction, ApplyStandardStatus(id + ".ult.accel", "status.buff.gauge-acceleration", EffectTargetScope.Self, 2)),
                        Step(CardEffectTiming.AfterAction, GaugeOp(id + ".ult.drain", EffectTargetScope.AllEnemies, -3))),
                    $"เพิ่มอัตราเร่งเกจตนเอง 50% 2 เทิร์น ทำดาเมจหมู่ {coeff / 100}% ลดเกจ 3 จุด",
                    $"Increase own Power Gauge gain rate by <color=#FBBF24><b>50%</b></color> for <color=#FBBF24><b>2 turns</b></color>, inflict damage equal to <color=#FBBF24><b>{coeff / 100}%</b></color> of Attack on all enemies, and deplete <color=#FBBF24><b>3</b></color> Power Gauge.");
            });

            return new RosterSpec { Slug = "kasumi-todoh2000", Folder = "Official_KOF", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3306: Orochi 97 (Green FES · KOF '97)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildOrochi97()
        {
            var id = "fighter.official.orochi97";
            var c = BaseChar(3306, id, "notion:083d6d451aed481d88c47a0c10758f8c", "Orochi 97",
                "family.orochi", "series.kof97", "attribute.green", "rarity.fes", "Crowd Control",
                new[] { "trait.male", "trait.kof", "trait.orochi-blood", "trait.boss-syndrome" },
                Stats(4120, 535, 385, 7200, 30, 30, 20, 35, 165, 45, 50, rec: 115, ctrl: 115),
                SsrGrowth(), // User Q2: FES stat growth same as SSR (21.35%)
                "เพิ่มอัตราควบคุมให้ทีม 20%\nทุกการโจมตีมีโอกาส 40% สตั้นศัตรู 1 เทิร์น",
                "Increase all allies' Control Rate by <color=#FBBF24><b>20%</b></color>.\nEvery attack has a <color=#FBBF24><b>40%</b></color> chance to <color=#38BDF8><b>Stun</b></color> the target for <color=#FBBF24><b>1 turn</b></color>.");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "orochi-team-control",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = false },
                Modifiers = { StatMod(StatId.Control, ModifierOperation.PercentagePoints, 2000) }
            });
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "orochi-attack-stun",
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
                        Id = "orochi.stun-40",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.TriggerTarget,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.debuff.stun",
                            DurationOverride = 1,
                            StackCount = 1,
                            ProcChanceBp = 4000
                        }
                    })
                }
            });
            // One-time battle revive resource initialized at BattleStarted, spent by BeforeDefeat policy when Ult Revive buff is active.
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "orochi-init-revive-charge",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.BattleStarted,
                Gate = Gate(PassivePresence.LivingRoster),
                Commands = { new PassiveCommandDefinition { Kind = PassiveCommandKind.SetCounter, CounterKey = "orochi_revive_charge", Amount = 1, CounterCap = 1 } }
            });
            c.Passive.Policies.Add(new CombatPolicyDefinition
            {
                Id = "orochi-ult-revive-policy",
                Kind = CombatPolicyKind.BeforeDefeat,
                Gate = Gate(PassivePresence.LivingActive),
                Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.TargetHasRecipe, Subject = ConditionSubject.Owner, RecipeId = "status.orochi97.revive", Threshold = 1 } },
                ResourceKey = "orochi_revive_charge",
                ResourceCost = 1,
                HealMaxHealthBp = 4000,
                CleanseDebuffs = true,
                Bypassable = false
            });

            c.Skills.Add(MakeSkill(id, 1, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s1.r1", 22000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.BeforeDamage, new EffectOperationDefinition
                    {
                        Id = id + ".s1.yellow1", Kind = EffectKind.ExecuteCommand,
                        Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.TargetAttributeIs, Subject = ConditionSubject.OperationTarget, StringValue = "attribute.yellow" } },
                        Command = new PassiveCommandDefinition { Kind = PassiveCommandKind.IncreaseCurrentDamageDealtPercent, Amount = 3000 }
                    })),
                    "ทำดาเมจ 220% หากโดนนักสู้สีเหลืองความเเรงเพิ่มขึ้น 30%",
                    "Inflict damage equal to <color=#FBBF24><b>220%</b></color> of Attack on one enemy (<color=#FBBF24><b>+30%</b></color> against Yellow enemies)."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s1.r2", 36000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.BeforeDamage, new EffectOperationDefinition
                    {
                        Id = id + ".s1.yellow2", Kind = EffectKind.ExecuteCommand,
                        Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.TargetAttributeIs, Subject = ConditionSubject.OperationTarget, StringValue = "attribute.yellow" } },
                        Command = new PassiveCommandDefinition { Kind = PassiveCommandKind.IncreaseCurrentDamageDealtPercent, Amount = 3000 }
                    })),
                    "ทำดาเมจ 360% หากโดนนักสู้สีเหลืองความเเรงเพิ่มขึ้น 30%",
                    "Inflict damage equal to <color=#FBBF24><b>360%</b></color> of Attack on one enemy (<color=#FBBF24><b>+30%</b></color> against Yellow enemies)."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s1.r3", 55000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.BeforeDamage, new EffectOperationDefinition
                    {
                        Id = id + ".s1.yellow3", Kind = EffectKind.ExecuteCommand,
                        Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.TargetAttributeIs, Subject = ConditionSubject.OperationTarget, StringValue = "attribute.yellow" } },
                        Command = new PassiveCommandDefinition { Kind = PassiveCommandKind.IncreaseCurrentDamageDealtPercent, Amount = 3000 }
                    })),
                    "ทำดาเมจ 550% หากโดนนักสู้สีเหลืองความเเรงเพิ่มขึ้น 30%",
                    "Inflict damage equal to <color=#FBBF24><b>550%</b></color> of Attack on one enemy (<color=#FBBF24><b>+30%</b></color> against Yellow enemies).")));

            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s2.r1", 24000, EffectTargetScope.SelectedEnemy, HitAnim(3), null),
                    "ทำดาเมจ 240%", "Inflict damage equal to <color=#FBBF24><b>240%</b></color> of Attack on one enemy."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s2.r2", 30000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, GaugeOp(id + ".s2.pg2", EffectTargetScope.Self, 1))),
                    "ทำดาเมจ 300% เพิ่มเกจตนเอง 1 จุด", "Inflict damage equal to <color=#FBBF24><b>300%</b></color> of Attack on one enemy and fill own Power Gauge by <color=#FBBF24><b>1</b></color>."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s2.r3", 50000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, GaugeOp(id + ".s2.pg3", EffectTargetScope.Self, 2))),
                    "ทำดาเมจ 500% เพิ่มเกจตนเอง 2 จุด", "Inflict damage equal to <color=#FBBF24><b>500%</b></color> of Attack on one enemy and fill own Power Gauge by <color=#FBBF24><b>2</b></color>.")));

            SetUltimate(c, CardCategory.AttackDebuff, EffectTargetScope.AllEnemies, HitAnim(6, HitReaction.KnockUp), tier =>
            {
                var coeff = 35000 + tier * 5000;
                var reviveChanceBp = 2000 + tier * 400; // 20% -> 40%
                var eff = AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.AllEnemies, HitAnim(6, HitReaction.KnockUp), null,
                    Step(CardEffectTiming.AfterDamage, ApplyStandardStatus(id + ".ult.stun", "status.debuff.stun", EffectTargetScope.AllEnemies, 1, chanceBp: 3000)),
                    Step(CardEffectTiming.AfterDamage, ApplyStandardStatus(id + ".ult.para", "status.debuff.paralyze", EffectTargetScope.AllEnemies, 1, chanceBp: 3000)),
                    Step(CardEffectTiming.AfterDamage, ApplyStandardStatus(id + ".ult.petrify", "status.debuff.petrify", EffectTargetScope.AllEnemies, 1, chanceBp: 3000)),
                    Step(CardEffectTiming.AfterAction, GaugeOp(id + ".ult.pg", EffectTargetScope.AllEnemies, -3), batchId: "pg-drain-70"),
                    Step(CardEffectTiming.AfterAction, new EffectOperationDefinition
                    {
                        Id = $"{id}.ult.revive.t{tier}",
                        Kind = EffectKind.ApplyStatus,
                        Target = EffectTargetScope.Self,
                        StatusApplyChanceBp = reviveChanceBp,
                        StatusRecipe = new StatusRecipeDefinition
                        {
                            Id = "status.orochi97.revive",
                            NameKey = "Orochi Revive",
                            Polarity = StatusPolarity.Buff,
                            Color = StatusColor.Grey,
                            Behavior = StatusBehavior.Triggered,
                            Stacking = StatusStackingPolicy.IgnoreExisting,
                            DurationClock = StatusDurationClock.Permanent
                        }
                    }));
                eff.Batches.Add(new CardEffectBatchDefinition { Id = "pg-drain-70", ApplyChanceBp = 7000 });
                return (eff,
                    $"ทำดาเมจหมู่ {coeff / 100}% มีโอกาส 30% สตั้น/อัมพาต/สาปหิน 1 เทิร์น มีโอกาส 70% ลดเกจ 3 จุด และมีโอกาส {reviveChanceBp / 100}% ฟื้นคืนชีพด้วย HP 40% (1 ครั้ง)",
                    $"Inflict damage equal to <color=#FBBF24><b>{coeff / 100}%</b></color> of Attack on all enemies; independently roll <color=#FBBF24><b>30%</b></color> chance each for <color=#38BDF8><b>Stun</b></color>, <color=#38BDF8><b>Paralyze</b></color>, and <color=#38BDF8><b>Petrify</b></color> (1 turn); <color=#FBBF24><b>70%</b></color> chance to deplete 3 Power Gauge; and <color=#FBBF24><b>{reviveChanceBp / 100}%</b></color> chance to gain a 1-time 40% HP Revive.");
            });

            return new RosterSpec { Slug = "orochi97", Folder = "Official_KOF", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3307: Rugal Berserk 94 (Yellow SSR · KOF '94)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildRugalBerserk94()
        {
            var id = "fighter.official.rugal-berserk94";
            var c = BaseChar(3307, id, "notion:29cdc334652a41e1b55dcf4e3c1c9828", "Rugal Berserk mode94",
                "family.rugal-berserk", "series.kof94", "attribute.yellow", "rarity.ssr", "Tanky Attacker",
                new[] { "trait.male", "trait.kof", "trait.orochi-blood", "trait.boss-syndrome" },
                Stats(3900, 510, 390, 7350, 25, 35, 15, 30, 160, 45, 50, ls: 20, avd: 110),
                SsrGrowth(),
                "เมื่อโจมตีทำดาเมจเป้าเดียวจะทำดาเมจเพิ่มเติมจาก Max HP ศัตรู 5%\nเมื่อเริ่มเกมจะมอบบัพเพิ่มอัตราหลีกเลี่ยงและอัตราทนทาน +40% 2 เทิร์น\n[+1%~25% เพิ่มอัตราดูดเลือดและพลังชีวิตต่อเลเวลไม้ตายของทีมตนเอง]",
                "Single-target attacks deal additional damage equal to <color=#FBBF24><b>5%</b></color> of target's Max HP.\nAt battle start, gain <color=#FBBF24><b>+40%</b></color> Avoidance and <color=#FBBF24><b>+40%</b></color> Resistance for <color=#FBBF24><b>2 turns</b></color>.\nAura: Increase own Lifesteal and Max HP by <color=#FBBF24><b>1%</b></color> per team Ultimate Level (up to <color=#FBBF24><b>25%</b></color>).");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "rugal-team-ult-aura",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
                Scaling = PassiveScaling.TeamUltimateLevel,
                ScalingRelation = PassiveRelation.Allies,
                MaximumUnits = 25,
                Modifiers =
                {
                    StatMod(StatId.LifeSteal, ModifierOperation.PercentagePoints, 100),
                    StatMod(StatId.MaxHealth, ModifierOperation.PercentOfBase, 100)
                }
            });
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "rugal-opening-guard",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.BattleStarted,
                Gate = Gate(PassivePresence.LivingActive),
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "rugal.opening-buff",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.Self,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.rugal94.opening-guard",
                            DurationOverride = 2,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.rugal94.opening-guard",
                                NameKey = "Berserk Guard",
                                Polarity = StatusPolarity.Buff,
                                Behavior = StatusBehavior.Stat,
                                DefaultDuration = 2,
                                Modifiers =
                                {
                                    StatMod(StatId.Avoidance, ModifierOperation.PercentagePoints, 4000),
                                    StatMod(StatId.Resistance, ModifierOperation.PercentagePoints, 4000)
                                }
                            }
                        }
                    })
                }
            });
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "rugal-st-maxhp-add",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.FinalHit,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                SingleTargetCardOnly = true,
                FilterDamageFamily = true,
                DamageFamily = DamageFamily.Normal,
                LimitScope = PassiveLimitScope.RootActionTarget,
                MaximumActivations = 1,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "rugal.st-add-dmg",
                        Kind = CardEffectOperationKind.Damage,
                        Target = EffectTargetScope.TriggerTarget,
                        Damage = new DamageEffectRecipe
                        {
                            Family = DamageFamily.Additional,
                            Scaling = StatScaling.MaxHealth,
                            StatSource = DamageStatSource.Target,
                            CoefficientBp = 500,
                            CannotCrit = true,
                            CannotBlock = true
                        }
                    })
                }
            });

            c.Skills.Add(MakeSkill(id, 1, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s1.r1", 20000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.charge"),
                    "ทำดาเมจ 200% ปะทะ", "Inflict <color=#38BDF8><b>Charge</b></color> damage equal to <color=#FBBF24><b>200%</b></color> of Attack on one enemy."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s1.r2", 36000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.charge"),
                    "ทำดาเมจ 360% ปะทะ", "Inflict <color=#38BDF8><b>Charge</b></color> damage equal to <color=#FBBF24><b>360%</b></color> of Attack on one enemy."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s1.r3", 50000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.charge"),
                    "ทำดาเมจ 500% ปะทะ", "Inflict <color=#38BDF8><b>Charge</b></color> damage equal to <color=#FBBF24><b>500%</b></color> of Attack on one enemy.")));

            EffectDefinition RugalTauntReflect(string eid, int dur, int reflectBp) => new()
            {
                Id = eid,
                Kind = EffectKind.ApplyStatus,
                Target = EffectTargetScope.Self,
                StatusDurationOverride = dur,
                StatusRecipe = new StatusRecipeDefinition
                {
                    Id = "status.rugal94.taunt-reflect",
                    NameKey = "Reflect Stance",
                    Polarity = StatusPolarity.Neutral,
                    Behavior = StatusBehavior.Stance | StatusBehavior.Stat | StatusBehavior.Taunt,
                    Taunt = true,
                    DefaultDuration = dur,
                    Modifiers = { StatMod(StatId.ReflectDamage, ModifierOperation.PercentagePoints, reflectBp) }
                }
            };

            c.Skills.Add(MakeSkill(id, 2, CardCategory.Stance, EffectTargetScope.Self, null,
                (1, CardCategory.Stance, RugalTauntReflect(id + ".s2.r1", 1, 5000),
                    "ตั้งท่า ยั่วยุและสะท้อนดาเมจ 50% 1 เทิร์น", "Assume a Stance that Taunts enemies and reflects <color=#FBBF24><b>50%</b></color> damage for <color=#FBBF24><b>1 turn</b></color>."),
                (2, CardCategory.Stance, RugalTauntReflect(id + ".s2.r2", 2, 7500),
                    "ตั้งท่า ยั่วยุและสะท้อนดาเมจ 75% 2 เทิร์น", "Assume a Stance that Taunts enemies and reflects <color=#FBBF24><b>75%</b></color> damage for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.Stance, RugalTauntReflect(id + ".s2.r3", 2, 10000),
                    "ตั้งท่า ยั่วยุและสะท้อนดาเมจ 100% 2 เทิร์น", "Assume a Stance that Taunts enemies and reflects <color=#FBBF24><b>100%</b></color> damage for <color=#FBBF24><b>2 turns</b></color>.")));

            SetUltimate(c, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(5, HitReaction.KnockUp), tier =>
            {
                var coeff = 55000 + tier * 5000;
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.SelectedEnemy, HitAnim(5, HitReaction.KnockUp), null,
                        Step(CardEffectTiming.BeforeAction, SelfStatus(id + ".ult.ls", "status.rugal94.ult-lifesteal", "Lifesteal Up",
                            StatusPolarity.Buff, 1, StatMod(StatId.LifeSteal, ModifierOperation.PercentagePoints, 1500))),
                        Step(CardEffectTiming.BeforeDamage, new EffectOperationDefinition
                        {
                            Id = id + ".ult.vs-blue", Kind = EffectKind.ExecuteCommand,
                            Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.TargetAttributeIs, Subject = ConditionSubject.OperationTarget, StringValue = "attribute.blue" } },
                            Command = new PassiveCommandDefinition { Kind = PassiveCommandKind.IncreaseCurrentDamageDealtPercent, Amount = 6000 }
                        })),
                    $"เพิ่มอัตราดูดเลือด 15% 1 เทิร์น ทำดาเมจ {coeff / 100}% หากโดนนักสู้สีน้ำเงินความเเรงเพิ่มขึ้น 60%",
                    $"Increase own Lifesteal by <color=#FBBF24><b>15%</b></color> for <color=#FBBF24><b>1 turn</b></color>, then inflict damage equal to <color=#FBBF24><b>{coeff / 100}%</b></color> of Attack on one enemy (<color=#FBBF24><b>+60%</b></color> against Blue enemies).");
            });

            return new RosterSpec { Slug = "rugal-berserk94", Folder = "Official_KOF", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3308: Keqing (Purple SSR · Genshin Impact)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildKeqing()
        {
            var id = "fighter.official.keqing";
            var c = BaseChar(3308, id, "notion:3f5c743aca6c80e99e45c5951a1703ce", "Keqing",
                "family.keqing", "series.genshin-impact", "attribute.purple", "rarity.ssr", "Attacker",
                new[] { "trait.women", "trait.genshin-impact", "trait.region.liyue", "trait.genshin-electro", "trait.genshin-yang" },
                Stats(3860, 535, 300, 5650, 35, 10, 10, 55, 165, 20, 20, evade: 10),
                SsrGrowth(),
                "เพิ่มอัตราคริ +15% และเพิ่มอัตราเพิ่มเกจ +50% เมื่อตนเองทำดาเมจ Electro ได้\nเพิ่มพลังโจมตีตนเอง +50% เมื่อศัตรูทั้งหมดติดสถานะ Electro\nเพิ่มอัตราหลบหลีก 30% เมื่อตนเองสามารถหลบหลีกการโจมตีได้จะต้านทานดาเมจนั้นและมอบสถานะ Electro ให้เป้าหมาย\n[Gnosis Reaction: เมื่อจัดทีมทั้งหมดเป็น \"Genshin Impact\" (รวมถึง SUB) ดีบัพที่เป็นดอทจะเกิดปฏิกิริยาได้]",
                "Before dealing <color=#A78BFA><b>Electro</b></color> damage, gain <color=#FBBF24><b>+15%</b></color> Crit Chance and <color=#FBBF24><b>+50%</b></color> Power Gauge gain rate.\nWhen all enemies have <color=#A78BFA><b>Electro</b></color> aura, gain <color=#FBBF24><b>+50%</b></color> Attack.\nGain <color=#FBBF24><b>+30%</b></color> Evade; upon evading an attack, apply <color=#A78BFA><b>Electro</b></color> aura to the attacker.");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "keqing-evade-aura",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
                Modifiers = { StatMod(StatId.Evade, ModifierOperation.PercentagePoints, 3000) }
            });
            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "keqing-all-electro-atk",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
                Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.AllEnemiesHaveElementalAura, Subject = ConditionSubject.Owner, StringValue = "Electro" } },
                Modifiers = { StatMod(StatId.Attack, ModifierOperation.PercentOfBase, 5000) }
            });
            // User Q6: Keqing's +15% CritC & +50% PG Gain applies BeforeAction when she deals Electro damage!
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "keqing-before-electro-action",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.BeforeAction,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                CardOriginOnly = true,
                RequiredDamageElement = ElementId.Electro,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "keqing.electro-focus",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.Self,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.keqing.electro-focus",
                            DurationOverride = 1,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.keqing.electro-focus",
                                NameKey = "Electro Focus",
                                Polarity = StatusPolarity.Buff,
                                Behavior = StatusBehavior.Stat,
                                Stacking = StatusStackingPolicy.RefreshDuration,
                                DurationClock = StatusDurationClock.ActionEnd,
                                DefaultDuration = 1,
                                PowerGaugeGainBp = 5000,
                                Modifiers = { StatMod(StatId.CritChance, ModifierOperation.PercentagePoints, 1500) }
                            }
                        }
                    })
                }
            });
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "keqing-evade-apply-electro",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.AttackEvaded,
                Gate = Gate(PassivePresence.LivingActive),
                TargetRelation = PassiveRelation.Self,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "keqing.evade-electro-aura",
                        Kind = CardEffectOperationKind.ApplyElementalAura,
                        Target = EffectTargetScope.TriggerActor,
                        Element = ElementId.Electro
                    })
                }
            });

            EffectOperationDefinition ElectroInfuseOp(string eid) => new()
            {
                Id = eid,
                Kind = EffectKind.ApplyStatus,
                Target = EffectTargetScope.Self,
                StatusDurationOverride = 2,
                StatusRecipe = new StatusRecipeDefinition
                {
                    Id = "status.buff.electro-infused",
                    NameKey = "Electro Infused",
                    Polarity = StatusPolarity.Buff,
                    Behavior = StatusBehavior.Stat,
                    Stacking = StatusStackingPolicy.RefreshDuration,
                    DefaultDuration = 2,
                    DamageInfusionElement = ElementId.Electro
                }
            };

            c.Skills.Add(MakeSkill(id, 1, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s1.r1", 15000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.shatter",
                    Step(CardEffectTiming.AfterAction, ElectroInfuseOp(id + ".s1.inf1"))),
                    "ทำดาเมจ 150% บดขยี้ มอบ Electro Infused ให้ตนเอง 2 เทิร์น",
                    "Inflict <color=#38BDF8><b>Shatter</b></color> damage equal to <color=#FBBF24><b>150%</b></color> of Attack and grant <color=#A78BFA><b>Electro Infused</b></color> to self for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s1.r2", 24000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.shatter",
                    Step(CardEffectTiming.AfterAction, ElectroInfuseOp(id + ".s1.inf2"))),
                    "ทำดาเมจ 240% บดขยี้ มอบ Electro Infused ให้ตนเอง 2 เทิร์น",
                    "Inflict <color=#38BDF8><b>Shatter</b></color> damage equal to <color=#FBBF24><b>240%</b></color> of Attack and grant <color=#A78BFA><b>Electro Infused</b></color> to self for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s1.r3", 40000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.shatter",
                    Step(CardEffectTiming.AfterAction, ElectroInfuseOp(id + ".s1.inf3"))),
                    "ทำดาเมจ 400% บดขยี้ มอบ Electro Infused ให้ตนเอง 2 เทิร์น",
                    "Inflict <color=#38BDF8><b>Shatter</b></color> damage equal to <color=#FBBF24><b>400%</b></color> of Attack and grant <color=#A78BFA><b>Electro Infused</b></color> to self for <color=#FBBF24><b>2 turns</b></color>.")));

            c.Skills.Add(MakeAoePierce250(id, 2));

            SetUltimate(c, CardCategory.Attack, EffectTargetScope.AllEnemies, HitAnim(8, HitReaction.KnockUp), tier =>
            {
                var coeff = 40000 + tier * 5000;
                var steps = new List<CardEffectStep>
                {
                    Step(CardEffectTiming.BeforeDamage, new EffectOperationDefinition
                    {
                        Id = $"{id}.ult.crit-scale.t{tier}",
                        Kind = EffectKind.ExecuteCommand,
                        Command = new PassiveCommandDefinition
                        {
                            Kind = PassiveCommandKind.IncreaseCurrentDamageDealtByEffectiveStatPercent,
                            ScalingStat = StatId.CritChance,
                            ScalingCoefficientBp = 10000
                        }
                    })
                };
                if (tier == 5)
                    steps.Insert(0, Step(CardEffectTiming.BeforeAction, SelfStatus(id + ".ult.evade", "status.buff.evade", "Evade Up",
                        StatusPolarity.Buff, 1, StatMod(StatId.Evade, ModifierOperation.PercentagePoints, 3000))));
                var eff = AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.AllEnemies, HitAnim(8, HitReaction.KnockUp), "attack.pierce", steps.ToArray());
                eff.DamageElement = ElementId.Electro;
                eff.DamageProfile = new DamageProfileDefinition { Id = id + ".ult.profile", CannotCrit = true, CannotBlock = true };
                return (eff,
                    $"(ไม่สามารถติดคริและบล็อกได้){(tier == 5 ? "(เพิ่มอัตราหลบหลีก +30% 1 เทิร์น)" : "")} ทำดาเมจ Electro {coeff / 100}% เจาะเกราะ เพิ่มดาเมจตามอัตราคริติคอลของตนเอง",
                    $"{(tier == 5 ? "Increase own Evade by <color=#FBBF24><b>30%</b></color> for 1 turn, then " : "")}Inflict <color=#A78BFA><b>Electro</b></color> <color=#38BDF8><b>Pierce</b></color> damage equal to <color=#FBBF24><b>{coeff / 100}%</b></color> of Attack on all enemies (cannot Crit or be Blocked; increases damage dealt by own Crit Chance).");
            });

            return new RosterSpec { Slug = "keqing", Folder = "Official_Genshin-Impact", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3309: Mona (Blue SSR · Genshin Impact)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildMona()
        {
            var id = "fighter.official.mona";
            var c = BaseChar(3309, id, "notion:3f5c743aca6c80e5b60bc744e3dd7c69", "Mona",
                "family.mona", "series.genshin-impact", "attribute.blue", "rarity.ssr", "Tanker",
                new[] { "trait.women", "trait.genshin-impact", "trait.region.mondstadt", "trait.genshin-hexerei", "trait.genshin-hydro" },
                Stats(3790, 450, 370, 7000, 20, 30, 15, 25, 150, 45, 50, rec: 115, dotDealt: 10),
                SsrGrowth(),
                "เพิ่มดาเมจปฏิกิริยาเกี่ยวกับ Hydro ทั้งหมด 12%\nเมื่อใช้สกิล 2 จะมอบบัพยั่วยุ เพิ่มความสามารถด้านพลังชีวิตตนเอง +30% 1 เทิร์น\nเมื่อใช้อันติจะเพิ่มดาเมจที่ทีมสร้าง +35% 3 เทิร์น\nเพิ่มดาเมจ Hydro +25% ตนเองจากเกจที่ตนเองมี\n[Gnosis Reaction: เมื่อจัดทีมทั้งหมดเป็น \"Genshin Impact\" (รวมถึง SUB) ดีบัพที่เป็นดอทจะเกิดปฏิกิริยาได้]",
                "Increase all <color=#38BDF8><b>Hydro</b></color>-related Elemental Reaction damage for allies by <color=#FBBF24><b>12%</b></color>.\nAfter using Skill 2, gain <color=#38BDF8><b>Taunt</b></color> and <color=#FBBF24><b>+30%</b></color> HP-Related Stats for <color=#FBBF24><b>1 turn</b></color>.\nAfter using Ultimate, increase all allies' Damage Dealt by <color=#FBBF24><b>35%</b></color> for <color=#FBBF24><b>3 turns</b></color>.\nGain <color=#FBBF24><b>+25%</b></color> Hydro Damage per own Power Gauge orb.");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "mona-hydro-reaction-up",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = false },
                Modifiers =
                {
                    new StatModifierDefinition
                    {
                        Target = ModifierTarget.ElementalReactionDamageDealt,
                        Reaction = ElementalReactionId.None,
                        Element = ElementId.Hydro,
                        Operation = ModifierOperation.PercentagePoints,
                        Amount = 1200
                    }
                }
            });
            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "mona-pg-hydro-dmg",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
                Scaling = PassiveScaling.OwnerPowerGauge,
                MaximumUnits = 5,
                Modifiers =
                {
                    new StatModifierDefinition
                    {
                        Target = ModifierTarget.ElementalDamageDealt,
                        Element = ElementId.Hydro,
                        Operation = ModifierOperation.PercentagePoints,
                        Amount = 2500
                    }
                }
            });
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "mona-s2-taunt-hp",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.AfterAction,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                CardOriginOnly = true,
                RequiredSkillSlot = 2,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "mona.s2-buff",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.Self,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.taunt",
                            DurationOverride = 1,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.taunt",
                                NameKey = "Mirror Taunt",
                                Polarity = StatusPolarity.Buff,
                                Behavior = StatusBehavior.Stat | StatusBehavior.Taunt,
                                Taunt = true,
                                DefaultDuration = 1,
                                Modifiers = { BundleMod(StatBundleKind.HpRelated, 3000) }
                            }
                        }
                    })
                }
            });
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "mona-ult-team-dmg",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.AfterAction,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                CardOriginOnly = true,
                FilterCategory = true,
                Category = CardCategory.Ultimate,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "mona.ult-team-buff",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.AllAllies,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.increase.damage-dealt",
                            DurationOverride = 3,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.increase.damage-dealt",
                                NameKey = "Damage Dealt Up",
                                Polarity = StatusPolarity.Buff,
                                Behavior = StatusBehavior.Stat,
                                DefaultDuration = 3,
                                Modifiers = { DmgDealtMod(3500) }
                            }
                        }
                    })
                }
            });

            EffectDefinition MonaS1(string eid, int coeff, int disableDur)
            {
                var eff = AttackWithSteps(eid, coeff, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterDamage, new EffectOperationDefinition
                    {
                        Id = eid + ".disable",
                        Kind = EffectKind.ApplyStatus,
                        Target = EffectTargetScope.SelectedEnemy,
                        StatusDurationOverride = disableDur,
                        StatusRecipe = new StatusRecipeDefinition
                        {
                            Id = "status.disable.card-effect",
                            NameKey = "Disable Card Effects",
                            Polarity = StatusPolarity.Debuff,
                            Behavior = StatusBehavior.Disable,
                            DisableMask = CardCategoryMask.CardEffectsExceptStanceAndRecovery,
                            DefaultDuration = disableDur,
                            Tags = new List<string> { "disable.card-effect", "status.disable" }
                        }
                    }));
                eff.DamageElement = ElementId.Hydro;
                return eff;
            }

            c.Skills.Add(MakeSkill(id, 1, CardCategory.AttackDebuff, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.AttackDebuff, MonaS1(id + ".s1.r1", 15000, 1),
                    "ทำดาเมจ Hydro 150% ห้ามใช้เอฟเฟคการ์ดทั้งหมด (ยกเว้นตั้งท่า, ฟื้นฟู) 1 เทิร์น",
                    "Inflict <color=#38BDF8><b>Hydro</b></color> damage equal to <color=#FBBF24><b>150%</b></color> of Attack and disable Card Effects (except Stance & Recovery) for <color=#FBBF24><b>1 turn</b></color>."),
                (2, CardCategory.AttackDebuff, MonaS1(id + ".s1.r2", 24000, 1),
                    "ทำดาเมจ Hydro 240% ห้ามใช้เอฟเฟคการ์ดทั้งหมด (ยกเว้นตั้งท่า, ฟื้นฟู) 1 เทิร์น",
                    "Inflict <color=#38BDF8><b>Hydro</b></color> damage equal to <color=#FBBF24><b>240%</b></color> of Attack and disable Card Effects (except Stance & Recovery) for <color=#FBBF24><b>1 turn</b></color>."),
                (3, CardCategory.AttackDebuff, MonaS1(id + ".s1.r3", 40000, 2),
                    "ทำดาเมจ Hydro 400% ห้ามใช้เอฟเฟคการ์ดทั้งหมด (ยกเว้นตั้งท่า, ฟื้นฟู) 2 เทิร์น",
                    "Inflict <color=#38BDF8><b>Hydro</b></color> damage equal to <color=#FBBF24><b>400%</b></color> of Attack and disable Card Effects (except Stance & Recovery) for <color=#FBBF24><b>2 turns</b></color>.")));

            EffectDefinition MonaS2(string eid, int coeff)
            {
                var eff = AttackWithSteps(eid, coeff, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.co-destruction");
                eff.DamageElement = ElementId.Hydro;
                return eff;
            }
            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, MonaS2(id + ".s2.r1", 20000),
                    "ทำดาเมจ Hydro 200% ซ้ำเติม", "Inflict <color=#38BDF8><b>Hydro Co-Destruction</b></color> damage equal to <color=#FBBF24><b>200%</b></color> of Attack on one enemy."),
                (2, CardCategory.Attack, MonaS2(id + ".s2.r2", 30000),
                    "ทำดาเมจ Hydro 300% ซ้ำเติม", "Inflict <color=#38BDF8><b>Hydro Co-Destruction</b></color> damage equal to <color=#FBBF24><b>300%</b></color> of Attack on one enemy."),
                (3, CardCategory.Attack, MonaS2(id + ".s2.r3", 50000),
                    "ทำดาเมจ Hydro 500% ซ้ำเติม", "Inflict <color=#38BDF8><b>Hydro Co-Destruction</b></color> damage equal to <color=#FBBF24><b>500%</b></color> of Attack on one enemy.")));

            SetUltimate(c, CardCategory.AttackDebuff, EffectTargetScope.AllEnemies, HitAnim(4, HitReaction.KnockUp), tier =>
            {
                var coeff = 20000 + tier * 3000;
                var omenBp = 5000 + tier * 700; // 50% -> 85%
                var omenDur = tier == 5 ? 2 : 1;
                var eff = AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.AllEnemies, HitAnim(4, HitReaction.KnockUp), null,
                    Step(CardEffectTiming.AfterAction, TargetStatus($"{id}.ult.omen.t{tier}", "status.debuff.omen", "Omen",
                        StatusPolarity.Debuff, EffectTargetScope.AllEnemies, omenDur,
                        DmgTakenMod(omenBp, DamageFamily.Normal),
                        DmgTakenMod(omenBp, DamageFamily.ElementalReaction))));
                eff.DamageElement = ElementId.Hydro;
                return (eff,
                    $"ทำดาเมจ Hydro หมู่ {coeff / 100}% มอบดีบัพ Omen (เพิ่มดาเมจปกติและปฏิกิริยาธาตุที่ได้รับ +{omenBp / 100}%) {omenDur} เทิร์น",
                    $"Inflict <color=#38BDF8><b>Hydro</b></color> damage equal to <color=#FBBF24><b>{coeff / 100}%</b></color> of Attack on all enemies and apply <color=#38BDF8><b>Omen</b></color> (<color=#FBBF24><b>+{omenBp / 100}%</b></color> Normal & Reaction Damage Taken) for <color=#FBBF24><b>{omenDur} turn(s)</b></color>.");
            });

            return new RosterSpec { Slug = "mona", Folder = "Official_Genshin-Impact", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }
    }
}
