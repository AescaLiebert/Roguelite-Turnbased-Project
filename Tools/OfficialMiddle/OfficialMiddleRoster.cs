using System;
using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace GenerateOfficialMiddle
{
    public sealed class RosterSpec
    {
        public string Slug;
        public string Folder;
        public int PassiveSourceType; // 1 = On-Field, 2 = Off-Field (Both Position / LivingRoster), 3 = SUB PvP-Only
        public int PassiveRestriction; // 1 = All, 6 = PvP
        public CharacterDefinition Character;
    }

    public static class OfficialMiddleRoster
    {
        private const string NotionProvenance = "Notion:7DS-Clone-Database";

        public static List<RosterSpec> BuildAll() => new()
        {
            BuildMaylee01(),
            BuildOgKazuya(),
            BuildHoodieJin(),
            BuildOrochiYashiro97(),
            BuildOrochiShermie97(),
            BuildOrochiChris97(),
            BuildVannessa02(),
            BuildRamon00(),
            BuildAwakenedLeona97(),
            BuildOrochiIori97(),
            BuildAngel01(),
            BuildKula01(),
            BuildFoxy01(),
            BuildQiqi(),
            BuildBeidou()
        };

        // ──────────────────────────────────────────────────────────────
        // 3201: Maylee 2001 (Blue SSR · KOF '01)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildMaylee01()
        {
            var id = "fighter.official.maylee01";
            var c = BaseChar(3201, id, "notion:2a1104a3188c429996155fc6e3720f5c", "Maylee 2001",
                "family.maylee", "series.kof2001", "attribute.blue", "rarity.ssr", "",
                new[] { "trait.women", "trait.kof", "trait.women-fighter-team", "trait.korea" },
                Stats(3760, 470, 345, 6400, 30, 20, 15, 30, 145, 35, 35, 110, 10, 20, 10),
                SsrGrowth(),
                "เพิ่มเบสิกเเสตทให้ทีม \"เกาหลี\" 25%",
                "Increase <color=#60A5FA><b>Korea allies</b></color>' Basic Stats by <color=#FBBF24><b>25%</b></color> (works On-Field and in SUB).",
                "[Holy Relic : หากจัดทีม “เกาหลี” ทั้งหมด(ร่วมถึงช่องSUB) เมื่อเริ่มเทิร์นจะฟื้นฟู HP 10% เมื่อจบเทิร์นจะมีโอกาศ 30%(75%LV.MAX) สุ่มมอบบัพเพิ่มอัตราป้องกันคริ +40% 1 เทิร์น]",
                passiveSourceType: "Off-Field");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "korea-basic-stats",
                Gate = Gate(PassivePresence.LivingRoster),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = false, TraitId = "trait.korea" },
                Modifiers = { BundleMod(StatBundleKind.BasicStats, 2500) }
            });

            c.Skills.Add(MakeSkill(id, 1, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s1.r1", 18000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s1.def", "status.reduce.damage-taken", "Reduce Damage Taken",
                        StatusPolarity.Buff, 2, DmgTakenMod(-3000)))),
                    "ทำดาเมจ 180% ลดดาเมจที่ตนเองรับลง 30% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>180%</b></color> of Attack on one enemy, then decrease own Damage Taken by <color=#FBBF24><b>30%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s1.r2", 27000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s1.def", "status.reduce.damage-taken", "Reduce Damage Taken",
                        StatusPolarity.Buff, 2, DmgTakenMod(-4500)))),
                    "ทำดาเมจ 270% ลดดาเมจที่ตนเองรับลง 45% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>270%</b></color> of Attack on one enemy, then decrease own Damage Taken by <color=#FBBF24><b>45%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s1.r3", 45000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s1.def", "status.reduce.damage-taken", "Reduce Damage Taken",
                        StatusPolarity.Buff, 2, DmgTakenMod(-6000)))),
                    "ทำดาเมจ 450% ลดดาเมจที่ตนเองรับลง 60% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>450%</b></color> of Attack on one enemy, then decrease own Damage Taken by <color=#FBBF24><b>60%</b></color> for <color=#FBBF24><b>2 turns</b></color>.")));

            c.Skills.Add(MakeSkill(id, 2, CardCategory.AttackDebuff, EffectTargetScope.AllEnemies, HitAnim(3),
                (1, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r1", 10000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s2.shock", "status.debuff.shock", EffectTargetScope.AllEnemies, 2))),
                    "ทำดาเมจหมู่ 100% ติดไฟช๊อต 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>100%</b></color> of Attack on all enemies and apply <color=#38BDF8><b>Shock</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r2", 14000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s2.shock", "status.debuff.shock", EffectTargetScope.AllEnemies, 2))),
                    "ทำดาเมจหมู่ 140% ติดไฟช๊อต 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>140%</b></color> of Attack on all enemies and apply <color=#38BDF8><b>Shock</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r3", 21000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s2.shock", "status.debuff.shock", EffectTargetScope.AllEnemies, 3))),
                    "ทำดาเมจหมู่ 210% ติดไฟช๊อต 3 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>210%</b></color> of Attack on all enemies and apply <color=#38BDF8><b>Shock</b></color> for <color=#FBBF24><b>3 turns</b></color>.")));

            SetUltimate(c, CardCategory.AttackDebuff, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockUp), tier =>
            {
                var coeff = 45000 + tier * 5000;
                var pct = coeff / 100;
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockUp), null,
                        Step(CardEffectTiming.BeforeAction, new EffectOperationDefinition { Id = id + ".ult.cleanse", Kind = EffectKind.Cleanse, Target = EffectTargetScope.Self }),
                        Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".ult.disable-pg", "status.debuff.disable-gauge-gain", EffectTargetScope.AllEnemies, 2))),
                    $"ล้างดีบัพตนเอง ทำดาเมจหมู่ {pct}% ศัตรูไม่สามารถเพิ่มเกจได้ 2 เทิร์น",
                    $"Remove debuffs from self, inflict damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on all enemies, and disable enemy Power Gauge gain for <color=#FBBF24><b>2 turns</b></color>.");
            });

            return new RosterSpec { Slug = "maylee01", Folder = "Official_KOF", PassiveSourceType = 2, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3202: OG Kazuya Mishima (Blue SSR · Tekken 7)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildOgKazuya()
        {
            var id = "fighter.official.og-kazuya-mishima";
            var c = BaseChar(3202, id, "notion:8f459c79814d4b1caed1f7b5f04d1ec1", "OG Kazuya Mishima",
                "family.kazuya-mishima", "series.tekken7", "attribute.blue", "rarity.ssr", "",
                new[] { "trait.male", "trait.tekken" },
                Stats(3450, 500, 210, 5700, 10, 30, 20, 0, 120, 0, 55, 130, 0, 0, 20),
                SsrGrowth(),
                "เมื่อโจมตีศัตรูด้วยการ์ดจะทำให้ติดสถานะไฟช๊อต 2 เทิร์น (ซ้อนทับได้)\n[Rage Art : เมื่อ HP ต่ำกว่า 40% เพิ่มพลังโจมตี 30%]",
                "When attacking enemies with a card, apply stackable <color=#38BDF8><b>Shock</b></color> for <color=#FBBF24><b>2 turns</b></color>.\n[Rage Art: When HP is below <color=#FBBF24><b>40%</b></color>, increase own Attack by <color=#FBBF24><b>30%</b></color>.]",
                "[Holy Relic : เมื่อใช้การ์ดจะเพิ่มอัตราเจาะเกราะ 8%(สูงสุด 40%)]");

            c.Passive.Auras.Add(RageArtAura("rage-art"));
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "attack-apply-shock",
                ExecutionVersion = 1,
                Gate = Gate(PassivePresence.LivingActive),
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.FinalHit,
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                LimitScope = PassiveLimitScope.RootActionTarget,
                MaximumActivations = 1,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "apply-shock",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.TriggerTarget,
                        Status = new StatusApplicationRecipe { StatusRecipeId = "status.debuff.shock", DurationOverride = 2, StackCount = 1, ProcChanceBp = 10000 }
                    })
                }
            });

            c.Skills.Add(MakeSkill(id, 1, CardCategory.AttackDebuff, EffectTargetScope.AllEnemies, HitAnim(3),
                (1, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r1", 11000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, TargetStatus(id + ".s1.cdef", "status.og-kazuya.crit-def-down", "Crit Defense Down",
                        StatusPolarity.Debuff, EffectTargetScope.AllEnemies, 2, StatMod(StatId.CritDefense, ModifierOperation.PercentagePoints, -2000)))),
                    "ทำดาเมจหมู่ 110% ลดอัตราป้องกันคริ 20% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>110%</b></color> of Attack on all enemies and decrease Crit Defense by <color=#FBBF24><b>20%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r2", 16500, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, TargetStatus(id + ".s1.cdef", "status.og-kazuya.crit-def-down", "Crit Defense Down",
                        StatusPolarity.Debuff, EffectTargetScope.AllEnemies, 2, StatMod(StatId.CritDefense, ModifierOperation.PercentagePoints, -3000)))),
                    "ทำดาเมจหมู่ 165% ลดอัตราป้องกันคริ 30% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>165%</b></color> of Attack on all enemies and decrease Crit Defense by <color=#FBBF24><b>30%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r3", 27000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, TargetStatus(id + ".s1.cdef", "status.og-kazuya.crit-def-down", "Crit Defense Down",
                        StatusPolarity.Debuff, EffectTargetScope.AllEnemies, 2, StatMod(StatId.CritDefense, ModifierOperation.PercentagePoints, -4000)))),
                    "ทำดาเมจหมู่ 270% ลดอัตราป้องกันคริ 40% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>270%</b></color> of Attack on all enemies and decrease Crit Defense by <color=#FBBF24><b>40%</b></color> for <color=#FBBF24><b>2 turns</b></color>.")));

            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s2.r1", 18000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s2.atk", "status.increase.attack", "ATK UP",
                        StatusPolarity.Buff, 2, StatMod(StatId.Attack, ModifierOperation.PercentOfBase, 2000)))),
                    "ทำดาเมจ 180% เพิ่มพลังโจมตีตนเอง 20% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>180%</b></color> of Attack on one enemy, then increase own Attack by <color=#FBBF24><b>20%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s2.r2", 27000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s2.atk", "status.increase.attack", "ATK UP",
                        StatusPolarity.Buff, 2, StatMod(StatId.Attack, ModifierOperation.PercentOfBase, 3500)))),
                    "ทำดาเมจ 270% เพิ่มพลังโจมตีตนเอง 35% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>270%</b></color> of Attack on one enemy, then increase own Attack by <color=#FBBF24><b>35%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s2.r3", 45000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s2.atk", "status.increase.attack", "ATK UP",
                        StatusPolarity.Buff, 2, StatMod(StatId.Attack, ModifierOperation.PercentOfBase, 5000)))),
                    "ทำดาเมจ 450% เพิ่มพลังโจมตีตนเอง 50% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>450%</b></color> of Attack on one enemy, then increase own Attack by <color=#FBBF24><b>50%</b></color> for <color=#FBBF24><b>2 turns</b></color>.")));

            SetUltimate(c, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(6, HitReaction.KnockUp), tier =>
            {
                var coeff = 45000 + tier * 5000;
                var hpCoeff = 1200 + tier * 200;
                var pct = coeff / 100;
                var hpPct = hpCoeff / 100;
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.SelectedEnemy, HitAnim(6, HitReaction.KnockUp), null,
                        Step(CardEffectTiming.AfterDamage, new EffectOperationDefinition
                        {
                            Id = $"{id}.ult.hp-add.t{tier}",
                            Kind = EffectKind.Damage,
                            Target = EffectTargetScope.SelectedEnemy,
                            Family = DamageFamily.Additional,
                            DamageRecipe = new DamageEffectRecipe
                            {
                                Family = DamageFamily.Additional,
                                StatSource = DamageStatSource.Target,
                                Scaling = StatScaling.MaxHealth,
                                CoefficientBp = hpCoeff,
                                CannotCrit = true,
                                CannotBlock = true
                            }
                        })),
                    $"ทำดาเมจ {pct}% สร้างดาเมจเพิ่มเติม {hpPct}% ของ Max HP ศัตรู",
                    $"Inflict damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on one enemy and deal Additional Damage equal to <color=#FBBF24><b>{hpPct}%</b></color> of the target's Max HP.");
            });

            return new RosterSpec { Slug = "og-kazuya-mishima", Folder = "Official_Tekken", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3203: Hoodie Jin Kazama (Blue SSR · Tekken 7)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildHoodieJin()
        {
            var id = "fighter.official.hoodie-jin-kazama";
            var c = BaseChar(3203, id, "notion:ab736543110d402781e4a19b7aab71e2", "Hoodie Jin Kazama",
                "family.jin", "series.tekken7", "attribute.blue", "rarity.ssr", "",
                new[] { "trait.male", "trait.tekken" },
                Stats(3780, 460, 370, 7000, 30, 40, 0, 15, 150, 30, 20, 115, 25, 30, 9),
                SsrGrowth(),
                "เพิ่มพลังโจมตีตนเอง 50% จากพลังป้องกัน หากศัตรูไม่ติดดีบัพดาเมจที่ทำได้จะเเรงขึ้น 20% เมื่อพันธมิตรทีม Tekken โจมตีเป้าหมายเดี่ยวจะลดพลังโจมตีเป้าหมายลง -7% 3 เทิร์น (ซ้อนทับได้) เมื่อตนเองสร้างดาเมจจะมีโอกาศ 40% ลดเกจศัตรู 1 จุด\n[Rage Art : เมื่อ HP ต่ำกว่า 40% เพิ่มพลังโจมตี 30%]",
                "Increase own Attack by <color=#FBBF24><b>50%</b></color> of Defense. Deal <color=#FBBF24><b>+20%</b></color> damage to enemies without debuffs. When a <color=#60A5FA><b>Tekken</b></color> ally uses a single-target attack, decrease target's Attack by <color=#FBBF24><b>7%</b></color> for <color=#FBBF24><b>3 turns</b></color> (stackable). Own hits have a <color=#FBBF24><b>40%</b></color> chance to deplete 1 Power Gauge.\n[Rage Art: When HP is below <color=#FBBF24><b>40%</b></color>, increase own Attack by <color=#FBBF24><b>30%</b></color>.]",
                "[Holy Relic : เพิ่มพลังป้องกันจากพลังโจมตี 50%]");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "def-to-atk",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
                Scaling = PassiveScaling.OwnerStat,
                SourceStat = StatId.Defense,
                Modifiers = { StatMod(StatId.Attack, ModifierOperation.Flat, 5000) }
            });
            c.Passive.Auras.Add(RageArtAura("rage-art"));

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "bonus-vs-clean-enemy",
                ExecutionVersion = 1,
                Gate = Gate(PassivePresence.LivingActive),
                Trigger = PassiveEventKind.BeforeDamage,
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.TargetHasDebuff, Threshold = 1, Negate = true } },
                Commands = { new PassiveCommandDefinition { Kind = PassiveCommandKind.IncreaseCurrentDamageDealtPercent, Amount = 2000 } }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "tekken-st-atk-down",
                ExecutionVersion = 1,
                Gate = Gate(PassivePresence.LivingActive),
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.FinalHit,
                ActorRelation = PassiveRelation.Allies,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                SingleTargetCardOnly = true,
                LimitScope = PassiveLimitScope.RootActionTarget,
                MaximumActivations = 1,
                Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.TargetTraitIs, Subject = ConditionSubject.Actor, StringValue = "trait.tekken" } },
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "apply-atk-down",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.TriggerTarget,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.decrease.atk",
                            DurationOverride = 3,
                            StackCount = 1,
                            ProcChanceBp = 10000,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.decrease.atk",
                                NameKey = "Decrease ATK",
                                Polarity = StatusPolarity.Debuff,
                                Behavior = StatusBehavior.Stat,
                                Stacking = StatusStackingPolicy.AddStacks,
                                Identity = StatusIdentityScope.RecipeAndSource,
                                MaxStacks = 10,
                                DefaultDuration = 3,
                                Modifiers = { StatMod(StatId.Attack, ModifierOperation.PercentOfBase, -700) }
                            }
                        }
                    })
                }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "hit-gauge-drain",
                ExecutionVersion = 1,
                Gate = Gate(PassivePresence.LivingActive),
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.FinalHit,
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                LimitScope = PassiveLimitScope.RootActionTarget,
                MaximumActivations = 1,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "drain-gauge",
                        Kind = CardEffectOperationKind.ChangePowerGauge,
                        Target = EffectTargetScope.TriggerTarget,
                        Magnitude = -1,
                        ProcChanceBp = 4000
                    })
                }
            });

            c.Skills.Add(MakeSkill(id, 1, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s1.r1", 20000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.charge"),
                    "ทำดาเมจ 200% ปะทะ",
                    "Inflict <color=#38BDF8><b>Charge</b></color> damage equal to <color=#FBBF24><b>200%</b></color> of Attack on one enemy."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s1.r2", 30000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.charge"),
                    "ทำดาเมจ 300% ปะทะ",
                    "Inflict <color=#38BDF8><b>Charge</b></color> damage equal to <color=#FBBF24><b>300%</b></color> of Attack on one enemy."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s1.r3", 50000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.charge"),
                    "ทำดาเมจ 500% ปะทะ",
                    "Inflict <color=#38BDF8><b>Charge</b></color> damage equal to <color=#FBBF24><b>500%</b></color> of Attack on one enemy.")));

            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s2.r1", 18000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s2.buff", "status.hoodie-jin.def-to-atk", "DEF to ATK",
                        StatusPolarity.Buff, 2, DefToAtkMod(2500)))),
                    "ทำดาเมจ 180% เพิ่มพลังโจมตีเท่ากับ 25% ของพลังป้องกันตนเอง 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>180%</b></color> of Attack on one enemy, then add <color=#FBBF24><b>25%</b></color> of own Defense to Attack for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s2.r2", 27000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s2.buff", "status.hoodie-jin.def-to-atk", "DEF to ATK",
                        StatusPolarity.Buff, 2, DefToAtkMod(3500)))),
                    "ทำดาเมจ 270% เพิ่มพลังโจมตีเท่ากับ 35% ของพลังป้องกันตนเอง 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>270%</b></color> of Attack on one enemy, then add <color=#FBBF24><b>35%</b></color> of own Defense to Attack for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s2.r3", 45000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s2.buff", "status.hoodie-jin.def-to-atk", "DEF to ATK",
                        StatusPolarity.Buff, 2, DefToAtkMod(5000)))),
                    "ทำดาเมจ 450% เพิ่มพลังโจมตีเท่ากับ 50% ของพลังป้องกันตนเอง 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>450%</b></color> of Attack on one enemy, then add <color=#FBBF24><b>50%</b></color> of own Defense to Attack for <color=#FBBF24><b>2 turns</b></color>.")));

            SetUltimate(c, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(5, HitReaction.KnockUp), tier =>
            {
                var coeff = 55000 + tier * 5000;
                var pct = coeff / 100;
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.SelectedEnemy, HitAnim(5, HitReaction.KnockUp), "attack.breakthrough"),
                    $"ทำดาเมจ {pct}% ทะลุทะลวง",
                    $"Inflict <color=#38BDF8><b>Breakthrough</b></color> damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on one enemy.");
            });

            return new RosterSpec { Slug = "hoodie-jin-kazama", Folder = "Official_Tekken", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3204: Orochi Yashiro97 (Blue SSR · KOF '97)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildOrochiYashiro97()
        {
            var id = "fighter.official.orochi-yashiro97";
            var shieldId = "status.orochi-yashiro97.opening-shield";
            var c = BaseChar(3204, id, "notion:fe545fcdc0dc40ed97622b63b4f3a3d5", "Orochi Yashiro97",
                "family.orochi-yashiro", "series.kof97", "attribute.blue", "rarity.ssr", "",
                new[] { "trait.male", "trait.kof", "trait.orochi-blood", "trait.csy-band", "trait.rival-team" },
                Stats(3880, 440, 435, 7400, 20, 45, 20, 20, 130, 55, 55, 110, 25, 35, 5),
                SsrGrowth(),
                "เมื่อเริ่มเกมจะยั่วยุศัตรูเเละสร้างโล่เท่ากับ 300% ของพลังป้องกันตนเอง เมื่อโล่เเตกจะลดดาเมจที่ได้รับ 40% 6 เทิร์น",
                "At battle start, Taunt enemies and gain a Shield equal to <color=#FBBF24><b>300%</b></color> of Defense (Taunt ends if the Shield breaks). When the Shield breaks, decrease own Damage Taken by <color=#FBBF24><b>40%</b></color> for <color=#FBBF24><b>6 turns</b></color>.",
                "[Holy Relic : เพิ่มพลังชีวิต +50% ลดดาเมจที่ตนเองสร้าง -40%]");

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "opening-taunt-shield",
                ExecutionVersion = 1,
                Gate = Gate(PassivePresence.LivingActive),
                Trigger = PassiveEventKind.BattleStarted,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "apply-opening-shield",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.Self,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = shieldId,
                            ProcChanceBp = 10000,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = shieldId,
                                NameKey = "Earth Barrier",
                                Polarity = StatusPolarity.Buff,
                                Behavior = StatusBehavior.Barrier | StatusBehavior.Taunt,
                                DurationClock = StatusDurationClock.Permanent,
                                DefaultDuration = 0,
                                Stacking = StatusStackingPolicy.ReplaceAlways,
                                BarrierSourceStat = BarrierSourceStat.Defense,
                                BarrierCoefficientBp = 30000,
                                Taunt = true
                            }
                        }
                    })
                }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "shield-broken-dr",
                ExecutionVersion = 1,
                Gate = Gate(PassivePresence.LivingActive),
                Trigger = PassiveEventKind.StatusRemoved,
                TargetRelation = PassiveRelation.Self,
                AllowReactionOrigin = true,
                EventStatusRecipeId = shieldId,
                FilterRemovalReason = true,
                RemovalReason = StatusRemovalReason.Broken,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "apply-dr",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.StatusOwner,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.reduce.damage-taken",
                            DurationOverride = 6,
                            ProcChanceBp = 10000,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.reduce.damage-taken",
                                NameKey = "Reduce Damage Taken",
                                Polarity = StatusPolarity.Buff,
                                Behavior = StatusBehavior.Stat,
                                DefaultDuration = 6,
                                Modifiers = { DmgTakenMod(-4000) }
                            }
                        }
                    })
                }
            });

            c.Skills.Add(MakeStanceBreakStunSkill(id, 1));

            c.Skills.Add(MakeSkill(id, 2, CardCategory.Stance, EffectTargetScope.Self, null,
                (1, CardCategory.Stance, StanceEffect(id + ".s2.r1", "status.stance.taunt", "Taunt", 2, true, BundleMod(StatBundleKind.DefenseRelated, 6000)),
                    "ตั้งท่า ยั่วยุศัตรู เพิ่มความสามารถด้านการป้องกัน 60% 2 เทิร์น",
                    "Assume a Stance that Taunts enemies and increases Defense-related stats by <color=#FBBF24><b>60%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.Stance, StanceEffect(id + ".s2.r2", "status.stance.taunt", "Taunt", 2, true, BundleMod(StatBundleKind.DefenseRelated, 9000)),
                    "ตั้งท่า ยั่วยุศัตรู เพิ่มความสามารถด้านการป้องกัน 90% 2 เทิร์น",
                    "Assume a Stance that Taunts enemies and increases Defense-related stats by <color=#FBBF24><b>90%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.Stance, StanceEffect(id + ".s2.r3", "status.stance.taunt", "Taunt", 2, true, BundleMod(StatBundleKind.DefenseRelated, 12000)),
                    "ตั้งท่า ยั่วยุศัตรู เพิ่มความสามารถด้านการป้องกัน 120% 2 เทิร์น",
                    "Assume a Stance that Taunts enemies and increases Defense-related stats by <color=#FBBF24><b>120%</b></color> for <color=#FBBF24><b>2 turns</b></color>.")));

            SetUltimate(c, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(4, HitReaction.KnockBack), tier =>
            {
                var coeff = 60000 + tier * 6000;
                var pct = coeff / 100;
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.SelectedEnemy, HitAnim(4, HitReaction.KnockBack), "attack.charge"),
                    $"ทำดาเมจ {pct}% ปะทะ",
                    $"Inflict <color=#38BDF8><b>Charge</b></color> damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on one enemy.");
            });

            return new RosterSpec { Slug = "orochi-yashiro97", Folder = "Official_KOF", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3205: Orochi Shermie97 (Green SSR · KOF '97)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildOrochiShermie97()
        {
            var id = "fighter.official.orochi-shermie97";
            var c = BaseChar(3205, id, "notion:f96122c067714ffd80fb37cdccf01076", "Orochi Shermie97",
                "family.orochi-shermie", "series.kof97", "attribute.green", "rarity.ssr", "",
                new[] { "trait.women", "trait.kof", "trait.orochi-blood", "trait.csy-band", "trait.rival-team" },
                Stats(3820, 480, 345, 6400, 45, 25, 15, 25, 135, 55, 45, 115, 0, 0, 10),
                SsrGrowth(),
                "ทุกๆสถานะไฟช๊อตในสนาม จะลดพลังโจมตีนักสู้เพศชายฝั่งตรงข้ามลง 10% (สูงสุด 40%) [เฉพาะ PVP]",
                "[PvP] For each <color=#38BDF8><b>Shock</b></color> stack on the battlefield, decrease enemy <color=#60A5FA><b>Male</b></color> fighters' Attack by <color=#FBBF24><b>10%</b></color> (max <color=#FBBF24><b>40%</b></color>). Works On-Field and in SUB.",
                "[Holy Relic : เมื่อตนเองโจมตีศัตรูจะมีโอกาศ 35% อัมพาตศัตรู 1 เทิร์น, เพิ่มพลังโจมตี 20%—เพิ่มพลังชีวิต 20%—เพิ่มพลังป้องกัน 20%—ลดพลังป้องกัน 20%—ลดพลังโจมตี 20%—ลดดาเมจคริติคอล 40%—ลดอัตราบล๊อก 30% 2 เทิร์น]",
                passiveSourceType: "SUB, PVP-Only", passiveRestriction: "PVP");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "shock-stacks-male-atk-down",
                Gate = Gate(PassivePresence.LivingRoster, BattleModeMask.PvP),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Enemies, IncludeOwner = false, IncludeReserve = false, TraitId = "trait.male" },
                Scaling = PassiveScaling.FieldStatusStacks,
                ScalingKey = CombatTags.Shock,
                ScalingRelation = PassiveRelation.Any,
                MaximumUnits = 4,
                Modifiers = { StatMod(StatId.Attack, ModifierOperation.PercentOfBase, -1000) }
            });

            c.Skills.Add(MakeSkill(id, 1, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s1.r1", 18000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, GaugeOp(id + ".s1.drain", EffectTargetScope.SelectedEnemy, -1))),
                    "ทำดาเมจ 180% ลดเกจศัตรู 1 จุด",
                    "Inflict damage equal to <color=#FBBF24><b>180%</b></color> of Attack on one enemy and deplete <color=#FBBF24><b>1</b></color> Power Gauge."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s1.r2", 27000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, GaugeOp(id + ".s1.drain", EffectTargetScope.SelectedEnemy, -2))),
                    "ทำดาเมจ 270% ลดเกจศัตรู 2 จุด",
                    "Inflict damage equal to <color=#FBBF24><b>270%</b></color> of Attack on one enemy and deplete <color=#FBBF24><b>2</b></color> Power Gauge."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s1.r3", 45000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, GaugeOp(id + ".s1.drain", EffectTargetScope.SelectedEnemy, -3))),
                    "ทำดาเมจ 450% ลดเกจศัตรู 3 จุด",
                    "Inflict damage equal to <color=#FBBF24><b>450%</b></color> of Attack on one enemy and deplete <color=#FBBF24><b>3</b></color> Power Gauge.")));

            c.Skills.Add(MakeSkill(id, 2, CardCategory.AttackDebuff, EffectTargetScope.AllEnemies, HitAnim(3),
                (1, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r1", 10000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s2.shock", "status.debuff.shock", EffectTargetScope.AllEnemies, 2))),
                    "ทำดาเมจหมู่ 100% ติดไฟช๊อต 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>100%</b></color> of Attack on all enemies and apply <color=#38BDF8><b>Shock</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r2", 14000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s2.shock", "status.debuff.shock", EffectTargetScope.AllEnemies, 2))),
                    "ทำดาเมจหมู่ 140% ติดไฟช๊อต 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>140%</b></color> of Attack on all enemies and apply <color=#38BDF8><b>Shock</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r3", 21000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s2.shock", "status.debuff.shock", EffectTargetScope.AllEnemies, 3))),
                    "ทำดาเมจหมู่ 210% ติดไฟช๊อต 3 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>210%</b></color> of Attack on all enemies and apply <color=#38BDF8><b>Shock</b></color> for <color=#FBBF24><b>3 turns</b></color>.")));

            SetUltimate(c, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(5, HitReaction.KnockUp), tier =>
            {
                var coeff = 39000 + tier * 4000;
                var pct = coeff / 100;
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.SelectedEnemy, HitAnim(5, HitReaction.KnockUp), "attack.weakpoint"),
                    $"ทำดาเมจ {pct}% จุดอ่อน",
                    $"Inflict <color=#38BDF8><b>Weakpoint</b></color> damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on one enemy.");
            });

            return new RosterSpec { Slug = "orochi-shermie97", Folder = "Official_KOF", PassiveSourceType = 3, PassiveRestriction = 6, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3206: Orochi Chris97 (Yellow SSR · KOF '97)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildOrochiChris97()
        {
            var id = "fighter.official.orochi-chris97";
            var c = BaseChar(3206, id, "notion:a8d78695b606481eacce8b3bfdb94d0f", "Orochi Chris97",
                "family.orochi-chris", "series.kof97", "attribute.yellow", "rarity.ssr", "",
                new[] { "trait.male", "trait.kof", "trait.orochi-blood", "trait.csy-band", "trait.fire-elements", "trait.rival-team" },
                Stats(3860, 545, 270, 5900, 40, 15, 20, 45, 165, 30, 30, 105, 0, 0, 15),
                SsrGrowth(),
                "ทุกการใช้การ์ดจะเพิ่มอัตราคริ 7%(สูงสุด35%) เเละเพิ่มดาเมจคริติคอล 15%(สูงสุด 75%) หากโจมตีติดคริจะติดไฟโลกันตร์ 1 ชิ้น 2 เทิร์น",
                "Each card used increases own Crit Chance by <color=#FBBF24><b>7%</b></color> (max <color=#FBBF24><b>35%</b></color>) and Crit Damage by <color=#FBBF24><b>15%</b></color> (max <color=#FBBF24><b>75%</b></color>). Critical hits apply 1 stack of <color=#38BDF8><b>Evil Flame</b></color> for <color=#FBBF24><b>2 turns</b></color>.",
                "[Holy Relic : เพิ่มอัตราคริติคอลทีม 12%(36%LV.MAX)(ใช้ได้เเม้อยู่ในตำเเหน่งช่องSUB)]");

            c.ReviewNotes.Add("Counter cap set to 5 stacks (+7% Crit Chance / +15% Crit Damage per stack -> exact +35% / +75% maximum).");

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "card-used-crit-stack",
                ExecutionVersion = 1,
                Gate = Gate(PassivePresence.LivingActive),
                Trigger = PassiveEventKind.AfterAction,
                ActorRelation = PassiveRelation.Self,
                CardOriginOnly = true,
                Commands = { new PassiveCommandDefinition { Kind = PassiveCommandKind.IncrementCounter, CounterKey = "orochi_chris97_cards", CounterCap = 5, Amount = 1 } }
            });
            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "crit-stack-aura",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
                Scaling = PassiveScaling.OwnerCounter,
                ScalingKey = "orochi_chris97_cards",
                MaximumUnits = 5,
                Modifiers =
                {
                    StatMod(StatId.CritChance, ModifierOperation.PercentagePoints, 700),
                    StatMod(StatId.CritDamage, ModifierOperation.PercentagePoints, 1500)
                }
            });
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "crit-apply-ignite",
                ExecutionVersion = 1,
                Gate = Gate(PassivePresence.LivingActive),
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.FinalHit,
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
                        Id = "apply-ignite",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.TriggerTarget,
                        Status = new StatusApplicationRecipe { StatusRecipeId = "status.debuff.evil-flame", DurationOverride = 2, StackCount = 1, ProcChanceBp = 10000 }
                    })
                }
            });

            c.Skills.Add(MakeSkill(id, 1, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s1.r1", 16000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.spike"),
                    "ทำดาเมจ 160% ทะลวง",
                    "Inflict <color=#38BDF8><b>Spike</b></color> damage equal to <color=#FBBF24><b>160%</b></color> of Attack on one enemy."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s1.r2", 24000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.spike"),
                    "ทำดาเมจ 240% ทะลวง",
                    "Inflict <color=#38BDF8><b>Spike</b></color> damage equal to <color=#FBBF24><b>240%</b></color> of Attack on one enemy."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s1.r3", 40000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.spike"),
                    "ทำดาเมจ 400% ทะลวง",
                    "Inflict <color=#38BDF8><b>Spike</b></color> damage equal to <color=#FBBF24><b>400%</b></color> of Attack on one enemy.")));

            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s2.r1", 15000, EffectTargetScope.SelectedEnemy, HitAnim(3), null),
                    "ทำดาเมจ 150%",
                    "Inflict damage equal to <color=#FBBF24><b>150%</b></color> of Attack on one enemy."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s2.r2", 22000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, RemoveCardOp(id + ".s2.rem", 1, true))),
                    "ทำดาเมจ 220% ลบการ์ดสกิลศัตรู 1 ใบ และลดเกจตามจำนวนการ์ดที่ลบ",
                    "Inflict damage equal to <color=#FBBF24><b>220%</b></color> of Attack on one enemy, remove <color=#FBBF24><b>1</b></color> enemy skill card, and deplete Power Gauge per card removed."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s2.r3", 36000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, RemoveCardOp(id + ".s2.rem", 2, true))),
                    "ทำดาเมจ 360% ลบการ์ดสกิลศัตรู 2 ใบ และลดเกจตามจำนวนการ์ดที่ลบ",
                    "Inflict damage equal to <color=#FBBF24><b>360%</b></color> of Attack on one enemy, remove <color=#FBBF24><b>2</b></color> enemy skill cards, and deplete Power Gauge per card removed.")));

            SetUltimate(c, CardCategory.AttackDebuff, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockUp), tier =>
            {
                var coeff = 28000 + tier * 3000;
                var stacks = 2 + tier;
                var pct = coeff / 100;
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockUp), null,
                        Step(CardEffectTiming.Damaging, new EffectOperationDefinition { Id = id + ".ult.cancel-stance", Kind = EffectKind.RemoveStance, Target = EffectTargetScope.AllEnemies }),
                        Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".ult.ignite", "status.debuff.ignite", EffectTargetScope.AllEnemies, 2, stacks))),
                    $"ถอนตั้งท่า ทำดาเมจหมู่ {pct}% ติดไฟโลกันตร์ {stacks} ชิ้น 2 เทิร์น",
                    $"Cancel Stances, inflict damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on all enemies, and apply <color=#FBBF24><b>{stacks}</b></color> stacks of <color=#38BDF8><b>Ignite</b></color> for <color=#FBBF24><b>2 turns</b></color>.");
            });

            return new RosterSpec { Slug = "orochi-chris97", Folder = "Official_KOF", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3207: Vannessa 2002 (Blue SSR · KOF '02)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildVannessa02()
        {
            var id = "fighter.official.vannessa02";
            var markId = "status.debuff.agent-crimson";
            var c = BaseChar(3207, id, "notion:7e3900ceb17c4c4e8d9a0f049dcea2b2", "Vannessa 2002",
                "family.vannessa", "series.kof2002", "attribute.blue", "rarity.ssr", "",
                new[] { "trait.women", "trait.kof", "trait.secret-agent", "trait.nests" },
                Stats(3810, 540, 260, 5800, 55, 15, 10, 35, 175, 25, 20, 105, 0, 0, 15, evade: 5),
                SsrGrowth(),
                "เมื่อเริ่มเทิร์นจะสุ่มติดสถานะ Agent Crimson ให้ศัตรู 1 ตัว 1 เทิร์น หากตนเองโจมตีเป้าหมายที่ติด Agent Crimson การโจมตีจะติดคริ 100%",
                "At the start of your turn, randomly apply <color=#38BDF8><b>Agent Crimson</b></color> to 1 enemy for <color=#FBBF24><b>1 turn</b></color>. Own attacks against an enemy with Agent Crimson are guaranteed Critical Hits.",
                "[Holy Relic : เมื่อตนเองใช้การ์ดสำเร็จ การโจมตีของพวกพ้องทีมเนสหรือทีม Secret Agent จะติดคริ 100%]");

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "turn-start-agent-crimson",
                ExecutionVersion = 1,
                Gate = Gate(PassivePresence.LivingActive),
                Trigger = PassiveEventKind.TeamTurnStarted,
                OwnTeamTurnOnly = true,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "apply-agent-crimson",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.AllEnemies,
                        TargetQuery = new TargetQueryDefinition
                        {
                            BaseScope = EffectTargetScope.AllEnemies,
                            Anchor = TargetQueryAnchor.Owner,
                            SampleCount = 1,
                            Limit = 1
                        },
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = markId,
                            DurationOverride = 1,
                            ProcChanceBp = 10000,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = markId,
                                NameKey = "Agent Crimson",
                                Polarity = StatusPolarity.Debuff,
                                Behavior = StatusBehavior.Stat,
                                Stacking = StatusStackingPolicy.RefreshDuration,
                                DefaultDuration = 1,
                                Tags = { "status.agent-crimson" }
                            }
                        }
                    })
                }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "agent-crimson-guarantee-crit",
                ExecutionVersion = 1,
                Gate = Gate(PassivePresence.LivingActive),
                Trigger = PassiveEventKind.BeforeDamage,
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.TargetHasRecipe, RecipeId = markId, Threshold = 1 } },
                Commands = { new PassiveCommandDefinition { Kind = PassiveCommandKind.GuaranteeCurrentCritical, Amount = 1 } }
            });

            c.Skills.Add(MakeSkill(id, 1, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(4),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s1.r1", 16000, EffectTargetScope.SelectedEnemy, HitAnim(4), "attack.spike"),
                    "ทำดาเมจ 160% ทะลวง",
                    "Inflict <color=#38BDF8><b>Spike</b></color> damage equal to <color=#FBBF24><b>160%</b></color> of Attack on one enemy."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s1.r2", 24000, EffectTargetScope.SelectedEnemy, HitAnim(4), "attack.spike"),
                    "ทำดาเมจ 240% ทะลวง",
                    "Inflict <color=#38BDF8><b>Spike</b></color> damage equal to <color=#FBBF24><b>240%</b></color> of Attack on one enemy."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s1.r3", 40000, EffectTargetScope.SelectedEnemy, HitAnim(4), "attack.spike"),
                    "ทำดาเมจ 400% ทะลวง",
                    "Inflict <color=#38BDF8><b>Spike</b></color> damage equal to <color=#FBBF24><b>400%</b></color> of Attack on one enemy.")));

            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(5),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s2.r1", 18000, EffectTargetScope.SelectedEnemy, HitAnim(5), "attack.pierce"),
                    "ทำดาเมจ 180% เจาะเกราะ",
                    "Inflict <color=#38BDF8><b>Pierce</b></color> damage equal to <color=#FBBF24><b>180%</b></color> of Attack on one enemy."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s2.r2", 27000, EffectTargetScope.SelectedEnemy, HitAnim(5), "attack.pierce"),
                    "ทำดาเมจ 270% เจาะเกราะ",
                    "Inflict <color=#38BDF8><b>Pierce</b></color> damage equal to <color=#FBBF24><b>270%</b></color> of Attack on one enemy."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s2.r3", 45000, EffectTargetScope.SelectedEnemy, HitAnim(5), "attack.pierce"),
                    "ทำดาเมจ 450% เจาะเกราะ",
                    "Inflict <color=#38BDF8><b>Pierce</b></color> damage equal to <color=#FBBF24><b>450%</b></color> of Attack on one enemy.")));

            SetUltimate(c, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(6, HitReaction.KnockUp), tier =>
            {
                var coeff = 55000 + tier * 5500;
                var pct = coeff / 100;
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.SelectedEnemy, HitAnim(6, HitReaction.KnockUp), "attack.spike"),
                    $"ทำดาเมจ {pct}% ทะลวง",
                    $"Inflict <color=#38BDF8><b>Spike</b></color> damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on one enemy.");
            });

            return new RosterSpec { Slug = "vannessa02", Folder = "Official_KOF", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3208: Ramon 2000 (Red SSR · KOF '00)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildRamon00()
        {
            var id = "fighter.official.ramon00";
            var c = BaseChar(3208, id, "notion:51ce07b2794747d584a1e880782adcc8", "Ramon 2000",
                "family.ramon", "series.kof2000", "attribute.red", "rarity.ssr", "",
                new[] { "trait.male", "trait.kof", "trait.mexico", "trait.secret-agent" },
                Stats(3720, 445, 335, 6600, 25, 25, 15, 25, 140, 45, 40, 110, 10, 15, 10, evade: 10),
                SsrGrowth(),
                "เมื่อโจมตีศัตรูจะมีโอกาศ 40% ติดสตั้น 1 เทิร์น",
                "Own attacks have a <color=#FBBF24><b>40%</b></color> chance to <color=#38BDF8><b>Stun</b></color> the target for <color=#FBBF24><b>1 turn</b></color>.",
                "[Holy Relic : เมื่อตนเองทำดาเมจได้จะเพิ่มอัตราควบคุม 7% 4 เทิร์น]");

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "attack-stun-proc",
                ExecutionVersion = 1,
                Gate = Gate(PassivePresence.LivingActive),
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.FinalHit,
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                LimitScope = PassiveLimitScope.RootActionTarget,
                MaximumActivations = 1,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "apply-stun",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.TriggerTarget,
                        Status = new StatusApplicationRecipe { StatusRecipeId = "status.debuff.stun", DurationOverride = 1, ProcChanceBp = 4000 }
                    })
                }
            });

            c.Skills.Add(MakeRecoveryDownSkill(id, 1, "status.decrease.recovery"));
            c.Skills.Add(MakeDispelConfusionSkill(id, 2));

            SetUltimate(c, CardCategory.Buff, EffectTargetScope.AllAllies, null, tier =>
            {
                var bonus = 5000 + tier * 500;
                var pct = bonus / 100;
                var buff = new EffectDefinition
                {
                    Id = $"{id}.ult.t{tier}",
                    Kind = EffectKind.ApplyStatus,
                    Target = EffectTargetScope.AllAllies,
                    StatusDurationOverride = 5,
                    StatusRecipe = new StatusRecipeDefinition
                    {
                        Id = "status.ramon00.ult-buff",
                        NameKey = "El Diablo Amarillo",
                        Polarity = StatusPolarity.Buff,
                        Behavior = StatusBehavior.Stat,
                        DefaultDuration = 5,
                        Modifiers =
                        {
                            BundleMod(StatBundleKind.AttackRelated, bonus),
                            StatMod(StatId.Avoidance, ModifierOperation.PercentagePoints, bonus)
                        }
                    }
                };
                return (buff,
                    $"เพิ่มความสามารถด้านการโจมตีทีม {pct}% เเละเพิ่มอัตราหลีกเลี่ยง {pct}% 5 เทิร์น",
                    $"Increase all allies' Attack-related stats by <color=#FBBF24><b>{pct}%</b></color> and Avoidance by <color=#FBBF24><b>{pct}%</b></color> for <color=#FBBF24><b>5 turns</b></color>.");
            });

            return new RosterSpec { Slug = "ramon00", Folder = "Official_KOF", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3209: Awakened Leona (Blue SSR · KOF '97)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildAwakenedLeona97()
        {
            var id = "fighter.official.awakened-leona97";
            var c = BaseChar(3209, id, "notion:b76497378ffb4981b1ba1408258fcaf9", "Awakened Leona",
                "family.awakened-leona", "series.kof97", "attribute.blue", "rarity.ssr", "",
                new[] { "trait.women", "trait.kof", "trait.orochi-blood", "trait.secret-agent", "trait.ikari-team" },
                Stats(4390, 510, 340, 6100, 75, 40, 50, 10, 140, 50, 30, 110, 15, 30, 15),
                SsrGrowth(),
                "เมื่อศัตรูติดสถานะไฟช๊อต ดาเมจไฟช๊อตจะเเรงขึ้น 25% ดาเมจไฟช๊อตที่ทำได้จะฟื้นฟู HP นักสู้ 250% [เฉพาะ PVP ลดความสามารถด้านการโจมตีนักสู้เพศชายฝั่งตรงข้ามลง 10%] (ใช้งานได้เเม้ในช่องSUB)",
                "Increase allies' <color=#38BDF8><b>Shock</b></color> DOT damage by <color=#FBBF24><b>25%</b></color> and heal the Shock dealer for <color=#FBBF24><b>250%</b></color> of Shock damage dealt. [PvP] Decrease enemy <color=#60A5FA><b>Male</b></color> fighters' Attack-related stats by <color=#FBBF24><b>10%</b></color>. Works On-Field and in SUB.",
                "[Holy Relic : หากจัดทีมที่ธาตุสีต่างกันทั้งหมดจะเพิ่มเบสิกเเสตทตนเอง 15% เพิ่มดาเมจที่สร้างเเละลดดาเมจที่ได้รับทีม 12%]",
                passiveSourceType: "Off-Field");

            c.ReviewNotes.Add("Corrected Notion swapped Regeneration (50%) and Recovery Rate (110%).");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "team-shock-dot-boost",
                Gate = Gate(PassivePresence.LivingRoster),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = false },
                Modifiers =
                {
                    new StatModifierDefinition
                    {
                        Target = ModifierTarget.DotTypeDamageDealt,
                        DotType = DotType.Shock,
                        Operation = ModifierOperation.PercentagePoints,
                        Amount = 2500
                    }
                }
            });
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "shock-dot-lifesteal-heal",
                ExecutionVersion = 1,
                Gate = Gate(PassivePresence.LivingRoster),
                Trigger = PassiveEventKind.DamageResolved,
                ActorRelation = PassiveRelation.Allies,
                TargetRelation = PassiveRelation.Enemies,
                FilterDamageFamily = true,
                DamageFamily = DamageFamily.DamageOverTime,
                RequiredDotType = DotType.Shock,
                Commands =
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
                            Id = "heal-from-shock",
                            Kind = CardEffectOperationKind.Heal,
                            Target = EffectTargetScope.TriggerActor,
                            Value = new EffectValueDefinition { Source = EffectValueSource.Fixed, FixedAmount = 0, CoefficientBp = 10000 }
                        }
                    }
                }
            });
            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "pvp-male-atk-rel-down",
                Gate = Gate(PassivePresence.LivingRoster, BattleModeMask.PvP),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Enemies, IncludeOwner = false, IncludeReserve = false, TraitId = "trait.male" },
                Modifiers = { BundleMod(StatBundleKind.AttackRelated, -1000) }
            });

            c.Skills.Add(MakeSkill(id, 1, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s1.r1", 20000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.charge"),
                    "ทำดาเมจ 200% ปะทะ",
                    "Inflict <color=#38BDF8><b>Charge</b></color> damage equal to <color=#FBBF24><b>200%</b></color> of Attack on one enemy."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s1.r2", 30000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.charge"),
                    "ทำดาเมจ 300% ปะทะ",
                    "Inflict <color=#38BDF8><b>Charge</b></color> damage equal to <color=#FBBF24><b>300%</b></color> of Attack on one enemy."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s1.r3", 50000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.charge"),
                    "ทำดาเมจ 500% ปะทะ",
                    "Inflict <color=#38BDF8><b>Charge</b></color> damage equal to <color=#FBBF24><b>500%</b></color> of Attack on one enemy.")));

            c.Skills.Add(MakeSkill(id, 2, CardCategory.AttackDebuff, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r1", 15000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s2.shock", "status.debuff.shock", EffectTargetScope.SelectedEnemy, 2))),
                    "ทำดาเมจ 150% ติดไฟช๊อต 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>150%</b></color> of Attack on one enemy and apply <color=#38BDF8><b>Shock</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r2", 22500, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s2.shock", "status.debuff.shock", EffectTargetScope.SelectedEnemy, 2))),
                    "ทำดาเมจ 225% ติดไฟช๊อต 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>225%</b></color> of Attack on one enemy and apply <color=#38BDF8><b>Shock</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r3", 37500, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s2.shock", "status.debuff.shock", EffectTargetScope.SelectedEnemy, 3))),
                    "ทำดาเมจ 375% ติดไฟช๊อต 3 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>375%</b></color> of Attack on one enemy and apply <color=#38BDF8><b>Shock</b></color> for <color=#FBBF24><b>3 turns</b></color>.")));

            SetUltimate(c, CardCategory.Attack, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockUp), tier =>
            {
                var coeff = 35000 + tier * 3500;
                var pct = coeff / 100;
                var recBuff = SelfStatus(id + ".ult.orochi-rec", "status.awakened-leona97.orochi-recovery", "Orochi Recovery",
                    StatusPolarity.Buff, 1, StatMod(StatId.Recovery, ModifierOperation.PercentagePoints, 5000));
                recBuff.StatusRecipe.DurationClock = StatusDurationClock.ActionEnd;
                recBuff.Conditions.Add(new EffectConditionDefinition
                {
                    Kind = EffectConditionKind.AllAlliesMatchFilter,
                    RosterFilter = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = true, TraitId = "trait.orochi-blood" }
                });
                var selfHeal = new EffectOperationDefinition
                {
                    Id = id + ".ult.heal",
                    Kind = EffectKind.Heal,
                    Target = EffectTargetScope.Self,
                    HealValue = new EffectValueDefinition { Source = EffectValueSource.TargetMaxHealth, CoefficientBp = 1000 }
                };
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockUp), "attack.co-destruction",
                        Step(CardEffectTiming.BeforeAction, recBuff),
                        Step(CardEffectTiming.AfterAction, selfHeal)),
                    $"ทำดาเมจหมู่ {pct}% ซ้ำเติม ฟื้นฟู HP ตนเอง 10% (หากจัดทีมสายเลือดโอโรจิทั้งหมด จะเพิ่มอัตราฟื้นฟู +50%)",
                    $"Inflict <color=#38BDF8><b>Co-Destruction</b></color> damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on all enemies and heal self for <color=#FBBF24><b>10%</b></color> of Max HP (if all allies have <color=#60A5FA><b>Orochi Blood</b></color>, gain <color=#FBBF24><b>+50%</b></color> Recovery Rate for this action).");
            });

            return new RosterSpec { Slug = "awakened-leona97", Folder = "Official_KOF", PassiveSourceType = 2, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3210: Orochi Iori97 (Yellow SSR · KOF '97)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildOrochiIori97()
        {
            var id = "fighter.official.orochi-iori97";
            var c = BaseChar(3210, id, "notion:6ff52a210e7c4f86b12ddb3d03f165ad", "Orochi Iori97",
                "family.orochi-iori", "series.kof97", "attribute.yellow", "rarity.ssr", "",
                new[] { "trait.male", "trait.kof", "trait.japan", "trait.sacred-treasure", "trait.fire-elements", "trait.orochi-blood" },
                Stats(4651, 630, 210, 5700, 60, 30, 30, 50, 150, 10, 40, 110, 0, 0, 25),
                SsrGrowth(),
                "เมื่อใช้อันติจะเพิ่มอัตราคริ 50% ดาเมจคริ 50% เจาะเกราะ 50% เเละลดพลังป้องกันตนเองลง -30% 3 เทิร์น หากนักสู้มี CC สูงที่สุดในสนามจะได้รับความสามารถด้านการโจมตี 30% เเละเริ่มต้นเกมด้วยเกจ 1 จุด",
                "After using Ultimate, increase own Crit Chance, Crit Damage, and Pierce by <color=#FBBF24><b>50%</b></color> and decrease own Defense by <color=#FBBF24><b>30%</b></color> for <color=#FBBF24><b>3 turns</b></color>. While having the highest Combat Class on the field, gain <color=#FBBF24><b>+30%</b></color> Attack-related stats and start battle with <color=#FBBF24><b>+1</b></color> Power Gauge.",
                "[Holy Relic : หากทีมตนเองจัดทีมโอโรจิทั้งหมดจะลดดาเมจจากสกิลปกติที่ได้รับทีมทั้งหมด -35% เเละลดดาเมจที่ได้รับจากคริติคอล -60% 1 เทิร์น เเละเมื่อบัพถูกถอนจะมอบเพิ่มเกจ 1 จุด]");

            c.ReviewNotes.Add("Corrected Notion swapped Regeneration (30%) and Recovery Rate (110%).");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "highest-cc-attack-related",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
                Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.OwnerHasHighestCombatClass } },
                Modifiers = { BundleMod(StatBundleKind.AttackRelated, 3000) }
            });
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "highest-cc-opening-gauge",
                ExecutionVersion = 1,
                Gate = Gate(PassivePresence.LivingActive),
                Trigger = PassiveEventKind.BattleStarted,
                Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.OwnerHasHighestCombatClass } },
                Commands = { new PassiveCommandDefinition { Kind = PassiveCommandKind.ChangePowerGauge, Amount = 1 } }
            });
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "ult-after-action-riot",
                ExecutionVersion = 1,
                Gate = Gate(PassivePresence.LivingActive),
                Trigger = PassiveEventKind.AfterAction,
                ActorRelation = PassiveRelation.Self,
                CardOriginOnly = true,
                FilterCategory = true,
                Category = CardCategory.Ultimate,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "apply-riot-of-blood",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.Self,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.orochi-iori97.riot-of-blood",
                            DurationOverride = 3,
                            ProcChanceBp = 10000,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.orochi-iori97.riot-of-blood",
                                NameKey = "Riot of Blood",
                                Polarity = StatusPolarity.Buff,
                                Behavior = StatusBehavior.Stat,
                                DefaultDuration = 3,
                                Modifiers =
                                {
                                    StatMod(StatId.CritChance, ModifierOperation.PercentagePoints, 5000),
                                    StatMod(StatId.CritDamage, ModifierOperation.PercentagePoints, 5000),
                                    StatMod(StatId.Pierce, ModifierOperation.PercentagePoints, 5000),
                                    StatMod(StatId.Defense, ModifierOperation.PercentOfBase, -3000)
                                }
                            }
                        }
                    })
                }
            });

            c.Skills.Add(MakeSkill(id, 1, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s1.r1", 18000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s1.cdmg", "status.increase.crit-damage", "CRIT Damage Up",
                        StatusPolarity.Buff, 2, StatMod(StatId.CritDamage, ModifierOperation.PercentagePoints, 3000)))),
                    "ทำดาเมจ 180% เพิ่มดาเมจคริ 30% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>180%</b></color> of Attack on one enemy, then increase own Crit Damage by <color=#FBBF24><b>30%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s1.r2", 27000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s1.cdmg", "status.increase.crit-damage", "CRIT Damage Up",
                        StatusPolarity.Buff, 2, StatMod(StatId.CritDamage, ModifierOperation.PercentagePoints, 4500)))),
                    "ทำดาเมจ 270% เพิ่มดาเมจคริ 45% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>270%</b></color> of Attack on one enemy, then increase own Crit Damage by <color=#FBBF24><b>45%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s1.r3", 45000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s1.cdmg", "status.increase.crit-damage", "CRIT Damage Up",
                        StatusPolarity.Buff, 2, StatMod(StatId.CritDamage, ModifierOperation.PercentagePoints, 6000)))),
                    "ทำดาเมจ 450% เพิ่มดาเมจคริ 60% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>450%</b></color> of Attack on one enemy, then increase own Crit Damage by <color=#FBBF24><b>60%</b></color> for <color=#FBBF24><b>2 turns</b></color>.")));

            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.AllEnemies, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s2.r1", 10000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, GaugeOp(id + ".s2.pg", EffectTargetScope.Self, 1))),
                    "ทำดาเมจหมู่ 100% เพิ่มเกจตนเอง 1 จุด",
                    "Inflict damage equal to <color=#FBBF24><b>100%</b></color> of Attack on all enemies and fill own Power Gauge by <color=#FBBF24><b>1</b></color>."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s2.r2", 15000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, GaugeOp(id + ".s2.pg", EffectTargetScope.Self, 1))),
                    "ทำดาเมจหมู่ 150% เพิ่มเกจตนเอง 1 จุด",
                    "Inflict damage equal to <color=#FBBF24><b>150%</b></color> of Attack on all enemies and fill own Power Gauge by <color=#FBBF24><b>1</b></color>."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s2.r3", 25000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, GaugeOp(id + ".s2.pg", EffectTargetScope.Self, 2))),
                    "ทำดาเมจหมู่ 250% เพิ่มเกจตนเอง 2 จุด",
                    "Inflict damage equal to <color=#FBBF24><b>250%</b></color> of Attack on all enemies and fill own Power Gauge by <color=#FBBF24><b>2</b></color>.")));

            SetUltimate(c, CardCategory.AttackDebuff, EffectTargetScope.SelectedEnemy, HitAnim(7, HitReaction.KnockUp), tier =>
            {
                var coeff = 42000 + tier * 4200;
                var pct = coeff / 100;
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.SelectedEnemy, HitAnim(7, HitReaction.KnockUp), null,
                        Step(CardEffectTiming.BeforeAction, SelfStatus(id + ".ult.basic", "status.orochi-iori97.ult-basic-up", "Basic Stats Up",
                            StatusPolarity.Buff, 3, BundleMod(StatBundleKind.BasicStats, 5000))),
                        Step(CardEffectTiming.BeforeAction, TargetStatus(id + ".ult.def-down", "status.decrease.defense", "Decrease Defense",
                            StatusPolarity.Debuff, EffectTargetScope.SelectedEnemy, 2, StatMod(StatId.Defense, ModifierOperation.PercentOfBase, -3000))),
                        Step(CardEffectTiming.AfterDamage, ApplyStandardStatus(id + ".ult.paralyze", "status.debuff.paralyze", EffectTargetScope.SelectedEnemy, 1, chanceBp: 3000))),
                    $"เพิ่มเบสิกเเสตทตนเอง 50% 3 เทิร์น ลดพลังป้องกันศัตรู 30% 2 เทิร์น ทำดาเมจ {pct}% โอกาศ 30% อัมพาต 1 เทิร์น",
                    $"Increase own Basic Stats by <color=#FBBF24><b>50%</b></color> for <color=#FBBF24><b>3 turns</b></color>, decrease target's Defense by <color=#FBBF24><b>30%</b></color> for <color=#FBBF24><b>2 turns</b></color>, inflict damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack, and have a <color=#FBBF24><b>30%</b></color> chance to <color=#38BDF8><b>Paralyze</b></color> for <color=#FBBF24><b>1 turn</b></color>.");
            });

            return new RosterSpec { Slug = "orochi-iori97", Folder = "Official_KOF", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3211: Angel 2001 (Green SSR · KOF '01)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildAngel01()
        {
            var id = "fighter.official.angel01";
            var c = BaseChar(3211, id, "notion:0423cf4fbbf24a289e41bfc705ce6ef9", "Angel 2001",
                "family.angel", "series.kof2001", "attribute.green", "rarity.ssr", "",
                new[] { "trait.women", "trait.kof", "trait.nests", "trait.mexico", "trait.ruler-of-the-dark" },
                Stats(3740, 465, 350, 6500, 30, 25, 15, 30, 145, 40, 35, 110, 10, 20, 10),
                SsrGrowth(),
                "ลดดาเมจที่พันธมิตรทีมเนสได้รับ 20%",
                "Decrease <color=#60A5FA><b>NESTS allies</b></color>' Damage Taken by <color=#FBBF24><b>20%</b></color> (works On-Field and in SUB).",
                "[Holy Relic : [เฉพาะ PVE] จะเพิ่มเบสิกเเสตททีมเนส 20%(ใช้ได้เเม้อยู่ตำเเหน่งช่องSUB)]",
                passiveSourceType: "Off-Field");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "nests-damage-taken-down",
                Gate = Gate(PassivePresence.LivingRoster),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = false, TraitId = "trait.nests" },
                Modifiers = { DmgTakenMod(-2000) }
            });

            c.Skills.Add(MakeDispelConfusionSkill(id, 1));

            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s2.r1", 12000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.weakpoint"),
                    "ทำดาเมจ 120% จุดอ่อน",
                    "Inflict <color=#38BDF8><b>Weakpoint</b></color> damage equal to <color=#FBBF24><b>120%</b></color> of Attack on one enemy."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s2.r2", 18000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.weakpoint"),
                    "ทำดาเมจ 180% จุดอ่อน",
                    "Inflict <color=#38BDF8><b>Weakpoint</b></color> damage equal to <color=#FBBF24><b>180%</b></color> of Attack on one enemy."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s2.r3", 30000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.weakpoint"),
                    "ทำดาเมจ 300% จุดอ่อน",
                    "Inflict <color=#38BDF8><b>Weakpoint</b></color> damage equal to <color=#FBBF24><b>300%</b></color> of Attack on one enemy.")));

            SetUltimate(c, CardCategory.AttackDebuff, EffectTargetScope.SelectedEnemy, HitAnim(6, HitReaction.KnockUp), tier =>
            {
                var coeff = 50000 + tier * 5000;
                var pct = coeff / 100;
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.SelectedEnemy, HitAnim(6, HitReaction.KnockUp), null,
                        Step(CardEffectTiming.BeforeAction, new EffectOperationDefinition { Id = id + ".ult.remove-buff", Kind = EffectKind.RemoveBuffs, Target = EffectTargetScope.SelectedEnemy }),
                        Step(CardEffectTiming.Damaging, new EffectOperationDefinition { Id = id + ".ult.cancel-stance", Kind = EffectKind.RemoveStance, Target = EffectTargetScope.SelectedEnemy }),
                        Step(CardEffectTiming.AfterDamage, ApplyStandardStatus(id + ".ult.confuse", "status.debuff.confusion", EffectTargetScope.SelectedEnemy, 1))),
                    $"ถอดบัพ ถอนตั้งท่า ทำดาเมจ {pct}% ทำให้ศัตรูติดสับสน 1 เทิร์น",
                    $"Remove Buffs, cancel Stances, inflict damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on one enemy, and apply <color=#38BDF8><b>Confusion</b></color> for <color=#FBBF24><b>1 turn</b></color>.");
            });

            return new RosterSpec { Slug = "angel01", Folder = "Official_KOF", PassiveSourceType = 2, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3212: Kula Diamond 2001 (Green SSR · KOF '01)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildKula01()
        {
            var id = "fighter.official.kula01";
            var c = BaseChar(3212, id, "notion:fab9730dabe94482a0fd2559d666e1e0", "Kula Diamond 2001",
                "family.kula", "series.kof2001", "attribute.green", "rarity.ssr", "",
                new[] { "trait.women", "trait.kof", "trait.nests", "trait.ruler-of-the-dark", "trait.k-team" },
                Stats(3760, 455, 355, 6400, 25, 30, 15, 25, 135, 55, 50, 110, 20, 25, 5),
                SsrGrowth(),
                "ลดอัตราคริเเละดาเมจคริทีมศัตรู 30%",
                "Decrease all enemies' Crit Chance and Crit Damage by <color=#FBBF24><b>30%</b></color> (works On-Field and in SUB).",
                "[Holy Relic : เพิ่มอัตราต้านทานคริ 30% หากสามารถบล๊อกการโจมตีได้จะสะท้อนดาเมจ 50% ของดาเมจที่ได้รับ]",
                passiveSourceType: "Off-Field");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "enemy-crit-down",
                Gate = Gate(PassivePresence.LivingRoster),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Enemies, IncludeOwner = false, IncludeReserve = false },
                Modifiers =
                {
                    StatMod(StatId.CritChance, ModifierOperation.PercentagePoints, -3000),
                    StatMod(StatId.CritDamage, ModifierOperation.PercentagePoints, -3000)
                }
            });

            EffectDefinition KulaFreeze(string eid, int dur, int breakBonusBp)
            {
                var freeze = StandardEffectDatabase.CreateStatusRecipes().Find(r => r.Id == "status.debuff.freeze").Clone();
                freeze.DefaultDuration = dur;
                freeze.BreakDamageBonusBp = breakBonusBp;
                return new EffectDefinition
                {
                    Id = eid,
                    Kind = EffectKind.ApplyStatus,
                    Target = EffectTargetScope.SelectedEnemy,
                    StatusDurationOverride = dur,
                    StatusRecipe = freeze
                };
            }

            c.Skills.Add(MakeSkill(id, 1, CardCategory.Debuff, EffectTargetScope.SelectedEnemy, null,
                (1, CardCategory.Debuff, KulaFreeze(id + ".s1.r1", 1, 0),
                    "เเช่เเข็งศัตรู 1 เทิร์น",
                    "<color=#38BDF8><b>Freeze</b></color> one enemy for <color=#FBBF24><b>1 turn</b></color>."),
                (2, CardCategory.Debuff, KulaFreeze(id + ".s1.r2", 1, 8000),
                    "เเช่เเข็งศัตรู 1 เทิร์น การโจมตีที่ทำลายเเช่เเข็งเเรงขึ้น 80%",
                    "<color=#38BDF8><b>Freeze</b></color> one enemy for <color=#FBBF24><b>1 turn</b></color>; the attack that shatters Freeze deals <color=#FBBF24><b>+80%</b></color> bonus damage."),
                (3, CardCategory.Debuff, KulaFreeze(id + ".s1.r3", 2, 20000),
                    "เเช่เเข็งศัตรู 2 เทิร์น การโจมตีที่ทำลายเเช่เเข็งเเรงขึ้น 200%",
                    "<color=#38BDF8><b>Freeze</b></color> one enemy for <color=#FBBF24><b>2 turns</b></color>; the attack that shatters Freeze deals <color=#FBBF24><b>+200%</b></color> bonus damage.")));

            EffectOperationDefinition SealUltAndGauge(int dur) => new EffectOperationDefinition
            {
                Id = id + ".s2.seal",
                Kind = EffectKind.ApplyStatus,
                Target = EffectTargetScope.SelectedEnemy,
                StatusDurationOverride = dur,
                StatusRecipe = new StatusRecipeDefinition
                {
                    Id = "status.kula01.disable-ult-and-gauge",
                    NameKey = "Seal Ultimate & Gauge",
                    Polarity = StatusPolarity.Debuff,
                    Behavior = StatusBehavior.Disable,
                    DisableMask = CardCategoryMask.Ultimate | CardCategoryMask.GainPowerGauge,
                    DefaultDuration = dur,
                    Tags = { "disable.ultimate", "disable.gauge-gain", "status.disable" }
                }
            };

            c.Skills.Add(MakeSkill(id, 2, CardCategory.AttackDebuff, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r1", 15000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SealUltAndGauge(1))),
                    "ทำดาเมจ 150% ศัตรูไม่สามารถใช้ท่าไม้ตายหรือเพิ่มเกจได้ 1 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>150%</b></color> of Attack on one enemy and disable their Ultimate and Power Gauge gain for <color=#FBBF24><b>1 turn</b></color>."),
                (2, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r2", 22500, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SealUltAndGauge(1))),
                    "ทำดาเมจ 225% ศัตรูไม่สามารถใช้ท่าไม้ตายหรือเพิ่มเกจได้ 1 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>225%</b></color> of Attack on one enemy and disable their Ultimate and Power Gauge gain for <color=#FBBF24><b>1 turn</b></color>."),
                (3, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r3", 37500, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SealUltAndGauge(2))),
                    "ทำดาเมจ 375% ศัตรูไม่สามารถใช้ท่าไม้ตายหรือเพิ่มเกจได้ 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>375%</b></color> of Attack on one enemy and disable their Ultimate and Power Gauge gain for <color=#FBBF24><b>2 turns</b></color>.")));

            SetUltimate(c, CardCategory.AttackDebuff, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockUp), tier =>
            {
                var coeff = 30000 + tier * 3000;
                var pct = coeff / 100;
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockUp), null,
                        Step(CardEffectTiming.AfterDamage, ApplyStandardStatus(id + ".ult.freeze", "status.debuff.freeze", EffectTargetScope.AllEnemies, 1, chanceBp: 4000)),
                        Step(CardEffectTiming.AfterAction, TargetStatus(id + ".ult.rec-down", "status.decrease.recovery", "Decrease Recovery",
                            StatusPolarity.Debuff, EffectTargetScope.AllEnemies, 1, StatMod(StatId.Recovery, ModifierOperation.PercentagePoints, -4000)))),
                    $"ทำดาเมจหมู่ {pct}% โอกาศ 40% เเช่เเข็ง 1 เทิร์น เเละลดอัตราฟื้นฟูศัตรู 40% 1 เทิร์น",
                    $"Inflict damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on all enemies, with a <color=#FBBF24><b>40%</b></color> chance to <color=#38BDF8><b>Freeze</b></color> for <color=#FBBF24><b>1 turn</b></color>, and decrease enemies' Recovery Rate by <color=#FBBF24><b>40%</b></color> for <color=#FBBF24><b>1 turn</b></color>.");
            });

            return new RosterSpec { Slug = "kula01", Folder = "Official_KOF", PassiveSourceType = 2, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3213: Foxy 2001 (Green SSR · KOF '01)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildFoxy01()
        {
            var id = "fighter.official.foxy01";
            var c = BaseChar(3213, id, "notion:e5d3e22322b142cb9f2582c40288cd8e", "Foxy 2001",
                "family.foxy", "series.kof2001", "attribute.green", "rarity.ssr", "",
                new[] { "trait.women", "trait.kof", "trait.nests", "trait.ruler-of-the-dark" },
                Stats(3740, 440, 380, 6600, 20, 35, 15, 20, 130, 45, 45, 115, 30, 30, 5),
                SsrGrowth(),
                "ลดอัตราเจาะเกราะศัตรูลง 50% [เฉพาะ PVP]",
                "[PvP] Decrease all enemies' base Pierce Rate by <color=#FBBF24><b>50%</b></color> (works On-Field and in SUB).",
                "[Holy Relic : เพิ่มพลังป้องกันตนเอง 25% ของพลังป้องกันสูงสุดของศัตรู(ใช้งานเมื่อเข้าร่วมต่อสู้)]",
                passiveSourceType: "SUB, PVP-Only", passiveRestriction: "PVP");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "pvp-enemy-pierce-halved",
                Gate = Gate(PassivePresence.LivingRoster, BattleModeMask.PvP),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Enemies, IncludeOwner = false, IncludeReserve = false },
                Modifiers = { StatMod(StatId.Pierce, ModifierOperation.PercentOfBase, -5000) }
            });

            c.Skills.Add(MakeRecoveryDownSkill(id, 1, "status.decrease.recovery"));

            EffectDefinition BlockBuff(string eid, int blkChance, int blkPower, int dur) => new()
            {
                Id = eid,
                Kind = EffectKind.ApplyStatus,
                Target = EffectTargetScope.AllAllies,
                StatusDurationOverride = dur,
                StatusRecipe = new StatusRecipeDefinition
                {
                    Id = "status.increase.block-chance",
                    NameKey = "Block Chance UP",
                    Polarity = StatusPolarity.Buff,
                    Behavior = StatusBehavior.Stat,
                    DefaultDuration = dur,
                    Modifiers =
                    {
                        StatMod(StatId.BlockChance, ModifierOperation.PercentagePoints, blkChance),
                        StatMod(StatId.BlockPower, ModifierOperation.PercentagePoints, blkPower)
                    }
                }
            };

            c.Skills.Add(MakeSkill(id, 2, CardCategory.Buff, EffectTargetScope.AllAllies, null,
                (1, CardCategory.Buff, BlockBuff(id + ".s2.r1", 3500, 3000, 2),
                    "เพิ่มอัตราบล๊อกทีม 35% เพิ่มพลังบล๊อก 30% 2 เทิร์น",
                    "Increase all allies' Block Chance by <color=#FBBF24><b>35%</b></color> and Block Power by <color=#FBBF24><b>30%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.Buff, BlockBuff(id + ".s2.r2", 5000, 4500, 2),
                    "เพิ่มอัตราบล๊อกทีม 50% เพิ่มพลังบล๊อก 45% 2 เทิร์น",
                    "Increase all allies' Block Chance by <color=#FBBF24><b>50%</b></color> and Block Power by <color=#FBBF24><b>45%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.Buff, BlockBuff(id + ".s2.r3", 7000, 6000, 3),
                    "เพิ่มอัตราบล๊อกทีม 70% เพิ่มพลังบล๊อก 60% 3 เทิร์น",
                    "Increase all allies' Block Chance by <color=#FBBF24><b>70%</b></color> and Block Power by <color=#FBBF24><b>60%</b></color> for <color=#FBBF24><b>3 turns</b></color>.")));

            SetUltimate(c, CardCategory.AttackDebuff, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockUp), tier =>
            {
                var coeff = 30000 + tier * 3000;
                var pct = coeff / 100;
                return (AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockUp), null,
                        Step(CardEffectTiming.AfterAction, TargetStatus(id + ".ult.sustain-down", "status.foxy01.ult-sustain-down", "Sustain Down",
                            StatusPolarity.Debuff, EffectTargetScope.AllEnemies, 3,
                            StatMod(StatId.Recovery, ModifierOperation.PercentagePoints, -7000),
                            StatMod(StatId.LifeSteal, ModifierOperation.PercentagePoints, -7000),
                            StatMod(StatId.Regeneration, ModifierOperation.PercentagePoints, -7000)))),
                    $"ทำดาเมจหมู่ {pct}% ลดอัตราฟื้นฟู การดูดเลือด เเละการฟื้นฟูตัวเอง 70% 3 เทิร์น",
                    $"Inflict damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on all enemies and decrease Recovery Rate, Life Steal, and Regeneration by <color=#FBBF24><b>70%</b></color> for <color=#FBBF24><b>3 turns</b></color>.");
            });

            return new RosterSpec { Slug = "foxy01", Folder = "Official_KOF", PassiveSourceType = 3, PassiveRestriction = 6, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3214: Qiqi (Blue SSR · Genshin Impact · Supporter)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildQiqi()
        {
            var id = "fighter.official.qiqi";
            var talismanId = "status.qiqi.talisman";
            var revivalistId = "status.qiqi.revivalist";
            var c = BaseChar(3214, id, "notion:3f5c743aca6c80019c84eaeb1f5d0c6b", "Qiqi",
                "family.qiqi", "series.genshin-impact", "attribute.blue", "rarity.ssr", "Supporter",
                new[] { "trait.women", "trait.genshin-impact", "trait.region.liyue", "trait.genshin-cryo" },
                Stats(3790, 505, 375, 6500, 25, 30, 20, 15, 130, 40, 50, 135, 0, 0, 15),
                SsrGrowth(),
                "เพิ่มความสามารถด้าน HP ให้พันธมิตรทีม Genshin Impact +15%\nเมื่อทีมสร้างดาเมจ จะติดสัญลักษณ์ Talisman ให้ศัตรู 2 เทิร์น เมื่อ Qiqi โจมตีศัตรูที่ติด Talisman จะฟื้นฟูเพื่อนที่ %HP ต่ำสุด 200% ของ ATK ตนเอง เเละมอบสถานะผู้ฟื้นคืน 2 เทิร์น (สูงสุด 1 ครั้ง/เทิร์น)\n※ ผู้ฟื้นคืน: ลดดาเมจที่ได้รับ 0.4% ต่อ 1% HP ที่หายไป และรอดชีวิตด้วย HP 1 หน่วย 1 ครั้ง เมื่อทำงานจะได้รับ ATK +40% 2 เทิร์น (C5: เมื่อทำงานกับ Qiqi เพิ่มดาเมจ Cryo ทีม +20% 2 เทิร์น)\n[Gnosis Reaction: เมื่อจัดทีมทั้งหมดเป็น \"Genshin Impact\" (รวมถึง SUB) ดีบัพที่เป็นดอทจะเกิดปฏิกิริยาได้]",
                "Increase <color=#60A5FA><b>Genshin Impact allies</b></color>' HP-related stats by <color=#FBBF24><b>15%</b></color> (works On-Field and in SUB). When allies deal card damage, apply <color=#38BDF8><b>Talisman</b></color> for <color=#FBBF24><b>2 turns</b></color>. Once per turn when Qiqi attacks a Talisman-marked enemy, heal the lowest HP% ally for <color=#FBBF24><b>200%</b></color> of Qiqi's Attack and grant <color=#60A5FA><b>Revivalist</b></color> for <color=#FBBF24><b>2 turns</b></color> (-0.4% Damage Taken per 1% missing HP, survive 1 lethal hit at 1 HP; surviving grants +40% Attack for 2 turns; at C5, Qiqi surviving grants allies +20% Cryo Damage for 2 turns).",
                "[Holy Relic: เมื่อตนเองใช้สกิลใดๆจะเพิ่มดาเมจของ Superconduct ขึ้น +50% และ Stellar-Superconduct / Stellar-Swirl ขึ้น +30%]",
                passiveSourceType: "Off-Field");

            c.ReviewNotes.Add("Added missing trait.genshin-impact required for Gnosis Reaction eligibility.");
            c.ReviewNotes.Add("Per user instruction, ignored Stellar/เจิสจรัสดารา status on Qiqi's Ultimate.");

            // 1. Genshin Impact HP-related +15% (LivingRoster)
            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "genshin-hp-related-up",
                Gate = Gate(PassivePresence.LivingRoster),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = false, TraitId = "trait.genshin-impact" },
                Modifiers = { BundleMod(StatBundleKind.HpRelated, 1500) }
            });

            // 2. Allies deal card damage -> apply Talisman 2t (Priority 10 so Qiqi's own attack can mark then heal!)
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "allies-apply-talisman",
                ExecutionVersion = 1,
                Priority = 10,
                Gate = Gate(PassivePresence.LivingActive),
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.FinalHit,
                ActorRelation = PassiveRelation.Allies,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                LimitScope = PassiveLimitScope.RootActionTarget,
                MaximumActivations = 1,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "apply-talisman",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.TriggerTarget,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = talismanId,
                            DurationOverride = 2,
                            ProcChanceBp = 10000,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = talismanId,
                                NameKey = "Talisman",
                                Polarity = StatusPolarity.Debuff,
                                Behavior = StatusBehavior.Stat,
                                Stacking = StatusStackingPolicy.RefreshDuration,
                                DefaultDuration = 2,
                                Tags = { "status.qiqi.talisman" }
                            }
                        }
                    })
                }
            });

            // 3. Qiqi hits Talisman target -> heal lowest HP% ally 200% Qiqi ATK & grant Revivalist 2t (1/turn)
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "talisman-heal-and-revivalist",
                ExecutionVersion = 1,
                Priority = 0,
                Gate = Gate(PassivePresence.LivingActive),
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.FinalHit,
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                LimitScope = PassiveLimitScope.OwnerTurn,
                MaximumActivations = 1,
                Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.TargetHasRecipe, RecipeId = talismanId, Threshold = 1 } },
                Actions =
                {
                    new PassiveActionDefinition
                    {
                        Id = "qiqi-talisman-seq",
                        Kind = PassiveActionKind.Sequence,
                        Children =
                        {
                            new PassiveActionDefinition
                            {
                                Id = "qiqi-heal-lowest",
                                Kind = PassiveActionKind.Command,
                                Commands =
                                {
                                    ExecOp(new CardEffectOperationDefinition
                                    {
                                        Id = "heal-lowest-ally",
                                        Kind = CardEffectOperationKind.Heal,
                                        Target = EffectTargetScope.AllAllies,
                                        TargetQuery = new TargetQueryDefinition
                                        {
                                            BaseScope = EffectTargetScope.AllAllies,
                                            Anchor = TargetQueryAnchor.Owner,
                                            Sort = TargetQuerySort.LowestHealthRatio,
                                            Limit = 1,
                                            StoreBinding = "qiqi_lowest_ally"
                                        },
                                        Value = new EffectValueDefinition { Source = EffectValueSource.SourceAttack, CoefficientBp = 20000 }
                                    })
                                }
                            },
                            new PassiveActionDefinition
                            {
                                Id = "qiqi-grant-revivalist",
                                Kind = PassiveActionKind.Command,
                                Commands =
                                {
                                    ExecOp(new CardEffectOperationDefinition
                                    {
                                        Id = "apply-revivalist",
                                        Kind = CardEffectOperationKind.ApplyStatus,
                                        Target = EffectTargetScope.AllAllies,
                                        TargetQuery = new TargetQueryDefinition
                                        {
                                            BaseScope = EffectTargetScope.AllAllies,
                                            Anchor = TargetQueryAnchor.Owner,
                                            ReuseBinding = "qiqi_lowest_ally",
                                            Limit = 1
                                        },
                                        Status = new StatusApplicationRecipe
                                        {
                                            StatusRecipeId = revivalistId,
                                            DurationOverride = 2,
                                            ProcChanceBp = 10000,
                                            InlineRecipe = new StatusRecipeDefinition
                                            {
                                                Id = revivalistId,
                                                NameKey = "Revivalist",
                                                Polarity = StatusPolarity.Buff,
                                                Behavior = StatusBehavior.Stat,
                                                Stacking = StatusStackingPolicy.IgnoreExisting,
                                                DefaultDuration = 2,
                                                SurviveLethalCharges = 1,
                                                Tags = { "status.qiqi.revivalist" },
                                                Modifiers =
                                                {
                                                    new StatModifierDefinition
                                                    {
                                                        Target = ModifierTarget.DamageTaken,
                                                        Operation = ModifierOperation.PercentagePoints,
                                                        Amount = -40,
                                                        MissingHealthStepBp = 100
                                                    }
                                                }
                                            }
                                        }
                                    })
                                }
                            }
                        }
                    }
                }
            });

            // 4. Revivalist lethal save -> ATK +40% 2t on saved ally
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "revivalist-save-atk",
                ExecutionVersion = 1,
                Gate = Gate(PassivePresence.LivingActive),
                Trigger = PassiveEventKind.LethalSaveTriggered,
                TargetRelation = PassiveRelation.Allies,
                AllowReactionOrigin = true,
                EventStatusRecipeId = revivalistId,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "apply-revivalist-atk",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.TriggerTarget,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.increase.attack",
                            DurationOverride = 2,
                            ProcChanceBp = 10000,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.increase.attack",
                                NameKey = "ATK UP",
                                Polarity = StatusPolarity.Buff,
                                Behavior = StatusBehavior.Stat,
                                DefaultDuration = 2,
                                Modifiers = { StatMod(StatId.Attack, ModifierOperation.PercentOfBase, 4000) }
                            }
                        }
                    })
                }
            });

            // 5. C5: When Revivalist lethal save triggers on Qiqi -> team Cryo DMG +20% 2t
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "revivalist-c5-cryo-up",
                ExecutionVersion = 1,
                Gate = Gate(PassivePresence.LivingActive),
                Trigger = PassiveEventKind.LethalSaveTriggered,
                TargetRelation = PassiveRelation.Self,
                AllowReactionOrigin = true,
                EventStatusRecipeId = revivalistId,
                Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.OwnerTierAtLeast, Threshold = 5 } },
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "apply-c5-cryo-up",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.AllAllies,
                        TargetQuery = new TargetQueryDefinition
                        {
                            BaseScope = EffectTargetScope.AllAllies,
                            Anchor = TargetQueryAnchor.Owner,
                            Limit = 32
                        },
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.qiqi.c5-cryo-up",
                            DurationOverride = 2,
                            ProcChanceBp = 10000,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.qiqi.c5-cryo-up",
                                NameKey = "Cryo Blessing",
                                Polarity = StatusPolarity.Buff,
                                Behavior = StatusBehavior.Stat,
                                DefaultDuration = 2,
                                Modifiers =
                                {
                                    new StatModifierDefinition
                                    {
                                        Target = ModifierTarget.ElementalDamageDealt,
                                        Element = ElementId.Cryo,
                                        Operation = ModifierOperation.PercentagePoints,
                                        Amount = 2000
                                    }
                                }
                            }
                        }
                    })
                }
            });

            EffectOperationDefinition SelfHealDmg(int coeffBp) => new()
            {
                Id = id + ".s1.heal",
                Kind = EffectKind.Heal,
                Target = EffectTargetScope.Self,
                HealValue = new EffectValueDefinition { Source = EffectValueSource.ActualHealthDamage, CoefficientBp = coeffBp }
            };

            c.Skills.Add(MakeSkill(id, 1, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s1.r1", 18000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfHealDmg(2000))),
                    "ทำดาเมจ 180% ฟื้นฟูตนเอง 20% ของดาเมจที่ทำได้",
                    "Inflict damage equal to <color=#FBBF24><b>180%</b></color> of Attack on one enemy and heal self for <color=#FBBF24><b>20%</b></color> of damage dealt."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s1.r2", 27000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfHealDmg(2500))),
                    "ทำดาเมจ 270% ฟื้นฟูตนเอง 25% ของดาเมจที่ทำได้",
                    "Inflict damage equal to <color=#FBBF24><b>270%</b></color> of Attack on one enemy and heal self for <color=#FBBF24><b>25%</b></color> of damage dealt."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s1.r3", 45000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfHealDmg(3000))),
                    "ทำดาเมจ 450% ฟื้นฟูตนเอง 30% ของดาเมจที่ทำได้",
                    "Inflict damage equal to <color=#FBBF24><b>450%</b></color> of Attack on one enemy and heal self for <color=#FBBF24><b>30%</b></color> of damage dealt.")));

            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s2.r1", 16000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.spike"),
                    "ทำดาเมจ 160% ทะลวง",
                    "Inflict <color=#38BDF8><b>Spike</b></color> damage equal to <color=#FBBF24><b>160%</b></color> of Attack on one enemy."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s2.r2", 24000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.spike"),
                    "ทำดาเมจ 240% ทะลวง",
                    "Inflict <color=#38BDF8><b>Spike</b></color> damage equal to <color=#FBBF24><b>240%</b></color> of Attack on one enemy."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s2.r3", 40000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.spike"),
                    "ทำดาเมจ 400% ทะลวง",
                    "Inflict <color=#38BDF8><b>Spike</b></color> damage equal to <color=#FBBF24><b>400%</b></color> of Attack on one enemy.")));

            SetUltimate(c, CardCategory.Attack, EffectTargetScope.AllEnemies, HitAnim(4, HitReaction.KnockUp), tier =>
            {
                var coeff = 40000 + tier * 4000;
                var pct = coeff / 100;
                var eff = AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.AllEnemies, HitAnim(4, HitReaction.KnockUp), null);
                eff.DamageElement = ElementId.Cryo;
                return (eff,
                    $"ทำดาเมจหมู่ธาตุ Cryo {pct}%",
                    $"Inflict <color=#88DBDC><b>Cryo</b></color> damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on all enemies.");
            });

            return new RosterSpec { Slug = "qiqi", Folder = "Official_Genshin-Impact", PassiveSourceType = 2, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3215: Beidou (Purple SR · Growth 2635 · Genshin Impact · Tanker)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildBeidou()
        {
            var id = "fighter.official.beidou";
            var retributionId = "status.beidou.retribution";
            var c = BaseChar(3215, id, "notion:3f5c743aca6c80a88af0d063113c4d10", "Beidou",
                "family.beidou", "series.genshin-impact", "attribute.purple", "rarity.sr", "Tanker",
                new[] { "trait.women", "trait.genshin-impact", "trait.region.liyue", "trait.genshin-electro" },
                Stats(3220, 335, 335, 5300, 20, 30, 15, 20, 140, 30, 35, 110, 20, 25, 10),
                SrGrowth(),
                "เมื่อเริ่มการต่อสู้มอบสถานะ Retribution 3 เทิร์น: ขณะคงอยู่ เพิ่ม DEF +60% และลดดาเมจที่ได้รับ -30% ให้พันธมิตร Liyue หรือ Electro\nหากศัตรูติดธาตุไฟฟ้า 3 เป้าหมาย เพิ่มดาเมจ Electro ทีม +15%\nทุกๆ 1% HP ที่หายไปของ Beidou เพิ่ม Crit Defense +2% และดาเมจ Electro +0.5%\nเมื่อ HP ต่ำกว่า 50% ฟื้นฟู HP 20% Max HP (1 ครั้ง/การต่อสู้)\n[Gnosis Reaction: เมื่อจัดทีมทั้งหมดเป็น \"Genshin Impact\" (รวมถึง SUB) ดีบัพที่เป็นดอทจะเกิดปฏิกิริยาได้]",
                "At battle start, gain <color=#60A5FA><b>Retribution</b></color> for <color=#FBBF24><b>3 turns</b></color>: while active, <color=#60A5FA><b>Liyue</b></color> and <color=#A78BFA><b>Electro</b></color> allies gain <color=#FBBF24><b>+60%</b></color> Defense and <color=#FBBF24><b>-30%</b></color> Damage Taken. While 3 enemies have Electro aura, allies gain <color=#FBBF24><b>+15%</b></color> Electro Damage. Per 1% missing HP, gain <color=#FBBF24><b>+2%</b></color> Crit Defense and <color=#FBBF24><b>+0.5%</b></color> Electro Damage. Once per battle below <color=#FBBF24><b>50%</b></color> HP, heal <color=#FBBF24><b>20%</b></color> Max HP.",
                "");

            // 1. BattleStarted -> Retribution 3t
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "opening-retribution",
                ExecutionVersion = 1,
                Gate = Gate(PassivePresence.LivingActive),
                Trigger = PassiveEventKind.BattleStarted,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "apply-retribution",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.Self,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = retributionId,
                            DurationOverride = 3,
                            ProcChanceBp = 10000,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = retributionId,
                                NameKey = "Retribution",
                                Polarity = StatusPolarity.Buff,
                                Behavior = StatusBehavior.Stat,
                                Stacking = StatusStackingPolicy.RefreshDuration,
                                DefaultDuration = 3,
                                Tags = { "status.beidou.retribution" }
                            }
                        }
                    })
                }
            });

            // 2. While Retribution active, Liyue or Electro allies gain +60% DEF and -30% Damage Taken
            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "retribution-ally-guard",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = false },
                Conditions =
                {
                    new EffectConditionDefinition { Kind = EffectConditionKind.TargetHasRecipe, Subject = ConditionSubject.Owner, RecipeId = retributionId, Threshold = 1 },
                    new EffectConditionDefinition
                    {
                        Logic = ConditionLogic.Any,
                        Children =
                        {
                            new EffectConditionDefinition { Kind = EffectConditionKind.TargetTraitIs, Subject = ConditionSubject.OperationTarget, StringValue = "trait.region.liyue" },
                            new EffectConditionDefinition { Kind = EffectConditionKind.TargetTraitIs, Subject = ConditionSubject.OperationTarget, StringValue = "trait.genshin-electro" }
                        }
                    }
                },
                Modifiers =
                {
                    StatMod(StatId.Defense, ModifierOperation.PercentOfBase, 6000),
                    DmgTakenMod(-3000)
                }
            });

            // 3. When 3 enemies have Electro aura -> Allies Electro DMG +15%
            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "three-electro-enemies-team-boost",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = false },
                Conditions =
                {
                    new EffectConditionDefinition
                    {
                        Kind = EffectConditionKind.TeamElementalAuraCountAtLeast,
                        StringValue = "Electro",
                        Threshold = 3,
                        RosterFilter = new PassiveTargetFilter { Relation = PassiveRelation.Enemies, IncludeOwner = false, IncludeReserve = false }
                    }
                },
                Modifiers =
                {
                    new StatModifierDefinition
                    {
                        Target = ModifierTarget.ElementalDamageDealt,
                        Element = ElementId.Electro,
                        Operation = ModifierOperation.PercentagePoints,
                        Amount = 1500
                    }
                }
            });

            // 4. Per 1% missing HP -> +2% CritDef and +0.5% Electro DMG
            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "missing-hp-scaling",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
                Scaling = PassiveScaling.OwnerMissingHealth,
                HealthStepBp = 100,
                MaximumUnits = 100,
                Modifiers =
                {
                    StatMod(StatId.CritDefense, ModifierOperation.PercentagePoints, 200),
                    new StatModifierDefinition
                    {
                        Target = ModifierTarget.ElementalDamageDealt,
                        Element = ElementId.Electro,
                        Operation = ModifierOperation.PercentagePoints,
                        Amount = 50
                    }
                }
            });

            // 5. Once per battle <50% HP -> Heal 20% Max HP (on damage contact & battle start)
            PassiveReactionDefinition LowHpHealRule(string ruleId, PassiveEventKind trigger, PassiveRelation targetRel) => new()
            {
                Id = ruleId,
                ExecutionVersion = 1,
                Gate = Gate(PassivePresence.LivingActive),
                Trigger = trigger,
                DamageTiming = PassiveDamageTiming.OnContact,
                TargetRelation = targetRel,
                AllowReactionOrigin = true,
                LimitScope = PassiveLimitScope.Battle,
                MaximumActivations = 1,
                Conditions =
                {
                    new EffectConditionDefinition { Kind = EffectConditionKind.TargetHealthAtMost, Subject = ConditionSubject.Owner, Threshold = 4999 },
                    new EffectConditionDefinition { Kind = EffectConditionKind.CounterAtLeast, Subject = ConditionSubject.Owner, StringValue = "beidou_low_hp_heal_used", Threshold = 1, Negate = true }
                },
                Commands =
                {
                    new PassiveCommandDefinition { Kind = PassiveCommandKind.SetCounter, CounterKey = "beidou_low_hp_heal_used", CounterCap = 1, Amount = 1 },
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "heal-20-maxhp",
                        Kind = CardEffectOperationKind.Heal,
                        Target = EffectTargetScope.Self,
                        TargetQuery = new TargetQueryDefinition { BaseScope = EffectTargetScope.Self, Anchor = TargetQueryAnchor.Owner, Limit = 1 },
                        Value = new EffectValueDefinition { Source = EffectValueSource.TargetMaxHealth, CoefficientBp = 2000 }
                    })
                }
            };
            c.Passive.Reactions.Add(LowHpHealRule("low-hp-heal-on-damage", PassiveEventKind.DamageResolved, PassiveRelation.Self));
            c.Passive.Reactions.Add(LowHpHealRule("low-hp-heal-on-start", PassiveEventKind.BattleStarted, PassiveRelation.Any));

            c.Skills.Add(MakeStanceBreakStunSkill(id, 1));

            EffectDefinition TidecallerStance(string eid, int coeffBp) => new()
            {
                Id = eid,
                Kind = EffectKind.ApplyStatus,
                Target = EffectTargetScope.Self,
                StatusDurationOverride = 2,
                StatusRecipe = new StatusRecipeDefinition
                {
                    Id = "status.stance.counter",
                    NameKey = "Stance Counter",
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
                        CoefficientBp = coeffBp,
                        Attack = HitAnim(2, HitReaction.KnockBack)
                    }
                }
            };

            c.Skills.Add(MakeSkill(id, 2, CardCategory.Stance, EffectTargetScope.Self, null,
                (1, CardCategory.Stance, TidecallerStance(id + ".s2.r1", 15000),
                    "ตั้งท่า สวนกลับโจมตีหมู่ธาตุไฟฟ้า 150% ของ HP ที่หายไปของตนเอง (1 ครั้ง, 2 เทิร์น)",
                    "Assume a Stance for <color=#FBBF24><b>2 turns</b></color>: when attacked, counter all enemies once with <color=#A78BFA><b>Electro</b></color> damage equal to <color=#FBBF24><b>150%</b></color> of own missing HP."),
                (2, CardCategory.Stance, TidecallerStance(id + ".s2.r2", 20000),
                    "ตั้งท่า สวนกลับโจมตีหมู่ธาตุไฟฟ้า 200% ของ HP ที่หายไปของตนเอง (1 ครั้ง, 2 เทิร์น)",
                    "Assume a Stance for <color=#FBBF24><b>2 turns</b></color>: when attacked, counter all enemies once with <color=#A78BFA><b>Electro</b></color> damage equal to <color=#FBBF24><b>200%</b></color> of own missing HP."),
                (3, CardCategory.Stance, TidecallerStance(id + ".s2.r3", 25000),
                    "ตั้งท่า สวนกลับโจมตีหมู่ธาตุไฟฟ้า 250% ของ HP ที่หายไปของตนเอง (1 ครั้ง, 2 เทิร์น)",
                    "Assume a Stance for <color=#FBBF24><b>2 turns</b></color>: when attacked, counter all enemies once with <color=#A78BFA><b>Electro</b></color> damage equal to <color=#FBBF24><b>250%</b></color> of own missing HP.")));

            SetUltimate(c, CardCategory.AttackDebuff, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockUp), tier =>
            {
                var coeff = 25000 + tier * 2500;
                var pct = coeff / 100;
                var eff = AttackWithSteps($"{id}.ult.t{tier}", coeff, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockUp), null,
                    Step(CardEffectTiming.BeforeAction, TargetStatus(id + ".ult.rec-down", "status.decrease.recovery", "Decrease Recovery",
                        StatusPolarity.Debuff, EffectTargetScope.AllEnemies, 2, StatMod(StatId.Recovery, ModifierOperation.PercentagePoints, -5000))));
                eff.DamageElement = ElementId.Electro;
                return (eff,
                    $"ลดอัตราฟื้นฟูศัตรูทั้งหมด 50% 2 เทิร์น ทำดาเมจหมู่ธาตุไฟฟ้า {pct}%",
                    $"Decrease all enemies' Recovery Rate by <color=#FBBF24><b>50%</b></color> for <color=#FBBF24><b>2 turns</b></color>, then inflict <color=#A78BFA><b>Electro</b></color> damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on all enemies.");
            });

            return new RosterSpec { Slug = "beidou", Folder = "Official_Genshin-Impact", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // Reusable Kit Builders
        // ──────────────────────────────────────────────────────────────
        private static CharacterDefinition BaseChar(int categoryId, string id, string sourceId, string name,
            string familyId, string seriesId, string attributeId, string rarityId, string role,
            string[] traits, StatBlock stats, CharacterStatGrowth growth,
            string passiveDescTh, string passiveWordingEn, string holyRelicDesc,
            string passiveSourceType = "On-Field", string passiveRestriction = "All") => new()
        {
            CategoryId = categoryId,
            MainPhase = CharacterMainPhase.OfficialRelease,
            SubPhase = CharacterSubPhase.Middle,
            SchemaVersion = 1,
            RuntimeReady = true,
            Id = id,
            SourceId = sourceId,
            DisplayName = name,
            FamilyId = familyId,
            SeriesId = seriesId,
            AttributeId = attributeId,
            RarityId = rarityId,
            Role = role,
            TraitIds = new List<string>(traits),
            BaseStats = stats,
            StatGrowth = growth,
            PassiveId = id + ".passive",
            Passive = new PassiveDefinition { Id = id + ".passive" },
            PassiveSource = new PassiveSourceDefinition
            {
                SourceType = passiveSourceType,
                Description = passiveDescTh,
                Restriction = passiveRestriction,
                Provenance = NotionProvenance,
                Wording = Wording(passiveWordingEn)
            },
            HolyRelicSource = string.IsNullOrWhiteSpace(holyRelicDesc) ? null : new HolyRelicSourceDefinition
            {
                Description = holyRelicDesc,
                EnabledInPrototype = false,
                Provenance = NotionProvenance
            }
        };

        private static StatBlock Stats(int cc, int atk, int def, int hp, int prc, int res, int reg, int ccr, int cdm,
            int cres, int cdef, int rec, int blk, int blkp, int ls, int evade = 0) => new()
        {
            CombatClass = cc,
            Attack = atk,
            Defense = def,
            MaxHealth = hp,
            PierceBp = prc * 100,
            ResistanceBp = res * 100,
            RegenerationBp = reg * 100,
            CritChanceBp = ccr * 100,
            CritDamageBp = cdm * 100,
            CritResistanceBp = cres * 100,
            CritDefenseBp = cdef * 100,
            RecoveryBp = rec * 100,
            BlockChanceBp = blk * 100,
            BlockPowerBp = blkp * 100,
            LifeStealBp = ls * 100,
            EvadeBp = evade * 100,
            PerceptionBp = 10000,
            ControlBp = 10000,
            AvoidanceBp = 10000
        };

        private static CharacterStatGrowth SsrGrowth() => new() { AttackBp = 2135, DefenseBp = 2135, HealthBp = 2135, CombatClassBp = 0 };
        private static CharacterStatGrowth SrGrowth() => new() { AttackBp = 2635, DefenseBp = 2635, HealthBp = 2635, CombatClassBp = 0 };

        private static PassiveGate Gate(PassivePresence presence, BattleModeMask modes = BattleModeMask.All) =>
            new() { MinimumTier = 0, MaximumTier = 5, Modes = modes, Presence = presence };

        private static PassiveAuraDefinition RageArtAura(string id) => new()
        {
            Id = id,
            Gate = Gate(PassivePresence.LivingActive),
            Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
            Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.TargetHealthAtMost, Subject = ConditionSubject.Owner, Threshold = 3999 } },
            Modifiers = { StatMod(StatId.Attack, ModifierOperation.PercentOfBase, 3000) }
        };

        private static PassiveCommandDefinition ExecOp(CardEffectOperationDefinition op) =>
            new() { Kind = PassiveCommandKind.ExecuteEffect, Amount = 1, Effect = op };

        private static StatModifierDefinition StatMod(StatId stat, ModifierOperation op, int amount) =>
            new() { Target = ModifierTarget.Stat, Stat = stat, Operation = op, Amount = amount };

        private static StatModifierDefinition BundleMod(StatBundleKind bundle, int amount) =>
            new() { Target = ModifierTarget.StatBundle, Bundle = bundle, Operation = ModifierOperation.PercentOfBase, Amount = amount };

        private static StatModifierDefinition DmgTakenMod(int amount) =>
            new() { Target = ModifierTarget.DamageTaken, Operation = ModifierOperation.PercentagePoints, Amount = amount };

        private static StatModifierDefinition DefToAtkMod(int coeffBp) => new()
        {
            Target = ModifierTarget.Stat,
            Stat = StatId.Attack,
            Operation = ModifierOperation.Flat,
            Amount = 0,
            AdditiveSourceStat = StatId.Defense,
            AdditiveSourceStatCoefficientBp = coeffBp
        };

        private static DamageAttackDefinition HitAnim(int hits, HitReaction reaction = HitReaction.Hit) =>
            new() { HitCount = hits, Range = AttackRange.Close, Reaction = reaction, ReactionTiming = HitReactionTiming.LastHit };

        private static AuthoredDescription Wording(string text) => new() { Text = text, AutoHighlight = false, AutomaticKeywords = true };

        private static CardEffectStep Step(CardEffectTiming timing, EffectOperationDefinition op) => new() { Timing = timing, Effect = op };

        private static EffectDefinition AttackWithSteps(string eid, int coeffBp, EffectTargetScope scope, DamageAttackDefinition anim, string keywordId, params CardEffectStep[] steps)
        {
            var eff = new EffectDefinition
            {
                Id = eid,
                Kind = EffectKind.Damage,
                Target = scope,
                CoefficientBp = coeffBp,
                KeywordId = keywordId,
                Attack = anim?.Clone() ?? new DamageAttackDefinition()
            };
            if (steps != null) eff.Sequence.AddRange(steps);
            return eff;
        }

        private static EffectOperationDefinition SelfStatus(string eid, string recipeId, string name, StatusPolarity polarity, int dur, params StatModifierDefinition[] mods) => new()
        {
            Id = eid,
            Kind = EffectKind.ApplyStatus,
            Target = EffectTargetScope.Self,
            StatusDurationOverride = dur,
            StatusRecipe = new StatusRecipeDefinition
            {
                Id = recipeId,
                NameKey = name,
                Polarity = polarity,
                Behavior = StatusBehavior.Stat,
                DefaultDuration = dur,
                Modifiers = new List<StatModifierDefinition>(mods)
            }
        };

        private static EffectOperationDefinition TargetStatus(string eid, string recipeId, string name, StatusPolarity polarity, EffectTargetScope scope, int dur, params StatModifierDefinition[] mods) => new()
        {
            Id = eid,
            Kind = EffectKind.ApplyStatus,
            Target = scope,
            StatusDurationOverride = dur,
            StatusRecipe = new StatusRecipeDefinition
            {
                Id = recipeId,
                NameKey = name,
                Polarity = polarity,
                Behavior = StatusBehavior.Stat,
                DefaultDuration = dur,
                Modifiers = new List<StatModifierDefinition>(mods)
            }
        };

        private static EffectOperationDefinition ApplyStandardStatus(string eid, string stdRecipeId, EffectTargetScope scope, int dur, int stacks = 1, int chanceBp = 10000)
        {
            var recipe = StandardEffectDatabase.CreateStatusRecipes().Find(r => r.Id == stdRecipeId)?.Clone()
                ?? throw new InvalidOperationException("Missing standard recipe: " + stdRecipeId);
            recipe.DefaultDuration = dur;
            return new EffectOperationDefinition
            {
                Id = eid,
                Kind = EffectKind.ApplyStatus,
                Target = scope,
                StatusRecipe = recipe,
                StatusDurationOverride = dur,
                StatusStackCount = stacks,
                StatusApplyChanceBp = chanceBp
            };
        }

        private static EffectOperationDefinition GaugeOp(string eid, EffectTargetScope scope, int amount) => new()
        {
            Id = eid,
            Kind = EffectKind.ChangePowerGauge,
            Target = scope,
            PowerGaugeAmount = amount
        };

        private static EffectOperationDefinition RemoveCardOp(string eid, int count, bool drainGauge) => new()
        {
            Id = eid,
            Kind = EffectKind.RemoveCard,
            Target = EffectTargetScope.SelectedEnemy,
            Magnitude = count,
            DrainGaugePerCardRemoved = drainGauge
        };

        private static EffectDefinition StanceEffect(string eid, string recipeId, string name, int dur, bool taunt, params StatModifierDefinition[] mods) => new()
        {
            Id = eid,
            Kind = EffectKind.ApplyStatus,
            Target = EffectTargetScope.Self,
            StatusDurationOverride = dur,
            StatusRecipe = new StatusRecipeDefinition
            {
                Id = recipeId,
                NameKey = name,
                Polarity = StatusPolarity.Neutral,
                Behavior = StatusBehavior.Stance | StatusBehavior.Stat | (taunt ? StatusBehavior.Taunt : StatusBehavior.None),
                Taunt = taunt,
                DefaultDuration = dur,
                Modifiers = new List<StatModifierDefinition>(mods)
            }
        };

        private static SkillDefinition MakeSkill(string charId, int slot, CardCategory rootCat, EffectTargetScope scope, DamageAttackDefinition anim,
            params (int rank, CardCategory cat, EffectDefinition effect, string descTh, string wordingEn)[] ranks)
        {
            var skill = new SkillDefinition
            {
                Id = $"{charId}.skill.{slot}",
                Slot = slot,
                Category = rootCat,
                HasAuthoredCategory = true,
                TargetScope = scope,
                DamageAnimation = anim?.Clone(),
                SourceTarget = scope.ToString(),
                SourceType = rootCat.ToString()
            };
            foreach (var r in ranks)
            {
                skill.Ranks.Add(new SkillRankDefinition
                {
                    Rank = r.rank,
                    HasCardKind = true,
                    Category = r.cat,
                    TargetScope = scope,
                    Effect = r.effect,
                    Description = r.descTh,
                    SourceDescription = r.descTh,
                    Provenance = SourceProvenance.Supplied,
                    Wording = Wording(r.wordingEn)
                });
            }
            return skill;
        }

        private static SkillDefinition MakeStanceBreakStunSkill(string charId, int slot) =>
            MakeSkill(charId, slot, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(2),
                (1, CardCategory.Attack, AttackWithSteps($"{charId}.s{slot}.r1", 15000, EffectTargetScope.SelectedEnemy, HitAnim(2), null),
                    "ทำดาเมจ 150%",
                    "Inflict damage equal to <color=#FBBF24><b>150%</b></color> of Attack on one enemy."),
                (2, CardCategory.AttackDebuff, AttackWithSteps($"{charId}.s{slot}.r2", 15000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.Damaging, new EffectOperationDefinition { Id = $"{charId}.s{slot}.cancel", Kind = EffectKind.RemoveStance, Target = EffectTargetScope.SelectedEnemy }),
                    Step(CardEffectTiming.AfterDamage, ApplyStandardStatus($"{charId}.s{slot}.stun", "status.debuff.stun", EffectTargetScope.SelectedEnemy, 1))),
                    "ถอนตั้งท่า ทำดาเมจ 150% สตั้น 1 เทิร์น",
                    "Cancel Stances, inflict damage equal to <color=#FBBF24><b>150%</b></color> of Attack on one enemy, and <color=#38BDF8><b>Stun</b></color> for <color=#FBBF24><b>1 turn</b></color>."),
                (3, CardCategory.AttackDebuff, AttackWithSteps($"{charId}.s{slot}.r3", 25000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.Damaging, new EffectOperationDefinition { Id = $"{charId}.s{slot}.cancel", Kind = EffectKind.RemoveStance, Target = EffectTargetScope.SelectedEnemy }),
                    Step(CardEffectTiming.AfterDamage, ApplyStandardStatus($"{charId}.s{slot}.stun", "status.debuff.stun", EffectTargetScope.SelectedEnemy, 2))),
                    "ถอนตั้งท่า ทำดาเมจ 250% สตั้น 2 เทิร์น",
                    "Cancel Stances, inflict damage equal to <color=#FBBF24><b>250%</b></color> of Attack on one enemy, and <color=#38BDF8><b>Stun</b></color> for <color=#FBBF24><b>2 turns</b></color>."));

        private static SkillDefinition MakeDispelConfusionSkill(string charId, int slot) =>
            MakeSkill(charId, slot, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(2),
                (1, CardCategory.Attack, AttackWithSteps($"{charId}.s{slot}.r1", 15000, EffectTargetScope.SelectedEnemy, HitAnim(2), null),
                    "ทำดาเมจ 150%",
                    "Inflict damage equal to <color=#FBBF24><b>150%</b></color> of Attack on one enemy."),
                (2, CardCategory.AttackDebuff, AttackWithSteps($"{charId}.s{slot}.r2", 15000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.BeforeAction, new EffectOperationDefinition { Id = $"{charId}.s{slot}.dispel", Kind = EffectKind.RemoveBuffs, Target = EffectTargetScope.SelectedEnemy }),
                    Step(CardEffectTiming.AfterDamage, ApplyStandardStatus($"{charId}.s{slot}.conf", "status.debuff.confusion", EffectTargetScope.SelectedEnemy, 1))),
                    "ถอดบัพ ทำดาเมจ 150% ทำให้ศัตรูติดสับสน 1 เทิร์น",
                    "Remove Buffs, inflict damage equal to <color=#FBBF24><b>150%</b></color> of Attack on one enemy, and apply <color=#38BDF8><b>Confusion</b></color> for <color=#FBBF24><b>1 turn</b></color>."),
                (3, CardCategory.AttackDebuff, AttackWithSteps($"{charId}.s{slot}.r3", 25000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.BeforeAction, new EffectOperationDefinition { Id = $"{charId}.s{slot}.dispel", Kind = EffectKind.RemoveBuffs, Target = EffectTargetScope.SelectedEnemy }),
                    Step(CardEffectTiming.AfterDamage, ApplyStandardStatus($"{charId}.s{slot}.conf", "status.debuff.confusion", EffectTargetScope.SelectedEnemy, 2))),
                    "ถอดบัพ ทำดาเมจ 250% ทำให้ศัตรูติดสับสน 2 เทิร์น",
                    "Remove Buffs, inflict damage equal to <color=#FBBF24><b>250%</b></color> of Attack on one enemy, and apply <color=#38BDF8><b>Confusion</b></color> for <color=#FBBF24><b>2 turns</b></color>."));

        private static SkillDefinition MakeRecoveryDownSkill(string charId, int slot, string statusId) =>
            MakeSkill(charId, slot, CardCategory.AttackDebuff, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.AttackDebuff, AttackWithSteps($"{charId}.s{slot}.r1", 16000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, TargetStatus($"{charId}.s{slot}.rec", statusId, "Decrease Recovery",
                        StatusPolarity.Debuff, EffectTargetScope.SelectedEnemy, 2, StatMod(StatId.Recovery, ModifierOperation.PercentagePoints, -4000)))),
                    "ทำดาเมจ 160% ลดอัตราฟื้นฟูศัตรู 40% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>160%</b></color> of Attack on one enemy and decrease Recovery Rate by <color=#FBBF24><b>40%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.AttackDebuff, AttackWithSteps($"{charId}.s{slot}.r2", 24000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, TargetStatus($"{charId}.s{slot}.rec", statusId, "Decrease Recovery",
                        StatusPolarity.Debuff, EffectTargetScope.SelectedEnemy, 2, StatMod(StatId.Recovery, ModifierOperation.PercentagePoints, -6000)))),
                    "ทำดาเมจ 240% ลดอัตราฟื้นฟูศัตรู 60% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>240%</b></color> of Attack on one enemy and decrease Recovery Rate by <color=#FBBF24><b>60%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.AttackDebuff, AttackWithSteps($"{charId}.s{slot}.r3", 40000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, TargetStatus($"{charId}.s{slot}.rec", statusId, "Decrease Recovery",
                        StatusPolarity.Debuff, EffectTargetScope.SelectedEnemy, 2, StatMod(StatId.Recovery, ModifierOperation.PercentagePoints, -8000)))),
                    "ทำดาเมจ 400% ลดอัตราฟื้นฟูศัตรู 80% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>400%</b></color> of Attack on one enemy and decrease Recovery Rate by <color=#FBBF24><b>80%</b></color> for <color=#FBBF24><b>2 turns</b></color>."));

        private static void SetUltimate(CharacterDefinition c, CardCategory category, EffectTargetScope scope, DamageAttackDefinition anim,
            Func<int, (EffectDefinition effect, string descTh, string wordingEn)> tierBuilder)
        {
            c.HasUltimateCardSettings = true;
            c.UltimateCategory = category;
            c.UltimateTargetScope = scope;
            c.UltimateDamageAnimation = anim?.Clone();
            for (var tier = 0; tier < 6; tier++)
            {
                var (effect, descTh, wordingEn) = tierBuilder(tier);
                c.UltimateTiers.Add(new UltimateTierDefinition
                {
                    Tier = tier,
                    Category = category,
                    SourceLabel = $"{c.DisplayName} · Ultimate",
                    Description = descTh,
                    SourceDescription = descTh,
                    Effect = effect,
                    Provenance = SourceProvenance.Supplied,
                    Wording = Wording(wordingEn)
                });
            }
        }
    }
}
