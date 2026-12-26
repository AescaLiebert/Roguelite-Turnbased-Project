#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace FightingAllstar.EditorTools.VFX
{
    public static partial class BuildHeadStatusVfx
    {
        // ====================================================================
        // 4x Supersampled Anime SDF Status Icon Generators (512x512 RGBA, sRGB ON)
        // ====================================================================

        private delegate Color IconPixelFn(float x, float y); // x,y in [-1, 1]

        private static Texture2D GenerateIconTexture(string assetPath, int size, IconPixelFn eval)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            var pixels = new Color32[size * size];

            // 2x2 rotated-grid supersampling for razor-sharp anime outlines without aliasing.
            const float o1 = 0.25f, o2 = 0.75f;
            for (var py = 0; py < size; py++)
            {
                for (var px = 0; px < size; px++)
                {
                    var accR = 0f;
                    var accG = 0f;
                    var accB = 0f;
                    var accA = 0f;

                    for (var sy = 0; sy < 2; sy++)
                    {
                        for (var sx = 0; sx < 2; sx++)
                        {
                            var u = (px + (sx == 0 ? o1 : o2)) / size;
                            var v = (py + (sy == 0 ? o1 : o2)) / size;
                            var c = eval(u * 2f - 1f, v * 2f - 1f);
                            var a = Mathf.Clamp01(c.a);
                            accR += c.r * a;
                            accG += c.g * a;
                            accB += c.b * a;
                            accA += a;
                        }
                    }

                    var finalA = accA * 0.25f;
                    if (finalA > 0.0005f)
                    {
                        var inv = 1f / accA;
                        pixels[py * size + px] = new Color32(
                            ToByte(accR * inv),
                            ToByte(accG * inv),
                            ToByte(accB * inv),
                            ToByte(finalA));
                    }
                    else
                    {
                        pixels[py * size + px] = new Color32(0, 0, 0, 0);
                    }
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            WritePngAndImport(assetPath, tex, isSrgb: true, TextureWrapMode.Clamp, maxSize: 512);
            UnityEngine.Object.DestroyImmediate(tex);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        // 1. Attack-Related Icon: Crossed Twin Broadswords (Eren Yeager Ref Images 5 & 6)
        private static Color EvalAttackIcon(float x, float y)
        {
            var col = new Color(0, 0, 0, 0);
            // Back sword (tilted -40 deg), then Front sword (tilted +40 deg)
            col = AlphaOver(col, EvalSword(x, y, -40f * Mathf.Deg2Rad, isFront: false));
            col = AlphaOver(col, EvalSword(x, y, +40f * Mathf.Deg2Rad, isFront: true));
            return col;
        }

        private static Color EvalSword(float x, float y, float angleRad, bool isFront)
        {
            var ca = Mathf.Cos(angleRad);
            var sa = Mathf.Sin(angleRad);
            var lx = x * ca - y * sa;
            var ly = x * sa + y * ca;

            // Broad tapered medieval anime sword: clean spear tip (no outline corner horn!)
            var bladeHalfW = ly > 0.48f
                ? Mathf.Lerp(0.115f, 0.002f, Mathf.Clamp01((ly - 0.48f) / 0.30f))
                : Mathf.Lerp(0.088f, 0.115f, Mathf.Clamp01((ly + 0.28f) / 0.76f));
            var dTipPlanes = (ly - 0.78f) * 0.62f + Mathf.Abs(lx) * 0.785f;
            var dBlade = Mathf.Max(Mathf.Max(Mathf.Abs(lx) - bladeHalfW, dTipPlanes), Mathf.Max(-0.28f - ly, ly - 0.78f));

            // Ornate curved crossguard
            var guardArc = -0.30f + lx * lx * 0.65f;
            var dGuard = SdRoundedBox(lx, ly - guardArc, 0.24f, 0.048f, 0.022f);

            // Grip
            var dGrip = SdRoundedBox(lx, ly + 0.50f, 0.042f, 0.16f, 0.018f);

            // Pommel orb
            var dPommel = Mathf.Sqrt(lx * lx + (ly + 0.70f) * (ly + 0.70f)) - 0.072f;

            var dUnion = Mathf.Min(Mathf.Min(dBlade, dGuard), Mathf.Min(dGrip, dPommel));
            const float inkWidth = 0.032f;
            if (dUnion > inkWidth) return Color.clear;

            var inkColor = new Color(0.11f, 0.04f, 0.03f, 1f);
            if (dUnion > 0f)
                return new Color(inkColor.r, inkColor.g, inkColor.b, 1f - Smooth01(0.018f, inkWidth, dUnion));

            // Inside shape shading
            Color fill;
            if (dGuard <= 0.008f || dPommel <= 0.006f)
            {
                // Gold-bronze ornate crossguard & pommel
                var rimLit = Mathf.Clamp01(0.55f + ly * 0.45f - lx * 0.6f);
                fill = Color.Lerp(new Color(0.56f, 0.36f, 0.10f), new Color(1.00f, 0.87f, 0.36f), rimLit);
                if (Mathf.Abs(lx) < 0.04f && dGuard <= 0.008f)
                    fill = Color.Lerp(fill, new Color(1.0f, 0.46f, 0.14f), 0.75f); // crimson-orange jewel boss
            }
            else if (dGrip <= 0.005f)
            {
                // Leather-wrapped dark grip with subtle gold wrap stripes
                var wrap = Mathf.Sin(ly * 58f) * 0.5f + 0.5f;
                fill = Color.Lerp(new Color(0.24f, 0.15f, 0.12f), new Color(0.46f, 0.30f, 0.20f), wrap);
            }
            else
            {
                // Metallic golden-steel anime blade split cleanly along the central spine (cel-shaded bevel!)
                var leftSide = lx < 0f;
                var ridge = Mathf.Clamp01(1f - Mathf.Abs(lx) / Mathf.Max(0.01f, bladeHalfW));
                var tipGlow = Smooth01(0.15f, 0.78f, ly);
                var darkEdge = leftSide ? new Color(0.76f, 0.68f, 0.44f) : new Color(0.50f, 0.42f, 0.26f);
                var brightFace = leftSide ? new Color(1.00f, 0.96f, 0.74f) : new Color(0.86f, 0.74f, 0.42f);
                fill = Color.Lerp(darkEdge, brightFace, 0.45f + 0.55f * tipGlow);
                // Crisp white-gold center fuller glint
                if (ridge > 0.82f && ly > -0.20f && ly < 0.62f)
                    fill = Color.Lerp(fill, new Color(1f, 0.98f, 0.88f), 0.65f);
                if (!isFront) fill *= 0.88f;
                fill.a = 1f;
            }

            // Inner ink rim antialiasing
            var edgeInk = Smooth01(-0.016f, 0.002f, dUnion);
            return Color.Lerp(fill, inkColor, edgeInk * 0.65f);
        }

        // 2. Defense-Related Icon: Ornate Golden Heater Shield (Yellow-tone)
        private static Color EvalDefenseIcon(float x, float y)
        {
            return EvalOrnateShield(
                x, y,
                trimLight: new Color(1.00f, 0.94f, 0.50f),
                trimDark: new Color(0.72f, 0.44f, 0.05f),
                plateLight: new Color(1.00f, 0.84f, 0.22f),
                plateDark: new Color(0.82f, 0.50f, 0.06f),
                bossTop: new Color(1.00f, 0.98f, 0.78f),
                bossSide: new Color(0.94f, 0.68f, 0.14f),
                bossBottom: new Color(0.58f, 0.30f, 0.03f),
                inkColor: new Color(0.14f, 0.07f, 0.02f),
                notchedCrown: false);
        }

        // 3. Damage Dealt / Reduce Damage Taken Icon: Dark-Purple Faceted Crest Shield (Ref Image 8)
        private static Color EvalDamageModifyIcon(float x, float y)
        {
            return EvalOrnateShield(
                x, y,
                trimLight: new Color(0.64f, 0.44f, 0.80f),
                trimDark: new Color(0.24f, 0.12f, 0.34f),
                plateLight: new Color(0.42f, 0.23f, 0.56f),
                plateDark: new Color(0.18f, 0.09f, 0.28f),
                bossTop: new Color(0.76f, 0.60f, 0.88f),
                bossSide: new Color(0.44f, 0.25f, 0.60f),
                bossBottom: new Color(0.13f, 0.05f, 0.21f),
                inkColor: new Color(0.06f, 0.02f, 0.10f),
                notchedCrown: true);
        }

        private static Color EvalOrnateShield(
            float x, float y,
            Color trimLight, Color trimDark,
            Color plateLight, Color plateDark,
            Color bossTop, Color bossSide, Color bossBottom,
            Color inkColor, bool notchedCrown)
        {
            var dOuter = SdHeaterShield(x, y, 0.66f, 0.74f, notchedCrown);
            const float inkWidth = 0.036f;
            if (dOuter > inkWidth) return Color.clear;
            if (dOuter > 0f)
                return new Color(inkColor.r, inkColor.g, inkColor.b, 1f - Smooth01(0.018f, inkWidth, dOuter));

            var dInner = SdHeaterShield(x, y, 0.53f, 0.60f, notchedCrown);
            var grad = Mathf.Clamp01(0.55f + y * 0.48f - x * 0.35f);

            Color fill;
            if (dInner > 0f)
            {
                // Beveled metallic outer rim
                fill = Color.Lerp(trimDark, trimLight, grad);
                if (Mathf.Abs(dInner) < 0.016f)
                    fill = Color.Lerp(fill, inkColor, 0.45f);
            }
            else
            {
                // Inner shield plate with subtle vertical split cel shading
                var halfSplit = x < 0f ? 1.08f : 0.88f;
                fill = Color.Lerp(plateDark, plateLight, grad) * halfSplit;
                fill.a = 1f;

                // Faceted 4-point central diamond boss (exact match to Ref Images 7 & 8!)
                var bx = x;
                var by = y - 0.04f;
                var dBoss = Mathf.Abs(bx) / 0.25f + Mathf.Abs(by) / 0.32f - 1.0f;
                if (dBoss < 0.08f)
                {
                    if (dBoss > 0f)
                    {
                        fill = Color.Lerp(fill, inkColor, 0.60f);
                    }
                    else
                    {
                        // 4 crisp beveled diamond quadrants
                        if (by >= 0f && bx <= 0f) fill = bossTop;
                        else if (by >= 0f && bx > 0f) fill = Color.Lerp(bossTop, bossSide, 0.52f);
                        else if (by < 0f && bx <= 0f) fill = bossSide;
                        else fill = bossBottom;
                    }
                }
            }

            var edgeInk = Smooth01(-0.018f, 0.002f, dOuter);
            return Color.Lerp(fill, inkColor, edgeInk * 0.55f);
        }

        // 4. HP-Related Icon: Crowned / Winged Emerald-Lime Vitality Heart (Ref Image 9)
        private static Color EvalHealthIcon(float x, float y)
        {
            // Sculpted plump heart centered slightly below origin + graceful curving wing-crown plumes (Ref Image 9!)
            var hy = (y + 0.08f) * 1.08f;
            var dHeart = SdHeart(x * 1.10f, hy);

            // Graceful curving twin crown plumes rising from top-center to soft pointed tips (Ref Image 9)
            var ax = Mathf.Abs(x);
            var ht = Mathf.Clamp01((y - 0.34f) / 0.40f);
            var dHorn = SdCapsule(ax, y, 0.23f, 0.38f, 0.16f, 0.74f) - Mathf.Lerp(0.095f, 0.012f, Mathf.Pow(ht, 0.9f));

            // Swept upper-side feathered wing tips on shoulders
            var wt = Mathf.Clamp01((ax - 0.42f) / 0.20f);
            var dWing = SdCapsule(ax, y, 0.42f, 0.38f, 0.62f, 0.47f) - Mathf.Lerp(0.085f, 0.012f, wt);
            var dOuterRim = Mathf.Min(dHeart - 0.105f, Mathf.Min(dHorn, dWing));

            const float inkWidth = 0.032f;
            if (dOuterRim > inkWidth) return Color.clear;

            var inkColor = new Color(0.06f, 0.16f, 0.05f, 1f);
            if (dOuterRim > 0f)
                return new Color(inkColor.r, inkColor.g, inkColor.b, 1f - Smooth01(0.016f, inkWidth, dOuterRim));

            Color fill;
            if (dHeart > 0f)
            {
                // Luminous pale-gold / cream winged outer frame (Ref Image 9!)
                var rimGrad = Mathf.Clamp01(0.45f + y * 0.55f);
                fill = Color.Lerp(new Color(0.76f, 0.90f, 0.46f), new Color(1.00f, 1.00f, 0.80f), rimGrad);
            }
            else
            {
                // Vibrant lime-to-emerald glowing vitality heart interior with bright upper-left specular orb
                var vert = Mathf.Clamp01((y + 0.65f) / 1.15f);
                fill = Color.Lerp(new Color(0.16f, 0.78f, 0.14f), new Color(0.84f, 1.00f, 0.22f), 1f - Mathf.Abs(vert - 0.42f) * 1.35f);
                // Glossy upper highlight reflection + bright inner glow
                var specDist = Mathf.Sqrt((x + 0.22f) * (x + 0.22f) + (y - 0.12f) * (y - 0.12f));
                var spec = 1f - Smooth01(0.04f, 0.22f, specDist);
                fill = Color.Lerp(fill, new Color(1f, 1f, 0.92f), spec * 0.85f);
                // Subtle dark emerald inner rim bevel
                var innerEdge = Smooth01(-0.06f, 0.0f, dHeart);
                fill = Color.Lerp(fill, new Color(0.09f, 0.44f, 0.12f), innerEdge * 0.55f);
            }

            var edgeInk = Smooth01(-0.016f, 0.002f, dOuterRim);
            return Color.Lerp(fill, inkColor, edgeInk * 0.55f);
        }

        // 5. Increase Basic Stat Icon: Shield + Crossed Swords Behind + Heart/Plus Sparkles (Ref Image 7)
        private static Color EvalBasicStatIcon(float x, float y)
        {
            var col = new Color(0, 0, 0, 0);

            // Behind: two bright silver-steel crossed sword blades protruding diagonally downward & upward
            col = AlphaOver(col, EvalBasicStatBackBlade(x, y, -42f * Mathf.Deg2Rad));
            col = AlphaOver(col, EvalBasicStatBackBlade(x, y, +42f * Mathf.Deg2Rad));

            // Center hero: Silver & Gold trimmed heater shield with central faceted diamond boss (Ref Image 7!)
            var shield = EvalOrnateShield(
                x * 1.24f, (y - 0.10f) * 1.24f,
                trimLight: new Color(1.00f, 0.90f, 0.44f),
                trimDark: new Color(0.68f, 0.46f, 0.12f),
                plateLight: new Color(0.94f, 0.97f, 1.00f),
                plateDark: new Color(0.56f, 0.64f, 0.76f),
                bossTop: new Color(1.00f, 1.00f, 1.00f),
                bossSide: new Color(0.76f, 0.84f, 0.94f),
                bossBottom: new Color(0.42f, 0.34f, 0.24f),
                inkColor: new Color(0.06f, 0.08f, 0.16f),
                notchedCrown: false);
            col = AlphaOver(col, shield);

            // Upper-left bright glowing vitality Heart / Plus accent (Ref Image 7 + user prompt!)
            var hx = (x + 0.52f) * 4.4f;
            var hy = (y - 0.38f) * 4.4f;
            var dSmallHeart = SdHeart(hx, hy);
            if (dSmallHeart < 0.16f)
            {
                var heartCol = dSmallHeart > 0f
                    ? new Color(0.08f, 0.22f, 0.36f, 1f - Smooth01(0.04f, 0.16f, dSmallHeart))
                    : Color.Lerp(new Color(0.45f, 1.00f, 0.58f), new Color(1.00f, 1.00f, 0.82f), Mathf.Clamp01(0.55f + hy * 0.4f));
                col = AlphaOver(col, heartCol);
            }

            // Crisp golden 4-point sparkles accenting top-right & lower-right (Ref Image 7!)
            col = AlphaOver(col, EvalSparkleStar(x - 0.46f, y - 0.44f, 0.14f, new Color(1.0f, 0.96f, 0.42f)));
            col = AlphaOver(col, EvalSparkleStar(x - 0.56f, y + 0.06f, 0.10f, new Color(1.0f, 0.92f, 0.35f)));
            return col;
        }

        private static Color EvalBasicStatBackBlade(float x, float y, float angleRad)
        {
            var ca = Mathf.Cos(angleRad);
            var sa = Mathf.Sin(angleRad);
            var lx = x * ca - (y - 0.05f) * sa;
            var ly = x * sa + (y - 0.05f) * ca;

            // Long tapering silver sword extending below the shield
            var bladeHalfW = ly < -0.58f
                ? Mathf.Lerp(0.085f, 0.004f, Mathf.Clamp01((-0.58f - ly) / 0.30f))
                : 0.085f;
            var d = Mathf.Max(Mathf.Abs(lx) - bladeHalfW, Mathf.Max(-0.88f - ly, ly - 0.36f));
            const float inkW = 0.028f;
            if (d > inkW) return Color.clear;
            var ink = new Color(0.06f, 0.08f, 0.16f, 1f);
            if (d > 0f) return new Color(ink.r, ink.g, ink.b, 1f - Smooth01(0.014f, inkW, d));
            var face = lx < 0f ? new Color(0.95f, 0.98f, 1.00f) : new Color(0.64f, 0.72f, 0.84f);
            return Color.Lerp(face, ink, Smooth01(-0.014f, 0.002f, d) * 0.55f);
        }

        private static Color EvalSparkleStar(float x, float y, float radius, Color starCol)
        {
            var ax = Mathf.Abs(x) / radius;
            var ay = Mathf.Abs(y) / radius;
            var d = Mathf.Pow(ax, 0.55f) + Mathf.Pow(ay, 0.55f) - 1f;
            if (d > 0.15f) return Color.clear;
            var alpha = 1f - Smooth01(-0.08f, 0.15f, d);
            var core = Color.Lerp(starCol, Color.white, Mathf.Clamp01(1f - Mathf.Sqrt(ax * ax + ay * ay)));
            return new Color(core.r, core.g, core.b, alpha);
        }

        // ====================================================================
        // Linear (sRGB OFF) VFX Graph Burst Flare Textures (512x512 RGBA)
        // ====================================================================

        private static Texture2D GenerateRingSwirlTexture(string assetPath, int size)
        {
            // Hand-drawn anime fiery/energy swirling circle ring (Ref Images 1, 2 & 5!)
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
                    var ang01 = ang / (Mathf.PI * 2f) + 0.5f;

                    // Multi-arc organic brush swirl with jagged anime energy wisps
                    var swirl = Mathf.Sin(ang * 3f + r * 6.5f) * 0.032f +
                                Mathf.Sin(ang * 7f - r * 9.0f) * 0.016f +
                                (TileFbm(ang01 * 6f, r * 4f, 6, 3, 31) - 0.5f) * 0.07f;

                    var ringDist = Mathf.Abs(r - (0.72f + swirl));
                    var thickness = 0.055f + 0.035f * Mathf.Sin(ang * 2f + 0.8f);
                    var sharpRing = 1f - Smooth01(thickness * 0.35f, thickness * 1.45f, ringDist);

                    // Secondary outer wispy energy trail
                    var outerDist = Mathf.Abs(r - (0.81f - swirl * 0.8f));
                    var outerWisp = (1f - Smooth01(0.01f, 0.065f, outerDist)) * (0.45f + 0.55f * Mathf.Sin(ang * 2f - 1.1f));

                    // Soft radial glow halo around the ring
                    var softHalo = Mathf.Exp(-Mathf.Pow((r - 0.72f) / 0.16f, 2f)) * 0.38f;
                    var border = 1f - Smooth01(0.88f, 0.98f, r);

                    var val = Mathf.Clamp01((sharpRing * 1.05f + outerWisp * 0.55f + softHalo) * border);
                    var b = ToByte(val);
                    pixels[py * size + px] = new Color32(b, b, b, b);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            WritePngAndImport(assetPath, tex, isSrgb: false, TextureWrapMode.Clamp, maxSize: 512);
            UnityEngine.Object.DestroyImmediate(tex);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Texture2D GenerateGlowOrbTexture(string assetPath, int size)
        {
            // Blazing white-hot core orb with smooth optical aura halo (Ref Images 1, 2, 5, 7, 8!)
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            var pixels = new Color32[size * size];

            for (var py = 0; py < size; py++)
            {
                var ny = (py + 0.5f) / size * 2f - 1f;
                for (var px = 0; px < size; px++)
                {
                    var nx = (px + 0.5f) / size * 2f - 1f;
                    var r = Mathf.Sqrt(nx * nx + ny * ny);
                    var hotCore = 1f - Smooth01(0.18f, 0.42f, r);
                    var midBloom = Mathf.Exp(-r * r * 5.2f) * 0.85f;
                    var outerAura = Mathf.Pow(Mathf.Clamp01(1f - r), 2.1f) * 0.55f;
                    var border = 1f - Smooth01(0.88f, 0.98f, r);
                    var val = Mathf.Clamp01((hotCore + midBloom + outerAura) * border);
                    var b = ToByte(val);
                    pixels[py * size + px] = new Color32(b, b, b, b);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            WritePngAndImport(assetPath, tex, isSrgb: false, TextureWrapMode.Clamp, maxSize: 256);
            UnityEngine.Object.DestroyImmediate(tex);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Texture2D GenerateAnamorphicFlashTexture(string assetPath, int size)
        {
            // Wide razor-sharp horizontal anamorphic lens flare + central blazing sun core (Ref Image 3!)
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

                    // Sharp tapered horizontal needle bar
                    var needleHalfH = Mathf.Lerp(0.11f, 0.004f, Mathf.Pow(Mathf.Clamp01(ax), 0.72f));
                    var bar = (1f - Smooth01(needleHalfH * 0.25f, needleHalfH * 1.4f, ay)) * (1f - Smooth01(0.75f, 0.98f, ax));
                    var barGlow = Mathf.Exp(-ay * ay * 32f) * (1f - Smooth01(0.55f, 0.98f, ax)) * 0.55f;
                    var core = (1f - Smooth01(0.14f, 0.34f, r)) + Mathf.Exp(-r * r * 9.5f) * 0.75f;
                    var border = BorderGuard((px + 0.5f) / size, (py + 0.5f) / size, 0.03f);

                    var val = Mathf.Clamp01((bar * 1.1f + barGlow + core) * border);
                    var b = ToByte(val);
                    pixels[py * size + px] = new Color32(b, b, b, b);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            WritePngAndImport(assetPath, tex, isSrgb: false, TextureWrapMode.Clamp, maxSize: 512);
            UnityEngine.Object.DestroyImmediate(tex);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Texture2D GenerateRayFlare4PtTexture(string assetPath, int size)
        {
            // Iconic anime 4-point diagonal X-star Ray Flare with concave curved spikes & blazing core (Ref Image 4!)
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            var pixels = new Color32[size * size];

            const float rot = 42f * Mathf.Deg2Rad;
            var ca = Mathf.Cos(rot);
            var sa = Mathf.Sin(rot);

            for (var py = 0; py < size; py++)
            {
                var ny = (py + 0.5f) / size * 2f - 1f;
                for (var px = 0; px < size; px++)
                {
                    var nx = (px + 0.5f) / size * 2f - 1f;
                    // Rotate into diagonal X axes
                    var rx = Mathf.Abs(nx * ca - ny * sa);
                    var ry = Mathf.Abs(nx * sa + ny * ca);
                    var r = Mathf.Sqrt(nx * nx + ny * ny);

                    // Concave 4-point anime star field (razor-sharp elongated diagonal tips fully inside quad!)
                    var starMetric = Mathf.Pow(rx * 1.24f, 0.37f) + Mathf.Pow(ry * 1.24f, 0.37f);
                    var starSharp = 1f - Smooth01(0.84f, 1.00f, starMetric);
                    var starGlow = Mathf.Exp(-Mathf.Max(0f, starMetric - 0.78f) * 6.5f) * 0.38f;

                    // Horizontal blazing core oval across center (Ref Image 4 white-hot center!)
                    var coreOval = Mathf.Sqrt((nx * 2.15f) * (nx * 2.15f) + (ny * 4.8f) * (ny * 4.8f));
                    var coreFlash = 1f - Smooth01(0.40f, 1.02f, coreOval);

                    var radialGuard = 1f - Smooth01(0.86f, 0.99f, r);
                    var border = BorderGuard((px + 0.5f) / size, (py + 0.5f) / size, 0.04f);
                    var val = Mathf.Clamp01((starSharp * 1.0f + starGlow + coreFlash * 0.95f) * border * radialGuard);
                    var b = ToByte(val);
                    pixels[py * size + px] = new Color32(b, b, b, b);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            WritePngAndImport(assetPath, tex, isSrgb: false, TextureWrapMode.Clamp, maxSize: 512);
            UnityEngine.Object.DestroyImmediate(tex);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Texture2D GenerateSlashGlintTexture(string assetPath, int size)
        {
            // Center metallic glint flare + crisp diagonal hair-thin anime speed lines (Ref Image 6!)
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

                    // Bright tilted central specular gleam
                    var gx = nx * 0.96f - ny * 0.28f;
                    var gy = nx * 0.28f + ny * 0.96f;
                    var gleamOval = Mathf.Sqrt((gx * 1.65f) * (gx * 1.65f) + (gy * 4.8f) * (gy * 4.8f));
                    var gleam = 1f - Smooth01(0.35f, 1.0f, gleamOval);

                    // Thin diagonal X accent rays (Ref Image 6 subtle crimson/gold streaks)
                    var dDiag1 = Mathf.Abs(nx - ny) * 0.707f;
                    var dDiag2 = Mathf.Abs(nx + ny) * 0.707f;
                    var r = Mathf.Sqrt(nx * nx + ny * ny);
                    var rays = (1f - Smooth01(0.008f, 0.032f, Mathf.Min(dDiag1, dDiag2))) *
                               (1f - Smooth01(0.65f, 0.96f, r)) * 0.58f;

                    var border = BorderGuard((px + 0.5f) / size, (py + 0.5f) / size, 0.03f);
                    var val = Mathf.Clamp01((gleam + rays) * border);
                    var b = ToByte(val);
                    pixels[py * size + px] = new Color32(b, b, b, b);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            WritePngAndImport(assetPath, tex, isSrgb: false, TextureWrapMode.Clamp, maxSize: 256);
            UnityEngine.Object.DestroyImmediate(tex);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        // ====================================================================
        // Analytical SDF & Math Utilities
        // ====================================================================

        private static float SdHeaterShield(float x, float y, float halfW, float halfH, bool notchedCrown)
        {
            var ax = Mathf.Abs(x);
            var ny = y / halfH; // [-1, 1]
            // Sculpted curved shoulders narrowing down smoothly to a crisp heraldic point at ny = -1 (no bottom nub!)
            float widthAtY;
            if (ny >= 0.15f)
            {
                var u = (ny - 0.15f) / 0.85f;
                widthAtY = halfW * (1f - 0.08f * u * u);
            }
            else
            {
                var u = (0.15f - ny) / 1.15f;
                widthAtY = u < 1f
                    ? halfW * Mathf.Pow(1f - u * u, 0.72f)
                    : -halfW * (u - 1f) * 1.85f;
            }

            // Crown top contour (subtle center peak or ornate double-notch)
            var topEdge = notchedCrown
                ? halfH * (0.86f + 0.14f * Mathf.Cos(Mathf.Min(1f, ax / halfW) * Mathf.PI * 1.8f))
                : halfH * (0.90f + 0.10f * Mathf.Cos(Mathf.Min(1f, ax / halfW) * Mathf.PI));

            var dSide = ax - widthAtY;
            var dTop = y - topEdge;
            var dBottom = -halfH - y;
            return Mathf.Max(dSide, Mathf.Max(dTop, dBottom));
        }

        private static float SdHeart(float x, float y)
        {
            // Classic plump symmetrical heart SDF centered around (0, 0)
            var ax = Mathf.Abs(x);
            var py = y + 0.42f;
            if (py + ax > 1.0f)
                return Mathf.Sqrt((ax - 0.25f) * (ax - 0.25f) + (py - 0.75f) * (py - 0.75f)) - 0.353553f;
            var d1 = (ax) * (ax) + (py - 1.0f) * (py - 1.0f);
            var m = 0.5f * Mathf.Max(ax + py, 0f);
            var d2 = (ax - m) * (ax - m) + (py - m) * (py - m);
            return Mathf.Sqrt(Mathf.Min(d1, d2)) * Mathf.Sign(ax - py);
        }

        private static float SdRoundedBox(float x, float y, float bx, float by, float r)
        {
            var qx = Mathf.Abs(x) - bx + r;
            var qy = Mathf.Abs(y) - by + r;
            return Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f)) +
                   Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        private static float SdCapsule(float px, float py, float ax, float ay, float bx, float by)
        {
            var pax = px - ax;
            var pay = py - ay;
            var bax = bx - ax;
            var bay = by - ay;
            var h = Mathf.Clamp01((pax * bax + pay * bay) / Mathf.Max(0.0001f, bax * bax + bay * bay));
            var dx = pax - bax * h;
            var dy = pay - bay * h;
            return Mathf.Sqrt(dx * dx + dy * dy);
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

        private static float BorderGuard(float u, float v, float pad) =>
            Smooth01(0f, pad, u) * Smooth01(0f, pad, 1f - u) * Smooth01(0f, pad, v) * Smooth01(0f, pad, 1f - v);

        private static byte ToByte(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(v) * 255f), 0, 255);

        private static float TileFbm(float x, float y, int basePeriod, int octaves, int seed)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            var period = Mathf.Max(1, basePeriod);
            for (var o = 0; o < octaves; o++)
            {
                var ix = Mathf.FloorToInt(x);
                var iy = Mathf.FloorToInt(y);
                var fx = x - ix; fx = fx * fx * (3f - 2f * fx);
                var fy = y - iy; fy = fy * fy * (3f - 2f * fy);
                var x0 = ((ix % period) + period) % period;
                var y0 = ((iy % period) + period) % period;
                var x1 = (x0 + 1) % period;
                var y1 = (y0 + 1) % period;
                var a = Hash2D(x0, y0, seed + o * 19);
                var b = Hash2D(x1, y0, seed + o * 19);
                var c = Hash2D(x0, y1, seed + o * 19);
                var d = Hash2D(x1, y1, seed + o * 19);
                sum += Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy) * amp;
                norm += amp;
                x *= 2f; y *= 2f; period *= 2; amp *= 0.5f;
            }
            return sum / Mathf.Max(0.0001f, norm);
        }

        private static float Hash2D(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0x00FFFFFFu) / 16777215f;
            }
        }
    }
}
#endif
