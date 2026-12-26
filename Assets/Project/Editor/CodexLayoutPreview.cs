using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using FightingAllstar.Core.Run;
using FightingAllstar.Presentation;
using FightingAllstar.Presentation.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.EditorTools
{
    /// <summary>Renders and validates the Fighter Codex across viewports without modifying account or scene state.</summary>
    [InitializeOnLoad]
    public static class CodexLayoutPreview
    {
        private const string SessionKey = "FightingAllstar.CodexLayoutPreview.Pending";
        private const string ExitKey = "FightingAllstar.CodexLayoutPreview.ExitOnComplete";

        static CodexLayoutPreview()
        {
            EditorApplication.update += Tick;
        }

        [MenuItem("Fighting Allstar/Validate Fighter Codex")]
        public static void RunMenu() => Launch(exitOnComplete: false);

        public static void RunBatch() => Launch(exitOnComplete: true);

        private static void Launch(bool exitOnComplete)
        {
            SessionState.SetBool(SessionKey, true);
            SessionState.SetBool(ExitKey, exitOnComplete);
            if (!EditorApplication.isPlaying) EditorApplication.isPlaying = true;
        }

        private static void Tick()
        {
            if (!SessionState.GetBool(SessionKey, false) || !EditorApplication.isPlaying) return;
            SessionState.SetBool(SessionKey, false);
            var exit = SessionState.GetBool(ExitKey, false);
            var host = new GameObject("Codex Layout Preview Runner");
            host.AddComponent<CodexLayoutPreviewRunner>().ExitOnComplete = exit;
        }
    }

    internal sealed class CodexLayoutPreviewRunner : MonoBehaviour
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly Vector2Int[] Sizes = { new Vector2Int(1920, 1080), new Vector2Int(1280, 720), new Vector2Int(768, 1024) };
        public bool ExitOnComplete;

        private IEnumerator Start()
        {
            var run = Run();
            while (true)
            {
                object next;
                try
                {
                    if (!run.MoveNext()) break;
                    next = run.Current;
                }
                catch (Exception ex)
                {
                    Directory.CreateDirectory("Artifacts/CharacterCodex");
                    File.WriteAllText("Artifacts/CharacterCodex/Verification.txt", "FAIL " + ex);
                    Debug.LogException(ex);
                    Finish(1);
                    yield break;
                }
                yield return next;
            }
            Finish(0);
        }

        private IEnumerator Run()
        {
            var folder = "Artifacts/CharacterCodex";
            Directory.CreateDirectory(folder);
            var results = new List<string>();
            var originalInventory = PlayerInventoryService.Instance;

            var camera = Camera.main;
            GameObject ownedCamera = null;
            if (camera == null)
            {
                ownedCamera = new GameObject("Codex Preview Camera", typeof(Camera));
                camera = ownedCamera.GetComponent<Camera>();
                camera.tag = "MainCamera";
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.03f, .05f, .09f, 1f);
            }

            var inventoryObject = new GameObject("Codex Preview Inventory");
            inventoryObject.SetActive(false);
            var inventory = inventoryObject.AddComponent<PlayerInventoryService>();
            var assets = CharacterObjectRegistrySO.LoadAll().Where(c => c != null).ToList();
            var snapshot = new PlayerInventorySnapshot { subjectId = "guest:__codex-preview__", diamonds = 1600 };
            snapshot.items.Coins = 123456;
            foreach (var asset in assets.Where((c, i) => i % 3 == 0 && c.RuntimeReady))
                snapshot.characters.Add(new OwnedCharacterRecord { definitionId = asset.DefinitionId, instanceId = "codex-" + asset.DefinitionId });
            Set(inventory, "snapshot", snapshot);
            Set(inventory, "_catalog", assets.ToArray());
            Set(inventory, "_loadedSubjectId", snapshot.subjectId);
            SetInventoryInstance(inventory);

            var menuTree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/Project/UI/MainMenu.uxml");
            var baseSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/Project/Scenes/Fixed1920PanelSettings.asset");

            try
            {
                foreach (var size in Sizes)
                {
                    var settings = UnityEngine.Object.Instantiate(baseSettings);
                    var target = new RenderTexture(size.x, size.y, 24, RenderTextureFormat.ARGB32);
                    target.Create();
                    settings.targetTexture = target;

                    var screen = new GameObject("Codex Preview Screen " + size.x + "x" + size.y);
                    screen.SetActive(false);
                    var doc = screen.AddComponent<UIDocument>();
                    doc.panelSettings = settings;
                    doc.visualTreeAsset = menuTree;
                    screen.AddComponent<FrontEndController>();
                    screen.SetActive(true);

                    yield return null;
                    yield return null;
                    yield return null;

                    try
                    {
                        var root = doc.rootVisualElement;
                        Capture(doc, settings, target, folder, "MainMenu", size);

                        var codexButton = root.Q<Button>("codex");
                        Check(codexButton != null, "MainMenu is missing the codex button.");
                        Check(root.Q<Button>("training") == null, "MainMenu still exposes the old training button.");

                        Click(codexButton);
                        yield return null;
                        yield return null;

                        var overlay = root.Q("character-codex-overlay");
                        Check(overlay != null, "Clicking Codex button did not open CharacterCodexView.");
                        ScreenMotion.Cancel(overlay);
                        ScreenMotion.Cancel(overlay.Q("codex-page"));
                        yield return null;
                        Capture(doc, settings, target, folder, "Codex_Kof94", size);

                        Check(root.Q<Label>("section-title")?.text == "CODEX", "AccountHeader section title did not switch to CODEX.");

                        var tabView = overlay.Q<TabView>("codex-tab-view");
                        Check(tabView != null, "Codex is missing UI Toolkit TabView.");
                        var tabs = tabView.Query<Tab>().ToList();
                        Check(tabs.Count >= 8, "Expected at least 8 series tabs, found " + tabs.Count);
                        Check(tabView.activeTab != null, "TabView has no active tab.");

                        var activeScroll = tabView.activeTab.Q<ScrollView>("codex-rarity-scroll");
                        Check(activeScroll != null, "Active series tab is missing rarity scroll container.");
                        var sections = activeScroll.Query<VisualElement>(className: "codex-rarity-section").ToList();
                        Check(sections.Count >= 2, "KOF '94 tab should separate characters into multiple rarity panels, found " + sections.Count);

                        var headerContainer = tabView.Q(className: TabView.headerContainerClassName);
                        var contentContainer = tabView.Q(className: TabView.contentContainerUssClassName);
                        Check(headerContainer != null && contentContainer != null, "TabView internal containers missing.");
                        Check(headerContainer.worldBound.xMax <= contentContainer.worldBound.xMin + 8,
                            "Vertical TabView headers overlap content container (" + headerContainer.worldBound + " vs " + contentContainer.worldBound + ").");
                        Check(contentContainer.worldBound.width >= 350 && contentContainer.worldBound.height >= 300,
                            "TabView content container collapsed (" + contentContainer.worldBound + ").");

                        var firstCard = activeScroll.Q<Button>(className: "codex-card");
                        Check(firstCard != null, "Active rarity panel has no fighter cards.");
                        Check(firstCard.worldBound.width >= 90 && firstCard.worldBound.height >= 100,
                            "Codex fighter card has invalid size (" + firstCard.worldBound + ").");
                        Click(firstCard);
                        yield return null;
                        yield return null;

                        var lookup = root.Q("character-lookup");
                        Check(lookup != null, "Clicking a fighter in Codex did not open CharacterLookup popup.");
                        Capture(doc, settings, target, folder, "Codex_Inspector", size);

                        using (var escape = KeyDownEvent.GetPooled(new Event { type = EventType.KeyDown, keyCode = KeyCode.Escape }))
                        {
                            escape.target = lookup;
                            lookup.SendEvent(escape);
                        }
                        yield return null;
                        Check(root.Q("character-lookup") == null && root.Q("character-codex-overlay") != null,
                            "Escape on CharacterLookup should not close Codex.");

                        var genshinTab = tabs.FirstOrDefault(t => t.name == "codex-tab-series-genshin-impact");
                        Check(genshinTab != null, "Genshin Impact tab not found.");
                        tabView.activeTab = genshinTab;
                        yield return null;
                        yield return null;
                        Capture(doc, settings, target, folder, "Codex_Genshin", size);
                        Check(genshinTab.Query<VisualElement>(className: "codex-rarity-section").ToList().Count >= 2,
                            "Genshin Impact tab did not separate fighters by rarity.");

                        Check(CharacterCodexView.Close(root), "Closing Codex returned false.");
                        yield return null;
                        Check(root.Q("home-screen").style.display == DisplayStyle.Flex, "Closing Codex did not restore home-screen.");
                        Check(root.Q<Label>("section-title")?.text == "HOME", "Closing Codex did not restore HOME header title.");

                        results.Add("PASS Codex " + size.x + "x" + size.y + ": " + tabs.Count + " series tabs, rarity panels, CharacterLookup inspector wired, clean close.");
                    }
                    finally
                    {
                        UnityEngine.Object.Destroy(screen);
                        target.Release();
                        UnityEngine.Object.Destroy(target);
                        UnityEngine.Object.Destroy(settings);
                    }
                }

                File.WriteAllLines(Path.Combine(folder, "Verification.txt"), results);
                Debug.Log("CodexLayoutPreview PASS:\n" + string.Join("\n", results));
            }
            finally
            {
                SetInventoryInstance(originalInventory);
                UnityEngine.Object.Destroy(inventoryObject);
                if (ownedCamera != null) UnityEngine.Object.Destroy(ownedCamera);
            }
        }

        private static void Capture(UIDocument doc, PanelSettings settings, RenderTexture target, string folder, string label, Vector2Int size)
        {
            var previous = RenderTexture.active;
            Texture2D texture = null;
            try
            {
                RenderTexture.active = target;
                GL.Clear(true, true, new Color(.03f, .05f, .09f, 1f));
                typeof(PanelSettings).GetMethod("ApplyPanelSettings", Private)?.Invoke(settings, null);
                var panel = doc.rootVisualElement.panel;
                var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                panel.GetType().GetMethod("Update", flags, null, Type.EmptyTypes, null)?.Invoke(panel, null);
                panel.GetType().GetMethod("Repaint", flags, null, new[] { typeof(Event) }, null)?.Invoke(panel, new object[] { new Event { type = EventType.Repaint } });
                panel.GetType().GetMethod("Render", flags, null, Type.EmptyTypes, null)?.Invoke(panel, null);
                RenderTexture.active = target;
                texture = new Texture2D(size.x, size.y, TextureFormat.RGBA32, false);
                texture.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0);
                texture.Apply();
                File.WriteAllBytes(Path.Combine(folder, label + "_" + size.x + "x" + size.y + ".png"), texture.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                if (texture != null) UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        private void Finish(int exitCode)
        {
            Destroy(gameObject);
            if (ExitOnComplete) EditorApplication.Exit(exitCode);
            else EditorApplication.isPlaying = false;
        }

        private static void Click(Button button) =>
            typeof(Clickable).GetMethod("SimulateSingleClick", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Invoke(button.clickable, new object[] { null, 0 });

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static void Set(object obj, string field, object value) =>
            obj.GetType().GetField(field, Private).SetValue(obj, value);

        private static void SetInventoryInstance(PlayerInventoryService service) =>
            typeof(PlayerInventoryService).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, service);
    }
}
