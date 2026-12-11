using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Run
{
    public static class DungeonAvailability
    {
        public static bool HasEnemyRoster(DungeonProfile profile, IReadOnlyList<CharacterDefinition> catalog)
        {
            return profile != null && catalog != null &&
                RouteGenerator.CanBuildEnemyTeam(profile, RouteGenerator.EligibleCandidates(profile, catalog));
        }

        public static List<int> Phases(string seriesId, IReadOnlyList<CharacterDefinition> catalog)
        {
            var values = new List<int>();
            for (var phase = 1; phase <= DungeonProfile.PhaseNames.Length; phase++)
                if (HasEnemyRoster(DungeonProfile.Filtered(seriesId, phase, 4), catalog)) values.Add(phase);
            return values;
        }

        public static List<int> SubPhases(string seriesId, int phase, IReadOnlyList<CharacterDefinition> catalog)
        {
            var values = new List<int>();
            for (var sub = 0; sub < DungeonProfile.SubPhaseNames.Length; sub++)
                if (HasEnemyRoster(DungeonProfile.Filtered(seriesId, phase, sub), catalog)) values.Add(sub);
            return values;
        }
    }
}
