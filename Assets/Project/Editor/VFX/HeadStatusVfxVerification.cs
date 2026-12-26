#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Presentation.Combat;
using FightingAllstar.Presentation.VFX;
using UnityEditor;
using UnityEngine;
using UnityEngine.VFX;

namespace FightingAllstar.EditorTools.VFX
{
    /// <summary>
    /// End-to-end verification for the Unity 6.7 VFX Graph Head Status Burst Suite:
    ///   1. Rebuilds VFX_HeadStatus_Burst.vfx, 5 anime StatusIcons, 5 Linear flare textures, 2 SFX WAVs, 5 Prefabs, and HeadStatusVfxCatalog
    ///   2. Verifies ActorVisualEffectRules mappings for all 5 requested categories:
    ///        - Basic Stat Increase (BasicStats / AllStats / ATK+DEF+HP)
    ///        - Damage Dealt / Reduce Damage Taken
    ///        - Attack-Related (ATK / Pierce / Crit Chance / Crit Damage)
    ///        - Defense-Related (DEF / Resistance / Crit Res / Crit Def / Block Chance / Block Power)
    ///        - HP-Related (HP / Regen / Recovery / Lifesteal)
    ///   3. Verifies Linear (sRGB OFF) flare textures, AudioClip imports, VFX Graph Blackboard API & GPU Instancing
    ///   4. Renders Dual-Backdrop (Daylight TeyvatGrassland + Dark OsakaNight) Contact Sheets:
    ///        - head-status-attack-6beat-strip.png (0.08s | 0.18s | 0.26s | 0.31s | 0.37s | 0.54s | 1.10s)
    ///        - head-status-5categories-dual-strip.png (BasicStat | DamageMod | Attack | Defense | Health)
    /// </summary>
    public static class HeadStatusVfxVerification
    {
        private static int _checks;
        private static string OutputDir => Path.GetFullPath(Path.Combine(Application.dataPath, "../Artifacts/HeadStatusVfx"));

        [MenuItem("Tools/Fighting Allstar/VFX/Build & Verify Head Status VFX")]
        public static void Run()
        {
            Directory.CreateDirectory(OutputDir);
            _checks = 0;

            try
            {
                var buildMsg = BuildHeadStatusVfx.Build();
                Check(!string.IsNullOrEmpty(buildMsg), "Head Status VFX Suite built");

                VerifyAssetsAndCatalog();
                VerifyMappingRules();
                if (Application.isPlaying)
                    StartPlayModeContactSheetCapture();
                else
                    VerifyGpuInstancingBatchInfo();

                var summary = "PASS: " + _checks + " Head Status VFX Graph checks passed.\n" +
                    "VFX Asset: " + BuildHeadStatusVfx.VfxAssetPath + "\n" +
                    "Catalog: " + BuildHeadStatusVfx.CatalogAssetPath + "\n" +
                    "6-Beat Strip: Artifacts/HeadStatusVfx/head-status-attack-6beat-strip.png\n" +
                    "5-Category Showcase: Artifacts/HeadStatusVfx/head-status-5categories-dual-strip.png\n";
                File.WriteAllText(Path.Combine(OutputDir, "checks.txt"), summary);
                Debug.Log(summary);
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(OutputDir, "checks.txt"), "FAIL after " + _checks + " checks:\n" + ex);
                Debug.LogException(ex);
                throw;
            }
        }

        private static void VerifyAssetsAndCatalog()
        {
            var catalog = HeadStatusVfxCatalog.Load();
            Check(catalog != null, "Resources/HeadStatusVfxCatalog loads cleanly");
            Check(catalog.headStatusVfxAsset != null, "VFX_HeadStatus_Burst VisualEffectAsset exists");
            var sfx = SFXLibrary.Load();
            Check(sfx != null && sfx.headStatusBuffBurst.HasClip && sfx.headStatusBuffBurst.FirstClip.length > 0.4f, "Buff burst SFX AudioClip imported in SFXLibrary");
            Check(sfx != null && sfx.headStatusDebuffBurst.HasClip && sfx.headStatusDebuffBurst.FirstClip.length > 0.4f, "Debuff burst SFX AudioClip imported in SFXLibrary");

            // Check Linear (sRGB OFF) on all burst flare textures
            foreach (var texPath in new[]
            {
                BuildHeadStatusVfx.TexRingSwirlPath,
                BuildHeadStatusVfx.TexGlowOrbPath,
                BuildHeadStatusVfx.TexAnamorphicPath,
                BuildHeadStatusVfx.TexRayFlarePath,
                BuildHeadStatusVfx.TexSlashGlintPath
            })
            {
                var imp = AssetImporter.GetAtPath(texPath) as TextureImporter;
                Check(imp != null && !imp.sRGBTexture, "Burst texture is Linear (sRGB OFF): " + Path.GetFileName(texPath));
            }

            // Verify all 5 hero buff categories have presets, crisp icons, and prefabs
            var heroKinds = new[]
            {
                ActorVisualEffectKind.BasicStatIncrease,
                ActorVisualEffectKind.DamageModifyIncrease,
                ActorVisualEffectKind.AttackIncrease,
                ActorVisualEffectKind.DefenseIncrease,
                ActorVisualEffectKind.HealthIncrease
            };
            foreach (var kind in heroKinds)
            {
                var preset = catalog.FindPreset(kind);
                Check(preset != null && preset.iconTexture != null && preset.prefab != null,
                    "Preset, icon, and prefab exist for " + kind);
                var vfx = preset.prefab.GetComponent<VisualEffect>();
                Check(vfx != null && vfx.visualEffectAsset == catalog.headStatusVfxAsset,
                    "Prefab shares unified GPU-instanced VFX_HeadStatus_Burst asset: " + kind);
                Check(vfx.HasVector4(AnimeVfxIds.CoreColor) && vfx.HasVector4(AnimeVfxIds.MidColor) &&
                      vfx.HasVector4(AnimeVfxIds.RimColor) && vfx.HasTexture(HeadStatusVfxIds.IconTexture) &&
                      vfx.HasFloat(AnimeVfxIds.Scale),
                    "Prefab exposes Standard VFX Graph Blackboard contract: " + kind);
            }
        }

        private static void VerifyMappingRules()
        {
            // 1. Basic Stat Increase
            CheckGrant(new StatModifierDefinition { Target = ModifierTarget.StatBundle, Bundle = StatBundleKind.BasicStats, Amount = 1500 },
                ActorVisualEffectKind.BasicStatIncrease, "BasicStats bundle -> BasicStatIncrease");
            CheckGrant(new StatModifierDefinition { Target = ModifierTarget.StatBundle, Bundle = StatBundleKind.AllStats, Amount = 1000 },
                ActorVisualEffectKind.BasicStatIncrease, "AllStats bundle -> BasicStatIncrease");

            // 2. Damage Dealt / Reduce Damage Taken
            CheckGrant(new StatModifierDefinition { Target = ModifierTarget.DamageDealt, Amount = 2000 },
                ActorVisualEffectKind.DamageModifyIncrease, "DamageDealt+ -> DamageModifyIncrease");
            CheckGrant(new StatModifierDefinition { Target = ModifierTarget.FinalDamageReduction, Amount = 2500 },
                ActorVisualEffectKind.DamageModifyIncrease, "FinalDamageReduction+ -> DamageModifyIncrease");
            CheckGrant(new StatModifierDefinition { Target = ModifierTarget.DamageTaken, Amount = -2000 },
                ActorVisualEffectKind.DamageModifyIncrease, "DamageTaken- -> DamageModifyIncrease");

            // 3. Attack-Related (ATK / Pierce / CR / CD)
            foreach (var stat in new[] { StatId.Attack, StatId.Pierce, StatId.CritChance, StatId.CritDamage })
                CheckGrant(new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = stat, Operation = ModifierOperation.PercentagePoints, Amount = 2000 },
                    ActorVisualEffectKind.AttackIncrease, stat + "+ -> AttackIncrease");

            // 4. Defense-Related (DEF / RES / Crit Res / Crit Def / Block Chance / Block Power)
            foreach (var stat in new[] { StatId.Defense, StatId.Resistance, StatId.CritResistance, StatId.CritDefense, StatId.BlockChance, StatId.BlockPower })
                CheckGrant(new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = stat, Operation = ModifierOperation.PercentagePoints, Amount = 2000 },
                    ActorVisualEffectKind.DefenseIncrease, stat + "+ -> DefenseIncrease");

            // 5. HP-Related (MaxHealth / Regen / Recovery / Lifesteal + HpRelated bundle)
            foreach (var stat in new[] { StatId.MaxHealth, StatId.Regeneration, StatId.Recovery, StatId.LifeSteal })
                CheckGrant(new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = stat, Operation = ModifierOperation.PercentagePoints, Amount = 2000 },
                    ActorVisualEffectKind.HealthIncrease, stat + "+ -> HealthIncrease");
            CheckGrant(new StatModifierDefinition { Target = ModifierTarget.StatBundle, Bundle = StatBundleKind.HpRelated, Operation = ModifierOperation.PercentOfBase, Amount = 1500 },
                ActorVisualEffectKind.HealthIncrease, "HpRelated bundle -> HealthIncrease");

            // 6. Verify Self-Buff Visibility While Execution Persistent Effects Are Hidden + Teamwide World-Scale Alignment
            VerifySelfAndTeamwideBehavior();
        }

        private static void VerifySelfAndTeamwideBehavior()
        {
            var actors = new List<GameObject>();
            try
            {
                var scales = new[] { 0.85f, 1.0f, 1.35f };
                var xPositions = new[] { -2.2f, 0f, 2.2f };
                for (var i = 0; i < 3; i++)
                {
                    var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    go.name = "TeamAlly_" + i;
                    go.transform.position = new Vector3(xPositions[i], 1.0f, 0f);
                    go.transform.localScale = Vector3.one * scales[i];
                    var ave = go.AddComponent<ActorVisualEffect>();
                    // Simulate caster (ally 0) having persistent effects hidden during skill execution!
                    if (i == 0) ave.SetHidden(true);
                    ave.Play(ActorVisualEffectKind.HealthIncrease);
                    Check(ave.ActiveGrantCount == 1, "Ally " + i + " (hidden=" + (i == 0) + ") plays HealthIncrease cleanly");
                    var container = GameObject.Find("AVE HeadBursts " + go.name);
                    Check(container != null && container.transform.localScale == Vector3.one,
                        "Ally " + i + " burst container keeps uniform world scale (1,1,1) despite fighter scale " + scales[i]);
                    var burstObj = container.transform.Find("AVE HealthIncrease");
                    Check(burstObj != null && burstObj.gameObject.activeInHierarchy,
                        "Ally " + i + " HealthIncrease burst GameObject is active even when execution persistent effects are hidden");
                    Check(Mathf.Abs(burstObj.position.x - xPositions[i]) < 0.05f,
                        "Ally " + i + " HealthIncrease burst centered horizontally over fighter");
                    actors.Add(go);
                }
            }
            finally
            {
                foreach (var go in actors)
                {
                    if (go == null) continue;
                    var container = GameObject.Find("AVE HeadBursts " + go.name);
                    if (container != null) UnityEngine.Object.DestroyImmediate(container);
                    UnityEngine.Object.DestroyImmediate(go);
                }
            }
        }

        private static void CheckGrant(StatModifierDefinition mod, ActorVisualEffectKind expected, string label)
        {
            var inst = new StatusInstance
            {
                InstanceId = "test." + label,
                RecipeId = "status.test." + label,
                StackCount = 1,
                Recipe = new StatusRecipeDefinition
                {
                    Id = "status.test." + label,
                    Polarity = StatusPolarity.Buff,
                    Modifiers = new List<StatModifierDefinition> { mod }
                }
            };
            var effects = ActorVisualEffectRules.GrantedEffects(inst);
            Check(effects.Count == 1 && effects[0] == expected,
                label + " (got: " + string.Join(",", effects) + ")");
        }

        private static void VerifyGpuInstancingBatchInfo()
        {
            var catalog = HeadStatusVfxCatalog.Load();
            var batchInfo = VFXManager.GetBatchedEffectInfo(catalog.headStatusVfxAsset);
            Check(batchInfo.unbatchedInstanceCount == 0,
                "VFX_HeadStatus_Burst must keep unbatchedInstanceCount == 0 (got " + batchInfo.unbatchedInstanceCount + ")");
        }

        [MenuItem("Tools/Fighting Allstar/VFX/Capture Head Status VFX Contact Sheets (Play Mode)")]
        public static void StartPlayModeContactSheetCapture()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("[HeadStatusVfxVerification] Enter Play Mode to capture live GPU VFX Graph contact sheets.");
                return;
            }

            Directory.CreateDirectory(OutputDir);
            var catalog = HeadStatusVfxCatalog.Load();
            var asset = catalog.headStatusVfxAsset;
            var logPath = Path.Combine(OutputDir, "playmode_capture.txt");
            File.WriteAllText(logPath, "RUNNING");

            var root = new GameObject("_HeadStatusCaptureStage");
            root.transform.position = new Vector3(0f, 500f, 0f);

            var solid = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Sprites/Default");
            var unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? solid;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.SetParent(root.transform, false);
            floor.transform.localPosition = new Vector3(0f, -0.05f, 0f);
            floor.transform.localScale = new Vector3(16f, 0.1f, 16f);
            UnityEngine.Object.DestroyImmediate(floor.GetComponent<Collider>());
            var floorMat = new Material(unlit);
            floor.GetComponent<Renderer>().sharedMaterial = floorMat;

            var actor = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            actor.transform.SetParent(root.transform, false);
            actor.transform.localPosition = new Vector3(0f, 0.95f, 0f);
            actor.transform.localScale = new Vector3(0.65f, 0.95f, 0.65f);
            UnityEngine.Object.DestroyImmediate(actor.GetComponent<Collider>());
            var actorMat = new Material(solid);
            actorMat.color = new Color(0.22f, 0.24f, 0.29f);
            actor.GetComponent<Renderer>().sharedMaterial = actorMat;

            var lightGo = new GameObject("KeyLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.rotation = Quaternion.Euler(35f, -30f, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;

            var camGo = new GameObject("CaptureCam");
            camGo.transform.SetParent(root.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 2.05f, -4.6f);
            camGo.transform.LookAt(root.transform.position + new Vector3(0f, 1.95f, 0f));
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.fieldOfView = 42f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 30f;
            cam.allowHDR = true;
            cam.depth = -100;

            var vfxGo = new GameObject("ProbeVFX");
            vfxGo.transform.SetParent(root.transform, false);
            vfxGo.transform.localPosition = new Vector3(0f, 2.38f, 0f);
            var vfx = vfxGo.AddComponent<VisualEffect>();
            vfx.initialEventName = string.Empty;
            vfx.visualEffectAsset = asset;
            vfx.pause = true;

            // 7 exact timestamps matching snappy 0.62s 6-beat sakuga sequence + clean tail exit!
            // 0.05s Charge Ring | 0.10s Turn-Down | 0.14s Horizontal Anamorphic Flash | 0.18s 4-Pt X-Star Ray Flare | 0.23s Pure-White Silhouette | 0.34s Shaded Icon+Glint | 0.72s Clean Exit
            var beats = new[] { 0.05f, 0.10f, 0.14f, 0.18f, 0.23f, 0.34f, 0.72f };
            var cats = new[]
            {
                ActorVisualEffectKind.BasicStatIncrease,
                ActorVisualEffectKind.DamageModifyIncrease,
                ActorVisualEffectKind.AttackIncrease,
                ActorVisualEffectKind.DefenseIncrease,
                ActorVisualEffectKind.HealthIncrease
            };

            const int bw = 300, bh = 320, cw = 340, ch = 360;
            var beatSheet = new Texture2D(bw * beats.Length, bh * 2, TextureFormat.RGB24, false);
            var catSheet = new Texture2D(cw * cats.Length, ch * 2, TextureFormat.RGB24, false);
            var rtBeat = new RenderTexture(bw, bh, 24, RenderTextureFormat.ARGB32);
            var rtCat = new RenderTexture(cw, ch, 24, RenderTextureFormat.ARGB32);

            var daySky = new Color(0.54f, 0.76f, 0.94f, 1f);
            var dayFloor = new Color(0.46f, 0.68f, 0.34f, 1f);
            var nightSky = new Color(0.08f, 0.10f, 0.18f, 1f);
            var nightFloor = new Color(0.14f, 0.15f, 0.22f, 1f);

            var jobs = new List<(bool isBeat, int col, int yOff, ActorVisualEffectKind kind, float tSec, float scale, bool isDay)>();
            for (var row = 0; row < 2; row++)
            {
                var isDay = row == 0;
                for (var i = 0; i < beats.Length; i++)
                    jobs.Add((true, i, isDay ? bh : 0, ActorVisualEffectKind.AttackIncrease, beats[i], 1.05f, isDay));
            }
            for (var row = 0; row < 2; row++)
            {
                var isDay = row == 0;
                for (var i = 0; i < cats.Length; i++)
                    jobs.Add((false, i, isDay ? ch : 0, cats[i], 0.34f, 1.12f, isDay));
            }

            var log = new System.Text.StringBuilder();
            var warmup = 4; // warm up VFXManager visibility before job 0 so Beat 0 on Daylight is never blank!
            var jobIdx = 0;
            var phase = 0;
            var lastFc = -1;

            EditorApplication.CallbackFunction cb = null;
            cb = () =>
            {
                if (!Application.isPlaying)
                {
                    EditorApplication.update -= cb;
                    return;
                }
                if (Time.frameCount == lastFc) return;
                lastFc = Time.frameCount;

                try
                {
                    if (warmup > 0)
                    {
                        cam.targetTexture = rtBeat;
                        cam.Render();
                        warmup--;
                        return;
                    }

                    if (jobIdx >= jobs.Count)
                    {
                        beatSheet.Apply();
                        File.WriteAllBytes(Path.Combine(OutputDir, "head-status-attack-6beat-strip.png"), beatSheet.EncodeToPNG());
                        catSheet.Apply();
                        File.WriteAllBytes(Path.Combine(OutputDir, "head-status-5categories-dual-strip.png"), catSheet.EncodeToPNG());

                        var bi = VFXManager.GetBatchedEffectInfo(asset);
                        log.AppendLine("BatchInfo: active=" + bi.activeInstanceCount + " unbatched=" + bi.unbatchedInstanceCount + " batches=" + bi.activeBatchCount);
                        log.AppendLine("DONE");
                        File.WriteAllText(logPath, log.ToString());

                        EditorApplication.update -= cb;
                        UnityEngine.Object.DestroyImmediate(beatSheet);
                        UnityEngine.Object.DestroyImmediate(catSheet);
                        rtBeat.Release(); UnityEngine.Object.DestroyImmediate(rtBeat);
                        rtCat.Release(); UnityEngine.Object.DestroyImmediate(rtCat);
                        UnityEngine.Object.DestroyImmediate(floorMat);
                        UnityEngine.Object.DestroyImmediate(actorMat);
                        UnityEngine.Object.DestroyImmediate(root);
                        return;
                    }

                    var job = jobs[jobIdx];
                    if (phase == 0)
                    {
                        cam.backgroundColor = job.isDay ? daySky : nightSky;
                        floorMat.color = job.isDay ? dayFloor : nightFloor;
                        cam.targetTexture = job.isBeat ? rtBeat : rtCat;
                        vfx.Stop();
                        vfx.Reinit();
                        cam.Render();
                        phase = 1;
                    }
                    else if (phase == 1)
                    {
                        var preset = catalog.FindPreset(job.kind);
                        catalog.ApplyPresetToEffect(vfx, preset, job.scale, 77u);
                        vfx.SendEvent(AnimeVfxIds.EventOnPlay);
                        var steps = (uint)Mathf.Max(1, Mathf.RoundToInt(job.tSec * 60f));
                        vfx.Simulate(1f / 60f, steps);
                        cam.Render();
                        phase = 2;
                    }
                    else if (phase < 4)
                    {
                        cam.Render();
                        phase++;
                    }
                    else
                    {
                        cam.Render();
                        var rt = job.isBeat ? rtBeat : rtCat;
                        var w = job.isBeat ? bw : cw;
                        var h = job.isBeat ? bh : ch;
                        RenderTexture.active = rt;
                        var frame = new Texture2D(w, h, TextureFormat.RGB24, false);
                        frame.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                        frame.Apply();
                        RenderTexture.active = null;
                        (job.isBeat ? beatSheet : catSheet).SetPixels(job.col * w, job.yOff, w, h, frame.GetPixels());
                        UnityEngine.Object.DestroyImmediate(frame);

                        log.AppendLine((job.isBeat ? "BEAT" : "CAT") + "[" + job.col + "," + (job.isDay ? "DAY" : "NIGHT") +
                            "] kind=" + job.kind + " t=" + job.tSec.ToString("0.00") + " awake=" + vfx.HasAnySystemAwake() + " culled=" + vfx.culled);
                        jobIdx++;
                        phase = 0;
                    }
                }
                catch (Exception ex)
                {
                    EditorApplication.update -= cb;
                    File.WriteAllText(logPath, "ERR:\n" + ex);
                    if (root != null) UnityEngine.Object.DestroyImmediate(root);
                }
            };
            EditorApplication.update += cb;
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("CHECK FAILED: " + message);
            _checks++;
        }
    }
}
#endif
