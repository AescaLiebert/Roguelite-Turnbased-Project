using System;
using System.Collections.Generic;
using System.Numerics;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    public sealed class ElementalReactionDecision
    {
        public ElementalReactionDefinition Reaction;
        public ElementId IncomingElement;
        public List<string> ConsumedInstanceIds = new List<string>();
        public List<string> SourceInstanceIds = new List<string>();
    }

    /// <summary>Pure selection shared with future public forecasts; never mutates statuses or consumes RNG.</summary>
    public static class ElementalReactionRules
    {
        public static bool Qualifies(BattleTeamState team)
        {
            if (team?.Fighters == null || team.Fighters.Count == 0) return false;
            foreach (var fighter in team.Fighters)
                if (fighter?.HasTrait(ElementalRuleSet.GenshinTrait) != true) return false;
            return true;
        }

        public static ElementalReactionDecision Evaluate(ElementalRuleSet rules, FighterState target, ElementId incoming)
        {
            if (rules == null || target?.ElementStatuses?.Instances == null || incoming == ElementId.None) return null;
            ElementalReactionDefinition selected = null;
            foreach (var reaction in rules.Reactions)
            {
                if (reaction.IncomingElement != incoming || !target.ElementStatuses.Has(reaction.ExistingElement)) continue;
                if (selected == null || reaction.Priority < selected.Priority ||
                    reaction.Priority == selected.Priority && reaction.Id < selected.Id) selected = reaction;
            }
            if (selected == null) return null;
            var result = new ElementalReactionDecision { Reaction = selected.Clone(), IncomingElement = incoming };
            foreach (var status in target.ElementStatuses.Instances)
            {
                if (status.RemainingDuration <= 0) continue;
                var element = status.Element;
                if (element == selected.ExistingElement) result.SourceInstanceIds.Add(status.InstanceId);
                if (!selected.PreserveFuel && (element == selected.ExistingElement || element == incoming))
                    result.ConsumedInstanceIds.Add(status.InstanceId);
            }
            return result;
        }

        public static void ApplyElementPolicy(DamagePolicy policy, ElementId element, FighterState source,
            FighterState target, ElementalRuleSet rules)
        {
            policy.Element = element;
            if (policy.BypassResistance) policy.ElementResistanceFactorBp = 10000;
            if (element == ElementId.None)
            {
                long physical = 0;
                if (source?.Statuses?.Instances != null) foreach (var status in source.Statuses.Instances)
                    if (status?.Recipe != null) physical += (long)status.Recipe.PhysicalDamageDealtBp *
                        (status.Recipe.Stacking == StatusStackingPolicy.AddStacks ? Math.Max(1, status.StackCount) : 1);
                policy.ElementFactorBp = (int)Math.Max(0L, Math.Min(int.MaxValue, 10000L + physical));
                return;
            }
            var outgoing = Modifier(source, element, false);
            var resistance = Math.Max(-10000L, Math.Min(10000L, Modifier(target, element, true)));
            // BypassResistance ignores positive resistance while keeping negative RES shred active.
            var effectiveResistance = policy.BypassResistance ? Math.Min(0L, resistance) : resistance;
            policy.ElementFactorBp = (int)Math.Max(0L, Math.Min(int.MaxValue, 10000L + outgoing));
            policy.ElementResistanceFactorBp = (int)(10000L - effectiveResistance);
        }

        public static void ConfigureReactionDamagePolicy(DamagePolicy policy, ElementalReactionId reaction)
        {
            if (policy == null) return;
            if (ElementalRuleSet.IsTransformative(reaction))
            {
                policy.BypassDefense = true;
                policy.BypassResistance = true;
            }
        }

        public static int ScaleReactionCoefficientBp(int coefficientBp, FighterState source, ElementalReactionId reaction,
            ElementId outputElement = ElementId.None)
        {
            var bonusBp = GetReactionDamageBonusBp(source, reaction, outputElement);
            return (int)Math.Min(int.MaxValue, Math.Max(0L,
                (long)Math.Max(0, coefficientBp) * (10000L + bonusBp) / 10000));
        }

        public static int LevelDamage(FighterState source, ElementalRuleSet rules) =>
            (int)Math.Min(int.MaxValue, (long)CharacterProgression.NormalizeLevel(source?.Level ?? 1) *
                Math.Max(1, rules?.ReactionDamagePerLevel ?? ElementalRuleSet.DefaultReactionDamagePerLevel));

        public static void ApplyOwnReactionBonus(DamagePolicy policy, FighterState source, int extraDotBp = 0)
        {
            var dot = StatusSystem.GetExplicitFamilyDamageDealtBp(source, DamageFamily.DamageOverTime);
            ApplyReactionDotSnapshot(policy, (long)dot + extraDotBp);
        }

        public static void ApplyReactionDotSnapshot(DamagePolicy policy, long dotDamageDealtBp)
        {
            if (policy == null) return;
            policy.DotBridgeFactorBp = (int)Math.Max(0L, Math.Min(int.MaxValue, 10000L + dotDamageDealtBp));
        }

        public static int GetReactionDamageBonusBp(FighterState source, ElementalReactionId reaction, ElementId outputElement = ElementId.None)
        {
            if (source == null || reaction == ElementalReactionId.None) return 0;
            long total = 0;
            bool Matches(StatModifierDefinition m) =>
                m != null && m.ResolvedTarget == ModifierTarget.ElementalReactionDamageDealt &&
                (m.ResolvedReaction != ElementalReactionId.None
                    ? CanonicalReaction(m.ResolvedReaction) == CanonicalReaction(reaction)
                    : m.ResolvedElement != ElementId.None && ReactionInvolvesElement(reaction, outputElement, m.ResolvedElement));
            if (source.PassiveContributions != null) foreach (var contribution in source.PassiveContributions)
                if (Matches(contribution?.Modifier))
                    total += contribution.Modifier.Amount;
            if (source.Statuses?.Instances != null) foreach (var status in source.Statuses.Instances)
            {
                if (status?.Recipe?.Modifiers == null) continue;
                var stacks = status.Recipe.Stacking == StatusStackingPolicy.AddStacks ? Math.Max(1, status.StackCount) : 1;
                foreach (var modifier in status.Recipe.Modifiers)
                    if (Matches(modifier))
                        total += (long)StatusSystem.ResolveModifierAmount(modifier, status) * stacks;
            }
            return (int)Math.Max(-10000L, Math.Min(int.MaxValue, total));
        }

        public static bool ReactionInvolvesElement(ElementalReactionId reaction, ElementId outputElement, ElementId element)
        {
            if (element == ElementId.None) return false;
            return reaction switch
            {
                ElementalReactionId.Vaporize or ElementalReactionId.ReverseVaporize => element == ElementId.Pyro || element == ElementId.Hydro,
                ElementalReactionId.Melt or ElementalReactionId.ReverseMelt => element == ElementId.Pyro || element == ElementId.Cryo,
                ElementalReactionId.Overload => element == ElementId.Pyro || element == ElementId.Electro,
                ElementalReactionId.Burning => element == ElementId.Pyro || element == ElementId.Dendro,
                ElementalReactionId.ElectroCharged => element == ElementId.Hydro || element == ElementId.Electro,
                ElementalReactionId.Freeze or ElementalReactionId.Shatter => element == ElementId.Hydro || element == ElementId.Cryo,
                ElementalReactionId.Superconduct => element == ElementId.Electro || element == ElementId.Cryo,
                ElementalReactionId.Swirl => element == ElementId.Anemo || outputElement == element,
                ElementalReactionId.Crystallize => element == ElementId.Geo || outputElement == element,
                _ => false
            };
        }

        private static ElementalReactionId CanonicalReaction(ElementalReactionId reaction) => reaction switch
        {
            ElementalReactionId.ReverseMelt => ElementalReactionId.Melt,
            ElementalReactionId.ReverseVaporize => ElementalReactionId.Vaporize,
            _ => reaction
        };

        public static void ApplyAmplificationDotScaling(DamagePolicy policy, long combinedDotDealtBp,
            ElementalReactionId reaction, FighterState source = null)
        {
            if (policy == null || reaction != ElementalReactionId.Melt && reaction != ElementalReactionId.Vaporize &&
                reaction != ElementalReactionId.ReverseMelt && reaction != ElementalReactionId.ReverseVaporize) return;
            var dotDealtBp = Math.Max(0L, combinedDotDealtBp);
            var reactionBonusBp = GetReactionDamageBonusBp(source, reaction);
            var bonusFactorBp = 10000L + (long)dotDealtBp * ElementalRuleSet.AmplificationDotDealtCoefficientBp / 10000 + reactionBonusBp;
            policy.AmplificationBp = (int)Math.Min(int.MaxValue,
                (long)Math.Max(0, policy.AmplificationBp) * Math.Max(0L, bonusFactorBp) / 10000);
        }

        private static long Modifier(FighterState fighter, ElementId element, bool resistance)
        {
            var total = Sum(fighter?.Stats?.ElementalModifiers, element, resistance);
            var modifierTarget = resistance ? ModifierTarget.ElementalResistance : ModifierTarget.ElementalDamageDealt;
            if (fighter?.PassiveContributions != null) foreach (var contribution in fighter.PassiveContributions)
                if (contribution?.Modifier?.ResolvedTarget == modifierTarget && contribution.Modifier.ResolvedElement == element)
                    total += contribution.Modifier.Amount;
            if (fighter?.Statuses?.Instances != null) foreach (var status in fighter.Statuses.Instances)
            {
                if (status?.Recipe == null) continue;
                var stacks = status.Recipe.Stacking == StatusStackingPolicy.AddStacks ? Math.Max(1, status.StackCount) : 1;
                total += Sum(status.Recipe.ElementalModifiers, element, resistance) * stacks;
                foreach (var modifier in status.Recipe.Modifiers ?? new List<StatModifierDefinition>())
                    if (modifier?.ResolvedTarget == modifierTarget && modifier.ResolvedElement == element)
                        total += new BigInteger(StatusSystem.ResolveModifierAmount(modifier, status)) * stacks;
            }
            return (long)BigInteger.Max(-int.MaxValue, BigInteger.Min(int.MaxValue, total));
        }

        private static BigInteger Sum(List<ElementalModifierDefinition> modifiers, ElementId element, bool resistance)
        {
            var total = BigInteger.Zero;
            if (modifiers != null) foreach (var item in modifiers)
                if (item?.Element == element) total += resistance ? item.ResistanceBp : item.DamageDealtBp;
            return total;
        }
    }
}
