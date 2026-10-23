using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Presentation.Combat;
using FightingAllstar.Presentation.Content;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>Steps 1-2 diagnostic art only. Intentionally separate from the final summon art builder.</summary>
public static class BuildJadeScreenBlockout
{
    private const string Root="Assets/Project/Art/Summons/JadeScreen/V2/";
    private const string Model=Root+"Models/jade_screen_v2_blockout.fbx";
    private const string Profile=Root+"JadeScreenBlockoutPresentation.asset";
    private const string Evidence="Artifacts/Summons/JadeScreen-v2/UnityBlockout/";
    [MenuItem("Tools/Fighting Allstar/Summons/Build Jade Screen V2 Blockout")]
    public static void Build()
    {
        var importer=(ModelImporter)AssetImporter.GetAtPath(Model);
        if(importer==null)throw new FileNotFoundException(Model);
        importer.animationType=ModelImporterAnimationType.None;importer.importAnimation=false;
        importer.materialImportMode=ModelImporterMaterialImportMode.None;importer.importCameras=false;importer.importLights=false;
        importer.globalScale=1;importer.bakeAxisConversion=true;importer.SaveAndReimport();
        Directory.CreateDirectory(Root+"Materials");Directory.CreateDirectory(Root+"Prefabs");Directory.CreateDirectory(Evidence);
        var clay=Material("Clay",new Color(.63f,.66f,.70f),false);
        var recess=Material("Recess",new Color(.22f,.26f,.32f),false);
        var lines=Material("Trace",new Color(.87f,.89f,.92f),false);
        var veil=Material("DiagnosticVeil",new Color(.5f,.68f,.8f,.16f),true);
        // Keep the FBX's axis-conversion transform below the identity presentation root.
        // BattleEntityPresenter owns root yaw/scale and intentionally overwrites that root.
        var assembly=new GameObject("JadeScreenBlockout");
        var model=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Model));
        model.transform.SetParent(assembly.transform,false);
        try
        {
            var bounds=new Bounds();var first=true;
            foreach(var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                renderer.sharedMaterial=renderer.name=="Veil"?veil:renderer.name.Contains("Recess")?recess:
                    renderer.name.Contains("Emblem")||renderer.name.Contains("Cloud")||renderer.name.Contains("Border")?lines:clay;
                if(first){bounds=renderer.bounds;first=false;}else bounds.Encapsulate(renderer.bounds);
            }
            var prefab=PrefabUtility.SaveAsPrefabAsset(assembly,Root+"Prefabs/JadeScreenBlockout.prefab");
            var profile=AssetDatabase.LoadAssetAtPath<BattleEntityPresentationProfile>(Profile);
            if(profile==null){profile=ScriptableObject.CreateInstance<BattleEntityPresentationProfile>();AssetDatabase.CreateAsset(profile,Profile);}
            var prior=AssetDatabase.LoadAssetAtPath<BattleEntityPresentationProfile>("Assets/Project/Art/Summons/JadeScreen/Animation/JadeScreenPresentation.asset");
            profile.definitionId=GenshinSummonKits.JadeScreenId;profile.prefab=prefab;
            profile.placement=BattleEntityPlacement.TeamFrontFixed;profile.teamFront=true;profile.followFormation=false;
            profile.placementOffset=Vector3.zero;profile.modelScale=1;profile.modelYaw=180;profile.presentationBounds=bounds;profile.usableTeamWidth=14;
            // Old prototype clips bind a different hierarchy and rotate its root. Step 6 supplies new clips.
            profile.spawn=profile.idle=profile.attack=profile.absorbHit=profile.capacityBreak=profile.despawn=null;
            profile.revealTime=.28f;profile.effectColor=new Color(1,.72f,.22f);
            if(prior!=null)
            {
                profile.portrait=prior.portrait;profile.spawnSound=prior.spawnSound;profile.absorbSound=prior.absorbSound;
                profile.breakSound=prior.breakSound;profile.despawnSound=prior.despawnSound;
            }
            var catalog=AssetDatabase.LoadAssetAtPath<BattleEntityPresentationCatalog>("Assets/Project/Resources/BattleEntityPresentationCatalog.asset");
            if(catalog==null)throw new InvalidOperationException("Missing battle entity presentation catalog.");
            catalog.profiles.RemoveAll(p=>p==null||p.definitionId==profile.definitionId);catalog.profiles.Add(profile);
            EditorUtility.SetDirty(profile);EditorUtility.SetDirty(catalog);AssetDatabase.SaveAssets();
            var triangles=model.GetComponentsInChildren<MeshFilter>().Sum(f=>f.sharedMesh.triangles.Length/3);
            File.WriteAllText(Evidence+"Import.json",Newtonsoft.Json.JsonConvert.SerializeObject(new{stage="Steps 1-2 clay blockout",triangles,
                width=bounds.size.x,depth=bounds.size.z,top=bounds.max.y,usableWidth=14,placement=profile.Placement.ToString(),liveCatalog=Profile,
                noFinalMaterials=true,noNewAnimation=true},Newtonsoft.Json.Formatting.Indented));
        }
        finally{UnityEngine.Object.DestroyImmediate(assembly);}
    }
    private static Material Material(string name,Color color,bool transparent)
    {
        var path=Root+"Materials/"+name+".mat";var value=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(value==null){value=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(value,path);}
        value.SetColor("_BaseColor",color);value.SetFloat("_Metallic",0);value.SetFloat("_Smoothness",.2f);
        value.SetFloat("_Surface",transparent?1:0);value.SetFloat("_Blend",0);value.SetFloat("_Cull",(int)CullMode.Off);
        value.SetFloat("_SrcBlend",transparent?(int)BlendMode.SrcAlpha:(int)BlendMode.One);
        value.SetFloat("_DstBlend",transparent?(int)BlendMode.OneMinusSrcAlpha:(int)BlendMode.Zero);value.SetFloat("_ZWrite",transparent?0:1);
        if(transparent)value.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");else value.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        value.renderQueue=transparent?3000:2000;value.SetOverrideTag("RenderType",transparent?"Transparent":"Opaque");EditorUtility.SetDirty(value);return value;
    }

    public static string Capture()
    {
        Directory.CreateDirectory(Evidence);var scene=EditorSceneManager.NewPreviewScene();
        var old=RenderTexture.active;RenderTexture target=null;Texture2D image=null;
        try
        {
            var root=new GameObject("Jade Screen V2 team-wide proof");SceneManager.MoveGameObjectToScene(root,scene);
            var definitions=new[]{"xiangling","fischl","ningguang"}.Select(slug=>CharacterObjectCatalogBuilder.CreateDefinition(
                AssetDatabase.LoadAssetAtPath<CharacterObject>("Assets/Project/Data/Character/Pre-Release_Phase/PR_Genshin-Impact/"+slug+".asset"))).ToArray();
            var state=BattleEngine.Create("jade-screen-blockout",definitions,null,definitions,null,917);
            var xs=new[]{-3.63f,1.96f,7.21f};var views=new Dictionary<string,GameObject>();
            foreach(var side in new[]{TeamSide.Player,TeamSide.Opponent})for(var slot=0;slot<3;slot++)
            {
                var anchor=new GameObject((side==TeamSide.Player?"CharHeroPosition":"EnemyHeroPosition")+(slot+1));anchor.transform.SetParent(root.transform,false);
                anchor.transform.position=new Vector3(xs[slot],0,side==TeamSide.Player?-5:5);
                var body=GameObject.CreatePrimitive(PrimitiveType.Capsule);body.name=side+" active position "+(slot+1);body.transform.SetParent(root.transform,false);
                body.transform.position=anchor.transform.position+Vector3.up;body.GetComponent<Renderer>().sharedMaterial=Material(side==TeamSide.Player?"AllyProxy":"OpponentProxy",
                    side==TeamSide.Player?new Color(.13f,.48f,.7f):new Color(.65f,.25f,.22f),false);
                var fighterRoot=new GameObject(state.Team(side).Fighters[slot].Id);fighterRoot.transform.SetParent(root.transform,false);fighterRoot.transform.position=anchor.transform.position;
                views.Add(fighterRoot.name,fighterRoot);
            }
            var stage=root.AddComponent<BattleStagePresenter>();stage.Initialize(views,state);
            typeof(BattleStagePresenter).GetField("_camera",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(stage,null);
            stage.Entities.Sync(state);stage.Entities.Tick(0);
            var veils=root.GetComponentsInChildren<Renderer>().Where(r=>r.name=="Veil").ToArray();
            if(veils.Length!=2||veils.Any(r=>r.bounds.size.y<2.8f||r.bounds.size.z>.1f))
                throw new InvalidOperationException("The runtime prefab must preserve the upright FBX conversion on both teams.");
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.transform.SetParent(root.transform,false);
            floor.transform.position=new Vector3(1.79f,-.2f,0);floor.transform.localScale=new Vector3(25,.2f,22);
            floor.GetComponent<Renderer>().sharedMaterial=Material("Ground",new Color(.13f,.16f,.21f),false);
            var lightObject=new GameObject("Proof lighting");lightObject.transform.SetParent(root.transform,false);
            var light=lightObject.AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.3f;light.transform.rotation=Quaternion.Euler(45,-35,0);light.cullingMask=1<<30;
            var cameraObject=new GameObject("Team-wide blockout camera");cameraObject.transform.SetParent(root.transform,false);
            var camera=cameraObject.AddComponent<Camera>();camera.scene=scene;camera.cullingMask=1<<30;camera.fieldOfView=48;
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.055f,.07f,.105f);
            foreach(var t in root.GetComponentsInChildren<Transform>(true))t.gameObject.layer=30;
            target=new RenderTexture(1600,900,24);camera.targetTexture=target;image=new Texture2D(1600,900,TextureFormat.RGBA32,false);
            var paths=new List<string>();
            foreach(var shot in new[]{"player","opponent","front","side"})
            {
                camera.transform.position=shot=="player"?new Vector3(1.79f,12,-18):shot=="opponent"?new Vector3(1.79f,12,18):
                    shot=="front"?new Vector3(1.79f,5,21):new Vector3(24,7,0);
                camera.transform.LookAt(shot=="front"?new Vector3(1.79f,2,3.65f):new Vector3(1.79f,1.4f,0));
                foreach(var canvas in root.GetComponentsInChildren<Canvas>())canvas.transform.rotation=camera.transform.rotation;
                camera.Render();RenderTexture.active=target;image.ReadPixels(new Rect(0,0,1600,900),0,0);image.Apply();
                var path=Evidence+shot+".png";File.WriteAllBytes(path,image.EncodeToPNG());paths.Add(path);
            }
            AssetDatabase.SaveAssets();return string.Join("\n",paths);
        }
        finally{RenderTexture.active=old;if(image!=null)UnityEngine.Object.DestroyImmediate(image);if(target!=null)UnityEngine.Object.DestroyImmediate(target);EditorSceneManager.ClosePreviewScene(scene);}
    }
}
