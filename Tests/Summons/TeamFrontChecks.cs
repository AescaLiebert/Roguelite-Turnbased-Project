using System;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;

internal static partial class Program
{
    private static BattleEntityDefinition FrontDefinition(string id, int duration = 2)
    {
        var definition = GenshinSummonKits.CreateJadeScreen();
        definition.Id = id;
        definition.Duration = duration;
        // Any ally would qualify for this fixture's depletion reward, making unwanted rewards observable.
        definition.DepletedTargets.TraitId = null;
        return definition;
    }

    private static void TeamFrontChecks()
    {
        CanonicalEntityMarkerChecks();
        Check(GenshinSummonKits.CreateJadeScreen().Placement == BattleEntityPlacement.TeamFrontFixed &&
            GenshinSummonKits.CreateOz().Placement == BattleEntityPlacement.OwnerFormationFollow &&
            GenshinSummonKits.CreateGuoba().Placement == BattleEntityPlacement.OwnerRelativeFixed,
            "Character content must author authoritative placement: shared screen, following Oz, fixed Guoba.");
        var legacy = SnapshotJson.Deserialize<BattleEntityDefinition>("{\"Id\":\"legacy.summon\",\"Duration\":2}");
        Check(legacy.Placement == BattleEntityPlacement.OwnerRelativeFixed && legacy.Validate().Count == 0,
            "Legacy definitions without placement keep independent owner-relative placement.");

        var state = Start(allies: 2);
        var owner = state.Player.Fighters[0];
        var secondOwner = state.Player.Fighters[1];
        var ordinary = BattleEntitySystem.CreateOrReplace(state, owner, Definition("front.ordinary"));
        var followingDefinition = Definition("front.following");
        followingDefinition.Placement = BattleEntityPlacement.OwnerFormationFollow;
        var following = BattleEntitySystem.CreateOrReplace(state, owner, followingDefinition);
        var otherSide = BattleEntitySystem.CreateOrReplace(state, state.Opponent.Fighters[0], FrontDefinition("front.enemy"));
        var initial = BattleEntitySystem.CreateOrReplace(state, owner, FrontDefinition("front.initial"));
        initial.Capacity = 23;
        owner.Statuses.Instances.Single(s => s.InstanceId == initial.MarkerStatusInstanceId).RemainingDuration = 1;
        var before = state.Clone();
        var firstEvent = state.Events.Count;
        var rng = state.RngState; var draws = state.RngDrawCount;
        secondOwner.Stats.MaxHealth = 15000;
        var replacement = BattleEntitySystem.CreateOrReplace(state, secondOwner, FrontDefinition("front.replacement", 3), "replace-front");
        Check(state.Entities.Count == 4 && !state.Entities.Contains(initial) && state.Entities.Contains(replacement),
            "A different definition from a different allied owner must occupy the same single team-front slot.");
        Check(state.Entities.Contains(otherSide) && state.Entities.Contains(ordinary) && state.Entities.Contains(following),
            "Shared-slot replacement preserves the opposing front entity and ordinary allied summons.");
        Check(!owner.Statuses.Instances.Any(s => s.InstanceId == initial.MarkerStatusInstanceId) &&
            secondOwner.Statuses.Instances.Count(s => s.InstanceId == replacement.MarkerStatusInstanceId) == 1,
            "Replacement removes the old owner's locked marker and installs exactly one marker on the new owner.");
        Check(replacement.Capacity == 3000 && replacement.MaximumCapacity == 3000 &&
            secondOwner.Statuses.Instances.Single(s => s.InstanceId == replacement.MarkerStatusInstanceId).RemainingDuration == 3,
            "Replacement starts with the new caster's full capacity and authored duration, not the old remainder.");
        var removal = state.Events.Skip(firstEvent).Single(e => e.Kind == BattleEventKind.EntityRemoved);
        var creation = state.Events.Skip(firstEvent).Single(e => e.Kind == BattleEventKind.EntityCreated);
        Check(removal.EntityId == initial.Id && removal.EntityRemovalCause == BattleEntityRemovalCause.Replaced &&
            removal.Id < creation.Id && removal.RootActionId == "replace-front" && creation.RootActionId == "replace-front",
            "Replacement emits an explicit Replaced removal before creation with the same action provenance.");
        Check(state.Player.Fighters.All(f => !f.Statuses.Instances.Any(s =>
                s.RecipeId == "fighter.pre-release.ningguang.status.jade-screen-geo-damage")) &&
            !state.Events.Skip(firstEvent).Any(e => e.StatusRecipeId == "fighter.pre-release.ningguang.status.jade-screen-geo-damage"),
            "Displacement must not grant the capacity-depletion reward.");
        Check(state.RngState == rng && state.RngDrawCount == draws, "Slot ownership changes must not consume combat RNG.");
        foreach (var fact in state.Events.Skip(firstEvent)) BattlePlaybackState.Apply(before, fact);
        Check(Json(before.Entities) == Json(state.Entities), "Replacement facts reconstruct the exact entity registry.");
        foreach (var fighter in state.Player.Fighters.Concat(state.Opponent.Fighters))
            Check(Json(before.Team(fighter.Side).FindFighter(fighter.Id).Statuses.Instances) == Json(fighter.Statuses.Instances),
                "Replacement facts reconstruct both owners' structural marker lists.");
        BattleEntitySystem.ValidateSnapshot(before);
        var copied = Copy(state);
        Check(copied.Entities.Single(e => e.Id == replacement.Id).Definition.Placement == BattleEntityPlacement.TeamFrontFixed,
            "JSON preserves the authoritative team-front placement mode.");
        foreach (var side in new[] { TeamSide.Player, TeamSide.Opponent })
        {
            var view = BattleProjectionBuilder.Build(state, side, "front-view");
            Check(view.Entities.Single(e => e.EntityId == replacement.Id).Placement == "TeamFrontFixed" &&
                view.Entities.Single(e => e.EntityId == following.Id).Placement == "OwnerFormationFollow" &&
                view.Entities.Single(e => e.EntityId == ordinary.Id).Placement == "OwnerRelativeFixed",
                "Public projection exposes placement for every mode to either team.");
            Check(view.Events.Single(e => e.Kind == BattleEventKind.EntityRemoved.ToString() && e.EntityId == initial.Id)
                    .Entity.Placement == "TeamFrontFixed",
                "Historical removal projection preserves the displaced entity's placement mode.");
        }
        copied.Entities.Single(e => e.Id == following.Id).Definition.Placement = BattleEntityPlacement.OwnerRelativeFixed;
        Check(following.Definition.Placement == BattleEntityPlacement.OwnerFormationFollow,
            "Cloned entity placement definitions remain detached from authority.");

        // No capacity is required to reserve the slot, and category does not define slot membership.
        var visualFront = Definition("front.nonabsorbing");
        visualFront.Placement = BattleEntityPlacement.TeamFrontFixed;
        var nonabsorbing = BattleEntitySystem.CreateOrReplace(state, owner, visualFront);
        Check(nonabsorbing.MaximumCapacity == 0 && !state.Entities.Contains(replacement) &&
            state.Entities.Count(e => e.Side == TeamSide.Player && e.Definition.Placement == BattleEntityPlacement.TeamFrontFixed) == 1,
            "A nonabsorbing Summon also displaces a GeoConstruct when it reserves the team-front slot.");
        var recast = BattleEntitySystem.CreateOrReplace(state, owner, visualFront);
        Check(recast.Id != nonabsorbing.Id && !state.Entities.Contains(nonabsorbing) && state.Entities.Count == 4,
            "A same-owner recast refreshes the single slot without duplicate identities or double removal.");
        var ordinaryConstruct = BattleEntitySystem.CreateOrReplace(state, secondOwner, Definition("front.independent-construct", true));
        Check(state.Entities.Contains(recast) && state.Entities.Contains(ordinaryConstruct),
            "GeoConstruct category alone never claims or evicts the team-front slot.");

        var invalid = visualFront.Clone(); invalid.Placement = (BattleEntityPlacement)999;
        Check(invalid.Validate().Count > 0, "Unknown placement enum values must fail content validation.");
        var unchanged = Json(state);
        var threw = false;
        try { BattleEntitySystem.CreateOrReplace(state, secondOwner, invalid); }
        catch (InvalidOperationException) { threw = true; }
        Check(threw && Json(state) == unchanged, "Invalid replacement content cannot evict or mutate the existing slot.");
        Check(BattleEntitySystem.CreateOrReplace(state, secondOwner.Clone(), visualFront) == null && Json(state) == unchanged,
            "A detached caster cannot evict a live team-front occupant.");
        secondOwner.Health = 0; unchanged = Json(state);
        Check(BattleEntitySystem.CreateOrReplace(state, secondOwner, visualFront) == null && Json(state) == unchanged,
            "A pending defeated caster cannot evict a live team-front occupant.");
        secondOwner.Health = secondOwner.Stats.MaxHealth;

        var malformed = state.Clone();
        malformed.Entities.Single(e => e.Id == ordinaryConstruct.Id).Definition.Placement = BattleEntityPlacement.TeamFrontFixed;
        RejectSnapshot(malformed, "Snapshots cannot retain two same-side team-front occupants even with different owners or definitions.");
        Check(!BattleEngine.TryResolvePlan(malformed, new TurnPlan { RequestId = "duplicate-front", ExpectedRevision = malformed.Revision },
                out var rejected, out var error) && rejected == null && error.Contains("Invalid entity snapshot"),
            "The authoritative plan boundary also rejects duplicate team-front slots.");
        malformed = state.Clone();
        malformed.Entities[0].Definition.Placement = (BattleEntityPlacement)(-1);
        RejectSnapshot(malformed, "Persisted unknown placement values must fail snapshot validation.");
        BattleEntitySystem.ValidateSnapshot(state);

        var sameDefinitionState = Start(allies: 2);
        var sameDefinition = FrontDefinition("front.same-definition");
        var firstCaster = sameDefinitionState.Player.Fighters[0];
        var secondCaster = sameDefinitionState.Player.Fighters[1];
        var former = BattleEntitySystem.CreateOrReplace(sameDefinitionState, firstCaster, sameDefinition);
        var latter = BattleEntitySystem.CreateOrReplace(sameDefinitionState, secondCaster, sameDefinition);
        Check(sameDefinitionState.Entities.Count == 1 && latter.OwnerFighterId == secondCaster.Id &&
            firstCaster.Statuses.Instances.All(s => s.EntityInstanceId != former.Id),
            "Casting the same front definition from a second ally also transfers the single slot and cleans its old marker.");
        firstCaster.IsAlive = false; firstCaster.Health = 0;
        unchanged = Json(sameDefinitionState);
        Check(BattleEntitySystem.CreateOrReplace(sameDefinitionState, firstCaster, sameDefinition) == null &&
            Json(sameDefinitionState) == unchanged, "A defeated caster cannot displace the active shared entity.");
        sameDefinitionState.Phase = BattlePhase.Complete;
        unchanged = Json(sameDefinitionState);
        Check(BattleEntitySystem.CreateOrReplace(sameDefinitionState, secondCaster, sameDefinition) == null &&
            Json(sameDefinitionState) == unchanged, "A completed battle rejects replacement without side effects.");
    }

    private static void CanonicalEntityMarkerChecks()
    {
        foreach (var prefix in new[] { "status.debuff.", "status.disable.", "status.decrease." })
        {
            var state = Start(); var owner = state.Player.Fighters[0];
            var immunity = new StatusRecipeDefinition { Id = "front.immunity", DebuffImmunity = true };
            StatusSystem.Apply(owner, owner.Id, owner.Side, immunity, "front:immunity", null, 0, duration: 2);
            var stance = new StatusRecipeDefinition { Id = "front.stance", Behavior = StatusBehavior.Stance };
            StatusSystem.Apply(owner, owner.Id, owner.Side, stance, "front:stance", null, 0, duration: 2);
            var former = BattleEntitySystem.CreateOrReplace(state, owner, FrontDefinition("front.predecessor"));
            var definition = FrontDefinition(prefix + "opaque-entity-name");
            definition.MarkerRecipe.Tags.Add(CombatTags.Shock);
            definition.MarkerRecipe.Tags.Add(CombatTags.Poison);
            definition.MarkerRecipe.Tags.Add(CombatTags.Bleed);
            definition.MarkerRecipe.Tags.Add(CombatTags.Stance);
            definition.MarkerRecipe.Tags.Add(CombatTags.Stun);
            definition.MarkerRecipe.Tags.Add(CombatTags.Paralyze);
            var entity = BattleEntitySystem.CreateOrReplace(state, owner, definition);
            Check(entity != null && state.Entities.Count == 1 && !state.Entities.Contains(former),
                "Opaque entity name " + prefix + " must not reject its canonical grey marker after evicting the shared predecessor.");
            var marker = owner.Statuses.Instances.Single(s => s.EntityInstanceId == entity.Id);
            Check(marker.Recipe.Polarity == StatusPolarity.Buff && marker.Recipe.Color == StatusColor.Grey &&
                marker.Recipe.Behavior == StatusBehavior.None && marker.Recipe.PeriodicDamage == null,
                "Structural identity must suppress name and copied-tag status category inference.");
            Check(owner.Statuses.Instances.Any(s => s.InstanceId == "front:stance"),
                "Stun-like metadata on a structural marker cannot purge the caster's stance.");
            var stun = new StatusRecipeDefinition { Id = "front.actual-stun", Polarity = StatusPolarity.Neutral };
            stun.Tags.Add(CombatTags.Stun);
            StatusSystem.Apply(owner, "hostile", TeamSide.Opponent, stun, "front:stun", null, 0, duration: 2);
            Check(!owner.Statuses.Instances.Any(s => s.InstanceId == "front:stance") &&
                owner.Statuses.Instances.Any(s => s.EntityInstanceId == entity.Id),
                "Ordinary stun still purges stances while stance-like metadata cannot make a structural marker removable.");
            marker.Snapshot.TriggeringHealthDamage = 1000;
            Check(StandardDotRules.CoefficientFor(marker.Recipe) == 0 &&
                owner.Statuses.CollectTicks(StatusTickTiming.TargetTurnEnd).Count == 0,
                "DOT-like marker tags must never become damaging periodic status payloads.");
            BattleEntitySystem.ValidateSnapshot(Copy(state));
            var ordinary = new StatusRecipeDefinition { Id = prefix + "ordinary-debuff", Tags = new System.Collections.Generic.List<string> { CombatTags.Shock } };
            var blocked = StatusSystem.Apply(owner, "hostile", TeamSide.Opponent, ordinary, "front:blocked", null, 0, duration: 2);
            Check(!blocked.Accepted && ordinary.Polarity == StatusPolarity.Debuff,
                "Ordinary named debuffs retain normalization and immunity checks.");
            StandardDotRules.Normalize(ordinary);
            Check((ordinary.Behavior & StatusBehavior.DamageOverTime) != 0 && ordinary.PeriodicDamage != null,
                "Ordinary statuses retain database-owned DOT normalization.");
            var malformed = state.Clone();
            malformed.Player.Fighters[0].Statuses.Instances.Single(s => s.EntityInstanceId == entity.Id).Recipe.PeriodicDamage =
                new PeriodicDamageDefinition { Timing = StatusTickTiming.TargetTurnEnd, CoefficientBp = 10000 };
            RejectSnapshot(malformed, "A persisted structural marker cannot conceal a periodic damage payload.");
        }
        var forged = new StatusRecipeDefinition { Id = "forged-marker", StructuralEntityMarker = true };
        Check(EffectRecipeValidator.Validate(new[] { forged }, null).Count > 0,
            "Ordinary status databases must reject authored structural markers.");
        var character = Character("front-forged-status");
        character.Skills[0].Ranks[0].Effect = new EffectDefinition { Kind = EffectKind.ApplyStatus, StatusRecipe = forged };
        Check(AbilityVariantValidator.Validate(character).Count > 0,
            "Ordinary ApplyStatus effects cannot author structural markers to bypass status normalization.");
        var inlineOperation = new CardEffectOperationDefinition { Id = "forged-inline", Kind = CardEffectOperationKind.ApplyStatus,
            Status = new StatusApplicationRecipe { StatusRecipeId = "ordinary", InlineRecipe = forged } };
        var card = new CardEffectRecipeDefinition { Id = "forged-card" };
        card.Operations.Add(inlineOperation);
        Check(EffectRecipeValidator.Validate(new[] { new StatusRecipeDefinition { Id = "ordinary" } }, new[] { card })
                .Any(error => error.Contains("structural markers")),
            "Database card operations must reject forged structural inline statuses independently of reference validity.");
        var passive = new PassiveDefinition { Id = "forged-passive" };
        passive.Reactions.Add(new PassiveReactionDefinition { Id = "forged-reaction", ExecutionVersion = 1,
            Trigger = PassiveEventKind.BattleStarted, Commands = new System.Collections.Generic.List<PassiveCommandDefinition> {
                new PassiveCommandDefinition { Kind = PassiveCommandKind.ExecuteEffect, Effect = inlineOperation } } });
        Check(PassiveRuleValidator.Validate(passive).Any(error => error.Contains("structural markers")),
            "Passive ExecuteEffect commands must reject forged structural inline statuses.");

        var collisionState = Start(); var collisionOwner = collisionState.Player.Fighters[0];
        var ordinaryMarkerName = new StatusRecipeDefinition { Id = "front.collision.marker", Stacking = StatusStackingPolicy.ReplaceAlways };
        StatusSystem.Apply(collisionOwner, collisionOwner.Id, collisionOwner.Side, ordinaryMarkerName, "ordinary:same-name", null, 0, duration: 2);
        var prior = BattleEntitySystem.CreateOrReplace(collisionState, collisionOwner, FrontDefinition("front.prior"));
        var actual = BattleEntitySystem.CreateOrReplace(collisionState, collisionOwner, FrontDefinition("front.collision"));
        Check(collisionState.Entities.Count == 1 && !collisionState.Entities.Contains(prior) &&
            collisionOwner.Statuses.Instances.Any(s => s.InstanceId == "ordinary:same-name" && !s.Recipe.StructuralEntityMarker) &&
            collisionOwner.Statuses.Instances.Any(s => s.InstanceId == actual.MarkerStatusInstanceId && s.EntityInstanceId == actual.Id),
            "An ordinary status with the same recipe and source cannot be adopted as a structural marker or orphan the new slot occupant.");
        StatusSystem.Apply(collisionOwner, collisionOwner.Id, collisionOwner.Side, ordinaryMarkerName, "ordinary:refresh", null, 0, duration: 2);
        Check(collisionOwner.Statuses.Instances.Count(s => s.EntityInstanceId == actual.Id && s.Recipe.StructuralEntityMarker) == 1 &&
            BattleEntitySystem.IsAvailable(collisionState, actual),
            "Ordinary ApplyStatus refresh cannot overwrite the structural marker with a matching recipe name.");
        BattleEntitySystem.ValidateSnapshot(Copy(collisionState));
    }
}
