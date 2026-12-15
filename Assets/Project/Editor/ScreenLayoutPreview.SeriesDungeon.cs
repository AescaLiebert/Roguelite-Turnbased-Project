using System;
using System.IO;
using System.Linq;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;
using FightingAllstar.Presentation.Content;
using FightingAllstar.Presentation.Route;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace FightingAllstar.EditorTools
{
    public static partial class ScreenLayoutPreview
    {
        private const string SeriesDungeonRequest = "Temp/preview-series-dungeon.request";

        [MenuItem("Fighting Allstar/Validate Series Dungeon Cards")]
        public static void RunSeriesDungeonCheck()
        {
            if (_running || UiPreviewSession.IsBusy || EditorApplication.isPlaying || EditorApplication.isCompiling) return;
            Folder = "Temp/SeriesDungeonVerification";
            Directory.CreateDirectory(Folder);
            UiPreviewSession.Acquire();
            _original = PlayerInventoryService.Instance;
            LocalRunStateStore store = null;
            try
            {
                _scene = EditorSceneManager.OpenPreviewScene("Assets/Project/Scenes/Combat.unity");
                var flow = _scene.GetRootGameObjects().Select(g => g.GetComponent<DungeonFlowController>()).First(c => c != null);
                var entry = _scene.GetRootGameObjects().Select(g => g.GetComponent<DungeonEntryController>()).First(c => c != null);
                var dungeon = _scene.GetRootGameObjects().Select(g => g.GetComponent<DungeonRouteMapController>()).First(c => c != null);
                var entryDocument = entry.GetComponent<UIDocument>();
                var dungeonDocument = dungeon.GetComponent<UIDocument>();
                var size = new Vector2Int(1920, 1080);
                _settings = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/Project/Scenes/Fixed1920PanelSettings.asset"));
                _target = new RenderTexture(size.x, size.y, 24, RenderTextureFormat.ARGB32);
                _target.Create();
                _settings.targetTexture = _target;
                entryDocument.panelSettings = _settings;
                dungeonDocument.panelSettings = _settings;

                var inventoryObject = new GameObject("Series Dungeon fixture inventory");
                SceneManager.MoveGameObjectToScene(inventoryObject, _scene);
                inventoryObject.SetActive(false);
                _inventory = inventoryObject.AddComponent<PlayerInventoryService>();
                var assets = CharacterObjectRegistrySO.LoadAll();
                var snapshot = new PlayerInventorySnapshot { subjectId = "guest:series-dungeon-check:" + Guid.NewGuid().ToString("N") };
                foreach (var asset in assets.Where(c => c != null && c.RuntimeReady))
                    snapshot.characters.Add(new OwnedCharacterRecord { definitionId = asset.DefinitionId, instanceId = "fixture-" + asset.DefinitionId });
                Set(_inventory, "snapshot", snapshot);
                Set(_inventory, "_catalog", assets);
                Set(_inventory, "_loadedSubjectId", snapshot.subjectId);
                InventoryInstance(_inventory);
                store = new LocalRunStateStore();

                Call(dungeon, "Awake");
                Call(flow, "Awake");
                var catalog = CharacterObjectCatalogBuilder.Load(null);
                flow.OpenDungeon(snapshot.subjectId, catalog.ContentVersion, catalog.ContentHash, 0, catalog.Characters, null);
                Call(entry, "OnEnable");
                Call(entry, "InitializeUI");
                _document = entryDocument;
                Render(size, "Entry", false);
                var entryRoot = entryDocument.rootVisualElement;
                var openCircuit = DungeonFlowContext.CreateEntryProfile(null, 1, 0, openCircuitStageCards: true);
                Check(DungeonFlowContext.GetProfileForId(openCircuit.Id).Mode == DungeonMode.SeriesDungeon &&
                    DungeonFlowContext.GetProfileForId("dungeon.filter:*:1:0").Mode == DungeonMode.Route,
                    "Open Circuit stage cards and legacy routes must resolve to distinct saved profiles.");
                PressSeriesButton(entryRoot.Q<Button>("kof"));
                Check(entryRoot.Q<DropdownField>("dungeon-mode").value == "Series Dungeon", "Selecting KOF did not choose Series Dungeon.");
                Check(entryRoot.Q<Label>("stage-route-info").text.StartsWith("3 STAGES", StringComparison.Ordinal),
                    "The entry screen still describes a branching route.");
                PressSeriesButton(entryRoot.Q<Button>("open-circuit"));
                Check(entryRoot.Q<Label>("stage-route-info").text.StartsWith("3 STAGES", StringComparison.Ordinal),
                    "Open Circuit must offer stage cards on the normal Dungeon entry path.");
                PressSeriesButton(entryRoot.Q<Button>("start-run-button"));

                _document = dungeonDocument;
                var root = dungeonDocument.rootVisualElement;
                var initial = dungeon.GetRunSnapshot();
                Check(initial?.Mode == DungeonMode.SeriesDungeon && initial.Formation.All(string.IsNullOrEmpty),
                    "The real Combat scene did not start a Series Dungeon session.");
                Check(root.Q("series-dungeon-root") != null && root.Q("route-root") == null &&
                    root.Q(className: "labyrinth-board") == null, "The real Combat scene still presented the old route map.");
                Render(size, "Stage-1");
                var firstBoon = initial.Nodes.Single(n => n.Row == 1 && n.Type == RouteNodeType.Boon);
                PressSeriesButton(root.Q<Button>("route-node-" + firstBoon.Id));
                Check(!root.Q<Button>("boon-confirm").enabledInHierarchy, "An unaffordable Boon Card is enabled.");
                PressSeriesButton(root.Q<Button>("close-series-inspector"));

                // Simulate a Normal victory to fund the first purchase through the run engine.
                var first = initial.Nodes.Single(n => n.Row == 1 && n.Type == RouteNodeType.Battle);
                Check(DungeonRunEngine.TryChooseNode(initial, first.Id, initial.Revision, "fixture-encounter", out var pending, out var error), error);
                var selected = new RunFighterSeed { OwnedFighterId = pending.Roster[0].RunFighterId, Definition = pending.Roster[0].DefinitionSnapshot };
                var profile = DungeonFlowContext.GetProfileForId(initial.ProfileId);
                Check(DungeonRunEngine.TrySetFormation(pending, new[] { selected }, catalog.Characters, profile,
                    pending.Revision, "fixture-team", out var formed, out error), error);
                var results = formed.Roster.Select(f => new BattleFighterResult { RunFighterId = f.RunFighterId, CurrentHealth = f.CurrentHealth }).ToArray();
                Check(DungeonRunEngine.TryApplyBattleResult(formed, formed.PendingBattleId, "fixture-receipt", formed.Revision,
                    "fixture-win", true, results, out var before, out error) && before.Fragments == 80, error ?? "Normal victory did not award 80 Fragments.");
                foreach (var reward in before.Rewards)
                {
                    snapshot.items.ClaimedReceiptIds.Add(reward.Id);
                    before.PresentedRewardIds.Add(reward.Id);
                }
                store.Save(before);
                Check(flow.ResumeSavedRun(catalog.Characters), "The saved Series Dungeon did not resume.");
                root = dungeonDocument.rootVisualElement;
                var boon = before.Nodes.Single(n => n.Row == 2 && n.Type == RouteNodeType.Boon);
                var summary = root.Q<Label>("route-summary").text;
                var offerBefore = root.Q<Button>("route-node-" + boon.Id).Q<Label>(className: "series-card-title").text;
                Check(summary.Contains("Stage 2 of 3") && root.Q<Label>("fragment-balance").text == "80", "Stage or balance is incorrect before opening.");
                Render(size, "Before");
                CheckSeriesCardBounds(root, size);
                PressSeriesButton(root.Q<Button>("route-node-" + boon.Id));
                Render(size, "Open-Boon");
                PressSeriesButton(root.Q<Button>("boon-confirm"));

                var after = dungeon.GetRunSnapshot();
                var offerAfter = root.Q<Button>("route-node-" + boon.Id).Q<Label>(className: "series-card-title").text;
                Check(after.Fragments == 20 && root.Q<Label>("fragment-balance").text == "20" &&
                    after.CurrentNodeId == before.CurrentNodeId && after.SelectedPath.SequenceEqual(before.SelectedPath) &&
                    after.Status == RunStatus.InProgress && root.Q<Label>("route-summary").text == summary,
                    "Opening the card did not deduct exactly 60 Fragments on the same stage.");
                Check(offerBefore != offerAfter && after.FindNode(boon.Id).BoonPurchases == 1 &&
                    after.FindNode(boon.Id).Progress == RouteNodeProgress.Reachable &&
                    root.Q("series-inspector").style.display.value == DisplayStyle.None,
                    "Opening the card did not display a fresh offer.");
                Check(store.TryLoad(out var reopened) && reopened.Fragments == 20 &&
                    DungeonRunEngine.GetSeriesBoonOffer(reopened, reopened.FindNode(boon.Id)) ==
                    DungeonRunEngine.GetSeriesBoonOffer(after, after.FindNode(boon.Id)), "The refreshed offer did not survive reload.");
                Render(size, "After");
                CheckSeriesCardBounds(root, size);
                PressSeriesButton(root.Q<Button>("route-node-" + boon.Id));
                Check(!root.Q<Button>("boon-confirm").enabledInHierarchy, "The refreshed offer ignored the remaining balance.");
                File.WriteAllText(Folder + "/Verification.txt", "PASS: Combat scene opened the Series Dungeon UI, replayed a Normal victory, spent 80 → 20 Fragments on Stage 2 of 3, replaced " +
                    offerBefore + " with " + offerAfter + ", and reloaded the same offer and balance.");
            }
            catch (Exception exception)
            {
                File.WriteAllText(Folder + "/Verification.txt", "FAIL: " + exception);
                Debug.LogException(exception);
            }
            finally
            {
                store?.Clear();
                DungeonFlowContext.Clear();
                Cleanup();
            }
        }

        private static void PressSeriesButton(Button button)
        {
            Check(button != null && button.enabledInHierarchy, "Button missing or disabled: " + button?.name);
            using (var submit = NavigationSubmitEvent.GetPooled())
            {
                submit.target = button;
                button.SendEvent(submit);
            }
        }

        private static void CheckSeriesCardBounds(VisualElement root, Vector2Int size)
        {
            var deck = root.Q("series-cards");
            var footer = root.Q("series-progress").worldBound;
            Check(deck.childCount == 3 && footer.yMax <= size.y, "Stage cards or progress track exceed the viewport.");
            foreach (var card in deck.Children())
            {
                var bounds = card.worldBound;
                Check(bounds.width > 0 && bounds.xMin >= 0 && bounds.xMax <= size.x && bounds.yMin >= 0 && bounds.yMax <= footer.yMin,
                    "A Series Dungeon card is clipped.");
            }
        }
    }
}
