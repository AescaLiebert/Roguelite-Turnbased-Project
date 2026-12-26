#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using FightingAllstar.Presentation.Combat;
using UnityEditor;
using UnityEngine;

namespace FightingAllstar.EditorTools.VFX
{
    /// <summary>
    /// End-to-end verification for Guoba's recreated Anime / Toon Fire Breath Attack Animation:
    ///   1. Rebuilds Standard Toolset + Guoba Fire Breath VFX onto GuobaV2_Combat.prefab
    ///   2. Runs full GuobaV2GameplayChecks regression suite (ensuring zero combat regressions!)
    ///   3. Captures Dual-Backdrop (Daylight TeyvatGrassland + Dark OsakaNight) 5-beat Contact Sheet
    ///      plus a Hero Over-the-Shoulder Shot matching the Sasuke fireball breath reference angle.
    /// </summary>
    public static class GuobaFireBreathVerification
    {
        private static int _checks;
        private static string OutputDir => Path.GetFullPath(Path.Combine(Application.dataPath, "../Artifacts/GuobaFireBreathVfx"));

        [MenuItem("Tools/Fighting Allstar/VFX/Build & Verify Guoba Fire Breath")]
        public static void Run()
        {
            Directory.CreateDirectory(OutputDir);
            _checks = 0;

            try
            {
                var buildMsg = BuildGuobaFireBreathVfx.BuildAndAttach();
                Check(!string.IsNullOrEmpty(buildMsg), "Guoba Fire Breath VFX built");

                // Run full official Guoba V2 gameplay regression checks!
                var gameplayMsg = GuobaV2GameplayChecks.Run();
                Check(gameplayMsg.StartsWith("PASS:", StringComparison.Ordinal), "GuobaV2GameplayChecks passed: " + gameplayMsg);

                // Render contact sheets & hero reference-angle frame
                RenderContactSheets();

                var summary = "PASS: " + _checks + " Guoba Fire Breath checks + " + gameplayMsg + "\n" +
                    "Scale: 2.5x (effectScale = 2.5)\n" +
                    "Contact sheet: Artifacts/GuobaFireBreathVfx/guoba-firebreath-dual-strip.png\n" +
                    "Hero reference angle: Artifacts/GuobaFireBreathVfx/guoba-firebreath-hero-angle.png\n" +
                    "Scale compare (1.0x vs 2.5x): Artifacts/GuobaFireBreathVfx/guoba-firebreath-scale-compare.png\n" +
                    "Beats: 0.42s Windup | 0.54s Ignition Snap | 0.80s Full Breath + Wind Rings | 1.06s Sustained Roll | 1.32s Detach & Dissolve\n";
                File.WriteAllText(Path.Combine(OutputDir, "checks.txt"), summary);
                Debug.Log(summary);
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(OutputDir, "checks.txt"), "FAIL after " + _checks + " checks:\n" + ex);
                Debug.LogException(ex);
            }
        }

        private static void RenderContactSheets()
        {
            var profile = AssetDatabase.LoadAssetAtPath<BattleEntityPresentationProfile>(
                "Assets/Project/Art/Summons/Guoba/Animation/GuobaPresentation.asset");
            Check(profile != null && profile.prefab != null && profile.attack != null, "GuobaPresentation loaded with attack clip");

            var beats = new[] { 0.42f, 0.54f, 0.80f, 1.06f, 1.32f };
            const int cellW = 360;
            const int cellH = 340;
            var strip = new Texture2D(cellW * beats.Length, cellH * 2, TextureFormat.RGB24, false);

            var prevAsync = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            try
            {
                // Top row: Bright Daylight TeyvatGrassland; Bottom row: Dark Stage OsakaNight
                RenderRow(strip, cellW, cellH, cellH, beats, profile,
                    new Color(0.56f, 0.78f, 0.96f), new Color(0.46f, 0.68f, 0.34f));
                RenderRow(strip, cellW, cellH, 0, beats, profile,
                    new Color(0.08f, 0.10f, 0.18f), new Color(0.14f, 0.15f, 0.22f));

                strip.Apply();
                File.WriteAllBytes(Path.Combine(OutputDir, "guoba-firebreath-dual-strip.png"), strip.EncodeToPNG());

                // Hero over-the-shoulder reference shot (Guoba lower-left breathing diagonally up-right like Sasuke reference!)
                using (var heroFixture = new GuobaPreviewFixture(
                    new Vector3(3.15f, 3.25f, -3.10f), new Vector3(-0.35f, 1.45f, 3.20f),
                    new Color(0.16f, 0.14f, 0.22f), new Color(0.25f, 0.19f, 0.18f)))
                {
                    var (root, timeline) = SpawnGuoba(heroFixture, profile);
                    Check(Mathf.Abs(timeline.effectScale - 2.5f) < 0.001f, "Guoba Fire Breath effectScale is 2.5x");
                    SampleBeat(root, timeline, profile, 0.84f);
                    Check(timeline.CurrentBreathVisibility > 0.85f, "Guoba Fire Breath is at full peak visibility at 0.84s");
                    Check(timeline.ActiveWindRingCount >= 2, "At least 2 staggered air-pressure wind rings visible at peak");
                    var heroImg = heroFixture.Render(640, 820);
                    File.WriteAllBytes(Path.Combine(OutputDir, "guoba-firebreath-hero-angle.png"), heroImg.EncodeToPNG());
                    UnityEngine.Object.DestroyImmediate(heroImg);
                    timeline.Clear();
                }

                // Side-by-side 1.0x vs 2.5x scale comparison from identical wide camera
                var compare = new Texture2D(1040, 460, TextureFormat.RGB24, false);
                try
                {
                    var scales = new[] { 1.0f, 2.5f };
                    for (var i = 0; i < scales.Length; i++)
                    {
                        using (var cmpFixture = new GuobaPreviewFixture(
                            new Vector3(11.0f, 3.8f, 3.8f), new Vector3(0.0f, 1.25f, 3.8f),
                            new Color(0.08f, 0.10f, 0.18f), new Color(0.14f, 0.15f, 0.22f)))
                        {
                            var (root, timeline) = SpawnGuoba(cmpFixture, profile);
                            timeline.effectScale = scales[i];
                            SampleBeat(root, timeline, profile, 0.82f);
                            var img = cmpFixture.Render(520, 460);
                            compare.SetPixels(i * 520, 0, 520, 460, img.GetPixels());
                            UnityEngine.Object.DestroyImmediate(img);
                            timeline.Clear();
                        }
                    }
                    compare.Apply();
                    File.WriteAllBytes(Path.Combine(OutputDir, "guoba-firebreath-scale-compare.png"), compare.EncodeToPNG());
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(compare);
                }
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = prevAsync;
                UnityEngine.Object.DestroyImmediate(strip);
            }
        }

        private static void RenderRow(
            Texture2D strip, int w, int h, int yOffset, float[] beats, BattleEntityPresentationProfile profile,
            Color skyBg, Color floorTint)
        {
            using (var fixture = new GuobaPreviewFixture(
                new Vector3(11.0f, 3.8f, 3.8f), new Vector3(0.0f, 1.25f, 3.8f),
                skyBg, floorTint))
            {
                var (root, timeline) = SpawnGuoba(fixture, profile);
                for (var i = 0; i < beats.Length; i++)
                {
                    SampleBeat(root, timeline, profile, beats[i]);
                    var frame = fixture.Render(w, h);
                    strip.SetPixels(i * w, yOffset, w, h, frame.GetPixels());
                    UnityEngine.Object.DestroyImmediate(frame);
                }
                // Verify clean post-breath exit (0 visible VFX at 1.48s)
                SampleBeat(root, timeline, profile, 1.48f);
                Check(timeline.CurrentBreathVisibility <= 0.001f, "Guoba Fire Breath cleanly reaches 0 visibility before clip end");
                timeline.Clear();
            }
        }

        private static (GameObject, GuobaFireBreathTimeline) SpawnGuoba(GuobaPreviewFixture fixture, BattleEntityPresentationProfile profile)
        {
            var root = new GameObject("GuobaPreviewRoot");
            root.transform.position = Vector3.zero;
            root.transform.rotation = Quaternion.identity;

            var model = UnityEngine.Object.Instantiate(profile.prefab, root.transform);
            model.name = "Model";
            model.transform.localScale = Vector3.one * profile.modelScale;
            model.transform.localRotation = Quaternion.Euler(0f, profile.modelYaw, 0f);
            foreach (var anim in model.GetComponentsInChildren<Animator>(true)) anim.enabled = false;
            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.updateWhenOffscreen = true;

            var timeline = model.GetComponent<GuobaFireBreathTimeline>();
            Check(timeline != null, "GuobaV2_Combat prefab carries GuobaFireBreathTimeline");
            timeline.Initialize(model.GetComponentsInChildren<Renderer>(true));
            timeline.OnState(BattleEntityVisualState.Acting, 0f);
            timeline.OnAction(new Vector3(0f, 0.85f, 3.8f), 0f);

            fixture.Add(root);
            return (model, timeline);
        }

        private static void SampleBeat(GameObject model, GuobaFireBreathTimeline timeline, BattleEntityPresentationProfile profile, float t)
        {
            profile.attack.SampleAnimation(model, t);
            timeline.Sample(BattleEntityVisualState.Acting, t, profile.attack.length, t, 1f, 0f);
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("CHECK FAILED: " + message);
            _checks++;
        }

        private sealed class GuobaPreviewFixture : IDisposable
        {
            private readonly PreviewRenderUtility _preview = new PreviewRenderUtility();
            private readonly List<Material> _mats = new List<Material>();

            public GuobaPreviewFixture(Vector3 camPos, Vector3 lookAt, Color skyBg, Color floorTint)
            {
                _preview.camera.clearFlags = CameraClearFlags.SolidColor;
                _preview.camera.backgroundColor = skyBg;
                _preview.camera.transform.position = camPos;
                _preview.camera.transform.LookAt(lookAt);
                _preview.camera.fieldOfView = 42f;
                _preview.camera.nearClipPlane = 0.05f;
                _preview.camera.farClipPlane = 60f;
                _preview.lights[0].intensity = 1.35f;
                _preview.lights[0].transform.rotation = Quaternion.Euler(40f, -35f, 0f);
                _preview.lights[1].intensity = 0.55f;
                _preview.lights[1].transform.rotation = Quaternion.Euler(20f, 145f, 0f);

                var solid = Resources.Load<Shader>("ActorVisualEffects") ?? Shader.Find("Sprites/Default");
                var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.transform.position = new Vector3(0f, -0.05f, 3.5f);
                floor.transform.localScale = new Vector3(24f, 0.1f, 24f);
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
