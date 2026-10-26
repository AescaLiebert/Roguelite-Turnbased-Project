using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Combat.AI;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;

internal static partial class Program
{
    private static CharacterDefinition NativeKazuya()
    {
        const string prefix = "Assets/Project/Data/Character/Pre-Release_Phase/PR_Tekken/kazuya-mishima";
        var kit = ReadAsset<CharacterDefinition>(prefix + ".asset", "studioMetadataJson");
        kit.Passive = ReadAsset<PassiveDefinition>(prefix + "_Passive.asset", "studioDefinitionJson");
        kit.Skills = new List<SkillDefinition> { ReadAsset<SkillDefinition>(prefix + "_skilldata1.asset", "studioDefinitionJson"),
            ReadAsset<SkillDefinition>(prefix + "_skilldata2.asset", "studioDefinitionJson") };
        kit.UltimateTiers = ReadAsset<List<UltimateTierDefinition>>(prefix + "_ultdata1.asset", "studioDefinitionJson");
        return kit;
    }

    private static CharacterDefinition KazuyaFixture(CharacterDefinition kit, int hits = 1)
    {
        kit = kit.Clone(); kit.AttributeId = "attribute.speed";
        kit.BaseStats = new StatBlock { MaxHealth = 10000, Attack = 900, Defense = 100 };
        kit.StatGrowth = new CharacterStatGrowth();
        foreach (var skill in kit.Skills)
        {
            skill.Category = CardCategory.Attack; skill.TargetScope = EffectTargetScope.SelectedEnemy;
            skill.DamageAnimation = new DamageAttackDefinition { HitCount = hits };
            foreach (var rank in skill.Ranks) rank.Effect = KazuyaAttack(hits);
        }
        kit.UltimateCategory = CardCategory.Attack; kit.UltimateTargetScope = EffectTargetScope.SelectedEnemy;
        kit.UltimateDamageAnimation = new DamageAttackDefinition { HitCount = hits };
        foreach (var tier in kit.UltimateTiers) { tier.Category = CardCategory.Attack; tier.Effect = KazuyaAttack(hits); }
        return kit;
    }

    private static EffectDefinition KazuyaAttack(int hits) => new EffectDefinition {
        Kind = EffectKind.Damage, Target = EffectTargetScope.SelectedEnemy, Scaling = StatScaling.Attack,
        CoefficientBp = 10000, DamageProfile = new DamageProfileDefinition { BypassDefense = true },
        Attack = new DamageAttackDefinition { HitCount = hits } };

    private static BattleState KazuyaBattle(TeamSide first = TeamSide.Opponent, int hits = 3, int health = 10000)
    {
        var ally = KazuyaFixture(Character("tekken-ally")); ally.TraitIds.Add("trait.tekken");
        return BattleEngine.Create("kazuya-passive", new[] { KazuyaFixture(NativeKazuya()), ally,
            KazuyaFixture(Character("other-series")) }, null,
            new[] { KazuyaFixture(Character("kazuya-enemy"), hits), KazuyaFixture(Character("enemy-ally")) },
            null, 917, first, playerHealth: new[] { health, 10000, 10000 });
    }

    private static BattleState KazuyaPlay(BattleState state, bool ultimate = false, CardCategory category = CardCategory.Attack)
    {
        var team = state.Team(state.ActingSide); var actor = team.Fighters[0];
        var skill = actor.Definition.Skills.First();
        if (!ultimate) skill.Category = category;
        var card = new CardState { Id = "kazuya-test-" + state.Revision, OwnerFighterId = actor.Id,
            SkillId = skill.Id, Rank = 1, Kind = ultimate ? CardKind.Ultimate : CardKind.Skill,
            Category = ultimate ? CardCategory.Ultimate : category, EffectCategory = category,
            TargetScope = EffectTargetScope.SelectedEnemy };
        if (ultimate) actor.PowerGauge = 5;
        team.Hand.Clear(); team.Hand.Add(card);
        var plan = new TurnPlan { RequestId = "kazuya-plan-" + state.Revision, ExpectedRevision = state.Revision,
            Actions = new List<PlannedAction> { new PlannedAction { CardId = card.Id,
                TargetFighterId = state.Team(state.ActingSide == TeamSide.Player ? TeamSide.Opponent : TeamSide.Player).Fighters[0].Id } } };
        Check(BattleEngine.TryResolvePlan(state, plan, out var next, out var error), error ?? "Kazuya card resolves.");
        return next;
    }

    private static BattleState ArmedKazuya()
    {
        var state = KazuyaBattle(); state.Player.Fighters[0].Health = 3700;
        var before = state.Clone(); var first = state.Events.Count;
        state = KazuyaPlay(state);
        var kazuya = state.Player.Fighters[0];
        Check(kazuya.Health == 3400, "The first hit crosses below 30%; remaining hits are blocked immediately. Actual=" + kazuya.Health);
        Check(StatusSystem.Count(kazuya, recipeId: KazuyaPassive.InvincibleId) == 1, "The crossing hit grants Invincible. Actual=" +
            string.Join(",", kazuya.Statuses.Instances.Select(s => s.RecipeId + ":" + s.StackCount + ":" + s.RemainingDuration)) + " events=" +
            string.Join(";", state.Events.Skip(first).Where(e => e.Kind == BattleEventKind.StatusApplied || e.Kind == BattleEventKind.StatusRemoved || e.Kind == BattleEventKind.TurnStarted || e.Kind == BattleEventKind.TurnEnded).Select(e => e.Kind + ":" + e.SourceId + ":" + e.TargetId + ":" + e.Message + ":" +
                string.Join(",", (e.StatusesAfter ?? new List<StatusInstance>()).Select(s => s.RecipeId + "/" + s.Recipe.DurationClock + "/" + s.RemainingDuration)))));
        Check(state.Events.Skip(first).Count(e => e.Kind == BattleEventKind.AttackEvaded && e.TargetId == kazuya.Id && e.Message == "Invincible") == 2,
            "Both remaining hits display Invincible through existing evade feedback.");
        Check(CharacterPassiveRuntime.Counter(kazuya, KazuyaPassive.RecoveryKey) == 1, "The same trigger arms the next-attack heal.");
        Check(!state.Events.Skip(first).Any(e => e.Kind == BattleEventKind.HealApplied && e.TargetId == kazuya.Id), "Activation itself does not heal.");
        foreach (var evt in state.Events.Skip(first)) BattlePlaybackState.Apply(before, evt);
        Check(before.Player.Fighters[0].Health == kazuya.Health && CombatPolicySystem.IsDamageImmune(before.Player.Fighters[0]),
            "Battle playback reconstructs threshold damage and Invincible.");
        return state;
    }

    private static void KazuyaPassiveChecks()
    {
        var native = NativeKazuya();
        Check(native.Passive.Reactions.Any(r => r.Id == KazuyaPassive.ProtectionId && r.ExecutionVersion == 1 &&
            r.Trigger == PassiveEventKind.DamageResolved), "Saved native Kazuya has the executable threshold trigger.");
        Check(native.Passive.Reactions.Any(r => r.Id.EndsWith(".rage-art")), "The existing unrelated Rage Art clause is retained.");
        var document = ReadAsset<StudioDocument>("Assets/Project/Data/Character/Pre-Release_Phase/PR_Tekken/kazuya-mishima.asset", "studioAuthoringJson");
        document.LegacyCharacter = native.Clone(); document.AuthoredCharacter = StudioPassiveEditing.RemoveGenerated(native, document);
        var compiled = StudioCompiler.Compile(document);
        Check(compiled.Success, "Saved Kazuya Studio graph compiles: " + string.Join(";", compiled.Diagnostics.Select(d => d.Message)));
        Check(Json(native.Skills) == Json(compiled.Character.Skills) && Json(native.UltimateTiers) == Json(compiled.Character.UltimateTiers),
            "Studio recompile preserves Kazuya's skills and ultimate.");

        var state = KazuyaBattle(TeamSide.Player); var kazuya = state.Player.Fighters[0];
        foreach (var i in new[] { 0, 1 })
        {
            var stats = StatusSystem.GetEffectiveStats(state.Player.Fighters[i]);
            Check(stats.Attack == 1080 && stats.Defense == 120 && stats.MaxHealth == 12000, "Tekken teammates and Kazuya gain +20% Basic Stats.");
        }
        Check(StatusSystem.GetEffectiveStats(state.Player.Fighters[2]).MaxHealth == 10000, "Other series do not receive the Tekken aura.");
        kazuya.IsReserve = true; CharacterPassiveRuntime.Refresh(state);
        Check(StatusSystem.GetEffectiveStats(state.Player.Fighters[1]).MaxHealth == 10000, "Kazuya's on-field aura stops in reserve.");
        kazuya.IsReserve = false; CharacterPassiveRuntime.Refresh(state);
        state = KazuyaPlay(state);
        Check(CharacterPassiveRuntime.Counter(state.Player.Fighters[0], KazuyaPassive.RecoveryKey) == 0 &&
            !state.Events.Any(e => e.Kind == BattleEventKind.HealApplied), "An attack before activation cannot consume the heal.");
        kazuya = state.Player.Fighters[0]; kazuya.Health = 3600;
        CharacterPassiveRuntime.NotifyDamageResolved(state, state.Opponent.Fighters[0], kazuya, 1, "boundary");
        Check(!CombatPolicySystem.IsDamageImmune(kazuya), "Exactly 30% HP does not activate the passive.");
        kazuya.Health = 3599;
        CharacterPassiveRuntime.NotifyDamageResolved(state, state.Opponent.Fighters[0], kazuya, 1, "below-boundary");
        Check(CombatPolicySystem.IsDamageImmune(kazuya), "Strictly below 30% HP activates it. HP=" + kazuya.Health +
            "/" + StatusSystem.GetEffectiveStats(kazuya).MaxHealth + " used=" + CharacterPassiveRuntime.Counter(kazuya, KazuyaPassive.UsedKey) +
            " statuses=" + string.Join(",", kazuya.Statuses.Instances.Select(s => s.RecipeId)) + " events=" +
            string.Join("; ", state.Events.TakeLast(8).Select(e => e.Kind + ":" + e.TargetId + ":" + e.Message)));

        state = ArmedKazuya(); kazuya = state.Player.Fighters[0]; kazuya.Shield = 500;
        foreach (DamageFamily family in Enum.GetValues(typeof(DamageFamily)))
        foreach (var bypass in new[] { false, true })
        {
            var damage = Contact(state, state.Opponent.Fighters[0], kazuya, 1000000, new DamagePolicy {
                Family = family, CannotCrit = true, CannotBlock = true, BypassShield = bypass, BypassDefense = bypass,
                BypassResistance = bypass, BypassGenericReduction = bypass, BypassIncomingCap = bypass,
                BypassFatalSave = bypass, BypassSurviveAtOne = bypass, BypassConstruct = bypass });
            Check(damage.CalculatedDamage == 0 && damage.HealthLost == 0 && damage.ShieldLost == 0 && !damage.Executed,
                "Invincible blocks all damage families even with bypass profiles: " + family);
            Check(kazuya.Health == 3400 && kazuya.Shield == 500, "Invincible preserves HP and shield: " + family);
        }
        Check(Contact(state, kazuya, state.Opponent.Fighters[0], 100).HealthLost > 0,
            "The shared immunity check does not protect fighters without Invincible.");
        CharacterPassiveRuntime.EmitFact(state, new PassiveFact { Kind = PassiveEventKind.AfterAction,
            ActorId = kazuya.Id, CardOrigin = true, CardCategory = CardCategory.Buff, RootActionId = "non-attack" });
        Check(CharacterPassiveRuntime.Counter(kazuya, KazuyaPassive.RecoveryKey) == 1, "Non-attack cards leave the pending heal armed.");

        // An actual ultimate also takes the evade path before elemental application or damage.
        state.ActingSide = TeamSide.Opponent;
        var ultimateStart = state.Events.Count; state = KazuyaPlay(state, ultimate: true);
        Check(state.Player.Fighters[0].Health == 3400 && state.Events.Skip(ultimateStart).Any(e =>
            e.Kind == BattleEventKind.AttackEvaded && e.Message == "Invincible"), "An ultimate cannot bypass Invincible.");

        state = ArmedKazuya(); state.ActingSide = TeamSide.Opponent;
        state.Player.Fighters[0].Shield = 500;
        state.Opponent.Fighters[0].Definition.Passive.Reactions.Add(new PassiveReactionDefinition {
            Id = "test-additional-packet", ExecutionVersion = 1, Trigger = PassiveEventKind.BeforeAction,
            ActorRelation = PassiveRelation.Self, TargetRelation = PassiveRelation.Enemies, CardOriginOnly = true,
            Commands = new List<PassiveCommandDefinition> { new PassiveCommandDefinition {
                Kind = PassiveCommandKind.ExecuteEffect, Effect = new CardEffectOperationDefinition {
                    Id = "test-additional-damage", Kind = CardEffectOperationKind.Damage, Target = EffectTargetScope.TriggerTarget,
                    Damage = new DamageEffectRecipe { Family = DamageFamily.Additional, Scaling = StatScaling.Fixed,
                        FixedAmount = 100000, CannotCrit = true, CannotBlock = true } } } } });
        var additionalStart = state.Events.Count; state = KazuyaPlay(state);
        Check(state.Events.Skip(additionalStart).Any(e => e.Kind == BattleEventKind.DamageApplied &&
            e.DamageFamily == DamageFamily.Additional && e.Amount == 0 && e.WasDamageImmune), "An actual generated Additional packet resolves for zero and suppresses damage feedback.");
        var projected = BattleProjectionBuilder.Build(state, TeamSide.Player, "immune-feedback");
        var additional = state.Events.Skip(additionalStart).First(e => e.Kind == BattleEventKind.DamageApplied && e.DamageFamily == DamageFamily.Additional);
        Check(projected.Events.Single(e => e.EventId == additional.Id).WasDamageImmune,
            "The immutable projection preserves immunity feedback without showing zero damage or hit reactions.");
        Check(state.Player.Fighters[0].Health == 3400 && state.Player.Fighters[0].Shield == 500,
            "The generated Additional packet consumes neither HP nor shield.");

        foreach (var category in new[] { CardCategory.Attack, CardCategory.AttackDebuff })
        foreach (var ultimate in new[] { false, true })
        {
            state = ArmedKazuya(); var first = state.Events.Count;
            state = KazuyaPlay(state, ultimate, category);
            var heals = state.Events.Skip(first).Where(e => e.Kind == BattleEventKind.HealApplied && e.TargetId == state.Player.Fighters[0].Id).ToList();
            Check(heals.Count == 1 && heals[0].Amount == 3600 && state.Player.Fighters[0].Health == 7000,
                "The next attack heals 30% own Max HP exactly once, including ultimates and attack-debuff cards.");
            Check(CharacterPassiveRuntime.Counter(state.Player.Fighters[0], KazuyaPassive.RecoveryKey) == 0, "The heal consumes readiness.");
        }

        state = ArmedKazuya(); kazuya = state.Player.Fighters[0];
        StatusSystem.Apply(kazuya, state.Opponent.Fighters[0].Id, TeamSide.Opponent,
            new StatusRecipeDefinition { Id = "kazuya-test-dot", Behavior = StatusBehavior.DamageOverTime,
                Polarity = StatusPolarity.Debuff, DefaultDuration = 3, PeriodicDamage = new PeriodicDamageDefinition {
                    FixedAmount = 1000, Scaling = StatusSnapshotScaling.Fixed } }, "kazuya-dot-instance", "dot", 1);
        var dotStart = state.Events.Count; state = Pass(state);
        Check(state.Events.Skip(dotStart).Any(e => e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.DamageOverTime && e.Amount == 0),
            "An actual existing DOT ticks for zero while Invincible is active.");
        Check(!CombatPolicySystem.IsDamageImmune(state.Player.Fighters[0]), "Invincible expires at the end of the next owner turn.");
        Check(CharacterPassiveRuntime.Counter(state.Player.Fighters[0], KazuyaPassive.RecoveryKey) == 1, "Passing and immunity expiry do not consume the pending heal.");
        state = Pass(state); state = KazuyaPlay(state);
        Check(CharacterPassiveRuntime.Counter(state.Player.Fighters[0], KazuyaPassive.RecoveryKey) == 0 &&
            state.Events.Any(e => e.Kind == BattleEventKind.HealApplied && e.Amount == 3600), "The next attack still heals after immunity expires.");
        state.Player.Fighters[0].Statuses.Instances.Clear();
        state.Player.Fighters[0].Health = 3400;
        foreach (var copy in new[] { state.Clone(), Copy(state), AiPlanningObservation.Create(state) })
        {
            var fighter = copy.Player.Fighters[0];
            CharacterPassiveRuntime.NotifyDamageResolved(copy, copy.Opponent.Fighters[0], fighter, 1, "repeat");
            Check(!CombatPolicySystem.IsDamageImmune(fighter), "Used protection cannot reactivate after clone, JSON or AI observation.");
            copy.ActingSide = TeamSide.Player; var start = copy.Events.Count;
            var next = KazuyaPlay(copy);
            Check(!next.Events.Skip(start).Any(e => e.Kind == BattleEventKind.HealApplied), "The one-time heal cannot repeat after persistence or planning copies.");
        }
        state = KazuyaBattle(health: 2000);
        Check(CombatPolicySystem.IsDamageImmune(state.Player.Fighters[0]), "Starting the battle below 30% arms protection immediately.");
        state = KazuyaBattle(TeamSide.Player); kazuya = state.Player.Fighters[0]; kazuya.Health = 3700;
        StatusSystem.Apply(kazuya, state.Opponent.Fighters[0].Id, TeamSide.Opponent,
            new StatusRecipeDefinition { Id = "threshold-dot", Behavior = StatusBehavior.DamageOverTime,
                Polarity = StatusPolarity.Debuff, DefaultDuration = 2, PeriodicDamage = new PeriodicDamageDefinition {
                    FixedAmount = 200, Scaling = StatusSnapshotScaling.Fixed } }, "threshold-dot-instance", "threshold-dot", 1);
        state = Pass(state);
        Check(state.Player.Fighters[0].Health == 3500 && CombatPolicySystem.IsDamageImmune(state.Player.Fighters[0]),
            "DOT crossing below 30% also immediately triggers protection.");
        state = KazuyaBattle(); kazuya = state.Player.Fighters[0]; kazuya.IsReserve = true; kazuya.Health = 3400;
        CharacterPassiveRuntime.EmitFact(state, new PassiveFact { Kind = PassiveEventKind.ReserveEntered, ActorId = kazuya.Id });
        Check(!CombatPolicySystem.IsDamageImmune(kazuya), "Reserve Kazuya cannot activate his on-field passive.");
        kazuya.IsReserve = false;
        CharacterPassiveRuntime.EmitFact(state, new PassiveFact { Kind = PassiveEventKind.ReserveEntered, ActorId = kazuya.Id });
        Check(CombatPolicySystem.IsDamageImmune(kazuya), "Entering the field while below 30% activates the passive.");
        state = KazuyaBattle(); kazuya = state.Player.Fighters[0]; kazuya.Health = 0;
        CharacterPassiveRuntime.NotifyDamageResolved(state, state.Opponent.Fighters[0], kazuya, 10000, "lethal");
        Check(!CombatPolicySystem.IsDamageImmune(kazuya), "The passive does not revive an already lethal hit.");
    }
}
