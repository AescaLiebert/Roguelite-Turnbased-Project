#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using FightingAllstar.Core.Content;
using FightingAllstar.Presentation.Combat;
using FightingAllstar.Presentation.VFX;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace FightingAllstar.EditorTools.VFX
{
    /// <summary>
    /// Builds Guoba's Anime / Toon Fire Breath VFX materials (strictly reusing the Standard Anime VFX Toolset)
    /// and wires GuobaFireBreathTimeline onto GuobaV2_Combat.prefab while retaining 100% of Guoba's gameplay checks.
    /// </summary>
    public static class BuildGuobaFireBreathVfx
    {
        public const string GuobaVfxDir = "Assets/Project/Art/Summons/GuobaV2/Materials/FireBreath";
        public const string CombatPrefabPath = "Assets/Project/Art/Summons/GuobaV2/Prefabs/GuobaV2_Combat.prefab";

        [MenuItem("Tools/Fighting Allstar/VFX/Build Guoba Anime Fire Breath VFX")]
        public static void BuildMenu() => Debug.Log(BuildAndAttach());

        public static string BuildAndAttach()
        {
            // 1. Ensure Standard Anime VFX Toolset exists
            BuildStandardAnimeVfxToolset.Build();
            EnsureFolder(GuobaVfxDir);

            // 2. First run the canonical Guoba V2 gameplay connection to get the clean seated prefab
            BuildGuobaV2Gameplay.Build();

            // 3. Load Standard Toolset assets (zero bespoke shaders!)
            var uberShader = Required<Shader>(BuildStandardAnimeVfxToolset.UberShaderPath);
            var smokeShader = Required<Shader>(BuildStandardAnimeVfxToolset.CelSmokeShaderPath);
            var noisePack = Required<Texture2D>(BuildStandardAnimeVfxToolset.NoisePackPath);
            var shapePack = Required<Texture2D>(BuildStandardAnimeVfxToolset.ShapePackPath);

            var coneMesh = Required<Mesh>(BuildStandardAnimeVfxToolset.MeshBreathConePath);
            var windRingMesh = Required<Mesh>(BuildStandardAnimeVfxToolset.MeshWindRingPath);
            var quadMesh = Required<Mesh>(BuildStandardAnimeVfxToolset.MeshGroundQuadPath);

            // 4. Author Standard-Toolset materials tuned to Sasuke-style Anime Fire Breath reference
            // Soft Warm Orange Atmospheric Halo Cone (creates the lush orange radiance around the bright yellow core!)
            var outerHaloMat = SaveMaterial(GuobaVfxDir + "/Guoba_BreathOrangeHalo.mat", uberShader, m =>
            {
                m.SetTexture("_NoisePack", noisePack);
                m.SetTexture("_ShapeMask", shapePack);
                m.SetVector("_NoiseChannel", new Vector4(0, 0, 0, 1));
                m.SetVector("_MaskChannel", Vector4.zero);
                m.SetVector("_UVTilingScroll", new Vector4(1.6f, 1.0f, 0f, -2.8f));
                m.SetVector("_PolarTwist", Vector4.zero);
                m.SetFloat("_DistortStrength", 0.12f);
                m.SetVector("_VertexFlutter", new Vector4(0.08f, 2.0f, 10.0f, 1.1f));
                m.SetColor("_CoreColor", new Color(1.55f, 0.56f, 0.05f, 1f));
                m.SetColor("_MidColor", new Color(1.15f, 0.24f, 0.02f, 1f));
                m.SetColor("_RimColor", new Color(0.68f, 0.06f, 0.01f, 1f));
                m.SetColor("_InkColor", Color.black);
                m.SetVector("_RampThresholds", new Vector4(0.15f, 0.65f, 0.9f, 0.25f));
                m.SetFloat("_Erosion", 0.08f);
                m.SetFloat("_ErosionSoftness", 0.28f);
                m.SetFloat("_InkWeight", 0.0f);
                m.SetFloat("_FresnelPower", 0.0f);
                m.SetFloat("_OpticalGlow", 0.55f);
                m.SetFloat("_CoreAdditiveFactor", 0.85f);
                m.SetFloat("_SoftParticleDist", 0f);
                m.SetFloat("_SrcBlend", (float)BlendMode.One);
                m.SetFloat("_DstBlend", (float)BlendMode.One);
                m.SetFloat("_CullMode", (float)CullMode.Off);
                m.renderQueue = 3006;
            });

            // Outer cone: Vivid Red-Orange toon fire sheath with jagged cel flame tongues carving the silhouette
            var outerConeMat = SaveMaterial(GuobaVfxDir + "/Guoba_BreathOuterCone.mat", uberShader, m =>
            {
                m.SetTexture("_NoisePack", noisePack);
                m.SetTexture("_ShapeMask", shapePack);
                m.SetVector("_NoiseChannel", new Vector4(1, 0, 0, 0)); // R: Stylized flame tongues
                m.SetVector("_MaskChannel", Vector4.zero);             // Seamless 360 cone (vertex alpha + UV wipe)
                m.SetVector("_UVTilingScroll", new Vector4(3.2f, 1.85f, 0.18f, -4.0f));
                m.SetVector("_PolarTwist", Vector4.zero);
                m.SetFloat("_DistortStrength", 0.34f);
                m.SetVector("_VertexFlutter", new Vector4(0.20f, 3.0f, 15.0f, 0.90f));
                m.SetColor("_CoreColor", new Color(2.05f, 1.78f, 0.14f, 1f));  // Vivid electric anime yellow
                m.SetColor("_MidColor", new Color(1.62f, 0.54f, 0.03f, 1f));   // Crisp anime tangerine orange
                m.SetColor("_RimColor", new Color(1.18f, 0.12f, 0.02f, 1f));   // Deep vermilion cel flame tongues
                m.SetColor("_InkColor", new Color(0.24f, 0.03f, 0.01f, 1f));   // Dark crimson-soot accent
                m.SetVector("_RampThresholds", new Vector4(0.22f, 0.62f, 1.0f, 0.03f));
                m.SetFloat("_Erosion", 0.44f);
                m.SetFloat("_ErosionSoftness", 0.025f); // Razor-sharp stepped cel flame tongues!
                m.SetFloat("_InkWeight", 0.16f);
                m.SetFloat("_FresnelPower", 1.4f);
                m.SetFloat("_OpticalGlow", 0.38f);
                m.SetFloat("_CoreAdditiveFactor", 0.22f);
                m.SetFloat("_SoftParticleDist", 0f);
                m.SetFloat("_SrcBlend", (float)BlendMode.One);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_CullMode", (float)CullMode.Off);
                m.renderQueue = 3010;
            });

            // Inner cone: Blazing saturated electric-yellow toon core (iconic bright yellow body from Sasuke reference!)
            var innerConeMat = SaveMaterial(GuobaVfxDir + "/Guoba_BreathInnerCore.mat", uberShader, m =>
            {
                m.SetTexture("_NoisePack", noisePack);
                m.SetTexture("_ShapeMask", shapePack);
                m.SetVector("_NoiseChannel", new Vector4(0.75f, 0.25f, 0, 0));
                m.SetVector("_MaskChannel", Vector4.zero);
                m.SetVector("_UVTilingScroll", new Vector4(2.4f, 1.45f, -0.22f, -4.8f));
                m.SetVector("_PolarTwist", Vector4.zero);
                m.SetFloat("_DistortStrength", 0.24f);
                m.SetVector("_VertexFlutter", new Vector4(0.11f, 2.0f, 18.0f, 1.1f));
                m.SetColor("_CoreColor", new Color(2.05f, 1.96f, 0.22f, 1f)); // Saturated glowing lemon yellow!
                m.SetColor("_MidColor", new Color(1.78f, 1.24f, 0.06f, 1f));  // Pure anime gold-amber
                m.SetColor("_RimColor", new Color(1.42f, 0.36f, 0.02f, 1f));  // Fiery orange transition
                m.SetColor("_InkColor", new Color(0.45f, 0.08f, 0.02f, 1f));
                m.SetVector("_RampThresholds", new Vector4(0.14f, 0.38f, 1.0f, 0.032f));
                m.SetFloat("_Erosion", 0.28f);
                m.SetFloat("_ErosionSoftness", 0.022f);
                m.SetFloat("_InkWeight", 0.0f);
                m.SetFloat("_FresnelPower", 0.0f);
                m.SetFloat("_OpticalGlow", 0.26f);
                m.SetFloat("_CoreAdditiveFactor", 0.26f);
                m.SetFloat("_SoftParticleDist", 0f);
                m.SetFloat("_SrcBlend", (float)BlendMode.One);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_CullMode", (float)CullMode.Off);
                m.renderQueue = 3015;
            });

            // Stylized Air-Pressure Wind Rings: Sleek, uniform luminous pale-white translucent ribbons!
            var windRingMat = SaveMaterial(GuobaVfxDir + "/Guoba_BreathWindRing.mat", uberShader, m =>
            {
                m.SetTexture("_NoisePack", noisePack);
                m.SetTexture("_ShapeMask", shapePack);
                m.SetVector("_NoiseChannel", new Vector4(0, 0, 0, 1));
                m.SetVector("_MaskChannel", Vector4.zero);
                m.SetVector("_UVTilingScroll", new Vector4(1.5f, 1.0f, -0.6f, 0f));
                m.SetVector("_PolarTwist", Vector4.zero);
                m.SetFloat("_DistortStrength", 0.02f);
                m.SetVector("_VertexFlutter", Vector4.zero);
                m.SetColor("_CoreColor", new Color(0.97f, 0.98f, 1.00f, 1f)); // Uniform crisp pale-white air hoop
                m.SetColor("_MidColor", new Color(0.90f, 0.92f, 0.96f, 1f));  // Clean light mist silver
                m.SetColor("_RimColor", new Color(0.84f, 0.87f, 0.92f, 1f));  // Soft silver rim (zero dark mud!)
                m.SetColor("_InkColor", new Color(0.70f, 0.74f, 0.80f, 1f));
                m.SetVector("_RampThresholds", new Vector4(0.10f, 0.40f, 1.0f, 0.12f));
                m.SetFloat("_Erosion", 0.01f);
                m.SetFloat("_ErosionSoftness", 0.02f);
                m.SetFloat("_InkWeight", 0.0f);
                m.SetFloat("_FresnelPower", 0.0f);
                m.SetFloat("_OpticalGlow", 0.0f);
                m.SetFloat("_CoreAdditiveFactor", 0.0f);
                m.SetFloat("_SoftParticleDist", 0f);
                m.SetFloat("_SrcBlend", (float)BlendMode.One);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_CullMode", (float)CullMode.Off);
                m.renderQueue = 3022;
            });

            // Front Billowing Cel Fireball Puffs (AnimeCelSmoke)
            var celPuffMat = SaveMaterial(GuobaVfxDir + "/Guoba_BreathCelPuff.mat", smokeShader, m =>
            {
                m.SetTexture("_NoisePack", noisePack);
                m.SetTexture("_ShapeMask", shapePack);
                m.SetColor("_LitSmokeColor", new Color(1.25f, 0.32f, 0.05f, 1f));
                m.SetColor("_ShadowSmokeColor", new Color(0.32f, 0.06f, 0.03f, 1f));
                m.SetColor("_CoreColor", new Color(2.65f, 2.35f, 0.55f, 1f));
                m.SetColor("_MidColor", new Color(1.95f, 0.72f, 0.06f, 1f));
                m.SetColor("_RimColor", new Color(1.15f, 0.14f, 0.02f, 1f));
                m.SetFloat("_ScrollSpeed", 0.9f);
                m.SetFloat("_SoftParticleDist", 0f);
                m.renderQueue = 3018;
            });

            // 4-Point Mouth Star Flash & Glowing Drifting Sparks (Additive)
            var sparkMat = SaveMaterial(GuobaVfxDir + "/Guoba_BreathSpark.mat", uberShader, m =>
            {
                m.SetTexture("_NoisePack", noisePack);
                m.SetTexture("_ShapeMask", shapePack);
                m.SetVector("_NoiseChannel", new Vector4(0, 0, 0, 1));
                m.SetVector("_MaskChannel", new Vector4(1, 0, 0, 0)); // R: 4-Point Anime Star Flare
                m.SetVector("_UVTilingScroll", new Vector4(1, 1, 0, 0));
                m.SetFloat("_DistortStrength", 0.02f);
                m.SetVector("_VertexFlutter", Vector4.zero);
                m.SetColor("_CoreColor", new Color(3.0f, 2.75f, 1.35f, 1f));
                m.SetColor("_MidColor", new Color(2.15f, 1.10f, 0.14f, 1f));
                m.SetColor("_RimColor", new Color(1.25f, 0.28f, 0.04f, 1f));
                m.SetVector("_RampThresholds", new Vector4(0.15f, 0.48f, 1.15f, 0.08f));
                m.SetFloat("_Erosion", 0.01f);
                m.SetFloat("_ErosionSoftness", 0.08f);
                m.SetFloat("_InkWeight", 0.0f);
                m.SetFloat("_OpticalGlow", 0.35f);
                m.SetFloat("_CoreAdditiveFactor", 0.85f);
                m.SetFloat("_SoftParticleDist", 0f);
                m.SetFloat("_SrcBlend", (float)BlendMode.One);
                m.SetFloat("_DstBlend", (float)BlendMode.One);
                m.SetFloat("_CullMode", (float)CullMode.Off);
                m.renderQueue = 3028;
            });

            // Ground Warm Orange Light Spill
            var spillMat = SaveMaterial(GuobaVfxDir + "/Guoba_BreathGroundSpill.mat", uberShader, m =>
            {
                m.SetTexture("_NoisePack", noisePack);
                m.SetTexture("_ShapeMask", shapePack);
                m.SetVector("_NoiseChannel", new Vector4(0, 0, 0, 1));
                m.SetVector("_MaskChannel", new Vector4(0, 0, 1, 0)); // B: Soft Cloud SDF disc
                m.SetVector("_UVTilingScroll", new Vector4(1.4f, 1.4f, 0, -1.2f));
                m.SetFloat("_DistortStrength", 0.08f);
                m.SetVector("_VertexFlutter", Vector4.zero);
                m.SetColor("_CoreColor", new Color(1.95f, 1.15f, 0.18f, 1f));
                m.SetColor("_MidColor", new Color(1.45f, 0.42f, 0.04f, 1f));
                m.SetColor("_RimColor", new Color(0.85f, 0.12f, 0.02f, 1f));
                m.SetVector("_RampThresholds", new Vector4(0.15f, 0.65f, 0.9f, 0.20f));
                m.SetFloat("_Erosion", 0.12f);
                m.SetFloat("_ErosionSoftness", 0.25f);
                m.SetFloat("_InkWeight", 0.0f);
                m.SetFloat("_OpticalGlow", 0.4f);
                m.SetFloat("_CoreAdditiveFactor", 0.80f);
                m.SetFloat("_SoftParticleDist", 0f);
                m.SetFloat("_SrcBlend", (float)BlendMode.One);
                m.SetFloat("_DstBlend", (float)BlendMode.One);
                m.SetFloat("_CullMode", (float)CullMode.Off);
                m.renderQueue = 2995;
            });

            // 5. Modify GuobaV2_Combat.prefab cleanly using LoadPrefabContents
            var prefabRoot = PrefabUtility.LoadPrefabContents(CombatPrefabPath);
            try
            {
                var emit = prefabRoot.GetComponentsInChildren<Transform>(true).Single(t => t.name == "Emit");
                var existingVfx = prefabRoot.transform.Find("FireBreathVfxRoot");
                if (existingVfx != null) UnityEngine.Object.DestroyImmediate(existingVfx.gameObject);

                var timeline = prefabRoot.GetComponent<GuobaFireBreathTimeline>();
                if (timeline == null) timeline = prefabRoot.AddComponent<GuobaFireBreathTimeline>();
                timeline.effectScale = 2.5f;
                timeline.emitSocket = emit;

                var vfxRoot = new GameObject("FireBreathVfxRoot").transform;
                vfxRoot.SetParent(prefabRoot.transform, false);
                timeline.breathAimRoot = vfxRoot;

                (timeline.outerHaloCone, timeline.outerHaloRenderer) = MakeMeshChild("BreathOrangeHalo", vfxRoot, coneMesh, outerHaloMat);
                (timeline.outerCone, timeline.outerConeRenderer) = MakeMeshChild("BreathOuterCone", vfxRoot, coneMesh, outerConeMat);
                (timeline.innerCone, timeline.innerConeRenderer) = MakeMeshChild("BreathInnerCore", vfxRoot, coneMesh, innerConeMat);
                (timeline.mouthFlash, timeline.mouthFlashRenderer) = MakeMeshChild("MouthIgnitionFlash", vfxRoot, quadMesh, sparkMat);
                (timeline.groundSpill, timeline.groundSpillRenderer) = MakeMeshChild("GroundFireSpill", prefabRoot.transform, quadMesh, spillMat);

                var ringsRoot = new GameObject("AirPressureWindRings").transform;
                ringsRoot.SetParent(vfxRoot, false);
                timeline.windRings = new Transform[4];
                timeline.windRingRenderers = new Renderer[4];
                for (var i = 0; i < 4; i++)
                    (timeline.windRings[i], timeline.windRingRenderers[i]) = MakeMeshChild("WindRing_" + i, ringsRoot, windRingMesh, windRingMat);

                var puffsRoot = new GameObject("FrontCelPuffs").transform;
                puffsRoot.SetParent(vfxRoot, false);
                timeline.celPuffs = new Transform[6];
                timeline.celPuffRenderers = new Renderer[6];
                for (var i = 0; i < 6; i++)
                    (timeline.celPuffs[i], timeline.celPuffRenderers[i]) = MakeMeshChild("CelPuff_" + i, puffsRoot, quadMesh, celPuffMat);

                var sparksRoot = new GameObject("DriftingSparks").transform;
                sparksRoot.SetParent(vfxRoot, false);
                timeline.sparks = new Transform[12];
                timeline.sparkRenderers = new Renderer[12];
                for (var i = 0; i < 12; i++)
                    (timeline.sparks[i], timeline.sparkRenderers[i]) = MakeMeshChild("Spark_" + i, sparksRoot, quadMesh, sparkMat);

                // Ensure all VFX start hidden in prefab rest pose
                timeline.Initialize(prefabRoot.GetComponentsInChildren<Renderer>(true));

                PrefabUtility.SaveAsPrefabAsset(prefabRoot, CombatPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return "Guoba Anime Fire Breath VFX built and attached to " + CombatPrefabPath + " using Standard Anime VFX Toolset.";
        }

        private static (Transform, Renderer) MakeMeshChild(string name, Transform parent, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.enabled = false;
            return (go.transform, mr);
        }

        private static Material SaveMaterial(string path, Shader shader, Action<Material> configure)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }
            configure(mat);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void EnsureFolder(string assetPath)
        {
            var parts = assetPath.Split('/');
            var current = parts[0];
            for (var i = 1; i < parts.Length; i++)
            {
                var next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }

        private static T Required<T>(string path) where T : UnityEngine.Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException("Missing Standard VFX asset: " + path);
    }
}
#endif
