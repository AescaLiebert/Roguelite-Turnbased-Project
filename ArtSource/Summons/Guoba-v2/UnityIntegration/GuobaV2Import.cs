// Editor-only source for the private validation project. Do not install this
// file in the live project's Assets while its user-owned play session is active.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public static class GuobaV2Import
{
    public const string AssetRoot = "Assets/Project/Art/Summons/GuobaV2";
    static readonly string[] Names = { "Guoba_Idle", "Guoba_Summon", "Guoba_Attack", "Guoba_Despawn" };
    static string sourceProject, output;
    static string Source => Path.Combine(sourceProject, "ArtSource/Summons/Guoba-v2");
    static string PathIn(string relative) => AssetRoot + "/" + relative;
    static string Arg(string key, string fallback)
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, key);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : fallback;
    }
    static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = path.Substring(0,path.LastIndexOf('/'));
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent,path.Substring(path.LastIndexOf('/')+1));
    }
    static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
    static void Copy(string src, string dst)
    {
        Require(dst.StartsWith(AssetRoot + "/", StringComparison.Ordinal), "Write outside GuobaV2 assets rejected");
        Directory.CreateDirectory(Path.GetDirectoryName(dst));
        File.Copy(src, dst, true);
    }
    [Serializable] public sealed class ClipReport
    {
        public string name; public float duration; public bool loop; public int curves;
        public float maximumBoneMotion; public float maximumVertexMotion;
        public float rootYStart, rootYEnd, rootYMaximum, rootScaleStart, rootScaleEnd;
        public float boundsYStart, boundsYEnd, boundsYMaximum;
        public bool finite; public string[] renders;
    }
    [Serializable] public sealed class MeshReport
    {
        public string name; public int vertices, triangles, bones, bindposes, maximumInfluences;
        public float maximumWeightSumError; public bool finite, normalizedWeights;
    }
    [Serializable] public sealed class Report
    {
        public string status, unityVersion, graphicsDevice, graphicsAPI, colorSpace, sourceModel, prefab, previewScene;
        public string importedFbxSha256;
        public string activeColorSpace;
        public string renderMethod = "Unity BakeMesh samples of imported skinned geometry, rendered through URP; editor capture does not rely on stale GPU skin caches";
        public bool controllerPlaybackValidated;
        public bool cullingBoundsValidated;
        public string scope = "Isolated Unity model import, Generic rig, animation sampling and real-URP character renders. No legacy replacement, gameplay scene edit or frame-time certification.";
        public string facePolicy = "Closed cream muzzle, no visible mouth. Fire socket is a hidden bone marker.";
        public int triangles, trianglesAllLods, firePreviewMaximumTriangles, triangleBudget = 1500000;
        public int[] lodTriangles;
        public float height; public bool genericAvatar, hasFireSocket, noRuntimeScripts;
        public string fireSocketPath; public MeshReport[] meshes; public ClipReport[] clips;
        public string exception;
    }
    public static void Run()
    {
        sourceProject = Path.GetFullPath(Arg("-guobaSourceProject", Directory.GetCurrentDirectory()));
        output = Path.GetFullPath(Arg("-guobaOutput", Path.Combine(sourceProject, "Artifacts/Summons/Guoba-v2/Stage07-08/Unity")));
        Directory.CreateDirectory(output);
        Report report = new Report { unityVersion = Application.unityVersion, graphicsDevice = SystemInfo.graphicsDeviceName,
            graphicsAPI = SystemInfo.graphicsDeviceType.ToString(), colorSpace = PlayerSettings.colorSpace.ToString() };
        try
        {
            Require(Path.GetFullPath(Application.dataPath + "/..") != sourceProject,
                "Run this importer only in its isolated validation project");
            // A fresh private batch project opens an untitled scene. Unity
            // refuses an additive scene until that bootstrap has a saved path.
            Scene bootstrap = SceneManager.GetActiveScene();
            if (bootstrap.IsValid() && string.IsNullOrEmpty(bootstrap.path))
            {
                EnsureFolder("Assets/GuobaValidation");
                Require(EditorSceneManager.SaveScene(bootstrap,"Assets/GuobaValidation/Bootstrap.unity"),
                    "Private bootstrap scene save failed");
            }
            // Only this private validation project's setting is changed. Main
            // project settings are never copied back with the generated art.
            PlayerSettings.colorSpace = Arg("-guobaColorSpace", "Linear") == "Gamma" ? ColorSpace.Gamma : ColorSpace.Linear;
            report.colorSpace = PlayerSettings.colorSpace.ToString();
            report.activeColorSpace = QualitySettings.activeColorSpace.ToString();
            Require(report.activeColorSpace == report.colorSpace,"Restart the private editor in the requested color space before validation");
            ImportSources();
            Material material = BuildMaterial();
            string modelPath = PathIn("Models/GuobaV2.fbx");
            ConfigureModel(modelPath);
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            Require(model != null, "FBX model unavailable after import");
            AnimationClip[] clips = ExtractClips(modelPath);
            AnimatorController controller = BuildController(clips);
            GameObject prefab = BuildPrefab(model, material, controller, clips, out string socketPath);
            report.sourceModel = modelPath;
            using (SHA256 hash = SHA256.Create()) report.importedFbxSha256 = BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(modelPath))).Replace("-","").ToLowerInvariant();
            report.prefab = AssetDatabase.GetAssetPath(prefab);
            report.previewScene = BuildPreviewScene(prefab);
            report.fireSocketPath = socketPath;
            report.hasFireSocket = !string.IsNullOrEmpty(socketPath);
            report.firePreviewMaximumTriangles = 96;
            report.noRuntimeScripts = prefab.GetComponentsInChildren<MonoBehaviour>(true).Length == 0;
            report.genericAvatar = prefab.GetComponent<Animator>().avatar != null && prefab.GetComponent<Animator>().avatar.isValid && !prefab.GetComponent<Animator>().avatar.isHuman;
            report.meshes = ValidateMeshes(prefab);
            report.trianglesAllLods = report.meshes.Sum(x => x.triangles);
            report.lodTriangles = Enumerable.Range(0,3).Select(lod => report.meshes.Where(x => x.name.EndsWith("_LOD" + lod,StringComparison.Ordinal)).Sum(x => x.triangles)).ToArray();
            Require(report.lodTriangles.All(x => x > 0), "Three complete runtime LODs required");
            report.triangles = report.lodTriangles.Max();
            report.height = BoundsOf(prefab).size.y;
            Require(report.triangles + report.firePreviewMaximumTriangles <= report.triangleBudget, "Runtime triangle budget exceeded");
            Require(report.genericAvatar && report.hasFireSocket && report.noRuntimeScripts, "Rig/prefab contract failed");
            report.clips = ValidateAndRender(prefab, clips);
            report.cullingBoundsValidated = true;
            report.controllerPlaybackValidated = ValidateController(prefab);
            Require(!ShaderUtil.GetShaderMessages(material.shader).Any(x => x.severity.ToString() == "Error"), "GPU render exposed a toon shader compiler error");
            AssetDatabase.SaveAssets();
            report.status = "PASS_REQUIRES_VISUAL_REVIEW";
        }
        catch (Exception error) { report.status = "FAIL"; report.exception = error.ToString(); Debug.LogException(error); }
        File.WriteAllText(Path.Combine(output, "unity_import_validation.json"), JsonUtility.ToJson(report, true));
        Debug.Log("Guoba v2 integration: " + report.status);
        EditorApplication.Exit(report.status == "FAIL" ? 1 : 0);
    }
    static void ImportSources()
    {
        Copy(Path.Combine(Source, "Export/GuobaV2.fbx"), PathIn("Models/GuobaV2.fbx"));
        foreach (string name in new[] { "GuobaToon.shader", "GuobaToonInput.hlsl", "GuobaOutline.shader" })
            Copy(Path.Combine(Source, "UnityShader", name), PathIn("Shaders/" + name));
        // Stage 6 remains an unchanged Linear-only source checkpoint. The live
        // project currently uses Gamma; this integration copy explicitly decodes
        // endpoints before palette blending and encodes the final output there.
        string includePath = PathIn("Shaders/GuobaToonInput.hlsl");
        string include = File.ReadAllText(includePath);
        include = include.Replace("half4 GuobaFragment(GuobaVaryings input) : SV_Target", @"half3 GuobaDisplayOutput(half3 linearColor)
{
    #if defined(UNITY_COLORSPACE_GAMMA)
        return LinearToSRGB(linearColor);
    #else
        return linearColor;
    #endif
}

half4 GuobaFragment(GuobaVaryings input) : SV_Target");
        include = include.Replace("half4 control = saturate(SAMPLE_TEXTURE2D(_ControlMap, sampler_ControlMap, input.uv));", @"half4 control = saturate(SAMPLE_TEXTURE2D(_ControlMap, sampler_ControlMap, input.uv));
    #if defined(UNITY_COLORSPACE_GAMMA)
        baseColor = SRGBToLinear(baseColor);
        shadowColor = SRGBToLinear(shadowColor);
    #endif");
        include = include.Replace("return half4(baseColor, 1);", "return half4(GuobaDisplayOutput(baseColor), 1);");
        include = include.Replace("return half4(shadowColor, 1);", "return half4(GuobaDisplayOutput(shadowColor), 1);");
        include = include.Replace("return half4(MixFog(color, input.fogFactor), 1);", "return half4(MixFog(GuobaDisplayOutput(color), input.fogFactor), 1);");
        File.WriteAllText(includePath,include);
        Copy(Path.Combine(Source, "UnityIntegration/GuobaFirePreview.shader"), PathIn("Shaders/GuobaFirePreview.shader"));
        foreach (string name in new[] { "Guoba_BaseColor", "Guoba_ShadowColor", "Guoba_ControlMap" })
            Copy(Path.Combine(Source, "Textures", name + ".png"), PathIn("Textures/" + name + ".png"));
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        foreach (string name in new[] { "Guoba_BaseColor", "Guoba_ShadowColor", "Guoba_ControlMap" })
        {
            TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(PathIn("Textures/" + name + ".png"));
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = name != "Guoba_ControlMap";
            importer.alphaIsTransparency = false;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Trilinear;
            importer.mipmapEnabled = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = 4096;
            importer.isReadable = false;
            importer.SaveAndReimport();
        }
    }
    static Material BuildMaterial()
    {
        Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(PathIn("Shaders/GuobaToon.shader"));
        Require(shader != null && shader.isSupported, "Toon shader missing/unsupported");
        Require(!ShaderUtil.GetShaderMessages(shader).Any(x => x.severity.ToString() == "Error"), "Toon shader compiler errors");
        Material material = new Material(shader) { name = "GuobaV2_AuthoredPalette" };
        material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(PathIn("Textures/Guoba_BaseColor.png")));
        material.SetTexture("_ShadowMap", AssetDatabase.LoadAssetAtPath<Texture2D>(PathIn("Textures/Guoba_ShadowColor.png")));
        material.SetTexture("_ControlMap", AssetDatabase.LoadAssetAtPath<Texture2D>(PathIn("Textures/Guoba_ControlMap.png")));
        material.SetColor("_BaseColor", Color.white); material.SetColor("_ShadowColor", Color.white);
        material.SetFloat("_ToonThreshold", .43f); material.SetFloat("_ToonSoftness", .14f);
        material.SetFloat("_OcclusionStrength", .25f); material.SetFloat("_RimStrength", .06f);
        material.SetFloat("_SpecularStrength", 0); material.SetFloat("_DebugView", 0);
        EnsureFolder(PathIn("Materials"));
        SaveAsset(material, PathIn("Materials/GuobaV2_AuthoredPalette.mat"));
        return AssetDatabase.LoadAssetAtPath<Material>(PathIn("Materials/GuobaV2_AuthoredPalette.mat"));
    }
    static void SaveAsset(UnityEngine.Object value, string path)
    {
        UnityEngine.Object existing = AssetDatabase.LoadMainAssetAtPath(path);
        if (existing != null) { EditorUtility.CopySerialized(value, existing); UnityEngine.Object.DestroyImmediate(value); }
        else AssetDatabase.CreateAsset(value, path);
    }
    static void ConfigureModel(string path)
    {
        ModelImporter importer = (ModelImporter)AssetImporter.GetAtPath(path);
        importer.animationType = ModelImporterAnimationType.Generic;
        importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        importer.motionNodeName = "Root";
        importer.importAnimation = true;
        importer.importBlendShapes = false;
        importer.importCameras = false; importer.importLights = false;
        importer.materialImportMode = ModelImporterMaterialImportMode.None;
        importer.isReadable = true;
        importer.importNormals = ModelImporterNormals.Import;
        importer.importTangents = ModelImporterTangents.None;
        importer.meshCompression = ModelImporterMeshCompression.Off;
        importer.animationCompression = ModelImporterAnimationCompression.Off;
        importer.skinWeights = ModelImporterSkinWeights.Custom;
        importer.maxBonesPerVertex = 4;
        importer.minBoneWeight = .00001f;
        importer.optimizeGameObjects = false;
        importer.addCollider = false;
        importer.globalScale = 1;
        importer.bakeAxisConversion = true;
        ModelImporterClipAnimation[] definitions = importer.defaultClipAnimations;
        Require(definitions.Length >= 4, "FBX does not contain four exported action takes");
        foreach (ModelImporterClipAnimation clip in definitions)
        {
            string canonical = Names.FirstOrDefault(x => clip.name.Contains(x));
            if (canonical == null) continue;
            clip.name = canonical; clip.loopTime = canonical == "Guoba_Idle";
            clip.loopPose = false; clip.lockRootHeightY = true;
            clip.lockRootPositionXZ = true; clip.lockRootRotation = true;
            clip.keepOriginalOrientation = true; clip.keepOriginalPositionY = true; clip.keepOriginalPositionXZ = true;
        }
        importer.clipAnimations = definitions;
        importer.SaveAndReimport();
    }
    static AnimationClip[] ExtractClips(string modelPath)
    {
        AnimationClip[] imported = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<AnimationClip>().Where(x => !x.name.StartsWith("__preview__")).ToArray();
        EnsureFolder(PathIn("Animations"));
        List<AnimationClip> result = new List<AnimationClip>();
        foreach (string name in Names)
        {
            AnimationClip match = imported.FirstOrDefault(x => x.name == name) ?? imported.FirstOrDefault(x => x.name.Contains(name));
            Require(match != null, "Missing clip " + name + "; found: " + string.Join(",", imported.Select(x => x.name)));
            AnimationClip copy = UnityEngine.Object.Instantiate(match); copy.name = name;
            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(copy);
            settings.loopTime = name == "Guoba_Idle"; settings.loopBlend = false;
            AnimationUtility.SetAnimationClipSettings(copy, settings);
            copy.events = Array.Empty<AnimationEvent>();
            string path = PathIn("Animations/" + name + ".anim");
            SaveAsset(copy, path); result.Add(AssetDatabase.LoadAssetAtPath<AnimationClip>(path));
        }
        return result.ToArray();
    }
    static AnimatorController BuildController(AnimationClip[] clips)
    {
        string path = PathIn("Animations/GuobaV2.controller");
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(path) != null) AssetDatabase.DeleteAsset(path);
        AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(path);
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        AnimatorState[] states = clips.Select((clip, i) => { AnimatorState state = machine.AddState(clip.name, new Vector3(300, i * 100)); state.motion = clip; state.writeDefaultValues = true; return state; }).ToArray();
        machine.defaultState = states[0];
        for (int i = 1; i < Names.Length; i++)
        {
            string trigger = Names[i].Substring("Guoba_".Length);
            controller.AddParameter(trigger, AnimatorControllerParameterType.Trigger);
            AnimatorStateTransition transition = machine.AddAnyStateTransition(states[i]);
            transition.AddCondition(AnimatorConditionMode.If, 0, trigger);
            transition.hasExitTime = false; transition.duration = .04f; transition.hasFixedDuration = true; transition.canTransitionToSelf = false;
            if (i < 3)
            {
                AnimatorStateTransition back = states[i].AddTransition(states[0]);
                back.hasExitTime = true; back.exitTime = 1; back.hasFixedDuration = true; back.duration = .06f;
            }
        }
        return controller;
    }
    static GameObject BuildPrefab(GameObject model, Material material, AnimatorController controller, AnimationClip[] clips, out string socketPath)
    {
        Scene preview = EditorSceneManager.NewPreviewScene();
        try
        {
            GameObject root = (GameObject)PrefabUtility.InstantiatePrefab(model, preview);
            root.name = "GuobaV2";
            // The imported mesh's face points -Z. Normalize the delivered
            // prefab to Unity +Z without changing the reviewed FBX data.
            root.transform.rotation = Quaternion.Euler(0,180,0);
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true)) renderer.sharedMaterials = Enumerable.Repeat(material, renderer.sharedMaterials.Length).ToArray();
            LODGroup lodGroup = root.GetComponent<LODGroup>() ?? root.AddComponent<LODGroup>();
            Renderer[] skinRenderers = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Cast<Renderer>().ToArray();
            float[] thresholds = { .35f,.16f,.02f };
            LOD[] lods = Enumerable.Range(0,3).Select(lod => new LOD(thresholds[lod],skinRenderers.Where(x => x.name.EndsWith("_LOD" + lod,StringComparison.Ordinal)).ToArray())).ToArray();
            Require(lods.All(x => x.renderers.Length == 7), "Each LOD must contain body, head, two eyes, nose, pepper and stem");
            lodGroup.SetLODs(lods); lodGroup.fadeMode = LODFadeMode.None; lodGroup.RecalculateBounds();
            Animator animator = root.GetComponent<Animator>() ?? root.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller; animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            Transform socket = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == "FireSocket");
            Require(socket != null, "Exported FireSocket bone missing");
            socketPath = AnimationUtility.CalculateTransformPath(socket, root.transform);
            GameObject fire = new GameObject("FirePreview"); fire.transform.SetParent(socket, false);
            // FBX bones retain bone-axis conventions. Align the review cone's
            // local +Z to the character's explicit Unity +Z forward at bind,
            // then keep the local correction as the socket follows the head.
            fire.transform.rotation = Quaternion.identity;
            fire.transform.position = socket.position + Vector3.forward * .05f;
            fire.transform.localScale = Vector3.zero;
            ParticleSystem system = fire.AddComponent<ParticleSystem>();
            var main = system.main; main.loop = true; main.playOnAwake = true; main.duration = 1;
            main.startLifetime = .28f; main.startSpeed = 2.2f; main.startSize = .23f; main.maxParticles = 48;
            main.simulationSpace = ParticleSystemSimulationSpace.Local; main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startColor = new Color(1, .58f, .11f, .9f); main.useUnscaledTime = false;
            var emission = system.emission; emission.rateOverTime = 60;
            var shape = system.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 8; shape.radius = .025f;
            var colors = system.colorOverLifetime; colors.enabled = true;
            Gradient gradient = new Gradient(); gradient.SetKeys(new[] { new GradientColorKey(new Color(1,.94f,.42f),0), new GradientColorKey(new Color(1,.28f,.05f),1) }, new[] { new GradientAlphaKey(.8f,0), new GradientAlphaKey(0,1) }); colors.color = gradient;
            var size = system.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0,.4f,1,1.4f));
            ParticleSystemRenderer particleRenderer = fire.GetComponent<ParticleSystemRenderer>();
            Material flame = new Material(AssetDatabase.LoadAssetAtPath<Shader>(PathIn("Shaders/GuobaFirePreview.shader"))) { name = "GuobaV2_FirePreview" };
            SaveAsset(flame, PathIn("Materials/GuobaV2_FirePreview.mat"));
            particleRenderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(PathIn("Materials/GuobaV2_FirePreview.mat"));
            particleRenderer.shadowCastingMode = ShadowCastingMode.Off; particleRenderer.receiveShadows = false;
            string firePath = socketPath + "/FirePreview";
            foreach (AnimationClip clip in clips)
                foreach (string axis in new[] { "x", "y", "z" })
                {
                    AnimationCurve curve = clip.name == "Guoba_Attack"
                        ? new AnimationCurve(new Keyframe(0,0),new Keyframe(.479f,0),new Keyframe(.48f,1),new Keyframe(.95f,1),new Keyframe(.951f,0),new Keyframe(clip.length,0))
                        : AnimationCurve.Constant(0,clip.length,0);
                    AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(firePath, typeof(Transform), "m_LocalScale." + axis), curve);
                    EditorUtility.SetDirty(clip);
                }
            SetAnimatedBounds(root,clips);
            lodGroup.RecalculateBounds();
            EnsureFolder(PathIn("Prefabs"));
            return PrefabUtility.SaveAsPrefabAsset(root, PathIn("Prefabs/GuobaV2.prefab"));
        }
        finally { EditorSceneManager.ClosePreviewScene(preview); }
    }
    static string BuildPreviewScene(GameObject prefab)
    {
        Scene previous = SceneManager.GetActiveScene();
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        try
        {
            SceneManager.SetActiveScene(scene);
            GameObject root = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            root.transform.position = Vector3.zero;
            Bounds bounds = SkinGeometryBounds(root); bounds.center += Vector3.up*.20f;
            Camera camera = new GameObject("Guoba Review Camera").AddComponent<Camera>();
            camera.transform.position = bounds.center + new Vector3(2.3f,1.1f,4f);
            camera.transform.LookAt(bounds.center); camera.orthographic = true; camera.orthographicSize = bounds.size.y * .68f;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.13f,.17f,.22f,1);
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = false;
            Light key = new GameObject("Guoba White Studio Key").AddComponent<Light>();
            key.type = LightType.Directional; key.intensity = 1; key.color = Color.white; key.shadows = LightShadows.None;
            key.transform.rotation = Quaternion.Euler(25,180,0);
            EnsureFolder(PathIn("Scenes"));
            string path = PathIn("Scenes/GuobaV2_Review.unity");
            Require(EditorSceneManager.SaveScene(scene,path), "Review scene save failed");
            return path;
        }
        finally { if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous); EditorSceneManager.CloseScene(scene,true); }
    }
    static Bounds BoundsOf(GameObject root)
    {
        SkinnedMeshRenderer[] meshes = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        Require(meshes.Length > 0, "No skinned mesh renderers");
        Bounds bounds = meshes[0].bounds;
        foreach (SkinnedMeshRenderer mesh in meshes) bounds.Encapsulate(mesh.bounds);
        return bounds;
    }
    static Bounds SkinGeometryBounds(GameObject root)
    {
        Vector3[] points=root.GetComponentsInChildren<SkinnedMeshRenderer>(true)
            .Where(s=>s.name.EndsWith("_LOD0",StringComparison.Ordinal)).SelectMany(BakedWorld).ToArray();
        Bounds bounds=new Bounds(points[0],Vector3.zero);
        foreach(Vector3 point in points)bounds.Encapsulate(point);
        return bounds;
    }
    static Bounds ConvertedBounds(Bounds input,Matrix4x4 matrix)
    {
        Bounds result=new Bounds(matrix.MultiplyPoint3x4(input.center),Vector3.zero);
        for(int i=0;i<8;i++)
            result.Encapsulate(matrix.MultiplyPoint3x4(input.center+Vector3.Scale(input.extents,
                new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1))));
        return result;
    }
    static void SetAnimatedBounds(GameObject root,AnimationClip[] clips)
    {
        // Include airborne and disappearance motion in culling bounds. The
        // imported rest bounds alone do not cover the summon apex.
        Animator animator=root.GetComponent<Animator>(); animator.enabled=false;
        SkinnedMeshRenderer[] skins=root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        foreach(SkinnedMeshRenderer skin in skins)skin.rootBone=root.transform;
        Dictionary<string,Bounds> all=new Dictionary<string,Bounds>();
        Mesh baked=new Mesh();
        foreach(AnimationClip clip in clips)
            for(int frame=0;frame<=Mathf.CeilToInt(clip.length*30);frame++)
            {
                clip.SampleAnimation(root,Mathf.Min(clip.length,frame/30f));
                foreach(SkinnedMeshRenderer skin in skins.Where(s=>s.name.EndsWith("_LOD0",StringComparison.Ordinal)))
                {
                    skin.BakeMesh(baked);baked.RecalculateBounds();string part=skin.name.Substring(0,skin.name.Length-1);
                    Bounds bounds=ConvertedBounds(baked.bounds,root.transform.worldToLocalMatrix*skin.transform.localToWorldMatrix);
                    if(all.TryGetValue(part,out Bounds previous)){previous.Encapsulate(bounds);all[part]=previous;}
                    else all.Add(part,bounds);
                }
            }
        foreach(SkinnedMeshRenderer skin in skins)
        {
            Bounds bounds=all[skin.name.Substring(0,skin.name.Length-1)];
            bounds.Expand(.10f);skin.localBounds=bounds;
        }
        clips.First(c=>c.name=="Guoba_Idle").SampleAnimation(root,0);
        animator.enabled=true;UnityEngine.Object.DestroyImmediate(baked);
    }
    static MeshReport[] ValidateMeshes(GameObject prefab)
    {
        List<MeshReport> result = new List<MeshReport>();
        foreach (SkinnedMeshRenderer renderer in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            Mesh mesh = renderer.sharedMesh;
            MeshReport record = new MeshReport { name = renderer.name, vertices = mesh.vertexCount, triangles = mesh.triangles.Length/3, bones = renderer.bones.Length, bindposes = mesh.bindposes.Length, finite = mesh.vertices.All(Finite), normalizedWeights = true };
            Require(record.vertices > 0 && record.triangles > 0, "Empty exported mesh");
            Require(renderer.bones.All(x => x != null), "Null skin bone in " + renderer.name);
            Require(record.bindposes == record.bones && record.bones > 0, "Missing bindposes/bones in " + renderer.name);
            var counts = mesh.GetBonesPerVertex(); var weights = mesh.GetAllBoneWeights();
            int weightIndex = 0;
            for (int i = 0; i < counts.Length; i++)
            {
                record.maximumInfluences = Math.Max(record.maximumInfluences,counts[i]); float sum = 0;
                Require(counts[i] > 0 && counts[i] <= 4, "Unweighted/overweight vertex in " + renderer.name);
                for (int j = 0; j < counts[i]; j++)
                {
                    BoneWeight1 weight = weights[weightIndex++];
                    Require(Finite(weight.weight) && weight.weight >= 0 && weight.boneIndex >= 0 && weight.boneIndex < record.bones, "Invalid skin weight");
                    sum += weight.weight;
                }
                record.maximumWeightSumError = Math.Max(record.maximumWeightSumError,Math.Abs(sum-1));
            }
            // Mesh owns the NativeArray data returned by these getters.
            record.normalizedWeights = record.maximumWeightSumError < .0001f;
            Require(record.finite && record.normalizedWeights, "Invalid mesh or weight sums"); result.Add(record);
        }
        return result.ToArray();
    }
    static ClipReport[] ValidateAndRender(GameObject prefab, AnimationClip[] clips)
    {
        Scene previous = SceneManager.GetActiveScene();
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
        RenderPipelineAsset previousPipeline = GraphicsSettings.defaultRenderPipeline;
        RenderPipelineAsset previousQuality = QualitySettings.renderPipeline;
        UniversalRenderPipelineAsset pipeline = null;
        RenderTexture target = null;
        try
        {
            SceneManager.SetActiveScene(scene);
            pipeline = UniversalRenderPipelineAsset.Create(); pipeline.name = "GuobaPrivateReviewURP"; pipeline.msaaSampleCount = 4; pipeline.supportsHDR = false;
            GraphicsSettings.defaultRenderPipeline = pipeline; QualitySettings.renderPipeline = null;
            GameObject root = (GameObject)PrefabUtility.InstantiatePrefab(prefab,scene);
            root.GetComponent<Animator>().enabled = false;
            root.GetComponent<LODGroup>().enabled = false;
            Bounds baseBounds = SkinGeometryBounds(root); Vector3 center = baseBounds.center+Vector3.up*.20f;
            Camera camera = new GameObject("Review GPU Camera").AddComponent<Camera>();
            camera.transform.position = center + new Vector3(2.5f,1.05f,4f); camera.transform.LookAt(center);
            camera.orthographic = true; camera.orthographicSize = Math.Max(baseBounds.size.y,baseBounds.size.x)*.90f;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.13f,.17f,.22f,1);
            camera.allowHDR = false; camera.GetUniversalAdditionalCameraData().renderPostProcessing = false;
            Light key = new GameObject("White Review Key").AddComponent<Light>(); key.type = LightType.Directional; key.intensity = 1; key.color = Color.white; key.shadows = LightShadows.None; key.transform.rotation = Quaternion.Euler(25,180-35,0);
            target = new RenderTexture(960,960,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB) { antiAliasing = 4 }; target.Create(); camera.targetTexture = target;
            SkinnedMeshRenderer[] renderers = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Dictionary<SkinnedMeshRenderer,MeshFilter> captureMeshes = new Dictionary<SkinnedMeshRenderer,MeshFilter>();
            foreach (SkinnedMeshRenderer skin in renderers)
            {
                skin.enabled = false;
                if (!skin.name.EndsWith("_LOD0",StringComparison.Ordinal)) continue;
                GameObject capture = new GameObject("Capture_"+skin.name);
                MeshFilter filter = capture.AddComponent<MeshFilter>(); filter.sharedMesh = new Mesh();
                capture.AddComponent<MeshRenderer>().sharedMaterials = skin.sharedMaterials;
                captureMeshes.Add(skin,filter);
            }
            Transform[] bones = root.GetComponentsInChildren<Transform>(true).Where(x => x.name != "FirePreview").ToArray();
            Transform motionRoot = bones.First(x => x.name == "Root");
            List<ClipReport> reports = new List<ClipReport>();
            foreach (AnimationClip clip in clips)
            {
                clip.SampleAnimation(root,0);
                Vector3[] startBones = bones.Select(x => x.position).ToArray();
                Vector3[][] startVertices = renderers.Select(BakedWorld).ToArray();
                List<string> images = new List<string>();
                ClipReport item = new ClipReport { name = clip.name, duration = clip.length, loop = clip.isLooping, curves = AnimationUtility.GetCurveBindings(clip).Length, finite = true };
                float[] times = clip.name == "Guoba_Attack" ? new[] {0f,.25f,.5f,.7f,1f} : new[] {0f,.25f,.5f,.75f,1f};
                for (int sample = 0; sample < times.Length; sample++)
                {
                    float time = clip.length * times[sample]; clip.SampleAnimation(root,time);
                    float y = motionRoot.position.y;
                    float uniformScale = motionRoot.lossyScale.x;
                    Require(Math.Abs(uniformScale-motionRoot.lossyScale.y)<.001f && Math.Abs(uniformScale-motionRoot.lossyScale.z)<.001f, "Nonuniform root scale after import");
                    item.rootYMaximum = Math.Max(item.rootYMaximum,y);
                    if(sample == 0) { item.rootYStart = y; item.rootScaleStart = uniformScale; }
                    if(sample == times.Length-1) { item.rootYEnd = y; item.rootScaleEnd = uniformScale; }
                    float boundY = 0;
                    for (int i = 0; i < bones.Length; i++) { Require(Finite(bones[i].position) && Finite(bones[i].localScale), "Non-finite animation transform"); item.maximumBoneMotion = Math.Max(item.maximumBoneMotion,Vector3.Distance(startBones[i],bones[i].position)); }
                    for (int i = 0; i < renderers.Length; i++)
                    {
                        Vector3[] vertices = BakedWorld(renderers[i]);
                        Bounds culling=renderers[i].bounds;culling.Expand(.001f);
                        Require(vertices.All(culling.Contains),"Skinned culling bounds omit evaluated vertices: "+renderers[i].name+" / "+clip.name);
                        boundY = Math.Max(boundY,vertices.Max(x => x.y));
                        for (int j = 0; j < vertices.Length; j++) { Require(Finite(vertices[j]), "Non-finite evaluated skin"); item.maximumVertexMotion = Math.Max(item.maximumVertexMotion,Vector3.Distance(startVertices[i][j],vertices[j])); }
                    }
                    item.boundsYMaximum = Math.Max(item.boundsYMaximum,boundY);
                    if(sample == 0) item.boundsYStart = boundY;
                    if(sample == times.Length-1) item.boundsYEnd = boundY;
                    ParticleSystem fire = root.GetComponentInChildren<ParticleSystem>(true);
                    fire.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                    if (clip.name == "Guoba_Attack" && time >= .48f && time <= .95f) fire.Simulate(Math.Max(.01f,time-.48f),true,true,true);
                    foreach (var pair in captureMeshes)
                    {
                        Mesh baked = pair.Value.sharedMesh;
                        pair.Key.BakeMesh(baked);
                        baked.vertices = baked.vertices.Select(pair.Key.transform.TransformPoint).ToArray();
                        baked.normals = baked.normals.Select(n => pair.Key.transform.TransformDirection(n).normalized).ToArray();
                        baked.RecalculateBounds();
                    }
                    string name = clip.name + "_" + sample.ToString("00") + ".png";
                    Capture(camera,target,Path.Combine(output,name)); images.Add(name);
                }
                Require(item.curves > 10 && item.duration > .1f && item.maximumVertexMotion > .0001f, "Static/empty clip " + clip.name);
                Require(item.loop == (clip.name == "Guoba_Idle"), "Loop flag mismatch " + clip.name);
                if(clip.name == "Guoba_Summon") Require(item.rootYMaximum>.30f && Math.Abs(item.rootYEnd)<.01f, "Generic import lost summon Root vertical travel");
                if(clip.name == "Guoba_Despawn") Require(item.rootYEnd>.25f && Math.Abs(item.rootScaleEnd-.08f)<.01f, "Generic import lost despawn Root lift or shrink");
                item.renders = images.ToArray(); reports.Add(item);
            }
            clips.First(c=>c.name=="Guoba_Idle").SampleAnimation(root,0);
            foreach(var pair in captureMeshes)
            {
                Mesh baked=pair.Value.sharedMesh;pair.Key.BakeMesh(baked);
                baked.vertices=baked.vertices.Select(pair.Key.transform.TransformPoint).ToArray();
                baked.normals=baked.normals.Select(n=>pair.Key.transform.TransformDirection(n).normalized).ToArray();baked.RecalculateBounds();
            }
            Material diagnostic=captureMeshes.Keys.First().sharedMaterial;
            diagnostic.SetFloat("_DebugView",1);
            Capture(camera,target,Path.Combine(output,"Guoba_BaseColor_Diagnostic.png"));
            diagnostic.SetFloat("_DebugView",0);
            return reports.ToArray();
        }
        finally
        {
            RenderTexture.active = null; if(target != null) { target.Release(); UnityEngine.Object.DestroyImmediate(target); }
            GraphicsSettings.defaultRenderPipeline = previousPipeline; QualitySettings.renderPipeline = previousQuality;
            if(previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            EditorSceneManager.CloseScene(scene,true); if(pipeline != null) UnityEngine.Object.DestroyImmediate(pipeline);
        }
    }
    static Vector3[] BakedWorld(SkinnedMeshRenderer renderer)
    {
        Mesh baked = new Mesh(); renderer.BakeMesh(baked);
        Vector3[] vertices = baked.vertices.Select(renderer.transform.TransformPoint).ToArray();
        UnityEngine.Object.DestroyImmediate(baked); return vertices;
    }
    static bool ValidateController(GameObject prefab)
    {
        Scene preview = EditorSceneManager.NewPreviewScene();
        try
        {
            GameObject root = (GameObject)PrefabUtility.InstantiatePrefab(prefab,preview);
            Animator animator = root.GetComponent<Animator>();
            animator.enabled = true; animator.Rebind(); animator.Update(0);
            Transform motion = root.GetComponentsInChildren<Transform>(true).First(x => x.name=="Root");
            foreach (string name in Names)
            {
                animator.Play("Base Layer."+name,0,0); animator.Update(0);
                Require(animator.GetCurrentAnimatorStateInfo(0).IsName(name),"Controller state unavailable: "+name);
                animator.Play("Base Layer."+name,0,.999f); animator.Update(0);
                Require(Finite(motion.position) && Finite(motion.lossyScale),"Invalid controller playback: "+name);
                if(name=="Guoba_Despawn") Require(motion.lossyScale.x<.1f && motion.position.y>.25f,"Controller lost despawn shrink/lift");
            }
            return true;
        }
        finally { EditorSceneManager.ClosePreviewScene(preview); }
    }
    static void Capture(Camera camera,RenderTexture target,string path)
    {
        RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest { destination = target });
        RenderTexture.active = target;
        Texture2D capture = new Texture2D(target.width,target.height,TextureFormat.RGBA32,false,false);
        capture.ReadPixels(new Rect(0,0,target.width,target.height),0,0); capture.Apply();
        File.WriteAllBytes(path,capture.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(capture); RenderTexture.active = null;
    }
}
