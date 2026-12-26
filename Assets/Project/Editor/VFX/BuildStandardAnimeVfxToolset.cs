#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using FightingAllstar.Core.Content;
using FightingAllstar.Presentation.VFX;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace FightingAllstar.EditorTools.VFX
{
    /// <summary>
    /// Generates the Fighting Allstar whole-game Standard Anime / Toon VFX Toolset
    /// under Assets/Project/Art/VFX/Standard/:
    ///   - 9 Procedural UV-Flow Meshes (Color32 vertex alpha seams)
    ///   - 3 Linear (sRGB OFF) Channel-Packed 512x512 Texture Packs
    ///   - 5 Standard Starter URP Materials
    ///   - 3 Starter Unity 6.7 VFX Graph Templates (copied from VFX Graph 17.7 package)
    ///   - 3 VFX-Graph-Enabled URP Shader Graph Starter Shells (Support VFX Graph = ON)
    /// </summary>
    public static class BuildStandardAnimeVfxToolset
    {
        public const string Root = "Assets/Project/Art/VFX/Standard";
        public const string MeshesDir = Root + "/Meshes";
        public const string TexturesDir = Root + "/Textures";
        public const string MaterialsDir = Root + "/Materials";
        public const string ShadersDir = Root + "/Shaders";
        public const string TemplatesDir = Root + "/Templates";

        public const string UberShaderPath = ShadersDir + "/FightingAllstar_AnimeVFX_Uber.shader";
        public const string CelSmokeShaderPath = ShadersDir + "/FightingAllstar_AnimeVFX_CelSmoke.shader";
        public const string DistortionShaderPath = ShadersDir + "/FightingAllstar_AnimeVFX_Distortion.shader";

        public const string NoisePackPath = TexturesDir + "/T_VFX_NoisePack_A.png";
        public const string ShapePackPath = TexturesDir + "/T_VFX_ShapePack_A.png";
        public const string InkPackPath = TexturesDir + "/T_VFX_InkPack_A.png";

        public const string MeshSlash180Path = MeshesDir + "/M_VFX_SlashArc_180.asset";
        public const string MeshSlash270Path = MeshesDir + "/M_VFX_SlashArc_270.asset";
        public const string MeshVortexConePath = MeshesDir + "/M_VFX_VortexCone.asset";
        public const string MeshShockRingPath = MeshesDir + "/M_VFX_ShockRing.asset";
        public const string MeshWindRingPath = MeshesDir + "/M_VFX_WindRing.asset";
        public const string MeshBreathConePath = MeshesDir + "/M_VFX_BreathCone.asset";
        public const string MeshHalfDomePath = MeshesDir + "/M_VFX_HalfDome.asset";
        public const string MeshSpikeNeedlePath = MeshesDir + "/M_VFX_SpikeNeedle.asset";
        public const string MeshGroundQuadPath = MeshesDir + "/M_VFX_GroundQuad.asset";

        [MenuItem("Tools/Fighting Allstar/VFX/Build Standard Anime VFX Toolset")]
        public static void Build()
        {
            EnsureFolder(Root);
            EnsureFolder(MeshesDir);
            EnsureFolder(TexturesDir);
            EnsureFolder(MaterialsDir);
            EnsureFolder(ShadersDir);
            EnsureFolder(TemplatesDir);

            // 1. Channel-packed Linear textures (sRGB = OFF)
            var noisePack = GenerateNoisePackTexture(NoisePackPath, 512);
            var shapePack = GenerateShapePackTexture(ShapePackPath, 512);
            var inkPack = GenerateInkPackTexture(InkPackPath, 512);

            // 2. Standard procedural UV-flow mesh kit (Color32 vertex alpha)
            SaveMesh(CreateSlashArcMesh(0.45f, 1.05f, 180f, 36, 4), MeshSlash180Path);
            SaveMesh(CreateSlashArcMesh(0.55f, 1.05f, 270f, 48, 4), MeshSlash270Path);
            SaveMesh(CreateVortexConeMesh(0.28f, 1.25f, 2.2f, 40, 12), MeshVortexConePath);
            SaveMesh(CreateShockRingMesh(0.42f, 1.15f, 0.14f, 48, 5), MeshShockRingPath);
            SaveMesh(CreateWindRingMesh(1.0f, 0.036f, 325f, 52, 8), MeshWindRingPath);
            SaveMesh(CreateBreathConeMesh(0.025f, 1.12f, 3.0f, 44, 18), MeshBreathConePath);
            SaveMesh(CreateHalfDomeMesh(1.0f, 32, 14), MeshHalfDomePath);
            SaveMesh(CreateSpikeNeedleMesh(0.16f, 1.85f), MeshSpikeNeedlePath);
            SaveMesh(CreateGroundQuadMesh(2.0f), MeshGroundQuadPath);

            // 3. Standard URP Materials
            var uberShader = AssetDatabase.LoadAssetAtPath<Shader>(UberShaderPath);
            var smokeShader = AssetDatabase.LoadAssetAtPath<Shader>(CelSmokeShaderPath);
            var distortShader = AssetDatabase.LoadAssetAtPath<Shader>(DistortionShaderPath);

            if (uberShader != null)
            {
                var pyro = AnimeVfxElementPalette.ForElement(ElementId.Pyro);
                var hydro = AnimeVfxElementPalette.ForElement(ElementId.Hydro);
                var crimson = AnimeVfxElementPalette.ForElement(ElementId.None);

                SaveUberMaterial(MaterialsDir + "/M_AnimeVFX_Uber_Premult.mat", uberShader, noisePack, shapePack,
                    pyro, new Vector4(1, 0, 0, 0), new Vector4(0, 0, 0, 1), BlendMode.One, BlendMode.OneMinusSrcAlpha,
                    inkWeight: 0.45f, erosionSoftness: 0.035f, coreAdd: 0.65f, renderQueue: 3010);

                SaveUberMaterial(MaterialsDir + "/M_AnimeVFX_Uber_Additive.mat", uberShader, noisePack, shapePack,
                    hydro, new Vector4(0, 1, 0, 0), new Vector4(1, 0, 0, 0), BlendMode.One, BlendMode.One,
                    inkWeight: 0.0f, erosionSoftness: 0.08f, coreAdd: 0.90f, renderQueue: 3025);

                SaveUberMaterial(MaterialsDir + "/M_AnimeVFX_Uber_Ink.mat", uberShader, noisePack, inkPack,
                    crimson, new Vector4(1, 0, 0, 0), new Vector4(1, 0, 0, 0), BlendMode.One, BlendMode.OneMinusSrcAlpha,
                    inkWeight: 0.92f, erosionSoftness: 0.025f, coreAdd: 0.20f, renderQueue: 3000);
            }

            if (smokeShader != null)
            {
                var mat = LoadOrCreateMaterial(MaterialsDir + "/M_AnimeVFX_CelSmoke.mat", smokeShader);
                mat.SetTexture("_NoisePack", noisePack);
                mat.SetTexture("_ShapeMask", shapePack);
                mat.renderQueue = 3012;
                EditorUtility.SetDirty(mat);
            }

            if (distortShader != null)
            {
                var mat = LoadOrCreateMaterial(MaterialsDir + "/M_AnimeVFX_Distortion.mat", distortShader);
                mat.SetTexture("_NoisePack", noisePack);
                mat.renderQueue = 2980;
                EditorUtility.SetDirty(mat);
            }

            // 4. Copy Unity 6.7 VFX Graph 17.7 official starter templates into Standard/Templates/
            CopyVfxTemplate("Minimal_System.vfx", TemplatesDir + "/VFX_Anime_BaseLoop.vfx");
            CopyVfxTemplate("Simple_Burst.vfx", TemplatesDir + "/VFX_Anime_BaseBurst.vfx");
            CopyVfxTemplate("Simple_Trail.vfx", TemplatesDir + "/VFX_Anime_BaseTrail.vfx");

            // 5. Generate URP Shader Graph starter shells with Support VFX Graph = ON
            TryCreateVfxShaderGraphShell(ShadersDir + "/SG_AnimeVFX_Uber.shadergraph", premultiply: true);
            TryCreateVfxShaderGraphShell(ShadersDir + "/SG_AnimeVFX_CelSmoke.shadergraph", premultiply: true);
            TryCreateVfxShaderGraphShell(ShadersDir + "/SG_AnimeVFX_Distortion.shadergraph", premultiply: false);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[FightingAllstar] Standard Anime VFX Toolset built cleanly at " + Root);
        }

        // ====================================================================
        // Procedural UV-Flow Mesh Generators (Color32 vertex alpha at seams)
        // ====================================================================

        public static Mesh CreateSlashArcMesh(float innerRadius, float outerRadius, float arcDegrees, int segs, int rings)
        {
            var mesh = new Mesh { name = "M_VFX_SlashArc_" + Mathf.RoundToInt(arcDegrees) };
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var cols = new List<Color32>();
            var tris = new List<int>();

            var halfRad = arcDegrees * 0.5f * Mathf.Deg2Rad;
            for (var s = 0; s <= segs; s++)
            {
                var u = (float)s / segs;
                var ang = Mathf.Lerp(-halfRad, halfRad, u);
                // Taper width sharply toward leading tip (u=1) and gracefully at tail (u=0)
                var tipTaper = SmoothStep01(0f, 0.20f, u) * SmoothStep01(0f, 0.28f, 1f - u);
                var localOuter = Mathf.Lerp(innerRadius + (outerRadius - innerRadius) * 0.12f, outerRadius, Mathf.Pow(tipTaper, 0.55f));
                var alphaAlong = (byte)Mathf.RoundToInt(Mathf.Clamp01(tipTaper * 1.4f) * 255f);

                for (var r = 0; r <= rings; r++)
                {
                    var v = (float)r / rings;
                    var rad = Mathf.Lerp(innerRadius, localOuter, v);
                    var yLift = Mathf.Sin(v * Mathf.PI) * 0.04f;
                    verts.Add(new Vector3(Mathf.Sin(ang) * rad, yLift, Mathf.Cos(ang) * rad));
                    norms.Add(Vector3.up);
                    uvs.Add(new Vector2(u, v));

                    var edgeFade = Mathf.Sin(v * Mathf.PI);
                    var a = (byte)Mathf.RoundToInt(Mathf.Clamp01(edgeFade * 2.2f) * alphaAlong);
                    cols.Add(new Color32(255, 255, 255, a));
                }
            }

            var stride = rings + 1;
            for (var s = 0; s < segs; s++)
            {
                for (var r = 0; r < rings; r++)
                {
                    var i0 = s * stride + r;
                    var i1 = (s + 1) * stride + r;
                    var i2 = i0 + 1;
                    var i3 = i1 + 1;
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                    tris.Add(i1); tris.Add(i2); tris.Add(i3);
                }
            }

            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        public static Mesh CreateVortexConeMesh(float bottomRadius, float topRadius, float height, int radialSegs, int heightSegs)
        {
            var mesh = new Mesh { name = "M_VFX_VortexCone" };
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var cols = new List<Color32>();
            var tris = new List<int>();

            for (var h = 0; h <= heightSegs; h++)
            {
                var v = (float)h / heightSegs;
                // Concave anime tornado flare curve
                var flare = Mathf.Pow(v, 1.35f);
                var radius = Mathf.Lerp(bottomRadius, topRadius, flare);
                var y = v * height;
                var seamAlpha = SmoothStep01(0f, 0.14f, v) * SmoothStep01(0f, 0.20f, 1f - v);
                var alphaByte = (byte)Mathf.RoundToInt(seamAlpha * 255f);

                for (var s = 0; s <= radialSegs; s++)
                {
                    var u = (float)s / radialSegs;
                    var ang = u * Mathf.PI * 2f;
                    var cos = Mathf.Cos(ang);
                    var sin = Mathf.Sin(ang);
                    verts.Add(new Vector3(cos * radius, y, sin * radius));
                    norms.Add(new Vector3(cos, 0.25f, sin).normalized);
                    uvs.Add(new Vector2(u, v));
                    cols.Add(new Color32(255, 255, 255, alphaByte));
                }
            }

            var stride = radialSegs + 1;
            for (var h = 0; h < heightSegs; h++)
            {
                for (var s = 0; s < radialSegs; s++)
                {
                    var i0 = h * stride + s;
                    var i1 = i0 + 1;
                    var i2 = (h + 1) * stride + s;
                    var i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                    tris.Add(i1); tris.Add(i2); tris.Add(i3);
                }
            }

            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        public static Mesh CreateShockRingMesh(float innerRadius, float outerRadius, float bevelHeight, int radialSegs, int rings)
        {
            var mesh = new Mesh { name = "M_VFX_ShockRing" };
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var cols = new List<Color32>();
            var tris = new List<int>();

            for (var s = 0; s <= radialSegs; s++)
            {
                var u = (float)s / radialSegs;
                var ang = u * Mathf.PI * 2f;
                var cos = Mathf.Cos(ang);
                var sin = Mathf.Sin(ang);

                for (var r = 0; r <= rings; r++)
                {
                    var v = (float)r / rings;
                    var rad = Mathf.Lerp(innerRadius, outerRadius, v);
                    var y = Mathf.Sin(v * Mathf.PI) * bevelHeight;
                    verts.Add(new Vector3(cos * rad, y, sin * rad));
                    norms.Add(new Vector3(cos * 0.2f, 1f, sin * 0.2f).normalized);
                    uvs.Add(new Vector2(u, v));

                    var fade = SmoothStep01(0f, 0.18f, v) * SmoothStep01(0f, 0.18f, 1f - v);
                    cols.Add(new Color32(255, 255, 255, (byte)Mathf.RoundToInt(fade * 255f)));
                }
            }

            var stride = rings + 1;
            for (var s = 0; s < radialSegs; s++)
            {
                for (var r = 0; r < rings; r++)
                {
                    var i0 = s * stride + r;
                    var i1 = (s + 1) * stride + r;
                    var i2 = i0 + 1;
                    var i3 = i1 + 1;
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                    tris.Add(i1); tris.Add(i2); tris.Add(i3);
                }
            }

            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        public static Mesh CreateWindRingMesh(float majorRadius, float tubeRadius, float arcDegrees, int majorSegs, int minorSegs)
        {
            var mesh = new Mesh { name = "M_VFX_WindRing" };
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var cols = new List<Color32>();
            var tris = new List<int>();

            var totalRad = arcDegrees * Mathf.Deg2Rad;
            for (var i = 0; i <= majorSegs; i++)
            {
                var u = (float)i / majorSegs;
                var theta = u * totalRad;
                var taper = SmoothStep01(0f, 0.14f, u) * SmoothStep01(0f, 0.18f, 1f - u);
                var localTube = tubeRadius * Mathf.Lerp(0.15f, 1f, taper);
                var alpha = (byte)Mathf.RoundToInt(Mathf.Clamp01(taper * 1.4f) * 255f);

                var center = new Vector3(Mathf.Cos(theta) * majorRadius, Mathf.Sin(theta) * majorRadius, 0f);
                var radialDir = new Vector3(Mathf.Cos(theta), Mathf.Sin(theta), 0f);

                for (var j = 0; j <= minorSegs; j++)
                {
                    var v = (float)j / minorSegs;
                    var phi = v * Mathf.PI * 2f;
                    var normal = (radialDir * Mathf.Cos(phi) * 1.15f + Vector3.forward * Mathf.Sin(phi) * 0.55f).normalized;
                    var offset = radialDir * (Mathf.Cos(phi) * localTube * 1.25f) + Vector3.forward * (Mathf.Sin(phi) * localTube * 0.55f);
                    verts.Add(center + offset);
                    norms.Add(normal);
                    uvs.Add(new Vector2(u, v));
                    cols.Add(new Color32(255, 255, 255, alpha));
                }
            }

            var stride = minorSegs + 1;
            for (var i = 0; i < majorSegs; i++)
            {
                for (var j = 0; j < minorSegs; j++)
                {
                    var i0 = i * stride + j;
                    var i1 = (i + 1) * stride + j;
                    var i2 = i0 + 1;
                    var i3 = i1 + 1;
                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                    tris.Add(i1); tris.Add(i3); tris.Add(i2);
                }
            }

            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        public static Mesh CreateBreathConeMesh(float originRadius, float mouthRadius, float length, int radialSegs, int lengthSegs)
        {
            var mesh = new Mesh { name = "M_VFX_BreathCone" };
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var cols = new List<Color32>();
            var tris = new List<int>();

            for (var l = 0; l <= lengthSegs; l++)
            {
                var v = (float)l / lengthSegs;
                // Pinpoint mouth origin -> sleek expanding throat -> undulating billowing anime fireball head
                var curve = Mathf.Pow(v, 1.35f) + Mathf.Sin(v * Mathf.PI) * 0.14f * v;
                var radius = Mathf.Lerp(originRadius, mouthRadius, Mathf.Clamp01(curve));
                var z = v * length;
                var seamFade = SmoothStep01(0f, 0.03f, v) * SmoothStep01(0f, 0.18f, 1f - v);
                var alpha = (byte)Mathf.RoundToInt(seamFade * 255f);

                for (var s = 0; s <= radialSegs; s++)
                {
                    var u = (float)s / radialSegs;
                    var ang = u * Mathf.PI * 2f;
                    var cos = Mathf.Cos(ang);
                    var sin = Mathf.Sin(ang);
                    // Subtle organic sakuga scalloped flare so cone silhouette never reads as a ruler-straight line
                    var lobe = 1f + 0.11f * Mathf.Sin(ang * 5f + v * 7f) * v + 0.07f * Mathf.Cos(ang * 3f - v * 9f) * v;
                    var rFinal = radius * lobe;
                    verts.Add(new Vector3(cos * rFinal, sin * rFinal, z));
                    norms.Add(new Vector3(cos, sin, -0.25f).normalized);
                    uvs.Add(new Vector2(u, v));
                    cols.Add(new Color32(255, 255, 255, alpha));
                }
            }

            var stride = radialSegs + 1;
            for (var l = 0; l < lengthSegs; l++)
            {
                for (var s = 0; s < radialSegs; s++)
                {
                    var i0 = l * stride + s;
                    var i1 = i0 + 1;
                    var i2 = (l + 1) * stride + s;
                    var i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                    tris.Add(i1); tris.Add(i3); tris.Add(i2);
                }
            }

            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        public static Mesh CreateHalfDomeMesh(float radius, int lonSegs, int latSegs)
        {
            var mesh = new Mesh { name = "M_VFX_HalfDome" };
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var cols = new List<Color32>();
            var tris = new List<int>();

            for (var lat = 0; lat <= latSegs; lat++)
            {
                var v = (float)lat / latSegs;
                var phi = v * Mathf.PI * 0.5f;
                var y = Mathf.Sin(phi) * radius;
                var ringR = Mathf.Cos(phi) * radius;
                var alpha = (byte)Mathf.RoundToInt(SmoothStep01(0f, 0.15f, v) * 255f);

                for (var lon = 0; lon <= lonSegs; lon++)
                {
                    var u = (float)lon / lonSegs;
                    var theta = u * Mathf.PI * 2f;
                    var pos = new Vector3(Mathf.Cos(theta) * ringR, y, Mathf.Sin(theta) * ringR);
                    verts.Add(pos);
                    norms.Add(pos.normalized);
                    uvs.Add(new Vector2(u, v));
                    cols.Add(new Color32(255, 255, 255, alpha));
                }
            }

            var stride = lonSegs + 1;
            for (var lat = 0; lat < latSegs; lat++)
            {
                for (var lon = 0; lon < lonSegs; lon++)
                {
                    var i0 = lat * stride + lon;
                    var i1 = i0 + 1;
                    var i2 = (lat + 1) * stride + lon;
                    var i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                    tris.Add(i1); tris.Add(i2); tris.Add(i3);
                }
            }

            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        public static Mesh CreateSpikeNeedleMesh(float baseWidth, float length)
        {
            // Crossed 2-plane razor needle pivoted at base (0,0,0), pointing +Y for hitstop starbursts
            var mesh = new Mesh { name = "M_VFX_SpikeNeedle" };
            var hw = baseWidth * 0.5f;
            var midY = length * 0.18f;

            var verts = new Vector3[]
            {
                // Plane XY
                new Vector3(0f, 0f, 0f),
                new Vector3(-hw, midY, 0f),
                new Vector3(hw, midY, 0f),
                new Vector3(0f, length, 0f),
                // Plane ZY
                new Vector3(0f, 0f, 0f),
                new Vector3(0f, midY, -hw),
                new Vector3(0f, midY, hw),
                new Vector3(0f, length, 0f),
            };
            var norms = new Vector3[]
            {
                Vector3.back, Vector3.back, Vector3.back, Vector3.back,
                Vector3.right, Vector3.right, Vector3.right, Vector3.right
            };
            var uvs = new Vector2[]
            {
                new Vector2(0.5f, 0f), new Vector2(0f, 0.2f), new Vector2(1f, 0.2f), new Vector2(0.5f, 1f),
                new Vector2(0.5f, 0f), new Vector2(0f, 0.2f), new Vector2(1f, 0.2f), new Vector2(0.5f, 1f),
            };
            var cols = new Color32[]
            {
                new Color32(255, 255, 255, 220), new Color32(255, 255, 255, 255),
                new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 0),
                new Color32(255, 255, 255, 220), new Color32(255, 255, 255, 255),
                new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 0),
            };
            var tris = new int[]
            {
                0, 1, 2, 1, 3, 2,
                4, 5, 6, 5, 7, 6
            };

            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        public static Mesh CreateGroundQuadMesh(float size)
        {
            var mesh = new Mesh { name = "M_VFX_GroundQuad" };
            var h = size * 0.5f;
            mesh.SetVertices(new[]
            {
                new Vector3(-h, 0f, -h),
                new Vector3(h, 0f, -h),
                new Vector3(-h, 0f, h),
                new Vector3(h, 0f, h)
            });
            mesh.SetNormals(new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
            mesh.SetUVs(0, new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) });
            mesh.SetColors(new[]
            {
                new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255),
                new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255)
            });
            mesh.SetTriangles(new[] { 0, 2, 1, 1, 2, 3 }, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // ====================================================================
        // Linear Channel-Packed Procedural Texture Generators (sRGB = OFF)
        // ====================================================================

        private static Texture2D GenerateNoisePackTexture(string assetPath, int size)
        {
            var pixels = new Color32[size * size];
            for (var y = 0; y < size; y++)
            {
                var v = (float)y / size;
                for (var x = 0; x < size; x++)
                {
                    var u = (float)x / size;

                    // R: Stylized directional flame / energy tongues (tileable)
                    var warp = TileFbm(u * 4f, v * 4f, 4, 3, 17);
                    var tongues = TileFbm((u + warp * 0.22f) * 6f, v * 3f, 6, 3, 31);
                    tongues = Mathf.Clamp01((tongues - 0.18f) * 1.45f);

                    // G: High-frequency whip filaments / directional speed streaks (tileable)
                    var filWarp = TileFbm(u * 3f, v * 3f, 3, 2, 53);
                    var filaments = Mathf.Pow(TileFbm((u + filWarp * 0.14f) * 12f, v * 2f, 12, 3, 71), 1.6f);

                    // B: Tileable Voronoi cellular dissolve field
                    var voronoi = 1f - TileVoronoi(u * 6f, v * 6f, 6, 97);
                    voronoi = Mathf.Clamp01(voronoi * 1.15f);

                    // A: Smooth multi-octave distortion noise
                    var softNoise = TileFbm(u * 5f, v * 5f, 5, 4, 131);

                    pixels[y * size + x] = new Color32(
                        ToByte(tongues),
                        ToByte(filaments),
                        ToByte(voronoi),
                        ToByte(softNoise));
                }
            }
            return WriteLinearPng(assetPath, size, pixels, TextureWrapMode.Repeat);
        }

        private static Texture2D GenerateShapePackTexture(string assetPath, int size)
        {
            var pixels = new Color32[size * size];
            for (var y = 0; y < size; y++)
            {
                var v = (float)y / size;
                for (var x = 0; x < size; x++)
                {
                    var u = (float)x / size;
                    var p = new Vector2(u * 2f - 1f, v * 2f - 1f);
                    var r = p.magnitude;
                    var borderSafe = BorderGuard(u, v, 4f / size);

                    // R: 4-Point Anime Impact Cross Star Flare
                    var coreGlow = Mathf.Exp(-r * r * 14f);
                    var hSpike = Mathf.Exp(-Mathf.Abs(p.y) * 26f) * Mathf.Clamp01(1f - Mathf.Abs(p.x) * 1.04f);
                    var vSpike = Mathf.Exp(-Mathf.Abs(p.x) * 26f) * Mathf.Clamp01(1f - Mathf.Abs(p.y) * 1.04f);
                    var diagSpike = Mathf.Exp(-Mathf.Abs(p.x - p.y) * 32f) * Mathf.Clamp01(1f - r * 1.6f) * 0.45f
                                  + Mathf.Exp(-Mathf.Abs(p.x + p.y) * 32f) * Mathf.Clamp01(1f - r * 1.6f) * 0.45f;
                    var star = Mathf.Clamp01((coreGlow + hSpike * 0.95f + vSpike * 0.95f + diagSpike) * borderSafe);

                    // G: Razor Tapered Speed Needle (vertical along V, centered U=0.5)
                    var halfW = Mathf.Lerp(0.02f, 0.24f, Mathf.Sin(v * Mathf.PI)) * (1f - SmoothStep01(0.65f, 1f, v));
                    var dx = Mathf.Abs(u - 0.5f) / Mathf.Max(0.005f, halfW);
                    var needle = Mathf.Clamp01((1f - SmoothStep01(0.35f, 1f, dx)) * Mathf.Sin(v * Mathf.PI) * borderSafe);

                    // B: Fluffy Anime Cel-Cloud SDF (clustered overlapping lobes)
                    var d0 = Vector2.Distance(p, new Vector2(0.00f, 0.00f)) - 0.52f;
                    var d1 = Vector2.Distance(p, new Vector2(0.30f, 0.16f)) - 0.34f;
                    var d2 = Vector2.Distance(p, new Vector2(-0.32f, 0.12f)) - 0.33f;
                    var d3 = Vector2.Distance(p, new Vector2(0.05f, -0.28f)) - 0.35f;
                    var d4 = Vector2.Distance(p, new Vector2(-0.18f, -0.24f)) - 0.28f;
                    var sdf = Mathf.Min(d0, Mathf.Min(Mathf.Min(d1, d2), Mathf.Min(d3, d4)));
                    var cloudSdf = Mathf.Clamp01((0.5f - sdf * 1.35f) * borderSafe);

                    // A: Crisp Tapered Shockwave Ring
                    var ringDist = Mathf.Abs(r - 0.72f);
                    var ring = Mathf.Clamp01((1f - SmoothStep01(0.02f, 0.14f, ringDist)) * borderSafe);

                    pixels[y * size + x] = new Color32(
                        ToByte(star),
                        ToByte(needle),
                        ToByte(cloudSdf),
                        ToByte(ring));
                }
            }
            return WriteLinearPng(assetPath, size, pixels, TextureWrapMode.Clamp);
        }

        private static Texture2D GenerateInkPackTexture(string assetPath, int size)
        {
            var pixels = new Color32[size * size];
            for (var y = 0; y < size; y++)
            {
                var v = (float)y / size;
                for (var x = 0; x < size; x++)
                {
                    var u = (float)x / size;
                    var p = new Vector2(u * 2f - 1f, v * 2f - 1f);
                    var r = p.magnitude;
                    var ang = Mathf.Atan2(p.y, p.x);
                    var borderSafe = BorderGuard(u, v, 4f / size);

                    // R: Dry-Brush Anime Slash Stroke (U: tail->tip, V: across width)
                    var brushNoise = TileFbm(u * 3f, v * 14f, 3, 3, 211);
                    var along = SmoothStep01(0f, 0.18f, u) * (1f - SmoothStep01(0.76f, 1f, u));
                    var across = 1f - SmoothStep01(0.20f, 0.48f, Mathf.Abs(v - 0.5f) + (brushNoise - 0.5f) * 0.18f);
                    var brushSlash = Mathf.Clamp01(along * across * (0.65f + 0.55f * brushNoise) * borderSafe);

                    // G: Radial Ground Impact Cracks + Shock Ring
                    var spokeFreq = Mathf.Abs(Mathf.Sin(ang * 7f + TileFbm(u * 5f, v * 5f, 5, 2, 173) * 2.2f));
                    var crackSpokes = (1f - SmoothStep01(0.04f, 0.16f, spokeFreq)) *
                                      SmoothStep01(0.18f, 0.30f, r) * (1f - SmoothStep01(0.65f, 0.94f, r));
                    var innerCrater = (1f - SmoothStep01(0.03f, 0.10f, Mathf.Abs(r - 0.44f))) * 0.85f;
                    var cracks = Mathf.Clamp01((crackSpokes + innerCrater) * borderSafe);

                    // B: Stylized Ink Splatter / Petal Silhouette
                    var petalLen = 0.52f + 0.22f * Mathf.Cos(ang * 3f + 0.4f);
                    var splatter = Mathf.Clamp01((1f - SmoothStep01(petalLen - 0.12f, petalLen, r)) * borderSafe);

                    // A: Clean Crescent Arc Width Taper
                    var arcAcross = Mathf.Pow(Mathf.Sin(Mathf.Clamp01(v) * Mathf.PI), 0.7f);
                    var arcAlong = SmoothStep01(0f, 0.14f, u) * (1f - SmoothStep01(0.84f, 1f, u));
                    var arcTaper = Mathf.Clamp01(arcAcross * arcAlong * borderSafe);

                    pixels[y * size + x] = new Color32(
                        ToByte(brushSlash),
                        ToByte(cracks),
                        ToByte(splatter),
                        ToByte(arcTaper));
                }
            }
            return WriteLinearPng(assetPath, size, pixels, TextureWrapMode.Clamp);
        }

        // ====================================================================
        // Asset Save, Texture Import, Template Copy & ShaderGraph Shell Helpers
        // ====================================================================

        private static Texture2D WriteLinearPng(string assetPath, int size, Color32[] pixels, TextureWrapMode wrapMode)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            var fullPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", assetPath));
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            File.WriteAllBytes(fullPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = false; // MANDATORY for Linear channel-packed VFX data!
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = false;
                importer.wrapMode = wrapMode;
                importer.mipmapEnabled = true;
                importer.maxTextureSize = 512;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Mesh SaveMesh(Mesh mesh, string assetPath)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing != null)
            {
                EditorUtility.CopySerialized(mesh, existing);
                EditorUtility.SetDirty(existing);
                UnityEngine.Object.DestroyImmediate(mesh);
                return existing;
            }
            AssetDatabase.CreateAsset(mesh, assetPath);
            return mesh;
        }

        private static Material LoadOrCreateMaterial(string assetPath, Shader shader)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else
            {
                mat.shader = shader;
            }
            return mat;
        }

        private static void SaveUberMaterial(
            string assetPath, Shader shader, Texture2D noisePack, Texture2D shapeMask,
            AnimeVfxElementPalette palette, Vector4 noiseChan, Vector4 maskChan,
            BlendMode src, BlendMode dst, float inkWeight, float erosionSoftness, float coreAdd, int renderQueue)
        {
            var mat = LoadOrCreateMaterial(assetPath, shader);
            mat.SetTexture("_NoisePack", noisePack);
            mat.SetTexture("_ShapeMask", shapeMask);
            mat.SetVector("_NoiseChannel", noiseChan);
            mat.SetVector("_MaskChannel", maskChan);
            mat.SetColor("_CoreColor", palette.coreColor);
            mat.SetColor("_MidColor", palette.midColor);
            mat.SetColor("_RimColor", palette.rimColor);
            mat.SetColor("_InkColor", palette.inkColor);
            mat.SetFloat("_InkWeight", inkWeight);
            mat.SetFloat("_ErosionSoftness", erosionSoftness);
            mat.SetFloat("_CoreAdditiveFactor", coreAdd);
            mat.SetFloat("_SrcBlend", (float)src);
            mat.SetFloat("_DstBlend", (float)dst);
            mat.renderQueue = renderQueue;
            EditorUtility.SetDirty(mat);
        }

        private static void CopyVfxTemplate(string templateFileName, string destinationAssetPath)
        {
            if (File.Exists(Path.GetFullPath(Path.Combine(Application.dataPath, "..", destinationAssetPath))))
                return;

            var pkgTemplate = Path.GetFullPath(Path.Combine(
                Application.dataPath, "../Packages/com.unity.visualeffectgraph/Editor/Templates", templateFileName));

            if (!File.Exists(pkgTemplate))
            {
                var cacheRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/PackageCache"));
                if (Directory.Exists(cacheRoot))
                {
                    foreach (var dir in Directory.GetDirectories(cacheRoot, "com.unity.visualeffectgraph*"))
                    {
                        var candidate = Path.Combine(dir, "Editor/Templates", templateFileName);
                        if (File.Exists(candidate)) { pkgTemplate = candidate; break; }
                    }
                }
            }

            if (File.Exists(pkgTemplate))
            {
                var destFull = Path.GetFullPath(Path.Combine(Application.dataPath, "..", destinationAssetPath));
                Directory.CreateDirectory(Path.GetDirectoryName(destFull));
                File.Copy(pkgTemplate, destFull, overwrite: false);
                AssetDatabase.ImportAsset(destinationAssetPath, ImportAssetOptions.ForceUpdate);
            }
        }

        /// <summary>
        /// Safely generates a valid Unity 6.7 URP Unlit Shader Graph shell with Support VFX Graph = ON
        /// via ShaderGraph's internal GraphData + UniversalTarget serialization, never overwriting existing authored graphs.
        /// </summary>
        private static void TryCreateVfxShaderGraphShell(string assetPath, bool premultiply)
        {
            var fullPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", assetPath));
            if (File.Exists(fullPath)) return;

            try
            {
                var sgAsm = Assembly.Load("Unity.ShaderGraph.Editor");
                var urpAsm = Assembly.Load("Unity.RenderPipelines.Universal.Editor");
                var graphDataType = sgAsm?.GetType("UnityEditor.ShaderGraph.GraphData");
                var targetType = urpAsm?.GetType("UnityEditor.Rendering.Universal.ShaderGraph.UniversalTarget");
                var unlitSubType = urpAsm?.GetType("UnityEditor.Rendering.Universal.ShaderGraph.UniversalUnlitSubTarget");
                var fileUtilsType = sgAsm?.GetType("UnityEditor.ShaderGraph.FileUtilities");

                if (graphDataType == null || targetType == null || unlitSubType == null || fileUtilsType == null)
                    return;

                var graph = Activator.CreateInstance(graphDataType);
                var target = Activator.CreateInstance(targetType);

                var trySetSub = targetType.GetMethod("TrySetActiveSubTarget", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                trySetSub?.Invoke(target, new object[] { unlitSubType });

                // Enable Support VFX Graph + Transparent + Premultiply/Alpha + Cull Off + ZWrite Off
                SetMember(target, "m_SupportVFX", true);
                SetEnumMember(target, "surfaceType", "Transparent");
                SetEnumMember(target, "alphaMode", premultiply ? "Premultiply" : "Alpha");
                SetEnumMember(target, "renderFace", "Both");
                SetEnumMember(target, "zWriteControl", "ForceDisabled");

                var setTargets = graphDataType.GetMethod("SetActiveTargets", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                var targetBaseType = sgAsm.GetType("UnityEditor.ShaderGraph.Target");
                var targetList = Array.CreateInstance(targetBaseType, 1);
                targetList.SetValue(target, 0);
                setTargets?.Invoke(graph, new object[] { targetList });

                var initMethod = graphDataType.GetMethod("InitializeOutputs", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (initMethod != null)
                {
                    var blockFieldsType = sgAsm.GetType("UnityEditor.ShaderGraph.BlockFields");
                    var surfType = blockFieldsType?.GetNestedType("SurfaceDescription");
                    var vertType = blockFieldsType?.GetNestedType("VertexDescription");
                    var descType = sgAsm.GetType("UnityEditor.ShaderGraph.BlockFieldDescriptor");
                    if (surfType != null && vertType != null && descType != null)
                    {
                        var blocks = Array.CreateInstance(descType, 5);
                        blocks.SetValue(vertType.GetField("Position")?.GetValue(null), 0);
                        blocks.SetValue(vertType.GetField("Normal")?.GetValue(null), 1);
                        blocks.SetValue(vertType.GetField("Tangent")?.GetValue(null), 2);
                        blocks.SetValue(surfType.GetField("BaseColor")?.GetValue(null), 3);
                        blocks.SetValue(surfType.GetField("Alpha")?.GetValue(null), 4);
                        initMethod.Invoke(graph, new object[] { targetList, blocks });
                    }
                }

                var writeMethod = fileUtilsType.GetMethod("WriteShaderGraphToDisk", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                writeMethod?.Invoke(null, new object[] { assetPath, graph });
                if (File.Exists(fullPath))
                    AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[FightingAllstar] Skipped automatic ShaderGraph shell creation for " + assetPath +
                    " (create manually via Create > Shader Graph > URP > Unlit Shader Graph and enable Support VFX Graph): " + ex.Message);
            }
        }

        private static void SetMember(object obj, string name, object value)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            var prop = obj.GetType().GetProperty(name, flags);
            if (prop != null && prop.CanWrite) { prop.SetValue(obj, value); return; }
            var field = obj.GetType().GetField(name, flags);
            if (field != null) field.SetValue(obj, value);
        }

        private static void SetEnumMember(object obj, string name, string enumValueName)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            var prop = obj.GetType().GetProperty(name, flags);
            if (prop != null && prop.CanWrite && prop.PropertyType.IsEnum)
            {
                prop.SetValue(obj, Enum.Parse(prop.PropertyType, enumValueName));
                return;
            }
            var field = obj.GetType().GetField(name, flags);
            if (field != null && field.FieldType.IsEnum)
                field.SetValue(obj, Enum.Parse(field.FieldType, enumValueName));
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

        // ====================================================================
        // Deterministic Tileable Procedural Math
        // ====================================================================

        private static float SmoothStep01(float edge0, float edge1, float x)
        {
            var t = Mathf.Clamp01((x - edge0) / Mathf.Max(0.00001f, edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static float BorderGuard(float u, float v, float pad)
        {
            var gx = SmoothStep01(0f, pad, u) * SmoothStep01(0f, pad, 1f - u);
            var gy = SmoothStep01(0f, pad, v) * SmoothStep01(0f, pad, 1f - v);
            return gx * gy;
        }

        private static byte ToByte(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(v) * 255f), 0, 255);

        private static float Hash2D(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0x00FFFFFFu) / 16777215f;
            }
        }

        private static float TileValueNoise(float x, float y, int period, int seed)
        {
            var ix = Mathf.FloorToInt(x);
            var iy = Mathf.FloorToInt(y);
            var fx = x - ix;
            var fy = y - iy;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);

            var x0 = ((ix % period) + period) % period;
            var y0 = ((iy % period) + period) % period;
            var x1 = (x0 + 1) % period;
            var y1 = (y0 + 1) % period;

            var a = Hash2D(x0, y0, seed);
            var b = Hash2D(x1, y0, seed);
            var c = Hash2D(x0, y1, seed);
            var d = Hash2D(x1, y1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        private static float TileFbm(float x, float y, int basePeriod, int octaves, int seed)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            int period = Mathf.Max(1, basePeriod);
            for (var o = 0; o < octaves; o++)
            {
                sum += TileValueNoise(x, y, period, seed + o * 19) * amp;
                norm += amp;
                x *= 2f; y *= 2f; period *= 2; amp *= 0.5f;
            }
            return sum / Mathf.Max(0.0001f, norm);
        }

        private static float TileVoronoi(float x, float y, int period, int seed)
        {
            var ix = Mathf.FloorToInt(x);
            var iy = Mathf.FloorToInt(y);
            var minDist = 10f;
            for (var oy = -1; oy <= 1; oy++)
            {
                for (var ox = -1; ox <= 1; ox++)
                {
                    var cx = ix + ox;
                    var cy = iy + oy;
                    var px = ((cx % period) + period) % period;
                    var py = ((cy % period) + period) % period;
                    var rx = cx + Hash2D(px, py, seed);
                    var ry = cy + Hash2D(px, py, seed + 41);
                    var d = Mathf.Sqrt((rx - x) * (rx - x) + (ry - y) * (ry - y));
                    if (d < minDist) minDist = d;
                }
            }
            return Mathf.Clamp01(minDist);
        }
    }
}
#endif
