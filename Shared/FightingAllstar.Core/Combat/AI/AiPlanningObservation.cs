using System;
using System.Collections.Generic;
using System.Linq;

namespace FightingAllstar.Core.Combat.AI
{
    /// <summary>Detached planning inputs and public facts from resolved actions.</summary>
    public static class AiPlanningObservation
    {
        public static BattleState Create(BattleState source)
        {
            if (source == null) return null;
            var copy = new BattleState {
                MatchId = source.MatchId, Revision = source.Revision, TurnNumber = source.TurnNumber,
                CompletedTurnCount = source.CompletedTurnCount, ActingSide = source.ActingSide,
                Phase = source.Phase, ActionBudget = source.ActionBudget, Mode = source.Mode,
                IsTraining = source.IsTraining, Winner = source.Winner, IsDraw = source.IsDraw,
                EntitySequence = source.EntitySequence, EntityTurnOccurrence = source.EntityTurnOccurrence,
                ElementalSchemaVersion = source.ElementalSchemaVersion, ElementalRules = source.ElementalRules?.Clone(),
                // Forecast events start at one and must not reuse an active authority status ID.
                ForecastStatusPrefix = (source.ForecastStatusPrefix ?? source.MatchId + ":forecast-status:") +
                    source.Revision + ":" + source.ActingSide + ":",
                RngState = 0xA0761D6478BD642FUL, CardRngState = 0xE7037ED1A0B428DBUL
            };
            foreach (var side in new[] { TeamSide.Player, TeamSide.Opponent })
            {
                var original = source.Team(side);
                var team = copy.Team(side);
                var ownSide = side == source.ActingSide;
                team.ElementalReactionsEnabled = original.ElementalReactionsEnabled;
                team.HandCapacity = original.HandCapacity;
                team.TrainingDeck = original.TrainingDeck;
                team.DeployReserveAfterDefeat = original.DeployReserveAfterDefeat;
                team.Fighters = ownSide
                    ? original.Fighters.Select(fighter => fighter.Clone()).ToList()
                    : original.Fighters.Select(CopyPublicFighter).ToList();
                if (ownSide)
                {
                    team.Hand = original.Hand.Select(c => c.Clone()).ToList();
                    team.NextCardSequence = original.NextCardSequence;
                }
            }
            NormalizeStatusOrder(copy);
            ApplyObservedVariants(copy.OtherTeam(copy.ActingSide), source.Events);
            if (source.RunBoons != null) copy.RunBoons = source.RunBoons.Select(boon => boon.Clone()).ToList();
            copy.ActivePassiveAuras.AddRange(source.ActivePassiveAuras);
            if (source.PassiveActivations != null)
            {
                var ownFighters = copy.Team(copy.ActingSide).Fighters;
                copy.PassiveActivations = source.PassiveActivations
                    .Where(receipt => receipt?.Key != null && ownFighters.Exists(fighter =>
                        receipt.Key.StartsWith(fighter.Id + "\0", StringComparison.Ordinal)))
                    .Select(receipt => receipt.Clone()).ToList();
            }
            if (source.Entities != null) copy.Entities = source.Entities.Where(e => e != null).Select(e => e.Clone()).ToList();
            return copy;
        }

        private static FighterState CopyPublicFighter(FighterState fighter) => new FighterState
        {
            Id = fighter.Id, Side = fighter.Side, Definition = fighter.Definition?.Clone(),
            TeamIndex = fighter.TeamIndex, FormationSlot = fighter.FormationSlot, IsReserve = fighter.IsReserve,
            IsAlive = fighter.IsAlive, Health = fighter.Health, Shield = fighter.Shield,
            PowerGauge = fighter.PowerGauge, PowerGaugeRemainderBp = fighter.PowerGaugeRemainderBp,
            PowerGaugeDisabled = fighter.PowerGaugeDisabled, CannotDie = fighter.CannotDie,
            ConstellationTier = fighter.ConstellationTier, Level = fighter.Level,
            OwnerTurnsCompleted = fighter.OwnerTurnsCompleted,
            FreezeRecoveryUntilOwnerTurn = StatusSystem.IsFreezeRecoveryActive(fighter) ? fighter.OwnerTurnsCompleted + 1 : 0,
            Statuses = fighter.Statuses?.Clone() ?? new StatusContainer(),
            ElementStatuses = fighter.ElementStatuses?.Clone() ?? new ElementStatusContainer(),
            PassiveContributions = fighter.PassiveContributions.Select(contribution => contribution.Clone()).ToList()
        };

        private static void NormalizeStatusOrder(BattleState observation)
        {
            var statuses = observation.Player.Fighters.Concat(observation.Opponent.Fighters)
                .SelectMany(fighter => fighter.Statuses.Instances).ToList();
            if (statuses.Count == 0) return;

            // Search emits a fresh event stream. Earlier statuses must still predate its first event.
            long latest = Math.Max(0, statuses.Max(status => Math.Max(status.AppliedOrder, status.LastAppliedOrder)));
            foreach (var status in statuses)
            {
                status.AppliedOrder -= latest;
                status.LastAppliedOrder -= latest;
            }
        }

        private static void ApplyObservedVariants(BattleTeamState opposingTeam, List<BattleEvent> events)
        {
            if (events == null) return;
            var latestByFighter = new Dictionary<(string Fighter, string Ability), bool>();
            foreach (var item in events)
            {
                if (item == null || item.Kind != BattleEventKind.AbilityVariantChanged ||
                    string.IsNullOrEmpty(item.SourceId) || string.IsNullOrEmpty(item.Message)) continue;
                var suffix = item.Amount > 0 ? " unlocked." : " relocked.";
                if (item.Message.EndsWith(suffix, StringComparison.Ordinal))
                    latestByFighter[(item.SourceId, item.Message.Substring(0, item.Message.Length - suffix.Length))] = item.Amount > 0;
            }
            foreach (var fighter in opposingTeam.Fighters)
            {
                if (fighter.Definition?.Skills == null) continue;
                foreach (var skill in fighter.Definition.Skills)
                {
                    if (skill?.Variants == null) continue;
                    foreach (var variant in skill.Variants)
                    {
                        if (variant != null && latestByFighter.TryGetValue((fighter.Id, skill.Id + "/" + variant.Id), out var unlocked))
                            fighter.AbilityVariants.Add(new AbilityVariantState { SkillId = skill.Id, VariantId = variant.Id, Unlocked = unlocked });
                    }
                }
            }
        }
    }
}
