using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace GenerateOfficialEnd
{
    public static partial class OfficialEndRoster
    {
        // ──────────────────────────────────────────────────────────────
        // 1. Venti (3401, FES, Green, Genshin Impact)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildVenti()
        {
            var id = "fighter.official.venti";
            var c = BaseChar(3401, id, "notion:3f5c743aca6c804ebbcedddbff181111", "[Genshin Impact] Venti",
                "family.venti", "series.genshin-impact", "attribute.green", "rarity.fes", "Supporter",
                new[] { "trait.male", "trait.genshin-impact", "trait.region.mondstadt", "trait.genshin-anemo" },
                Stats(3950, 525, 270, 5450, 40, 15, 10, 55, 165, 20, 20, rec: 100, ls: 5, evade: 10),
                SsrGrowth(),
                "ลด Anemo RES ศัตรู -15% และหากตนเองทำดาเมจติดคริกับศัตรูจะมอบดีบัพลด Anemo RES -15% ให้ศัตรูทั้งหมดและเพิ่ม Anemo DMG ให้ทีมทั้งหมด +20% 2 เทิร์น (จำกัด 1 ครั้งต่อเทิร์น)\nเมื่ออันติสามารถทำดาเมจติดคริได้ทำดาเมจ Anemo เพิ่มเติม 135% ของพลังโจมตีตนเอง และจะฟื้นฟูเกจให้ทีม 1 จุดและเพิ่มเกจให้ตนเอง 1 จุด\nหากจัดทีม \"Genshin Monstadt\" ทั้งหมดร่วมถึงตัว SUB จะเพิ่มเบสิกเเสตททีม +15% และลดดาเมจที่ทีมได้รับ -30%\n[Gnosis Reaction: เมื่อจัดทีมทั้งหมดเป็น \"Genshin Impact\" (ร่วมถึงSUB) ดีบัพที่เป็นดอทจะเกิดปฏิกิริยาได้]",
                "Reduces all enemies' <color=#2DD4BF><b>Anemo RES</b></color> by <color=#FBBF24><b>15%</b></color>. Upon dealing Critical damage, inflicts <color=#2DD4BF><b>Anemo RES -15%</b></color> on all enemies and grants <color=#2DD4BF><b>Anemo DMG +20%</b></color> to all allies for <color=#FBBF24><b>2 turns</b></color> (once per turn).\nWhen Ultimate deals Critical damage, deals Additional <color=#2DD4BF><b>Anemo</b></color> damage equal to <color=#FBBF24><b>135%</b></color> of Attack, grants <color=#FBBF24><b>+1</b></color> Power Gauge to all allies, and <color=#FBBF24><b>+1</b></color> Power Gauge to self.\nWhen all allies (including SUB) are from Mondstadt, increases team Basic Stats by <color=#FBBF24><b>15%</b></color> and decreases Damage Taken by <color=#FBBF24><b>30%</b></color>.",
                "[Holy Relic: ตนเองจะได้รับ Trait: Hexerei, เมื่อตนเองอันติจะเพิ่มดาเมจที่ทีมดังกล่าวสร้าง +50% 1 เทิร์น และหากตนเองสามารถทำ Swirl ได้จะทำดาเมจเป็นธาตุที่ Swirl ได้เพิ่มเติม 75% ของพลังโจมตีทุกครั้งที่ฮิตสำเร็จ]");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "venti-anemo-res-aura",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Enemies },
                Modifiers =
                {
                    new StatModifierDefinition
                    {
                        Target = ModifierTarget.ElementalResistance,
                        Element = ElementId.Anemo,
                        Operation = ModifierOperation.PercentagePoints,
                        Amount = -1500
                    }
                }
            });

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "venti-mondstadt-team-aura",
                Gate = Gate(PassivePresence.LivingRoster),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = true },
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
                            TraitId = "trait.region.mondstadt"
                        }
                    }
                },
                Modifiers =
                {
                    BundleMod(StatBundleKind.BasicStats, 1500),
                    DmgTakenMod(-3000)
                }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "venti-crit-anemo-swing",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.FinalHit,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                RequireCritical = true,
                LimitScope = PassiveLimitScope.OwnerTurn,
                MaximumActivations = 1,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "venti.apply-anemo-res-down",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.AllEnemies,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.debuff.anemo-res",
                            DurationOverride = 2,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.debuff.anemo-res",
                                NameKey = "Anemo RES",
                                Polarity = StatusPolarity.Debuff,
                                Behavior = StatusBehavior.Stat,
                                Stacking = StatusStackingPolicy.RefreshStronger,
                                DurationClock = StatusDurationClock.TargetTurnEnd,
                                DefaultDuration = 2,
                                Modifiers =
                                {
                                    new StatModifierDefinition
                                    {
                                        Target = ModifierTarget.ElementalResistance,
                                        Element = ElementId.Anemo,
                                        Operation = ModifierOperation.PercentagePoints,
                                        Amount = -1500
                                    }
                                }
                            }
                        }
                    }),
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "venti.apply-anemo-dmg-up",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.AllAllies,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.buff.venti.anemo-dmg",
                            DurationOverride = 2,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.buff.venti.anemo-dmg",
                                NameKey = "Increase Damage Dealt",
                                Polarity = StatusPolarity.Buff,
                                Behavior = StatusBehavior.Stat,
                                Stacking = StatusStackingPolicy.RefreshStronger,
                                DurationClock = StatusDurationClock.TargetTurnStart,
                                DefaultDuration = 2,
                                Modifiers =
                                {
                                    new StatModifierDefinition
                                    {
                                        Target = ModifierTarget.ElementalDamageDealt,
                                        Element = ElementId.Anemo,
                                        Operation = ModifierOperation.PercentagePoints,
                                        Amount = 2000
                                    }
                                }
                            }
                        }
                    })
                }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "venti-ult-crit-extra-dmg",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.FinalHit,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                FilterCategory = true,
                Category = CardCategory.Ultimate,
                RequireCritical = true,
                LimitScope = PassiveLimitScope.RootActionTarget,
                MaximumActivations = 1,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "venti.ult-crit-anemo-additional",
                        Kind = CardEffectOperationKind.Damage,
                        Target = EffectTargetScope.TriggerTarget,
                        Damage = new DamageEffectRecipe
                        {
                            Family = DamageFamily.Additional,
                            DamageElement = ElementId.Anemo,
                            StatSource = DamageStatSource.EffectOwner,
                            Scaling = StatScaling.Attack,
                            CoefficientBp = 13500
                        }
                    })
                }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "venti-ult-crit-gauge",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.FinalHit,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                FilterCategory = true,
                Category = CardCategory.Ultimate,
                RequireCritical = true,
                OncePerRootAction = true,
                LimitScope = PassiveLimitScope.RootAction,
                MaximumActivations = 1,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "venti.ult-crit-team-gauge",
                        Kind = CardEffectOperationKind.ChangePowerGauge,
                        Target = EffectTargetScope.AllAllies,
                        Magnitude = 1
                    }),
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "venti.ult-crit-self-gauge",
                        Kind = CardEffectOperationKind.ChangePowerGauge,
                        Target = EffectTargetScope.Self,
                        Magnitude = 1
                    })
                }
            });

            EffectOperationDefinition RemoveCardOp(string eid, int count) => new()
            {
                Id = eid,
                Kind = EffectKind.RemoveCard,
                Target = EffectTargetScope.SelectedEnemy,
                Magnitude = count,
                DrainGaugePerCardRemoved = true
            };

            c.Skills.Add(MakeSkill(id, 1, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(2, range: AttackRange.Long),
                (1, CardCategory.Attack, ElementalAttackWithSteps(id + ".s1.r1", ElementId.Anemo, 18000, EffectTargetScope.SelectedEnemy, HitAnim(2, range: AttackRange.Long), null,
                    Step(CardEffectTiming.AfterAction, RemoveCardOp(id + ".s1.rm1", 1))),
                    "ทำดาเมจ Anemo 180% สุ่มลบการ์ดศัตรู 1 ใบและลดเกจตามการ์ดที่ลบได้",
                    "Inflict <color=#2DD4BF><b>Anemo</b></color> damage equal to <color=#FBBF24><b>180%</b></color> of Attack on one enemy, randomly remove <color=#FBBF24><b>1</b></color> card, and deplete Power Gauge per card removed."),
                (2, CardCategory.Attack, ElementalAttackWithSteps(id + ".s1.r2", ElementId.Anemo, 24000, EffectTargetScope.SelectedEnemy, HitAnim(2, range: AttackRange.Long), null,
                    Step(CardEffectTiming.AfterAction, RemoveCardOp(id + ".s1.rm2", 1))),
                    "ทำดาเมจ Anemo 240% สุ่มลบการ์ดศัตรู 1 ใบและลดเกจตามการ์ดที่ลบได้",
                    "Inflict <color=#2DD4BF><b>Anemo</b></color> damage equal to <color=#FBBF24><b>240%</b></color> of Attack on one enemy, randomly remove <color=#FBBF24><b>1</b></color> card, and deplete Power Gauge per card removed."),
                (3, CardCategory.Attack, ElementalAttackWithSteps(id + ".s1.r3", ElementId.Anemo, 36000, EffectTargetScope.SelectedEnemy, HitAnim(2, range: AttackRange.Long), null,
                    Step(CardEffectTiming.AfterAction, RemoveCardOp(id + ".s1.rm3", 2))),
                    "ทำดาเมจ Anemo 360% สุ่มลบการ์ดศัตรู 2 ใบและลดเกจตามการ์ดที่ลบได้",
                    "Inflict <color=#2DD4BF><b>Anemo</b></color> damage equal to <color=#FBBF24><b>360%</b></color> of Attack on one enemy, randomly remove <color=#FBBF24><b>2</b></color> cards, and deplete Power Gauge per card removed.")));

            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.AllEnemies, HitAnim(3, range: AttackRange.Long),
                (1, CardCategory.Attack, ElementalAttackWithSteps(id + ".s2.r1", ElementId.Anemo, 11000, EffectTargetScope.AllEnemies, HitAnim(3, range: AttackRange.Long), "attack.pierce"),
                    "ทำดาเมจ Anemo 110% เจาะเกราะ",
                    "Inflict <color=#2DD4BF><b>Anemo</b></color> <color=#38BDF8><b>Pierce</b></color> damage equal to <color=#FBBF24><b>110%</b></color> of Attack on all enemies."),
                (2, CardCategory.Attack, ElementalAttackWithSteps(id + ".s2.r2", ElementId.Anemo, 17000, EffectTargetScope.AllEnemies, HitAnim(3, range: AttackRange.Long), "attack.pierce"),
                    "ทำดาเมจ Anemo 170% เจาะเกราะ",
                    "Inflict <color=#2DD4BF><b>Anemo</b></color> <color=#38BDF8><b>Pierce</b></color> damage equal to <color=#FBBF24><b>170%</b></color> of Attack on all enemies."),
                (3, CardCategory.Attack, ElementalAttackWithSteps(id + ".s2.r3", ElementId.Anemo, 25000, EffectTargetScope.AllEnemies, HitAnim(3, range: AttackRange.Long), "attack.pierce"),
                    "ทำดาเมจ Anemo 250% เจาะเกราะ",
                    "Inflict <color=#2DD4BF><b>Anemo</b></color> <color=#38BDF8><b>Pierce</b></color> damage equal to <color=#FBBF24><b>250%</b></color> of Attack on all enemies.")));

            SetUltimate(c, CardCategory.Attack, EffectTargetScope.AllEnemies, HitAnim(5, HitReaction.KnockBack, AttackRange.Long), tier =>
            {
                var pct = 300 + tier * 40;
                var steps = tier == 5
                    ? new[] { Step(CardEffectTiming.Damaging, RemoveStanceOp(id + ".ult.cancel", EffectTargetScope.AllEnemies)) }
                    : System.Array.Empty<CardEffectStep>();
                var eff = ElementalAttackWithSteps($"{id}.ult.t{tier}", ElementId.Anemo, pct * 100, EffectTargetScope.AllEnemies,
                    HitAnim(5, HitReaction.KnockBack, AttackRange.Long), "attack.power-strike", steps);
                var th = tier == 5
                    ? $"ถอนตั้งท่าศัตรู ทำดาเมจ Anemo {pct}% กระหน่ำ"
                    : $"ทำดาเมจ Anemo {pct}% กระหน่ำ";
                var en = tier == 5
                    ? $"Cancel Stances on all enemies and inflict <color=#2DD4BF><b>Anemo</b></color> <color=#38BDF8><b>Power Strike</b></color> damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack."
                    : $"Inflict <color=#2DD4BF><b>Anemo</b></color> <color=#38BDF8><b>Power Strike</b></color> damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on all enemies.";
                return (eff, th, en);
            });

            return new RosterSpec { Slug = "venti", Folder = "Official_Genshin-Impact", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 2. Diluc (3402, SSR, Red, Genshin Impact)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildDiluc()
        {
            var id = "fighter.official.diluc";
            var c = BaseChar(3402, id, "notion:3f5c743aca6c8094a687e1d2028f0d45", "[Genshin Impact] Diluc",
                "family.diluc", "series.genshin-impact", "attribute.red", "rarity.ssr", "Attacker",
                new[] { "trait.male", "trait.genshin-impact", "trait.region.mondstadt", "trait.genshin-pyro", "trait.fire-elements" },
                Stats(3880, 540, 360, 6300, 30, 25, 10, 45, 165, 25, 25, rec: 105, blk: 10, blkp: 20, ls: 10),
                SsrGrowth(),
                "ทุกครั้งที่ตนเองทำดาเมจ Pyro จะทำดาเมจ Pyro เพิ่มเติม 30% ของพลังโจมตี\nเมื่อตนเองฆ่าศัตรูได้จะเพิ่มพลังโจมตี/พลังป้องกัน +25% (ถาวร) และฟื้นฟู HP 15%\nเมื่อตนเองถูกโจมตีจะมอบบัพ \"Final Flame\" ให้ตนเอง 2 เทิร์น (สูงสุด 3 แสตท)\n※ Final Flame: ลดดาเมจที่ได้รับ -5% และเพิ่มดาเมจ Pyro +4%\n[Gnosis Reaction: เมื่อจัดทีมทั้งหมดเป็น \"Genshin Impact\" (ร่วมถึงSUB) ดีบัพที่เป็นดอทจะเกิดปฏิกิริยาได้]",
                "Whenever dealing <color=#F97316><b>Pyro</b></color> damage, deals Additional <color=#F97316><b>Pyro</b></color> damage equal to <color=#FBBF24><b>30%</b></color> of Attack.\nUpon defeating an enemy, permanently increases Attack and Defense by <color=#FBBF24><b>25%</b></color> and restores <color=#79E5A2><b>15%</b></color> of Max HP.\nWhen attacked, grants <color=#38BDF8><b>Final Flame</b></color> to self for <color=#FBBF24><b>2 turns</b></color> (max 3 stacks: Damage Taken -5% and Pyro DMG +4% per stack).");

            static StatusRecipeDefinition FinalFlameRecipe() => new()
            {
                Id = "status.buff.final-flame",
                NameKey = "Final Flame",
                Polarity = StatusPolarity.Buff,
                Behavior = StatusBehavior.Stat,
                Stacking = StatusStackingPolicy.AddStacks,
                DurationClock = StatusDurationClock.TargetTurnStart,
                DefaultDuration = 2,
                MaxStacks = 3,
                Modifiers =
                {
                    DmgTakenMod(-500),
                    new StatModifierDefinition
                    {
                        Target = ModifierTarget.ElementalDamageDealt,
                        Element = ElementId.Pyro,
                        Operation = ModifierOperation.PercentagePoints,
                        Amount = 400
                    }
                }
            };

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "diluc-kill-stat-aura",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
                Scaling = PassiveScaling.OwnerCounter,
                ScalingKey = "diluc.kill-stacks",
                MaximumUnits = 10,
                Modifiers =
                {
                    StatMod(StatId.Attack, ModifierOperation.PercentOfBase, 2500),
                    StatMod(StatId.Defense, ModifierOperation.PercentOfBase, 2500)
                }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "diluc-pyro-extra-dmg",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.FinalHit,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                FilterDamageFamily = true,
                DamageFamily = DamageFamily.Normal,
                RequiredDamageElement = ElementId.Pyro,
                LimitScope = PassiveLimitScope.RootActionTarget,
                MaximumActivations = 1,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "diluc.pyro-additional",
                        Kind = CardEffectOperationKind.Damage,
                        Target = EffectTargetScope.TriggerTarget,
                        Damage = new DamageEffectRecipe
                        {
                            Family = DamageFamily.Additional,
                            DamageElement = ElementId.Pyro,
                            StatSource = DamageStatSource.EffectOwner,
                            Scaling = StatScaling.Attack,
                            CoefficientBp = 3000
                        }
                    })
                }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "diluc-on-kill",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.FighterDefeated,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                Commands =
                {
                    new PassiveCommandDefinition
                    {
                        Kind = PassiveCommandKind.IncrementCounter,
                        CounterKey = "diluc.kill-stacks",
                        Amount = 1,
                        CounterCap = 10
                    },
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "diluc.kill-heal",
                        Kind = CardEffectOperationKind.Heal,
                        Target = EffectTargetScope.StatusOwner,
                        Value = new EffectValueDefinition { Source = EffectValueSource.TargetMaxHealth, CoefficientBp = 1500 }
                    })
                }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "diluc-hit-final-flame",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.AfterAction,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Enemies,
                TargetRelation = PassiveRelation.Self,
                CardOriginOnly = true,
                OncePerRootAction = true,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "diluc.apply-final-flame",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.StatusOwner,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.buff.final-flame",
                            DurationOverride = 2,
                            StackCount = 1,
                            InlineRecipe = FinalFlameRecipe()
                        }
                    })
                }
            });

            // Skill 1: 240% / 360% / 600% Single Target (becomes Pyro when Pyro Infused).
            c.Skills.Add(MakeSkill(id, 1, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(2),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s1.r1", 24000, EffectTargetScope.SelectedEnemy, HitAnim(2), null),
                    "ทำดาเมจ 240%", "Inflict damage equal to <color=#FBBF24><b>240%</b></color> of Attack on one enemy."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s1.r2", 36000, EffectTargetScope.SelectedEnemy, HitAnim(2), null),
                    "ทำดาเมจ 360%", "Inflict damage equal to <color=#FBBF24><b>360%</b></color> of Attack on one enemy."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s1.r3", 60000, EffectTargetScope.SelectedEnemy, HitAnim(2), null),
                    "ทำดาเมจ 600%", "Inflict damage equal to <color=#FBBF24><b>600%</b></color> of Attack on one enemy.")));

            // Skill 2: Pyro 200% / 300% / 500%, +50% dmg per Final Flame stack, 75% chase with S2 Rank 1 (non-recursive).
            EffectDefinition DilucS2(int rank, int pct)
            {
                var batchId = $"{id}.s2.r{rank}.chase";
                var eff = ElementalAttackWithSteps($"{id}.s2.r{rank}", ElementId.Pyro, pct * 100, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.BeforeDamage, new EffectOperationDefinition
                    {
                        Id = $"{id}.s2.r{rank}.stack-bonus",
                        Kind = EffectKind.ExecuteCommand,
                        Target = EffectTargetScope.SelectedEnemy,
                        Command = new PassiveCommandDefinition
                        {
                            Kind = PassiveCommandKind.IncreaseCurrentDamageDealtPercent,
                            ValueSource = PassiveValueSource.OwnerStatusStacks,
                            ValueBinding = "status.buff.final-flame",
                            Amount = 5000
                        }
                    }),
                    Step(CardEffectTiming.AfterAction, new EffectOperationDefinition
                    {
                        Id = $"{id}.s2.r{rank}.followup",
                        Kind = EffectKind.CastAbility,
                        Target = EffectTargetScope.SelectedEnemy,
                        CastMode = CastAbilityMode.OwnSkill,
                        CastSkillSlot = 2,
                        CastCardRank = 1,
                        CastDisallowNested = true
                    }, batchId: batchId));
                eff.Batches.Add(new CardEffectBatchDefinition { Id = batchId, ApplyChanceBp = 7500 });
                return eff;
            }

            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, DilucS2(1, 200),
                    "ทำดาเมจ Pyro 200% เพิ่มดาเมจที่สร้าง +50% ต่อแสตท \"Final Flame\" ที่มี และมีโอกาส 75% ที่จะไล่โจมตีด้วยสกิล 2 แรงค์ 1",
                    "Inflict <color=#F97316><b>Pyro</b></color> damage equal to <color=#FBBF24><b>200%</b></color> of Attack on one enemy (<color=#FBBF24><b>+50%</b></color> per <color=#38BDF8><b>Final Flame</b></color> stack), with a <color=#FBBF24><b>75%</b></color> chance to follow up with Skill 2 Rank 1."),
                (2, CardCategory.Attack, DilucS2(2, 300),
                    "ทำดาเมจ Pyro 300% เพิ่มดาเมจที่สร้าง +50% ต่อแสตท \"Final Flame\" ที่มี และมีโอกาส 75% ที่จะไล่โจมตีด้วยสกิล 2 แรงค์ 1",
                    "Inflict <color=#F97316><b>Pyro</b></color> damage equal to <color=#FBBF24><b>300%</b></color> of Attack on one enemy (<color=#FBBF24><b>+50%</b></color> per <color=#38BDF8><b>Final Flame</b></color> stack), with a <color=#FBBF24><b>75%</b></color> chance to follow up with Skill 2 Rank 1."),
                (3, CardCategory.Attack, DilucS2(3, 500),
                    "ทำดาเมจ Pyro 500% เพิ่มดาเมจที่สร้าง +50% ต่อแสตท \"Final Flame\" ที่มี และมีโอกาส 75% ที่จะไล่โจมตีด้วยสกิล 2 แรงค์ 1",
                    "Inflict <color=#F97316><b>Pyro</b></color> damage equal to <color=#FBBF24><b>500%</b></color> of Attack on one enemy (<color=#FBBF24><b>+50%</b></color> per <color=#38BDF8><b>Final Flame</b></color> stack), with a <color=#FBBF24><b>75%</b></color> chance to follow up with Skill 2 Rank 1.")));

            SetUltimate(c, CardCategory.Attack, EffectTargetScope.AllEnemies, HitAnim(4, HitReaction.KnockBack), tier =>
            {
                var pct = 120 + tier * 12;
                var steps = new List<CardEffectStep>();
                if (tier == 5)
                {
                    steps.Add(Step(CardEffectTiming.BeforeAction, new EffectOperationDefinition
                    {
                        Id = $"{id}.ult.t{tier}.final-flame",
                        Kind = EffectKind.ApplyStatus,
                        Target = EffectTargetScope.Self,
                        StatusDurationOverride = 2,
                        StatusStackCount = 3,
                        StatusRecipe = FinalFlameRecipe()
                    }));
                }
                steps.Add(Step(CardEffectTiming.AfterAction, new EffectOperationDefinition
                {
                    Id = $"{id}.ult.t{tier}.pyro-infused",
                    Kind = EffectKind.ApplyStatus,
                    Target = EffectTargetScope.Self,
                    StatusDurationOverride = 3,
                    StatusRecipe = new StatusRecipeDefinition
                    {
                        Id = "status.buff.pyro-infused",
                        NameKey = "Pyro Infused",
                        Polarity = StatusPolarity.Buff,
                        Behavior = StatusBehavior.Stat,
                        Stacking = StatusStackingPolicy.RefreshDuration,
                        DurationClock = StatusDurationClock.TargetTurnStart,
                        DefaultDuration = 3,
                        DamageInfusionElement = ElementId.Pyro
                    }
                }));
                var eff = ElementalAttackWithSteps($"{id}.ult.t{tier}", ElementId.Pyro, pct * 100, EffectTargetScope.AllEnemies,
                    HitAnim(4, HitReaction.KnockBack), "attack.weakpoint", steps.ToArray());
                var th = tier == 5
                    ? $"มอบ \"Final Flame\" ให้ตนเอง 3 แสตท ทำดาเมจ Pyro {pct}% จุดอ่อน มอบ Pyro Infused ให้ตนเอง 3 เทิร์น"
                    : $"ทำดาเมจ Pyro {pct}% จุดอ่อน มอบ Pyro Infused ให้ตนเอง 3 เทิร์น";
                var en = tier == 5
                    ? $"Grant <color=#FBBF24><b>3</b></color> stacks of <color=#38BDF8><b>Final Flame</b></color> to self, inflict <color=#F97316><b>Pyro</b></color> <color=#38BDF8><b>Weakpoint</b></color> damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on all enemies, and grant <color=#F97316><b>Pyro Infused</b></color> to self for <color=#FBBF24><b>3 turns</b></color>."
                    : $"Inflict <color=#F97316><b>Pyro</b></color> <color=#38BDF8><b>Weakpoint</b></color> damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on all enemies and grant <color=#F97316><b>Pyro Infused</b></color> to self for <color=#FBBF24><b>3 turns</b></color>.";
                return (eff, th, en);
            });

            return new RosterSpec { Slug = "diluc", Folder = "Official_Genshin-Impact", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 3. Ryu (3403, SSR, Green, Street Fighter V)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildRyu()
        {
            var id = "fighter.official.ryu";
            var c = BaseChar(3403, id, "notion:1a1c743aca6c80718b9cfd3ce41824e0", "[Street Fighter V] Ryu",
                "family.ryu", "series.sfv", "attribute.green", "rarity.ssr", "Supporter",
                new[] { "trait.male", "trait.street-fighter" },
                Stats(3860, 470, 410, 6700, 25, 35, 15, 35, 150, 35, 35, rec: 110, blk: 15, blkp: 25, ls: 5),
                SsrGrowth(),
                "เพิ่มความสามารถด้านพลังชีวิตเเละความสามารถด้านพลังป้องกันทีม \"สีเขียว\" 15%\nเมื่อทำดาเมจใส่ศัตรูจะมอบบัพลดดาเมจที่ได้รับ -10% x จำนวนทีมที่มีชีวิตอยู่ 1 เทิร์น เเละเพิ่มดาเมจที่ตนเองทำได้กับศัตรูติดดีบัพ 30%\n[เมื่อทีม \"Street Fighter V\" ใช้การ์ดจะเพิ่มพลังโจมตี 20% เเละลดดาเมจดอท 30%]",
                "Increases HP-related and Defense-related stats of Green allies by <color=#FBBF24><b>15%</b></color> (works from SUB).\nUpon dealing damage, grants self a Damage Taken reduction buff of <color=#FBBF24><b>10%</b></color> per living ally for <color=#FBBF24><b>1 turn</b></color>. Increases own damage dealt against debuffed enemies by <color=#FBBF24><b>30%</b></color>.\nWhen a Street Fighter ally uses a card, grants <color=#FBBF24><b>+20%</b></color> Attack and <color=#FBBF24><b>-30%</b></color> DoT Damage Taken for <color=#FBBF24><b>2 turns</b></color>.",
                "[Holy Relic : หากจัดทีม \"สีเขียว\" ทั้งหมด (รวมถึงตำเเหน่งช่องSUB) จะเพิ่มพลังป้องกัน 50%]",
                passiveSourceType: "Off-Field");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "ryu-green-team-aura",
                Gate = Gate(PassivePresence.LivingRoster),
                Targets = new PassiveTargetFilter
                {
                    Relation = PassiveRelation.Allies,
                    IncludeOwner = true,
                    IncludeReserve = true,
                    AttributeId = "attribute.green"
                },
                Modifiers =
                {
                    BundleMod(StatBundleKind.HpRelated, 1500),
                    BundleMod(StatBundleKind.DefenseRelated, 1500)
                }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "ryu-self-dmg-taken-down",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.AfterAction,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                OncePerRootAction = true,
                Commands =
                {
                    new PassiveCommandDefinition
                    {
                        Kind = PassiveCommandKind.ExecuteEffect,
                        ValueSource = PassiveValueSource.LivingAlliesCount,
                        EffectBinding = PassiveEffectBindingField.StatusStackCount,
                        Amount = 1,
                        Effect = new CardEffectOperationDefinition
                        {
                            Id = "ryu.apply-reduce-dmg-taken",
                            Kind = CardEffectOperationKind.ApplyStatus,
                            Target = EffectTargetScope.StatusOwner,
                            Status = new StatusApplicationRecipe
                            {
                                StatusRecipeId = "status.reduce.damage-taken",
                                DurationOverride = 1,
                                StackCount = 1,
                                InlineRecipe = new StatusRecipeDefinition
                                {
                                    Id = "status.reduce.damage-taken",
                                    NameKey = "Ruduce Damage Taken",
                                    Polarity = StatusPolarity.Buff,
                                    Behavior = StatusBehavior.Stat,
                                    Stacking = StatusStackingPolicy.AddStacks,
                                    DurationClock = StatusDurationClock.TargetTurnStart,
                                    DefaultDuration = 1,
                                    MaxStacks = 4,
                                    Modifiers = { DmgTakenMod(-1000) }
                                }
                            }
                        }
                    }
                }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "ryu-vs-debuffed-bonus",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.BeforeDamage,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                Conditions =
                {
                    new EffectConditionDefinition { Kind = EffectConditionKind.TargetHasDebuff, Subject = ConditionSubject.OperationTarget, Threshold = 1 }
                },
                Commands =
                {
                    new PassiveCommandDefinition { Kind = PassiveCommandKind.IncreaseCurrentDamageDealtPercent, Amount = 3000 }
                }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "ryu-sfv-card-buff",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.BeforeAction,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Allies,
                CardOriginOnly = true,
                Conditions =
                {
                    new EffectConditionDefinition { Kind = EffectConditionKind.TargetTraitIs, Subject = ConditionSubject.Actor, StringValue = "trait.street-fighter" }
                },
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "ryu.sfv-buff",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.TriggerActor,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.buff.ryu.sfv-focus",
                            DurationOverride = 2,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.buff.ryu.sfv-focus",
                                NameKey = "ATK UP",
                                Polarity = StatusPolarity.Buff,
                                Behavior = StatusBehavior.Stat,
                                Stacking = StatusStackingPolicy.RefreshDuration,
                                DurationClock = StatusDurationClock.TargetTurnStart,
                                DefaultDuration = 2,
                                Modifiers =
                                {
                                    StatMod(StatId.Attack, ModifierOperation.PercentOfBase, 2000),
                                    DmgTakenMod(-3000, DamageFamily.DamageOverTime)
                                }
                            }
                        }
                    })
                }
            });

            // Skill 1: 100% / 140% / 200%, Cancel Stance (Damaging), Stun 1t (R2-R3, AfterDamage), Damage Taken +15%/20%/30% 2t (AfterAction).
            c.Skills.Add(MakeSkill(id, 1, CardCategory.AttackDebuff, EffectTargetScope.SelectedEnemy, HitAnim(2),
                (1, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r1", 10000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.Damaging, RemoveStanceOp(id + ".s1.cs1", EffectTargetScope.SelectedEnemy)),
                    Step(CardEffectTiming.AfterAction, TargetStatus(id + ".s1.dt1", "status.increase.damage-taken", "Increase Damage Taken", StatusPolarity.Debuff, EffectTargetScope.SelectedEnemy, 2, DmgTakenMod(1500)))),
                    "ทำดาเมจ 100% ถอนตั้งท่าและเพิ่มดาเมจที่ได้รับ 15% 2 เทิร์น",
                    "Cancel Stances and inflict damage equal to <color=#FBBF24><b>100%</b></color> of Attack on one enemy, increasing Damage Taken by <color=#FBBF24><b>15%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r2", 14000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.Damaging, RemoveStanceOp(id + ".s1.cs2", EffectTargetScope.SelectedEnemy)),
                    Step(CardEffectTiming.AfterDamage, ApplyStandardStatus(id + ".s1.stun2", "status.debuff.stun", EffectTargetScope.SelectedEnemy, 1)),
                    Step(CardEffectTiming.AfterAction, TargetStatus(id + ".s1.dt2", "status.increase.damage-taken", "Increase Damage Taken", StatusPolarity.Debuff, EffectTargetScope.SelectedEnemy, 2, DmgTakenMod(2000)))),
                    "ทำดาเมจ 140% ถอนตั้งท่า สตั้นศัตรู 1 เทิร์น และเพิ่มดาเมจที่ได้รับ 20% 2 เทิร์น",
                    "Cancel Stances, inflict damage equal to <color=#FBBF24><b>140%</b></color> of Attack, <color=#38BDF8><b>Stun</b></color> for <color=#FBBF24><b>1 turn</b></color>, and increase Damage Taken by <color=#FBBF24><b>20%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r3", 20000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.Damaging, RemoveStanceOp(id + ".s1.cs3", EffectTargetScope.SelectedEnemy)),
                    Step(CardEffectTiming.AfterDamage, ApplyStandardStatus(id + ".s1.stun3", "status.debuff.stun", EffectTargetScope.SelectedEnemy, 1)),
                    Step(CardEffectTiming.AfterAction, TargetStatus(id + ".s1.dt3", "status.increase.damage-taken", "Increase Damage Taken", StatusPolarity.Debuff, EffectTargetScope.SelectedEnemy, 2, DmgTakenMod(3000)))),
                    "ทำดาเมจ 200% ถอนตั้งท่า สตั้นศัตรู 1 เทิร์น และเพิ่มดาเมจที่ได้รับ 30% 2 เทิร์น",
                    "Cancel Stances, inflict damage equal to <color=#FBBF24><b>200%</b></color> of Attack, <color=#38BDF8><b>Stun</b></color> for <color=#FBBF24><b>1 turn</b></color>, and increase Damage Taken by <color=#FBBF24><b>30%</b></color> for <color=#FBBF24><b>2 turns</b></color>.")));

            // Skill 2: AOE Charge 130% / 195% / 325%.
            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.AllEnemies, HitAnim(3, range: AttackRange.Long),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s2.r1", 13000, EffectTargetScope.AllEnemies, HitAnim(3, range: AttackRange.Long), "attack.charge"),
                    "ทำดาเมจหมู่ 130% ปะทะ", "Inflict <color=#38BDF8><b>Charge</b></color> damage equal to <color=#FBBF24><b>130%</b></color> of Attack on all enemies."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s2.r2", 19500, EffectTargetScope.AllEnemies, HitAnim(3, range: AttackRange.Long), "attack.charge"),
                    "ทำดาเมจหมู่ 195% ปะทะ", "Inflict <color=#38BDF8><b>Charge</b></color> damage equal to <color=#FBBF24><b>195%</b></color> of Attack on all enemies."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s2.r3", 32500, EffectTargetScope.AllEnemies, HitAnim(3, range: AttackRange.Long), "attack.charge"),
                    "ทำดาเมจหมู่ 325% ปะทะ", "Inflict <color=#38BDF8><b>Charge</b></color> damage equal to <color=#FBBF24><b>325%</b></color> of Attack on all enemies.")));

            // Ultimate: Single 300%..450% + Additional 7%..12% of Target Max HP.
            SetUltimate(c, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(4, HitReaction.KnockBack), tier =>
            {
                var pct = 300 + tier * 30;
                var hpPct = 7 + tier;
                var eff = AttackWithSteps($"{id}.ult.t{tier}", pct * 100, EffectTargetScope.SelectedEnemy, HitAnim(4, HitReaction.KnockBack), null,
                    Step(CardEffectTiming.AfterDamage, new EffectOperationDefinition
                    {
                        Id = $"{id}.ult.t{tier}.maxhp",
                        Kind = EffectKind.Damage,
                        Target = EffectTargetScope.SelectedEnemy,
                        DamageRecipe = new DamageEffectRecipe
                        {
                            Family = DamageFamily.Additional,
                            StatSource = DamageStatSource.Target,
                            Scaling = StatScaling.MaxHealth,
                            CoefficientBp = hpPct * 100
                        }
                    }));
                return (eff,
                    $"ทำดาเมจ {pct}% ทำดาเมจเพิ่มเติมจาก Max HP ศัตรู {hpPct}%",
                    $"Inflict damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on one enemy and deal Additional damage equal to <color=#FBBF24><b>{hpPct}%</b></color> of target's Max HP.");
            });

            return new RosterSpec { Slug = "ryu", Folder = "Official_Street-Fighter", PassiveSourceType = 2, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 4. [Xrd] Sol Badguy (3404, SSR, Red, Guilty Gear)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildSolBadguy()
        {
            var id = "fighter.official.ggxrd-sol-badguy";
            var c = BaseChar(3404, id, "notion:f1aa3ab7731e4eadb86ae71750d2e866", "[Xrd] Sol Badguy",
                "family.sol-badguy", "series.ggxrd", "attribute.red", "rarity.ssr", "Attacker",
                new[] { "trait.male", "trait.fire-elements", "trait.guilty-gear" },
                Stats(3880, 525, 375, 6500, 35, 25, 15, 40, 160, 25, 25, rec: 105, blk: 10, blkp: 20, ls: 10),
                SsrGrowth(),
                "เพิ่มความสามารถด้านพลังโจมตีทีม \"สีเเดง\" 10%\nหากตนเองถูกโจมตีจากศัตรูที่ธาตุได้เปรียบจะเพิ่มเบสิกเเสตท 30% หากตนเองโจมตีธาตุเสียเปรียบจะทำดาเมจเพิ่มเติมจาก Max HP 8%\n[Gear Strive : เมื่อตนเองเลื่อนการ์ดหรือรวมการ์ดจะเพิ่มพลังชีวิต 4% (สูงสุด 20%)]",
                "Increases Attack-related stats of Red allies by <color=#FBBF24><b>10%</b></color> (works from SUB).\nWhen attacked by an Attribute Advantage enemy, increases own Basic Stats by <color=#FBBF24><b>30%</b></color> for that action. When attacking an Attribute Disadvantage enemy, deals Additional damage equal to <color=#FBBF24><b>8%</b></color> of target's Max HP.\n[Gear Strive] Whenever moving or merging own card, permanently increases Max HP by <color=#FBBF24><b>4%</b></color> (max <color=#FBBF24><b>20%</b></color>).",
                "[Holy Relic : ตนเองสามารถติดดีบัพได้เเค่ 1 อันเเละเพิ่มพลังโจมตี 20% เมื่อติดดีบัพ]",
                passiveSourceType: "Off-Field");

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "sol-red-team-aura",
                Gate = Gate(PassivePresence.LivingRoster),
                Targets = new PassiveTargetFilter
                {
                    Relation = PassiveRelation.Allies,
                    IncludeOwner = true,
                    IncludeReserve = true,
                    AttributeId = "attribute.red"
                },
                Modifiers = { BundleMod(StatBundleKind.AttackRelated, 1000) }
            });

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "sol-gear-strive-aura",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
                Scaling = PassiveScaling.OwnerCounter,
                ScalingKey = "sol.gear-strive",
                MaximumUnits = 5,
                Modifiers = { StatMod(StatId.MaxHealth, ModifierOperation.PercentOfBase, 400) }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "sol-advantage-basic-boost",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.BeforeDamage,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Enemies,
                TargetRelation = PassiveRelation.Self,
                Conditions =
                {
                    new EffectConditionDefinition { Kind = EffectConditionKind.ActorHasAttributeAdvantage, Subject = ConditionSubject.OperationTarget }
                },
                Commands =
                {
                    new PassiveCommandDefinition { Kind = PassiveCommandKind.IncreaseCurrentDefenderBasicStatsPercent, Amount = 3000 }
                }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "sol-disadvantage-maxhp-dmg",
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
                Conditions =
                {
                    new EffectConditionDefinition { Kind = EffectConditionKind.ActorHasAttributeDisadvantage, Subject = ConditionSubject.OperationTarget }
                },
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "sol.disadv-additional",
                        Kind = CardEffectOperationKind.Damage,
                        Target = EffectTargetScope.TriggerTarget,
                        Damage = new DamageEffectRecipe
                        {
                            Family = DamageFamily.Additional,
                            StatSource = DamageStatSource.Target,
                            Scaling = StatScaling.MaxHealth,
                            CoefficientBp = 800
                        }
                    })
                }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "sol-gear-strive-move",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.CardMoved,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                Commands =
                {
                    new PassiveCommandDefinition
                    {
                        Kind = PassiveCommandKind.IncrementCounter,
                        CounterKey = "sol.gear-strive",
                        Amount = 1,
                        CounterCap = 5
                    }
                }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "sol-gear-strive-merge",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.CardMerged,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                Commands =
                {
                    new PassiveCommandDefinition
                    {
                        Kind = PassiveCommandKind.IncrementCounter,
                        CounterKey = "sol.gear-strive",
                        Amount = 1,
                        CounterCap = 5
                    }
                }
            });

            // Skill 1 (User Decision #3): 300% (R3), Remove Buffs (BeforeAction) + 3x Ignite 3 turns (AfterAction).
            c.Skills.Add(MakeSkill(id, 1, CardCategory.AttackDebuff, EffectTargetScope.SelectedEnemy, HitAnim(2),
                (1, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r1", 15000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s1.ig1", "status.debuff.ignite", EffectTargetScope.SelectedEnemy, 3, stacks: 1))),
                    "ทำดาเมจ 150% เผาไหม้ศัตรู 1 อัน 3 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>150%</b></color> of Attack on one enemy and apply <color=#FBBF24><b>1</b></color> <color=#38BDF8><b>Ignite</b></color> for <color=#FBBF24><b>3 turns</b></color>."),
                (2, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r2", 20000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.BeforeAction, RemoveBuffsOp(id + ".s1.rb2", EffectTargetScope.SelectedEnemy)),
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s1.ig2", "status.debuff.ignite", EffectTargetScope.SelectedEnemy, 3, stacks: 2))),
                    "ถอนบัพ ทำดาเมจ 200% เผาไหม้ศัตรู 2 อัน 3 เทิร์น",
                    "Remove Buffs, inflict damage equal to <color=#FBBF24><b>200%</b></color> of Attack on one enemy, and apply <color=#FBBF24><b>2</b></color> <color=#38BDF8><b>Ignite</b></color> for <color=#FBBF24><b>3 turns</b></color>."),
                (3, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r3", 30000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.BeforeAction, RemoveBuffsOp(id + ".s1.rb3", EffectTargetScope.SelectedEnemy)),
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s1.ig3", "status.debuff.ignite", EffectTargetScope.SelectedEnemy, 3, stacks: 3))),
                    "ถอนบัพ ทำดาเมจ 300% เผาไหม้ศัตรู 3 อัน 3 เทิร์น",
                    "Remove Buffs, inflict damage equal to <color=#FBBF24><b>300%</b></color> of Attack on one enemy, and apply <color=#FBBF24><b>3</b></color> <color=#38BDF8><b>Ignite</b></color> for <color=#FBBF24><b>3 turns</b></color>.")));

            // Skill 2: 180% / 270% / 450%, Drain 1/2/3 PG.
            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(2),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s2.r1", 18000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.AfterAction, GaugeOp(id + ".s2.pg1", EffectTargetScope.SelectedEnemy, -1))),
                    "ทำดาเมจ 180% ลดเกจ 1 จุด",
                    "Inflict damage equal to <color=#FBBF24><b>180%</b></color> of Attack on one enemy and deplete <color=#FBBF24><b>1</b></color> Power Gauge."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s2.r2", 27000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.AfterAction, GaugeOp(id + ".s2.pg2", EffectTargetScope.SelectedEnemy, -2))),
                    "ทำดาเมจ 270% ลดเกจ 2 จุด",
                    "Inflict damage equal to <color=#FBBF24><b>270%</b></color> of Attack on one enemy and deplete <color=#FBBF24><b>2</b></color> Power Gauge."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s2.r3", 45000, EffectTargetScope.SelectedEnemy, HitAnim(2), null,
                    Step(CardEffectTiming.AfterAction, GaugeOp(id + ".s2.pg3", EffectTargetScope.SelectedEnemy, -3))),
                    "ทำดาเมจ 450% ลดเกจ 3 จุด",
                    "Inflict damage equal to <color=#FBBF24><b>450%</b></color> of Attack on one enemy and deplete <color=#FBBF24><b>3</b></color> Power Gauge.")));

            // Ultimate: Single 240%..390% Weakpoint.
            SetUltimate(c, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(4, HitReaction.KnockBack), tier =>
            {
                var pct = 240 + tier * 30;
                var eff = AttackWithSteps($"{id}.ult.t{tier}", pct * 100, EffectTargetScope.SelectedEnemy, HitAnim(4, HitReaction.KnockBack), "attack.weakpoint");
                return (eff, $"ทำดาเมจ {pct}% จุดอ่อน", $"Inflict <color=#38BDF8><b>Weakpoint</b></color> damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on one enemy.");
            });

            return new RosterSpec { Slug = "ggxrd-sol-badguy", Folder = "Official_Guilty-Gear", PassiveSourceType = 2, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 5. [SCIII] Taki (3405, SSR, Blue, Soul Calibur III)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildSc3Taki()
        {
            var id = "fighter.official.sciii-taki";
            var c = BaseChar(3405, id, "notion:d1af546913e54f1db4dcd7212e97bff8", "[SCIII] Taki",
                "family.taki", "series.sciii", "attribute.blue", "rarity.ssr", "Attacker",
                new[] { "trait.women", "trait.soul-calibur" },
                Stats(3850, 560, 275, 5450, 45, 15, 10, 55, 175, 15, 15, rec: 100, ls: 15, evade: 10),
                SsrGrowth(),
                "เมื่อเริ่มเทิร์นเพิ่มสามารถด้านพลังโจมตีตนเอง 10% หากจัดทีม \"สีน้ำเงิน\" (รวมถึงตำเเหน่ง SUB) (ถาวร สูงสุด 50%) เเละลดพลังโจมตีศัตรู 4% ต่อเพื่อนร่วมทีม \"สีน้ำเงิน\"\n[Soul Calibur : เพิ่มพลังชีวิตตนเอง 10% เเละป้องกันคริติคอล 10% เมื่อโจมตีจะเพิ่มพลังโจมตี 12%]",
                "At the start of own turn, if all allies (including SUB) are Blue, permanently increases own Attack-related stats by <color=#FBBF24><b>10%</b></color> (max <color=#FBBF24><b>50%</b></color>). Decreases all enemies' Attack by <color=#FBBF24><b>4%</b></color> per Blue ally.\n[Soul Calibur] Increases Max HP by <color=#FBBF24><b>10%</b></color>, Crit Defense by <color=#FBBF24><b>10%</b></color>, and Attack by <color=#FBBF24><b>12%</b></color> when attacking.",
                "[Holy Relic : เมื่อเริ่มเกมหากจัดทีม \"ธาตุสีน้ำเงิน\" ทั้งหมด (รวมถึงตำเเหน่งSUB) จะลดความสามารถด้านพลังป้องกัน -40% 3 เทิร์น (ดีบัพเทา) เเละตนเองไม่สามารถถูกดีบัพเกี่ยวการเคลื่อนไหวไม่ได้ 2 เทิร์น]");

            AddSoulCaliburTrait(c);

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "taki-blue-atk-related-aura",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
                Scaling = PassiveScaling.OwnerCounter,
                ScalingKey = "taki.blue-atk-related",
                MaximumUnits = 5,
                Modifiers = { BundleMod(StatBundleKind.AttackRelated, 1000) }
            });

            // 4 continuous roster-threshold auras for -4% enemy ATK per Blue ally (1..4).
            for (var n = 1; n <= 4; n++)
            {
                c.Passive.Auras.Add(new PassiveAuraDefinition
                {
                    Id = $"taki-enemy-atk-down-{n}",
                    Gate = Gate(PassivePresence.LivingActive),
                    Targets = new PassiveTargetFilter { Relation = PassiveRelation.Enemies },
                    RequireRoster = true,
                    RosterRequirement = new EffectConditionDefinition
                    {
                        Kind = EffectConditionKind.RosterCountAtLeast,
                        Subject = ConditionSubject.Owner,
                        Threshold = n,
                        RosterFilter = new PassiveTargetFilter
                        {
                            Relation = PassiveRelation.Allies,
                            IncludeOwner = true,
                            IncludeReserve = true,
                            AttributeId = "attribute.blue"
                        }
                    },
                    Modifiers = { StatMod(StatId.Attack, ModifierOperation.PercentOfBase, -400) }
                });
            }

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "taki-turn-start-blue-stack",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.TeamTurnStarted,
                Gate = Gate(PassivePresence.LivingActive),
                OwnTeamTurnOnly = true,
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
                            AttributeId = "attribute.blue"
                        }
                    }
                },
                Commands =
                {
                    new PassiveCommandDefinition
                    {
                        Kind = PassiveCommandKind.IncrementCounter,
                        CounterKey = "taki.blue-atk-related",
                        Amount = 1,
                        CounterCap = 5
                    }
                }
            });

            // Skill 1: AOE 110% / 160% / 230%, Infect 1/2/2t, Self Lifesteal +15%/25%/35% 2t.
            c.Skills.Add(MakeSkill(id, 1, CardCategory.AttackDebuff, EffectTargetScope.AllEnemies, HitAnim(3),
                (1, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r1", 11000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s1.inf1", "status.debuff.disable-recovery", EffectTargetScope.AllEnemies, 1)),
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s1.ls1", "status.buff.taki.lifesteal", "Increase Stats", StatusPolarity.Buff, 2, StatMod(StatId.LifeSteal, ModifierOperation.PercentagePoints, 1500)))),
                    "ทำดาเมจหมู่ 110% ติดเชื้อ 1 เทิร์น เพิ่มอัตราดูดเลือดตนเอง 15% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>110%</b></color> of Attack on all enemies, apply <color=#38BDF8><b>Infect</b></color> for <color=#FBBF24><b>1 turn</b></color>, and increase own Lifesteal by <color=#FBBF24><b>15%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r2", 16000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s1.inf2", "status.debuff.disable-recovery", EffectTargetScope.AllEnemies, 2)),
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s1.ls2", "status.buff.taki.lifesteal", "Increase Stats", StatusPolarity.Buff, 2, StatMod(StatId.LifeSteal, ModifierOperation.PercentagePoints, 2500)))),
                    "ทำดาเมจหมู่ 160% ติดเชื้อ 2 เทิร์น เพิ่มอัตราดูดเลือดตนเอง 25% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>160%</b></color> of Attack on all enemies, apply <color=#38BDF8><b>Infect</b></color> for <color=#FBBF24><b>2 turns</b></color>, and increase own Lifesteal by <color=#FBBF24><b>25%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.AttackDebuff, AttackWithSteps(id + ".s1.r3", 23000, EffectTargetScope.AllEnemies, HitAnim(3), null,
                    Step(CardEffectTiming.AfterAction, ApplyStandardStatus(id + ".s1.inf3", "status.debuff.disable-recovery", EffectTargetScope.AllEnemies, 2)),
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s1.ls3", "status.buff.taki.lifesteal", "Increase Stats", StatusPolarity.Buff, 2, StatMod(StatId.LifeSteal, ModifierOperation.PercentagePoints, 3500)))),
                    "ทำดาเมจหมู่ 230% ติดเชื้อ 2 เทิร์น เพิ่มอัตราดูดเลือดตนเอง 35% 2 เทิร์น",
                    "Inflict damage equal to <color=#FBBF24><b>230%</b></color> of Attack on all enemies, apply <color=#38BDF8><b>Infect</b></color> for <color=#FBBF24><b>2 turns</b></color>, and increase own Lifesteal by <color=#FBBF24><b>35%</b></color> for <color=#FBBF24><b>2 turns</b></color>.")));

            // Skill 2: Single 180% / 270% / 450% Clash.
            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s2.r1", 18000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.clash"),
                    "ทำดาเมจ 180% ถล่ม", "Inflict <color=#38BDF8><b>Clash</b></color> damage equal to <color=#FBBF24><b>180%</b></color> of Attack on one enemy."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s2.r2", 27000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.clash"),
                    "ทำดาเมจ 270% ถล่ม", "Inflict <color=#38BDF8><b>Clash</b></color> damage equal to <color=#FBBF24><b>270%</b></color> of Attack on one enemy."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s2.r3", 45000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.clash"),
                    "ทำดาเมจ 450% ถล่ม", "Inflict <color=#38BDF8><b>Clash</b></color> damage equal to <color=#FBBF24><b>450%</b></color> of Attack on one enemy.")));

            // Ultimate: BeforeAction Crit Chance +15%..80% 2t, then 450%..650% Flood.
            var critTiers = new[] { 15, 25, 40, 55, 65, 80 };
            SetUltimate(c, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(5, HitReaction.KnockBack), tier =>
            {
                var pct = 450 + tier * 40;
                var cc = critTiers[tier];
                var eff = AttackWithSteps($"{id}.ult.t{tier}", pct * 100, EffectTargetScope.SelectedEnemy, HitAnim(5, HitReaction.KnockBack), "attack.flood",
                    Step(CardEffectTiming.BeforeAction, SelfStatus($"{id}.ult.cc{tier}", "status.increase.crit-chance", "CRIT Chance Up", StatusPolarity.Buff, 2,
                        StatMod(StatId.CritChance, ModifierOperation.PercentagePoints, cc * 100))));
                return (eff,
                    $"เพิ่มอัตราคริติคอล {cc}% 2 เทิร์น ทำดาเมจ {pct}% ประจัญบาน",
                    $"Increase own Crit Chance by <color=#FBBF24><b>{cc}%</b></color> for <color=#FBBF24><b>2 turns</b></color> and inflict <color=#38BDF8><b>Flood</b></color> damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on one enemy.");
            });

            return new RosterSpec { Slug = "sciii-taki", Folder = "Official_Soul-Calibur", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 6. [SCIII] Sophitia (3406, SSR, Yellow, Soul Calibur III)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildSc3Sophitia()
        {
            var id = "fighter.official.sciii-sophitia";
            var c = BaseChar(3406, id, "notion:eda493ec34af4a0385da94d9d777e34c", "[SCIII] Sophitia",
                "family.sophitia", "series.sciii", "attribute.yellow", "rarity.ssr", "Supporter",
                new[] { "trait.women", "trait.soul-calibur" },
                Stats(3860, 500, 370, 6300, 35, 30, 15, 35, 150, 35, 40, rec: 115, blk: 15, blkp: 25, ls: 5),
                SsrGrowth(),
                "เมื่อเริ่มเกมจะมอบม่านป้องกันดาเมจ (จะลดดาเมจพื้นฐานที่ได้รับ 100%) ให้ทีม \"Soul Calibur\" 300% ของพลังโจมตี เมื่อโล่ป้องกันแตกจะมอบบัพเพิ่มความสามารถด้านพลังโจมตี 20% 2 เทิร์น\nหากนักสู้พวกพ้องอยู่ในสถานะโล่จะเพิ่มดาเมจที่ทำได้ 20%\n[Soul Calibur : เพิ่มพลังชีวิตตนเอง 10% เเละป้องกันคริติคอล 10% เมื่อโจมตีจะเพิ่มพลังโจมตี 12%]",
                "At Battle Start, grants a <color=#38BDF8><b>Barrier</b></color> equal to <color=#FBBF24><b>300%</b></color> of Attack to Soul Calibur allies (reduces base incoming damage by <color=#FBBF24><b>100%</b></color>, leaving only bonus/card-effect/additional damage). When the Barrier breaks, grants <color=#FBBF24><b>+20%</b></color> Attack-related stats for <color=#FBBF24><b>2 turns</b></color>.\nAllies with a Shield gain <color=#FBBF24><b>+20%</b></color> Damage Dealt.\n[Soul Calibur] Increases Max HP by <color=#FBBF24><b>10%</b></color>, Crit Defense by <color=#FBBF24><b>10%</b></color>, and Attack by <color=#FBBF24><b>12%</b></color> when attacking.",
                "[Holy Relic : หากทีมอยู่ในโล่จะเพิ่มเบสิกเเสตท 15%]");

            AddSoulCaliburTrait(c);

            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "sophitia-shield-dmg-aura",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = false },
                Conditions = { new EffectConditionDefinition { Kind = EffectConditionKind.TargetHasShield, Subject = ConditionSubject.OperationTarget } },
                Modifiers = { DmgDealtMod(2000) }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "sophitia-opening-barrier",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.BattleStarted,
                Gate = Gate(PassivePresence.LivingActive),
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "sophitia.apply-sc-barrier",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.AllAllies,
                        TargetQuery = new TargetQueryDefinition
                        {
                            BaseScope = EffectTargetScope.AllAllies,
                            Anchor = TargetQueryAnchor.Owner,
                            Limit = 4,
                            Filter = new PassiveTargetFilter
                            {
                                Relation = PassiveRelation.Allies,
                                IncludeOwner = true,
                                IncludeReserve = false,
                                TraitId = "trait.soul-calibur"
                            }
                        },
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.buff.barrier",
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.buff.barrier",
                                NameKey = "Barrier",
                                Polarity = StatusPolarity.Buff,
                                Behavior = StatusBehavior.Barrier,
                                Stacking = StatusStackingPolicy.ReplaceAlways,
                                DurationClock = StatusDurationClock.Permanent,
                                BarrierSourceStat = BarrierSourceStat.Attack,
                                BarrierCoefficientBp = 30000,
                                BaseDamageReductionBp = 10000
                            }
                        }
                    })
                }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "sophitia-barrier-broken-buff",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.StatusRemoved,
                Gate = Gate(PassivePresence.LivingActive),
                TargetRelation = PassiveRelation.Allies,
                EventStatusRecipeId = "status.buff.barrier",
                FilterRemovalReason = true,
                RemovalReason = StatusRemovalReason.Broken,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "sophitia.apply-atk-related",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.TriggerTarget,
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
                                Modifiers = { BundleMod(StatBundleKind.AttackRelated, 2000) }
                            }
                        }
                    })
                }
            });

            // Skill 1: Single 150% / 270% / 450% Pierce.
            c.Skills.Add(MakeSkill(id, 1, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s1.r1", 15000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.pierce"),
                    "ทำดาเมจ 150% เจาะเกราะ", "Inflict <color=#38BDF8><b>Pierce</b></color> damage equal to <color=#FBBF24><b>150%</b></color> of Attack on one enemy."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s1.r2", 27000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.pierce"),
                    "ทำดาเมจ 270% เจาะเกราะ", "Inflict <color=#38BDF8><b>Pierce</b></color> damage equal to <color=#FBBF24><b>270%</b></color> of Attack on one enemy."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s1.r3", 45000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.pierce"),
                    "ทำดาเมจ 450% เจาะเกราะ", "Inflict <color=#38BDF8><b>Pierce</b></color> damage equal to <color=#FBBF24><b>450%</b></color> of Attack on one enemy.")));

            // Skill 2: Cleanse All Allies + grant Crit Defense +10%/20%/30% per debuff cleansed (3 turns).
            EffectDefinition SophitiaS2(int rank, int critDefPct)
            {
                var eff = new EffectDefinition
                {
                    Id = $"{id}.s2.r{rank}",
                    Kind = EffectKind.Cleanse,
                    Target = EffectTargetScope.AllAllies
                };
                eff.Sequence.Add(Step(CardEffectTiming.AfterAction, new EffectOperationDefinition
                {
                    Id = $"{id}.s2.r{rank}.critdef",
                    Kind = EffectKind.ApplyStatus,
                    Target = EffectTargetScope.AllAllies,
                    StatusDurationOverride = 3,
                    StatusStackCount = 1,
                    ScaleStacksByRemovedCount = true,
                    UseTotalActionRemovedCount = true,
                    StatusRecipe = new StatusRecipeDefinition
                    {
                        Id = "status.buff.sophitia.crit-defense",
                        NameKey = "Increase Stats",
                        Polarity = StatusPolarity.Buff,
                        Behavior = StatusBehavior.Stat,
                        Stacking = StatusStackingPolicy.AddStacks,
                        DurationClock = StatusDurationClock.TargetTurnStart,
                        DefaultDuration = 3,
                        MaxStacks = 20,
                        Modifiers = { StatMod(StatId.CritDefense, ModifierOperation.PercentagePoints, critDefPct * 100) }
                    }
                }));
                return eff;
            }

            c.Skills.Add(MakeSkill(id, 2, CardCategory.Buff, EffectTargetScope.AllAllies, null,
                (1, CardCategory.Buff, SophitiaS2(1, 10),
                    "ล้างดีบัพทีมทั้งหมด มอบบัพเพิ่มอัตราป้องกันคริ 10% 3 เทิร์น ต่อดีบัพที่ลบ",
                    "<color=#38BDF8><b>Cleanse</b></color> all Debuffs from all allies and increase Crit Defense by <color=#FBBF24><b>10%</b></color> per Debuff removed for <color=#FBBF24><b>3 turns</b></color>."),
                (2, CardCategory.Buff, SophitiaS2(2, 20),
                    "ล้างดีบัพทีมทั้งหมด มอบบัพเพิ่มอัตราป้องกันคริ 20% 3 เทิร์น ต่อดีบัพที่ลบ",
                    "<color=#38BDF8><b>Cleanse</b></color> all Debuffs from all allies and increase Crit Defense by <color=#FBBF24><b>20%</b></color> per Debuff removed for <color=#FBBF24><b>3 turns</b></color>."),
                (3, CardCategory.Buff, SophitiaS2(3, 30),
                    "ล้างดีบัพทีมทั้งหมด มอบบัพเพิ่มอัตราป้องกันคริ 30% 3 เทิร์น ต่อดีบัพที่ลบ",
                    "<color=#38BDF8><b>Cleanse</b></color> all Debuffs from all allies and increase Crit Defense by <color=#FBBF24><b>30%</b></color> per Debuff removed for <color=#FBBF24><b>3 turns</b></color>.")));

            // Ultimate: AOE 400%..600% (+50% vs Attribute Advantage).
            SetUltimate(c, CardCategory.Attack, EffectTargetScope.AllEnemies, HitAnim(4, HitReaction.KnockBack), tier =>
            {
                var pct = 400 + tier * 40;
                var eff = AttackWithSteps($"{id}.ult.t{tier}", pct * 100, EffectTargetScope.AllEnemies, HitAnim(4, HitReaction.KnockBack), null);
                eff.AttributeAdvantageDamageBonusBp = 5000;
                return (eff,
                    $"ทำดาเมจหมู่ {pct}% หากโจมตีศัตรูที่ธาตุได้เปรียบจะเพิ่มดาเมจที่ทำได้ 50%",
                    $"Inflict damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on all enemies. Deals <color=#FBBF24><b>+50%</b></color> damage against Attribute Advantage targets.");
            });

            return new RosterSpec { Slug = "sciii-sophitia", Folder = "Official_Soul-Calibur", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }

        // ──────────────────────────────────────────────────────────────
        // 7. [SCIII] Setsuka (3407, SSR, Red, Soul Calibur III)
        // ──────────────────────────────────────────────────────────────
        private static RosterSpec BuildSc3Setsuka()
        {
            var id = "fighter.official.sciii-setsuka";
            var c = BaseChar(3407, id, "notion:affa5da85b124489b1a3f52725d9962d", "[SCIII] Setsuka",
                "family.setsuka", "series.sciii", "attribute.red", "rarity.ssr", "Attacker",
                new[] { "trait.women", "trait.soul-calibur" },
                Stats(3870, 575, 270, 5400, 40, 15, 10, 60, 185, 15, 15, rec: 100, ls: 10),
                SsrGrowth(),
                "เมื่อเริ่มเกมตนเองได้รับบัพ \"วิบัตเทพระบำ\" (บัพเทา)\n- วิบัตเทพระบำ: เมื่อตนเองทำดาเมจหรือรับดาเมจได้ครบตามขีดจำกัด (5,000 ที่ Lv.1 -> 100,000 ที่ Lv.90) จะลบบัพนี้ออกเเละได้รับ \"ดาบเกอิชา\"\n- ดาบเกอิชา: การโจมตีครั้งต่อไปจะเพิ่มความสามารถด้านพลังโจมตี 30% ทำดาเมจจริง (เพิ่มดาเมจที่ทำได้ 30% ไม่สนโล่เเละพลังป้องกันเเละอัตราลดดาเมจศัตรู) ดีบัพห้ามศัตรูเคาเตอร์หรือไล่โจมตี 1 เทิร์นเเละลบบัพนี้ ได้รับ \"วิบัตเทพระบำ\"\n[Soul Calibur : เพิ่มพลังชีวิตตนเอง 10% เเละป้องกันคริติคอล 10% เมื่อโจมตีจะเพิ่มพลังโจมตี 12%]",
                "At Battle Start, gains <color=#38BDF8><b>Calamity Dance</b></color> (Grey Buff).\n- <color=#38BDF8><b>Calamity Dance</b></color>: Upon dealing or taking cumulative damage up to the level-scaled cap (<color=#FBBF24><b>5,000</b></color> at Lv.1 -> <color=#FBBF24><b>100,000</b></color> at Lv.90), removes itself and grants <color=#38BDF8><b>Geisha Blade</b></color>.\n- <color=#38BDF8><b>Geisha Blade</b></color>: Increases Attack-related stats by <color=#FBBF24><b>30%</b></color>. Next attack deals True Damage (<color=#FBBF24><b>+30%</b></color> damage, ignoring Shield, Defense, Resistance, and damage reduction), inflicts <color=#38BDF8><b>Disable Counter & Follow-Up</b></color> for <color=#FBBF24><b>1 turn</b></color>, then removes itself and re-applies <color=#38BDF8><b>Calamity Dance</b></color>.\n[Soul Calibur] Increases Max HP by <color=#FBBF24><b>10%</b></color>, Crit Defense by <color=#FBBF24><b>10%</b></color>, and Attack by <color=#FBBF24><b>12%</b></color> when attacking.",
                "[Holy Relic : เมื่อโจมตีด้วยดาบเกอิชาจะทำดาเมจเพิ่มเติมจาก Max HP ตนเอง 20%]");

            AddSoulCaliburTrait(c);

            static LevelScaledInt CalamityCapByLevel() => new()
            {
                MinLevel = 1,
                MaxLevel = CharacterProgression.MaxLevel,
                MinValue = 5000,
                MaxValue = 100000
            };

            static StatusRecipeDefinition CalamityDanceRecipe() => new()
            {
                Id = "status.buff.setsuka-calamity",
                NameKey = "Calamity Dance",
                Polarity = StatusPolarity.Buff,
                Color = StatusColor.Grey,
                Behavior = StatusBehavior.Stat,
                Stacking = StatusStackingPolicy.ReplaceAlways,
                DurationClock = StatusDurationClock.Permanent,
                HudPresentation = new StatusHudPresentationDefinition
                {
                    Zone = PassiveHudZone.UpperSlider,
                    ColorHex = "#E11D48",
                    CounterKey = "setsuka.calamity-damage",
                    MaxValue = 100000,
                    MaxValueByLevel = CalamityCapByLevel(),
                    ShowAmountLabel = false
                }
            };

            static StatusRecipeDefinition GeishaBladeRecipe() => new()
            {
                Id = "status.buff.setsuka-geisha-blade",
                NameKey = "Geisha Blade",
                Polarity = StatusPolarity.Buff,
                Color = StatusColor.Grey,
                Behavior = StatusBehavior.Stat,
                Stacking = StatusStackingPolicy.ReplaceAlways,
                DurationClock = StatusDurationClock.Permanent,
                Modifiers = { BundleMod(StatBundleKind.AttackRelated, 3000) }
            };

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "setsuka-battle-start-calamity",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.BattleStarted,
                Gate = Gate(PassivePresence.LivingActive),
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "setsuka.grant-calamity",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.Self,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.buff.setsuka-calamity",
                            InlineRecipe = CalamityDanceRecipe()
                        }
                    })
                }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "setsuka-track-dealt",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.AfterAction,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                Conditions =
                {
                    new EffectConditionDefinition { Kind = EffectConditionKind.TargetHasRecipe, Subject = ConditionSubject.Owner, RecipeId = "status.buff.setsuka-calamity" }
                },
                Commands =
                {
                    new PassiveCommandDefinition
                    {
                        Kind = PassiveCommandKind.IncrementCounter,
                        CounterKey = "setsuka.calamity-damage",
                        ValueSource = PassiveValueSource.EventDamage,
                        Amount = 1,
                        CounterCap = 100000,
                        CounterCapByLevel = CalamityCapByLevel()
                    }
                }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "setsuka-track-taken",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.AfterAction,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Enemies,
                TargetRelation = PassiveRelation.Self,
                Conditions =
                {
                    new EffectConditionDefinition { Kind = EffectConditionKind.TargetHasRecipe, Subject = ConditionSubject.Owner, RecipeId = "status.buff.setsuka-calamity" }
                },
                Commands =
                {
                    new PassiveCommandDefinition
                    {
                        Kind = PassiveCommandKind.IncrementCounter,
                        CounterKey = "setsuka.calamity-damage",
                        ValueSource = PassiveValueSource.EventDamage,
                        Amount = 1,
                        CounterCap = 100000,
                        CounterCapByLevel = CalamityCapByLevel()
                    }
                }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "setsuka-activate-geisha",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.ResourceChanged,
                Gate = Gate(PassivePresence.LivingActive),
                EventResourceKey = "setsuka.calamity-damage",
                AllowReactionOrigin = true,
                Conditions =
                {
                    new EffectConditionDefinition
                    {
                        Kind = EffectConditionKind.ResourceEnteredAtLeast,
                        Subject = ConditionSubject.Owner,
                        StringValue = "setsuka.calamity-damage",
                        Threshold = 100000,
                        ThresholdByLevel = CalamityCapByLevel()
                    }
                },
                Commands =
                {
                    new PassiveCommandDefinition { Kind = PassiveCommandKind.SetCounter, CounterKey = "setsuka.calamity-damage", Amount = 0, CounterCap = 100000, CounterCapByLevel = CalamityCapByLevel() },
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "setsuka.remove-calamity",
                        Kind = CardEffectOperationKind.RemoveStatus,
                        Target = EffectTargetScope.StatusOwner,
                        RemovePolarity = StatusPolarity.Buff,
                        RemoveRecipeId = "status.buff.setsuka-calamity",
                        RemoveAll = true
                    }),
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "setsuka.grant-geisha",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.StatusOwner,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.buff.setsuka-geisha-blade",
                            InlineRecipe = GeishaBladeRecipe()
                        }
                    })
                }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "setsuka-geisha-true-damage",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.BeforeDamage,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                FilterDamageFamily = true,
                DamageFamily = DamageFamily.Normal,
                Conditions =
                {
                    new EffectConditionDefinition { Kind = EffectConditionKind.TargetHasRecipe, Subject = ConditionSubject.Owner, RecipeId = "status.buff.setsuka-geisha-blade" }
                },
                Commands =
                {
                    new PassiveCommandDefinition
                    {
                        Kind = PassiveCommandKind.ApplyCurrentDamageProfile,
                        DamageProfile = new DamageProfileDefinition
                        {
                            Id = "setsuka.geisha-true-damage",
                            ExplicitTrueDamage = true,
                            TrueDamageBonusBp = 3000,
                            BypassDefense = true,
                            BypassResistance = true,
                            BypassGenericReduction = true,
                            BypassFinalReduction = true,
                            BypassShield = true
                        }
                    }
                }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "setsuka-geisha-disable-counter",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.FinalHit,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                FilterDamageFamily = true,
                DamageFamily = DamageFamily.True,
                LimitScope = PassiveLimitScope.RootActionTarget,
                MaximumActivations = 1,
                Conditions =
                {
                    new EffectConditionDefinition { Kind = EffectConditionKind.TargetHasRecipe, Subject = ConditionSubject.Owner, RecipeId = "status.buff.setsuka-geisha-blade" }
                },
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "setsuka.apply-disable-counter",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.TriggerTarget,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.debuff.disable-counter-followup",
                            DurationOverride = 1,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.debuff.disable-counter-followup",
                                NameKey = "Disable Counter & Follow-Up",
                                Polarity = StatusPolarity.Debuff,
                                Behavior = StatusBehavior.Disable,
                                DisableMask = CardCategoryMask.CounterAndFollowUp,
                                Stacking = StatusStackingPolicy.RefreshDuration,
                                DurationClock = StatusDurationClock.TargetTurnEnd,
                                DefaultDuration = 1,
                                Tags = new List<string> { "disable.counter-followup", "status.disable" }
                            }
                        }
                    })
                }
            });

            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "setsuka-geisha-cycle",
                ExecutionVersion = 1,
                Phase = PassiveExecutionPhase.After,
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.AfterAction,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                FilterDamageFamily = true,
                DamageFamily = DamageFamily.True,
                OncePerRootAction = true,
                LimitScope = PassiveLimitScope.RootAction,
                MaximumActivations = 1,
                Conditions =
                {
                    new EffectConditionDefinition { Kind = EffectConditionKind.TargetHasRecipe, Subject = ConditionSubject.Owner, RecipeId = "status.buff.setsuka-geisha-blade" }
                },
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "setsuka.remove-geisha",
                        Kind = CardEffectOperationKind.RemoveStatus,
                        Target = EffectTargetScope.StatusOwner,
                        RemovePolarity = StatusPolarity.Buff,
                        RemoveRecipeId = "status.buff.setsuka-geisha-blade",
                        RemoveAll = true
                    }),
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "setsuka.reapply-calamity",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.StatusOwner,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.buff.setsuka-calamity",
                            InlineRecipe = CalamityDanceRecipe()
                        }
                    })
                }
            });

            // Skill 1: Single 180% / 270% / 450% + Additional 10%/15%/20% Target Max HP.
            EffectDefinition SetsukaS1(int rank, int pct, int hpPct) =>
                AttackWithSteps($"{id}.s1.r{rank}", pct * 100, EffectTargetScope.SelectedEnemy, HitAnim(3), null,
                    Step(CardEffectTiming.AfterDamage, new EffectOperationDefinition
                    {
                        Id = $"{id}.s1.r{rank}.maxhp",
                        Kind = EffectKind.Damage,
                        Target = EffectTargetScope.SelectedEnemy,
                        DamageRecipe = new DamageEffectRecipe
                        {
                            Family = DamageFamily.Additional,
                            StatSource = DamageStatSource.Target,
                            Scaling = StatScaling.MaxHealth,
                            CoefficientBp = hpPct * 100
                        }
                    }));

            c.Skills.Add(MakeSkill(id, 1, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, SetsukaS1(1, 180, 10),
                    "ทำดาเมจ 180% ทำดาเมจเพิ่มเติมจาก Max HP ศัตรู 10%",
                    "Inflict damage equal to <color=#FBBF24><b>180%</b></color> of Attack on one enemy and deal Additional damage equal to <color=#FBBF24><b>10%</b></color> of target's Max HP."),
                (2, CardCategory.Attack, SetsukaS1(2, 270, 15),
                    "ทำดาเมจ 270% ทำดาเมจเพิ่มเติมจาก Max HP ศัตรู 15%",
                    "Inflict damage equal to <color=#FBBF24><b>270%</b></color> of Attack on one enemy and deal Additional damage equal to <color=#FBBF24><b>15%</b></color> of target's Max HP."),
                (3, CardCategory.Attack, SetsukaS1(3, 450, 20),
                    "ทำดาเมจ 450% ทำดาเมจเพิ่มเติมจาก Max HP ศัตรู 20%",
                    "Inflict damage equal to <color=#FBBF24><b>450%</b></color> of Attack on one enemy and deal Additional damage equal to <color=#FBBF24><b>20%</b></color> of target's Max HP.")));

            // Skill 2: Single 160% / 240% / 350% Spike, Crit Damage +20%/40%/60% 2t (AfterAction).
            c.Skills.Add(MakeSkill(id, 2, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps(id + ".s2.r1", 16000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.spike",
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s2.cd1", "status.increase.crit-damage", "CRIT Damage Up", StatusPolarity.Buff, 2, StatMod(StatId.CritDamage, ModifierOperation.PercentagePoints, 2000)))),
                    "ทำดาเมจ 160% ทะลวง เพิ่มดาเมจคริ 20% 2 เทิร์น",
                    "Inflict <color=#38BDF8><b>Spike</b></color> damage equal to <color=#FBBF24><b>160%</b></color> of Attack on one enemy and increase own Crit Damage by <color=#FBBF24><b>20%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (2, CardCategory.Attack, AttackWithSteps(id + ".s2.r2", 24000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.spike",
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s2.cd2", "status.increase.crit-damage", "CRIT Damage Up", StatusPolarity.Buff, 2, StatMod(StatId.CritDamage, ModifierOperation.PercentagePoints, 4000)))),
                    "ทำดาเมจ 240% ทะลวง เพิ่มดาเมจคริ 40% 2 เทิร์น",
                    "Inflict <color=#38BDF8><b>Spike</b></color> damage equal to <color=#FBBF24><b>240%</b></color> of Attack on one enemy and increase own Crit Damage by <color=#FBBF24><b>40%</b></color> for <color=#FBBF24><b>2 turns</b></color>."),
                (3, CardCategory.Attack, AttackWithSteps(id + ".s2.r3", 35000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.spike",
                    Step(CardEffectTiming.AfterAction, SelfStatus(id + ".s2.cd3", "status.increase.crit-damage", "CRIT Damage Up", StatusPolarity.Buff, 2, StatMod(StatId.CritDamage, ModifierOperation.PercentagePoints, 6000)))),
                    "ทำดาเมจ 350% ทะลวง เพิ่มดาเมจคริ 60% 2 เทิร์น",
                    "Inflict <color=#38BDF8><b>Spike</b></color> damage equal to <color=#FBBF24><b>350%</b></color> of Attack on one enemy and increase own Crit Damage by <color=#FBBF24><b>60%</b></color> for <color=#FBBF24><b>2 turns</b></color>.")));

            // Ultimate: Single 530%..780%; C5 grants Geisha Blade BeforeAction.
            SetUltimate(c, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(5, HitReaction.KnockBack), tier =>
            {
                var pct = 530 + tier * 50;
                var steps = tier == 5
                    ? new[]
                    {
                        Step(CardEffectTiming.BeforeAction, new EffectOperationDefinition
                        {
                            Id = $"{id}.ult.t{tier}.clear-calamity",
                            Kind = EffectKind.RemoveBuffs,
                            Target = EffectTargetScope.Self,
                            StatusRecipe = CalamityDanceRecipe()
                        }),
                        Step(CardEffectTiming.BeforeAction, new EffectOperationDefinition
                        {
                            Id = $"{id}.ult.t{tier}.grant-geisha",
                            Kind = EffectKind.ApplyStatus,
                            Target = EffectTargetScope.Self,
                            StatusRecipe = GeishaBladeRecipe()
                        })
                    }
                    : System.Array.Empty<CardEffectStep>();
                var eff = AttackWithSteps($"{id}.ult.t{tier}", pct * 100, EffectTargetScope.SelectedEnemy, HitAnim(5, HitReaction.KnockBack), null, steps);
                var th = tier == 5
                    ? $"ได้รับบัพ \"ดาบเกอิชา\" ทำดาเมจ {pct}%"
                    : $"ทำดาเมจ {pct}%";
                var en = tier == 5
                    ? $"Grant <color=#38BDF8><b>Geisha Blade</b></color> to self and inflict damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on one enemy."
                    : $"Inflict damage equal to <color=#FBBF24><b>{pct}%</b></color> of Attack on one enemy.";
                return (eff, th, en);
            });

            return new RosterSpec { Slug = "sciii-setsuka", Folder = "Official_Soul-Calibur", PassiveSourceType = 1, PassiveRestriction = 1, Character = c };
        }
    }
}
