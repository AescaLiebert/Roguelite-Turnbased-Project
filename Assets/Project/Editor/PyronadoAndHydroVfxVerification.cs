#if UNITY_EDITOR
using System;
using System.IO;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Presentation.Combat;
using UnityEditor;
using UnityEngine;

namespace FightingAllstar.EditorTools
{
    /// <summary>
    /// Builds authored Pyronado & Hydro Sword assets, validates shader compilation and
    /// combat state machines (Enter / Loop / Attack Trigger / Exit / Shared 3->4 Upgrade),
    /// and renders URP offscreen inspection strips to Artifacts/PyronadoHydroVfx.
    /// </summary>
    public static class PyronadoAndHydroVfxVerification
    {
        private static int _checks;
        private static string OutputDir => Path.GetFullPath(Path.Combine(Application.dataPath, "../Artifacts/PyronadoHydroVfx"));

        [MenuItem("Tools/Fighting Allstar/VFX/Build & Verify Pyronado + Hydro Swords")]
        public static void Run()
        {
            Directory.CreateDirectory(OutputDir);
            _checks = 0;

            try
            {
                BuildPyronadoAssets.Build();
                BuildHydroSwordAssets.Build();

                var pyroShader = AssetDatabase.LoadAssetAtPath<Shader>(BuildPyronadoAssets.ShaderPath);
                var hydroShader = AssetDatabase.LoadAssetAtPath<Shader>(BuildHydroSwordAssets.ShaderPath);
                Check(pyroShader != null && !ShaderUtil.ShaderHasError(pyroShader), "Pyronado URP shader compiles cleanly");
                Check(hydroShader != null && !ShaderUtil.ShaderHasError(hydroShader), "HydroSword URP shader compiles cleanly");

                VerifyPyronado();
                VerifyHydroSwords();

                var summary = "PASS: " + _checks + " Pyronado & Hydro Sword VFX checks.\n" +
                    "Pyronado strip: Enter (0.30s) | Loop (2.10s) | Acting Forward Slash (0.48s) | Exit (0.30s)\n" +
                    "Hydro strip: Guhua 3-Sword Loop | Raincutter 4-Sword Enter | Raincutter 4-Sword Loop | Volley Strike | Exit Dissolve\n";
                File.WriteAllText(Path.Combine(OutputDir, "checks.txt"), summary);
                Debug.Log(summary + OutputDir);
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(OutputDir, "checks.txt"), "FAIL after " + _checks + " checks:\n" + ex);
                Debug.LogException(ex);
            }
        }

        private static void VerifyPyronado()
        {
            var profile = AssetDatabase.LoadAssetAtPath<BattleEntityPresentationProfile>(BuildPyronadoAssets.ProfilePath);
            Check(profile != null && profile.prefab != null, "PyronadoPresentation has authored prefab");
            Check(profile.spawn != null && profile.idle != null && profile.attack != null && profile.despawn != null,
                "PyronadoPresentation has authored Enter/Loop/Acting/Exit clips");

            var catalog = Resources.Load<BattleEntityPresentationCatalog>("BattleEntityPresentationCatalog");
            Check(catalog != null && catalog.Find("summon.pyronado") == profile, "Pyronado registered in BattleEntityPresentationCatalog");

            using (var preview = new PreviewFixture(
                new Vector3(0.4f, 3.8f, -5.8f), new Vector3(0f, 0.85f, 0.65f),
                new Color(0.16f, 0.19f, 0.26f), new Color(0.28f, 0.24f, 0.26f)))
            {
                var inst = UnityEngine.Object.Instantiate(profile.prefab);
                inst.transform.position = Vector3.zero;
                inst.transform.rotation = Quaternion.identity;
                preview.Add(inst);

                var timeline = inst.GetComponent<PyronadoVisualTimeline>();
                Check(timeline != null && !timeline.UsesPresenterEffects, "Pyronado prefab owns PyronadoVisualTimeline");
                timeline.Initialize(inst.GetComponentsInChildren<Renderer>(true));

                const int w = 440, h = 420;
                var strip = new Texture2D(w * 4, h, TextureFormat.RGB24, false);
                try
                {
                    // 1. Enter Beat 2 Flare (0.30s of 0.85s)
                    timeline.OnState(BattleEntityVisualState.Appearing, 0f);
                    timeline.Sample(BattleEntityVisualState.Appearing, 0.30f, 0.85f, 0.30f, 1f, 0f);
                    var enterImg = preview.Render(w, h);
                    strip.SetPixels(0, 0, w, h, enterImg.GetPixels());
                    UnityEngine.Object.DestroyImmediate(enterImg);

                    // 2. Loop Steady Clockwise Orbit
                    timeline.OnState(BattleEntityVisualState.Idle, 1.0f);
                    timeline.Sample(BattleEntityVisualState.Idle, 0.8f, 1.5f, 1.8f, 1f, 0f);
                    var posA = timeline.wheelPivot.localPosition;
                    timeline.Sample(BattleEntityVisualState.Idle, 1.15f, 1.5f, 2.15f, 1f, 0f);
                    var posB = timeline.wheelPivot.localPosition;
                    Check(Vector3.Distance(posA, posB) > 0.7f, "Pyronado wheel visibly orbits during Loop");
                    Check(timeline.CurrentOrbitRadius >= 1.1f && timeline.CurrentOrbitRadius <= 1.45f, "Pyronado Loop orbit is slot-safe");
                    var loopImg = preview.Render(w, h);
                    strip.SetPixels(w, 0, w, h, loopImg.GetPixels());
                    UnityEngine.Object.DestroyImmediate(loopImg);

                    // 3. Acting Turn-End Wider Forward Slash Expansion
                    timeline.OnState(BattleEntityVisualState.Acting, 2.5f);
                    timeline.OnAction(new Vector3(0f, 1.0f, 4.5f), 2.5f);
                    timeline.Sample(BattleEntityVisualState.Acting, 0.48f, 1.05f, 2.98f, 1f, 0f);
                    Check(timeline.CurrentForwardOffset > 1.2f, "Pyronado Acting expands forward toward enemy");
                    Check(timeline.CurrentOrbitRadius > timeline.idleOrbitRadius * 1.35f, "Pyronado Acting widens orbital slash radius");
                    Check(timeline.CurrentActingSlashVisibility > 0.5f, "Pyronado Acting displays wide forward slash crescents");
                    var actImg = preview.Render(w, h);
                    strip.SetPixels(w * 2, 0, w, h, actImg.GetPixels());
                    UnityEngine.Object.DestroyImmediate(actImg);

                    // 4. Exit Inward Collapse & Noise Erosion (from Loop)
                    timeline.OnState(BattleEntityVisualState.Idle, 3.4f);
                    timeline.Sample(BattleEntityVisualState.Idle, 0.4f, 1.5f, 3.4f, 1f, 0f);
                    timeline.OnState(BattleEntityVisualState.Despawning, 3.6f);
                    timeline.Sample(BattleEntityVisualState.Despawning, 0.28f, 0.55f, 3.88f, 0.5f, 0f);
                    Check(timeline.CurrentOrbitRadius < timeline.idleOrbitRadius, "Pyronado Exit pulls inward while eroding");
                    var exitImg = preview.Render(w, h);
                    strip.SetPixels(w * 3, 0, w, h, exitImg.GetPixels());
                    UnityEngine.Object.DestroyImmediate(exitImg);

                    strip.Apply();
                    File.WriteAllBytes(Path.Combine(OutputDir, "pyronado-enter-loop-act-exit.png"), strip.EncodeToPNG());
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(strip);
                    timeline.Clear();
                }
            }
        }

        private static void VerifyHydroSwords()
        {
            var rainRecipe = new StatusRecipeDefinition { Id = "fighter.official.xingqiu.status.raincutter", Polarity = StatusPolarity.Buff };
            var guhuaRecipe = new StatusRecipeDefinition { Id = "fighter.official.xingqiu.status.guhua-sword", Polarity = StatusPolarity.Buff };
            Check(ActorVisualEffectRules.PersistentStatus(rainRecipe) == ActorVisualEffectKind.Raincutter, "Raincutter recipe maps to Raincutter visual");
            Check(ActorVisualEffectRules.PersistentStatus(guhuaRecipe) == ActorVisualEffectKind.GuhuaSword, "Guhua Sword recipe maps to GuhuaSword visual");
            Check(!ActorVisualEffectRules.IsPersistentDebuff(ActorVisualEffectKind.Raincutter) &&
                  !ActorVisualEffectRules.IsPersistentDebuff(ActorVisualEffectKind.GuhuaSword), "Hydro sword statuses are buffs, not debuffs");

            var volleyEvt = new BattleEvent
            {
                Kind = BattleEventKind.DamageApplied,
                SourceId = "xingqiu",
                TargetId = "enemy0",
                EffectId = "raincutter-hydro-damage-c0",
                DamageElement = ElementId.Hydro,
                DamageFamily = DamageFamily.Additional
            };
            Check(ActorVisualEffectRules.IsHydroFollowUpDamage(volleyEvt, out var consumeA) && !consumeA,
                "Raincutter follow-up damage event detected");
            var consumeEvt = new BattleEvent
            {
                Kind = BattleEventKind.DamageApplied,
                SourceId = "xingqiu",
                TargetId = "enemy0",
                EffectId = "guhua-bonus-hydro-damage",
                DamageElement = ElementId.Hydro,
                DamageFamily = DamageFamily.Additional
            };
            Check(ActorVisualEffectRules.IsHydroFollowUpDamage(consumeEvt, out var consumeB) && consumeB,
                "Guhua Sword Skill-2 consume burst detected");

            var prefab = Resources.Load<GameObject>("HydroSwordOrbit");
            Check(prefab != null && prefab.GetComponent<HydroSwordOrbitVisual>() != null, "HydroSwordOrbit prefab loadable from Resources");

            // Bright sunny Teyvat Grassland backdrop to verify bright-day sapphire silhouette & glow readability!
            using (var preview = new PreviewFixture(
                new Vector3(0f, 1.75f, -4.6f), new Vector3(0.35f, 1.05f, 0.20f),
                new Color(0.46f, 0.68f, 0.88f), new Color(0.48f, 0.64f, 0.26f)))
            {
                var effect = preview.Actor.AddComponent<ActorVisualEffect>();
                effect.Synchronize(false);

                const int w = 360, h = 420;
                var strip = new Texture2D(w * 5, h, TextureFormat.RGB24, false);
                try
                {
                    // 1. Guhua Sword 3-sword Loop
                    effect.SynchronizeStatuses(new[] { ActorVisualEffectKind.GuhuaSword });
                    Check(effect.ActiveHydroSwordCount == 3, "Guhua Sword activates 3 orbiting Hydro swords");
                    effect.SamplePreview(1.4f, preview.Camera);
                    var guhuaImg = preview.Render(w, h);
                    strip.SetPixels(0, 0, w, h, guhuaImg.GetPixels());
                    UnityEngine.Object.DestroyImmediate(guhuaImg);

                    // 2. Seamless Upgrade Guhua -> Raincutter 4-sword Enter
                    effect.EnterStatus(ActorVisualEffectKind.Raincutter);
                    Check(effect.ActiveHydroSwordCount == 4 && effect.ActiveHydroCount == 1,
                        "Raincutter seamlessly upgrades shared Hydro crown to 4 swords with no duplicate ring");
                    effect.SamplePreview(0.24f, preview.Camera);
                    var enterImg = preview.Render(w, h);
                    strip.SetPixels(w, 0, w, h, enterImg.GetPixels());
                    UnityEngine.Object.DestroyImmediate(enterImg);

                    // 3. Raincutter 4-sword Loop + Horizontal Water-Veil Ring
                    effect.SamplePreview(1.8f, preview.Camera);
                    Check(effect.ActiveHydroEnterCount == 0, "Raincutter Enter settles into Loop");
                    var loopImg = preview.Render(w, h);
                    strip.SetPixels(w * 2, 0, w, h, loopImg.GetPixels());
                    UnityEngine.Object.DestroyImmediate(loopImg);

                    // 4. Raincutter Coordinated Follow-Up Volley Launch
                    effect.TriggerHydroVolley(new Vector3(2.4f, 1.15f, 1.4f), false);
                    Check(effect.IsHydroVolleyActive, "Raincutter Volley trigger activates");
                    effect.SamplePreview(0.18f, preview.Camera);
                    var volleyImg = preview.Render(w, h);
                    strip.SetPixels(w * 3, 0, w, h, volleyImg.GetPixels());
                    UnityEngine.Object.DestroyImmediate(volleyImg);

                    // Settle Volley cleanly before capturing isolated Exit dissolve panel
                    effect.SamplePreview(0.75f, preview.Camera);
                    Check(!effect.IsHydroVolleyActive, "Raincutter Volley settles back to orbit");

                    // 5. Raincutter Exit Bubble-Dissolve & Gravity Droplets
                    effect.SynchronizeStatuses(Array.Empty<ActorVisualEffectKind>());
                    Check(effect.ActiveHydroCount == 0 && effect.ExitingHydroCount == 1, "Removal starts owned Hydro Exit");
                    effect.SamplePreview(0.22f, preview.Camera);
                    var exitImg = preview.Render(w, h);
                    strip.SetPixels(w * 4, 0, w, h, exitImg.GetPixels());
                    UnityEngine.Object.DestroyImmediate(exitImg);

                    effect.SamplePreview(0.75f, preview.Camera);
                    Check(effect.ExitingHydroCount == 0, "Hydro Exit completes cleanly");

                    effect.EnterStatus(ActorVisualEffectKind.Raincutter);
                    effect.SetHidden(true);
                    effect.SetHidden(false);
                    Check(effect.ActiveHydroSwordCount == 4, "Unhide preserves active 4-sword Raincutter crown");

                    effect.ClearAll();
                    Check(effect.ActiveHydroCount == 0 && effect.ExitingHydroCount == 0 && !effect.IsHydroVolleyActive,
                        "ClearAll immediately resets Hydro visuals");

                    strip.Apply();
                    File.WriteAllBytes(Path.Combine(OutputDir, "hydro-guhua-raincutter-volley-exit.png"), strip.EncodeToPNG());
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(strip);
                    effect.ClearAll();
                }
            }
        }

        private static void Check(bool condition, string message)
        {
            _checks++;
            if (!condition) throw new InvalidOperationException("Check failed: " + message);
        }

        private sealed class PreviewFixture : IDisposable
        {
            private readonly PreviewRenderUtility _preview = new PreviewRenderUtility();
            private readonly System.Collections.Generic.List<Material> _mats = new System.Collections.Generic.List<Material>();
            public Camera Camera => _preview.camera;
            public readonly GameObject Actor;

            public PreviewFixture(Vector3 camPos, Vector3 lookAt, Color skyBg, Color floorTint)
            {
                _preview.camera.clearFlags = CameraClearFlags.SolidColor;
                _preview.camera.backgroundColor = skyBg;
                _preview.camera.transform.position = camPos;
                _preview.camera.transform.LookAt(lookAt);
                _preview.camera.fieldOfView = 42f;
                _preview.camera.nearClipPlane = 0.05f;
                _preview.camera.farClipPlane = 100f;
                _preview.lights[0].intensity = 1.25f;
                _preview.lights[0].transform.rotation = Quaternion.Euler(35f, -25f, 0f);
                _preview.lights[1].intensity = 0.55f;
                _preview.lights[1].transform.rotation = Quaternion.Euler(20f, 145f, 0f);
                _preview.ambientColor = new Color(0.55f, 0.60f, 0.68f);

                // Use the project's precompiled Resources/ActorVisualEffects shader so PreviewRenderUtility
                // renders true floor/mannequin colors with zero async-compile cyan placeholder!
                var solid = Resources.Load<Shader>("ActorVisualEffects") ?? Shader.Find("Sprites/Default");
                var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.name = "Preview Ground";
                floor.transform.position = new Vector3(0f, -0.05f, 0f);
                floor.transform.localScale = new Vector3(14f, 0.1f, 14f);
                if (solid != null)
                {
                    var fm = new Material(solid) { hideFlags = HideFlags.DontSave };
                    fm.SetColor("_Tint", floorTint);
                    fm.renderQueue = 1995;
                    floor.GetComponent<Renderer>().sharedMaterial = fm;
                    _mats.Add(fm);
                }
                UnityEngine.Object.DestroyImmediate(floor.GetComponent<Collider>());
                _preview.AddSingleGO(floor);

                Actor = BuildMannequin(solid);
                _preview.AddSingleGO(Actor);
            }

            private GameObject BuildMannequin(Shader solid)
            {
                var actor = new GameObject("VFX Review Fighter");
                var body = new Material(solid) { hideFlags = HideFlags.DontSave };
                body.SetColor("_Tint", new Color(0.24f, 0.28f, 0.36f, 1f));
                body.renderQueue = 2005;
                var dark = new Material(solid) { hideFlags = HideFlags.DontSave };
                dark.SetColor("_Tint", new Color(0.12f, 0.15f, 0.22f, 1f));
                dark.renderQueue = 2005;
                _mats.Add(body); _mats.Add(dark);
                Part(actor, "Torso", PrimitiveType.Capsule, new Vector3(0f, 1.24f, 0f), new Vector3(0.46f, 0.36f, 0.28f), body);
                Part(actor, "Waist", PrimitiveType.Sphere, new Vector3(0f, 0.92f, 0f), new Vector3(0.40f, 0.28f, 0.26f), dark);
                Part(actor, "Head", PrimitiveType.Sphere, new Vector3(0f, 1.78f, 0f), new Vector3(0.32f, 0.36f, 0.32f), body);
                foreach (var s in new[] { -1, 1 })
                {
                    Part(actor, "Arm", PrimitiveType.Capsule, new Vector3(s * 0.32f, 1.22f, 0f), new Vector3(0.14f, 0.32f, 0.14f), body, Quaternion.Euler(0, 0, s * 10));
                    Part(actor, "Leg", PrimitiveType.Capsule, new Vector3(s * 0.14f, 0.46f, 0f), new Vector3(0.18f, 0.42f, 0.18f), dark);
                }
                return actor;
            }

            private static void Part(GameObject root, string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat, Quaternion rot = default)
            {
                var p = GameObject.CreatePrimitive(type);
                p.name = name; p.transform.SetParent(root.transform, false);
                p.transform.localPosition = pos; p.transform.localScale = scale;
                if (rot != default) p.transform.localRotation = rot;
                p.GetComponent<Renderer>().sharedMaterial = mat;
                UnityEngine.Object.DestroyImmediate(p.GetComponent<Collider>());
            }

            public void Add(GameObject go) => _preview.AddSingleGO(go);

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
