using System;

namespace FightingAllstar.Core.Content
{
    /// <summary>Database-owned DOT coefficients shared by authored content, live statuses and old snapshots.</summary>
    public static class StandardDotRules
    {
        public const int ShockBp = 4500, PoisonBp = 4500, BleedBp = 7000, EvilFlameBp = 4500;

        public static string Name(DotType type) => type == DotType.FrostBite ? "Frost Bite" : type.ToString();

        // Older saved versions of this command predate the explicit DOT type field.
        public static DotType TypeFor(DamageEffectRecipe damage, string effectId) =>
            damage.Family != DamageFamily.DamageOverTime ? DotType.None :
            damage.DotType != DotType.None ? damage.DotType :
            effectId == HeihachiPassive.TriggerId + ".dot-damage" ? DotType.Shock : DotType.None;

        public static DotType TypeFor(string id) => id switch
        {
            "status.debuff.bleed" or CombatTags.Bleed => DotType.Bleed,
            "status.debuff.shock" or CombatTags.Shock => DotType.Shock,
            "status.debuff.poison" or CombatTags.Poison => DotType.Poison,
            "status.debuff.frost-bite" or "status.frost-bite" => DotType.FrostBite,
            "status.debuff.corrosion" or "status.corrosion" => DotType.Corrosion,
            _ => DotType.None
        };

        public static DotType TypeFor(StatusRecipeDefinition recipe)
        {
            if (recipe?.PeriodicDamage == null || recipe.PeriodicDamage.Family != DamageFamily.DamageOverTime)
                return DotType.None;
            if (recipe.PeriodicDamage.DotType != DotType.None) return recipe.PeriodicDamage.DotType;
            var type = TypeFor(recipe.Id);
            if (type != DotType.None) return type;
            if (recipe.Tags != null) foreach (var tag in recipe.Tags)
            {
                type = TypeFor(tag);
                if (type != DotType.None) return type;
            }
            return DotType.None;
        }

        public static int CoefficientFor(string recipeId)
        {
            switch (recipeId)
            {
                case "status.debuff.shock": case CombatTags.Shock: return ShockBp;
                case "status.debuff.poison": case CombatTags.Poison: return PoisonBp;
                case "status.debuff.bleed": case CombatTags.Bleed: return BleedBp;
                case "status.debuff.evil-flame": case CombatTags.EvilFlame: return EvilFlameBp;
                default: return 0;
            }
        }

        public static int CoefficientFor(StatusRecipeDefinition recipe)
        {
            if (recipe == null || recipe.StructuralEntityMarker) return 0;
            var coefficient = CoefficientFor(recipe.Id);
            if (coefficient != 0) return coefficient;
            if (recipe.Tags != null) foreach (var tag in recipe.Tags)
            {
                coefficient = CoefficientFor(tag);
                if (coefficient != 0) return coefficient;
            }
            return 0;
        }

        public static void Normalize(StatusRecipeDefinition recipe)
        {
            var coefficient = CoefficientFor(recipe);
            if (coefficient == 0) return;
            recipe.Behavior |= StatusBehavior.DamageOverTime;
            recipe.PeriodicDamage = recipe.PeriodicDamage ?? new PeriodicDamageDefinition();
            recipe.PeriodicDamage.Family = DamageFamily.DamageOverTime;
            recipe.PeriodicDamage.Scaling = StatusSnapshotScaling.TriggeringHealthDamage;
            var isCanonical = CoefficientFor(recipe.Id) != 0;
            if (isCanonical || recipe.PeriodicDamage.CoefficientBp <= 0)
                recipe.PeriodicDamage.CoefficientBp = coefficient;
            if (recipe.PeriodicDamage.Timing == StatusTickTiming.None)
                recipe.PeriodicDamage.Timing = StatusTickTiming.TargetTurnEnd;
        }
    }
}
