using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    public static partial class BattleEngine
    {
        private static void ApplyLateGameWarningIfNeeded(BattleState state, TeamSide side)
        {
            if (!LateGamePunishmentRules.IsWarningTurnStart(state)) return;
            AddEvent(state, BattleEventKind.LateGameWarning, side.ToString(), null, null, 0,
                "Turn 10 Warning: Late Game Punishment activates this turn end!");
            state.Events[state.Events.Count - 1].HitIndex = LateGamePunishmentRules.WarningRound;
        }

        private static void ApplyLateGamePunishment(BattleState state, BattleTeamState team)
        {
            if (state == null || team == null || state.IsTraining) return;
            var percent = LateGamePunishmentRules.GetDamagePercent(state);
            if (percent <= 0) return;

            var active = team.LivingActive();
            if (active.Count == 0) return;

            var round = LateGamePunishmentRules.GetRoundNumber(state.CompletedTurnCount);
            var rootActionId = "system:late-game-punishment:" + round + ":" + team.Side;
            var batchId = state.Events.Count == 0 ? 1L : state.Events[state.Events.Count - 1].Id + 1L;

            foreach (var fighter in active)
            {
                if (fighter == null || !fighter.IsAlive || fighter.Health <= 1) continue;
                var rawAmount = LateGamePunishmentRules.CalculateRawDamage(fighter.Health, percent);
                if (rawAmount <= 0) continue;

                var policy = LateGamePunishmentRules.CreateDamagePolicy(fighter);
                var result = new DamageResult
                {
                    FormulaDamage = rawAmount,
                    CalculatedDamage = rawAmount,
                    AllocationSurviveAtOne = true
                };

                // Constructs absorb first; Immunity, DEF/RES, Damage Reduction, and Caps are all bypassed.
                var entityEventStart = state.Events.Count;
                result.ConstructAbsorbed = BattleEntitySystem.Absorb(state, null, fighter, rawAmount,
                    rootActionId, policy.ShieldEfficiencyBp);
                for (var i = entityEventStart; i < state.Events.Count; i++)
                    state.Events[i].ImpactBatchId = batchId;

                DamageResolver.Allocate(result, policy, fighter.Health, fighter.Shield);

                if (!fighter.CannotDie) fighter.Health = result.RemainingHealth;
                fighter.Shield = result.RemainingShield;
                var barrierBroken = ConsumeBarrierShield(fighter, result.ShieldLost);

                AddEvent(state, BattleEventKind.DamageApplied, null, fighter.Id, null, result.CalculatedDamage,
                    "Late Game Punishment (" + percent + "% Current HP)");
                var damageEvent = state.Events[state.Events.Count - 1];
                damageEvent.RootActionId = rootActionId;
                damageEvent.ImpactBatchId = batchId;
                damageEvent.DamageFamily = DamageFamily.Destructive;
                damageEvent.DamageOrigin = ElementalDamageOrigin.SystemPunishment;
                damageEvent.FormulaDamage = result.FormulaDamage;
                damageEvent.ConstructAbsorbed = result.ConstructAbsorbed;
                damageEvent.ShieldLost = result.ShieldLost;
                damageEvent.HealthLost = fighter.CannotDie ? 0 : result.HealthLost;
                damageEvent.HealthAfter = fighter.Health;
                damageEvent.ShieldAfter = fighter.Shield;
                damageEvent.ShieldChanged = result.ShieldLost > 0;
                damageEvent.HasHitReaction = true;
                damageEvent.Reaction = HitReaction.Hit;
                if (barrierBroken)
                    damageEvent.StatusesAfter = fighter.Statuses.Instances.ConvertAll(s => s.Clone());
            }
        }
    }
}
