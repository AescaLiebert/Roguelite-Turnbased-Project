using System;
using System.Collections.Generic;
using System.Numerics;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    [Serializable]
    public sealed class PassiveCounterState
    {
        public string Key;
        public int Value;
        public PassiveCounterState Clone() => (PassiveCounterState)MemberwiseClone();
    }

    [Serializable]
    public sealed class PassiveStatContribution
    {
        public string OwnerId;
        public string RuleId;
        public StatModifierDefinition Modifier;
        public PassiveStatContribution Clone() => new PassiveStatContribution {
            OwnerId = OwnerId, RuleId = RuleId, Modifier = Modifier?.Clone() };
    }

    /// <summary>Committed facts, not presentation/animation callbacks. Only supported facts are exposed.</summary>
    [Serializable]
    public sealed class PassiveFact
    {
        public long Sequence;
        public PassiveEventKind Kind;
        public TeamSide TurnSide;
        public string ActorId;
        public string TargetId;
        public string RootActionId;
        public bool CardOrigin;
        public bool IsSingleTargetCard;
        public bool IsCounter;
        public bool IsUltimate;
        public int GaugeDelta;
        public int GaugeDeltaBp;
        public int DamageAmount;
        public DamageFamily DamageFamily;
        public DotType DotType;
        public ElementId DamageElement;
        public ElementalDamageOrigin DamageOrigin;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public List<ReflectionDamageContribution> ReflectionContributions;
        public ElementId ReactionExistingElement;
        public ElementalReactionId ReactionId;
        public int SkillSlot;
        public string EntityDefinitionId;
        public long ParentEventId;
        public CardCategory CardCategory;
        public int CardRank;
        public bool WasCritical;
        public bool WasBlocked;
        public int HitIndex = 1;
        public int HitCount = 1;
        public bool ReactionOrigin;
        public bool ContactTimingDispatched;
        // New production lifecycle hooks are opt-in; dormant shipped version-zero declarations stay dormant.
        public bool VersionedLifecycleOnly;
        public string ResourceKey;
        public int PreviousResourceValue;
        public int ResourceValue;
        public int HealingAmount;
        public string EventStatusRecipeId;
        public StatusRemovalSnapshot RemovedStatus;
        public StatusInstance AppliedStatus;
        // Only synchronous interception can access the contact currently being committed.
        [NonSerialized, Newtonsoft.Json.JsonIgnore]
        internal DamageResult PendingDamage;
        public PassiveFact Clone()
        {
            var copy = (PassiveFact)MemberwiseClone();
            copy.RemovedStatus = RemovedStatus?.Clone(); copy.AppliedStatus = AppliedStatus?.Clone();
            copy.ReflectionContributions = ReflectionContributions?.ConvertAll(contribution => contribution.Clone());
            return copy;
        }
    }

    internal sealed class ReactionBinding
    {
        public PassiveReactionDefinition Rule;
        public string SourceId;
        public bool StatusOwned;
        public StatusInstance Status;
        public bool FieldOwned;
        public BattleFieldInstance Field;
    }

    public static partial class CharacterPassiveRuntime
    {
        public static bool IsAvailable(BattleState state, FighterState owner, PassiveGate gate) =>
            state != null && owner != null && owner.IsAlive && owner.Health > 0 && gate != null &&
            owner.ConstellationTier >= gate.MinimumTier && owner.ConstellationTier <= gate.MaximumTier &&
            (gate.Modes & state.Mode) != 0 &&
            (gate.Presence == PassivePresence.LivingRoster ||
             gate.Presence == PassivePresence.LivingActive && !owner.IsReserve ||
             gate.Presence == PassivePresence.LivingReserve && owner.IsReserve);

        public static int Counter(FighterState owner, string key) =>
            owner?.PassiveCounters?.Find(item => item.Key == key)?.Value ?? 0;

        /// <summary>Applies Before Damage reaction commands to the local hit calculation.</summary>
        public static void ApplyBeforeDamageReactions(BattleState state, FighterState actor, FighterState target,
            DamageFamily family, CardState card, AttackEffectCalculation calculation)
        {
            if (state == null || actor == null || target == null || calculation == null) return;
            var cardOrigin = card != null;
            var isSingleTargetCard = card?.TargetScope == EffectTargetScope.SelectedEnemy;
            var isCounter = card?.Id?.Contains(":counter:") == true || card?.Id?.Contains(":cast:") == true;
            var isUltimate = card?.Kind == CardKind.Ultimate;
            var fact = new PassiveFact { Kind = PassiveEventKind.BeforeDamage, ActorId = actor.Id, TargetId = target.Id,
                RootActionId = state.PassiveSession?.RootId, TurnSide = state.ActingSide, CardOrigin = cardOrigin,
                IsSingleTargetCard = isSingleTargetCard, IsCounter = isCounter,
                IsUltimate = isUltimate, DamageFamily = family, CardCategory = CardRules.GetEffectCategory(card),
                CardRank = card?.Rank ?? 0, SkillSlot = ResolveSkillSlot(actor, card),
                ReactionOrigin = state.PassiveSession?.ReactionDepth > 0 };
            var scheduled = ScheduledBindings(state, fact);
            var hasVersionOne = scheduled.Exists(s => s.Binding.Rule.ExecutionVersion == 1 &&
                s.Binding.Rule.Trigger == PassiveEventKind.BeforeDamage);
            var hasEligibleVersionOne = hasVersionOne && scheduled.Exists(s => s.Binding.Rule.ExecutionVersion == 1 &&
                MatchesBeforeDamageEligibility(state, s.Owner, s.Binding, actor, target, family, card, cardOrigin, isUltimate, fact.SkillSlot, isSingleTargetCard, isCounter));
            if (!hasVersionOne)
            {
                // Shipped version-zero hit modifiers retain their existing composition/rounding order.
                scheduled.Clear();
                foreach (var existingOwner in Fighters(state))
                    foreach (var existingBinding in ReactionBindings(existingOwner))
                        scheduled.Add(new ScheduledReaction { Owner = existingOwner, Binding = existingBinding });
            }
            using (BeginRootResolution(state, fact.RootActionId))
            {
                if (hasEligibleVersionOne) { state.PassiveSession.Fact(); fact.Sequence = ++state.PassiveEventSequence; }
                foreach (var entry in scheduled)
                {
                    var owner = entry.Owner;
                    var binding = entry.Binding;
                    var rule = binding.Rule;
                    var eventStart = state.Events.Count;
                    if (!MatchesBeforeDamageEligibility(state, owner, binding, actor, target, family, card, cardOrigin, isUltimate, fact.SkillSlot, isSingleTargetCard, isCounter))
                    {
                        if (rule?.ExecutionVersion == 1 && rule.Trigger == PassiveEventKind.BeforeDamage)
                            Trace(state, fact, owner, rule, false, false, "Eligibility gate or event filter did not match.", eventStart);
                        continue;
                    }
                    if (!CanActivate(state, owner, binding, fact, out var blockedReason))
                    { Trace(state, fact, owner, rule, false, false, blockedReason, eventStart); continue; }

                    var context = new CardEffectContext
                    {
                        Battle = state,
                        EffectOwner = owner,
                        Actor = actor,
                        SelectedTarget = target,
                        CardCategory = CardRules.GetEffectCategory(card),
                        CardRank = card?.Rank ?? 0,
                        IsUltimate = isUltimate,
                        DamageFamily = family, EventFact = fact, RootActionId = fact.RootActionId,
                        ReactionOrigin = fact.ReactionOrigin
                    };
                    if (state.CapturePassiveTrace) context.ConditionTrace = new List<PassiveConditionTrace>();
                    if (!CardEffectSystem.ConditionsPass(rule.Conditions, context, target))
                    {
                        if (rule.ExecutionVersion == 1) Trace(state, fact, owner, rule, false, false,
                            "Nested eligibility condition failed.", eventStart, context.ConditionTrace);
                        continue;
                    }

                    var applied = false;
                    if (rule.Commands == null) continue;
                    RecordActivation(state, owner, binding, fact);
                    foreach (var command in rule.Commands)
                    {
                        if (rule.ExecutionVersion == 1) state.PassiveSession.Command();
                        if (command?.ValueSource == PassiveValueSource.OwnerMissingHealthPercent &&
                            rule.ActorRelation != PassiveRelation.Self) continue;
                        applied |= AttackCommandSystem.Apply(command, owner, actor, calculation);
                    }
                    if (applied)
                        calculation.TriggeredPassiveReactionIds.Add(binding.SourceId + ":" + rule.Id);
                    if (rule.ExecutionVersion == 1) Trace(state, fact, owner, rule, true, applied,
                        applied ? "Current-hit modifiers applied." : "No supported current-hit modifiers.", eventStart, context.ConditionTrace);
                }
            }
        }

        /// <summary>Reconcile stance links, then rebuild derived contributions after authoritative mutations.</summary>
        public static void Refresh(BattleState state, ISet<string> initializeFullHealth = null,
            IReadOnlyDictionary<string, int> previousMaxHealthOverrides = null)
        {
            if (state == null) return;
            BattleEngine.ReconcileStanceLinks(state);
            var fighters = Fighters(state);
            // Capture each current maximum and HP ratio before rebuilding derived stats. This
            // prevents HP-modifying auras from feeding their own denominator on refresh.
            var healthRatios = new Dictionary<string, int>(StringComparer.Ordinal);
            var previousMaximums = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var fighter in fighters)
            {
                // Status changes rescale HP as they are applied or removed, so the live maximum
                // is the denominator that matches the fighter's current HP at this boundary.
                var max = Math.Max(1, StatusSystem.GetEffectiveStats(fighter).MaxHealth);
                previousMaximums[fighter.Id] = max;
                healthRatios[fighter.Id] = initializeFullHealth?.Contains(fighter.Id) == true ? 10000 :
                    (int)Math.Min(10000L, (long)Math.Max(0, fighter.Health) * 10000 / max);
            }
            var auraEligibility = CaptureAuraEligibility(state, fighters);
            var previous = new Dictionary<string, List<PassiveStatContribution>>(StringComparer.Ordinal);
            foreach (var fighter in fighters)
            {
                previous.Add(fighter.Id, fighter.PassiveContributions);
                fighter.PassiveContributions = new List<PassiveStatContribution>();
                if (fighter.PassiveImmuneStatusTags == null) fighter.PassiveImmuneStatusTags = new List<string>();
                else fighter.PassiveImmuneStatusTags.Clear();
                fighter.StatReductionImmune = HasStatReductionImmunity(state, fighter);
                fighter.FieldPowerGaugeGainBp = BattleFieldSystem.GetFieldPowerGaugeGainBp(state, fighter);
            }
            // Fixed, field-count and counter auras form the lower dependency layer.
            foreach (var owner in fighters) AddAuras(state, fighters, owner, false, null, healthRatios, auraEligibility);
            AddEntityAuras(state, fighters, false, null, healthRatios, auraEligibility);
            AddFieldAuras(state, fighters);
            var lowerLayer = new Dictionary<string, StatBlock>(StringComparer.Ordinal);
            foreach (var fighter in fighters)
                lowerLayer.Add(fighter.Id, StatusSystem.GetEffectiveStats(fighter));
            foreach (var owner in fighters) AddAuras(state, fighters, owner, true, lowerLayer[owner.Id], healthRatios, auraEligibility);
            AddEntityAuras(state, fighters, true, lowerLayer, healthRatios, auraEligibility);
            AddBasicStatRedistributionPolicies(state, fighters);

            var currentAuras = new HashSet<string>(StringComparer.Ordinal);
            var auraOwners = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var fighter in fighters)
            {
                if (fighter.PassiveContributions == null) continue;
                foreach (var c in fighter.PassiveContributions)
                {
                    if (c == null || string.IsNullOrEmpty(c.OwnerId) || string.IsNullOrEmpty(c.RuleId)) continue;
                    var owner = Find(state, c.OwnerId);
                    var auraDef = owner?.Definition?.Passive?.Auras?.Find(a => (owner.Definition.Passive.Id + ":" + a.Id) == c.RuleId);
                    if (auraDef != null && auraDef.Scaling == PassiveScaling.OwnerCounter) continue;

                    var key = c.OwnerId + "::" + c.RuleId;
                    currentAuras.Add(key);
                    auraOwners[key] = c.OwnerId;
                }
            }

            var newlyActive = new List<string>();
            foreach (var key in currentAuras)
            {
                if (state.ActivePassiveAuras.Contains(key)) continue;
                state.ActivePassiveAuras.Add(key);
                newlyActive.Add(key);
            }
            state.ActivePassiveAuras.RemoveAll(k => !currentAuras.Contains(k));

            foreach (var key in newlyActive)
            {
                var ownerId = auraOwners[key];
                Emit(state, BattleEventKind.PassiveTriggered, ownerId, ownerId, null, 0, "Passive Trigger: " + key);
            }
            foreach (var fighter in fighters)
            {
                var oldHealth = fighter.Health;
                if (fighter.IsAlive && fighter.Health > 0)
                {
                    var maximum = Math.Max(1, StatusSystem.GetEffectiveStats(fighter).MaxHealth);
                    if (initializeFullHealth?.Contains(fighter.Id) == true)
                    {
                        fighter.Health = maximum;
                    }
                    else
                    {
                        StatusSystem.RescaleCurrentHealthForMaxHealthChange(fighter, previousMaximums[fighter.Id]);
                    }
                }
                if (oldHealth == fighter.Health && Same(previous[fighter.Id], fighter.PassiveContributions)) continue;
                var item = Emit(state, BattleEventKind.PassiveStatsChanged, fighter.Id, fighter.Id, null, 0, "Passive stat contributions changed.");
                item.HealthAfter = fighter.Health;
                item.EffectiveMaxHealth = Math.Max(1, StatusSystem.GetEffectiveStats(fighter).MaxHealth);
                foreach (var contribution in fighter.PassiveContributions) item.PassiveContributions.Add(contribution.Clone());
            }
            AbilityVariantSystem.RefreshCards(state);
        }

        private static void AddAuras(BattleState state, List<FighterState> fighters, FighterState owner,
            bool statLayer, StatBlock lowerStats, Dictionary<string, int> healthRatios, HashSet<string> auraEligibility)
        {
            var definitions = owner.Definition?.Passive?.Auras;
            if (definitions == null) return;
            AddAuraDefinitions(state, fighters, owner, definitions, owner.Definition.Passive.Id, statLayer, lowerStats, healthRatios, auraEligibility);
        }

        private static void AddEntityAuras(BattleState state, List<FighterState> fighters, bool statLayer,
            Dictionary<string, StatBlock> lowerLayer, Dictionary<string, int> healthRatios, HashSet<string> auraEligibility)
        {
            if (state.Entities == null) return;
            foreach (var entity in state.Entities)
            {
                if (!BattleEntitySystem.IsAvailable(state, entity)) continue;
                var owner = BattleEntitySystem.FindOwner(state, entity);
                AddAuraDefinitions(state, fighters, owner, entity.Definition.Auras, entity.Id, statLayer,
                    statLayer ? lowerLayer[owner.Id] : null, healthRatios, auraEligibility);
            }
        }

        private static bool HasStatReductionImmunity(BattleState state, FighterState fighter)
        {
            var policies = fighter?.Definition?.Passive?.Policies;
            if (policies == null || policies.Count == 0) return false;
            var context = new CardEffectContext { Battle = state, EffectOwner = fighter, Actor = fighter, SelectedTarget = fighter };
            foreach (var policy in policies)
            {
                if (policy?.Kind != CombatPolicyKind.StatReductionImmunity) continue;
                if (!IsAvailable(state, fighter, policy.Gate)) continue;
                if (CardEffectSystem.ConditionsPass(policy.Conditions, context, fighter)) return true;
            }
            return false;
        }

        private static void AddBasicStatRedistributionPolicies(BattleState state, List<FighterState> fighters)
        {
            var basicStats = new[] { StatId.Attack, StatId.Defense, StatId.MaxHealth };
            foreach (var fighter in fighters)
            {
                var policies = fighter?.Definition?.Passive?.Policies;
                if (policies == null || policies.Count == 0 || !fighter.IsAlive || fighter.Health <= 0) continue;
                var context = new CardEffectContext { Battle = state, EffectOwner = fighter, Actor = fighter, SelectedTarget = fighter };
                foreach (var policy in policies)
                {
                    if (policy?.Kind != CombatPolicyKind.BasicStatRedistribution) continue;
                    if (!IsAvailable(state, fighter, policy.Gate)) continue;
                    if (!CardEffectSystem.ConditionsPass(policy.Conditions, context, fighter)) continue;
                    var stepBp = Math.Max(1, policy.RedistributionStackBonusBp);
                    var budget = Math.Max(1, policy.RedistributionStackBudget);
                    var withoutSelf = StatusSystem.GetEffectiveStats(fighter);
                    var deficits = new int[3];
                    for (var i = 0; i < 3; i++)
                    {
                        var baseVal = Math.Max(1, fighter.Stats.Get(basicStats[i]));
                        var curVal = withoutSelf.Get(basicStats[i]);
                        deficits[i] = curVal < baseVal
                            ? (int)Math.Min(int.MaxValue, ((long)(baseVal - curVal) * 10000L + baseVal - 1) / baseVal)
                            : 0;
                    }
                    // Start evenly distributed (1 stack each for budget 3: +10% ATK / +10% DEF / +10% HP).
                    var stacks = new int[3];
                    for (var s = 0; s < budget; s++) stacks[s % 3]++;
                    // Priority order: highest deficit first, tie-break Attack > Defense > MaxHealth.
                    var order = new[] { 0, 1, 2 };
                    Array.Sort(order, (a, b) => deficits[b] != deficits[a] ? deficits[b].CompareTo(deficits[a]) : a.CompareTo(b));
                    for (var pos = 0; pos < 3; pos++)
                    {
                        var idx = order[pos];
                        if (deficits[idx] <= 0) continue;
                        var needed = Math.Min(budget, (deficits[idx] + stepBp - 1) / stepBp);
                        while (stacks[idx] < needed)
                        {
                            var donor = -1;
                            // Pull stacks from lower-priority stats with the smallest deficit (tie-break MaxHealth > Defense > Attack).
                            for (var dPos = pos + 1; dPos < 3; dPos++)
                            {
                                var candidate = order[dPos];
                                if (stacks[candidate] <= 0) continue;
                                if (donor < 0 || deficits[candidate] < deficits[donor] ||
                                    (deficits[candidate] == deficits[donor] && candidate > donor))
                                    donor = candidate;
                            }
                            if (donor < 0) break;
                            stacks[donor]--;
                            stacks[idx]++;
                        }
                    }
                    var ruleId = (fighter.Definition.Passive?.Id ?? fighter.Id) + ":" + (policy.Id ?? "basic-stat-redistribution");
                    for (var i = 0; i < 3; i++)
                    {
                        if (stacks[i] <= 0) continue;
                        fighter.PassiveContributions.Add(new PassiveStatContribution
                        {
                            OwnerId = fighter.Id,
                            RuleId = ruleId,
                            Modifier = new StatModifierDefinition
                            {
                                Target = ModifierTarget.Stat,
                                Stat = basicStats[i],
                                Operation = ModifierOperation.PercentOfBase,
                                Amount = stacks[i] * stepBp
                            }
                        });
                    }
                }
            }
        }

        private static void AddFieldAuras(BattleState state, List<FighterState> fighters)
        {
            foreach (var side in new[] { TeamSide.Player, TeamSide.Opponent })
            {
                var field = state.Team(side)?.ActiveField;
                if (!BattleFieldSystem.IsAvailable(state, field) || field.Definition == null) continue;
                var ruleId = "field:" + field.Id;
                foreach (var target in fighters)
                {
                    if (target == null || !target.IsAlive || target.Health <= 0 || target.IsReserve || target.Side != side) continue;
                    if (field.Definition.Modifiers != null)
                        foreach (var def in field.Definition.Modifiers)
                        {
                            if (def == null) continue;
                            var modifier = def.Clone();
                            if (modifier.AdditiveSourceStatCoefficientBp != 0 && field.SourceStats != null)
                            {
                                var sourceVal = field.SourceStats.Get(modifier.AdditiveSourceStat);
                                var bonus = BigInteger.Divide(new BigInteger(sourceVal) * modifier.AdditiveSourceStatCoefficientBp, 10000);
                                modifier.Amount = (int)BigInteger.Max(int.MinValue, BigInteger.Min(int.MaxValue, new BigInteger(modifier.Amount) + bonus));
                                modifier.AdditiveSourceStatCoefficientBp = 0;
                            }
                            if (modifier.Amount != 0)
                                target.PassiveContributions.Add(new PassiveStatContribution
                                {
                                    OwnerId = field.OwnerFighterId,
                                    RuleId = ruleId,
                                    Modifier = modifier
                                });
                        }
                    if (field.Definition.ElementalModifiers != null)
                        foreach (var elem in field.Definition.ElementalModifiers)
                        {
                            if (elem == null || elem.Element == ElementId.None) continue;
                            if (elem.DamageDealtBp != 0)
                                target.PassiveContributions.Add(new PassiveStatContribution
                                {
                                    OwnerId = field.OwnerFighterId,
                                    RuleId = ruleId,
                                    Modifier = new StatModifierDefinition
                                    {
                                        Target = ModifierTarget.ElementalDamageDealt,
                                        Element = elem.Element,
                                        Operation = ModifierOperation.PercentagePoints,
                                        Amount = elem.DamageDealtBp
                                    }
                                });
                            if (elem.ResistanceBp != 0)
                                target.PassiveContributions.Add(new PassiveStatContribution
                                {
                                    OwnerId = field.OwnerFighterId,
                                    RuleId = ruleId,
                                    Modifier = new StatModifierDefinition
                                    {
                                        Target = ModifierTarget.ElementalResistance,
                                        Element = elem.Element,
                                        Operation = ModifierOperation.PercentagePoints,
                                        Amount = elem.ResistanceBp
                                    }
                                });
                        }
                }
            }
        }

        private static int ResolveSkillSlot(FighterState actor, CardState card)
        {
            if (actor?.Definition?.Skills == null || card == null || card.Kind == CardKind.Ultimate || string.IsNullOrEmpty(card.SkillId))
                return 0;
            return actor.Definition.Skills.Find(s => s != null && s.Id == card.SkillId)?.Slot ?? 0;
        }

        private static void AddAuraDefinitions(BattleState state, List<FighterState> fighters, FighterState owner,
            List<PassiveAuraDefinition> definitions, string prefix, bool statLayer, StatBlock lowerStats,
            Dictionary<string, int> healthRatios, HashSet<string> auraEligibility)
        {
            if (definitions == null) return;
            var rules = new List<PassiveAuraDefinition>(definitions);
            rules.Sort((a, b) => StringComparer.Ordinal.Compare(a.Id, b.Id));
            foreach (var rule in rules)
            {
                var healthScaling = rule.Scaling == PassiveScaling.OwnerRemainingHealth || rule.Scaling == PassiveScaling.OwnerMissingHealth;
                if (!IsAvailable(state, owner, rule.Gate) || (rule.Scaling == PassiveScaling.OwnerStat || healthScaling) != statLayer) continue;
                if (rule.RequireRoster && (rule.RosterRequirement == null || !CardEffectSystem.ConditionsPass(
                    new List<EffectConditionDefinition> { rule.RosterRequirement },
                    new CardEffectContext { Battle = state, Actor = owner, EffectOwner = owner, SelectedTarget = owner }, owner))) continue;
                long units = 1;
                long divisor = 1;
                if (rule.Scaling == PassiveScaling.OwnerCounter) units = Counter(owner, rule.ScalingKey);
                else if (rule.Scaling == PassiveScaling.FieldStatusStacks)
                {
                    units = 0;
                    foreach (var subject in fighters)
                        if (subject.IsAlive && subject.Health > 0 && !subject.IsReserve && Related(owner, subject, rule.ScalingRelation))
                            units += string.Equals(rule.ScalingKey, "polarity.debuff", StringComparison.OrdinalIgnoreCase)
                                ? StatusSystem.Count(subject, StatusPolarity.Debuff)
                                : StatusSystem.Count(subject, requiredTag: rule.ScalingKey);
                }
                else if (rule.Scaling == PassiveScaling.OwnerPowerGauge) units = Math.Max(0, owner.PowerGauge);
                else if (rule.Scaling == PassiveScaling.TeamPowerGauge)
                {
                    units = 0;
                    foreach (var subject in fighters)
                        if (subject.IsAlive && subject.Health > 0 && !subject.IsReserve && Related(owner, subject, rule.ScalingRelation))
                            units += Math.Max(0, subject.PowerGauge);
                }
                else if (rule.Scaling == PassiveScaling.TeamUltimateLevel)
                {
                    units = 0;
                    foreach (var subject in fighters)
                        if (subject.IsAlive && subject.Health > 0 && Related(owner, subject, rule.ScalingRelation))
                            units += Math.Max(1, subject.ConstellationTier + 1);
                }
                else if (healthScaling)
                {
                    units = rule.Scaling == PassiveScaling.OwnerMissingHealth ? 10000 - healthRatios[owner.Id] : healthRatios[owner.Id];
                    divisor = Math.Max(1, rule.HealthStepBp);
                    if (rule.WholeHealthSteps) { units /= divisor; divisor = 1; }
                }
                else if (statLayer) { units = lowerStats.Get(rule.SourceStat); divisor = 10000; }
                // Constant auras have exactly one contribution. MaximumUnits is a hidden,
                // irrelevant field for this scaling mode and may be zero in serialized assets.
                if (rule.Scaling != PassiveScaling.Constant)
                    units = Math.Min(healthScaling ? (long)rule.MaximumUnits * divisor : rule.MaximumUnits, Math.Max(0, units));
                foreach (var target in fighters)
                {
                    if (!Matches(owner, target, rule.Targets)) continue;
                    if (!auraEligibility.Contains(AuraEligibilityKey(owner, prefix, rule, target))) continue;
                    if (rule.ImmuneStatusTags != null && rule.ImmuneStatusTags.Count > 0)
                    {
                        if (target.PassiveImmuneStatusTags == null) target.PassiveImmuneStatusTags = new List<string>();
                        foreach (var immuneTag in rule.ImmuneStatusTags)
                        {
                            if (!string.IsNullOrWhiteSpace(immuneTag) &&
                                !target.PassiveImmuneStatusTags.Exists(t => string.Equals(t, immuneTag, StringComparison.OrdinalIgnoreCase)))
                                target.PassiveImmuneStatusTags.Add(immuneTag);
                        }
                    }
                    foreach (var definition in rule.Modifiers)
                    {
                        var modifier = definition.Clone();
                        var amount = new BigInteger(modifier.Amount) * units;
                        amount /= divisor;
                        modifier.Amount = (int)BigInteger.Max(int.MinValue, BigInteger.Min(int.MaxValue, amount));
                        if (modifier.Amount != 0) target.PassiveContributions.Add(new PassiveStatContribution {
                            OwnerId = owner.Id, RuleId = prefix + ":" + rule.Id, Modifier = modifier });
                    }
                }
            }
        }

        private static bool Matches(FighterState owner, FighterState target, PassiveTargetFilter filter) =>
            target.IsAlive && target.Health > 0 && (filter.IncludeReserve || !target.IsReserve) &&
            (filter.IncludeOwner || owner.Id != target.Id) && Related(owner, target, filter.Relation) &&
            (string.IsNullOrEmpty(filter.AttributeId) || target.Definition.AttributeId == filter.AttributeId) &&
            (string.IsNullOrEmpty(filter.SeriesId) || target.Definition.SeriesId == filter.SeriesId) &&
            (string.IsNullOrEmpty(filter.FamilyId) || target.Definition.FamilyId == filter.FamilyId) &&
            (string.IsNullOrEmpty(filter.TraitId) || target.HasTrait(filter.TraitId)) &&
            (filter.RarityIds == null || filter.RarityIds.Count == 0 ||
             filter.RarityIds.Exists(r => string.Equals(r, target.Definition?.RarityId, StringComparison.OrdinalIgnoreCase)));

        private static bool Related(FighterState owner, FighterState subject, PassiveRelation relation) =>
            relation == PassiveRelation.Any || subject != null && (relation == PassiveRelation.Self ? subject.Id == owner.Id :
                relation == PassiveRelation.Allies ? subject.Side == owner.Side : subject.Side != owner.Side);

        internal static void Notify(BattleState state, PassiveEventKind kind)
        {
            Dispatch(state, new PassiveFact { Kind = kind, TurnSide = state.ActingSide });
        }

        internal static void NotifyCardHandChange(BattleState state, FighterState owner, PassiveEventKind kind, string rootActionId = null)
        {
            if (state == null || owner == null || !owner.IsAlive || owner.Health <= 0) return;
            EmitFact(state, new PassiveFact
            {
                Kind = kind,
                TurnSide = state.ActingSide,
                ActorId = owner.Id,
                TargetId = owner.Id,
                RootActionId = rootActionId,
                VersionedLifecycleOnly = true
            });
        }

        internal static void NotifyEntityHit(BattleState state, FighterState owner, FighterState target,
            string entityDefinitionId, string rootActionId) => Dispatch(state, new PassiveFact {
                Kind = PassiveEventKind.EntityHit, ActorId = owner.Id, TargetId = target.Id,
                EntityDefinitionId = entityDefinitionId, RootActionId = rootActionId, TurnSide = state.ActingSide });

        internal static void NotifyElementalReaction(BattleState state, PassiveFact fact) => Dispatch(state, fact);

        internal static void NotifyFighterDefeated(BattleState state, FighterState defeated,
            FighterState source = null, string rootActionId = null, bool cardOrigin = false,
            bool isUltimate = false, CardCategory category = CardCategory.Attack, int cardRank = 0)
        {
            if (state == null || defeated == null) return;
            using var resolution = BeginRootResolution(state, rootActionId);
            BattleEntitySystem.RemoveOwned(state, defeated.Id, rootActionId);
            BattleFieldSystem.RemoveOwned(state, defeated.Id, rootActionId);
            var cleared = new List<(FighterState Target, List<StatusInstance> Removed)>();
            foreach (var target in Fighters(state))
            {
                var active = target?.Statuses?.Instances;
                if (active == null) continue;
                var owned = active.FindAll(status => status?.SourceFighterId == defeated.Id &&
                    StatusSystem.EndsOnOwnerDefeat(status));
                if (owned.Count == 0) continue;
                var previous = active.ConvertAll(status => status?.Clone());
                var oldMaximum = Math.Max(1, StatusSystem.GetEffectiveStats(target).MaxHealth);
                foreach (var status in owned) target.Statuses.RemoveInstance(status.InstanceId);
                var removed = previous.FindAll(status => status != null &&
                    !active.Exists(remaining => remaining?.InstanceId == status.InstanceId));
                if (removed.Count == 0) continue;
                StatusSystem.RescaleCurrentHealthForMaxHealthChange(target, oldMaximum);
                var shieldRemoved = BattleEngine.RemoveExpiredBarrierShield(target, removed);
                var removal = Emit(state, BattleEventKind.StatusRemoved, defeated.Id, target.Id, rootActionId,
                    removed.Count, null);
                removal.ShieldAfter = target.Shield;
                removal.ShieldChanged = shieldRemoved > 0;
                removal.StatusesAfter = active.ConvertAll(status => status?.Clone());
                cleared.Add((target, removed));
            }
            foreach (var (target, removed) in cleared)
                RecordStatusRemovals(state, defeated, target, removed, StatusRemovalReason.OwnerDefeated,
                    rootActionId, cardOrigin);
            Dispatch(state, new PassiveFact { Kind = PassiveEventKind.FighterDefeated,
                TurnSide = state.ActingSide, ActorId = source?.Id, TargetId = defeated.Id,
                RootActionId = rootActionId, CardOrigin = cardOrigin, IsUltimate = isUltimate,
                CardCategory = category, CardRank = cardRank });
        }

        public static void NotifyDamageResolved(BattleState state, FighterState source, FighterState target, int damageAmount,
            string rootActionId = null, bool cardOrigin = false, bool isUltimate = false,
            DamageFamily family = DamageFamily.Normal, CardCategory category = CardCategory.Attack, int cardRank = 0,
            bool wasCritical = false, bool wasBlocked = false, int hitIndex = 1, int hitCount = 1,
            bool deferUntilActionResolved = false)
        {
            // Positive damage is a successful hit even when partially blocked; zero-damage Patience/endure is not.
            // Evades never reach this notification because BattleEngine exits before resolving damage.
            if (state == null || target == null || damageAmount <= 0) return;
            var damageElement = ElementId.None;
            var damageOrigin = ElementalDamageOrigin.Unspecified;
            var dotType = DotType.None;
            string statusRecipeId = null;
            for (var eventIndex = state.Events.Count - 1; eventIndex >= 0; eventIndex--)
            {
                var contact = state.Events[eventIndex];
                if (contact.Kind != BattleEventKind.DamageApplied || contact.SourceId != source?.Id ||
                    contact.TargetId != target.Id || contact.RootActionId != rootActionId && contact.CardId != rootActionId) continue;
                damageElement = contact.DamageElement;
                damageOrigin = contact.DamageOrigin;
                dotType = contact.DotType;
                statusRecipeId = contact.StatusRecipeId;
                break;
            }
            if (cardOrigin && damageOrigin == ElementalDamageOrigin.Card)
                TurnLedger.RecordAttackContact(state, source, target.Id, rootActionId);
            var card = cardOrigin
                ? state.Events.FindLast(item => (item.Kind == BattleEventKind.CardPlayed || item.Kind == BattleEventKind.CounterStarted) && item.CardId == rootActionId)?.Card
                : null;
            PublishDamageResolved(state, new PassiveFact { Kind = PassiveEventKind.DamageResolved,
                ActorId = source?.Id, TargetId = target.Id, RootActionId = rootActionId, DamageAmount = damageAmount,
                CardOrigin = cardOrigin, IsSingleTargetCard = card?.TargetScope == EffectTargetScope.SelectedEnemy,
                IsCounter = card?.Id?.Contains(":counter:") == true || card?.Id?.Contains(":cast:") == true,
                IsUltimate = isUltimate, DamageFamily = family, DotType = dotType, DamageElement = damageElement, DamageOrigin = damageOrigin,
                EventStatusRecipeId = statusRecipeId, CardCategory = category,
                CardRank = cardRank, SkillSlot = ResolveSkillSlot(source, card), WasCritical = wasCritical, WasBlocked = wasBlocked,
                HitIndex = hitIndex, HitCount = Math.Max(1, hitCount) }, deferUntilActionResolved);
        }

        internal static void NotifyReflectionResolved(BattleState state, FighterState target, List<ReflectionDamageContribution> contributions,
            int amount, DamageFamily family, ElementId element, string rootActionId,
            ElementalDamageOrigin origin = ElementalDamageOrigin.Reflection)
        {
            if (amount <= 0) return;
            PublishDamageResolved(state, new PassiveFact { Kind = PassiveEventKind.DamageResolved,
                ActorId = contributions.Count == 1 ? contributions[0].SourceId : null,
                TargetId = target.Id, RootActionId = rootActionId, DamageAmount = amount, ReflectionContributions = contributions,
                DamageFamily = family, DamageElement = element, DamageOrigin = origin,
                HitIndex = 1, HitCount = 1 }, deferUntilActionResolved: false);
        }

        private static PassiveFact BindReflectionActor(BattleState state, PassiveFact hit, FighterState owner, PassiveRelation relation)
        {
            if (hit.ReflectionContributions == null) return hit;
            // Outgoing passives see their own share. Other observers see the whole hit
            // once, with an actor that satisfies their relation filter.
            var own = hit.ReflectionContributions.Find(contribution =>
                contribution.Amount > 0 && contribution.SourceId == owner.Id && Related(owner, owner, relation));
            var matching = own ?? hit.ReflectionContributions.Find(contribution =>
                contribution.Amount > 0 && Related(owner, Find(state, contribution.SourceId), relation));
            if (matching == null) return null;
            var fact = hit.Clone();
            fact.ActorId = matching.SourceId;
            if (own != null) fact.DamageAmount = own.Amount;
            return fact;
        }

        private static void PublishDamageResolved(BattleState state, PassiveFact fact, bool deferUntilActionResolved)
        {
            fact.TurnSide = state.ActingSide;
            fact.ReactionOrigin = state.PassiveSession?.ReactionDepth > 0;
            var rootActionId = fact.RootActionId;
            if (!string.IsNullOrEmpty(rootActionId) && ScheduledBindings(state, fact).Exists(s =>
                s.Binding.Rule.Trigger == PassiveEventKind.DamageResolved && ImpactDamageTiming(s.Binding.Rule) == PassiveDamageTiming.AfterAction))
            {
                var queued = state.PendingAfterActionDamageFacts.Find(f => f.RootActionId == rootActionId &&
                    f.ActorId == fact.ActorId && f.TargetId == fact.TargetId && f.DamageFamily == fact.DamageFamily &&
                    f.DotType == fact.DotType && f.ReactionOrigin == fact.ReactionOrigin && f.CardOrigin == fact.CardOrigin &&
                    f.DamageElement == fact.DamageElement && f.DamageOrigin == fact.DamageOrigin);
                if (queued == null) state.PendingAfterActionDamageFacts.Add(fact.Clone());
                else
                {
                    queued.DamageAmount = (int)Math.Min(int.MaxValue, (long)queued.DamageAmount + fact.DamageAmount);
                    queued.WasCritical |= fact.WasCritical; queued.WasBlocked |= fact.WasBlocked;
                    queued.HitCount = Math.Max(queued.HitCount, fact.HitCount);
                    queued.HitIndex = Math.Max(queued.HitIndex, fact.HitIndex);
                }
            }
            if (deferUntilActionResolved && !string.IsNullOrEmpty(rootActionId))
            {
                // Opt-in contact rules can react between hits (for example a health-threshold barrier).
                // Existing action/final-hit programs retain their established deferred ordering.
                if (HasEligibleRule(state, fact, PassiveDamageTiming.OnContact, checkActivation: true))
                    Dispatch(state, fact, PassiveDamageTiming.OnContact);
                fact.ContactTimingDispatched = true;
                var previous = state.PendingPassiveDamageFacts.Find(f => f.RootActionId == rootActionId &&
                    f.ActorId == fact.ActorId && f.TargetId == fact.TargetId && f.DamageFamily == fact.DamageFamily &&
                    f.DotType == fact.DotType && f.ReactionOrigin == fact.ReactionOrigin && f.CardOrigin == fact.CardOrigin &&
                    f.DamageElement == fact.DamageElement && f.DamageOrigin == fact.DamageOrigin);
                if (previous == null) state.PendingPassiveDamageFacts.Add(fact);
                else
                {
                    previous.DamageAmount = (int)Math.Min(int.MaxValue, (long)previous.DamageAmount + fact.DamageAmount);
                    previous.WasCritical |= fact.WasCritical; previous.WasBlocked |= fact.WasBlocked;
                    previous.HitCount = Math.Max(previous.HitCount, fact.HitCount);
                    previous.HitIndex = Math.Max(previous.HitIndex, fact.HitIndex);
                }
            }
            else Dispatch(state, fact);
        }

        /// <summary>Evaluate attack facts against the statuses left by this action, with any-hit crit/block facts.</summary>
        public static void ResolveActionDamageReactions(BattleState state, string rootActionId)
        {
            var facts = state.PendingPassiveDamageFacts.FindAll(f => f.RootActionId == rootActionId);
            state.PendingPassiveDamageFacts.RemoveAll(f => f.RootActionId == rootActionId);
            foreach (var fact in facts)
            {
                fact.HitIndex = fact.HitCount;
                Dispatch(state, fact);
            }
        }

        private static readonly PassiveExecutionPhase[] AfterActionPhases =
        {
            PassiveExecutionPhase.Before,
            PassiveExecutionPhase.Normal,
            PassiveExecutionPhase.After
        };

        /// <summary>Resolve completed-action damage totals phase-by-phase (Before -> Normal -> After) across all targets of the action.</summary>
        public static void ResolveAfterActionDamageReactions(BattleState state, string rootActionId)
        {
            if (state == null || string.IsNullOrEmpty(rootActionId)) return;
            using (BeginRootResolution(state, rootActionId))
            {
                while (state.PendingAfterActionDamageFacts.Exists(f => f.RootActionId == rootActionId))
                {
                    var facts = state.PendingAfterActionDamageFacts.FindAll(f => f.RootActionId == rootActionId);
                    state.PendingAfterActionDamageFacts.RemoveAll(f => f.RootActionId == rootActionId);
                    foreach (var phase in AfterActionPhases)
                    {
                        foreach (var fact in facts)
                        {
                            fact.HitIndex = fact.HitCount;
                            Dispatch(state, fact, PassiveDamageTiming.AfterAction, phase);
                        }
                    }
                }
            }
        }

        /// <summary>Resolve final-hit reactions while the attack is still in its damage presentation window.</summary>
        public static void ResolveFinalHitDamageReactions(BattleState state, string rootActionId)
        {
            if (state?.PendingPassiveDamageFacts == null || string.IsNullOrEmpty(rootActionId)) return;
            var facts = state.PendingPassiveDamageFacts.FindAll(f => f.RootActionId == rootActionId);
            foreach (var fact in facts)
            {
                fact.HitIndex = fact.HitCount;
                if (HasEligibleRule(state, fact, PassiveDamageTiming.FinalHit, checkActivation: true))
                    Dispatch(state, fact, PassiveDamageTiming.FinalHit);
            }
        }

        /// <summary>Single gateway for effect-driven gauge changes. Positive passive refunds cannot be mistaken for card drains.</summary>
        public static int ChangePowerGauge(BattleState state, FighterState actor, FighterState target, int requestedDelta,
            string rootActionId = null, bool cardOrigin = false, bool isUltimate = false)
        {
            var fact = CommitGauge(state, actor, target, requestedDelta, rootActionId, cardOrigin, isUltimate);
            if (fact == null) return 0;
            Dispatch(state, fact);
            return fact.GaugeDelta;
        }

        /// <summary>Publishes a gauge change that was already applied by the card/gauge rules layer.</summary>
        public static void NotifyPowerGaugeChanged(BattleState state, FighterState actor, FighterState target,
            int previousGauge, int previousRemainderBp, string rootActionId = null, bool cardOrigin = false,
            bool isUltimate = false, string message = "Power gauge changed.")
        {
            var fact = CreateGaugeChangeFact(state, actor, target, previousGauge, previousRemainderBp,
                rootActionId, cardOrigin, isUltimate, message);
            if (fact != null) Dispatch(state, fact);
        }

        private static PassiveFact CommitGauge(BattleState state, FighterState actor, FighterState target, int delta,
            string rootActionId, bool cardOrigin, bool ultimate, int? exactDeltaBp = null)
        {
            if (state == null || target == null || !target.IsAlive || target.Health <= 0 || target.PowerGaugeDisabled) return null;
            var requestedBp = exactDeltaBp.HasValue ? exactDeltaBp.Value : (long)delta * 10000;
            if (requestedBp > 0 && StatusSystem.IsPowerGaugeGainBlocked(target)) return null;
            if (CombatPolicySystem.BlocksGaugeLoss(state, target, exactDeltaBp ?? delta, rootActionId)) return null;
            var before = target.PowerGauge;
            var beforeBp = (long)before * 10000 + Math.Max(0, Math.Min(9999, target.PowerGaugeRemainderBp));
            var maxGauge = PowerGaugeRules.GetUltimateCost(target);
            var afterBp = Math.Max(0, Math.Min(maxGauge * 10000L,
                beforeBp + requestedBp));
            target.PowerGauge = (int)(afterBp / 10000);
            target.PowerGaugeRemainderBp = (int)(afterBp % 10000);
            var fact = CreateGaugeChangeFact(state, actor, target, before, (int)(beforeBp % 10000),
                rootActionId, cardOrigin, ultimate, "Power gauge changed.");
            if (fact == null) return null;
            if (target.PowerGauge < maxGauge)
            {
                var hand = state.Team(target.Side).Hand;
                var removedCard = false;
                for (var i = hand.Count - 1; i >= 0; i--)
                {
                    var card = hand[i];
                    if (card.OwnerFighterId != target.Id || card.Kind != CardKind.Ultimate) continue;
                    hand.RemoveAt(i);
                    removedCard = true;
                    Emit(state, BattleEventKind.CardRemoved, target.Id, target.Id, rootActionId, 0, "Ultimate lost readiness.").CardId = card.Id;
                }
                if (removedCard)
                {
                    var merges = new List<BattleEvent>();
                    CardRules.MergeAdjacent(state.Team(target.Side), null, merges);
                    foreach (var merge in merges)
                    {
                        merge.Id = state.Events.Count + 1;
                        merge.RootActionId = rootActionId;
                        state.Events.Add(merge);
                    }
                }
            }
            return fact;
        }

        private static PassiveFact CreateGaugeChangeFact(BattleState state, FighterState actor, FighterState target,
            int previousGauge, int previousRemainderBp, string rootActionId, bool cardOrigin, bool ultimate, string message)
        {
            if (state == null || target == null) return null;
            var beforeBp = (long)previousGauge * 10000 + Math.Max(0, Math.Min(9999, previousRemainderBp));
            var afterBp = (long)target.PowerGauge * 10000 + Math.Max(0, Math.Min(9999, target.PowerGaugeRemainderBp));
            var deltaBp = (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, afterBp - beforeBp));
            if (deltaBp == 0) return null;
            var delta = target.PowerGauge - previousGauge;
            var item = Emit(state, BattleEventKind.PowerGaugeChanged, actor?.Id, target.Id, rootActionId,
                delta, message ?? "Power gauge changed.");
            item.PowerGaugeAfter = target.PowerGauge;
            item.PowerGaugeRemainderAfter = target.PowerGaugeRemainderBp;
            item.GaugeDeltaBp = deltaBp;
            return new PassiveFact { Kind = PassiveEventKind.GaugeChanged, ActorId = actor?.Id, TargetId = target.Id,
                RootActionId = rootActionId, TurnSide = state.ActingSide, CardOrigin = cardOrigin, IsUltimate = ultimate,
                GaugeDelta = delta, GaugeDeltaBp = deltaBp };
        }

        private static void Dispatch(BattleState state, PassiveFact first, PassiveDamageTiming? timingFilter = null,
            PassiveExecutionPhase? phaseFilter = null)
        {
            using (BeginRootResolution(state, first.RootActionId))
            {
                var session = state.PassiveSession;
                first.ReactionOrigin |= session.ReactionDepth > 0;
                session.Queue.Enqueue(new PassiveDispatchEntry { Fact = first, Timing = timingFilter, Phase = phaseFilter });
                if (session.IsDraining) return;
                session.IsDraining = true;
                try
                {
            while (session.Queue.Count > 0)
            {
                var entry = session.Queue.Dequeue();
                ProcessFact(state, entry.Fact, entry.Timing, entry.Phase);
            }
                }
                finally { session.IsDraining = false; }
            }
        }

        private static void ProcessFact(BattleState state, PassiveFact incoming, PassiveDamageTiming? timingFilter = null,
            PassiveExecutionPhase? phaseFilter = null)
        {
            var session = state.PassiveSession;
            session.Fact();
                incoming.Sequence = ++state.PassiveEventSequence;
                foreach (var scheduled in ScheduledBindings(state, incoming))
                {
                        var owner = scheduled.Owner;
                        var binding = scheduled.Binding;
                        var rule = binding.Rule;
                        if (rule == null) continue;
                        if (phaseFilter.HasValue)
                        {
                            var rulePhase = rule.ExecutionVersion == 1 ? rule.Phase : PassiveExecutionPhase.Normal;
                            if (rulePhase != phaseFilter.Value) continue;
                        }
                        var trigger = incoming;
                        if (rule.Trigger != incoming.Kind)
                        {
                            // Active-only opening rules were unavailable while this fighter was in SUB.
                            // Keep the actorless opening context local to the entrant. Roster grants
                            // already ran at battle start, and explicit reserve rules use the original fact.
                            if (incoming.Kind != PassiveEventKind.ReserveEntered || owner.Id != incoming.ActorId ||
                                binding.StatusOwned || rule.Trigger != PassiveEventKind.BattleStarted ||
                                rule.Gate?.Presence != PassivePresence.LivingActive) continue;
                            trigger = new PassiveFact { Kind = PassiveEventKind.BattleStarted,
                                TurnSide = incoming.TurnSide, Sequence = incoming.Sequence,
                                RootActionId = incoming.RootActionId, ReactionOrigin = incoming.ReactionOrigin };
                        }
                        var fact = BindReflectionActor(state, trigger, owner, rule.ActorRelation);
                        if (fact == null)
                        {
                            Trace(state, incoming, owner, rule, false, false, "No reflection source matched the actor relation.", state.Events.Count);
                            continue;
                        }
                        var factActor = Find(state, fact.ActorId);
                        var factTarget = Find(state, fact.TargetId);
                        var eventStart = state.Events.Count;
                        if (!MatchesFactEligibility(state, owner, binding, fact, factActor, factTarget, timingFilter))
                        {
                            Trace(state, fact, owner, rule, false, false, "Eligibility gate or event filter did not match.", eventStart);
                            continue;
                        }
                        if (!CanActivate(state, owner, binding, fact, out var blockedReason))
                        {
                            Trace(state, fact, owner, rule, false, false, blockedReason, eventStart);
                            continue;
                        }
                        var context = new CardEffectContext { Battle = state, EffectOwner = owner,
                            Actor = factActor ?? owner, SelectedTarget = factTarget ?? owner,
                            RootActionId = fact.RootActionId,
                            SourceStatsOverride = binding.Field?.SourceStats?.Clone(),
                            Provenance = new EffectProvenance { Origin = binding.StatusOwned ? EffectOrigin.SkillGrantedStatus : EffectOrigin.CharacterPassive,
                                AbilityId = binding.Status?.Snapshot?.GrantingAbilityId, Rank = binding.Status?.Snapshot?.GrantingRank ?? 0,
                                Tier = binding.Status?.Snapshot?.GrantingTier ?? 0, EffectId = rule.Id, StatusInstanceId = binding.Status?.InstanceId },
                            CardCategory = fact.CardCategory, CardRank = fact.CardRank, IsUltimate = fact.IsUltimate,
                            DamageFamily = fact.DamageFamily, WasCritical = fact.WasCritical, WasBlocked = fact.WasBlocked,
                            HitIndex = fact.HitIndex, HitCount = fact.HitCount,
                            IsFinalHit = fact.Kind == PassiveEventKind.DamageResolved && timingFilter == PassiveDamageTiming.FinalHit,
                            EventFact = fact.Clone(), ReactionOrigin = true, ExecutionVersion = rule.ExecutionVersion,
                            ResourceKey = fact.ResourceKey, PreviousResourceValue = fact.PreviousResourceValue,
                            ResourceValue = fact.ResourceValue, RemovedStatus = fact.RemovedStatus?.Clone(),
                            HealingAmount = fact.HealingAmount, ExecutingRuleId = binding.SourceId + ":" + rule.Id };
                        if (state.CapturePassiveTrace) context.ConditionTrace = new List<PassiveConditionTrace>();
                        var passed = CardEffectSystem.ConditionsPass(rule.Conditions, context, context.SelectedTarget);
                        var commands = passed ? rule.Commands : rule.ElseCommands;
                        if ((commands == null || commands.Count == 0) && (!passed || rule.Actions == null || rule.Actions.Count == 0))
                        {
                            Trace(state, fact, owner, rule, passed, false,
                                passed ? "No commands in selected branch." : "Nested eligibility condition failed; no else commands.", eventStart, context.ConditionTrace);
                            continue;
                        }
                        RecordActivation(state, owner, binding, fact);
                        var executed = false;
                        session.ReactionDepth++;
                        try
                        {
                        if (passed && rule.Actions != null && rule.Actions.Count > 0)
                            executed |= ExecuteActions(state, owner, context, rule.Actions);
                        foreach (var command in commands ?? new List<PassiveCommandDefinition>())
                        {
                            session.Command();
                            if (command == null || AttackCommandRules.IsSupported(command.Kind)) continue;
                            // On-attack additional damage is one unsplit packet on the final hit,
                            // regardless of a legacy reaction's per-hit timing setting.
                            if (fact.Kind == PassiveEventKind.DamageResolved && fact.CardOrigin &&
                                fact.HitIndex < fact.HitCount && command.Kind == PassiveCommandKind.ExecuteEffect &&
                                command.Effect?.Kind == CardEffectOperationKind.Damage &&
                                command.Effect.Damage?.Family == DamageFamily.Additional) continue;
                            // One activation per command/owner/action, even across hits and area targets.
                            // Status tick notifications with no root action remain independent events.
                            if (rule.ExecutionVersion == 0 && fact.Kind == PassiveEventKind.DamageResolved && !string.IsNullOrEmpty(fact.RootActionId))
                            {
                                var receipt = fact.RootActionId + "\0" + owner.Id + "\0" + binding.SourceId + "\0" +
                                    rule.Id + "\0" + passed + "\0" + commands.IndexOf(command);
                                if (rule.LimitScope == PassiveLimitScope.RootActionTarget)
                                    receipt += "\0" + fact.TargetId;
                                if (state.PassiveDamageReactionReceipts.Contains(receipt)) continue;
                                state.PassiveDamageReactionReceipts.Add(receipt);
                            }
                            var exactRefund = command.Kind == PassiveCommandKind.ChangePowerGauge && command.ValueSource == PassiveValueSource.ActualGaugeLost;
                            var basis = command.ValueSource == PassiveValueSource.ActualGaugeLost
                                ? Math.Max(0, exactRefund ? -GaugeDeltaInBp(fact) : -fact.GaugeDelta) :
                                command.ValueSource == PassiveValueSource.RemovedStatusLayers ? fact.RemovedStatus?.RemovedLayers ?? 0 :
                                command.ValueSource == PassiveValueSource.EventDamage ? fact.DamageAmount :
                                command.ValueSource == PassiveValueSource.EventHealing ? fact.HealingAmount :
                                command.ValueSource == PassiveValueSource.LivingAlliesCount ? CountLivingAllies(state, owner) : 1;
                            var amount = rule.ExecutionVersion == 1 ? ResolveCommandAmount(command, context) :
                                (int)Math.Min(int.MaxValue, (long)basis * command.Amount);
                            if (command.Kind == PassiveCommandKind.IncrementCounter)
                            {
                                if (amount <= 0) continue;
                                var resolvedCap = command.ResolveCounterCap(owner?.Level ?? 1);
                                if (rule.ExecutionVersion == 1)
                                {
                                    ChangeResource(state, owner, command.CounterKey, amount, resolvedCap, fact.RootActionId);
                                    continue;
                                }
                                var counter = owner.PassiveCounters.Find(item => item.Key == command.CounterKey);
                                if (counter == null) { counter = new PassiveCounterState { Key = command.CounterKey }; owner.PassiveCounters.Add(counter); }
                                var previous = counter.Value;
                                counter.Value = (int)Math.Min(resolvedCap, (long)counter.Value + amount);
                                if (counter.Value != previous)
                                {
                                    Emit(state, BattleEventKind.PassiveTriggered, owner.Id, owner.Id, fact.RootActionId,
                                        counter.Value - previous, binding.SourceId + ":" + rule.Id);
                                    var emitted = state.Events[state.Events.Count - 1];
                                    emitted.PassiveCounterKey = command.CounterKey;
                                    emitted.PassiveCounterValueAfter = counter.Value;
                                }
                            }
                            else if (command.Kind == PassiveCommandKind.SetCounter)
                            {
                                var resolvedCap = command.ResolveCounterCap(owner?.Level ?? 1);
                                if (rule.ExecutionVersion == 1)
                                {
                                    ChangeResource(state, owner, command.CounterKey, amount - Counter(owner, command.CounterKey), resolvedCap, fact.RootActionId);
                                    continue;
                                }
                                var counter = owner.PassiveCounters.Find(item => item.Key == command.CounterKey);
                                if (counter == null) { counter = new PassiveCounterState { Key = command.CounterKey }; owner.PassiveCounters.Add(counter); }
                                var previous = counter.Value;
                                counter.Value = Math.Min(resolvedCap, amount);
                                if (counter.Value != previous)
                                {
                                    Emit(state, BattleEventKind.PassiveTriggered, owner.Id, owner.Id, fact.RootActionId,
                                        counter.Value - previous, binding.SourceId + ":" + rule.Id);
                                    var emitted = state.Events[state.Events.Count - 1];
                                    emitted.PassiveCounterKey = command.CounterKey;
                                    emitted.PassiveCounterValueAfter = counter.Value;
                                }
                            }
                            else if (command.Kind == PassiveCommandKind.ExecuteEffect)
                            {
                                if (command.Effect == null) continue;
                                executed = true;
                                BattleEngine.ExecutePassiveOperation(state, owner, context,
                                    rule.ExecutionVersion == 1 ? BindEffect(command, amount) : command.Effect,
                                    fact.RootActionId, binding.SourceId + ":" + rule.Id);
                            }
                            else if (command.Kind == PassiveCommandKind.SetAbilityVariant)
                            {
                                AbilityVariantSystem.SetUnlocked(state, owner, command.SkillId, command.VariantId, command.VariantUnlocked);
                                executed = true;
                            }
                            else if (command.Kind == PassiveCommandKind.ChangePowerGauge)
                            {
                                if (amount <= 0) continue;
                                var emitted = CommitGauge(state, owner, owner, exactRefund ? 0 : amount, fact.RootActionId,
                                    false, false, exactRefund ? amount : (int?)null);
                                if (emitted != null)
                                {
                                    Emit(state, BattleEventKind.PassiveTriggered, owner.Id, owner.Id, fact.RootActionId,
                                        emitted.GaugeDelta, binding.SourceId + ":" + rule.Id);
                                    emitted.ReactionOrigin = true;
                                    session.Queue.Enqueue(new PassiveDispatchEntry { Fact = emitted });
                                }
                            }
                        }
                        }
                        finally { session.ReactionDepth--; }
                        for (var eventIndex = eventStart; eventIndex < state.Events.Count; eventIndex++)
                        {
                            var emittedEvent = state.Events[eventIndex];
                            if (emittedEvent.SourceId != owner.Id || emittedEvent.EffectOrigin != EffectOrigin.Unspecified) continue;
                            emittedEvent.EffectOrigin = binding.StatusOwned ? EffectOrigin.SkillGrantedStatus : EffectOrigin.CharacterPassive;
                            emittedEvent.EffectId = rule.Id;
                            if (binding.Status != null)
                            {
                                if (emittedEvent.Kind == BattleEventKind.PassiveTriggered) emittedEvent.StatusInstanceId = binding.Status.InstanceId;
                                emittedEvent.GrantingAbilityId = binding.Status.Snapshot?.GrantingAbilityId;
                                emittedEvent.GrantingRank = binding.Status.Snapshot?.GrantingRank ?? 0;
                                emittedEvent.GrantingTier = binding.Status.Snapshot?.GrantingTier ?? 0;
                            }
                        }
                        Trace(state, fact, owner, rule, passed, executed || state.Events.Count != eventStart,
                            passed ? "Eligibility and nested conditions passed; selected commands dispatched." :
                                "Nested eligibility condition failed; else branch selected.", eventStart, context.ConditionTrace);
                }
                Refresh(state);
        }

        /// <summary>Interception is synchronous; facts emitted by its commands retain the root queue and budget.</summary>
        public static void EmitInterceptFact(BattleState state, PassiveFact fact)
        {
            if (state == null || fact == null) return;
            if (fact.Kind != PassiveEventKind.BeforeDefeat && fact.Kind != PassiveEventKind.BeforeDamageCommit)
                throw new ArgumentOutOfRangeException(nameof(fact), "Unsupported interception fact.");
            if (fact.Kind == PassiveEventKind.BeforeDamageCommit &&
                !HasEligibleRule(state, fact, null, checkActivation: true)) return;
            using (BeginRootResolution(state, fact.RootActionId))
            {
                var frozen = fact.Clone();
                frozen.ReactionOrigin |= state.PassiveSession.ReactionDepth > 0;
                if (!state.PassiveSession.IsDraining) { Dispatch(state, frozen); return; }
                ProcessFact(state, frozen);
            }
        }

        private static bool MatchesBeforeDamageEligibility(BattleState state, FighterState owner, ReactionBinding binding,
            FighterState actor, FighterState target, DamageFamily family, CardState card, bool cardOrigin,
            bool isUltimate, int skillSlot, bool isSingleTargetCard, bool isCounter)
        {
            var rule = binding.Rule;
            return rule != null && rule.Trigger == PassiveEventKind.BeforeDamage &&
                ReactionAvailable(state, owner, binding) &&
                (!rule.OwnTeamTurnOnly || state.ActingSide == owner.Side) &&
                (!rule.EnemyTeamTurnOnly || state.ActingSide != owner.Side) &&
                (!rule.CardOriginOnly || cardOrigin) && (!rule.SingleTargetCardOnly || isSingleTargetCard) &&
                (!rule.RequireCounter || isCounter) && (!rule.ExcludeCounter || !isCounter) && (!rule.ExcludeUltimate || !isUltimate) &&
                !rule.RequireCritical && !rule.RequireBlocked &&
                (!rule.FilterDamageFamily || rule.DamageFamily == family) &&
                (rule.RequiredDamageElement == ElementId.None || rule.RequiredDamageElement ==
                    (card != null && AbilityVariantSystem.TryResolve(actor, card, out var cardEff)
                        ? StatusSystem.ResolveDamageElement(actor, cardEff.DamageElement) : ElementId.None)) &&
                (!rule.FilterCategory || card != null &&
                    MatchesCategory(rule.Category, CardRules.GetEffectCategory(card), isUltimate) &&
                    card.Rank >= rule.MinimumRank) &&
                (rule.RequiredSkillSlot <= 0 || rule.RequiredSkillSlot == skillSlot) &&
                Related(owner, actor, rule.ActorRelation) && Related(owner, target, rule.TargetRelation);
        }

        private static bool MatchesFactEligibility(BattleState state, FighterState owner, ReactionBinding binding,
            PassiveFact fact, FighterState factActor, FighterState factTarget, PassiveDamageTiming? timingFilter)
        {
            var rule = binding.Rule;
            if (rule == null) return false;
            if (fact.Kind == PassiveEventKind.DamageResolved && !string.IsNullOrEmpty(fact.RootActionId) &&
                ImpactDamageTiming(rule) == PassiveDamageTiming.AfterAction && timingFilter != PassiveDamageTiming.AfterAction) return false;
            if (fact.ContactTimingDispatched && ImpactDamageTiming(rule) == PassiveDamageTiming.OnContact) return false;
            if (timingFilter.HasValue && ImpactDamageTiming(rule) != timingFilter.Value) return false;
            if (state.ActiveImpactContext != null && !timingFilter.HasValue && fact.Kind == PassiveEventKind.DamageResolved &&
                fact.CardOrigin && ImpactDamageTiming(rule) == PassiveDamageTiming.FinalHit) return false;
            var available = fact.Kind == PassiveEventKind.BeforeDefeat && owner.Id == fact.TargetId && owner.IsAlive
                ? binding.StatusOwned || GateAvailableAtPendingDefeat(state, owner, rule.Gate)
                : ReactionAvailable(state, owner, binding);
            if (!available) return false;
            if (fact.Kind == PassiveEventKind.DamageResolved &&
                ImpactDamageTiming(rule) == PassiveDamageTiming.FinalHit && fact.HitIndex < fact.HitCount) return false;
            if (rule.OwnTeamTurnOnly && fact.TurnSide != owner.Side ||
                rule.EnemyTeamTurnOnly && fact.TurnSide == owner.Side ||
                rule.CardOriginOnly && !fact.CardOrigin ||
                rule.SingleTargetCardOnly && !fact.IsSingleTargetCard || rule.RequireCounter && !fact.IsCounter ||
                rule.ExcludeCounter && fact.IsCounter ||
                rule.ExcludeUltimate && fact.IsUltimate || rule.RequireGaugeLoss && GaugeDeltaInBp(fact) >= 0 ||
                rule.RequireCritical && !fact.WasCritical || rule.RequireBlocked && !fact.WasBlocked ||
                rule.RequiredDamageElement != ElementId.None && rule.RequiredDamageElement != fact.DamageElement ||
                rule.RequiredDotType != DotType.None && rule.RequiredDotType != fact.DotType ||
                rule.RequiredReactionElement != ElementId.None && rule.RequiredReactionElement != fact.DamageElement &&
                    rule.RequiredReactionElement != fact.ReactionExistingElement ||
                rule.RequiredReaction != ElementalReactionId.None && rule.RequiredReaction != fact.ReactionId ||
                rule.RequiredSkillSlot > 0 && rule.RequiredSkillSlot != fact.SkillSlot ||
                !string.IsNullOrEmpty(rule.RequiredEntityDefinitionId) && rule.RequiredEntityDefinitionId != fact.EntityDefinitionId ||
                rule.FilterDamageFamily && rule.DamageFamily != fact.DamageFamily ||
                rule.FilterDamageOrigin && rule.DamageOrigin != fact.DamageOrigin ||
                rule.FilterCategory && (!MatchesCategory(rule.Category, fact.CardCategory, fact.IsUltimate) ||
                    fact.CardRank < rule.MinimumRank)) return false;
            return Related(owner, factActor, rule.ActorRelation) && Related(owner, factTarget, rule.TargetRelation);
        }

        private static bool HasEligibleRule(BattleState state, PassiveFact incoming, PassiveDamageTiming? timingFilter,
            bool checkActivation)
        {
            var probe = incoming.ReactionOrigin || state.PassiveSession?.ReactionDepth > 0;
            foreach (var scheduled in ScheduledBindings(state, incoming))
            {
                var rule = scheduled.Binding.Rule;
                if (rule == null || rule.Trigger != incoming.Kind) continue;
                var fact = BindReflectionActor(state, incoming, scheduled.Owner, rule.ActorRelation);
                if (fact == null) continue;
                if (probe && !fact.ReactionOrigin)
                {
                    fact = fact.Clone();
                    fact.ReactionOrigin = true;
                }
                if (!MatchesFactEligibility(state, scheduled.Owner, scheduled.Binding, fact,
                    Find(state, fact.ActorId), Find(state, fact.TargetId), timingFilter)) continue;
                if (checkActivation && !CanActivate(state, scheduled.Owner, scheduled.Binding, fact, out _)) continue;
                return true;
            }
            return false;
        }

        private static FighterState Find(BattleState state, string id) => string.IsNullOrEmpty(id) ? null :
            state.Player.FindFighter(id) ?? state.Opponent.FindFighter(id);

        private static void Trace(BattleState state, PassiveFact fact, FighterState owner,
            PassiveReactionDefinition rule, bool passed, bool fired, string reason, int firstEvent,
            List<PassiveConditionTrace> conditions = null)
        {
            if (!state.CapturePassiveTrace) return;
            state.PassiveTrace.Add(new PassiveRuleTrace { FactSequence = fact.Sequence, Trigger = fact.Kind.ToString(),
                OwnerId = owner.Id, RuleId = rule.Id, RootActionId = fact.RootActionId, ConditionsPassed = passed,
                Fired = fired, Reason = reason, FirstEventIndex = firstEvent, EventCount = state.Events.Count - firstEvent,
                ActorId = fact.ActorId, EventTargetId = fact.TargetId, OperationTargetId = fact.TargetId,
                Outcome = fired ? "Applied" : "Skipped", Branch = passed ? "Eligible" : "Ineligible",
                Conditions = conditions?.ConvertAll(c => c.Clone()) ?? new List<PassiveConditionTrace>() });
        }

        private static int GaugeDeltaInBp(PassiveFact fact) => fact.GaugeDeltaBp != 0 ? fact.GaugeDeltaBp : fact.GaugeDelta * 10000;

        private static bool MatchesCategory(CardCategory requested, CardCategory actual, bool isUltimate) =>
            requested == CardCategory.Ultimate ? isUltimate : requested == actual;

        private static bool ReactionAvailable(BattleState state, FighterState owner, ReactionBinding binding)
        {
            if (binding == null || binding.Rule == null || owner == null || !owner.IsAlive || owner.Health <= 0)
                return false;
            // The presence of the live status instance is the gate for a status-owned reaction.
            // Passive gates remain applicable to reactions authored on the character passive.
            if (binding.FieldOwned) return BattleFieldSystem.IsAvailable(state, binding.Field);
            return binding.StatusOwned || IsAvailable(state, owner, binding.Rule.Gate);
        }

        private static List<ReactionBinding> ReactionBindings(FighterState owner)
        {
            var result = new List<ReactionBinding>();
            var passive = owner?.Definition?.Passive;
            if (passive?.Reactions != null)
                foreach (var rule in passive.Reactions)
                    if (rule != null) result.Add(new ReactionBinding { Rule = rule,
                        SourceId = passive.Id ?? "passive", StatusOwned = false });

            if (owner?.Statuses?.Instances != null)
                foreach (var status in owner.Statuses.Instances)
                {
                    var reactions = status?.Recipe?.Reactions;
                    if (reactions == null) continue;
                    foreach (var rule in reactions)
                        if (rule != null) result.Add(new ReactionBinding { Rule = rule,
                            SourceId = StatusBindingSource(status, rule), StatusOwned = true, Status = status });
                }
            return result;
        }

        private static List<FighterState> Fighters(BattleState state)
        {
            var result = new List<FighterState>();
            result.AddRange(state.Player.Fighters); result.AddRange(state.Opponent.Fighters);
            result.Sort((a, b) => a.Side != b.Side ? a.Side.CompareTo(b.Side) : a.TeamIndex.CompareTo(b.TeamIndex));
            return result;
        }

        private static bool Same(List<PassiveStatContribution> left, List<PassiveStatContribution> right)
        {
            if (left == null || left.Count != right.Count) return false;
            for (var i = 0; i < left.Count; i++)
                if (left[i].OwnerId != right[i].OwnerId || left[i].RuleId != right[i].RuleId ||
                    left[i].Modifier.ResolvedStat != right[i].Modifier.ResolvedStat || left[i].Modifier.ResolvedOperation != right[i].Modifier.ResolvedOperation ||
                    left[i].Modifier.ResolvedDotType != right[i].Modifier.ResolvedDotType ||
                    left[i].Modifier.Amount != right[i].Modifier.Amount) return false;
            return true;
        }

        private static BattleEvent Emit(BattleState state, BattleEventKind kind, string source, string target,
            string root, int amount, string message)
        {
            var item = new BattleEvent { Id = state.Events.Count + 1, Kind = kind, SourceId = source, TargetId = target,
                RootActionId = root, Amount = amount, Message = message };
            state.Events.Add(item);
            return item;
        }
    }
}
