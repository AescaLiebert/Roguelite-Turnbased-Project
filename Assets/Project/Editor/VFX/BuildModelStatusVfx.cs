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
    /// Programmatically builds the Fighting Allstar Unity 6.7 VFX Graph Model Status Suite:
    ///   1. Debuff Immunity            — Persistent (subtle soft white model glow + small non-circular white arc wisps & tiny dots)
    ///   2. Additional Damage Immunity — Persistent (subtle soft purple model glow + small non-circular purple arc wisps & tiny dots)
    ///   3. Evade                      — Persistent (Enter = Loop: multi horizontal white anime speed-lines over dark-ink backdrop)
    ///   4. Resistance UP              — One-Shot Trigger (NO loop: white-gold ground circulation rings + outward spotlight ray burst)
    ///   5. Disable (Chain Lock)       — One-Shot Trigger (NO loop: chain snap-in burst + lock-slam + 3D chains & padlock hold/dissolve)
    /// </summary>
    public static partial class BuildModelStatusVfx
    {
        public const string ArtRoot = "Assets/Project/Art/VFX/ModelStatus";
        public const string MeshesDir = ArtRoot + "/Meshes";
        public const string TexturesDir = ArtRoot + "/Textures";
        public const string MaterialsDir = ArtRoot + "/Materials";
        public const string SoftGlowMatPath = MaterialsDir + "/M_ModelStatus_SoftGlow.mat";
        public const string PrefabsDir = "Assets/Project/Prefabs/VFX/ModelStatus";
        public const string CatalogAssetPath = "Assets/Project/Resources/ModelStatusVfxCatalog.asset";

        public const string VfxDebuffImmunityPath = ArtRoot + "/VFX_ModelStatus_DebuffImmunity.vfx";
        public const string VfxAddDamageImmunityPath = ArtRoot + "/VFX_ModelStatus_AdditionalDamageImmunity.vfx";
        public const string VfxEvadePath = ArtRoot + "/VFX_ModelStatus_Evade.vfx";
        public const string VfxResistanceUpPath = ArtRoot + "/VFX_ModelStatus_ResistanceUp.vfx";
        public const string VfxDisableChainPath = ArtRoot + "/VFX_ModelStatus_DisableChainLock.vfx";

        public const string MeshOrbitRibbonPath = MeshesDir + "/M_ModelVFX_OrbitRibbon.asset";
        public const string MeshSmallArcWispPath = MeshesDir + "/M_ModelVFX_SmallArcWisp.asset";
        public const string MeshGroundDiskPath = MeshesDir + "/M_ModelVFX_GroundDisk.asset";
        public const string MeshSpotlightConePath = MeshesDir + "/M_ModelVFX_SpotlightCone.asset";
        public const string MeshChainBandPath = MeshesDir + "/M_ModelVFX_ChainBand.asset";

        public const string TexWhiteRibbonPath = TexturesDir + "/T_ModelVFX_WhiteRibbon.png";
        public const string TexRadiantBurstPath = TexturesDir + "/T_ModelVFX_RadiantBurst.png";
        public const string TexSpeedLinePath = TexturesDir + "/T_ModelVFX_SpeedLine.png";
        public const string TexResistGroundRingPath = TexturesDir + "/T_ModelVFX_ResistGroundRing.png";
        public const string TexSpotlightRaysPath = TexturesDir + "/T_ModelVFX_SpotlightRays.png";
        public const string TexLockFlarePath = TexturesDir + "/T_ModelVFX_LockFlare.png";
        public const string TexChainLinksPath = TexturesDir + "/T_ModelVFX_ChainLinks.png";
        public const string TexPadlockPath = TexturesDir + "/T_ModelVFX_Padlock.png";

        [MenuItem("Tools/Fighting Allstar/VFX/Build Model Status VFX Graph Suite")]
        public static void BuildMenu() => Debug.Log(Build());

        public static string Build()
        {
            EnsureFolder(ArtRoot);
            EnsureFolder(MeshesDir);
            EnsureFolder(TexturesDir);
            EnsureFolder(MaterialsDir);
            EnsureFolder(PrefabsDir);
            EnsureFolder("Assets/Project/Resources");

            // 0. URP Fresnel Soft Model Rim Glow Material (stencil-guarded against multi-mesh stacking!)
            var softGlowMat = EnsureSoftModelGlowMaterial(SoftGlowMatPath);

            // 1. Procedural 3D meshes
            var meshSmallWisp = BuildSmallArcWispMesh(MeshSmallArcWispPath);
            var meshDisk = BuildGroundDiskMesh(MeshGroundDiskPath);
            var meshCone = BuildSpotlightConeMesh(MeshSpotlightConePath);
            var meshChain = BuildChainBandMesh(MeshChainBandPath);

            // 2. Linear (sRGB OFF) VFX masks + cel-shaded sRGB chain & padlock textures
            var texRibbon = GenerateWhiteRibbonTexture(TexWhiteRibbonPath);
            var texRadiant = GenerateRadiantBurstTexture(TexRadiantBurstPath);
            var texSpeedLine = GenerateSpeedLineTexture(TexSpeedLinePath);
            var texGroundRing = GenerateResistGroundRingTexture(TexResistGroundRingPath);
            var texSpotRays = GenerateSpotlightRaysTexture(TexSpotlightRaysPath);
            var texLockFlare = GenerateLockFlareTexture(TexLockFlarePath);
            var texChainLinks = GenerateChainLinksTexture(TexChainLinksPath);
            var texPadlock = GeneratePadlockTexture(TexPadlockPath);
            var texGlowOrb = AssetDatabase.LoadAssetAtPath<Texture2D>(BuildHeadStatusVfx.TexGlowOrbPath) ?? texRadiant;
            var texFlameFlipbook = GenerateAnimeFlameFlipbookTexture(TexAnimeFlameFlipbookPath);
            var texFlameCore = GenerateAnimeFlameCoreTexture(TexAnimeFlameCorePath);
            var texFlameGroundRing = GenerateFlameGroundRingTexture(TexFlameGroundRingPath);
            var texFlameEmber = GenerateFlameEmberTexture(TexFlameEmberPath);
            var texReviveWings = GenerateReviveWingsTexture(TexReviveWingsPath);
            var texRevivePillar = GenerateRevivePillarTexture(TexRevivePillarPath);

            // 3. Build all GPU-instanced Unity 6.7 VFX Graph assets
            var vfxImmunity = BuildImmunityGraph(VfxDebuffImmunityPath, meshSmallWisp, texRibbon, texRadiant, texGlowOrb,
                burstColor: new Vector3(1.85f, 1.88f, 2.00f),
                wispColorA: new Vector3(1.70f, 1.75f, 1.90f),
                wispColorB: new Vector3(1.55f, 1.62f, 1.80f),
                sparkColor: new Vector3(1.85f, 1.90f, 2.05f));

            var vfxAddDmgImmunity = BuildImmunityGraph(VfxAddDamageImmunityPath, meshSmallWisp, texRibbon, texRadiant, texGlowOrb,
                burstColor: new Vector3(1.65f, 0.72f, 2.40f),
                wispColorA: new Vector3(1.65f, 0.72f, 2.35f),
                wispColorB: new Vector3(1.38f, 0.52f, 2.15f),
                sparkColor: new Vector3(1.85f, 0.90f, 2.55f));

            var vfxEvade = BuildEvadeGraph(VfxEvadePath, texSpeedLine);
            var vfxResist = BuildResistanceUpGraph(VfxResistanceUpPath, meshDisk, meshCone, texGroundRing, texSpotRays, texGlowOrb);
            var vfxDisable = BuildDisableChainLockGraph(VfxDisableChainPath, meshChain, texChainLinks, texPadlock, texLockFlare, texGlowOrb);
            var vfxIgnite = BuildIgniteGraph(VfxIgnitePath, meshDisk, texFlameFlipbook, texFlameCore, texFlameGroundRing, texFlameEmber);
            var vfxReviveWings = BuildReviveWingsGraph(VfxReviveWingsPath, meshDisk, texReviveWings, texRevivePillar, texFlameGroundRing, texFlameEmber);

            // 4. Create Prefabs & wire Resources/ModelStatusVfxCatalog.asset
            var presets = new List<ModelStatusVfxPreset>
            {
                CreatePreset(ActorVisualEffectKind.DebuffImmunity, "Debuff Immunity", "PF_ModelStatus_DebuffImmunity",
                    vfxImmunity, isOneShot: false, triggerDuration: 0.90f, enterDuration: 0.34f, exitTail: 0.35f, scaleMul: 1.0f,
                    enableModelGlow: true, modelGlowColor: new Color(1.00f, 0.98f, 0.90f, 1f), modelGlowAlpha: 0.44f),

                CreatePreset(ActorVisualEffectKind.AdditionalDamageImmunity, "Additional Damage Immunity", "PF_ModelStatus_AdditionalDamageImmunity",
                    vfxAddDmgImmunity, isOneShot: false, triggerDuration: 0.90f, enterDuration: 0.34f, exitTail: 0.35f, scaleMul: 1.0f,
                    enableModelGlow: true, modelGlowColor: new Color(0.68f, 0.26f, 1.00f, 1f), modelGlowAlpha: 0.50f),

                CreatePreset(ActorVisualEffectKind.Evade, "Evade", "PF_ModelStatus_Evade",
                    vfxEvade, isOneShot: false, triggerDuration: 0.90f, enterDuration: 0.25f, exitTail: 0.30f, scaleMul: 1.0f,
                    enableModelGlow: false, modelGlowColor: Color.white, modelGlowAlpha: 0f),

                CreatePreset(ActorVisualEffectKind.ResistanceUp, "Resistance UP", "PF_ModelStatus_ResistanceUp",
                    vfxResist, isOneShot: true, triggerDuration: 0.88f, enterDuration: 0.88f, exitTail: 0.25f, scaleMul: 1.0f,
                    enableModelGlow: false, modelGlowColor: Color.white, modelGlowAlpha: 0f),

                CreatePreset(ActorVisualEffectKind.CardDisable, "Disable (Chain Lock)", "PF_ModelStatus_DisableChainLock",
                    vfxDisable, isOneShot: true, triggerDuration: 0.96f, enterDuration: 0.96f, exitTail: 0.25f, scaleMul: 1.0f,
                    enableModelGlow: false, modelGlowColor: Color.white, modelGlowAlpha: 0f),

                // Normal Burning / Ignite — Blazing Anime Fire (Pyro HDR + Dark Char Soot Ink)
                CreatePreset(ActorVisualEffectKind.Ignite, "Ignite / Burning", "PF_ModelStatus_Ignite",
                    vfxIgnite, isOneShot: false, triggerDuration: 0.90f, enterDuration: 0.36f, exitTail: 0.35f, scaleMul: 1.0f,
                    enableModelGlow: false, modelGlowColor: Color.white, modelGlowAlpha: 0f,
                    overridePalette: true,
                    coreColor: new Color(2.65f, 2.25f, 0.85f, 1f),
                    midColor:  new Color(1.80f, 0.56f, 0.06f, 1f),
                    rimColor:  new Color(1.08f, 0.12f, 0.02f, 1f),
                    inkColor:  new Color(0.09f, 0.02f, 0.01f, 1f)),

                // Evil Flame (Orochi Chris) — Identical VFX Graph recolored to Purple Flames!
                CreatePreset(ActorVisualEffectKind.EvilFlame, "Evil Flame", "PF_ModelStatus_EvilFlame",
                    vfxIgnite, isOneShot: false, triggerDuration: 0.90f, enterDuration: 0.36f, exitTail: 0.35f, scaleMul: 1.0f,
                    enableModelGlow: false, modelGlowColor: Color.white, modelGlowAlpha: 0f,
                    overridePalette: true,
                    coreColor: new Color(2.65f, 1.72f, 3.00f, 1f),
                    midColor:  new Color(1.42f, 0.22f, 2.25f, 1f),
                    rimColor:  new Color(0.62f, 0.06f, 1.25f, 1f),
                    inkColor:  new Color(0.07f, 0.015f, 0.14f, 1f)),

                // Orochi / Aura Revive — One-Shot Golden-Yellow Feathered Anime Wings (NO loop!)
                CreatePreset(ActorVisualEffectKind.ReviveWings, "Revive (Golden Wings)", "PF_ModelStatus_ReviveWings",
                    vfxReviveWings, isOneShot: true, triggerDuration: 1.15f, enterDuration: 1.15f, exitTail: 0.25f, scaleMul: 1.0f,
                    enableModelGlow: false, modelGlowColor: Color.white, modelGlowAlpha: 0f,
                    overridePalette: true,
                    coreColor: new Color(2.95f, 2.55f, 1.15f, 1f),
                    midColor:  new Color(2.15f, 1.58f, 0.10f, 1f),
                    rimColor:  new Color(1.38f, 0.68f, 0.03f, 1f),
                    inkColor:  new Color(0.14f, 0.06f, 0.01f, 1f))
            };

            var catalog = AssetDatabase.LoadAssetAtPath<ModelStatusVfxCatalog>(CatalogAssetPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<ModelStatusVfxCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogAssetPath);
            }
            catalog.softModelGlowMaterial = softGlowMat;
            catalog.presets = presets;
            EditorUtility.SetDirty(catalog);
            ModelStatusVfxCatalog.ClearCache();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return "Model Status VFX Graph Suite built cleanly (7 VFX Graphs + 8 Prefabs + URP Fresnel Glow + Catalog).";
        }

        private static Material EnsureSoftModelGlowMaterial(string assetPath)
        {
            var shader = Shader.Find("FightingAllstar/VFX/ModelStatusSoftGlow")
                ?? throw new InvalidOperationException("Missing shader: FightingAllstar/VFX/ModelStatusSoftGlow");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(shader) { name = "M_ModelStatus_SoftGlow" };
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
            mat.SetColor("_BaseColor", new Color(1.0f, 0.98f, 0.90f, 1f));
            mat.SetFloat("_Alpha", 0.44f);
            mat.SetFloat("_FresnelPower", 2.6f);
            mat.SetFloat("_RimStrength", 0.85f);
            mat.SetFloat("_CoreStrength", 0.05f);
            mat.SetFloat("_NormalPush", 0.004f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static ModelStatusVfxPreset CreatePreset(
            ActorVisualEffectKind kind, string title, string prefabName,
            VisualEffectAsset vfxAsset, bool isOneShot, float triggerDuration, float enterDuration, float exitTail,
            float scaleMul, bool enableModelGlow, Color modelGlowColor, float modelGlowAlpha,
            bool overridePalette = false, Color? coreColor = null, Color? midColor = null, Color? rimColor = null, Color? inkColor = null)
        {
            var preset = new ModelStatusVfxPreset
            {
                kind = kind,
                displayTitle = title,
                vfxAsset = vfxAsset,
                isOneShotTrigger = isOneShot,
                triggerDuration = triggerDuration,
                enterDuration = enterDuration,
                exitTailDuration = exitTail,
                scaleMultiplier = scaleMul,
                intensity = 1.0f,
                enableModelGlow = enableModelGlow,
                modelGlowColor = modelGlowColor,
                modelGlowAlpha = modelGlowAlpha,
                overridePalette = overridePalette,
                coreColor = coreColor ?? new Color(2.65f, 2.25f, 0.85f, 1f),
                midColor = midColor ?? new Color(1.80f, 0.56f, 0.06f, 1f),
                rimColor = rimColor ?? new Color(1.08f, 0.12f, 0.02f, 1f),
                inkColor = inkColor ?? new Color(0.09f, 0.02f, 0.01f, 1f)
            };

            var prefabPath = PrefabsDir + "/" + prefabName + ".prefab";
            var go = new GameObject(prefabName);
            try
            {
                var vfx = go.AddComponent<VisualEffect>();
                vfx.initialEventName = "OnEnter";
                vfx.visualEffectAsset = vfxAsset;
                if (overridePalette)
                {
                    if (vfx.HasVector4(AnimeVfxIds.CoreColor)) vfx.SetVector4(AnimeVfxIds.CoreColor, preset.coreColor);
                    if (vfx.HasVector4(AnimeVfxIds.MidColor)) vfx.SetVector4(AnimeVfxIds.MidColor, preset.midColor);
                    if (vfx.HasVector4(AnimeVfxIds.RimColor)) vfx.SetVector4(AnimeVfxIds.RimColor, preset.rimColor);
                    if (vfx.HasVector4(AnimeVfxIds.InkColor)) vfx.SetVector4(AnimeVfxIds.InkColor, preset.inkColor);
                }
                var ctrl = go.AddComponent<AnimeVfxController>();
                ctrl.tier = AnimeVfxTier.StatusIdle;
                ctrl.visualEffect = vfx;
                ctrl.autoApplyElementOnEnable = false;
                ctrl.baseScale = scaleMul;
                ctrl.gameplayRadius = 0.85f;
                preset.prefab = PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
            return preset;
        }

        // ====================================================================
        // 1 & 2. Debuff Immunity (White) & Additional Damage Immunity (Purple)
        // Subtle, non-circular slender arc wisps + tiny spark pearls + soft model glow
        // ====================================================================

        private static VisualEffectAsset BuildImmunityGraph(
            string assetPath, Mesh meshSmallWisp, Texture2D texRibbon, Texture2D texRadiant, Texture2D texOrb,
            Vector3 burstColor, Vector3 wispColorA, Vector3 wispColorB, Vector3 sparkColor)
        {
            return BuildGraph(assetPath, "OnEnter", h =>
            {
                var pScale = h.AddParam("Scale", typeof(float), 1.0f, -420, 0);
                var pRadius = h.AddParam("Radius", typeof(float), 0.65f, -420, 80);
                var pHeight = h.AddParam("Height", typeof(float), 2.0f, -420, 160);
                var pIntensity = h.AddParam("Intensity", typeof(float), 1.0f, -420, 240);
                var pSeed = h.AddParam("Seed", typeof(uint), 1u, -420, 320);
                _ = pRadius; _ = pHeight; _ = pIntensity; _ = pSeed;

                var onEnter = h.AddEvent("OnEnter", 0, -260);
                var onLoop = h.AddEvent("OnLoop", 260, -260);
                var onExit = h.AddEvent("OnExit", 520, -260);

                // System 1 [ENTER]: Restrained subtle center radiant flash (0.00-0.28s)
                h.AddQuadSystem(
                    new[] { onEnter }, onExit, col: 0, capacity: 2, isBurst: true, countOrRate: 1f, delay: 0f, lifetime: 0.28f,
                    texture: texRadiant, blendMode: "AlphaPremultiplied", sortingPriority: 22,
                    posMin: new Vector3(0f, 1.02f, 0f), posMax: new Vector3(0f, 1.02f, 0f),
                    velMin: Vector3.zero, velMax: Vector3.zero,
                    color: burstColor, scaleParam: pScale, sizeMin: 1.0f, sizeMax: 1.0f,
                    orientMode: "FaceCameraPlane",
                    sizeOverLife: Curve(Key(0f, 0.30f), Key(0.28f, 1.38f), Key(0.65f, 1.52f), Key(1f, 0.95f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.16f, 0.62f), Key(0.55f, 0.45f), Key(1f, 0f)),
                    angleZOverLife: Curve(Key(0f, 0f), Key(1f, 24f)),
                    scaleXOverLife: null, scaleYOverLife: null);

                // System 2 [ENTER]: Small delicate spark pearls bursting gently outward (8 dots, 0.00-0.36s)
                h.AddQuadSystem(
                    new[] { onEnter }, onExit, col: 1, capacity: 10, isBurst: true, countOrRate: 8f, delay: 0.02f, lifetime: 0.36f,
                    texture: texOrb, blendMode: "AlphaPremultiplied", sortingPriority: 24,
                    posMin: new Vector3(-0.25f, 0.72f, -0.25f), posMax: new Vector3(0.25f, 1.35f, 0.25f),
                    velMin: new Vector3(-1.8f, -0.8f, -1.6f), velMax: new Vector3(1.8f, 1.6f, 1.6f),
                    color: sparkColor, scaleParam: pScale, sizeMin: 0.06f, sizeMax: 0.13f,
                    orientMode: "FaceCameraPlane",
                    sizeOverLife: Curve(Key(0f, 0.4f), Key(0.22f, 1.0f), Key(1f, 0.05f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.16f, 0.85f), Key(0.70f, 0.68f), Key(1f, 0f)),
                    angleZOverLife: null, scaleXOverLife: null, scaleYOverLife: null);

                // System 3 [ENTER + LOOP]: Small Non-Circular Slender Arc Wisp A (lower-mid body, ~115 deg, NEVER connects circularly!)
                h.AddMeshSystem(
                    new[] { onEnter, onLoop }, onExit, col: 2, capacity: 3, isBurst: false, countOrRate: 0.72f, delay: 0f, lifetime: 1.35f,
                    mesh: meshSmallWisp, texture: texRibbon, blendMode: "AlphaPremultiplied", sortingPriority: 16,
                    pos: new Vector3(0f, 0.76f, 0f),
                    angleMin: new Vector3(26f, 0f, 20f), angleMax: new Vector3(26f, 360f, 20f),
                    angVelY: 165f,
                    color: wispColorA, scaleParam: pScale, baseScale: 1.02f,
                    sizeOverLife: Curve(Key(0f, 0.90f), Key(0.30f, 1.02f), Key(0.80f, 0.98f), Key(1f, 0.88f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.20f, 0.84f), Key(0.74f, 0.78f), Key(1f, 0f)),
                    scaleXOverLife: null, scaleYOverLife: null, scaleZOverLife: null, zTest: "LEqual");

                // System 4 [ENTER + LOOP]: Small Non-Circular Slender Arc Wisp B (upper-mid body, staggered counter-orbit!)
                h.AddMeshSystem(
                    new[] { onEnter, onLoop }, onExit, col: 3, capacity: 3, isBurst: false, countOrRate: 0.62f, delay: 0.35f, lifetime: 1.40f,
                    mesh: meshSmallWisp, texture: texRibbon, blendMode: "AlphaPremultiplied", sortingPriority: 18,
                    pos: new Vector3(0f, 1.18f, 0f),
                    angleMin: new Vector3(-22f, 120f, -22f), angleMax: new Vector3(-22f, 480f, -22f),
                    angVelY: -145f,
                    color: wispColorB, scaleParam: pScale, baseScale: 0.94f,
                    sizeOverLife: Curve(Key(0f, 0.88f), Key(0.30f, 1.00f), Key(0.80f, 0.96f), Key(1f, 0.86f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.20f, 0.76f), Key(0.74f, 0.70f), Key(1f, 0f)),
                    scaleXOverLife: null, scaleYOverLife: null, scaleZOverLife: null, zTest: "LEqual");

                // System 5 [ENTER + LOOP]: Sparse Tiny Floating Light Dots around perimeter (Ref image!)
                h.AddQuadSystem(
                    new[] { onEnter, onLoop }, onExit, col: 4, capacity: 8, isBurst: false, countOrRate: 5.5f, delay: 0f, lifetime: 0.85f,
                    texture: texOrb, blendMode: "AlphaPremultiplied", sortingPriority: 20,
                    posMin: new Vector3(-0.84f, 0.35f, -0.72f), posMax: new Vector3(0.84f, 1.48f, 0.72f),
                    velMin: new Vector3(-0.22f, 0.12f, -0.22f), velMax: new Vector3(0.22f, 0.42f, 0.22f),
                    color: sparkColor, scaleParam: pScale, sizeMin: 0.08f, sizeMax: 0.15f,
                    orientMode: "FaceCameraPlane",
                    sizeOverLife: Curve(Key(0f, 0.3f), Key(0.25f, 1.0f), Key(0.75f, 0.85f), Key(1f, 0.0f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.20f, 0.88f), Key(0.72f, 0.78f), Key(1f, 0f)),
                    angleZOverLife: null, scaleXOverLife: null, scaleYOverLife: null);
            });
        }

        // ====================================================================
        // 2. Evade — Multi Horizontal White Speed-Lines + Black Backdrop (Enter = Loop)
        // ====================================================================

        private static VisualEffectAsset BuildEvadeGraph(string assetPath, Texture2D texSpeedLine)
        {
            return BuildGraph(assetPath, "OnEnter", h =>
            {
                var pScale = h.AddParam("Scale", typeof(float), 1.0f, -420, 0);
                var pRadius = h.AddParam("Radius", typeof(float), 0.65f, -420, 80);
                var pHeight = h.AddParam("Height", typeof(float), 2.0f, -420, 160);
                var pIntensity = h.AddParam("Intensity", typeof(float), 1.0f, -420, 240);
                var pSeed = h.AddParam("Seed", typeof(uint), 1u, -420, 320);
                _ = pRadius; _ = pHeight; _ = pIntensity; _ = pSeed;

                var onEnter = h.AddEvent("OnEnter", 0, -260);
                var onLoop = h.AddEvent("OnLoop", 260, -260);
                var onExit = h.AddEvent("OnExit", 520, -260);

                // System 1 [ENTER + LOOP]: Dark-Ink Horizontal Backdrop Speed-Streaks (daylight anchor!)
                h.AddQuadSystem(
                    new[] { onEnter, onLoop }, onExit, col: 0, capacity: 22, isBurst: false, countOrRate: 24f, delay: 0f, lifetime: 0.34f,
                    texture: texSpeedLine, blendMode: "Alpha", sortingPriority: 8,
                    posMin: new Vector3(-0.78f, 0.20f, -0.46f), posMax: new Vector3(0.78f, 1.82f, 0.32f),
                    velMin: new Vector3(-2.8f, -0.04f, 0f), velMax: new Vector3(2.8f, 0.04f, 0f),
                    color: new Vector3(0.03f, 0.04f, 0.07f), scaleParam: pScale, sizeMin: 0.90f, sizeMax: 1.40f,
                    orientMode: "FaceCameraPlane",
                    sizeOverLife: Curve(Key(0f, 0.72f), Key(0.25f, 1.04f), Key(1f, 0.90f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.18f, 0.68f), Key(0.68f, 0.56f), Key(1f, 0f)),
                    angleZOverLife: null,
                    scaleXOverLife: Curve(Key(0f, 1.35f), Key(0.35f, 2.15f), Key(1f, 2.50f)),
                    scaleYOverLife: Curve(Key(0f, 0.12f), Key(0.50f, 0.095f), Key(1f, 0.045f)));

                // System 2 [ENTER + LOOP]: Multi-White Razor Horizontal Speed-Lines flashing ACROSS front & sides (Ref Image 3!)
                h.AddQuadSystem(
                    new[] { onEnter, onLoop }, onExit, col: 1, capacity: 36, isBurst: false, countOrRate: 42f, delay: 0f, lifetime: 0.26f,
                    texture: texSpeedLine, blendMode: "AlphaPremultiplied", sortingPriority: 18,
                    posMin: new Vector3(-0.72f, 0.20f, -0.66f), posMax: new Vector3(0.72f, 1.86f, 0.25f),
                    velMin: new Vector3(-4.0f, -0.03f, 0f), velMax: new Vector3(4.0f, 0.03f, 0f),
                    color: new Vector3(2.40f, 2.45f, 2.65f), scaleParam: pScale, sizeMin: 0.68f, sizeMax: 1.38f,
                    orientMode: "FaceCameraPlane",
                    sizeOverLife: Curve(Key(0f, 0.75f), Key(0.22f, 1.08f), Key(1f, 0.95f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.14f, 1.00f), Key(0.62f, 0.92f), Key(1f, 0f)),
                    angleZOverLife: null,
                    scaleXOverLife: Curve(Key(0f, 1.05f), Key(0.30f, 2.05f), Key(1f, 2.55f)),
                    scaleYOverLife: Curve(Key(0f, 0.060f), Key(0.45f, 0.044f), Key(1f, 0.020f)));

                // System 3 [ENTER + LOOP]: Fine Crisp Pure-White Afterimage Glint Needles in front of torso
                h.AddQuadSystem(
                    new[] { onEnter, onLoop }, onExit, col: 2, capacity: 18, isBurst: false, countOrRate: 22f, delay: 0f, lifetime: 0.20f,
                    texture: texSpeedLine, blendMode: "Additive", sortingPriority: 24,
                    posMin: new Vector3(-0.55f, 0.30f, -0.72f), posMax: new Vector3(0.55f, 1.72f, -0.40f),
                    velMin: new Vector3(-4.8f, 0f, 0f), velMax: new Vector3(4.8f, 0f, 0f),
                    color: new Vector3(2.6f, 2.7f, 3.0f), scaleParam: pScale, sizeMin: 0.55f, sizeMax: 1.15f,
                    orientMode: "FaceCameraPlane",
                    sizeOverLife: Curve(Key(0f, 0.8f), Key(1f, 1.1f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.15f, 0.95f), Key(1f, 0f)),
                    angleZOverLife: null,
                    scaleXOverLife: Curve(Key(0f, 1.25f), Key(1f, 2.45f)),
                    scaleYOverLife: Curve(Key(0f, 0.032f), Key(1f, 0.014f)));
            });
        }

        // ====================================================================
        // 4. Resistance UP — Pure One-Shot Trigger (NO Loop!)
        // White-gold ground circulation rings + outward spotlight ray burst
        // ====================================================================

        private static VisualEffectAsset BuildResistanceUpGraph(
            string assetPath, Mesh meshDisk, Mesh meshCone, Texture2D texGroundRing, Texture2D texSpotRays, Texture2D texOrb)
        {
            return BuildGraph(assetPath, "OnEnter", h =>
            {
                var pScale = h.AddParam("Scale", typeof(float), 1.0f, -420, 0);
                var pRadius = h.AddParam("Radius", typeof(float), 0.65f, -420, 80);
                var pHeight = h.AddParam("Height", typeof(float), 2.0f, -420, 160);
                var pIntensity = h.AddParam("Intensity", typeof(float), 1.0f, -420, 240);
                var pSeed = h.AddParam("Seed", typeof(uint), 1u, -420, 320);
                _ = pRadius; _ = pHeight; _ = pIntensity; _ = pSeed;

                var onEnter = h.AddEvent("OnEnter", 0, -260);
                var onPlay = h.AddEvent("OnPlay", 260, -260);
                var onExit = h.AddEvent("OnExit", 520, -260);
                var triggers = new[] { onEnter, onPlay };

                // System 1 [ONE-SHOT]: Outward Spotlight Ray Burst Cone blasting open around stance (0.00-0.68s)
                h.AddMeshSystem(
                    triggers, onExit, col: 0, capacity: 2, isBurst: true, countOrRate: 1f, delay: 0f, lifetime: 0.68f,
                    mesh: meshCone, texture: texSpotRays, blendMode: "AlphaPremultiplied", sortingPriority: 20,
                    pos: new Vector3(0f, 0.04f, 0f),
                    angleMin: Vector3.zero, angleMax: Vector3.zero, angVelY: 72f,
                    color: new Vector3(1.95f, 1.82f, 1.32f), scaleParam: pScale, baseScale: 1.0f,
                    sizeOverLife: Curve(Key(0f, 1.0f), Key(1f, 1.0f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.14f, 0.72f), Key(0.55f, 0.48f), Key(1f, 0f)),
                    scaleXOverLife: Curve(Key(0f, 0.55f), Key(0.28f, 1.28f), Key(1f, 1.68f)),
                    scaleYOverLife: Curve(Key(0f, 0.65f), Key(0.28f, 1.18f), Key(1f, 1.38f)),
                    scaleZOverLife: Curve(Key(0f, 0.55f), Key(0.28f, 1.28f), Key(1f, 1.68f)),
                    zTest: "LEqual");

                // System 2 [ONE-SHOT]: Inner Warm White-Gold Ground Circulation Ring spinning around stance (0.00-0.78s)
                h.AddMeshSystem(
                    triggers, onExit, col: 1, capacity: 2, isBurst: true, countOrRate: 1f, delay: 0f, lifetime: 0.78f,
                    mesh: meshDisk, texture: texGroundRing, blendMode: "AlphaPremultiplied", sortingPriority: 6,
                    pos: new Vector3(0f, 0.04f, 0f),
                    angleMin: Vector3.zero, angleMax: Vector3.zero, angVelY: 135f,
                    color: new Vector3(1.90f, 1.68f, 1.08f), scaleParam: pScale, baseScale: 1.40f,
                    sizeOverLife: Curve(Key(0f, 0.65f), Key(0.22f, 1.02f), Key(0.75f, 1.08f), Key(1f, 1.18f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.14f, 0.90f), Key(0.68f, 0.76f), Key(1f, 0f)),
                    scaleXOverLife: null, scaleYOverLife: null, scaleZOverLife: null, zTest: "LEqual");

                // System 3 [ONE-SHOT]: Outer Crisp Pure-White Counter-Rotating Ground Ring expanding outward (0.02-0.80s)
                h.AddMeshSystem(
                    triggers, onExit, col: 2, capacity: 2, isBurst: true, countOrRate: 1f, delay: 0.02f, lifetime: 0.78f,
                    mesh: meshDisk, texture: texGroundRing, blendMode: "AlphaPremultiplied", sortingPriority: 8,
                    pos: new Vector3(0f, 0.055f, 0f),
                    angleMin: Vector3.zero, angleMax: Vector3.zero, angVelY: -105f,
                    color: new Vector3(2.10f, 2.12f, 2.20f), scaleParam: pScale, baseScale: 1.56f,
                    sizeOverLife: Curve(Key(0f, 0.55f), Key(0.25f, 1.05f), Key(0.75f, 1.14f), Key(1f, 1.28f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.15f, 0.80f), Key(0.68f, 0.62f), Key(1f, 0f)),
                    scaleXOverLife: null, scaleYOverLife: null, scaleZOverLife: null, zTest: "LEqual");

                // System 4 [ONE-SHOT]: Rising White-Gold Light Spark Motes burst ascending inside the spotlight (12 motes, 0.02-0.78s)
                h.AddQuadSystem(
                    triggers, onExit, col: 3, capacity: 14, isBurst: true, countOrRate: 12f, delay: 0.02f, lifetime: 0.76f,
                    texture: texOrb, blendMode: "AlphaPremultiplied", sortingPriority: 22,
                    posMin: new Vector3(-0.85f, 0.06f, -0.85f), posMax: new Vector3(0.85f, 0.45f, 0.85f),
                    velMin: new Vector3(-0.22f, 1.35f, -0.22f), velMax: new Vector3(0.22f, 2.35f, 0.22f),
                    color: new Vector3(2.30f, 2.18f, 1.55f), scaleParam: pScale, sizeMin: 0.08f, sizeMax: 0.16f,
                    orientMode: "FaceCameraPlane",
                    sizeOverLife: Curve(Key(0f, 0.4f), Key(0.25f, 1.0f), Key(1f, 0.05f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.16f, 0.92f), Key(0.72f, 0.65f), Key(1f, 0f)),
                    angleZOverLife: null, scaleXOverLife: null, scaleYOverLife: Curve(Key(0f, 1.8f), Key(1f, 2.4f)));
            });
        }

        // ====================================================================
        // 5. Disable (General Chain Lock) — Pure One-Shot Trigger (NO Loop!)
        // Chain whip snap-in + lock-slam cross-flare + 3D chain wrap & padlock hold -> dissolve
        // ====================================================================

        private static VisualEffectAsset BuildDisableChainLockGraph(
            string assetPath, Mesh meshChain, Texture2D texChain, Texture2D texPadlock, Texture2D texLockFlare, Texture2D texOrb)
        {
            return BuildGraph(assetPath, "OnEnter", h =>
            {
                var pScale = h.AddParam("Scale", typeof(float), 1.0f, -420, 0);
                var pRadius = h.AddParam("Radius", typeof(float), 0.65f, -420, 80);
                var pHeight = h.AddParam("Height", typeof(float), 2.0f, -420, 160);
                var pIntensity = h.AddParam("Intensity", typeof(float), 1.0f, -420, 240);
                var pSeed = h.AddParam("Seed", typeof(uint), 1u, -420, 320);
                _ = pRadius; _ = pHeight; _ = pIntensity; _ = pSeed;

                var onEnter = h.AddEvent("OnEnter", 0, -260);
                var onPlay = h.AddEvent("OnPlay", 260, -260);
                var onExit = h.AddEvent("OnExit", 520, -260);
                var triggers = new[] { onEnter, onPlay };

                // System 1 [ONE-SHOT]: Upper Diagonal 3D Chain Band whips tightly inward & locks (0.00-0.88s)
                h.AddMeshSystem(
                    triggers, onExit, col: 0, capacity: 2, isBurst: true, countOrRate: 1f, delay: 0f, lifetime: 0.88f,
                    mesh: meshChain, texture: texChain, blendMode: "Alpha", sortingPriority: 14,
                    pos: new Vector3(0f, 1.12f, 0f),
                    angleMin: new Vector3(22f, 0f, 14f), angleMax: new Vector3(22f, 0f, 14f), angVelY: 18f,
                    color: new Vector3(1.0f, 1.0f, 1.0f), scaleParam: pScale, baseScale: 1.00f,
                    sizeOverLife: Curve(Key(0f, 1.75f), Key(0.18f, 0.96f), Key(0.28f, 1.02f), Key(0.76f, 1.00f), Key(1f, 1.08f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.10f, 1.0f), Key(0.78f, 1.0f), Key(1f, 0f)),
                    scaleXOverLife: null, scaleYOverLife: null, scaleZOverLife: null, zTest: "LEqual");

                // System 2 [ONE-SHOT]: Counter-Diagonal Cross-Wrap 3D Chain Band whips inward & locks (0.02-0.88s)
                h.AddMeshSystem(
                    triggers, onExit, col: 1, capacity: 2, isBurst: true, countOrRate: 1f, delay: 0.02f, lifetime: 0.86f,
                    mesh: meshChain, texture: texChain, blendMode: "Alpha", sortingPriority: 15,
                    pos: new Vector3(0f, 0.96f, 0f),
                    angleMin: new Vector3(-22f, 40f, -15f), angleMax: new Vector3(-22f, 40f, -15f), angVelY: -18f,
                    color: new Vector3(1.0f, 1.0f, 1.0f), scaleParam: pScale, baseScale: 1.03f,
                    sizeOverLife: Curve(Key(0f, 1.75f), Key(0.18f, 0.96f), Key(0.28f, 1.02f), Key(0.76f, 1.00f), Key(1f, 1.08f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.10f, 1.0f), Key(0.78f, 1.0f), Key(1f, 0f)),
                    scaleXOverLife: null, scaleYOverLife: null, scaleZOverLife: null, zTest: "LEqual");

                // System 3 [ONE-SHOT]: Horizontal Lower Waist 3D Chain Band wraps & locks (0.04-0.88s)
                h.AddMeshSystem(
                    triggers, onExit, col: 2, capacity: 2, isBurst: true, countOrRate: 1f, delay: 0.04f, lifetime: 0.84f,
                    mesh: meshChain, texture: texChain, blendMode: "Alpha", sortingPriority: 16,
                    pos: new Vector3(0f, 0.78f, 0f),
                    angleMin: new Vector3(5f, 80f, -4f), angleMax: new Vector3(5f, 80f, -4f), angVelY: 12f,
                    color: new Vector3(0.95f, 0.95f, 1.0f), scaleParam: pScale, baseScale: 0.98f,
                    sizeOverLife: Curve(Key(0f, 1.65f), Key(0.18f, 0.96f), Key(0.28f, 1.02f), Key(0.76f, 1.00f), Key(1f, 1.08f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.10f, 1.0f), Key(0.78f, 1.0f), Key(1f, 0f)),
                    scaleXOverLife: null, scaleYOverLife: null, scaleZOverLife: null, zTest: "LEqual");

                // System 4 [ONE-SHOT]: Lock-Slam Cross-Flare Burst right where padlock snaps shut (0.12-0.34s)
                h.AddQuadSystem(
                    triggers, onExit, col: 3, capacity: 2, isBurst: true, countOrRate: 1f, delay: 0.12f, lifetime: 0.22f,
                    texture: texLockFlare, blendMode: "AlphaPremultiplied", sortingPriority: 30,
                    posMin: new Vector3(0f, 1.02f, -0.78f), posMax: new Vector3(0f, 1.02f, -0.78f),
                    velMin: Vector3.zero, velMax: Vector3.zero,
                    color: new Vector3(2.4f, 1.85f, 2.95f), scaleParam: pScale, sizeMin: 1.0f, sizeMax: 1.0f,
                    orientMode: "FaceCameraPlane",
                    sizeOverLife: Curve(Key(0f, 0.25f), Key(0.32f, 1.85f), Key(1f, 1.15f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.18f, 1.0f), Key(0.60f, 0.88f), Key(1f, 0f)),
                    angleZOverLife: Curve(Key(0f, -15f), Key(1f, 12f)),
                    scaleXOverLife: null, scaleYOverLife: null);

                // System 5 [ONE-SHOT]: Metallic & Arcane Violet Lock-Slam Sparks (14 sparks, 0.12-0.46s)
                h.AddQuadSystem(
                    triggers, onExit, col: 4, capacity: 16, isBurst: true, countOrRate: 14f, delay: 0.12f, lifetime: 0.34f,
                    texture: texOrb, blendMode: "AlphaPremultiplied", sortingPriority: 28,
                    posMin: new Vector3(-0.18f, 0.90f, -0.75f), posMax: new Vector3(0.18f, 1.15f, -0.55f),
                    velMin: new Vector3(-2.8f, -1.5f, -1.2f), velMax: new Vector3(2.8f, 2.2f, 0.8f),
                    color: new Vector3(2.15f, 1.55f, 2.85f), scaleParam: pScale, sizeMin: 0.08f, sizeMax: 0.17f,
                    orientMode: "AlongVelocity",
                    sizeOverLife: Curve(Key(0f, 1.0f), Key(1f, 0.05f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.15f, 1.0f), Key(1f, 0f)),
                    angleZOverLife: null, scaleXOverLife: null, scaleYOverLife: Curve(Key(0f, 2.6f), Key(1f, 0.8f)));

                // System 6 [ONE-SHOT]: Front-Centered Ornate Cel-Shaded Padlock slams shut, holds, & dissolves (0.12-0.90s)
                h.AddQuadSystem(
                    triggers, onExit, col: 5, capacity: 2, isBurst: true, countOrRate: 1f, delay: 0.12f, lifetime: 0.78f,
                    texture: texPadlock, blendMode: "Alpha", sortingPriority: 24,
                    posMin: new Vector3(0f, 1.00f, -0.82f), posMax: new Vector3(0f, 1.00f, -0.82f),
                    velMin: Vector3.zero, velMax: Vector3.zero,
                    color: new Vector3(1.0f, 1.0f, 1.0f), scaleParam: pScale, sizeMin: 0.72f, sizeMax: 0.72f,
                    orientMode: "FaceCameraPlane",
                    sizeOverLife: Curve(Key(0f, 1.32f), Key(0.14f, 0.94f), Key(0.24f, 1.03f), Key(0.76f, 1.00f), Key(1f, 0.82f)),
                    alphaOverLife: Curve(Key(0f, 0f), Key(0.08f, 1.0f), Key(0.78f, 1.0f), Key(1f, 0f)),
                    angleZOverLife: Curve(Key(0f, -7f), Key(0.12f, 5f), Key(0.24f, 0f), Key(1f, 0f)),
                    scaleXOverLife: null, scaleYOverLife: null);
            });
        }

        // ====================================================================
        // Unified Unity 6.7 VFX Graph Construction Infrastructure
        // ====================================================================

        private static VisualEffectAsset BuildGraph(string assetPath, string initialEventName, Action<VfxGraphBuilder> buildAction)
        {
            var vfxAsm = Assembly.Load("Unity.VisualEffectGraph.Editor")
                ?? throw new InvalidOperationException("Unity.VisualEffectGraph.Editor assembly not loaded.");

            var fullPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", assetPath));
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));

            var utilType = vfxAsm.GetType("UnityEditor.VisualEffectAssetEditorUtility");
            var createMethod = utilType?.GetMethod("CreateNewAsset", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            var asset = (VisualEffectAsset)createMethod.Invoke(null, new object[] { assetPath });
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

            var childrenProp = graph.GetType()
                .GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .FirstOrDefault(p => p.Name == "children");
            var removeChild = graph.GetType().GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .FirstOrDefault(m => m.Name == "RemoveChild" && m.GetParameters().Length == 1);
            foreach (var c in ((System.Collections.IEnumerable)childrenProp.GetValue(graph)).Cast<object>().ToList())
                removeChild.Invoke(graph, new[] { c });

            var builder = new VfxGraphBuilder(vfxAsm, graph);
            buildAction(builder);

            // Configure Automatic GPU Instancing + CullNone (idle pooled instances are SetActive(false))
            var so = new SerializedObject((UnityEngine.Object)resource);
            var infos = so.FindProperty("m_Infos");
            if (infos != null)
            {
                var initEvt = infos.FindPropertyRelative("m_InitialEventName");
                if (initEvt != null) initEvt.stringValue = initialEventName;
                var instMode = infos.FindPropertyRelative("m_InstancingMode");
                if (instMode != null) instMode.intValue = 0;
                var instCap = infos.FindPropertyRelative("m_InstancingCapacity");
                if (instCap != null) instCap.intValue = 32;
                var culling = infos.FindPropertyRelative("m_CullingFlags");
                if (culling != null) culling.intValue = 0; // CullNone for rock-solid off-camera teamwide sync
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            var sanitize = graph.GetType().GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .FirstOrDefault(m => m.Name == "SanitizeGraph" && m.GetParameters().Length == 0);
            sanitize?.Invoke(graph, null);
            var dirty = graph.GetType().GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .FirstOrDefault(m => m.Name == "SetExpressionGraphDirty" && m.GetParameters().Length == 1);
            dirty?.Invoke(graph, new object[] { true });
            var compile = graph.GetType().GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .FirstOrDefault(m => m.Name == "CompileAndUpdateAsset" && m.GetParameters().Length == 1);
            compile?.Invoke(graph, new object[] { asset });
            writeSubAssetsMethod?.Invoke(null, new object[] { resource });

            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<VisualEffectAsset>(assetPath);
        }

        private struct TorusSpawnConfig
        {
            public float CenterY;
            public float MajorRadius;
            public float MinorRadius;
        }

        private sealed class VfxGraphBuilder
        {
            private readonly Assembly _asm;
            private readonly object _graph;
            private readonly MethodInfo _addChild;

            public VfxGraphBuilder(Assembly asm, object graph)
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

            public void AddQuadSystem(
                object[] startEvents, object stopEvent, int col, uint capacity,
                bool isBurst, float countOrRate, float delay, float lifetime,
                Texture2D texture, string blendMode, int sortingPriority,
                Vector3 posMin, Vector3 posMax, Vector3 velMin, Vector3 velMax,
                Vector3 color, object scaleParam, float sizeMin, float sizeMax,
                string orientMode,
                AnimationCurve sizeOverLife, AnimationCurve alphaOverLife,
                AnimationCurve angleZOverLife, AnimationCurve scaleXOverLife, AnimationCurve scaleYOverLife,
                object colorParam = null, TorusSpawnConfig? torusRing = null,
                Vector2? flipbookSize = null, float flipbookRate = 0f)
            {
                var x = col * 420f;
                var spawner = CreateSpawner(startEvents, stopEvent, x, isBurst, countOrRate, delay);

                var init = Create("UnityEditor.VFX.VFXBasicInitialize");
                SetPos(init, x, 260f);
                SetSetting(init, "capacity", capacity);
                SetDataSetting(init, "boundsMode", "Manual");
                SetSlotValue(init, "bounds", CreateAABox(new Vector3(0f, 1.1f, 0f), new Vector3(5f, 4.5f, 5f)));

                var setLife = AddSetAttribute(init, "lifetime", "Overwrite");
                SetSlotValue(setLife, "_Lifetime", lifetime);

                if (torusRing.HasValue)
                {
                    AddPositionTorusBlock(init, torusRing.Value);
                }
                else if (posMin == posMax)
                {
                    if (posMin != Vector3.zero)
                    {
                        var setPos = AddSetAttribute(init, "position", "Overwrite");
                        SetSlotValue(setPos, "_Position", posMin);
                    }
                }
                else
                {
                    var setPos = AddSetAttribute(init, "position", "Overwrite", random: "PerComponent");
                    SetSlotValue(setPos, "A", posMin);
                    SetSlotValue(setPos, "B", posMax);
                }

                if (flipbookSize.HasValue)
                {
                    var totalFrames = Mathf.Max(1f, flipbookSize.Value.x * flipbookSize.Value.y);
                    var setTexIdx = AddSetAttribute(init, "texIndex", "Overwrite", random: "Uniform");
                    SetSlotValue(setTexIdx, "A", 0f);
                    SetSlotValue(setTexIdx, "B", totalFrames - 0.01f);
                }

                if (velMin != Vector3.zero || velMax != Vector3.zero)
                {
                    if (velMin == velMax)
                    {
                        var setVel = AddSetAttribute(init, "velocity", "Overwrite");
                        SetSlotValue(setVel, "_Velocity", velMin);
                    }
                    else
                    {
                        var setVel = AddSetAttribute(init, "velocity", "Overwrite", random: "PerComponent");
                        SetSlotValue(setVel, "A", velMin);
                        SetSlotValue(setVel, "B", velMax);
                    }
                }

                if (Mathf.Approximately(sizeMin, sizeMax))
                {
                    var setSize = AddSetAttribute(init, "size", "Overwrite");
                    if (scaleParam != null)
                        LinkSlots(GetInputSlot(setSize, "_Size"), Mathf.Approximately(sizeMin, 1f)
                            ? GetOutputSlot(scaleParam, 0) : AddMultiply(scaleParam, sizeMin, x - 180f, 340f));
                    else
                        SetSlotValue(setSize, "_Size", sizeMin);
                }
                else
                {
                    var setSize = AddSetAttribute(init, "size", "Overwrite", random: "Uniform");
                    SetSlotValue(setSize, "A", sizeMin);
                    SetSlotValue(setSize, "B", sizeMax);
                    if (scaleParam != null)
                    {
                        var mulSize = AddSetAttribute(init, "size", "Multiply");
                        LinkSlots(GetInputSlot(mulSize, "_Size"), GetOutputSlot(scaleParam, 0));
                    }
                }

                var setColor = AddSetAttribute(init, "color", "Overwrite");
                if (colorParam != null) LinkSlots(GetInputSlot(setColor, "_Color"), GetOutputSlot(colorParam, 0));
                else SetSlotValue(setColor, "_Color", color);

                AddToGraph(init);
                LinkContexts(spawner, init);

                var update = Create("UnityEditor.VFX.VFXBasicUpdate");
                SetPos(update, x, 640f);
                if (flipbookSize.HasValue && flipbookRate > 0f)
                {
                    var fb = Create("UnityEditor.VFX.Block.FlipbookPlay");
                    SetSetting(fb, "mode", "FrameRate");
                    SetSetting(fb, "frameRateMode", "Constant");
                    SetSlotValue(fb, "FrameRate", flipbookRate);
                    AddChild(update, fb);
                }
                AddToGraph(update);
                LinkContexts(init, update);

                var output = Create("UnityEditor.VFX.VFXPlanarPrimitiveOutput");
                SetPos(output, x, 880f);
                SetSetting(output, "primitiveType", "Quad");
                SetSetting(output, "useBaseColorMap", "ColorAndAlpha");
                SetSetting(output, "blendMode", blendMode);
                SetSetting(output, "sort", "Off");
                SetSetting(output, "vfxSystemSortPriority", sortingPriority);
                SetSetting(output, "sortingPriority", sortingPriority);
                SetSetting(output, "zWriteMode", "Off");
                SetSetting(output, "cullMode", "Off");
                if (flipbookSize.HasValue)
                {
                    SetSetting(output, "uvMode", "Flipbook");
                    SetSetting(output, "flipbookBlendFrames", false);
                    SetSlotValue(output, "flipBookSize", flipbookSize.Value);
                }

                var orient = Create("UnityEditor.VFX.Block.Orient");
                SetSetting(orient, "mode", orientMode);
                AddChild(output, orient);

                if (sizeOverLife != null) AddAttributeFromCurve(output, "size", "Multiply", sizeOverLife);
                if (alphaOverLife != null) AddAttributeFromCurve(output, "alpha", "Overwrite", alphaOverLife);
                if (angleZOverLife != null) AddAttributeFromCurve(output, "angleZ", "Overwrite", angleZOverLife);
                if (scaleXOverLife != null) AddAttributeFromCurve(output, "scaleX", "Overwrite", scaleXOverLife);
                if (scaleYOverLife != null) AddAttributeFromCurve(output, "scaleY", "Overwrite", scaleYOverLife);
                if (texture != null) SetSlotValue(output, "mainTexture", texture);

                AddToGraph(output);
                LinkContexts(update, output);
            }

            public void AddMeshSystem(
                object[] startEvents, object stopEvent, int col, uint capacity,
                bool isBurst, float countOrRate, float delay, float lifetime,
                Mesh mesh, Texture2D texture, string blendMode, int sortingPriority,
                Vector3 pos, Vector3 angleMin, Vector3 angleMax, float angVelY,
                Vector3 color, object scaleParam, float baseScale,
                AnimationCurve sizeOverLife, AnimationCurve alphaOverLife,
                AnimationCurve scaleXOverLife, AnimationCurve scaleYOverLife, AnimationCurve scaleZOverLife,
                string zTest = "LEqual", object colorParam = null)
            {
                var x = col * 420f;
                var spawner = CreateSpawner(startEvents, stopEvent, x, isBurst, countOrRate, delay);

                var init = Create("UnityEditor.VFX.VFXBasicInitialize");
                SetPos(init, x, 260f);
                SetSetting(init, "capacity", capacity);
                SetDataSetting(init, "boundsMode", "Manual");
                SetSlotValue(init, "bounds", CreateAABox(new Vector3(0f, 1.1f, 0f), new Vector3(5f, 4.5f, 5f)));

                var setLife = AddSetAttribute(init, "lifetime", "Overwrite");
                SetSlotValue(setLife, "_Lifetime", lifetime);

                if (pos != Vector3.zero)
                {
                    var setPos = AddSetAttribute(init, "position", "Overwrite");
                    SetSlotValue(setPos, "_Position", pos);
                }

                // Initial 3D orientation (AngleX / AngleY / AngleZ)
                if (!Mathf.Approximately(angleMin.x, 0f) || !Mathf.Approximately(angleMax.x, 0f))
                {
                    var ax = AddSetAttribute(init, "angleX", "Overwrite", Mathf.Approximately(angleMin.x, angleMax.x) ? "Off" : "Uniform");
                    if (Mathf.Approximately(angleMin.x, angleMax.x)) SetSlotValue(ax, "_AngleX", angleMin.x);
                    else { SetSlotValue(ax, "A", angleMin.x); SetSlotValue(ax, "B", angleMax.x); }
                }
                if (!Mathf.Approximately(angleMin.y, 0f) || !Mathf.Approximately(angleMax.y, 0f))
                {
                    var ay = AddSetAttribute(init, "angleY", "Overwrite", Mathf.Approximately(angleMin.y, angleMax.y) ? "Off" : "Uniform");
                    if (Mathf.Approximately(angleMin.y, angleMax.y)) SetSlotValue(ay, "_AngleY", angleMin.y);
                    else { SetSlotValue(ay, "A", angleMin.y); SetSlotValue(ay, "B", angleMax.y); }
                }
                if (!Mathf.Approximately(angleMin.z, 0f) || !Mathf.Approximately(angleMax.z, 0f))
                {
                    var az = AddSetAttribute(init, "angleZ", "Overwrite", Mathf.Approximately(angleMin.z, angleMax.z) ? "Off" : "Uniform");
                    if (Mathf.Approximately(angleMin.z, angleMax.z)) SetSlotValue(az, "_AngleZ", angleMin.z);
                    else { SetSlotValue(az, "A", angleMin.z); SetSlotValue(az, "B", angleMax.z); }
                }
                if (!Mathf.Approximately(angVelY, 0f))
                {
                    var avy = AddSetAttribute(init, "angularVelocityY", "Overwrite");
                    SetSlotValue(avy, "_AngularVelocityY", angVelY);
                }

                var setSize = AddSetAttribute(init, "size", "Overwrite");
                if (scaleParam != null)
                    LinkSlots(GetInputSlot(setSize, "_Size"), Mathf.Approximately(baseScale, 1f)
                        ? GetOutputSlot(scaleParam, 0) : AddMultiply(scaleParam, baseScale, x - 180f, 340f));
                else
                    SetSlotValue(setSize, "_Size", baseScale);

                var setColor = AddSetAttribute(init, "color", "Overwrite");
                if (colorParam != null) LinkSlots(GetInputSlot(setColor, "_Color"), GetOutputSlot(colorParam, 0));
                else SetSlotValue(setColor, "_Color", color);

                AddToGraph(init);
                LinkContexts(spawner, init);

                var update = Create("UnityEditor.VFX.VFXBasicUpdate");
                SetPos(update, x, 640f);
                AddToGraph(update);
                LinkContexts(init, update);

                var output = Create("UnityEditor.VFX.VFXMeshOutput");
                SetPos(output, x, 880f);
                SetSetting(output, "useBaseColorMap", "ColorAndAlpha");
                SetSetting(output, "blendMode", blendMode);
                SetSetting(output, "sort", "Off");
                SetSetting(output, "indirectDraw", true);
                SetSetting(output, "vfxSystemSortPriority", sortingPriority);
                SetSetting(output, "sortingPriority", sortingPriority);
                SetSetting(output, "zWriteMode", "Off");
                SetSetting(output, "zTestMode", zTest);
                SetSetting(output, "cullMode", "Off");

                if (sizeOverLife != null) AddAttributeFromCurve(output, "size", "Multiply", sizeOverLife);
                if (alphaOverLife != null) AddAttributeFromCurve(output, "alpha", "Overwrite", alphaOverLife);
                if (scaleXOverLife != null) AddAttributeFromCurve(output, "scaleX", "Overwrite", scaleXOverLife);
                if (scaleYOverLife != null) AddAttributeFromCurve(output, "scaleY", "Overwrite", scaleYOverLife);
                if (scaleZOverLife != null) AddAttributeFromCurve(output, "scaleZ", "Overwrite", scaleZOverLife);
                if (mesh != null) SetSlotValue(output, "mesh", mesh);
                if (texture != null) SetSlotValue(output, "mainTexture", texture);

                AddToGraph(output);
                LinkContexts(update, output);
            }

            private void AddPositionTorusBlock(object initContext, TorusSpawnConfig cfg)
            {
                var posBlock = Create("UnityEditor.VFX.Block.PositionShape");
                SetSetting(posBlock, "type", "Torus");
                SetSetting(posBlock, "positionMode", "Volume");
                SetSetting(posBlock, "spawnMode", "Random");
                AddChild(initContext, posBlock);

                var arcTorusSlot = GetInputSlot(posBlock, "arcTorus");
                var existing = arcTorusSlot != null ? GetProp(arcTorusSlot, "value") : null;
                if (existing != null)
                {
                    var arcTorusType = existing.GetType();
                    var torusField = arcTorusType.GetField("torus");
                    var arcField = arcTorusType.GetField("arc");
                    if (torusField != null)
                    {
                        var torusVal = torusField.GetValue(existing);
                        var torusType = torusVal.GetType();
                        torusType.GetField("majorRadius")?.SetValue(torusVal, cfg.MajorRadius);
                        torusType.GetField("minorRadius")?.SetValue(torusVal, cfg.MinorRadius);

                        var trField = torusType.GetField("transform");
                        if (trField != null)
                        {
                            var trVal = trField.GetValue(torusVal);
                            var trType = trVal.GetType();
                            trType.GetField("position")?.SetValue(trVal, new Vector3(0f, cfg.CenterY, 0f));
                            // Default VFX Torus lies in XY; rotate +90 on X to lay flat in XZ ground plane!
                            trType.GetField("angles")?.SetValue(trVal, new Vector3(90f, 0f, 0f));
                            trType.GetField("scale")?.SetValue(trVal, Vector3.one);
                            trField.SetValue(torusVal, trVal);
                        }
                        torusField.SetValue(existing, torusVal);
                    }
                    arcField?.SetValue(existing, Mathf.PI * 2f);
                    SetProp(arcTorusSlot, "value", existing);
                }
            }

            private object CreateSpawner(object[] startEvents, object stopEvent, float x, bool isBurst, float countOrRate, float delay)
            {
                var spawner = Create("UnityEditor.VFX.VFXBasicSpawner");
                SetPos(spawner, x, 0f);
                if (isBurst)
                {
                    var burst = Create("UnityEditor.VFX.VFXSpawnerBurst");
                    SetSlotValue(burst, "Count", countOrRate);
                    SetSlotValue(burst, "Delay", delay);
                    AddChild(spawner, burst);
                }
                else
                {
                    // Immediate 1-particle initial burst + continuous constant rate so Loop appears at t=0 with zero blank ramp!
                    var initialBurst = Create("UnityEditor.VFX.VFXSpawnerBurst");
                    SetSlotValue(initialBurst, "Count", Mathf.Max(1f, Mathf.Min(4f, Mathf.Round(countOrRate * 0.25f))));
                    SetSlotValue(initialBurst, "Delay", delay);
                    AddChild(spawner, initialBurst);

                    var rate = Create("UnityEditor.VFX.VFXSpawnerConstantRate");
                    SetSlotValue(rate, "Rate", countOrRate);
                    AddChild(spawner, rate);
                }
                AddToGraph(spawner);
                if (startEvents != null)
                    foreach (var evt in startEvents)
                        if (evt != null) LinkContexts(evt, spawner, 0, 0);
                if (stopEvent != null)
                    LinkContexts(stopEvent, spawner, 0, 1);
                return spawner;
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
                foreach (var slot in GetInputSlots(block))
                    if (GetProp(slot, "value") is AnimationCurve) { SetProp(slot, "value", curve); return; }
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

            private static void LinkContexts(object fromCtx, object toCtx, int fromSlot = 0, int toSlot = 0)
            {
                var m = fromCtx.GetType().GetMethod("LinkTo", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                m.Invoke(fromCtx, new object[] { toCtx, fromSlot, toSlot });
            }

            private static void LinkSlots(object dstSlot, object srcSlot)
            {
                if (dstSlot == null || srcSlot == null) return;
                var m = dstSlot.GetType().GetMethod("Link", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                m.Invoke(dstSlot, new object[] { srcSlot, true });
            }

            private static void SetPos(object model, float x, float y) =>
                SetProp(model, "position", new Vector2(x, y));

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

            private static List<object> GetInputSlots(object model) =>
                ((System.Collections.IEnumerable)GetProp(model, "inputSlots")).Cast<object>().ToList();

            private static object GetInputSlot(object model, string slotName)
            {
                var slots = GetInputSlots(model);
                return slots.FirstOrDefault(s => string.Equals(GetProp(s, "name") as string, slotName, StringComparison.OrdinalIgnoreCase))
                    ?? slots.FirstOrDefault();
            }

            private static object GetOutputSlot(object model, int index)
            {
                var slots = ((System.Collections.IEnumerable)GetProp(model, "outputSlots")).Cast<object>().ToList();
                return index < slots.Count ? slots[index] : null;
            }

            private void SetSlotValue(object model, string slotName, object value)
            {
                var slot = GetInputSlot(model, slotName);
                if (slot == null) return;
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
                else if (existing != null && value is Vector2 v2 && existing.GetType() != typeof(Vector2))
                {
                    var fx = existing.GetType().GetField("x");
                    var fy = existing.GetType().GetField("y");
                    if (fx != null && fy != null && fx.FieldType == typeof(int) && fy.FieldType == typeof(int))
                    {
                        var boxed = Activator.CreateInstance(existing.GetType());
                        fx.SetValue(boxed, Mathf.RoundToInt(v2.x));
                        fy.SetValue(boxed, Mathf.RoundToInt(v2.y));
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
                obj.GetType().GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                    .FirstOrDefault(p => p.Name == name)?.GetValue(obj);

            private static void SetProp(object obj, string name, object val) =>
                obj.GetType().GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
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
