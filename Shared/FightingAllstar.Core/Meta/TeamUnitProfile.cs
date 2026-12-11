using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Meta
{
    public enum TeamPlaystyleArchetype
    {
        Balanced = 0,
        OtkHighCc = 1,
        StallSustain = 2,
        AttributeSynergy = 3,
        TraitPairSynergy = 4,
        DotReaction = 5
    }

    public sealed class PassiveBuffSpec
    {
        public BattleModeMask Modes = BattleModeMask.All;
        public PassivePresence Presence = PassivePresence.LivingRoster;
        public PassiveRelation Relation = PassiveRelation.Allies;
        public bool IncludeOwner = true;
        public bool IncludeReserve = true;
        public string AttributeId;
        public string TraitId;
        public string SeriesId;
        public string FamilyId;
        public bool IsOffensive;
        public bool IsDefensive;
        public bool IsSustain;
        public bool IsControlOrGauge;
        public bool IsEnemyDebuff;
        public double Strength;
        public string ScalingStatusTag;
    }

    public sealed class RosterDependencySpec
    {
        public BattleModeMask Modes = BattleModeMask.All;
        public PassivePresence Presence = PassivePresence.LivingRoster;
        public string AttributeId;
        public string TraitId;
        public string SeriesId;
        public string FamilyId;
        public bool IncludeOwner;
        public int Threshold = 1;
    }

    /// <summary>
    /// Executable-data profile for a fighter, derived primarily from Attributes, Passive Restrictions,
    /// Passive Auras/Reactions/Support, Traits, Stats/CombatClass, Skills, and Rarity.
    /// Textual Role is intentionally treated only as a weak fallback tiebreaker.
    /// </summary>
    public sealed class UnitCombatProfile
    {
        public CharacterDefinition Definition { get; private set; }
        public string Id => Definition.Id;
        public string AttributeId { get; private set; }
        public string SeriesId { get; private set; }
        public string FamilyId { get; private set; }
        public int RarityTier { get; private set; }
        public int CombatClass { get; private set; }

        public HashSet<string> Traits { get; private set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> AppliedTags { get; private set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> ExploitedTags { get; private set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public HashSet<ElementId> Elements { get; private set; } = new HashSet<ElementId>();

        public List<PassiveBuffSpec> TeamBuffs { get; private set; } = new List<PassiveBuffSpec>();
        public List<RosterDependencySpec> RosterDependencies { get; private set; } = new List<RosterDependencySpec>();

        // Raw capability signals derived from stats, skills, and executable passives
        public double RawOffense { get; private set; }
        public double RawStallTank { get; private set; }
        public double RawSustain { get; private set; }
        public double RawControlGauge { get; private set; }
        public double RawReserveUtility { get; private set; }

        // Roster-normalized 0..100 capability scores (populated by AnalyzeRoster)
        public double OffenseScore { get; internal set; }
        public double StallTankScore { get; internal set; }
        public double SustainScore { get; internal set; }
        public double ControlGaugeScore { get; internal set; }
        public double CombatClassScore { get; internal set; }
        public double ReserveUtilityScore { get; internal set; }

        public bool WorksFromReserve { get; private set; }
        public bool IsReserveOnly { get; private set; }
        public bool HasActiveOnlyPassive { get; private set; }
        public bool PassiveActiveInMode { get; private set; }
        public bool HasOpeningGauge { get; private set; }
        public bool HasPowerGaugeDrain { get; private set; }
        public bool HasTeamHealOrShield { get; private set; }
        public bool HasEnemyWeakeningAura { get; private set; }

        public static Dictionary<string, UnitCombatProfile> AnalyzeRoster(
            IReadOnlyList<CharacterDefinition> roster,
            BattleModeMask mode = BattleModeMask.All)
        {
            var profiles = new Dictionary<string, UnitCombatProfile>(StringComparer.Ordinal);
            if (roster == null || roster.Count == 0) return profiles;

            var list = new List<UnitCombatProfile>(roster.Count);
            foreach (var c in roster)
            {
                if (c == null || string.IsNullOrWhiteSpace(c.Id) || profiles.ContainsKey(c.Id)) continue;
                var profile = Build(c, mode);
                profiles.Add(c.Id, profile);
                list.Add(profile);
            }

            if (list.Count == 0) return profiles;

            var maxOff = Math.Max(1.0, list.Max(p => p.RawOffense));
            var maxTank = Math.Max(1.0, list.Max(p => p.RawStallTank));
            var maxSus = Math.Max(1.0, list.Max(p => p.RawSustain));
            var maxCtrl = Math.Max(1.0, list.Max(p => p.RawControlGauge));
            var maxCc = Math.Max(1.0, list.Max(p => (double)p.CombatClass));
            var maxRes = Math.Max(1.0, list.Max(p => p.RawReserveUtility));

            foreach (var p in list)
            {
                p.OffenseScore = 100.0 * p.RawOffense / maxOff;
                p.StallTankScore = 100.0 * p.RawStallTank / maxTank;
                p.SustainScore = 100.0 * p.RawSustain / maxSus;
                p.ControlGaugeScore = 100.0 * p.RawControlGauge / maxCtrl;
                p.CombatClassScore = 100.0 * p.CombatClass / maxCc;
                p.ReserveUtilityScore = 100.0 * p.RawReserveUtility / maxRes;
            }

            return profiles;
        }

        public static UnitCombatProfile Build(CharacterDefinition c, BattleModeMask mode = BattleModeMask.All)
        {
            var p = new UnitCombatProfile
            {
                Definition = c,
                AttributeId = NormalizeId(c.AttributeId),
                SeriesId = NormalizeId(c.SeriesId),
                FamilyId = NormalizeId(c.FamilyId),
                RarityTier = TeamCandidateGenerator.GetRarityTier(c),
                CombatClass = ComputeEffectiveCombatClass(c)
            };

            if (c.TraitIds != null)
            {
                foreach (var t in c.TraitIds)
                {
                    var norm = NormalizeTrait(t);
                    if (!string.IsNullOrEmpty(norm)) p.Traits.Add(norm);
                }
            }
            if (c.Passive?.BattleTraitGrants != null)
            {
                foreach (var g in c.Passive.BattleTraitGrants)
                {
                    var norm = NormalizeTrait(g);
                    if (!string.IsNullOrEmpty(norm) && !norm.EndsWith("*", StringComparison.Ordinal))
                        p.Traits.Add(norm);
                }
            }
            var seriesTrait = FranchiseTraits.FromSeriesId(c.SeriesId);
            if (!string.IsNullOrEmpty(seriesTrait)) p.Traits.Add(NormalizeTrait(seriesTrait));

            AnalyzeStats(c, p);
            AnalyzeSkillsAndUltimate(c, p);
            AnalyzePassive(c, mode, p);
            ApplyMildRoleTiebreaker(c, p);

            return p;
        }

        public bool MatchesFilter(string attributeId, string traitId, string seriesId, string familyId)
        {
            if (!string.IsNullOrEmpty(attributeId) &&
                !string.Equals(AttributeId, NormalizeId(attributeId), StringComparison.OrdinalIgnoreCase))
                return false;

            if (!string.IsNullOrEmpty(traitId))
            {
                var reqTrait = NormalizeTrait(traitId);
                var matchedTrait = Traits.Contains(reqTrait) ||
                                   FranchiseTraits.Matches(Traits, reqTrait);
                if (!matchedTrait) return false;
            }

            if (!string.IsNullOrEmpty(seriesId))
            {
                var reqSeries = NormalizeId(seriesId);
                var unitSeries = SeriesId;
                var matSeries = NormalizeId(FranchiseTraits.MaterialSeriesId(Traits));
                if (!string.Equals(unitSeries, reqSeries, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(matSeries, reqSeries, StringComparison.OrdinalIgnoreCase) &&
                    (string.IsNullOrEmpty(unitSeries) || !unitSeries.StartsWith(reqSeries, StringComparison.OrdinalIgnoreCase)))
                    return false;
            }

            if (!string.IsNullOrEmpty(familyId) &&
                !string.Equals(FamilyId, NormalizeId(familyId), StringComparison.OrdinalIgnoreCase))
                return false;

            return true;
        }

        public bool HasTrait(string traitId)
        {
            var req = NormalizeTrait(traitId);
            return !string.IsNullOrEmpty(req) && (Traits.Contains(req) || FranchiseTraits.Matches(Traits, req));
        }

        private static int ComputeEffectiveCombatClass(CharacterDefinition c)
        {
            var s = c?.BaseStats;
            if (s == null) return 0;
            if (s.CombatClass > 0) return s.CombatClass;
            // CombatClassRules.Score uses tenths; divide by 10 to approximate base CC scale
            var score = CombatClassRules.Score(s);
            if (score > 0) return (int)Math.Min(int.MaxValue, score / 10);
            return s.Attack + s.Defense + (s.MaxHealth / 10);
        }

        private static void AnalyzeStats(CharacterDefinition c, UnitCombatProfile p)
        {
            var s = c.BaseStats;
            if (s == null) return;

            var atk = Math.Max(0, s.Attack);
            var def = Math.Max(0, s.Defense);
            var hp = Math.Max(0, s.MaxHealth);
            var critBonus = Math.Max(0, s.CritChanceBp) / 10000.0 + Math.Max(0, s.CritDamageBp - 10000) / 20000.0;
            var pierceBonus = Math.Max(0, s.PierceBp) / 10000.0;
            var blockBonus = Math.Max(0, s.BlockChanceBp) / 10000.0 + Math.Max(0, s.BlockPowerBp) / 20000.0;
            var resBonus = (Math.Max(0, s.ResistanceBp) + Math.Max(0, s.CritResistanceBp) + Math.Max(0, s.EvadeBp)) / 10000.0;
            var regenBonus = (Math.Max(0, s.RegenerationBp) + Math.Max(0, s.LifeStealBp) + Math.Max(0, s.ShieldEfficiencyBp)) / 10000.0;
            var ctrlBonus = Math.Max(0, s.ControlBp - 10000) / 10000.0;

            var rarityScale = 1.0 + p.RarityTier * 0.22;

            p.RawOffense += (atk * (1.0 + critBonus * 0.6 + pierceBonus * 0.5)) * rarityScale;
            p.RawStallTank += (def * 1.45 + hp * 0.045) * (1.0 + blockBonus * 0.65 + resBonus * 0.4) * rarityScale;
            p.RawSustain += (hp * 0.02 + regenBonus * 350.0) * rarityScale;
            p.RawControlGauge += (ctrlBonus * 400.0 + def * 0.15) * rarityScale;
        }

        private static void AnalyzeSkillsAndUltimate(CharacterDefinition c, UnitCombatProfile p)
        {
            var rarityScale = 1.0 + p.RarityTier * 0.15;

            if (c.Skills != null)
            {
                foreach (var skill in c.Skills)
                {
                    if (skill == null) continue;
                    var rank1 = skill.Ranks != null && skill.Ranks.Count > 0 ? skill.Ranks[0] : null;
                    var cat = rank1 != null && rank1.HasCardKind ? rank1.Category : skill.Category;

                    if (cat == CardCategory.Attack || cat == CardCategory.AttackDebuff)
                        p.RawOffense += 140.0 * rarityScale;
                    if (cat == CardCategory.Stance)
                        p.RawStallTank += 260.0 * rarityScale;
                    if (cat == CardCategory.Recovery)
                    {
                        p.RawSustain += 380.0 * rarityScale;
                        p.HasTeamHealOrShield = true;
                    }
                    if (cat == CardCategory.Debuff || cat == CardCategory.AttackDebuff)
                        p.RawControlGauge += 140.0 * rarityScale;

                    if (rank1?.Effect != null)
                        InspectEffect(rank1.Effect, p, isUltimate: false, rarityScale: rarityScale);
                }
            }

            if (c.UltimateTiers != null && c.UltimateTiers.Count > 0)
            {
                var ult = c.UltimateTiers[0];
                if (ult != null)
                {
                    if (ult.Category == CardCategory.Recovery)
                    {
                        p.RawSustain += 420.0 * rarityScale;
                        p.HasTeamHealOrShield = true;
                    }
                    else if (ult.Category == CardCategory.Stance)
                    {
                        p.RawStallTank += 280.0 * rarityScale;
                    }
                    else
                    {
                        p.RawOffense += 160.0 * rarityScale;
                    }

                    if (ult.Effect != null)
                        InspectEffect(ult.Effect, p, isUltimate: true, rarityScale: rarityScale);
                }
            }
        }

        private static void InspectEffect(EffectDefinition eff, UnitCombatProfile p, bool isUltimate, double rarityScale)
        {
            if (eff == null) return;
            InspectOperation(eff, p, isUltimate, rarityScale);
            if (eff.Sequence != null)
            {
                foreach (var step in eff.Sequence)
                    if (step?.Effect != null) InspectOperation(step.Effect, p, isUltimate, rarityScale);
            }
        }

        private static void InspectOperation(EffectOperationDefinition op, UnitCombatProfile p, bool isUltimate, double rarityScale)
        {
            if (op == null) return;

            var elem = op.DamageElement != ElementId.None
                ? op.DamageElement
                : (op.ElementalApplication != null ? op.ElementalApplication.Element : ElementId.None);
            if (elem != ElementId.None)
            {
                p.Elements.Add(elem);
                p.AppliedTags.Add("element." + elem.ToString().ToLowerInvariant());
            }

            if (op.Kind == EffectKind.Damage)
            {
                var coef = Math.Max(0, op.CoefficientBp) / 10000.0;
                var aoeMult = op.Target == EffectTargetScope.AllEnemies ? 1.45 : 1.0;
                p.RawOffense += coef * (isUltimate ? 110.0 : 180.0) * aoeMult * rarityScale;

                if (op.DotType != DotType.None)
                    p.AppliedTags.Add("dot." + op.DotType.ToString().ToLowerInvariant());

                if (!string.IsNullOrWhiteSpace(op.ConsumeTargetRecipeId))
                    AddExploitedTagFromRecipeId(op.ConsumeTargetRecipeId, p);
            }
            else if (op.Kind == EffectKind.Heal)
            {
                var allyMult = op.Target == EffectTargetScope.AllAllies ? 1.6 : 1.0;
                p.RawSustain += 320.0 * allyMult * rarityScale;
                if (op.Target == EffectTargetScope.AllAllies || op.Target == EffectTargetScope.SelectedAlly)
                    p.HasTeamHealOrShield = true;
            }
            else if (op.Kind == EffectKind.Cleanse)
            {
                p.RawSustain += 180.0 * rarityScale;
                p.RawStallTank += 120.0 * rarityScale;
            }
            else if (op.Kind == EffectKind.ChangePowerGauge)
            {
                if (op.PowerGaugeAmount < 0 && (op.Target == EffectTargetScope.SelectedEnemy || op.Target == EffectTargetScope.AllEnemies))
                {
                    p.RawControlGauge += 260.0 * rarityScale;
                    p.HasPowerGaugeDrain = true;
                }
                else if (op.PowerGaugeAmount > 0 && (op.Target == EffectTargetScope.AllAllies || op.Target == EffectTargetScope.Self))
                {
                    p.RawOffense += 140.0 * rarityScale;
                    p.RawControlGauge += 140.0 * rarityScale;
                }
            }
            else if (op.Kind == EffectKind.ApplyStatus && op.StatusRecipe != null)
            {
                InspectStatusRecipe(op.StatusRecipe, op.Target, p, rarityScale);
            }

            if (op.OnKillSelfHealMaxHealthBp > 0)
                p.RawSustain += 140.0 * rarityScale;

            if (op.Conditions != null)
            {
                foreach (var cond in op.Conditions)
                    InspectConditionForExploitedTags(cond, p);
            }
        }

        private static void InspectStatusRecipe(StatusRecipeDefinition recipe, EffectTargetScope target, UnitCombatProfile p, double rarityScale)
        {
            if (recipe == null) return;

            if (recipe.Tags != null)
            {
                foreach (var tag in recipe.Tags)
                {
                    if (string.IsNullOrWhiteSpace(tag)) continue;
                    var t = tag.Trim().ToLowerInvariant();
                    p.AppliedTags.Add(t);
                    if (t.Contains("stun") || t.Contains("freeze") || t.Contains("paralyze") || t.Contains("seal") || t.Contains("petrify"))
                        p.RawControlGauge += 320.0 * rarityScale;
                }
            }

            if (!string.IsNullOrWhiteSpace(recipe.Id))
            {
                var id = recipe.Id.Trim().ToLowerInvariant();
                if (id.Contains("ignite") || id.Contains("burn")) p.AppliedTags.Add(CombatTags.Ignite);
                if (id.Contains("bleed")) p.AppliedTags.Add(CombatTags.Bleed);
                if (id.Contains("shock")) p.AppliedTags.Add(CombatTags.Shock);
                if (id.Contains("poison")) p.AppliedTags.Add(CombatTags.Poison);
                if (id.Contains("frost")) p.AppliedTags.Add("status.frostbite");
                if (id.Contains("freeze") || id.Contains("stun") || id.Contains("paralyze") || id.Contains("seal"))
                    p.RawControlGauge += 320.0 * rarityScale;
            }

            if ((recipe.Behavior & StatusBehavior.Disable) != 0 || recipe.DisableMask != CardCategoryMask.None)
                p.RawControlGauge += 360.0 * rarityScale;

            if ((recipe.Behavior & StatusBehavior.Taunt) != 0 || recipe.Taunt || (recipe.Behavior & StatusBehavior.Stance) != 0)
                p.RawStallTank += 280.0 * rarityScale;

            if ((recipe.Behavior & StatusBehavior.Barrier) != 0 || recipe.BarrierCoefficientBp > 0)
            {
                p.RawStallTank += 260.0 * rarityScale;
                p.RawSustain += 240.0 * rarityScale;
                if (target == EffectTargetScope.AllAllies || target == EffectTargetScope.SelectedAlly)
                    p.HasTeamHealOrShield = true;
            }

            if ((recipe.Behavior & StatusBehavior.Heal) != 0 || recipe.PeriodicHealing != null)
            {
                p.RawSustain += 280.0 * rarityScale;
                if (target == EffectTargetScope.AllAllies || target == EffectTargetScope.SelectedAlly)
                    p.HasTeamHealOrShield = true;
            }

            if ((recipe.Behavior & StatusBehavior.DamageOverTime) != 0 || recipe.PeriodicDamage != null)
            {
                var dot = recipe.PeriodicDamage != null ? recipe.PeriodicDamage.DotType : DotType.None;
                if (dot != DotType.None) p.AppliedTags.Add("dot." + dot.ToString().ToLowerInvariant());
                if (recipe.PeriodicDamage != null && recipe.PeriodicDamage.Element != ElementId.None)
                {
                    p.Elements.Add(recipe.PeriodicDamage.Element);
                    p.AppliedTags.Add("element." + recipe.PeriodicDamage.Element.ToString().ToLowerInvariant());
                }
                p.RawOffense += 130.0 * rarityScale;
            }

            if (recipe.EndTurnPowerGaugeLoss > 0)
            {
                p.RawControlGauge += 240.0 * rarityScale;
                p.HasPowerGaugeDrain = true;
            }

            if (recipe.Modifiers != null)
            {
                foreach (var mod in recipe.Modifiers)
                {
                    if (mod == null) continue;
                    var amt = mod.Amount;
                    if (target == EffectTargetScope.AllEnemies || target == EffectTargetScope.SelectedEnemy)
                    {
                        if (amt < 0 && IsOffensiveStatOrTarget(mod))
                            p.RawStallTank += 160.0 * rarityScale;
                        else if (amt < 0 && IsDefensiveStatOrTarget(mod))
                            p.RawOffense += 140.0 * rarityScale;
                    }
                    else
                    {
                        if (amt > 0 && IsOffensiveStatOrTarget(mod))
                            p.RawOffense += 150.0 * rarityScale;
                        if (amt > 0 && IsDefensiveStatOrTarget(mod))
                            p.RawStallTank += 180.0 * rarityScale;
                    }
                }
            }
        }

        private static void AnalyzePassive(CharacterDefinition c, BattleModeMask mode, UnitCombatProfile p)
        {
            var passive = c.Passive;
            var sourceType = (c.PassiveSource?.SourceType ?? string.Empty).Trim();
            var restriction = (c.PassiveSource?.Restriction ?? string.Empty).Trim();
            var rarityScale = 1.0 + p.RarityTier * 0.15;

            var sourceModeMask = ResolveSourceRestrictionModes(restriction);
            var anyActivePassiveRule = false;
            var hasReservePresence = false;
            var hasActiveOnlyPresence = false;

            if (sourceType.IndexOf("SUB", StringComparison.OrdinalIgnoreCase) >= 0 ||
                sourceType.IndexOf("Off-Field", StringComparison.OrdinalIgnoreCase) >= 0)
                hasReservePresence = true;
            else if (passive == null && TeamCandidateGenerator.IsReserveSpecialist(c))
                hasReservePresence = true;

            if (passive != null)
            {
                if (passive.Auras != null)
                {
                    foreach (var aura in passive.Auras)
                    {
                        if (aura == null) continue;
                        var gateModes = aura.Gate != null ? aura.Gate.Modes : BattleModeMask.All;
                        if (gateModes == 0) gateModes = BattleModeMask.All;
                        var effectiveModes = gateModes & sourceModeMask;
                        if (!ModeMatches(effectiveModes, mode)) continue;

                        anyActivePassiveRule = true;
                        var presence = aura.Gate != null ? aura.Gate.Presence : PassivePresence.LivingRoster;
                        if (presence == PassivePresence.LivingRoster || presence == PassivePresence.LivingReserve)
                            hasReservePresence = true;
                        else if (presence == PassivePresence.LivingActive)
                            hasActiveOnlyPresence = true;

                        if (aura.RequireRoster && aura.RosterRequirement != null)
                            AddRosterDependency(aura.RosterRequirement, effectiveModes, presence, p);

                        if (aura.Conditions != null)
                        {
                            foreach (var cond in aura.Conditions)
                            {
                                InspectConditionForExploitedTags(cond, p);
                                if (cond?.Kind == EffectConditionKind.RosterCountAtLeast)
                                    AddRosterDependency(cond, effectiveModes, presence, p);
                            }
                        }

                        if (aura.Scaling == PassiveScaling.FieldStatusStacks && !string.IsNullOrWhiteSpace(aura.ScalingKey))
                            p.ExploitedTags.Add(aura.ScalingKey.Trim().ToLowerInvariant());

                        var targets = aura.Targets ?? new PassiveTargetFilter();
                        var spec = BuildAuraBuffSpec(aura, targets, effectiveModes, presence, restriction);

                        // Classify self-only vs team-wide vs enemy-debuffing aura
                        if (targets.Relation == PassiveRelation.Self)
                        {
                            if (spec.IsOffensive) p.RawOffense += spec.Strength * 42.0 * rarityScale;
                            if (spec.IsDefensive) p.RawStallTank += spec.Strength * 48.0 * rarityScale;
                            if (spec.IsSustain) p.RawSustain += spec.Strength * 45.0 * rarityScale;
                            if (spec.IsControlOrGauge) p.RawControlGauge += spec.Strength * 40.0 * rarityScale;
                        }
                        else if (targets.Relation == PassiveRelation.Allies || targets.Relation == PassiveRelation.Any)
                        {
                            p.TeamBuffs.Add(spec);
                            if (spec.IsOffensive) p.RawOffense += spec.Strength * 26.0;
                            if (spec.IsDefensive) p.RawStallTank += spec.Strength * 34.0;
                            if (spec.IsSustain)
                            {
                                p.RawSustain += spec.Strength * 34.0;
                                p.HasTeamHealOrShield = true;
                            }
                            if (spec.IsControlOrGauge) p.RawControlGauge += spec.Strength * 28.0;

                            if (presence == PassivePresence.LivingRoster || presence == PassivePresence.LivingReserve)
                                p.RawReserveUtility += spec.Strength * 45.0;
                        }
                        else if (targets.Relation == PassiveRelation.Enemies)
                        {
                            spec.IsEnemyDebuff = true;
                            p.TeamBuffs.Add(spec);
                            if (spec.IsDefensive)
                            {
                                p.RawStallTank += spec.Strength * 40.0;
                                p.HasEnemyWeakeningAura = true;
                            }
                            if (spec.IsOffensive) p.RawOffense += spec.Strength * 30.0;
                            if (spec.IsControlOrGauge) p.RawControlGauge += spec.Strength * 35.0;
                            if (presence == PassivePresence.LivingRoster || presence == PassivePresence.LivingReserve)
                                p.RawReserveUtility += spec.Strength * 40.0;
                        }
                    }
                }

                if (passive.Reactions != null)
                {
                    foreach (var react in passive.Reactions)
                    {
                        if (react == null) continue;
                        var gateModes = react.Gate != null ? react.Gate.Modes : BattleModeMask.All;
                        if (gateModes == 0) gateModes = BattleModeMask.All;
                        var effectiveModes = gateModes & sourceModeMask;
                        if (!ModeMatches(effectiveModes, mode)) continue;

                        anyActivePassiveRule = true;
                        var presence = react.Gate != null ? react.Gate.Presence : PassivePresence.LivingRoster;
                        if (presence == PassivePresence.LivingRoster || presence == PassivePresence.LivingReserve)
                            hasReservePresence = true;
                        else if (presence == PassivePresence.LivingActive)
                            hasActiveOnlyPresence = true;

                        if (react.Trigger == PassiveEventKind.ElementalReactionTriggered)
                        {
                            p.ExploitedTags.Add("elemental.reaction");
                            if (react.RequiredReactionElement != ElementId.None)
                            {
                                p.Elements.Add(react.RequiredReactionElement);
                                p.ExploitedTags.Add("element." + react.RequiredReactionElement.ToString().ToLowerInvariant());
                            }
                        }
                        if (react.RequiredDamageElement != ElementId.None)
                        {
                            p.Elements.Add(react.RequiredDamageElement);
                            p.ExploitedTags.Add("element." + react.RequiredDamageElement.ToString().ToLowerInvariant());
                        }

                        if (react.Conditions != null)
                        {
                            foreach (var cond in react.Conditions)
                            {
                                InspectConditionForExploitedTags(cond, p);
                                if (cond?.Kind == EffectConditionKind.RosterCountAtLeast)
                                    AddRosterDependency(cond, effectiveModes, presence, p);
                            }
                        }

                        InspectReactionSemantics(react, effectiveModes, presence, p, rarityScale);
                    }
                }

                if (passive.Support != null && passive.Support.IsConfigured && ModeMatches(sourceModeMask, mode))
                {
                    anyActivePassiveRule = true;
                    var sup = passive.Support;
                    if (sup.Presence == PassivePresence.LivingRoster || sup.Presence == PassivePresence.LivingReserve ||
                        (sup.SwirlStrengthBp > 0 && (sup.SwirlPresence == PassivePresence.LivingRoster || sup.SwirlPresence == PassivePresence.LivingReserve)))
                        hasReservePresence = true;
                    else
                        hasActiveOnlyPresence = true;

                    if (sup.OpeningTeamGauge > 0)
                    {
                        p.HasOpeningGauge = true;
                        p.RawControlGauge += sup.OpeningTeamGauge * 240.0;
                        p.RawOffense += sup.OpeningTeamGauge * 200.0;
                        p.TeamBuffs.Add(new PassiveBuffSpec
                        {
                            Modes = sourceModeMask,
                            Presence = sup.Presence,
                            Relation = PassiveRelation.Allies,
                            IsOffensive = true,
                            IsControlOrGauge = true,
                            Strength = sup.OpeningTeamGauge * 6.0
                        });
                        if (sup.Presence != PassivePresence.LivingActive)
                            p.RawReserveUtility += sup.OpeningTeamGauge * 220.0;
                    }

                    if (sup.DamageHealLowestAllyBp > 0)
                    {
                        p.HasTeamHealOrShield = true;
                        p.RawSustain += sup.DamageHealLowestAllyBp * 0.14;
                        p.RawStallTank += sup.DamageHealLowestAllyBp * 0.06;
                        p.TeamBuffs.Add(new PassiveBuffSpec
                        {
                            Modes = sourceModeMask,
                            Presence = sup.Presence,
                            Relation = PassiveRelation.Allies,
                            IsSustain = true,
                            IsDefensive = true,
                            Strength = Math.Min(12.0, sup.DamageHealLowestAllyBp / 400.0)
                        });
                    }

                    if (sup.BonusCritChanceBp > 0 || sup.BonusDamageBp > 0)
                    {
                        var val = (sup.BonusCritChanceBp + sup.BonusDamageBp) / 500.0;
                        p.RawOffense += val * 45.0;
                        if (!string.IsNullOrWhiteSpace(sup.BonusAgainstRecipeId))
                            AddExploitedTagFromRecipeId(sup.BonusAgainstRecipeId, p);
                        p.TeamBuffs.Add(new PassiveBuffSpec
                        {
                            Modes = sourceModeMask,
                            Presence = sup.Presence,
                            Relation = PassiveRelation.Allies,
                            IsOffensive = true,
                            Strength = Math.Min(10.0, val)
                        });
                    }

                    if (sup.AttackerGaugeGainBp > 0)
                    {
                        p.RawControlGauge += sup.AttackerGaugeGainBp * 0.06;
                        if (!string.IsNullOrWhiteSpace(sup.AttackerGaugeAgainstRecipeId))
                            AddExploitedTagFromRecipeId(sup.AttackerGaugeAgainstRecipeId, p);
                    }

                    if (sup.SwirlStrengthBp > 0)
                    {
                        p.ExploitedTags.Add("elemental.reaction");
                        p.RawOffense += sup.SwirlStrengthBp * 0.04;
                        if (sup.SwirlPresence != PassivePresence.LivingActive)
                            p.RawReserveUtility += 160.0;
                    }
                }
            }
            else if (ModeMatches(sourceModeMask, mode) && !string.IsNullOrWhiteSpace(restriction))
            {
                // Fallback when PassiveDefinition is null (e.g., lightweight synthetic tests):
                // infer attribute/trait restriction from PassiveSource.Restriction
                var fallback = BuildFallbackSpecFromSourceRestriction(restriction, sourceType, sourceModeMask);
                if (fallback != null)
                {
                    anyActivePassiveRule = true;
                    p.TeamBuffs.Add(fallback);
                    if (hasReservePresence) p.RawReserveUtility += 160.0;
                }
            }

            p.PassiveActiveInMode = anyActivePassiveRule || (passive == null && ModeMatches(sourceModeMask, mode));
            p.WorksFromReserve = hasReservePresence && p.PassiveActiveInMode;
            p.HasActiveOnlyPassive = hasActiveOnlyPresence && !hasReservePresence;

            // Reserve-only detection: has reserve-compatible passive AND lower active combat power / sub-tagged
            var hasSubSource = sourceType.IndexOf("SUB", StringComparison.OrdinalIgnoreCase) >= 0 ||
                               sourceType.IndexOf("Off-Field", StringComparison.OrdinalIgnoreCase) >= 0;
            var hasLivingReserveOnly = passive != null &&
                ((passive.Auras?.Any(a => a?.Gate?.Presence == PassivePresence.LivingReserve) == true) ||
                 (passive.Reactions?.Any(r => r?.Gate?.Presence == PassivePresence.LivingReserve) == true)) &&
                !hasActiveOnlyPresence;
            var role = c.Role ?? string.Empty;
            var roleSubOnly = (role.IndexOf("4th Slot", StringComparison.OrdinalIgnoreCase) >= 0 ||
                               role.IndexOf("4th SUB", StringComparison.OrdinalIgnoreCase) >= 0 ||
                               role.IndexOf("(Sub)", StringComparison.OrdinalIgnoreCase) >= 0) &&
                              role.IndexOf("Attacker", StringComparison.OrdinalIgnoreCase) < 0 &&
                              role.IndexOf("Tank", StringComparison.OrdinalIgnoreCase) < 0 &&
                              role.IndexOf("Defender", StringComparison.OrdinalIgnoreCase) < 0 &&
                              role.IndexOf("Crowd Control", StringComparison.OrdinalIgnoreCase) < 0;

            p.IsReserveOnly = p.WorksFromReserve && (hasLivingReserveOnly || (hasSubSource && p.RarityTier <= 1) || roleSubOnly);

            if (p.WorksFromReserve && p.RawReserveUtility <= 0.0)
                p.RawReserveUtility = 120.0 + p.RarityTier * 40.0;
        }

        private static PassiveBuffSpec BuildAuraBuffSpec(
            PassiveAuraDefinition aura,
            PassiveTargetFilter targets,
            BattleModeMask modes,
            PassivePresence presence,
            string restrictionFallback)
        {
            var spec = new PassiveBuffSpec
            {
                Modes = modes,
                Presence = presence,
                Relation = targets.Relation,
                IncludeOwner = targets.IncludeOwner,
                IncludeReserve = targets.IncludeReserve,
                AttributeId = NormalizeId(targets.AttributeId),
                TraitId = NormalizeTrait(targets.TraitId),
                SeriesId = NormalizeId(targets.SeriesId),
                FamilyId = NormalizeId(targets.FamilyId),
                ScalingStatusTag = aura.Scaling == PassiveScaling.FieldStatusStacks ? NormalizeId(aura.ScalingKey) : null
            };

            // If target filter didn't specify Attribute/Trait but PassiveSource.Restriction did, fill it in
            if (string.IsNullOrEmpty(spec.AttributeId) && string.IsNullOrEmpty(spec.TraitId) &&
                targets.Relation == PassiveRelation.Allies && !string.IsNullOrWhiteSpace(restrictionFallback))
            {
                ApplyRestrictionHint(restrictionFallback, spec);
            }

            var totalStrength = 0.0;
            if (aura.Modifiers != null)
            {
                foreach (var mod in aura.Modifiers)
                {
                    if (mod == null) continue;
                    var absAmt = Math.Abs(mod.Amount);
                    var mag = Math.Min(12.0, absAmt / 500.0);
                    if (aura.Scaling == PassiveScaling.OwnerCounter || aura.Scaling == PassiveScaling.FieldStatusStacks)
                        mag = Math.Min(12.0, mag * 2.2);
                    totalStrength += Math.Max(1.0, mag);

                    if (targets.Relation == PassiveRelation.Enemies)
                    {
                        // Reducing enemy ATK/Crit/Pierce/Damage = defensive mitigation for our team!
                        if (mod.Amount < 0 && IsOffensiveStatOrTarget(mod)) spec.IsDefensive = true;
                        else if (mod.Amount < 0 && (mod.ResolvedStat == StatId.Recovery || mod.ResolvedStat == StatId.Regeneration))
                            spec.IsOffensive = true;
                        else if (mod.Amount < 0 && (mod.ResolvedStat == StatId.Avoidance || mod.ResolvedStat == StatId.Resistance))
                            spec.IsControlOrGauge = true;
                        else if (mod.Amount < 0 && IsDefensiveStatOrTarget(mod))
                            spec.IsOffensive = true;
                        else
                            spec.IsDefensive = true;
                    }
                    else
                    {
                        if (IsOffensiveStatOrTarget(mod)) spec.IsOffensive = true;
                        if (IsDefensiveStatOrTarget(mod)) spec.IsDefensive = true;
                        if (IsSustainStat(mod)) spec.IsSustain = true;
                        if (IsControlStat(mod)) spec.IsControlOrGauge = true;
                    }
                }
            }

            spec.Strength = Math.Max(1.5, Math.Min(18.0, totalStrength));
            return spec;
        }

        private static void InspectReactionSemantics(
            PassiveReactionDefinition react,
            BattleModeMask modes,
            PassivePresence presence,
            UnitCombatProfile p,
            double rarityScale)
        {
            var id = (react.Id ?? string.Empty).ToLowerInvariant();
            var isOpeningGauge = react.Trigger == PassiveEventKind.BattleStarted &&
                                 (id.Contains("gauge") || HasCommand(react, c => c.Kind == PassiveCommandKind.ChangePowerGauge && c.Amount > 0));
            var isGaugeDrain = id.Contains("pg-drain") || id.Contains("drain") ||
                               HasCommand(react, c => c.Kind == PassiveCommandKind.ChangePowerGauge && c.Amount < 0) ||
                               HasCommand(react, c => c.Effect?.Kind == CardEffectOperationKind.ChangePowerGauge && c.Effect.Magnitude < 0);

            if (isOpeningGauge)
            {
                p.HasOpeningGauge = true;
                p.RawOffense += 240.0 * rarityScale;
                p.RawControlGauge += 240.0 * rarityScale;
                p.TeamBuffs.Add(new PassiveBuffSpec
                {
                    Modes = modes,
                    Presence = presence,
                    Relation = PassiveRelation.Allies,
                    IsOffensive = true,
                    IsControlOrGauge = true,
                    Strength = 7.0
                });
                if (presence != PassivePresence.LivingActive)
                    p.RawReserveUtility += 240.0;
            }

            if (isGaugeDrain)
            {
                p.HasPowerGaugeDrain = true;
                p.RawControlGauge += 300.0 * rarityScale;
                p.RawOffense += 140.0 * rarityScale;
                p.TeamBuffs.Add(new PassiveBuffSpec
                {
                    Modes = modes,
                    Presence = presence,
                    Relation = PassiveRelation.Enemies,
                    IsControlOrGauge = true,
                    IsOffensive = true,
                    IsEnemyDebuff = true,
                    Strength = 6.5
                });
                if (presence != PassivePresence.LivingActive)
                    p.RawReserveUtility += 230.0;
            }

            if (id.Contains("heal") || id.Contains("recovery") || id.Contains("barrier") || id.Contains("shield") || id.Contains("protection"))
            {
                p.RawSustain += 220.0 * rarityScale;
                p.RawStallTank += 180.0 * rarityScale;
                if (id.Contains("team")) p.HasTeamHealOrShield = true;
            }

            if (id.Contains("reduction") || id.Contains("weakening") || id.Contains("counter") || id.Contains("taunt") || id.Contains("block") || id.Contains("attack-down"))
            {
                p.RawStallTank += 240.0 * rarityScale;
                if (id.Contains("enemy")) p.HasEnemyWeakeningAura = true;
            }

            if (id.Contains("crit") || id.Contains("damage") || id.Contains("attack-bonus") || id.Contains("attack-buff") || id.Contains("ultimate") || id.Contains("pierce"))
            {
                p.RawOffense += 210.0 * rarityScale;
                if (id.Contains("team") && presence != PassivePresence.LivingActive)
                {
                    p.RawReserveUtility += 190.0;
                    p.TeamBuffs.Add(new PassiveBuffSpec
                    {
                        Modes = modes,
                        Presence = presence,
                        Relation = PassiveRelation.Allies,
                        IsOffensive = true,
                        Strength = 5.5
                    });
                }
            }

            if (id.Contains("ignite") || id.Contains("burn")) p.ExploitedTags.Add(CombatTags.Ignite);
            if (id.Contains("bleed")) p.ExploitedTags.Add(CombatTags.Bleed);
            if (id.Contains("shock")) p.ExploitedTags.Add(CombatTags.Shock);
            if (id.Contains("frost")) p.ExploitedTags.Add("status.frostbite");

            if (react.Commands != null)
            {
                foreach (var cmd in react.Commands)
                {
                    if (cmd == null) continue;
                    if (cmd.Kind == PassiveCommandKind.IncreaseCurrentAttackPercent ||
                        cmd.Kind == PassiveCommandKind.IncreaseCurrentDamageDealtPercent ||
                        cmd.Kind == PassiveCommandKind.IncreaseCurrentCritChancePercent ||
                        cmd.Kind == PassiveCommandKind.GuaranteeCurrentCritical ||
                        cmd.Kind == PassiveCommandKind.IgnoreCurrentTargetCritDefensePercent)
                        p.RawOffense += 170.0 * rarityScale;

                    if (cmd.Effect != null)
                    {
                        if (cmd.Effect.Kind == CardEffectOperationKind.Heal)
                        {
                            p.RawSustain += 220.0 * rarityScale;
                            if (cmd.Effect.Target == EffectTargetScope.AllAllies) p.HasTeamHealOrShield = true;
                        }
                        else if (cmd.Effect.Kind == CardEffectOperationKind.ReduceCurrentDamage)
                            p.RawStallTank += 220.0 * rarityScale;
                        else if (cmd.Effect.Kind == CardEffectOperationKind.ApplyStatus && cmd.Effect.Status?.InlineRecipe != null)
                            InspectStatusRecipe(cmd.Effect.Status.InlineRecipe, cmd.Effect.Target, p, rarityScale);
                    }
                }
            }
        }

        private static bool HasCommand(PassiveReactionDefinition react, Func<PassiveCommandDefinition, bool> predicate)
        {
            if (react?.Commands == null) return false;
            foreach (var c in react.Commands)
                if (c != null && predicate(c)) return true;
            return false;
        }

        private static void AddRosterDependency(EffectConditionDefinition cond, BattleModeMask modes, PassivePresence presence, UnitCombatProfile p)
        {
            if (cond?.RosterFilter == null) return;
            var rf = cond.RosterFilter;
            if (rf.Relation != PassiveRelation.Allies && rf.Relation != PassiveRelation.Any) return;
            if (string.IsNullOrWhiteSpace(rf.AttributeId) && string.IsNullOrWhiteSpace(rf.TraitId) &&
                string.IsNullOrWhiteSpace(rf.SeriesId) && string.IsNullOrWhiteSpace(rf.FamilyId))
                return;

            p.RosterDependencies.Add(new RosterDependencySpec
            {
                Modes = modes,
                Presence = presence,
                AttributeId = NormalizeId(rf.AttributeId),
                TraitId = NormalizeTrait(rf.TraitId),
                SeriesId = NormalizeId(rf.SeriesId),
                FamilyId = NormalizeId(rf.FamilyId),
                IncludeOwner = rf.IncludeOwner,
                Threshold = Math.Max(1, cond.Threshold)
            });
        }

        private static void InspectConditionForExploitedTags(EffectConditionDefinition cond, UnitCombatProfile p)
        {
            if (cond == null) return;
            if (!string.IsNullOrWhiteSpace(cond.Tag))
                p.ExploitedTags.Add(cond.Tag.Trim().ToLowerInvariant());
            if (!string.IsNullOrWhiteSpace(cond.RecipeId))
                AddExploitedTagFromRecipeId(cond.RecipeId, p);
            if (cond.Kind == EffectConditionKind.TargetHasDebuff)
                p.ExploitedTags.Add("any.debuff");
            if (cond.Kind == EffectConditionKind.TargetHasShield)
                p.ExploitedTags.Add("any.shield");
            if (cond.Kind == EffectConditionKind.TargetHasElementalAura)
                p.ExploitedTags.Add("elemental.reaction");
            if (cond.Children != null)
            {
                foreach (var child in cond.Children)
                    InspectConditionForExploitedTags(child, p);
            }
        }

        private static void AddExploitedTagFromRecipeId(string recipeId, UnitCombatProfile p)
        {
            if (string.IsNullOrWhiteSpace(recipeId)) return;
            var id = recipeId.Trim().ToLowerInvariant();
            p.ExploitedTags.Add(id);
            if (id.Contains("ignite") || id.Contains("burn")) p.ExploitedTags.Add(CombatTags.Ignite);
            if (id.Contains("bleed")) p.ExploitedTags.Add(CombatTags.Bleed);
            if (id.Contains("shock")) p.ExploitedTags.Add(CombatTags.Shock);
            if (id.Contains("poison")) p.ExploitedTags.Add(CombatTags.Poison);
            if (id.Contains("frost")) p.ExploitedTags.Add("status.frostbite");
        }

        private static void ApplyMildRoleTiebreaker(CharacterDefinition c, UnitCombatProfile p)
        {
            // Take textual Role with a grain of salt: only a small 5-8% tiebreaker nudge
            var role = c.Role ?? string.Empty;
            if (string.IsNullOrWhiteSpace(role)) return;
            if (role.IndexOf("Attacker", StringComparison.OrdinalIgnoreCase) >= 0 ||
                role.IndexOf("Assassin", StringComparison.OrdinalIgnoreCase) >= 0)
                p.RawOffense += 55.0;
            if (role.IndexOf("Tank", StringComparison.OrdinalIgnoreCase) >= 0 ||
                role.IndexOf("Defender", StringComparison.OrdinalIgnoreCase) >= 0)
                p.RawStallTank += 65.0;
            if (role.IndexOf("Crowd Control", StringComparison.OrdinalIgnoreCase) >= 0)
                p.RawControlGauge += 65.0;
            if (role.IndexOf("Support", StringComparison.OrdinalIgnoreCase) >= 0)
                p.RawSustain += 35.0;
        }

        private static PassiveBuffSpec BuildFallbackSpecFromSourceRestriction(string restriction, string sourceType, BattleModeMask modes)
        {
            if (string.Equals(restriction, "Own", StringComparison.OrdinalIgnoreCase)) return null;
            var spec = new PassiveBuffSpec
            {
                Modes = modes,
                Presence = sourceType.IndexOf("SUB", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           sourceType.IndexOf("Off-Field", StringComparison.OrdinalIgnoreCase) >= 0
                    ? PassivePresence.LivingRoster
                    : PassivePresence.LivingActive,
                Relation = PassiveRelation.Allies,
                IsOffensive = true,
                IsDefensive = true,
                Strength = 4.0
            };
            ApplyRestrictionHint(restriction, spec);
            return spec;
        }

        private static void ApplyRestrictionHint(string restriction, PassiveBuffSpec spec)
        {
            var r = (restriction ?? string.Empty).Trim().ToLowerInvariant();
            if (r.Contains("green")) spec.AttributeId = "attribute.green";
            else if (r.Contains("red")) spec.AttributeId = "attribute.red";
            else if (r.Contains("blue")) spec.AttributeId = "attribute.blue";
            else if (r.Contains("yellow")) spec.AttributeId = "attribute.yellow";
            else if (r.Contains("purple")) spec.AttributeId = "attribute.purple";
            else if (r.Contains("women")) spec.TraitId = "trait.women";
        }

        private static BattleModeMask ResolveSourceRestrictionModes(string restriction)
        {
            if (string.IsNullOrWhiteSpace(restriction)) return BattleModeMask.All;
            var r = restriction.Trim().ToUpperInvariant();
            if (r == "PVP" || r.Contains("PVP-ONLY")) return BattleModeMask.PvP;
            if (r == "PVE" || r.Contains("PVE-ONLY")) return BattleModeMask.PvE;
            return BattleModeMask.All;
        }

        public static bool ModeMatches(BattleModeMask ruleModes, BattleModeMask targetMode)
        {
            if (targetMode == BattleModeMask.All || targetMode == 0) return true;
            if (ruleModes == 0 || ruleModes == BattleModeMask.All) return true;
            return (ruleModes & targetMode) != 0;
        }

        private static bool IsOffensiveStatOrTarget(StatModifierDefinition mod)
        {
            var t = mod.ResolvedTarget;
            if (t == ModifierTarget.AnyDamageDealt || t == ModifierTarget.UltimateDamageDealt ||
                t == ModifierTarget.AttributeAdvantageDamageDealt || t == ModifierTarget.ElementalDamageDealt ||
                t == ModifierTarget.SingleTargetDamageDealt || t == ModifierTarget.FamilyDamageDealt ||
                t == ModifierTarget.EntityDamageDealt || t == ModifierTarget.DotTypeDamageDealt)
                return true;
            if (t == ModifierTarget.StatBundle)
                return mod.ResolvedBundle == StatBundleKind.AttackRelated ||
                       mod.ResolvedBundle == StatBundleKind.BasicStats ||
                       mod.ResolvedBundle == StatBundleKind.AllStats;
            if (t != ModifierTarget.Stat) return false;
            switch (mod.ResolvedStat)
            {
                case StatId.Attack:
                case StatId.Pierce:
                case StatId.CritChance:
                case StatId.CritDamage:
                case StatId.DamageDealt:
                case StatId.AdditionalDamageDealt:
                case StatId.DamageOverTimeDealt:
                case StatId.Perception:
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsDefensiveStatOrTarget(StatModifierDefinition mod)
        {
            var t = mod.ResolvedTarget;
            if (t == ModifierTarget.FinalDamageReduction || t == ModifierTarget.FlatDamageReduction ||
                t == ModifierTarget.ElementalResistance ||
                (t == ModifierTarget.AnyDamageReceived && mod.Amount < 0) ||
                (t == ModifierTarget.FamilyDamageReceived && mod.Amount < 0))
                return true;
            if (t == ModifierTarget.StatBundle)
                return mod.ResolvedBundle == StatBundleKind.DefenseRelated ||
                       mod.ResolvedBundle == StatBundleKind.HpRelated ||
                       mod.ResolvedBundle == StatBundleKind.BasicStats ||
                       mod.ResolvedBundle == StatBundleKind.AllStats;
            if (t != ModifierTarget.Stat) return false;
            switch (mod.ResolvedStat)
            {
                case StatId.Defense:
                case StatId.MaxHealth:
                case StatId.Resistance:
                case StatId.CritResistance:
                case StatId.CritDefense:
                case StatId.BlockChance:
                case StatId.BlockPower:
                case StatId.Evade:
                case StatId.Avoidance:
                case StatId.ReflectDamage:
                case StatId.ShieldEfficiency:
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsSustainStat(StatModifierDefinition mod)
        {
            if (mod.ResolvedTarget == ModifierTarget.StatBundle)
                return mod.ResolvedBundle == StatBundleKind.HpRelated;
            if (mod.ResolvedTarget != ModifierTarget.Stat) return false;
            switch (mod.ResolvedStat)
            {
                case StatId.MaxHealth:
                case StatId.Regeneration:
                case StatId.Recovery:
                case StatId.LifeSteal:
                case StatId.ShieldEfficiency:
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsControlStat(StatModifierDefinition mod) =>
            mod.ResolvedTarget == ModifierTarget.Stat &&
            (mod.ResolvedStat == StatId.Control || mod.ResolvedStat == StatId.Avoidance);

        public static string NormalizeId(string id) =>
            string.IsNullOrWhiteSpace(id) ? null : id.Trim().ToLowerInvariant();

        public static string NormalizeTrait(string traitId)
        {
            if (string.IsNullOrWhiteSpace(traitId)) return null;
            var t = traitId.Trim().ToLowerInvariant();
            if (t.StartsWith("trait.series-", StringComparison.Ordinal))
                return "trait." + t.Substring("trait.series-".Length);
            return t;
        }
    }

    /// <summary>
    /// Scores how well a 4th-slot Reserve fits a 3-active core, and how cohesive a full 4-fighter
    /// team is under a given playstyle archetype, based on actual Attributes, Passive Restrictions,
    /// Traits, Roster Requirements, DOT/Elemental chains, Combat Class, and Rarity.
    /// </summary>
    public static class TeamSynergyEvaluator
    {
        public static double ScoreReserveFit(
            IReadOnlyList<UnitCombatProfile> active3,
            UnitCombatProfile reserve,
            TeamPlaystyleArchetype archetype = TeamPlaystyleArchetype.Balanced)
        {
            if (active3 == null || active3.Count == 0 || reserve == null) return double.NegativeInfinity;

            var score = 0.0;

            // 1. Does the unit's passive even work from Slot 4 in the target battle mode?
            if (!reserve.PassiveActiveInMode)
                score -= 140.0;

            if (reserve.WorksFromReserve)
                score += 95.0;
            else if (reserve.HasActiveOnlyPassive)
                score -= 90.0; // Wasted active-only passive in slot 4!

            if (reserve.IsReserveOnly)
                score += 20.0;

            // 2. Evaluate each buff/debuff passive the reserve brings AGAINST these specific 3 active fighters
            var matchedAnyRestrictedBuff = false;
            var wastedRestrictedBuff = false;
            foreach (var buff in reserve.TeamBuffs)
            {
                if (buff.Presence == PassivePresence.LivingActive) continue;

                if (buff.Relation == PassiveRelation.Enemies)
                {
                    var w = ArchetypeBuffWeight(buff, archetype);
                    score += buff.Strength * 9.0 * w;
                    continue;
                }

                var isRestricted = !string.IsNullOrEmpty(buff.AttributeId) ||
                                   !string.IsNullOrEmpty(buff.TraitId) ||
                                   !string.IsNullOrEmpty(buff.SeriesId) ||
                                   !string.IsNullOrEmpty(buff.FamilyId);

                var matchedActives = 0;
                foreach (var act in active3)
                {
                    if (act.MatchesFilter(buff.AttributeId, buff.TraitId, buff.SeriesId, buff.FamilyId))
                        matchedActives++;
                }

                var archetypeMult = ArchetypeBuffWeight(buff, archetype);
                if (isRestricted)
                {
                    if (matchedActives == 0)
                    {
                        wastedRestrictedBuff = true;
                        score -= 115.0; // Never slap Blue-only Joe96 onto a 0-Blue team!
                    }
                    else
                    {
                        matchedAnyRestrictedBuff = true;
                        // Strong nonlinear bonus for matching 2/3 or 3/3 active fighters!
                        var coverageFactor = matchedActives == 3 ? 2.6 : (matchedActives == 2 ? 1.55 : 0.65);
                        score += buff.Strength * 14.0 * coverageFactor * archetypeMult;
                    }
                }
                else
                {
                    // Universal ally buff (e.g. Brian94 +40% Block, Ralf94 +40% Ult, Joe94 +15% Dmg, Kaeya Opening Gauge)
                    score += buff.Strength * 10.5 * archetypeMult;
                }
            }

            if (wastedRestrictedBuff && !matchedAnyRestrictedBuff)
                score -= 40.0;

            // 3. Does this reserve satisfy a RosterRequirement on any active fighter (e.g. Clark98 <-> Ralf98)?
            foreach (var act in active3)
            {
                foreach (var dep in act.RosterDependencies)
                {
                    if (reserve.MatchesFilter(dep.AttributeId, dep.TraitId, dep.SeriesId, dep.FamilyId))
                        score += 75.0;
                }
            }

            // 4. Archetype-specific reserve value (CC for OTK, Sustain/Defense for Stall, etc.)
            switch (archetype)
            {
                case TeamPlaystyleArchetype.OtkHighCc:
                    // 4th slot contributes directly to total team CC for going first!
                    score += reserve.CombatClassScore * 0.95 + reserve.RarityTier * 14.0;
                    if (reserve.HasOpeningGauge) score += 65.0;
                    if (reserve.HasPowerGaugeDrain) score += 35.0;
                    break;
                case TeamPlaystyleArchetype.StallSustain:
                    score += reserve.StallTankScore * 0.35 + reserve.SustainScore * 0.45 + reserve.RarityTier * 8.0;
                    if (reserve.HasEnemyWeakeningAura) score += 50.0;
                    if (reserve.HasTeamHealOrShield) score += 45.0;
                    break;
                default:
                    score += reserve.CombatClassScore * 0.35 + reserve.RarityTier * 12.0;
                    break;
            }

            return score;
        }

        public static double ScoreTeam(
            IReadOnlyList<UnitCombatProfile> team4,
            TeamPlaystyleArchetype archetype)
        {
            if (team4 == null || team4.Count != 4) return double.NegativeInfinity;
            var active3 = new[] { team4[0], team4[1], team4[2] };
            var reserve = team4[3];

            var score = ScoreReserveFit(active3, reserve, archetype);

            // 1. Active-to-Active passive buff coverage (On-Field & Roster-wide supports like Barbara, Terry96, Kaeya, Sophitia)
            for (var i = 0; i < 3; i++)
            {
                var source = active3[i];
                if (!source.PassiveActiveInMode) score -= 50.0;
                if (source.IsReserveOnly) score -= 75.0; // Pure 4th-slot sub shouldn't hog an active slot

                foreach (var buff in source.TeamBuffs)
                {
                    if (buff.Presence == PassivePresence.LivingReserve) continue;
                    if (buff.Relation == PassiveRelation.Enemies)
                    {
                        score += buff.Strength * 6.5 * ArchetypeBuffWeight(buff, archetype);
                        continue;
                    }

                    var isRestricted = !string.IsNullOrEmpty(buff.AttributeId) ||
                                       !string.IsNullOrEmpty(buff.TraitId) ||
                                       !string.IsNullOrEmpty(buff.SeriesId) ||
                                       !string.IsNullOrEmpty(buff.FamilyId);

                    var matched = 0;
                    for (var j = 0; j < 3; j++)
                    {
                        if (j == i && !buff.IncludeOwner) continue;
                        if (active3[j].MatchesFilter(buff.AttributeId, buff.TraitId, buff.SeriesId, buff.FamilyId))
                            matched++;
                    }

                    var w = ArchetypeBuffWeight(buff, archetype);
                    if (isRestricted)
                        score += matched > 0 ? buff.Strength * 8.0 * matched * w : -35.0;
                    else
                        score += buff.Strength * 7.5 * w;
                }

                // Roster dependencies satisfied by the full 4-fighter roster
                foreach (var dep in source.RosterDependencies)
                {
                    var count = 0;
                    for (var j = 0; j < 4; j++)
                    {
                        if (j == i && !dep.IncludeOwner) continue;
                        if (team4[j].MatchesFilter(dep.AttributeId, dep.TraitId, dep.SeriesId, dep.FamilyId))
                            count++;
                    }
                    score += count >= dep.Threshold ? 90.0 : -65.0;
                }
            }

            // 2. DOT / Status / Elemental Reaction chain synergy across the 3 active fighters
            var activeApplied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var activeElements = new HashSet<ElementId>();
            foreach (var a in active3)
            {
                foreach (var t in a.AppliedTags) activeApplied.Add(t);
                foreach (var e in a.Elements) activeElements.Add(e);
            }
            var reactionBonus = 0.0;
            foreach (var a in active3)
            {
                foreach (var exp in a.ExploitedTags)
                {
                    if (exp == "elemental.reaction" && activeElements.Count >= 2)
                        reactionBonus += 45.0;
                    else if (activeApplied.Contains(exp))
                        reactionBonus += 50.0;
                }
            }
            // Hydro + Cryo Freeze / Pyro + Hydro / Electro + Pyro / etc.
            if (activeElements.Contains(ElementId.Hydro) && activeElements.Contains(ElementId.Cryo))
                reactionBonus += 40.0;
            if (activeElements.Count >= 2 && activeElements.Contains(ElementId.Anemo))
                reactionBonus += 30.0;
            score += reactionBonus * (archetype == TeamPlaystyleArchetype.DotReaction ? 1.8 : 0.7);

            // 3. Archetype-specific composition balance
            var avgOff = (active3[0].OffenseScore + active3[1].OffenseScore + active3[2].OffenseScore) / 3.0;
            var maxOff = Math.Max(active3[0].OffenseScore, Math.Max(active3[1].OffenseScore, active3[2].OffenseScore));
            var avgTank = (active3[0].StallTankScore + active3[1].StallTankScore + active3[2].StallTankScore) / 3.0;
            var avgSus = (active3[0].SustainScore + active3[1].SustainScore + active3[2].SustainScore) / 3.0;
            var maxSus = Math.Max(active3[0].SustainScore, Math.Max(active3[1].SustainScore, active3[2].SustainScore));
            var avgCtrl = (active3[0].ControlGaugeScore + active3[1].ControlGaugeScore + active3[2].ControlGaugeScore) / 3.0;
            var totalCc = team4.Sum(u => u.CombatClassScore);
            var totalRarity = team4.Sum(u => u.RarityTier);

            switch (archetype)
            {
                case TeamPlaystyleArchetype.OtkHighCc:
                    // Prioritize high team CC (go first) + lethal offensive firepower + opening gauge/PG control
                    score += totalCc * 1.15 + avgOff * 1.45 + maxOff * 0.75 + avgCtrl * 0.45 + totalRarity * 14.0;
                    if (team4.Any(u => u.HasOpeningGauge)) score += 45.0;
                    break;

                case TeamPlaystyleArchetype.StallSustain:
                    // Prioritize durability + sustain/healing/shield + control/enemy-weakening + at least 1 real finisher carry!
                    score += avgTank * 1.55 + avgSus * 1.25 + maxSus * 0.85 + avgCtrl * 0.85 + maxOff * 0.75 + totalRarity * 10.0;
                    if (team4.Any(u => u.HasTeamHealOrShield)) score += 55.0;
                    if (team4.Any(u => u.HasEnemyWeakeningAura)) score += 50.0;
                    break;

                case TeamPlaystyleArchetype.AttributeSynergy:
                    score += avgOff * 1.0 + avgTank * 0.7 + avgCtrl * 0.5 + totalCc * 0.5 + totalRarity * 12.0;
                    break;

                case TeamPlaystyleArchetype.TraitPairSynergy:
                    score += avgOff * 1.0 + avgTank * 0.7 + avgSus * 0.5 + totalCc * 0.5 + totalRarity * 12.0;
                    break;

                case TeamPlaystyleArchetype.DotReaction:
                    score += avgOff * 1.1 + avgCtrl * 0.6 + avgSus * 0.4 + totalCc * 0.45 + totalRarity * 11.0;
                    break;

                default:
                    score += avgOff * 1.0 + avgTank * 0.65 + avgSus * 0.45 + avgCtrl * 0.5 + totalCc * 0.65 + totalRarity * 14.0;
                    break;
            }

            return score;
        }

        private static double ArchetypeBuffWeight(PassiveBuffSpec buff, TeamPlaystyleArchetype archetype)
        {
            switch (archetype)
            {
                case TeamPlaystyleArchetype.OtkHighCc:
                    if (buff.IsOffensive) return 1.75;
                    if (buff.IsControlOrGauge) return 1.25;
                    if (buff.IsDefensive || buff.IsSustain) return 0.55;
                    return 0.85;

                case TeamPlaystyleArchetype.StallSustain:
                    if (buff.IsDefensive || buff.IsSustain) return 1.80;
                    if (buff.IsControlOrGauge) return 1.30;
                    if (buff.IsOffensive) return 0.75;
                    return 0.90;

                default:
                    return 1.15;
            }
        }
    }
}
