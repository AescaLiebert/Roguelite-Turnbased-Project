using System;
using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    public static partial class BattleEngine
    {
        // Resolves a DoT Explosion keyword: matching DoT layers on each damaged target are removed and
        // their combined tick value is dealt at once, multiplied by the keyword's primary value.
        private static void ResolveDotExplosion(BattleState state, FighterState owner, List<FighterState> targets,
            CardState card, EffectDefinition effect, ActionResolutionContext resolution, List<FighterState> pendingDefeats)
        {
            var keyword = FindAttackEffect(effect?.KeywordId);
            if (keyword == null || keyword.Kind != AttackEffectKind.DotExplosion) return;
            foreach (var target in targets)
            {
                if (target == null || !target.IsAlive || !resolution.SuccessfulHitTargets.Contains(target.Id)) continue;
                var matches = target.Statuses.Instances.FindAll(s => s?.Recipe != null &&
                    (s.Recipe.Behavior & StatusBehavior.DamageOverTime) != 0 &&
                    s.Recipe.PeriodicDamage?.Family == DamageFamily.DamageOverTime &&
                    (effect.DotType == DotType.None || StandardDotRules.TypeFor(s.Recipe) == effect.DotType));
                if (matches.Count == 0) continue;
                long total = 0;
                foreach (var status in matches) total += StatusContainer.ComputeTickAmount(status);
                var before = target.Statuses.Instances.ConvertAll(s => s.Clone());
                foreach (var status in matches) target.Statuses.RemoveInstance(status.InstanceId);
                CharacterPassiveRuntime.RecordStatusRemovals(state, owner, target, before, StatusRemovalReason.Consumed, card.Id, true);
                var multiplierBp = effect.KeywordFactorBp > 0 && effect.KeywordFactorBp != 10000
                    ? effect.KeywordFactorBp
                    : Math.Max(10000, keyword.PrimaryValueBp);
                var amount = (int)Math.Min(int.MaxValue, total * multiplierBp / 10000);
                if (amount <= 0) continue;
                if (DealStatusPacket(state, owner, target, amount, DamageFamily.DamageOverTime, effect.DotType,
                    "attack.dot-explosion", card.Id, pendingDefeats, applyExplosionFactor: true) && !pendingDefeats.Contains(target))
                    pendingDefeats.Add(target);
            }
        }

        // Statuses ticking "when the target takes damage" (e.g. Broken Fracture) fire once per damaged target per action.
        private static void ResolveOnDamageTakenStatusTicks(BattleState state, List<FighterState> targets,
            CardState card, ActionResolutionContext resolution, List<FighterState> pendingDefeats)
        {
            foreach (var target in targets)
            {
                if (target == null || !target.IsAlive || !resolution.SuccessfulHitTargets.Contains(target.Id)) continue;
                var ticks = target.Statuses.CollectTicks(StatusTickTiming.WhenTargetTakesDamage);
                foreach (var tick in ticks)
                {
                    var source = FindFighter(state, tick.SourceFighterId);
                    if (source == null || !source.IsAlive || !target.IsAlive) continue;
                    var amount = tick.Amount;
                    if (amount <= 0)
                    {
                        var inst = target.Statuses.Instances.Find(s => s?.InstanceId == tick.StatusInstanceId);
                        var periodic = inst?.Recipe?.PeriodicDamage;
                        if (periodic?.Scaling == StatusSnapshotScaling.SourceAttack)
                            amount = (int)Math.Min(int.MaxValue, (long)Math.Max(0, StatusSystem.GetEffectiveStats(source).Attack) * Math.Max(0, periodic.CoefficientBp) / 10000);
                    }
                    if (amount <= 0) continue;
                    if (DealStatusPacket(state, source, target, amount, tick.Family, tick.DotType,
                        tick.RecipeId, card.Id, pendingDefeats) && !pendingDefeats.Contains(target))
                        pendingDefeats.Add(target);
                }
            }
        }

        private static bool DealStatusPacket(BattleState state, FighterState source, FighterState target, int amount,
            DamageFamily family, DotType dotType, string recipeId, string rootActionId, List<FighterState> pendingDefeats,
            bool applyExplosionFactor = false)
        {
            var attacker = StatusSystem.GetEffectiveStats(source);
            var defender = StatusSystem.GetEffectiveStats(target);
            var policy = StatusSystem.BuildDamagePolicy(source, target, family, dotType: dotType, ignoreOnDamageTaken: true);
            policy.CannotCrit = policy.CannotBlock = true;
            if (applyExplosionFactor) policy.ExplosionFactorBp = TeamExplosionFactor(state, source);
            var damage = DamageResolver.Resolve(new DamagePacket { BaseAmount = amount, CoefficientBp = 10000, Policy = policy },
                attacker, defender, target.Health, target.Shield, -1, -1);
            var receipt = CombatPolicySystem.PrepareIncomingDamage(state, source, target, damage, policy, rootActionId);
            if (!target.CannotDie) target.Health = damage.RemainingHealth;
            target.Shield = damage.RemainingShield;
            var statusesBefore = target.Statuses.Instances.ConvertAll(s => s.Clone());
            ConsumeBarrierShield(target, damage.ShieldLost);
            AddEvent(state, BattleEventKind.DamageApplied, source.Id, target.Id, rootActionId, damage.CalculatedDamage,
                "Status packet: " + recipeId);
            var evt = state.Events[state.Events.Count - 1];
            evt.DamageOrigin = family == DamageFamily.Additional ? ElementalDamageOrigin.TriggeredAttack : ElementalDamageOrigin.DamageOverTime;
            evt.DamageFamily = family;
            evt.DotType = dotType;
            evt.StatusRecipeId = recipeId;
            evt.RootActionId = rootActionId;
            evt.HealthAfter = target.Health;
            evt.ShieldAfter = target.Shield;
            evt.ShieldLost = damage.ShieldLost;
            evt.HealthLost = target.CannotDie ? 0 : damage.HealthLost;
            evt.FormulaDamage = damage.FormulaDamage;
            evt.WasEndured = damage.WasEndured;
            evt.WasDamageImmune |= damage.WasDamageImmune;
            CharacterPassiveRuntime.RecordStatusRemovals(state, source, target, statusesBefore, StatusRemovalReason.Broken, rootActionId);
            CombatPolicySystem.NotifyDamageCommitted(state, source, target, damage, receipt, rootActionId, breaksOnDamageTaken: false);
            CharacterPassiveRuntime.NotifyDamageResolved(state, source, target, damage.CalculatedDamage, rootActionId,
                family: family);
            return target.Health <= 0 && !target.CannotDie;
        }
    }
}
