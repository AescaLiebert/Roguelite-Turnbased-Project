// Optional real-URP swatch proof, only for the isolated validation project.
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class GuobaShaderVisualProof
{
    [Serializable] private sealed class Report
    {
        public string status;
        public string unityVersion;
        public string graphicsDevice;
        public string scope = "Real URP GPU palette-sphere renders; not a character export or Blender/Unity visual parity certification.";
        public string[] images;
        public string exception;
    }
    private static Texture2D Solid(Color value, bool linear)
    {
        Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, linear);
        texture.SetPixels(new [] { value, value, value, value });
        texture.Apply();
        return texture;
    }
    public static void Run()
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-guobaProof");
        string output = index >= 0 && index + 1 < args.Length ? args[index + 1] : "GuobaShaderProof";
        Directory.CreateDirectory(output);
        Report report = new Report { unityVersion = Application.unityVersion, graphicsDevice = SystemInfo.graphicsDeviceName };
        try
        {
            PlayerSettings.colorSpace = ColorSpace.Linear;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            UniversalRenderPipelineAsset pipeline = UniversalRenderPipelineAsset.Create();
            pipeline.name = "Guoba_Isolated_URP_Proof";
            pipeline.msaaSampleCount = 4;
            pipeline.supportsHDR = false;
            pipeline.shadowDistance = 20;
            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = null;
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/GuobaShader/GuobaToon.shader");
            Color[] lit = { new Color(.965f,.738f,.365f), new Color(.995f,.978f,.905f), new Color(.326f,.239f,.141f), new Color(.962f,.283f,.271f) };
            Color[] shadow = { new Color(.690f,.371f,.125f), new Color(.775f,.725f,.625f), new Color(.207f,.124f,.078f), new Color(.622f,.120f,.126f) };
            Material[] materials = new Material[4];
            for (int i = 0; i < materials.Length; i++)
            {
                Material material = new Material(shader);
                material.SetTexture("_BaseMap", Solid(lit[i], false));
                material.SetTexture("_ShadowMap", Solid(shadow[i], false));
                material.SetTexture("_ControlMap", Solid(new Color(1,.25f,.25f,1), true));
                material.SetFloat("_LightColorInfluence", 0);
                materials[i] = material;
                GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                sphere.name = new [] { "Gold", "Cream", "Cocoa", "Chili" }[i];
                sphere.transform.position = new Vector3((i - 1.5f) * 1.12f, 0, 0);
                sphere.GetComponent<MeshRenderer>().sharedMaterial = material;
            }
            Light light = new GameObject("Neutral Key").AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = Color.white;
            light.intensity = 1;
            // Pure palette/normal-response proof. Shadow variants are compiled
            // separately; no low-resolution primitive self-shadow acne here.
            light.shadows = LightShadows.None;
            Camera camera = new GameObject("Proof Camera").AddComponent<Camera>();
            camera.transform.position = new Vector3(0, .05f, -6);
            camera.transform.LookAt(Vector3.zero);
            camera.orthographic = true;
            camera.orthographicSize = .92f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.12f,.15f,.19f,1);
            camera.allowHDR = false;
            UniversalAdditionalCameraData cameraData = camera.GetUniversalAdditionalCameraData();
            cameraData.renderPostProcessing = false;
            cameraData.antialiasing = AntialiasingMode.None;
            RenderTexture target = new RenderTexture(1600, 600, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            target.antiAliasing = 4;
            target.Create();
            camera.targetTexture = target;
            float[] angles = { -65, 0, 65, 0 };
            string[] names = { "urp_swatches_left.png", "urp_swatches_front.png", "urp_swatches_right.png", "urp_swatches_unlit_base.png" };
            for (int frame = 0; frame < angles.Length; frame++)
            {
                light.transform.rotation = Quaternion.Euler(25, angles[frame], 0);
                foreach (Material material in materials) material.SetFloat("_DebugView", frame == 3 ? 1 : 0);
                RenderPipeline.StandardRequest request = new RenderPipeline.StandardRequest { destination = target };
                RenderPipeline.SubmitRenderRequest(camera, request);
                RenderTexture.active = target;
                Texture2D capture = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false, false);
                capture.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                capture.Apply();
                File.WriteAllBytes(Path.Combine(output,names[frame]), capture.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(capture);
            }
            report.images = names;
            report.status = "RENDERED_REQUIRES_VISUAL_REVIEW";
            RenderTexture.active = null;
            target.Release();
        }
        catch (Exception error)
        {
            report.status = "FAIL";
            report.exception = error.ToString();
        }
        File.WriteAllText(Path.Combine(output,"visual_proof.json"), JsonUtility.ToJson(report,true));
        Debug.Log("Guoba isolated visual proof: " + report.status);
        EditorApplication.Exit(report.status == "FAIL" ? 1 : 0);
    }
}
