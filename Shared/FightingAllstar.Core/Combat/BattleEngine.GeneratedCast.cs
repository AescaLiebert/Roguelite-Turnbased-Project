using System;
using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    public static partial class BattleEngine
    {
        private const int MaxGeneratedCastDepth = 2;

        /// <summary>
        /// Executes a generated skill or ultimate cast triggered by a passive or card effect
        /// (e.g., Sneck shield-break Skill 2 counter, Mumen Rider turn-start free Ultimate,
        /// or Mumen Rider's ally random S1/S2/Ultimate follow-up chase).
        /// </summary>
        private static void ExecuteGeneratedAbilityCast(
            BattleState state,
            FighterState effectOwner,
            FighterState target,
            CastAbilityMode mode,
            int skillSlot,
            int cardRank,
            bool consumePowerGauge,
            string rootActionId,
            DeterministicRandom rng,
            bool disallowNested = false,
            bool asCounter = false,
            bool counterIsTeamWide = false)
        {
            if (state == null || effectOwner == null || state.GeneratedCastDepth >= MaxGeneratedCastDepth) return;
            if (disallowNested && state.GeneratedCastDepth > 0) return;

            FighterState caster;
            FighterState preferredTarget;
            if (mode == CastAbilityMode.TargetAllyRandomAbility)
            {
                caster = target;
                preferredTarget = null;
            }
            else
            {
                caster = effectOwner;
                preferredTarget = target;
            }

            if (caster == null || !caster.IsAlive || caster.Health <= 0 || caster.IsReserve) return;
            if (StatusSystem.BlocksNonGreyStatuses(caster) || StatusSystem.IsCounterOrFollowUpBlocked(caster)) return;

            var ownedRng = rng == null;
            var activeRng = rng ?? DeterministicRandom.Restore(state.RngState, state.RngDrawCount);
            // Full generated card/Ultimate casts (e.g. Mumen Rider's turn-start auto-Ult and ally Chase)
            // should allow normal AfterAction/BeforeAction card reactions such as Orochi Iori's passive.
            var resetReactionDepth = (mode == CastAbilityMode.OwnUltimate || mode == CastAbilityMode.TargetAllyRandomAbility) &&
                state.PassiveSession != null;
            var previousReactionDepth = resetReactionDepth ? state.PassiveSession.ReactionDepth : 0;
            if (resetReactionDepth) state.PassiveSession.ReactionDepth = 0;
            state.GeneratedCastDepth++;
            try
            {
                CardState syntheticCard = null;
                EffectDefinition effect = null;
                var clampedRank = Math.Max(1, Math.Min(3, cardRank <= 0 ? 1 : cardRank));

                if (mode == CastAbilityMode.OwnSkill)
                {
                    if (!TryBuildGeneratedSkillCard(caster, skillSlot, clampedRank, rootActionId, state.Events.Count, out syntheticCard, out effect))
                        return;
                }
                else if (mode == CastAbilityMode.OwnUltimate)
                {
                    if (!TryBuildGeneratedUltimateCard(caster, rootActionId, state.Events.Count, out syntheticCard, out effect))
                        return;
                }
                else if (mode == CastAbilityMode.TargetAllyRandomAbility)
                {
                    var choices = new List<(CardState Card, EffectDefinition Effect)>();
                    if (TryBuildGeneratedSkillCard(caster, 1, clampedRank, rootActionId, state.Events.Count, out var c1, out var e1))
                        choices.Add((c1, e1));
                    if (TryBuildGeneratedSkillCard(caster, 2, clampedRank, rootActionId, state.Events.Count + 1, out var c2, out var e2))
                        choices.Add((c2, e2));
                    if (TryBuildGeneratedUltimateCard(caster, rootActionId, state.Events.Count + 2, out var cu, out var eu))
                        choices.Add((cu, eu));
                    if (choices.Count == 0) return;
                    var picked = choices[activeRng.Next(choices.Count)];
                    syntheticCard = picked.Card;
                    effect = picked.Effect;
                }

                if (syntheticCard == null || effect == null) return;
                var category = CardRules.GetEffectCategory(syntheticCard);
                if (StatusSystem.IsCardUseBlocked(caster, category, syntheticCard.Rank,
                    syntheticCard.Kind == CardKind.Ultimate, effect.Sequence != null && effect.Sequence.Count > 0))
                    return;

                if (syntheticCard.Kind == CardKind.Ultimate && consumePowerGauge)
                {
                    var cost = PowerGaugeRules.GetUltimateCost(caster);
                    if (caster.PowerGauge < cost) return;
                    PowerGaugeRules.SpendUltimate(caster);
                }

                List<FighterState> targets;
                if (syntheticCard.TargetScope == EffectTargetScope.SelectedEnemy &&
                    preferredTarget != null && preferredTarget.IsAlive && preferredTarget.Health > 0 &&
                    !preferredTarget.IsReserve && preferredTarget.Side != caster.Side)
                {
                    var forced = CardTargetingSystem.GetForcedTarget(state, caster, syntheticCard);
                    var autoLowest = CardTargetingSystem.GetAutoTargetLowestHealthEnemy(state, caster, syntheticCard);
                    var taunter = CardTargetingSystem.GetActiveTaunter(state.OtherTeam(caster.Side));
                    var chosen = forced ?? autoLowest ??
                        (!CardTargetingSystem.IgnoresTaunt(state, caster, syntheticCard, preferredTarget) && taunter != null
                            ? taunter : preferredTarget);
                    targets = new List<FighterState> { chosen };
                }
                else if (syntheticCard.TargetScope == EffectTargetScope.SelectedAlly &&
                    preferredTarget != null && preferredTarget.IsAlive && preferredTarget.Health > 0 &&
                    !preferredTarget.IsReserve && preferredTarget.Side == caster.Side)
                {
                    targets = new List<FighterState> { preferredTarget };
                }
                else
                {
                    var reqId = preferredTarget?.Id;
                    if (syntheticCard.TargetScope == EffectTargetScope.SelectedAlly &&
                        (preferredTarget == null || preferredTarget.Side != caster.Side || !preferredTarget.IsAlive || preferredTarget.IsReserve))
                    {
                        var allies = state.Team(caster.Side).LivingActive();
                        reqId = allies.Count > 0 ? allies[activeRng.Next(allies.Count)].Id : caster.Id;
                    }
                    targets = ResolveActionTargets(state, caster, syntheticCard, reqId, activeRng);
                }

                if (targets.Count == 0) return;

                var dealsDamage = (IsAttack(category) || syntheticCard.Kind == CardKind.Ultimate) && effect.Kind == EffectKind.Damage;
                var resolution = new ActionResolutionContext
                {
                    EventStart = state.Events.Count,
                    Card = syntheticCard,
                    AbilityEffect = effect,
                    RequiresSuccessfulHit = dealsDamage,
                    DeferEntityFollowUps = true
                };
                using var impact = dealsDamage ? OpenImpact(state, resolution, caster, syntheticCard, effect) : null;
                PrepareSupportAction(state, caster, syntheticCard, effect, targets, resolution, activeRng);
                resolution.AttackTargets.UnionWith(targets.ConvertAll(item => item.Id));

                var castLabel = mode == CastAbilityMode.OwnUltimate ? "GENERATED CAST" : asCounter ? "COUNTER" : "FOLLOW-UP";
                AddEvent(state, BattleEventKind.CounterStarted, caster.Id, targets[0].Id, syntheticCard.Id, 0, castLabel);
                var started = state.Events[state.Events.Count - 1];
                started.Card = syntheticCard.Clone();
                started.TargetIds = targets.ConvertAll(f => f.Id);
                if (asCounter && mode != CastAbilityMode.OwnUltimate)
                {
                    started.CounterIsTeamWide = counterIsTeamWide || targets.Count > 1 || syntheticCard.TargetScope == EffectTargetScope.AllEnemies;
                    started.CounterAnimation = new CounterAnimationDefinition();
                }
                SetAttackFacts(started, effect, dealsDamage);

                EmitActionTiming(state, caster, syntheticCard, CardEffectTiming.BeforeAction);
                ApplyCardEffectSteps(state, activeRng, caster, targets[0], effect, syntheticCard.Id, CardEffectTiming.BeforeAction,
                    syntheticCard.Kind == CardKind.Ultimate, resolution: resolution);
                CharacterPassiveRuntime.Refresh(state);

                EmitActionTiming(state, caster, syntheticCard, CardEffectTiming.Damaging);
                foreach (var actionTarget in targets)
                    ApplyCardEffectSteps(state, activeRng, caster, actionTarget, effect, syntheticCard.Id, CardEffectTiming.Damaging,
                        syntheticCard.Kind == CardKind.Ultimate, includeGroupEffects: actionTarget == targets[0], resolution: resolution);
                CharacterPassiveRuntime.Refresh(state);

                ResolveCardActionBody(state, caster, targets, syntheticCard, effect, activeRng, resolution,
                    dealsDamage: dealsDamage, allowCounter: false, consumeSourceStacks: false);
                AddEvent(state, BattleEventKind.CounterEnded, caster.Id, targets[0].Id, syntheticCard.Id, 0, "Generated cast complete.");
                CharacterPassiveRuntime.Refresh(state);
            }
            finally
            {
                state.GeneratedCastDepth--;
                if (resetReactionDepth && state.PassiveSession != null)
                    state.PassiveSession.ReactionDepth = previousReactionDepth;
                if (ownedRng)
                {
                    state.RngState = activeRng.State;
                    state.RngDrawCount = activeRng.DrawCount;
                }
            }
        }

        private static bool TryBuildGeneratedSkillCard(FighterState caster, int slot, int rank, string rootActionId, int seq,
            out CardState card, out EffectDefinition effect)
        {
            card = null;
            effect = null;
            var skill = caster?.Definition?.Skills?.Find(s => s != null && s.Slot == slot);
            if (skill == null) return false;
            var rankDef = skill.Ranks?.Find(r => r != null && r.Rank == rank) ?? skill.Ranks?.Find(r => r != null);
            if (rankDef == null) return false;
            var category = rankDef.HasCardKind ? rankDef.Category : skill.Category;
            var scope = rankDef.HasCardKind ? rankDef.TargetScope : skill.TargetScope;
            card = new CardState
            {
                Id = (rootActionId ?? "gen") + ":cast:s" + slot + ":" + seq,
                OwnerFighterId = caster.Id,
                Kind = CardKind.Skill,
                SkillId = skill.Id,
                Rank = rankDef.Rank,
                Category = category,
                EffectCategory = category,
                TargetScope = scope
            };
            return AbilityVariantSystem.TryResolve(caster, card, out effect) && effect != null;
        }

        private static bool TryBuildGeneratedUltimateCard(FighterState caster, string rootActionId, int seq,
            out CardState card, out EffectDefinition effect)
        {
            card = null;
            effect = null;
            if (caster?.Definition?.UltimateTiers == null || caster.Definition.UltimateTiers.Count == 0) return false;
            var tier = Math.Max(0, Math.Min(5, caster.ConstellationTier));
            var tierDef = caster.Definition.UltimateTiers.Find(t => t != null && t.Tier == tier) ?? caster.Definition.UltimateTiers[0];
            if (tierDef == null) return false;
            var effCategory = caster.Definition.HasUltimateCardSettings ? caster.Definition.UltimateCategory : tierDef.Category;
            var scope = caster.Definition.HasUltimateCardSettings ? caster.Definition.UltimateTargetScope : tierDef.Effect?.Target ?? EffectTargetScope.SelectedEnemy;
            card = new CardState
            {
                Id = (rootActionId ?? "gen") + ":cast:ult:" + seq,
                OwnerFighterId = caster.Id,
                Kind = CardKind.Ultimate,
                UltimateTier = tierDef.Tier,
                Category = CardCategory.Ultimate,
                EffectCategory = effCategory,
                TargetScope = scope
            };
            return AbilityVariantSystem.TryResolve(caster, card, out effect) && effect != null;
        }
    }
}
