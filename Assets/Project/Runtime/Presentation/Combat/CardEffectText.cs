using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Presentation.Combat
{
    /// <summary>Complete templates for ordinary card operations. Complex authored rules use the prose adapter.</summary>
    public static class CardEffectText
    {
        private readonly struct NamedStatusGroupKey : IEquatable<NamedStatusGroupKey>
        {
            public readonly EffectTargetScope Target;
            public readonly bool OmitTarget;
            public readonly bool WasCritical;
            public readonly int ApplyChanceBp;
            public readonly bool Permanent;
            public readonly int Duration;
            public readonly int StackCount;

            public NamedStatusGroupKey(EffectTargetScope target, bool omitTarget, bool wasCritical, int applyChanceBp, bool permanent, int duration, int stackCount)
            {
                Target = target; OmitTarget = omitTarget; WasCritical = wasCritical; ApplyChanceBp = applyChanceBp;
                Permanent = permanent; Duration = duration; StackCount = stackCount;
            }

            public bool Equals(NamedStatusGroupKey other) =>
                Target == other.Target && OmitTarget == other.OmitTarget && WasCritical == other.WasCritical &&
                ApplyChanceBp == other.ApplyChanceBp && Permanent == other.Permanent && Duration == other.Duration && StackCount == other.StackCount;

            public override bool Equals(object obj) => obj is NamedStatusGroupKey other && Equals(other);
            public override int GetHashCode() => HashCode.Combine(Target, OmitTarget, WasCritical, ApplyChanceBp, Permanent, Duration, StackCount);
        }

        private readonly struct StatStatusGroupKey : IEquatable<StatStatusGroupKey>
        {
            public readonly EffectTargetScope Target;
            public readonly bool OmitTarget;
            public readonly bool WasCritical;
            public readonly int ApplyChanceBp;
            public readonly bool Permanent;
            public readonly int Duration;
            public readonly bool IsIncrease;

            public StatStatusGroupKey(EffectTargetScope target, bool omitTarget, bool wasCritical, int applyChanceBp, bool permanent, int duration, bool isIncrease)
            {
                Target = target; OmitTarget = omitTarget; WasCritical = wasCritical; ApplyChanceBp = applyChanceBp;
                Permanent = permanent; Duration = duration; IsIncrease = isIncrease;
            }

            public bool Equals(StatStatusGroupKey other) =>
                Target == other.Target && OmitTarget == other.OmitTarget && WasCritical == other.WasCritical &&
                ApplyChanceBp == other.ApplyChanceBp && Permanent == other.Permanent && Duration == other.Duration && IsIncrease == other.IsIncrease;

            public override bool Equals(object obj) => obj is StatStatusGroupKey other && Equals(other);
            public override int GetHashCode() => HashCode.Combine(Target, OmitTarget, WasCritical, ApplyChanceBp, Permanent, Duration, IsIncrease);
        }

        private sealed class PhaseItem
        {
            public string RawClause;
            public NamedStatusGroupKey? NamedKey;
            public string NamedStatusName;
            public StatStatusGroupKey? StatKey;
            public string StatLabel;
            public string StatNumber;
        }

        public static bool TryFormat(EffectDefinition root, string authored, out string text)
        {
            text = null;
            if (root == null || root.Batches?.Count > 0 || root.AttributeAdvantageDamageBonusBp != 0) return false;
            // These clauses may be implemented by character reactions rather than
            // the card sequence. Keep their authored conditions and extra rules.
            var criticalRider = root.Sequence?.Any(step => step?.Effect?.Conditions?.Any(c => c?.Kind == EffectConditionKind.WasCritical) == true) == true;
            if (!criticalRider && Regex.IsMatch(authored ?? "", @"\b(if|when|each time|steal\w*|extort|additional damage|shared chance|on kill)\b", RegexOptions.IgnoreCase)) return false;

            // Collect operations in true execution timing order across all card types:
            // BeforeAction -> Main/Damaging -> AfterDamage -> AfterAction.
            var phases = new Dictionary<int, List<(EffectOperationDefinition effect, bool isRoot)>>
            {
                [0] = new List<(EffectOperationDefinition, bool)>(), // BeforeAction
                [1] = new List<(EffectOperationDefinition, bool)>(), // Main + Damaging
                [2] = new List<(EffectOperationDefinition, bool)>(), // AfterDamage
                [3] = new List<(EffectOperationDefinition, bool)>()  // AfterAction
            };

            if (root.Sequence != null)
            {
                foreach (var step in root.Sequence)
                {
                    if (step?.Effect == null) continue;
                    if (step.Timing == CardEffectTiming.BeforeDamage) return false;
                    if (step.Timing == CardEffectTiming.BeforeAction) phases[0].Add((step.Effect, false));
                }
            }

            phases[1].Add((root, true));

            if (root.Sequence != null)
            {
                foreach (var step in root.Sequence)
                {
                    if (step?.Effect == null) continue;
                    if (step.Timing == CardEffectTiming.Damaging) phases[1].Add((step.Effect, false));
                    else if (step.Timing == CardEffectTiming.AfterDamage) phases[2].Add((step.Effect, false));
                    else if (step.Timing == CardEffectTiming.AfterAction) phases[3].Add((step.Effect, false));
                }
            }

            // When the Main Action (e.g. Damage, Heal, Cleanse) already states a target,
            // omit repeating that same target on secondary ApplyStatus clauses.
            EffectTargetScope? mainLabeledTarget =
                root.Kind != EffectKind.None &&
                root.Kind != EffectKind.ApplyStatus &&
                !(root.Kind == EffectKind.Heal && IsEmptyHeal(root))
                    ? (EffectTargetScope?)root.Target
                    : null;

            var allClauses = new List<string>();
            for (var phaseIndex = 0; phaseIndex < 4; phaseIndex++)
            {
                if (!TryBuildPhaseClauses(phases[phaseIndex], root, mainLabeledTarget, out var phaseClauses))
                    return false;
                allClauses.AddRange(phaseClauses);
            }

            if (allClauses.Count == 0) return false;
            text = allClauses[0] + string.Concat(allClauses.Skip(1).Select(c => ", then " + Lower(c))) + ".";
            return true;
        }

        internal static bool TryFormatOperations(IEnumerable<EffectOperationDefinition> operations, out string text, EffectTargetScope? omitTargetFor = null)
        {
            text = null;
            var entries = (operations ?? Enumerable.Empty<EffectOperationDefinition>())
                .Where(op => op != null)
                .Select(op => (op, false))
                .ToList();
            if (entries.Count == 0) return false;
            if (!TryBuildPhaseClauses(entries, null, omitTargetFor, out var clauses) || clauses.Count == 0) return false;
            text = clauses[0] + string.Concat(clauses.Skip(1).Select(c => ", then " + Lower(c)));
            return true;
        }

        private static bool TryBuildPhaseClauses(
            List<(EffectOperationDefinition effect, bool isRoot)> operations,
            EffectDefinition root,
            EffectTargetScope? mainLabeledTarget,
            out List<string> result)
        {
            result = new List<string>();
            var items = new List<PhaseItem>();
            foreach (var (effect, isRoot) in operations)
            {
                if (effect == null || effect.Kind == EffectKind.None) continue;
                // Legacy support roots can be zero-heal coordinators whose real
                // heal is in Sequence. They do not add a player-facing effect.
                if (effect.Kind == EffectKind.Heal && IsEmptyHeal(effect)) continue;
                if (effect.Conditions?.Any(c => c != null && c.Kind != EffectConditionKind.Always && c.Kind != EffectConditionKind.WasCritical) == true)
                    return false;

                var wasCritical = effect.Conditions?.Any(c => c?.Kind == EffectConditionKind.WasCritical) == true;

                if (effect.Kind == EffectKind.ApplyStatus)
                {
                    var omitTarget = !isRoot && mainLabeledTarget.HasValue && effect.Target == mainLabeledTarget.Value;
                    if (!TryCollectStatusItems(effect, wasCritical, omitTarget, items)) return false;
                    continue;
                }

                var clause = Describe(effect);
                if (clause == null) return false;
                if (wasCritical) clause = "On a critical hit, " + Lower(clause);
                if (isRoot && root != null)
                {
                    if (!string.IsNullOrEmpty(root.ConsumeTargetRecipeId)) clause += ", with +" + Percent(root.DamagePerConsumedStackBp) +
                        " damage per target Conductive stack, then consume all of that target's Conductive";
                    if (root.OnKillSelfHealMaxHealthBp > 0) clause += "; if this attack defeats an enemy, heal the hero for " +
                        Percent(root.OnKillSelfHealMaxHealthBp) + " of Max HP once";
                    if (root.Kind == EffectKind.Damage && root.PowerGaugeAmount < 0) clause += ", then remove " +
                        Math.Abs(root.PowerGaugeAmount) + " Power Gauge orbs from the target";
                }
                items.Add(new PhaseItem { RawClause = clause });
            }

            var emittedNamedGroups = new HashSet<NamedStatusGroupKey>();
            var emittedStatGroups = new HashSet<StatStatusGroupKey>();

            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item.NamedKey.HasValue)
                {
                    var key = item.NamedKey.Value;
                    if (!emittedNamedGroups.Add(key)) continue;
                    var names = items.Where(x => x.NamedKey.HasValue && x.NamedKey.Value.Equals(key))
                        .Select(x => x.NamedStatusName).ToList();
                    result.Add(FormatNamedStatusGroup(key, names));
                }
                else if (item.StatKey.HasValue)
                {
                    var key = item.StatKey.Value;
                    if (!emittedStatGroups.Add(key)) continue;
                    var pairs = items.Where(x => x.StatKey.HasValue && x.StatKey.Value.Equals(key))
                        .Select(x => (x.StatLabel, x.StatNumber)).ToList();
                    result.Add(FormatStatStatusGroup(key, pairs));
                }
                else if (!string.IsNullOrEmpty(item.RawClause))
                {
                    result.Add(item.RawClause);
                }
            }

            return true;
        }

        private static bool TryCollectStatusItems(EffectOperationDefinition effect, bool wasCritical, bool omitTarget, List<PhaseItem> items)
        {
            var recipe = effect.StatusRecipe;
            if (string.IsNullOrWhiteSpace(recipe?.Id)) return false;
            if ((recipe.Behavior & StatusBehavior.Stance) != 0 || recipe.CounterEnabled || recipe.StanceChildren?.Count > 0) return false;

            var permanent = recipe.DurationClock == StatusDurationClock.Permanent;
            var duration = effect.StatusDurationOverride > 0 ? effect.StatusDurationOverride : recipe.DefaultDuration;
            var turns = FormatTurns(permanent, duration);
            var target = CardDescriptionText.TargetName(effect.Target);
            var onTarget = omitTarget ? "" : " on " + target;
            var byTarget = omitTarget ? "" : " by " + target;
            var forTarget = omitTarget ? "" : " for " + target;
            var isIgnite = recipe.Tags?.Contains(CombatTags.Ignite) == true || recipe.Id == "status.debuff.ignite";
            var elementalModifiers = recipe.ElementalModifiers?.Where(m => m != null &&
                (m.DamageDealtBp != 0 || m.ResistanceBp != 0)).ToArray() ?? Array.Empty<ElementalModifierDefinition>();
            var chanceBp = effect.StatusApplyChanceBp;

            if (recipe.Behavior == StatusBehavior.Stat && !isIgnite && recipe.Modifiers?.Count > 0)
            {
                var emittedAny = false;
                foreach (var modifier in recipe.Modifiers.Where(m => m != null))
                {
                    var amount = modifier.ScaleByStatusPotency ? (long)modifier.PotencyCoefficientBp *
                        (effect.StatusPotencyBp != 0 ? effect.StatusPotencyBp : recipe.DefaultPotencyBp) / 10000 : modifier.Amount;
                    if (modifier.ResolvedOperation == ModifierOperation.Multiplier) amount -= 10000;
                    var number = modifier.ResolvedOperation == ModifierOperation.Flat
                        ? Math.Abs(amount).ToString(CultureInfo.InvariantCulture)
                        : Percent(Math.Abs(amount));
                    var isIncrease = amount >= 0;
                    var verb = isIncrease ? "Increase " : "Decrease ";
                    var label = modifier.ResolvedTarget == ModifierTarget.Stat ? CombatTextCatalog.StatName(modifier.ResolvedStat) :
                        modifier.ResolvedTarget == ModifierTarget.StatBundle ? Bundle(modifier.ResolvedBundle) : null;

                    if (label != null)
                    {
                        items.Add(new PhaseItem
                        {
                            StatKey = new StatStatusGroupKey(effect.Target, omitTarget, wasCritical, chanceBp, permanent, duration, isIncrease),
                            StatLabel = label,
                            StatNumber = number
                        });
                        emittedAny = true;
                        continue;
                    }

                    string raw;
                    if (modifier.ResolvedTarget == ModifierTarget.DamageTaken)
                        raw = verb + "damage taken" + byTarget + " by " + number + turns;
                    else if (modifier.ResolvedTarget == ModifierTarget.DamageDealt)
                        raw = verb + "damage dealt" + byTarget + " by " + number + turns;
                    else if (modifier.ResolvedTarget == ModifierTarget.NormalDamageReduction)
                        raw = verb + "normal damage reduction" + forTarget + " by " + number + turns;
                    else if (modifier.ResolvedTarget == ModifierTarget.FinalDamageDealt)
                        raw = verb + "final damage dealt" + byTarget + " by " + number + turns;
                    else if (modifier.ResolvedTarget == ModifierTarget.FinalDamageTaken)
                        raw = verb + "final damage taken" + byTarget + " by " + number + turns;
                    else if (modifier.ResolvedTarget == ModifierTarget.FinalDamageReduction)
                        raw = verb + "final damage reduction" + forTarget + " by " + number + turns;
                    else return false;

                    items.Add(new PhaseItem { RawClause = WrapStatusConditionAndChance(raw, chanceBp, wasCritical) });
                    emittedAny = true;
                }

                if (elementalModifiers.Length > 0)
                {
                    var elemClause = Upper(string.Join(" and ", elementalModifiers.Select(ElementalStatusClause)) + turns);
                    items.Add(new PhaseItem { RawClause = WrapStatusConditionAndChance(elemClause, chanceBp, wasCritical) });
                    emittedAny = true;
                }
                return emittedAny;
            }

            var name = string.IsNullOrEmpty(recipe.NameKey) || recipe.NameKey.StartsWith("status.", StringComparison.Ordinal)
                ? CombatTextCatalog.Normalize(StatusVisualData.GetDisplayName(recipe.Id, recipe.Polarity))
                : recipe.NameKey;

            // Simple named status (no barrier, no elemental modifiers, no end-turn gauge loss) can group
            // with other same-timing statuses sharing target, duration, stacks, chance, and condition.
            if (recipe.BarrierCoefficientBp <= 0 && elementalModifiers.Length == 0 && recipe.EndTurnPowerGaugeLoss <= 0)
            {
                if (recipe.DebuffImmunity && string.IsNullOrWhiteSpace(name)) return false;
                var stacks = Math.Max(1, effect.StatusStackCount);
                items.Add(new PhaseItem
                {
                    NamedKey = new NamedStatusGroupKey(effect.Target, omitTarget, wasCritical, chanceBp, permanent, duration, stacks),
                    NamedStatusName = name
                });
                return true;
            }

            var clauses = new List<string>();
            if (recipe.BarrierCoefficientBp > 0)
                clauses.Add("Apply Barrier equal to " + Percent(recipe.BarrierCoefficientBp) + " of the hero's " +
                    (recipe.BarrierSourceStat == BarrierSourceStat.Defense ? "Defense" : recipe.BarrierSourceStat == BarrierSourceStat.MaxHealth ? "Max HP" : "Attack") + onTarget + turns);
            else if (recipe.DebuffImmunity && string.IsNullOrWhiteSpace(name)) return false;
            else if (elementalModifiers.Length > 0)
                clauses.Add("Apply " + (effect.StatusStackCount > 1 ? effect.StatusStackCount + " stacks of " : "") + name +
                    onTarget + ", " + string.Join(" and ", elementalModifiers.Select(ElementalStatusClause)) + turns);
            else
                clauses.Add("Apply " + (effect.StatusStackCount > 1 ? effect.StatusStackCount + " stacks of " : "") + name + onTarget + turns);

            if (recipe.EndTurnPowerGaugeLoss > 0)
                clauses.Add("Remove " + recipe.EndTurnPowerGaugeLoss + " Power Gauge orbs at each affected enemy's turn end");

            if (clauses.Count == 0) return false;
            var combined = clauses[0] + string.Concat(clauses.Skip(1).Select(c => ", then " + Lower(c)));
            items.Add(new PhaseItem { RawClause = WrapStatusConditionAndChance(combined, chanceBp, wasCritical) });
            return true;
        }

        private static string FormatNamedStatusGroup(NamedStatusGroupKey key, List<string> names)
        {
            var onTarget = key.OmitTarget ? "" : " on " + CardDescriptionText.TargetName(key.Target);
            var turns = FormatTurns(key.Permanent, key.Duration);
            var stackPrefix = key.StackCount > 1 ? key.StackCount + " stacks of " : "";
            var clause = "Apply " + stackPrefix + JoinList(names) + onTarget + turns;
            return WrapStatusConditionAndChance(clause, key.ApplyChanceBp, key.WasCritical);
        }

        private static string FormatStatStatusGroup(StatStatusGroupKey key, List<(string label, string number)> pairs)
        {
            var targetPrefix = key.OmitTarget ? "" : Possessive(CardDescriptionText.TargetName(key.Target)) + " ";
            var turns = FormatTurns(key.Permanent, key.Duration);
            var verb = key.IsIncrease ? "Increase " : "Decrease ";

            // Group stats sharing the same amount (preserving first-seen order):
            // e.g. Attack +20%, Defense +20% -> "Attack and Defense by 20%"
            // e.g. Attack +20%, Defense +30% -> "Attack by 20% and Defense by 30%"
            var amountGroups = new List<(string number, List<string> labels)>();
            foreach (var (label, number) in pairs)
            {
                var existing = amountGroups.FirstOrDefault(g => g.number == number);
                if (existing.labels != null)
                {
                    if (!existing.labels.Contains(label, StringComparer.OrdinalIgnoreCase))
                        existing.labels.Add(label);
                }
                else
                {
                    amountGroups.Add((number, new List<string> { label }));
                }
            }

            var segments = amountGroups.Select(g => JoinList(g.labels) + " by " + g.number).ToList();
            var clause = verb + targetPrefix + JoinList(segments) + turns;
            return WrapStatusConditionAndChance(clause, key.ApplyChanceBp, key.WasCritical);
        }

        private static string WrapStatusConditionAndChance(string clause, int applyChanceBp, bool wasCritical)
        {
            if (applyChanceBp < 10000)
                clause = "Has a " + Percent(applyChanceBp) + " chance to " + Lower(clause);
            if (wasCritical)
                clause = "On a critical hit, " + Lower(clause);
            return clause;
        }

        private static string FormatTurns(bool permanent, int duration) =>
            permanent ? "" : " for " + duration + (duration == 1 ? " turn" : " turns");

        private static string JoinList(IReadOnlyList<string> values)
        {
            if (values == null || values.Count == 0) return string.Empty;
            if (values.Count == 1) return values[0];
            if (values.Count == 2) return values[0] + " and " + values[1];
            return string.Join(", ", values.Take(values.Count - 1)) + " and " + values[values.Count - 1];
        }

        private static string Describe(EffectOperationDefinition effect)
        {
            var target = CardDescriptionText.TargetName(effect.Target);
            switch (effect.Kind)
            {
                case EffectKind.Damage: return CardDescriptionText.DamageSentence(effect);
                case EffectKind.Cleanse: case EffectKind.RemoveDebuffs: return "Remove Debuffs from " + target;
                case EffectKind.RemoveBuffs: return "Remove Buffs from " + target;
                case EffectKind.RemoveStance: return "Cancel Stances on " + target;
                case EffectKind.ChangePowerGauge:
                    var gauge = Math.Abs((long)effect.PowerGaugeAmount);
                    return (effect.PowerGaugeAmount >= 0 ? "Increase " : "Decrease ") + Possessive(target) + " Power Gauge by " + gauge + (gauge == 1 ? " orb" : " orbs");
                case EffectKind.ModifyCardRank:
                    var ranks = effect.Magnitude == 0 ? 1 : effect.Magnitude;
                    return (ranks > 0 ? "Increase" : "Decrease") + " the ranks of " + Possessive(target) + " skill cards by " + Math.Abs((long)ranks);
                case EffectKind.Heal: return Heal(effect, target);
                default: return null;
            }
        }

        private static string Heal(EffectOperationDefinition effect, string target)
        {
            var value = effect.HealValue?.IsConfigured == true ? effect.HealValue : null;
            if (value == null) return "Heal " + target + " for " + Percent(effect.HealCoefficientBp) + " of the hero's " + CombatTextCatalog.StatName(effect.HealScalingStat);
            if (value.Source == EffectValueSource.Fixed)
                return "Heal " + target + " for " + ((long)value.FixedAmount * value.CoefficientBp / 10000).ToString(CultureInfo.InvariantCulture) + " HP";
            var basis = value.Source switch
            {
                EffectValueSource.SourceAttack => "the hero's Attack",
                EffectValueSource.TargetMaxHealth => "their Max HP",
                EffectValueSource.TargetMissingHealth => "their missing HP",
                EffectValueSource.ActualHealthDamage => "damage dealt",
                EffectValueSource.ActualShieldDamage => "damage dealt to shields", _ => null
            };
            return basis == null ? null : "Heal " + target + " for " + Percent(value.CoefficientBp) + " of " + basis;
        }

        private static bool IsEmptyHeal(EffectOperationDefinition effect) => effect.HealValue?.IsConfigured != true
            ? effect.HealCoefficientBp == 0 : effect.HealValue.CoefficientBp == 0 ||
                effect.HealValue.Source == EffectValueSource.Fixed && effect.HealValue.FixedAmount == 0;

        private static string ElementalStatusClause(ElementalModifierDefinition modifier)
        {
            var clauses = new List<string>();
            var element = modifier.Element.ToString();
            if (modifier.DamageDealtBp != 0)
                clauses.Add((modifier.DamageDealtBp > 0 ? "increasing " : "decreasing ") + element +
                    " damage dealt by " + Percent(Math.Abs((long)modifier.DamageDealtBp)));
            if (modifier.ResistanceBp != 0)
                clauses.Add((modifier.ResistanceBp < 0 ? "increasing " : "decreasing ") + element +
                    " damage taken by " + Percent(Math.Abs((long)modifier.ResistanceBp)));
            return string.Join(" and ", clauses);
        }

        private static string Bundle(StatBundleKind bundle) => bundle switch
        {
            StatBundleKind.BasicStats => "Basic Stats", StatBundleKind.AttackRelated => "Attack-related stats",
            StatBundleKind.DefenseRelated => "Defense-related stats", StatBundleKind.HpRelated => "HP-related stats",
            StatBundleKind.AllStats => "All Stats", _ => "Stats"
        };
        private static string Possessive(string target) => target == "the hero" ? "the hero's" : target.EndsWith("s", StringComparison.Ordinal) ? target + "'" : target + "'s";
        private static string Lower(string text) => string.IsNullOrEmpty(text) ? text : char.ToLowerInvariant(text[0]) + text.Substring(1);
        private static string Upper(string text) => string.IsNullOrEmpty(text) ? text : char.ToUpperInvariant(text[0]) + text.Substring(1);
        private static string Percent(long value) => (value / 100d).ToString("0.##", CultureInfo.InvariantCulture) + "%";
    }
}
