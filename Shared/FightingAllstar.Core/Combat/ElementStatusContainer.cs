using System;
using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    [Serializable]
    public sealed class ElementalReactionStatusInstance
    {
        public string InstanceId;
        public ElementalReactionId Reaction;
        public string SourceFighterId;
        public int RemainingDuration = 2;
        public int SourceAttackSnapshot;
        public int FixedDamageSnapshot;
        public int DotDamageDealtSnapshotBp = -1;
        public int DamageCoefficientBp;
        public ElementId DamageElement;
        public int NonElementalDamageTakenBp;
        public bool SkipNextDurationClock;

        public string RecipeId => Reaction == ElementalReactionId.ElectroCharged ? "status.reaction.charged" :
            "status.reaction." + Reaction.ToString().ToLowerInvariant();
        public ElementalReactionStatusInstance Clone() => (ElementalReactionStatusInstance)MemberwiseClone();

        // Presentation adapter only. Reaction conditions remain outside StatusContainer.
        public StatusInstance ToDisplayStatus()
        {
            var displayElement = Reaction == ElementalReactionId.Superconduct ? ElementId.Cryo :
                Reaction == ElementalReactionId.ElectroCharged ? ElementId.Electro : ElementId.Pyro;
            var isBurning = Reaction == ElementalReactionId.Burning;
            return new StatusInstance {
                InstanceId = InstanceId, RecipeId = "status.element." + displayElement.ToString().ToLowerInvariant(),
                SourceFighterId = SourceFighterId, RemainingDuration = RemainingDuration,
                Recipe = new StatusRecipeDefinition { Id = "status.element." + displayElement.ToString().ToLowerInvariant(),
                    NameKey = Reaction.ToString(), Polarity = StatusPolarity.Neutral,
                    DurationClock = StatusDurationClock.TargetTurnEnd, DefaultDuration = ElementStatusContainer.ReactionDuration,
                    MaxStacks = 9,
                    Stacking = isBurning ? StatusStackingPolicy.IndependentStacks : StatusStackingPolicy.IgnoreExisting }
            };
        }
    }

    [Serializable]
    public sealed class ElementStatusInstance
    {
        public string InstanceId;
        public ElementId Element;
        public string SourceFighterId;
        public int DotDamageDealtSnapshotBp = -1;
        public int RemainingDuration = ElementStatusContainer.Duration;
        public StatusPolarity Polarity => StatusPolarity.Neutral;
        public ElementStatusInstance Clone() => (ElementStatusInstance)MemberwiseClone();

        // Presentation adapter only. This instance is never inserted into StatusContainer.
        public StatusInstance ToDisplayStatus() => new StatusInstance {
            InstanceId = InstanceId, RecipeId = "status.element." + Element.ToString().ToLowerInvariant(),
            SourceFighterId = SourceFighterId, RemainingDuration = RemainingDuration,
            Recipe = new StatusRecipeDefinition { Id = "status.element." + Element.ToString().ToLowerInvariant(),
                NameKey = Element.ToString(), Polarity = StatusPolarity.Neutral,
                DurationClock = StatusDurationClock.TargetTurnEnd, DefaultDuration = ElementStatusContainer.Duration,
                MaxStacks = 9, Stacking = StatusStackingPolicy.IndependentStacks }
        };
    }

    /// <summary>Neutral reaction auras. Unique per element; repeated contacts never refresh the clock.</summary>
    [Serializable]
    public sealed class ElementStatusContainer
    {
        public const int Duration = 3;
        public const int ReactionDuration = ElementalRuleSet.DefaultReactionDuration;
        public const int BurningMaxStacks = ElementalRuleSet.DefaultBurningMaxStacks;
        public List<ElementStatusInstance> Instances = new List<ElementStatusInstance>();
        public List<ElementalReactionStatusInstance> ReactionStatuses = new List<ElementalReactionStatusInstance>();
        public static bool CanApply(ElementId element) => element >= ElementId.Pyro && element <= ElementId.Dendro;
        public bool Has(ElementId element) => Instances.Exists(s => s.Element == element && s.RemainingDuration > 0);
        public bool HasReaction(ElementalReactionId reaction) => ReactionStatuses != null &&
            ReactionStatuses.Exists(s => s.Reaction == reaction && s.RemainingDuration > 0);
        public bool Apply(ElementId element, string sourceId, string instanceId)
        {
            if (!CanApply(element) || Has(element)) return false;
            Instances.Add(new ElementStatusInstance { Element = element, SourceFighterId = sourceId, InstanceId = instanceId });
            return true;
        }
        public bool Apply(ElementId element, string sourceId, string instanceId, int dotDamageDealtSnapshotBp)
        {
            if (!CanApply(element) || Has(element)) return false;
            Instances.Add(new ElementStatusInstance { Element = element, SourceFighterId = sourceId,
                InstanceId = instanceId, DotDamageDealtSnapshotBp = dotDamageDealtSnapshotBp });
            return true;
        }
        public bool ApplyReaction(ElementalReactionId reaction, string sourceId, string instanceId,
            int sourceAttackSnapshot, int fixedDamageSnapshot, bool skipNextDurationClock = false,
            int dotDamageDealtSnapshotBp = -1, ElementalReactionDefinition rule = null)
        {
            if (reaction != ElementalReactionId.Superconduct && reaction != ElementalReactionId.ElectroCharged &&
                reaction != ElementalReactionId.Burning) return false;
            if (ReactionStatuses == null) ReactionStatuses = new List<ElementalReactionStatusInstance>();
            if (ReactionStatuses.Exists(s => s.InstanceId == instanceId)) return false;
            var resolvedRule = rule ?? ElementalRuleSet.CreateDefault().GetReactionOrDefault(reaction);
            var maxStacks = Math.Max(1, resolvedRule?.MaxStacks ?? 1);
            if (maxStacks > 1 ? ReactionStatuses.FindAll(s => s.Reaction == reaction && s.RemainingDuration > 0).Count >= maxStacks
                : HasReaction(reaction)) return false;
            var duration = resolvedRule?.StatusDuration > 0 ? resolvedRule.StatusDuration : ReactionDuration;
            var damageCoeff = reaction == ElementalReactionId.Superconduct ? 0 : (resolvedRule?.AttackCoefficientBp ?? 0);
            var damageElement = resolvedRule?.OutputElement ?? ElementId.None;
            var nonElementalTakenBp = resolvedRule?.NonElementalDamageTakenBp ?? 0;
            ReactionStatuses.Add(new ElementalReactionStatusInstance {
                InstanceId = instanceId, Reaction = reaction, SourceFighterId = sourceId,
                RemainingDuration = duration, SourceAttackSnapshot = sourceAttackSnapshot,
                FixedDamageSnapshot = fixedDamageSnapshot, DotDamageDealtSnapshotBp = dotDamageDealtSnapshotBp,
                DamageCoefficientBp = damageCoeff,
                DamageElement = damageElement,
                NonElementalDamageTakenBp = nonElementalTakenBp,
                SkipNextDurationClock = skipNextDurationClock
            });
            return true;
        }
        public bool AddLegacyReaction(ElementalReactionStatusInstance status)
        {
            if (status == null || (status.Reaction != ElementalReactionId.Superconduct &&
                status.Reaction != ElementalReactionId.ElectroCharged && status.Reaction != ElementalReactionId.Burning)) return false;
            if (ReactionStatuses == null) ReactionStatuses = new List<ElementalReactionStatusInstance>();
            if (ReactionStatuses.Exists(s => s.InstanceId == status.InstanceId)) return false;
            ReactionStatuses.Add(status.Clone());
            return true;
        }
        public bool RemoveInstance(string id) => Instances.RemoveAll(s => s.InstanceId == id) > 0;
        public bool RemoveReaction(string id) => ReactionStatuses != null && ReactionStatuses.RemoveAll(s => s.InstanceId == id) > 0;
        public bool HasAny => (Instances != null && Instances.Count > 0) ||
            (ReactionStatuses != null && ReactionStatuses.Count > 0);
        public int ClearAll()
        {
            var count = (Instances?.Count ?? 0) + (ReactionStatuses?.Count ?? 0);
            Instances?.Clear();
            ReactionStatuses?.Clear();
            return count;
        }
        public int RemoveForCleanse(int maxCount, string recipeId = null)
        {
            if (maxCount <= 0) return 0;
            var removed = 0;
            if (ReactionStatuses != null && ReactionStatuses.Count > 0)
            {
                for (var i = 0; i < ReactionStatuses.Count && removed < maxCount;)
                {
                    var status = ReactionStatuses[i];
                    if (status != null && (string.IsNullOrEmpty(recipeId) ||
                        string.Equals(status.RecipeId, recipeId, StringComparison.OrdinalIgnoreCase)))
                    {
                        ReactionStatuses.RemoveAt(i);
                        removed++;
                    }
                    else i++;
                }
            }
            if (Instances != null && Instances.Count > 0)
            {
                for (var i = 0; i < Instances.Count && removed < maxCount;)
                {
                    var aura = Instances[i];
                    var auraRecipeId = aura == null ? null : "status.element." + aura.Element.ToString().ToLowerInvariant();
                    if (aura != null && (string.IsNullOrEmpty(recipeId) ||
                        string.Equals(auraRecipeId, recipeId, StringComparison.OrdinalIgnoreCase)))
                    {
                        Instances.RemoveAt(i);
                        removed++;
                    }
                    else i++;
                }
            }
            return removed;
        }
        public bool AdvanceTargetTurnEnd()
        {
            if ((Instances == null || Instances.Count == 0) && (ReactionStatuses == null || ReactionStatuses.Count == 0)) return false;
            if (Instances == null) Instances = new List<ElementStatusInstance>();
            foreach (var status in Instances) status.RemainingDuration--;
            Instances.RemoveAll(s => s.RemainingDuration <= 0);
            if (ReactionStatuses == null) ReactionStatuses = new List<ElementalReactionStatusInstance>();
            foreach (var status in ReactionStatuses)
            {
                if (status.SkipNextDurationClock) { status.SkipNextDurationClock = false; continue; }
                status.RemainingDuration--;
            }
            ReactionStatuses.RemoveAll(s => s.RemainingDuration <= 0);
            return true;
        }
        public ElementStatusContainer Clone() => new ElementStatusContainer {
            Instances = Instances?.ConvertAll(s => s?.Clone()) ?? new List<ElementStatusInstance>(),
            ReactionStatuses = ReactionStatuses?.ConvertAll(s => s?.Clone()) ?? new List<ElementalReactionStatusInstance>()
        };
    }
}
