using System;
using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    internal sealed class PendingDamageBreak
    {
        public string ScopeId;
        public string SourceId;
        public string TargetId;
        public string InstanceId;
        public string RootActionId;
    }

    public sealed class CombatPolicyReceipt
    {
        public string CapPolicyId;
        public bool CapReached;
        public int CapAmount;
        public bool BypassFatalSave;
        public string LethalSaveStatusInstanceId;
        public string LethalSaveStatusRecipeId;
        public bool LethalSaveConsumesCharge;
    }

    /// <summary>One interception pipeline for card, generated, periodic and reflected contacts.</summary>
    public static class CombatPolicySystem
    {
        public static void ApplyProfile(DamagePolicy policy, DamageProfileDefinition profile)
        {
            if (policy == null || profile == null) return;
            policy.AuthoredProfile = profile.Clone();
            policy.GuaranteedCritical |= profile.GuaranteedCritical;
            policy.CannotCrit |= profile.CannotCrit;
            policy.CannotBlock |= profile.CannotBlock;
            // Explicit True semantics replace only the legacy family's implicit bypass defaults.
            // Authored bypasses then combine monotonically; a defender cannot re-enable a bypassed stage.
            if (profile.ExplicitTrueDamage && policy.Family == DamageFamily.True)
                policy.BypassDefense = policy.BypassResistance = policy.BypassGenericReduction = policy.BypassShield = false;
            policy.BypassDefense |= profile.BypassDefense;
            policy.BypassResistance |= profile.BypassResistance;
            policy.BypassGenericReduction |= profile.BypassGenericReduction;
            policy.BypassShield |= profile.BypassShield;
            policy.BypassConstruct |= profile.BypassConstruct;
            policy.BypassDamageCap |= profile.BypassDamageCap;
            policy.BypassIncomingCap |= profile.BypassDamageCap;
            policy.BypassFatalSave |= profile.BypassFatalSave;
        }

        public static CombatPolicyReceipt PrepareIncomingDamage(BattleState state, FighterState source,
            FighterState target, DamageResult damage, DamagePolicy damagePolicy, string rootActionId = null)
            => PrepareIncomingDamage(state, source, target, damage, damagePolicy, rootActionId, null);

        public static CombatPolicyReceipt PrepareIncomingDamage(BattleState state, FighterState source,
            FighterState target, DamageResult damage, DamagePolicy damagePolicy, string rootActionId, CardEffectContext origin)
            => PrepareIncomingDamage(state, source, target, damage, damagePolicy, rootActionId, origin, null);

        internal static CombatPolicyReceipt PrepareIncomingDamage(BattleState state, FighterState source,
            FighterState target, DamageResult damage, DamagePolicy damagePolicy, string rootActionId, CardEffectContext origin,
            (int Health, int Shield)? available)
        {
            var receipt = new CombatPolicyReceipt { BypassFatalSave = damagePolicy?.BypassFatalSave == true };
            if (state == null || target == null || damage == null) return receipt;
            var family = damagePolicy?.Family ?? DamageFamily.Normal;
            if (damage.CalculatedDamage <= 0)
            {
                if (IsDamageFamilyImmune(target, family))
                {
                    damage.WasEndured = false;
                    damage.WasDamageImmune = true;
                }
                return receipt;
            }
            void Allocate() => DamageResolver.Allocate(damage, damagePolicy ?? new DamagePolicy(),
                available?.Health ?? target.Health, available?.Shield ?? target.Shield);

            if (PreventImmuneDamage(state, source, target, damage, damagePolicy, rootActionId, available)) return receipt;
            if (damage.FormulaDamage == 0)
            {
                damage.FormulaDamage = damage.CalculatedDamage;
                Allocate();
            }
            var contact = new PassiveFact { Kind = PassiveEventKind.BeforeDamageCommit,
                ActorId = source?.Id, TargetId = target.Id, RootActionId = rootActionId, TurnSide = state.ActingSide,
                DamageAmount = damage.FormulaDamage, DamageFamily = damagePolicy?.Family ?? DamageFamily.Normal,
                DamageElement = damagePolicy?.Element ?? ElementId.None, WasCritical = damage.WasCritical, WasBlocked = damage.WasBlocked,
                CardOrigin = origin != null && !origin.ReactionOrigin, IsUltimate = origin?.IsUltimate ?? false,
                CardCategory = origin?.CardCategory ?? CardCategory.Attack, CardRank = origin?.CardRank ?? 0,
                HitIndex = origin?.HitIndex ?? 1, HitCount = origin?.HitCount ?? 1,
                ReactionOrigin = origin?.ReactionOrigin ?? false, PendingDamage = damage };
            // Outcomes are known; reduce only this contact before construct/shield allocation and caps.
            var originalDamage = damage.FormulaDamage;
            CharacterPassiveRuntime.EmitInterceptFact(state, contact);
            if (PreventImmuneDamage(state, source, target, damage, damagePolicy, rootActionId, available)) return receipt;
            if (damage.FormulaDamage != originalDamage)
                Allocate();
            ApplyAllyDamageRedirection(state, source, target, damage, damagePolicy, rootActionId, Allocate);
            if (damage.ConstructAbsorbed == 0 && damagePolicy?.BypassConstruct != true)
            {
                damage.ConstructAbsorbed = BattleEntitySystem.Absorb(state, source, target, damage.FormulaDamage, rootActionId,
                    damagePolicy?.ShieldEfficiencyBp);
                if (damage.ConstructAbsorbed > 0)
                    Allocate();
            }
            if (target.CannotDie) return receipt;
            foreach (var policy in Policies(target))
            {
                if (policy.Kind != CombatPolicyKind.IncomingDamageCap) continue;
                if (policy.Bypassable && damagePolicy?.BypassIncomingCap == true)
                { Trace(state, target, policy.Id, "DamageCapReached", false, "Damage profile bypasses incoming caps.", rootActionId); continue; }
                if (!Eligible(state, target, source, policy))
                { Trace(state, target, policy.Id, "DamageCapReached", false, "Presence, mode, tier or condition guard did not match.", rootActionId); continue; }
                var maximum = Math.Max(1, StatusSystem.GetEffectiveStats(target).MaxHealth);
                var cap = (int)Math.Min(int.MaxValue, (long)maximum * Math.Max(0, Math.Min(10000, policy.MaximumHealthDamageBp)) / 10000);
                var absorbed = damage.ShieldAbsorbed;
                var directed = damage.HpDirectedDamage;
                if (directed <= 0 || directed < cap)
                { Trace(state, target, policy.Id, "DamageCapReached", false, "HP-directed contact " + directed + " is below cap " + cap + ".", rootActionId); continue; }
                if (receipt.CapReached && cap >= receipt.CapAmount) continue;
                receipt.CapReached = true; receipt.CapPolicyId = policy.Id; receipt.CapAmount = cap;
                // Interception may only reduce a previously resolved loss. It must not undo an
                // earlier survival rule or charge HP that a shield already absorbed.
                damage.HealthLost = Math.Min(damage.HealthLost, cap);
                damage.RemainingHealth = Math.Max(0, (available?.Health ?? target.Health) - damage.HealthLost);
                damage.CalculatedDamage = (int)Math.Min(int.MaxValue, (long)damage.ConstructAbsorbed + absorbed + cap);
                damage.WasCapped = true;
                damage.Executed = false;
            }
            var availHealth = available?.Health ?? target.Health;
            if (!target.CannotDie && damagePolicy?.BypassSurviveAtOne != true && damagePolicy?.BypassFatalSave != true &&
                availHealth > 0 && damage.HealthLost >= availHealth && target.Statuses?.Instances != null)
            {
                StatusInstance saver = null;
                var consumesCharge = false;
                if (!string.IsNullOrEmpty(rootActionId))
                    saver = target.Statuses.Instances.Find(s => s != null && s.SurviveLethalRootActionId == rootActionId);
                if (saver == null)
                {
                    saver = target.Statuses.Instances.Find(s => s != null && s.SurviveLethalChargesRemaining > 0);
                    consumesCharge = saver != null;
                }
                if (saver != null)
                {
                    damage.HealthLost = Math.Max(0, availHealth - 1);
                    damage.RemainingHealth = 1;
                    damage.Executed = false;
                    damage.AllocationSurviveAtOne = true;
                    receipt.LethalSaveStatusInstanceId = saver.InstanceId;
                    receipt.LethalSaveStatusRecipeId = saver.RecipeId;
                    receipt.LethalSaveConsumesCharge = consumesCharge;
                }
            }
            return receipt;
        }

        public static bool IsDamageImmune(FighterState target) =>
            target?.Statuses?.Instances?.Exists(s => s?.Recipe?.DamageImmunity == true) == true;

        public static bool IsAdditionalDamageImmune(FighterState target) =>
            target?.Statuses?.Instances?.Exists(s => s?.Recipe?.AdditionalDamageImmunity == true) == true;

        public static bool IsDamageFamilyImmune(FighterState target, DamageFamily family) =>
            IsDamageImmune(target) ||
            ((family == DamageFamily.Additional || family == DamageFamily.ElementalReaction) &&
             IsAdditionalDamageImmune(target));

        private static bool PreventImmuneDamage(BattleState state, FighterState source, FighterState target,
            DamageResult damage, DamagePolicy policy, string rootActionId, (int Health, int Shield)? available)
        {
            var fullImmune = IsDamageImmune(target);
            var family = policy?.Family ?? DamageFamily.Normal;
            var additionalImmune = !fullImmune &&
                (family == DamageFamily.Additional || family == DamageFamily.ElementalReaction) &&
                IsAdditionalDamageImmune(target);
            if (!fullImmune && !additionalImmune) return false;
            damage.FormulaDamage = damage.CalculatedDamage = damage.ConstructAbsorbed = 0;
            damage.WasCritical = damage.WasBlocked = damage.WasEndured = damage.WasCapped = false;
            damage.WasDamageImmune = true;
            DamageResolver.Allocate(damage, policy ?? new DamagePolicy(), available?.Health ?? target.Health, available?.Shield ?? target.Shield);
            if (fullImmune)
                Emit(state, BattleEventKind.AttackEvaded, source, target, rootActionId, 0, "Invincible");
            else
                Emit(state, BattleEventKind.StatusImmuned, source, target, rootActionId, 0, "Additional damage immunity.");
            return true;
        }

        public static bool NotifyDamageCommitted(BattleState state, FighterState source, FighterState target,
            DamageResult damage, CombatPolicyReceipt receipt, string rootActionId = null, bool breaksOnDamageTaken = true)
        {
            if (state == null || target == null || damage == null) return false;
            ApplyDamageCommitEffects(state, source, target, damage, receipt, rootActionId, breaksOnDamageTaken);
            if (BattleEngine.TryDeferFatalDamage(state, source, target, damage, receipt, rootActionId))
                return false;
            return ResolveFatalDamage(state, source, target, damage, receipt, rootActionId);
        }

        internal static void ApplyDamageCommitEffects(BattleState state, FighterState source, FighterState target,
            DamageResult damage, CombatPolicyReceipt receipt, string rootActionId, bool breaksOnDamageTaken = true)
        {
            if (damage.CalculatedDamage > 0 && breaksOnDamageTaken)
            {
                var previous = target.Statuses.Instances.ConvertAll(s => s.Clone());
                var oldMaximum = Math.Max(1, StatusSystem.GetEffectiveStats(target).MaxHealth);
                foreach (var status in previous)
                {
                    if (status.Recipe?.BreakRule != StatusBreakRule.OnDamageTaken) continue;
                    if (!string.IsNullOrEmpty(state.ActiveActionBreakScopeId))
                    {
                        QueuePendingDamageBreak(state, source, target, status.InstanceId, rootActionId);
                        continue;
                    }
                    target.Statuses.RemoveInstance(status.InstanceId);
                }
                long oldShield = 0, newShield = 0;
                foreach (var status in previous) oldShield += Math.Max(0, status.ShieldRemaining);
                foreach (var status in target.Statuses.Instances) newShield += Math.Max(0, status.ShieldRemaining);
                target.Shield = (int)Math.Max(0L, target.Shield - Math.Max(0L, oldShield - newShield));
                if (previous.Count != target.Statuses.Instances.Count)
                {
                    StatusSystem.RescaleCurrentHealthForMaxHealthChange(target, oldMaximum);
                    var removal = Emit(state, BattleEventKind.StatusRemoved, source, target, rootActionId,
                        previous.Count - target.Statuses.Instances.Count, null);
                    removal.StatusesAfter = target.Statuses.Instances.ConvertAll(s => s.Clone());
                    removal.ShieldAfter = target.Shield;
                    removal.ShieldChanged = oldShield != newShield;
                    CharacterPassiveRuntime.RecordStatusRemovals(state, source, target, previous,
                        StatusRemovalReason.Broken, rootActionId);
                }
            }
            if (!target.CannotDie && receipt?.CapReached == true)
            {
                Emit(state, BattleEventKind.PassiveTriggered, target, target, rootActionId, receipt.CapAmount,
                    "CapReached: " + receipt.CapPolicyId);
                Trace(state, target, receipt.CapPolicyId, "CapReached", true,
                    "Incoming HP-directed contact capped at " + receipt.CapAmount + ".", rootActionId);
                CharacterPassiveRuntime.EmitFact(state, new PassiveFact { Kind = PassiveEventKind.DamageCapReached,
                    ActorId = source?.Id, TargetId = target.Id, RootActionId = rootActionId,
                    DamageAmount = damage.HealthLost, TurnSide = state.ActingSide });
            }
            if (!target.CannotDie && receipt?.LethalSaveConsumesCharge == true && !string.IsNullOrEmpty(receipt.LethalSaveStatusInstanceId))
            {
                var saver = target.Statuses?.Instances?.Find(s => s?.InstanceId == receipt.LethalSaveStatusInstanceId);
                if (saver != null && saver.SurviveLethalChargesRemaining > 0)
                {
                    saver.SurviveLethalChargesRemaining--;
                    saver.SurviveLethalRootActionId = rootActionId;
                    var saveEvt = Emit(state, BattleEventKind.PassiveTriggered, target, target, rootActionId, 1,
                        "LethalSave: " + saver.RecipeId);
                    saveEvt.StatusInstanceId = saver.InstanceId;
                    saveEvt.StatusRecipeId = saver.RecipeId;
                    saveEvt.StatusesAfter = target.Statuses.Instances.ConvertAll(s => s.Clone());
                    CharacterPassiveRuntime.EmitFact(state, new PassiveFact { Kind = PassiveEventKind.LethalSaveTriggered,
                        ActorId = source?.Id, TargetId = target.Id, RootActionId = rootActionId,
                        DamageAmount = damage.HealthLost, TurnSide = state.ActingSide,
                        AppliedStatus = saver.Clone(), VersionedLifecycleOnly = true });
                }
            }
        }

        internal static bool ResolveFatalDamage(BattleState state, FighterState source, FighterState target,
            DamageResult damage, CombatPolicyReceipt receipt, string rootActionId)
        {
            if (target.CannotDie || target.Health > 0 || !target.IsAlive) return false;
            Emit(state, BattleEventKind.PassiveTriggered, target, target, rootActionId, 0, "BeforeDefeat");
            // BeforeDefeat compositions are bypassable save hooks. An explicitly unbypassable
            // authored policy below may still save; ordinary callbacks cannot evade this flag.
            if (receipt?.BypassFatalSave != true)
                CharacterPassiveRuntime.EmitInterceptFact(state, new PassiveFact { Kind = PassiveEventKind.BeforeDefeat,
                    ActorId = source?.Id, TargetId = target.Id, RootActionId = rootActionId,
                    DamageAmount = damage.HealthLost, TurnSide = state.ActingSide });
            if (target.Health > 0) { damage.Executed = false; return true; }
            foreach (var (policyOwner, policy) in BeforeDefeatPolicies(state, target))
            {
                if (policy.Kind != CombatPolicyKind.BeforeDefeat) continue;
                if (!Eligible(state, policyOwner, source, policy, policyOwner.Id == target.Id))
                { Trace(state, target, policy.Id, "BeforeDefeat", false, "Presence, mode, tier or condition guard did not match.", rootActionId); continue; }
                if (policy.Bypassable && receipt?.BypassFatalSave == true)
                { Trace(state, target, policy.Id, "BeforeDefeat", false, "Damage profile bypasses fatal saves.", rootActionId); continue; }
                var recoveredState = target;
                if (policy.CleanseDebuffs)
                {
                    recoveredState = target.Clone();
                    StatusSystem.Remove(recoveredState, StatusPolarity.Debuff, true);
                }
                var effectiveStats = StatusSystem.GetEffectiveStats(recoveredState);
                var amount = policy.HealStatCoefficientBp > 0
                    ? (int)Math.Min(int.MaxValue, (long)Math.Max(0, effectiveStats.Get(policy.HealScalingStat)) * policy.HealStatCoefficientBp / 10000)
                    : (int)Math.Min(int.MaxValue, (long)Math.Max(1, effectiveStats.MaxHealth) * Math.Max(0, Math.Min(10000, policy.HealMaxHealthBp)) / 10000);
                if (amount <= 0 || StatusSystem.IsRecoveryBlocked(recoveredState))
                { Trace(state, target, policy.Id, "BeforeDefeat", false, "No positive permitted recovery.", rootActionId); continue; }
                if (policy.ResourceCost > 0 && (string.IsNullOrWhiteSpace(policy.ResourceKey) ||
                    CharacterPassiveRuntime.Counter(policyOwner, policy.ResourceKey) < policy.ResourceCost))
                { Trace(state, target, policy.Id, "BeforeDefeat", false, "Insufficient resource; no partial cost or recovery committed.", rootActionId); continue; }
                var statusesBefore = target.Statuses.Instances.ConvertAll(s => s.Clone());
                if (policy.CleanseDebuffs)
                {
                    var oldMaximum = Math.Max(1, StatusSystem.GetEffectiveStats(target).MaxHealth);
                    var hadElementStatuses = target.ElementStatuses?.HasAny == true;
                    var removed = StatusSystem.Remove(target, StatusPolarity.Debuff, true);
                    if (removed > 0)
                    {
                        StatusSystem.RescaleCurrentHealthForMaxHealthChange(target, oldMaximum);
                        long shieldBefore = 0, shieldAfter = 0;
                        foreach (var status in statusesBefore) shieldBefore += Math.Max(0, status.ShieldRemaining);
                        foreach (var status in target.Statuses.Instances) shieldAfter += Math.Max(0, status.ShieldRemaining);
                        target.Shield = (int)Math.Max(0L, target.Shield - Math.Max(0L, shieldBefore - shieldAfter));
                        var removal = Emit(state, BattleEventKind.StatusRemoved, target, target, rootActionId, removed,
                            "BeforeDefeat cleanse: " + policy.Id);
                        removal.StatusesAfter = target.Statuses.Instances.ConvertAll(s => s.Clone());
                        if (hadElementStatuses)
                        {
                            removal.ElementStatusesAfter = target.ElementStatuses.Instances.ConvertAll(s => s.Clone());
                            removal.ElementalReactionStatusesAfter = target.ElementStatuses.ReactionStatuses.ConvertAll(s => s.Clone());
                        }
                        removal.ShieldAfter = target.Shield;
                        removal.ShieldChanged = shieldBefore != shieldAfter;
                    }
                }
                // The complete save state is committed before resource observers run. A
                // ResourceChanged reaction sees both the new HP and the paid cost.
                target.Health = amount;
                damage.Executed = false;
                if (policy.ResourceCost > 0)
                    CharacterPassiveRuntime.TrySpendResource(state, policyOwner, policy.ResourceKey, policy.ResourceCost, rootActionId);
                var heal = Emit(state, BattleEventKind.HealApplied, policyOwner, target, rootActionId, amount,
                    "BeforeDefeat save: " + policy.Id);
                heal.HealthAfter = target.Health;
                heal.HealthRestored = amount;
                CharacterPassiveRuntime.RecordStatusRemovals(state, target, target, statusesBefore,
                    StatusRemovalReason.Cleansed, rootActionId);
                CharacterPassiveRuntime.NotifyHealed(state, policyOwner, target, amount, rootActionId);
                Trace(state, target, policy.Id, "BeforeDefeat", true,
                    "Atomic cost " + policy.ResourceCost + " " + (policy.ResourceKey ?? "") + "; restored " + amount + " HP before defeat.", rootActionId);
                return true;
            }
            if (target.Health <= 0) BattleEntitySystem.SuppressUnavailableAuras(state);
            return false;
        }

        public static bool BlocksGaugeLoss(BattleState state, FighterState target, int delta, string rootActionId = null)
        {
            if (delta >= 0 || state == null || target == null) return false;
            foreach (var policy in Policies(target))
                if (policy.Kind == CombatPolicyKind.GaugeLossGuard)
                {
                    if (!Eligible(state, target, target, policy))
                    { Trace(state, target, policy.Id, "GaugeLossGuard", false, "Presence, mode, tier or condition guard did not match.", rootActionId); continue; }
                    Emit(state, BattleEventKind.PassiveTriggered, target, target, rootActionId, (int)Math.Min(int.MaxValue, -(long)delta),
                        "Gauge loss prevented: " + policy.Id);
                    Trace(state, target, policy.Id, "GaugeLossGuard", true,
                        "Prevented requested gauge loss " + -(long)delta + " before any mutation.", rootActionId);
                    return true;
                }
            return false;
        }

        private static void ApplyAllyDamageRedirection(BattleState state, FighterState source, FighterState target,
            DamageResult damage, DamagePolicy damagePolicy, string rootActionId, Action allocate)
        {
            if (state == null || source == null || target == null || damage == null || damage.FormulaDamage <= 0 ||
                source.Side == target.Side) return;
            FighterState protector = null;
            var reductionBp = 0;
            var ownerShareBp = 0;
            foreach (var ally in state.Team(target.Side).LivingActive())
            {
                if (StatusSystem.BlocksNonGreyStatuses(ally)) continue;
                var instances = ally.Statuses?.Instances;
                if (instances == null) continue;
                var allyReduction = 0;
                var allyOwnerShare = 0;
                foreach (var status in instances)
                {
                    if (status?.Recipe == null) continue;
                    if (allyReduction == 0 && status.Recipe.AllyDamageRedirectReductionBp > 0)
                        allyReduction = Math.Max(0, Math.Min(10000, status.Recipe.AllyDamageRedirectReductionBp));
                    if (allyOwnerShare == 0 && status.Recipe.OwnerRedirectedDamageBp > 0)
                        allyOwnerShare = Math.Max(0, Math.Min(10000, status.Recipe.OwnerRedirectedDamageBp));
                }
                if (allyReduction > 0)
                {
                    protector = ally;
                    reductionBp = allyReduction;
                    ownerShareBp = allyOwnerShare;
                    break;
                }
            }
            if (protector == null || reductionBp <= 0) return;
            var preRedirect = damage.FormulaDamage;
            damage.FormulaDamage = (int)((long)preRedirect * (10000 - reductionBp) / 10000);
            damage.CalculatedDamage = damage.FormulaDamage;
            allocate();
            // Ally damage reduction includes the stance owner, but never redirects damage back onto themselves.
            if (protector.Id == target.Id) return;
            var reduced = Math.Max(0, preRedirect - damage.FormulaDamage);
            var redirected = (int)((long)reduced * ownerShareBp / 10000);
            if (redirected <= 0 || protector.CannotDie && protector.Health <= 0) return;
            if (state.DeferRedirectDamage)
            {
                if (state.PendingRedirectDamages == null) state.PendingRedirectDamages = new List<PendingRedirectDamage>();
                state.PendingRedirectDamages.Add(new PendingRedirectDamage
                {
                    SourceId = source?.Id,
                    ProtectorId = protector.Id,
                    RootActionId = rootActionId,
                    Amount = redirected
                });
                return;
            }
            CommitRedirectDamage(state, source, protector, redirected, rootActionId, immediate: true);
        }

        private static void QueuePendingDamageBreak(BattleState state, FighterState source, FighterState target,
            string instanceId, string rootActionId)
        {
            if (state == null || target == null || string.IsNullOrEmpty(instanceId)) return;
            if (state.PendingDamageBreaks == null) state.PendingDamageBreaks = new List<PendingDamageBreak>();
            if (state.PendingDamageBreaks.Exists(entry =>
                entry != null && entry.ScopeId == state.ActiveActionBreakScopeId &&
                entry.TargetId == target.Id && entry.InstanceId == instanceId))
                return;
            state.PendingDamageBreaks.Add(new PendingDamageBreak
            {
                ScopeId = state.ActiveActionBreakScopeId,
                SourceId = source?.Id,
                TargetId = target.Id,
                InstanceId = instanceId,
                RootActionId = rootActionId ?? state.ActiveActionBreakScopeId
            });
        }

        internal static void FlushPendingOnDamageTakenBreaks(BattleState state, string scopeId)
        {
            if (state?.PendingDamageBreaks == null || state.PendingDamageBreaks.Count == 0 || string.IsNullOrEmpty(scopeId))
                return;
            var matched = new List<PendingDamageBreak>();
            for (var i = state.PendingDamageBreaks.Count - 1; i >= 0; i--)
            {
                var item = state.PendingDamageBreaks[i];
                if (item != null && item.ScopeId == scopeId)
                {
                    matched.Add(item);
                    state.PendingDamageBreaks.RemoveAt(i);
                }
            }
            matched.Reverse();
            var byTarget = new Dictionary<string, List<PendingDamageBreak>>(StringComparer.Ordinal);
            var order = new List<string>();
            foreach (var entry in matched)
            {
                if (!byTarget.TryGetValue(entry.TargetId, out var list))
                {
                    list = new List<PendingDamageBreak>();
                    byTarget[entry.TargetId] = list;
                    order.Add(entry.TargetId);
                }
                list.Add(entry);
            }
            foreach (var targetId in order)
            {
                var target = state.Player.FindFighter(targetId) ?? state.Opponent.FindFighter(targetId);
                if (target?.Statuses?.Instances == null || target.Statuses.Instances.Count == 0) continue;
                var entries = byTarget[targetId];
                var previous = target.Statuses.Instances.ConvertAll(s => s.Clone());
                var oldMaximum = Math.Max(1, StatusSystem.GetEffectiveStats(target).MaxHealth);
                foreach (var entry in entries)
                    target.Statuses.RemoveInstance(entry.InstanceId);
                if (previous.Count == target.Statuses.Instances.Count) continue;
                long oldShield = 0, newShield = 0;
                foreach (var status in previous) oldShield += Math.Max(0, status.ShieldRemaining);
                foreach (var status in target.Statuses.Instances) newShield += Math.Max(0, status.ShieldRemaining);
                target.Shield = (int)Math.Max(0L, target.Shield - Math.Max(0L, oldShield - newShield));
                StatusSystem.RescaleCurrentHealthForMaxHealthChange(target, oldMaximum);
                var first = entries[0];
                var source = string.IsNullOrEmpty(first.SourceId)
                    ? null
                    : state.Player.FindFighter(first.SourceId) ?? state.Opponent.FindFighter(first.SourceId);
                var removal = Emit(state, BattleEventKind.StatusRemoved, source, target, first.RootActionId,
                    previous.Count - target.Statuses.Instances.Count, null);
                removal.StatusesAfter = target.Statuses.Instances.ConvertAll(s => s.Clone());
                removal.ShieldAfter = target.Shield;
                removal.ShieldChanged = oldShield != newShield;
                CharacterPassiveRuntime.RecordStatusRemovals(state, source, target, previous,
                    StatusRemovalReason.Broken, first.RootActionId);
            }
        }

        internal static List<FighterState> FlushPendingRedirectDamages(BattleState state, string rootActionId = null)
        {
            var defeated = new List<FighterState>();
            if (state?.PendingRedirectDamages == null || state.PendingRedirectDamages.Count == 0) return defeated;
            var matched = new List<PendingRedirectDamage>();
            for (var i = state.PendingRedirectDamages.Count - 1; i >= 0; i--)
            {
                var item = state.PendingRedirectDamages[i];
                if (item != null && (rootActionId == null || item.RootActionId == rootActionId))
                {
                    matched.Add(item);
                    state.PendingRedirectDamages.RemoveAt(i);
                }
            }
            matched.Reverse();
            var grouped = new Dictionary<(string SourceId, string ProtectorId, string RootActionId), long>();
            var order = new List<(string SourceId, string ProtectorId, string RootActionId)>();
            foreach (var item in matched)
            {
                var key = (item.SourceId, item.ProtectorId, item.RootActionId);
                if (!grouped.TryGetValue(key, out var sum)) { order.Add(key); sum = 0; }
                grouped[key] = sum + Math.Max(0, item.Amount);
            }
            foreach (var key in order)
            {
                var protector = state.Player.FindFighter(key.ProtectorId) ?? state.Opponent.FindFighter(key.ProtectorId);
                if (protector == null || !protector.IsAlive || protector.CannotDie && protector.Health <= 0) continue;
                var source = string.IsNullOrEmpty(key.SourceId)
                    ? null
                    : state.Player.FindFighter(key.SourceId) ?? state.Opponent.FindFighter(key.SourceId);
                var redirected = (int)Math.Min(int.MaxValue, grouped[key]);
                if (redirected <= 0) continue;
                CommitRedirectDamage(state, source, protector, redirected, key.RootActionId, immediate: false);
                if (protector.Health <= 0 && !protector.CannotDie && !defeated.Contains(protector))
                    defeated.Add(protector);
            }
            return defeated;
        }

        private static void CommitRedirectDamage(BattleState state, FighterState source, FighterState protector,
            int redirected, string rootActionId, bool immediate)
        {
            var shieldLost = Math.Min(protector.Shield, redirected);
            var hpDamage = redirected - shieldLost;
            var hpLost = Math.Min(protector.Health, hpDamage);
            var statusesBefore = protector.Statuses?.Instances?.ConvertAll(s => s.Clone());
            protector.Shield = Math.Max(0, protector.Shield - shieldLost);
            var barrierBroken = BattleEngine.ConsumeBarrierShield(protector, shieldLost);
            if (!protector.CannotDie) protector.Health = Math.Max(0, protector.Health - hpLost);
            var evt = Emit(state, BattleEventKind.DamageApplied, source, protector, rootActionId, redirected, "Redirected damage.");
            evt.FormulaDamage = redirected;
            evt.ShieldLost = shieldLost;
            evt.HealthLost = protector.CannotDie ? 0 : hpLost;
            evt.HealthAfter = protector.Health;
            evt.ShieldAfter = protector.Shield;
            if (barrierBroken) evt.StatusesAfter = protector.Statuses.Instances.ConvertAll(s => s.Clone());
            if (!immediate) evt.Timing = CardEffectTiming.AfterAction;
            if (barrierBroken)
                CharacterPassiveRuntime.RecordStatusRemovals(state, source, protector, statusesBefore,
                    StatusRemovalReason.Broken, rootActionId);
            if (protector.Health <= 0 && !protector.CannotDie)
            {
                var redirectedResult = new DamageResult
                {
                    FormulaDamage = redirected, CalculatedDamage = redirected,
                    ShieldLost = shieldLost, HealthLost = hpLost,
                    RemainingHealth = protector.Health, RemainingShield = protector.Shield, Executed = true
                };
                NotifyDamageCommitted(state, source, protector, redirectedResult, new CombatPolicyReceipt(), rootActionId);
            }
        }

        private static List<(FighterState Owner, CombatPolicyDefinition Policy)> BeforeDefeatPolicies(BattleState state, FighterState target)
        {
            var result = new List<(FighterState, CombatPolicyDefinition)>();
            if (target == null) return result;
            foreach (var p in Policies(target))
                if (p.Targets == null || p.Targets.IncludeOwner)
                    result.Add((target, p));
            if (state != null)
            {
                foreach (var teammate in state.Team(target.Side).Fighters)
                {
                    if (teammate == null || teammate.Id == target.Id || !teammate.IsAlive || teammate.Health <= 0) continue;
                    foreach (var p in Policies(teammate))
                    {
                        if (p.Kind != CombatPolicyKind.BeforeDefeat || p.Targets == null) continue;
                        if (p.Targets.Relation != PassiveRelation.Allies && p.Targets.Relation != PassiveRelation.Any) continue;
                        if (!p.Targets.IncludeReserve && target.IsReserve) continue;
                        if (!string.IsNullOrEmpty(p.Targets.TraitId) && !target.HasTrait(p.Targets.TraitId)) continue;
                        if (!string.IsNullOrEmpty(p.Targets.AttributeId) && target.Definition?.AttributeId != p.Targets.AttributeId) continue;
                        result.Add((teammate, p));
                    }
                }
            }
            return result;
        }

        private static List<CombatPolicyDefinition> Policies(FighterState target)
        {
            var result = new List<CombatPolicyDefinition>(target?.Definition?.Passive?.Policies ?? new List<CombatPolicyDefinition>());
            result.RemoveAll(p => p == null);
            result.Sort((a, b) => a.Priority != b.Priority ? b.Priority.CompareTo(a.Priority) : StringComparer.Ordinal.Compare(a.Id, b.Id));
            return result;
        }

        private static bool Eligible(BattleState state, FighterState owner, FighterState actor,
            CombatPolicyDefinition policy, bool pendingDefeat = false)
        {
            var gate = policy.Gate;
            if (gate == null || !owner.IsAlive || !pendingDefeat && owner.Health <= 0 ||
                owner.ConstellationTier < gate.MinimumTier || owner.ConstellationTier > gate.MaximumTier ||
                (gate.Modes & state.Mode) == 0 ||
                gate.Presence == PassivePresence.LivingActive && owner.IsReserve ||
                gate.Presence == PassivePresence.LivingReserve && !owner.IsReserve) return false;
            return CardEffectSystem.ConditionsPass(policy.Conditions, new CardEffectContext {
                Battle = state, EffectOwner = owner, Actor = actor ?? owner, SelectedTarget = owner }, owner);
        }

        private static BattleEvent Emit(BattleState state, BattleEventKind kind, FighterState source,
            FighterState target, string root, int amount, string message)
        {
            var result = new BattleEvent { Id = state.Events.Count + 1, Kind = kind, SourceId = source?.Id,
                TargetId = target?.Id, RootActionId = root, Amount = amount, Message = message };
            state.Events.Add(result); return result;
        }

        private static void Trace(BattleState state, FighterState owner, string policyId, string trigger,
            bool fired, string reason, string root)
        {
            if (!state.CapturePassiveTrace) return;
            state.PassiveTrace.Add(new PassiveRuleTrace { OwnerId = owner.Id, RuleId = policyId, Trigger = trigger,
                Fired = fired, ConditionsPassed = fired, Reason = reason, RootActionId = root,
                FirstEventIndex = fired ? Math.Max(0, state.Events.Count - 1) : state.Events.Count,
                EventCount = fired ? 1 : 0 });
        }
    }
}
