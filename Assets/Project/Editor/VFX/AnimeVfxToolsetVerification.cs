#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using FightingAllstar.Core.Content;
using FightingAllstar.Presentation.VFX;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace FightingAllstar.EditorTools.VFX
{
    /// <summary>
    /// Builds and verifies the Standard Anime VFX Toolset against the unity-anime-vfx-graph skill gates:
    ///   - Zero shader compilation errors on AnimeUber, AnimeCelSmoke, AnimeDistortion
    ///   - All 3 channel-packed textures imported Linear (sRGBTexture == false) with expected WrapMode
    ///   - All 9 procedural UV-flow meshes carry valid UVs and Color32 vertex colors
    ///   - All 8 ElementId palettes return valid HDR + Dark Ink contrast values
    ///   - Renders a Dual-Backdrop (Daylight TeyvatGrassland + Dark OsakaNight) Contact Sheet PNG
    /// </summary>
    public static class AnimeVfxToolsetVerification
    {
        private static int _checks;
        private static string OutputDir => Path.GetFullPath(Path.Combine(Application.dataPath, "../Artifacts/StandardAnimeVfxToolset"));

        [MenuItem("Tools/Fighting Allstar/VFX/Verify Standard Anime VFX Toolset")]
        public static void Run()
        {
            Directory.CreateDirectory(OutputDir);
            _checks = 0;

            try
            {
                BuildStandardAnimeVfxToolset.Build();

                VerifyShaders();
                VerifyTextures();
                VerifyMeshes();
                VerifyPalettes();
                RenderDualBackdropShowcase();

                var summary = "PASS: " + _checks + " Standard Anime VFX Toolset checks passed.\n" +
                    "Showcase PNG: Artifacts/StandardAnimeVfxToolset/toolset-dual-backdrop-showcase.png\n" +
                    "Top row: Bright Daylight (TeyvatGrassland) | Bottom row: Dark Stage (OsakaNight)\n" +
                    "Columns: 1. Hydro Vortex Cone | 2. Crimson Multi-Slash + Dark Ink | 3. Pyro Stepped Flame Column | 4. Cel Explosion + Shockwave + Star Flare\n";
                File.WriteAllText(Path.Combine(OutputDir, "checks.txt"), summary);
                Debug.Log(summary);
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(OutputDir, "checks.txt"), "FAIL after " + _checks + " checks:\n" + ex);
                Debug.LogException(ex);
            }
        }

        private static void VerifyShaders()
        {
            CheckShader(BuildStandardAnimeVfxToolset.UberShaderPath, "AnimeUber");
            CheckShader(BuildStandardAnimeVfxToolset.CelSmokeShaderPath, "AnimeCelSmoke");
            CheckShader(BuildStandardAnimeVfxToolset.DistortionShaderPath, "AnimeDistortion");
        }

        private static void CheckShader(string path, string label)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
            Check(shader != null, label + " shader asset loads");
            Check(!ShaderUtil.ShaderHasError(shader), label + " compiles with zero errors");
            Check(shader.isSupported, label + " is supported on current URP target");
        }

        private static void VerifyTextures()
        {
            CheckLinearTexture(BuildStandardAnimeVfxToolset.NoisePackPath, TextureWrapMode.Repeat);
            CheckLinearTexture(BuildStandardAnimeVfxToolset.ShapePackPath, TextureWrapMode.Clamp);
            CheckLinearTexture(BuildStandardAnimeVfxToolset.InkPackPath, TextureWrapMode.Clamp);
        }

        private static void CheckLinearTexture(string path, TextureWrapMode expectedWrap)
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            Check(tex != null && importer != null, "Texture exists: " + Path.GetFileName(path));
            Check(!importer.sRGBTexture, "Texture is Linear (sRGB OFF): " + Path.GetFileName(path));
            Check(importer.wrapMode == expectedWrap, "Texture WrapMode == " + expectedWrap + ": " + Path.GetFileName(path));
        }

        private static void VerifyMeshes()
        {
            var paths = new[]
            {
                BuildStandardAnimeVfxToolset.MeshSlash180Path,
                BuildStandardAnimeVfxToolset.MeshSlash270Path,
                BuildStandardAnimeVfxToolset.MeshVortexConePath,
                BuildStandardAnimeVfxToolset.MeshShockRingPath,
                BuildStandardAnimeVfxToolset.MeshWindRingPath,
                BuildStandardAnimeVfxToolset.MeshBreathConePath,
                BuildStandardAnimeVfxToolset.MeshHalfDomePath,
                BuildStandardAnimeVfxToolset.MeshSpikeNeedlePath,
                BuildStandardAnimeVfxToolset.MeshGroundQuadPath
            };

            foreach (var p in paths)
            {
                var m = AssetDatabase.LoadAssetAtPath<Mesh>(p);
                Check(m != null && m.vertexCount >= 4 && m.triangles.Length >= 6, "Mesh geometry valid: " + Path.GetFileName(p));
                Check(m.uv != null && m.uv.Length == m.vertexCount, "Mesh UVs valid: " + Path.GetFileName(p));
                Check(m.colors32 != null && m.colors32.Length == m.vertexCount, "Mesh Color32 vertex colors present: " + Path.GetFileName(p));
            }
        }

        private static void VerifyPalettes()
        {
            foreach (ElementId el in Enum.GetValues(typeof(ElementId)))
            {
                var pal = AnimeVfxElementPalette.ForElement(el);
                var coreMax = Mathf.Max(pal.coreColor.r, Mathf.Max(pal.coreColor.g, pal.coreColor.b));
                var inkMax = Mathf.Max(pal.inkColor.r, Mathf.Max(pal.inkColor.g, pal.inkColor.b));
                Check(coreMax >= 1.5f, "Element HDR Core >= 1.5 for " + el);
                Check(inkMax <= 0.20f, "Element Dark Ink Contrast <= 0.20 for " + el);
            }
        }

        private static void RenderDualBackdropShowcase()
        {
            const int cellW = 360;
            const int cellH = 340;
            var sheet = new Texture2D(cellW * 4, cellH * 2, TextureFormat.RGB24, false);

            var uber = AssetDatabase.LoadAssetAtPath<Shader>(BuildStandardAnimeVfxToolset.UberShaderPath);
            var smoke = AssetDatabase.LoadAssetAtPath<Shader>(BuildStandardAnimeVfxToolset.CelSmokeShaderPath);
            var noise = AssetDatabase.LoadAssetAtPath<Texture2D>(BuildStandardAnimeVfxToolset.NoisePackPath);
            var shape = AssetDatabase.LoadAssetAtPath<Texture2D>(BuildStandardAnimeVfxToolset.ShapePackPath);
            var ink = AssetDatabase.LoadAssetAtPath<Texture2D>(BuildStandardAnimeVfxToolset.InkPackPath);

            try
            {
                // Row 1 (top in Texture2D coords = y=cellH): Bright Daylight (TeyvatGrassland)
                RenderRow(sheet, cellW, cellH, cellH,
                    new Color(0.56f, 0.78f, 0.96f), new Color(0.46f, 0.68f, 0.34f),
                    uber, smoke, noise, shape, ink);

                // Row 0 (bottom in Texture2D coords = y=0): Dark Night Stage (OsakaNight)
                RenderRow(sheet, cellW, cellH, 0,
                    new Color(0.08f, 0.10f, 0.18f), new Color(0.14f, 0.15f, 0.22f),
                    uber, smoke, noise, shape, ink);

                sheet.Apply();
                File.WriteAllBytes(Path.Combine(OutputDir, "toolset-dual-backdrop-showcase.png"), sheet.EncodeToPNG());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(sheet);
            }
        }

        private static void RenderRow(
            Texture2D sheet, int w, int h, int yOffset, Color skyBg, Color floorTint,
            Shader uber, Shader smoke, Texture2D noise, Texture2D shape, Texture2D ink)
        {
            for (var col = 0; col < 4; col++)
            {
                using (var fixture = new DualPreviewFixture(skyBg, floorTint))
                {
                    BuildArchetypeSample(fixture, col, uber, smoke, noise, shape, ink);
                    var frame = fixture.Render(w, h);
                    sheet.SetPixels(col * w, yOffset, w, h, frame.GetPixels());
                    UnityEngine.Object.DestroyImmediate(frame);
                }
            }
        }

        private static void BuildArchetypeSample(
            DualPreviewFixture fixture, int archetypeIdx,
            Shader uber, Shader smoke, Texture2D noise, Texture2D shape, Texture2D ink)
        {
            if (archetypeIdx == 0)
            {
                // 1. Hydro Elemental Vortex Cone + Ground Crack Anchor
                var pal = AnimeVfxElementPalette.ForElement(ElementId.Hydro);
                var groundMat = MakeUber(fixture, uber, noise, ink, pal, new Vector4(0, 0, 1, 0), new Vector4(0, 1, 0, 0),
                    0.85f, 0.03f, 0.10f, 0f, BlendMode.One, BlendMode.OneMinusSrcAlpha, 3000);
                fixture.AddMesh(BuildStandardAnimeVfxToolset.MeshGroundQuadPath, groundMat, new Vector3(0, 0.03f, 0), Quaternion.identity, Vector3.one * 1.4f);

                var vortexMat = MakeUber(fixture, uber, noise, shape, pal, new Vector4(1, 0, 0, 0), new Vector4(0, 0, 0, 1),
                    0.50f, 0.04f, 0.12f, 2.2f, BlendMode.One, BlendMode.OneMinusSrcAlpha, 3010);
                vortexMat.SetVector("_UVTilingScroll", new Vector4(2.2f, 1.4f, 0f, 0f));
                vortexMat.SetVector("_PolarTwist", new Vector4(0f, 0f, 0f, 0f));
                fixture.AddMesh(BuildStandardAnimeVfxToolset.MeshVortexConePath, vortexMat, new Vector3(0, 0.08f, 0), Quaternion.identity, Vector3.one * 0.95f);
            }
            else if (archetypeIdx == 1)
            {
                // 2. Crimson Razor Multi-Slash + Dark Ink Contrast
                var pal = AnimeVfxElementPalette.ForElement(ElementId.None);
                var inkMat = MakeUber(fixture, uber, noise, ink, pal, new Vector4(1, 0, 0, 0), new Vector4(1, 0, 0, 0),
                    0.95f, 0.025f, 0.08f, 0f, BlendMode.One, BlendMode.OneMinusSrcAlpha, 3005);
                var slashMat = MakeUber(fixture, uber, noise, ink, pal, new Vector4(0, 1, 0, 0), new Vector4(0, 0, 0, 1),
                    0.35f, 0.03f, 0.05f, 0f, BlendMode.One, BlendMode.OneMinusSrcAlpha, 3015);
                fixture.AddMesh(BuildStandardAnimeVfxToolset.MeshSlash180Path, inkMat, new Vector3(0, 1.15f, 0), Quaternion.Euler(28, 10, -34), Vector3.one * 1.55f);
                fixture.AddMesh(BuildStandardAnimeVfxToolset.MeshSlash180Path, slashMat, new Vector3(0, 1.18f, 0), Quaternion.Euler(-22, -15, 36), Vector3.one * 1.45f);
                fixture.AddMesh(BuildStandardAnimeVfxToolset.MeshSlash270Path, slashMat, new Vector3(0, 1.10f, 0), Quaternion.Euler(14, 45, -18), Vector3.one * 1.20f);
            }
            else if (archetypeIdx == 2)
            {
                // 3. Stepped Toon Flame Column + Rotating Base Crescents (Pyro)
                var pal = AnimeVfxElementPalette.ForElement(ElementId.Pyro);
                var flameMat = MakeUber(fixture, uber, noise, ink, pal, new Vector4(1, 0, 0, 0), new Vector4(0, 0, 0, 1),
                    0.30f, 0.022f, 0.16f, 0f, BlendMode.One, BlendMode.OneMinusSrcAlpha, 3010);
                flameMat.SetVector("_UVTilingScroll", new Vector4(3.0f, 1.5f, 0f, 0f));
                fixture.AddMesh(BuildStandardAnimeVfxToolset.MeshSlash270Path, flameMat, new Vector3(0, 0.25f, 0), Quaternion.Euler(8, 0, 0), Vector3.one * 1.15f);
                fixture.AddMesh(BuildStandardAnimeVfxToolset.MeshVortexConePath, flameMat, new Vector3(0, 0.10f, 0), Quaternion.identity, new Vector3(0.88f, 1.0f, 0.88f));
            }
            else
            {
                // 4. Cel Explosion Smoke + Ground Shockwave Ring + 4-Point Star Flare
                var pal = AnimeVfxElementPalette.ForElement(ElementId.Pyro);
                var ringMat = MakeUber(fixture, uber, noise, shape, pal, new Vector4(0, 1, 0, 0), new Vector4(0, 0, 0, 1),
                    0.25f, 0.03f, 0.05f, 0f, BlendMode.One, BlendMode.OneMinusSrcAlpha, 3004);
                fixture.AddMesh(BuildStandardAnimeVfxToolset.MeshShockRingPath, ringMat, new Vector3(0, 0.06f, 0), Quaternion.identity, Vector3.one * 1.55f);

                var smokeMat = fixture.TrackMaterial(new Material(smoke) { hideFlags = HideFlags.DontSave });
                smokeMat.SetTexture("_NoisePack", noise);
                smokeMat.SetTexture("_ShapeMask", shape);
                smokeMat.SetFloat("_LifeAge", 0.24f);
                smokeMat.SetFloat("_HeatAmount", 0.92f);
                smokeMat.SetFloat("_SoftParticleDist", 0f);
                smokeMat.renderQueue = 3012;
                fixture.AddMesh(BuildStandardAnimeVfxToolset.MeshGroundQuadPath, smokeMat, new Vector3(0, 0.95f, 0), Quaternion.Euler(-78, 0, 0), Vector3.one * 1.05f);

                var starMat = MakeUber(fixture, uber, noise, shape, pal, new Vector4(0, 0, 0, 1), new Vector4(1, 0, 0, 0),
                    0.0f, 0.08f, 0.02f, 0f, BlendMode.One, BlendMode.One, 3025);
                fixture.AddMesh(BuildStandardAnimeVfxToolset.MeshGroundQuadPath, starMat, new Vector3(-0.35f, 0.72f, -0.55f), Quaternion.Euler(-85, 0, 0), Vector3.one * 0.95f);
            }
        }

        private static Material MakeUber(
            DualPreviewFixture fixture, Shader shader, Texture2D noise, Texture2D shape,
            AnimeVfxElementPalette pal, Vector4 noiseChan, Vector4 maskChan,
            float inkWeight, float soft, float erosion, float fresnel, BlendMode src, BlendMode dst, int queue)
        {
            var m = fixture.TrackMaterial(new Material(shader) { hideFlags = HideFlags.DontSave });
            m.SetTexture("_NoisePack", noise);
            m.SetTexture("_ShapeMask", shape);
            m.SetVector("_NoiseChannel", noiseChan);
            m.SetVector("_MaskChannel", maskChan);
            m.SetColor("_CoreColor", pal.coreColor);
            m.SetColor("_MidColor", pal.midColor);
            m.SetColor("_RimColor", pal.rimColor);
            m.SetColor("_InkColor", pal.inkColor);
            m.SetFloat("_InkWeight", inkWeight);
            m.SetFloat("_ErosionSoftness", soft);
            m.SetFloat("_Erosion", erosion);
            m.SetFloat("_FresnelPower", fresnel);
            m.SetFloat("_CustomTime", 0.42f);
            m.SetFloat("_SoftParticleDist", 0f);
            m.SetFloat("_SrcBlend", (float)src);
            m.SetFloat("_DstBlend", (float)dst);
            m.renderQueue = queue;
            return m;
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("CHECK FAILED: " + message);
            _checks++;
        }

        private sealed class DualPreviewFixture : IDisposable
        {
            private readonly PreviewRenderUtility _preview = new PreviewRenderUtility();
            private readonly List<Material> _mats = new List<Material>();

            public DualPreviewFixture(Color skyBg, Color floorTint)
            {
                _preview.camera.clearFlags = CameraClearFlags.SolidColor;
                _preview.camera.backgroundColor = skyBg;
                _preview.camera.transform.position = new Vector3(0.4f, 2.35f, -4.4f);
                _preview.camera.transform.LookAt(new Vector3(0f, 0.95f, 0f));
                _preview.camera.fieldOfView = 42f;
                _preview.camera.nearClipPlane = 0.05f;
                _preview.camera.farClipPlane = 60f;
                _preview.lights[0].intensity = 1.25f;
                _preview.lights[0].transform.rotation = Quaternion.Euler(38f, -30f, 0f);
                _preview.lights[1].intensity = 0.50f;
                _preview.lights[1].transform.rotation = Quaternion.Euler(20f, 145f, 0f);

                var solid = Resources.Load<Shader>("ActorVisualEffects") ?? Shader.Find("Sprites/Default");
                var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.transform.position = new Vector3(0f, -0.05f, 0f);
                floor.transform.localScale = new Vector3(12f, 0.1f, 12f);
                if (solid != null)
                {
                    var fm = TrackMaterial(new Material(solid) { hideFlags = HideFlags.DontSave });
                    fm.SetColor("_Tint", floorTint);
                    fm.renderQueue = 1995;
                    floor.GetComponent<Renderer>().sharedMaterial = fm;
                }
                UnityEngine.Object.DestroyImmediate(floor.GetComponent<Collider>());
                _preview.AddSingleGO(floor);
            }

            public Material TrackMaterial(Material m) { _mats.Add(m); return m; }

            public void AddMesh(string meshAssetPath, Material mat, Vector3 pos, Quaternion rot, Vector3 scale)
            {
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshAssetPath);
                if (mesh == null) return;
                var go = new GameObject(mesh.name);
                go.transform.position = pos;
                go.transform.rotation = rot;
                go.transform.localScale = scale;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = mat;
                _preview.AddSingleGO(go);
            }

            public Texture2D Render(int width, int height)
            {
                _preview.BeginStaticPreview(new Rect(0, 0, width, height));
                _preview.Render(true);
                return _preview.EndStaticPreview();
            }

            public void Dispose()
            {
                _preview.Cleanup();
                foreach (var m in _mats) if (m != null) UnityEngine.Object.DestroyImmediate(m);
                _mats.Clear();
            }
        }
    }
}
#endif
