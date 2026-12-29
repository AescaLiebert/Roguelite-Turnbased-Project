#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.VFX;

namespace FightingAllstar.EditorTools.VFX
{
    public static partial class BuildModelStatusVfx
    {
        public const string VfxIgnitePath = ArtRoot + "/VFX_ModelStatus_Ignite.vfx";

        public const string TexAnimeFlameFlipbookPath = TexturesDir + "/T_ModelVFX_AnimeFlameFlipbook.png";
        public const string TexAnimeFlameCorePath = TexturesDir + "/T_ModelVFX_AnimeFlameCore.png";
        public const string TexFlameGroundRingPath = TexturesDir + "/T_ModelVFX_FlameGroundRing.png";
        public const string TexFlameEmberPath = TexturesDir + "/T_ModelVFX_FlameEmber.png";

        // ====================================================================
        // Unified GPU-Instanced Anime Flame VFX Graph (Shared by Ignite & Evil Flame!)
        //   - Normal Burning / Ignite: Blazing Gold Core -> Tangerine Mid -> Vermilion Rim + Char Soot Ink
        //   - Evil Flame (Orochi Chris): Identical VFX Graph with Purple Palette overrides
        // ====================================================================

        private static VisualEffectAsset BuildIgniteGraph(
            string assetPath,
            Mesh meshGroundDisk,
            Texture2D texFlameFlipbook,
            Texture2D texFlameCore,
            Texture2D texGroundRing,
            Texture2D texFlameEmber)
        {
            return BuildGraph(assetPath, "OnEnter", h =>
            {
                // Standard Fighting Allstar VFX Graph Blackboard Contract
                var pCoreColor = h.AddParam("CoreColor", typeof(Color), new Color(2.65f, 2.25f, 0.85f, 1f), -440, 0);
                var pMidColor  = h.AddParam("MidColor",  typeof(Color), new Color(1.80f, 0.56f, 0.06f, 1f), -440, 80);
                var pRimColor  = h.AddParam("RimColor",  typeof(Color), new Color(1.08f, 0.12f, 0.02f, 1f), -440, 160);
                var pInkColor  = h.AddParam("InkColor",  typeof(Color), new Color(0.09f, 0.02f, 0.01f, 1f), -440, 240);
                var pScale     = h.AddParam("Scale",     typeof(float), 1.0f, -440, 340);
                var pRadius    = h.AddParam("Radius",    typeof(float), 0.65f, -440, 420);
                var pHeight    = h.AddParam("Height",    typeof(float), 2.0f, -440, 500);
                var pIntensity = h.AddParam("Intensity", typeof(float), 1.0f, -440, 580);
                var pSeed      = h.AddParam("Seed",      typeof(uint), 1u, -440, 660);
                _ = pRadius; _ = pHeight; _ = pIntensity; _ = pSeed;

                var onEnter = h.AddEvent("OnEnter", 0, -260);
                var onLoop  = h.AddEvent("OnLoop", 260, -260);
                var onExit  = h.AddEvent("OnExit", 520, -260);

                // System 1 [ENTER + LOOP]: Swirling Ground Flame Ripple Ring — Outer Saturated Rim
                h.AddMeshSystem(
                    new[] { onEnter, onLoop }, onExit, col: 0, capacity: 3, isBurst: false, countOrRate: 0.90f, delay: 0f, lifetime: 1.55f,
                    mesh: meshGroundDisk, texture: texGroundRing, blendMode: "AlphaPremultiplied", sortingPriority: -10,
                    pos: new Vector3(0f, 0.03f, 0f),
                    angleMin: new Vector3(0f, 0f, 0f), angleMax: new Vector3(0f, 360f, 0f),
                    angVelY: 48f,
                    color: Vector3.one, scaleParam: pScale, baseScale: 1.24f,
                    sizeOverLife: Curve(Key(0f, 0.86f), Key(0.18f, 1.04f), Key(0.80f, 1.00f), Key(1f, 0.92f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.16f, 0.86f), Key(0.76f, 0.78f), Key(1f, 0f)),
                    scaleXOverLife: null, scaleYOverLife: null, scaleZOverLife: null, zTest: "LEqual",
                    colorParam: pRimColor);

                // System 2 [ENTER + LOOP]: Swirling Ground Flame Ripple Ring — Inner Counter-Rotating Hot Glow
                h.AddMeshSystem(
                    new[] { onEnter, onLoop }, onExit, col: 1, capacity: 3, isBurst: false, countOrRate: 0.95f, delay: 0.15f, lifetime: 1.40f,
                    mesh: meshGroundDisk, texture: texGroundRing, blendMode: "AlphaPremultiplied", sortingPriority: -8,
                    pos: new Vector3(0f, 0.045f, 0f),
                    angleMin: new Vector3(0f, 60f, 0f), angleMax: new Vector3(0f, 420f, 0f),
                    angVelY: -64f,
                    color: Vector3.one, scaleParam: pScale, baseScale: 0.98f,
                    sizeOverLife: Curve(Key(0f, 0.88f), Key(0.22f, 1.06f), Key(0.78f, 1.00f), Key(1f, 0.90f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.18f, 0.72f), Key(0.74f, 0.64f), Key(1f, 0f)),
                    scaleXOverLife: null, scaleYOverLife: null, scaleZOverLife: null, zTest: "LEqual",
                    colorParam: pMidColor);

                // System 3 [ENTER + LOOP]: Dark Ink Contrast Flame Tongues (Anchors daylight readability on TeyvatGrassland!)
                h.AddQuadSystem(
                    new[] { onEnter, onLoop }, onExit, col: 2, capacity: 10, isBurst: false, countOrRate: 7.5f, delay: 0f, lifetime: 0.64f,
                    texture: texFlameFlipbook, blendMode: "Alpha", sortingPriority: 0,
                    posMin: Vector3.zero, posMax: Vector3.zero,
                    velMin: new Vector3(-0.10f, 0.45f, -0.10f), velMax: new Vector3(0.10f, 0.95f, 0.10f),
                    color: Vector3.one, scaleParam: pScale, sizeMin: 0.56f, sizeMax: 0.82f,
                    orientMode: "FixedAxis",
                    sizeOverLife: Curve(Key(0f, 0.52f), Key(0.18f, 1.14f), Key(0.72f, 0.96f), Key(1f, 0.35f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.12f, 0.66f), Key(0.72f, 0.52f), Key(1f, 0f)),
                    angleZOverLife: null,
                    scaleXOverLife: Curve(Key(0f, 0.78f), Key(0.28f, 0.74f), Key(1f, 0.24f)),
                    scaleYOverLife: Curve(Key(0f, 0.85f), Key(0.45f, 1.55f), Key(1f, 1.05f)),
                    colorParam: pInkColor,
                    torusRing: new TorusSpawnConfig { CenterY = 0.26f, MajorRadius = 0.72f, MinorRadius = 0.14f },
                    flipbookSize: new Vector2(4f, 2f), flipbookRate: 13f);

                // System 4 [ENTER + LOOP]: Hero Animated Cel-Shaded Anime Flame Tongues (Ring encircling character!)
                h.AddQuadSystem(
                    new[] { onEnter, onLoop }, onExit, col: 3, capacity: 16, isBurst: false, countOrRate: 13.5f, delay: 0f, lifetime: 0.60f,
                    texture: texFlameFlipbook, blendMode: "AlphaPremultiplied", sortingPriority: 10,
                    posMin: Vector3.zero, posMax: Vector3.zero,
                    velMin: new Vector3(-0.12f, 0.58f, -0.12f), velMax: new Vector3(0.12f, 1.18f, 0.12f),
                    color: Vector3.one, scaleParam: pScale, sizeMin: 0.48f, sizeMax: 0.78f,
                    orientMode: "FixedAxis",
                    sizeOverLife: Curve(Key(0f, 0.42f), Key(0.14f, 1.18f), Key(0.68f, 0.98f), Key(1f, 0.30f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.10f, 0.96f), Key(0.72f, 0.88f), Key(1f, 0f)),
                    angleZOverLife: null,
                    scaleXOverLife: Curve(Key(0f, 0.72f), Key(0.25f, 0.68f), Key(1f, 0.20f)),
                    scaleYOverLife: Curve(Key(0f, 0.78f), Key(0.42f, 1.62f), Key(1f, 1.08f)),
                    colorParam: pMidColor,
                    torusRing: new TorusSpawnConfig { CenterY = 0.28f, MajorRadius = 0.66f, MinorRadius = 0.17f },
                    flipbookSize: new Vector2(4f, 2f), flipbookRate: 15f);

                // System 5 [ENTER + LOOP]: Blazing Spiky Core Flame Hearts (White-hot starburst roots!)
                h.AddQuadSystem(
                    new[] { onEnter, onLoop }, onExit, col: 4, capacity: 14, isBurst: false, countOrRate: 12.0f, delay: 0f, lifetime: 0.42f,
                    texture: texFlameCore, blendMode: "Additive", sortingPriority: 18,
                    posMin: Vector3.zero, posMax: Vector3.zero,
                    velMin: new Vector3(-0.08f, 0.35f, -0.08f), velMax: new Vector3(0.08f, 0.78f, 0.08f),
                    color: Vector3.one, scaleParam: pScale, sizeMin: 0.34f, sizeMax: 0.56f,
                    orientMode: "FixedAxis",
                    sizeOverLife: Curve(Key(0f, 0.35f), Key(0.18f, 1.15f), Key(0.62f, 0.92f), Key(1f, 0.20f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.12f, 0.92f), Key(0.65f, 0.76f), Key(1f, 0f)),
                    angleZOverLife: null,
                    scaleXOverLife: Curve(Key(0f, 0.90f), Key(0.40f, 0.78f), Key(1f, 0.35f)),
                    scaleYOverLife: Curve(Key(0f, 0.85f), Key(0.45f, 1.32f), Key(1f, 0.95f)),
                    colorParam: pCoreColor,
                    torusRing: new TorusSpawnConfig { CenterY = 0.20f, MajorRadius = 0.64f, MinorRadius = 0.14f });

                // System 6 [ENTER + LOOP]: Crisp Rising Anime Embers & Micro-Sparks
                h.AddQuadSystem(
                    new[] { onEnter, onLoop }, onExit, col: 5, capacity: 16, isBurst: false, countOrRate: 12.5f, delay: 0f, lifetime: 0.76f,
                    texture: texFlameEmber, blendMode: "Additive", sortingPriority: 24,
                    posMin: Vector3.zero, posMax: Vector3.zero,
                    velMin: new Vector3(-0.35f, 1.15f, -0.35f), velMax: new Vector3(0.35f, 2.25f, 0.35f),
                    color: Vector3.one, scaleParam: pScale, sizeMin: 0.08f, sizeMax: 0.18f,
                    orientMode: "AlongVelocity",
                    sizeOverLife: Curve(Key(0f, 0.45f), Key(0.18f, 1.05f), Key(0.75f, 0.72f), Key(1f, 0.0f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.12f, 0.95f), Key(0.70f, 0.80f), Key(1f, 0f)),
                    angleZOverLife: null,
                    scaleXOverLife: Curve(Key(0f, 0.48f), Key(1f, 0.32f)),
                    scaleYOverLife: Curve(Key(0f, 1.65f), Key(1f, 1.15f)),
                    colorParam: pCoreColor,
                    torusRing: new TorusSpawnConfig { CenterY = 0.34f, MajorRadius = 0.64f, MinorRadius = 0.24f });

                // System 7 [ENTER ONLY]: Sakuga Ignition Snap-Ring Flash (0.00-0.26s)
                h.AddMeshSystem(
                    new[] { onEnter }, onExit, col: 6, capacity: 2, isBurst: true, countOrRate: 1f, delay: 0f, lifetime: 0.26f,
                    mesh: meshGroundDisk, texture: texGroundRing, blendMode: "Additive", sortingPriority: 28,
                    pos: new Vector3(0f, 0.06f, 0f),
                    angleMin: Vector3.zero, angleMax: Vector3.zero,
                    angVelY: 220f,
                    color: Vector3.one, scaleParam: pScale, baseScale: 1.0f,
                    sizeOverLife: Curve(Key(0f, 0.42f), Key(0.24f, 1.38f), Key(0.60f, 1.50f), Key(1f, 1.20f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.14f, 0.95f), Key(0.55f, 0.65f), Key(1f, 0f)),
                    scaleXOverLife: null, scaleYOverLife: null, scaleZOverLife: null, zTest: "LEqual",
                    colorParam: pCoreColor);
            });
        }

        // ====================================================================
        // Procedural Linear (sRGB OFF) Anime Flame Textures
        // ====================================================================

        /// <summary>
        /// 512x512 (4x2 = 8-frame) seamless looping sakuga anime flame tongue flipbook.
        /// Crisp stepped cel edges, undulating S-curve spine, asymmetric licking side wisps,
        /// carved negative-space notch, spiky base flare, and detached rising droplet tip.
        /// </summary>
        private static Texture2D GenerateAnimeFlameFlipbookTexture(string assetPath)
        {
            const int width = 512;
            const int height = 512;
            const int cols = 4;
            const int rows = 2;
            const int cellW = width / cols;   // 128
            const int cellH = height / rows;  // 256

            var tex = new Texture2D(width, height, TextureFormat.RGBA32, true, true);
            var px = new Color32[width * height];

            for (var row = 0; row < rows; row++)
            {
                // VFX Graph flipbook row 0 is TOP row in UV space (y from height-cellH .. height)
                var flipRow = (rows - 1) - row;
                for (var col = 0; col < cols; col++)
                {
                    var frameIdx = row * cols + col;
                    var phi = frameIdx / (float)(cols * rows) * Mathf.PI * 2f;

                    for (var ly = 0; ly < cellH; ly++)
                    {
                        var v = (ly + 0.5f) / cellH; // 0 = bottom, 1 = top
                        var py = flipRow * cellH + ly;

                        // Strict 5px cell safety margin to prevent flipbook tile bleed
                        var borderV = Smooth01(0.025f, 0.06f, v) * Smooth01(0.025f, 0.06f, 1f - v);

                        for (var lx = 0; lx < cellW; lx++)
                        {
                            var u = (lx + 0.5f) / cellW;
                            var pxIdx = py * width + (col * cellW + lx);
                            var borderU = Smooth01(0.04f, 0.10f, u) * Smooth01(0.04f, 0.10f, 1f - u);
                            var margin = borderU * borderV;

                            if (margin <= 0.001f)
                            {
                                px[pxIdx] = new Color32(0, 0, 0, 0);
                                continue;
                            }

                            var sample = EvaluateSakugaFlameCell(u, v, phi);
                            var a = Mathf.Clamp01(sample.a * margin);
                            var luma = Mathf.Clamp01(sample.r);
                            px[pxIdx] = new Color32(ToByte(luma), ToByte(luma), ToByte(luma), ToByte(a));
                        }
                    }
                }
            }

            tex.SetPixels32(px);
            tex.Apply(true, false);
            WritePngAndImport(assetPath, tex, isSrgb: false, wrapMode: TextureWrapMode.Clamp, maxSize: 512);
            UnityEngine.Object.DestroyImmediate(tex);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Color EvaluateSakugaFlameCell(float u, float v, float phi)
        {
            // 1. Main sinuous anime flame spine (S-wave traveling upward with phi)
            var wave1 = Mathf.Sin(v * 5.2f - phi);
            var wave2 = Mathf.Sin(v * 10.4f - 2f * phi + 0.8f);
            var spineX = 0.50f + (0.14f * wave1 + 0.045f * wave2) * Mathf.Pow(v, 0.85f);

            // Base pear bulge + graceful sharp whip taper toward the tip
            var baseBulge = Smooth01(0.04f, 0.19f, v);
            var tipTaper = Mathf.Pow(Mathf.Clamp01(1f - (v - 0.14f) / 0.78f), 0.78f);
            var halfWidth = (0.28f * baseBulge * tipTaper) * (1f + 0.10f * Mathf.Sin(v * 8.0f - phi * 2f));
            var mainField = halfWidth - Mathf.Abs(u - spineX);
            if (v < 0.05f || v > 0.91f) mainField -= 0.25f;

            // 2. Left curling side flame lick (asymmetric branch)
            var leftPhase = Mathf.Repeat((v - 0.18f) * 1.15f - phi / (Mathf.PI * 2f) * 0.35f, 1f);
            var leftCenterX = 0.34f - 0.12f * Mathf.Sin(v * 4.5f - phi + 0.4f) + 0.08f * Mathf.Max(0f, v - 0.32f);
            var leftEnv = Smooth01(0.14f, 0.26f, v) * Smooth01(0.68f, 0.36f, v);
            var leftW = 0.125f * leftEnv * (0.85f + 0.20f * Mathf.Sin(phi + 1.1f));
            var leftField = leftW - Mathf.Abs(u - leftCenterX);
            _ = leftPhase;

            // 3. Right curling side flame lick (staggered height & phase)
            var rightCenterX = 0.67f + 0.11f * Mathf.Sin(v * 4.8f - phi + 2.6f) - 0.09f * Mathf.Max(0f, v - 0.38f);
            var rightEnv = Smooth01(0.18f, 0.30f, v) * Smooth01(0.74f, 0.42f, v);
            var rightW = 0.115f * rightEnv * (0.85f + 0.20f * Mathf.Cos(phi - 0.6f));
            var rightField = rightW - Mathf.Abs(u - rightCenterX);

            // 4. Spiky diagonal basal flare tufts (Ref Image 2!)
            var tuftL = 0.075f * Smooth01(0.06f, 0.14f, v) * Smooth01(0.28f, 0.14f, v)
                - Mathf.Abs(u - (0.31f - (v - 0.10f) * 0.55f));
            var tuftR = 0.075f * Smooth01(0.07f, 0.15f, v) * Smooth01(0.29f, 0.15f, v)
                - Mathf.Abs(u - (0.69f + (v - 0.10f) * 0.55f));

            // Combine main flame + side licks + basal tufts
            var field = Mathf.Max(mainField, Mathf.Max(Mathf.Max(leftField, rightField), Mathf.Max(tuftL, tuftR)));

            // 5. Negative-space anime C-notch carve-out rising through mid-upper flame!
            var notchCycle = Mathf.Repeat(phi / (Mathf.PI * 2f) + 0.25f, 1f);
            var notchY = Mathf.Lerp(0.36f, 0.78f, notchCycle);
            var notchX = spineX + 0.08f * Mathf.Sin(phi + 0.6f);
            var ndx = (u - notchX) / 0.075f;
            var ndy = (v - notchY) / 0.125f;
            var notchDist = Mathf.Sqrt(ndx * ndx + ndy * ndy);
            var notchCut = (1f - notchDist) * 0.11f * Smooth01(0.05f, 0.25f, notchCycle) * Smooth01(0.95f, 0.70f, notchCycle);
            field -= Mathf.Max(0f, notchCut);

            // 6. Detached rising cel droplet flicking off top tip
            var dropCycle = Mathf.Repeat(phi / (Mathf.PI * 2f), 1f);
            var dropY = Mathf.Lerp(0.74f, 0.93f, dropCycle);
            var dropX = 0.50f + 0.15f * Mathf.Sin(dropY * 5.2f - phi);
            var ddx = (u - dropX) / (0.055f * (1f - dropCycle * 0.45f));
            var ddy = (v - dropY) / (0.075f * (1f - dropCycle * 0.35f));
            var dropField = (1f - Mathf.Sqrt(ddx * ddx + ddy * ddy)) * 0.08f * Smooth01(0.0f, 0.15f, dropCycle) * Smooth01(1.0f, 0.80f, dropCycle);
            field = Mathf.Max(field, dropField);

            // Crisp stepped anime alpha cut (tight 0.022 width = razor hand-drawn cel edge!)
            var alpha = Smooth01(0.002f, 0.026f, field);
            if (alpha <= 0.001f) return Color.clear;

            // 3-band stepped internal heat luminance (Rim -> Mid -> Bright Inner Spine)
            var heatBias = Smooth01(0.86f, 0.14f, v); // hottest at base & lower spine
            var innerField = field + heatBias * 0.075f;
            var bandMid = Smooth01(0.055f, 0.085f, innerField);
            var bandCore = Smooth01(0.145f, 0.175f, innerField);
            var luma = Mathf.Lerp(0.54f, 0.84f, bandMid);
            luma = Mathf.Lerp(luma, 1.00f, bandCore);

            return new Color(luma, luma, luma, alpha);
        }

        /// <summary>
        /// 256x256 Linear (sRGB OFF) spiky blazing core flame heart matching the bright starburst flame roots in Ref Image 2!
        /// </summary>
        private static Texture2D GenerateAnimeFlameCoreTexture(string assetPath)
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, true);
            var px = new Color32[size * size];

            // 6 asymmetric razor-sharp starburst rays radiating from flame root
            var rayAngles = new[] { -0.45f, 0.32f, 1.05f, 1.57f, 2.15f, 2.82f };
            var rayLengths = new[] { 0.36f, 0.42f, 0.32f, 0.52f, 0.34f, 0.38f };
            var rayWidths = new[] { 0.11f, 0.09f, 0.08f, 0.13f, 0.085f, 0.10f };

            for (var y = 0; y < size; y++)
            {
                var v = (y + 0.5f) / size;
                for (var x = 0; x < size; x++)
                {
                    var u = (x + 0.5f) / size;
                    var dx = u - 0.50f;
                    var dy = v - 0.30f; // anchor near base of flame!
                    var r = Mathf.Sqrt(dx * dx + dy * dy);
                    var ang = Mathf.Atan2(dy, dx);

                    // 1. Hot teardrop heart rising upward from base
                    var tx = dx / (0.15f * Mathf.Lerp(1.1f, 0.25f, Smooth01(0.24f, 0.78f, v)));
                    var ty = (v - 0.40f) / 0.28f;
                    var heart = Mathf.Exp(-(tx * tx + ty * ty) * 2.2f);

                    // 2. Asymmetric spiky starburst rays
                    var rays = 0f;
                    for (var i = 0; i < rayAngles.Length; i++)
                    {
                        var da = Mathf.DeltaAngle(ang * Mathf.Rad2Deg, rayAngles[i] * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                        var angular = Mathf.Exp(-(da * da) / (rayWidths[i] * rayWidths[i] * 0.35f));
                        var radial = Smooth01(rayLengths[i], 0.03f, r);
                        rays = Mathf.Max(rays, angular * radial * radial);
                    }

                    // 3. Soft optical glow halo around flame base (works even with low Bloom!)
                    var halo = Mathf.Exp(-(r * r) / (0.24f * 0.24f)) * 0.52f;

                    var border = Smooth01(0.03f, 0.10f, u) * Smooth01(0.03f, 0.10f, 1f - u) *
                                 Smooth01(0.03f, 0.10f, v) * Smooth01(0.03f, 0.10f, 1f - v);
                    var val = Mathf.Clamp01((heart * 1.10f + rays * 0.95f + halo) * border);
                    var b = ToByte(val);
                    px[y * size + x] = new Color32(b, b, b, b);
                }
            }

            tex.SetPixels32(px);
            tex.Apply(true, false);
            WritePngAndImport(assetPath, tex, isSrgb: false, wrapMode: TextureWrapMode.Clamp, maxSize: 256);
            UnityEngine.Object.DestroyImmediate(tex);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        /// <summary>
        /// 512x512 Linear (sRGB OFF) swirling liquid-fire ground ripple ring (Ref Image 2 + Ref Image 1).
        /// Concentric broken spiral flame-wave arcs with stepped cel edges and tapered whip tails.
        /// </summary>
        private static Texture2D GenerateFlameGroundRingTexture(string assetPath)
        {
            const int size = 512;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, true);
            var px = new Color32[size * size];

            for (var y = 0; y < size; y++)
            {
                var ny = (y + 0.5f) / size * 2f - 1f;
                for (var x = 0; x < size; x++)
                {
                    var nx = (x + 0.5f) / size * 2f - 1f;
                    var r = Mathf.Sqrt(nx * nx + ny * ny);
                    var ang = Mathf.Atan2(ny, nx); // -PI..PI

                    // Radial flame-lick wave perturbation
                    var swirl = ang + r * 3.4f;
                    var ripple = 0.032f * Mathf.Sin(swirl * 5f) + 0.018f * Mathf.Cos(ang * 9f - r * 7f);

                    // 3 broken concentric calligraphic swirl arcs
                    var arc1Gap = Smooth01(-0.25f, 0.45f, Mathf.Sin(ang * 2f + 0.5f));
                    var arc1 = Smooth01(0.068f, 0.018f, Mathf.Abs(r - (0.50f + ripple))) * arc1Gap;

                    var arc2Gap = Smooth01(-0.30f, 0.35f, Mathf.Sin(ang * 3f - 1.1f));
                    var arc2 = Smooth01(0.072f, 0.020f, Mathf.Abs(r - (0.68f - ripple * 1.1f))) * arc2Gap;

                    var arc3Gap = Smooth01(-0.15f, 0.50f, Mathf.Cos(ang * 4f + 0.8f));
                    var arc3 = Smooth01(0.056f, 0.016f, Mathf.Abs(r - (0.83f + ripple * 0.9f))) * arc3Gap;

                    // Crisp stepped anime flame ripples
                    var arcs = Mathf.Max(arc1, Mathf.Max(arc2, arc3));
                    var stepped = Smooth01(0.28f, 0.44f, arcs);

                    // Subtle dark-framed outer energy glow band connecting the ring
                    var bandGlow = Mathf.Exp(-Mathf.Pow((r - 0.66f) / 0.16f, 2f)) * 0.24f;
                    var outerFade = Smooth01(0.97f, 0.86f, r) * Smooth01(0.24f, 0.38f, r);

                    var alpha = Mathf.Clamp01(Mathf.Max(stepped * 0.94f, bandGlow) * outerFade);
                    var luma = Mathf.Clamp01(Mathf.Lerp(0.55f, 1.00f, stepped) * outerFade);

                    px[y * size + x] = new Color32(ToByte(luma), ToByte(luma), ToByte(luma), ToByte(alpha));
                }
            }

            tex.SetPixels32(px);
            tex.Apply(true, false);
            WritePngAndImport(assetPath, tex, isSrgb: false, wrapMode: TextureWrapMode.Clamp, maxSize: 512);
            UnityEngine.Object.DestroyImmediate(tex);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        /// <summary>
        /// 128x256 Linear (sRGB OFF) sharp anime diamond-teardrop rising ember spark.
        /// </summary>
        private static Texture2D GenerateFlameEmberTexture(string assetPath)
        {
            const int w = 128, h = 256;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true, true);
            var px = new Color32[w * h];

            for (var y = 0; y < h; y++)
            {
                var v = (y + 0.5f) / h;
                for (var x = 0; x < w; x++)
                {
                    var u = (x + 0.5f) / w;
                    var dx = Mathf.Abs(u - 0.5f) * 2f;
                    // Teardrop head at v=0.68, sharp tapered tail downward to v=0.06, crisp tip at v=0.92
                    var dy = v >= 0.68f ? (v - 0.68f) / 0.26f : (0.68f - v) / 0.62f;
                    var diamond = dx / Mathf.Max(0.08f, 1f - dy * 0.85f) + dy * 0.55f;
                    var shape = Smooth01(0.88f, 0.35f, diamond);
                    var core = Smooth01(0.55f, 0.12f, diamond);
                    var val = Mathf.Clamp01(shape * 0.72f + core * 0.40f);
                    var b = ToByte(val);
                    px[y * w + x] = new Color32(b, b, b, ToByte(shape));
                }
            }

            tex.SetPixels32(px);
            tex.Apply(true, false);
            WritePngAndImport(assetPath, tex, isSrgb: false, wrapMode: TextureWrapMode.Clamp, maxSize: 256);
            UnityEngine.Object.DestroyImmediate(tex);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }
    }
}
#endif
