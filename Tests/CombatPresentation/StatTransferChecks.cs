using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;

internal static partial class BattlePlaybackChecks
{
    private static void StatTransferChecks()
    {
        var transfer = new StatTransferRecipeDefinition
        {
            CoefficientBp = 5000,
            Stats = new List<StatId> { StatId.Attack, StatId.Defense, StatId.Pierce },
            SourceStatus = new StatusRecipeDefinition
            {
                Id = "status.buff.custom-loot", Polarity = StatusPolarity.Buff, Behavior = StatusBehavior.Stat,
                Stacking = StatusStackingPolicy.RefreshDuration, DurationClock = StatusDurationClock.TargetTurnStart,
                DefaultDuration = 2
            },
            TargetStatus = new StatusRecipeDefinition
            {
                Id = "status.debuff.custom-loss", Polarity = StatusPolarity.Debuff, Behavior = StatusBehavior.Stat,
                Stacking = StatusStackingPolicy.RefreshDuration, DurationClock = StatusDurationClock.TargetTurnEnd,
                DefaultDuration = 3
            }
        };
        var sourceDefinition = Fighter("generic-owner", 10000, 100);
        var targetDefinition = Fighter("generic-target", 10000, 200);
        targetDefinition.BaseStats.Defense = 120;
        targetDefinition.BaseStats.PierceBp = 3000;
        sourceDefinition.Passive = new PassiveDefinition { Id = "generic-transfer" };
        sourceDefinition.Passive.Reactions.Add(new PassiveReactionDefinition
        {
            Id = "transfer-on-ultimate", Trigger = PassiveEventKind.DamageResolved,
            ActorRelation = PassiveRelation.Self, TargetRelation = PassiveRelation.Enemies,
            CardOriginOnly = true, FilterCategory = true, Category = CardCategory.Ultimate,
            LimitScope = PassiveLimitScope.RootActionTarget,
            Commands = new List<PassiveCommandDefinition>
            {
                new PassiveCommandDefinition
                {
                    Kind = PassiveCommandKind.ExecuteEffect,
                    Effect = new CardEffectOperationDefinition
                    {
                        Id = "generic-transfer-operation", Kind = CardEffectOperationKind.TransferStats,
                        Target = EffectTargetScope.TriggerTarget, Window = CardEffectWindow.Damaging,
                        StatTransfer = transfer
                    }
                }
            }
        });
        Check(PassiveRuleValidator.Validate(sourceDefinition.Passive).Count == 0, "Authored transfer must validate.");
        var clonedTransfer = sourceDefinition.Passive.Clone().Reactions[0].Commands[0].Effect.StatTransfer;
        clonedTransfer.Stats.Clear();
        clonedTransfer.SourceStatus.Id = "changed";
        Check(transfer.Stats.Count == 3 && transfer.SourceStatus.Id == "status.buff.custom-loot",
            "Passive cloning must isolate transfer stats and templates.");
        var jsonCopy = Newtonsoft.Json.JsonConvert.DeserializeObject<PassiveDefinition>(
            Newtonsoft.Json.JsonConvert.SerializeObject(sourceDefinition.Passive));
        Check(jsonCopy.Reactions[0].Commands[0].Effect.StatTransfer.TargetStatus.DefaultDuration == 3,
            "Authored transfer metadata must survive JSON serialization.");

        foreach (var immune in new[] { false, true })
        {
            var state = BattleEngine.Create("transfer-check", new[] { sourceDefinition }, null,
                new[] { targetDefinition }, null, 31);
            var source = state.Player.Fighters[0];
            var target = state.Opponent.Fighters[0];
            if (immune)
                StatusSystem.Apply(target, target.Id, target.Side, new StatusRecipeDefinition
                {
                    Id = "status.buff.immunity", Polarity = StatusPolarity.Buff, DebuffImmunity = true,
                    DurationClock = StatusDurationClock.Permanent
                }, "immunity-instance", "setup", 1);
            var display = state.Clone();
            var firstEvent = state.Events.Count;
            CharacterPassiveRuntime.NotifyDamageResolved(state, source, target, 1, "ultimate-transfer",
                cardOrigin: true, isUltimate: true, category: CardCategory.Ultimate);
            if (immune)
            {
                Check(!source.Statuses.Instances.Any(s => s.RecipeId == transfer.SourceStatus.Id),
                    "Blocked target debuff must not grant a stolen-stat buff.");
                Check(!target.Statuses.Instances.Any(s => s.RecipeId == transfer.TargetStatus.Id),
                    "Transfer must respect standard debuff immunity.");
                Check(state.Events.Skip(firstEvent).Any(e => e.Kind == BattleEventKind.StatusImmuned &&
                    e.StatusRecipeId == transfer.TargetStatus.Id), "Blocked transfer must emit normal immunity feedback.");
                continue;
            }
            var buff = source.Statuses.Instances.Single(s => s.RecipeId == transfer.SourceStatus.Id);
            var debuff = target.Statuses.Instances.Single(s => s.RecipeId == transfer.TargetStatus.Id);
            Check(buff.TransferLinks.Single().InstanceId == debuff.InstanceId &&
                debuff.TransferLinks.Single().InstanceId == buff.InstanceId,
                "Transfer statuses must link to each other by instance.");
            Check(buff.RemainingDuration == 2 && debuff.RemainingDuration == 3,
                "Source and target must use their independent authored durations.");
            Check(buff.Recipe.Modifiers.Count == 3 && debuff.Recipe.Modifiers.Count == 3,
                "Each authored stat must become a snapshot modifier in the standard status container.");
            var sourceStats = StatusSystem.GetEffectiveStats(source);
            var targetStats = StatusSystem.GetEffectiveStats(target);
            Check(sourceStats.Attack == 200 && targetStats.Attack == 100, "Transferred Attack must balance across both fighters.");
            Check(sourceStats.Defense == 60 && targetStats.Defense == 60, "Transferred Defense must balance across both fighters.");
            Check(sourceStats.PierceBp == 1500 && targetStats.PierceBp == 1500, "Transfer must support the authored Pierce stat.");
            foreach (var evt in state.Events.Skip(firstEvent)) BattlePlaybackState.Apply(display, evt);
            Check(StatusSystem.GetEffectiveStats(display.Player.Fighters[0]).Attack == sourceStats.Attack &&
                StatusSystem.GetEffectiveStats(display.Opponent.Fighters[0]).PierceBp == targetStats.PierceBp,
                "Standard status event payloads must replay both halves of the transfer.");
            Check(transfer.SourceStatus.Modifiers.Count == 0 && transfer.TargetStatus.Modifiers.Count == 0,
                "Snapshot modifiers must not mutate authored templates.");
            var beforeRepeat = state.Events.Count;
            CharacterPassiveRuntime.NotifyDamageResolved(state, source, target, 1, "ultimate-transfer",
                cardOrigin: true, isUltimate: true, category: CardCategory.Ultimate);
            Check(state.Events.Count == beforeRepeat, "Repeated damage in the same action must not transfer stats again.");
            CharacterPassiveRuntime.NotifyDamageResolved(state, source, target, 1, "ultimate-transfer-2",
                cardOrigin: true, isUltimate: true, category: CardCategory.Ultimate);
            Check(source.Statuses.Instances.Count == 1 && target.Statuses.Instances.Count == 1 &&
                state.Events.Skip(beforeRepeat).Count(e => e.Kind == BattleEventKind.StatusApplied &&
                    e.StatusOutcome == StatusApplyOutcome.Refreshed) == 2 &&
                StatusSystem.GetEffectiveStats(source).Attack == 200 && StatusSystem.GetEffectiveStats(target).Attack == 100,
                "RefreshDuration must refresh the existing statuses without multiplying stolen stats.");
            foreach (var removeSource in new[] { true, false })
            foreach (var expire in new[] { true, false })
            {
                var linkedState = state.Clone();
                var linkedSource = linkedState.Player.Fighters[0];
                var linkedTarget = linkedState.Opponent.Fighters[0];
                var removedOwner = removeSource ? linkedSource : linkedTarget;
                if (expire)
                {
                    var clock = removeSource ? StatusDurationClock.TargetTurnStart : StatusDurationClock.TargetTurnEnd;
                    for (var tick = 0; tick < 3; tick++) removedOwner.Statuses.Advance(clock);
                }
                else StatusSystem.Remove(removedOwner, removeSource ? StatusPolarity.Buff : StatusPolarity.Debuff, true);
                var playback = linkedState.Clone();
                var eventStart = linkedState.Events.Count;
                CharacterPassiveRuntime.Refresh(linkedState);
                Check(linkedSource.Statuses.Instances.Count == 0 && linkedTarget.Statuses.Instances.Count == 0,
                    "Removing or expiring either transfer side must remove its counterpart.");
                Check(StatusSystem.GetEffectiveStats(linkedSource).Attack == 100 &&
                    StatusSystem.GetEffectiveStats(linkedTarget).Attack == 200,
                    "Linked removal must restore both fighters' stats.");
                foreach (var evt in linkedState.Events.Skip(eventStart)) BattlePlaybackState.Apply(playback, evt);
                Check(playback.Player.Fighters[0].Statuses.Instances.Count == 0 &&
                    playback.Opponent.Fighters[0].Statuses.Instances.Count == 0,
                    "Linked removal must replay the counterpart's authoritative status snapshot.");
                Check(source.Statuses.Instances.Count == 1 && target.Statuses.Instances.Count == 1,
                    "Linked removals in cloned battles must not affect the original battle.");
            }
            foreach (var defeatSource in new[] { true, false })
            {
                var defeatedState = state.Clone();
                var defeated = defeatSource ? defeatedState.Player.Fighters[0] : defeatedState.Opponent.Fighters[0];
                defeated.Health = 0;
                defeated.IsAlive = false;
                CharacterPassiveRuntime.Refresh(defeatedState);
                Check(defeatedState.Player.Fighters[0].Statuses.Instances.Count == 0 &&
                    defeatedState.Opponent.Fighters[0].Statuses.Instances.Count == 0,
                    "Defeating either transfer partner must clear the linked statuses.");
            }
            var expiryCopy = target.Clone();
            expiryCopy.Statuses.Advance(StatusDurationClock.TargetTurnEnd);
            expiryCopy.Statuses.Advance(StatusDurationClock.TargetTurnEnd);
            Check(expiryCopy.Statuses.Instances.Count == 1, "Target debuff must last its authored three clocks.");
            expiryCopy.Statuses.Advance(StatusDurationClock.TargetTurnEnd);
            Check(expiryCopy.Statuses.Instances.Count == 0 && StatusSystem.GetEffectiveStats(expiryCopy).Attack == 200,
                "Normal status expiry must restore target stats.");
            Check(StatusSystem.Remove(target, StatusPolarity.Debuff, true) == 1 &&
                StatusSystem.GetEffectiveStats(target).Attack == 200, "Standard cleanse must restore stolen target stats.");
            source.Statuses.Advance(StatusDurationClock.TargetTurnStart);
            Check(source.Statuses.Instances.Count == 1, "Buff must last its first authored duration clock.");
            source.Statuses.Advance(StatusDurationClock.TargetTurnStart);
            Check(source.Statuses.Instances.Count == 0 && StatusSystem.GetEffectiveStats(source).Attack == 100,
                "Normal status expiry must remove stolen source stats.");
        }
        var invalid = transfer.Clone();
        invalid.TargetStatus.Id = null;
        Check(EffectRecipeValidator.ValidateStatTransfer(invalid).Count > 0, "Missing target status IDs must fail authoring validation.");
        Check(EffectRecipeValidator.ValidateStatTransfer(null).Count > 0, "Legacy unauthored transfer must fail validation.");
    }
}
