using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    public static class CardTargetingSystem
    {
        /// <summary>The most recently applied living, active taunt wins until it is removed.</summary>
        public static FighterState GetActiveTaunter(BattleTeamState team)
        {
            FighterState active = null;
            long newestOrder = long.MinValue;
            if (team?.Fighters == null) return null;
            foreach (var fighter in team.Fighters)
            {
                if (fighter == null || !fighter.IsAlive || fighter.IsReserve || fighter.Health <= 0 || fighter.Statuses?.Instances == null) continue;
                foreach (var status in fighter.Statuses.Instances)
                {
                    if (status?.Recipe?.HasTaunt != true ||
                        (status.Recipe.DurationClock != StatusDurationClock.Permanent && status.RemainingDuration <= 0)) continue;
                    if (active == null || status.AppliedOrder > newestOrder ||
                        (status.AppliedOrder == newestOrder && (fighter.FormationSlot < active.FormationSlot ||
                            (fighter.FormationSlot == active.FormationSlot && fighter.TeamIndex < active.TeamIndex))))
                    {
                        active = fighter;
                        newestOrder = status.AppliedOrder;
                    }
                }
            }
            return active;
        }

        public static bool IgnoresTaunt(BattleState state, FighterState owner, CardState card, FighterState target = null)
        {
            if (state == null || owner == null || card == null || !owner.IsAlive || owner.Health <= 0 || owner.IsReserve ||
                !AbilityVariantSystem.TryResolve(owner, card, out var effect) || effect.TargetingRules == null) return false;
            var context = new CardEffectContext { Battle = state, EffectOwner = owner, Actor = owner, SelectedTarget = target,
                IsUltimate = card.Kind == CardKind.Ultimate, CardCategory = CardRules.GetEffectCategory(card),
                CardRank = card.Rank, UltimateTier = card.UltimateTier, SkillId = card.SkillId, RootActionId = card.Id };
            foreach (var rule in effect.TargetingRules)
                if (rule?.Kind == CardTargetingRuleKind.IgnoreTaunt && CardEffectSystem.ConditionsPass(rule.Conditions, context, target))
                    return true;
            return false;
        }
    }
}
