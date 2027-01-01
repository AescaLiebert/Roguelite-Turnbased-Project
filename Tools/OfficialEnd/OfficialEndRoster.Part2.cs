using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace GenerateOfficialEnd
{
    public static partial class OfficialEndRoster
    {
        // ──────────────────────────────────────────────────────────────
        // 8. [DOA5LR] Leifang (3408, SSR, Yellow, DOA5LR)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildDoaLeifang()
        {
            var id = "fighter.official.doa5lr-leifang";
            var c = BaseChar(3408, id, "notion:2b8e1f5068f942798d8bb6a618c73956", "[DOA5LR] Leifang",
                "family.leifang", "series.doa5lr", "attribute.yellow", "rarity.ssr", "Supporter",
                new[] { "trait.women", "trait.doa" },
                Stats(3860, 495, 380, 6300, 35, 30, 15, 45, 160, 30, 35, rec: 105, blk: 15, blkp: 25, ls: 5),
                SsrGrowth(),
                "เพิ่มเบสิกเเสตทให้ทีมสีเหลือง 12%\nเมื่อจัดทีม \"DOA สีเหลือง\" ทั้งหมดจะมอบบัพ \"Tai' Chi\" กับเพื่อนร่วมทีมทั้งหมด 2 เทิร์น\n- Tai' Chi : เพิ่มป้องกันคริติคอล 5% ต่อดีบัพที่ติดอยู่กับตนเอง เมื่อบัพถูกถอนออกจะเพิ่มเจาะเกราะ 50% (ถาวร)\n[DOA: เมื่อเริ่มเกมจะมอบเเสตท \"DOA\" 3 เเสตท เพิ่มเเสตทนั้นๆ 10% หากถูกลดบางเเสตทจะนำเเสตทไปเสริมสูงสุด 3 เเสตท]",
                "Increases Basic Stats of Yellow allies by <color=#FBBF24><b>12%</b></color> (works from SUB).\nWhen all allies (including SUB) are Yellow DOA, grants <color=#38BDF8><b>Tai' Chi</b></color> to all allies for <color=#FBBF24><b>2 turns</b></color> (+5% Crit Defense per Debuff on self; when dispelled, permanently increases Pierce Rate by <color=#FBBF24><b>50%</b></color>).\n[DOA] Starts with 3 Basic Stat stacks (+10% ATK / DEF / HP), dynamically shifting stacks to fulfill reduced stats (up to +30%).",
                "[Holy Relic : เมื่อตนเองใช้การ์ดตั้งท่าจะเพิ่มดาเมจที่สร้างกับทีม 30% 2 เทิร์น (บัพเทา)]",
                passiveSourceType: "Off-Field");

            AddDoaTrait(c);

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "leifang-yellow-basic-aura",
                Gate = Gate(PassivePresence.LivingRoster),
                Targets = new PassiveTargetFilter
                {
                    Relation = PassiveRelation.Allies,
                    IncludeOwner = true,
                    IncludeReserve = true,
                    AttributeId = "attribute.yellow"
                },
                Modifiers = { BundleMod(StatBundleKind.BasicStats, 1200) }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "leifang-taichi-start",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.BattleStarted,
                Gate = Gate(PassivePresence.LivingActive),
                Conditions =
                {
                    new EffectConditionDefinition
                    {
                        Kind = EffectConditionKind.AllAlliesMatchFilter,
                        Subject = ConditionSubject.Owner,
                        RosterFilter = new PassiveTargetFilter
                        {
                            Relation = PassiveRelation.Allies,
                            IncludeOwner = true,
                            IncludeReserve = true,
                            AttributeId = "attribute.yellow",
                            TraitId = "trait.doa"
                        }
                    }
                },
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "leifang.apply-taichi",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.AllAllies,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.buff.tai-chi",
                            DurationOverride = 2,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.buff.tai-chi",
                                NameKey = "Tai' Chi",
                                Polarity = StatusPolarity.Buff,
                                Behavior = StatusBehavior.Stat,
                                Stacking = StatusStackingPolicy.RefreshDuration,
                                DurationClock = StatusDurationClock.TargetTurnStart,
                                DefaultDuration = 2,
                                Modifiers =
                                {
                                    new StatModifierDefinition
                                    {
                                        Target = ModifierTarget.Stat,
                                        Stat = StatId.CritDefense,
                                        Operation = ModifierOperation.PercentagePoints,
                                        Amount = 500,
                                        ScaleByTargetDebuffCount = true
                                    }
                                }
                            }
                        }
                    })
                }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "leifang-taichi-dispelled",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.StatusRemoved,
                Gate = Gate(PassivePresence.LivingActive),
                TargetRelation = PassiveRelation.Allies,
                EventStatusRecipeId = "status.buff.tai-chi",
                FilterRemovalReason = true,
                RemovalReason = StatusRemovalReason.Dispelled,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "leifang.taichi-pierce",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.TriggerTarget,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.increase.pierce",
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.increase.pierce",
                                NameKey = "Pierce UP",
                                Polarity = StatusPolarity.Buff,
                                Color = StatusColor.Grey,
                                Behavior = StatusBehavior.Stat,
                                Stacking = StatusStackingPolicy.RefreshStronger,
                                DurationClock = StatusDurationClock.Permanent,
                                Modifiers = { StatMod(StatId.Pierce, ModifierOperation.PercentagePoints, 5000) }
                            }
                        }
                    })
                }
            });

            // Skill 1: Single 200% / 300% / 500%, Remove Buffs (BeforeAction), Cancel Stance (Damaging).
            c.Skills.Add(MakeSkill(id, 1, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(2),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s1.r1", 20000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.BeforeAction, RemoveBuffsOp(id + ".s1.rb1", EffectTargetScope.SelectedEnemy)),
                    Step(CardEffectTiming.Damaging, RemoveStanceOp(id + ".s1.cs1", EffectTargetScope.SelectedEnemy))),
                    "ถอนบัพเเละตั้งท่า ทำดาเมจ 200%",
                    "Remove Buffs, Cancel Stances, and inflict damage equal to <color=#FBBF24><b>200%</b></color> of Attack on one enemy."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s1.r2", 30000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.BeforeAction, RemoveBuffsOp(id + ".s1.rb2", EffectTargetScope.SelectedEnemy)),
                    Step(CardEffectTiming.Damaging, RemoveStanceOp(id + ".s1.cs2", EffectTargetScope.SelectedEnemy))),
                    "ถอนบัพเเละตั้งท่า ทำดาเมจ 300%",
                    "Remove Buffs, Cancel Stances, and inflict damage equal to <color=#FBBF24><b>300%</b></color> of Attack on one enemy."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s1.r3", 50000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.BeforeAction, RemoveBuffsOp(id + ".s1.rb3", EffectTargetScope.SelectedEnemy)),
                    Step(CardEffectTiming.Damaging, RemoveStanceOp(id + ".s1.cs3", EffectTargetScope.SelectedEnemy))),
                    "ถอนบัพเเละตั้งท่า ทำดาเมจ 500%",
                    "Remove Buffs, Cancel Stances, and inflict damage equal to <color=#FBBF24><b>500%</b></color> of Attack on one enemy.")));

            // Skill 2: Counter Stance (1 use), 300% / 450% / 700%.
            EffectDefinition LeifangCounterStance(int rank, int pct) => new()
            {
                Id = $"{id}.s2.r{rank}",
                Kind = EffectKind.ApplyStatus,
                Target = EffectTargetScope.Self,
                StatusDurationOverride = 2,
                StatusRecipe = new StatusRecipeDefinition
                {
                    Id = "status.stance.counter",
                    NameKey = "Stance Counter",
                    Polarity = StatusPolarity.Neutral,
                    Behavior = StatusBehavior.Stance,
                    Stacking = StatusStackingPolicy.ReplaceAlways,
                    DurationClock = StatusDurationClock.TargetTurnStart,
                    DefaultDuration = 2,
                    Tags = new List<string> { CombatTags.Stance },
                    CounterEnabled = true,
                    CounterMaxTriggers = 1,
                    CounterCategory = CardCategory.Attack,
                    CounterTarget = EffectTargetScope.SelectedEnemy,
                    CounterEffect = new CounterEffectDefinition
                    {
                        Kind = EffectKind.Damage,
                        Target = EffectTargetScope.SelectedEnemy,
                        Scaling = StatScaling.Attack,
                        CoefficientBp = pct * 100,
                        Attack = HitAnim(2, HitReaction.KnockBack)
                    }
                }
            };

            c.Skills.Add(MakeSkill(id, 2, CardCategory.Stance, EffectTargetScope.Self, null,
                (1, CardCategory.Stance, LeifangCounterStance(1, 300),
                    "ตั้งท่าโต้กลับ 1 ครั้ง ทำดาเมจ 300% (2 เทิร์น)",
                    "Assume a Counter Stance for <color=#FBBF24><b>2 turns</b></color> (1 trigger): counterattacks for <color=#FBBF24><b>300%</b></color> of Attack."),
                (2, CardCategory.Stance, LeifangCounterStance(2, 450),
                    "ตั้งท่าโต้กลับ 1 ครั้ง ทำดาเมจ 450% (2 เทิร์น)",
                    "Assume a Counter Stance for <color=#FBBF24><b>2 turns</b></color> (1 trigger): counterattacks for <color=#FBBF24><b>450%</b></color> of Attack."),
                (3, CardCategory.Stance, LeifangCounterStance(3, 700),
                    "ตั้งท่าโต้กลับ 1 ครั้ง ทำดาเมจ 700% (2 เทิร์น)",
                    "Assume a Counter Stance for <color=#FBBF24><b>2 turns</b></color> (1 trigger): counterattacks for <color=#FBBF24><b>700%</b></color> of Attack.")));

            // Ultimate: Single 430%..630% Sever.
            SetUltimate(c, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(4, HitReaction.KnockBack), tier =>
            {
                var pct = 430 + tier * 40;
                var eff = AttackWithSteps($"{id}.ult.t{tier}", pct * 100, EffectTargetScope.SelectedEnemy, HitAnim(4, HitReaction.KnockBack), "attack.sever");
                return (eff, $"ทำดาเมจ {pct}% สะบั้น", $"Inflict <color=#38BDF8><b>Sever</b></color> damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on one enemy.");
            });

            return new RosterSpec { Slug = "doa5lr-leifang", Folder = "Official_DOA", PassiveSourceType = 2, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 9. [DOA6] Tina (3409, SSR, Yellow, DOA6)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildDoaTina()
        {
            var id = "fighter.official.doa6-tina";
            var c = BaseChar(3409, id, "notion:d073db14292443ada702f69e7d2275e1", "[DOA6] Tina",
                "family.tina", "series.doa6", "attribute.yellow", "rarity.ssr", "Attacker",
                new[] { "trait.women", "trait.doa" },
                Stats(3860, 555, 295, 5600, 50, 20, 10, 45, 165, 20, 20, rec: 100, blk: 5, blkp: 15, ls: 10),
                SsrGrowth(),
                "เมื่อตนเองโจมตีศัตรูจะไม่สามารถบล๊อกได้ เเละหากศัตรูมีบัพจะลบบัพออก 1 อันเเละเพิ่มเจาะเกราะตนเอง 40% ตามบัพที่ลบ (เฉพาะการโจมตีนั้น)\n[DOA: เมื่อเริ่มเกมจะมอบเเสตท \"DOA\" 3 เเสตท เพิ่มเเสตทนั้นๆ 10% หากถูกลดบางเเสตทจะนำเเสตทไปเสริมสูงสุด 3 เเสตท]",
                "Own attacks cannot be blocked. Before attacking, removes <color=#FBBF24><b>1</b></color> Buff from the target(s) and increases own Pierce Rate by <color=#FBBF24><b>40%</b></color> per Buff removed for that action.\n[DOA] Starts with 3 Basic Stat stacks (+10% ATK / DEF / HP), dynamically shifting stacks to fulfill reduced stats (up to +30%).",
                "[Holy Relic : [ใน PVP] เมื่อเริ่มเทิร์นตนเองครั้งเเรกจะลบบัพทีมศัตรูทั้งหมด 1 อันเเละเพิ่มความสามารถด้านพลังโจมตีทีม \"DOA สีเหลือง\" 6% (สูงสุด 18%) (ถาวร) ต่อบัพที่ลบออก]");

            AddDoaTrait(c);

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "tina-cannot-block",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.BeforeDamage,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                Commands = { new PassiveCommandDefinition { Kind = PassiveCommandKind.PreventCurrentBlock } }
            });

            static PassiveActionDefinition BuildTinaStripTree(string prefix, EffectTargetScope stripScope) => new()
            {
                Id = prefix + ".seq",
                Kind = PassiveActionKind.Sequence,
                Children =
                {
                    new PassiveActionDefinition
                    {
                        Id = prefix + ".strip",
                        Kind = PassiveActionKind.Command,
                        Commands =
                        {
                            ExecOp(new CardEffectOperationDefinition
                            {
                                Id = prefix + ".remove-buff",
                                Kind = CardEffectOperationKind.RemoveStatus,
                                Target = stripScope,
                                RemovePolarity = StatusPolarity.Buff,
                                RemoveAll = false,
                                ResultBinding = "stripped"
                            })
                        }
                    },
                    new PassiveActionDefinition
                    {
                        Id = prefix + ".branch",
                        Kind = PassiveActionKind.Branch,
                        Conditions =
                        {
                            new EffectConditionDefinition
                            {
                                Kind = EffectConditionKind.BindingValueAtLeast,
                                Subject = ConditionSubject.Owner,
                                StringValue = "stripped",
                                Threshold = 1
                            }
                        },
                        Children =
                        {
                            new PassiveActionDefinition
                            {
                                Id = prefix + ".grant-pierce",
                                Kind = PassiveActionKind.Command,
                                Commands =
                                {
                                    new PassiveCommandDefinition
                                    {
                                        Kind = PassiveCommandKind.ExecuteEffect,
                                        ValueSource = PassiveValueSource.Binding,
                                        ValueBinding = "stripped",
                                        EffectBinding = PassiveEffectBindingField.StatusStackCount,
                                        Amount = 1,
                                        Effect = new CardEffectOperationDefinition
                                        {
                                            Id = prefix + ".pierce-buff",
                                            Kind = CardEffectOperationKind.ApplyStatus,
                                            Target = EffectTargetScope.StatusOwner,
                                            Status = new StatusApplicationRecipe
                                            {
                                                StatusRecipeId = "status.increase.pierce",
                                                DurationOverride = 1,
                                                StackCount = 1,
                                                InlineRecipe = new StatusRecipeDefinition
                                                {
                                                    Id = "status.increase.pierce",
                                                    NameKey = "Pierce UP",
                                                    Polarity = StatusPolarity.Buff,
                                                    Behavior = StatusBehavior.Stat,
                                                    Stacking = StatusStackingPolicy.AddStacks,
                                                    DurationClock = StatusDurationClock.ActionEnd,
                                                    DefaultDuration = 1,
                                                    MaxStacks = 10,
                                                    Modifiers = { StatMod(StatId.Pierce, ModifierOperation.PercentagePoints, 4000) }
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            };

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "tina-strip-single",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.BeforeAction,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                CardOriginOnly = true,
                SingleTargetCardOnly = true,
                Actions = { BuildTinaStripTree("tina.st", EffectTargetScope.TriggerTarget) }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "tina-strip-aoe",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.BeforeAction,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                CardOriginOnly = true,
                FilterCategory = true,
                Category = CardCategory.Ultimate,
                Actions = { BuildTinaStripTree("tina.aoe", EffectTargetScope.AllEnemies) }
            });

            // Skill 1: Single 200% / 300% / 500%, +1 / +1 / +2 PG.
            c.Skills.Add(MakeSkill(id, 1, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(2),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s1.r1", 20000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.AfterAction, GaugeOp(id + ".s1.pg1", EffectTargetScope.Self, 1))),
                    "ทำดาเมจ 200% เพิ่มเกจ 1 จุด", "Inflict damage equal to <color=#FBBF24><b>200%</b></color> of Attack on one enemy and gain <color=#FBBF24><b>+1</b></color> Power Gauge."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s1.r2", 30000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.AfterAction, GaugeOp(id + ".s1.pg2", EffectTargetScope.Self, 1))),
                    "ทำดาเมจ 300% เพิ่มเกจ 1 จุด", "Inflict damage equal to <color=#FBBF24><b>300%</b></color> of Attack on one enemy and gain <color=#FBBF24><b>+1</b></color> Power Gauge."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s1.r3", 50000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.AfterAction, GaugeOp(id + ".s1.pg3", EffectTargetScope.Self, 2))),
                    "ทำดาเมจ 500% เพิ่มเกจ 2 จุด", "Inflict damage equal to <color=#FBBF24><b>500%</b></color> of Attack on one enemy and gain <color=#FBBF24><b>+2</b></color> Power Gauge.")));

            // Skill 2: Single 160% / 240% / 360%, Disable Attack cards 1/2/2 turns.
            c.Skills.Add(MakeSkill(id, 2, CardCategory.AttackDebuff, EffectTargetScope.SelectedEnemy, HitAnim(2),
                (1, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r1", 16000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s2.da1", "status.debuff.disable-attack", EffectTargetScope.SelectedEnemy, 1))),
                    "ทำดาเมจ 160% ห้ามศัตรูใช้การ์ดโจมตี 1 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>160%</b></color> of Attack on one enemy and <color=#38BDF8><b>Disable Attack</b></color> for <color=#FBBF24><b>1 turn</b></color>."),
                (2, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r2", 24000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s2.da2", "status.debuff.disable-attack", EffectTargetScope.SelectedEnemy, 2))),
                    "ทำดาเมจ 240% ห้ามศัตรูใช้การ์ดโจมตี 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>240%</b></color> of Attack on one enemy and <color=#38BDF8><b>Disable Attack</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r3", 36000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s2.da3", "status.debuff.disable-attack", EffectTargetScope.SelectedEnemy, 2))),
                    "ทำดาเมจ 360% ห้ามศัตรูใช้การ์ดโจมตี 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>360%</b></color> of Attack on one enemy and <color=#38BDF8><b>Disable Attack</b></color> for <color=#FBBF24><b>2 turns</b></color>.")));

            // Ultimate: BeforeAction HP-related -5%..-25%, Res -30% (+ DEF -100% at C5) 2t, then AOE 350%..500%.
            SetUltimate(c, CardCategory.AttackDebuff, EffectTargetScope.AllEnemies, HitAnim(4, HitReaction.KnockBack), tier =>
            {
                var pct = 350 + tier * 30;
                var hpDown = 5 + tier * 4;
                var mods = new List<StatModifierDefinition>
                {
                    BundleMod(StatBundleKind.HpRelated, -hpDown * 100),
                    StatMod(StatId.Resistance, ModifierOperation.PercentagePoints, -3000)
                };
                if (tier == 5) mods.Add(StatMod(StatId.Defense, ModifierOperation.PercentOfBase, -10000));
                var eff = AttackWithSteps($"{id}.ult.t{tier}", pct * 100, EffectTargetScope.AllEnemies, HitAnim(4, HitReaction.KnockBack), null,
                    Step(CardEffectTiming.BeforeAction, TargetStatus($"{id}.ult.deb{tier}", "status.debuff.stat.hp-related", "Decrease HP-Related",
                        StatusPolarity.Debuff, EffectTargetScope.AllEnemies, 2, mods.ToArray())));
                var th = tier == 5
                    ? $"ลดความสามารถด้านพลังชีวิตศัตรู {hpDown}% ลดอัตราทนทาน 30% และพลังป้องกัน 100% 2 เทิร์น ทำดาเมจ {pct}%"
                    : $"ลดความสามารถด้านพลังชีวิตศัตรู {hpDown}% ลดอัตราทนทาน 30% 2 เทิร์น ทำดาเมจ {pct}%";
                var en = tier == 5
                    ? $"Decrease all enemies' HP-related stats by <color=#FBBF24><b>{hpDown}%</b></color>, Resistance by <color=#FBBF24><b>30%</b></color>, and Defense by <color=#FBBF24><b>100%</b></color> for <color=#FBBF24><b>2 turns</b></color>, then inflict damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack."
                    : $"Decrease all enemies' HP-related stats by <color=#FBBF24><b>{hpDown}%</b></color> and Resistance by <color=#FBBF24><b>30%</b></color> for <color=#FBBF24><b>2 turns</b></color>, then inflict damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack.";
                return (eff, th, en);
            });

            return new RosterSpec { Slug = "doa6-tina", Folder = "Official_DOA", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 10. [DOA5LR] Ayane (3410, SSR, Yellow, DOA5LR)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildDoaAyane()
        {
            var id = "fighter.official.doa5lr-ayane";
            var c = BaseChar(3410, id, "notion:d9684211de7c49e995376f8a8a438c3e", "[DOA5LR] Ayane",
                "family.ayane", "series.doa5lr", "attribute.yellow", "rarity.ssr", "Supporter",
                new[] { "trait.women", "trait.doa" },
                Stats(3850, 500, 330, 5800, 40, 25, 10, 50, 160, 25, 25, rec: 105, ls: 5, evade: 0),
                SsrGrowth(),
                "เพิ่มอัตราหลบหลีกตนเอง 50% หากในเทิร์นนั้นไม่โดนดาเมจจะเพิ่มความสามารถด้านพลังโจมตีทีม 10% 2 เทิร์น\n[DOA: เมื่อเริ่มเกมจะมอบเเสตท \"DOA\" 3 เเสตท เพิ่มเเสตทนั้นๆ 10% หากถูกลดบางเเสตทจะนำเเสตทไปเสริมสูงสุด 3 เเสตท]",
                "Increases own <color=#38BDF8><b>Evade</b></color> Rate by <color=#FBBF24><b>50%</b></color> (normal Evade; cannot evade Ultimates). At the start of own turn, if not damaged during the previous enemy turn, increases all allies' Attack-related stats by <color=#FBBF24><b>10%</b></color> for <color=#FBBF24><b>2 turns</b></color>.\n[DOA] Starts with 3 Basic Stat stacks (+10% ATK / DEF / HP), dynamically shifting stacks to fulfill reduced stats (up to +30%).",
                "[Holy Relic : เมื่อเริ่มเทิร์นศัตรูครั้งเเรกจะมอบเอฟเฟ็กต์ \"หายตัว\" (HP ไม่สามารถต่ำกว่า 1 ไม่สามารถล๊อกเป้าหมายโจมตีได้เเละต้านทานดาเมจเเละดีบัพทั้งหมด) 2 เทิร์น]");

            AddDoaTrait(c);

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "ayane-evade-aura",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
                Modifiers = { StatMod(StatId.Evade, ModifierOperation.PercentagePoints, 5000) }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "ayane-undamaged-team-buff",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.TeamTurnStarted,
                Gate = Gate(PassivePresence.LivingActive),
                OwnTeamTurnOnly = true,
                Conditions =
                {
                    new EffectConditionDefinition
                    {
                        Kind = EffectConditionKind.ActorWasNotDamagedDuringPreviousEnemyTurn,
                        Subject = ConditionSubject.Owner
                    }
                },
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "ayane.team-atk-related",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.AllAllies,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.buff.stat.attack-related",
                            DurationOverride = 2,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.buff.stat.attack-related",
                                NameKey = "ATK-Related UP",
                                Polarity = StatusPolarity.Buff,
                                Behavior = StatusBehavior.Stat,
                                Stacking = StatusStackingPolicy.RefreshStronger,
                                DurationClock = StatusDurationClock.TargetTurnStart,
                                DefaultDuration = 2,
                                Modifiers = { BundleMod(StatBundleKind.AttackRelated, 1000) }
                            }
                        }
                    })
                }
            });

            // Skill 1: Single 160% / 250% / 400%, Disable Card Effects except Recovery & Stance 1/2/2 turns.
            EffectOperationDefinition DisableCardEffectsExceptOp(string eid, int dur) => new()
            {
                Id = eid,
                Kind = EffectKind.ApplyStatus,
                Target = EffectTargetScope.SelectedEnemy,
                StatusDurationOverride = dur,
                StatusRecipe = new StatusRecipeDefinition
                {
                    Id = "status.disable.card-effect",
                    NameKey = "Disable Card Effect",
                    Polarity = StatusPolarity.Debuff,
                    Behavior = StatusBehavior.Disable,
                    DisableMask = CardCategoryMask.CardEffectsExceptStanceAndRecovery,
                    Stacking = StatusStackingPolicy.RefreshDuration,
                    DurationClock = StatusDurationClock.TargetTurnEnd,
                    DefaultDuration = dur,
                    Tags = new List<string> { "disable.card-effect", "status.disable" }
                }
            };

            c.Skills.Add(MakeSkill(id, 1, CardCategory.AttackDebuff, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r1", 16000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, DisableCardEffectsExceptOp(id + ".s1.dc1", 1))),
                    "ทำดาเมจ 160% ห้ามใช้เอฟเฟคการ์ดใดๆ (ยกเว้นการ์ดฟื้นฟู, ตั้งท่า) 1 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>160%</b></color> of Attack on one enemy and <color=#38BDF8><b>Disable Card Effect</b></color> (except Recovery and Stance) for <color=#FBBF24><b>1 turn</b></color>."),
                (2, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r2", 25000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, DisableCardEffectsExceptOp(id + ".s1.dc2", 2))),
                    "ทำดาเมจ 250% ห้ามใช้เอฟเฟคการ์ดใดๆ (ยกเว้นการ์ดฟื้นฟู, ตั้งท่า) 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>250%</b></color> of Attack on one enemy and <color=#38BDF8><b>Disable Card Effect</b></color> (except Recovery and Stance) for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r3", 40000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, DisableCardEffectsExceptOp(id + ".s1.dc3", 2))),
                    "ทำดาเมจ 400% ห้ามใช้เอฟเฟคการ์ดใดๆ (ยกเว้นการ์ดฟื้นฟู, ตั้งท่า) 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>400%</b></color> of Attack on one enemy and <color=#38BDF8><b>Disable Card Effect</b></color> (except Recovery and Stance) for <color=#FBBF24><b>2 turns</b></color>.")));

            // Skill 2: Single 180% / 270% / 450%, Self DEF-related +20%/30%/40% 2t.
            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s2.r1", 18000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s2.def1", "status.buff.stat.defense-related", "DEF-Related UP", StatusPolarity.Buff, 2, BundleMod(StatBundleKind.DefenseRelated, 2000)))),
                    "ทำดาเมจ 180% เพิ่มความสามารถด้านพลังป้องกันตนเอง 20% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>180%</b></color> of Attack on one enemy and increase own Defense-related stats by <color=#FBBF24><b>20%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s2.r2", 27000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s2.def2", "status.buff.stat.defense-related", "DEF-Related UP", StatusPolarity.Buff, 2, BundleMod(StatBundleKind.DefenseRelated, 3000)))),
                    "ทำดาเมจ 270% เพิ่มความสามารถด้านพลังป้องกันตนเอง 30% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>270%</b></color> of Attack on one enemy and increase own Defense-related stats by <color=#FBBF24><b>30%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s2.r3", 45000, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s2.def3", "status.buff.stat.defense-related", "DEF-Related UP", StatusPolarity.Buff, 2, BundleMod(StatBundleKind.DefenseRelated, 4000)))),
                    "ทำดาเมจ 450% เพิ่มความสามารถด้านพลังป้องกันตนเอง 40% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>450%</b></color> of Attack on one enemy and increase own Defense-related stats by <color=#FBBF24><b>40%</b></color> for <color=#FBBF24><b>2 turns</b></color>.")));

            // Ultimate: BeforeAction Cleanse All Allies, then AOE 300%..450%.
            SetUltimate(c, CardCategory.Attack, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockBack), tier =>
            {
                var pct = 300 + tier * 30;
                var eff = AttackWithSteps($"{id}.ult.t{tier}", pct * 100, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockBack), null,
                    Step(CardEffectTiming.BeforeAction, new EffectOperationDefinition { Id = $"{id}.ult.cl{tier}", Kind = EffectKind.Cleanse, Target = EffectTargetScope.AllAllies }));
                return (eff,
                    $"ลบดีบัพทีมทั้งหมด ทำดาเมจหมู่ {pct}%",
                    $"<color=#38BDF8><b>Cleanse</b></color> all Debuffs from all allies and inflict damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on all enemies.");
            });

            return new RosterSpec { Slug = "doa5lr-ayane", Folder = "Official_DOA", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 11. [DOA5LR] Nyotengyu (3411, SSR, Red, DOA5LR)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildDoaNyotengyu()
        {
            var id = "fighter.official.doa5lr-nyotengyu";
            var c = BaseChar(3411, id, "notion:3db20d8bf9304fcbb98499d3a3ae3215", "[DOA5LR] Nyotengyu",
                "family.nyotengyu", "series.doa5lr", "attribute.red", "rarity.ssr", "Debuffer",
                new[] { "trait.women", "trait.doa" },
                Stats(3860, 520, 320, 5850, 40, 25, 10, 45, 160, 25, 25, rec: 100, blk: 5, blkp: 15, ls: 5, ctrl: 115),
                SsrGrowth(),
                "ตนเองต้านทานเลือดไหล เพิ่มดาเมจสกิลดีบัพทีม 50%\n[DOA: เมื่อเริ่มเกมจะมอบเเสตท \"DOA\" 3 เเสตท เพิ่มเเสตทนั้นๆ 10% หากถูกลดบางเเสตทจะนำเเสตทไปเสริมสูงสุด 3 เเสตท]",
                "Immune to <color=#38BDF8><b>Bleed</b></color>. Increases damage dealt by all allies' Debuff skills by <color=#FBBF24><b>50%</b></color> (works from SUB).\n[DOA] Starts with 3 Basic Stat stacks (+10% ATK / DEF / HP), dynamically shifting stacks to fulfill reduced stats (up to +30%).",
                "[Holy Relic : หากศัตรูโจมตีโดนมีใช้เอฟเฟ็กต์เลือดไหลจะสะท้อนดีบัพด้วยเลือดไหลรุนเเรง (ทำดาเมจดอท 10% ของ Max HP ลดอัตราฟื้นฟู -70%) (ดีบัพเทา) 2 เทิร์นตามจำนวนดีบัพที่ต้องการจากการโจมตีเเละตนเองจะเป็นทรหด 1 เทิร์น]",
                passiveSourceType: "Off-Field");

            AddDoaTrait(c);

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "nyotengyu-bleed-immune",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.BattleStarted,
                Gate = Gate(PassivePresence.LivingActive),
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "nyotengyu.apply-bleed-immune",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.Self,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.buff.nyotengyu-bleed-immune",
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.buff.nyotengyu-bleed-immune",
                                NameKey = "Debuff Immunity",
                                Polarity = StatusPolarity.Buff,
                                Color = StatusColor.Grey,
                                Behavior = StatusBehavior.Stat,
                                Stacking = StatusStackingPolicy.ReplaceAlways,
                                DurationClock = StatusDurationClock.Permanent,
                                ImmuneStatusTags = new List<string> { CombatTags.Bleed }
                            }
                        }
                    })
                }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "nyotengyu-team-debuff-atk-bonus",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.BeforeDamage,
                Gate = Gate(PassivePresence.LivingRoster),
                ActorRelation = PassiveRelation.Allies,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                FilterCategory = true,
                Category = CardCategory.AttackDebuff,
                Commands = { new PassiveCommandDefinition { Kind = PassiveCommandKind.IncreaseCurrentDamageDealtPercent, Amount = 5000 } }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "nyotengyu-team-debuff-pure-bonus",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.BeforeDamage,
                Gate = Gate(PassivePresence.LivingRoster),
                ActorRelation = PassiveRelation.Allies,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                FilterCategory = true,
                Category = CardCategory.Debuff,
                Commands = { new PassiveCommandDefinition { Kind = PassiveCommandKind.IncreaseCurrentDamageDealtPercent, Amount = 5000 } }
            });

            // Tengu's Poison removal burst (triggers on both expiry AND cleanse per user decision).
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "nyotengyu-tengu-poison-pop",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.StatusRemoved,
                Gate = Gate(PassivePresence.LivingRoster),
                TargetRelation = PassiveRelation.Enemies,
                EventStatusRecipeId = "status.debuff.tengu-poison",
                AllowReactionOrigin = true,
                Conditions =
                {
                    new EffectConditionDefinition { Kind = EffectConditionKind.RemovedStatusFromEffectOwner, Subject = ConditionSubject.Owner }
                },
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "nyotengyu.tengu-poison-burst",
                        Kind = CardEffectOperationKind.Damage,
                        Target = EffectTargetScope.TriggerTarget,
                        Damage = new DamageEffectRecipe
                        {
                            Family = DamageFamily.Additional,
                            StatSource = DamageStatSource.EffectOwner,
                            Scaling = StatScaling.Attack,
                            CoefficientBp = 30000
                        }
                    })
                }
            });

            // Skill 1: AOE 140% / 220% / 350%, Crit Chance & Crit Damage -40%/60%/80% 2t.
            c.Skills.Add(MakeSkill(id, 1, CardCategory.AttackDebuff, EffectTargetScope.AllEnemies, HitAnim(3),
                (1, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r1", 14000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, TargetStatus(id + ".s1.deb1", "status.decrease.crit-chance", "Decrease Crit Chance", StatusPolarity.Debuff, EffectTargetScope.AllEnemies, 2,
                        StatMod(StatId.CritChance, ModifierOperation.PercentagePoints, -4000), StatMod(StatId.CritDamage, ModifierOperation.PercentagePoints, -4000)))),
                    "ทำดาเมจหมู่ 140% ลดอัตราคริเเละคริดาเมจ 40% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>140%</b></color> of Attack on all enemies and decrease Crit Chance and Crit Damage by <color=#FBBF24><b>40%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r2", 22000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, TargetStatus(id + ".s1.deb2", "status.decrease.crit-chance", "Decrease Crit Chance", StatusPolarity.Debuff, EffectTargetScope.AllEnemies, 2,
                        StatMod(StatId.CritChance, ModifierOperation.PercentagePoints, -6000), StatMod(StatId.CritDamage, ModifierOperation.PercentagePoints, -6000)))),
                    "ทำดาเมจหมู่ 220% ลดอัตราคริเเละคริดาเมจ 60% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>220%</b></color> of Attack on all enemies and decrease Crit Chance and Crit Damage by <color=#FBBF24><b>60%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r3", 35000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, TargetStatus(id + ".s1.deb3", "status.decrease.crit-chance", "Decrease Crit Chance", StatusPolarity.Debuff, EffectTargetScope.AllEnemies, 2,
                        StatMod(StatId.CritChance, ModifierOperation.PercentagePoints, -8000), StatMod(StatId.CritDamage, ModifierOperation.PercentagePoints, -8000)))),
                    "ทำดาเมจหมู่ 350% ลดอัตราคริเเละคริดาเมจ 80% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>350%</b></color> of Attack on all enemies and decrease Crit Chance and Crit Damage by <color=#FBBF24><b>80%</b></color> for <color=#FBBF24><b>2 turns</b></color>.")));

            // Skill 2: Single 200% / 300% / 500%, Remove Buffs (BeforeAction), Cancel Stance (Damaging).
            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(2),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s2.r1", 20000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.BeforeAction, RemoveBuffsOp(id + ".s2.rb1", EffectTargetScope.SelectedEnemy)),
                    Step(CardEffectTiming.Damaging, RemoveStanceOp(id + ".s2.cs1", EffectTargetScope.SelectedEnemy))),
                    "ถอดบัพเเละตั้งท่า ทำดาเมจ 200%", "Remove Buffs, Cancel Stances, and inflict damage equal to <color=#FBBF24><b>200%</b></color> of Attack on one enemy."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s2.r2", 30000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.BeforeAction, RemoveBuffsOp(id + ".s2.rb2", EffectTargetScope.SelectedEnemy)),
                    Step(CardEffectTiming.Damaging, RemoveStanceOp(id + ".s2.cs2", EffectTargetScope.SelectedEnemy))),
                    "ถอดบัพเเละตั้งท่า ทำดาเมจ 300%", "Remove Buffs, Cancel Stances, and inflict damage equal to <color=#FBBF24><b>300%</b></color> of Attack on one enemy."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s2.r3", 50000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.BeforeAction, RemoveBuffsOp(id + ".s2.rb3", EffectTargetScope.SelectedEnemy)),
                    Step(CardEffectTiming.Damaging, RemoveStanceOp(id + ".s2.cs3", EffectTargetScope.SelectedEnemy))),
                    "ถอดบัพเเละตั้งท่า ทำดาเมจ 500%", "Remove Buffs, Cancel Stances, and inflict damage equal to <color=#FBBF24><b>500%</b></color> of Attack on one enemy.")));

            // Ultimate: AOE AttackDebuff 200%..300% + Tengu's Poison 2t.
            SetUltimate(c, CardCategory.AttackDebuff, EffectTargetScope.AllEnemies, HitAnim(4, HitReaction.KnockBack), tier =>
            {
                var pct = 200 + tier * 20;
                var eff = AttackWithSteps($"{id}.ult.t{tier}", pct * 100, EffectTargetScope.AllEnemies, HitAnim(4, HitReaction.KnockBack), null,
                    Step(CardEffectTiming.AfterAction, new EffectOperationDefinition
                    {
                        Id = $"{id}.ult.t{tier}.tengu-poison",
                        Kind = EffectKind.ApplyStatus,
                        Target = EffectTargetScope.AllEnemies,
                        StatusDurationOverride = 2,
                        StatusRecipe = new StatusRecipeDefinition
                        {
                            Id = "status.debuff.tengu-poison",
                            NameKey = "Tengu's Poison",
                            Polarity = StatusPolarity.Debuff,
                            Behavior = StatusBehavior.Disable,
                            DisableMask = CardCategoryMask.RankTwoOrThree,
                            Stacking = StatusStackingPolicy.RefreshDuration,
                            Identity = StatusIdentityScope.RecipeAndSource,
                            DurationClock = StatusDurationClock.TargetTurnEnd,
                            DefaultDuration = 2,
                            Tags = new List<string> { "disable.rank", "status.disable" }
                        }
                    }));
                return (eff,
                    $"ทำดาเมจหมู่ {pct}% ดีบัพศัตรู Tengu's Poison 2 เทิร์น",
                    $"Inflict damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on all enemies and apply <color=#38BDF8><b>Tengu's Poison</b></color> for <color=#FBBF24><b>2 turns</b></color> (disables Rank 2/3 cards; deals <color=#FBBF24><b>300%</b></color> Attack damage when removed).");
            });

            return new RosterSpec { Slug = "doa5lr-nyotengyu", Folder = "Official_DOA", PassiveSourceType = 2, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 12. [DOA5LR] Honoka (3412, SSR, Red, DOA5LR)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildDoaHonoka()
        {
            var id = "fighter.official.doa5lr-honoka";
            var c = BaseChar(3412, id, "notion:e01ec11b9c6d4417b3deff8a831d600d", "[DOA5LR] Honoka",
                "family.honoka", "series.doa5lr", "attribute.red", "rarity.ssr", "Attacker",
                new[] { "trait.women", "trait.doa" },
                Stats(3870, 520, 380, 6500, 35, 30, 15, 40, 160, 30, 30, rec: 115, blk: 15, blkp: 25, ls: 10),
                SsrGrowth(),
                "เมื่อใช้สกิล 1 จะล้างดีบัพทั้งหมดมอบบัพคุ้มกันดาเมจเพิ่มเติมเเละเพิ่มพลังโจมตี 30% 2 เทิร์น\n[DOA: เมื่อเริ่มเกมจะมอบเเสตท \"DOA\" 3 เเสตท เพิ่มเเสตทนั้นๆ 10% หากถูกลดบางเเสตทจะนำเเสตทไปเสริมสูงสุด 3 เเสตท]",
                "When using Skill 1, <color=#38BDF8><b>Cleanses</b></color> all Debuffs from self and grants Additional Damage Immunity and <color=#FBBF24><b>+30%</b></color> Attack for <color=#FBBF24><b>2 turns</b></color>.\n[DOA] Starts with 3 Basic Stat stacks (+10% ATK / DEF / HP), dynamically shifting stacks to fulfill reduced stats (up to +30%).",
                "[Holy Relic : เมื่อตนเองโจมตีจะกระจายดาเมจไปรอบข้าง 40% ของดาเมจที่ทำได้]");

            AddDoaTrait(c);

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "honoka-s1-cleanse-buff",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.BeforeAction,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                CardOriginOnly = true,
                RequiredSkillSlot = 1,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "honoka.s1-cleanse",
                        Kind = CardEffectOperationKind.Cleanse,
                        Target = EffectTargetScope.StatusOwner,
                        RemoveAll = true
                    }),
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "honoka.s1-buff",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.StatusOwner,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.buff.honoka.s1-guard",
                            DurationOverride = 2,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.buff.honoka.s1-guard",
                                NameKey = "ATK UP",
                                Polarity = StatusPolarity.Buff,
                                Behavior = StatusBehavior.Stat,
                                Stacking = StatusStackingPolicy.RefreshDuration,
                                DurationClock = StatusDurationClock.TargetTurnStart,
                                DefaultDuration = 2,
                                AdditionalDamageImmunity = true,
                                Modifiers = { StatMod(StatId.Attack, ModifierOperation.PercentOfBase, 3000) }
                            }
                        }
                    })
                }
            });

            // Skill 1: Single 160% / 240% / 360%, Remove Buffs (BeforeAction), 1/2/3x Ignite 3 turns (AfterAction).
            c.Skills.Add(MakeSkill(id, 1, CardCategory.AttackDebuff, EffectTargetScope.SelectedEnemy, HitAnim(2),
                (1, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r1", 16000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.BeforeAction, RemoveBuffsOp(id + ".s1.rb1", EffectTargetScope.SelectedEnemy)),
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s1.ig1", "status.debuff.ignite", EffectTargetScope.SelectedEnemy, 3, stacks: 1))),
                    "ถอดบัพศัตรู ทำดาเมจ 160% ติดเผาไหม้ 1 อัน 3 เทิร์น",
                    "Remove Buffs, inflict damage equal to <color=#FBBF24><b>160%</b></color> of Attack on one enemy, and apply <color=#FBBF24><b>1</b></color> <color=#38BDF8><b>Ignite</b></color> for <color=#FBBF24><b>3 turns</b></color>."),
                (2, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r2", 24000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.BeforeAction, RemoveBuffsOp(id + ".s1.rb2", EffectTargetScope.SelectedEnemy)),
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s1.ig2", "status.debuff.ignite", EffectTargetScope.SelectedEnemy, 3, stacks: 2))),
                    "ถอดบัพศัตรู ทำดาเมจ 240% ติดเผาไหม้ 2 อัน 3 เทิร์น",
                    "Remove Buffs, inflict damage equal to <color=#FBBF24><b>240%</b></color> of Attack on one enemy, and apply <color=#FBBF24><b>2</b></color> <color=#38BDF8><b>Ignite</b></color> for <color=#FBBF24><b>3 turns</b></color>."),
                (3, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r3", 36000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.BeforeAction, RemoveBuffsOp(id + ".s1.rb3", EffectTargetScope.SelectedEnemy)),
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s1.ig3", "status.debuff.ignite", EffectTargetScope.SelectedEnemy, 3, stacks: 3))),
                    "ถอดบัพศัตรู ทำดาเมจ 360% ติดเผาไหม้ 3 อัน 3 เทิร์น",
                    "Remove Buffs, inflict damage equal to <color=#FBBF24><b>360%</b></color> of Attack on one enemy, and apply <color=#FBBF24><b>3</b></color> <color=#38BDF8><b>Ignite</b></color> for <color=#FBBF24><b>3 turns</b></color>.")));

            // Skill 2: Single 180% / 270% / 450%, Self ATK +20%/35%/50% 2t.
            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(2),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s2.r1", 18000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s2.atk1", "status.increase.attack", "ATK UP", StatusPolarity.Buff, 2, StatMod(StatId.Attack, ModifierOperation.PercentOfBase, 2000)))),
                    "ทำดาเมจ 180% เพิ่มพลังโจมตีตนเอง 20% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>180%</b></color> of Attack on one enemy and increase own Attack by <color=#FBBF24><b>20%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s2.r2", 27000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s2.atk2", "status.increase.attack", "ATK UP", StatusPolarity.Buff, 2, StatMod(StatId.Attack, ModifierOperation.PercentOfBase, 3500)))),
                    "ทำดาเมจ 270% เพิ่มพลังโจมตีตนเอง 35% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>270%</b></color> of Attack on one enemy and increase own Attack by <color=#FBBF24><b>35%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s2.r3", 45000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s2.atk3", "status.increase.attack", "ATK UP", StatusPolarity.Buff, 2, StatMod(StatId.Attack, ModifierOperation.PercentOfBase, 5000)))),
                    "ทำดาเมจ 450% เพิ่มพลังโจมตีตนเอง 50% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>450%</b></color> of Attack on one enemy and increase own Attack by <color=#FBBF24><b>50%</b></color> for <color=#FBBF24><b>2 turns</b></color>.")));

            // Ultimate: Single 560%..840%, On-kill self heal 100% of damage dealt.
            SetUltimate(c, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(4, HitReaction.KnockBack), tier =>
            {
                var pct = 560 + tier * 56;
                var eff = AttackWithSteps($"{id}.ult.t{tier}", pct * 100, EffectTargetScope.SelectedEnemy, HitAnim(4, HitReaction.KnockBack), null);
                eff.OnKillSelfHealDamageDealtBp = 10000;
                return (eff,
                    $"ทำดาเมจ {pct}% หากตนเองฆ่าเป้าหมายได้จะฟื้นฟูเลือด 100% ของดาเมจที่ทำได้",
                    $"Inflict damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on one enemy. If this defeats the target, restore HP equal to <color=#79E5A2><b>100%</b></color> of damage dealt.");
            });

            return new RosterSpec { Slug = "doa5lr-honoka", Folder = "Official_DOA", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 13. [DOA5LR] Marie Rose (3413, SSR, Green, DOA5LR)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildDoaMarieRose()
        {
            var id = "fighter.official.doa5lr-marie-rose";
            var c = BaseChar(3413, id, "notion:ba4b783526e54e8898c4b3703be22c2e", "[DOA5LR] Marie Rose",
                "family.marie-rose", "series.doa5lr", "attribute.green", "rarity.ssr", "Debuffer",
                new[] { "trait.women", "trait.doa" },
                Stats(3850, 495, 370, 6100, 35, 30, 15, 45, 160, 30, 30, rec: 105, blk: 10, blkp: 20, ls: 10, evade: 10),
                SsrGrowth(),
                "ในเทิร์นศัตรู เมื่อทีมถูกโจมตีจะดีบัพเพิ่มดาเมจที่ศัตรูได้รับ 10% 2 เทิร์น เเละจะเคาเตอร์ด้วย \"สกิล 1 แรงค์ 1\" (สูงสุด 3 ครั้งต่อเทิร์น) และเพิ่มความสามารถด้านป้องกันตนเอง 5% (สูงสุด 30%)\n[DOA: เมื่อเริ่มเกมจะมอบเเสตท \"DOA\" 3 เเสตท เพิ่มเเสตทนั้นๆ 10% หากถูกลดบางเเสตทจะนำเเสตทไปเสริมสูงสุด 3 เเสตท]",
                "During the enemy turn, whenever an ally is attacked, inflicts <color=#FBBF24><b>+10%</b></color> Damage Taken on the attacker for <color=#FBBF24><b>2 turns</b></color>, counterattacks with Skill 1 Rank 1 (max <color=#FBBF24><b>3</b></color> times per turn), and permanently increases own Defense-related stats by <color=#FBBF24><b>5%</b></color> (max <color=#FBBF24><b>30%</b></color>).\n[DOA] Starts with 3 Basic Stat stacks (+10% ATK / DEF / HP), dynamically shifting stacks to fulfill reduced stats (up to +30%).",
                "[Holy Relic : เมื่อตนเองทำดาเมจได้จะฟื้นฟูเลือดตนเอง 30% ของดาเมจที่ทำได้]");

            AddDoaTrait(c);

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "marie-rose-def-related-aura",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
                Scaling = PassiveScaling.OwnerCounter,
                ScalingKey = "marie-rose.def-related",
                MaximumUnits = 6,
                Modifiers = { BundleMod(StatBundleKind.DefenseRelated, 500) }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "marie-rose-enemy-turn-counter",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.AfterAction,
                Gate = Gate(PassivePresence.LivingActive),
                EnemyTeamTurnOnly = true,
                ActorRelation = PassiveRelation.Enemies,
                TargetRelation = PassiveRelation.Allies,
                CardOriginOnly = true,
                ExcludeCounter = true,
                ExcludeUltimate = true,
                OncePerRootAction = true,
                LimitScope = PassiveLimitScope.OwnerTurn,
                MaximumActivations = 3,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "marie-rose.apply-dmg-taken",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.TriggerActor,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.increase.damage-taken",
                            DurationOverride = 2,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.increase.damage-taken",
                                NameKey = "Increase Damage Taken",
                                Polarity = StatusPolarity.Debuff,
                                Behavior = StatusBehavior.Stat,
                                Stacking = StatusStackingPolicy.RefreshStronger,
                                DurationClock = StatusDurationClock.TargetTurnEnd,
                                DefaultDuration = 2,
                                Modifiers = { DmgTakenMod(1000) }
                            }
                        }
                    }),
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "marie-rose.counter-s1",
                        Kind = CardEffectOperationKind.CastAbility,
                        Target = EffectTargetScope.TriggerActor,
                        CastMode = CastAbilityMode.OwnSkill,
                        CastSkillSlot = 1,
                        CastCardRank = 1,
                        CastDisallowNested = true,
                        CastAsCounter = true
                    }),
                    new PassiveCommandDefinition
                    {
                        Kind = PassiveCommandKind.IncrementCounter,
                        CounterKey = "marie-rose.def-related",
                        Amount = 1,
                        CounterCap = 6
                    }
                }
            });

            // Skill 1: Single 200% / 300% / 500%, +1 / +1 / +2 PG.
            c.Skills.Add(MakeSkill(id, 1, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(2),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s1.r1", 20000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.AfterAction, GaugeOp(id + ".s1.pg1", EffectTargetScope.Self, 1))),
                    "ทำดาเมจ 200% เพิ่มเกจ 1 จุด", "Inflict damage equal to <color=#FBBF24><b>200%</b></color> of Attack on one enemy and gain <color=#FBBF24><b>+1</b></color> Power Gauge."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s1.r2", 30000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.AfterAction, GaugeOp(id + ".s1.pg2", EffectTargetScope.Self, 1))),
                    "ทำดาเมจ 300% เพิ่มเกจ 1 จุด", "Inflict damage equal to <color=#FBBF24><b>300%</b></color> of Attack on one enemy and gain <color=#FBBF24><b>+1</b></color> Power Gauge."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s1.r3", 50000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.AfterAction, GaugeOp(id + ".s1.pg3", EffectTargetScope.Self, 2))),
                    "ทำดาเมจ 500% เพิ่มเกจ 2 จุด", "Inflict damage equal to <color=#FBBF24><b>500%</b></color> of Attack on one enemy and gain <color=#FBBF24><b>+2</b></color> Power Gauge.")));

            // Skill 2: Single 140% / 200% / 300%, enemy Attack-related -20%/30%/40% 2t.
            c.Skills.Add(MakeSkill(id, 2, CardCategory.AttackDebuff, EffectTargetScope.SelectedEnemy, HitAnim(2),
                (1, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r1", 14000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.AfterAction, TargetStatus(id + ".s2.ar1", "status.debuff.stat.attack-related", "Decrease ATK-Related", StatusPolarity.Debuff, EffectTargetScope.SelectedEnemy, 2, BundleMod(StatBundleKind.AttackRelated, -2000)))),
                    "ทำดาเมจ 140% ลดความสามารถด้านพลังโจมตีศัตรู 20% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>140%</b></color> of Attack on one enemy and decrease Attack-related stats by <color=#FBBF24><b>20%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r2", 20000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.AfterAction, TargetStatus(id + ".s2.ar2", "status.debuff.stat.attack-related", "Decrease ATK-Related", StatusPolarity.Debuff, EffectTargetScope.SelectedEnemy, 2, BundleMod(StatBundleKind.AttackRelated, -3000)))),
                    "ทำดาเมจ 200% ลดความสามารถด้านพลังโจมตีศัตรู 30% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>200%</b></color> of Attack on one enemy and decrease Attack-related stats by <color=#FBBF24><b>30%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.AttackDebuff, AttackWithSteps(id + ".s2.r3", 30000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.AfterAction, TargetStatus(id + ".s2.ar3", "status.debuff.stat.attack-related", "Decrease ATK-Related", StatusPolarity.Debuff, EffectTargetScope.SelectedEnemy, 2, BundleMod(StatBundleKind.AttackRelated, -4000)))),
                    "ทำดาเมจ 300% ลดความสามารถด้านพลังโจมตีศัตรู 40% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>300%</b></color> of Attack on one enemy and decrease Attack-related stats by <color=#FBBF24><b>40%</b></color> for <color=#FBBF24><b>2 turns</b></color>.")));

            // Ultimate: Single AttackDebuff 350%..500%, Remove Buffs (BeforeAction), Cancel Stance (Damaging), Stun 2t (AfterDamage).
            SetUltimate(c, CardCategory.AttackDebuff, EffectTargetScope.SelectedEnemy, HitAnim(4, HitReaction.KnockBack), tier =>
            {
                var pct = 350 + tier * 30;
                var eff = AttackWithSteps($"{id}.ult.t{tier}", pct * 100, EffectTargetScope.SelectedEnemy, HitAnim(4, HitReaction.KnockBack), null,
                    Step(CardEffectTiming.BeforeAction, RemoveBuffsOp($"{id}.ult.rb{tier}", EffectTargetScope.SelectedEnemy)),
                    Step(CardEffectTiming.Damaging, RemoveStanceOp($"{id}.ult.cs{tier}", EffectTargetScope.SelectedEnemy)),
                    Step(CardEffectTiming.AfterDamage, ApplyStandardStatus($"{id}.ult.stun{tier}", "status.debuff.stun", EffectTargetScope.SelectedEnemy, 2)));
                return (eff,
                    $"ถอดบัพ ตั้งท่า ทำดาเมจ {pct}% สตั้นศัตรู 2 เทิร์น",
                    $"Remove Buffs, Cancel Stances, inflict damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on one enemy, and <color=#38BDF8><b>Stun</b></color> for <color=#FBBF24><b>2 turns</b></color>.");
            });

            return new RosterSpec { Slug = "doa5lr-marie-rose", Folder = "Official_DOA", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 14. [DOA4] Kasumi (3414, SSR, Red, DOA4)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildDoaKasumi()
        {
            var id = "fighter.official.doa4-kasumi";
            var c = BaseChar(3414, id, "notion:aaa4225a8cb942618fc189a6f7a55bde", "[DOA4] Kasumi",
                "family.doa-kasumi", "series.doa4", "attribute.red", "rarity.ssr", "Attacker",
                new[] { "trait.women", "trait.doa" },
                Stats(3870, 560, 285, 5500, 45, 15, 10, 55, 175, 20, 20, rec: 100, ls: 10, evade: 10),
                SsrGrowth(),
                "เพิ่มดาเมจที่ตนเองทำได้ 30% เเละเพิ่มดาเมจที่ทีม \"DOA\" ทำได้ 15%\n[DOA: เมื่อเริ่มเกมจะมอบเเสตท \"DOA\" 3 เเสตท เพิ่มเเสตทนั้นๆ 10% หากถูกลดบางเเสตทจะนำเเสตทไปเสริมสูงสุด 3 เเสตท]",
                "Increases own Damage Dealt by <color=#FBBF24><b>30%</b></color> and increases DOA allies' Damage Dealt by <color=#FBBF24><b>15%</b></color> (works from SUB).\n[DOA] Starts with 3 Basic Stat stacks (+10% ATK / DEF / HP), dynamically shifting stacks to fulfill reduced stats (up to +30%).",
                "[Holy Relic : เพิ่มดาเมจที่ทีมสร้าง 20% (ได้ผลเเม้อยู่ในช่องSUB)]",
                passiveSourceType: "Off-Field");

            AddDoaTrait(c);

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "kasumi-self-dmg-aura",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
                Modifiers = { DmgDealtMod(3000) }
            });

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "kasumi-doa-team-dmg-aura",
                Gate = Gate(PassivePresence.LivingRoster),
                Targets = new PassiveTargetFilter
                {
                    Relation = PassiveRelation.Allies,
                    IncludeOwner = true,
                    IncludeReserve = true,
                    TraitId = "trait.doa"
                },
                Modifiers = { DmgDealtMod(1500) }
            });

            // Skill 1: Single 120% / 170% / 250%, Cancel Stance (Damaging), Stun 1t (R2) / 2t (R3) (AfterDamage).
            c.Skills.Add(MakeSkill(id, 1, CardCategory.AttackDebuff, EffectTargetScope.SelectedEnemy, HitAnim(2),
                (1, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r1", 12000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.Damaging, RemoveStanceOp(id + ".s1.cs1", EffectTargetScope.SelectedEnemy))),
                    "ถอดตั้งท่า ทำดาเมจ 120%", "Cancel Stances and inflict damage equal to <color=#FBBF24><b>120%</b></color> of Attack on one enemy."),
                (2, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r2", 17000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.Damaging, RemoveStanceOp(id + ".s1.cs2", EffectTargetScope.SelectedEnemy)),
                    Step(CardEffectTiming.AfterDamage, ApplyStandardStatus(id + ".s1.stun2", "status.debuff.stun", EffectTargetScope.SelectedEnemy, 1))),
                    "ถอดตั้งท่า ทำดาเมจ 170% สตั้นศัตรู 1 เทิร์น",
                    "Cancel Stances, inflict damage equal to <color=#FBBF24><b>170%</b></color> of Attack on one enemy, and <color=#38BDF8><b>Stun</b></color> for <color=#FBBF24><b>1 turn</b></color>."),
                (3, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r3", 25000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.Damaging, RemoveStanceOp(id + ".s1.cs3", EffectTargetScope.SelectedEnemy)),
                    Step(CardEffectTiming.AfterDamage, ApplyStandardStatus(id + ".s1.stun3", "status.debuff.stun", EffectTargetScope.SelectedEnemy, 2))),
                    "ถอดตั้งท่า ทำดาเมจ 250% สตั้นศัตรู 2 เทิร์น",
                    "Cancel Stances, inflict damage equal to <color=#FBBF24><b>250%</b></color> of Attack on one enemy, and <color=#38BDF8><b>Stun</b></color> for <color=#FBBF24><b>2 turns</b></color>.")));

            // Skill 2: Single 180% / 270% / 450% Breakthrough.
            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s2.r1", 18000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.breakthrough"),
                    "ทำดาเมจ 180% ทะลุทะลวง", "Inflict <color=#38BDF8><b>Breakthrough</b></color> damage equal to <color=#FBBF24><b>180%</b></color> of Attack on one enemy."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s2.r2", 27000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.breakthrough"),
                    "ทำดาเมจ 270% ทะลุทะลวง", "Inflict <color=#38BDF8><b>Breakthrough</b></color> damage equal to <color=#FBBF24><b>270%</b></color> of Attack on one enemy."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s2.r3", 45000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.breakthrough"),
                    "ทำดาเมจ 450% ทะลุทะลวง", "Inflict <color=#38BDF8><b>Breakthrough</b></color> damage equal to <color=#FBBF24><b>450%</b></color> of Attack on one enemy.")));

            // Ultimate: BeforeAction Self Attack-related +30% 3t, then Single 350%..550%.
            SetUltimate(c, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(5, HitReaction.KnockBack), tier =>
            {
                var pct = 350 + tier * 40;
                var eff = AttackWithSteps($"{id}.ult.t{tier}", pct * 100, EffectTargetScope.SelectedEnemy, HitAnim(5, HitReaction.KnockBack), null,
                    Step(CardEffectTiming.BeforeAction, SelfStatus($"{id}.ult.ar{tier}", "status.buff.stat.attack-related", "ATK-Related UP", StatusPolarity.Buff, 3, BundleMod(StatBundleKind.AttackRelated, 3000))));
                return (eff,
                    $"เพิ่มความสามารถพลังโจมตี 30% 3 เทิร์น ทำดาเมจ {pct}%",
                    $"Increase own Attack-related stats by <color=#FBBF24><b>30%</b></color> for <color=#FBBF24><b>3 turns</b></color> and inflict damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on one enemy.");
            });

            return new RosterSpec { Slug = "doa4-kasumi", Folder = "Official_DOA", PassiveSourceType = 2, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 15. K'9999 2001 (3415, SSR, Red, KOF 2001)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildK9999()
        {
            var id = "fighter.official.k9999-2001";
            var c = BaseChar(3415, id, "notion:75ebe9e9c26945768ca18d3b6eba25a4", "K'9999 2001",
                "family.k9999", "series.kof2001", "attribute.red", "rarity.ssr", "Attacker",
                new[] { "trait.male", "trait.kof", "trait.fire-elements", "trait.nests", "trait.ruler-of-the-dark" },
                Stats(3920, 580, 290, 5650, 45, 20, 10, 55, 180, 20, 20, rec: 100, ls: 10),
                SsrGrowth(),
                "เพิ่มดาเมจที่ตนเองทำได้ 30% เมื่อเกจเต็มจะฟื้นฟู HP 30% เพิ่มดาเมจที่ทำได้อีก 20%\nเมื่อเริ่มเทิร์นตนเองหากตนเองไม่ติดดีบัพใดๆ จะมอบดีบัพเผาไหม้ 1 อัน 3 เทิร์นให้ศัตรูทั้งหมด",
                "Increases own Damage Dealt by <color=#FBBF24><b>30%</b></color>. When Power Gauge is full, restores <color=#79E5A2><b>30%</b></color> Max HP and increases Damage Dealt by an additional <color=#FBBF24><b>20%</b></color>.\nAt the start of own turn, if unaffected by Debuffs, applies <color=#FBBF24><b>1</b></color> <color=#38BDF8><b>Ignite</b></color> to all enemies for <color=#FBBF24><b>3 turns</b></color>.",
                "[Holy Relic : ตนเองไม่สามารถถูกลดเเสตทได้ เมื่อทีมเนสใช้การ์ดจะเพิ่มความสามารถด้านพลังโจมตี 5% 3 เทิร์น]");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "k9999-base-dmg-aura",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
                Modifiers = { DmgDealtMod(3000) }
            });

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "k9999-full-gauge-dmg-aura",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
                Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.SourceGaugeAtLeast, Subject = ConditionSubject.Owner, Threshold = 5 } },
                Modifiers = { DmgDealtMod(2000) }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "k9999-full-gauge-heal",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.GaugeChanged,
                Gate = Gate(PassivePresence.LivingActive),
                TargetRelation = PassiveRelation.Self,
                LimitScope = PassiveLimitScope.OwnerTurn,
                MaximumActivations = 1,
                Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.TargetGaugeAtLeast, Subject = ConditionSubject.Owner, Threshold = 5 } },
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "k9999.full-gauge-heal-op",
                        Kind = CardEffectOperationKind.Heal,
                        Target = EffectTargetScope.StatusOwner,
                        Value = new EffectValueDefinition { Source = EffectValueSource.TargetMaxHealth, CoefficientBp = 3000 }
                    })
                }
            });

            // User Decision: K'9999 turn-start Ignite applies to ALL enemies for 3 turns.
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "k9999-turn-start-ignite",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.TeamTurnStarted,
                Gate = Gate(PassivePresence.LivingActive),
                OwnTeamTurnOnly = true,
                Conditions =
                {
                    new EffectConditionDefinition { Kind = EffectConditionKind.TargetHasDebuff, Subject = ConditionSubject.Owner, Threshold = 1, Negate = true }
                },
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "k9999.apply-ignite",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.AllEnemies,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.debuff.ignite",
                            DurationOverride = 3,
                            StackCount = 1
                        }
                    })
                }
            });

            // Skill 1: Single 240% / 360% / 600%; if target has Ignite -> self ATK-related +15% 4t (stackable), remove all Ignite, DEF-related -5% per Ignite removed 3t.
            EffectDefinition K9999S1(int rank, int pct) => AttackWithSteps($"{id}.s1.r{rank}", pct * 100, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                Step(CardEffectTiming.AfterAction, new EffectOperationDefinition
                {
                    Id = $"{id}.s1.r{rank}.atk-related",
                    Kind = EffectKind.ApplyStatus,
                    Target = EffectTargetScope.Self,
                    StatusDurationOverride = 4,
                    StatusStackCount = 1,
                    Conditions =
                    {
                        new EffectConditionDefinition { Kind = EffectConditionKind.TargetHasStatusTag, Subject = ConditionSubject.EventTarget, Tag = CombatTags.Ignite, Threshold = 1 }
                    },
                    StatusRecipe = new StatusRecipeDefinition
                    {
                        Id = "status.buff.stat.attack-related",
                        NameKey = "ATK-Related UP",
                        Polarity = StatusPolarity.Buff,
                        Behavior = StatusBehavior.Stat,
                        Stacking = StatusStackingPolicy.AddStacks,
                        DurationClock = StatusDurationClock.TargetTurnStart,
                        DefaultDuration = 4,
                        MaxStacks = 5,
                        Modifiers = { BundleMod(StatBundleKind.AttackRelated, 1500) }
                    }
                }),
                Step(CardEffectTiming.AfterAction, new EffectOperationDefinition
                {
                    Id = $"{id}.s1.r{rank}.strip-ignite",
                    Kind = EffectKind.RemoveDebuffs,
                    Target = EffectTargetScope.SelectedEnemy,
                    RemoveStatusTag = CombatTags.Ignite,
                    RemoveSingle = false,
                    Conditions =
                    {
                        new EffectConditionDefinition { Kind = EffectConditionKind.TargetHasStatusTag, Subject = ConditionSubject.OperationTarget, Tag = CombatTags.Ignite, Threshold = 1 }
                    }
                }),
                Step(CardEffectTiming.AfterAction, new EffectOperationDefinition
                {
                    Id = $"{id}.s1.r{rank}.def-related-down",
                    Kind = EffectKind.ApplyStatus,
                    Target = EffectTargetScope.SelectedEnemy,
                    StatusDurationOverride = 3,
                    StatusStackCount = 1,
                    ScaleStacksByRemovedCount = true,
                    UseTotalActionRemovedCount = false,
                    StatusRecipe = new StatusRecipeDefinition
                    {
                        Id = "status.debuff.stat.defense-related",
                        NameKey = "Decrease Defense-Related",
                        Polarity = StatusPolarity.Debuff,
                        Behavior = StatusBehavior.Stat,
                        Stacking = StatusStackingPolicy.AddStacks,
                        DurationClock = StatusDurationClock.TargetTurnEnd,
                        DefaultDuration = 3,
                        MaxStacks = 10,
                        Modifiers = { BundleMod(StatBundleKind.DefenseRelated, -500) }
                    }
                }));

            c.Skills.Add(MakeSkill(id, 1, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, K9999S1(1, 240),
                    "ทำดาเมจ 240% หากโจมตีศัตรูติดดีบัพเผาไหม้จะเพิ่มความสามารถด้านพลังโจมตี 15% 4 เทิร์น ลบดีบัพเผาไหม้ออกทั้งหมดเเละลดความสามารถด้านพลังป้องกันศัตรู 5% ต่อดีบัพที่ถูกลบ 3 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>240%</b></color> of Attack on one enemy. If the target has <color=#38BDF8><b>Ignite</b></color>, increase own Attack-related stats by <color=#FBBF24><b>15%</b></color> for <color=#FBBF24><b>4 turns</b></color> (stackable), remove all Ignite, and decrease target Defense-related stats by <color=#FBBF24><b>5%</b></color> per Ignite removed for <color=#FBBF24><b>3 turns</b></color>."),
                (2, CardCategory.Attack, K9999S1(2, 360),
                    "ทำดาเมจ 360% หากโจมตีศัตรูติดดีบัพเผาไหม้จะเพิ่มความสามารถด้านพลังโจมตี 15% 4 เทิร์น ลบดีบัพเผาไหม้ออกทั้งหมดเเละลดความสามารถด้านพลังป้องกันศัตรู 5% ต่อดีบัพที่ถูกลบ 3 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>360%</b></color> of Attack on one enemy. If the target has <color=#38BDF8><b>Ignite</b></color>, increase own Attack-related stats by <color=#FBBF24><b>15%</b></color> for <color=#FBBF24><b>4 turns</b></color> (stackable), remove all Ignite, and decrease target Defense-related stats by <color=#FBBF24><b>5%</b></color> per Ignite removed for <color=#FBBF24><b>3 turns</b></color>."),
                (3, CardCategory.Attack, K9999S1(3, 600),
                    "ทำดาเมจ 600% หากโจมตีศัตรูติดดีบัพเผาไหม้จะเพิ่มความสามารถด้านพลังโจมตี 15% 4 เทิร์น ลบดีบัพเผาไหม้ออกทั้งหมดเเละลดความสามารถด้านพลังป้องกันศัตรู 5% ต่อดีบัพที่ถูกลบ 3 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>600%</b></color> of Attack on one enemy. If the target has <color=#38BDF8><b>Ignite</b></color>, increase own Attack-related stats by <color=#FBBF24><b>15%</b></color> for <color=#FBBF24><b>4 turns</b></color> (stackable), remove all Ignite, and decrease target Defense-related stats by <color=#FBBF24><b>5%</b></color> per Ignite removed for <color=#FBBF24><b>3 turns</b></color>.")));

            // Skill 2: AOE 180% / 270% / 450%, Self ATK +20%/35%/50% 2t.
            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.AllEnemies, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s2.r1", 18000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s2.atk1", "status.increase.attack", "ATK UP", StatusPolarity.Buff, 2, StatMod(StatId.Attack, ModifierOperation.PercentOfBase, 2000)))),
                    "ทำดาเมจหมู่ 180% เพิ่มพลังโจมตีตนเอง 20% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>180%</b></color> of Attack on all enemies and increase own Attack by <color=#FBBF24><b>20%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s2.r2", 27000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s2.atk2", "status.increase.attack", "ATK UP", StatusPolarity.Buff, 2, StatMod(StatId.Attack, ModifierOperation.PercentOfBase, 3500)))),
                    "ทำดาเมจหมู่ 270% เพิ่มพลังโจมตีตนเอง 35% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>270%</b></color> of Attack on all enemies and increase own Attack by <color=#FBBF24><b>35%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s2.r3", 45000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s2.atk3", "status.increase.attack", "ATK UP", StatusPolarity.Buff, 2, StatMod(StatId.Attack, ModifierOperation.PercentOfBase, 5000)))),
                    "ทำดาเมจหมู่ 450% เพิ่มพลังโจมตีตนเอง 50% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>450%</b></color> of Attack on all enemies and increase own Attack by <color=#FBBF24><b>50%</b></color> for <color=#FBBF24><b>2 turns</b></color>.")));

            // Ultimate: AOE 300%..450% Shatter.
            SetUltimate(c, CardCategory.Attack, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockBack), tier =>
            {
                var pct = 300 + tier * 30;
                var eff = AttackWithSteps($"{id}.ult.t{tier}", pct * 100, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockBack), "attack.shatter");
                return (eff, $"ทำดาเมจหมู่ {pct}% บดขยี้", $"Inflict <color=#38BDF8><b>Shatter</b></color> damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on all enemies.");
            });

            return new RosterSpec { Slug = "k9999-2001", Folder = "Official_KOF", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }
    }
}
