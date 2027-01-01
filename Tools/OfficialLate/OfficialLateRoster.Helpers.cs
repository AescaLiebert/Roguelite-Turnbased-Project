using System;
using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace GenerateOfficialLate
{
    public sealed class RosterSpec
    {
        public string Slug;
        public string Folder;
        public int PassiveSourceType; // 1 = On-Field, 2 = Off-Field (Both Position / LivingRoster)
        public int PassiveRestriction; // 1 = All
        public CharacterDefinition Character;
    }

    public static partial class OfficialLateRoster
    {
        private const string NotionProvenance = "Notion:7DS-Clone-Database";

        public static List<RosterSpec> BuildAll() => new()
        {
            // Soul Calibur III (2)
            BuildSc3Ivy(),
            BuildSc3Tira(),
            // KOF (5)
            BuildCoatKrizalid99(),
            BuildGoenitz96(),
            BuildKasumiTodoh2000(),
            BuildOrochi97(),
            BuildRugalBerserk94(),
            // Genshin Impact (2)
            BuildKeqing(),
            BuildMona(),
            // One Punch Man (11)
            BuildIarian(),
            BuildLightningMax(),
            BuildLily(),
            BuildMizuki(),
            BuildOkamaitachi(),
            BuildSneck(),
            BuildStinger(),
            BuildFukegao(),
            BuildMaikoPlasma(),
            BuildMumenRider(),
            BuildSkyKing()
        };

        private static CharacterDefinition BaseChar(int categoryId, string id, string sourceId, string name,
            string familyId, string seriesId, string attributeId, string rarityId, string role,
            string[] traits, StatBlock stats, CharacterStatGrowth growth,
            string passiveDescTh, string passiveWordingEn,
            string passiveSourceType = "On-Field", string passiveRestriction = "All") => new()
        {
            CategoryId = categoryId,
            MainPhase = CharacterMainPhase.OfficialRelease,
            SubPhase = CharacterSubPhase.Late,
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
            HolyRelicSource = null // User Q3: Ignore Holy Relic for now
        };

        private static StatBlock Stats(int cc, int atk, int def, int hp, int prc, int res, int reg, int ccr, int cdm,
            int cres, int cdef, int rec = 100, int blk = 0, int blkp = 0, int ls = 0, int evade = 0,
            int ctrl = 100, int avd = 100, int perc = 100, int dotDealt = 0) => new()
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
            PerceptionBp = perc * 100,
            ControlBp = ctrl * 100,
            AvoidanceBp = avd * 100,
            DamageOverTimeDealtBp = dotDealt * 100
        };

        private static CharacterStatGrowth SsrGrowth() => new() { AttackBp = 2135, DefenseBp = 2135, HealthBp = 2135, CombatClassBp = 0 };
        private static CharacterStatGrowth SrGrowth() => new() { AttackBp = 2635, DefenseBp = 2635, HealthBp = 2635, CombatClassBp = 0 };
        private static CharacterStatGrowth RGrowth() => new() { AttackBp = 2735, DefenseBp = 2735, HealthBp = 2735, CombatClassBp = 0 };

        private static PassiveGate Gate(PassivePresence presence, BattleModeMask modes = BattleModeMask.All) =>
            new() { MinimumTier = 0, MaximumTier = 5, Modes = modes, Presence = presence };

        private static PassiveCommandDefinition ExecOp(CardEffectOperationDefinition op) =>
            new() { Kind = PassiveCommandKind.ExecuteEffect, Amount = 1, Effect = op };

        private static StatModifierDefinition StatMod(StatId stat, ModifierOperation op, int amount) =>
            new() { Target = ModifierTarget.Stat, Stat = stat, Operation = op, Amount = amount };

        private static StatModifierDefinition BundleMod(StatBundleKind bundle, int amount) =>
            new() { Target = ModifierTarget.StatBundle, Bundle = bundle, Operation = ModifierOperation.PercentOfBase, Amount = amount };

        private static StatModifierDefinition DmgDealtMod(int amount, DamageFamily family = DamageFamily.Normal) =>
            new() { Target = ModifierTarget.DamageDealt, Family = family, Operation = ModifierOperation.PercentagePoints, Amount = amount };

        private static StatModifierDefinition DmgTakenMod(int amount, DamageFamily family = DamageFamily.Normal) =>
            new() { Target = ModifierTarget.DamageTaken, Family = family, Operation = ModifierOperation.PercentagePoints, Amount = amount };

        private static DamageAttackDefinition HitAnim(int hits, HitReaction reaction = HitReaction.Hit, AttackRange range = AttackRange.Close) =>
            new() { HitCount = hits, Range = range, Reaction = reaction, ReactionTiming = HitReactionTiming.LastHit };

        private static AuthoredDescription Wording(string text) => new() { Text = text, AutoHighlight = false, AutomaticKeywords = true };

        private static CardEffectStep Step(CardEffectTiming timing, EffectOperationDefinition op, string batchId = null) =>
            new() { Timing = timing, BatchId = batchId, Effect = EffectStepDefinition.From(op) };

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

        private static EffectOperationDefinition GaugeOp(string eid, EffectTargetScope scope, int amount, int chanceBp = 10000) => new()
        {
            Id = eid,
            Kind = EffectKind.ChangePowerGauge,
            Target = scope,
            PowerGaugeAmount = amount,
            StatusApplyChanceBp = chanceBp
        };

        private static StatusRecipeDefinition Bleed20Recipe(string recipeId, bool stackable) => new()
        {
            Id = recipeId,
            NameKey = "Bleed",
            Polarity = StatusPolarity.Debuff,
            Behavior = StatusBehavior.DamageOverTime,
            Stacking = stackable ? StatusStackingPolicy.IndependentStacks : StatusStackingPolicy.RefreshDuration,
            Identity = StatusIdentityScope.RecipeAndSource,
            DurationClock = StatusDurationClock.TargetTurnEnd,
            DefaultDuration = 2,
            MaxStacks = stackable ? 10 : 1,
            Tags = new List<string> { CombatTags.Bleed, "status.dot" },
            PeriodicDamage = new PeriodicDamageDefinition
            {
                Family = DamageFamily.DamageOverTime,
                DotType = DotType.Bleed,
                Timing = StatusTickTiming.TargetTurnEnd,
                Scaling = StatusSnapshotScaling.TriggeringHealthDamage,
                CoefficientBp = 2000
            }
        };

        // Shared [Soul Calibur] trait passive: +10% HP, +10% CritRes, and +12% ATK when attacking.
        private static void AddSoulCaliburTrait(CharacterDefinition c)
        {
            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "sc-trait-stats",
                Gate = Gate(PassivePresence.LivingActive),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
                Modifiers =
                {
                    StatMod(StatId.MaxHealth, ModifierOperation.PercentOfBase, 1000),
                    StatMod(StatId.CritResistance, ModifierOperation.PercentagePoints, 1000)
                }
            });
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "sc-trait-attack-bonus",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.BeforeDamage,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                FilterDamageFamily = true,
                DamageFamily = DamageFamily.Normal,
                Commands = { new PassiveCommandDefinition { Kind = PassiveCommandKind.IncreaseCurrentAttackPercent, Amount = 1200 } }
            });
        }

        // Shared [OPM] franchise trait passive:
        // - Turn Start: gain +1 stack of status.buff.opm-focus (+5% All Stats per stack, stackable).
        // - BeforeDamage on damaging card: +20% per stack (R/SR) or +10% per stack (Iarian SSR).
        // - DamageResolved (AfterAction, Normal, CardOriginOnly, 1 per RootAction): consume all stacks.
        private static void AddOpmTrait(CharacterDefinition c, int damagePerStackBp = 2000)
        {
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "opm-turn-start-stack",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.TeamTurnStarted,
                Gate = Gate(PassivePresence.LivingActive),
                OwnTeamTurnOnly = true,
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "opm.gain-focus",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.Self,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.buff.opm-focus",
                            StackCount = 1,
                            ProcChanceBp = 10000
                        }
                    })
                }
            });
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "opm-damage-bonus",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.BeforeDamage,
                Gate = Gate(PassivePresence.LivingActive),
                ActorRelation = PassiveRelation.Self,
                TargetRelation = PassiveRelation.Enemies,
                CardOriginOnly = true,
                FilterDamageFamily = true,
                DamageFamily = DamageFamily.Normal,
                Commands =
                {
                    new PassiveCommandDefinition
                    {
                        Kind = PassiveCommandKind.IncreaseCurrentDamageDealtPercent,
                        ValueSource = PassiveValueSource.OwnerStatusStacks,
                        ValueBinding = "status.buff.opm-focus",
                        Amount = damagePerStackBp
                    }
                }
            });
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "opm-consume-stacks",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.DamageResolved,
                DamageTiming = PassiveDamageTiming.AfterAction,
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
                        Id = "opm.clear-focus",
                        Kind = CardEffectOperationKind.RemoveStatus,
                        Target = EffectTargetScope.Self,
                        RemovePolarity = StatusPolarity.Buff,
                        RemoveRecipeId = "status.buff.opm-focus",
                        RemoveAll = true
                    })
                }
            });
        }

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

        private static SkillDefinition MakeAoePierce250(string id, int slot) =>
            MakeSkill(id, slot, CardCategory.Attack, EffectTargetScope.AllEnemies, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps($"{id}.s{slot}.r1", 12000, EffectTargetScope.AllEnemies, HitAnim(3), "attack.pierce"),
                    "ทำดาเมจหมู่ 120% เจาะเกราะ", "Inflict <color=#38BDF8><b>Pierce</b></color> damage equal to <color=#FBBF24><b>120%</b></color> of Attack on all enemies."),
                (2, CardCategory.Attack, AttackWithSteps($"{id}.s{slot}.r2", 18000, EffectTargetScope.AllEnemies, HitAnim(3), "attack.pierce"),
                    "ทำดาเมจหมู่ 180% เจาะเกราะ", "Inflict <color=#38BDF8><b>Pierce</b></color> damage equal to <color=#FBBF24><b>180%</b></color> of Attack on all enemies."),
                (3, CardCategory.Attack, AttackWithSteps($"{id}.s{slot}.r3", 25000, EffectTargetScope.AllEnemies, HitAnim(3), "attack.pierce"),
                    "ทำดาเมจหมู่ 250% เจาะเกราะ", "Inflict <color=#38BDF8><b>Pierce</b></color> damage equal to <color=#FBBF24><b>250%</b></color> of Attack on all enemies."));

        private static SkillDefinition MakeStPierce450(string id, int slot) =>
            MakeSkill(id, slot, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps($"{id}.s{slot}.r1", 15000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.pierce"),
                    "ทำดาเมจ 150% เจาะเกราะ", "Inflict <color=#38BDF8><b>Pierce</b></color> damage equal to <color=#FBBF24><b>150%</b></color> of Attack on one enemy."),
                (2, CardCategory.Attack, AttackWithSteps($"{id}.s{slot}.r2", 27000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.pierce"),
                    "ทำดาเมจ 270% เจาะเกราะ", "Inflict <color=#38BDF8><b>Pierce</b></color> damage equal to <color=#FBBF24><b>270%</b></color> of Attack on one enemy."),
                (3, CardCategory.Attack, AttackWithSteps($"{id}.s{slot}.r3", 45000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.pierce"),
                    "ทำดาเมจ 450% เจาะเกราะ", "Inflict <color=#38BDF8><b>Pierce</b></color> damage equal to <color=#FBBF24><b>450%</b></color> of Attack on one enemy."));

        private static SkillDefinition MakeAoeCharge325(string id, int slot) =>
            MakeSkill(id, slot, CardCategory.Attack, EffectTargetScope.AllEnemies, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps($"{id}.s{slot}.r1", 13000, EffectTargetScope.AllEnemies, HitAnim(3), "attack.charge"),
                    "ทำดาเมจหมู่ 130% ปะทะ", "Inflict <color=#38BDF8><b>Charge</b></color> damage equal to <color=#FBBF24><b>130%</b></color> of Attack on all enemies."),
                (2, CardCategory.Attack, AttackWithSteps($"{id}.s{slot}.r2", 19500, EffectTargetScope.AllEnemies, HitAnim(3), "attack.charge"),
                    "ทำดาเมจหมู่ 195% ปะทะ", "Inflict <color=#38BDF8><b>Charge</b></color> damage equal to <color=#FBBF24><b>195%</b></color> of Attack on all enemies."),
                (3, CardCategory.Attack, AttackWithSteps($"{id}.s{slot}.r3", 32500, EffectTargetScope.AllEnemies, HitAnim(3), "attack.charge"),
                    "ทำดาเมจหมู่ 325% ปะทะ", "Inflict <color=#38BDF8><b>Charge</b></color> damage equal to <color=#FBBF24><b>325%</b></color> of Attack on all enemies."));

        private static SkillDefinition MakeStSever450(string id, int slot) =>
            MakeSkill(id, slot, CardCategory.Attack, EffectTargetScope.SelectedEnemy, HitAnim(3),
                (1, CardCategory.Attack, AttackWithSteps($"{id}.s{slot}.r1", 20000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.sever"),
                    "ทำดาเมจ 200% สะบั้น", "Inflict <color=#38BDF8><b>Sever</b></color> damage equal to <color=#FBBF24><b>200%</b></color> of Attack on one enemy."),
                (2, CardCategory.Attack, AttackWithSteps($"{id}.s{slot}.r2", 32000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.sever"),
                    "ทำดาเมจ 320% สะบั้น", "Inflict <color=#38BDF8><b>Sever</b></color> damage equal to <color=#FBBF24><b>320%</b></color> of Attack on one enemy."),
                (3, CardCategory.Attack, AttackWithSteps($"{id}.s{slot}.r3", 45000, EffectTargetScope.SelectedEnemy, HitAnim(3), "attack.sever"),
                    "ทำดาเมจ 450% สะบั้น", "Inflict <color=#38BDF8><b>Sever</b></color> damage equal to <color=#FBBF24><b>450%</b></color> of Attack on one enemy."));

        private static SkillDefinition MakeAoePgDrain250(string id, int slot) =>
            MakeSkill(id, slot, CardCategory.Attack, EffectTargetScope.AllEnemies, HitAnim(2),
                (1, CardCategory.Attack, AttackWithSteps($"{id}.s{slot}.r1", 15000, EffectTargetScope.AllEnemies, HitAnim(2), null),
                    "ทำดาเมจหมู่ 150%", "Inflict damage equal to <color=#FBBF24><b>150%</b></color> of Attack on all enemies."),
                (2, CardCategory.Attack, AttackWithSteps($"{id}.s{slot}.r2", 15000, EffectTargetScope.AllEnemies, HitAnim(2), null,
                    Step(CardEffectTiming.AfterAction, GaugeOp($"{id}.s{slot}.pg2", EffectTargetScope.AllEnemies, -1))),
                    "ทำดาเมจหมู่ 150% ลดเกจ 1 จุด", "Inflict damage equal to <color=#FBBF24><b>150%</b></color> of Attack on all enemies and deplete <color=#FBBF24><b>1</b></color> Power Gauge."),
                (3, CardCategory.Attack, AttackWithSteps($"{id}.s{slot}.r3", 25000, EffectTargetScope.AllEnemies, HitAnim(2), null,
                    Step(CardEffectTiming.AfterAction, GaugeOp($"{id}.s{slot}.pg3", EffectTargetScope.AllEnemies, -3))),
                    "ทำดาเมจหมู่ 250% ลดเกจ 3 จุด", "Inflict damage equal to <color=#FBBF24><b>250%</b></color> of Attack on all enemies and deplete <color=#FBBF24><b>3</b></color> Power Gauge."));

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
