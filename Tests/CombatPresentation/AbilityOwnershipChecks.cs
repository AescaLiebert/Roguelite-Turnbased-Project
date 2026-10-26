using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Combat.AI;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;

internal static partial class BattlePlaybackChecks
{
    private static EffectDefinition AbilityOwnedUltimate()
    {
        var effect = new EffectDefinition { Id = "owned-ultimate", Scaling = StatScaling.Attack, CoefficientBp = 10000 };
        effect.TargetingRules.Add(new CardTargetingRuleDefinition { Id = "mature-ignore-taunt",
            Conditions = new List<EffectConditionDefinition> { new EffectConditionDefinition { Kind = EffectConditionKind.RosterCountAtLeast,
                Threshold = 1, RosterFilter = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = false,
                    IncludeReserve = true, FamilyId = "family.mature" } } } });
        effect.Sequence.Add(new CardEffectStep { Timing = CardEffectTiming.BeforeDamage,
            Effect = new EffectStepDefinition { Id = "poison-damage-command", Kind = EffectKind.ExecuteCommand,
                Conditions = new List<EffectConditionDefinition> { new EffectConditionDefinition { Kind = EffectConditionKind.TargetHasStatusTag,
                    Tag = CombatTags.Poison, Subject = ConditionSubject.OperationTarget } },
                Command = new PassiveCommandDefinition { Kind = PassiveCommandKind.IncreaseCurrentDamageDealtPercent, Amount = 3000 } } });
        return effect;
    }

    private static BattleState OwnedAbilityBattle(bool mate = true, bool reserve = false)
    {
        var owner = Fighter("owned-vice", 100000, 1000);
        ArchitecturePassive(owner);
        owner.SourceId = owner.Id; owner.HasUltimateCardSettings = true; owner.UltimateCategory = CardCategory.Attack;
        owner.UltimateTargetScope = EffectTargetScope.SelectedEnemy;
        owner.UltimateTiers.Clear();
        for (var tier = 0; tier <= 5; tier++) owner.UltimateTiers.Add(new UltimateTierDefinition { Tier = tier, Effect = AbilityOwnedUltimate() });
        var partner = Fighter("owned-mature", 100000); partner.FamilyId = "family.mature";
        var roster = new List<CharacterDefinition> { owner };
        if (reserve) { roster.Add(Fighter("filler1", 100000)); roster.Add(Fighter("filler2", 100000)); }
        if (mate) roster.Add(partner);
        var state = BattleEngine.Create("ability-owned", roster, null,
            new[] { Fighter("owned-taunter", 100000), Fighter("owned-target", 100000) }, null, 55101);
        var taunter = state.Opponent.Fighters[0];
        StatusSystem.Apply(taunter, taunter.Id, taunter.Side, new StatusRecipeDefinition { Id = "taunt", DefaultDuration = 10,
            Polarity = StatusPolarity.Buff, Behavior = StatusBehavior.Taunt }, "taunt-instance", "setup", 0);
        state.Player.Fighters[0].PowerGauge = 5;
        state.Player.Hand.Clear();
        state.Player.Hand.Add(OwnedAbilityCard(state, true));
        return state;
    }

    private static CardState OwnedAbilityCard(BattleState state, bool ultimate) => new CardState {
        Id = ultimate ? "owned-ult-card" : "owned-skill-card", OwnerFighterId = state.Player.Fighters[0].Id,
        Kind = ultimate ? CardKind.Ultimate : CardKind.Skill, UltimateTier = 0, Rank = 1,
        SkillId = ultimate ? null : state.Player.Fighters[0].Definition.Skills[0].Id,
        Category = CardCategory.Attack, EffectCategory = CardCategory.Attack, TargetScope = EffectTargetScope.SelectedEnemy };

    private static BattleState ResolveOwnedAbility(BattleState state, CardState card, string target)
    {
        state.Player.Hand.Clear(); state.Player.Hand.Add(card);
        var plan = new TurnPlan { ExpectedRevision = state.Revision, RequestId = "owned-action",
            Actions = new List<PlannedAction> { new PlannedAction { CardId = card.Id, TargetFighterId = target } } };
        Check(BattleEngine.TryResolvePlan(state, plan, out var next, out var error), error);
        return next;
    }

    private static void AbilityOwnershipArchitectureChecks()
    {
        var legacyJson = SnapshotJson.Serialize(Fighter("legacy-ability"));
        Check(!legacyJson.Contains("\"TargetingRules\"") && !legacyJson.Contains("\"Command\""),
            "Unconfigured ability features must preserve legacy JSON and saved Studio bundle hashes.");
        foreach (var mode in new[] { "present", "absent", "reserve", "defeated", "enemy-only" })
        {
            var state = OwnedAbilityBattle(mate: mode != "absent" && mode != "enemy-only", reserve: mode == "reserve");
            if (mode == "defeated") { state.Player.Fighters[1].Health = 0; state.Player.Fighters[1].IsAlive = false; }
            if (mode == "enemy-only") state.Opponent.Fighters[1].Definition.FamilyId = "family.mature";
            var card = state.Player.Hand.Single(); var target = state.Opponent.Fighters[1].Id;
            var bypass = mode == "present" || mode == "reserve";
            var draft = new PlanDraft(state);
            Check(draft.QueuePlay(card.Id, target, out _), mode + ": draft selection must preserve the preferred fallback.");
            var restored = SnapshotJson.Deserialize<BattleState>(SnapshotJson.Serialize(state));
            var next = ResolveOwnedAbility(restored, card, target);
            var hit = next.Events.First(e => e.Kind == BattleEventKind.DamageApplied && e.SourceId == state.Player.Fighters[0].Id);
            Check(hit.TargetId == (bypass ? target : state.Opponent.Fighters[0].Id), mode + ": authoritative targeting must recheck taunt bypass.");
        }
        var live = OwnedAbilityBattle();
        var ult = live.Player.Hand.Single(); var requested = live.Opponent.Fighters[1].Id;
        var mate = live.Player.Fighters[1]; mate.Health = 1;
        live.Opponent.Fighters[0].Stats.ReflectDamageBp = 10000;
        var mateCard = new CardState { Id = "mate-before-ultimate", OwnerFighterId = mate.Id, Kind = CardKind.Skill,
            SkillId = mate.Definition.Skills[0].Id, Rank = 1, Category = CardCategory.Attack,
            EffectCategory = CardCategory.Attack, TargetScope = EffectTargetScope.SelectedEnemy };
        live.Player.Hand.Add(mateCard);
        var queued = new PlanDraft(live);
        Check(queued.QueuePlay(mateCard.Id, live.Opponent.Fighters[0].Id, out _), "Mature's first action must be queueable.");
        Check(queued.QueuePlay(ult.Id, requested, out _), "Mature must allow ultimate target selection.");
        Check(BattleEngine.TryResolvePlan(live, queued.BuildPlan("mate-died"), out var changed, out var changedError), changedError);
        Check(!changed.Player.Fighters[1].IsAlive && changed.Events.First(e => e.Kind == BattleEventKind.DamageApplied && e.CardId == ult.Id).TargetId == live.Opponent.Fighters[0].Id,
            "Mature dying before execution must restore taunt enforcement.");
        var skills = OwnedAbilityBattle(); var skill = OwnedAbilityCard(skills, false);
        skills.Player.Hand.Add(skill);
        Check(new PlanDraft(skills).QueuePlay(skill.Id, skills.Opponent.Fighters[1].Id, out _), "Skills must preserve the chosen fallback while taunt is active.");
        var tauntEnforcedSkill = ResolveOwnedAbility(skills, skill, skills.Opponent.Fighters[1].Id);
        Check(tauntEnforcedSkill.Events.First(e => e.Kind == BattleEventKind.DamageApplied).TargetId == skills.Opponent.Fighters[0].Id,
            "Ultimate targeting rules must never let skills bypass an active taunt.");

        var ai = OwnedAbilityBattle(); var situation = BoardAnalyzer.Analyze(ai);
        var candidates = CandidateBuilder.Generate(situation, ai, new AiPersonalityProfile { NoisePercent = 0, MaxCandidates = 30 });
        Check(candidates.Any(p => p.Actions.Any(a => a.CardId == ai.Player.Hand[0].Id && a.TargetFighterId == ai.Opponent.Fighters[1].Id)),
            "AI candidate selection must consider non-taunting targets for a bypassing ultimate.");

        var clean = OwnedAbilityBattle();
        foreach (var f in clean.Opponent.Fighters) f.Statuses.Instances.Clear();
        var beforeStats = SnapshotJson.Serialize(StatusSystem.GetEffectiveStats(clean.Player.Fighters[0]));
        var cleanNext = ResolveOwnedAbility(clean, clean.Player.Hand.Single(), clean.Opponent.Fighters[1].Id);
        var poison = OwnedAbilityBattle();
        foreach (var f in poison.Opponent.Fighters) f.Statuses.Instances.Clear();
        var poisoned = poison.Opponent.Fighters[1];
        StatusSystem.Apply(poisoned, poison.Player.Fighters[0].Id, TeamSide.Player,
            new StatusRecipeDefinition { Id = "custom-poison", Tags = new List<string> { CombatTags.Poison } }, "poison", "setup", 0);
        var poisonNext = ResolveOwnedAbility(poison, poison.Player.Hand.Single(), poisoned.Id);
        var cleanHit = cleanNext.Events.Single(e => e.Kind == BattleEventKind.DamageApplied);
        var poisonHit = poisonNext.Events.Single(e => e.Kind == BattleEventKind.DamageApplied);
        Check(cleanHit.Amount == 1000 && poisonHit.Amount == 1300, "An ultimate-owned poison command must modify the current hit exactly once.");
        Check(poisonHit.CardId == "owned-ult-card" && !poisonNext.Events.Any(e => e.Kind == BattleEventKind.PassiveTriggered),
            "Ability commands must retain the ultimate's card ownership without a global passive event.");
        Check(SnapshotJson.Serialize(StatusSystem.GetEffectiveStats(poisonNext.Player.Fighters[0])) == beforeStats &&
            poisonNext.Player.Fighters[0].Statuses.Instances.Count == 0, "A hit command must not leave a stat buff or status behind.");
        var skillNext = ResolveOwnedAbility(poison.Clone(), OwnedAbilityCard(poison, false), poisoned.Id);
        Check(skillNext.Events.Single(e => e.Kind == BattleEventKind.DamageApplied).Amount == 1000,
            "A poisoned target must not activate the ultimate command for an ordinary skill.");
        var attack = poison.Clone();
        var attackCommand = attack.Player.Fighters[0].Definition.UltimateTiers[0].Effect.Sequence[0].Effect.Command;
        attackCommand.Kind = PassiveCommandKind.IncreaseCurrentAttackPercent; attackCommand.Amount = 2000;
        var attackNext = ResolveOwnedAbility(attack, attack.Player.Hand.Single(), poisoned.Id);
        Check(attackNext.Events.Single(e => e.Kind == BattleEventKind.DamageApplied).Amount == 1200,
            "An ability command can increase this attack's ATK without a persistent stat modification.");
        var critical = poison.Clone();
        critical.Player.Fighters[0].Definition.UltimateTiers[0].Effect.Sequence[0].Effect.Command.Kind = PassiveCommandKind.GuaranteeCurrentCritical;
        critical.Player.Fighters[0].Stats.CritDamageBp = 20000;
        critical.Opponent.Fighters[1].Stats.CritResistanceBp = 100000;
        var criticalNext = ResolveOwnedAbility(critical, critical.Player.Hand.Single(), poisoned.Id);
        Check(criticalNext.Events.Single(e => e.Kind == BattleEventKind.DamageApplied).WasCritical,
            "Ability commands share the guaranteed-critical semantics of passive hit commands.");
        var area = poison.Clone(); var areaOwner = area.Player.Fighters[0];
        areaOwner.Definition.UltimateTargetScope = EffectTargetScope.AllEnemies;
        areaOwner.Definition.UltimateDamageAnimation = new DamageAttackDefinition { HitCount = 3 };
        var areaCard = area.Player.Hand.Single().Clone(); areaCard.TargetScope = EffectTargetScope.AllEnemies;
        var areaNext = ResolveOwnedAbility(area, areaCard, area.Opponent.Fighters[0].Id);
        var cleanHits = areaNext.Events.Where(e => e.Kind == BattleEventKind.DamageApplied && e.TargetId == area.Opponent.Fighters[0].Id).ToList();
        var poisonHits = areaNext.Events.Where(e => e.Kind == BattleEventKind.DamageApplied && e.TargetId == poisoned.Id).ToList();
        Check(cleanHits.Count == 3 && poisonHits.Count == 3 && poisonHits.Zip(cleanHits, (p, c) => p.Amount > c.Amount).All(v => v),
            "The sequence condition must be evaluated for every hit and every target of an area ultimate.");
        var owner = poison.Player.Fighters[0].Definition;
        Check(SkillEffectValidator.Validate(owner).Count == 0, "Conditional targeting and hit commands must validate.");
        var doc = StudioDocumentService.ImportCharacter(owner);
        var compiled = StudioCompiler.Compile(SnapshotJson.Deserialize<StudioDocument>(SnapshotJson.Serialize(doc)));
        Check(compiled.Success, "Ability command Studio compilation: " + string.Join("; ", compiled.Diagnostics.Select(d => d.Message)));
        Check(compiled.Success && compiled.Character.UltimateTiers[0].Effect.Sequence[0].Effect.Command.Amount == 3000 &&
            compiled.Character.UltimateTiers[0].Effect.TargetingRules.Count == 1, "Studio/JSON roundtrip must preserve ability ownership.");
        var invalid = owner.Clone(); invalid.UltimateTiers[0].Effect.Sequence[0].Timing = CardEffectTiming.AfterAction;
        Check(SkillEffectValidator.Validate(invalid).Count > 0, "A current-hit command must not silently run after damage.");
        invalid = owner.Clone(); invalid.UltimateTiers[0].Effect.Sequence[0].Effect.Command.Kind = PassiveCommandKind.ExecuteEffect;
        Check(SkillEffectValidator.Validate(invalid).Count > 0, "Calculation command steps must reject state-changing commands.");
        invalid = owner.Clone(); invalid.UltimateTiers[0].Effect.TargetingRules[0].Conditions.Add(new EffectConditionDefinition { Kind = EffectConditionKind.WasCritical });
        Check(SkillEffectValidator.Validate(invalid).Count > 0, "Target selection must reject damage outcomes that are not known yet.");
        invalid = owner.Clone(); invalid.UltimateTiers[0].Effect.TargetingRules[0].Conditions.Add(new EffectConditionDefinition {
            Kind = EffectConditionKind.TargetHasStatusTag, Tag = CombatTags.Poison });
        Check(SkillEffectValidator.Validate(invalid).Count > 0, "Selection guards must not depend on an unchosen operation target.");
    }
}
