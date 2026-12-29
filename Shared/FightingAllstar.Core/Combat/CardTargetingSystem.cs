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

        /// <summary>When an attacker carries a ForceTargetSource debuff (e.g. Confusion), returns its living active source.</summary>
        public static FighterState GetForcedTarget(BattleState state, FighterState attacker, CardState card = null)
        {
            if (card != null)
            {
                var category = CardRules.GetEffectCategory(card);
                if (category != CardCategory.Attack && category != CardCategory.AttackDebuff) return null;
            }
            if (state == null || attacker?.Statuses?.Instances == null) return null;
            var enemyTeam = state.OtherTeam(attacker.Side);
            if (enemyTeam == null) return null;
            FighterState forced = null;
            long newestOrder = long.MinValue;
            long newestRefresh = long.MinValue;
            foreach (var status in attacker.Statuses.Instances)
            {
                if (status?.Recipe?.ForceTargetSource != true || string.IsNullOrEmpty(status.SourceFighterId) ||
                    (status.Recipe.DurationClock != StatusDurationClock.Permanent && status.RemainingDuration <= 0)) continue;
                var source = enemyTeam.FindFighter(status.SourceFighterId);
                if (source == null || !source.IsAlive || source.IsReserve || source.Health <= 0) continue;
                if (forced == null || status.AppliedOrder > newestOrder ||
                    (status.AppliedOrder == newestOrder && status.LastAppliedOrder > newestRefresh))
                {
                    forced = source;
                    newestOrder = status.AppliedOrder;
                    newestRefresh = status.LastAppliedOrder;
                }
            }
            return forced;
        }

        public static bool IgnoresTaunt(BattleState state, FighterState owner, CardState card, FighterState target = null)
        {
            if (state == null || owner == null || card == null || !owner.IsAlive || owner.Health <= 0 || owner.IsReserve ||
                !AbilityVariantSystem.TryResolve(owner, card, out var effect) || effect.TargetingRules == null) return false;
            var context = new CardEffectContext { Battle = state, EffectOwner = owner, Actor = owner, SelectedTarget = target,
                IsUltimate = card.Kind == CardKind.Ultimate, CardCategory = CardRules.GetEffectCategory(card),
                CardRank = card.Rank, UltimateTier = card.UltimateTier, SkillId = card.SkillId, RootActionId = card.Id };
            foreach (var rule in effect.TargetingRules)
                if ((rule?.Kind == CardTargetingRuleKind.IgnoreTaunt || rule?.Kind == CardTargetingRuleKind.AutoTargetLowestHealthEnemy) &&
                    CardEffectSystem.ConditionsPass(rule.Conditions, context, target))
                    return true;
            return false;
        }

        public static FighterState GetAutoTargetLowestHealthEnemy(BattleState state, FighterState owner, CardState card)
        {
            if (state == null || owner == null || card == null || !owner.IsAlive || owner.Health <= 0 || owner.IsReserve ||
                !AbilityVariantSystem.TryResolve(owner, card, out var effect) || effect.TargetingRules == null) return null;
            var context = new CardEffectContext { Battle = state, EffectOwner = owner, Actor = owner, SelectedTarget = null,
                IsUltimate = card.Kind == CardKind.Ultimate, CardCategory = CardRules.GetEffectCategory(card),
                CardRank = card.Rank, UltimateTier = card.UltimateTier, SkillId = card.SkillId, RootActionId = card.Id };
            var active = false;
            foreach (var rule in effect.TargetingRules)
                if (rule?.Kind == CardTargetingRuleKind.AutoTargetLowestHealthEnemy &&
                    CardEffectSystem.ConditionsPass(rule.Conditions, context, null))
                { active = true; break; }
            if (!active) return null;
            FighterState lowest = null;
            foreach (var enemy in state.OtherTeam(owner.Side).LivingActive())
            {
                if (enemy == null || !enemy.IsAlive || enemy.Health <= 0) continue;
                if (lowest == null || enemy.Health < lowest.Health ||
                    (enemy.Health == lowest.Health && (enemy.FormationSlot < lowest.FormationSlot ||
                        (enemy.FormationSlot == lowest.FormationSlot && enemy.TeamIndex < lowest.TeamIndex))))
                    lowest = enemy;
            }
            return lowest;
        }
    }
}
