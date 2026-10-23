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
using UnityEngine.UI;

/// <summary>Native-catalog animation stress checks, driven entirely by explicit presenter deltas.</summary>
public static class JadeScreenAnimationChecks
{
    private static int _assertions;
    private static void Check(bool value, string message)
    { _assertions++; if (!value) throw new InvalidOperationException(message); }
    private sealed class Routine
    {
        private readonly Stack<IEnumerator> _stack = new Stack<IEnumerator>();
        public int frames;
        public Routine(IEnumerator routine) { _stack.Push(routine); }
        public bool Advance(BattleEntityPresenter presenter, float delta = 1f / 60)
        {
            while (_stack.Count > 0)
            {
                var current = _stack.Peek();
                if (!current.MoveNext()) { _stack.Pop(); continue; }
                if (current.Current is IEnumerator nested) { _stack.Push(nested); continue; }
                presenter.Tick(delta); frames++;
                if (frames > 600) throw new InvalidOperationException("Entity animation did not release its playback gate.");
                return true;
            }
            return false;
        }
        public int Finish(BattleEntityPresenter presenter)
        { while (Advance(presenter)) { } return frames; }
    }
    private static JadeScreenVisualTimeline Find(GameObject root, string id)
    { return root.GetComponentsInChildren<JadeScreenVisualTimeline>(true).Single(t => t.transform.parent.name.EndsWith(" · " + id, StringComparison.Ordinal)); }
    private static void Fixed(Transform root, Vector3 position, Quaternion rotation, Vector3 scale)
    {
        Check((root.position - position).sqrMagnitude < .0000001f && Quaternion.Angle(root.rotation, rotation) < .001f &&
            (root.localScale - scale).sqrMagnitude < .0000001f, "An entity animation moved, turned or scaled the fixed placement root.");
    }
    private static BattleEvent Fact(BattleEntityInstance entity)
    { return new BattleEvent { EntityId = entity.Id, Entity = entity.Clone() }; }
    private static void NoEffects(JadeScreenVisualTimeline timeline)
    {
        Check(timeline.constructionRingRenderer == null || !timeline.constructionRingRenderer.enabled, "Construction ring remained visible in stable/removal pose.");
        Check(timeline.shardRenderers == null || timeline.shardRenderers.All(r => r == null || !r.enabled), "Owned fragments remained visible after the envelope.");
    }

    public static string Run()
    {
        _assertions = 0;
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var definitions = new[] { "xiangling", "fischl", "ningguang" }.Select(slug => CharacterObjectCatalogBuilder.CreateDefinition(
                AssetDatabase.LoadAssetAtPath<CharacterObject>("Assets/Project/Data/Character/Pre-Release_Phase/PR_Genshin-Impact/" + slug + ".asset"))).ToArray();
            var state = BattleEngine.Create("jade-animation-checks", definitions, null, definitions, null, 917);
            var root = new GameObject("Jade animation regression fixture");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
            var fighters = new Dictionary<string, GameObject>();
            foreach (var fighter in state.Player.Fighters.Concat(state.Opponent.Fighters))
            {
                var view = new GameObject(fighter.Id); view.transform.SetParent(root.transform, false);
                view.transform.position = new Vector3((fighter.FormationSlot - 1) * 5.42f, 0, fighter.Side == TeamSide.Player ? -5 : 5);
                fighters.Add(fighter.Id, view);
            }
            var stage = root.AddComponent<BattleStagePresenter>(); stage.Initialize(fighters, state);
            typeof(BattleStagePresenter).GetField("_camera", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, null);
            var presenter = stage.Entities; presenter.Sync(state);
            var screen = state.Entities.Single(e => e.Side == TeamSide.Player && e.Definition.Id == GenshinSummonKits.JadeScreenId);
            var enemy = state.Entities.Single(e => e.Side == TeamSide.Opponent && e.Definition.Id == GenshinSummonKits.JadeScreenId);
            var timeline = Find(root, screen.Id); var opponentTimeline = Find(root, enemy.Id);
            var entityRoot = timeline.transform.parent; var position = entityRoot.position; var rotation = entityRoot.rotation; var scale = entityRoot.localScale;
            var enemyRoot = opponentTimeline.transform.parent; var enemyPosition = enemyRoot.position; var enemyRotation = enemyRoot.rotation;
            Check(timeline.GetComponent<Animator>() == null || !timeline.GetComponent<Animator>().enabled, "Presenter-driven animation cannot have a second Animator clock.");
            NoEffects(timeline); NoEffects(opponentTimeline);

            var spawn = new Routine(presenter.Create(Fact(screen), state));
            for (var i = 0; i < 8; i++) { Check(spawn.Advance(presenter), "Spawn completed before assembly."); Fixed(entityRoot, position, rotation, scale); }
            Check(presenter.StateOf(screen.Id) == BattleEntityVisualState.Appearing, "Spawn must own the pose during early construction.");
            var architecture = timeline.GetComponentsInChildren<Renderer>(true).First(r => r.sharedMaterial != null && r.sharedMaterial.shader.name == "FightingAllstar/JadeScreenAnime");
            var entryProperties = new MaterialPropertyBlock(); architecture.GetPropertyBlock(entryProperties);
            Check(entryProperties.GetFloat("_Visibility") <= .0001f, "Architecture appeared before the timed gold construction burst.");
            var hit = Fact(screen); hit.TargetId = state.Player.Fighters[0].Id; hit.Entity.Capacity = screen.MaximumCapacity / 2;
            for (var i = 0; i < 25; i++)
            {
                hit.TargetId = state.Player.Fighters[i % 3].Id;
                Check(!presenter.Absorb(hit).MoveNext(), "Absorption yielded into the damage resolver.");
                Check(presenter.StateOf(screen.Id) == BattleEntityVisualState.Appearing, "A hit masked the active construction pose.");
            }
            Check(timeline.ActiveRippleCount == 3, "Rapid hits must retain exactly three bounded ripples.");
            architecture.GetPropertyBlock(entryProperties);
            Check(entryProperties.GetFloat("_Visibility") <= .0001f, "Absorption revealed architecture before its entry envelope.");
            var veil = timeline.GetComponentsInChildren<Renderer>(true).Single(r => r.sharedMaterial != null && r.sharedMaterial.shader.name == "FightingAllstar/JadeScreenVeil");
            var hitProperties = new MaterialPropertyBlock(); veil.GetPropertyBlock(hitProperties);
            var centers = new[] { hitProperties.GetVector("_HitPosition").x, hitProperties.GetVector("_HitPosition1").x, hitProperties.GetVector("_HitPosition2").x };
            Check(centers.Max() - centers.Min() > .5f, "Three protected formation positions did not map to distinct veil ripple UVs.");
            Check(Mathf.Abs(entityRoot.GetComponentsInChildren<Image>(true).Single(i => i.name == "Fill").fillAmount - .5f) < .01f, "Capacity fill did not update immediately.");
            while (spawn.Advance(presenter)) { Fixed(entityRoot, position, rotation, scale); Fixed(enemyRoot, enemyPosition, enemyRotation, enemyRoot.localScale); }
            Check(spawn.frames >= 60 && spawn.frames <= 90, "Spawn must finish near its authored 1.35 s stable pose without a VFX tail gate.");
            Check(presenter.StateOf(screen.Id) == BattleEntityVisualState.Idle && Mathf.Abs(timeline.RevealAmount - 1) < .0001f, "Completed spawn did not settle to fully revealed Idle.");
            NoEffects(timeline); Check(timeline.ActiveRippleCount == 0, "Old rapid-hit ripples did not retire.");

            // A terminal hit must not replace the removal pose or allocate another playback wait.
            var removalFact = Fact(screen); removalFact.EntityRemovalCause = BattleEntityRemovalCause.CapacityDepleted;
            var breaking = new Routine(presenter.Remove(removalFact)); Check(breaking.Advance(presenter), "Break must have a finite visual envelope.");
            for (var i = 0; i < 12; i++) Check(!presenter.Absorb(hit).MoveNext(), "A late hit blocked removal.");
            Check(presenter.StateOf(screen.Id) == BattleEntityVisualState.Breaking && timeline.ActiveRippleCount == 0, "Late absorption masked break or left live hit rings.");
            while (breaking.Advance(presenter)) if (entityRoot != null) Fixed(entityRoot, position, rotation, scale);
            Check(presenter.StateOf(screen.Id) == BattleEntityVisualState.Removed && !presenter.IsResolving, "Capacity break failed to release the view and action gates.");

            // Rebuilding/Skip cancels an entry coroutine and reconstructs a stable authored pose.
            presenter.Sync(state); timeline = Find(root, screen.Id);
            var interrupted = new Routine(presenter.Create(Fact(screen), state)); interrupted.Advance(presenter);
            presenter.CancelAndSync(state); interrupted.Finish(presenter); timeline = Find(root, screen.Id);
            Check(presenter.StateOf(screen.Id) == BattleEntityVisualState.Idle && timeline.RevealAmount == 1, "Skip did not restore a stable, visible screen."); NoEffects(timeline);
            foreach (var cause in new[] { BattleEntityRemovalCause.CapacityDepleted, BattleEntityRemovalCause.Expired })
            {
                var skippedRemovalFact = Fact(screen); skippedRemovalFact.EntityRemovalCause = cause;
                var skippedRemoval = new Routine(presenter.Remove(skippedRemovalFact));
                for (var i = 0; i < 4; i++) Check(skippedRemoval.Advance(presenter), "Removal must be active before Skip.");
                presenter.CancelAndSync(state); var rebuilt = Find(root, screen.Id); var liveCount = presenter.LiveCount;
                skippedRemoval.Finish(presenter);
                Check(rebuilt != null && ReferenceEquals(Find(root, screen.Id), rebuilt) && presenter.LiveCount == liveCount && presenter.StateOf(screen.Id) == BattleEntityVisualState.Idle,
                    "A stale " + cause + " removal coroutine released the rebuilt view sharing its entity ID.");
                NoEffects(rebuilt);
            }
            var reusedAction = Fact(screen); reusedAction.RootActionId = "skip-reused-action-id";
            new Routine(presenter.BeginAction(reusedAction, state)).Finish(presenter);
            var staleEnd = new Routine(presenter.EndAction(reusedAction)); staleEnd.Advance(presenter);
            presenter.CancelAndSync(state);
            var replayedBegin = new Routine(presenter.BeginAction(reusedAction, state)); replayedBegin.Advance(presenter);
            staleEnd.Finish(presenter);
            Check(presenter.IsResolving && presenter.StateOf(screen.Id) == BattleEntityVisualState.Acting,
                "A cancelled action completion cleared a new playback token sharing its action ID.");
            replayedBegin.Finish(presenter); new Routine(presenter.EndAction(reusedAction)).Finish(presenter);
            Check(!presenter.IsResolving, "Replayed action did not release its own completion gate.");
            timeline = Find(root, screen.Id);
            var ownerLoss = new Routine(presenter.Create(Fact(screen), state));
            for (var i = 0; i < 24; i++) ownerLoss.Advance(presenter);
            var partialPart = timeline.GetComponentsInChildren<Transform>(true).Single(t => t.name == "Rigid_Endcap_Left");
            var partialPosition = partialPart.localPosition; var partialRotation = partialPart.localRotation;
            var ownerFact = Fact(screen); ownerFact.EntityRemovalCause = BattleEntityRemovalCause.OwnerDefeated;
            var quietRemoval = new Routine(presenter.Remove(ownerFact)); quietRemoval.Advance(presenter);
            Check((partialPart.localPosition - partialPosition).sqrMagnitude < .0000001f && Quaternion.Angle(partialPart.localRotation, partialRotation) < .001f,
                "Owner loss snapped partially visible construction into the settled removal pose.");
            var despawnFrames = quietRemoval.Finish(presenter); ownerLoss.Finish(presenter);
            Check(despawnFrames > 0 && despawnFrames < 90 && presenter.StateOf(screen.Id) == BattleEntityVisualState.Removed, "Owner loss did not cancel entry and finish a quiet finite despawn.");

            presenter.Sync(state); timeline = Find(root, screen.Id);
            var replacementEntry = new Routine(presenter.Create(Fact(screen), state)); replacementEntry.Advance(presenter);
            var replacement = GenshinSummonKits.CreateJadeScreen(); replacement.Id = "check.animated-team-front"; replacement.Duration = 3;
            var next = BattleEntitySystem.CreateOrReplace(state, state.Player.Fighters[0], replacement); presenter.Sync(state); replacementEntry.Finish(presenter);
            Check(presenter.StateOf(screen.Id) == BattleEntityVisualState.Removed && presenter.StateOf(next.Id) == BattleEntityVisualState.Idle, "Slot replacement failed to cancel old construction and leave one new front occupant.");
            Check(root.GetComponentsInChildren<TextMesh>(true).Length == 0 && root.GetComponentsInChildren<Text>(true).Length == 0, "Summon animation added overhead text.");
            presenter.Tick(float.NaN); presenter.Tick(float.PositiveInfinity); presenter.Tick(-1);
            presenter.Clear(); Check(presenter.LiveCount == 0 && !presenter.IsResolving, "Scene exit left entity visuals or action gates behind.");
            return "PASS: " + _assertions + " assertions; native animated catalog, fixed roots on both teams, entry and stable reveal, three bounded rapid-hit ripples, zero-yield absorption, immediate capacity fill, break, owner loss, Skip during entry/break/despawn, replacement, invalid deltas and scene cleanup. Frames: spawn=" + spawn.frames + ", despawn=" + despawnFrames + ".";
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
}
