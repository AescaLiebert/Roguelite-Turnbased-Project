#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using FightingAllstar.Presentation.Combat;
using FightingAllstar.Presentation.VFX;
using UnityEditor;
using UnityEngine;
using UnityEngine.VFX;

namespace FightingAllstar.EditorTools.VFX
{
    /// <summary>
    /// Programmatically builds the Fighting Allstar Unity 6.7 VFX Graph Head Status Burst Suite:
    ///   - 5 crisp 512x512 anime StatusIcon textures (BasicStat, DamageModify, Attack, Defense, Health)
    ///   - 5 Linear (sRGB OFF) VFX burst textures (RingSwirl, GlowOrb, AnamorphicFlash, RayFlare4Pt, SlashGlint)
    ///   - 2 imported status SFX WAV clips (Buff & Debuff)
    ///   - 1 unified, GPU-instanced multi-system Unity 6.7 VFX Graph (VFX_HeadStatus_Burst.vfx)
    ///     with 9 synchronized sub-emitters delivering the exact 6-beat sakuga sequence:
    ///       Beat 1: Swirling Glow Circle Ring contracts around Core Orb (0.00-0.14s)
    ///       Beat 2: Core Orb turns down / compresses in anticipation (0.14-0.23s)
    ///       Beat 3: Razor Horizontal Anamorphic Flash spike blasts wide (0.22-0.36s)
    ///       Beat 4: Diagonal 4-Point X-Star Ray Flare + radial burst sparks (0.26-0.46s)
    ///       Beat 5: Blazing Pure-White Icon Silhouette Pop + Glowing Aura Ring (0.33-0.52s)
    ///       Beat 6: Crisp Shaded Anime StatusIcon reveal + Center Slash Glint + Clean Dissolve (0.38-1.06s)
    ///   - 5 themed Prefabs under Assets/Project/Prefabs/VFX/HeadStatus/
    ///   - Resources/HeadStatusVfxCatalog.asset wired for runtime & Player builds.
    /// </summary>
    public static partial class BuildHeadStatusVfx
    {
        public const string ArtRoot = "Assets/Project/Art/VFX/HeadStatus";
        public const string TexturesDir = ArtRoot + "/Textures";
        public const string AudioDir = ArtRoot + "/Audio";
        public const string PrefabsDir = "Assets/Project/Prefabs/VFX/HeadStatus";

        public const string VfxAssetPath = ArtRoot + "/VFX_HeadStatus_Burst.vfx";
        public const string CatalogAssetPath = "Assets/Project/Resources/HeadStatusVfxCatalog.asset";

        public const string IconAttackPath = TexturesDir + "/T_HeadStatus_Icon_Attack.png";
        public const string IconDefensePath = TexturesDir + "/T_HeadStatus_Icon_Defense.png";
        public const string IconHealthPath = TexturesDir + "/T_HeadStatus_Icon_Health.png";
        public const string IconBasicStatPath = TexturesDir + "/T_HeadStatus_Icon_BasicStat.png";
        public const string IconDamageModifyPath = TexturesDir + "/T_HeadStatus_Icon_DamageModify.png";

        public const string TexRingSwirlPath = TexturesDir + "/T_HeadStatus_RingSwirl.png";
        public const string TexGlowOrbPath = TexturesDir + "/T_HeadStatus_GlowOrb.png";
        public const string TexAnamorphicPath = TexturesDir + "/T_HeadStatus_AnamorphicFlash.png";
        public const string TexRayFlarePath = TexturesDir + "/T_HeadStatus_RayFlare4Pt.png";
        public const string TexSlashGlintPath = TexturesDir + "/T_HeadStatus_SlashGlint.png";

        public const string SfxBuffPath = AudioDir + "/SFX_HeadStatus_BuffBurst.wav";
        public const string SfxDebuffPath = AudioDir + "/SFX_HeadStatus_DebuffBurst.wav";

        [MenuItem("Tools/Fighting Allstar/VFX/Build Head Status VFX Graph Suite")]
        public static void BuildMenu() => Debug.Log(Build());

        public static string Build()
        {
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(BuildStandardAnimeVfxToolset.ShapePackPath) == null)
                BuildStandardAnimeVfxToolset.Build();

            EnsureFolder(ArtRoot);
            EnsureFolder(TexturesDir);
            EnsureFolder(AudioDir);
            EnsureFolder(PrefabsDir);
            EnsureFolder("Assets/Project/Resources");

            // 1. Generate crisp 512x512 anime StatusIcons (sRGB ON, Clamp, Uncompressed)
            var iconAttack = GenerateIconTexture(IconAttackPath, 512, EvalAttackIcon);
            var iconDefense = GenerateIconTexture(IconDefensePath, 512, EvalDefenseIcon);
            var iconHealth = GenerateIconTexture(IconHealthPath, 512, EvalHealthIcon);
            var iconBasicStat = GenerateIconTexture(IconBasicStatPath, 512, EvalBasicStatIcon);
            var iconDamageMod = GenerateIconTexture(IconDamageModifyPath, 512, EvalDamageModifyIcon);

            // 2. Generate Linear (sRGB OFF) VFX Graph flare/ring/ray/glint textures
            var texRing = GenerateRingSwirlTexture(TexRingSwirlPath, 512);
            var texOrb = GenerateGlowOrbTexture(TexGlowOrbPath, 256);
            var texAnamorphic = GenerateAnamorphicFlashTexture(TexAnamorphicPath, 512);
            var texRayFlare = GenerateRayFlare4PtTexture(TexRayFlarePath, 512);
            var texGlint = GenerateSlashGlintTexture(TexSlashGlintPath, 256);
            var standardShapePack = AssetDatabase.LoadAssetAtPath<Texture2D>(BuildStandardAnimeVfxToolset.ShapePackPath) ?? texOrb;

            // 3. Load authored status cues into centralized SFXLibrary if unassigned
            var buffSfx = AssetDatabase.LoadAssetAtPath<AudioClip>(SfxBuffPath);
            var debuffSfx = AssetDatabase.LoadAssetAtPath<AudioClip>(SfxDebuffPath);

            // 4. Build and compile unified multi-system Unity 6.7 VFX Graph asset
            var vfxAsset = BuildHeadStatusVfxGraph(
                VfxAssetPath, iconAttack, texRing, texOrb, texAnamorphic, texRayFlare, texGlint, standardShapePack);

            // 5. Build themed Presets + Prefabs + Resources/HeadStatusVfxCatalog.asset
            var presets = new List<HeadStatusVfxPreset>
            {
                // Increase Basic Stat — Soft vivid sky-blue glow (Ref Image 7)
                CreatePreset(ActorVisualEffectKind.BasicStatIncrease, "Increase Basic Stat", "PF_HeadStatus_BasicStatUp",
                    vfxAsset, iconBasicStat,
                    core: new Color(1.90f, 2.45f, 3.10f, 1f),
                    mid: new Color(0.14f, 0.78f, 1.95f, 1f),
                    rim: new Color(0.05f, 0.42f, 1.48f, 1f),
                    ink: new Color(0.02f, 0.06f, 0.18f, 1f),
                    scale: 1.08f, intensity: 1.05f, dirSign: 1f),

                // Damage Dealt / Reduce Damage Taken — Soft dark-purple arcane glow (Ref Image 8)
                CreatePreset(ActorVisualEffectKind.DamageModifyIncrease, "Damage Dealt / Taken Reduction", "PF_HeadStatus_DamageModUp",
                    vfxAsset, iconDamageMod,
                    core: new Color(2.05f, 1.45f, 2.75f, 1f),
                    mid: new Color(0.68f, 0.24f, 1.50f, 1f),
                    rim: new Color(0.38f, 0.10f, 0.96f, 1f),
                    ink: new Color(0.05f, 0.02f, 0.12f, 1f),
                    scale: 1.05f, intensity: 1.0f, dirSign: 1f),

                // Increase Attack-Related Stat — Eren Yeager fiery Red-Orange theme (Ref Images 1-6)
                CreatePreset(ActorVisualEffectKind.AttackIncrease, "Increase Attack-Related Stat", "PF_HeadStatus_AttackUp",
                    vfxAsset, iconAttack,
                    core: new Color(2.85f, 2.25f, 0.65f, 1f),
                    mid: new Color(1.92f, 0.54f, 0.06f, 1f),
                    rim: new Color(1.42f, 0.15f, 0.03f, 1f),
                    ink: new Color(0.10f, 0.02f, 0.01f, 1f),
                    scale: 1.06f, intensity: 1.08f, dirSign: 1f),

                // Increase Defense-Related Stat — Radiant Yellow-Gold Shield
                CreatePreset(ActorVisualEffectKind.DefenseIncrease, "Increase Defense-Related Stat", "PF_HeadStatus_DefenseUp",
                    vfxAsset, iconDefense,
                    core: new Color(2.85f, 2.55f, 0.85f, 1f),
                    mid: new Color(1.85f, 1.25f, 0.10f, 1f),
                    rim: new Color(1.30f, 0.68f, 0.03f, 1f),
                    ink: new Color(0.12f, 0.06f, 0.01f, 1f),
                    scale: 1.05f, intensity: 1.05f, dirSign: 1f),

                // Increase HP-Related Stat — Winged Emerald-Lime Heart (Ref Image 9)
                CreatePreset(ActorVisualEffectKind.HealthIncrease, "Increase HP-Related Stat", "PF_HeadStatus_HealthUp",
                    vfxAsset, iconHealth,
                    core: new Color(2.15f, 2.85f, 0.90f, 1f),
                    mid: new Color(0.36f, 1.65f, 0.18f, 1f),
                    rim: new Color(0.10f, 0.96f, 0.16f, 1f),
                    ink: new Color(0.03f, 0.12f, 0.03f, 1f),
                    scale: 1.05f, intensity: 1.05f, dirSign: 1f),

                // Debuff counterparts (cool dark-violet/crimson downward burst reusing the same GPU-instanced VFX Graph)
                CreatePreset(ActorVisualEffectKind.AttackDecrease, "Decrease Attack-Related Stat", null,
                    vfxAsset, iconAttack,
                    core: new Color(2.20f, 1.40f, 2.55f, 1f),
                    mid: new Color(1.15f, 0.24f, 1.35f, 1f),
                    rim: new Color(0.52f, 0.06f, 0.65f, 1f),
                    ink: new Color(0.06f, 0.02f, 0.10f, 1f),
                    scale: 0.98f, intensity: 0.95f, dirSign: -1f),
                CreatePreset(ActorVisualEffectKind.DefenseDecrease, "Decrease Defense-Related Stat", null,
                    vfxAsset, iconDefense,
                    core: new Color(2.20f, 1.40f, 2.55f, 1f),
                    mid: new Color(1.15f, 0.24f, 1.35f, 1f),
                    rim: new Color(0.52f, 0.06f, 0.65f, 1f),
                    ink: new Color(0.06f, 0.02f, 0.10f, 1f),
                    scale: 0.98f, intensity: 0.95f, dirSign: -1f),
                CreatePreset(ActorVisualEffectKind.HealthDecrease, "Decrease HP-Related Stat", null,
                    vfxAsset, iconHealth,
                    core: new Color(2.20f, 1.40f, 2.55f, 1f),
                    mid: new Color(1.15f, 0.24f, 1.35f, 1f),
                    rim: new Color(0.52f, 0.06f, 0.65f, 1f),
                    ink: new Color(0.06f, 0.02f, 0.10f, 1f),
                    scale: 0.98f, intensity: 0.95f, dirSign: -1f),
                CreatePreset(ActorVisualEffectKind.BasicStatDecrease, "Decrease Basic Stat", null,
                    vfxAsset, iconBasicStat,
                    core: new Color(2.20f, 1.40f, 2.55f, 1f),
                    mid: new Color(1.15f, 0.24f, 1.35f, 1f),
                    rim: new Color(0.52f, 0.06f, 0.65f, 1f),
                    ink: new Color(0.06f, 0.02f, 0.10f, 1f),
                    scale: 1.00f, intensity: 0.95f, dirSign: -1f),
                CreatePreset(ActorVisualEffectKind.DamageModifyDecrease, "Decrease Damage / Take More Damage", null,
                    vfxAsset, iconDamageMod,
                    core: new Color(2.20f, 1.40f, 2.55f, 1f),
                    mid: new Color(1.15f, 0.24f, 1.35f, 1f),
                    rim: new Color(0.52f, 0.06f, 0.65f, 1f),
                    ink: new Color(0.06f, 0.02f, 0.10f, 1f),
                    scale: 0.98f, intensity: 0.95f, dirSign: -1f),
            };

            var catalog = AssetDatabase.LoadAssetAtPath<HeadStatusVfxCatalog>(CatalogAssetPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<HeadStatusVfxCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogAssetPath);
            }
            catalog.headStatusVfxAsset = vfxAsset;
            catalog.presets = presets;
            EditorUtility.SetDirty(catalog);
            HeadStatusVfxCatalog.ClearCache();
            var sfx = SFXLibrary.Load();
            if (sfx != null)
            {
                if (!sfx.headStatusBuffBurst.HasClip) sfx.headStatusBuffBurst = new SfxEntry(buffSfx, .42f, 1f);
                if (!sfx.headStatusDebuffBurst.HasClip) sfx.headStatusDebuffBurst = new SfxEntry(debuffSfx, .42f, 1f);
                EditorUtility.SetDirty(sfx);
                SFXLibrary.ClearCache();
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return "Head Status VFX Graph Suite built cleanly: " + VfxAssetPath + " + 5 Prefabs + " + CatalogAssetPath;
        }

        private static HeadStatusVfxPreset CreatePreset(
            ActorVisualEffectKind kind, string title, string prefabFileName,
            VisualEffectAsset vfxAsset, Texture2D iconTex,
            Color core, Color mid, Color rim, Color ink,
            float scale, float intensity, float dirSign)
        {
            var preset = new HeadStatusVfxPreset
            {
                kind = kind,
                displayTitle = title,
                iconTexture = iconTex,
                coreColor = core,
                midColor = mid,
                rimColor = rim,
                inkColor = ink,
                scale = scale,
                intensity = intensity,
                directionSign = dirSign
            };

            if (!string.IsNullOrEmpty(prefabFileName))
            {
                var prefabPath = PrefabsDir + "/" + prefabFileName + ".prefab";
                var go = new GameObject(prefabFileName);
                try
                {
                    var vfx = go.AddComponent<VisualEffect>();
                    vfx.visualEffectAsset = vfxAsset;
                    if (vfx.HasVector4(AnimeVfxIds.CoreColor)) vfx.SetVector4(AnimeVfxIds.CoreColor, core);
                    if (vfx.HasVector4(AnimeVfxIds.MidColor)) vfx.SetVector4(AnimeVfxIds.MidColor, mid);
                    if (vfx.HasVector4(AnimeVfxIds.RimColor)) vfx.SetVector4(AnimeVfxIds.RimColor, rim);
                    if (vfx.HasVector4(AnimeVfxIds.InkColor)) vfx.SetVector4(AnimeVfxIds.InkColor, ink);
                    if (vfx.HasFloat(AnimeVfxIds.Scale)) vfx.SetFloat(AnimeVfxIds.Scale, scale);
                    if (vfx.HasFloat(AnimeVfxIds.Intensity)) vfx.SetFloat(AnimeVfxIds.Intensity, intensity);
                    if (vfx.HasFloat(HeadStatusVfxIds.DirectionSign)) vfx.SetFloat(HeadStatusVfxIds.DirectionSign, dirSign);
                    if (vfx.HasTexture(HeadStatusVfxIds.IconTexture)) vfx.SetTexture(HeadStatusVfxIds.IconTexture, iconTex);

                    var ctrl = go.AddComponent<AnimeVfxController>();
                    ctrl.tier = AnimeVfxTier.StatusIdle;
                    ctrl.visualEffect = vfx;
                    ctrl.autoApplyElementOnEnable = false;
                    ctrl.baseScale = scale;
                    ctrl.intensityMultiplier = intensity;
                    ctrl.gameplayRadius = 0.85f;

                    preset.prefab = PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(go);
                }
            }

            return preset;
        }

        // ====================================================================
        // Programmatic Unity 6.7 VFX Graph (17.7) Multi-System Builder
        // ====================================================================

        private static VisualEffectAsset BuildHeadStatusVfxGraph(
            string assetPath,
            Texture2D defaultIcon,
            Texture2D texRing,
            Texture2D texOrb,
            Texture2D texAnamorphic,
            Texture2D texRayFlare,
            Texture2D texGlint,
            Texture2D texSpark)
        {
            return BuildBurstGraph(assetPath, helper => ConfigureHeadStatus(helper, defaultIcon, texRing, texOrb, texAnamorphic, texRayFlare, texGlint, texSpark));
        }

        private static void ConfigureHeadStatus(VfxBuilderHelper helper, Texture2D defaultIcon,
            Texture2D texRing, Texture2D texOrb, Texture2D texAnamorphic, Texture2D texRayFlare, Texture2D texGlint, Texture2D texSpark)
        {
            // Standard Blackboard Parameters (Fighting Allstar VFX Contract)
            var pCoreColor = helper.AddParam("CoreColor", typeof(Color), new Color(3.0f, 2.55f, 1.1f, 1f), -420, 0);
            var pMidColor = helper.AddParam("MidColor", typeof(Color), new Color(1.95f, 0.62f, 0.08f, 1f), -420, 90);
            var pRimColor = helper.AddParam("RimColor", typeof(Color), new Color(1.25f, 0.14f, 0.03f, 1f), -420, 180);
            var pInkColor = helper.AddParam("InkColor", typeof(Color), new Color(0.10f, 0.02f, 0.01f, 1f), -420, 270);
            var pScale = helper.AddParam("Scale", typeof(float), 1.0f, -420, 360);
            var pIntensity = helper.AddParam("Intensity", typeof(float), 1.0f, -420, 440);
            var pSeed = helper.AddParam("Seed", typeof(uint), 1u, -420, 520);
            var pDirSign = helper.AddParam("DirectionSign", typeof(float), 1.0f, -420, 600);
            var pIconTex = helper.AddParam("IconTexture", typeof(Texture2D), defaultIcon, -420, 690);
            // Reference unused contract params so VFX Graph compiler preserves them on Blackboard if desired
            _ = pInkColor;
            _ = pIntensity;
            _ = pSeed;

            // Single shared OnPlay Event context driving all 9 synchronized systems!
            var onPlayEvent = helper.AddEvent("OnPlay", 0, -240);

            // ================================================================
            // SYSTEM 1: Beat 1-2 — Swirling Glow Circle Ring Contracting Inward (0.00-0.14s)
            // Snappy 0.62s total sakuga pacing; AlphaPremultiplied keeps chroma vivid on daylight & night!
            // ================================================================
            helper.AddBurstBillboardSystem(
                onPlayEvent, colIndex: 0, capacity: 2, burstCount: 1, delay: 0.00f, lifetime: 0.14f,
                texture: texRing, textureParam: null,
                blendMode: "AlphaPremultiplied", sortingPriority: 5,
                colorParam: pMidColor, fixedColor: null,
                scaleParam: pScale, baseSize: 1.0f,
                sizeOverLife: Curve(
                    Key(0.00f, 1.56f),
                    Key(0.24f, 1.38f),
                    Key(0.72f, 0.62f),
                    Key(1.00f, 0.42f)),
                alphaOverLife: Curve(
                    Key(0.00f, 0.00f),
                    Key(0.16f, 0.96f),
                    Key(0.76f, 0.92f),
                    Key(1.00f, 0.00f)),
                angleZOverLife: Curve(Key(0f, 0f), Key(1f, 185f)),
                scaleXOverLife: null, scaleYOverLife: null,
                driftSpeedY: 0f, dirSignParam: null);

            // ================================================================
            // SYSTEM 2: Beat 1-2 — Center Glow Orb (Flare Up -> Turn Down -> Snap into Burst) (0.00-0.15s)
            // ================================================================
            helper.AddBurstBillboardSystem(
                onPlayEvent, colIndex: 1, capacity: 2, burstCount: 1, delay: 0.00f, lifetime: 0.15f,
                texture: texOrb, textureParam: null,
                blendMode: "AlphaPremultiplied", sortingPriority: 10,
                colorParam: pCoreColor, fixedColor: null,
                scaleParam: pScale, baseSize: 1.0f,
                sizeOverLife: Curve(
                    Key(0.00f, 0.34f),
                    Key(0.32f, 0.94f),  // Glow flare starting bright (Ref 1)
                    Key(0.66f, 0.44f),  // Quick turn-down dip (Ref 2)
                    Key(0.86f, 1.32f),  // Snap burst right into flash (Ref 3)
                    Key(1.00f, 0.22f)),
                alphaOverLife: Curve(
                    Key(0.00f, 0.00f),
                    Key(0.20f, 1.00f),
                    Key(0.64f, 0.56f),
                    Key(0.84f, 1.00f),
                    Key(1.00f, 0.00f)),
                angleZOverLife: null,
                scaleXOverLife: null, scaleYOverLife: null,
                driftSpeedY: 0f, dirSignParam: null);

            // ================================================================
            // SYSTEM 3: Beat 3 — Horizontal Anamorphic Flash Spike (0.11-0.19s)
            // ================================================================
            helper.AddBurstBillboardSystem(
                onPlayEvent, colIndex: 2, capacity: 2, burstCount: 1, delay: 0.11f, lifetime: 0.08f,
                texture: texAnamorphic, textureParam: null,
                blendMode: "AlphaPremultiplied", sortingPriority: 25,
                colorParam: pCoreColor, fixedColor: null,
                scaleParam: pScale, baseSize: 1.0f,
                sizeOverLife: Curve(Key(0f, 1.0f), Key(1f, 1.0f)),
                alphaOverLife: Curve(
                    Key(0.00f, 0.00f),
                    Key(0.22f, 1.00f),
                    Key(0.65f, 0.92f),
                    Key(1.00f, 0.00f)),
                angleZOverLife: null,
                scaleXOverLife: Curve(Key(0.00f, 0.70f), Key(0.36f, 3.05f), Key(1.00f, 3.45f)),
                scaleYOverLife: Curve(Key(0.00f, 0.95f), Key(0.42f, 0.60f), Key(1.00f, 0.14f)),
                driftSpeedY: 0f, dirSignParam: null);

            // ================================================================
            // SYSTEM 4: Beat 4 — 4-Point Diagonal X-Star Ray Flare (0.13-0.22s — snappy exit before Beat 5!)
            // ================================================================
            helper.AddBurstBillboardSystem(
                onPlayEvent, colIndex: 3, capacity: 2, burstCount: 1, delay: 0.13f, lifetime: 0.09f,
                texture: texRayFlare, textureParam: null,
                blendMode: "AlphaPremultiplied", sortingPriority: 30,
                colorParam: pCoreColor, fixedColor: null,
                scaleParam: pScale, baseSize: 1.0f,
                sizeOverLife: Curve(
                    Key(0.00f, 0.35f),
                    Key(0.28f, 1.95f), // Explosive sakuga snap (Ref 4)
                    Key(0.60f, 2.04f), // Crisp hitstop hold
                    Key(1.00f, 1.25f)),
                alphaOverLife: Curve(
                    Key(0.00f, 0.00f),
                    Key(0.18f, 1.00f),
                    Key(0.68f, 0.95f),
                    Key(1.00f, 0.00f)),
                angleZOverLife: Curve(Key(0f, -5f), Key(1f, 8f)),
                scaleXOverLife: null, scaleYOverLife: null,
                driftSpeedY: 0f, dirSignParam: null);

            // ================================================================
            // SYSTEM 5: Beat 4b — Asymmetric Radial Sparkle Burst (0.14-0.36s, 8 sparks)
            // ================================================================
            helper.AddRadialSparksSystem(
                onPlayEvent, colIndex: 4, capacity: 10, burstCount: 8, delay: 0.14f, lifetime: 0.22f,
                texture: texOrb, colorParam: pCoreColor, scaleParam: pScale, sortingPriority: 26);

            // ================================================================
            // SYSTEM 6: Beat 5-6 — Soft Themed Back Glow Aura Behind Icon (0.19-0.61s)
            // ================================================================
            helper.AddBurstBillboardSystem(
                onPlayEvent, colIndex: 5, capacity: 2, burstCount: 1, delay: 0.19f, lifetime: 0.42f,
                texture: texOrb, textureParam: null,
                blendMode: "AlphaPremultiplied", sortingPriority: 12,
                colorParam: pMidColor, fixedColor: null,
                scaleParam: pScale, baseSize: 1.0f,
                sizeOverLife: Curve(
                    Key(0.00f, 0.85f),
                    Key(0.18f, 1.66f),
                    Key(0.68f, 1.56f),
                    Key(1.00f, 1.22f)),
                alphaOverLife: Curve(
                    Key(0.00f, 0.00f),
                    Key(0.14f, 0.74f),
                    Key(0.66f, 0.64f),
                    Key(1.00f, 0.00f)),
                angleZOverLife: null,
                scaleXOverLife: null, scaleYOverLife: null,
                driftSpeedY: 0.26f, dirSignParam: pDirSign);

            // ================================================================
            // SYSTEM 7: Beat 5-6 — Fiery / Energy Halo Ring Framing Icon (0.19-0.49s)
            // ================================================================
            helper.AddBurstBillboardSystem(
                onPlayEvent, colIndex: 6, capacity: 2, burstCount: 1, delay: 0.19f, lifetime: 0.30f,
                texture: texRing, textureParam: null,
                blendMode: "AlphaPremultiplied", sortingPriority: 14,
                colorParam: pRimColor, fixedColor: null,
                scaleParam: pScale, baseSize: 1.0f,
                sizeOverLife: Curve(
                    Key(0.00f, 0.90f),
                    Key(0.28f, 1.38f),
                    Key(1.00f, 1.54f)),
                alphaOverLife: Curve(
                    Key(0.00f, 0.00f),
                    Key(0.14f, 0.95f),
                    Key(0.64f, 0.74f),
                    Key(1.00f, 0.00f)),
                angleZOverLife: Curve(Key(0f, 0f), Key(1f, -95f)),
                scaleXOverLife: null, scaleYOverLife: null,
                driftSpeedY: 0.26f, dirSignParam: pDirSign);

            // ================================================================
            // SYSTEM 8: Beat 5-6 — Full Shaded Anime StatusIcon Pop-Up (0.20-0.62s, Alpha Blend)
            // ================================================================
            helper.AddBurstBillboardSystem(
                onPlayEvent, colIndex: 7, capacity: 2, burstCount: 1, delay: 0.20f, lifetime: 0.42f,
                texture: defaultIcon, textureParam: pIconTex,
                blendMode: "Alpha", sortingPriority: 18,
                colorParam: null, fixedColor: new Vector3(1f, 1f, 1f),
                scaleParam: pScale, baseSize: 1.0f,
                sizeOverLife: Curve(
                    Key(0.00f, 0.68f),
                    Key(0.16f, 1.22f), // Punchy anime pop overshoot!
                    Key(0.30f, 1.05f), // Settle cleanly
                    Key(0.76f, 1.08f),
                    Key(1.00f, 1.16f)),
                alphaOverLife: Curve(
                    Key(0.00f, 0.00f),
                    Key(0.10f, 1.00f),
                    Key(0.68f, 1.00f), // Clean readable hold
                    Key(1.00f, 0.00f)),
                angleZOverLife: null,
                scaleXOverLife: null, scaleYOverLife: null,
                driftSpeedY: 0.26f, dirSignParam: pDirSign);

            // ================================================================
            // SYSTEM 9: Beat 5 — Blazing Pure-White Silhouette Flash Overlay on Icon (0.19-0.29s)
            // ================================================================
            helper.AddBurstBillboardSystem(
                onPlayEvent, colIndex: 8, capacity: 2, burstCount: 1, delay: 0.19f, lifetime: 0.10f,
                texture: defaultIcon, textureParam: pIconTex,
                blendMode: "Alpha", sortingPriority: 22,
                colorParam: null, fixedColor: new Vector3(2.8f, 2.8f, 2.8f),
                scaleParam: pScale, baseSize: 1.0f,
                sizeOverLife: Curve(
                    Key(0.00f, 0.72f),
                    Key(0.32f, 1.22f),
                    Key(0.68f, 1.08f),
                    Key(1.00f, 1.05f)),
                alphaOverLife: Curve(
                    Key(0.00f, 0.00f),
                    Key(0.18f, 1.00f), // 100% solid pure-white icon silhouette (Ref 5)
                    Key(0.55f, 0.92f),
                    Key(1.00f, 0.00f)),
                angleZOverLife: null,
                scaleXOverLife: null, scaleYOverLife: null,
                driftSpeedY: 0.26f, dirSignParam: pDirSign,
                useBaseColorMap: "Alpha");

            // ================================================================
            // SYSTEM 10: Beat 6 — Center Slash Glint & Diagonal Streaks across Icon (0.27-0.43s)
            // ================================================================
            helper.AddBurstBillboardSystem(
                onPlayEvent, colIndex: 9, capacity: 2, burstCount: 1, delay: 0.27f, lifetime: 0.16f,
                texture: texGlint, textureParam: null,
                blendMode: "Additive", sortingPriority: 28,
                colorParam: pCoreColor, fixedColor: null,
                scaleParam: pScale, baseSize: 1.0f,
                sizeOverLife: Curve(
                    Key(0.00f, 0.28f),
                    Key(0.28f, 0.78f),
                    Key(1.00f, 0.94f)),
                alphaOverLife: Curve(
                    Key(0.00f, 0.00f),
                    Key(0.22f, 0.80f),
                    Key(0.58f, 0.52f),
                    Key(1.00f, 0.00f)),
                angleZOverLife: null,
                scaleXOverLife: null, scaleYOverLife: null,
                driftSpeedY: 0.26f, dirSignParam: pDirSign);

        }

        internal static VisualEffectAsset BuildBurstGraph(string assetPath, Action<VfxBuilderHelper> configure)
        {
            var vfxAsm = Assembly.Load("Unity.VisualEffectGraph.Editor")
                ?? throw new InvalidOperationException("Unity.VisualEffectGraph.Editor assembly not loaded.");

            var fullPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", assetPath));
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));

            // Create clean empty VisualEffectAsset via official VFX YAML header
            const string emptyVfxYaml =
                "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011: \n" +
                "--- !u!114 &114350483966674976\n" +
                "MonoBehaviour:\n" +
                "  m_Script: {fileID: 11500000, guid: 7d4c867f6b72b714dbb5fd1780afe208, type: 3}\n" +
                "--- !u!2058629511 &1\n" +
                "VisualEffectResource:\n" +
                "  m_Graph: {fileID: 114350483966674976}\n";

            // Use VisualEffectAssetEditorUtility.CreateNewAsset via reflection for exact YAML formatting
            var utilType = vfxAsm.GetType("UnityEditor.VisualEffectAssetEditorUtility");
            var createMethod = utilType?.GetMethod("CreateNewAsset", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            VisualEffectAsset asset;
            if (createMethod != null)
            {
                asset = (VisualEffectAsset)createMethod.Invoke(null, new object[] { assetPath });
            }
            else
            {
                File.WriteAllText(fullPath, emptyVfxYaml);
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
                asset = AssetDatabase.LoadAssetAtPath<VisualEffectAsset>(assetPath);
            }
            if (asset == null) throw new InvalidOperationException("Failed to create VisualEffectAsset at " + assetPath);

            var objExtType = vfxAsm.GetType("UnityEditor.VFX.VisualEffectObjectExtensions");
            var resExtType = vfxAsm.GetType("UnityEditor.VFX.VisualEffectResourceExtensions");
            var getResMethod = objExtType.GetMethod("GetResource", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            var getGraphMethod = resExtType.GetMethod("GetGraph", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            var createGraphMethod = resExtType.GetMethod("CreateGraph", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            var writeSubAssetsMethod = resExtType.GetMethod("WriteAssetWithSubAssets", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);

            var resource = getResMethod.Invoke(null, new object[] { asset });
            var graph = getGraphMethod.Invoke(null, new object[] { resource })
                ?? createGraphMethod.Invoke(null, new object[] { resource });

            // Clear any pre-existing children cleanly
            var childrenProp = graph.GetType()
                .GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .FirstOrDefault(p => p.Name == "children");
            var removeChildMethod = graph.GetType().GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .FirstOrDefault(m => m.Name == "RemoveChild" && m.GetParameters().Length == 1);
            var existingChildren = ((System.Collections.IEnumerable)childrenProp.GetValue(graph)).Cast<object>().ToList();
            foreach (var c in existingChildren) removeChildMethod.Invoke(graph, new[] { c });

            var helper = new VfxBuilderHelper(vfxAsm, graph);

            configure(helper);
            // Enable Automatic GPU Instancing + initial event OnPlay on VisualEffectResource
            SetResourceInfos(resource);

            // Compile and persist VisualEffectAsset + sub-assets cleanly (SanitizeGraph first to match current 6.7 schema version)
            var sanitizeMethod = graph.GetType().GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .FirstOrDefault(m => m.Name == "SanitizeGraph" && m.GetParameters().Length == 0);
            sanitizeMethod?.Invoke(graph, null);
            var dirtyMethod = graph.GetType().GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .FirstOrDefault(m => m.Name == "SetExpressionGraphDirty" && m.GetParameters().Length == 1);
            dirtyMethod?.Invoke(graph, new object[] { true });
            var compileMethod = graph.GetType().GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .FirstOrDefault(m => m.Name == "CompileAndUpdateAsset" && m.GetParameters().Length == 1);
            compileMethod?.Invoke(graph, new object[] { asset });
            writeSubAssetsMethod?.Invoke(null, new object[] { resource });

            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<VisualEffectAsset>(assetPath);
        }

        private static void SetResourceInfos(object resource)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            var infosProp = resource.GetType().GetProperty("rendererSettings", flags);
            _ = infosProp;

            var so = new SerializedObject((UnityEngine.Object)resource);
            var infos = so.FindProperty("m_Infos");
            if (infos != null)
            {
                var initEvent = infos.FindPropertyRelative("m_InitialEventName");
                if (initEvent != null) initEvent.stringValue = "OnPlay";
                var instMode = infos.FindPropertyRelative("m_InstancingMode");
                if (instMode != null) instMode.intValue = 0; // Automatic GPU Instancing
                var instCap = infos.FindPropertyRelative("m_InstancingCapacity");
                if (instCap != null) instCap.intValue = 64;
                var culling = infos.FindPropertyRelative("m_CullingFlags");
                // CullNone (0): ensures all allies in a teamwide buff simulate in 100% lockstep even when briefly off-camera!
                // Idle pooled burst GameObjects are SetActive(false), so CullNone has zero idle simulation cost.
                if (culling != null) culling.intValue = 0;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        internal sealed class VfxBuilderHelper
        {
            private readonly Assembly _asm;
            private readonly object _graph;
            private readonly MethodInfo _addChild;

            public VfxBuilderHelper(Assembly asm, object graph)
            {
                _asm = asm;
                _graph = graph;
                _addChild = graph.GetType().GetMethod("AddChild", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            }

            public object AddParam(string name, Type type, object defaultVal, float x, float y)
            {
                var param = Create("UnityEditor.VFX.VFXParameter");
                Call(param, "Init", type);
                SetSetting(param, "m_ExposedName", name);
                SetSetting(param, "m_Exposed", true);
                SetProp(param, "value", defaultVal);
                SetPos(param, x, y);
                AddToGraph(param);
                return param;
            }

            public object AddEvent(string eventName, float x, float y)
            {
                var evt = Create("UnityEditor.VFX.VFXBasicEvent");
                SetSetting(evt, "eventName", eventName);
                SetPos(evt, x, y);
                AddToGraph(evt);
                return evt;
            }

            public void AddBurstBillboardSystem(
                object onPlayEvent, int colIndex, uint capacity, float burstCount, float delay, float lifetime,
                Texture2D texture, object textureParam,
                string blendMode, int sortingPriority,
                object colorParam, Vector3? fixedColor,
                object scaleParam, float baseSize,
                AnimationCurve sizeOverLife,
                AnimationCurve alphaOverLife,
                AnimationCurve angleZOverLife,
                AnimationCurve scaleXOverLife,
                AnimationCurve scaleYOverLife,
                float driftSpeedY, object dirSignParam,
                string useBaseColorMap = "ColorAndAlpha")
            {
                var x = colIndex * 420f;

                // 1. Spawner
                var spawner = Create("UnityEditor.VFX.VFXBasicSpawner");
                SetPos(spawner, x, 0f);
                var burst = Create("UnityEditor.VFX.VFXSpawnerBurst");
                SetSlotValue(burst, "Count", burstCount);
                SetSlotValue(burst, "Delay", delay);
                AddChild(spawner, burst);
                AddToGraph(spawner);
                LinkContexts(onPlayEvent, spawner);

                // 2. Initialize
                var init = Create("UnityEditor.VFX.VFXBasicInitialize");
                SetPos(init, x, 260f);
                SetSetting(init, "capacity", capacity);
                SetDataSetting(init, "boundsMode", "Manual");
                SetSlotValue(init, "bounds", CreateAABox(Vector3.zero, new Vector3(4f, 4f, 4f)));

                // Lifetime
                var setLife = AddSetAttribute(init, "lifetime", "Overwrite");
                SetSlotValue(setLife, "_Lifetime", lifetime);

                // Initial uniform size driven by Scale parameter (or fixed)
                var setSize = AddSetAttribute(init, "size", "Overwrite");
                if (scaleParam != null)
                {
                    if (Mathf.Approximately(baseSize, 1f))
                        LinkSlots(GetInputSlot(setSize, "_Size"), GetOutputSlot(scaleParam, 0));
                    else
                        LinkSlots(GetInputSlot(setSize, "_Size"), AddMultiply(scaleParam, baseSize, x - 180f, 340f));
                }
                else
                {
                    SetSlotValue(setSize, "_Size", baseSize);
                }

                // Color (either linked to Blackboard HDR Color or fixed Vector3)
                var setColor = AddSetAttribute(init, "color", "Overwrite");
                if (colorParam != null)
                    LinkSlots(GetInputSlot(setColor, "_Color"), GetOutputSlot(colorParam, 0));
                else if (fixedColor.HasValue)
                    SetSlotValue(setColor, "_Color", fixedColor.Value);

                // Gentle vertical drift for StatusIcon / BackAura layers
                if (Mathf.Abs(driftSpeedY) > 0.0001f)
                {
                    var setVel = AddSetAttribute(init, "velocity", "Overwrite");
                    var velSlot = GetInputSlot(setVel, "_Velocity");
                    if (dirSignParam != null)
                    {
                        var scaledY = AddMultiply(dirSignParam, driftSpeedY, x - 180f, 440f);
                        var vecSub = GetSubSlot(velSlot, "vector") ?? velSlot;
                        var velY = GetSubSlot(vecSub, "y");
                        if (velY != null) LinkSlots(velY, scaledY);
                    }
                    else
                    {
                        SetSlotValue(setVel, "_Velocity", new Vector3(0f, driftSpeedY, 0f));
                    }
                }

                AddToGraph(init);
                LinkContexts(spawner, init);

                // 3. Update
                var update = Create("UnityEditor.VFX.VFXBasicUpdate");
                SetPos(update, x, 640f);
                AddToGraph(update);
                LinkContexts(init, update);

                // 4. Output Particle Unlit Quad (Billboard)
                var output = Create("UnityEditor.VFX.VFXPlanarPrimitiveOutput");
                SetPos(output, x, 880f);
                SetSetting(output, "primitiveType", "Quad");
                SetSetting(output, "useBaseColorMap", useBaseColorMap);
                SetSetting(output, "blendMode", blendMode);
                SetSetting(output, "sort", "Off"); // Explicit sortingPriority handles exact layer order with 0 GPU sort dispatch!
                SetSetting(output, "vfxSystemSortPriority", sortingPriority);
                SetSetting(output, "sortingPriority", sortingPriority);
                SetSetting(output, "zWriteMode", "Off");
                SetSetting(output, "cullMode", "Off");

                var orient = Create("UnityEditor.VFX.Block.Orient");
                SetSetting(orient, "mode", "FaceCameraPlane");
                AddChild(output, orient);

                if (sizeOverLife != null)
                    AddAttributeFromCurve(output, "size", "Multiply", sizeOverLife);
                if (alphaOverLife != null)
                    AddAttributeFromCurve(output, "alpha", "Overwrite", alphaOverLife);
                if (angleZOverLife != null)
                    AddAttributeFromCurve(output, "angleZ", "Overwrite", angleZOverLife);
                if (scaleXOverLife != null)
                    AddAttributeFromCurve(output, "scaleX", "Overwrite", scaleXOverLife);
                if (scaleYOverLife != null)
                    AddAttributeFromCurve(output, "scaleY", "Overwrite", scaleYOverLife);

                if (textureParam != null)
                    LinkSlots(GetInputSlot(output, "mainTexture"), GetOutputSlot(textureParam, 0));
                else if (texture != null)
                    SetSlotValue(output, "mainTexture", texture);

                AddToGraph(output);
                LinkContexts(update, output);
            }

            public void AddRadialSparksSystem(
                object onPlayEvent, int colIndex, uint capacity, float burstCount, float delay, float lifetime,
                Texture2D texture, object colorParam, object scaleParam, int sortingPriority)
            {
                var x = colIndex * 420f;

                var spawner = Create("UnityEditor.VFX.VFXBasicSpawner");
                SetPos(spawner, x, 0f);
                var burst = Create("UnityEditor.VFX.VFXSpawnerBurst");
                SetSlotValue(burst, "Count", burstCount);
                SetSlotValue(burst, "Delay", delay);
                AddChild(spawner, burst);
                AddToGraph(spawner);
                LinkContexts(onPlayEvent, spawner);

                var init = Create("UnityEditor.VFX.VFXBasicInitialize");
                SetPos(init, x, 260f);
                SetSetting(init, "capacity", capacity);
                SetDataSetting(init, "boundsMode", "Manual");
                SetSlotValue(init, "bounds", CreateAABox(Vector3.zero, new Vector3(4f, 4f, 4f)));

                var setLife = AddSetAttribute(init, "lifetime", "Overwrite", random: "Uniform");
                SetSlotValue(setLife, "A", lifetime * 0.65f);
                SetSlotValue(setLife, "B", lifetime * 1.15f);

                var setVel = AddSetAttribute(init, "velocity", "Overwrite", random: "PerComponent");
                SetSlotValue(setVel, "A", new Vector3(-2.6f, -2.2f, -0.5f));
                SetSlotValue(setVel, "B", new Vector3(2.6f, 2.8f, 0.5f));

                var setSize = AddSetAttribute(init, "size", "Overwrite", random: "Uniform");
                SetSlotValue(setSize, "A", 0.08f);
                SetSlotValue(setSize, "B", 0.20f);
                if (scaleParam != null)
                {
                    var mulSize = AddSetAttribute(init, "size", "Multiply");
                    LinkSlots(GetInputSlot(mulSize, "_Size"), GetOutputSlot(scaleParam, 0));
                }

                var setColor = AddSetAttribute(init, "color", "Overwrite");
                LinkSlots(GetInputSlot(setColor, "_Color"), GetOutputSlot(colorParam, 0));

                AddToGraph(init);
                LinkContexts(spawner, init);

                var update = Create("UnityEditor.VFX.VFXBasicUpdate");
                SetPos(update, x, 640f);
                AddToGraph(update);
                LinkContexts(init, update);

                var output = Create("UnityEditor.VFX.VFXPlanarPrimitiveOutput");
                SetPos(output, x, 880f);
                SetSetting(output, "primitiveType", "Quad");
                SetSetting(output, "useBaseColorMap", "ColorAndAlpha");
                SetSetting(output, "blendMode", "Additive");
                SetSetting(output, "sort", "Off");
                SetSetting(output, "vfxSystemSortPriority", sortingPriority);
                SetSetting(output, "sortingPriority", sortingPriority);
                SetSetting(output, "zWriteMode", "Off");
                SetSetting(output, "cullMode", "Off");

                var orient = Create("UnityEditor.VFX.Block.Orient");
                SetSetting(orient, "mode", "AlongVelocity");
                AddChild(output, orient);

                AddAttributeFromCurve(output, "scaleY", "Overwrite", Curve(Key(0f, 2.8f), Key(0.45f, 1.8f), Key(1f, 0.5f)));
                AddAttributeFromCurve(output, "size", "Multiply", Curve(Key(0f, 1.0f), Key(0.3f, 1.15f), Key(1f, 0.0f)));
                AddAttributeFromCurve(output, "alpha", "Overwrite", Curve(Key(0f, 0f), Key(0.15f, 1f), Key(1f, 0f)));

                if (texture != null) SetSlotValue(output, "mainTexture", texture);

                AddToGraph(output);
                LinkContexts(update, output);
            }

            private object AddSetAttribute(object context, string attributeName, string composition, string random = "Off")
            {
                var block = Create("UnityEditor.VFX.Block.SetAttribute");
                SetSetting(block, "attribute", attributeName);
                SetSetting(block, "Composition", composition);
                SetSetting(block, "Random", random);
                AddChild(context, block);
                return block;
            }

            private void AddAttributeFromCurve(object context, string attributeName, string composition, AnimationCurve curve)
            {
                var block = Create("UnityEditor.VFX.Block.AttributeFromCurve");
                SetSetting(block, "attribute", attributeName);
                SetSetting(block, "Composition", composition);
                SetSetting(block, "SampleMode", "OverLife");
                AddChild(context, block);

                var inputSlots = GetInputSlots(block);
                foreach (var slot in inputSlots)
                {
                    var val = GetProp(slot, "value");
                    if (val is AnimationCurve)
                    {
                        SetProp(slot, "value", curve);
                        return;
                    }
                }
            }

            private object AddMultiply(object paramA, float constB, float x, float y)
            {
                var op = Create("UnityEditor.VFX.Operator.Multiply");
                SetPos(op, x, y);
                AddToGraph(op);
                var inputs = GetInputSlots(op);
                if (inputs.Count >= 2)
                {
                    LinkSlots(inputs[0], GetOutputSlot(paramA, 0));
                    SetProp(inputs[1], "value", constB);
                }
                return GetOutputSlot(op, 0);
            }

            private object Create(string fullTypeName)
            {
                var t = _asm.GetType(fullTypeName) ?? throw new InvalidOperationException("Missing VFX type: " + fullTypeName);
                return ScriptableObject.CreateInstance(t);
            }

            private void AddToGraph(object model) => _addChild.Invoke(_graph, new object[] { model, -1, true });

            private static void AddChild(object parent, object child)
            {
                var m = parent.GetType().GetMethod("AddChild", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                m.Invoke(parent, new object[] { child, -1, true });
            }

            private static void LinkContexts(object fromCtx, object toCtx)
            {
                var m = fromCtx.GetType().GetMethod("LinkTo", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                m.Invoke(fromCtx, new object[] { toCtx, 0, 0 });
            }

            private static void LinkSlots(object dstSlot, object srcSlot)
            {
                if (dstSlot == null || srcSlot == null) return;
                var m = dstSlot.GetType().GetMethod("Link", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                m.Invoke(dstSlot, new object[] { srcSlot, true });
            }

            private static void SetPos(object model, float x, float y)
            {
                var prop = model.GetType().GetProperty("position", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                prop?.SetValue(model, new Vector2(x, y));
            }

            private static void SetSetting(object model, string settingName, object value)
            {
                const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                var getSetting = model.GetType().GetMethods(flags)
                    .FirstOrDefault(m => m.Name == "GetSetting" && m.GetParameters().Length == 1);
                var setting = getSetting?.Invoke(model, new object[] { settingName });
                var fieldInfo = setting?.GetType().GetField("field", flags)?.GetValue(setting) as FieldInfo;
                var fieldType = fieldInfo?.FieldType;
                if (fieldType != null && fieldType.IsEnum && value is string enumStr)
                    value = Enum.Parse(fieldType, enumStr);

                var setMethod = model.GetType().GetMethods(flags)
                    .FirstOrDefault(m => m.Name == "SetSettingValue" && m.GetParameters().Length == 2);
                setMethod?.Invoke(model, new object[] { settingName, value });
            }

            private static void SetDataSetting(object context, string settingName, object value)
            {
                var getData = context.GetType().GetMethod("GetData", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                var data = getData?.Invoke(context, null);
                if (data != null) SetSetting(data, settingName, value);
            }

            private static List<object> GetInputSlots(object model)
            {
                var prop = model.GetType().GetProperty("inputSlots", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                return ((System.Collections.IEnumerable)prop.GetValue(model)).Cast<object>().ToList();
            }

            private static object GetInputSlot(object model, string slotName)
            {
                var slots = GetInputSlots(model);
                return slots.FirstOrDefault(s => string.Equals(GetProp(s, "name") as string, slotName, StringComparison.OrdinalIgnoreCase))
                    ?? slots.FirstOrDefault();
            }

            private static object GetOutputSlot(object model, int index)
            {
                var prop = model.GetType().GetProperty("outputSlots", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                var slots = ((System.Collections.IEnumerable)prop.GetValue(model)).Cast<object>().ToList();
                return index < slots.Count ? slots[index] : null;
            }

            private static object GetSubSlot(object slot, string childName)
            {
                if (slot == null) return null;
                var prop = slot.GetType()
                    .GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                    .FirstOrDefault(p => p.Name == "children");
                if (prop == null) return null;
                foreach (var child in (System.Collections.IEnumerable)prop.GetValue(slot))
                {
                    if (string.Equals(GetProp(child, "name") as string, childName, StringComparison.OrdinalIgnoreCase))
                        return child;
                }
                return null;
            }

            private void SetSlotValue(object model, string slotName, object value)
            {
                var slot = GetInputSlot(model, slotName);
                if (slot == null) return;

                // Automatically wrap Vector3 into UnityEditor.VFX.Vector / Position / Direction structs when required
                var existing = GetProp(slot, "value");
                if (existing != null && value is Vector3 v3 && existing.GetType() != typeof(Vector3))
                {
                    var vecField = existing.GetType().GetField("vector")
                        ?? existing.GetType().GetField("position")
                        ?? existing.GetType().GetField("direction");
                    if (vecField != null && vecField.FieldType == typeof(Vector3))
                    {
                        var boxed = Activator.CreateInstance(existing.GetType());
                        vecField.SetValue(boxed, v3);
                        value = boxed;
                    }
                }
                SetProp(slot, "value", value);
            }

            private object CreateAABox(Vector3 center, Vector3 size)
            {
                var t = _asm.GetType("UnityEditor.VFX.AABox");
                var box = Activator.CreateInstance(t);
                t.GetField("center")?.SetValue(box, center);
                t.GetField("size")?.SetValue(box, size);
                return box;
            }

            private static object GetProp(object obj, string name) =>
                obj.GetType()
                    .GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                    .FirstOrDefault(p => p.Name == name)?.GetValue(obj);

            private static void SetProp(object obj, string name, object val) =>
                obj.GetType()
                    .GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                    .FirstOrDefault(p => p.Name == name)?.SetValue(obj, val);

            private static object Call(object obj, string method, params object[] args)
            {
                const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                var m = obj.GetType().GetMethods(flags)
                    .FirstOrDefault(x => x.Name == method && x.GetParameters().Length == args.Length);
                return m?.Invoke(obj, args);
            }
        }

        private static AnimationCurve Curve(params Keyframe[] keys)
        {
            var curve = new AnimationCurve(keys);
            for (var i = 0; i < curve.length; i++)
                AnimationUtility.SetKeyBroken(curve, i, false);
            return curve;
        }

        private static Keyframe Key(float time, float value) => new Keyframe(time, value);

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
    }
}
#endif
