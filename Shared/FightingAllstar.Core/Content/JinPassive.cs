using System.Collections.Generic;

namespace FightingAllstar.Core.Content
{
    /// <summary>Explicit authoring upgrade for Jin's once-per-battle turn-start gauge copy.</summary>
    public static class JinPassive
    {
        public const string CharacterId = "fighter.pre-release.jin";
        public const string GaugeRuleId = CharacterId + ".opening-gauge";

        public static void Upgrade(CharacterDefinition character)
        {
            if (character?.Id != CharacterId) return;
            character.Passive ??= new PassiveDefinition { Id = CharacterId + ".passive" };
            character.Passive.Reactions.RemoveAll(r => r.Id == GaugeRuleId);
            character.Passive.Reactions.Insert(0, new PassiveReactionDefinition {
                Id = GaugeRuleId, ExecutionVersion = 1, Trigger = PassiveEventKind.TeamTurnStarted,
                Gate = new PassiveGate { Presence = PassivePresence.LivingActive },
                OwnTeamTurnOnly = true, ActorRelation = PassiveRelation.Any, TargetRelation = PassiveRelation.Any,
                LimitScope = PassiveLimitScope.Battle, MaximumActivations = 1,
                Commands = new List<PassiveCommandDefinition> { new PassiveCommandDefinition {
                    Kind = PassiveCommandKind.ChangePowerGauge, ValueSource = PassiveValueSource.HighestActiveGauge, Amount = 1 } } });
            character.ReviewNotes.RemoveAll(n => n.Contains("highest gauge") || n.StartsWith("Jin gauge:"));
            character.ReviewNotes.Add("Jin gauge: once per battle, at the start of his team's turn while on field, Jin gains gauge equal to the highest whole gauge held by any living on-field fighter on either team, including himself. Reserves and defeated fighters are excluded. This adds gauge up to the normal five-point cap and does not drain another fighter. Other passive clauses remain unchanged.");
        }
    }
}
