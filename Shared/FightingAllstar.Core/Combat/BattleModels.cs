using System;
using System.Collections.Generic;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;

namespace FightingAllstar.Core.Combat
{
    public enum BattlePhase { Setup, TurnStart, Planning, Resolving, TurnEnd, Complete }
    public enum TeamSide { Player, Opponent }
    public enum CardKind { Skill, Ultimate }
    public enum BattleEventKind { BattleStarted, TurnStarted, CardDrawn, CardsMerged, CardMoved, CardPlayed, DamageApplied, HealApplied, StatusApplied, StatusRemoved, FighterDefeated, ReserveEntered, TurnEnded, BattleCompleted, ActionFizzled,
        PassiveStatsChanged, PassiveTriggered, PowerGaugeChanged, CardRemoved, CardRankChanged, CounterStarted, CounterEnded, AttackEvaded, StatusesChanged, ActionTiming, ActionCompleted, StatusResolutionStarted, StatusResolutionEnded, StatusImmuned, RecoveryBlocked, HitStarted, StatusWeaker, TurnPlanCommitted, ElementalReactionTriggered, ElementStatusApplied, ElementStatusesChanged, AbilityVariantChanged,
        EntityCreated, EntityActionStarted, EntityActionEnded, EntityAbsorbedDamage, EntityRemoved,
        FieldCreated, FieldRemoved, LateGameWarning, FighterRevived }

    /// <summary>Armed or triggered revive aura state carried on a fighter outside StatusContainer.</summary>
    [Serializable]
    public sealed class PendingReviveState
    {
        public string SourceId;
        public string VfxKey;
        public int ReviveHealthBp = 4000;
        public bool ResetToInitialFieldEntry = true;
        public bool Triggered;
        public int OriginalFormationSlot;
        public PendingReviveState Clone() => (PendingReviveState)MemberwiseClone();
    }

    [Serializable]
    public sealed class ReviveUsageRecord
    {
        public string ReviveId;
        public int Count;
        public ReviveUsageRecord Clone() => (ReviveUsageRecord)MemberwiseClone();
    }

    [Serializable]
    public sealed class FighterState
    {
        public string Id;
        public TeamSide Side;
        public CharacterDefinition Definition;
        public int TeamIndex;
        public int FormationSlot;
        public bool IsReserve;
        public bool IsAlive = true;
        public int Health;
        public int Shield;
        public int PowerGauge;
        public int PowerGaugeRemainderBp;
        public bool PowerGaugeDisabled;
        public bool CannotDie;
        public bool StatReductionImmune;
        public int FieldPowerGaugeGainBp;
        public int ConstellationTier;
        public int Level = 1;
        public ElementStatusContainer ElementStatuses = new ElementStatusContainer();
        public int OwnerTurnsCompleted;
        // Internal Freeze lockout; never contributes a status, icon, stack, or dispellable buff.
        public int FreezeRecoveryUntilOwnerTurn;
        public StatusContainer Statuses = new StatusContainer();
        public List<PassiveCounterState> PassiveCounters = new List<PassiveCounterState>();
        public List<TurnAttackContact> TurnAttackContacts = new List<TurnAttackContact>();
        public List<AbilityVariantState> AbilityVariants = new List<AbilityVariantState>();
        public List<PassiveStatContribution> PassiveContributions = new List<PassiveStatContribution>();
        public List<string> PassiveImmuneStatusTags = new List<string>();
        public PendingReviveState PendingRevive;
        public List<ReviveUsageRecord> ReviveUsages = new List<ReviveUsageRecord>();

        [Newtonsoft.Json.JsonIgnore]
        public bool HasTriggeredRevive => !IsAlive && PendingRevive != null && PendingRevive.Triggered;

        public int GetReviveUsageCount(string reviveId)
        {
            if (string.IsNullOrWhiteSpace(reviveId) || ReviveUsages == null) return 0;
            var entry = ReviveUsages.Find(r => r != null && string.Equals(r.ReviveId, reviveId, StringComparison.Ordinal));
            return entry?.Count ?? 0;
        }

        public void IncrementReviveUsage(string reviveId)
        {
            if (string.IsNullOrWhiteSpace(reviveId)) return;
            if (ReviveUsages == null) ReviveUsages = new List<ReviveUsageRecord>();
            var entry = ReviveUsages.Find(r => r != null && string.Equals(r.ReviveId, reviveId, StringComparison.Ordinal));
            if (entry == null) ReviveUsages.Add(new ReviveUsageRecord { ReviveId = reviveId, Count = 1 });
            else entry.Count++;
        }

        public FighterState Clone() => Clone(shareDefinition: false);

        internal FighterState Clone(bool shareDefinition)
        {
            var copy = new FighterState { Id = Id, Side = Side, Definition = shareDefinition ? Definition : Definition?.Clone(), TeamIndex = TeamIndex,
            FormationSlot = FormationSlot, IsReserve = IsReserve, IsAlive = IsAlive, Health = Health, Shield = Shield,
            PowerGauge = PowerGauge, PowerGaugeRemainderBp = PowerGaugeRemainderBp,
            PowerGaugeDisabled = PowerGaugeDisabled, CannotDie = CannotDie,
            StatReductionImmune = StatReductionImmune, FieldPowerGaugeGainBp = FieldPowerGaugeGainBp,
            ConstellationTier = ConstellationTier, Level = Level, ElementStatuses = ElementStatuses?.Clone() ?? new ElementStatusContainer(), OwnerTurnsCompleted = OwnerTurnsCompleted,
            FreezeRecoveryUntilOwnerTurn = FreezeRecoveryUntilOwnerTurn,
            Statuses = Statuses?.Clone() ?? new StatusContainer(),
            PendingRevive = PendingRevive?.Clone() };
            foreach (var counter in PassiveCounters) copy.PassiveCounters.Add(counter.Clone());
            if (TurnAttackContacts != null) foreach (var contact in TurnAttackContacts) copy.TurnAttackContacts.Add(contact.Clone());
            foreach (var variant in AbilityVariants) copy.AbilityVariants.Add(variant.Clone());
            foreach (var contribution in PassiveContributions) copy.PassiveContributions.Add(contribution.Clone());
            if (PassiveImmuneStatusTags != null) copy.PassiveImmuneStatusTags.AddRange(PassiveImmuneStatusTags);
            if (ReviveUsages != null) foreach (var usage in ReviveUsages) if (usage != null) copy.ReviveUsages.Add(usage.Clone());
            return copy;
        }
        public StatBlock Stats => Definition.BaseStats;

        public bool HasTrait(string traitId)
        {
            if (Definition == null || string.IsNullOrWhiteSpace(traitId)) return false;
            var id = traitId.Trim();
            if (!id.StartsWith("trait.", StringComparison.OrdinalIgnoreCase)) id = "trait." + id;
            if (Definition.TraitIds?.Exists(trait => string.Equals(trait, id, StringComparison.OrdinalIgnoreCase)) == true)
                return true;
            if (Definition.Passive?.BattleTraitGrants == null) return false;
            foreach (var grant in Definition.Passive.BattleTraitGrants)
            {
                if (string.IsNullOrWhiteSpace(grant)) continue;
                var rule = grant.Trim();
                if (string.Equals(rule, id, StringComparison.OrdinalIgnoreCase)) return true;
                if (rule.EndsWith(".*", StringComparison.Ordinal) && id.Length >= rule.Length &&
                    string.Compare(id, 0, rule, 0, rule.Length - 1, StringComparison.OrdinalIgnoreCase) == 0)
                    return true;
            }
            return false;
        }
    }

    [Serializable]
    public sealed class CardState
    {
        public string VariantId;
        public string Id;
        public string OwnerFighterId;
        public string SkillId;
        public int Rank;
        public CardKind Kind;
        public CardCategory Category;
        public CardCategory EffectCategory;
        public EffectTargetScope TargetScope = EffectTargetScope.SelectedEnemy;
        public int UltimateTier;

        public CardState Clone() => (CardState)MemberwiseClone();
    }

    [Serializable]
    public sealed class BattleTeamState
    {
        public bool ElementalReactionsEnabled;
        public TeamSide Side;
        public long NextCardSequence;
        public int HandCapacity;
        public bool TrainingDeck;
        public bool DeployReserveAfterDefeat;
        public List<FighterState> Fighters = new List<FighterState>();
        public List<CardState> Hand = new List<CardState>();
        public BattleFieldInstance ActiveField;

        public BattleTeamState Clone() => Clone(shareDefinitions: false);

        internal BattleTeamState Clone(bool shareDefinitions)
        {
            var copy = new BattleTeamState { Side = Side, NextCardSequence = NextCardSequence, HandCapacity = HandCapacity, TrainingDeck = TrainingDeck,
                ElementalReactionsEnabled = ElementalReactionsEnabled, DeployReserveAfterDefeat = DeployReserveAfterDefeat,
                ActiveField = ActiveField?.Clone() };
            foreach (var f in Fighters) copy.Fighters.Add(f.Clone(shareDefinitions));
            foreach (var c in Hand) copy.Hand.Add(c.Clone());
            return copy;
        }
        public List<FighterState> LivingActive()
        {
            var result = new List<FighterState>();
            foreach (var f in Fighters) if (f.IsAlive && !f.IsReserve) result.Add(f);
            result.Sort((a, b) => a.FormationSlot != b.FormationSlot
                ? a.FormationSlot.CompareTo(b.FormationSlot) : a.TeamIndex.CompareTo(b.TeamIndex));
            return result;
        }
        public FighterState FindFighter(string id) => Fighters.Find(x => x.Id == id);
    }

    [Serializable]
    public sealed partial class BattleState
    {
        // Zero/null loads legacy snapshots with elemental behavior disabled, rather than inferring new rules.
        public int ElementalSchemaVersion;
        public ElementalRuleSet ElementalRules;
        public string MatchId;
        public long Revision;
        public int TurnNumber;
        public int CompletedTurnCount;
        public TeamSide ActingSide;
        public BattlePhase Phase;
        public int ActionBudget;
        public TurnExecutionState Execution;
        public TeamSide? Winner;
        public bool IsDraw;
        public bool IsTraining;
        public BattleModeMask Mode = BattleModeMask.PvE;
        public long PassiveEventSequence;
        [NonSerialized, Newtonsoft.Json.JsonIgnore]
        internal string ForecastStatusPrefix;
        [NonSerialized, Newtonsoft.Json.JsonIgnore]
        internal bool DeferRedirectDamage;
        [NonSerialized, Newtonsoft.Json.JsonIgnore]
        internal List<PendingRedirectDamage> PendingRedirectDamages = new List<PendingRedirectDamage>();
        [NonSerialized, Newtonsoft.Json.JsonIgnore]
        internal string ActiveActionBreakScopeId;
        [NonSerialized, Newtonsoft.Json.JsonIgnore]
        internal List<PendingDamageBreak> PendingDamageBreaks = new List<PendingDamageBreak>();
        public bool CapturePassiveTrace;
        public List<PassiveRuleTrace> PassiveTrace = new List<PassiveRuleTrace>();
        public BattleTeamState Player = new BattleTeamState { Side = TeamSide.Player };
        public BattleTeamState Opponent = new BattleTeamState { Side = TeamSide.Opponent };
        public ulong RngState;
        public ulong RngDrawCount;
        public ulong CardRngState;
        public ulong CardRngDrawCount;
        public List<BattleEvent> Events = new List<BattleEvent>();
        public List<BattleEntityInstance> Entities = new List<BattleEntityInstance>();
        public long EntitySequence;
        public long EntityTurnOccurrence;
        public long FieldSequence;
        public List<RunBoonDefinition> RunBoons = new List<RunBoonDefinition>();
        public List<string> ActivePassiveAuras = new List<string>();
        public List<PendingPassiveEffect> PendingPassiveEffects = new List<PendingPassiveEffect>();
        public List<PassiveFact> PendingPassiveDamageFacts = new List<PassiveFact>();
        public List<PassiveFact> PendingAfterActionDamageFacts = new List<PassiveFact>();
        public List<PendingReactionBarrier> PendingReactionBarriers = new List<PendingReactionBarrier>();
        public List<string> ReactionBarrierReceipts = new List<string>();
        public List<string> PassiveDamageReactionReceipts = new List<string>();

        public BattleState Clone() => Clone(shareDefinitions: false);

        // Simulations own a detached observation and reuse its authored definitions.
        internal BattleState Clone(bool shareDefinitions)
        {
            var copy = new BattleState { ElementalSchemaVersion = ElementalSchemaVersion, ElementalRules = ElementalRules?.Clone(),
                MatchId = MatchId, Revision = Revision, TurnNumber = TurnNumber, CompletedTurnCount = CompletedTurnCount,
                ActingSide = ActingSide, Phase = Phase, ActionBudget = ActionBudget, Execution = Execution?.Clone(), Winner = Winner, IsDraw = IsDraw,
                Mode = Mode, IsTraining = IsTraining, PassiveEventSequence = PassiveEventSequence, CapturePassiveTrace = CapturePassiveTrace,
                ForecastStatusPrefix = ForecastStatusPrefix,
                DeferRedirectDamage = DeferRedirectDamage,
                Player = Player.Clone(shareDefinitions), Opponent = Opponent.Clone(shareDefinitions), RngState = RngState, RngDrawCount = RngDrawCount,
                CardRngState = CardRngState, CardRngDrawCount = CardRngDrawCount,
                EntitySequence = EntitySequence, EntityTurnOccurrence = EntityTurnOccurrence, FieldSequence = FieldSequence };
            if (Entities != null) foreach (var entity in Entities) if (entity != null) copy.Entities.Add(entity.Clone());
            foreach (var e in Events) copy.Events.Add(e.Clone());
            foreach (var boon in RunBoons) copy.RunBoons.Add(boon.Clone());
            foreach (var aura in ActivePassiveAuras) copy.ActivePassiveAuras.Add(aura);
            foreach (var pending in PendingPassiveEffects)
                copy.PendingPassiveEffects.Add(pending?.Clone());
            foreach (var fact in PendingPassiveDamageFacts) copy.PendingPassiveDamageFacts.Add(fact.Clone());
            foreach (var fact in PendingAfterActionDamageFacts) copy.PendingAfterActionDamageFacts.Add(fact.Clone());
            foreach (var barrier in PendingReactionBarriers) copy.PendingReactionBarriers.Add(barrier.Clone());
            copy.ReactionBarrierReceipts.AddRange(ReactionBarrierReceipts);
            copy.PassiveDamageReactionReceipts.AddRange(PassiveDamageReactionReceipts);
            if (PendingRedirectDamages != null) foreach (var redirect in PendingRedirectDamages)
                if (redirect != null) copy.PendingRedirectDamages.Add(redirect.Clone());
            if (PassiveTrace != null) foreach (var trace in PassiveTrace) copy.PassiveTrace.Add(trace.Clone());
            copy.PassiveActivations = PassiveActivations?.ConvertAll(r => r.Clone()) ?? new List<PassiveActivationReceipt>();
            return copy;
        }
        public BattleTeamState Team(TeamSide side) => side == TeamSide.Player ? Player : Opponent;
        public BattleTeamState OtherTeam(TeamSide side) => side == TeamSide.Player ? Opponent : Player;
    }

    internal sealed class PendingRedirectDamage
    {
        public string SourceId;
        public string ProtectorId;
        public string RootActionId;
        public int Amount;
        public PendingRedirectDamage Clone() => (PendingRedirectDamage)MemberwiseClone();
    }

    [Serializable]
    public sealed class PendingPassiveEffect
    {
        public EffectProvenance Provenance;
        public string EffectOwnerId;
        public string ActorId;
        public string SelectedTargetId;
        public string EventFactTargetId;
        public string RootActionId;
        public string ReactionId;
        public CardCategory CardCategory;
        public int CardRank;
        public bool IsUltimate;
        public DamageFamily DamageFamily;
        public bool WasCritical;
        public bool WasBlocked;
        public CardEffectOperationDefinition Operation;
        public StatBlock SourceStatsOverride;

        public PendingPassiveEffect Clone() => new PendingPassiveEffect {
            Provenance = Provenance?.Clone(),
            EffectOwnerId = EffectOwnerId, ActorId = ActorId, SelectedTargetId = SelectedTargetId,
            EventFactTargetId = EventFactTargetId,
            RootActionId = RootActionId, ReactionId = ReactionId,
            CardCategory = CardCategory, CardRank = CardRank,
            IsUltimate = IsUltimate, DamageFamily = DamageFamily, WasCritical = WasCritical,
            WasBlocked = WasBlocked, Operation = Operation?.Clone(),
            SourceStatsOverride = SourceStatsOverride?.Clone() };
    }

    [Serializable]
    public sealed class EffectProvenance
    {
        public EffectOrigin Origin;
        public string AbilityId;
        public int Rank;
        public int Tier;
        public string EffectId;
        public string StatusInstanceId;
        public EffectProvenance Clone() => (EffectProvenance)MemberwiseClone();
    }

    public enum EffectOrigin { Unspecified, Skill, SkillGrantedStatus, CharacterPassive }

    [Serializable]
    public sealed class ReflectionDamageContribution
    {
        public string SourceId;
        public int Amount;
        public int FormulaDamage;
        public int HealthLost;
        public int ShieldLost;
        public int ConstructAbsorbed;

        public ReflectionDamageContribution Clone() => (ReflectionDamageContribution)MemberwiseClone();
    }

    [Serializable]
    public sealed class BattleEvent
    {
        public bool ResolvedInDraft;
        // Set on adjacency merges caused by consuming the played card.
        public string HandRealignActionId;
        public bool WasDamageImmune;
        // Stable contact identity; final-impact packets share the last HitStarted event ID.
        public long ImpactBatchId;
        public string ImpactOriginId;
        public long SpreadBasisAmount;
        public DamageFamily DamageFamily;
        public EffectOrigin EffectOrigin;
        public string EffectId;
        public string GrantingAbilityId;
        public int GrantingRank;
        public int GrantingTier;
        public BattleEntityInstance Entity;
        public string EntityId;
        public string EntityOwnerFighterId;
        public string EntityDefinitionId;
        public BattleEntityRemovalCause EntityRemovalCause;
        public long EntityOccurrence;
        public int EntityCapacityAfter;
        public int EntityMaximumCapacity;
        public int EntityAbsorbedAmount;
        public int EntityRemainingDuration;
        public ElementId DamageElement;
        public DotType DotType;
        public ElementId TriggerElement;
        public bool ReactionOutputBlocked;
        public bool ElementalReactionStatusApplied;
        public bool ElementalReactionStatusAlreadyActive;
        public ElementalReactionId ElementalReaction;
        public ElementalDamageOrigin DamageOrigin;
        public bool IsFollowUpDamage;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public List<ReflectionDamageContribution> ReflectionContributions;
        public long ParentEventId;
        public List<string> ConsumedStatusInstanceIds = new List<string>();
        public int HitIndex;
        public int HitCount;
        public AttackRange AttackRange;
        public bool HasHitReaction;
        public HitReaction Reaction;
        public bool WasReactionResisted;
        public bool WasStanceCancelled;
        public bool CounterIsTeamWide;
        public CounterAnimationDefinition CounterAnimation;
        public long Id;
        public CardEffectTiming Timing;
        public BattleEventKind Kind;
        public string SourceId;
        public string TargetId;
        public string CardId;
        public string RootActionId;
        public string FieldId;
        public string FieldDefinitionId;
        public string FieldOwnerFighterId;
        public BattleFieldRemovalCause FieldRemovalCause;
        public List<StatusInstance> StatusesAfter;
        public List<ElementStatusInstance> ElementStatusesAfter;
        public List<ElementalReactionStatusInstance> ElementalReactionStatusesAfter;
        public string StatusInstanceId;
        public string StatusRecipeId;
        public StatusApplyOutcome StatusOutcome;
        public int Amount;
        public int FormulaDamage;
        public int ConstructAbsorbed;
        public int HealthAfter;
        public int ShieldAfter;
        public bool ShieldChanged;
        public string Message;
        // Immutable-at-emission presentation facts; never infer these from the final hand.
        public CardState Card;
        public TurnExecutionState Plan;
        public List<string> TargetIds = new List<string>();
        public string ConsumedCardId;
        public int DestinationIndex = -1;
        public int PowerGaugeAfter = -1;
        public int PowerGaugeRemainderAfter = -1;
        public int GaugeDeltaBp;
        public bool WasCritical;
        public bool WasBlocked;
        public bool WasEndured;
        public AttributeAffinity Affinity;
        public int ShieldLost;
        public int HealthLost;
        public int HealthRestored;
        public int EffectiveMaxHealth;
        public string PassiveCounterKey;
        public int PassiveCounterValueAfter;
        public List<PassiveStatContribution> PassiveContributions = new List<PassiveStatContribution>();
        public BattleEvent Clone()
        {
            var copy = (BattleEvent)MemberwiseClone();
            copy.CounterAnimation = CounterAnimation?.Clone();
            copy.Entity = Entity?.Clone();
            copy.ReflectionContributions = ReflectionContributions?.ConvertAll(contribution => contribution.Clone());
            copy.ConsumedStatusInstanceIds = ConsumedStatusInstanceIds == null ? new List<string>() : new List<string>(ConsumedStatusInstanceIds);
            copy.StatusesAfter = StatusesAfter?.ConvertAll(status => status.Clone());
            copy.ElementStatusesAfter = ElementStatusesAfter?.ConvertAll(status => status.Clone());
            copy.ElementalReactionStatusesAfter = ElementalReactionStatusesAfter?.ConvertAll(status => status.Clone());
            copy.Card = Card?.Clone();
            copy.Plan = Plan?.Clone();
            copy.TargetIds = TargetIds == null ? new List<string>() : new List<string>(TargetIds);
            copy.PassiveContributions = new List<PassiveStatContribution>();
            foreach (var contribution in PassiveContributions) copy.PassiveContributions.Add(contribution.Clone());
            return copy;
        }
    }

    [Serializable]
    public sealed class PlannedAction
    {
        public bool IsMove;
        public string CardId;
        public string TargetFighterId;
        public int DestinationIndex = -1;
        public PlannedAction Clone() => (PlannedAction)MemberwiseClone();
    }

    [Serializable]
    public sealed class TurnPlan
    {
        public string RequestId;
        public long ExpectedRevision;
        public List<PlannedAction> Actions = new List<PlannedAction>();
    }
}
