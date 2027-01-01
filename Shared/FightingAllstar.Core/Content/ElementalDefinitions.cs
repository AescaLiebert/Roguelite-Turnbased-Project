using System;
using System.Collections.Generic;

namespace FightingAllstar.Core.Content
{
    public enum ElementId { None, Pyro, Hydro, Electro, Cryo, Dendro, Anemo, Geo }
    public enum ElementalReactionId { None, Melt, Vaporize, ReverseMelt, ReverseVaporize, Overload, Swirl, Crystallize, Superconduct, ElectroCharged, Freeze, Burning, Shatter }
    public enum ElementalDamageOrigin { Unspecified, Card, Reaction, DamageOverTime, Reflection, TriggeredAttack, Summon, Spread, SystemPunishment }

    [Serializable]
    public sealed class ElementalModifierDefinition
    {
        public ElementId Element;
        public int DamageDealtBp;
        public int ResistanceBp;
        public ElementalModifierDefinition Clone() => (ElementalModifierDefinition)MemberwiseClone();
    }

    /// <summary>Legacy serialized contact metadata. Only Element is used as a fallback; new content uses DamageElement.</summary>
    [Serializable]
    public sealed class ElementalApplicationDefinition
    {
        public ElementId Element;
        public int HitIndex = 1;
        public string StatusEffectId;
        // Conditions only the status delivery; a direct elemental hit remains a trigger when its rider fails.
        public bool RequiresCritical;
        public bool IsConfigured => Element != ElementId.None || !string.IsNullOrWhiteSpace(StatusEffectId) || RequiresCritical;
        public ElementalApplicationDefinition Clone() => (ElementalApplicationDefinition)MemberwiseClone();
        public static void Upgrade(EffectDefinition effect)
        {
            var legacy = effect?.ElementalApplication;
            if (legacy == null) return;
            if (effect.DamageElement == ElementId.None) effect.DamageElement = legacy.Element;
            var rider = effect.Sequence?.Find(step => step?.Effect?.Id == legacy.StatusEffectId)?.Effect;
            if (legacy.RequiresCritical && rider != null && !rider.Conditions.Exists(c => c?.Kind == EffectConditionKind.WasCritical))
                rider.Conditions.Add(new EffectConditionDefinition { Kind = EffectConditionKind.WasCritical });
            effect.ElementalApplication = null;
        }
    }

    [Serializable]
    public sealed class ElementalReactionDefinition
    {
        public ElementalReactionId Id;
        public ElementId ExistingElement;
        public ElementId IncomingElement;
        public int Priority;
        public int AmplificationBp = 10000;
        public int AttackCoefficientBp;
        public ElementId OutputElement;
        public bool PreserveFuel;
        public int StatusDuration;
        public int NonElementalDamageTakenBp;
        public int ShieldEfficiencyBp = 10000;
        public int MaxStacks = 1;
        /// <summary>One barrier output after the action, scaled from its source's final resolved enemy damage.</summary>
        public StatusRecipeDefinition AfterActionBarrier;
        public ElementalReactionDefinition Clone()
        {
            var copy = (ElementalReactionDefinition)MemberwiseClone();
            copy.AfterActionBarrier = AfterActionBarrier?.Clone();
            return copy;
        }
    }

    [Serializable]
    public sealed class ElementalRuleSet
    {
        public const string GenshinTrait = "trait.genshin-impact";
        public const int DefaultReactionDamagePerLevel = 100;
        public const int DefaultReactionDuration = 2;
        public const int DefaultBurningMaxStacks = 3;
        public const int AmplificationDotDealtCoefficientBp = 10000;
        public const int OverloadCoefficientBp = 30000;
        public const int OverloadShieldEfficiencyBp = 8000;
        public const int SuperconductCoefficientBp = 22500;
        public const int SuperconductPhysicalDamageTakenBp = 4000;
        public const int ElectroChargedCoefficientBp = 22500;
        public const int SwirlCoefficientBp = 10000;
        public const int BurningCoefficientBp = 25000;
        public const int BurningBaseDamagePerLevel = 250;
        public const int PreviousReactionDamagePerLevel = 150;
        public const int LegacyReactionDamagePerLevel = 500;
        public const string PreviousBurningLevelContentVersion = "elemental-auras-v13-burning-level-damage";
        public const string PreviousReactionBaseContentVersion = "elemental-auras-v11-shield-turn-start";
        public const string PreviousContentVersion = "elemental-auras-v9-reaction-scale";
        public const string PreviousShieldClockContentVersion = "elemental-auras-v10-reaction-scale-100";
        public const int ShatterCoefficientBp = 45000;
        public const int CurrentSchemaVersion = 2;
        public int SchemaVersion = CurrentSchemaVersion;
        public const string CurrentContentVersion = "elemental-auras-v14-centralized-transformative-rules";
        public string ContentVersion = CurrentContentVersion;
        // Starting reaction base damage is character level * 100 before reaction multipliers.
        public int ReactionDamagePerLevel = DefaultReactionDamagePerLevel;
        public int ReactionDamageCap = int.MaxValue;
        public List<ElementalReactionDefinition> Reactions = new List<ElementalReactionDefinition>();

        public static bool IsTransformative(ElementalReactionId id) =>
            id == ElementalReactionId.Overload ||
            id == ElementalReactionId.Superconduct ||
            id == ElementalReactionId.ElectroCharged ||
            id == ElementalReactionId.Shatter ||
            id == ElementalReactionId.Swirl ||
            id == ElementalReactionId.Burning;

        public static bool IsAmplifying(ElementalReactionId id) =>
            id == ElementalReactionId.Melt ||
            id == ElementalReactionId.Vaporize ||
            id == ElementalReactionId.ReverseMelt ||
            id == ElementalReactionId.ReverseVaporize;

        public static bool IsAdditionalDamageReaction(ElementalReactionId id) =>
            IsTransformative(id) || IsAmplifying(id);

        public ElementalReactionDefinition FindReaction(ElementalReactionId id) =>
            Reactions?.Find(r => r != null && r.Id == id);

        public ElementalReactionDefinition GetReactionOrDefault(ElementalReactionId id) =>
            FindReaction(id) ?? CreateDefault().FindReaction(id);

        public ElementalRuleSet Clone()
        {
            var copy = (ElementalRuleSet)MemberwiseClone();
            copy.Reactions = Reactions?.ConvertAll(r => r?.Clone());
            return copy;
        }

        public bool NeedsDefaultUpgrade() => ContentVersion == PreviousBurningLevelContentVersion || ContentVersion == "elemental-auras-v12-reaction-base-damage" || ContentVersion == PreviousReactionBaseContentVersion || ContentVersion == PreviousShieldClockContentVersion || ContentVersion == PreviousContentVersion ||
            ContentVersion == "elemental-auras-v8-action-shields" || ContentVersion == "elemental-auras-v7-final-impact" || ContentVersion == "elemental-auras-v6" || ContentVersion == "elemental-auras-v5" ||
            ContentVersion == "elemental-auras-v4" ||
            ContentVersion == "elemental-auras-v3" ||
            ContentVersion == "elemental-auras-v2";

        // Migrate shipped reaction balances, preserving the authored reaction damage cap and custom coefficients.
        public void UpgradeLegacyDefaults()
        {
            if (!NeedsDefaultUpgrade()) return;
            if (ContentVersion != PreviousShieldClockContentVersion &&
                ContentVersion != PreviousReactionBaseContentVersion &&
                ContentVersion != PreviousBurningLevelContentVersion)
                ReactionDamagePerLevel = DefaultReactionDamagePerLevel;
            if (Reactions != null)
            {
                foreach (var reaction in Reactions)
                {
                    if (reaction == null) continue;
                    if (reaction.Id == ElementalReactionId.Overload)
                    {
                        if (reaction.AttackCoefficientBp == 15000 || reaction.AttackCoefficientBp == 20000)
                            reaction.AttackCoefficientBp = OverloadCoefficientBp;
                        if (reaction.ShieldEfficiencyBp <= 0 || reaction.ShieldEfficiencyBp == 10000)
                            reaction.ShieldEfficiencyBp = OverloadShieldEfficiencyBp;
                    }
                    else if (reaction.Id == ElementalReactionId.Superconduct)
                    {
                        if (reaction.AttackCoefficientBp == 10000 || reaction.AttackCoefficientBp == 15000)
                            reaction.AttackCoefficientBp = SuperconductCoefficientBp;
                        if (reaction.StatusDuration <= 0) reaction.StatusDuration = DefaultReactionDuration;
                        if (reaction.NonElementalDamageTakenBp == 0) reaction.NonElementalDamageTakenBp = SuperconductPhysicalDamageTakenBp;
                    }
                    else if (reaction.Id == ElementalReactionId.ElectroCharged)
                    {
                        if (reaction.AttackCoefficientBp == 0) reaction.AttackCoefficientBp = ElectroChargedCoefficientBp;
                        if (reaction.StatusDuration <= 0) reaction.StatusDuration = DefaultReactionDuration;
                    }
                    else if (reaction.Id == ElementalReactionId.Burning)
                    {
                        if (reaction.AttackCoefficientBp == 0) reaction.AttackCoefficientBp = BurningCoefficientBp;
                        if (reaction.StatusDuration <= 0) reaction.StatusDuration = DefaultReactionDuration;
                        if (reaction.MaxStacks <= 1) reaction.MaxStacks = DefaultBurningMaxStacks;
                    }
                    else if (reaction.Id == ElementalReactionId.Swirl)
                    {
                        if (reaction.AttackCoefficientBp == 0) reaction.AttackCoefficientBp = SwirlCoefficientBp;
                    }
                    else if (reaction.Id == ElementalReactionId.Shatter &&
                        (reaction.AttackCoefficientBp == 20000 || reaction.AttackCoefficientBp == 30000))
                        reaction.AttackCoefficientBp = ShatterCoefficientBp;
                }
            }
            if (ContentVersion == PreviousBurningLevelContentVersion || ContentVersion == PreviousReactionBaseContentVersion ||
                ContentVersion == PreviousShieldClockContentVersion || ContentVersion == PreviousContentVersion ||
                ContentVersion == "elemental-auras-v8-action-shields" || ContentVersion == "elemental-auras-v7-final-impact" || ContentVersion == "elemental-auras-v6")
            { UpgradeActionBarriers(); ContentVersion = CurrentContentVersion; return; }
            if (Reactions != null)
            {
                var shatter = Reactions.Find(r => r?.Id == ElementalReactionId.Shatter);
                if (shatter == null)
                    Reactions.Add(CreateDefault().Reactions.Find(r => r.Id == ElementalReactionId.Shatter));
                else
                    shatter.AttackCoefficientBp = ShatterCoefficientBp;
            }
            UpgradeActionBarriers();
            ContentVersion = CurrentContentVersion;
        }

        private void UpgradeActionBarriers()
        {
            foreach (var reaction in Reactions ?? new List<ElementalReactionDefinition>())
            {
                if (reaction?.Id != ElementalReactionId.Crystallize) continue;
                reaction.AfterActionBarrier ??= GenshinStatusRecipes.CreateOutputs().Find(r => r.Id == GenshinStatusRecipes.CrystallizeRecipeId);
                if (reaction.AfterActionBarrier?.Id == GenshinStatusRecipes.CrystallizeRecipeId &&
                    reaction.AfterActionBarrier.DurationClock == StatusDurationClock.TargetTurnEnd)
                    reaction.AfterActionBarrier.DurationClock = StatusDurationClock.TargetTurnStart;
            }
        }

        public static ElementalRuleSet CreateSliceAC() => new ElementalRuleSet {
            Reactions = new List<ElementalReactionDefinition> {
                Amplify(ElementalReactionId.Melt, ElementId.Cryo, ElementId.Pyro, 10, 20000),
                Amplify(ElementalReactionId.Vaporize, ElementId.Pyro, ElementId.Hydro, 20, 20000),
                Amplify(ElementalReactionId.ReverseMelt, ElementId.Pyro, ElementId.Cryo, 30, 15000),
                Amplify(ElementalReactionId.ReverseVaporize, ElementId.Hydro, ElementId.Pyro, 40, 15000),
                new ElementalReactionDefinition { Id = ElementalReactionId.Overload, ExistingElement = ElementId.Pyro,
                    IncomingElement = ElementId.Electro, Priority = 50, AttackCoefficientBp = OverloadCoefficientBp,
                    OutputElement = ElementId.Pyro, ShieldEfficiencyBp = OverloadShieldEfficiencyBp },
                new ElementalReactionDefinition { Id = ElementalReactionId.Overload, ExistingElement = ElementId.Electro,
                    IncomingElement = ElementId.Pyro, Priority = 50, AttackCoefficientBp = OverloadCoefficientBp,
                    OutputElement = ElementId.Pyro, ShieldEfficiencyBp = OverloadShieldEfficiencyBp } } };

        private static ElementalReactionDefinition Amplify(ElementalReactionId id, ElementId existing,
            ElementId incoming, int priority, int factor) => new ElementalReactionDefinition {
                Id = id, ExistingElement = existing, IncomingElement = incoming,
                Priority = priority, AmplificationBp = factor };

        public static ElementalRuleSet CreateDefault()
        {
            var rules = CreateSliceAC();
            rules.ContentVersion = CurrentContentVersion;
            foreach (var aura in new[] { ElementId.Pyro, ElementId.Hydro, ElementId.Electro, ElementId.Cryo })
            {
                rules.Reactions.Add(new ElementalReactionDefinition { Id = ElementalReactionId.Swirl,
                    ExistingElement = aura, IncomingElement = ElementId.Anemo, Priority = 100,
                    AttackCoefficientBp = SwirlCoefficientBp, OutputElement = aura, PreserveFuel = true });
                rules.Reactions.Add(new ElementalReactionDefinition { Id = ElementalReactionId.Crystallize,
                    ExistingElement = aura, IncomingElement = ElementId.Geo, Priority = 110, PreserveFuel = true,
                    AfterActionBarrier = GenshinStatusRecipes.CreateOutputs().Find(r => r.Id == GenshinStatusRecipes.CrystallizeRecipeId) });
            }
            Pair(rules, ElementalReactionId.Superconduct, ElementId.Cryo, ElementId.Electro, 60, ElementId.Cryo,
                SuperconductCoefficientBp, DefaultReactionDuration, SuperconductPhysicalDamageTakenBp);
            Pair(rules, ElementalReactionId.ElectroCharged, ElementId.Hydro, ElementId.Electro, 70, ElementId.Electro,
                ElectroChargedCoefficientBp, DefaultReactionDuration);
            Pair(rules, ElementalReactionId.Freeze, ElementId.Hydro, ElementId.Cryo, 80, ElementId.None);
            Pair(rules, ElementalReactionId.Burning, ElementId.Pyro, ElementId.Dendro, 90, ElementId.Pyro,
                BurningCoefficientBp, DefaultReactionDuration, maxStacks: DefaultBurningMaxStacks);
            rules.Reactions.Add(new ElementalReactionDefinition { Id = ElementalReactionId.Shatter,
                AttackCoefficientBp = ShatterCoefficientBp, OutputElement = ElementId.None });
            return rules;
        }

        private static void Pair(ElementalRuleSet rules, ElementalReactionId id, ElementId a, ElementId b,
            int priority, ElementId output, int coefficient = 0, int statusDuration = 0,
            int nonElementalDamageTakenBp = 0, int maxStacks = 1)
        {
            rules.Reactions.Add(new ElementalReactionDefinition { Id = id, ExistingElement = a, IncomingElement = b,
                Priority = priority, OutputElement = output, AttackCoefficientBp = coefficient,
                PreserveFuel = id == ElementalReactionId.ElectroCharged, StatusDuration = statusDuration,
                NonElementalDamageTakenBp = nonElementalDamageTakenBp, MaxStacks = maxStacks });
            rules.Reactions.Add(new ElementalReactionDefinition { Id = id, ExistingElement = b, IncomingElement = a,
                Priority = priority, OutputElement = output, AttackCoefficientBp = coefficient,
                PreserveFuel = id == ElementalReactionId.ElectroCharged, StatusDuration = statusDuration,
                NonElementalDamageTakenBp = nonElementalDamageTakenBp, MaxStacks = maxStacks });
        }
    }

    public static class ElementalContentValidator
    {
        public static List<string> Validate(ElementalRuleSet rules, IReadOnlyList<StatusRecipeDefinition> statuses = null)
        {
            var errors = new List<string>();
            if (rules == null) return errors;
            if (rules.SchemaVersion != ElementalRuleSet.CurrentSchemaVersion) errors.Add("Unsupported elemental rules schema.");
            if (string.IsNullOrWhiteSpace(rules.ContentVersion)) errors.Add("Elemental rules require a content version.");
            if (rules.ReactionDamageCap < 0) errors.Add("Elemental damage cap cannot be negative.");
            if (rules.Reactions == null) { errors.Add("Elemental rules require reactions."); return errors; }
            if (rules.ReactionDamagePerLevel <= 0) errors.Add("Level reaction damage must be positive.");
            var pairs = new HashSet<string>(StringComparer.Ordinal);
            foreach (var reaction in rules.Reactions)
            {
                if (reaction?.AfterActionBarrier != null)
                {
                    errors.AddRange(EffectRecipeValidator.Validate(new[] { reaction.AfterActionBarrier }, null));
                    if ((reaction.AfterActionBarrier.Behavior & StatusBehavior.Barrier) == 0)
                        errors.Add("After-action reaction output requires a barrier recipe.");
                }
                if (reaction == null) { errors.Add("Null elemental reaction."); continue; }
                var expected = ElementalRuleSet.CreateDefault().Reactions.Find(r => r.Id == reaction.Id &&
                    r.ExistingElement == reaction.ExistingElement && r.IncomingElement == reaction.IncomingElement);
                if (expected == null || !pairs.Add(reaction.ExistingElement + ":" + reaction.IncomingElement) ||
                    expected.AfterActionBarrier != null && reaction.AfterActionBarrier == null ||
                    reaction.Priority < 0 || reaction.AmplificationBp < 10000 || reaction.AttackCoefficientBp < 0 ||
                    reaction.StatusDuration < 0 || reaction.NonElementalDamageTakenBp < 0 ||
                    reaction.ShieldEfficiencyBp <= 0 || reaction.MaxStacks < 1 ||
                    reaction.OutputElement != expected.OutputElement ||
                    reaction.PreserveFuel != expected.PreserveFuel ||
                    (ElementalRuleSet.IsTransformative(reaction.Id)
                        ? reaction.AmplificationBp != 10000 || reaction.AttackCoefficientBp <= 0
                        : reaction.AttackCoefficientBp != 0))
                    errors.Add("Unsupported, duplicate or malformed elemental reaction: " + reaction.Id);
            }
            return errors;
        }

        public static List<string> Validate(CharacterDefinition character, ElementalRuleSet rules)
        {
            var errors = new List<string>();
            if (character == null) return errors;
            ValidateModifiers(character.BaseStats?.ElementalModifiers, errors);
            if (character.Skills != null) foreach (var skill in character.Skills)
                if (skill?.Ranks != null) foreach (var rank in skill.Ranks) Validate(rank?.Effect, rules, errors);
            if (character.UltimateTiers != null) foreach (var tier in character.UltimateTiers) Validate(tier?.Effect, rules, errors);
            return errors;
        }

        public static void Validate(EffectDefinition effect, ElementalRuleSet rules, List<string> errors)
        {
            if (effect == null) return;
            ValidateRecipe(effect.StatusRecipe, errors);
            ValidateModifiers(effect.StatusRecipe?.ElementalModifiers, errors);
            if (!Enum.IsDefined(typeof(ElementId), effect.DamageElement)) errors.Add("Invalid damage element.");
            if (effect.Family == DamageFamily.ElementalReaction) errors.Add("Reaction damage is a generated packet, not an authored card family.");
            if (effect.Sequence != null) foreach (var child in effect.Sequence)
            {
                if (child?.Effect == null) continue;
                ValidateRecipe(child.Effect.StatusRecipe, errors);
                ValidateModifiers(child.Effect.StatusRecipe?.ElementalModifiers, errors);
                var packetElement = child.Effect.DamageElement != ElementId.None ? child.Effect.DamageElement :
                    child.Effect.DamageRecipe?.DamageElement ?? ElementId.None;
                var packetFamily = child.Effect.DamageRecipe?.Family ?? child.Effect.Family;
                if (!Enum.IsDefined(typeof(ElementId), packetElement)) errors.Add("Invalid sequence damage element.");
                if (child.Effect.ElementalApplication != null)
                    errors.Add("Legacy elemental application metadata belongs on the root contact; use a sequence damage element.");
                if (packetElement != ElementId.None && (rules == null || child.Effect.Kind != EffectKind.Damage ||
                    packetFamily != DamageFamily.Normal || child.Effect.Target != EffectTargetScope.SelectedEnemy && child.Effect.Target != EffectTargetScope.AllEnemies))
                    errors.Add("Elemental sequence contacts require enemy-targeted Normal damage and versioned rules.");
            }
            var app = effect.ElementalApplication;
            if ((app != null || effect.DamageElement != ElementId.None) &&
                (rules == null || effect.Kind != EffectKind.Damage || effect.Family != DamageFamily.Normal ||
                    (effect.Target != EffectTargetScope.SelectedEnemy && effect.Target != EffectTargetScope.AllEnemies)))
                errors.Add("Elemental card contacts require enemy-targeted Normal damage and versioned rules.");
            // Legacy application metadata may identify the element; debuff delivery stays an ordinary sequence step.
            // Auras are automatic on contact, without hit-index, critical, recipe or status-roll gates.
            if (app != null && (app.Element < ElementId.Pyro || app.Element > ElementId.Geo ||
                effect.DamageElement != ElementId.None && effect.DamageElement != app.Element))
                errors.Add("Unsupported or conflicting elemental application.");
        }

        public static void ValidateModifiers(List<ElementalModifierDefinition> modifiers, List<string> errors)
        {
            if (modifiers == null) return;
            foreach (var modifier in modifiers)
                if (modifier == null || modifier.Element < ElementId.Pyro || modifier.Element > ElementId.Geo)
                    errors.Add("Invalid element-specific modifier.");
        }

        private static void ValidateRecipe(StatusRecipeDefinition recipe, List<string> errors)
        {
            if (recipe == null) return;
            if (recipe.BarrierMaxHealthCapBp < 0 || recipe.EndTurnPowerGaugeLoss < 0 || recipe.PhysicalDamageReceivedBp < 0)
                errors.Add("Invalid status output budget: " + recipe.Id);
            foreach (var attack in new[] { recipe.NaturalExpiryAttack, recipe.Retaliation })
            {
                if (attack?.IsConfigured != true) continue;
                if (attack.Element < ElementId.Pyro || attack.Element > ElementId.Geo || attack.AttackCoefficientBp < 0 ||
                    attack.ReceivedDamageCoefficientBp < 0 || (attack.AttackCoefficientBp > 0) == (attack.ReceivedDamageCoefficientBp > 0) ||
                    attack.SelfHealDamageBp < 0 || attack.SelfHealDamageBp > 10000 || attack.StatusDuration < 0 ||
                    !string.IsNullOrEmpty(attack.StatusRecipeId) && !StandardEffectDatabase.CreateStatusRecipes().Exists(r => r.Id == attack.StatusRecipeId))
                    errors.Add("Invalid triggered elemental attack: " + recipe.Id);
            }
        }
    }
}
