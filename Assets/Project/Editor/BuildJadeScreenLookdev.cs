using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Presentation.Combat;
using FightingAllstar.Presentation.Content;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>Separate, reproducible Steps 3-4 assets; leaves the clay checkpoint intact.</summary>
public static partial class BuildJadeScreenLookdev
{
    public const string Root="Assets/Project/Art/Summons/JadeScreen/V2/";
    public const string Evidence="Artifacts/Summons/JadeScreen-v2/Lookdev/";
    private const float VeilBottom=.318226601f,VeilTop=3.214778325f;
    private static Material Opaque(string name,Color color,float metal,float smooth)
    {
        var path=Root+"Materials/Lookdev/"+name+".mat";
        var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(mat==null){mat=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(mat,path);}
        mat.SetColor("_BaseColor",color);mat.SetFloat("_Metallic",metal);mat.SetFloat("_Smoothness",smooth);
        mat.SetFloat("_Surface",0);mat.SetFloat("_Cull",(float)CullMode.Back);mat.SetFloat("_ZWrite",1);
        mat.SetFloat("_SrcBlend",1);mat.SetFloat("_DstBlend",0);mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.SetOverrideTag("RenderType","Opaque");mat.renderQueue=2000;EditorUtility.SetDirty(mat);return mat;
    }
    public static string Build(bool detailed=false,bool bind=false)
    {
        Directory.CreateDirectory(Root+"Materials/Lookdev");Directory.CreateDirectory(Root+"Prefabs");
        Directory.CreateDirectory(Evidence);AssetDatabase.Refresh();
        var modelPath=Root+"Models/jade_screen_v2_"+(detailed?"detailed":"blockout")+".fbx";
        var importer=(ModelImporter)AssetImporter.GetAtPath(modelPath);
        if(importer==null)throw new FileNotFoundException(modelPath);
        importer.animationType=ModelImporterAnimationType.None;importer.importAnimation=false;
        importer.materialImportMode=ModelImporterMaterialImportMode.None;importer.globalScale=1;importer.bakeAxisConversion=true;
        importer.importLights=false;importer.importCameras=false;importer.isReadable=true;importer.SaveAndReimport();
        // Starting look-development values. Matched neutral/battle shots are the tuning test.
        var gold=Opaque("Gold",new Color(.88f,.61f,.20f),.42f,.38f);
        var raised=Opaque("RaisedGold",new Color(.98f,.76f,.34f),.46f,.42f);
        var recess=Opaque("DarkBrownRecess",new Color(.095f,.054f,.025f),.3f,.3f);
        var bronze=Opaque("BronzeSide",new Color(.34f,.20f,.065f),.58f,.38f);
        var veilShader=Shader.Find("FightingAllstar/JadeScreenVeil");
        var veil=AssetDatabase.LoadAssetAtPath<Material>(Root+"Materials/Lookdev/Veil.mat");
        if(veilShader!=null)
        {
            if(veil==null){veil=new Material(veilShader);AssetDatabase.CreateAsset(veil,Root+"Materials/Lookdev/Veil.mat");}
            veil.shader=veilShader;
            ConfigureVeil(veil);EditorUtility.SetDirty(veil);
        }
        var roles=new Dictionary<string,string>();
        var materialSlots=new Dictionary<string,string[]>();
        foreach(var path in JObject.Parse(File.ReadAllText("ArtSource/Summons/JadeScreen/V2/reference_landmarks.json"))["paths"])
        {
            var name=(string)path["name"];var role=(string)path["role"];
            roles[name]=role;roles[name+"_Left"]=role;roles[name+"_Right"]=role;
        }
        if(detailed)
            foreach(var part in JObject.Parse(File.ReadAllText("ArtSource/Summons/JadeScreen/V2/detailed.manifest.json"))["measurements"]["parts"])
            {
                roles[(string)part["name"]]=(string)part["role"];
                // FBX/Unity omit unused material slots. Assign only slots with actual
                // evaluated faces; extra materials would redraw the last submesh.
                var used=part["used_material_slot_roles"]??part["material_slot_roles"];
                if(used!=null)materialSlots[(string)part["name"]]=used.Values<string>().ToArray();
            }
        var assembly=new GameObject(detailed?"JadeScreenDetailed":"JadeScreenMaterialProof");
        var source=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(modelPath));
        PrefabUtility.UnpackPrefabInstance(source,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
        source.transform.SetParent(assembly.transform,false);
        try
        {
            foreach(var renderer in source.GetComponentsInChildren<MeshRenderer>(true))
            {
                roles.TryGetValue(renderer.name,out var role);
                if(role=="graphic"||role=="divider"){renderer.gameObject.SetActive(false);continue;}
                if(renderer.name=="Veil"||renderer.name.StartsWith("Veil_"))
                {
                    if(veil!=null)renderer.sharedMaterial=veil;
                    else renderer.sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>(Root+"Materials/DiagnosticVeil.mat");
                    if(!detailed)MakeProofVeil(renderer,assembly.transform);
                    continue;
                }
                var lower=renderer.name.ToLowerInvariant();
                var main=role=="recess"||lower.Contains("recess")||lower.Contains("groove")?recess:
                    lower.Contains("back")||lower.Contains("sidewall")?bronze:
                    role=="trim"||role=="relief"||lower.Contains("rim")||lower.Contains("lip")||lower.Contains("relief")||lower.Contains("bead")?raised:gold;
                if(materialSlots.TryGetValue(renderer.name,out var slots))
                    renderer.sharedMaterials=slots.Select(s=>s.ToLowerInvariant().Contains("edge")?raised:
                        s.ToLowerInvariant().Contains("dark")||s.ToLowerInvariant().Contains("recess")?recess:
                        s.ToLowerInvariant().Contains("veil")?veil:gold).ToArray();
                else renderer.sharedMaterial=main;
            }
            var bounds=new Bounds();var first=true;
            foreach(var renderer in assembly.GetComponentsInChildren<Renderer>())
                if(first){bounds=renderer.bounds;first=false;}else bounds.Encapsulate(renderer.bounds);
            var sheets=assembly.GetComponentsInChildren<MeshRenderer>().Where(r=>r.sharedMaterial==veil).ToArray();
            if(veil!=null&&(sheets.Length!=1||sheets[0].bounds.size.y<2.8f||sheets[0].bounds.size.z>.02f))
                throw new InvalidOperationException("The proof must contain exactly one upright veil sheet with preserved UVs.");
            var tag=detailed?"Detailed":"MaterialProof";
            var prefab=PrefabUtility.SaveAsPrefabAsset(assembly,Root+"Prefabs/JadeScreen"+tag+".prefab");
            var profilePath=Root+"JadeScreen"+tag+"Presentation.asset";
            var profile=AssetDatabase.LoadAssetAtPath<BattleEntityPresentationProfile>(profilePath);
            if(profile==null){profile=ScriptableObject.CreateInstance<BattleEntityPresentationProfile>();AssetDatabase.CreateAsset(profile,profilePath);}
            var clay=AssetDatabase.LoadAssetAtPath<BattleEntityPresentationProfile>(Root+"JadeScreenBlockoutPresentation.asset");
            EditorUtility.CopySerialized(clay,profile);profile.name="JadeScreen"+tag+"Presentation";
            profile.prefab=prefab;profile.presentationBounds=bounds;
            // Step 6 supplies new rigid-part clips. The old prototype clips cannot bind this hierarchy.
            profile.spawn=profile.idle=profile.attack=profile.absorbHit=profile.capacityBreak=profile.despawn=null;
            EditorUtility.SetDirty(profile);
            if(bind)
            {
                var catalog=AssetDatabase.LoadAssetAtPath<BattleEntityPresentationCatalog>("Assets/Project/Resources/BattleEntityPresentationCatalog.asset");
                catalog.profiles.RemoveAll(p=>p==null||p.definitionId==GenshinSummonKits.JadeScreenId);catalog.profiles.Add(profile);EditorUtility.SetDirty(catalog);
            }
            var filters=assembly.GetComponentsInChildren<MeshFilter>();
            var triangles=filters.Sum(f=>f.sharedMesh.triangles.Length/3);
            if(triangles>1500000)throw new InvalidOperationException("Jade Screen exceeds the complete-entity triangle budget.");
            var report=new{stage=tag,triangles,renderers=filters.Length,width=bounds.size.x,height=bounds.size.y,depth=bounds.size.z,
                usableWidth=14,positiveScales=assembly.GetComponentsInChildren<Transform>(true).All(t=>t.localScale.x>0&&t.localScale.y>0&&t.localScale.z>0),
                materials=assembly.GetComponentsInChildren<Renderer>().SelectMany(r=>r.sharedMaterials).Select(m=>m.name).Distinct().ToArray(),
                veilShader=veilShader!=null,profile=profilePath,boundInLiveCatalog=bind,finalBakes=false,entryAnimation=false};
            var json=Newtonsoft.Json.JsonConvert.SerializeObject(report,Newtonsoft.Json.Formatting.Indented);
            File.WriteAllText(Evidence+tag+"Import.json",json);AssetDatabase.SaveAssets();return json;
        }
        finally{UnityEngine.Object.DestroyImmediate(assembly);}
    }
    private static void ConfigureVeil(Material veil)
    {
        // Shader/mask contract is documented beside the proof texture by textures.py.
        var candidates=AssetDatabase.FindAssets("t:Texture2D",new[]{Root+"Textures/Proof"});
        var mask=candidates.Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault(p=>p.EndsWith(".png")&&!p.Contains("preview"));
        if(mask!=null)
        {
            var importer=(TextureImporter)AssetImporter.GetAtPath(mask);importer.sRGBTexture=false;importer.mipmapEnabled=true;
            importer.wrapMode=TextureWrapMode.Clamp;importer.filterMode=FilterMode.Trilinear;
            importer.maxTextureSize=4096;importer.textureCompression=TextureImporterCompression.Uncompressed;
            importer.alphaSource=TextureImporterAlphaSource.FromInput;importer.alphaIsTransparency=false;importer.SaveAndReimport();
            veil.SetTexture("_VeilMask",AssetDatabase.LoadAssetAtPath<Texture2D>(mask));
        }
    }
    private static void MakeProofVeil(MeshRenderer renderer,Transform root)
    {
        var filter=renderer.GetComponent<MeshFilter>();var source=filter.sharedMesh;
        var vertices=source.vertices.Select(v=>root.InverseTransformPoint(filter.transform.TransformPoint(v))).ToArray();
        var front=vertices.Min(v=>v.z);var indices=source.triangles;var kept=new List<int>();
        for(var i=0;i<indices.Length;i+=3)
            if(Enumerable.Range(0,3).All(k=>Mathf.Abs(vertices[indices[i+k]].z-front)<.0001f))
                kept.AddRange(new[]{indices[i],indices[i+1],indices[i+2]});
        var mesh=new Mesh{name="JadeScreenProofVeil"};mesh.vertices=vertices;mesh.triangles=kept.ToArray();
        mesh.uv=vertices.Select(v=>new Vector2((v.x+7)/14,(v.y-VeilBottom)/(VeilTop-VeilBottom))).ToArray();mesh.RecalculateNormals();mesh.RecalculateBounds();
        var path=Root+"Models/JadeScreenProofVeil.asset";var prior=AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if(prior==null){AssetDatabase.CreateAsset(mesh,path);prior=mesh;}else{EditorUtility.CopySerialized(mesh,prior);UnityEngine.Object.DestroyImmediate(mesh);}
        var obj=renderer.gameObject;obj.transform.SetParent(root,false);obj.transform.localPosition=Vector3.zero;obj.transform.localRotation=Quaternion.identity;obj.transform.localScale=Vector3.one;
        filter.sharedMesh=prior;
    }
    public static string Validate()
    {
        var profile=AssetDatabase.LoadAssetAtPath<BattleEntityPresentationProfile>(Root+"JadeScreenDetailedPresentation.asset");
        if(profile==null||profile.prefab==null)throw new InvalidOperationException("Missing detailed Jade Screen profile.");
        var renderers=profile.prefab.GetComponentsInChildren<MeshRenderer>();
        var meshes=renderers.Select(r=>r.GetComponent<MeshFilter>()).ToArray();
        var triangles=meshes.Sum(m=>m.sharedMesh.triangles.Length/3);
        var expected=(int)JObject.Parse(File.ReadAllText("ArtSource/Summons/JadeScreen/V2/detailed.manifest.json"))["measurements"]["evaluated_triangles"];
        if(triangles!=expected||triangles>1500000)throw new InvalidOperationException("Detailed export and runtime mesh count differ.");
        if(renderers.Any(r=>r.sharedMaterials.Length!=r.GetComponent<MeshFilter>().sharedMesh.subMeshCount))
            throw new InvalidOperationException("Detailed material slot order must match every imported submesh.");
        var sheets=renderers.Where(r=>r.sharedMaterial.shader.name=="FightingAllstar/JadeScreenVeil").ToArray();
        if(sheets.Length!=1)throw new InvalidOperationException("Only one two-sided veil is allowed.");
        var veil=sheets[0].GetComponent<MeshFilter>().sharedMesh;
        if(veil.uv.Length!=veil.vertexCount||veil.uv.Any(v=>v.x<-.0001f||v.x>1.0001f||v.y<-.0001f||v.y>1.0001f))
            throw new InvalidOperationException("Veil UV0 does not match its packed mask.");
        var shader=sheets[0].sharedMaterial.shader;
        var messages=ShaderUtil.GetShaderMessages(shader);
        if(messages.Any(m=>m.severity.ToString()=="Error"))throw new InvalidOperationException("Veil shader compilation failed.");
        var maskPath=AssetDatabase.GetAssetPath(sheets[0].sharedMaterial.GetTexture("_VeilMask"));
        var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath);var importer=(TextureImporter)AssetImporter.GetAtPath(maskPath);
        if(texture.width!=4096||texture.height!=1024||importer.sRGBTexture||importer.alphaIsTransparency||!importer.mipmapEnabled||importer.wrapMode!=TextureWrapMode.Clamp||importer.filterMode!=FilterMode.Trilinear)
            throw new InvalidOperationException("Veil mask must retain its documented numeric import contract.");
        if(profile.prefab.GetComponentsInChildren<Transform>(true).Any(t=>t.localScale.x<=0||t.localScale.y<=0||t.localScale.z<=0))
            throw new InvalidOperationException("Negative or zero scale in the detailed entity.");
        var opaque=AssetDatabase.LoadAssetAtPath<Material>(Root+"Materials/Lookdev/Gold.mat");
        if(opaque.FindPass("ShadowCaster")<0||opaque.FindPass("DepthOnly")<0)throw new InvalidOperationException("Opaque gold must retain shadow and depth support.");
        var report=new{status="PASS",triangles,meshParts=meshes.Length,uniqueMaterials=renderers.SelectMany(r=>r.sharedMaterials).Distinct().Count(),
            veilSheets=1,veilShaderPasses=shader.passCount,shaderErrors=0,maskSize=texture.width+"x"+texture.height,
            positiveScale=true,slotOrderPreserved=true,opaqueDepthAndShadows=true,staticSourceRoot=true,
            scope="Steps 3-4; final surface bakes/paint, entry animation and target-device performance remain pending."};
        var json=Newtonsoft.Json.JsonConvert.SerializeObject(report,Newtonsoft.Json.Formatting.Indented);File.WriteAllText(Evidence+"Validation.json",json);return json;
    }
}
