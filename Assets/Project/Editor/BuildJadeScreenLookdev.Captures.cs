using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Presentation.Combat;
using FightingAllstar.Presentation.Content;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public static partial class BuildJadeScreenLookdev
{
    public static string Capture(bool detailed=false,bool battle=false,string profileOverride=null,string evidenceOverride=null,float visibility=1,string onlyShot=null,Action<GameObject> prepareFrame=null)
    {
        var profile=AssetDatabase.LoadAssetAtPath<BattleEntityPresentationProfile>(profileOverride??(Root+"JadeScreen"+(detailed?"Detailed":"MaterialProof")+"Presentation.asset"));
        if(profile==null)throw new InvalidOperationException("Build the requested Jade Screen proof first.");
        var dir=evidenceOverride??(Evidence+(detailed?"Detailed/":"MaterialProof/"));Directory.CreateDirectory(dir);
        // Normal unsaved additive scenes avoid URP's stale native reflection-probe
        // references when a rendered preview scene is destroyed. Never save this clone.
        var activeScene=SceneManager.GetActiveScene();
        var scene=battle?EditorSceneManager.OpenScene("Assets/Project/Scenes/BattleTeyvat.unity",OpenSceneMode.Additive):
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        var previous=RenderTexture.active;RenderTexture texture=null;Texture2D pixels=null;BattleEntityPresentationCatalog localCatalog=null;
        try
        {
            var arena=Vector3.zero;var teamForward=Vector3.forward;
            foreach(var existing in scene.GetRootGameObjects())
                foreach(var probe in existing.GetComponentsInChildren<ReflectionProbe>(true))probe.enabled=false;
            if(!battle)
            {
                RenderSettings.ambientMode=AmbientMode.Trilight;
                RenderSettings.ambientSkyColor=new Color(.43f,.43f,.43f);RenderSettings.ambientEquatorColor=new Color(.25f,.25f,.25f);
                RenderSettings.ambientGroundColor=new Color(.10f,.10f,.10f);
                RenderSettings.defaultReflectionMode=DefaultReflectionMode.Custom;RenderSettings.customReflection=NeutralReflection();RenderSettings.reflectionIntensity=.75f;
            }
            if(battle)
                foreach(var existing in scene.GetRootGameObjects())
                {
                    foreach(var behaviour in existing.GetComponentsInChildren<MonoBehaviour>(true))behaviour.enabled=false;
                    foreach(var canvas in existing.GetComponentsInChildren<Canvas>(true))canvas.enabled=false;
                    foreach(var c in existing.GetComponentsInChildren<Camera>(true))c.enabled=false;
                    foreach(var light in existing.GetComponentsInChildren<Light>(true))light.cullingMask=1<<30;
                }
            var root=new GameObject("Jade Screen Steps 3-4 review");SceneManager.MoveGameObjectToScene(root,scene);
            var cameraObject=new GameObject("Proof camera");cameraObject.transform.SetParent(root.transform,false);
            var camera=cameraObject.AddComponent<Camera>();camera.enabled=false;camera.cameraType=CameraType.Preview;camera.scene=scene;
            camera.overrideSceneCullingMask=EditorSceneManager.GetSceneCullingMask(scene);
            camera.cullingMask=1<<30;camera.fieldOfView=48;camera.nearClipPlane=.05f;camera.farClipPlane=700;
            camera.clearFlags=battle?CameraClearFlags.Skybox:CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.075f,.085f,.105f);
            if(!battle)
            {
                foreach(var lamp in new[]{0,1})
                {
                    var lightObject=new GameObject(lamp==0?"Neutral key":"Neutral fill");lightObject.transform.SetParent(root.transform,false);
                    var light=lightObject.AddComponent<Light>();light.type=LightType.Directional;light.intensity=lamp==0?1.1f:.35f;
                    light.color=Color.white;light.transform.rotation=lamp==0?Quaternion.Euler(35,145,0):Quaternion.Euler(65,-35,0);light.cullingMask=1<<30;
                }
                var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.transform.SetParent(root.transform,false);
                floor.transform.position=new Vector3(0,-.22f,0);floor.transform.localScale=new Vector3(26,.2f,20);
                floor.GetComponent<Renderer>().sharedMaterial=Opaque("NeutralGround",new Color(.19f,.205f,.23f),0,.25f);
                var model=(GameObject)PrefabUtility.InstantiatePrefab(profile.prefab);SceneManager.MoveGameObjectToScene(model,scene);
                model.transform.SetParent(root.transform,false);model.transform.localRotation=Quaternion.Euler(0,180,0);
            }
            else
            {
                var definitions=new[]{"xiangling","fischl","ningguang"}.Select(slug=>CharacterObjectCatalogBuilder.CreateDefinition(
                    AssetDatabase.LoadAssetAtPath<CharacterObject>("Assets/Project/Data/Character/Pre-Release_Phase/PR_Genshin-Impact/"+slug+".asset"))).ToArray();
                var state=BattleEngine.Create("jade-lookdev",definitions,null,definitions,null,917);
                var positions=new Dictionary<string,Transform>();
                foreach(var obj in scene.GetRootGameObjects())foreach(var t in obj.GetComponentsInChildren<Transform>(true))
                    if(!positions.ContainsKey(t.name))positions.Add(t.name,t);
                var views=new Dictionary<string,GameObject>();
                foreach(var side in new[]{TeamSide.Player,TeamSide.Opponent})for(var slot=0;slot<3;slot++)
                {
                    var pos=positions[(side==TeamSide.Player?"CharHeroPosition":"EnemyHeroPosition")+(slot+1)].position;
                    var fighter=state.Team(side).Fighters[slot];
                    var view=new GameObject(fighter.Id);view.transform.SetParent(root.transform,false);view.transform.position=pos;views.Add(fighter.Id,view);
                    var proxy=GameObject.CreatePrimitive(PrimitiveType.Capsule);proxy.name=side+" slot "+(slot+1);proxy.transform.SetParent(view.transform,false);proxy.transform.localPosition=Vector3.up;
                    proxy.GetComponent<Renderer>().sharedMaterial=Opaque(side==TeamSide.Player?"AllyProxy":"EnemyProxy",side==TeamSide.Player?new Color(.12f,.43f,.67f):new Color(.65f,.22f,.18f),0,.4f);
                }
                var playerCenter=state.Player.Fighters.Select(f=>views[f.Id].transform.position).Aggregate(Vector3.zero,(a,p)=>a+p)/3;
                var enemyCenter=state.Opponent.Fighters.Select(f=>views[f.Id].transform.position).Aggregate(Vector3.zero,(a,p)=>a+p)/3;
                arena=(playerCenter+enemyCenter)*.5f;teamForward=Vector3.ProjectOnPlane(enemyCenter-playerCenter,Vector3.up).normalized;
                var stage=root.AddComponent<BattleStagePresenter>();stage.Initialize(views,state);
                typeof(BattleStagePresenter).GetField("_camera",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(stage,null);
                localCatalog=ScriptableObject.CreateInstance<BattleEntityPresentationCatalog>();localCatalog.profiles.Add(profile);
                typeof(BattleEntityPresenter).GetField("_catalog",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(stage.Entities,localCatalog);
                stage.Entities.Sync(state);stage.Entities.Tick(0);
                if(stage.Entities.LiveCount!=2)throw new InvalidOperationException("Both teams must show exactly one native opening Jade Screen.");
                var allVeils=root.GetComponentsInChildren<MeshRenderer>().Where(r=>r.sharedMaterial!=null&&r.sharedMaterial.shader.name=="FightingAllstar/JadeScreenVeil").ToArray();
                if(allVeils.Length!=2||allVeils.Any(r=>r.bounds.size.y<2.8f||r.bounds.size.z>.1f))throw new InvalidOperationException("Screens must each have one upright veil sheet.");
            }
            foreach(var obj in scene.GetRootGameObjects())foreach(var t in obj.GetComponentsInChildren<Transform>(true))t.gameObject.layer=30;
            var height=battle?1080:720;
            texture=new RenderTexture(1920,height,24);camera.targetTexture=texture;pixels=new Texture2D(1920,height,TextureFormat.RGBA32,false);
            var shots=battle?new[]{"battle-player","battle-opponent","battle-overlap","battle-single","battle-baseline"}:new[]{"neutral-front","neutral-rear","neutral-grazing","neutral-crest","neutral-corner"};
            if(onlyShot!=null)shots=new[]{onlyShot};
            var instanceProperties=new MaterialPropertyBlock();
            var paths=new List<string>();
            foreach(var shot in shots)
            {
                if(battle)
                {
                    var side=shot=="battle-player"?-1:1;
                    camera.transform.position=arena+Vector3.up*(shot=="battle-overlap"?4.2f:13.5f)+teamForward*17*side;
                    camera.transform.LookAt(arena+Vector3.up*1.3f);
                    var veils=root.GetComponentsInChildren<MeshRenderer>(true).Where(r=>r.sharedMaterial!=null&&r.sharedMaterial.shader.name=="FightingAllstar/JadeScreenVeil").ToArray();
                    foreach(var v in veils)v.enabled=shot!="battle-baseline"&&(shot!="battle-single"||Vector3.Dot(v.transform.position-arena,teamForward)>0);
                }
                else
                {
                    camera.orthographic=shot=="neutral-front"||shot=="neutral-rear";camera.orthographicSize=3.5f;
                    camera.transform.position=shot=="neutral-front"?new Vector3(0,4,21):shot=="neutral-rear"?new Vector3(0,4,-21):
                        shot=="neutral-grazing"?new Vector3(17,6,13):shot=="neutral-crest"?new Vector3(1.3f,4.3f,5):new Vector3(-7.8f,3.5f,4.5f);
                    camera.transform.LookAt(shot=="neutral-crest"?new Vector3(0,3.55f,0):shot=="neutral-corner"?new Vector3(-7.5f,2.5f,0):new Vector3(0,2.1f,0));
                }
                foreach(var c in root.GetComponentsInChildren<Canvas>())c.transform.rotation=camera.transform.rotation;
                foreach(var renderer in root.GetComponentsInChildren<Renderer>())
                    if(renderer.sharedMaterial!=null&&renderer.sharedMaterial.HasProperty("_Visibility"))
                    {
                        renderer.GetPropertyBlock(instanceProperties);instanceProperties.SetFloat("_Visibility",Mathf.Clamp01(visibility));renderer.SetPropertyBlock(instanceProperties);
                    }
                prepareFrame?.Invoke(root);
                camera.Render();RenderTexture.active=texture;pixels.ReadPixels(new Rect(0,0,1920,height),0,0);pixels.Apply();
                var samples=pixels.GetPixels32();
                if(samples.Where((c,i)=>i%251==0).All(c=>c.r==0&&c.g==0&&c.b==0))
                    throw new InvalidOperationException("Capture failed: black render target. Inspect the editor render pipeline log.");
                var path=dir+shot+".png";File.WriteAllBytes(path,pixels.EncodeToPNG());paths.Add(path);
            }
            AssetDatabase.SaveAssets();return string.Join("\n",paths);
        }
        finally
        {
            RenderTexture.active=previous;if(pixels!=null)UnityEngine.Object.DestroyImmediate(pixels);if(texture!=null)UnityEngine.Object.DestroyImmediate(texture);
            SceneManager.SetActiveScene(activeScene);EditorSceneManager.CloseScene(scene,true);if(localCatalog!=null)UnityEngine.Object.DestroyImmediate(localCatalog);
        }
    }
    private static Cubemap NeutralReflection()
    {
        var path=Root+"Materials/Lookdev/NeutralSoftboxes.cubemap";
        var cube=AssetDatabase.LoadAssetAtPath<Cubemap>(path);if(cube!=null)return cube;
        const int size=128;cube=new Cubemap(size,TextureFormat.RGBAHalf,true){name="NeutralSoftboxes"};
        foreach(CubemapFace face in new[]{CubemapFace.PositiveX,CubemapFace.NegativeX,CubemapFace.PositiveY,CubemapFace.NegativeY,CubemapFace.PositiveZ,CubemapFace.NegativeZ})
        {
            var colors=new Color[size*size];
            for(var y=0;y<size;y++)for(var x=0;x<size;x++)
            {
                var u=2*(x+.5f)/size-1;var v=2*(y+.5f)/size-1;
                var direction=(face==CubemapFace.PositiveX?new Vector3(1,-v,-u):face==CubemapFace.NegativeX?new Vector3(-1,-v,u):
                    face==CubemapFace.PositiveY?new Vector3(u,1,v):face==CubemapFace.NegativeY?new Vector3(u,-1,-v):
                    face==CubemapFace.PositiveZ?new Vector3(u,-v,1):new Vector3(-u,-v,-1)).normalized;
                var value=Mathf.Lerp(.07f,.38f,direction.y*.5f+.5f);
                value+=.7f*Mathf.Pow(Mathf.Max(0,Vector3.Dot(direction,new Vector3(-.3f,.6f,1).normalized)),16);
                value+=.35f*Mathf.Pow(Mathf.Max(0,Vector3.Dot(direction,new Vector3(.5f,.5f,-1).normalized)),24);
                colors[y*size+x]=new Color(value,value,value,1);
            }
            cube.SetPixels(colors,face);
        }
        cube.Apply(true,false);AssetDatabase.CreateAsset(cube,path);return cube;
    }
}
