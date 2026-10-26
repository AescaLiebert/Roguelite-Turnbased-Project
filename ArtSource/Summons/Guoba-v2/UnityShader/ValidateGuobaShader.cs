// Isolated validation-project Editor utility. Do not import into gameplay Assets.
// Invoke with -batchmode -executeMethod GuobaShaderValidation.Run -guobaReport <path>
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class GuobaShaderValidation
{
    [Serializable] private sealed class ShaderCheck
    {
        public string name;
        public string sourcePath;
        public bool supported;
        public int passCount;
        public List<string> compiledPassVariants = new List<string>();
        public List<string> messages = new List<string>();
        public bool hasError;
    }
    [Serializable] private sealed class Report
    {
        public string status;
        public string unityVersion;
        public string graphicsDevice;
        public string graphicsAPI;
        public string colorSpace;
        public string validationScope;
        public List<ShaderCheck> shaders = new List<ShaderCheck>();
        public string exception;
    }

    public static void Run()
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-guobaReport");
        string reportPath = index >= 0 && index + 1 < args.Length ? args[index + 1] : "GuobaShaderValidation.json";
        Report report = new Report {
            unityVersion = Application.unityVersion,
            graphicsDevice = SystemInfo.graphicsDeviceName,
            graphicsAPI = SystemInfo.graphicsDeviceType.ToString(),
            colorSpace = QualitySettings.activeColorSpace.ToString(),
            validationScope = "Isolated local project shader import and synchronous pass/keyword compilation. No character asset, gameplay scene, frame-time, export, skinning, build-target or visual parity claim."
        };
        try
        {
            PlayerSettings.colorSpace = ColorSpace.Linear;
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            foreach (string shaderPath in new [] { "Assets/GuobaShader/GuobaToon.shader", "Assets/GuobaShader/GuobaOutline.shader" })
            {
                AssetDatabase.ImportAsset(shaderPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(shaderPath);
                if (shader == null) throw new InvalidOperationException("Shader import failed: " + shaderPath);
                ShaderCheck check = new ShaderCheck { name = shader.name, sourcePath = shaderPath, supported = shader.isSupported };
                report.shaders.Add(check);
                Material material = new Material(shader);
                check.passCount = material.passCount;
                MethodInfo compile = typeof(ShaderUtil).GetMethod("CompilePass", BindingFlags.Public | BindingFlags.Static, null, new [] { typeof(Material), typeof(int), typeof(bool) }, null);
                if (compile == null) throw new MissingMethodException("ShaderUtil.CompilePass(Material,int,bool) unavailable; synchronous variant validation not established.");
                string[][] variants = shaderPath.Contains("Outline") ? new [] { new string[0] } : new [] {
                    new string[0],
                    new [] { "_MAIN_LIGHT_SHADOWS" },
                    new [] { "_MAIN_LIGHT_SHADOWS_CASCADE", "_SHADOWS_SOFT_HIGH" },
                    new [] { "_MAIN_LIGHT_SHADOWS_SCREEN", "_SCREEN_SPACE_OCCLUSION" },
                    new [] { "_CLUSTER_LIGHT_LOOP", "_MAIN_LIGHT_SHADOWS_CASCADE", "_SHADOWS_SOFT_LOW", "_LIGHT_COOKIES" },
                    new [] { "_GBUFFER_NORMALS_OCT" },
                    new [] { "_CASTING_PUNCTUAL_LIGHT_SHADOW" },
                    new [] { "FOG_LINEAR" }
                };
                HashSet<string> allKeywords = new HashSet<string>(variants.SelectMany(value => value));
                foreach (string[] variant in variants)
                {
                    foreach (string keyword in allKeywords) Shader.DisableKeyword(keyword);
                    foreach (string keyword in variant) Shader.EnableKeyword(keyword);
                    for (int pass = 0; pass < material.passCount; pass++)
                    {
                        compile.Invoke(null, new object[] { material, pass, true });
                        check.compiledPassVariants.Add(material.GetPassName(pass) + ":" + (variant.Length == 0 ? "default" : string.Join(",", variant)));
                    }
                }
                foreach (string keyword in allKeywords) Shader.DisableKeyword(keyword);
                foreach (var message in ShaderUtil.GetShaderMessages(shader))
                {
                    string line = message.severity + " " + message.platform + " " + message.file + ":" + message.line + " " + message.message;
                    check.messages.Add(line);
                    if (message.severity.ToString() == "Error") check.hasError = true;
                }
                check.hasError |= ShaderUtil.ShaderHasError(shader) || !check.supported;
                UnityEngine.Object.DestroyImmediate(material);
            }
            report.colorSpace = QualitySettings.activeColorSpace.ToString();
            report.status = report.shaders.All(value => !value.hasError) ? "PASS" : "FAIL";
        }
        catch (Exception error)
        {
            report.status = "FAIL";
            report.exception = error.ToString();
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(reportPath)));
        File.WriteAllText(reportPath, JsonUtility.ToJson(report, true));
        Debug.Log("Guoba isolated shader validation: " + report.status + " -> " + reportPath);
        EditorApplication.Exit(report.status == "PASS" ? 0 : 1);
    }
}
