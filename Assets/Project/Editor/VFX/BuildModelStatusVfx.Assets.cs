#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace FightingAllstar.EditorTools.VFX
{
    public static partial class BuildModelStatusVfx
    {
        // ====================================================================
        // Procedural 3D Meshes with [0..1] Flow UVs & Color32 Seam-Fade Alpha
        // ====================================================================

        private static Mesh BuildOrbitRibbonMesh(string assetPath, float arcDegrees = 300f, float radius = 0.88f, float halfWidth = 0.14f, float waveAmp = 0.14f)
        {
            return BuildRibbonArcMesh(assetPath, "M_ModelVFX_OrbitRibbon", arcDegrees, radius, halfWidth, waveAmp);
        }

        private static Mesh BuildSmallArcWispMesh(string assetPath)
        {
            // Short, slender, non-circular anime brushstroke wisp (~115 deg arc, never connects into a circle!)
            return BuildRibbonArcMesh(assetPath, "M_ModelVFX_SmallArcWisp",
                arcDegrees: 115f, radius: 0.80f, halfWidth: 0.065f, waveAmp: 0.11f);
        }

        private static Mesh BuildRibbonArcMesh(string assetPath, string meshName, float arcDegrees, float radius, float halfWidth, float waveAmp)
        {
            const int segs = 36;
            var verts = new List<Vector3>((segs + 1) * 2);
            var uvs = new List<Vector2>((segs + 1) * 2);
            var colors = new List<Color32>((segs + 1) * 2);
            var tris = new List<int>(segs * 12);

            var arcRad = arcDegrees * Mathf.Deg2Rad;
            for (var i = 0; i <= segs; i++)
            {
                var u = i / (float)segs;
                var ang = (u - 0.5f) * arcRad;
                // Taper ribbon width smoothly toward both ends like a delicate hand-drawn anime wisp!
                var taper = Mathf.Sin(u * Mathf.PI);
                taper = Mathf.Pow(Mathf.Clamp01(taper), 0.75f);
                var w = halfWidth * Mathf.Lerp(0.08f, 1.10f, taper);

                var cx = Mathf.Cos(ang) * radius;
                var cz = Mathf.Sin(ang) * radius;
                var cy = Mathf.Sin(u * Mathf.PI * 1.5f) * waveAmp;
                var radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));

                // Ribbon tilted slightly outward so it catches both side and top-down battle cameras!
                var upVec = (Vector3.up * 0.80f + radial * 0.60f).normalized;
                verts.Add(new Vector3(cx, cy, cz) - upVec * w);
                verts.Add(new Vector3(cx, cy, cz) + upVec * w);
                uvs.Add(new Vector2(u, 0f));
                uvs.Add(new Vector2(u, 1f));

                var tipAlpha = (byte)Mathf.RoundToInt(Mathf.Clamp01(Mathf.Sin(u * Mathf.PI) * 2.0f) * 255f);
                colors.Add(new Color32(255, 255, 255, tipAlpha));
                colors.Add(new Color32(255, 255, 255, tipAlpha));

                if (i < segs)
                {
                    var v0 = i * 2;
                    var v1 = v0 + 1;
                    var v2 = v0 + 2;
                    var v3 = v0 + 3;
                    // Double-sided so front and back wraps always render crisply
                    tris.Add(v0); tris.Add(v1); tris.Add(v2);
                    tris.Add(v2); tris.Add(v1); tris.Add(v3);
                    tris.Add(v0); tris.Add(v2); tris.Add(v1);
                    tris.Add(v2); tris.Add(v3); tris.Add(v1);
                }
            }

            return SaveMeshAsset(assetPath, meshName, verts, uvs, colors, tris);
        }

        private static Mesh BuildGroundDiskMesh(string assetPath, float halfSize = 1.0f)
        {
            var verts = new List<Vector3>
            {
                new Vector3(-halfSize, 0f, -halfSize),
                new Vector3( halfSize, 0f, -halfSize),
                new Vector3( halfSize, 0f,  halfSize),
                new Vector3(-halfSize, 0f,  halfSize)
            };
            var uvs = new List<Vector2>
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f)
            };
            var colors = new List<Color32>
            {
                new Color32(255, 255, 255, 255),
                new Color32(255, 255, 255, 255),
                new Color32(255, 255, 255, 255),
                new Color32(255, 255, 255, 255)
            };
            var tris = new List<int> { 0, 2, 1, 0, 3, 2, 0, 1, 2, 0, 2, 3 };
            return SaveMeshAsset(assetPath, "M_ModelVFX_GroundDisk", verts, uvs, colors, tris);
        }

        private static Mesh BuildSpotlightConeMesh(string assetPath, float bottomRadius = 0.78f, float topRadius = 1.24f, float height = 2.0f)
        {
            const int segs = 36;
            var verts = new List<Vector3>((segs + 1) * 2);
            var uvs = new List<Vector2>((segs + 1) * 2);
            var colors = new List<Color32>((segs + 1) * 2);
            var tris = new List<int>(segs * 12);

            for (var i = 0; i <= segs; i++)
            {
                var u = i / (float)segs;
                var ang = u * Mathf.PI * 2f;
                var ca = Mathf.Cos(ang);
                var sa = Mathf.Sin(ang);

                verts.Add(new Vector3(ca * bottomRadius, 0f, sa * bottomRadius));
                verts.Add(new Vector3(ca * topRadius, height, sa * topRadius));
                uvs.Add(new Vector2(u * 2f, 0f));
                uvs.Add(new Vector2(u * 2f, 1f));
                colors.Add(new Color32(255, 255, 255, 255));
                colors.Add(new Color32(255, 255, 255, 255));

                if (i < segs)
                {
                    var v0 = i * 2;
                    var v1 = v0 + 1;
                    var v2 = v0 + 2;
                    var v3 = v0 + 3;
                    tris.Add(v0); tris.Add(v1); tris.Add(v2);
                    tris.Add(v2); tris.Add(v1); tris.Add(v3);
                    tris.Add(v0); tris.Add(v2); tris.Add(v1);
                    tris.Add(v2); tris.Add(v3); tris.Add(v1);
                }
            }

            return SaveMeshAsset(assetPath, "M_ModelVFX_SpotlightCone", verts, uvs, colors, tris);
        }

        private static Mesh BuildChainBandMesh(string assetPath, float radius = 0.78f, float bandHeight = 0.25f, float tilesU = 5f)
        {
            const int segs = 40;
            var verts = new List<Vector3>((segs + 1) * 2);
            var uvs = new List<Vector2>((segs + 1) * 2);
            var colors = new List<Color32>((segs + 1) * 2);
            var tris = new List<int>(segs * 12);
            var hh = bandHeight * 0.5f;

            for (var i = 0; i <= segs; i++)
            {
                var u = i / (float)segs;
                var ang = u * Mathf.PI * 2f;
                var ca = Mathf.Cos(ang);
                var sa = Mathf.Sin(ang);

                verts.Add(new Vector3(ca * radius, -hh, sa * radius));
                verts.Add(new Vector3(ca * radius,  hh, sa * radius));
                uvs.Add(new Vector2(u * tilesU, 0f));
                uvs.Add(new Vector2(u * tilesU, 1f));
                colors.Add(new Color32(255, 255, 255, 255));
                colors.Add(new Color32(255, 255, 255, 255));

                if (i < segs)
                {
                    var v0 = i * 2;
                    var v1 = v0 + 1;
                    var v2 = v0 + 2;
                    var v3 = v0 + 3;
                    tris.Add(v0); tris.Add(v1); tris.Add(v2);
                    tris.Add(v2); tris.Add(v1); tris.Add(v3);
                    tris.Add(v0); tris.Add(v2); tris.Add(v1);
                    tris.Add(v2); tris.Add(v3); tris.Add(v1);
                }
            }

            return SaveMeshAsset(assetPath, "M_ModelVFX_ChainBand", verts, uvs, colors, tris);
        }

        private static Mesh SaveMeshAsset(string assetPath, string meshName,
            List<Vector3> verts, List<Vector2> uvs, List<Color32> colors, List<int> tris)
        {
            var mesh = new Mesh { name = meshName };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing != null)
            {
                EditorUtility.CopySerialized(mesh, existing);
                UnityEngine.Object.DestroyImmediate(mesh);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(mesh, assetPath);
            return mesh;
        }

        // ====================================================================
        // Linear (sRGB OFF) Procedural Anime VFX Textures
        // ====================================================================

        private static Texture2D GenerateWhiteRibbonTexture(string assetPath)
        {
            // Crisp hand-drawn anime white energy trail brushstroke (Debuff Immunity Ref!)
            // Smooth pointed calligraphy head & tapering tail with subtle soft rim halo for daylight legibility
            const int w = 512, h = 128;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
            var pixels = new Color32[w * h];

            for (var py = 0; py < h; py++)
            {
                var v = (py + 0.5f) / h;
                var ny = v * 2f - 1f;
                for (var px = 0; px < w; px++)
                {
                    var u = (px + 0.5f) / w;
                    // Sleek teardrop anime arc: smooth pointed head (u=0..0.18), full sweeping body, razor tail (u=0.5..1.0)
                    var headTaper = Mathf.Pow(Smooth01(0.01f, 0.22f, u), 0.85f);
                    var tailTaper = Mathf.Pow(1f - Smooth01(0.32f, 0.98f, u), 0.78f);
                    var env = headTaper * tailTaper;
                    var wisp = (Mathf.Sin(u * Mathf.PI * 8f) * 0.045f + Mathf.Sin(u * Mathf.PI * 19f) * 0.025f) * env;
                    var halfW = Mathf.Lerp(0.015f, 0.44f, env) + wisp;

                    var dist = Mathf.Abs(ny);
                    var core = 1f - Smooth01(halfW * 0.62f, halfW * 1.02f, dist);
                    var halo = Mathf.Exp(-Mathf.Pow(dist / Mathf.Max(0.05f, halfW * 1.55f), 2f)) * 0.34f * env;
                    var guard = Smooth01(0.00f, 0.04f, u) * Smooth01(0.00f, 0.04f, 1f - u) *
                                Smooth01(0.00f, 0.08f, v) * Smooth01(0.00f, 0.08f, 1f - v);
                    var val = Mathf.Clamp01((core * 1.15f + halo) * guard);
                    var b = ToByte(val);
                    pixels[py * w + px] = new Color32(b, b, b, b);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            WritePngAndImport(assetPath, tex, isSrgb: false, TextureWrapMode.Clamp, 512);
            UnityEngine.Object.DestroyImmediate(tex);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Texture2D GenerateRadiantBurstTexture(string assetPath)
        {
            // Asymmetric white radiant sunburst for Debuff Immunity Enter!
            const int size = 512;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            var pixels = new Color32[size * size];

            for (var py = 0; py < size; py++)
            {
                var ny = (py + 0.5f) / size * 2f - 1f;
                for (var px = 0; px < size; px++)
                {
                    var nx = (px + 0.5f) / size * 2f - 1f;
                    var r = Mathf.Sqrt(nx * nx + ny * ny);
                    var ang = Mathf.Atan2(ny, nx);

                    // 12 asymmetric crisp radiant sunbeams + bright circular core
                    var rayA = Mathf.Pow(Mathf.Abs(Mathf.Cos(ang * 4f + 0.25f)), 9f);
                    var rayB = Mathf.Pow(Mathf.Abs(Mathf.Cos(ang * 6f - 0.55f)), 14f) * 0.78f;
                    var rayLen = 0.42f + 0.52f * Mathf.Max(rayA, rayB);
                    var rays = (1f - Smooth01(rayLen * 0.48f, rayLen, r)) * (0.45f + 0.55f * Mathf.Max(rayA, rayB));
                    var core = (1f - Smooth01(0.14f, 0.42f, r)) + Mathf.Exp(-r * r * 7.5f) * 0.85f;
                    var border = 1f - Smooth01(0.86f, 0.98f, r);

                    var val = Mathf.Clamp01((core + rays * 0.95f) * border);
                    var b = ToByte(val);
                    pixels[py * size + px] = new Color32(b, b, b, b);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            WritePngAndImport(assetPath, tex, isSrgb: false, TextureWrapMode.Clamp, 512);
            UnityEngine.Object.DestroyImmediate(tex);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Texture2D GenerateSpeedLineTexture(string assetPath)
        {
            // Razor-sharp horizontal tapered anime speed-line streak (Evade Ref!)
            const int w = 512, h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
            var pixels = new Color32[w * h];

            for (var py = 0; py < h; py++)
            {
                var ny = (py + 0.5f) / h * 2f - 1f;
                for (var px = 0; px < w; px++)
                {
                    var nx = (px + 0.5f) / w * 2f - 1f;
                    var ax = Mathf.Abs(nx);
                    var ay = Mathf.Abs(ny);

                    var halfH = Mathf.Lerp(0.46f, 0.01f, Mathf.Pow(ax, 1.15f));
                    var core = (1f - Smooth01(halfH * 0.35f, halfH * 1.1f, ay)) * (1f - Smooth01(0.76f, 0.98f, ax));
                    var soft = Mathf.Exp(-ay * ay * 9f) * (1f - Smooth01(0.50f, 0.98f, ax)) * 0.32f;
                    var val = Mathf.Clamp01(core + soft);
                    var b = ToByte(val);
                    pixels[py * w + px] = new Color32(b, b, b, b);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            WritePngAndImport(assetPath, tex, isSrgb: false, TextureWrapMode.Clamp, 512);
            UnityEngine.Object.DestroyImmediate(tex);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Texture2D GenerateResistGroundRingTexture(string assetPath)
        {
            // Concentric white-gold ground circulation rings matching Resistance UP Ref!
            // Keep interior translucent so fighter boots & ground shadow remain crisp and readable
            const int size = 512;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            var pixels = new Color32[size * size];

            for (var py = 0; py < size; py++)
            {
                var ny = (py + 0.5f) / size * 2f - 1f;
                for (var px = 0; px < size; px++)
                {
                    var nx = (px + 0.5f) / size * 2f - 1f;
                    var r = Mathf.Sqrt(nx * nx + ny * ny);
                    var ang = Mathf.Atan2(ny, nx);

                    // Crisp inner swirling circulation band (r ~ 0.62) with airy transparent center!
                    var swirl = Mathf.Sin(ang * 3f + r * 5f) * 0.020f + Mathf.Sin(ang * 5f - r * 7f) * 0.010f;
                    var innerDist = Mathf.Abs(r - (0.62f + swirl));
                    var innerRing = (1f - Smooth01(0.022f, 0.088f, innerDist)) * (0.68f + 0.32f * Mathf.Sin(ang * 2f));
                    var innerGlow = Mathf.Exp(-Mathf.Pow((r - 0.61f) / 0.11f, 2f)) * 0.28f;

                    // Razor-sharp outer pure-white orbital ring (r ~ 0.88) matching reference!
                    var outerDist = Mathf.Abs(r - (0.88f + swirl * 0.35f));
                    var outerRing = (1f - Smooth01(0.008f, 0.028f, outerDist)) * (0.76f + 0.24f * Mathf.Cos(ang * 3f));

                    // Subtle translucent golden floor sheen near feet (never solid white!)
                    var centerPool = (1f - Smooth01(0.15f, 0.52f, r)) * 0.10f;
                    var border = 1f - Smooth01(0.93f, 0.99f, r);

                    var val = Mathf.Clamp01((innerRing * 0.95f + innerGlow + outerRing * 1.05f + centerPool) * border);
                    var b = ToByte(val);
                    pixels[py * size + px] = new Color32(b, b, b, b);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            WritePngAndImport(assetPath, tex, isSrgb: false, TextureWrapMode.Clamp, 512);
            UnityEngine.Object.DestroyImmediate(tex);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Texture2D GenerateSpotlightRaysTexture(string assetPath)
        {
            // Airy separated vertical spotlight light-ray shafts (Resistance UP Ref!)
            // Transparent gaps between shafts ensure the fighter stays 100% readable inside the light curtain!
            const int w = 512, h = 256;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
            var pixels = new Color32[w * h];

            for (var py = 0; py < h; py++)
            {
                var v = (py + 0.5f) / h; // 0 = ground, 1 = top
                // Crisp luminous base fade-in at ground ring, tapering smoothly upward into wispy spotlight rays
                var vFade = Smooth01(0.00f, 0.10f, v) * Mathf.Pow(1f - Smooth01(0.12f, 0.98f, v), 1.65f);
                var baseGlow = Smooth01(0.00f, 0.06f, v) * (1f - Smooth01(0.08f, 0.32f, v)) * 0.38f;
                for (var px = 0; px < w; px++)
                {
                    var u = (px + 0.5f) / w;
                    var a = u * Mathf.PI * 2f;
                    // Distinct asymmetric vertical spotlight shafts with genuine transparent gaps between rays!
                    var b1 = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(a * 4f + 0.35f), 8f) * 0.85f;
                    var b2 = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(a * 7f - 1.15f), 11f) * 0.78f;
                    var b3 = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(a * 11f + 2.25f), 14f) * 0.68f;
                    var b4 = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(a * 15f - 0.50f), 18f) * 0.52f;
                    var rays = Mathf.Clamp01(b1 + b2 + b3 + b4);
                    var val = Mathf.Clamp01(rays * vFade + baseGlow * (0.35f + 0.65f * rays));
                    var b = ToByte(val);
                    pixels[py * w + px] = new Color32(b, b, b, b);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            WritePngAndImport(assetPath, tex, isSrgb: false, TextureWrapMode.Repeat, 512);
            UnityEngine.Object.DestroyImmediate(tex);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Texture2D GenerateLockFlareTexture(string assetPath)
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            var pixels = new Color32[size * size];

            for (var py = 0; py < size; py++)
            {
                var ny = (py + 0.5f) / size * 2f - 1f;
                for (var px = 0; px < size; px++)
                {
                    var nx = (px + 0.5f) / size * 2f - 1f;
                    var ax = Mathf.Abs(nx);
                    var ay = Mathf.Abs(ny);
                    var r = Mathf.Sqrt(nx * nx + ny * ny);
                    var star = 1f - Smooth01(0.75f, 0.98f, Mathf.Pow(ax * 1.18f, 0.36f) + Mathf.Pow(ay * 1.18f, 0.36f));
                    var core = 1f - Smooth01(0.12f, 0.40f, r);
                    var border = 1f - Smooth01(0.86f, 0.98f, r);
                    var val = Mathf.Clamp01((star + core) * border);
                    var b = ToByte(val);
                    pixels[py * size + px] = new Color32(b, b, b, b);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            WritePngAndImport(assetPath, tex, isSrgb: false, TextureWrapMode.Clamp, 256);
            UnityEngine.Object.DestroyImmediate(tex);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        // ====================================================================
        // 2x2 Supersampled Cel-Shaded sRGB Anime Textures (Chain Links + Padlock)
        // ====================================================================

        private static Texture2D GenerateChainLinksTexture(string assetPath)
        {
            // Repeating cel-shaded heavy iron chain links (U repeats cleanly every 2 links!)
            const int w = 512, h = 128;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            var pixels = new Color32[w * h];

            for (var py = 0; py < h; py++)
            {
                for (var px = 0; px < w; px++)
                {
                    float r = 0, g = 0, b = 0, a = 0;
                    for (var sy = 0; sy < 2; sy++)
                    for (var sx = 0; sx < 2; sx++)
                    {
                        var u = (px + (sx == 0 ? 0.25f : 0.75f)) / w;
                        var v = (py + (sy == 0 ? 0.25f : 0.75f)) / h;
                        var c = EvalChainTilePixel(u, v * 2f - 1f);
                        var ca = Mathf.Clamp01(c.a);
                        r += c.r * ca; g += c.g * ca; b += c.b * ca; a += ca;
                    }
                    var fa = a * 0.25f;
                    if (fa > 0.0005f)
                    {
                        var inv = 1f / a;
                        pixels[py * w + px] = new Color32(ToByte(r * inv), ToByte(g * inv), ToByte(b * inv), ToByte(fa));
                    }
                    else pixels[py * w + px] = new Color32(0, 0, 0, 0);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            WritePngAndImport(assetPath, tex, isSrgb: true, TextureWrapMode.Repeat, 512);
            UnityEngine.Object.DestroyImmediate(tex);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Color EvalChainTilePixel(float u, float ny)
        {
            // Tile 2 interlocking pairs across U in [0, 1] -> local cell x in [-1, 1]
            var cellU = Mathf.Repeat(u * 2f, 1f);
            var lx = cellU * 2f - 1f; // [-1, 1]

            // Front oval link centered at lx = 0 (horizontal stadium ring)
            var dOvalCenter = Mathf.Abs(SdRoundedBox(lx, ny, 0.72f, 0.56f, 0.42f)) - 0.16f;
            // Side edge-on connecting bar links centered at lx = -1 and +1
            var lxEdge = lx >= 0f ? lx - 1f : lx + 1f;
            var dEdgeLink = SdRoundedBox(lxEdge, ny, 0.56f, 0.20f, 0.14f);

            var col = Color.clear;
            // Draw front oval ring first, then interlocking edge bar on top at the outer joints
            col = AlphaOver(col, ShadeChainLink(dOvalCenter, lx, ny, isFront: true));
            col = AlphaOver(col, ShadeChainLink(dEdgeLink, lxEdge, ny, isFront: false));
            return col;
        }

        private static Color ShadeChainLink(float d, float lx, float ny, bool isFront)
        {
            const float inkW = 0.095f;
            if (d > inkW) return Color.clear;
            var ink = new Color(0.05f, 0.04f, 0.09f, 1f);
            if (d > 0f) return new Color(ink.r, ink.g, ink.b, 1f - Smooth01(0.03f, inkW, d));

            // Cel-shaded dark iron steel with bright silver-violet top specular & dark under-shadow!
            var lit = Mathf.Clamp01(0.55f + ny * 0.55f - Mathf.Abs(lx) * 0.15f);
            var darkIron = isFront ? new Color(0.20f, 0.20f, 0.28f) : new Color(0.15f, 0.15f, 0.22f);
            var steelMid = isFront ? new Color(0.52f, 0.54f, 0.66f) : new Color(0.42f, 0.44f, 0.56f);
            var spec = new Color(0.92f, 0.94f, 1.00f);

            var fill = lit > 0.72f ? Color.Lerp(steelMid, spec, (lit - 0.72f) / 0.28f) : Color.Lerp(darkIron, steelMid, lit / 0.72f);
            var innerInk = Smooth01(-0.045f, 0.005f, d);
            return Color.Lerp(fill, ink, innerInk * 0.70f);
        }

        private static Texture2D GeneratePadlockTexture(string assetPath)
        {
            // 512x512 2x2 supersampled cel-shaded heavy anime iron padlock with glowing arcane keyhole!
            const int size = 512;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            var pixels = new Color32[size * size];

            for (var py = 0; py < size; py++)
            {
                for (var px = 0; px < size; px++)
                {
                    float r = 0, g = 0, b = 0, a = 0;
                    for (var sy = 0; sy < 2; sy++)
                    for (var sx = 0; sx < 2; sx++)
                    {
                        var u = (px + (sx == 0 ? 0.25f : 0.75f)) / size;
                        var v = (py + (sy == 0 ? 0.25f : 0.75f)) / size;
                        var c = EvalPadlockPixel(u * 2f - 1f, v * 2f - 1f);
                        var ca = Mathf.Clamp01(c.a);
                        r += c.r * ca; g += c.g * ca; b += c.b * ca; a += ca;
                    }
                    var fa = a * 0.25f;
                    if (fa > 0.0005f)
                    {
                        var inv = 1f / a;
                        pixels[py * size + px] = new Color32(ToByte(r * inv), ToByte(g * inv), ToByte(b * inv), ToByte(fa));
                    }
                    else pixels[py * size + px] = new Color32(0, 0, 0, 0);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            WritePngAndImport(assetPath, tex, isSrgb: true, TextureWrapMode.Clamp, 512);
            UnityEngine.Object.DestroyImmediate(tex);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Color EvalPadlockPixel(float x, float y)
        {
            var ink = new Color(0.05f, 0.03f, 0.09f, 1f);
            var col = Color.clear;

            // 1. Thick steel U-shackle arch above the lock body (y in [0.05, 0.78])
            var shackleArch = Mathf.Abs(Mathf.Sqrt(x * x + (y - 0.34f) * (y - 0.34f)) - 0.34f) - 0.092f;
            if (y < 0.34f)
            {
                var legDist = Mathf.Abs(Mathf.Abs(x) - 0.34f) - 0.092f;
                shackleArch = Mathf.Max(legDist, -0.02f - y);
            }
            const float inkW = 0.034f;
            if (shackleArch < inkW)
            {
                Color sc;
                if (shackleArch > 0f)
                    sc = new Color(ink.r, ink.g, ink.b, 1f - Smooth01(0.016f, inkW, shackleArch));
                else
                {
                    var lit = Mathf.Clamp01(0.55f + y * 0.45f - x * 0.55f);
                    sc = Color.Lerp(new Color(0.28f, 0.30f, 0.38f), new Color(0.90f, 0.92f, 0.98f), lit);
                    sc = Color.Lerp(sc, ink, Smooth01(-0.018f, 0.002f, shackleArch) * 0.65f);
                }
                col = AlphaOver(col, sc);
            }

            // 2. Heavy beveled iron padlock body (y in [-0.74, 0.12])
            var dBody = SdRoundedBox(x, y + 0.31f, 0.56f, 0.44f, 0.10f);
            if (dBody < inkW)
            {
                Color bc;
                if (dBody > 0f)
                {
                    bc = new Color(ink.r, ink.g, ink.b, 1f - Smooth01(0.016f, inkW, dBody));
                }
                else
                {
                    var dInner = SdRoundedBox(x, y + 0.31f, 0.46f, 0.34f, 0.06f);
                    var grad = Mathf.Clamp01(0.52f + (y + 0.31f) * 0.65f - x * 0.38f);
                    if (dInner > 0f)
                    {
                        // Ornate steel-gold armored bezel
                        bc = Color.Lerp(new Color(0.24f, 0.22f, 0.32f), new Color(0.74f, 0.76f, 0.88f), grad);
                        if (Mathf.Abs(dInner) < 0.015f) bc = Color.Lerp(bc, ink, 0.55f);
                    }
                    else
                    {
                        // Deep dark iron inner face with vertical cel bevel
                        var side = x < 0f ? 1.12f : 0.86f;
                        bc = Color.Lerp(new Color(0.14f, 0.12f, 0.22f), new Color(0.32f, 0.28f, 0.44f), grad) * side;
                        bc.a = 1f;
                    }

                    // Glowing arcane violet-crimson keyhole in dead center of lock!
                    var ky = y + 0.26f;
                    var dKeyTop = Mathf.Sqrt(x * x + (ky - 0.06f) * (ky - 0.06f)) - 0.105f;
                    var slotHalfW = Mathf.Lerp(0.045f, 0.088f, Mathf.Clamp01((0.04f - ky) / 0.26f));
                    var dKeySlot = Mathf.Max(Mathf.Abs(x) - slotHalfW, Mathf.Max(-0.24f - ky, ky - 0.04f));
                    var dKey = Mathf.Min(dKeyTop, dKeySlot);
                    if (dKey < 0.028f)
                    {
                        if (dKey > 0f) bc = Color.Lerp(bc, ink, 0.85f);
                        else
                        {
                            var kGlow = Mathf.Clamp01(1f - Mathf.Sqrt(x * x + ky * ky) * 3.2f);
                            bc = Color.Lerp(new Color(0.72f, 0.24f, 1.00f), new Color(1.00f, 0.90f, 1.00f), kGlow);
                        }
                    }

                    // 4 corner metallic rivets
                    foreach (var rx in new[] { -0.42f, 0.42f })
                    foreach (var ry in new[] { -0.60f, -0.02f })
                    {
                        var dr = Mathf.Sqrt((x - rx) * (x - rx) + (y - ry) * (y - ry)) - 0.042f;
                        if (dr < 0.014f)
                            bc = dr > 0f ? Color.Lerp(bc, ink, 0.7f) : new Color(0.86f, 0.88f, 0.96f);
                    }

                    bc = Color.Lerp(bc, ink, Smooth01(-0.018f, 0.002f, dBody) * 0.60f);
                }
                col = AlphaOver(col, bc);
            }

            return col;
        }

        // ====================================================================
        // Math & Texture Import Utilities
        // ====================================================================

        private static float SdRoundedBox(float x, float y, float bx, float by, float r)
        {
            var qx = Mathf.Abs(x) - bx + r;
            var qy = Mathf.Abs(y) - by + r;
            return Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f)) +
                   Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        private static Color AlphaOver(Color dst, Color src)
        {
            var outA = src.a + dst.a * (1f - src.a);
            if (outA <= 0.0001f) return Color.clear;
            return new Color(
                (src.r * src.a + dst.r * dst.a * (1f - src.a)) / outA,
                (src.g * src.a + dst.g * dst.a * (1f - src.a)) / outA,
                (src.b * src.a + dst.b * dst.a * (1f - src.a)) / outA,
                outA);
        }

        private static void WritePngAndImport(string assetPath, Texture2D tex, bool isSrgb, TextureWrapMode wrapMode, int maxSize)
        {
            var fullPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", assetPath));
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            File.WriteAllBytes(fullPath, tex.EncodeToPNG());
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

            if (AssetImporter.GetAtPath(assetPath) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = isSrgb;
                importer.alphaIsTransparency = true;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.wrapMode = wrapMode;
                importer.mipmapEnabled = true;
                importer.maxTextureSize = maxSize;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
        }

        private static float Smooth01(float e0, float e1, float x)
        {
            var t = Mathf.Clamp01((x - e0) / Mathf.Max(0.00001f, e1 - e0));
            return t * t * (3f - 2f * t);
        }

        private static byte ToByte(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(v) * 255f), 0, 255);
    }
}
#endif
