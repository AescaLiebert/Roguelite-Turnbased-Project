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
using UnityEngine.Rendering;
using UnityEngine.VFX;

namespace FightingAllstar.EditorTools.VFX
{
    /// <summary>
    /// End-to-end verification & Dual-Backdrop Play Mode Contact-Sheet capture for all 5
    /// Model Status VFX Graphs (Debuff Immunity, Additional Damage Immunity, Evade, Resistance UP, Disable Chain Lock).
    /// </summary>
    public static class ModelStatusVfxVerification
    {
        private static int _checks;
        private static string OutputDir => Path.GetFullPath(Path.Combine(Application.dataPath, "../Artifacts/ModelStatusVfx"));

        [MenuItem("Tools/Fighting Allstar/VFX/Build & Verify Model Status VFX")]
        public static void Run()
        {
            Directory.CreateDirectory(OutputDir);
            _checks = 0;

            try
            {
                var msg = BuildModelStatusVfx.Build();
                Check(!string.IsNullOrEmpty(msg), "Model Status VFX Graph Suite built");

                VerifyAssetsAndCatalog();
                VerifyMappingRules();
                VerifyActorLifecycle();

                var summary = "PASS: " + _checks + " Model Status VFX Graph checks passed.\n" +
                    "Catalog: " + BuildModelStatusVfx.CatalogAssetPath + "\n" +
                    "Dual-Backdrop Contact Sheet: Artifacts/ModelStatusVfx/model-status-5effects-dual.png\n";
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
            var catalog = ModelStatusVfxCatalog.Load();
            Check(catalog != null, "Resources/ModelStatusVfxCatalog loads cleanly");

            foreach (var texPath in new[]
            {
                BuildModelStatusVfx.TexWhiteRibbonPath,
                BuildModelStatusVfx.TexRadiantBurstPath,
                BuildModelStatusVfx.TexSpeedLinePath,
                BuildModelStatusVfx.TexResistGroundRingPath,
                BuildModelStatusVfx.TexSpotlightRaysPath,
                BuildModelStatusVfx.TexLockFlarePath,
                BuildModelStatusVfx.TexAnimeFlameFlipbookPath,
                BuildModelStatusVfx.TexAnimeFlameCorePath,
                BuildModelStatusVfx.TexFlameGroundRingPath,
                BuildModelStatusVfx.TexFlameEmberPath,
                BuildModelStatusVfx.TexReviveWingsPath,
                BuildModelStatusVfx.TexRevivePillarPath
            })
            {
                var imp = AssetImporter.GetAtPath(texPath) as TextureImporter;
                Check(imp != null && !imp.sRGBTexture, "Mask texture is Linear (sRGB OFF): " + Path.GetFileName(texPath));
            }

            foreach (var kind in new[]
            {
                ActorVisualEffectKind.DebuffImmunity,
                ActorVisualEffectKind.AdditionalDamageImmunity,
                ActorVisualEffectKind.Evade,
                ActorVisualEffectKind.ResistanceUp,
                ActorVisualEffectKind.CardDisable,
                ActorVisualEffectKind.Ignite,
                ActorVisualEffectKind.EvilFlame,
                ActorVisualEffectKind.ReviveWings
            })
            {
                var preset = catalog.FindPreset(kind);
                Check(preset != null && preset.vfxAsset != null && preset.prefab != null,
                    "Preset, VFX asset, and Prefab exist for " + kind);
                var batch = VFXManager.GetBatchedEffectInfo(preset.vfxAsset);
                Check(batch.unbatchedInstanceCount == 0,
                    "GPU Instancing clean (unbatchedInstanceCount == 0) for " + kind);

                var path = AssetDatabase.GetAssetPath(preset.vfxAsset);
                foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(path))
                    if (sub is Shader sh)
                        Check(!ShaderUtil.ShaderHasError(sh), "VFX Graph shader compiles cleanly: " + sh.name);
            }

            Check(catalog.FindPreset(ActorVisualEffectKind.DebuffImmunity).enableModelGlow, "DebuffImmunity enables soft white model glow");
            Check(catalog.FindPreset(ActorVisualEffectKind.AdditionalDamageImmunity).enableModelGlow, "AdditionalDamageImmunity enables soft purple model glow");
            Check(catalog.FindPreset(ActorVisualEffectKind.ResistanceUp).isOneShotTrigger, "ResistanceUp is One-Shot Trigger (no loop)");
            Check(catalog.FindPreset(ActorVisualEffectKind.CardDisable).isOneShotTrigger, "CardDisable is One-Shot Trigger (no loop)");
            Check(catalog.FindPreset(ActorVisualEffectKind.ReviveWings).isOneShotTrigger, "ReviveWings is One-Shot Trigger (no loop)");
            Check(catalog.FindPreset(ActorVisualEffectKind.Ignite).vfxAsset == catalog.FindPreset(ActorVisualEffectKind.EvilFlame).vfxAsset,
                "Ignite and EvilFlame share the same GPU-instanced VFX Graph asset with palette overrides");
        }

        private static void VerifyMappingRules()
        {
            CheckPersistent(new StatusRecipeDefinition { Id = "status.buff.debuffimmunity", Polarity = StatusPolarity.Buff, DebuffImmunity = true },
                ActorVisualEffectKind.DebuffImmunity, "DebuffImmunity flag -> DebuffImmunity");
            CheckPersistent(new StatusRecipeDefinition { Id = "status.immune.paralyze", Polarity = StatusPolarity.Buff },
                ActorVisualEffectKind.DebuffImmunity, "status.immune.* -> DebuffImmunity");
            CheckPersistent(new StatusRecipeDefinition { Id = "status.buff.additional-damage-immunity", Polarity = StatusPolarity.Buff, AdditionalDamageImmunity = true },
                ActorVisualEffectKind.AdditionalDamageImmunity, "AdditionalDamageImmunity flag -> AdditionalDamageImmunity (Purple)");
            CheckPersistent(new StatusRecipeDefinition { Id = "status.buff.damage-immunity", Polarity = StatusPolarity.Buff, DamageImmunity = true },
                ActorVisualEffectKind.AdditionalDamageImmunity, "DamageImmunity flag -> AdditionalDamageImmunity (Purple)");
            CheckPersistent(new StatusRecipeDefinition { Id = "status.buff.evade", Polarity = StatusPolarity.Buff, EvadeAttacks = true },
                ActorVisualEffectKind.Evade, "status.buff.evade -> Evade");

            // Resistance UP and Disable are ONE-SHOT TRIGGERS ONLY (never PersistentStatus!)
            var resRecipe = new StatusRecipeDefinition
            {
                Id = "status.increase.resistance",
                Polarity = StatusPolarity.Buff,
                Modifiers = new List<StatModifierDefinition>
                {
                    new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = StatId.Resistance, Operation = ModifierOperation.PercentagePoints, Amount = 3000 }
                }
            };
            CheckPersistent(resRecipe, ActorVisualEffectKind.None, "Resistance UP has NO persistent loop");
            var resGrants = ActorVisualEffectRules.GrantedEffects(new StatusInstance { RecipeId = resRecipe.Id, Recipe = resRecipe });
            Check(resGrants.Contains(ActorVisualEffectKind.ResistanceUp), "Resistance UP triggers one-shot ResistanceUp VFX on grant");

            var disRecipe = new StatusRecipeDefinition { Id = "status.disable.attack", Polarity = StatusPolarity.Debuff, DisableMask = CardCategoryMask.Attack };
            CheckPersistent(disRecipe, ActorVisualEffectKind.None, "Disable has NO persistent loop");
            var disGrants = ActorVisualEffectRules.GrantedEffects(new StatusInstance { RecipeId = disRecipe.Id, Recipe = disRecipe });
            Check(disGrants.Contains(ActorVisualEffectKind.CardDisable), "Disable triggers one-shot CardDisable Chain Lock VFX on grant");

            Check(!ActorVisualEffectRules.IsPersistentDebuff(ActorVisualEffectKind.DebuffImmunity), "DebuffImmunity is a buff, not a debuff");
            Check(!ActorVisualEffectRules.IsPersistentDebuff(ActorVisualEffectKind.AdditionalDamageImmunity), "AdditionalDamageImmunity is a buff, not a debuff");
            Check(!ActorVisualEffectRules.IsPersistentDebuff(ActorVisualEffectKind.Evade), "Evade is a buff, not a debuff");
            CheckPersistent(new StatusRecipeDefinition { Id = "status.debuff.ignite", Polarity = StatusPolarity.Debuff, Tags = new List<string> { CombatTags.Ignite } },
                ActorVisualEffectKind.Ignite, "status.debuff.ignite -> Ignite");
            CheckPersistent(new StatusRecipeDefinition { Id = "status.reaction.burning", Polarity = StatusPolarity.Debuff },
                ActorVisualEffectKind.Ignite, "status.reaction.burning -> Ignite");
            CheckPersistent(new StatusRecipeDefinition { Id = "status.debuff.evil-flame", Polarity = StatusPolarity.Debuff, Tags = new List<string> { CombatTags.EvilFlame, CombatTags.Ignite } },
                ActorVisualEffectKind.EvilFlame, "status.debuff.evil-flame -> EvilFlame (Purple)");
            Check(ActorVisualEffectRules.IsPersistentDebuff(ActorVisualEffectKind.Ignite), "Ignite remains a persistent debuff");
            Check(ActorVisualEffectRules.IsPersistentDebuff(ActorVisualEffectKind.EvilFlame), "EvilFlame is a persistent debuff");
        }

        private static void CheckPersistent(StatusRecipeDefinition recipe, ActorVisualEffectKind expected, string label)
        {
            var got = ActorVisualEffectRules.PersistentStatus(recipe);
            Check(got == expected, label + " (expected " + expected + ", got " + got + ")");
        }

        private static void VerifyActorLifecycle()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = "ModelStatusLifecycleProbe";
            go.transform.position = new Vector3(0f, 1.0f, 0f);
            try
            {
                var ave = go.AddComponent<ActorVisualEffect>();
                ave.EnterStatus(ActorVisualEffectKind.DebuffImmunity);
                ave.EnterStatus(ActorVisualEffectKind.AdditionalDamageImmunity);
                ave.EnterStatus(ActorVisualEffectKind.Evade);
                ave.EnterStatus(ActorVisualEffectKind.Ignite);
                ave.EnterStatus(ActorVisualEffectKind.EvilFlame);
                Check(ave.ActiveModelStatusCount == 5 && ave.ActiveStatusCount == 5,
                    "All 5 persistent Model Status VFX (Immunities, Evade, Ignite, EvilFlame) activate cleanly");
                Check(ave.ActiveDebuffCount == 2,
                    "Ignite and EvilFlame count as persistent debuffs");
                Check(ave.HasActiveModelGlow, "Soft Model Glow shell activates for Immunity status");

                // One-shot triggers via Play()
                ave.Play(ActorVisualEffectKind.ResistanceUp);
                ave.Play(ActorVisualEffectKind.CardDisable);
                ave.Play(ActorVisualEffectKind.ReviveWings);
                Check(ave.ActiveTriggeredModelStatusCount == 3,
                    "ResistanceUp, CardDisable & ReviveWings trigger via Play() as one-shot triggers");
                Check(ave.ActiveModelStatusCount == 5,
                    "One-shot triggers do NOT inflate persistent ActiveModelStatusCount");

                ave.SynchronizeStatuses(Array.Empty<ActorVisualEffectKind>());
                Check(ave.ActiveModelStatusCount == 0 && !ave.HasActiveModelGlow,
                    "SynchronizeStatuses([]) exits all persistent statuses & disables soft model glow cleanly");
            }
            finally
            {
                var c = GameObject.Find("AVE ModelStatuses " + go.name);
                if (c != null) UnityEngine.Object.DestroyImmediate(c);
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [MenuItem("Tools/Fighting Allstar/VFX/Capture Model Status VFX Contact Sheet (Play Mode)")]
        public static void StartPlayModeContactSheetCapture()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("[ModelStatusVfxVerification] Enter Play Mode to capture live GPU VFX Graph contact sheets.");
                return;
            }

            Directory.CreateDirectory(OutputDir);
            var catalog = ModelStatusVfxCatalog.Load();
            var logPath = Path.Combine(OutputDir, "playmode_capture.txt");
            File.WriteAllText(logPath, "RUNNING");

            var root = new GameObject("_ModelStatusCaptureStage");
            root.transform.position = new Vector3(0f, 520f, 0f);

            var lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Sprites/Default");
            var unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? lit;

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.SetParent(root.transform, false);
            floor.transform.localPosition = new Vector3(0f, -0.05f, 0f);
            floor.transform.localScale = new Vector3(16f, 0.1f, 16f);
            UnityEngine.Object.DestroyImmediate(floor.GetComponent<Collider>());
            var floorMat = new Material(unlit);
            floor.GetComponent<Renderer>().sharedMaterial = floorMat;

            var actor = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            actor.transform.SetParent(root.transform, false);
            actor.transform.localPosition = new Vector3(0f, 1.0f, 0f);
            actor.transform.localScale = new Vector3(0.72f, 1.0f, 0.72f);
            UnityEngine.Object.DestroyImmediate(actor.GetComponent<Collider>());
            var actorMat = new Material(lit) { color = new Color(0.28f, 0.30f, 0.38f, 1f) };
            actor.GetComponent<Renderer>().sharedMaterial = actorMat;

            // Matching URP Fresnel Soft Rim Glow Shell (exact same material & shader as ActorVisualEffect.ModelStatus runtime!)
            var glowMat = catalog.softModelGlowMaterial;
            var glowShell = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            glowShell.transform.SetParent(actor.transform, false);
            glowShell.transform.localPosition = Vector3.zero;
            glowShell.transform.localScale = Vector3.one;
            UnityEngine.Object.DestroyImmediate(glowShell.GetComponent<Collider>());
            var glowShellR = glowShell.GetComponent<Renderer>();
            if (glowMat != null) glowShellR.sharedMaterial = glowMat;
            glowShellR.shadowCastingMode = ShadowCastingMode.Off;
            glowShell.SetActive(false);
            var glowMpb = new MaterialPropertyBlock();

            var lightGo = new GameObject("KeyLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.rotation = Quaternion.Euler(35f, -25f, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;

            var camGo = new GameObject("CaptureCam");
            camGo.transform.SetParent(root.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.85f, -4.6f);
            camGo.transform.LookAt(root.transform.position + new Vector3(0f, 1.15f, 0f));
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.fieldOfView = 42f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 30f;
            cam.allowHDR = true;
            cam.depth = -100;

            var vfxGo = new GameObject("ModelProbeVFX");
            vfxGo.transform.SetParent(root.transform, false);
            vfxGo.transform.localPosition = Vector3.zero;
            var vfx = vfxGo.AddComponent<VisualEffect>();
            vfx.initialEventName = string.Empty;
            vfx.pause = true;

            // 13 columns:
            // [Immunity_Enter, Immunity_Loop, AddDmgImm_Enter, AddDmgImm_Loop, Evade_Loop, Resist_Trigger, Resist_After, Disable_Trigger, Disable_After, Ignite_Enter, Ignite_Loop, EvilFlame_Enter, EvilFlame_Loop]
            var shots = new (ActorVisualEffectKind kind, string evt, float tSec, string label)[]
            {
                (ActorVisualEffectKind.DebuffImmunity,           "OnEnter", 0.12f, "Immunity_Enter"),
                (ActorVisualEffectKind.DebuffImmunity,           "OnLoop",  0.80f, "Immunity_Loop"),
                (ActorVisualEffectKind.AdditionalDamageImmunity, "OnEnter", 0.12f, "AddDmgImm_Enter"),
                (ActorVisualEffectKind.AdditionalDamageImmunity, "OnLoop",  0.80f, "AddDmgImm_Loop"),
                (ActorVisualEffectKind.Evade,                    "OnEnter", 0.45f, "Evade_Loop"),
                (ActorVisualEffectKind.ResistanceUp,             "OnEnter", 0.22f, "Resist_Trigger"),
                (ActorVisualEffectKind.ResistanceUp,             "OnEnter", 0.96f, "Resist_After"),
                (ActorVisualEffectKind.CardDisable,              "OnEnter", 0.34f, "Disable_Trigger"),
                (ActorVisualEffectKind.CardDisable,              "OnEnter", 1.08f, "Disable_After"),
                (ActorVisualEffectKind.Ignite,                   "OnEnter", 0.14f, "Ignite_Enter"),
                (ActorVisualEffectKind.Ignite,                   "OnLoop",  0.75f, "Ignite_Loop"),
                (ActorVisualEffectKind.EvilFlame,                "OnEnter", 0.14f, "EvilFlame_Enter"),
                (ActorVisualEffectKind.EvilFlame,                "OnLoop",  0.75f, "EvilFlame_Loop")
            };

            const int w = 280, h = 340;
            var sheet = new Texture2D(w * shots.Length, h * 2, TextureFormat.RGB24, false);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;

            var daySky = new Color(0.54f, 0.76f, 0.94f, 1f);
            var dayFloor = new Color(0.48f, 0.66f, 0.36f, 1f);
            var nightSky = new Color(0.08f, 0.10f, 0.18f, 1f);
            var nightFloor = new Color(0.14f, 0.15f, 0.22f, 1f);

            var jobs = new List<(int col, int yOff, bool isDay, ActorVisualEffectKind kind, string evt, float tSec, string label)>();
            for (var row = 0; row < 2; row++)
            {
                var isDay = row == 0;
                for (var c = 0; c < shots.Length; c++)
                    jobs.Add((c, isDay ? h : 0, isDay, shots[c].kind, shots[c].evt, shots[c].tSec, shots[c].label));
            }

            var log = new System.Text.StringBuilder();
            var prevAsync = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            var warmup = 4;
            var idx = 0;
            var phase = 0;
            var lastFc = -1;

            EditorApplication.CallbackFunction cb = null;
            cb = () =>
            {
                if (!Application.isPlaying)
                {
                    ShaderUtil.allowAsyncCompilation = prevAsync;
                    EditorApplication.update -= cb;
                    return;
                }
                if (Time.frameCount == lastFc) return;
                lastFc = Time.frameCount;

                try
                {
                    if (ShaderUtil.anythingCompiling) { cam.Render(); return; }
                    if (warmup > 0) { cam.Render(); warmup--; return; }

                    if (idx >= jobs.Count)
                    {
                        sheet.Apply();
                        File.WriteAllBytes(Path.Combine(OutputDir, "model-status-5effects-dual.png"), sheet.EncodeToPNG());
                        log.AppendLine("DONE");
                        File.WriteAllText(logPath, log.ToString());

                        ShaderUtil.allowAsyncCompilation = prevAsync;
                        EditorApplication.update -= cb;
                        cam.targetTexture = null;
                        UnityEngine.Object.DestroyImmediate(sheet);
                        rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
                        UnityEngine.Object.DestroyImmediate(floorMat);
                        UnityEngine.Object.DestroyImmediate(actorMat);
                        UnityEngine.Object.DestroyImmediate(root);
                        return;
                    }

                    var job = jobs[idx];
                    if (phase == 0)
                    {
                        cam.backgroundColor = job.isDay ? daySky : nightSky;
                        floorMat.color = job.isDay ? dayFloor : nightFloor;
                        var preset = catalog.FindPreset(job.kind);

                        // Activate URP Fresnel Soft Rim Glow Shell for Immunity shots!
                        var showGlow = preset != null && preset.enableModelGlow && glowMat != null;
                        glowShell.SetActive(showGlow);
                        if (showGlow)
                        {
                            var ci = new Color(preset.modelGlowColor.r, preset.modelGlowColor.g, preset.modelGlowColor.b, 1f);
                            glowMpb.Clear();
                            glowMpb.SetColor("_BaseColor", ci);
                            glowMpb.SetFloat("_Alpha", preset.modelGlowAlpha);
                            glowShellR.SetPropertyBlock(glowMpb);
                        }

                        vfxGo.transform.localPosition = new Vector3(0f,
                            ActorVisualEffect.ShouldApplyVerticalLift(job.kind) ? ActorVisualEffect.ModelStatusVerticalLift : 0f, 0f);
                        vfx.Stop();
                        vfx.visualEffectAsset = preset.vfxAsset;
                        vfx.Reinit();
                        cam.Render();
                        phase = 1;
                    }
                    else if (phase == 1)
                    {
                        var preset = catalog.FindPreset(job.kind);
                        catalog.ApplyToEffect(vfx, preset, 2.0f, 0.65f, deterministicSeed: 77u);
                        vfx.SendEvent(job.evt);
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
                        RenderTexture.active = rt;
                        var frame = new Texture2D(w, h, TextureFormat.RGB24, false);
                        frame.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                        frame.Apply();
                        RenderTexture.active = null;
                        sheet.SetPixels(job.col * w, job.yOff, w, h, frame.GetPixels());
                        UnityEngine.Object.DestroyImmediate(frame);

                        var bi = VFXManager.GetBatchedEffectInfo(catalog.FindPreset(job.kind).vfxAsset);
                        log.AppendLine(job.label + "[" + (job.isDay ? "DAY" : "NIGHT") + "] awake=" + vfx.HasAnySystemAwake() +
                            " unbatched=" + bi.unbatchedInstanceCount);
                        idx++;
                        phase = 0;
                    }
                }
                catch (Exception ex)
                {
                    ShaderUtil.allowAsyncCompilation = prevAsync;
                    EditorApplication.update -= cb;
                    cam.targetTexture = null;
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
