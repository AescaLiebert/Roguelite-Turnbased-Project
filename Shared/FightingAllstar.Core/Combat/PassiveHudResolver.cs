using System;
using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    /// <summary>One vertical side-slot passive indicator (icon + accent tint + numeric amount).</summary>
    [Serializable]
    public sealed class PassiveSideIndicator
    {
        public string Key;
        public string RecipeId;
        public string Label;
        public string IconKey;
        public string ColorHex;
        public int Amount;
        public int MaxAmount;
        public bool ShowAmountLabel = true;
        public bool ShowWhenZero;
        public int SortOrder;
    }

    /// <summary>One upper horizontal slider bar indicator rendered on top of the fighter's StatusContainer.</summary>
    [Serializable]
    public sealed class PassiveUpperBarIndicator
    {
        public string Key;
        public string RecipeId;
        public string Label;
        public string ColorHex;
        public int CurrentValue;
        public int MaxValue;
        public float Ratio;
        public int SortOrder;
    }

    /// <summary>Snapshot of all Side and Upper unique passive HUD elements for a fighter.</summary>
    [Serializable]
    public sealed class PassiveHudSnapshot
    {
        public List<PassiveSideIndicator> SideIndicators = new List<PassiveSideIndicator>();
        public List<PassiveUpperBarIndicator> UpperBars = new List<PassiveUpperBarIndicator>();
    }

    /// <summary>
    /// Data-driven resolver that maps declarative passive policies and status HUD presentations
    /// into Side (vertical) and Upper (slider) HUD slots without character-specific hardcoding.
    /// </summary>
    public static class PassiveHudResolver
    {
        public const string AttackColorHex = "#EF4444";  // Red = ATK
        public const string DefenseColorHex = "#EAB308"; // Yellow = DEF
        public const string HealthColorHex = "#22C55E";  // Green = HP

        public const string AttackIconKey = "icon_buff_atk_add";
        public const string DefenseIconKey = "icon_buff_def_add";
        public const string HealthIconKey = "icon_buff_hp_inc_per";

        public static bool ShouldDisplayInMainStatusPanel(FighterState fighter, StatusInstance status)
        {
            var recipe = status?.Recipe;
            if (recipe == null) return false;
            if (recipe.DurationClock == StatusDurationClock.ActionEnd) return false;
            if (recipe.HudPresentation != null && recipe.HudPresentation.Zone != PassiveHudZone.Standard)
                return false;
            // Legacy serialized redistribution markers stay hidden when the redistribution policy owns SideVertical display.
            if (string.Equals(status.RecipeId, "status.buff.doa-stat", StringComparison.OrdinalIgnoreCase) &&
                HasSideRedistributionPolicy(fighter))
                return false;
            return true;
        }

        public static PassiveHudSnapshot Build(FighterState fighter)
        {
            var snapshot = new PassiveHudSnapshot();
            if (fighter == null || !fighter.IsAlive || fighter.Health <= 0 || fighter.IsReserve)
                return snapshot;

            AppendPolicyIndicators(fighter, snapshot);
            AppendStatusIndicators(fighter, snapshot);

            snapshot.SideIndicators.Sort((a, b) =>
                a.SortOrder != b.SortOrder
                    ? a.SortOrder.CompareTo(b.SortOrder)
                    : StringComparer.Ordinal.Compare(a.Key, b.Key));
            snapshot.UpperBars.Sort((a, b) =>
                a.SortOrder != b.SortOrder
                    ? a.SortOrder.CompareTo(b.SortOrder)
                    : StringComparer.Ordinal.Compare(a.Key, b.Key));

            return snapshot;
        }

        private static bool HasSideRedistributionPolicy(FighterState fighter)
        {
            var policies = fighter?.Definition?.Passive?.Policies;
            if (policies == null) return false;
            for (var i = 0; i < policies.Count; i++)
            {
                var p = policies[i];
                if (p != null && p.Kind == CombatPolicyKind.BasicStatRedistribution &&
                    p.RedistributionHudZone == PassiveHudZone.SideVertical)
                    return true;
            }
            return false;
        }

        private static void AppendPolicyIndicators(FighterState fighter, PassiveHudSnapshot snapshot)
        {
            var policies = fighter.Definition?.Passive?.Policies;
            if (policies == null || policies.Count == 0) return;

            var passiveId = fighter.Definition.Passive?.Id ?? fighter.Id;
            for (var i = 0; i < policies.Count; i++)
            {
                var policy = policies[i];
                if (policy == null || policy.Kind != CombatPolicyKind.BasicStatRedistribution) continue;
                if (policy.RedistributionHudZone != PassiveHudZone.SideVertical) continue;

                var stepBp = Math.Max(1, policy.RedistributionStackBonusBp);
                var budget = Math.Max(1, policy.RedistributionStackBudget);
                var policyId = policy.Id ?? "basic-stat-redistribution";
                var ruleId = passiveId + ":" + policyId;

                var atkStacks = 0;
                var defStacks = 0;
                var hpStacks = 0;
                var foundAnyContribution = false;

                if (fighter.PassiveContributions != null)
                {
                    for (var c = 0; c < fighter.PassiveContributions.Count; c++)
                    {
                        var contrib = fighter.PassiveContributions[c];
                        if (contrib == null || contrib.OwnerId != fighter.Id || contrib.RuleId != ruleId) continue;
                        var mod = contrib.Modifier;
                        if (mod == null || mod.ResolvedTarget != ModifierTarget.Stat) continue;
                        var units = Math.Max(0, (int)Math.Round(mod.Amount / (double)stepBp));
                        switch (mod.ResolvedStat)
                        {
                            case StatId.Attack: atkStacks += units; foundAnyContribution = true; break;
                            case StatId.Defense: defStacks += units; foundAnyContribution = true; break;
                            case StatId.MaxHealth: hpStacks += units; foundAnyContribution = true; break;
                        }
                    }
                }

                if (!foundAnyContribution)
                {
                    // Initial balanced distribution before first passive refresh (e.g. 1 ATK / 1 DEF / 1 HP for budget 3).
                    for (var s = 0; s < budget; s++)
                    {
                        var slot = s % 3;
                        if (slot == 0) atkStacks++;
                        else if (slot == 1) defStacks++;
                        else hpStacks++;
                    }
                }

                var baseOrder = i * 10;
                snapshot.SideIndicators.Add(new PassiveSideIndicator
                {
                    Key = policyId + ":atk",
                    Label = "ATK",
                    IconKey = AttackIconKey,
                    ColorHex = AttackColorHex,
                    Amount = atkStacks,
                    MaxAmount = budget,
                    ShowAmountLabel = true,
                    ShowWhenZero = true,
                    SortOrder = baseOrder
                });
                snapshot.SideIndicators.Add(new PassiveSideIndicator
                {
                    Key = policyId + ":def",
                    Label = "DEF",
                    IconKey = DefenseIconKey,
                    ColorHex = DefenseColorHex,
                    Amount = defStacks,
                    MaxAmount = budget,
                    ShowAmountLabel = true,
                    ShowWhenZero = true,
                    SortOrder = baseOrder + 1
                });
                snapshot.SideIndicators.Add(new PassiveSideIndicator
                {
                    Key = policyId + ":hp",
                    Label = "HP",
                    IconKey = HealthIconKey,
                    ColorHex = HealthColorHex,
                    Amount = hpStacks,
                    MaxAmount = budget,
                    ShowAmountLabel = true,
                    ShowWhenZero = true,
                    SortOrder = baseOrder + 2
                });
            }
        }

        private static void AppendStatusIndicators(FighterState fighter, PassiveHudSnapshot snapshot)
        {
            var instances = fighter.Statuses?.Instances;
            if (instances == null || instances.Count == 0) return;

            var seenKeys = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < instances.Count; i++)
            {
                var status = instances[i];
                var pres = status?.Recipe?.HudPresentation;
                if (pres == null || pres.Zone == PassiveHudZone.Standard || pres.Zone == PassiveHudZone.Hidden)
                    continue;

                var recipeId = status.RecipeId ?? status.Recipe.Id ?? string.Empty;
                var key = !string.IsNullOrEmpty(pres.CounterKey)
                    ? recipeId + ":" + pres.CounterKey
                    : (!string.IsNullOrEmpty(status.InstanceId) ? status.InstanceId : recipeId);
                if (!seenKeys.Add(key)) continue;

                var current = !string.IsNullOrEmpty(pres.CounterKey)
                    ? CharacterPassiveRuntime.Counter(fighter, pres.CounterKey)
                    : Math.Max(1, status.StackCount);
                var max = pres.ResolveMaxValue(fighter.Level);

                if (pres.Zone == PassiveHudZone.SideVertical)
                {
                    if (current <= 0 && !pres.ShowWhenZero) continue;
                    snapshot.SideIndicators.Add(new PassiveSideIndicator
                    {
                        Key = key,
                        RecipeId = recipeId,
                        Label = status.Recipe.NameKey,
                        IconKey = pres.IconKey,
                        ColorHex = pres.ColorHex,
                        Amount = current,
                        MaxAmount = max,
                        ShowAmountLabel = pres.ShowAmountLabel,
                        ShowWhenZero = pres.ShowWhenZero,
                        SortOrder = 100 + pres.SortOrder
                    });
                }
                else if (pres.Zone == PassiveHudZone.UpperSlider)
                {
                    var safeMax = Math.Max(1, max > 0 ? max : 1);
                    var clamped = Math.Max(0, Math.Min(safeMax, current));
                    snapshot.UpperBars.Add(new PassiveUpperBarIndicator
                    {
                        Key = key,
                        RecipeId = recipeId,
                        Label = status.Recipe.NameKey,
                        ColorHex = string.IsNullOrWhiteSpace(pres.ColorHex) ? "#E11D48" : pres.ColorHex,
                        CurrentValue = clamped,
                        MaxValue = safeMax,
                        Ratio = clamped / (float)safeMax,
                        SortOrder = pres.SortOrder
                    });
                }
            }
        }
    }
}
