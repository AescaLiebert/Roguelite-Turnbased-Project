using System.Collections.Generic;
using System.Linq;

namespace FightingAllstar.Core.Content
{
    public static class TeamIdentityRules
    {
        public const string FamilyConflictMessage = "Only one version of the same character can be on a team.";

        public static (bool HasFamily, string Id) Identity(string definitionId, string familyId) =>
            string.IsNullOrWhiteSpace(familyId) ? (false, definitionId) : (true, familyId);

        public static (bool HasFamily, string Id) Identity(CharacterDefinition character) =>
            Identity(character.Id, character.FamilyId);

        public static bool HasUniqueCharacters(IEnumerable<CharacterDefinition> team)
        {
            var seen = new HashSet<(bool HasFamily, string Id)>();
            return team.All(character => character != null && seen.Add(Identity(character)));
        }
    }
}
