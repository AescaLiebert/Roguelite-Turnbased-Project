using System;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    /// <summary>
    /// Deterministic rules for Late Game Punishment.
    /// Round 10 start triggers a one-time warning; Round 10+ inflicts escalating System Damage at each
    /// acting team's turn end (10% of current HP at Round 10 end, +10% per round up to 99% max).
    /// </summary>
    public static class LateGamePunishmentRules
    {
        public const int WarningRound = 10;
        public const int StartRound = 10;
        public const int StepPercent = 10;
        public const int MaxPercent = 99;

        /// <summary>Symmetric 1-based round number across both teams regardless of who went first.</summary>
        public static int GetRoundNumber(int completedTurnCount) =>
            Math.Max(0, completedTurnCount) / 2 + 1;

        /// <summary>True once at the beginning of Round 10 (the first-acting side's 10th turn).</summary>
        public static bool IsWarningTurnStart(BattleState state) =>
            state != null && !state.IsTraining && state.CompletedTurnCount == (WarningRound - 1) * 2;

        /// <summary>True from Round 10 onward in non-training battles.</summary>
        public static bool IsLateGamePhase(BattleState state) =>
            state != null && !state.IsTraining && GetRoundNumber(state.CompletedTurnCount) >= WarningRound;

        /// <summary>Current HP percentage (0, 10..90, 99) inflicted at turn start.</summary>
        public static int GetDamagePercent(BattleState state)
        {
            if (state == null || state.IsTraining) return 0;
            return GetDamagePercentForRound(GetRoundNumber(state.CompletedTurnCount));
        }

        public static int GetDamagePercentForRound(int roundNumber)
        {
            if (roundNumber < StartRound) return 0;
            var escalationTurns = roundNumber - (StartRound - 1);
            return Math.Min(MaxPercent, escalationTurns * StepPercent);
        }

        /// <summary>
        /// Computes raw system punishment damage from current HP.
        /// Leaves fighters at 1 HP minimum; a fighter already at 1 HP takes 0 damage.
        /// </summary>
        public static int CalculateRawDamage(int currentHealth, int percent)
        {
            if (currentHealth <= 1 || percent <= 0) return 0;
            var clampedPercent = Math.Min(MaxPercent, percent);
            var scaled = (int)Math.Min(int.MaxValue, (long)currentHealth * clampedPercent / 100L);
            return Math.Max(1, Math.Min(currentHealth - 1, scaled));
        }

        /// <summary>
        /// System Damage policy: ignores Immunity, DEF, Resistance, Damage Taken/Reduction, and Damage Caps,
        /// while allowing Constructs and Shields to absorb before HP and guaranteeing at least 1 HP survives.
        /// </summary>
        public static DamagePolicy CreateDamagePolicy(FighterState target) => new DamagePolicy
        {
            Family = DamageFamily.Destructive,
            ShieldEfficiencyBp = StatusSystem.GetShieldEfficiencyBp(target),
            BypassDefense = true,
            BypassResistance = true,
            BypassGenericReduction = true,
            BypassDamageCap = true,
            BypassIncomingCap = true,
            BypassShield = false,
            BypassConstruct = false,
            BypassSurviveAtOne = false,
            CannotCrit = true,
            CannotBlock = true
        };
    }
}
