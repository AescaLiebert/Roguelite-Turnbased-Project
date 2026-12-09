using System;
using System.Collections.Generic;
using UnityEngine;

namespace FightingAllstar.Runtime.MlAgents
{
    [Serializable]
    public sealed class ManualTeamFormation
    {
        public string TeamName;
        [Tooltip("Check to temporarily skip this manual team without deleting it.")]
        public bool Disabled;
        public CharacterObject Active1;
        public CharacterObject Active2;
        public CharacterObject Active3;
        public CharacterObject Reserve;
        [TextArea(1, 2)] public string Notes;

        public bool IsEnabled => !Disabled;

        public string[] ToDefinitionIds() => new[]
        {
            Active1 != null ? Active1.DefinitionId : null,
            Active2 != null ? Active2.DefinitionId : null,
            Active3 != null ? Active3.DefinitionId : null,
            Reserve != null ? Reserve.DefinitionId : null
        };

        public bool HasAnyFighterAssigned() =>
            Active1 != null || Active2 != null || Active3 != null || Reserve != null;
    }

    /// <summary>
    /// Persistent ScriptableObject registry of manually curated META team formations.
    /// MlAgentsTrainingCoordinator checks this registry FIRST before generating any candidate teams,
    /// automatically filtering to teams whose 4 fighters are eligible in the active Series/Phase/Sub-Phase.
    /// </summary>
    [CreateAssetMenu(fileName = "ManualMetaTeamRegistry", menuName = "Fighting Allstar/META/Manual Team Registry")]
    public sealed class ManualMetaTeamRegistrySO : ScriptableObject
    {
        [Tooltip("Manual 4-fighter teams checked and injected first before candidate team generation. Teams with fighters from future phases are automatically skipped for earlier phases.")]
        [SerializeField] private List<ManualTeamFormation> teams = new List<ManualTeamFormation>();

        public IReadOnlyList<ManualTeamFormation> Teams => teams;

        public List<ManualTeamFormation> EditableTeams => teams;
    }
}
