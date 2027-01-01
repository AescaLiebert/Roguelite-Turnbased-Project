using System;
using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    public static partial class BattleEngine
    {
        private sealed class ElementalActionContext
        {
            public bool DeferOutputs;
            public readonly List<ElementalContactCommit> FinalOutputs = new List<ElementalContactCommit>();
            public readonly Dictionary<string, int> AmplificationByTarget = new Dictionary<string, int>(StringComparer.Ordinal);
            public readonly Dictionary<string, int> ConsumedStackCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            public readonly HashSet<string> BonusTargets = new HashSet<string>(StringComparer.Ordinal);
            public int CadenceDamageBp;
            public int CadenceDotBp;
            public readonly HashSet<string> Applications = new HashSet<string>(StringComparer.Ordinal);
            public readonly HashSet<string> OverloadRecipients = new HashSet<string>(StringComparer.Ordinal);
            public readonly HashSet<string> ReactionReceipts = new HashSet<string>(StringComparer.Ordinal);
            public readonly HashSet<string> ReactionDamageRecipients = new HashSet<string>(StringComparer.Ordinal);
            public readonly List<ElementalContactCommit> DeferredFreezes = new List<ElementalContactCommit>();
            public readonly List<ElementalContactCommit> PendingShatters = new List<ElementalContactCommit>();
            public readonly List<ElementalContactCommit> Pending = new List<ElementalContactCommit>();
        }

        private sealed class ElementalContactCommit
        {
            public FighterState Target;
            public ElementId IncomingElement;
            public ElementalReactionDecision Decision;
            public int SourceAttack;
            public int HealthDamage;
            public int ShieldDamage;
            public long CombinedDotDamageDealtSnapshotBp;
            public bool DotDamageSnapshotCaptured;
            public int HitIndex;
            public int HitCount;
            public long ParentEventId;
            public long ReactionEventId;
        }

        private static void ApplyCadenceReactionBonuses(DamagePolicy policy, FighterState source,
            ElementalActionContext context, ElementalContactCommit contact = null)
        {
            if (context == null || policy == null) return;
            AddCadenceDamageBonus(policy, context.CadenceDamageBp);
            if (contact?.DotDamageSnapshotCaptured == true)
                ElementalReactionRules.ApplyReactionDotSnapshot(policy,
                    contact.CombinedDotDamageDealtSnapshotBp + context.CadenceDotBp);
            else ElementalReactionRules.ApplyOwnReactionBonus(policy, source, context.CadenceDotBp);
        }

        private static void InitializeElementalRules(BattleState state, ElementalRuleSet rules)
        {
            rules = rules.Clone();
            rules.UpgradeLegacyDefaults();
            var errors = ElementalContentValidator.Validate(rules);
            foreach (var team in new[] { state.Player, state.Opponent })
                foreach (var fighter in team.Fighters)
                    errors.AddRange(ElementalContentValidator.Validate(fighter.Definition, rules));
            if (errors.Count > 0) throw new ArgumentException(string.Join("; ", errors), nameof(rules));
            state.ElementalSchemaVersion = ElementalRuleSet.CurrentSchemaVersion;
            state.ElementalRules = rules.Clone();
            state.Player.ElementalReactionsEnabled = ElementalReactionRules.Qualifies(state.Player);
            state.Opponent.ElementalReactionsEnabled = ElementalReactionRules.Qualifies(state.Opponent);
        }

        private static void MigrateLegacyElementalReactionStatuses(BattleState state)
        {
            foreach (var team in new[] { state.Player, state.Opponent })
            foreach (var fighter in team.Fighters)
            {
                if (fighter?.Statuses?.Instances == null) continue;
                var legacy = fighter.Statuses.Instances.FindAll(status => status != null &&
                    (status.RecipeId == "status.reaction.superconduct" || status.RecipeId == "status.reaction.charged" ||
                     status.RecipeId == "status.reaction.burning"));
                if (legacy.Count == 0) continue;
                var oldMaximum = Math.Max(1, StatusSystem.GetEffectiveStats(fighter).MaxHealth);
                foreach (var status in legacy)
                {
                    var reaction = status.RecipeId == "status.reaction.superconduct" ? ElementalReactionId.Superconduct :
                        status.RecipeId == "status.reaction.charged" ? ElementalReactionId.ElectroCharged : ElementalReactionId.Burning;
                    var periodic = status.Recipe?.PeriodicDamage;
                    var instanceId = string.IsNullOrEmpty(status.InstanceId)
                        ? "legacy-reaction:" + fighter.Id + ":" + status.RecipeId + ":" + status.AppliedOrder
                        : status.InstanceId;
                    var reactionRule = (state.ElementalRules ?? ElementalRuleSet.CreateDefault()).GetReactionOrDefault(reaction);
                    fighter.ElementStatuses.AddLegacyReaction(new ElementalReactionStatusInstance {
                        InstanceId = instanceId, Reaction = reaction, SourceFighterId = status.SourceFighterId,
                        RemainingDuration = status.RemainingDuration,
                        SourceAttackSnapshot = status.Snapshot?.SourceAttack ?? 0,
                        FixedDamageSnapshot = reaction == ElementalReactionId.Burning
                            ? ElementalReactionRules.LevelDamage(FindFighter(state, status.SourceFighterId), state.ElementalRules)
                            : status.Snapshot?.FixedAmount ?? 0,
                        DamageCoefficientBp = reaction == ElementalReactionId.Superconduct ? 0 :
                            reaction == ElementalReactionId.Burning ? reactionRule.AttackCoefficientBp :
                            periodic?.CoefficientBp ?? reactionRule.AttackCoefficientBp,
                        DamageElement = periodic?.Element ?? reactionRule.OutputElement,
                        NonElementalDamageTakenBp = status.Recipe?.PhysicalDamageReceivedBp ?? reactionRule.NonElementalDamageTakenBp,
                        SkipNextDurationClock = status.SkipNextDurationClock
                    });
                    fighter.Statuses.Instances.Remove(status);
                }
                StatusSystem.RescaleCurrentHealthForMaxHealthChange(fighter, oldMaximum);
                AddEvent(state, BattleEventKind.StatusesChanged, fighter.Id, fighter.Id, null, 0,
                    "Legacy elemental reaction statuses migrated.");
                state.Events[state.Events.Count - 1].StatusesAfter = fighter.Statuses.Instances.ConvertAll(status => status.Clone());
                AddEvent(state, BattleEventKind.ElementStatusesChanged, fighter.Id, fighter.Id, null, 0,
                    "Elemental reaction statuses migrated.");
                var changed = state.Events[state.Events.Count - 1];
                changed.ElementStatusesAfter = fighter.ElementStatuses.Instances.ConvertAll(status => status.Clone());
                changed.ElementalReactionStatusesAfter = fighter.ElementStatuses.ReactionStatuses.ConvertAll(status => status.Clone());
            }
        }

        private static ElementalContactCommit PrepareElementalContact(BattleState state, FighterState source,
            FighterState target, EffectDefinition effect, ActionResolutionContext resolution,
            DamagePacket packet, StatBlock attacker, int hitIndex)
        {
            var element = StatusSystem.ResolveDamageElement(source,
                effect.DamageElement != ElementId.None ? effect.DamageElement : effect.ElementalApplication?.Element ?? ElementId.None);
            ElementalReactionRules.ApplyElementPolicy(packet.Policy, element, source, target, state.ElementalRules);
            if (state.ElementalSchemaVersion != ElementalRuleSet.CurrentSchemaVersion || state.ElementalRules == null ||
                resolution == null || effect.Family != DamageFamily.Normal) return null;
            if (resolution.Elemental.AmplificationByTarget.TryGetValue(target.Id, out var multiplier))
                packet.Policy.AmplificationBp = multiplier;
            if (element == ElementId.None || target.Health <= 0 ||
                resolution.Elemental.Applications.Contains(target.Id)) return null;
            var contact = new ElementalContactCommit { Target = target, IncomingElement = element,
                SourceAttack = attacker.Attack, HitIndex = hitIndex, HitCount = packet.HitCount };
            if (target.Side != source.Side && state.Team(source.Side).ElementalReactionsEnabled)
                contact.Decision = ElementalReactionRules.Evaluate(state.ElementalRules, target, element);
            var amplifyNullified = contact.Decision != null &&
                ElementalRuleSet.IsAmplifying(contact.Decision.Reaction.Id) &&
                CombatPolicySystem.IsAdditionalDamageImmune(target);
            packet.Policy.AmplificationBp = amplifyNullified ? 10000 : contact.Decision?.Reaction.AmplificationBp ?? 10000;
            if (contact.Decision != null && !amplifyNullified)
                ElementalReactionRules.ApplyAmplificationDotScaling(packet.Policy,
                    AmplificationDotDealtBp(state, source, target, contact.Decision), contact.Decision.Reaction.Id, source);
            return contact;
        }

        private static long AmplificationDotDealtBp(BattleState state, FighterState trigger,
            FighterState target, ElementalReactionDecision decision)
        {
            long total = Math.Max(0, StatusSystem.GetExplicitFamilyDamageDealtBp(trigger, DamageFamily.DamageOverTime));
            if (state == null || target?.ElementStatuses?.Instances == null || decision?.SourceInstanceIds == null) return total;
            foreach (var instance in target.ElementStatuses.Instances)
            {
                if (instance == null || !decision.SourceInstanceIds.Contains(instance.InstanceId)) continue;
                var snapshot = instance.DotDamageDealtSnapshotBp;
                if (snapshot < 0)
                    snapshot = StatusSystem.GetExplicitFamilyDamageDealtBp(FindFighter(state, instance.SourceFighterId),
                        DamageFamily.DamageOverTime);
                total += Math.Max(0, snapshot);
            }
            return total;
        }

        private static void CommitElementalHitBatch(BattleState state, FighterState source, CardState card,
            ActionResolutionContext resolution, DeterministicRandom rng, List<FighterState> pendingDefeats)
        {
            if (resolution.Elemental.Pending.Count == 0 && resolution.Elemental.PendingShatters.Count == 0) return;
            // All root recipients have resolved against pre-consumption views before any child damage.
            foreach (var contact in resolution.Elemental.Pending)
            {
                var target = contact.Target;
                if (contact.Decision?.Reaction.Id == ElementalReactionId.Swirl) continue;
                if (contact.Decision != null)
                {
                    CommitReactionFacts(state, source, card, contact, resolution.Elemental);
                }
                if ((contact.Decision == null || contact.Decision.Reaction.PreserveFuel) && target.Health > 0)
                    ApplyElementStatus(state, source, target, contact.IncomingElement, card.Id, contact.ParentEventId);

            }
            CharacterPassiveRuntime.Refresh(state);
            ResolvePendingShatters(state, source, card, resolution.Elemental, pendingDefeats);
            foreach (var contact in resolution.Elemental.Pending)
            {
                ResolveReactionOutput(state, source, card, contact, resolution.Elemental, pendingDefeats);
            }
            // Pending contacts are captured before any root consumption or child delivery.
            // Stable formation order is independent of target enumeration and never compresses empty slots.
            var swirls = resolution.Elemental.Pending.FindAll(c => c.Decision?.Reaction.Id == ElementalReactionId.Swirl);
            swirls.Sort((a, b) => a.Target.FormationSlot.CompareTo(b.Target.FormationSlot));
            foreach (var contact in swirls)
                ResolveSwirl(state, source, card, contact, resolution.Elemental, rng, pendingDefeats);
            ResolvePendingShatters(state, source, card, resolution.Elemental, pendingDefeats);
            resolution.Elemental.Pending.Clear();
            // Ordinary reaction outputs from this contact are complete. Dispatch their
            // passive events here instead of waiting for the card's AfterAction window.
            if (!resolution.DeferEntityFollowUps) FlushCompletedElementalPassives(state, card.Id);
            if (!resolution.Elemental.DeferOutputs) FlushEntityReactionFollowUps(state, rng, pendingDefeats);
        }

        // A successful attack breaks the shell once; the extra packet resolves after the root hit batch.
        private static void QueueShatter(BattleState state, FighterState target, BattleEvent hit, ElementalActionContext context)
        {
            if (state.ElementalRules == null || context == null) return;
            var reaction = state.ElementalRules.GetReactionOrDefault(ElementalReactionId.Shatter).Clone();
            context.PendingShatters.Add(new ElementalContactCommit { Target = target,
                ParentEventId = hit.Id, HitIndex = hit.HitIndex, HitCount = hit.HitCount,
                Decision = new ElementalReactionDecision { Reaction = reaction } });
        }

        private static void ResolvePendingShatters(BattleState state, FighterState source, CardState card,
            ElementalActionContext context, List<FighterState> pendingDefeats)
        {
            if (context.DeferOutputs) return;
            if (context.PendingShatters.Count == 0) return;
            var pending = new List<ElementalContactCommit>(context.PendingShatters);
            context.PendingShatters.Clear();
            foreach (var contact in pending)
            {
                CommitReactionFacts(state, source, card, contact, context);
                ResolveReactionOutput(state, source, card, contact, context, pendingDefeats);
            }
        }

        private static void CommitReactionFacts(BattleState state, FighterState source, CardState card,
            ElementalContactCommit contact, ElementalActionContext context)
        {
            var decision = contact.Decision;
            if (!contact.DotDamageSnapshotCaptured)
            {
                long auraDotBonus = 0;
                foreach (var aura in contact.Target.ElementStatuses.Instances)
                {
                    if (!decision.SourceInstanceIds.Contains(aura.InstanceId)) continue;
                    var snapshot = aura.DotDamageDealtSnapshotBp;
                    if (snapshot < 0)
                        snapshot = StatusSystem.GetExplicitFamilyDamageDealtBp(FindFighter(state, aura.SourceFighterId),
                            DamageFamily.DamageOverTime);
                    auraDotBonus += snapshot;
                }
                contact.CombinedDotDamageDealtSnapshotBp = auraDotBonus +
                    StatusSystem.GetExplicitFamilyDamageDealtBp(source, DamageFamily.DamageOverTime);
                contact.DotDamageSnapshotCaptured = true;
            }
            context.ReactionReceipts.Add(contact.Target.Id + ":" + decision.Reaction.Id);
            foreach (var id in decision.ConsumedInstanceIds) contact.Target.ElementStatuses.RemoveInstance(id);
            if (decision.ConsumedInstanceIds.Count > 0)
            {
                AddEvent(state, BattleEventKind.ElementStatusesChanged, source.Id, contact.Target.Id, card.Id, 0, "Elemental aura consumed.");
                var removal = state.Events[state.Events.Count - 1];
                SetElementalFacts(removal, contact, card.Id);
                removal.ElementStatusesAfter = contact.Target.ElementStatuses.Instances.ConvertAll(s => s.Clone());
                removal.ElementalReactionStatusesAfter = contact.Target.ElementStatuses.ReactionStatuses.ConvertAll(s => s.Clone());
                removal.ConsumedStatusInstanceIds.AddRange(decision.ConsumedInstanceIds);
            }
            if (decision.Reaction.AfterActionBarrier != null || context.DeferOutputs && IsFinalElementalOutput(decision.Reaction.Id)) return;
            EmitReactionTrigger(state, source, card, contact);
        }

        private static void EmitReactionTrigger(BattleState state, FighterState source, CardState card,
            ElementalContactCommit contact, IEnumerable<string> reactionTargetIds = null)
        {
            var decision = contact.Decision;
            var nullifiedByAdditionalImmunity = ElementalRuleSet.IsAdditionalDamageReaction(decision.Reaction.Id) &&
                CombatPolicySystem.IsAdditionalDamageImmune(contact.Target);
            var amplificationBp = nullifiedByAdditionalImmunity && ElementalRuleSet.IsAmplifying(decision.Reaction.Id)
                ? 10000 : decision.Reaction.AmplificationBp;
            AddEvent(state, BattleEventKind.ElementalReactionTriggered, source.Id, contact.Target.Id, card.Id,
                amplificationBp, decision.Reaction.Id.ToString());
            var reaction = state.Events[state.Events.Count - 1];
            SetElementalFacts(reaction, contact, card.Id);
            contact.ReactionEventId = reaction.Id;
            reaction.ElementalReactionStatusAlreadyActive = contact.Target.ElementStatuses.HasReaction(decision.Reaction.Id);
            reaction.DamageElement = decision.Reaction.Id == ElementalReactionId.Shatter ? ElementId.Cryo : decision.Reaction.ExistingElement;
            reaction.TriggerElement = decision.IncomingElement;
            reaction.ConsumedStatusInstanceIds.AddRange(decision.ConsumedInstanceIds);
            if (nullifiedByAdditionalImmunity)
            {
                reaction.ReactionOutputBlocked = true;
                AddEvent(state, BattleEventKind.StatusImmuned, source.Id, contact.Target.Id, card?.Id, 0,
                    "Additional damage immunity blocked elemental reaction: " + decision.Reaction.Id);
                return;
            }
            // Queue passive-owned follow-ups until the triggering reaction outputs have committed.
            // Follow-up reactions cannot enqueue another generation of follow-ups.
            if (!state.ResolvingEntityReaction)
                foreach (var targetId in reactionTargetIds ?? new[] { contact.Target.Id })
                    state.ElementalPassiveJobs.Add(new PassiveFact { Kind = PassiveEventKind.ElementalReactionTriggered,
                    ActorId = source.Id, TargetId = targetId, RootActionId = card.Id,
                    ParentEventId = reaction.Id,
                    TurnSide = state.ActingSide, DamageElement = decision.IncomingElement,
                    ReactionExistingElement = decision.Reaction.ExistingElement,
                    ReactionId = decision.Reaction.Id,
                    ReactionOrigin = state.PassiveSession?.ReactionDepth > 0 });
            if (decision.IncomingElement == ElementId.Electro || decision.Reaction.ExistingElement == ElementId.Electro)
                QueueEntityReactionFollowUps(state, source, contact.Target, card.Id, reaction.Id);
        }

        private static bool IsFinalElementalOutput(ElementalReactionId id) =>
            id == ElementalReactionId.Shatter || id == ElementalReactionId.Overload ||
            id == ElementalReactionId.Superconduct || id == ElementalReactionId.ElectroCharged || id == ElementalReactionId.Burning;

        private static void ResolveFinalElementalOutputs(BattleState state, FighterState source, CardState card,
            ElementalActionContext context, List<FighterState> pendingDefeats, int hitCount)
        {
            context.DeferOutputs = false;
            ResolvePendingShatters(state, source, card, context, pendingDefeats);
            context.FinalOutputs.Sort((a, b) => {
                var parent = a.ParentEventId.CompareTo(b.ParentEventId);
                if (parent != 0) return parent;
                var slot = a.Target.FormationSlot.CompareTo(b.Target.FormationSlot);
                return slot != 0 ? slot : a.Decision.Reaction.Id.CompareTo(b.Decision.Reaction.Id);
            });
            foreach (var contact in context.FinalOutputs)
            {
                contact.HitIndex = contact.HitCount = Math.Max(1, hitCount);
                if (contact.ReactionEventId == 0) EmitReactionTrigger(state, source, card, contact);
                ResolveReactionOutput(state, source, card, contact, context, pendingDefeats);
            }
            context.FinalOutputs.Clear();
            // Damage children can break existing shells, but cannot generate another attack or Spread.
            while (context.PendingShatters.Count > 0)
                ResolvePendingShatters(state, source, card, context, pendingDefeats);
        }

        private static void ResolveOverload(BattleState state, FighterState source, CardState card,
            ElementalContactCommit contact, ElementalActionContext context, List<FighterState> pendingDefeats)
        {
                foreach (var recipient in state.Team(contact.Target.Side).LivingActive())
                {
                    if (recipient.Health <= 0 || Math.Abs(recipient.FormationSlot - contact.Target.FormationSlot) > 1 ||
                        !context.OverloadRecipients.Add(recipient.Id)) continue;
                    var reaction = contact.Decision.Reaction;
                    var policy = StatusSystem.BuildDamagePolicy(source, recipient, DamageFamily.ElementalReaction);
                    ElementalReactionRules.ConfigureReactionDamagePolicy(policy, reaction.Id);
                    policy.ExplosionFactorBp = TeamExplosionFactor(state, source);
                    policy.CannotCrit = policy.CannotBlock = true;
                    policy.DamageCap = state.ElementalRules.ReactionDamageCap;
                    ElementalReactionRules.ApplyElementPolicy(policy, reaction.OutputElement, source, recipient, state.ElementalRules);
                    ApplyCadenceReactionBonuses(policy, source, context, contact);
                    var shieldEfficiency = reaction.ShieldEfficiencyBp > 0 ? reaction.ShieldEfficiencyBp : 10000;
                    policy.ShieldEfficiencyBp = (int)((long)policy.ShieldEfficiencyBp * shieldEfficiency / 10000);
                    var damage = DamageResolver.Resolve(new DamagePacket { BaseAmount = ElementalReactionRules.LevelDamage(source, state.ElementalRules),
                        CoefficientBp = ElementalReactionRules.ScaleReactionCoefficientBp(reaction.AttackCoefficientBp, source, reaction.Id), Policy = policy },
                        StatusSystem.GetEffectiveStats(source), StatusSystem.GetEffectiveStats(recipient), recipient.Health, recipient.Shield, -1, -1);
                    var policyReceipt = CombatPolicySystem.PrepareIncomingDamage(state, source, recipient, damage, policy, card.Id);
                    if (!recipient.CannotDie) recipient.Health = damage.RemainingHealth;
                    recipient.Shield = damage.RemainingShield;
                    var damageStatusesBefore = recipient.Statuses.Instances.ConvertAll(s => s.Clone());
                    ConsumeBarrierShield(recipient, damage.ShieldLost);
                    var freezeBroken = damage.CalculatedDamage > 0 && StatusSystem.BreakFreezeOnAttack(recipient);
                    AddEvent(state, BattleEventKind.DamageApplied, source.Id, recipient.Id, card.Id, damage.CalculatedDamage, "Overload");
                    var evt = state.Events[state.Events.Count - 1];
                    SetElementalFacts(evt, contact, card.Id);
                    evt.DamageOrigin = ElementalDamageOrigin.Reaction;
                    evt.DamageElement = ElementId.Pyro;
                    evt.HealthAfter = recipient.Health;
                    evt.ShieldAfter = recipient.Shield;
                    evt.HealthLost = recipient.CannotDie ? 0 : damage.HealthLost;
                    evt.ShieldLost = damage.ShieldLost;
                    evt.FormulaDamage = damage.FormulaDamage;
                    evt.ConstructAbsorbed = damage.ConstructAbsorbed;
                    evt.WasEndured = damage.WasEndured;
                    evt.WasDamageImmune |= damage.WasDamageImmune;
                    evt.StatusesAfter = recipient.Statuses.Instances.ConvertAll(s => s.Clone());
                    CharacterPassiveRuntime.RecordStatusRemovals(state, source, recipient, damageStatusesBefore,
                        StatusRemovalReason.Broken, card.Id);
                    CombatPolicySystem.NotifyDamageCommitted(state, source, recipient, damage, policyReceipt, card.Id);
                    if (freezeBroken) QueueShatter(state, recipient, evt, context);
                    if (recipient.Health <= 0 && !recipient.CannotDie && !pendingDefeats.Contains(recipient)) pendingDefeats.Add(recipient);
                    // Terminal origin: deliberately no normal keywords, lifesteal, reflect or passive damage callbacks.
                }
        }

        private static void ResolveSwirl(BattleState state, FighterState source, CardState card,
            ElementalContactCommit contact, ElementalActionContext context, DeterministicRandom rng,
            List<FighterState> pendingDefeats)
        {
            var decision = contact.Decision;
            if (!contact.Target.ElementStatuses.Instances.Exists(s => decision.SourceInstanceIds.Contains(s.InstanceId)) ||
                context.ReactionReceipts.Contains(contact.Target.Id + ":" + ElementalReactionId.Swirl)) return;
            CommitReactionFacts(state, source, card, contact, context);
            if (CombatPolicySystem.IsAdditionalDamageImmune(contact.Target)) return;
            var parentId = state.Events[state.Events.Count - 1].Id;
            foreach (var recipient in state.Team(contact.Target.Side).LivingActive())
            {
                if (recipient.Health <= 0 || recipient.Id == contact.Target.Id ||
                    Math.Abs(recipient.FormationSlot - contact.Target.FormationSlot) != 1) continue;
                var childDecision = ElementalReactionRules.Evaluate(state.ElementalRules, recipient, decision.Reaction.OutputElement);
                var alreadyReacted = childDecision != null && context.ReactionReceipts.Contains(recipient.Id + ":" + childDecision.Reaction.Id);
                if (alreadyReacted) childDecision = null;
                var policy = StatusSystem.BuildDamagePolicy(source, recipient, DamageFamily.ElementalReaction);
                ElementalReactionRules.ConfigureReactionDamagePolicy(policy, ElementalReactionId.Swirl);
                policy.CannotCrit = policy.CannotBlock = true;
                policy.DamageCap = state.ElementalRules.ReactionDamageCap;
                var amplifyNullified = childDecision != null &&
                    ElementalRuleSet.IsAmplifying(childDecision.Reaction.Id) &&
                    CombatPolicySystem.IsAdditionalDamageImmune(recipient);
                policy.AmplificationBp = amplifyNullified ? 10000 : childDecision?.Reaction.AmplificationBp ?? 10000;
                if (childDecision != null && !amplifyNullified)
                    ElementalReactionRules.ApplyAmplificationDotScaling(policy,
                        AmplificationDotDealtBp(state, source, recipient, childDecision), childDecision.Reaction.Id, source);
                policy.ExplosionFactorBp = TeamSwirlFactor(state, source);
                ElementalReactionRules.ApplyElementPolicy(policy, decision.Reaction.OutputElement, source, recipient, state.ElementalRules);
                ApplyCadenceReactionBonuses(policy, source, context, contact);
                var damage = DamageResolver.Resolve(new DamagePacket {
                    BaseAmount = ElementalReactionRules.LevelDamage(source, state.ElementalRules),
                    CoefficientBp = ElementalReactionRules.ScaleReactionCoefficientBp(decision.Reaction.AttackCoefficientBp, source, ElementalReactionId.Swirl, decision.Reaction.OutputElement),
                    Policy = policy },
                    StatusSystem.GetEffectiveStats(source), StatusSystem.GetEffectiveStats(recipient),
                    recipient.Health, recipient.Shield, -1, -1);
                var policyReceipt = CombatPolicySystem.PrepareIncomingDamage(state, source, recipient, damage, policy, card.Id);
                if (!recipient.CannotDie) recipient.Health = damage.RemainingHealth;
                recipient.Shield = damage.RemainingShield;
                var damageStatusesBefore = recipient.Statuses.Instances.ConvertAll(s => s.Clone());
                ConsumeBarrierShield(recipient, damage.ShieldLost);
                var freezeBroken = damage.CalculatedDamage > 0 && StatusSystem.BreakFreezeOnAttack(recipient);
                var child = new ElementalContactCommit { Target = recipient, Decision = childDecision,
                    SourceAttack = contact.SourceAttack, HealthDamage = recipient.CannotDie ? 0 : damage.HealthLost,
                    HitIndex = contact.HitIndex, HitCount = contact.HitCount, ParentEventId = parentId };
                AddEvent(state, BattleEventKind.DamageApplied, source.Id, recipient.Id, card.Id, damage.CalculatedDamage, "Swirl");
                var evt = state.Events[state.Events.Count - 1];
                SetElementalFacts(evt, child, card.Id);
                evt.DamageOrigin = ElementalDamageOrigin.Reaction;
                evt.DamageElement = decision.Reaction.OutputElement;
                evt.ElementalReaction = childDecision?.Reaction.Id ?? ElementalReactionId.Swirl;
                evt.HealthAfter = recipient.Health;
                evt.ShieldAfter = recipient.Shield;
                evt.HealthLost = child.HealthDamage;
                evt.ShieldLost = damage.ShieldLost;
                evt.FormulaDamage = damage.FormulaDamage;
                evt.ConstructAbsorbed = damage.ConstructAbsorbed;
                evt.WasEndured = damage.WasEndured;
                evt.WasDamageImmune |= damage.WasDamageImmune;
                evt.StatusesAfter = recipient.Statuses.Instances.ConvertAll(s => s.Clone());
                CharacterPassiveRuntime.RecordStatusRemovals(state, source, recipient, damageStatusesBefore,
                    StatusRemovalReason.Broken, card.Id);
                CombatPolicySystem.NotifyDamageCommitted(state, source, recipient, damage, policyReceipt, card.Id);
                if (damage.WasDamageImmune) continue;
                if (freezeBroken) QueueShatter(state, recipient, evt, context);
                child.ParentEventId = evt.Id;
                if (childDecision?.Reaction.PreserveFuel == true)
                    ApplyElementStatus(state, source, recipient, decision.Reaction.OutputElement, card.Id, evt.Id);
                if (childDecision != null)
                {
                    CommitReactionFacts(state, source, card, child, context);
                    ResolveReactionOutput(state, source, card, child, context, pendingDefeats);
                }
                else if (!alreadyReacted && recipient.Health > 0)
                {
                    ApplyElementStatus(state, source, recipient, decision.Reaction.OutputElement, card.Id, evt.Id);

                }
                CharacterPassiveRuntime.Refresh(state);
                if (recipient.Health <= 0 && !recipient.CannotDie && !pendingDefeats.Contains(recipient)) pendingDefeats.Add(recipient);
            }
        }

        private static bool ApplyElementStatus(BattleState state, FighterState source, FighterState target,
            ElementId element, string actionId, long parentId = 0, bool bypassTeamRequirement = false)
        {
            if ((!bypassTeamRequirement && !state.Team(source.Side).ElementalReactionsEnabled) || target.Health <= 0 ||
                !ElementStatusContainer.CanApply(element)) return false;
            if (StatusSystem.IsDebuffImmune(target))
            {
                if (!state.Events.Exists(e => e.Kind == BattleEventKind.StatusImmuned &&
                    (e.CardId == actionId || e.RootActionId == actionId) && e.TargetId == target.Id))
                {
                    AddEvent(state, BattleEventKind.StatusImmuned, source?.Id, target.Id, actionId, 0,
                        "Immune to elemental aura: " + element);
                    var blocked = state.Events[state.Events.Count - 1];
                    blocked.DamageElement = element;
                    blocked.RootActionId = actionId;
                    blocked.ParentEventId = parentId;
                }
                return false;
            }
            if (!target.ElementStatuses.Apply(element, source.Id, "element:" + (state.Events.Count + 1),
                StatusSystem.GetExplicitFamilyDamageDealtBp(source, DamageFamily.DamageOverTime))) return false;
            AddEvent(state, BattleEventKind.ElementStatusApplied, source.Id, target.Id, actionId, 1, element.ToString());
            var evt = state.Events[state.Events.Count - 1];
            evt.DamageElement = element;
            evt.RootActionId = actionId;
            evt.ParentEventId = parentId;
            evt.ElementStatusesAfter = target.ElementStatuses.Instances.ConvertAll(s => s.Clone());
            evt.ElementalReactionStatusesAfter = target.ElementStatuses.ReactionStatuses.ConvertAll(s => s.Clone());
            return true;
        }

        private static void AdvanceElementStatuses(BattleState state, FighterState target)
        {
            if (!target.ElementStatuses.AdvanceTargetTurnEnd()) return;
            AddEvent(state, BattleEventKind.ElementStatusesChanged, target.Id, target.Id, null, 0, "Elemental aura duration.");
            var evt = state.Events[state.Events.Count - 1];
            evt.ElementStatusesAfter = target.ElementStatuses.Instances.ConvertAll(s => s.Clone());
            evt.ElementalReactionStatusesAfter = target.ElementStatuses.ReactionStatuses.ConvertAll(s => s.Clone());
        }

        private static void SetElementalFacts(BattleEvent evt, ElementalContactCommit contact, string rootActionId)
        {
            evt.RootActionId = rootActionId;
            evt.ParentEventId = contact.ParentEventId;
            evt.HitIndex = contact.HitIndex;
            evt.HitCount = contact.HitCount;
            evt.ElementalReaction = contact.Decision?.Reaction.Id ?? ElementalReactionId.None;
        }
    }
}
