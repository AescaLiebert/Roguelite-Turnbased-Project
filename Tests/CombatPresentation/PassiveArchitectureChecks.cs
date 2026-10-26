using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;

internal static partial class BattlePlaybackChecks
{
    private static void PassiveArchitectureChecks()
    {
        FinalHitDotArchitectureChecks();
        ActionEndAndHealthAuraChecks();
        AnyActionOwnerHealthIgniteChecks();
        AbilityOwnershipArchitectureChecks();
        ReflectionOriginArchitectureChecks();
        UltimateCriticalAndPoisonArchitectureChecks();
        Console.WriteLine("PASS: shared passive architecture (" + _assertions + " assertions).");
    }

    private static PassiveDefinition ArchitecturePassive(CharacterDefinition owner)
    {
        owner.Passive = new PassiveDefinition { Id = owner.Id + ".passive" };
        owner.PassiveId = owner.Passive.Id;
        return owner.Passive;
    }

    private static BattleState PlayArchitectureCard(BattleState state, bool ultimate = false, TeamSide side = TeamSide.Player,
        int actorIndex = 0, int targetIndex = 0)
    {
        var team = state.Team(side);
        var actor = team.Fighters[actorIndex];
        actor.PowerGauge = 5;
        var card = new CardState { Id = "architecture:" + side + ":" + state.Events.Count, OwnerFighterId = actor.Id,
            Kind = ultimate ? CardKind.Ultimate : CardKind.Skill,
            SkillId = ultimate ? null : actor.Definition.Skills[0].Id, Rank = 1,
            Category = ultimate ? CardCategory.Ultimate : CardRules.ResolveCategory(actor.Definition.Skills[0]),
            EffectCategory = ultimate ? actor.Definition.UltimateCategory : CardRules.ResolveCategory(actor.Definition.Skills[0]),
            TargetScope = ultimate ? actor.Definition.UltimateTargetScope : CardRules.ResolveTargetScope(actor.Definition.Skills[0]) };
        team.Hand.Clear(); team.Hand.Add(card);
        var draft = new PlanDraft(state);
        Check(draft.QueuePlay(card.Id, state.Team(side == TeamSide.Player ? TeamSide.Opponent : TeamSide.Player).Fighters[targetIndex].Id, out var queueError), queueError);
        Check(BattleEngine.TryResolvePlan(state, draft.BuildPlan("architecture-plan:" + state.Events.Count), out var next, out var error), error);
        return next;
    }

    private static void FinalHitDotArchitectureChecks()
    {
        var owner = Fighter("dot-owner", 100000, 1000);
        var passive = ArchitecturePassive(owner);
        passive.Auras.Add(new PassiveAuraDefinition { Id = "dot-boost", Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
            Modifiers = new List<StatModifierDefinition> { new StatModifierDefinition { Target = ModifierTarget.FamilyDamageDealt,
                Family = DamageFamily.DamageOverTime, Operation = ModifierOperation.PercentagePoints, Amount = 2000 } } });
        passive.Reactions.Add(new PassiveReactionDefinition { Id = "attack-dot", ExecutionVersion = 1,
            Trigger = PassiveEventKind.DamageResolved, DamageTiming = PassiveDamageTiming.FinalHit,
            ActorRelation = PassiveRelation.Self, TargetRelation = PassiveRelation.Enemies, CardOriginOnly = true,
            FilterDamageFamily = true, DamageFamily = DamageFamily.Normal,
            LimitScope = PassiveLimitScope.RootActionTarget, MaximumActivations = 1,
            Commands = new List<PassiveCommandDefinition> { new PassiveCommandDefinition { Kind = PassiveCommandKind.ExecuteEffect,
                Effect = new CardEffectOperationDefinition { Id = "dot-packet", Kind = CardEffectOperationKind.Damage,
                    Target = EffectTargetScope.TriggerTarget, Window = CardEffectWindow.AfterDamage,
                    Damage = new DamageEffectRecipe { Family = DamageFamily.DamageOverTime, Scaling = StatScaling.Attack, CoefficientBp = 7000 } } } } });
        owner.Skills[0].TargetScope = EffectTargetScope.AllEnemies;
        owner.Skills[0].DamageAnimation = new DamageAttackDefinition { HitCount = 6 };
        owner.Skills[0].Ranks[0].Effect.Target = EffectTargetScope.AllEnemies;
        var state = BattleEngine.Create("dot-architecture", new[] { owner }, null,
            new[] { Fighter("dot-target-a", 100000), Fighter("dot-target-b", 100000) }, null, 44001);
        var next = PlayArchitectureCard(state);
        var dots = next.Events.Where(e => e.Kind == BattleEventKind.DamageApplied && e.DamageFamily == DamageFamily.DamageOverTime).ToList();
        Check(dots.Count == 2 && dots.All(e => e.Amount == 840), "Each area target must receive exactly one 70% ATK DOT packet with its 20% DOT boost.");
        Check(dots.All(e => e.HitIndex == 6 && e.HitCount == 6 && !e.WasCritical && !e.WasBlocked), "DOT must attach to the final hit without crit/block.");
        var afterDamage = next.Events.FindIndex(e => e.Kind == BattleEventKind.ActionTiming && e.Timing == CardEffectTiming.AfterDamage);
        Check(dots.All(e => next.Events.IndexOf(e) < afterDamage), "Final-hit DOT must resolve before leaving the damage animation window.");
        Check(PassiveRuleValidator.Validate(passive).Count == 0, "Final-hit DOT program must validate.");
        var packet = CardEffectSystem.CreateDamagePacket(new DamageEffectRecipe { Family = DamageFamily.DamageOverTime,
            Scaling = StatScaling.Fixed, FixedAmount = 1000, CoefficientBp = 7000 }, state.Player.Fighters[0], state.Opponent.Fighters[0]);
        Check(DamageResolver.Resolve(packet, new StatBlock(), new StatBlock(), 100000, 0, -1, -1).CalculatedDamage == 840,
            "Direct DOT must apply its coefficient exactly once before family modifiers.");
        var exact = new DamagePacket { BaseAmount = 101, CoefficientBp = 9900,
            Policy = new DamagePolicy { Family = DamageFamily.DamageOverTime, FamilyDealtIncreaseBp = 2000 } };
        Check(DamageResolver.Resolve(exact, new StatBlock(), new StatBlock(), 100000, 0, -1, -1).CalculatedDamage == 119,
            "Direct DOT must retain coefficient precision until all family modifiers have been applied.");
    }

    private static void ActionEndAndHealthAuraChecks()
    {
        var owner = Fighter("health-owner", 10000, 100);
        var passive = ArchitecturePassive(owner);
        var lowHp = new EffectConditionDefinition { Kind = EffectConditionKind.SourceHealthAtMost, Subject = ConditionSubject.Owner, Threshold = 5000 };
        passive.Auras.Add(new PassiveAuraDefinition { Id = "low-hp-damage", Conditions = new List<EffectConditionDefinition> { lowHp.Clone() },
            Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
            Modifiers = new List<StatModifierDefinition> { new StatModifierDefinition { Target = ModifierTarget.AnyDamageDealt,
                Operation = ModifierOperation.PercentagePoints, Amount = 3000 } } });
        passive.Auras.Add(new PassiveAuraDefinition { Id = "remaining-hp", Scaling = PassiveScaling.OwnerRemainingHealth,
            HealthStepBp = 1000, Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
            Modifiers = new List<StatModifierDefinition> { new StatModifierDefinition { Stat = StatId.Resistance,
                Operation = ModifierOperation.PercentagePoints, Amount = 200 } } });
        passive.Auras.Add(new PassiveAuraDefinition { Id = "missing-hp", Scaling = PassiveScaling.OwnerMissingHealth,
            HealthStepBp = 1000, WholeHealthSteps = true, MaximumUnits = 5, Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
            Modifiers = new List<StatModifierDefinition> { new StatModifierDefinition { Stat = StatId.LifeSteal,
                Operation = ModifierOperation.PercentagePoints, Amount = 300 }, new StatModifierDefinition { Stat = StatId.Perception,
                Operation = ModifierOperation.Flat, Amount = 10 } } });
        var igniteOperation = new CardEffectOperationDefinition { Id = "ignite", Kind = CardEffectOperationKind.ApplyStatus,
            Target = EffectTargetScope.AllEnemies, Window = CardEffectWindow.AfterAction,
            Status = new StatusApplicationRecipe { InlineRecipe = StandardEffectDatabase.CreateStatusRecipes().First(s => s.Tags.Contains(CombatTags.Ignite)).Clone() } };
        Check(igniteOperation.Status.InlineRecipe.PeriodicDamage == null,
            "Saisyu's standard Ignite debuff must not add a separate fixed-damage packet.");
        var igniteCommand = new PassiveActionDefinition { Id = "ignite-command", Kind = PassiveActionKind.Command,
            Commands = new List<PassiveCommandDefinition> { new PassiveCommandDefinition { Kind = PassiveCommandKind.ExecuteEffect, Effect = igniteOperation } } };
        var igniteSequence = new PassiveActionDefinition { Id = "ignite-sequence", Kind = PassiveActionKind.Sequence,
            Children = new List<PassiveActionDefinition> { igniteCommand } };
        passive.Reactions.Add(new PassiveReactionDefinition { Id = "action-end-ignite", ExecutionVersion = 1, Trigger = PassiveEventKind.AfterAction,
            ActorRelation = PassiveRelation.Self, TargetRelation = PassiveRelation.Any,
            Conditions = new List<EffectConditionDefinition> { lowHp.Clone() },
            LimitScope = PassiveLimitScope.Battle, MaximumActivations = 1,
            Actions = new List<PassiveActionDefinition> { igniteSequence } });
        Check(PassiveRuleValidator.Validate(passive).Count == 0, "HP aura and action-end rule must validate.");
        var state = BattleEngine.Create("health-architecture", new[] { owner }, null, new[] { Fighter("health-target", 100000) }, null, 44002);
        var actor = state.Player.Fighters[0];
        Check(StatusSystem.GetEffectiveStats(actor).ResistanceBp == 2000, "Remaining HP aura must be active at full HP.");
        actor.Health = 4500; CharacterPassiveRuntime.Refresh(state);
        var stats = StatusSystem.GetEffectiveStats(actor);
        Check(stats.ResistanceBp == 900 && stats.LifeStealBp == 1500 && stats.PerceptionBp == 10050,
            "HP scaling must support fractional units, complete units, caps, and arbitrary stats.");
        Check(StatusSystem.BuildDamagePolicy(actor, state.Opponent.Fighters[0], DamageFamily.Normal).OutgoingIncreaseBp == 3000,
            "Low-HP conditional aura must increase damage while its condition holds.");
        var stable = SnapshotJson.Serialize(actor.PassiveContributions);
        CharacterPassiveRuntime.Refresh(state);
        Check(stable == SnapshotJson.Serialize(actor.PassiveContributions), "Repeated refresh must not stack derived bonuses.");
        var clone = SnapshotJson.Deserialize<BattleState>(SnapshotJson.Serialize(state));
        CharacterPassiveRuntime.Refresh(clone);
        Check(StatusSystem.GetEffectiveStats(clone.Player.Fighters[0]).ResistanceBp == 900, "HP-scaled contributions must survive snapshot roundtrip.");
        var next = PlayArchitectureCard(state);
        var ignite = next.Events.FindIndex(e => e.Kind == BattleEventKind.StatusApplied && e.StatusesAfter.Any(s => s.Recipe.Tags.Contains(CombatTags.Ignite)));
        var afterAction = next.Events.FindIndex(e => e.Kind == BattleEventKind.ActionTiming && e.Timing == CardEffectTiming.AfterAction);
        Check(ignite > afterAction, "Low HP must apply Ignite at actor action end.");
        Check(next.Opponent.Fighters[0].Statuses.Instances.Any(status => status.Recipe.Tags.Contains(CombatTags.Ignite)),
            "Action-end Ignite must target enemies, not the passive owner's allies.");
        var opponentAction = PlayArchitectureCard(next, side: TeamSide.Opponent);
        var secondAction = PlayArchitectureCard(opponentAction, side: TeamSide.Player);
        Check(secondAction.Events.Count(e => e.Kind == BattleEventKind.StatusApplied && e.StatusRecipeId == "status.debuff.ignite") == 1,
            "A once-per-battle action-end Ignite rule must not apply again after its first qualifying action.");
        actor.Health = 10000; CharacterPassiveRuntime.Refresh(state);
        Check(StatusSystem.GetEffectiveStats(actor).ResistanceBp == 2000 && StatusSystem.GetEffectiveStats(actor).LifeStealBp == 0,
            "Healing must recompute both HP scaling directions.");
        Check(StatusSystem.BuildDamagePolicy(actor, state.Opponent.Fighters[0], DamageFamily.Normal).OutgoingIncreaseBp == 0,
            "Low-HP damage aura must deactivate after healing.");
        var hpOwner = Fighter("hp-denominator", 10000, 100);
        ArchitecturePassive(hpOwner).Auras.Add(new PassiveAuraDefinition { Id = "hp-self-scaling",
            Scaling = PassiveScaling.OwnerRemainingHealth, HealthStepBp = 1000,
            Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
            Modifiers = new List<StatModifierDefinition> { new StatModifierDefinition { Stat = StatId.MaxHealth,
                Operation = ModifierOperation.PercentOfBase, Amount = 1000 } } });
        var hpState = BattleEngine.Create("hp-denominator", new[] { hpOwner }, null, new[] { Fighter("hp-enemy") }, null, 44005);
        var hpActor = hpState.Player.Fighters[0];
        Check(hpActor.Health == 20000 && StatusSystem.GetEffectiveStats(hpActor).MaxHealth == 20000, "HP-scaling HP aura must initialize at full effective health.");
        hpActor.Health = 10000; CharacterPassiveRuntime.Refresh(hpState);
        Check(hpActor.Health == 10000 && StatusSystem.GetEffectiveStats(hpActor).MaxHealth == 15000, "Max HP reduction must preserve absolute HP while it remains below the new cap.");
        CharacterPassiveRuntime.Refresh(hpState);
        Check(hpActor.Health == 10000, "HP-scaled aura reevaluation must not alter absolute current HP.");
        var invalid = passive.Clone(); invalid.Auras[1].HealthStepBp = 0;
        Check(PassiveRuleValidator.Validate(invalid).Count > 0, "Zero HP step must fail validation.");
        invalid = passive.Clone(); invalid.Auras[0].Conditions[0].Kind = EffectConditionKind.WasCritical;
        Check(PassiveRuleValidator.Validate(invalid).Count > 0, "Continuous rules must reject unavailable hit outcomes.");
    }

    private static void AnyActionOwnerHealthIgniteChecks()
    {
        var owner = Fighter("any-action-owner", 10000, 100);
        owner.SourceId = owner.Id;
        for (var tier = 1; tier <= 5; tier++)
            owner.UltimateTiers.Add(new UltimateTierDefinition { Tier = tier, Effect = owner.UltimateTiers[0].Effect.Clone() });
        var operation = new CardEffectOperationDefinition { Id = "any-action-ignite", Kind = CardEffectOperationKind.ApplyStatus,
            Target = EffectTargetScope.AllEnemies, Window = CardEffectWindow.AfterAction,
            TargetQuery = new TargetQueryDefinition { BaseScope = EffectTargetScope.AllEnemies, Anchor = TargetQueryAnchor.Owner,
                Filter = new PassiveTargetFilter { Relation = PassiveRelation.Enemies, IncludeReserve = false } },
            Status = new StatusApplicationRecipe { StatusRecipeId = "status.debuff.ignite", StackCount = 2, DurationOverride = 3 } };
        ArchitecturePassive(owner).Reactions.Add(new PassiveReactionDefinition { Id = "any-action-ignite", ExecutionVersion = 1,
            Trigger = PassiveEventKind.AfterAction, ActorRelation = PassiveRelation.Any, TargetRelation = PassiveRelation.Any,
            Conditions = new List<EffectConditionDefinition> { new EffectConditionDefinition {
                Kind = EffectConditionKind.TargetHealthAtMost, Subject = ConditionSubject.Owner, Threshold = 5000 } },
            LimitScope = PassiveLimitScope.Battle, MaximumActivations = 1,
            Commands = new List<PassiveCommandDefinition> { new PassiveCommandDefinition { Kind = PassiveCommandKind.ExecuteEffect, Effect = operation } } });
        var document = StudioDocumentService.ImportCharacter(owner);
        StudioPassiveEditing.ImportReactions(document);
        var compiled = StudioCompiler.Compile(SnapshotJson.Deserialize<StudioDocument>(SnapshotJson.Serialize(document)));
        Check(compiled.Success, "Any-action owner-HP rule must survive Studio import and compilation: " +
            string.Join("; ", compiled.Diagnostics.Select(d => d.Message)));
        var scenarios = new[]
        {
            (Name: "owner", Side: TeamSide.Player, Actor: 0, Target: 0, Health: 4900, Expected: 2),
            (Name: "teammate", Side: TeamSide.Player, Actor: 1, Target: 0, Health: 4900, Expected: 2),
            (Name: "enemy", Side: TeamSide.Opponent, Actor: 0, Target: 0, Health: 4900, Expected: 2),
            (Name: "enemy attacking teammate", Side: TeamSide.Opponent, Actor: 0, Target: 1, Health: 4900, Expected: 2),
            (Name: "enemy crossing threshold", Side: TeamSide.Opponent, Actor: 0, Target: 0, Health: 5100, Expected: 2),
            (Name: "exactly 50%", Side: TeamSide.Player, Actor: 1, Target: 0, Health: 5000, Expected: 2),
            (Name: "healthy owner, low-HP enemy", Side: TeamSide.Opponent, Actor: 0, Target: 1, Health: 6000, Expected: 0)
        };
        foreach (var scenario in scenarios)
        {
            var state = BattleEngine.Create("any-action-ignite:" + scenario.Name,
                new[] { compiled.Character, Fighter("any-action-ally", 100000) }, null,
                new[] { Fighter("any-action-enemy", 100000, 1000), Fighter("any-action-enemy-2", 100000) }, null,
                44006, scenario.Side);
            var provider = state.Player.Fighters[0];
            provider.Health = scenario.Health;
            if (scenario.Expected == 0) state.Opponent.Fighters[0].Health = 1000;
            CharacterPassiveRuntime.Refresh(state);
            var next = PlayArchitectureCard(state, side: scenario.Side, actorIndex: scenario.Actor, targetIndex: scenario.Target);
            Func<BattleEvent, bool> applied = e => e.Kind == BattleEventKind.StatusApplied &&
                e.SourceId == provider.Id && e.StatusRecipeId == "status.debuff.ignite";
            var applications = next.Events.Where(applied).ToList();
            Check(applications.Count == scenario.Expected, scenario.Name + ": must check the owner's HP after any action.");
            Check(applications.All(e => next.Opponent.FindFighter(e.TargetId) != null),
                scenario.Name + ": recipients must remain the owner's enemies when the event actor changes sides.");
            var clone = SnapshotJson.Deserialize<BattleState>(SnapshotJson.Serialize(next));
            CharacterPassiveRuntime.NotifyAction(clone, PassiveEventKind.AfterAction, clone.Player.Fighters[1],
                clone.Opponent.Fighters[0], "another-fighter-action");
            Check(clone.Events.Count(applied) == scenario.Expected,
                scenario.Name + ": battle activation limit must persist across actors and snapshot reloads.");
        }
    }

    private static void ReflectionOriginArchitectureChecks()
    {
        var defender = Fighter("reflection-owner", 100000, 100);
        defender.BaseStats.ReflectDamageBp = 5000;
        var passive = ArchitecturePassive(defender);
        passive.Reactions.Add(new PassiveReactionDefinition { Id = "reflection-resource", ExecutionVersion = 1,
            Trigger = PassiveEventKind.DamageResolved, ActorRelation = PassiveRelation.Self, TargetRelation = PassiveRelation.Enemies,
            FilterDamageOrigin = true, DamageOrigin = ElementalDamageOrigin.Reflection,
            LimitScope = PassiveLimitScope.RootAction, MaximumActivations = 1,
            Commands = new List<PassiveCommandDefinition> { new PassiveCommandDefinition { Kind = PassiveCommandKind.IncrementCounter,
                CounterKey = "reflect-count", CounterCap = 5 } } });
        passive.Auras.Add(new PassiveAuraDefinition { Id = "reflection-resistance", Scaling = PassiveScaling.OwnerCounter,
            ScalingKey = "reflect-count", MaximumUnits = 5, Targets = new PassiveTargetFilter { Relation = PassiveRelation.Self },
            Modifiers = new List<StatModifierDefinition> { new StatModifierDefinition { Stat = StatId.Resistance,
                Operation = ModifierOperation.PercentagePoints, Amount = 1200 } } });
        var attacker = Fighter("reflection-attacker", 100000, 1000);
        attacker.Skills[0].DamageAnimation = new DamageAttackDefinition { HitCount = 6 };
        var state = BattleEngine.Create("reflection-architecture", new[] { defender }, null, new[] { attacker }, null, 44003, TeamSide.Opponent);
        var next = PlayArchitectureCard(state, side: TeamSide.Opponent);
        var reflected = next.Events.Where(e => e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.Reflection).ToList();
        Check(reflected.Count == 1 && reflected[0].Amount > 0, "Multi-hit attack must settle one positive reflected packet.");
        var owner = next.Player.Fighters[0];
        Check(CharacterPassiveRuntime.Counter(owner, "reflect-count") == 1 && StatusSystem.GetEffectiveStats(owner).ResistanceBp == 1200,
            "Only committed reflected damage must grant one resistance stack.");
        var before = CharacterPassiveRuntime.Counter(owner, "reflect-count");
        CharacterPassiveRuntime.NotifyDamageResolved(next, owner, next.Opponent.Fighters[0], 100, "normal-contact");
        Check(CharacterPassiveRuntime.Counter(owner, "reflect-count") == before, "Ordinary outgoing damage must never count as reflection.");
        Check(PassiveRuleValidator.Validate(passive).Count == 0, "Reflection-origin filter and counter aura must validate.");
    }

    private static void UltimateCriticalAndPoisonArchitectureChecks()
    {
        var owner = Fighter("ultimate-owner", 100000, 1000);
        owner.BaseStats.CritDamageBp = 20000;
        owner.HasUltimateCardSettings = true; owner.UltimateCategory = CardCategory.Ultimate;
        owner.UltimateTargetScope = EffectTargetScope.AllEnemies;
        owner.UltimateDamageAnimation = new DamageAttackDefinition { HitCount = 6, Reaction = HitReaction.KnockUp };
        var passive = ArchitecturePassive(owner);
        passive.Reactions.Add(new PassiveReactionDefinition { Id = "guaranteed-critical", ExecutionVersion = 1,
            Trigger = PassiveEventKind.BeforeDamage, ActorRelation = PassiveRelation.Self, CardOriginOnly = true,
            FilterCategory = true, Category = CardCategory.Ultimate,
            Commands = new List<PassiveCommandDefinition> { new PassiveCommandDefinition { Kind = PassiveCommandKind.GuaranteeCurrentCritical } } });
        passive.Reactions.Add(new PassiveReactionDefinition { Id = "poison-damage", ExecutionVersion = 1,
            Trigger = PassiveEventKind.BeforeDamage, ActorRelation = PassiveRelation.Self, CardOriginOnly = true,
            FilterCategory = true, Category = CardCategory.Ultimate,
            Conditions = new List<EffectConditionDefinition> { new EffectConditionDefinition { Kind = EffectConditionKind.TargetHasStatusTag, Tag = CombatTags.Poison } },
            Commands = new List<PassiveCommandDefinition> { new PassiveCommandDefinition { Kind = PassiveCommandKind.IncreaseCurrentDamageDealtPercent, Amount = 3000 } } });
        var target = Fighter("ultimate-target", 100000);
        target.BaseStats.CritResistanceBp = 100000; target.BaseStats.BlockChanceBp = 10000;
        var state = BattleEngine.Create("ultimate-architecture", new[] { owner }, null, new[] { target, Fighter("clean-target", 100000) }, null, 44004);
        var poison = new StatusRecipeDefinition { Id = "custom-poison", Polarity = StatusPolarity.Debuff, Tags = new List<string> { CombatTags.Poison } };
        var victim = state.Opponent.Fighters[0];
        StatusSystem.Apply(victim, state.Player.Fighters[0].Id, TeamSide.Player, poison, "poison-instance", "setup", 1);
        var poisonedCalc = AttackEffectSystem.Prepare(null, state, state.Player.Fighters[0], victim, DamageFamily.Normal,
            new CardState { Kind = CardKind.Ultimate, Category = CardCategory.Ultimate, EffectCategory = CardCategory.Ultimate });
        var cleanCalc = AttackEffectSystem.Prepare(null, state, state.Player.Fighters[0], state.Opponent.Fighters[1], DamageFamily.Normal,
            new CardState { Kind = CardKind.Ultimate, Category = CardCategory.Ultimate, EffectCategory = CardCategory.Ultimate });
        Check(poisonedCalc.Policy.OutgoingIncreaseBp == 3000 && cleanCalc.Policy.OutgoingIncreaseBp == 0,
            "Poison-tag damage bonus must evaluate separately for each target, including custom poison recipes.");
        var next = PlayArchitectureCard(state, ultimate: true);
        var hits = next.Events.Where(e => e.Kind == BattleEventKind.DamageApplied && e.DamageFamily == DamageFamily.Normal && e.SourceId == state.Player.Fighters[0].Id).ToList();
        Check(hits.Count == 12 && hits.All(e => e.HitCount == 6), "Ultimate identity in the effect category must still execute six hits on both targets.");
        Check(hits.All(e => e.WasCritical && !e.WasBlocked), "Guaranteed critical must bypass crit resistance on every hit.");
        Check(next.Events.Any(e => e.Kind == BattleEventKind.CardPlayed && e.HitCount == 6), "Playback must receive the configured ultimate hit count.");
        Check(PassiveRuleValidator.Validate(passive).Count == 0, "Guaranteed critical and poison bonus must validate.");
        owner.SourceId = owner.Id;
        for (var tier = 1; tier <= 5; tier++) owner.UltimateTiers.Add(new UltimateTierDefinition { Tier = tier, Effect = owner.UltimateTiers[0].Effect.Clone() });
        var document = StudioDocumentService.ImportCharacter(owner);
        StudioPassiveEditing.ImportReactions(document);
        var compiled = StudioCompiler.Compile(SnapshotJson.Deserialize<StudioDocument>(SnapshotJson.Serialize(document)));
        Check(compiled.Success, "Studio must import, serialize, and compile the new critical command: " + string.Join("; ", compiled.Diagnostics.Select(d => d.Message)));
        Check(compiled.Character.Passive.Reactions.Any(r => r.Commands.Any(c => c.Kind == PassiveCommandKind.GuaranteeCurrentCritical)),
            "Studio compilation must preserve the synchronous guaranteed-critical command.");
        var stats = new StatBlock { Attack = 1000, CritDamageBp = 20000 };
        var packet = new DamagePacket { BaseAmount = 1000, CoefficientBp = 10000,
            Policy = new DamagePolicy { GuaranteedCritical = true, CannotCrit = true } };
        Check(!DamageResolver.Resolve(packet, stats, new StatBlock(), 100000, 0, 0, 0).WasCritical,
            "Explicit CannotCrit must retain precedence over a guarantee.");
        packet.Policy.CannotCrit = false;
        CombatPolicySystem.ApplyProfile(packet.Policy, new DamageProfileDefinition { GuaranteedCritical = true });
        Check(DamageResolver.Resolve(packet, stats, new StatBlock { CritResistanceBp = 100000 }, 100000, 0, -1, -1).WasCritical,
            "Damage profiles must also support guaranteed crit without a random roll.");
    }
}
