using System;
using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace GenerateOfficialEnd
{
    public sealed class RosterSpec
    {
        public string Slug;
        public string Folder;
        public int PassiveSourceType; // 1 = On-Field, 2 = Off-Field (Both Position / LivingRoster)
        public int PassiveRestriction; // 1 = All
        public CharacterDefinition Character;
    }

    public static partial class OfficialEndRoster
    {
        private const string NotionProvenance = "Notion:7DS-Clone-Database";

        public static List<StatusVisualSpec> BuildNewStatusVisuals() => new()
        {
            new StatusVisualSpec
            {
                RelativeAssetPath = "ElementalStatusData/gi-diluc-final-flame.asset",
                AssetName = "gi-diluc-final-flame",
                Id = "status.buff.final-flame",
                DisplayName = "Final Flame",
                IconGuid = "504b011bba3241e4299dfa99ea871305",
                Polarity = 0,
                ActorVisualEffect = 0,
                Keywords = new[] { "Final Flame", "status.buff.final-flame" },
                Description = "Reduces Damage Taken by 5% and increases Pyro Damage Dealt by 4% per stack (max 3 stacks)."
            },
            new StatusVisualSpec
            {
                RelativeAssetPath = "ElementalStatusData/gi-diluc-pyro-infused.asset",
                AssetName = "gi-diluc-pyro-infused",
                Id = "status.buff.pyro-infused",
                DisplayName = "Pyro Infused",
                IconGuid = "504b011bba3241e4299dfa99ea871305",
                Polarity = 0,
                ActorVisualEffect = 0,
                Keywords = new[] { "Pyro Infused", "status.buff.pyro-infused" },
                Description = "Infuses the fighter's non-elemental attacks with Pyro damage."
            },
            new StatusVisualSpec
            {
                RelativeAssetPath = "sc-setsuka-calamity-dance.asset",
                AssetName = "sc-setsuka-calamity-dance",
                Id = "status.buff.setsuka-calamity",
                DisplayName = "Calamity Dance",
                IconGuid = "6bb4da14fbbb319439e646097a9491a8",
                Polarity = 0,
                ActorVisualEffect = 0,
                Keywords = new[] { "Calamity Dance", "status.buff.setsuka-calamity" },
                Description = "Tracks cumulative damage dealt or taken. Upon reaching 100,000 damage, replaces itself with Geisha Blade."
            },
            new StatusVisualSpec
            {
                RelativeAssetPath = "sc-setsuka-geisha-blade.asset",
                AssetName = "sc-setsuka-geisha-blade",
                Id = "status.buff.setsuka-geisha-blade",
                DisplayName = "Geisha Blade",
                IconGuid = "c21c29d49206958488119a6557970872",
                Polarity = 0,
                ActorVisualEffect = 2,
                Keywords = new[] { "Geisha Blade", "status.buff.setsuka-geisha-blade" },
                Description = "Increases Attack-related stats by 30%. The next attack deals True Damage (+30%, ignoring Shield, Defense, Resistance, and damage reduction) and inflicts Disable Counter & Follow-Up for 1 turn."
            },
            new StatusVisualSpec
            {
                RelativeAssetPath = "DisableCounterFollowUp.asset",
                AssetName = "DisableCounterFollowUp",
                Id = "status.debuff.disable-counter-followup",
                DisplayName = "Disable Counter & Follow-Up",
                IconGuid = "65e355271cde1c34da523a730a4886e4",
                Polarity = 1,
                ActorVisualEffect = 14,
                Keywords = new[] { "Disable Counter & Follow-Up", "Disable Counter", "status.debuff.disable-counter-followup" },
                Description = "Prevents counterattacks, retaliations, and follow-up attacks for the duration."
            },
            new StatusVisualSpec
            {
                RelativeAssetPath = "doa-leifang-taichi.asset",
                AssetName = "doa-leifang-taichi",
                Id = "status.buff.tai-chi",
                DisplayName = "Tai' Chi",
                IconGuid = "f31ef6b9cad5d174f8ae8e64cb50a02f",
                Polarity = 0,
                ActorVisualEffect = 4,
                Keywords = new[] { "Tai' Chi", "Tai Chi", "status.buff.tai-chi" },
                Description = "Increases Crit Defense by 5% per Debuff on the holder. When dispelled, permanently increases Pierce Rate by 50%."
            },
            new StatusVisualSpec
            {
                RelativeAssetPath = "doa-nyotengyu-tengu-poison.asset",
                AssetName = "doa-nyotengyu-tengu-poison",
                Id = "status.debuff.tengu-poison",
                DisplayName = "Tengu's Poison",
                IconGuid = "b81d943669dcf7a42bbcb228259632a3",
                Polarity = 1,
                ActorVisualEffect = 1,
                Keywords = new[] { "Tengu's Poison", "Tengu Poison", "status.debuff.tengu-poison" },
                Description = "Disables Rank 2 and Rank 3 cards. When removed by expiry or cleanse, deals Additional damage equal to 300% of Nyotengyu's Attack."
            },
            new StatusVisualSpec
            {
                RelativeAssetPath = "doa-faction-buff.asset",
                AssetName = "doa-faction-buff",
                Id = "status.buff.doa-stat",
                DisplayName = "DOA",
                IconGuid = "6bb4da14fbbb319439e646097a9491a8",
                Polarity = 0,
                ActorVisualEffect = 0,
                Keywords = new[] { "DOA", "status.buff.doa-stat" },
                Description = "Grants 3 Basic Stat stacks (+10% Attack, +10% Defense, +10% Max HP). When any Basic Stat is reduced, redistributes stacks toward the most reduced stat (up to +30%)."
            }
        };

        public static List<KeywordCatalogSpec> BuildKeywordCatalogEntries() => new()
        {
            new KeywordCatalogSpec
            {
                Name = "Final Flame",
                Explanation = "Reduces Damage Taken by <color=#FBBF24><b>5%</b></color> and increases <color=#F97316><b>Pyro</b></color> Damage Dealt by <color=#FBBF24><b>4%</b></color> per stack (max 3 stacks).",
                Aliases = Array.Empty<string>()
            },
            new KeywordCatalogSpec
            {
                Name = "Pyro Infused",
                Explanation = "Infuses the hero's non-elemental attacks with <color=#F97316><b>Pyro</b></color> damage.",
                Aliases = Array.Empty<string>()
            },
            new KeywordCatalogSpec
            {
                Name = "Calamity Dance",
                Explanation = "Tracks cumulative damage dealt or taken up to <color=#FBBF24><b>100,000</b></color>, then transforms into <color=#38BDF8><b>Geisha Blade</b></color>.",
                Aliases = Array.Empty<string>()
            },
            new KeywordCatalogSpec
            {
                Name = "Geisha Blade",
                Explanation = "Increases Attack-related stats by <color=#FBBF24><b>30%</b></color>. Next attack deals <color=#38BDF8><b>True Damage</b></color> (+30%, ignoring Shield, Defense, Resistance, and damage reduction) and applies <color=#38BDF8><b>Disable Counter & Follow-Up</b></color> for 1 turn.",
                Aliases = Array.Empty<string>()
            },
            new KeywordCatalogSpec
            {
                Name = "Disable Counter & Follow-Up",
                Explanation = "Prevents counterattacks, retaliations, and follow-up attacks for the duration.",
                Aliases = new[] { "Disable Counter" }
            },
            new KeywordCatalogSpec
            {
                Name = "Tai' Chi",
                Explanation = "Increases Crit Defense by <color=#FBBF24><b>5%</b></color> per Debuff on self. When dispelled, permanently grants <color=#FBBF24><b>+50%</b></color> Pierce Rate.",
                Aliases = new[] { "Tai Chi" }
            },
            new KeywordCatalogSpec
            {
                Name = "Tengu's Poison",
                Explanation = "Disables Rank 2 and Rank 3 cards. When removed by expiry or cleanse, deals Additional damage equal to <color=#FBBF24><b>300%</b></color> of Nyotengyu's Attack.",
                Aliases = new[] { "Tengu Poison" }
            }
        };

        public static List<RosterSpec> BuildAll() => new()
        {
            // Genshin Impact (2)
            BuildVenti(),
            BuildDiluc(),
            // Street Fighter (1)
            BuildRyu(),
            // Guilty Gear (1)
            BuildSolBadguy(),
            // Soul Calibur III (3)
            BuildSc3Taki(),
            BuildSc3Sophitia(),
            BuildSc3Setsuka(),
            // Dead or Alive (7)
            BuildDoaLeifang(),
            BuildDoaTina(),
            BuildDoaAyane(),
            BuildDoaNyotengyu(),
            BuildDoaHonoka(),
            BuildDoaMarieRose(),
            BuildDoaKasumi(),
            // KOF (1)
            BuildK9999()
        };

        private static CharacterDefinition BaseChar(int categoryId, string id, string sourceId, string name,
            string familyId, string seriesId, string attributeId, string rarityId, string role,
            string[] traits, StatBlock stats, CharacterStatGrowth growth,
            string passiveDescTh, string passiveWordingEn,
            string holyRelicDescTh = null,
            string passiveSourceType = "On-Field", string passiveRestriction = "All") => new()
        {
            CategoryId = categoryId,
            MainPhase = CharacterMainPhase.OfficialRelease,
            SubPhase = CharacterSubPhase.META,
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
            HolyRelicSource = string.IsNullOrWhiteSpace(holyRelicDescTh) ? null : new HolyRelicSourceDefinition
            {
                Description = holyRelicDescTh,
                EnabledInPrototype = false,
                Provenance = NotionProvenance
            }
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

        // SSR & FES share identical 21.35% stat growth per user rule.
        private static CharacterStatGrowth SsrGrowth() => new() { AttackBp = 2135, DefenseBp = 2135, HealthBp = 2135, CombatClassBp = 0 };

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

        private static EffectDefinition ElementalAttackWithSteps(string eid, ElementId element, int coeffBp, EffectTargetScope scope,
            DamageAttackDefinition anim, string keywordId, params CardEffectStep[] steps)
        {
            var eff = AttackWithSteps(eid, coeffBp, scope, anim, keywordId, steps);
            eff.DamageElement = element;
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

        private static EffectOperationDefinition RemoveBuffsOp(string eid, EffectTargetScope scope) => new()
        {
            Id = eid,
            Kind = EffectKind.RemoveBuffs,
            Target = scope
        };

        private static EffectOperationDefinition RemoveStanceOp(string eid, EffectTargetScope scope) => new()
        {
            Id = eid,
            Kind = EffectKind.RemoveStance,
            Target = scope
        };

        // Shared [Soul Calibur] trait passive: +10% Max HP, +10% Crit Defense, and +12% ATK when attacking.
        private static void AddSoulCaliburTrait(CharacterDefinition c)
        {
            c.Passive.Auras.Add(new PassiveAuraDefinition
            {
                Id = "sc-trait-stats",
                Gate = Gate(PassivePresence.LivingRoster),
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
                Modifiers =
                {
                    StatMod(StatId.MaxHealth, ModifierOperation.PercentOfBase, 1000),
                    StatMod(StatId.CritDefense, ModifierOperation.PercentagePoints, 1000)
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

        // Shared [DOA] faction passive:
        // 3 Basic Stat stacks starting at +10% ATK / +10% DEF / +10% Max HP.
        // Dynamically redistributes stacks to fulfill reduced basic stats (prioritizing highest deficit, up to +30%).
        private static void AddDoaTrait(CharacterDefinition c)
        {
            c.Passive.Policies.Add(new CombatPolicyDefinition
            {
                Id = "doa-basic-stat-redistribution",
                Kind = CombatPolicyKind.BasicStatRedistribution,
                Gate = Gate(PassivePresence.LivingRoster),
                RedistributionStackBonusBp = 1000,
                RedistributionStackBudget = 3
            });
            c.Passive.Reactions.Add(new PassiveReactionDefinition
            {
                Id = "doa-trait-visual",
                ExecutionVersion = 1,
                Trigger = PassiveEventKind.BattleStarted,
                Gate = Gate(PassivePresence.LivingActive),
                Commands =
                {
                    ExecOp(new CardEffectOperationDefinition
                    {
                        Id = "doa.apply-marker",
                        Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.Self,
                        Status = new StatusApplicationRecipe
                        {
                            StatusRecipeId = "status.buff.doa-stat",
                            StackCount = 3,
                            InlineRecipe = new StatusRecipeDefinition
                            {
                                Id = "status.buff.doa-stat",
                                NameKey = "DOA",
                                Polarity = StatusPolarity.Buff,
                                Color = StatusColor.Grey,
                                Behavior = StatusBehavior.Stat,
                                Stacking = StatusStackingPolicy.ReplaceAlways,
                                DurationClock = StatusDurationClock.Permanent,
                                MaxStacks = 3
                            }
                        }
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
