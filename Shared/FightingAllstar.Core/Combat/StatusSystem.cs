using System;
using System.Collections.Generic;
using System.Numerics;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    [Serializable]
    public sealed class StatusSnapshot
    {
        public string GrantingAbilityId;
        public int GrantingRank;
        public int GrantingTier;
        public int TriggeringHealthDamage;
        /// <summary>Final resolved damage summed by the granting operation, independently of HP/shield allocation.</summary>
        public long ResolvedDamage;
        public int SourceAttack;
        public int SourceDefense;
        public int SourceMaxHealth;
        public StatBlock SourceStats;
        public int TargetMaxHealth;
        public int FixedAmount;
        public StatusSnapshot Clone()
        {
            var copy = (StatusSnapshot)MemberwiseClone();
            copy.SourceStats = SourceStats?.Clone();
            return copy;
        }
    }

    [Serializable]
    public sealed class StatusTransferLink
    {
        public string FighterId;
        public string InstanceId;
        public StatusTransferLink Clone() => (StatusTransferLink)MemberwiseClone();
    }

    [Serializable]
    public sealed class StatusInstance
    {
        public string InstanceId;
        public string ParentInstanceId;
        public string ParentFighterId;
        public string EntityInstanceId;
        public List<StatusTransferLink> TransferLinks = new List<StatusTransferLink>();
        public int DamageTaken;
        public string RecipeId;
        public string SourceFighterId;
        public TeamSide SourceSide;
        public string TargetFighterId;
        public string RootActionId;
        public EffectOrigin Origin;
        public StatusRecipeDefinition Recipe;
        public StatusSnapshot Snapshot = new StatusSnapshot();
        public int PotencyBp;
        public int StackCount = 1;
        public int RemainingDuration;
        public int ShieldRemaining;
        public int CounterTriggersRemaining;
        public int SurviveLethalChargesRemaining;
        public string SurviveLethalRootActionId;
        public bool SkipNextDurationClock;
        public long AppliedOrder;
        // Duration refreshes must not change passive/taunt ordering, but are fresh clock applications.
        public long LastAppliedOrder;

        public StatusInstance Clone() => new StatusInstance { InstanceId = InstanceId, RecipeId = RecipeId,
            SourceFighterId = SourceFighterId, SourceSide = SourceSide, TargetFighterId = TargetFighterId,
            ParentInstanceId = ParentInstanceId, ParentFighterId = ParentFighterId, EntityInstanceId = EntityInstanceId, DamageTaken = DamageTaken,
            TransferLinks = TransferLinks?.ConvertAll(link => link.Clone()) ?? new List<StatusTransferLink>(),
            RootActionId = RootActionId, Origin = Origin, Recipe = Recipe?.Clone(), Snapshot = Snapshot?.Clone(), PotencyBp = PotencyBp,
            StackCount = StackCount, RemainingDuration = RemainingDuration,
            ShieldRemaining = ShieldRemaining, CounterTriggersRemaining = CounterTriggersRemaining,
            SurviveLethalChargesRemaining = SurviveLethalChargesRemaining, SurviveLethalRootActionId = SurviveLethalRootActionId,
            SkipNextDurationClock = SkipNextDurationClock, AppliedOrder = AppliedOrder, LastAppliedOrder = LastAppliedOrder };
    }

    public enum StatusApplyOutcome { Rejected, Added, Refreshed, Replaced, Stacked, IgnoredWeaker }

    public sealed class StatusApplyRequest
    {
        public StatusRecipeDefinition Recipe;
        public string InstanceId;
        public string SourceFighterId;
        public TeamSide SourceSide;
        public string TargetFighterId;
        public string RootActionId;
        public EffectOrigin Origin;
        public StatusSnapshot Snapshot;
        public int PotencyBp;
        public int StackCount = 1;
        public int Duration;
        public bool SkipNextDurationClock;
        public long AppliedOrder;
    }

    public sealed class StatusApplyResult
    {
        public StatusApplyOutcome Outcome;
        public StatusInstance Instance;
        public string Reason;
        public bool Accepted => Outcome != StatusApplyOutcome.Rejected && Outcome != StatusApplyOutcome.IgnoredWeaker;
    }

    public sealed class StatusTick
    {
        public ElementId Element;
        public DotType DotType;
        public string StatusInstanceId;
        public string RecipeId;
        public string SourceFighterId;
        public string TargetFighterId;
        public DamageFamily Family;
        public int Amount;
        public bool ConsumeOnTrigger;
    }

    /// <summary>Owns all mutable status instances for one fighter.</summary>
    [Serializable]
    public sealed partial class StatusContainer
    {
        public List<StatusInstance> Instances = new List<StatusInstance>();

        public StatusContainer Clone()
        {
            var copy = new StatusContainer();
            if (Instances != null) foreach (var instance in Instances) copy.Instances.Add(instance?.Clone());
            return copy;
        }

        public StatusApplyResult Apply(StatusApplyRequest request)
        {
            var result = ApplyCore(request);
            if (result.Accepted && result.Instance != null)
                result.Instance.LastAppliedOrder = request.AppliedOrder;
            // Accepted reapplications reclaim taunt priority, including duration-only refreshes.
            // Preserve the original ordering of all other statuses (e.g. passive execution order).
            if (result.Accepted && result.Instance?.Recipe?.HasTaunt == true)
                result.Instance.AppliedOrder = request.AppliedOrder;
            return result;
        }

        private StatusApplyResult ApplyCore(StatusApplyRequest request)
        {
            var recipe = request?.Recipe;
            StandardDotRules.Normalize(recipe);
            if (recipe == null || string.IsNullOrWhiteSpace(recipe.Id))
                return Rejected("A status recipe with a stable id is required.");
            recipe.NormalizePolarity();
            if (string.IsNullOrWhiteSpace(request.TargetFighterId)) return Rejected("A target fighter id is required.");
            if (recipe.DurationClock != StatusDurationClock.Permanent && ResolveDuration(request) <= 0)
                return Rejected("A temporary status requires a positive duration.");
            if (Instances == null) Instances = new List<StatusInstance>();

            var matches = FindIdentityMatches(recipe, request.SourceFighterId);
            if (recipe.Stacking == StatusStackingPolicy.IndependentStacks)
                return AddIndependent(request, matches);
            if (matches.Count == 0) return Added(CreateInstance(request));

            if (recipe.Stacking == StatusStackingPolicy.IgnoreExisting)
                return Result(StatusApplyOutcome.IgnoredWeaker, matches[0], "Status already active.");
            var current = matches[matches.Count - 1];
            var incoming = CreateInstance(request);
            if ((current.Recipe?.Behavior & StatusBehavior.Barrier) != 0 &&
                (incoming.Recipe?.Behavior & StatusBehavior.Barrier) != 0)
            {
                var remainingDuration = current.RemainingDuration;
                var skipNextDurationClock = current.SkipNextDurationClock;
                ReplacePayload(current, incoming);
                current.RemainingDuration = incoming.Recipe.BarrierDurationPolicy == BarrierDurationPolicy.Refresh
                    ? Math.Max(remainingDuration, incoming.RemainingDuration)
                    : incoming.RemainingDuration;
                current.SkipNextDurationClock = incoming.Recipe.BarrierDurationPolicy == BarrierDurationPolicy.Refresh
                    ? skipNextDurationClock || incoming.SkipNextDurationClock
                    : incoming.SkipNextDurationClock;
                return Result(StatusApplyOutcome.Replaced, current);
            }
            switch (recipe.Stacking)
            {
                case StatusStackingPolicy.RefreshDuration:
                    if ((incoming.Recipe.Reactions.Count > 0 || incoming.Recipe.StanceChildren.Exists(c => c?.Reactions?.Count > 0)) &&
                        !string.IsNullOrEmpty(incoming.Snapshot.GrantingAbilityId))
                        ReplacePayload(current, incoming);
                    RefreshDuration(current, incoming);
                    return Result(StatusApplyOutcome.Refreshed, current);
                case StatusStackingPolicy.AddStacks:
                    var combinedStacks = Math.Min(Math.Max(1, recipe.MaxStacks),
                        current.StackCount + Math.Max(1, incoming.StackCount));
                    if (CompareStrength(incoming, current) > 0) ReplacePayload(current, incoming);
                    current.StackCount = combinedStacks;
                    RefreshDuration(current, incoming);
                    return Result(StatusApplyOutcome.Stacked, current);
                case StatusStackingPolicy.ReplaceAlways:
                    ReplacePayload(current, incoming);
                    current.RemainingDuration = incoming.RemainingDuration;
                    current.SkipNextDurationClock = incoming.SkipNextDurationClock;
                    return Result(StatusApplyOutcome.Replaced, current);
                case StatusStackingPolicy.RefreshStronger:
                default:
                    var strength = CompareStrength(incoming, current);
                    if (strength == 0 && incoming.RemainingDuration > current.RemainingDuration)
                        strength = 1;
                    if (strength > 0)
                    {
                        ReplacePayload(current, incoming);
                        current.RemainingDuration = incoming.RemainingDuration;
                        current.SkipNextDurationClock = incoming.SkipNextDurationClock;
                        if (current.Recipe != null && incoming.Recipe != null)
                            current.Recipe.DurationClock = incoming.Recipe.DurationClock;
                        return Result(StatusApplyOutcome.Replaced, current);
                    }
                    if (strength == 0)
                    {
                        RefreshDuration(current, incoming);
                        return Result(StatusApplyOutcome.Refreshed, current);
                    }
                    return Result(StatusApplyOutcome.IgnoredWeaker, current,
                        "A stronger status is already active.");
            }
        }

        public int Remove(StatusPolarity polarity, bool removeAll, string recipeId = null, string requiredTag = null)
            => Remove(polarity, removeAll ? int.MaxValue : 1, recipeId, requiredTag);

        public int Remove(StatusPolarity polarity, int maxCount, string recipeId = null, string requiredTag = null)
        {
            if (Instances == null || maxCount <= 0) return 0;
            var candidates = new List<(StatusInstance Instance, int Index)>();
            for (var i = 0; i < Instances.Count; i++)
            {
                var instance = Instances[i];
                if (instance?.Recipe == null ||
                    instance.Recipe.StructuralEntityMarker ||
                    (instance.Recipe.Color == StatusColor.Grey && string.IsNullOrEmpty(recipeId) && string.IsNullOrEmpty(requiredTag)) ||
                    instance.Recipe.Polarity != polarity) continue;
                if (!string.IsNullOrEmpty(recipeId) && instance.RecipeId != recipeId) continue;
                if (!string.IsNullOrEmpty(requiredTag) && instance.Recipe.Tags?.Contains(requiredTag) != true) continue;
                candidates.Add((instance, i));
            }
            if (candidates.Count == 0) return 0;
            // FIFO: remove oldest matching statuses first; break ties by list insertion order.
            candidates.Sort((a, b) =>
            {
                var order = a.Instance.AppliedOrder.CompareTo(b.Instance.AppliedOrder);
                return order != 0 ? order : a.Index.CompareTo(b.Index);
            });
            var removed = 0;
            foreach (var candidate in candidates)
            {
                if (Instances.Remove(candidate.Instance)) removed++;
                if (removed >= maxCount) break;
            }
            RemoveOrphans();
            return removed;
        }

        public bool RemoveInstance(string instanceId)
        {
            if (Instances == null || string.IsNullOrEmpty(instanceId)) return false;
            var index = Instances.FindIndex(instance => instance?.InstanceId == instanceId);
            if (index < 0) return false;
            Instances.RemoveAt(index);
            RemoveOrphans();
            return true;
        }

        internal int PurgeForFreeze(StatusInstance freeze)
        {
            if (Instances == null) return 0;
            long shieldBefore = 0;
            foreach (var status in Instances) shieldBefore += Math.Max(0, status?.ShieldRemaining ?? 0);
            // Grey parents retain their dependent payload; children of removed parents still expire below.
            var retained = new HashSet<StatusInstance>(Instances.FindAll(status =>
                status == freeze || status?.Recipe?.Color == StatusColor.Grey));
            bool changed;
            do
            {
                changed = false;
                foreach (var status in Instances)
                    if (status != null && !retained.Contains(status) && !string.IsNullOrEmpty(status.ParentInstanceId) &&
                        Instances.Exists(parent => parent?.InstanceId == status.ParentInstanceId && retained.Contains(parent)))
                        changed |= retained.Add(status);
            } while (changed);
            Instances.RemoveAll(status => status?.Recipe != null && !retained.Contains(status));
            RemoveOrphans();
            long shieldAfter = 0;
            foreach (var status in Instances) shieldAfter += Math.Max(0, status?.ShieldRemaining ?? 0);
            return (int)Math.Min(int.MaxValue, shieldBefore - shieldAfter);
        }

        internal int PurgeStances()
        {
            if (Instances == null) return 0;
            long shieldBefore = 0;
            foreach (var status in Instances) shieldBefore += Math.Max(0, status?.ShieldRemaining ?? 0);
            Instances.RemoveAll(IsStance);
            RemoveOrphans();
            long shieldAfter = 0;
            foreach (var status in Instances) shieldAfter += Math.Max(0, status?.ShieldRemaining ?? 0);
            return (int)Math.Min(int.MaxValue, shieldBefore - shieldAfter);
        }

        private static bool IsStance(StatusInstance status) => status?.Recipe != null && !status.Recipe.StructuralEntityMarker &&
            ((status.Recipe.Behavior & StatusBehavior.Stance) != 0 ||
             status.Recipe.Tags?.Contains(CombatTags.Stance) == true);

        private void RemoveOrphans(List<StatusInstance> removed = null)
        {
            bool changed;
            do
            {
                changed = false;
                for (var i = Instances.Count - 1; i >= 0; i--)
                {
                    var item = Instances[i];
                    if (string.IsNullOrEmpty(item?.ParentInstanceId) ||
                        !string.IsNullOrEmpty(item.ParentFighterId) && item.ParentFighterId != item.TargetFighterId ||
                        Instances.Exists(parent => parent.InstanceId == item.ParentInstanceId)) continue;
                    removed?.Add(item.Clone());
                    Instances.RemoveAt(i);
                    changed = true;
                }
            } while (changed);
        }

        public int Count(StatusPolarity? polarity = null, string requiredTag = null, string recipeId = null,
            string sourceFighterId = null)
        {
            if (Instances == null) return 0;
            var count = 0;
            foreach (var instance in Instances)
            {
                if (instance?.Recipe == null || (polarity.HasValue && instance.Recipe.Polarity != polarity.Value)) continue;
                if (instance.Recipe.StructuralEntityMarker && string.IsNullOrEmpty(requiredTag) && string.IsNullOrEmpty(recipeId)) continue;
                if (!string.IsNullOrEmpty(recipeId) && instance.RecipeId != recipeId) continue;
                if (!string.IsNullOrEmpty(sourceFighterId) && instance.SourceFighterId != sourceFighterId) continue;
                if (!string.IsNullOrEmpty(requiredTag) &&
                    (instance.Recipe.Tags == null || !instance.Recipe.Tags.Contains(requiredTag))) continue;
                count += instance.Recipe.Stacking == StatusStackingPolicy.AddStacks ? Math.Max(1, instance.StackCount) : 1;
            }
            return count;
        }

        public List<StatusInstance> Advance(StatusDurationClock clock, string sourceFighterId = null,
            long maximumAppliedOrder = long.MaxValue)
        {
            var expired = new List<StatusInstance>();
            if (Instances == null) return expired;
            for (var i = Instances.Count - 1; i >= 0; i--)
            {
                var instance = Instances[i];
                if (instance?.Recipe == null || instance.Recipe.DurationClock != clock ||
                    Math.Max(instance.AppliedOrder, instance.LastAppliedOrder) > maximumAppliedOrder ||
                    (clock == StatusDurationClock.SourceTurnEnd && instance.SourceFighterId != sourceFighterId)) continue;
                if (instance.SkipNextDurationClock) { instance.SkipNextDurationClock = false; continue; }
                if (--instance.RemainingDuration > 0) continue;
                expired.Add(instance.Clone());
                Instances.RemoveAt(i);
            }
            RemoveOrphans(expired);
            expired.Reverse();
            return expired;
        }

        internal static int ComputeTickAmount(StatusInstance instance)
        {
            if (instance?.Recipe?.PeriodicDamage == null) return 0;
            StandardDotRules.Normalize(instance.Recipe);
            var periodic = instance.Recipe.PeriodicDamage;
            var basis = periodic.Scaling switch
            {
                StatusSnapshotScaling.TriggeringHealthDamage => instance.Snapshot?.TriggeringHealthDamage ?? 0,
                StatusSnapshotScaling.SourceAttack => instance.Snapshot?.SourceAttack ?? 0,
                StatusSnapshotScaling.TargetMaxHealth => instance.Snapshot?.TargetMaxHealth ?? 0,
                _ => periodic.FixedAmount > 0 ? periodic.FixedAmount : instance.Snapshot?.FixedAmount ?? 0
            };
            var amount = (int)BigInteger.Min(int.MaxValue, BigInteger.Divide(
                new BigInteger(Math.Max(0, basis)) * Math.Max(0, periodic.CoefficientBp), 10000));
            return (int)Math.Min(int.MaxValue, (long)amount * Math.Max(1, instance.StackCount));
        }

        public List<StatusTick> CollectTicks(StatusTickTiming timing, long maximumAppliedOrder = long.MaxValue)
        {
            var ticks = new List<StatusTick>();
            if (Instances == null) return ticks;
            foreach (var instance in Instances)
            {
                if (instance?.Recipe == null) continue;
                StandardDotRules.Normalize(instance.Recipe);
                if ((instance.Recipe.Behavior & (StatusBehavior.DamageOverTime | StatusBehavior.Triggered)) == 0) continue;
                var periodic = instance.Recipe.PeriodicDamage;
                if (periodic == null || periodic.Timing != timing ||
                    (timing == StatusTickTiming.TargetTurnStart &&
                        Math.Max(instance.AppliedOrder, instance.LastAppliedOrder) > maximumAppliedOrder)) continue;
                var totalAmount = ComputeTickAmount(instance);
                if (totalAmount <= 0 && !periodic.ConsumeOnTrigger && timing != StatusTickTiming.WhenTargetTakesDamage) continue;
                ticks.Add(new StatusTick { StatusInstanceId = instance.InstanceId, RecipeId = instance.RecipeId,
                    SourceFighterId = instance.SourceFighterId, TargetFighterId = instance.TargetFighterId,
                    Family = periodic.Family, Element = periodic.Element, DotType = StandardDotRules.TypeFor(instance.Recipe),
                    Amount = totalAmount,
                    ConsumeOnTrigger = periodic.ConsumeOnTrigger });
            }
            return ticks;
        }

        private List<StatusInstance> FindIdentityMatches(StatusRecipeDefinition recipe, string sourceFighterId)
        {
            var matches = new List<StatusInstance>();
            foreach (var instance in Instances)
                if (instance != null && string.IsNullOrEmpty(instance.ParentInstanceId) && instance.RecipeId == recipe.Id &&
                    instance.Recipe?.StructuralEntityMarker == recipe.StructuralEntityMarker &&
                    (recipe.Identity == StatusIdentityScope.Recipe || instance.SourceFighterId == sourceFighterId))
                    matches.Add(instance);
            matches.Sort((a, b) => a.AppliedOrder.CompareTo(b.AppliedOrder));
            return matches;
        }

        private StatusApplyResult AddIndependent(StatusApplyRequest request, List<StatusInstance> matches)
        {
            var cap = Math.Max(1, request.Recipe.MaxStacks);
            var toAdd = Math.Max(1, request.StackCount);
            StatusInstance lastAdded = null;
            for (var i = 0; i < toAdd; i++)
            {
                while (matches.Count >= cap)
                {
                    var oldest = matches[0];
                    Instances.Remove(oldest);
                    matches.RemoveAt(0);
                }
                RemoveOrphans();
                var instance = CreateInstance(request);
                instance.StackCount = 1;
                if (i > 0 && !string.IsNullOrEmpty(request.InstanceId))
                {
                    instance.InstanceId = $"{request.InstanceId}_{i}";
                }
                matches.Add(instance);
                if (i == toAdd - 1)
                {
                    return Added(instance);
                }
                Instances.Add(instance);
            }
            return Added(lastAdded ?? CreateInstance(request));
        }

        private StatusInstance CreateInstance(StatusApplyRequest request) => new StatusInstance {
            InstanceId = request.InstanceId, RecipeId = request.Recipe.Id, SourceFighterId = request.SourceFighterId,
            SourceSide = request.SourceSide, TargetFighterId = request.TargetFighterId, RootActionId = request.RootActionId,
            Origin = request.Origin,
            Recipe = request.Recipe.Clone(), Snapshot = request.Snapshot?.Clone() ?? new StatusSnapshot(),
            PotencyBp = request.PotencyBp != 0 ? request.PotencyBp : request.Recipe.DefaultPotencyBp,
            StackCount = Math.Min(Math.Max(1, request.Recipe.MaxStacks), Math.Max(1, request.StackCount)),
            RemainingDuration = request.Recipe.DurationClock == StatusDurationClock.Permanent ? int.MaxValue : ResolveDuration(request),
            CounterTriggersRemaining = Math.Max(0, request.Recipe.CounterMaxTriggers),
            SurviveLethalChargesRemaining = Math.Max(0, request.Recipe.SurviveLethalCharges),
            SkipNextDurationClock = request.SkipNextDurationClock, AppliedOrder = request.AppliedOrder };

        private static int ResolveDuration(StatusApplyRequest request) => request.Duration > 0
            ? request.Duration : request.Recipe.DefaultDuration;

        private static int CompareStrength(StatusInstance left, StatusInstance right)
        {
            var result = ModifierStrength(left).CompareTo(ModifierStrength(right));
            if (result != 0) return result;
            result = PeriodicDamageStrength(left).CompareTo(PeriodicDamageStrength(right));
            if (result != 0) return result;
            result = PeriodicHealingStrength(left).CompareTo(PeriodicHealingStrength(right));
            if (result != 0) return result;
            result = BarrierStrength(left).CompareTo(BarrierStrength(right));
            if (result != 0) return result;
            result = RecipeEffectStrength(left.Recipe).CompareTo(RecipeEffectStrength(right.Recipe));
            if (result != 0) return result;
            return left.PotencyBp.CompareTo(right.PotencyBp);
        }

        private static long ModifierStrength(StatusInstance instance)
        {
            long value = 0;
            if (instance?.Recipe?.Modifiers != null && (instance.Recipe.Behavior & StatusBehavior.Stat) != 0)
                foreach (var modifier in instance.Recipe.Modifiers)
            {
                if (modifier == null) continue;
                var amount = StatusSystem.ResolveModifierAmount(modifier, instance);
                var magnitude = modifier.ResolvedOperation == ModifierOperation.Multiplier
                    ? BigInteger.Abs(amount - 10000) : BigInteger.Abs(amount);
                value = (long)BigInteger.Min(long.MaxValue, new BigInteger(value) + magnitude);
            }
            return value;
        }

        private static long PeriodicDamageStrength(StatusInstance instance)
        {
            var recipe = instance?.Recipe;
            StandardDotRules.Normalize(recipe);
            if (recipe?.PeriodicDamage == null || (recipe.Behavior & StatusBehavior.DamageOverTime) == 0) return 0;
            var periodic = recipe.PeriodicDamage;
            long basis = periodic.Scaling switch
            {
                StatusSnapshotScaling.TriggeringHealthDamage => instance.Snapshot?.TriggeringHealthDamage ?? 0,
                StatusSnapshotScaling.SourceAttack => instance.Snapshot?.SourceAttack ?? 0,
                StatusSnapshotScaling.TargetMaxHealth => instance.Snapshot?.TargetMaxHealth ?? 0,
                _ => periodic.FixedAmount > 0 ? periodic.FixedAmount : instance.Snapshot?.FixedAmount ?? 0
            };
            return periodic.Scaling == StatusSnapshotScaling.Fixed
                ? Math.Abs(basis)
                : (long)BigInteger.Min(long.MaxValue, BigInteger.Divide(
                    new BigInteger(Math.Abs(basis)) * Math.Abs((long)periodic.CoefficientBp), 10000));
        }

        private static long PeriodicHealingStrength(StatusInstance instance)
        {
            var periodic = instance?.Recipe?.PeriodicHealing;
            if (periodic == null || (instance.Recipe.Behavior & StatusBehavior.Heal) == 0) return 0;
            long basis = periodic.Scaling switch
            {
                StatusHealScaling.SourceAttack => instance.Snapshot?.SourceAttack ?? 0,
                StatusHealScaling.TargetMaxHealth => instance.Snapshot?.TargetMaxHealth ?? 0,
                StatusHealScaling.Fixed => periodic.FixedAmount > 0 ? periodic.FixedAmount : instance.Snapshot?.FixedAmount ?? 0,
                StatusHealScaling.TargetMissingHealth => 10000,
                _ => 10000
            };
            return periodic.Scaling == StatusHealScaling.Fixed
                ? Math.Abs(basis)
                : (long)BigInteger.Min(long.MaxValue, BigInteger.Divide(
                    new BigInteger(Math.Abs(basis)) * Math.Abs((long)periodic.CoefficientBp), 10000));
        }

        private static long BarrierStrength(StatusInstance instance) =>
            BarrierCapacity(instance);

        public static int BarrierCapacity(StatusInstance instance)
        {
            var recipe = instance?.Recipe;
            if (recipe == null || (recipe.Behavior & StatusBehavior.Barrier) == 0) return 0;
            long basis = recipe.BarrierSourceStat switch
            {
                BarrierSourceStat.ResolvedDamage => instance.Snapshot?.ResolvedDamage ?? 0,
                BarrierSourceStat.Defense => instance.Snapshot?.SourceDefense ?? 0,
                BarrierSourceStat.MaxHealth => instance.Snapshot?.SourceMaxHealth ?? 0,
                _ => instance.Snapshot?.SourceAttack ?? 0
            };
            return (int)BigInteger.Min(int.MaxValue,
                new BigInteger(Math.Max(0, basis)) * Math.Max(0, recipe.BarrierCoefficientBp) / 10000);
        }

        private static long RecipeEffectStrength(StatusRecipeDefinition recipe)
        {
            if (recipe == null) return 0;
            long value = Math.Abs((long)recipe.RecoverDamageTakenBp) + Math.Abs((long)recipe.IgnoreCritResistanceBp) +
                Math.Abs((long)recipe.IgnoreCritDefenseBp) + Math.Max(0, recipe.SurviveLethalCharges) +
                Math.Abs((long)recipe.BreakDamageBonusBp);
            value += Math.Abs((long)recipe.EndTurnPowerGaugeLoss) + Math.Abs((long)recipe.PowerGaugeGainBp) +
                Math.Abs((long)recipe.PhysicalDamageReceivedBp) + Math.Abs((long)recipe.BaseDamageReductionBp);
            if (recipe.DebuffImmunity) value++;
            if (recipe.AdditionalDamageImmunity) value++;
            if (recipe.DamageImmunity) value++;
            if (recipe.EvadeAttacks) value++;
            if (recipe.ForceTargetSource) value++;
            if (recipe.HasTaunt) value++;
            if (recipe.DisableMask != CardCategoryMask.None) value++;
            return value;
        }

        private static void ReplacePayload(StatusInstance current, StatusInstance incoming)
        {
            current.SourceFighterId = incoming.SourceFighterId;
            current.SourceSide = incoming.SourceSide;
            current.RootActionId = incoming.RootActionId;
            current.Origin = incoming.Origin;
            current.Recipe = incoming.Recipe.Clone();
            current.Snapshot = incoming.Snapshot.Clone();
            current.PotencyBp = incoming.PotencyBp;
            current.StackCount = incoming.StackCount;
            current.CounterTriggersRemaining = incoming.CounterTriggersRemaining;
            current.SurviveLethalChargesRemaining = incoming.SurviveLethalChargesRemaining;
            current.SurviveLethalRootActionId = null;
        }

        private static void RefreshDuration(StatusInstance current, StatusInstance incoming)
        {
            current.RemainingDuration = Math.Max(current.RemainingDuration, incoming.RemainingDuration);
            current.SkipNextDurationClock |= incoming.SkipNextDurationClock;
            if (current.Recipe != null && incoming.Recipe != null)
                current.Recipe.DurationClock = incoming.Recipe.DurationClock;
        }

        private StatusApplyResult Added(StatusInstance instance)
        {
            Instances.Add(instance);
            return Result(StatusApplyOutcome.Added, instance);
        }

        private static StatusApplyResult Result(StatusApplyOutcome outcome, StatusInstance instance,
            string reason = null) =>
            new StatusApplyResult { Outcome = outcome, Instance = instance, Reason = reason };

        private static StatusApplyResult Rejected(string reason) =>
            new StatusApplyResult { Outcome = StatusApplyOutcome.Rejected, Reason = reason };
    }

    public static class StatusSystem
    {
        internal static bool EndsOnOwnerDefeat(StatusInstance status) =>
            status != null && EndsOnOwnerDefeat(status.Recipe, status.Origin);

        internal static bool EndsOnOwnerDefeat(StatusRecipeDefinition recipe, EffectOrigin origin) =>
            recipe != null && (origin == EffectOrigin.CharacterPassive ||
                recipe.BreakRule == StatusBreakRule.OnSourceDefeated);

        private static readonly StatId[] StatIds = (StatId[])Enum.GetValues(typeof(StatId));
        public const string FreezeRecipeId = "status.debuff.freeze";
        public const string PetrifyRecipeId = "status.debuff.petrify";

        public static bool IsFrozen(FighterState fighter) =>
            fighter?.Statuses?.Instances?.Exists(s => s?.RecipeId == FreezeRecipeId) == true;

        public static bool IsPetrified(FighterState fighter) =>
            fighter?.Statuses?.Instances?.Exists(s => s?.RecipeId == PetrifyRecipeId) == true;

        public static bool BlocksNonGreyStatuses(FighterState fighter) =>
            fighter?.Statuses?.Instances?.Exists(s => s != null &&
                (s.RecipeId == FreezeRecipeId || s.RecipeId == PetrifyRecipeId || s.Recipe?.BlocksNonGreyStatusesWhileActive == true)) == true;

        public static bool IsFreezeRecoveryActive(FighterState fighter) =>
            fighter != null && fighter.OwnerTurnsCompleted < fighter.FreezeRecoveryUntilOwnerTurn;

        public static bool IsDebuffImmune(FighterState fighter) =>
            fighter?.Statuses?.Instances?.Exists(s => s?.Recipe?.DebuffImmunity == true) == true;

        private static bool IsStunOrParalyze(StatusRecipeDefinition recipe)
        {
            if (recipe == null || recipe.StructuralEntityMarker) return false;
            if (recipe.DebuffImmunity || recipe.CardDisableImmunityMask != CardCategoryMask.None ||
                recipe.ImmuneStatusTags?.Count > 0 ||
                recipe.Id?.IndexOf(".immune.", StringComparison.OrdinalIgnoreCase) >= 0 ||
                recipe.Id?.StartsWith("immune.", StringComparison.OrdinalIgnoreCase) == true)
                return false;
            if (recipe.Tags?.Contains(CombatTags.Stun) == true ||
                recipe.Tags?.Contains(CombatTags.Paralyze) == true) return true;
            return string.Equals(recipe.Id, "stun", StringComparison.OrdinalIgnoreCase) ||
                recipe.Id?.EndsWith(".stun", StringComparison.OrdinalIgnoreCase) == true ||
                string.Equals(recipe.Id, "paralyze", StringComparison.OrdinalIgnoreCase) ||
                recipe.Id?.EndsWith(".paralyze", StringComparison.OrdinalIgnoreCase) == true;
        }

        // Called only for an attack contact, never for periodic damage. The caller publishes its hit snapshot.
        public static int GetFreezeBreakBonusBp(FighterState fighter)
        {
            var instances = fighter?.Statuses?.Instances;
            if (instances == null) return 0;
            var bonus = 0;
            foreach (var status in instances)
                if (status?.RecipeId == FreezeRecipeId && status.Recipe != null)
                    bonus = Math.Max(bonus, Math.Max(0, status.Recipe.BreakDamageBonusBp));
            return bonus;
        }

        public static bool BreakFreezeOnAttack(FighterState fighter) => BreakFreezeOnAttack(fighter, out _);

        public static bool BreakFreezeOnAttack(FighterState fighter, out int breakDamageBonusBp)
        {
            breakDamageBonusBp = GetFreezeBreakBonusBp(fighter);
            return fighter?.Statuses?.Instances?.RemoveAll(s => s?.RecipeId == FreezeRecipeId) > 0;
        }

        private static readonly StatId[] BasicStatExpansionOrder = { StatId.Attack, StatId.Defense, StatId.MaxHealth };

        public static string CanonicalBasicStatRecipeId(StatId stat, bool increase) => stat switch
        {
            StatId.Attack => increase ? "status.increase.attack" : "status.decrease.atk",
            StatId.Defense => increase ? "status.increase.DEF" : "status.decrease.defense",
            StatId.MaxHealth => increase ? "status.increase.hp" : "status.decrease.hp",
            _ => null
        };

        private static string CanonicalBasicStatNameKey(StatId stat, bool increase) => stat switch
        {
            StatId.Attack => increase ? "ATK UP" : "Decrease ATK",
            StatId.Defense => increase ? "DEF Up" : "Decrease Defense",
            StatId.MaxHealth => increase ? "Increase HP" : "Decrease HP",
            _ => null
        };

        public static bool IsSplitBasicStatsRecipe(StatusRecipeDefinition recipe)
        {
            if (recipe == null || recipe.Color == StatusColor.Grey || recipe.Behavior != StatusBehavior.Stat)
                return false;
            if (recipe.Taunt || recipe.EvadeAttacks || recipe.DamageImmunity || recipe.DebuffImmunity ||
                recipe.AdditionalDamageImmunity || recipe.CardDisableImmunityMask != 0)
                return false;
            if (recipe.Reactions != null && recipe.Reactions.Count > 0) return false;
            if (recipe.StanceChildren != null && recipe.StanceChildren.Count > 0) return false;
            if (recipe.Modifiers == null || recipe.Modifiers.Count == 0) return false;
            return recipe.Modifiers.Exists(m => m != null &&
                m.ResolvedTarget == ModifierTarget.StatBundle &&
                m.ResolvedBundle == StatBundleKind.BasicStats);
        }

        /// <summary>
        /// Splits a plain BasicStats bundle status recipe into 3 separate ATK / DEF / HP recipes using canonical
        /// status IDs so each stat can be independently refreshed or replaced by other buffs/debuffs of the same ID.
        /// Non-BasicStats recipes are returned unchanged as a single-element list.
        /// </summary>
        public static List<StatusRecipeDefinition> ExpandBasicStatBundle(StatusRecipeDefinition recipe, int potencyBp = 0)
        {
            var expanded = new List<StatusRecipeDefinition>();
            if (recipe == null) return expanded;
            if (!IsSplitBasicStatsRecipe(recipe))
            {
                expanded.Add(recipe);
                return expanded;
            }

            var remainingModifiers = new List<StatModifierDefinition>();
            var resolvedPotency = potencyBp != 0 ? potencyBp : recipe.DefaultPotencyBp;
            foreach (var modifier in recipe.Modifiers)
            {
                if (modifier == null) continue;
                if (modifier.ResolvedTarget != ModifierTarget.StatBundle ||
                    modifier.ResolvedBundle != StatBundleKind.BasicStats)
                {
                    remainingModifiers.Add(modifier.Clone());
                    continue;
                }

                var effectiveAmount = modifier.ScaleByStatusPotency
                    ? (long)modifier.PotencyCoefficientBp * resolvedPotency / 10000
                    : modifier.Amount;
                if (modifier.ResolvedOperation == ModifierOperation.Multiplier) effectiveAmount -= 10000;
                var isIncrease = effectiveAmount > 0 || (effectiveAmount == 0 && recipe.Polarity != StatusPolarity.Debuff);

                foreach (var stat in BasicStatExpansionOrder)
                {
                    var part = recipe.Clone();
                    part.Id = CanonicalBasicStatRecipeId(stat, isIncrease);
                    part.NameKey = CanonicalBasicStatNameKey(stat, isIncrease);
                    var statModifier = modifier.Clone();
                    statModifier.Target = ModifierTarget.Stat;
                    statModifier.SerializedTarget = -1;
                    statModifier.Stat = stat;
                    statModifier.SerializedStat = -1;
                    statModifier.Bundle = StatBundleKind.None;
                    statModifier.SerializedBundle = -1;
                    statModifier.Operation = ModifierOperation.PercentOfBase;
                    statModifier.SerializedOperation = -1;
                    part.Modifiers = new List<StatModifierDefinition> { statModifier };
                    expanded.Add(part);
                }
            }

            if (remainingModifiers.Count > 0)
            {
                var remainder = recipe.Clone();
                remainder.Modifiers = remainingModifiers;
                expanded.Add(remainder);
            }

            if (expanded.Count == 0) expanded.Add(recipe);
            return expanded;
        }

        public static StatusApplyResult Apply(FighterState target, string sourceFighterId, TeamSide sourceSide,
            StatusRecipeDefinition recipe, string instanceId, string rootActionId, long appliedOrder,
            StatusSnapshot snapshot = null, int potencyBp = 0, int stackCount = 1, int duration = 0,
            bool skipNextDurationClock = false, EffectOrigin origin = EffectOrigin.Unspecified)
        {
            if (IsSplitBasicStatsRecipe(recipe))
            {
                var parts = ExpandBasicStatBundle(recipe, potencyBp);
                StatusApplyResult firstAccepted = null;
                StatusApplyResult firstResult = null;
                for (var i = 0; i < parts.Count; i++)
                {
                    var partId = string.IsNullOrEmpty(instanceId) ? instanceId : instanceId + ":basic:" + i;
                    var partResult = Apply(target, sourceFighterId, sourceSide, parts[i], partId, rootActionId,
                        appliedOrder + i, snapshot, potencyBp, stackCount, duration, skipNextDurationClock, origin);
                    firstResult ??= partResult;
                    if (partResult.Accepted && firstAccepted == null) firstAccepted = partResult;
                }
                return firstAccepted ?? firstResult ?? new StatusApplyResult { Outcome = StatusApplyOutcome.Rejected, Reason = "Empty BasicStats expansion." };
            }

            if (target == null || !target.IsAlive)
                return new StatusApplyResult { Outcome = StatusApplyOutcome.Rejected, Reason = "Target is not alive." };
            if (target.Statuses == null) target.Statuses = new StatusContainer();
            var previousMaxHealth = Math.Max(1, GetEffectiveStats(target).MaxHealth);
            recipe?.NormalizePolarity();
            if (recipe != null && !recipe.BypassDebuffImmunity &&
                target.Statuses.Instances.Exists(s => s?.Recipe != null &&
                    (s.Recipe.CardDisableImmunityMask & recipe.DisableMask) != 0))
                return new StatusApplyResult { Outcome = StatusApplyOutcome.Rejected, Reason = "Card-disable immunity." };
            if (recipe != null && recipe.Color != StatusColor.Grey && BlocksNonGreyStatuses(target))
                return new StatusApplyResult { Outcome = StatusApplyOutcome.Rejected, Reason = "Frozen/Petrified: non-grey statuses are blocked." };
            if (recipe?.Id == FreezeRecipeId && IsFreezeRecoveryActive(target))
                return new StatusApplyResult { Outcome = StatusApplyOutcome.Rejected, Reason = "Freeze recovery." };
            if (recipe != null && recipe.Polarity == StatusPolarity.Debuff && !recipe.BypassDebuffImmunity &&
                (target.Statuses.Instances.Exists(s => s?.Recipe != null && (s.Recipe.DebuffImmunity ||
                    s.Recipe.ImmuneStatusTags.Exists(tag => recipe.Tags.Contains(tag)))) ||
                 target.PassiveImmuneStatusTags?.Exists(tag => recipe.Tags.Exists(rt =>
                    string.Equals(rt, tag, StringComparison.OrdinalIgnoreCase))) == true))
                return new StatusApplyResult { Outcome = StatusApplyOutcome.Rejected, Reason = "Debuff immunity." };
            var result = target.Statuses.Apply(new StatusApplyRequest { Recipe = recipe, InstanceId = instanceId,
                SourceFighterId = sourceFighterId, SourceSide = sourceSide, TargetFighterId = target.Id,
                RootActionId = rootActionId, Origin = origin, Snapshot = snapshot, PotencyBp = potencyBp, StackCount = stackCount,
                Duration = duration, SkipNextDurationClock = skipNextDurationClock, AppliedOrder = appliedOrder });
            if (result.Accepted && recipe.Id == FreezeRecipeId)
            {
                target.Shield = Math.Max(0, target.Shield - target.Statuses.PurgeForFreeze(result.Instance));
                // Preserve the existing two target-turn recovery clock, including a skipped applying turn.
                target.FreezeRecoveryUntilOwnerTurn = target.OwnerTurnsCompleted + 2 + (skipNextDurationClock ? 1 : 0);
            }
            else if (result.Accepted && (recipe.Id == PetrifyRecipeId || recipe.PurgeNonGreyStatusesOnApply))
            {
                target.Shield = Math.Max(0, target.Shield - target.Statuses.PurgeForFreeze(result.Instance));
            }
            else if (result.Accepted && IsStunOrParalyze(recipe))
            {
                target.Shield = Math.Max(0, target.Shield - target.Statuses.PurgeStances());
            }
            if (result.Accepted && recipe.StanceChildren != null)
            {
                // Child identity is scoped to its parent, preventing unrelated buffs from being adopted.
                var previousChildren = target.Statuses.Instances.FindAll(s => s.ParentInstanceId == result.Instance.InstanceId);
                target.Statuses.Instances.RemoveAll(s => s.ParentInstanceId == result.Instance.InstanceId);
                var children = result.Instance.Recipe.StanceChildren;
                for (var i = 0; i < children.Count; i++)
                {
                    var child = children[i]?.Target == EffectTargetScope.Self ? children[i].ToRecipe() : null;
                    if (child == null) continue;
                    child.Behavior |= StatusBehavior.Stance;
                    child.DurationClock = StatusDurationClock.Permanent;
                    target.Statuses.Instances.Add(new StatusInstance {
                        InstanceId = result.Instance.InstanceId + ":child:" + i,
                        ParentInstanceId = result.Instance.InstanceId, RecipeId = child.Id, Recipe = child,
                        SourceFighterId = sourceFighterId, SourceSide = sourceSide, TargetFighterId = target.Id,
                        RootActionId = rootActionId, Origin = origin, RemainingDuration = int.MaxValue,
                        CounterTriggersRemaining = Math.Max(0, child.CounterMaxTriggers),
                        SurviveLethalChargesRemaining = Math.Max(0, child.SurviveLethalCharges),
                        DamageTaken = previousChildren.Find(s => s.RecipeId == child.Id)?.DamageTaken ?? 0,
                        Snapshot = snapshot?.Clone() ?? new StatusSnapshot(), AppliedOrder = appliedOrder });
                }
            }
            if (result.Accepted && (recipe.DebuffImmunity ||
                (recipe.StanceChildren != null && recipe.StanceChildren.Exists(c => c?.Target == EffectTargetScope.Self && c.DebuffImmunity))) &&
                target.ElementStatuses != null)
            {
                target.ElementStatuses.ClearAll();
            }
            if (result.Accepted) RescaleCurrentHealthForMaxHealthChange(target, previousMaxHealth);
            return result;
        }

        public static int Remove(FighterState target, StatusPolarity polarity, bool removeAll, string recipeId = null,
            string requiredTag = null) => Remove(target, polarity, removeAll ? int.MaxValue : 1, recipeId, requiredTag);

        public static int Remove(FighterState target, StatusPolarity polarity, int maxCount, string recipeId = null,
            string requiredTag = null)
        {
            var previousMaxHealth = target == null ? 0 : Math.Max(1, GetEffectiveStats(target).MaxHealth);
            var removed = target?.Statuses?.Remove(polarity, maxCount, recipeId, requiredTag) ?? 0;
            if (target?.ElementStatuses != null && polarity == StatusPolarity.Debuff && string.IsNullOrEmpty(requiredTag))
            {
                var remaining = maxCount == int.MaxValue ? int.MaxValue : Math.Max(0, maxCount - removed);
                if (remaining > 0)
                    removed += target.ElementStatuses.RemoveForCleanse(remaining, recipeId);
            }
            if (removed > 0) RescaleCurrentHealthForMaxHealthChange(target, previousMaxHealth);
            return removed;
        }

        /// <summary>Keep a living fighter's current-HP percentage when effective MaxHP changes.</summary>
        public static bool RescaleCurrentHealthForMaxHealthChange(FighterState fighter, int previousMaxHealth)
        {
            if (fighter == null || !fighter.IsAlive || fighter.Health <= 0) return false;
            var oldMaximum = Math.Max(1, previousMaxHealth);
            var newMaximum = Math.Max(1, GetEffectiveStats(fighter).MaxHealth);
            var scaledHealth = ((long)fighter.Health * newMaximum + oldMaximum / 2L) / oldMaximum;
            var rescaledHealth = (int)Math.Max(1L, Math.Min((long)newMaximum, scaledHealth));
            if (rescaledHealth == fighter.Health) return false;
            fighter.Health = rescaledHealth;
            return true;
        }

        /// <summary>Clamp current HP when damage or another non-MaxHP operation exceeds the effective maximum.</summary>
        public static bool ClampCurrentHealthToEffectiveMax(FighterState fighter)
        {
            if (fighter == null || !fighter.IsAlive || fighter.Health <= 0) return false;
            var maximum = Math.Max(1, GetEffectiveStats(fighter).MaxHealth);
            var clampedHealth = Math.Min(maximum, fighter.Health);
            if (clampedHealth == fighter.Health) return false;
            fighter.Health = clampedHealth;
            return true;
        }

        public static int Count(FighterState fighter, StatusPolarity? polarity = null, string requiredTag = null,
            string recipeId = null, string sourceFighterId = null) =>
            fighter?.Statuses?.Count(polarity, requiredTag, recipeId, sourceFighterId) ?? 0;

        public static bool HasRecipeFromSource(FighterState fighter, string recipeId, string sourceFighterId) =>
            Count(fighter, recipeId: recipeId, sourceFighterId: sourceFighterId) > 0;

        public static void AdvanceOwnerTurn(FighterState fighter)
        {
            if (fighter == null) return;
            fighter.OwnerTurnsCompleted++;
            fighter.Statuses?.Advance(StatusDurationClock.TargetTurnEnd);
        }

        public static bool IsPowerGaugeGainBlocked(FighterState fighter)
        {
            var statuses = fighter?.Statuses?.Instances;
            if (statuses == null) return false;
            foreach (var status in statuses)
                if (status?.Recipe != null && (status.Recipe.DisableMask & CardCategoryMask.GainPowerGauge) != 0)
                    return true;
            return false;
        }

        public static bool IsCounterOrFollowUpBlocked(FighterState fighter)
        {
            var statuses = fighter?.Statuses?.Instances;
            if (statuses == null) return false;
            foreach (var status in statuses)
                if (status?.Recipe != null && (status.Recipe.DisableMask & CardCategoryMask.CounterAndFollowUp) != 0)
                    return true;
            return false;
        }

        public static bool IsCardUseBlocked(FighterState fighter, CardCategory category, int rank, bool isUltimate,
            bool includesCardEffect = false) =>
            IsCardUseBlockedCore(fighter, category, rank, isUltimate, includesCardEffect, assumeCleansed: false);

        private static bool IsCardUseBlockedCore(FighterState fighter, CardCategory category, int rank, bool isUltimate,
            bool includesCardEffect, bool assumeCleansed)
        {
            var statuses = fighter?.Statuses?.Instances;
            if (statuses == null) return false;
            var requested = isUltimate ? CardCategoryMask.Ultimate : category switch
            {
                CardCategory.Attack => CardCategoryMask.Attack,
                CardCategory.Debuff => CardCategoryMask.Debuff,
                CardCategory.Buff => CardCategoryMask.Buff,
                CardCategory.Recovery => CardCategoryMask.Recovery,
                CardCategory.Stance => CardCategoryMask.Stance,
                CardCategory.AttackDebuff => CardCategoryMask.Debuff,
                CardCategory.Ultimate => CardCategoryMask.Ultimate,
                _ => CardCategoryMask.None
            };
            if (!isUltimate && rank >= 2) requested |= CardCategoryMask.RankTwoOrThree;
            foreach (var status in statuses)
            {
                if (status?.Recipe == null || (status.Recipe.DisableMask & requested) == 0) continue;
                if (assumeCleansed && IsCleansableDebuff(status)) continue;
                return true;
            }
            return false;
        }

        public static bool IsCardEffectDisabled(FighterState fighter, CardCategory category, bool isUltimate) =>
            IsCardEffectDisabledCore(fighter, category, isUltimate, assumeCleansed: false);

        private static bool IsCardEffectDisabledCore(FighterState fighter, CardCategory category, bool isUltimate,
            bool assumeCleansed)
        {
            if (isUltimate || category == CardCategory.Ultimate || category == CardCategory.Recovery)
                return false;
            var statuses = fighter?.Statuses?.Instances;
            if (statuses == null) return false;
            var requested = CardCategoryMask.CardEffects;
            if (category != CardCategory.Stance)
                requested |= CardCategoryMask.CardEffectsExceptStanceAndRecovery;
            foreach (var status in statuses)
            {
                if (status?.Recipe == null || (status.Recipe.DisableMask & requested) == 0) continue;
                if (assumeCleansed && IsCleansableDebuff(status)) continue;
                return true;
            }
            return false;
        }

        private static bool IsCleansableDebuff(StatusInstance status) =>
            status?.Recipe != null &&
            !status.Recipe.StructuralEntityMarker &&
            status.Recipe.Color != StatusColor.Grey &&
            status.Recipe.Polarity == StatusPolarity.Debuff;

        /// <summary>
        /// Updates <paramref name="cleansedFighterIds"/> with allies cleansed by <paramref name="card"/>
        /// if the card is executable (either unblocked now or unlocked by an earlier cleanse in the set).
        /// </summary>
        public static void AccumulateCleansedFighters(BattleTeamState team, CardState card, string targetFighterId,
            HashSet<string> cleansedFighterIds)
        {
            if (team == null || card == null || cleansedFighterIds == null) return;
            var owner = team.FindFighter(card.OwnerFighterId);
            if (owner == null || !owner.IsAlive || owner.IsReserve) return;
            if (!AbilityVariantSystem.TryResolve(owner, card, out var effect) || effect == null) return;
            var category = CardRules.GetEffectCategory(card);
            var includesCardEffect = effect.Sequence != null && effect.Sequence.Count > 0;
            var alreadyCleansed = cleansedFighterIds.Contains(owner.Id);
            if (IsCardUseBlockedCore(owner, category, card.Rank, card.Kind == CardKind.Ultimate,
                includesCardEffect, assumeCleansed: alreadyCleansed)) return;
            if (IsCardEffectDisabledCore(owner, category, card.Kind == CardKind.Ultimate,
                assumeCleansed: alreadyCleansed)) return;

            CollectCleanseOperationTargets(effect, card, owner, targetFighterId, team, cleansedFighterIds);
            if (effect.Sequence == null) return;
            foreach (var step in effect.Sequence)
                if (step?.Effect != null)
                    CollectCleanseOperationTargets(step.Effect, card, owner, targetFighterId, team, cleansedFighterIds);
        }

        private static void CollectCleanseOperationTargets(EffectOperationDefinition operation, CardState card,
            FighterState owner, string targetFighterId, BattleTeamState team, HashSet<string> cleansedFighterIds)
        {
            if (operation == null || (operation.Kind != EffectKind.Cleanse && operation.Kind != EffectKind.RemoveDebuffs))
                return;
            var scope = operation.Target == EffectTargetScope.SelectedEnemy && card != null
                ? card.TargetScope : operation.Target;
            switch (scope)
            {
                case EffectTargetScope.Self:
                    cleansedFighterIds.Add(owner.Id);
                    break;
                case EffectTargetScope.SelectedAlly:
                    cleansedFighterIds.Add(string.IsNullOrEmpty(targetFighterId) ? owner.Id : targetFighterId);
                    break;
                case EffectTargetScope.AllAllies:
                    foreach (var ally in team.LivingActive())
                        cleansedFighterIds.Add(ally.Id);
                    break;
            }
        }

        /// <summary>
        /// Returns true when <paramref name="card"/> is currently blocked by a disable status on
        /// <paramref name="owner"/>, but cleansing <paramref name="owner"/> via an earlier queued action
        /// in <paramref name="cleansedFighterIds"/> will unblock it before execution.
        /// </summary>
        public static bool WillCleanseUnlockCard(CardState card, FighterState owner, ISet<string> cleansedFighterIds)
        {
            if (card == null || owner == null || cleansedFighterIds == null || !cleansedFighterIds.Contains(owner.Id))
                return false;
            if (!AbilityVariantSystem.TryResolve(owner, card, out var effect) || effect == null) return false;
            var category = CardRules.GetEffectCategory(card);
            var includesCardEffect = effect.Sequence != null && effect.Sequence.Count > 0;
            var isUltimate = card.Kind == CardKind.Ultimate;
            return IsCardUseBlockedCore(owner, category, card.Rank, isUltimate, includesCardEffect, assumeCleansed: false) &&
                !IsCardUseBlockedCore(owner, category, card.Rank, isUltimate, includesCardEffect, assumeCleansed: true);
        }

        public static bool WillPriorCleanseUnlockCard(BattleTeamState team, CardState card, FighterState owner,
            IReadOnlyList<(CardState Card, string TargetFighterId)> priorActions)
        {
            if (team == null || card == null || owner == null || priorActions == null || priorActions.Count == 0)
                return false;
            var cleansed = new HashSet<string>(StringComparer.Ordinal);
            foreach (var prior in priorActions)
                AccumulateCleansedFighters(team, prior.Card, prior.TargetFighterId, cleansed);
            return WillCleanseUnlockCard(card, owner, cleansed);
        }

    public const string RecoveryBlockedMessage = "Can't Recovery";
    public const string HealingCardBlockedMessage = "Can't Use Healing Card";

    public static bool IsRecoveryBlocked(FighterState fighter)
    {
        if (IsFrozen(fighter)) return true;
        var statuses = fighter?.Statuses?.Instances;
        if (statuses == null) return false;
        foreach (var status in statuses)
            if (status?.Recipe != null && (status.Recipe.Behavior & StatusBehavior.PreventsRecovery) != 0) return true;
        return false;
    }

        public static StatBlock GetEffectiveStats(FighterState fighter) => GetEffectiveStats(fighter, true);

        private static StatBlock GetEffectiveStats(FighterState fighter, bool includeMissingHealthScaling)
        {
            var baseStats = fighter?.Stats;
            if (baseStats == null) return new StatBlock();
            var effective = baseStats.Clone();
            var statuses = new List<StatusInstance>();
            if (fighter.Statuses?.Instances != null) statuses.AddRange(fighter.Statuses.Instances);
            if (fighter.PassiveContributions != null && fighter.PassiveContributions.Count > 0)
            {
                var passiveStats = new StatusRecipeDefinition();
                foreach (var contribution in fighter.PassiveContributions) passiveStats.Modifiers.Add(contribution.Modifier);
                statuses.Add(new StatusInstance { Recipe = passiveStats });
            }
            int? missingHealthMaximum = null;
            foreach (var stat in StatIds)
            {
                var baseValue = baseStats.Get(stat);
                long flat = 0, percentOfBase = 0, points = 0, postModifierFlat = 0, multiplier = 10000;
                foreach (var status in statuses)
                {
                    if (status?.Recipe?.Modifiers == null) continue;
                    foreach (var modifier in status.Recipe.Modifiers)
                    {
                        if (modifier == null || !AffectsStat(modifier, stat)) continue;
                        var stacks = status.Recipe.Stacking == StatusStackingPolicy.AddStacks ? Math.Max(1, status.StackCount) : 1;
                        var modifierAmount = ResolveModifierAmount(modifier, status);
                        if (modifier.ScaleByTargetDebuffCount)
                            modifierAmount = (int)BigInteger.Max(int.MinValue, BigInteger.Min(int.MaxValue,
                                new BigInteger(modifierAmount) * Count(fighter, StatusPolarity.Debuff)));
                        if (modifier.MissingHealthStepBp > 0)
                        {
                            if (!includeMissingHealthScaling) continue;
                            // Health-scaled modifiers cannot modify MaxHP, so this lower layer is stable.
                            var maximum = missingHealthMaximum ??= Math.Max(1, GetEffectiveStats(fighter, false).MaxHealth);
                            var missing = Math.Max(0L, (long)maximum - Math.Max(0, fighter.Health));
                            modifierAmount = (int)BigInteger.Max(int.MinValue, BigInteger.Min(int.MaxValue,
                                new BigInteger(modifierAmount) * missing * 10000 / ((long)maximum * modifier.MissingHealthStepBp)));
                        }
                        var operation = modifier.ResolvedTarget == ModifierTarget.StatBundle
                            ? StatBundleRules.OperationFor(stat) : modifier.ResolvedOperation;
                        if (fighter.StatReductionImmune &&
                            (operation == ModifierOperation.Multiplier ? modifierAmount < 10000 : modifierAmount < 0))
                            continue;
                        if (modifier.ApplyAfterModifiers && operation == ModifierOperation.Flat)
                        {
                            postModifierFlat += (long)modifierAmount * stacks;
                            continue;
                        }
                        switch (operation)
                        {
                            case ModifierOperation.Flat: flat += (long)modifierAmount * stacks; break;
                            case ModifierOperation.PercentOfBase: percentOfBase += (long)modifierAmount * stacks; break;
                            case ModifierOperation.PercentagePoints: points += (long)modifierAmount * stacks; break;
                            case ModifierOperation.Multiplier:
                                for (var i = 0; i < stacks; i++) multiplier = (long)BigInteger.Min(int.MaxValue,
                                    BigInteger.Divide(new BigInteger(multiplier) * Math.Max(0, modifierAmount), 10000));
                                break;
                        }
                    }
                }
                if (flat == 0 && percentOfBase == 0 && points == 0 && postModifierFlat == 0 && multiplier == 10000)
                {
                    effective.Set(stat, Math.Max(0, baseValue));
                    continue;
                }
                var value = new BigInteger(baseValue) + flat + BigInteger.Divide(new BigInteger(baseValue) * percentOfBase, 10000);
                value = BigInteger.Divide(value * multiplier, 10000) + points + postModifierFlat;
                effective.Set(stat, (int)BigInteger.Max(BigInteger.Zero, BigInteger.Min(int.MaxValue, value)));
            }
            ArtifactRules.ApplyConditionalStats(fighter, effective);
            return effective;
        }

        private static bool AffectsStat(StatModifierDefinition modifier, StatId stat) =>
            modifier.ResolvedTarget == ModifierTarget.Stat ? modifier.ResolvedStat == stat :
            modifier.ResolvedTarget == ModifierTarget.StatBundle && StatBundleRules.Contains(modifier.ResolvedBundle, stat);

        public static int GetShieldEfficiencyBp(FighterState fighter) =>
            (int)Math.Max(1L, Math.Min(int.MaxValue, 10000L + GetEffectiveStats(fighter).ShieldEfficiencyBp));

        public static ElementId ResolveDamageElement(FighterState source, ElementId authored)
        {
            StatusInstance latest = null;
            foreach (var status in source?.Statuses?.Instances ?? new List<StatusInstance>())
                if (status?.Recipe != null && status.Recipe.DamageInfusionElement != ElementId.None &&
                    (latest == null || status.AppliedOrder > latest.AppliedOrder)) latest = status;
            return latest?.Recipe.DamageInfusionElement ?? authored;
        }

        public static bool HasShield(BattleState state, FighterState fighter) => fighter != null &&
            (fighter.Shield > 0 || state?.Entities?.Exists(e => e.Side == fighter.Side && e.Capacity > 0 &&
                e.Definition.CapacityIsShield && BattleEntitySystem.IsAvailable(state, e)) == true);

        public static DamagePolicy BuildDamagePolicy(FighterState attacker, FighterState defender,
            DamageFamily family, bool isUltimate = false, bool isSingleTarget = false, DotType dotType = DotType.None,
            bool ignoreOnDamageTaken = false)
        {
            var policy = new DamagePolicy { Family = family, ShieldEfficiencyBp = GetShieldEfficiencyBp(defender),
                BypassDefense = family == DamageFamily.True, BypassResistance = family == DamageFamily.True,
                BypassGenericReduction = family == DamageFamily.True, BypassShield = family == DamageFamily.True,
                BypassDamageCap = family == DamageFamily.Additional || family == DamageFamily.DamageOverTime,
                BypassSurviveAtOne = family == DamageFamily.Destructive,
                CannotBlock = defender?.Statuses?.Instances?.Exists(s => s?.Recipe?.DisableBlock == true) == true };
            if (family == DamageFamily.Normal || family == DamageFamily.True)
            {
                var affinity = AttributeRules.GetAffinity(attacker?.Definition?.AttributeId, defender?.Definition?.AttributeId);
                policy.AttributeFactorBp = AttributeRules.GetFactorBp(affinity);
            }
            Accumulate(attacker, family, true, isUltimate, policy,
                AttributeRules.GetAffinity(attacker?.Definition?.AttributeId, defender?.Definition?.AttributeId) == AttributeAffinity.Advantage,
                isSingleTarget, dotType);
            Accumulate(defender, family, false, isUltimate, policy, ignoreOnDamageTaken: ignoreOnDamageTaken);
            var attackStats = GetEffectiveStats(attacker);
            var globalDamage = Math.Max(0, attackStats.DamageDealtBp);
            if (family == DamageFamily.Normal || family == DamageFamily.True || family == DamageFamily.Destructive)
                policy.OutgoingIncreaseBp = (int)Math.Min(int.MaxValue, (long)policy.OutgoingIncreaseBp + globalDamage);
            else
            {
                var familyDamage = family == DamageFamily.DamageOverTime ? attackStats.DamageOverTimeDealtBp :
                    family == DamageFamily.Additional ? attackStats.AdditionalDamageDealtBp : 0;
                policy.FamilyDealtIncreaseBp = (int)Math.Min(int.MaxValue,
                    (long)policy.FamilyDealtIncreaseBp + globalDamage + Math.Max(0, familyDamage));
            }
            if (family == DamageFamily.ElementalReaction)
                AccumulateReceivedFamily(defender, DamageFamily.DamageOverTime, policy);
            if (defender?.Statuses?.Instances != null) foreach (var status in defender.Statuses.Instances)
            {
                policy.PhysicalReceivedIncreaseBp += status?.Recipe?.PhysicalDamageReceivedBp ?? 0;
                if (!(ignoreOnDamageTaken && status?.Recipe?.BreakRule == StatusBreakRule.OnDamageTaken) &&
                    status?.Recipe?.BaseDamageReductionBp > 0)
                    policy.BaseDamageReductionBp = Math.Min(10000, policy.BaseDamageReductionBp + status.Recipe.BaseDamageReductionBp);
            }
            if (defender?.ElementStatuses?.ReactionStatuses != null && !CombatPolicySystem.IsAdditionalDamageImmune(defender))
                foreach (var status in defender.ElementStatuses.ReactionStatuses)
                    if (status?.Reaction == ElementalReactionId.Superconduct)
                        policy.PhysicalReceivedIncreaseBp += status.NonElementalDamageTakenBp;
            if (ArtifactRules.ActiveSets(attacker).Contains(ArtifactSet.Striker))
            {
                // Artifact Damage Dealt applies to every family. Additional/DOT use the family
                // multiplier branch; their formula deliberately does not read generic outgoing buffs.
                if (family == DamageFamily.Additional || family == DamageFamily.DamageOverTime ||
                    family == DamageFamily.ElementalReaction) policy.FamilyDealtIncreaseBp += 500;
                else policy.OutgoingIncreaseBp += 500;
            }
            return policy;
        }

        private static bool MatchesNormalTierFamily(DamageFamily modifierFamily, DamageFamily packetFamily, bool isIncoming)
        {
            if (modifierFamily == DamageFamily.Normal)
                return packetFamily == DamageFamily.Normal || packetFamily == DamageFamily.True ||
                    packetFamily == DamageFamily.Destructive || (isIncoming && packetFamily == DamageFamily.Spread);
            return modifierFamily == packetFamily;
        }

        // Reaction damage keeps its own reaction bonuses while still respecting defensive
        // modifiers authored specifically to reduce damage-over-time effects.
        private static void AccumulateReceivedFamily(FighterState fighter, DamageFamily family, DamagePolicy policy)
        {
            if (fighter?.PassiveContributions != null)
                foreach (var contribution in fighter.PassiveContributions)
                {
                    var modifier = contribution?.Modifier;
                    if (modifier == null || modifier.ResolvedFamily != family) continue;
                    if (modifier.ResolvedTarget == ModifierTarget.DamageTaken)
                    {
                        if (modifier.Amount >= 0) policy.FamilyReceivedIncreaseBp += modifier.Amount;
                        else policy.FamilyReceivedDecreaseBp += -modifier.Amount;
                    }
                    else if (modifier.ResolvedTarget == ModifierTarget.NormalDamageReduction)
                    {
                        if (modifier.Amount >= 0) policy.FamilyReceivedDecreaseBp += modifier.Amount;
                        else policy.FamilyReceivedIncreaseBp += -modifier.Amount;
                    }
                }
            if (fighter?.Statuses?.Instances == null) return;
            var debuffPotencyBonusBp = GetDamageTakenDebuffPotencyBonusBp(fighter);
            foreach (var status in fighter.Statuses.Instances)
            {
                var modifiers = status?.Recipe?.Modifiers;
                if (modifiers == null) continue;
                var stacks = status.Recipe.Stacking == StatusStackingPolicy.AddStacks ? Math.Max(1, status.StackCount) : 1;
                foreach (var modifier in modifiers)
                {
                    if (modifier == null || modifier.ResolvedFamily != family) continue;
                    if (modifier.ResolvedTarget != ModifierTarget.DamageTaken && modifier.ResolvedTarget != ModifierTarget.NormalDamageReduction) continue;
                    var amount = ResolveDamageModifierAmount(fighter, modifier, status) * stacks;
                    if (modifier.ResolvedTarget == ModifierTarget.DamageTaken)
                    {
                        if (amount > 0 && status.Recipe.Polarity == StatusPolarity.Debuff && debuffPotencyBonusBp > 0)
                            amount = (int)Math.Min(int.MaxValue, (long)amount * (10000L + debuffPotencyBonusBp) / 10000L);
                        if (amount >= 0) policy.FamilyReceivedIncreaseBp += amount;
                        else policy.FamilyReceivedDecreaseBp += -amount;
                    }
                    else
                    {
                        if (amount >= 0) policy.FamilyReceivedDecreaseBp += amount;
                        else policy.FamilyReceivedIncreaseBp += -amount;
                    }
                }
            }
        }

        public static int GetDamageTakenDebuffPotencyBonusBp(FighterState fighter)
        {
            if (fighter == null) return 0;
            long total = 0;
            if (fighter.PassiveContributions != null)
                foreach (var contribution in fighter.PassiveContributions)
                    if (contribution?.Modifier?.ResolvedTarget == ModifierTarget.DamageTakenDebuffPotency)
                        total += contribution.Modifier.Amount;
            if (fighter.Statuses?.Instances != null)
                foreach (var status in fighter.Statuses.Instances)
                {
                    if (status?.Recipe?.Modifiers == null) continue;
                    var stacks = status.Recipe.Stacking == StatusStackingPolicy.AddStacks ? Math.Max(1, status.StackCount) : 1;
                    foreach (var modifier in status.Recipe.Modifiers)
                        if (modifier?.ResolvedTarget == ModifierTarget.DamageTakenDebuffPotency)
                            total += (long)ResolveModifierAmount(modifier, status) * stacks;
                }
            return (int)Math.Max(0L, Math.Min(int.MaxValue, total));
        }

        private static void Accumulate(FighterState fighter, DamageFamily family, bool dealt,
            bool isUltimate, DamagePolicy policy, bool attributeAdvantage = false, bool isSingleTarget = false,
            DotType dotType = DotType.None, bool ignoreOnDamageTaken = false)
        {
            var isNormalBranch = family == DamageFamily.Normal || family == DamageFamily.True || family == DamageFamily.Destructive;
            if (fighter?.PassiveContributions != null)
                foreach (var contribution in fighter.PassiveContributions)
                {
                    var modifier = contribution?.Modifier;
                    if (modifier == null) continue;
                    var amount = modifier.Amount;
                    switch (modifier.ResolvedTarget)
                    {
                        case ModifierTarget.DamageDealt when dealt && MatchesNormalTierFamily(modifier.ResolvedFamily, family, false):
                            if (isNormalBranch)
                            { if (amount >= 0) policy.OutgoingIncreaseBp += amount; else policy.OutgoingDecreaseBp += -amount; }
                            else if (amount >= 0) policy.FamilyDealtIncreaseBp += amount; else policy.FamilyDealtDecreaseBp += -amount;
                            break;
                        case ModifierTarget.AttributeAdvantageDamageDealt when dealt && attributeAdvantage:
                            AddConditionalDamageDealt(policy, family, amount);
                            break;
                        case ModifierTarget.SingleTargetDamageDealt when dealt && isSingleTarget:
                            AddConditionalDamageDealt(policy, family, amount);
                            break;
                        case ModifierTarget.UltimateDamageDealt when dealt && isUltimate:
                            if (amount >= 0) policy.OutgoingIncreaseBp += amount; else policy.OutgoingDecreaseBp += -amount;
                            break;
                        case ModifierTarget.DotTypeDamageDealt when dealt && family == DamageFamily.DamageOverTime &&
                            dotType != DotType.None && modifier.ResolvedDotType == dotType:
                            if (amount >= 0) policy.FamilyDealtIncreaseBp += amount; else policy.FamilyDealtDecreaseBp += -amount;
                            break;
                        case ModifierTarget.DamageTaken when !dealt && MatchesNormalTierFamily(modifier.ResolvedFamily, family, true):
                            if (isNormalBranch || family == DamageFamily.Spread)
                            { if (amount >= 0) policy.IncomingIncreaseBp += amount; else policy.IncomingDecreaseBp += -amount; }
                            else if (amount >= 0) policy.FamilyReceivedIncreaseBp += amount; else policy.FamilyReceivedDecreaseBp += -amount;
                            break;
                        case ModifierTarget.NormalDamageReduction when !dealt && MatchesNormalTierFamily(modifier.ResolvedFamily, family, true):
                            if (isNormalBranch || family == DamageFamily.Spread)
                            { if (amount >= 0) policy.IncomingDecreaseBp += amount; else policy.IncomingIncreaseBp += -amount; }
                            else if (amount >= 0) policy.FamilyReceivedDecreaseBp += amount; else policy.FamilyReceivedIncreaseBp += -amount;
                            break;
                        case ModifierTarget.FinalDamageDealt when dealt:
                            if (amount >= 0) policy.FinalDealtIncreaseBp += amount; else policy.FinalDealtDecreaseBp += -amount;
                            break;
                        case ModifierTarget.FinalDamageTaken when !dealt:
                            if (amount >= 0) policy.FinalTakenIncreaseBp += amount; else policy.FinalTakenDecreaseBp += -amount;
                            break;
                        case ModifierTarget.FinalDamageReduction when !dealt:
                            policy.FinalReductionBp += amount;
                            break;
                    }
                }
            var statuses = fighter?.Statuses?.Instances;
            if (statuses == null) return;
            var debuffPotencyBonusBp = !dealt ? GetDamageTakenDebuffPotencyBonusBp(fighter) : 0;
            foreach (var status in statuses)
            {
                if (ignoreOnDamageTaken && status?.Recipe?.BreakRule == StatusBreakRule.OnDamageTaken) continue;
                var modifiers = status?.Recipe?.Modifiers;
                if (modifiers == null) continue;
                var stacks = status.Recipe.Stacking == StatusStackingPolicy.AddStacks ? Math.Max(1, status.StackCount) : 1;
                foreach (var modifier in modifiers)
                {
                    if (modifier == null) continue;
                    var amount = ResolveDamageModifierAmount(fighter, modifier, status) * stacks;
                    switch (modifier.ResolvedTarget)
                    {
                        case ModifierTarget.DamageDealt when dealt && MatchesNormalTierFamily(modifier.ResolvedFamily, family, false):
                            if (isNormalBranch)
                            { if (amount >= 0) policy.OutgoingIncreaseBp += amount; else policy.OutgoingDecreaseBp += -amount; }
                            else if (amount >= 0) policy.FamilyDealtIncreaseBp += amount; else policy.FamilyDealtDecreaseBp += -amount;
                            break;
                        case ModifierTarget.AttributeAdvantageDamageDealt when dealt && attributeAdvantage:
                            AddConditionalDamageDealt(policy, family, amount); break;
                        case ModifierTarget.SingleTargetDamageDealt when dealt && isSingleTarget:
                            AddConditionalDamageDealt(policy, family, amount); break;
                        case ModifierTarget.UltimateDamageDealt when dealt && isUltimate:
                            if (amount >= 0) policy.OutgoingIncreaseBp += amount; else policy.OutgoingDecreaseBp += -amount; break;
                        case ModifierTarget.DotTypeDamageDealt when dealt && family == DamageFamily.DamageOverTime &&
                            dotType != DotType.None && modifier.ResolvedDotType == dotType:
                            if (amount >= 0) policy.FamilyDealtIncreaseBp += amount; else policy.FamilyDealtDecreaseBp += -amount; break;
                        case ModifierTarget.DamageTaken when !dealt && MatchesNormalTierFamily(modifier.ResolvedFamily, family, true):
                            if (amount > 0 && status.Recipe.Polarity == StatusPolarity.Debuff && debuffPotencyBonusBp > 0)
                                amount = (int)Math.Min(int.MaxValue, (long)amount * (10000L + debuffPotencyBonusBp) / 10000L);
                            if (isNormalBranch || family == DamageFamily.Spread)
                            { if (amount >= 0) policy.IncomingIncreaseBp += amount; else policy.IncomingDecreaseBp += -amount; }
                            else if (amount >= 0) policy.FamilyReceivedIncreaseBp += amount; else policy.FamilyReceivedDecreaseBp += -amount;
                            break;
                        case ModifierTarget.NormalDamageReduction when !dealt && MatchesNormalTierFamily(modifier.ResolvedFamily, family, true):
                            if (isNormalBranch || family == DamageFamily.Spread)
                            { if (amount >= 0) policy.IncomingDecreaseBp += amount; else policy.IncomingIncreaseBp += -amount; }
                            else if (amount >= 0) policy.FamilyReceivedDecreaseBp += amount; else policy.FamilyReceivedIncreaseBp += -amount;
                            break;
                        case ModifierTarget.FinalDamageDealt when dealt:
                            if (amount >= 0) policy.FinalDealtIncreaseBp += amount; else policy.FinalDealtDecreaseBp += -amount; break;
                        case ModifierTarget.FinalDamageTaken when !dealt:
                            if (amount >= 0) policy.FinalTakenIncreaseBp += amount; else policy.FinalTakenDecreaseBp += -amount; break;
                        case ModifierTarget.FinalDamageReduction when !dealt:
                            policy.FinalReductionBp += amount; break;
                    }
                }
            }
        }

        private static void AddConditionalDamageDealt(DamagePolicy policy, DamageFamily family, int amount)
        {
            if (family == DamageFamily.Normal || family == DamageFamily.True || family == DamageFamily.Destructive)
            { if (amount >= 0) policy.OutgoingIncreaseBp += amount; else policy.OutgoingDecreaseBp -= amount; }
            else if (amount >= 0) policy.FamilyDealtIncreaseBp += amount; else policy.FamilyDealtDecreaseBp -= amount;
        }

        /// <summary>Explicit family bonuses only; global bonuses already present on Normal must not cross a second time.</summary>
        public static int GetExplicitFamilyDamageDealtBp(FighterState fighter, DamageFamily family)
        {
            var stats = GetEffectiveStats(fighter);
            var total = new BigInteger(family == DamageFamily.DamageOverTime ? stats.DamageOverTimeDealtBp :
                family == DamageFamily.Additional ? stats.AdditionalDamageDealtBp : 0);
            if (fighter?.PassiveContributions != null) foreach (var contribution in fighter.PassiveContributions)
            {
                var modifier = contribution?.Modifier;
                if (modifier?.ResolvedTarget == ModifierTarget.DamageDealt && modifier.ResolvedFamily == family)
                    total += modifier.Amount;
            }
            if (fighter?.Statuses?.Instances != null) foreach (var status in fighter.Statuses.Instances)
            {
                if (status?.Recipe?.Modifiers == null) continue;
                var stacks = status.Recipe.Stacking == StatusStackingPolicy.AddStacks ? Math.Max(1, status.StackCount) : 1;
                foreach (var modifier in status.Recipe.Modifiers)
                    if (modifier?.ResolvedTarget == ModifierTarget.DamageDealt && modifier.ResolvedFamily == family)
                        total += new BigInteger(ResolveModifierAmount(modifier, status)) * stacks;
            }
            return (int)BigInteger.Max(-int.MaxValue, BigInteger.Min(int.MaxValue, total));
        }

        private static int ResolveDamageModifierAmount(FighterState fighter, StatModifierDefinition modifier, StatusInstance status)
        {
            var amount = ResolveModifierAmount(modifier, status);
            if (modifier.ScaleByTargetDebuffCount && fighter != null)
                amount = (int)BigInteger.Max(int.MinValue, BigInteger.Min(int.MaxValue,
                    new BigInteger(amount) * Count(fighter, StatusPolarity.Debuff)));
            if (modifier.MissingHealthStepBp > 0 && fighter != null)
            {
                var maximum = Math.Max(1, GetEffectiveStats(fighter, false).MaxHealth);
                var missing = Math.Max(0L, (long)maximum - Math.Max(0, fighter.Health));
                amount = (int)BigInteger.Max(int.MinValue, BigInteger.Min(int.MaxValue,
                    new BigInteger(amount) * missing * 10000 / ((long)maximum * modifier.MissingHealthStepBp)));
            }
            return amount;
        }

        internal static int ResolveModifierAmount(StatModifierDefinition modifier, StatusInstance status)
        {
            var value = modifier.ScaleByStatusPotency
                ? BigInteger.Divide(new BigInteger(status.PotencyBp) * modifier.PotencyCoefficientBp, 10000)
                : new BigInteger(modifier.Amount);
            if (modifier.AdditiveSourceStatCoefficientBp != 0)
            {
                var snapshot = status?.Snapshot;
                var sourceStat = snapshot?.SourceStats != null
                    ? snapshot.SourceStats.Get(modifier.AdditiveSourceStat)
                    : modifier.AdditiveSourceStat switch
                    {
                        StatId.Attack => snapshot?.SourceAttack ?? 0,
                        StatId.Defense => snapshot?.SourceDefense ?? 0,
                        StatId.MaxHealth => snapshot?.SourceMaxHealth ?? 0,
                        _ => 0
                    };
                value += BigInteger.Divide(new BigInteger(sourceStat) * modifier.AdditiveSourceStatCoefficientBp, 10000);
            }
            return (int)BigInteger.Max(int.MinValue, BigInteger.Min(int.MaxValue, value));
        }
    }
}
