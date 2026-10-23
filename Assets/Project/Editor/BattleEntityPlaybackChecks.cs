using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Presentation.Combat;
using FightingAllstar.Presentation.Content;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class BattleEntityPlaybackChecks
{
    private static void Check(bool value,string message) { if(!value) throw new InvalidOperationException(message); }
    private static int Drain(IEnumerator routine,BattleEntityPresenter presenter)
    {
        var stack=new Stack<IEnumerator>();stack.Push(routine);var frames=0;
        while(stack.Count>0)
        {
            var current=stack.Peek();
            if(!current.MoveNext()) { stack.Pop();continue; }
            if(current.Current is IEnumerator nested) {stack.Push(nested);continue;}
            presenter.Tick(1f/60);if(++frames>600)throw new InvalidOperationException("Summon playback did not finish within 600 simulated frames.");
        }
        return frames;
    }
    public static string Run()
    {
        var scene=EditorSceneManager.NewPreviewScene();
        try
        {
            var character=CharacterObjectCatalogBuilder.CreateDefinition(AssetDatabase.LoadAssetAtPath<CharacterObject>("Assets/Project/Data/Character/Pre-Release_Phase/PR_Genshin-Impact/xiangling.asset"));
            var state=BattleEngine.Create("presentation-checks",new[]{character},null,new[]{character},null,917);
            var root=new GameObject("Summon regression fixture");UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root,scene);
            var views=new Dictionary<string,GameObject>();
            foreach(var fighter in state.Player.Fighters.Concat(state.Opponent.Fighters))
            {
                var obj=new GameObject(fighter.Id);obj.transform.SetParent(root.transform);obj.transform.position=new Vector3(0,0,fighter.Side==TeamSide.Player?-4:4);views.Add(fighter.Id,obj);
            }
            var stage=root.AddComponent<BattleStagePresenter>();stage.Initialize(views,state);var presenter=stage.Entities;
            typeof(BattleStagePresenter).GetField("_camera",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(stage,null);
            var entity=BattleEntitySystem.CreateOrReplace(state,state.Player.Fighters[0],GenshinSummonKits.CreateGuoba());presenter.Sync(state);
            Func<string,BattleEvent> fact=id=>new BattleEvent{EntityId=entity.Id,Entity=entity.Clone(),RootActionId=id};
            Check(root.GetComponentsInChildren<TextMesh>(true).Length==0,"Summons must have no overhead text, including fallback models.");
            Check(root.GetComponentsInChildren<Canvas>(true).Length==0,"Guoba must have no capacity bar.");
            var windup=Drain(presenter.BeginAction(fact("outer"),state),presenter);
            Drain(presenter.BeginAction(fact("inner"),state),presenter);
            var completion=Drain(presenter.EndAction(fact("outer")),presenter);
            Drain(presenter.EndAction(fact("inner")),presenter);
            Check(!presenter.IsResolving && presenter.StateOf(entity.Id)==BattleEntityVisualState.Idle,"Interleaved action envelopes must return to Idle.");
            Check(windup>0&&completion>0,"Real clips must wait for windup and recovery.");
            var screen=BattleEntitySystem.CreateOrReplace(state,state.Player.Fighters[0],GenshinSummonKits.CreateJadeScreen());presenter.Sync(state);
            var absorb=new BattleEvent{EntityId=screen.Id,Entity=screen.Clone()};absorb.Entity.Capacity=screen.MaximumCapacity/2;
            var absorptionFrames=Drain(presenter.Absorb(absorb),presenter);
            Check(absorptionFrames==0,"Absorption must not block the damage stream.");
            var fill=root.GetComponentsInChildren<Image>(true).Single(i=>i.name=="Fill");
            Check(Mathf.Abs(fill.fillAmount-.5f)<.01f&&!fill.raycastTarget,"Shared capacity must show a passive half-filled image.");
            presenter.Tick(1);Check(presenter.StateOf(screen.Id)==BattleEntityVisualState.Idle,"Absorb overlays must retire automatically.");
            Drain(presenter.BeginAction(fact("cancelled"),state),presenter);presenter.CancelAndSync(state);
            Drain(presenter.EndAction(fact("cancelled")),presenter);Check(!presenter.IsResolving,"Skip/rebuild must clear all action waits.");
            Drain(presenter.BeginAction(fact("death"),state),presenter);
            Drain(presenter.Remove(new BattleEvent{EntityId=entity.Id,EntityRemovalCause=BattleEntityRemovalCause.OwnerDefeated}),presenter);
            Drain(presenter.EndAction(fact("death")),presenter);Check(!presenter.IsResolving,"Owner removal must release a pending action.");
            Check(root.GetComponentsInChildren<TextMesh>(true).Length==0,"All summon views must remain text free.");
            foreach(var definition in new[]{GenshinSummonKits.CreateOz(),new BattleEntityDefinition{Id="check.missing-presentation",Duration=2}})
            {
                var extra=BattleEntitySystem.CreateOrReplace(state,state.Player.Fighters[0],definition);presenter.Sync(state);
                var action=new BattleEvent{EntityId=extra.Id,Entity=extra.Clone(),RootActionId=extra.Id+":attack"};
                Drain(presenter.BeginAction(action,state),presenter);Drain(presenter.EndAction(action),presenter);
                Check(!presenter.IsResolving,"Oz and missing-clip fallback must finish their action waits.");
            }
            Check(root.GetComponentsInChildren<TextMesh>(true).Length==0,"Missing-art fallback must not add text.");
            var result="PASS: interleaved completion clocks, windup/recovery gates, nonblocking absorption, capacity fill, Skip/rebuild, owner removal, and no text. Frames: windup="+windup+", recovery="+completion+", absorption="+absorptionFrames;
            presenter.Clear();return result;
        }
        finally {EditorSceneManager.ClosePreviewScene(scene);}
    }
}
