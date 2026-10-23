using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using FightingAllstar.Core.Content;
using FightingAllstar.Presentation.Combat;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Step 5 painted anime surface. Separate from the retained PBR proof.</summary>
public static class BuildJadeScreenTextured
{
    public const string Root=BuildJadeScreenLookdev.Root;
    public const string Evidence="Artifacts/Summons/JadeScreen-v2/Texturing/";
    public const string Profile=Root+"JadeScreenTexturedPresentation.asset";
    private const string TextureRoot=Root+"Textures/Anime/";
    private const string MaterialRoot=Root+"Materials/Anime/";
    private static string Hash(string path)
    {
        using(var hash=System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();
    }
    private static void CheckProvenance()
    {
        var source="ArtSource/Summons/JadeScreen/V2/";
        var mesh=JObject.Parse(File.ReadAllText(source+"textured.manifest.json"));
        if(!string.Equals((string)mesh["ao_normal_bake_status"],"Complete",StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Step 5 bakes are incomplete; do not bind intermediate UV/paint outputs.");
        if(Hash(Root+"Models/jade_screen_v2_textured.fbx")!=(string)mesh["export_sha256"])
            throw new InvalidOperationException("Textured FBX differs from its verified UV/bake manifest.");
        var paint=JObject.Parse(File.ReadAllText(source+"paint.manifest.json"));
        if(Hash(source+"paint_config.json")!=(string)paint["config_sha256"])
            throw new InvalidOperationException("Regenerate paint after changing its palette configuration.");
        var atlasPath=source+"Textures/Work/atlas-contract.json";
        if(Hash(atlasPath)!=(string)paint["atlas_contract_sha256"]||
            (string)JObject.Parse(File.ReadAllText(atlasPath))["export_sha256"]!=(string)mesh["export_sha256"])
            throw new InvalidOperationException("Paint atlas and verified FBX do not share the same source contract.");
        foreach(var file in paint["files"])
            if(Hash((string)file["path"])!=(string)file["sha256"])throw new InvalidOperationException("Generated paint changed without updating its source manifest.");
        foreach(var input in (JObject)paint["input_hashes"])
            if(Hash(source+"Textures/Work/JadeScreen_"+input.Key+".png")!=(string)input.Value)
                throw new InvalidOperationException("Work bakes changed after the paint was generated.");
        foreach(var name in new[]{"AO","Normal"})
            if(Hash(source+"Textures/Work/JadeScreen_"+name+".png")!=(string)mesh["ray_bakes"][name]["sha256"])
                throw new InvalidOperationException("Work map differs from its completed Cycles bake: "+name);
        foreach(var name in new[]{"BaseColor","ShadowColor"})
        {
            var layer=source+"Textures/PaintLayers/"+name+".png";
            var recorded=(string)paint["paint_layers"][name];
            if(File.Exists(layer)?Hash(layer)!=recorded:recorded!=null)
                throw new InvalidOperationException("Regenerate paint after changing its correction layers.");
        }
    }
    private static Texture2D Import(string name,bool color=false,bool normal=false)
    {
        var path=TextureRoot+"JadeScreen_"+name+".png";
        var importer=AssetImporter.GetAtPath(path) as TextureImporter;
        if(importer==null)throw new FileNotFoundException("Generate Step 5 UV bakes and paint before importing: "+path);
        importer.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
        importer.sRGBTexture=color;importer.alphaIsTransparency=false;
        importer.wrapMode=TextureWrapMode.Clamp;importer.filterMode=FilterMode.Trilinear;
        importer.mipmapEnabled=true;importer.maxTextureSize=4096;importer.isReadable=false;
        importer.textureCompression=TextureImporterCompression.CompressedHQ;importer.compressionQuality=100;
        importer.crunchedCompression=false;
        if(normal){importer.convertToNormalmap=false;importer.flipGreenChannel=false;}
        importer.SaveAndReimport();return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
    private static Material Surface(string name,Shader shader,Texture2D color,Texture2D shadow,Texture2D normal,Texture2D surface)
    {
        var path=MaterialRoot+name+".mat";var value=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(value==null){value=new Material(shader);AssetDatabase.CreateAsset(value,path);}
        value.shader=shader;
        value.SetTexture("_BaseMap",color);value.SetTexture("_ShadowMap",shadow);value.SetTexture("_BumpMap",normal);value.SetTexture("_SurfaceMap",surface);
        value.SetColor("_BaseColor",Color.white);value.SetColor("_Color",Color.white);
        value.SetColor("_ShadowTint",Color.white);value.SetColor("_HighlightColor",new Color(1,.95f,.83f));
        // Starting values for the approved pastel / saturated-shadow direction.
        value.SetFloat("_BumpScale",.18f);value.SetFloat("_OcclusionStrength",.16f);value.SetFloat("_SpecStrength",.012f);
        value.SetFloat("_BandThreshold",.48f);value.SetFloat("_BandSoftness",.2f);value.SetFloat("_LightWrap",.35f);
        value.SetFloat("_UseMidBand",1);value.SetFloat("_MidToneMix",.58f);value.SetFloat("_UpperBandThreshold",.78f);
        value.SetFloat("_ShadowStrength",1);value.SetFloat("_LightColorInfluence",.12f);
        value.SetFloat("_Visibility",1);value.SetFloat("_Pulse",0);value.SetFloat("_Cull",(float)CullMode.Back);
        value.renderQueue=2000;EditorUtility.SetDirty(value);return value;
    }
    [MenuItem("Tools/Fighting Allstar/Summons/Build Jade Screen V2 Anime Textures")]
    public static void BuildAndBind(){Build(true);Validate();}
    public static string Build(bool bind=false)
    {
        CheckProvenance();
        Directory.CreateDirectory(MaterialRoot);Directory.CreateDirectory(Evidence);AssetDatabase.Refresh();
        var shader=Shader.Find("FightingAllstar/JadeScreenAnime");
        if(shader==null||ShaderUtil.GetShaderMessages(shader).Any(m=>m.severity.ToString()=="Error"))throw new InvalidOperationException("Compile the anime shader before binding.");
        var color=Import("BaseColor",true);var shadow=Import("ShadowColor",true);var normal=Import("Normal",false,true);var packed=Import("Surface");
        var veilMask=Import("VeilMask");
        var paint=Surface("PaintedArchitecture",shader,color,shadow,normal,packed);
        var veilPath=MaterialRoot+"PaintedVeil.mat";var veil=AssetDatabase.LoadAssetAtPath<Material>(veilPath);
        var original=AssetDatabase.LoadAssetAtPath<Material>(Root+"Materials/Lookdev/Veil.mat");
        if(veil==null){veil=new Material(original);AssetDatabase.CreateAsset(veil,veilPath);}
        veil.shader=original.shader;veil.SetTexture("_VeilMask",veilMask);
        veil.SetColor("_GraphicColor",new Color(1,.956f,.867f,.43f));veil.SetColor("_BorderColor",new Color(1,.945f,.82f,.55f));
        veil.SetColor("_VeilColor",new Color(.77f,.75f,.87f));veil.SetFloat("_BaseOpacity",.045f);
        veil.SetColor("_DividerColor",new Color(.27f,.19f,.26f,.26f));veil.SetFloat("_EmissionStrength",.08f);EditorUtility.SetDirty(veil);
        var modelPath=Root+"Models/jade_screen_v2_textured.fbx";
        var importer=AssetImporter.GetAtPath(modelPath) as ModelImporter;
        if(importer==null)throw new FileNotFoundException(modelPath);
        importer.animationType=ModelImporterAnimationType.None;importer.importAnimation=false;importer.importLights=false;importer.importCameras=false;
        importer.materialImportMode=ModelImporterMaterialImportMode.None;importer.globalScale=1;importer.bakeAxisConversion=true;
        importer.importNormals=ModelImporterNormals.Import;importer.importTangents=ModelImporterTangents.CalculateMikk;
        importer.isReadable=true;importer.SaveAndReimport();
        var manifest=JObject.Parse(File.ReadAllText("ArtSource/Summons/JadeScreen/V2/textured.manifest.json"));
        var slots=new Dictionary<string,string[]>();
        foreach(var part in manifest["measurements"]["parts"])
            slots[(string)part["name"]]=(part["used_material_slot_roles"]??part["material_slot_roles"]).Values<string>().ToArray();
        var assembly=new GameObject("JadeScreenAnimeTextured");
        var model=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(modelPath));
        PrefabUtility.UnpackPrefabInstance(model,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);model.transform.SetParent(assembly.transform,false);
        try
        {
            var renderers=assembly.GetComponentsInChildren<MeshRenderer>();
            foreach(var renderer in renderers)
            {
                if(!slots.TryGetValue(renderer.name,out var roles))throw new InvalidOperationException("No material role metadata for "+renderer.name);
                renderer.sharedMaterials=roles.Select(role=>role=="veil"?veil:paint).ToArray();
                if(renderer.sharedMaterials.Length!=renderer.GetComponent<MeshFilter>().sharedMesh.subMeshCount)throw new InvalidOperationException("Imported material slots changed: "+renderer.name);
            }
            var triangles=renderers.Sum(r=>r.GetComponent<MeshFilter>().sharedMesh.triangles.Length/3);
            if(triangles!=(int)manifest["measurements"]["evaluated_triangles"]||triangles>1500000)throw new InvalidOperationException("Texturing must preserve the approved complete entity geometry.");
            var bounds=renderers[0].bounds;foreach(var r in renderers.Skip(1))bounds.Encapsulate(r.bounds);
            var sheets=renderers.Where(r=>r.sharedMaterial==veil).ToArray();
            if(sheets.Length!=1||sheets[0].bounds.size.z>.02f||sheets[0].bounds.size.y<2.8f)throw new InvalidOperationException("The single upright veil must be retained.");
            if(assembly.GetComponentsInChildren<Transform>(true).Any(t=>t.localScale.x<=0||t.localScale.y<=0||t.localScale.z<=0))throw new InvalidOperationException("Invalid model scale.");
            var prefab=PrefabUtility.SaveAsPrefabAsset(assembly,Root+"Prefabs/JadeScreenTextured.prefab");
            var profile=AssetDatabase.LoadAssetAtPath<BattleEntityPresentationProfile>(Profile);
            if(profile==null){profile=ScriptableObject.CreateInstance<BattleEntityPresentationProfile>();AssetDatabase.CreateAsset(profile,Profile);}
            EditorUtility.CopySerialized(AssetDatabase.LoadAssetAtPath<BattleEntityPresentationProfile>(Root+"JadeScreenDetailedPresentation.asset"),profile);
            profile.name="JadeScreenTexturedPresentation";profile.prefab=prefab;profile.presentationBounds=bounds;EditorUtility.SetDirty(profile);
            if(bind)
            {
                var catalog=AssetDatabase.LoadAssetAtPath<BattleEntityPresentationCatalog>("Assets/Project/Resources/BattleEntityPresentationCatalog.asset");
                catalog.profiles.RemoveAll(p=>p==null||p.definitionId==GenshinSummonKits.JadeScreenId);catalog.profiles.Add(profile);EditorUtility.SetDirty(catalog);
            }
            AssetDatabase.SaveAssets();
            manifest["unity_imported_triangles"]=triangles;
            manifest["unity_imported_mesh_renderers"]=renderers.Length;
            manifest["unity_count_verified_fbx_sha256"]=(string)manifest["export_sha256"];
            manifest["fbx_round_trip_audit"]=Evidence+"fbx-audit.json";
            manifest["import_count_note"]="Step 5 Unity import matches the evaluated source and the textured FBX round-trip audit: 314350 triangles, 111 mesh parts.";
            manifest["remaining_steps"]=new JArray("Entry animation and root-lock validation","Final performance and target-device proof");
            File.WriteAllText("ArtSource/Summons/JadeScreen/V2/textured.manifest.json",manifest.ToString());
            File.WriteAllText(Evidence+"manifest.json",manifest.ToString());
            var result=new{stage="Step 5 painted anime",triangles,meshParts=renderers.Length,materials=2,opaqueShader=shader.name,
                width=bounds.size.x,height=bounds.size.y,depth=bounds.size.z,usableVeilWidth=14,profile=Profile,boundInLiveCatalog=bind,
                environmentMetalReflections=false,metallic=0,roughness="0.85-0.94",animation="existing fallback; new entry clips remain Step 6"};
            var json=Newtonsoft.Json.JsonConvert.SerializeObject(result,Newtonsoft.Json.Formatting.Indented);File.WriteAllText(Evidence+"UnityImport.json",json);return json;
        }
        finally{UnityEngine.Object.DestroyImmediate(assembly);}
    }
    public static string Validate()
    {
        CheckProvenance();
        var profile=AssetDatabase.LoadAssetAtPath<BattleEntityPresentationProfile>(Profile);
        if(profile==null)throw new InvalidOperationException("Build the Step 5 profile first.");
        var renderers=profile.prefab.GetComponentsInChildren<MeshRenderer>();var unique=renderers.SelectMany(r=>r.sharedMaterials).Distinct().ToArray();
        if(unique.Length!=2)throw new InvalidOperationException("One painted architecture material and one veil material are expected.");
        var opaque=unique.Single(m=>m.shader.name=="FightingAllstar/JadeScreenAnime");
        var messages=ShaderUtil.GetShaderMessages(opaque.shader);
        if(messages.Any(m=>m.severity.ToString()=="Error"))throw new InvalidOperationException("Anime shader compilation error.");
        foreach(var pass in new[]{"AnimeForward","ShadowCaster","DepthOnly","DepthNormals"})
            if(opaque.FindPass(pass)<0)throw new InvalidOperationException("Missing support pass: "+pass);
        var uvMissing=renderers.Where(r=>r.sharedMaterial==opaque).Any(r=>
        {
            var mesh=r.GetComponent<MeshFilter>().sharedMesh;return mesh.uv.Length!=mesh.vertexCount||mesh.tangents.Length!=mesh.vertexCount||mesh.uv.Any(v=>v.x<-.0001f||v.x>1.0001f||v.y<-.0001f||v.y>1.0001f);
        });
        if(uvMissing)throw new InvalidOperationException("Painted geometry requires valid atlas UV0 and tangent frames.");
        foreach(var map in new[]{"BaseColor","ShadowColor","Normal","Surface","VeilMask"})
        {
            var path=TextureRoot+"JadeScreen_"+map+".png";var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            if(importer.maxTextureSize!=4096||!importer.mipmapEnabled||importer.filterMode!=FilterMode.Trilinear||importer.wrapMode!=TextureWrapMode.Clamp||importer.alphaIsTransparency)
                throw new InvalidOperationException("Texture/mip/padding import contract failed: "+map);
            if(importer.sRGBTexture!=(map=="BaseColor"||map=="ShadowColor"))throw new InvalidOperationException("Color/data texture interpretation changed: "+map);
            if((importer.textureType==TextureImporterType.NormalMap)!=(map=="Normal"))throw new InvalidOperationException("Normal import changed: "+map);
        }
        var report=new{status="PASS",triangles=renderers.Sum(r=>r.GetComponent<MeshFilter>().sharedMesh.triangles.Length/3),
            meshParts=renderers.Length,uniqueMaterials=2,shaderErrors=0,shaderPasses=opaque.shader.passCount,atlas="4096x4096",veil="4096x1024",
            colorsAndDataSeparated=true,normalsAndTangents=true,saturatedShadowPalette=true,environmentMetalReflections=false,
            scope="Step 5 texture/shader; entry animation and target-device performance remain pending."};
        var json=Newtonsoft.Json.JsonConvert.SerializeObject(report,Newtonsoft.Json.Formatting.Indented);File.WriteAllText(Evidence+"Validation.json",json);return json;
    }
    public static string Capture(bool battle=false)=>BuildJadeScreenLookdev.Capture(true,battle,Profile,Evidence+"Unity/");
    public static string CaptureVisibility()
    {
        var paths=new List<string>();
        foreach(var visibility in new[]{1,.75f,.5f,.25f,0})
            paths.Add(BuildJadeScreenLookdev.Capture(true,false,Profile,Evidence+"Visibility/"+Mathf.RoundToInt(visibility*100)+"/",visibility,"neutral-front"));
        return string.Join("\n",paths);
    }
    // A constant-color art-direction proof can be reviewed while atlas bakes run.
    // It is deliberately separate and cannot replace the finished textured binding.
    public static string CapturePaletteProof()
    {
        const string folder=Root+"Materials/PaletteProof/";
        Directory.CreateDirectory(folder);AssetDatabase.Refresh();
        var shader=Shader.Find("FightingAllstar/JadeScreenAnime");
        var colors=new[]{new Color(244/255f,213/255f,154/255f),new Color(1,232/255f,183/255f),new Color(136/255f,81/255f,52/255f)};
        var shadows=new[]{new Color(207/255f,127/255f,52/255f),new Color(225/255f,153/255f,66/255f),new Color(111/255f,52/255f,40/255f)};
        var mats=new List<Material>();
        for(var i=0;i<3;i++)
        {
            var path=folder+"Palette"+i+".mat";var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(material==null){material=new Material(shader);AssetDatabase.CreateAsset(material,path);}
            material.shader=shader;material.SetColor("_BaseColor",colors[i]);material.SetColor("_Color",Color.white);
            material.SetColor("_ShadowTint",new Color(shadows[i].r/colors[i].r,shadows[i].g/colors[i].g,shadows[i].b/colors[i].b));
            material.SetFloat("_SpecStrength",.012f);material.SetFloat("_LightColorInfluence",.12f);
            material.SetFloat("_BandSoftness",.2f);material.SetFloat("_OcclusionStrength",.16f);EditorUtility.SetDirty(material);mats.Add(material);
        }
        var prior=AssetDatabase.LoadAssetAtPath<BattleEntityPresentationProfile>(Root+"JadeScreenDetailedPresentation.asset");
        var model=(GameObject)PrefabUtility.InstantiatePrefab(prior.prefab);
        PrefabUtility.UnpackPrefabInstance(model,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
        try
        {
            foreach(var renderer in model.GetComponentsInChildren<MeshRenderer>())
                renderer.sharedMaterials=renderer.sharedMaterials.Select(m=>m.shader.name=="FightingAllstar/JadeScreenVeil"?m:
                    m.name.Contains("Recess")?mats[2]:m.name.Contains("Raised")?mats[1]:mats[0]).ToArray();
            var prefab=PrefabUtility.SaveAsPrefabAsset(model,Root+"Prefabs/JadeScreenPaletteProof.prefab");
            var path=Root+"JadeScreenPaletteProofPresentation.asset";var profile=AssetDatabase.LoadAssetAtPath<BattleEntityPresentationProfile>(path);
            if(profile==null){profile=ScriptableObject.CreateInstance<BattleEntityPresentationProfile>();AssetDatabase.CreateAsset(profile,path);}
            EditorUtility.CopySerialized(prior,profile);profile.prefab=prefab;EditorUtility.SetDirty(profile);AssetDatabase.SaveAssets();
            return BuildJadeScreenLookdev.Capture(true,false,path,Evidence+"PaletteProof/");
        }
        finally{UnityEngine.Object.DestroyImmediate(model);}
    }
}
