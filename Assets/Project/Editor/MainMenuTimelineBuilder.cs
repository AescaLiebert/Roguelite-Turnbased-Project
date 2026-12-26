using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using FightingAllstar.Presentation;
using FightingAllstar.Presentation.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;
using UnityEngine.UIElements;

namespace FightingAllstar.EditorTools
{
    /// <summary>
    /// Builds the ZZZ-style Unity Timeline enter sequence (MainMenuEnter.playable),
    /// ensures seamless wrap settings on Figma pattern textures, wires PlayableDirector +
    /// MainMenuTimelineDriver into MainMenu.unity, and renders visual verification frames.
    /// </summary>
    public static class MainMenuTimelineBuilder
    {
        public const string TimelinePath = "Assets/Project/Timelines/MainMenuEnter.playable";
        public const string MainMenuScenePath = "Assets/Project/Scenes/MainMenu.unity";
        public const string MainMenuUxmlPath = "Assets/Project/UI/MainMenu.uxml";
        public const string PanelSettingsPath = "Assets/Project/Scenes/Fixed1920PanelSettings.asset";
        public const string VerificationFolder = "Artifacts/MainMenuFigmaVerification";

        private static readonly string[] RepeatingPatternTextures =
        {
            "Assets/Figma/Fighting-Allstar/images/img-1hxe2vc03d1tfh0bzx0qa0zbvfhz-4483396.png",
            "Assets/Figma/Fighting-Allstar/images/img-1ets1vk0disl2o151vlik06hmx36-525637.png"
        };

        [MenuItem("Fighting Allstar/Rebuild Main Menu Timeline & Wire Scene")]
        public static string BuildAll()
        {
            ConfigurePatternTextureImporters();
            var timeline = CreateOrRebuildEnterTimeline();
            WireMainMenuScene(timeline);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            var summary = "Rebuilt " + TimelinePath + " and wired " + MainMenuScenePath;
            Debug.Log("[MainMenuTimelineBuilder] " + summary);
            return summary;
        }

        public static void ConfigurePatternTextureImporters()
        {
            foreach (var path in RepeatingPatternTextures)
            {
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue;
                var changed = false;
                if (importer.wrapMode != TextureWrapMode.Repeat)
                {
                    importer.wrapMode = TextureWrapMode.Repeat;
                    changed = true;
                }
                if (changed) importer.SaveAndReimport();
            }
        }

        public static TimelineAsset CreateOrRebuildEnterTimeline()
        {
            var dir = Path.GetDirectoryName(TimelinePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            var existing = AssetDatabase.LoadAssetAtPath<TimelineAsset>(TimelinePath);
            if (existing != null)
                AssetDatabase.DeleteAsset(TimelinePath);

            var timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            timeline.editorSettings.frameRate = 60.0;
            AssetDatabase.CreateAsset(timeline, TimelinePath);

            // Track 1: Background & ZZZ diagonal impact flash slash
            var bgTrack = timeline.CreateTrack<MainMenuTimelineTrack>(null, "01 · Backdrop & Impact Flash");
            AddClip(bgTrack, "BG Zoom Settle", 0.00, 0.38, c =>
            {
                c.elementName = "menu-bg-layer";
                c.animateTranslate = false;
                c.animateScale = true;
                c.fromScale = new Vector2(1.07f, 1.07f);
                c.toScale = Vector2.one;
                c.animateOpacity = true;
                c.fromOpacity = 0f;
                c.toOpacity = 1f;
                c.easing = MainMenuTimelineEase.OutExpo;
            });
            AddClip(bgTrack, "ZZZ Lime Slash Flash", 0.00, 0.26, c =>
            {
                c.elementName = "intro-flash-band";
                c.animateTranslate = true;
                c.fromOffset = new Vector2(-1100f, 180f);
                c.toOffset = new Vector2(1400f, -240f);
                c.animateScale = true;
                c.fromScale = new Vector2(1.1f, 0.45f);
                c.toScale = new Vector2(1.4f, 1.8f);
                c.animateRotation = true;
                c.fromRotation = -12f;
                c.toRotation = -12f;
                c.animateOpacity = true;
                c.fromOpacity = 0f;
                c.toOpacity = 0.55f;
                c.easing = MainMenuTimelineEase.FlashDecay;
            });

            // Track 2: Monumental Backdrop Typography (Hero Name & Lore Dossier)
            var typeTrack = timeline.CreateTrack<MainMenuTimelineTrack>(null, "02 · Backdrop Typography");
            AddClip(typeTrack, "Hero Name Slam", 0.06, 0.44, c =>
            {
                c.elementName = "hero-name-backdrop";
                c.animateTranslate = true;
                c.fromOffset = new Vector2(-180f, 0f);
                c.toOffset = Vector2.zero;
                c.animateScale = true;
                c.fromScale = new Vector2(1.10f, 1.10f);
                c.toScale = Vector2.one;
                c.animateOpacity = true;
                c.fromOpacity = 0f;
                c.toOpacity = 1f;
                c.easing = MainMenuTimelineEase.OutExpo;
            });
            AddClip(typeTrack, "Lore Dossier Sweep", 0.12, 0.44, c =>
            {
                c.elementName = "hero-lore-backdrop";
                c.animateTranslate = true;
                c.fromOffset = new Vector2(72f, 0f);
                c.toOffset = Vector2.zero;
                c.animateScale = false;
                c.animateOpacity = true;
                c.fromOpacity = 0f;
                c.toOpacity = 1f;
                c.easing = MainMenuTimelineEase.OutQuint;
            });

            // Track 3: Hero Full Art & Attribute Silhouette Recoil
            var heroTrack = timeline.CreateTrack<MainMenuTimelineTrack>(null, "03 · Hero & Attribute Shadow");
            AddClip(heroTrack, "Hero Sweep In", 0.12, 0.46, c =>
            {
                c.elementName = "hero-art-wrap";
                c.animateTranslate = true;
                c.fromOffset = new Vector2(140f, 26f);
                c.toOffset = Vector2.zero;
                c.animateScale = true;
                c.fromScale = new Vector2(1.06f, 1.06f);
                c.toScale = Vector2.one;
                c.animateOpacity = true;
                c.fromOpacity = 0f;
                c.toOpacity = 1f;
                c.easing = MainMenuTimelineEase.OutExpo;
            });
            AddClip(heroTrack, "Attribute Shadow Punch", 0.20, 0.44, c =>
            {
                c.elementName = "hero-shadow-wrap";
                c.animateTranslate = true;
                c.fromOffset = new Vector2(96f, 18f);
                c.toOffset = Vector2.zero;
                c.animateScale = true;
                c.fromScale = new Vector2(1.05f, 1.05f);
                c.toScale = Vector2.one;
                c.animateOpacity = true;
                c.fromOpacity = 0f;
                c.toOpacity = 1f;
                c.easing = MainMenuTimelineEase.OutBack;
                c.overshoot = 1.65f;
            });

            // Track 4: Top Header, Bottom Bar & Top-Right Circular Utility Buttons
            var headerTrack = timeline.CreateTrack<MainMenuTimelineTrack>(null, "04 · Header, Bottom Bar & Utility");
            AddClip(headerTrack, "Bottom Bar Rise", 0.14, 0.34, c =>
            {
                c.elementName = "bottom-bar";
                c.animateTranslate = true;
                c.fromOffset = new Vector2(0f, 108f);
                c.toOffset = Vector2.zero;
                c.animateScale = false;
                c.animateOpacity = true;
                c.fromOpacity = 0f;
                c.toOpacity = 1f;
                c.easing = MainMenuTimelineEase.OutExpo;
            });
            AddClip(headerTrack, "Top Header Drop", 0.16, 0.36, c =>
            {
                c.elementName = "account-header";
                c.animateTranslate = true;
                c.fromOffset = new Vector2(0f, -108f);
                c.toOffset = Vector2.zero;
                c.animateScale = false;
                c.animateOpacity = true;
                c.fromOpacity = 0f;
                c.toOpacity = 1f;
                c.easing = MainMenuTimelineEase.OutExpo;
            });
            AddClip(headerTrack, "Backpack Pop", 0.32, 0.28, c =>
            {
                c.elementName = "backpack";
                c.animateTranslate = true;
                c.fromOffset = new Vector2(0f, -24f);
                c.toOffset = Vector2.zero;
                c.animateScale = true;
                c.fromScale = new Vector2(0.55f, 0.55f);
                c.toScale = Vector2.one;
                c.animateOpacity = true;
                c.fromOpacity = 0f;
                c.toOpacity = 1f;
                c.easing = MainMenuTimelineEase.OutBack;
                c.overshoot = 1.9f;
            });
            AddClip(headerTrack, "Codex Pop", 0.38, 0.28, c =>
            {
                c.elementName = "codex";
                c.animateTranslate = true;
                c.fromOffset = new Vector2(0f, -24f);
                c.toOffset = Vector2.zero;
                c.animateScale = true;
                c.fromScale = new Vector2(0.55f, 0.55f);
                c.toScale = Vector2.one;
                c.animateOpacity = true;
                c.fromOpacity = 0f;
                c.toOpacity = 1f;
                c.easing = MainMenuTimelineEase.OutBack;
                c.overshoot = 1.9f;
            });
            AddClip(headerTrack, "Settings Pop", 0.44, 0.28, c =>
            {
                c.elementName = "settings";
                c.animateTranslate = true;
                c.fromOffset = new Vector2(0f, -24f);
                c.toOffset = Vector2.zero;
                c.animateScale = true;
                c.fromScale = new Vector2(0.55f, 0.55f);
                c.toScale = Vector2.one;
                c.animateOpacity = true;
                c.fromOpacity = 0f;
                c.toOpacity = 1f;
                c.easing = MainMenuTimelineEase.OutBack;
                c.overshoot = 1.9f;
            });

            // Track 5: Primary Action Cluster (PLAY / Summon / Character + Build Version)
            var actionsTrack = timeline.CreateTrack<MainMenuTimelineTrack>(null, "05 · Action Pills Cascade");
            AddClip(actionsTrack, "PLAY Slam", 0.26, 0.38, c =>
            {
                c.elementName = "battle";
                c.animateTranslate = true;
                c.fromOffset = new Vector2(-135f, 18f);
                c.toOffset = Vector2.zero;
                c.animateScale = true;
                c.fromScale = new Vector2(0.92f, 0.92f);
                c.toScale = Vector2.one;
                c.animateRotation = true;
                c.fromRotation = -2.2f;
                c.toRotation = 0f;
                c.animateOpacity = true;
                c.fromOpacity = 0f;
                c.toOpacity = 1f;
                c.easing = MainMenuTimelineEase.SlamOvershoot;
                c.overshoot = 1.5f;
            });
            AddClip(actionsTrack, "Summon Slide", 0.36, 0.34, c =>
            {
                c.elementName = "summon";
                c.animateTranslate = true;
                c.fromOffset = new Vector2(-95f, 26f);
                c.toOffset = Vector2.zero;
                c.animateScale = true;
                c.fromScale = new Vector2(0.93f, 0.93f);
                c.toScale = Vector2.one;
                c.animateOpacity = true;
                c.fromOpacity = 0f;
                c.toOpacity = 1f;
                c.easing = MainMenuTimelineEase.OutBack;
                c.overshoot = 1.45f;
            });
            AddClip(actionsTrack, "Character Slide", 0.44, 0.34, c =>
            {
                c.elementName = "character-inventory-open";
                c.animateTranslate = true;
                c.fromOffset = new Vector2(-75f, 26f);
                c.toOffset = Vector2.zero;
                c.animateScale = true;
                c.fromScale = new Vector2(0.93f, 0.93f);
                c.toScale = Vector2.one;
                c.animateOpacity = true;
                c.fromOpacity = 0f;
                c.toOpacity = 1f;
                c.easing = MainMenuTimelineEase.OutBack;
                c.overshoot = 1.45f;
            });
            AddClip(actionsTrack, "Build Version Fade", 0.56, 0.28, c =>
            {
                c.elementName = "build-version";
                c.animateTranslate = true;
                c.fromOffset = new Vector2(0f, 10f);
                c.toOffset = Vector2.zero;
                c.animateScale = false;
                c.animateOpacity = true;
                c.fromOpacity = 0f;
                c.toOpacity = 1f;
                c.easing = MainMenuTimelineEase.OutQuint;
            });

            EditorUtility.SetDirty(timeline);
            AssetDatabase.SaveAssets();
            return timeline;
        }

        private static void AddClip(
            MainMenuTimelineTrack track,
            string displayName,
            double start,
            double duration,
            Action<MainMenuElementClip> configure)
        {
            var timelineClip = track.CreateClip<MainMenuElementClip>();
            timelineClip.displayName = displayName;
            timelineClip.start = start;
            timelineClip.duration = duration;
            if (timelineClip.asset is MainMenuElementClip clipAsset)
            {
                clipAsset.name = displayName;
                configure?.Invoke(clipAsset);
                EditorUtility.SetDirty(clipAsset);
            }
        }

        public static void WireMainMenuScene(TimelineAsset timeline)
        {
            var previousScene = SceneManager.GetActiveScene().path;
            var openedAdditive = !string.Equals(previousScene, MainMenuScenePath, StringComparison.OrdinalIgnoreCase);
            var scene = openedAdditive
                ? EditorSceneManager.OpenScene(MainMenuScenePath, OpenSceneMode.Additive)
                : SceneManager.GetActiveScene();

            try
            {
                var menuUi = scene.GetRootGameObjects().FirstOrDefault(go => go.name == "MainMenuUI");
                if (menuUi == null)
                    throw new InvalidOperationException("MainMenuUI GameObject was not found in " + MainMenuScenePath);

                var doc = menuUi.GetComponent<UIDocument>();
                if (doc != null)
                {
                    var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(MainMenuUxmlPath);
                    if (uxml != null) doc.visualTreeAsset = uxml;
                    EditorUtility.SetDirty(doc);
                }

                var director = menuUi.GetComponent<PlayableDirector>();
                if (director == null) director = menuUi.AddComponent<PlayableDirector>();
                director.playableAsset = timeline;
                director.playOnAwake = false;
                director.timeUpdateMode = DirectorUpdateMode.UnscaledGameTime;
                director.extrapolationMode = DirectorWrapMode.None;

                var driver = menuUi.GetComponent<MainMenuTimelineDriver>();
                if (driver == null) driver = menuUi.AddComponent<MainMenuTimelineDriver>();
                driver.EnterTimeline = timeline;

                foreach (var track in timeline.GetOutputTracks())
                {
                    if (track is MainMenuTimelineTrack)
                        director.SetGenericBinding(track, driver);
                }

                EditorUtility.SetDirty(director);
                EditorUtility.SetDirty(driver);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            finally
            {
                if (openedAdditive)
                    EditorSceneManager.CloseScene(scene, true);
            }
        }

        [MenuItem("Fighting Allstar/Render Main Menu Visual Verification")]
        public static string RenderVerificationScreenshots()
        {
            Directory.CreateDirectory(VerificationFolder);
            var timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(TimelinePath) ?? CreateOrRebuildEnterTimeline();
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(MainMenuUxmlPath);
            var baseSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (uxml == null || baseSettings == null)
                throw new InvalidOperationException("MainMenu.uxml or Fixed1920PanelSettings.asset is missing.");

            var scene = EditorSceneManager.NewPreviewScene();
            var originalInventory = PlayerInventoryService.Instance;
            try
            {
                // Build isolated preview inventory fixture so real account saves are untouched.
                var invGo = new GameObject("PreviewInventory");
                SceneManager.MoveGameObjectToScene(invGo, scene);
                invGo.SetActive(false);
                var inventory = invGo.AddComponent<PlayerInventoryService>();
                var catalog = CharacterObjectRegistrySO.LoadAll();
                var snapshot = new PlayerInventorySnapshot
                {
                    subjectId = "guest:__figma-mainmenu-verify__",
                    diamonds = 9999999
                };
                snapshot.items.Coins = 9999999;
                foreach (var c in catalog.Where(c => c != null && c.RuntimeReady))
                    snapshot.characters.Add(new OwnedCharacterRecord { definitionId = c.DefinitionId, instanceId = "verify-" + c.DefinitionId });

                SetPrivateField(inventory, "snapshot", snapshot);
                SetPrivateField(inventory, "_catalog", catalog);
                SetPrivateField(inventory, "_loadedSubjectId", snapshot.subjectId);
                SetStaticField(typeof(PlayerInventoryService), "_instance", inventory);

                var taki = catalog.FirstOrDefault(c => c != null && (c.DefinitionId ?? "").Contains("taki"));
                var redHero = catalog.FirstOrDefault(c => c != null && c.FighterAttribute == FighterAttribute.Red && c.FighterFull != null);

                var outputs = new List<string>();
                outputs.Add(CaptureCase(scene, baseSettings, uxml, timeline, new Vector2Int(1920, 1080), taki, 1.0, "MainMenu-1920x1080-Taki-Blue.png"));
                outputs.Add(CaptureCase(scene, baseSettings, uxml, timeline, new Vector2Int(1920, 1080), taki, 0.30, "MainMenu-1920x1080-TimelineMidEnter.png"));
                if (redHero != null)
                    outputs.Add(CaptureCase(scene, baseSettings, uxml, timeline, new Vector2Int(1920, 1080), redHero, 1.0, "MainMenu-1920x1080-RedAttribute.png"));
                outputs.Add(CaptureCase(scene, baseSettings, uxml, timeline, new Vector2Int(1280, 720), taki, 1.0, "MainMenu-1280x720-Compact.png"));

                var summary = "Rendered: " + string.Join(", ", outputs);
                Debug.Log("[MainMenuTimelineBuilder] " + summary);
                return summary;
            }
            finally
            {
                SetStaticField(typeof(PlayerInventoryService), "_instance", originalInventory);
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private static string CaptureCase(
            Scene previewScene,
            PanelSettings baseSettings,
            VisualTreeAsset uxml,
            TimelineAsset timeline,
            Vector2Int size,
            CharacterObject hero,
            double timelineSampleSec,
            string fileName)
        {
            var settings = UnityEngine.Object.Instantiate(baseSettings);
            var rt = new RenderTexture(size.x, size.y, 24, RenderTextureFormat.ARGB32);
            rt.Create();
            settings.targetTexture = rt;

            var go = new GameObject("Verify_" + fileName);
            SceneManager.MoveGameObjectToScene(go, previewScene);
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = settings;
            doc.visualTreeAsset = uxml;

            var director = go.AddComponent<PlayableDirector>();
            director.playOnAwake = false;
            director.playableAsset = timeline;
            var driver = go.AddComponent<MainMenuTimelineDriver>();
            driver.EnterTimeline = timeline;

            var controller = go.AddComponent<FrontEndController>();
            CallPrivateMethod(controller, "OnEnable");
            CallPrivateMethod(controller, "InitializeUI");

            var root = doc.rootVisualElement;
            if (hero != null) MainMenuView.SetFeaturedCharacter(root, hero, persistSelection: false);
            driver.SampleAt(root, timelineSampleSec);
            if (timelineSampleSec >= timeline.duration)
                driver.SkipToEnd();

            var prevActive = RenderTexture.active;
            Texture2D pixels = null;
            try
            {
                RenderTexture.active = rt;
                GL.Clear(true, true, Color.clear);
                CallPrivateMethod(settings, "ApplyPanelSettings");
                var panel = root.panel;
                var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                panel.GetType().GetMethod("Update", flags, null, Type.EmptyTypes, null)?.Invoke(panel, null);
                panel.GetType().GetMethod("Update", flags, null, Type.EmptyTypes, null)?.Invoke(panel, null);
                panel.GetType().GetMethod("Repaint", flags, null, new[] { typeof(Event) }, null)?.Invoke(panel, new object[] { new Event { type = EventType.Repaint } });
                panel.GetType().GetMethod("Render", flags, null, Type.EmptyTypes, null)?.Invoke(panel, null);

                RenderTexture.active = rt;
                pixels = new Texture2D(size.x, size.y, TextureFormat.RGBA32, false);
                pixels.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0);
                pixels.Apply();
                var outPath = Path.Combine(VerificationFolder, fileName);
                File.WriteAllBytes(outPath, pixels.EncodeToPNG());
                return outPath;
            }
            finally
            {
                RenderTexture.active = prevActive;
                if (pixels != null) UnityEngine.Object.DestroyImmediate(pixels);
                UnityEngine.Object.DestroyImmediate(go);
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        private static void SetPrivateField(object target, string fieldName, object value) =>
            target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(target, value);

        private static void SetStaticField(Type type, string fieldName, object value) =>
            type.GetField(fieldName, BindingFlags.Static | BindingFlags.NonPublic)?.SetValue(null, value);

        private static void CallPrivateMethod(object target, string methodName) =>
            target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(target, null);
    }
}
