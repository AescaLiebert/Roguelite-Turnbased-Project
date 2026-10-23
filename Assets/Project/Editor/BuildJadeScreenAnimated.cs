using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using FightingAllstar.Presentation.Combat;
using UnityEditor;
using UnityEngine;

/// <summary>Step 6 rigid-piece clips and presenter-driven effects; no combat authority.</summary>
public static partial class BuildJadeScreenAnimated
{
    public const string Root=BuildJadeScreenTextured.Root;
    public const string Evidence="Artifacts/Summons/JadeScreen-v2/Animation/";
    public const string Profile=Root+"JadeScreenAnimatedPresentation.asset";
    public const string Model=Root+"Models/jade_screen_v2_animated.fbx";
    private static readonly string[] Names={"Spawn","Idle","AbsorbHit","Break","Despawn"};
    private static string Hash(string path)
    {
        using(var sha=System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();
    }
    [MenuItem("Tools/Fighting Allstar/Summons/Build Jade Screen V2 Animation")]
    public static void BuildAndBind(){Build(true);Validate();}

    public static string Build(bool bind=false)
    {
        BuildJadeScreenTextured.Validate();
        var manifest=JObject.Parse(File.ReadAllText("ArtSource/Summons/JadeScreen/V2/animation.manifest.json"));
        if((string)manifest["export_sha256"]!=Hash(Model))throw new InvalidOperationException("Animated FBX provenance mismatch.");
        if((string)manifest["source_textured_fbx_sha256"]!=Hash(Root+"Models/jade_screen_v2_textured.fbx"))throw new InvalidOperationException("Animated source is not derived from the verified textured mesh.");
        Directory.CreateDirectory(Evidence);Directory.CreateDirectory(Root+"Animation/");
        var importer=AssetImporter.GetAtPath(Model) as ModelImporter;
        if(importer==null){AssetDatabase.ImportAsset(Model,ImportAssetOptions.ForceSynchronousImport);importer=(ModelImporter)AssetImporter.GetAtPath(Model);}
        importer.animationType=ModelImporterAnimationType.Generic;importer.importAnimation=true;
        importer.avatarSetup=ModelImporterAvatarSetup.CreateFromThisModel;importer.optimizeGameObjects=false;
        importer.preserveHierarchy=true;importer.importAnimatedCustomProperties=false;
        importer.animationCompression=ModelImporterAnimationCompression.Off;importer.resampleCurves=true;
        importer.importLights=false;importer.importCameras=false;importer.importConstraints=false;
        importer.materialImportMode=ModelImporterMaterialImportMode.None;importer.globalScale=1;importer.bakeAxisConversion=true;
        importer.importNormals=ModelImporterNormals.Import;importer.importTangents=ModelImporterTangents.CalculateMikk;
        importer.isReadable=true;importer.SaveAndReimport();
        var takes=importer.defaultClipAnimations;
        foreach(var take in takes)
        {
            var name=Names.SingleOrDefault(n=>take.name==n||take.name.EndsWith("|"+n,StringComparison.Ordinal));
            if(name==null)throw new InvalidOperationException("Unexpected animation take: "+take.name);
            take.name=name;take.loopTime=name=="Idle";take.loopPose=false;take.wrapMode=name=="Idle"?WrapMode.Loop:WrapMode.ClampForever;
            take.keepOriginalOrientation=true;take.keepOriginalPositionXZ=true;take.keepOriginalPositionY=true;
            take.lockRootRotation=true;take.lockRootPositionXZ=true;take.lockRootHeightY=true;take.events=Array.Empty<AnimationEvent>();
        }
        if(takes.Length!=5)throw new InvalidOperationException("Five named animation takes are required.");
        importer.clipAnimations=takes;importer.SaveAndReimport();
        var source=AssetDatabase.LoadAssetAtPath<GameObject>(Model);
        var wrapper=new GameObject("JadeScreenAnimated");
        var instance=(GameObject)PrefabUtility.InstantiatePrefab(source);
        PrefabUtility.UnpackPrefabInstance(instance,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
        instance.transform.SetParent(wrapper.transform,false);
        try
        {
            foreach(var animator in instance.GetComponentsInChildren<Animator>()){animator.applyRootMotion=false;animator.enabled=false;}
            var roleManifest=JObject.Parse(File.ReadAllText("ArtSource/Summons/JadeScreen/V2/textured.manifest.json"));
            var roles=roleManifest["measurements"]["parts"].ToDictionary(p=>(string)p["name"],p=>(p["used_material_slot_roles"]??p["material_slot_roles"]).Values<string>().ToArray());
            var paint=AssetDatabase.LoadAssetAtPath<Material>(Root+"Materials/Anime/PaintedArchitecture.mat");
            var veil=AssetDatabase.LoadAssetAtPath<Material>(Root+"Materials/Anime/PaintedVeil.mat");
            veil.SetFloat("_BreakupScale",18);EditorUtility.SetDirty(veil);
            var meshes=instance.GetComponentsInChildren<MeshRenderer>(true);
            foreach(var renderer in meshes)
            {
                if(!roles.TryGetValue(renderer.name,out var slots))throw new InvalidOperationException("Unexpected mesh: "+renderer.name);
                // FBX coalesces repeated atlas-material slots from the packed Blender
                // preview. Per-pixel roles remain in UV paint; every opaque slot shares it.
                if(slots.Contains("veil")&&slots.Any(s=>s!="veil"))throw new InvalidOperationException("A veil cannot share an opaque mesh.");
                renderer.sharedMaterials=Enumerable.Repeat(slots.Contains("veil")?veil:paint,renderer.GetComponent<MeshFilter>().sharedMesh.subMeshCount).ToArray();
            }
            if(meshes.Length!=111||meshes.Sum(r=>r.GetComponent<MeshFilter>().sharedMesh.triangles.Length/3)!=314350)
                throw new InvalidOperationException("Animation changed the detailed geometry.");
            var clips=ExtractClips(instance);
            clips["Idle"].SampleAnimation(wrapper,0);
            var bounds=AnimatedBounds(wrapper,meshes,clips.Values);
            var timeline=wrapper.AddComponent<JadeScreenVisualTimeline>();AddEffects(wrapper,timeline);
            var prefab=PrefabUtility.SaveAsPrefabAsset(wrapper,Root+"Prefabs/JadeScreenAnimated.prefab");
            var profile=AssetDatabase.LoadAssetAtPath<BattleEntityPresentationProfile>(Profile);
            if(profile==null){profile=ScriptableObject.CreateInstance<BattleEntityPresentationProfile>();AssetDatabase.CreateAsset(profile,Profile);}
            EditorUtility.CopySerialized(AssetDatabase.LoadAssetAtPath<BattleEntityPresentationProfile>(BuildJadeScreenTextured.Profile),profile);
            profile.name="JadeScreenAnimatedPresentation";profile.prefab=prefab;profile.presentationBounds=bounds;
            profile.spawn=clips["Spawn"];profile.idle=clips["Idle"];profile.attack=null;
            profile.absorbHit=clips["AbsorbHit"];profile.capacityBreak=clips["Break"];profile.despawn=clips["Despawn"];
            profile.revealTime=.35f;EditorUtility.SetDirty(profile);
            if(bind)
            {
                var catalog=AssetDatabase.LoadAssetAtPath<BattleEntityPresentationCatalog>("Assets/Project/Resources/BattleEntityPresentationCatalog.asset");
                catalog.profiles.RemoveAll(p=>p==null||p.definitionId==profile.definitionId);catalog.profiles.Add(profile);EditorUtility.SetDirty(catalog);
            }
            AssetDatabase.SaveAssets();
            var report=new{status="PASS",boundInLiveCatalog=bind,triangles=314350,architecturalMeshes=111,
                effectsTriangles=prefab.GetComponentsInChildren<MeshFilter>(true).Where(m=>m.GetComponent<Renderer>().sharedMaterial.shader.name=="FightingAllstar/JadeScreenEffects").Sum(m=>m.sharedMesh.triangles.Length/3),
                rootLocked=true,rig="Generic rigid transforms",skinnedMeshes=0,shaderDrivenRipples=3,
                clips=clips.Select(p=>new{name=p.Key,length=p.Value.length,loop=p.Value.isLooping,bindings=AnimationUtility.GetCurveBindings(p.Value).Length}).ToArray(),
                animatedBoundsCenter=bounds.center.ToString(),animatedBoundsSize=bounds.size.ToString(),profile=Profile,fbxSha256=Hash(Model)};
            var json=Newtonsoft.Json.JsonConvert.SerializeObject(report,Newtonsoft.Json.Formatting.Indented);File.WriteAllText(Evidence+"UnityImport.json",json);return json;
        }
        finally{UnityEngine.Object.DestroyImmediate(wrapper);}
    }

    private static Dictionary<string,AnimationClip> ExtractClips(GameObject instance)
    {
        var imported=AssetDatabase.LoadAllAssetsAtPath(Model).OfType<AnimationClip>().Where(c=>!c.name.StartsWith("__preview__")).ToArray();
        var output=new Dictionary<string,AnimationClip>();
        foreach(var name in Names)
        {
            var original=imported.Single(c=>c.name==name);
            var copy=new AnimationClip{name=name,legacy=false,frameRate=original.frameRate};
            foreach(var binding in AnimationUtility.GetCurveBindings(original))
            {
                var curve=AnimationUtility.GetEditorCurve(original,binding);
                var root=binding.path.Length==0||binding.path=="JadeScreenRig"||binding.path.EndsWith("/MotionClock",StringComparison.Ordinal)||binding.path=="MotionClock";
                var scale=binding.propertyName.StartsWith("m_LocalScale",StringComparison.Ordinal);
                var bound=instance.transform.Find(binding.path);
                var staticMesh=bound!=null&&bound.GetComponent<MeshFilter>()!=null;
                if(binding.type!=typeof(Transform)||root||scale||staticMesh)
                {
                    if(curve.keys.Length>0&&curve.keys.Max(k=>k.value)-curve.keys.Min(k=>k.value)>.0001f)
                        throw new InvalidOperationException("Nonconstant root, scale or unsupported animation binding: "+name+" / "+binding.path+" / "+binding.propertyName);
                    continue;
                }
                if(curve.keys.Length>2&&curve.keys.Max(k=>k.value)-curve.keys.Min(k=>k.value)<.000001f)
                    curve=new AnimationCurve(new Keyframe(0,curve.keys[0].value),new Keyframe(original.length,curve.keys[0].value));
                var target=binding;target.path=instance.name+"/"+binding.path;AnimationUtility.SetEditorCurve(copy,target,curve);
            }
            if(AnimationUtility.GetObjectReferenceCurveBindings(copy).Length!=0)throw new InvalidOperationException("Material/object-reference animation is forbidden.");
            AnimationUtility.SetAnimationEvents(copy,Array.Empty<AnimationEvent>());
            var settings=AnimationUtility.GetAnimationClipSettings(copy);settings.loopTime=name=="Idle";settings.startTime=0;settings.stopTime=original.length;AnimationUtility.SetAnimationClipSettings(copy,settings);
            copy.wrapMode=name=="Idle"?WrapMode.Loop:WrapMode.ClampForever;
            var path=Root+"Animation/JadeScreen_"+name+".anim";var existing=AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if(existing==null){AssetDatabase.CreateAsset(copy,path);existing=copy;}
            else{EditorUtility.CopySerialized(copy,existing);UnityEngine.Object.DestroyImmediate(copy);EditorUtility.SetDirty(existing);}
            output.Add(name,existing);
        }
        return output;
    }

    private static Bounds AnimatedBounds(GameObject root,MeshRenderer[] meshes,IEnumerable<AnimationClip> clips)
    {
        var result=new Bounds();var initialized=false;
        foreach(var clip in clips)for(var sample=0;sample<=40;sample++)
        {
            clip.SampleAnimation(root,clip.length*sample/40f);
            foreach(var renderer in meshes)
            {
                var bounds=renderer.bounds;if(!initialized){result=bounds;initialized=true;}else result.Encapsulate(bounds);
            }
            if(root.GetComponentsInChildren<Transform>(true).Any(t=>t.localScale.x<=0||t.localScale.y<=0||t.localScale.z<=0))throw new InvalidOperationException("Animation has invalid scales.");
        }
        var idle=clips.Single(c=>c.name=="Idle");idle.SampleAnimation(root,0);return result;
    }

    private static void AddEffects(GameObject root,JadeScreenVisualTimeline timeline)
    {
        var materialPath=Root+"Materials/Anime/ConstructionEffects.mat";
        var material=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if(material==null){material=new Material(Shader.Find("FightingAllstar/JadeScreenEffects"));AssetDatabase.CreateAsset(material,materialPath);}
        material.SetColor("_BaseColor",new Color(1,.78f,.34f,.65f));material.SetFloat("_Visibility",0);EditorUtility.SetDirty(material);
        var ring=new GameObject("ConstructionRing",typeof(MeshFilter),typeof(MeshRenderer));ring.transform.SetParent(root.transform,false);ring.transform.localPosition=new Vector3(0,.04f,0);
        var vertices=new List<Vector3>();var triangles=new List<int>();
        for(var i=0;i<65;i++)
        {
            var angle=i*Mathf.PI*2/64;foreach(var radius in new[]{1.72f,1.79f})vertices.Add(new Vector3(Mathf.Cos(angle)*radius,0,Mathf.Sin(angle)*radius));
            if(i==64)continue;var a=i*2;triangles.AddRange(new[]{a,a+2,a+1,a+1,a+2,a+3});
        }
        var ringMesh=SaveMesh("ConstructionRing",vertices.ToArray(),triangles.ToArray());ring.GetComponent<MeshFilter>().sharedMesh=ringMesh;ring.GetComponent<MeshRenderer>().sharedMaterial=material;ring.GetComponent<MeshRenderer>().enabled=false;
        timeline.constructionRing=ring.transform;timeline.constructionRingRenderer=ring.GetComponent<MeshRenderer>();
        var shardMesh=SaveMesh("ConstructionShard",new[]{new Vector3(0,1,0),new Vector3(0,-1,0),Vector3.right,Vector3.forward,Vector3.left,Vector3.back},
            new[]{0,2,3,0,3,4,0,4,5,0,5,2,1,3,2,1,4,3,1,5,4,1,2,5});
        timeline.shards=new Transform[12];timeline.shardRenderers=new Renderer[12];
        for(var i=0;i<12;i++)
        {
            var shard=new GameObject("ConstructionShard"+i,typeof(MeshFilter),typeof(MeshRenderer));shard.transform.SetParent(root.transform,false);
            shard.transform.localPosition=new Vector3(Mathf.Lerp(-6.5f,6.5f,i/11f),.1f,Mathf.Sin(i*2.1f)*.25f);shard.transform.localScale=new Vector3(.085f,.14f,.07f);
            shard.GetComponent<MeshFilter>().sharedMesh=shardMesh;var renderer=shard.GetComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.enabled=false;
            timeline.shards[i]=shard.transform;timeline.shardRenderers[i]=renderer;
        }
    }
    private static Mesh SaveMesh(string name,Vector3[] vertices,int[] triangles)
    {
        var path=Root+"Models/"+name+".asset";var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if(mesh==null){mesh=new Mesh{name=name};AssetDatabase.CreateAsset(mesh,path);}else mesh.Clear();
        mesh.vertices=vertices;mesh.triangles=triangles;mesh.RecalculateNormals();mesh.RecalculateBounds();EditorUtility.SetDirty(mesh);return mesh;
    }

    public static string Validate()
    {
        var profile=AssetDatabase.LoadAssetAtPath<BattleEntityPresentationProfile>(Profile);
        if(profile==null||profile.prefab.GetComponent<JadeScreenVisualTimeline>()==null)throw new InvalidOperationException("Animated timeline is missing.");
        var root=UnityEngine.Object.Instantiate(profile.prefab);
        try
        {
            foreach(var clip in new[]{profile.spawn,profile.idle,profile.absorbHit,profile.capacityBreak,profile.despawn})
            {
                if(clip==null||clip.length<=0||AnimationUtility.GetAnimationEvents(clip).Length!=0)throw new InvalidOperationException("Missing finite event-free clip.");
                foreach(var binding in AnimationUtility.GetCurveBindings(clip))
                    if(binding.type!=typeof(Transform)||root.transform.Find(binding.path)==null||binding.path==""||binding.propertyName.StartsWith("m_LocalScale"))throw new InvalidOperationException("Unbound or unsafe clip curve: "+binding.path);
            }
            if(!profile.idle.isLooping||profile.spawn.isLooping||profile.absorbHit.isLooping||profile.capacityBreak.isLooping||profile.despawn.isLooping)throw new InvalidOperationException("Clip loop flags changed.");
            foreach(var renderer in root.GetComponentsInChildren<Renderer>(true))
                if(renderer.sharedMaterial==null||ShaderUtil.GetShaderMessages(renderer.sharedMaterial.shader).Any(m=>m.severity.ToString()=="Error"))throw new InvalidOperationException("Missing material or shader error.");
            var report=new{status="PASS",namedClips=5,noRootOrScaleCurves=true,bindingsResolve=true,noAnimationEvents=true,rootMotion=false,shaderErrors=0,scope="Step 6 static/import checks; runtime and captures recorded separately."};
            var json=Newtonsoft.Json.JsonConvert.SerializeObject(report,Newtonsoft.Json.Formatting.Indented);File.WriteAllText(Evidence+"Validation.json",json);return json;
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
    }
}
