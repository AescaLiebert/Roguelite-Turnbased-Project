#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.VFX;

namespace FightingAllstar.EditorTools.VFX
{
    public static partial class BuildModelStatusVfx
    {
        public const string VfxReviveWingsPath = ArtRoot + "/VFX_ModelStatus_ReviveWings.vfx";

        public const string TexReviveWingsPath = TexturesDir + "/T_ModelVFX_ReviveWings.png";
        public const string TexRevivePillarPath = TexturesDir + "/T_ModelVFX_RevivePillar.png";

        // ====================================================================
        // Orochi / Aura Revive — One-Shot Golden-Yellow Feathered Anime Wings
        //   - Strictly ONE-SHOT (OnEnter burst ONLY; ZERO OnLoop emitters!)
        //   - Daylight-safe dark-sepia ink contrast wings behind blazing HDR yellow wings
        //   - Central blazing vertical resurrection energy streak + ground golden halo + rising feather sparks
        //   - Full Fighting Allstar VFX Graph Blackboard Contract + GPU Instancing
        // ====================================================================

        private static VisualEffectAsset BuildReviveWingsGraph(
            string assetPath,
            Mesh meshGroundDisk,
            Texture2D texReviveWings,
            Texture2D texRevivePillar,
            Texture2D texGroundRing,
            Texture2D texFlameEmber)
        {
            return BuildGraph(assetPath, "OnEnter", h =>
            {
                // Standard Fighting Allstar VFX Graph Blackboard Contract
                var pCoreColor = h.AddParam("CoreColor", typeof(Color), new Color(2.95f, 2.55f, 1.15f, 1f), -440, 0);
                var pMidColor  = h.AddParam("MidColor",  typeof(Color), new Color(2.15f, 1.58f, 0.10f, 1f), -440, 80);
                var pRimColor  = h.AddParam("RimColor",  typeof(Color), new Color(1.38f, 0.68f, 0.03f, 1f), -440, 160);
                var pInkColor  = h.AddParam("InkColor",  typeof(Color), new Color(0.14f, 0.06f, 0.01f, 1f), -440, 240);
                var pScale     = h.AddParam("Scale",     typeof(float), 1.0f, -440, 340);
                var pRadius    = h.AddParam("Radius",    typeof(float), 0.70f, -440, 420);
                var pHeight    = h.AddParam("Height",    typeof(float), 2.0f, -440, 500);
                var pIntensity = h.AddParam("Intensity", typeof(float), 1.0f, -440, 580);
                var pSeed      = h.AddParam("Seed",      typeof(uint), 1u, -440, 660);
                _ = pRadius; _ = pHeight; _ = pIntensity; _ = pSeed;

                var onEnter = h.AddEvent("OnEnter", 0, -260);
                var onExit  = h.AddEvent("OnExit", 360, -260);

                // System 1 [ONE-SHOT]: Ground Golden Halo Ring Snap-Burst (0.00-0.48s)
                h.AddMeshSystem(
                    new[] { onEnter }, onExit, col: 0, capacity: 2, isBurst: true, countOrRate: 1f, delay: 0f, lifetime: 0.48f,
                    mesh: meshGroundDisk, texture: texGroundRing, blendMode: "Additive", sortingPriority: -8,
                    pos: new Vector3(0f, 0.04f, 0f),
                    angleMin: Vector3.zero, angleMax: Vector3.zero,
                    angVelY: 165f,
                    color: Vector3.one, scaleParam: pScale, baseScale: 1.35f,
                    sizeOverLife: Curve(Key(0f, 0.35f), Key(0.18f, 1.32f), Key(0.65f, 1.48f), Key(1f, 1.15f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.10f, 0.92f), Key(0.55f, 0.65f), Key(1f, 0f)),
                    scaleXOverLife: null, scaleYOverLife: null, scaleZOverLife: null, zTest: "LEqual",
                    colorParam: pRimColor);

                // System 2 [ONE-SHOT]: Dark Sepia Ink Contrast Wings (anchors bright daylight visibility!)
                h.AddQuadSystem(
                    new[] { onEnter }, onExit, col: 1, capacity: 2, isBurst: true, countOrRate: 1f, delay: 0f, lifetime: 1.08f,
                    texture: texReviveWings, blendMode: "Alpha", sortingPriority: 0,
                    posMin: new Vector3(0f, 1.28f, 0.06f), posMax: new Vector3(0f, 1.28f, 0.06f),
                    velMin: new Vector3(0f, 0.08f, 0f), velMax: new Vector3(0f, 0.08f, 0f),
                    color: Vector3.one, scaleParam: pScale, sizeMin: 2.86f, sizeMax: 2.86f,
                    orientMode: "FixedAxis",
                    sizeOverLife: Curve(Key(0f, 0.28f), Key(0.12f, 1.06f), Key(0.58f, 1.10f), Key(1f, 0.92f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.08f, 0.78f), Key(0.60f, 0.68f), Key(1f, 0f)),
                    angleZOverLife: null,
                    scaleXOverLife: Curve(Key(0f, 0.52f), Key(0.14f, 1.06f), Key(1f, 1.12f)),
                    scaleYOverLife: Curve(Key(0f, 0.64f), Key(0.16f, 1.02f), Key(1f, 0.96f)),
                    colorParam: pInkColor);

                // System 3 [ONE-SHOT]: Hero Golden-Yellow Feathered Anime Wings (Premultiplied Alpha, EaseOutExpo unfold!)
                h.AddQuadSystem(
                    new[] { onEnter }, onExit, col: 2, capacity: 2, isBurst: true, countOrRate: 1f, delay: 0f, lifetime: 1.10f,
                    texture: texReviveWings, blendMode: "AlphaPremultiplied", sortingPriority: 10,
                    posMin: new Vector3(0f, 1.28f, 0f), posMax: new Vector3(0f, 1.28f, 0f),
                    velMin: new Vector3(0f, 0.10f, 0f), velMax: new Vector3(0f, 0.10f, 0f),
                    color: Vector3.one, scaleParam: pScale, sizeMin: 2.68f, sizeMax: 2.68f,
                    orientMode: "FixedAxis",
                    sizeOverLife: Curve(Key(0f, 0.25f), Key(0.11f, 1.04f), Key(0.56f, 1.08f), Key(1f, 0.90f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.07f, 1.00f), Key(0.58f, 0.94f), Key(1f, 0f)),
                    angleZOverLife: null,
                    scaleXOverLife: Curve(Key(0f, 0.48f), Key(0.13f, 1.04f), Key(1f, 1.10f)),
                    scaleYOverLife: Curve(Key(0f, 0.62f), Key(0.15f, 1.00f), Key(1f, 0.95f)),
                    colorParam: pMidColor);

                // System 4 [ONE-SHOT]: Blazing White-Gold Inner Wing Core Flare (Additive)
                h.AddQuadSystem(
                    new[] { onEnter }, onExit, col: 3, capacity: 2, isBurst: true, countOrRate: 1f, delay: 0f, lifetime: 0.78f,
                    texture: texReviveWings, blendMode: "Additive", sortingPriority: 16,
                    posMin: new Vector3(0f, 1.26f, -0.02f), posMax: new Vector3(0f, 1.26f, -0.02f),
                    velMin: new Vector3(0f, 0.10f, 0f), velMax: new Vector3(0f, 0.10f, 0f),
                    color: Vector3.one, scaleParam: pScale, sizeMin: 2.20f, sizeMax: 2.20f,
                    orientMode: "FixedAxis",
                    sizeOverLife: Curve(Key(0f, 0.30f), Key(0.12f, 1.06f), Key(0.60f, 0.98f), Key(1f, 0.76f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.08f, 0.92f), Key(0.45f, 0.72f), Key(1f, 0f)),
                    angleZOverLife: null,
                    scaleXOverLife: Curve(Key(0f, 0.55f), Key(0.14f, 1.02f), Key(1f, 0.94f)),
                    scaleYOverLife: Curve(Key(0f, 0.68f), Key(0.18f, 1.00f), Key(1f, 0.90f)),
                    colorParam: pCoreColor);

                // System 5 [ONE-SHOT]: Blazing Central Vertical Resurrection Energy Streak/Pillar
                h.AddQuadSystem(
                    new[] { onEnter }, onExit, col: 4, capacity: 2, isBurst: true, countOrRate: 1f, delay: 0f, lifetime: 0.82f,
                    texture: texRevivePillar, blendMode: "Additive", sortingPriority: 20,
                    posMin: new Vector3(0f, 1.25f, -0.05f), posMax: new Vector3(0f, 1.25f, -0.05f),
                    velMin: new Vector3(0f, 0.25f, 0f), velMax: new Vector3(0f, 0.25f, 0f),
                    color: Vector3.one, scaleParam: pScale, sizeMin: 2.45f, sizeMax: 2.45f,
                    orientMode: "FixedAxis",
                    sizeOverLife: Curve(Key(0f, 0.45f), Key(0.10f, 1.12f), Key(0.50f, 1.02f), Key(1f, 0.70f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.07f, 1.00f), Key(0.42f, 0.82f), Key(1f, 0f)),
                    angleZOverLife: null,
                    scaleXOverLife: Curve(Key(0f, 0.52f), Key(0.12f, 0.44f), Key(1f, 0.14f)),
                    scaleYOverLife: Curve(Key(0f, 0.60f), Key(0.16f, 1.18f), Key(1f, 1.05f)),
                    colorParam: pCoreColor);

                // System 6 [ONE-SHOT]: Rising Golden Feather-Sparks & Motes (18 particles, dissolves cleanly)
                h.AddQuadSystem(
                    new[] { onEnter }, onExit, col: 5, capacity: 22, isBurst: true, countOrRate: 18f, delay: 0.04f, lifetime: 0.96f,
                    texture: texFlameEmber, blendMode: "Additive", sortingPriority: 24,
                    posMin: new Vector3(-0.95f, 0.45f, -0.35f), posMax: new Vector3(0.95f, 1.65f, 0.35f),
                    velMin: new Vector3(-0.35f, 1.10f, -0.25f), velMax: new Vector3(0.35f, 2.35f, 0.25f),
                    color: Vector3.one, scaleParam: pScale, sizeMin: 0.09f, sizeMax: 0.22f,
                    orientMode: "AlongVelocity",
                    sizeOverLife: Curve(Key(0f, 0.40f), Key(0.16f, 1.08f), Key(0.75f, 0.72f), Key(1f, 0.0f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.10f, 0.98f), Key(0.68f, 0.78f), Key(1f, 0f)),
                    angleZOverLife: null,
                    scaleXOverLife: Curve(Key(0f, 0.46f), Key(1f, 0.28f)),
                    scaleYOverLife: Curve(Key(0f, 1.75f), Key(1f, 1.15f)),
                    colorParam: pCoreColor);
            });
        }

        /// <summary>512x512 Linear (sRGB OFF) crisp cel-shaded twin feathered golden anime wings.</summary>
        private static Texture2D GenerateReviveWingsTexture(string assetPath)
        {
            const int size = 512;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, true);
            var px = new Color32[size * size];

            for (var y = 0; y < size; y++)
            {
                var v = (y + 0.5f) / size;
                for (var x = 0; x < size; x++)
                {
                    var u = (x + 0.5f) / size;
                    var sample = FightingAllstar.Presentation.Combat.ActorVisualEffect.SampleAnimeGoldenWings(u, v);
                    var luma = Mathf.Clamp01(0.28f * sample.r + 0.62f * sample.g + 0.10f * sample.b);
                    px[y * size + x] = new Color32(ToByte(luma), ToByte(luma), ToByte(luma), ToByte(sample.a));
                }
            }

            tex.SetPixels32(px);
            tex.Apply(true, false);
            WritePngAndImport(assetPath, tex, isSrgb: false, wrapMode: TextureWrapMode.Clamp, maxSize: 512);
            UnityEngine.Object.DestroyImmediate(tex);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        /// <summary>256x512 Linear (sRGB OFF) blazing central vertical resurrection energy pillar.</summary>
        private static Texture2D GenerateRevivePillarTexture(string assetPath)
        {
            const int width = 256;
            const int height = 512;
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, true, true);
            var px = new Color32[width * height];

            for (var y = 0; y < height; y++)
            {
                var v = (y + 0.5f) / height;
                var envV = Smooth01(0.03f, 0.22f, v) * Smooth01(0.98f, 0.58f, v);
                for (var x = 0; x < width; x++)
                {
                    var u = (x + 0.5f) / width;
                    var dx = Mathf.Abs(u - 0.5f);

                    // Jagged vertical anime energy flame streak + twin flanking razor shards
                    var jitter = 0.035f * Mathf.Sin(v * 20f) + 0.018f * Mathf.Sin(v * 39f + 1.2f);
                    var mainW = (0.14f + jitter) * envV;
                    var shardOffset = 0.15f + 0.04f * Mathf.Sin(v * 14f);
                    var shardW = 0.045f * Smooth01(0.10f, 0.30f, v) * Smooth01(0.86f, 0.48f, v);

                    var fieldMain = mainW - dx;
                    var fieldShard = shardW - Mathf.Abs(dx - shardOffset);
                    var field = Mathf.Max(fieldMain, fieldShard);

                    var alpha = Smooth01(0.002f, 0.022f, field);
                    if (alpha <= 0.001f)
                    {
                        px[y * width + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    var inner = Smooth01(0.035f, 0.085f, fieldMain);
                    var luma = Mathf.Lerp(0.68f, 1.00f, inner);
                    px[y * width + x] = new Color32(ToByte(luma), ToByte(luma), ToByte(luma), ToByte(alpha));
                }
            }

            tex.SetPixels32(px);
            tex.Apply(true, false);
            WritePngAndImport(assetPath, tex, isSrgb: false, wrapMode: TextureWrapMode.Clamp, maxSize: 512);
            UnityEngine.Object.DestroyImmediate(tex);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }
    }
}
#endif
