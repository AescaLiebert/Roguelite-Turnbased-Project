using System;
using System.Numerics;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    public static partial class BattleEngine
    {
        /// <summary>Generic owner-layer damage scaling; no character identity is required by the engine.</summary>
        private static int SourceStackCoefficient(FighterState actor, EffectDefinition effect, ActionResolutionContext resolution)
        {
            if (string.IsNullOrEmpty(effect.SourceStackRecipeId) || effect.SourceStackDamageBp <= 0)
                return effect.CoefficientBp;
            var cacheKey = "source-stack-coefficient:" + effect.Id;
            if (resolution?.Elemental.ConsumedStackCounts.TryGetValue(cacheKey, out var cached) == true) return cached;
            // First hit occurs after BeforeAction grants. Further targets/hits use the same receipt,
            // so Geo hits that grant new layers cannot increase this action's coefficient midway.
            var stacks = StatusSystem.Count(actor, recipeId: effect.SourceStackRecipeId);
            // The layers form a multiplier on the authored card coefficient. DOT Dealt scales
            // that layer multiplier from a 1.0 baseline, so 0% DOT keeps the full per-layer value.
            const int basis = 10000;
            var dotScaleBp = Math.Max(0, effect.SourceStackDotScaleBp);
            var dotDealtBp = dotScaleBp > 0
                ? Math.Max(0, StatusSystem.GetExplicitFamilyDamageDealtBp(actor, DamageFamily.DamageOverTime))
                : 0;
            var multiplierDenominator = new BigInteger(basis) * basis * basis;
            var dotMultiplierNumerator = (BigInteger)basis * basis + (BigInteger)dotDealtBp * dotScaleBp;
            var stackBonusNumerator = new BigInteger(Math.Max(0, stacks)) * effect.SourceStackDamageBp * dotMultiplierNumerator;
            var coefficient = (int)BigInteger.Max(0, BigInteger.Min(int.MaxValue,
                (BigInteger)effect.CoefficientBp * (multiplierDenominator + stackBonusNumerator) / multiplierDenominator));
            if (resolution != null) resolution.Elemental.ConsumedStackCounts[cacheKey] = coefficient;
            return coefficient;
        }

        private static void ConsumeSourceStackLayers(BattleState state, FighterState actor, EffectDefinition effect, string cardId)
        {
            if (!effect.ConsumeSourceStacks || string.IsNullOrEmpty(effect.SourceStackRecipeId)) return;
            // Source wording removes ALL layers after Skill 2, including its own new Geo-hit layer.
            var removed = actor.Statuses.ConsumeLayers(effect.SourceStackRecipeId, int.MaxValue,
                requireFullAmount: false, reason: StatusRemovalReason.Consumed);
            if (removed.Count == 0) return;
            var count = 0;
            foreach (var snapshot in removed) count += snapshot.RemovedLayers;
            AddEvent(state, BattleEventKind.StatusRemoved, actor.Id, actor.Id, cardId, count,
                "Stack Consumed");
            state.Events[state.Events.Count - 1].StatusesAfter = actor.Statuses.Instances.ConvertAll(status => status.Clone());
            CharacterPassiveRuntime.NotifyStatusRemoved(state, actor, actor, removed, cardId, true);
            CharacterPassiveRuntime.Refresh(state);
        }
    }
}
