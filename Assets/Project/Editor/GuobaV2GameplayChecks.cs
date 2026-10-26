using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Presentation.Combat;
using FightingAllstar.Presentation.Content;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Checks the deployed Guoba catalog through the actual battle presenter, without saving assets or scenes.</summary>
public static class GuobaV2GameplayChecks
{
    private const string Art = "Assets/Project/Art/Summons/GuobaV2/";
    private const string HeadPath = "Guoba_Rig/Root/Pelvis/Spine/Chest/Neck/Head";
    private static int _assertions;

    private static void Check(bool value, string message)
    { _assertions++; if (!value) throw new InvalidOperationException(message); }

    private sealed class Routine
    {
        private readonly Stack<IEnumerator> _stack = new Stack<IEnumerator>();
        public int frames;
        public Routine(IEnumerator routine) { _stack.Push(routine); }
        public bool Advance(BattleEntityPresenter presenter)
        {
            while (_stack.Count > 0)
            {
                var current = _stack.Peek();
                if (!current.MoveNext()) { _stack.Pop(); continue; }
                var nested = current.Current as IEnumerator;
                if (nested != null) { _stack.Push(nested); continue; }
                presenter.Tick(1f / 60); frames++;
                if (frames > 600) throw new InvalidOperationException("Guoba playback did not release its gate within 600 simulated frames.");
                return true;
            }
            return false;
        }
        public int Finish(BattleEntityPresenter presenter)
        { while (Advance(presenter)) { } return frames; }
    }

    private static BattleEvent Fact(BattleEntityInstance entity, string action = null)
    { return new BattleEvent { EntityId = entity.Id, Entity = entity.Clone(), RootActionId = action }; }

    private static Transform Model(GameObject fixture, string id)
    {
        return fixture.GetComponentsInChildren<Transform>(true).Single(t => t.name == "Model" && t.parent != null &&
            t.parent.name.EndsWith(" · " + id, StringComparison.Ordinal));
    }

    private static Transform Named(Transform model, string name)
    { return model.GetComponentsInChildren<Transform>(true).Single(t => t.name == name); }

    private static void Fixed(Transform root, Vector3 position, Quaternion rotation, Vector3 scale)
    {
        Check(Vector3.Distance(root.position, position) < .0001f && Quaternion.Angle(root.rotation, rotation) < .001f &&
            Vector3.Distance(root.localScale, scale) < .0001f, "Guoba animation changed the fixed battle placement root.");
    }

    private static void StableModel(Transform model)
    {
        Check(model.GetComponentsInChildren<Animator>(true).All(a => !a.enabled && !a.applyRootMotion),
            "The battle presenter must be the only animation clock.");
        var preview = Named(model, "FirePreview");
        Check(!preview.gameObject.activeInHierarchy, "The review fire preview must remain inactive in combat.");
        var emit = Named(model, "Emit");
        Check(emit.parent != null && emit.parent.name == "FireSocket", "Combat Emit must follow the animated head socket.");
        Check(emit.position.y > model.parent.position.y + .2f, "The fire emitter fell to the placement root or below the floor.");
        var activeParticles = model.GetComponentsInChildren<ParticleSystem>(true).Where(p => p.gameObject.activeInHierarchy).ToArray();
        Check(activeParticles.Length == 1 && activeParticles[0].name == "Entity visual effects" && activeParticles[0].transform.parent == emit,
            "Combat must have exactly one active presenter-owned fire emitter per Guoba.");
        Check(model.localScale.x > 0 && model.localScale.y > 0 && model.localScale.z > 0,
            "Opposing Guoba must face through rotation, without mirrored scale.");
    }

    public static string Run()
    {
        _assertions = 0;
        Check(!Application.isPlaying, "Run GuobaV2GameplayChecks in Edit Mode so the fixture uses explicit animation deltas.");
        var catalog = Resources.Load<BattleEntityPresentationCatalog>("BattleEntityPresentationCatalog");
        var profile = catalog != null ? catalog.Find(GenshinSummonKits.GuobaId) : null;
        Check(profile != null && AssetDatabase.GetAssetPath(profile.prefab) == Art + "Prefabs/GuobaV2_Combat.prefab",
            "The live Guoba catalog does not resolve the new combat prefab variant.");
        var clips = new[] { profile.spawn, profile.idle, profile.attack, profile.despawn };
        var names = new[] { "Guoba_Summon", "Guoba_Idle", "Guoba_Attack", "Guoba_Despawn" };
        var durations = new[] { 1f, 2f, 1.5f, .6f };
        for (var i = 0; i < clips.Length; i++)
        {
            Check(clips[i] != null && AssetDatabase.GetAssetPath(clips[i]) == Art + "Animations/" + names[i] + ".anim",
                "The catalog retained a legacy " + names[i] + " clip.");
            Check(Mathf.Abs(clips[i].length - durations[i]) < .001f, names[i] + " has an unexpected authored duration.");
            Check(AnimationUtility.GetAnimationEvents(clips[i]).Length == 0, names[i] + " must use the presenter's event hook without animation-event receivers.");
        }
        Check(Mathf.Abs(profile.emitTime - .48f) < .0001f && profile.emitTime < profile.attack.length,
            "Guoba's attack emission gate must match the authored 0.48 s forward breath pose.");
        Check(Mathf.Abs(Mathf.DeltaAngle(profile.modelYaw, 180)) < .001f && profile.modelScale > 0 && profile.groundToFormation,
            "The new model must retain the approved battle orientation and scale.");
        var previousScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        // Use an unsaved additive scene so the floor collider participates in
        // the same physics queries as production placement (preview scenes do not).
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        BattleEntityPresenter presenter = null;
        try
        {
            var character = CharacterObjectCatalogBuilder.CreateDefinition(AssetDatabase.LoadAssetAtPath<CharacterObject>(
                "Assets/Project/Data/Character/Pre-Release_Phase/PR_Genshin-Impact/xiangling.asset"));
            var state = BattleEngine.Create("guoba-v2-gameplay-checks", new[] { character }, null, new[] { character }, null, 917);
            var fixture = new GameObject("Guoba V2 gameplay regression fixture");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(fixture, scene);
            var fighters = new Dictionary<string, GameObject>();
            foreach (var fighter in state.Player.Fighters.Concat(state.Opponent.Fighters))
            {
                var view = new GameObject(fighter.Id); view.transform.SetParent(fixture.transform, false);
                var floor = fighter.Side == TeamSide.Player ? .4f : .7f;
                view.transform.position = new Vector3(-3, floor + 1.5f, fighter.Side == TeamSide.Player ? -4 : 4);
                // Reproduce a fighter whose mesh pivot needs a vertical correction.
                for (var slot = 0; slot < 3; slot++)
                {
                    var anchor = new GameObject((fighter.Side == TeamSide.Player ? "CharHeroPosition" : "EnemyHeroPosition") + (slot + 1));
                    anchor.transform.SetParent(fixture.transform, false);
                    anchor.transform.position = new Vector3((slot - 1) * 3, floor + slot * .2f, view.transform.position.z);
                }
                fighters.Add(fighter.Id, view);
            }
            var stage = fixture.AddComponent<BattleStagePresenter>(); stage.Initialize(fighters, state);
            // Prevent fixture disposal from restoring a camera that belongs to the open scene.
            typeof(BattleStagePresenter).GetField("_camera", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, null);
            typeof(BattleStagePresenter).GetField("_arenaCenter", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, Vector3.zero);
            foreach (var owner in state.Player.Fighters.Concat(state.Opponent.Fighters))
                foreach (var summonProfile in new[] { profile, catalog.Find(GenshinSummonKits.OzId) })
                {
                    var forward = owner.Side == TeamSide.Player ? Vector3.forward : Vector3.back;
                    Check(summonProfile != null && stage.TryEntityPlacement(owner, summonProfile, out var summonPlacement) &&
                        Vector3.Dot(summonPlacement.rotation * Vector3.forward, forward) > .9999f,
                        "Owner summons including Oz must face the enemy team's straight formation axis from outer slots.");
                }
            // A newly promoted owner was absent from the initial active roster.
            var promoted = state.Player.Fighters[0].Clone();
            promoted.Id = "Player:reserve-ground-check"; promoted.FormationSlot = 1; promoted.IsReserve = false;
            var promotedView = new GameObject(promoted.Id); promotedView.transform.SetParent(fixture.transform, false);
            promotedView.transform.position = new Vector3(0, 2.1f, -4); fighters.Add(promoted.Id, promotedView);
            stage.RememberPose(promoted.Id);
            Check(stage.TryEntityPlacement(promoted, profile, out var promotedPlacement) &&
                Mathf.Abs(promotedPlacement.position.y + profile.presentationBounds.min.y * profile.modelScale - .6f) < .0001f,
                "A promoted reserve owner must use its current slot's floor instead of its raised pivot.");
            var floorSurface = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floorSurface.name = "Physical floor below raised formation marker";
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(floorSurface, scene);
            floorSurface.transform.position = new Vector3(promotedPlacement.position.x, .05f, promotedPlacement.position.z);
            floorSurface.transform.localScale = new Vector3(1, .2f, 1);
            Physics.SyncTransforms();
            Check(stage.TryEntityPlacement(promoted, profile, out var surfacePlacement) &&
                Mathf.Abs(surfacePlacement.position.y + profile.presentationBounds.min.y * profile.modelScale - .15f) < .0001f,
                "Guoba must contact the physical floor when the authored marker floats above it.");
            UnityEngine.Object.DestroyImmediate(floorSurface); Physics.SyncTransforms();
            presenter = stage.Entities;
            var player = BattleEntitySystem.CreateOrReplace(state, state.Player.Fighters[0], GenshinSummonKits.CreateGuoba());
            var opponent = BattleEntitySystem.CreateOrReplace(state, state.Opponent.Fighters[0], GenshinSummonKits.CreateGuoba());
            presenter.Sync(state);
            Check(presenter.LiveCount == 2, "Both teams must obtain a native Guoba presentation.");
            var spawnFrames = new List<int>(); var attackFrames = new List<int>();
            foreach (var entity in new[] { player, opponent })
            {
                var model = Model(fixture, entity.Id); var placement = model.parent;
                var position = placement.position; var rotation = placement.rotation; var scale = placement.localScale;
                var floorY = entity.Side == TeamSide.Player ? .4f : .7f;
                Check(Mathf.Abs(placement.position.y + profile.presentationBounds.min.y * profile.modelScale - floorY) < .0001f,
                    "Guoba inherited the raised owner pivot instead of resting on the formation floor.");
                Check(Vector3.Dot(placement.forward, entity.Side == TeamSide.Player ? Vector3.forward : Vector3.back) > .9999f,
                    "A summon in an outer slot turned sideways instead of facing straight toward the enemy team.");
                Check(Mathf.Abs(Vector3.Dot(placement.position - fighters[entity.OwnerFighterId].transform.position, placement.forward) - profile.placementOffset.z) < .0001f,
                    "Guoba's forward offset was reduced by an inward turn from the owner's outer formation slot.");
                var boneRoot = model.Find("Guoba_Rig/Root"); var head = model.Find(HeadPath);
                Check(boneRoot != null && head != null, "The combat prefab lost the expected exported rig hierarchy.");
                var rootRest = boneRoot.localPosition; var rootScale = boneRoot.localScale;
                var restingHead = head.localRotation; var restingY = boneRoot.position.y;
                StableModel(model);
                var emit = Named(model, "Emit");
                Check(Vector3.Dot(Vector3.ProjectOnPlane(emit.forward, Vector3.up).normalized, placement.forward) > .8f,
                    "The head fire socket faces away from the opposing team.");

                var spawn = new Routine(presenter.Create(Fact(entity), state));
                for (var i = 0; i < 8; i++) Check(spawn.Advance(presenter), "Summon ended before its airborne arc.");
                Check(boneRoot.position.y > restingY + .1f, "Presenter sampling did not move the exported summon Root bone into the air.");
                Check(presenter.StateOf(entity.Id) == BattleEntityVisualState.Appearing, "Summon did not own its visible pose.");
                while (spawn.Advance(presenter)) Fixed(placement, position, rotation, scale);
                Check(presenter.StateOf(entity.Id) == BattleEntityVisualState.Idle && Vector3.Distance(boneRoot.localPosition, rootRest) < .0001f &&
                    Vector3.Distance(boneRoot.localScale, rootScale) < .0001f, "Summon did not restore its resting root pose when returning to Idle.");
                spawnFrames.Add(spawn.frames);

                var attack = Fact(entity, "guoba-v2-attack-" + entity.Side);
                var windup = new Routine(presenter.BeginAction(attack, state)); windup.Finish(presenter);
                Check(windup.frames > 0 && windup.frames < 60 && presenter.IsResolving && presenter.StateOf(entity.Id) == BattleEntityVisualState.Acting,
                    "Attack did not wait for its emission gate while retaining the action completion gate.");
                Check(Quaternion.Angle(head.localRotation, restingHead) > 2f,
                    "Presenter sampling did not animate the exported Head bone into the forward breath pose.");
                StableModel(model);
                var runtimeEmitter = model.GetComponentsInChildren<ParticleSystem>(true).Single(p => p.name == "Entity visual effects");
                var target = fighters[state.OtherTeam(entity.Side).Fighters[0].Id].transform.position + Vector3.up;
                Check(Vector3.Dot(runtimeEmitter.transform.forward, (target - emit.position).normalized) > .999f,
                    "Attack particles did not aim from the animated socket towards the enemy formation.");
                var recovery = new Routine(presenter.EndAction(attack));
                while (recovery.Advance(presenter)) Fixed(placement, position, rotation, scale);
                Check(!presenter.IsResolving && presenter.StateOf(entity.Id) == BattleEntityVisualState.Idle,
                    "Attack completion failed to release its battle action gate.");
                Check(Vector3.Distance(boneRoot.localPosition, rootRest) < .0001f && Vector3.Distance(boneRoot.localScale, rootScale) < .0001f &&
                    Quaternion.Angle(head.localRotation, restingHead) < 1.5f, "Attack-to-idle sampling retained an attack or removal transform.");
                Check(Named(model, "FirePreview").localScale.sqrMagnitude < .000001f,
                    "Idle did not reset the review-only fire scale curves.");
                StableModel(model); attackFrames.Add(windup.frames + recovery.frames);
            }
            var playerModel = Model(fixture, player.Id); var opponentModel = Model(fixture, opponent.Id);
            Check(Vector3.Dot(playerModel.parent.forward, opponentModel.parent.forward) < -.99f,
                "Player and opponent Guoba must face opposite ways into the arena.");
            Check(fixture.GetComponentsInChildren<TextMesh>(true).Length == 0 && fixture.GetComponentsInChildren<Canvas>(true).Length == 0,
                "Guoba integration introduced overhead text or a capacity bar.");

            var cancelledFact = Fact(player, "guoba-v2-cancelled-action");
            new Routine(presenter.BeginAction(cancelledFact, state)).Finish(presenter);
            presenter.CancelAndSync(state); new Routine(presenter.EndAction(cancelledFact)).Finish(presenter);
            Check(!presenter.IsResolving && presenter.StateOf(player.Id) == BattleEntityVisualState.Idle,
                "Skip/rebuild retained an attack completion gate.");
            StableModel(Model(fixture, player.Id)); StableModel(Model(fixture, opponent.Id));
            var entry = new Routine(presenter.Create(Fact(player), state)); entry.Advance(presenter);
            presenter.CancelAndSync(state); var rebuilt = Model(fixture, player.Id); entry.Finish(presenter);
            Check(rebuilt == Model(fixture, player.Id) && presenter.StateOf(player.Id) == BattleEntityVisualState.Idle,
                "A cancelled entry coroutine changed the rebuilt Guoba view.");
            var removalFact = Fact(player); removalFact.EntityRemovalCause = BattleEntityRemovalCause.Expired;
            var staleRemoval = new Routine(presenter.Remove(removalFact));
            for (var i = 0; i < 3; i++) Check(staleRemoval.Advance(presenter), "Despawn must have a finite visible envelope before Skip.");
            presenter.CancelAndSync(state); rebuilt = Model(fixture, player.Id); staleRemoval.Finish(presenter);
            Check(rebuilt == Model(fixture, player.Id) && presenter.LiveCount == 2 && presenter.StateOf(player.Id) == BattleEntityVisualState.Idle,
                "A stale removal coroutine released the rebuilt Guoba sharing the same entity ID.");
            presenter.Tick(float.NaN); presenter.Tick(float.PositiveInfinity); presenter.Tick(-1);
            foreach (var entity in new[] { player, opponent })
            {
                StableModel(Model(fixture, entity.Id));
                var fact = Fact(entity); fact.EntityRemovalCause = entity.Side == TeamSide.Player
                    ? BattleEntityRemovalCause.Expired : BattleEntityRemovalCause.OwnerDefeated;
                var removal = new Routine(presenter.Remove(fact)); var frames = removal.Finish(presenter);
                Check(frames > 0 && frames < 90 && presenter.StateOf(entity.Id) == BattleEntityVisualState.Removed,
                    "Expiry/owner removal failed to finish the authored Guoba despawn.");
            }
            presenter.Clear();
            Check(presenter.LiveCount == 0 && !presenter.IsResolving, "Fixture cleanup retained views or action gates.");
            return "PASS: " + _assertions + " assertions; deployed Guoba V2 catalog and clips, both-team spawn/attack bone sampling, fixed placement and facing, " +
                "one animated head emitter, no duplicate preview fire, attack/idle reset, event-free clips, Skip/rebuild and finite expiry/owner removal. " +
                "Simulated frames: summons=" + string.Join(",", spawnFrames) + "; attacks=" + string.Join(",", attackFrames) + ".";
        }
        finally
        {
            if (presenter != null) presenter.Clear();
            UnityEngine.SceneManagement.SceneManager.SetActiveScene(previousScene);
            EditorSceneManager.CloseScene(scene, true);
        }
    }
}
