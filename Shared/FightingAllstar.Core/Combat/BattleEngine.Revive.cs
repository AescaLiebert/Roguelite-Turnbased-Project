using System;
using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    public static partial class BattleEngine
    {
        private static void ApplyGrantRevive(FighterState target, EffectOperationDefinition effect, DeterministicRandom rng)
        {
            var recipe = effect?.ReviveRecipe;
            if (recipe == null || target == null || !target.IsAlive || target.Health <= 0) return;

            var chanceBp = Math.Max(0, Math.Min(10000, effect.StatusApplyChanceBp));
            if (chanceBp <= 0) return;
            if (chanceBp < 10000 && rng != null && rng.Next(10000) >= chanceBp) return;

            var reviveId = string.IsNullOrWhiteSpace(recipe.Id) ? (effect.Id ?? "revive") : recipe.Id;
            var maxTriggers = Math.Max(1, recipe.MaxTriggersPerBattle);
            if (target.GetReviveUsageCount(reviveId) >= maxTriggers) return;

            if (target.PendingRevive != null &&
                string.Equals(target.PendingRevive.SourceId, reviveId, StringComparison.Ordinal))
                return;

            target.PendingRevive = new PendingReviveState
            {
                SourceId = reviveId,
                VfxKey = string.IsNullOrWhiteSpace(recipe.VfxKey)
                    ? ReviveEffectRecipe.DefaultGoldenWingsVfxKey
                    : recipe.VfxKey,
                ReviveHealthBp = Math.Max(1, Math.Min(10000, recipe.HealthBp)),
                ResetToInitialFieldEntry = recipe.ResetToInitialFieldEntry,
                Triggered = false,
                OriginalFormationSlot = target.FormationSlot
            };
        }

        private static void MarkTriggeredReviveAndClearDefeatedState(FighterState target)
        {
            if (target == null) return;
            if (target.PendingRevive != null && !target.PendingRevive.Triggered)
            {
                target.PendingRevive.Triggered = true;
                target.PendingRevive.OriginalFormationSlot = target.FormationSlot;
            }
            target.Shield = 0;
            target.PowerGauge = 0;
            target.PowerGaugeRemainderBp = 0;
            target.Statuses?.Instances.Clear();
            target.ElementStatuses?.Instances.Clear();
            target.ElementStatuses?.ReactionStatuses.Clear();
            target.PassiveContributions?.Clear();
            target.PassiveImmuneStatusTags?.Clear();
            target.PassiveCounters?.Clear();
            target.TurnAttackContacts?.Clear();
        }

        /// <summary>
        /// Resolves any fighters whose revive aura was triggered upon death, right before Draft mode
        /// and before a SUB fighter can occupy their original slot.
        /// </summary>
        private static bool ResolvePendingRevives(BattleState state, BattleTeamState team, HashSet<string> revivedFighterIds = null)
        {
            if (state == null || team?.Fighters == null) return false;
            var candidates = team.Fighters.FindAll(f => f != null && f.HasTriggeredRevive);
            if (candidates.Count == 0) return false;

            candidates.Sort((a, b) => a.PendingRevive.OriginalFormationSlot != b.PendingRevive.OriginalFormationSlot
                ? a.PendingRevive.OriginalFormationSlot.CompareTo(b.PendingRevive.OriginalFormationSlot)
                : a.TeamIndex.CompareTo(b.TeamIndex));

            foreach (var fighter in candidates)
            {
                revivedFighterIds?.Add(fighter.Id);
                var revive = fighter.PendingRevive;
                fighter.PendingRevive = null;
                fighter.IncrementReviveUsage(revive.SourceId);

                // Clean slate: treat as freshly entering the field in the original slot with no buffs or debuffs.
                fighter.IsAlive = true;
                fighter.IsReserve = false;
                fighter.FormationSlot = revive.OriginalFormationSlot;
                fighter.Shield = 0;
                fighter.PowerGauge = 0;
                fighter.PowerGaugeRemainderBp = 0;
                fighter.PowerGaugeDisabled = false;
                fighter.FreezeRecoveryUntilOwnerTurn = 0;
                fighter.Statuses.Instances.Clear();
                fighter.ElementStatuses.Instances.Clear();
                fighter.ElementStatuses.ReactionStatuses.Clear();
                fighter.PassiveContributions.Clear();
                fighter.PassiveImmuneStatusTags?.Clear();
                fighter.TurnAttackContacts.Clear();
                if (revive.ResetToInitialFieldEntry)
                {
                    fighter.PassiveCounters.Clear();
                    fighter.AbilityVariants.Clear();
                    state.PassiveActivations?.RemoveAll(r =>
                        r?.Key != null && r.Key.StartsWith(fighter.Id + "\0", StringComparison.Ordinal));
                }

                // Set positive temporary HP so continuous auras (self & team) evaluate cleanly during Refresh.
                fighter.Health = Math.Max(1, fighter.Stats.MaxHealth);

                AddEvent(state, BattleEventKind.FighterRevived, fighter.Id, fighter.Id, null, 0,
                    string.IsNullOrWhiteSpace(revive.VfxKey)
                        ? ReviveEffectRecipe.DefaultGoldenWingsVfxKey
                        : revive.VfxKey);
                var revivedEvt = state.Events[state.Events.Count - 1];
                var postReviveEventStart = state.Events.Count;

                CharacterPassiveRuntime.Refresh(state);
                var effectiveMaxHealth = Math.Max(1, StatusSystem.GetEffectiveStats(fighter).MaxHealth);
                var reviveHp = Math.Max(1, (int)Math.Min(effectiveMaxHealth,
                    (long)effectiveMaxHealth * Math.Max(1, Math.Min(10000, revive.ReviveHealthBp)) / 10000));
                fighter.Health = reviveHp;

                revivedEvt.DestinationIndex = fighter.FormationSlot;
                revivedEvt.Amount = reviveHp;
                revivedEvt.HealthAfter = fighter.Health;
                revivedEvt.HealthRestored = reviveHp;
                revivedEvt.EffectiveMaxHealth = effectiveMaxHealth;
                revivedEvt.ShieldAfter = 0;
                revivedEvt.ShieldChanged = true;
                revivedEvt.PowerGaugeAfter = 0;
                revivedEvt.PowerGaugeRemainderAfter = 0;
                revivedEvt.StatusesAfter = new List<StatusInstance>();
                revivedEvt.ElementStatusesAfter = new List<ElementStatusInstance>();
                revivedEvt.ElementalReactionStatusesAfter = new List<ElementalReactionStatusInstance>();

                // Keep any PassiveStatsChanged emitted during the refresh synchronized with the exact revived HP.
                for (var i = postReviveEventStart; i < state.Events.Count; i++)
                {
                    var evt = state.Events[i];
                    if (evt.Kind == BattleEventKind.PassiveStatsChanged && evt.TargetId == fighter.Id)
                        evt.HealthAfter = reviveHp;
                }

                if (revive.ResetToInitialFieldEntry)
                {
                    // Treat as freshly entering the field: triggers Enter-from-SUB (ReserveEntered)
                    // AND active-only BattleStarted passives on the revived fighter.
                    CharacterPassiveRuntime.NotifyReserveEntered(state, fighter);
                    CharacterPassiveRuntime.Refresh(state);
                }
            }

            team.HandCapacity = CardRules.GetHandCapacity(team);
            return true;
        }

        private static bool HasDeployableReserve(BattleTeamState team)
        {
            if (team?.Fighters == null) return false;
            var reserve = team.Fighters.Find(f => f != null && f.IsAlive && f.IsReserve);
            if (reserve == null) return false;
            for (var slot = 0; slot < 3; slot++)
            {
                if (team.Fighters.Exists(f => f != null && (f.IsAlive || f.HasTriggeredRevive) && !f.IsReserve && f.FormationSlot == slot))
                    continue;
                if (team.DeployReserveAfterDefeat &&
                    !team.Fighters.Exists(f => f != null && !f.IsAlive && !f.HasTriggeredRevive && !f.IsReserve && f.FormationSlot == slot))
                    continue;
                return true;
            }
            return false;
        }
    }
}
