using System;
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

public static class TeamFrontEntityPlacementChecks
{
    private static void Check(bool condition,string message) {if(!condition)throw new InvalidOperationException(message);}
    public static string Run()
    {
        var scene=EditorSceneManager.NewPreviewScene();
        try
        {
            var definitions=new[]{"xiangling","fischl","ningguang"}.Select(slug=>CharacterObjectCatalogBuilder.CreateDefinition(
                AssetDatabase.LoadAssetAtPath<CharacterObject>("Assets/Project/Data/Character/Pre-Release_Phase/PR_Genshin-Impact/"+slug+".asset"))).ToArray();
            var state=BattleEngine.Create("team-front-placement",definitions,null,definitions,null,917);
            var root=new GameObject("Team front placement fixture");UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root,scene);
            var views=new Dictionary<string,GameObject>();var xs=new[]{-3.63f,1.96f,7.21f};
            foreach(var side in new[]{TeamSide.Player,TeamSide.Opponent})
                for(var slot=0;slot<3;slot++)
                {
                    var anchor=new GameObject((side==TeamSide.Player?"CharHeroPosition":"EnemyHeroPosition")+(slot+1));
                    anchor.transform.SetParent(root.transform,false);anchor.transform.position=new Vector3(xs[slot],0,side==TeamSide.Player?-5:5);
                    var fighter=state.Team(side).Fighters[slot];var view=new GameObject(fighter.Id);view.transform.SetParent(root.transform,false);
                    view.transform.position=anchor.transform.position;views.Add(fighter.Id,view);
                }
            var stage=root.AddComponent<BattleStagePresenter>();stage.Initialize(views,state);
            // A preview must not restore/reframe the main scene's camera when disposed.
            typeof(BattleStagePresenter).GetField("_camera",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(stage,null);
            // Exercise the deployed Core DLL and real presentation catalog together. Rebuilding
            // while the displaced screen is acting must cancel its wait and leave one team slot.
            var priorScreen=state.Entities.Single(e=>e.Side==TeamSide.Player);
            BattleEntitySystem.CreateOrReplace(state,state.Player.Fighters[0],GenshinSummonKits.CreateGuoba());
            BattleEntitySystem.CreateOrReplace(state,state.Player.Fighters[1],GenshinSummonKits.CreateOz());
            stage.Entities.Sync(state);
            var activeFact=new BattleEvent{EntityId=priorScreen.Id,Entity=priorScreen.Clone(),RootActionId="replace-active-screen"};
            Check(stage.Entities.BeginAction(activeFact,state).MoveNext()&&stage.Entities.IsResolving,"Screen action must start before the replacement fixture.");
            var newDefinition=GenshinSummonKits.CreateJadeScreen();newDefinition.Id="check.team-front-nonabsorbing";
            newDefinition.Category=BattleEntityCategory.Summon;newDefinition.CapacityCoefficientBp=0;newDefinition.Duration=3;newDefinition.DepletedStatus=null;
            var replacement=BattleEntitySystem.CreateOrReplace(state,state.Player.Fighters[0],newDefinition,"replace-active-screen");
            stage.Entities.Sync(state);
            Check(stage.Entities.LiveCount==4&&stage.Entities.StateOf(priorScreen.Id)==BattleEntityVisualState.Removed,"Replacing a different owner's construct with a summon keeps only the new view and preserves Oz, Guoba and enemy screen.");
            Check(!stage.Entities.IsResolving&&!stage.Entities.EndAction(activeFact).MoveNext(),"Replacing a screen must release pending action waits.");
            Check(state.Entities.Count(e=>e.Side==TeamSide.Player&&e.Definition.Placement==BattleEntityPlacement.TeamFrontFixed)==1&&BattleEntitySystem.IsAvailable(state,replacement),"Deployed native battle must contain one valid allied front occupant.");
            Check(root.GetComponentsInChildren<UnityEngine.UI.Image>().Count(i=>i.name=="Fill")==1&&root.GetComponentsInChildren<TextMesh>(true).Length==0,"Only the enemy's absorbing screen retains a capacity fill; entities have no overhead text.");
            BattleEntitySystem.ValidateSnapshot(state);
            var profile=ScriptableObject.CreateInstance<BattleEntityPresentationProfile>();
            try
            {
                profile.placement=BattleEntityPlacement.TeamFrontFixed;profile.placementOffset=Vector3.one*999;
                foreach(var side in new[]{TeamSide.Player,TeamSide.Opponent})
                {
                    Check(stage.TryTeamFrontPlacement(side,out var expected,out var width),"Team frame must exist.");
                    Check(Mathf.Abs(width-13.44f)<.001f,"Fixed span must cover all three authored slots plus slot extents and margins.");
                    Check(Vector3.Distance(expected.position,new Vector3(1.79f,0,side==TeamSide.Player?-3.65f:3.65f))<.001f,"Team front must be centered independently of owner.");
                    foreach(var owner in state.Team(side).Fighters)
                    {
                        Check(stage.TryEntityPlacement(owner,profile,out var pose,BattleEntityPlacement.TeamFrontFixed),"Every owner can use the team slot.");
                        Check(Vector3.Distance(pose.position,expected.position)<.0001f&&Quaternion.Angle(pose.rotation,expected.rotation)<.001f,"All three owner positions must resolve identically.");
                        views[owner.Id].transform.SetPositionAndRotation(new Vector3(50,0,80),Quaternion.Euler(0,71,0));
                        stage.RememberPose(owner.Id);owner.IsReserve=true;owner.IsAlive=false;
                        Check(stage.TryEntityPlacement(owner,profile,out var after,BattleEntityPlacement.TeamFrontFixed)&&Vector3.Distance(after.position,expected.position)<.0001f&&Quaternion.Angle(after.rotation,expected.rotation)<.001f,"Lunges, death and reserve changes cannot move/turn the fixed team slot.");
                    }
                }
                stage.TryTeamFrontPlacement(TeamSide.Player,out var player,out _);stage.TryTeamFrontPlacement(TeamSide.Opponent,out var opponent,out _);
                Check(Vector3.Dot(player.rotation*Vector3.forward,opponent.rotation*Vector3.forward)<-.999f,"Opposing screens must face each other without negative scale.");
                // A rotated authored arena with only one known active slot must infer the
                // vacant slots along the anchor's right axis, ignoring named legacy slots/reserves.
                state=BattleEngine.Create("rotated-team-front",definitions,null,definitions,null,918);
                var customAnchors=new Dictionary<TeamSide,BattleTeamFrontAnchor>();
                foreach(var side in new[]{TeamSide.Player,TeamSide.Opponent})
                {
                    var sign=side==TeamSide.Player?1f:-1f;
                    var anchorObject=new GameObject(side+" authored front");anchorObject.transform.SetParent(root.transform,false);
                    anchorObject.transform.SetPositionAndRotation(new Vector3(-3.65f*sign,0,-5.42f),Quaternion.Euler(0,90*sign,0));
                    var custom=anchorObject.AddComponent<BattleTeamFrontAnchor>();custom.side=side;custom.missingSlotSpacing=5.42f;
                    customAnchors.Add(side,custom);
                    for(var i=0;i<3;i++)
                    {
                        var fighter=state.Team(side).Fighters[i];fighter.IsReserve=i>0;
                        views[fighter.Id].transform.position=i==0?new Vector3(-5*sign,0,side==TeamSide.Player?0:-10.84f):new Vector3(500,30,900);
                        if(i==0)custom.activeSlots[0]=views[fighter.Id].transform;
                    }
                }
                stage.Initialize(views,state);typeof(BattleStagePresenter).GetField("_camera",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(stage,null);
                foreach(var side in new[]{TeamSide.Player,TeamSide.Opponent})
                {
                    var custom=customAnchors[side];
                    Check(stage.TryTeamFrontPlacement(side,out var authoredPose,out var span),"Authored team frame must exist.");
                    Check(Mathf.Abs(span-13.44f)<.001f,"Rotated sparse formation must retain all three slots and exclude reserve outliers.");
                    Check(Vector3.Distance(authoredPose.position,custom.transform.position)<.001f&&Quaternion.Angle(authoredPose.rotation,custom.transform.rotation)<.001f,"Authored front transform defines exact location and facing.");
                    custom.transform.SetPositionAndRotation(Vector3.one*999,Quaternion.identity);
                    foreach(var owner in state.Team(side).Fighters)
                        Check(stage.TryEntityPlacement(owner,profile,out var pose,BattleEntityPlacement.TeamFrontFixed)&&Vector3.Distance(pose.position,authoredPose.position)<.001f&&Quaternion.Angle(pose.rotation,authoredPose.rotation)<.001f,"Captured authored pose must remain fixed for every owner.");
                }
                var result=new {status="PASS",ownersChecked=12,usableWidth=13.44f,playerPosition=player.position.ToString(),opponentPosition=opponent.position.ToString(),invariants=new[]{"owner-independent","all-three-slots","owner-offset-ignored","no-turning","fixed-after-death-and-promotion","opposing-teams","rotated-authored-anchor","sparse-slot-inference","initial-reserves-excluded","native-cross-owner-cross-category-replacement","replacement-cancels-action-wait","owner-summons-and-enemy-screen-preserved","capacity-only-no-text"}};
                var json=Newtonsoft.Json.JsonConvert.SerializeObject(result,Newtonsoft.Json.Formatting.Indented);
                System.IO.Directory.CreateDirectory("Artifacts/Summons/JadeScreen-v2");System.IO.File.WriteAllText("Artifacts/Summons/JadeScreen-v2/PlacementChecks.json",json);return json;
            }
            finally{UnityEngine.Object.DestroyImmediate(profile);}
        }
        finally{EditorSceneManager.ClosePreviewScene(scene);}
    }
}
