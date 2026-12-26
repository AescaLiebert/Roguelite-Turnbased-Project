using System;
using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    [Serializable]
    public sealed class BattleFieldInstance
    {
        public string Id;
        public string OwnerFighterId;
        public TeamSide Side;
        public BattleFieldDefinition Definition;
        public int RemainingDuration;
        public bool SkipNextDurationClock;
        public StatBlock SourceStats;
        public long CreatedOrder;

        public BattleFieldInstance Clone()
        {
            var copy = (BattleFieldInstance)MemberwiseClone();
            copy.Definition = Definition?.Clone();
            copy.SourceStats = SourceStats?.Clone();
            return copy;
        }
    }

    /// <summary>Owns team-wide field slots (1 per team, unremovable, owner-linked, owner-turn-start duration).</summary>
    public static class BattleFieldSystem
    {
        public static FighterState FindOwner(BattleState state, BattleFieldInstance field) =>
            field == null ? null : state?.Player.FindFighter(field.OwnerFighterId) ?? state?.Opponent.FindFighter(field.OwnerFighterId);

        public static bool IsAvailable(BattleState state, BattleFieldInstance field)
        {
            var owner = FindOwner(state, field);
            return field != null && state != null && !state.Winner.HasValue && !state.IsDraw &&
                state.Phase != BattlePhase.Complete && field.RemainingDuration > 0 &&
                owner != null && owner.IsAlive && owner.Health > 0;
        }

        public static BattleFieldInstance ActiveFieldFor(BattleState state, FighterState fighter)
        {
            if (state == null || fighter == null || !fighter.IsAlive || fighter.Health <= 0 || fighter.IsReserve) return null;
            var field = state.Team(fighter.Side)?.ActiveField;
            return IsAvailable(state, field) ? field : null;
        }

        public static BattleFieldInstance CreateOrReplace(BattleState state, FighterState owner,
            BattleFieldDefinition definition, string rootActionId = null)
        {
            if (state == null || owner == null || string.IsNullOrWhiteSpace(owner.Id) || !owner.IsAlive || owner.Health <= 0 ||
                definition == null || state.Winner.HasValue || state.IsDraw || state.Phase == BattlePhase.Complete)
                return null;
            var team = state.Team(owner.Side);
            if (!ReferenceEquals(team.FindFighter(owner.Id), owner)) return null;
            var errors = definition.Validate();
            if (errors.Count > 0) throw new InvalidOperationException(string.Join(" ", errors));

            if (team.ActiveField != null)
                Remove(state, owner.Side, BattleFieldRemovalCause.Replaced, rootActionId);

            var sequence = ++state.FieldSequence;
            var id = state.MatchId + ":field:" + sequence;
            var snapshot = StatusSystem.GetEffectiveStats(owner);
            var skipNext = owner.Side == state.ActingSide &&
                (state.Phase == BattlePhase.Setup || state.Phase == BattlePhase.TurnStart || state.Phase == BattlePhase.TurnEnd);

            var field = new BattleFieldInstance
            {
                Id = id,
                OwnerFighterId = owner.Id,
                Side = owner.Side,
                Definition = definition.Clone(),
                RemainingDuration = definition.Duration,
                SkipNextDurationClock = skipNext,
                SourceStats = snapshot.Clone(),
                CreatedOrder = sequence
            };
            team.ActiveField = field;
            Emit(state, BattleEventKind.FieldCreated, field, BattleFieldRemovalCause.Expired, rootActionId);
            CharacterPassiveRuntime.Refresh(state);
            return field;
        }

        public static bool Remove(BattleState state, TeamSide side, BattleFieldRemovalCause cause, string rootActionId = null)
        {
            var team = state?.Team(side);
            var field = team?.ActiveField;
            if (field == null) return false;
            team.ActiveField = null;
            Emit(state, BattleEventKind.FieldRemoved, field, cause, rootActionId);
            CharacterPassiveRuntime.Refresh(state);
            return true;
        }

        public static void AdvanceOwnerTurnStart(BattleState state, TeamSide actingSide)
        {
            var team = state?.Team(actingSide);
            var field = team?.ActiveField;
            if (field == null) return;
            var owner = FindOwner(state, field);
            if (owner == null || !owner.IsAlive || owner.Health <= 0)
            {
                Remove(state, actingSide, BattleFieldRemovalCause.OwnerDefeated);
                return;
            }
            if (field.SkipNextDurationClock)
            {
                field.SkipNextDurationClock = false;
                return;
            }
            field.RemainingDuration--;
            if (field.RemainingDuration <= 0)
                Remove(state, actingSide, BattleFieldRemovalCause.Expired);
        }

        public static void RemoveOwned(BattleState state, string ownerId, string rootActionId = null)
        {
            if (state == null || string.IsNullOrEmpty(ownerId)) return;
            if (state.Player?.ActiveField?.OwnerFighterId == ownerId)
                Remove(state, TeamSide.Player, BattleFieldRemovalCause.OwnerDefeated, rootActionId);
            if (state.Opponent?.ActiveField?.OwnerFighterId == ownerId)
                Remove(state, TeamSide.Opponent, BattleFieldRemovalCause.OwnerDefeated, rootActionId);
        }

        public static void RemoveAll(BattleState state, BattleFieldRemovalCause cause = BattleFieldRemovalCause.BattleEnded)
        {
            if (state == null) return;
            if (state.Player?.ActiveField != null) Remove(state, TeamSide.Player, cause);
            if (state.Opponent?.ActiveField != null) Remove(state, TeamSide.Opponent, cause);
        }

        public static bool IsImmuneToStatusTags(BattleState state, FighterState target, IReadOnlyList<string> tags)
        {
            if (tags == null || tags.Count == 0) return false;
            var field = ActiveFieldFor(state, target);
            if (field?.Definition?.ImmuneStatusTags == null || field.Definition.ImmuneStatusTags.Count == 0) return false;
            foreach (var immuneTag in field.Definition.ImmuneStatusTags)
                if (!string.IsNullOrEmpty(immuneTag))
                    for (var i = 0; i < tags.Count; i++)
                        if (string.Equals(immuneTag, tags[i], StringComparison.Ordinal)) return true;
            return false;
        }

        public static bool IsImmuneToReaction(BattleState state, FighterState target, ElementalReactionId reaction)
        {
            if (reaction == ElementalReactionId.None) return false;
            var field = ActiveFieldFor(state, target);
            return field?.Definition?.ImmuneReactions?.Contains(reaction) == true;
        }

        public static int GetFieldPowerGaugeGainBp(BattleState state, FighterState fighter)
        {
            var field = ActiveFieldFor(state, fighter);
            return field?.Definition?.PowerGaugeGainBp ?? 0;
        }

        public static ElementId ResolveFieldDamageInfusion(BattleState state, FighterState fighter, ElementId baseElement)
        {
            if (baseElement != ElementId.None) return baseElement;
            var field = ActiveFieldFor(state, fighter);
            return field?.Definition?.DamageInfusionElement ?? ElementId.None;
        }

        private static BattleEvent Emit(BattleState state, BattleEventKind kind, BattleFieldInstance field,
            BattleFieldRemovalCause cause, string rootActionId)
        {
            var evt = new BattleEvent
            {
                Id = state.Events.Count + 1,
                Kind = kind,
                SourceId = field.OwnerFighterId,
                TargetId = field.OwnerFighterId,
                RootActionId = rootActionId,
                FieldId = field.Id,
                FieldDefinitionId = field.Definition?.Id,
                FieldOwnerFighterId = field.OwnerFighterId,
                FieldRemovalCause = cause,
                Message = kind == BattleEventKind.FieldCreated
                    ? "Field created: " + (field.Definition?.NameKey ?? field.Definition?.Id)
                    : "Field removed (" + cause + "): " + (field.Definition?.NameKey ?? field.Definition?.Id)
            };
            state.Events.Add(evt);
            return evt;
        }
    }
}
