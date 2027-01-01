using System;
using System.Collections.Generic;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Presentation.Combat
{
    public enum ActorVisualEffectKind
    {
        Automatic, None, AttackIncrease, AttackDecrease, DefenseIncrease, DefenseDecrease,
        HealthIncrease, HealthDecrease, Stun, Paralyze, Bleed, Poison, Shock, Ignite,
        CardDisable, ExtortBuff, ExtortDebuff, Explosion, Rejuvenation, ExplosionDetonation,
        Freeze, FrostBite, GlacialWaltz, GuhuaSword, Raincutter,
        BasicStatIncrease, BasicStatDecrease, DamageModifyIncrease, DamageModifyDecrease,
        DebuffImmunity, Evade, ResistanceUp, AdditionalDamageImmunity, EvilFlame, ReviveWings
    }

    /// <summary>Presentation-only mapping. Uses recipe semantics, including bundles and potency.</summary>
    public static class ActorVisualEffectRules
    {
        public static bool HasTekkenRageArt(FighterState fighter)
        {
            if (fighter == null || !fighter.IsAlive || fighter.Health <= 0 || fighter.IsReserve) return false;
            if (fighter.Statuses?.Instances != null)
                foreach (var status in fighter.Statuses.Instances)
                {
                    var id = status?.RecipeId ?? status?.Recipe?.Id;
                    if (id?.EndsWith(".status.passive-rage-art", StringComparison.Ordinal) == true) return true;
                }

            // Studio assigns opaque IDs to several Tekken passives. Match the actual live
            // contribution to its authored self aura, without running a second HP check.
            var definition = fighter.Definition;
            if (fighter.PassiveContributions == null || definition == null ||
                (definition.SeriesId != "series.tekken7" && definition.TraitIds?.Contains("trait.tekken") != true)) return false;
            foreach (var contribution in fighter.PassiveContributions)
            {
                if (contribution?.OwnerId != fighter.Id || string.IsNullOrEmpty(contribution.RuleId)) continue;
                if (contribution.RuleId.EndsWith(".rage-art", StringComparison.Ordinal)) return true;
                var mod = contribution.Modifier;
                if (mod == null || mod.Target != ModifierTarget.Stat || mod.Stat != StatId.Attack ||
                    mod.Operation != ModifierOperation.PercentOfBase || definition.Passive?.Auras == null) continue;
                foreach (var aura in definition.Passive.Auras)
                {
                    if (aura?.Targets?.Relation != PassiveRelation.Self || string.IsNullOrEmpty(aura.Id) ||
                        !(contribution.RuleId == aura.Id || contribution.RuleId.EndsWith(":" + aura.Id, StringComparison.Ordinal))) continue;
                    if (aura.Conditions?.Exists(c => c != null && !c.Negate &&
                        c.Kind == EffectConditionKind.TargetHealthAtMost && c.Threshold == 3999) == true) return true;
                }
            }
            return false;
        }

        public static bool IsPersistentDebuff(ActorVisualEffectKind kind) =>
            IsPersistentStatus(kind) && kind != ActorVisualEffectKind.ExtortBuff && kind != ActorVisualEffectKind.Rejuvenation &&
            kind != ActorVisualEffectKind.GlacialWaltz && !IsHydroStatus(kind) &&
            kind != ActorVisualEffectKind.DebuffImmunity &&
            kind != ActorVisualEffectKind.AdditionalDamageImmunity &&
            kind != ActorVisualEffectKind.Evade;

        public static bool IsPersistentStatus(ActorVisualEffectKind kind) =>
            ((kind >= ActorVisualEffectKind.Paralyze && kind <= ActorVisualEffectKind.Rejuvenation) &&
             kind != ActorVisualEffectKind.CardDisable) ||
            IsCryoStatus(kind) || IsHydroStatus(kind) || IsPersistentModelStatusVfx(kind);

        public static bool IsPersistentModelStatusVfx(ActorVisualEffectKind kind) =>
            kind == ActorVisualEffectKind.DebuffImmunity ||
            kind == ActorVisualEffectKind.AdditionalDamageImmunity ||
            kind == ActorVisualEffectKind.Evade ||
            kind == ActorVisualEffectKind.Ignite ||
            kind == ActorVisualEffectKind.EvilFlame;

        public static bool IsTriggeredModelStatusVfx(ActorVisualEffectKind kind) =>
            kind == ActorVisualEffectKind.ResistanceUp ||
            kind == ActorVisualEffectKind.CardDisable ||
            kind == ActorVisualEffectKind.ReviveWings;

        public static ActorVisualEffectKind ResolveReviveEffect(string vfxKey)
        {
            if (string.IsNullOrWhiteSpace(vfxKey) ||
                string.Equals(vfxKey, ReviveEffectRecipe.DefaultGoldenWingsVfxKey, StringComparison.OrdinalIgnoreCase))
                return ActorVisualEffectKind.ReviveWings;
            return ActorVisualEffectKind.ReviveWings;
        }

        public static bool IsModelStatusVfx(ActorVisualEffectKind kind) =>
            IsPersistentModelStatusVfx(kind) || IsTriggeredModelStatusVfx(kind);

        public static bool IsCryoStatus(ActorVisualEffectKind kind) =>
            kind == ActorVisualEffectKind.Freeze || kind == ActorVisualEffectKind.FrostBite || kind == ActorVisualEffectKind.GlacialWaltz;

        public static bool IsHydroStatus(ActorVisualEffectKind kind) =>
            kind == ActorVisualEffectKind.GuhuaSword || kind == ActorVisualEffectKind.Raincutter;

        public static ActorVisualEffectKind PersistentDebuff(StatusRecipeDefinition recipe)
        {
            var kind = PersistentStatus(recipe);
            return IsPersistentDebuff(kind) ? kind : ActorVisualEffectKind.None;
        }

        public static ActorVisualEffectKind PersistentStatus(StatusRecipeDefinition recipe)
        {
            if (recipe == null) return ActorVisualEffectKind.None;
            var authored = StatusVisualData.Get(recipe.Id, recipe.Polarity);
            if (authored != null && authored.ActorVisualEffect != ActorVisualEffectKind.Automatic &&
                (authored.Polarity == recipe.Polarity || string.Equals(authored.Id, recipe.Id, StringComparison.OrdinalIgnoreCase)))
                return IsPersistentStatus(authored.ActorVisualEffect) ? authored.ActorVisualEffect : ActorVisualEffectKind.None;
            var isImmunity = IsImmunityStatus(recipe);
            if (IsAdditionalDamageImmunityStatus(recipe))
                return ActorVisualEffectKind.AdditionalDamageImmunity;
            if (recipe.DebuffImmunity || Matches(recipe, "status.buff.debuffimmunity", "debuffimmunity") ||
                Matches(recipe, "debuff.immunity", "immunity") || isImmunity)
                return ActorVisualEffectKind.DebuffImmunity;
            if (recipe.EvadeAttacks || Matches(recipe, "status.buff.evade", "evade") || Matches(recipe, "status.stance.evade", "stance.evade"))
                return ActorVisualEffectKind.Evade;
            if (!isImmunity)
            {
                if (Matches(recipe, CombatTags.Paralyze, "paralyze")) return ActorVisualEffectKind.Paralyze;
                if (Matches(recipe, "status.freeze", "freeze")) return ActorVisualEffectKind.Freeze;
                if (Matches(recipe, "status.frost-bite", "frost-bite")) return ActorVisualEffectKind.FrostBite;
            }
            if (Matches(recipe, "status.glacial-waltz", "glacial-waltz")) return ActorVisualEffectKind.GlacialWaltz;
            if (Matches(recipe, "status.rain-cutter", "rain-cutter") || Matches(recipe, "status.raincutter", "raincutter"))
                return ActorVisualEffectKind.Raincutter;
            if (Matches(recipe, "status.guhua-sword", "guhua-sword") || Matches(recipe, "status.xingqiu.guhua-sword", "guhua-sword"))
                return ActorVisualEffectKind.GuhuaSword;
            if (!isImmunity)
            {
                if (Matches(recipe, CombatTags.Bleed, "bleed")) return ActorVisualEffectKind.Bleed;
                // Preserve the historical 'posion' alias used by the authored Poison visual.
                if (Matches(recipe, CombatTags.Poison, "poison") || Matches(recipe, "status.posion", "posion")) return ActorVisualEffectKind.Poison;
                if (Matches(recipe, CombatTags.Shock, "shock")) return ActorVisualEffectKind.Shock;
                if (Matches(recipe, CombatTags.EvilFlame, "evil-flame")) return ActorVisualEffectKind.EvilFlame;
                if (Matches(recipe, CombatTags.Ignite, "ignite") || Matches(recipe, "status.reaction.burning", "burning")) return ActorVisualEffectKind.Ignite;
            }
            if (Matches(recipe, "status.extort", "extort"))
                return recipe.Polarity == StatusPolarity.Buff ? ActorVisualEffectKind.ExtortBuff : ActorVisualEffectKind.ExtortDebuff;
            if (!isImmunity && Matches(recipe, "status.explosion", "explosion")) return ActorVisualEffectKind.Explosion;
            if (Matches(recipe, "status.rejuvenation", "rejuvenation")) return ActorVisualEffectKind.Rejuvenation;
            return ActorVisualEffectKind.None;
        }

        private static bool IsAdditionalDamageImmunityStatus(StatusRecipeDefinition recipe) =>
            recipe != null &&
            (recipe.AdditionalDamageImmunity ||
             recipe.DamageImmunity ||
             Matches(recipe, "status.buff.additional-damage-immunity", "additional-damage-immunity") ||
             Matches(recipe, "status.buff.additionaldamageimmunity", "additionaldamageimmunity") ||
             Matches(recipe, "status.buff.damage-immunity", "damage-immunity") ||
             Matches(recipe, "status.buff.damageimmunity", "damageimmunity") ||
             recipe.Id?.IndexOf("additional-damage-immunity", StringComparison.OrdinalIgnoreCase) >= 0 ||
             recipe.Id?.IndexOf("additionaldamageimmunity", StringComparison.OrdinalIgnoreCase) >= 0 ||
             recipe.Id?.IndexOf("damage-immunity", StringComparison.OrdinalIgnoreCase) >= 0);

        private static bool IsCardDisableStatus(StatusRecipeDefinition recipe) =>
            recipe != null && !IsImmunityStatus(recipe) && !IsStun(recipe) &&
            ((recipe.Behavior & StatusBehavior.Disable) != 0 || recipe.DisableMask != CardCategoryMask.None);

        private static bool IsResistanceUpStatus(StatusRecipeDefinition recipe) =>
            recipe != null && recipe.Polarity != StatusPolarity.Debuff &&
            (Matches(recipe, "status.increase.resistance", "increase.resistance") || HasPositiveResistanceModifier(recipe));

        private static bool HasPositiveResistanceModifier(StatusRecipeDefinition recipe)
        {
            if (recipe?.Modifiers == null) return false;
            var hasRes = false;
            foreach (var mod in recipe.Modifiers)
            {
                if (mod == null) continue;
                var target = mod.SerializedTarget >= 0 ? (ModifierTarget)mod.SerializedTarget : mod.Target;
                if (target == ModifierTarget.StatBundle) return false;
                if (target != ModifierTarget.Stat) continue;
                var stat = mod.SerializedStat >= 0 ? (StatId)mod.SerializedStat : mod.Stat;
                if (stat == StatId.Resistance && mod.Amount > 0) hasRes = true;
            }
            return hasRes;
        }

        private static bool IsImmunityStatus(StatusRecipeDefinition recipe) =>
            recipe != null &&
            (recipe.DebuffImmunity ||
             recipe.AdditionalDamageImmunity ||
             recipe.DamageImmunity ||
             recipe.CardDisableImmunityMask != CardCategoryMask.None ||
             recipe.ImmuneStatusTags?.Count > 0 ||
             recipe.ImmuneReactions?.Count > 0 ||
             recipe.Id?.IndexOf(".immune.", StringComparison.OrdinalIgnoreCase) >= 0 ||
             recipe.Id?.StartsWith("immune.", StringComparison.OrdinalIgnoreCase) == true);

        private static bool Matches(StatusRecipeDefinition recipe, string tag, string token) =>
            recipe.Tags?.Contains(tag) == true || string.Equals(recipe.Id, token, StringComparison.OrdinalIgnoreCase) ||
            recipe.Id?.EndsWith("." + token, StringComparison.OrdinalIgnoreCase) == true;

        public static List<ActorVisualEffectKind> PersistentDebuffs(FighterState fighter)
        { var result = PersistentStatuses(fighter); result.RemoveAll(kind => !IsPersistentDebuff(kind)); return result; }

        public static List<ActorVisualEffectKind> PersistentStatuses(FighterState fighter)
        {
            var result = new List<ActorVisualEffectKind>();
            if (fighter?.Statuses?.Instances == null || !fighter.IsAlive || fighter.IsReserve) return result;
            foreach (var status in fighter.Statuses.Instances)
            {
                var kind = PersistentStatus(status?.Recipe);
                if (IsPersistentStatus(kind) && !result.Contains(kind)) result.Add(kind);
            }
            if (fighter.ElementStatuses?.ReactionStatuses != null)
            {
                foreach (var reaction in fighter.ElementStatuses.ReactionStatuses)
                {
                    if (reaction != null && reaction.RemainingDuration > 0 &&
                        reaction.Reaction == ElementalReactionId.Burning &&
                        !result.Contains(ActorVisualEffectKind.Ignite))
                        result.Add(ActorVisualEffectKind.Ignite);
                }
            }
            return result;
        }

        public static bool IsExplosionDamage(BattleEvent item)
        {
            if (item == null || item.Kind != BattleEventKind.DamageApplied || string.IsNullOrEmpty(item.StatusRecipeId)) return false;
            var recipe = item.StatusesAfter?.Find(s => s != null &&
                ((!string.IsNullOrEmpty(item.StatusInstanceId) && s.InstanceId == item.StatusInstanceId) || s.RecipeId == item.StatusRecipeId))?.Recipe;
            if (recipe == null) recipe = new StatusRecipeDefinition { Id = item.StatusRecipeId, Polarity = StatusPolarity.Debuff };
            return PersistentStatus(recipe) == ActorVisualEffectKind.Explosion;
        }

        public static bool IsHydroFollowUpDamage(BattleEvent item, out bool isGuhuaConsume)
        {
            isGuhuaConsume = false;
            if (item == null || item.Kind != BattleEventKind.DamageApplied ||
                string.IsNullOrEmpty(item.SourceId) || string.IsNullOrEmpty(item.TargetId)) return false;
            if (!string.IsNullOrEmpty(item.EffectId))
            {
                if (item.EffectId.IndexOf("raincutter", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                if (item.EffectId.IndexOf("guhua", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    isGuhuaConsume = true;
                    return true;
                }
            }
            return false;
        }

        public static bool IsUnableToAct(FighterState fighter) => IsStunned(fighter) || StatusSystem.IsFrozen(fighter) ||
            PersistentDebuffs(fighter).Contains(ActorVisualEffectKind.Paralyze);

        public static bool IsStun(StatusRecipeDefinition recipe)
        {
            if (recipe == null || IsImmunityStatus(recipe)) return false;
            var authored = StatusVisualData.Get(recipe.Id, recipe.Polarity);
            if (authored != null && authored.ActorVisualEffect != ActorVisualEffectKind.Automatic)
                return authored.ActorVisualEffect == ActorVisualEffectKind.Stun;
            return recipe.Tags?.Contains(CombatTags.Stun) == true ||
                string.Equals(recipe.Id, "stun", StringComparison.OrdinalIgnoreCase) ||
                recipe.Id?.EndsWith(".stun", StringComparison.OrdinalIgnoreCase) == true;
        }

        public static bool IsStunned(FighterState fighter)
        {
            if (fighter?.Statuses?.Instances == null || !fighter.IsAlive || fighter.IsReserve) return false;
            foreach (var status in fighter.Statuses.Instances)
                if (IsStun(status?.Recipe)) return true;
            return false;
        }

        public static bool IsStatBurst(ActorVisualEffectKind kind) =>
            (kind >= ActorVisualEffectKind.AttackIncrease && kind <= ActorVisualEffectKind.HealthDecrease) ||
            (kind >= ActorVisualEffectKind.BasicStatIncrease && kind <= ActorVisualEffectKind.DamageModifyDecrease);

        public static bool IsStatIncrease(ActorVisualEffectKind kind) =>
            kind == ActorVisualEffectKind.AttackIncrease ||
            kind == ActorVisualEffectKind.DefenseIncrease ||
            kind == ActorVisualEffectKind.HealthIncrease ||
            kind == ActorVisualEffectKind.BasicStatIncrease ||
            kind == ActorVisualEffectKind.DamageModifyIncrease;

        public static List<ActorVisualEffectKind> GrantedEffects(StatusInstance granted,
            IReadOnlyList<StatusInstance> statusesAfter = null)
        {
            var result = new List<ActorVisualEffectKind>();
            if (granted?.Recipe == null) return result;
            var authored = StatusVisualData.Get(granted.RecipeId, granted.Recipe.Polarity);
            if (authored != null && authored.ActorVisualEffect != ActorVisualEffectKind.Automatic)
            {
                var kind = authored.ActorVisualEffect;
                if (IsStatBurst(kind) || IsTriggeredModelStatusVfx(kind)) result.Add(kind);
                return result;
            }
            if (IsCardDisableStatus(granted.Recipe))
                result.Add(ActorVisualEffectKind.CardDisable);
            var isResistanceUp = IsResistanceUpStatus(granted.Recipe);
            if (isResistanceUp)
                result.Add(ActorVisualEffectKind.ResistanceUp);
            var persistent = PersistentStatus(granted.Recipe);
            if (persistent == ActorVisualEffectKind.ExtortBuff || persistent == ActorVisualEffectKind.ExtortDebuff) return result;

            // Isolate this grant (and its stance children) on a neutral baseline probe so Core resolves
            // bundles, multipliers, signed potency, and stacking cleanly without duplicating formula math.
            const int BaseStat = 10000;
            var probe = new FighterState
            {
                Definition = new CharacterDefinition
                {
                    BaseStats = new StatBlock
                    {
                        Attack = BaseStat,
                        Defense = BaseStat,
                        MaxHealth = BaseStat,
                        PierceBp = BaseStat,
                        ResistanceBp = BaseStat,
                        RegenerationBp = BaseStat,
                        CritChanceBp = BaseStat,
                        CritDamageBp = BaseStat,
                        CritResistanceBp = BaseStat,
                        CritDefenseBp = BaseStat,
                        RecoveryBp = BaseStat,
                        BlockChanceBp = BaseStat,
                        BlockPowerBp = BaseStat,
                        LifeStealBp = BaseStat,
                        DamageDealtBp = 0,
                        AdditionalDamageDealtBp = 0,
                        DamageOverTimeDealtBp = 0
                    }
                },
                Statuses = new StatusContainer()
            };
            probe.Statuses.Instances.Add(granted);
            if (statusesAfter != null)
                foreach (var child in statusesAfter)
                    if (child != null && !string.IsNullOrEmpty(child.ParentInstanceId) &&
                        child.ParentInstanceId == granted.InstanceId) probe.Statuses.Instances.Add(child);

            var effective = StatusSystem.GetEffectiveStats(probe);

            // Detect Basic-Stat bundle (BasicStats / AllStats) or simultaneous ATK + DEF + HP shift.
            var hasBasicBundle = HasBundleModifier(probe.Statuses.Instances, StatBundleKind.BasicStats, StatBundleKind.AllStats);
            var atkBaseDir = Direction(effective.Attack, BaseStat);
            var defBaseDir = Direction(effective.Defense, BaseStat);
            var hpBaseDir = Direction(effective.MaxHealth, BaseStat);

            var basicDir = 0;
            if (atkBaseDir != 0 && atkBaseDir == defBaseDir && defBaseDir == hpBaseDir)
                basicDir = atkBaseDir;
            else if (hasBasicBundle)
                basicDir = atkBaseDir != 0 ? atkBaseDir : defBaseDir != 0 ? defBaseDir : hpBaseDir;

            if (basicDir != 0)
            {
                result.Add(basicDir > 0 ? ActorVisualEffectKind.BasicStatIncrease : ActorVisualEffectKind.BasicStatDecrease);
            }
            else
            {
                // Attack-Related: ATK, Pierce, Crit Chance, Crit Damage
                var atkDir = CombineDirections(
                    atkBaseDir,
                    Direction(effective.PierceBp, BaseStat),
                    Direction(effective.CritChanceBp, BaseStat),
                    Direction(effective.CritDamageBp, BaseStat));
                if (atkDir != 0)
                    result.Add(atkDir > 0 ? ActorVisualEffectKind.AttackIncrease : ActorVisualEffectKind.AttackDecrease);

                // Defense-Related: DEF, Crit Resistance, Crit Defense, Block Chance, Block Power
                // (Pure Resistance UP already triggers its own dedicated spotlight burst VFX above!)
                var defDir = CombineDirections(
                    defBaseDir,
                    isResistanceUp ? 0 : Direction(effective.ResistanceBp, BaseStat),
                    Direction(effective.CritResistanceBp, BaseStat),
                    Direction(effective.CritDefenseBp, BaseStat),
                    Direction(effective.BlockChanceBp, BaseStat),
                    Direction(effective.BlockPowerBp, BaseStat));
                if (defDir != 0)
                    result.Add(defDir > 0 ? ActorVisualEffectKind.DefenseIncrease : ActorVisualEffectKind.DefenseDecrease);

                // HP-Related: Max HP, Regeneration, Recovery, Lifesteal
                var hpDir = CombineDirections(
                    hpBaseDir,
                    Direction(effective.RegenerationBp, BaseStat),
                    Direction(effective.RecoveryBp, BaseStat),
                    Direction(effective.LifeStealBp, BaseStat));
                if (hpDir != 0)
                    result.Add(hpDir > 0 ? ActorVisualEffectKind.HealthIncrease : ActorVisualEffectKind.HealthDecrease);
            }

            // Damage Dealt / Reduce Damage Taken
            var dmgDir = EvaluateDamageModifyDirection(probe, effective, BaseStat);
            if (dmgDir != 0)
                result.Add(dmgDir > 0 ? ActorVisualEffectKind.DamageModifyIncrease : ActorVisualEffectKind.DamageModifyDecrease);

            return result;
        }

        private static bool HasBundleModifier(List<StatusInstance> instances, StatBundleKind first, StatBundleKind second)
        {
            if (instances == null) return false;
            foreach (var status in instances)
            {
                var mods = status?.Recipe?.Modifiers;
                if (mods == null) continue;
                foreach (var mod in mods)
                {
                    if (mod == null || mod.Target != ModifierTarget.StatBundle) continue;
                    var bundle = mod.SerializedBundle > 0 ? (StatBundleKind)mod.SerializedBundle : mod.Bundle;
                    if (bundle == first || bundle == second) return true;
                }
            }
            return false;
        }

        private static int EvaluateDamageModifyDirection(FighterState probe, StatBlock effective, int baseStat)
        {
            var dir = CombineDirections(
                Direction(effective.DamageDealtBp, 0),
                Direction(effective.AdditionalDamageDealtBp, 0),
                Direction(effective.DamageOverTimeDealtBp, 0));
            if (dir != 0) return dir;

            var neutral = new FighterState
            {
                Definition = new CharacterDefinition { BaseStats = new StatBlock { Attack = baseStat, Defense = baseStat, MaxHealth = baseStat } },
                Statuses = new StatusContainer()
            };
            var outPolicy = StatusSystem.BuildDamagePolicy(probe, neutral, DamageFamily.Normal);
            var inPolicy = StatusSystem.BuildDamagePolicy(neutral, probe, DamageFamily.Normal);

            var outNet = (long)outPolicy.OutgoingIncreaseBp - outPolicy.OutgoingDecreaseBp +
                         outPolicy.FinalDealtIncreaseBp - outPolicy.FinalDealtDecreaseBp;
            var inBenefit = (long)inPolicy.IncomingDecreaseBp - inPolicy.IncomingIncreaseBp +
                            inPolicy.FinalTakenDecreaseBp - inPolicy.FinalTakenIncreaseBp +
                            inPolicy.FinalReductionBp;
            if (outNet != 0) return outNet > 0 ? 1 : -1;
            if (inBenefit != 0) return inBenefit > 0 ? 1 : -1;

            // Also cover specialized damage-dealt / damage-taken modifier targets (Ultimate, Elemental, Single-Target, etc.)
            var mods = probe.Statuses?.Instances;
            if (mods == null) return 0;
            foreach (var status in mods)
            {
                if (status?.Recipe?.Modifiers == null) continue;
                foreach (var mod in status.Recipe.Modifiers)
                {
                    if (mod == null) continue;
                    var amt = mod.ScaleByStatusPotency ? status.PotencyBp : mod.Amount;
                    if (amt == 0) continue;
                    switch (mod.Target)
                    {
                        case ModifierTarget.DamageDealt:
                        case ModifierTarget.FinalDamageDealt:
                        case ModifierTarget.UltimateDamageDealt:
                        case ModifierTarget.AttributeAdvantageDamageDealt:
                        case ModifierTarget.ElementalDamageDealt:
                        case ModifierTarget.EntityDamageDealt:
                        case ModifierTarget.SingleTargetDamageDealt:
                        case ModifierTarget.DotTypeDamageDealt:
                        case ModifierTarget.ElementalReactionDamageDealt:
                        case ModifierTarget.FinalDamageReduction:
                        case ModifierTarget.NormalDamageReduction:
                            return amt > 0 ? 1 : -1;
                        case ModifierTarget.DamageTaken:
                        case ModifierTarget.FinalDamageTaken:
                            return amt < 0 ? 1 : -1;
                    }
                }
            }
            return 0;
        }

        private static int Direction(int value, int baseline) => value == baseline ? 0 : value > baseline ? 1 : -1;

        private static int CombineDirections(params int[] dirs)
        {
            var positive = false;
            var negative = false;
            for (var i = 0; i < dirs.Length; i++)
            {
                if (dirs[i] > 0) positive = true;
                else if (dirs[i] < 0) negative = true;
            }
            if (positive) return 1;
            if (negative) return -1;
            return 0;
        }
    }
}
