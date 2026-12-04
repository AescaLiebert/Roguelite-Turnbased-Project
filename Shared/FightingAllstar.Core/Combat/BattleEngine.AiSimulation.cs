namespace FightingAllstar.Core.Combat
{
    public static partial class BattleEngine
    {
        private static string NextStatusInstanceId(BattleState state) =>
            (state.ForecastStatusPrefix ?? state.MatchId + ":status:") + (state.Events.Count + 1);

        // AI callers supply detached observations. The same plan validation and action loop
        // drive both these forecasts and authoritative resolution.
        internal static bool TrySimulateAiPrefix(BattleState observation, TurnPlan plan, ulong combatSeed,
            out BattleState outcome, out string error)
        {
            outcome = null;
            if (!TryPrepareAiSimulation(ref observation, out error)) return false;
            return TrySimulatePreparedAiPlan(observation, plan, combatSeed, 0xE7037ED1A0B428DBUL,
                false, out outcome, out error);
        }

        internal static bool TryPrepareAiSimulation(ref BattleState observation, out string error)
        {
            if (observation != null) return TryPreparePlanState(ref observation, out error);
            error = "Battle observation is missing.";
            return false;
        }

        internal static bool TrySimulatePreparedAiPlan(BattleState observation, TurnPlan plan, ulong combatSeed,
            ulong cardSeed, bool completeTurn, out BattleState outcome, out string error)
        {
            try
            {
                return TryExecutePreparedPlan(observation, plan, out outcome, out error, completeTurn, combatSeed, cardSeed);
            }
            catch (PassiveExecutionException exception)
            {
                outcome = null;
                error = "Rule resolution rejected the forecast: " + exception.Message;
                return false;
            }
        }
    }
}
