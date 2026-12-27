using System;
using System.IO;
using System.Linq;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;
using FightingAllstar.Presentation;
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
            var exportOut = Environment.GetEnvironmentVariable("UI_VERIFY_OUT");
            Folder = string.IsNullOrEmpty(exportOut) ? "Temp/SeriesDungeonVerification" : Path.Combine(exportOut, "SeriesDungeon");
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
                Check(root.Q("series-boon-page")?.style.display.value == DisplayStyle.None &&
                    dungeon.GetRunSnapshot().Fragments == 0 &&
                    root.Q<Label>("route-error")?.style.display.value == DisplayStyle.Flex,
                    "An unaffordable Boon Card must stay on the Dungeon Route with a shortfall error.");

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
                Check(root.Q("arcade-moving-pattern") != null, "Series Dungeon is missing the moving pattern backdrop.");
                Check(root.Q<Label>("series-refresh-count")?.text == "2", "Refresh badge should start at 2.");
                Render(size, "Before");
                CheckSeriesCardBounds(root, size);

                // Verify Run Details modal opens with roster health & abandon action.
                PressSeriesButton(root.Q<Button>("series-run-details"));
                Check(root.Q("series-run-details-modal").style.display.value == DisplayStyle.Flex &&
                    root.Q<Button>("abandon-button") != null, "Run Details modal did not open.");
                Render(size, "RunDetails");
                PressSeriesButton(root.Q<Button>("close-run-details"));

                var boonCardButton = root.Q<Button>("route-node-" + boon.Id);
                PressSeriesButton(boonCardButton);
                var boonPage = root.Q("series-boon-page");
                Check(boonPage != null && boonPage.style.display.value == DisplayStyle.Flex,
                    "Committing to buy an affordable Boon Card did not open the Choose a Boon page.");
                var boonConfirm = boonPage.Q<Button>("boon-confirm");
                Check(boonConfirm != null && !boonConfirm.enabledInHierarchy,
                    "Confirm must stay disabled before a Boon card is selected.");
                Check(boonPage.Q<Label>("boon-page-fragments")?.text == "20 Fragments",
                    "Choose a Boon topbar did not show the post-purchase Fragment balance (20 Fragments).");
                var choiceCards = Enumerable.Range(0, 3).Select(i => boonPage.Q<Button>("boon-choice-" + i)).ToList();
                Check(choiceCards.All(c => c != null && c.Q<ScrollView>("boon-card-effect-scroll") != null),
                    "Each Boon choice card must contain a ScrollView for Effect text.");
                Render(size, "BoonPage-Unselected");

                // Select middle Boon card and verify selection feedback classes + enabled Confirm CTA.
                PressSeriesButton(choiceCards[1]);
                Check(choiceCards[1].ClassListContains("boon-choice-selected") &&
                    choiceCards[0].ClassListContains("boon-choice-dimmed") &&
                    choiceCards[2].ClassListContains("boon-choice-dimmed") &&
                    boonConfirm.enabledInHierarchy,
                    "Selecting a Boon card did not apply selection feedback or enable Confirm.");
                Render(size, "BoonPage-Selected");

                // Verify ScrollView safely contains long Effect copy inside the card silhouette.
                var firstEffectLabel = choiceCards[0].Q<Label>("boon-card-effect-text");
                var originalEffectText = firstEffectLabel.text;
                firstEffectLabel.text = "After a single-target Skill hits a surviving enemy that had <color=#2C63DC>2</color> or more Ignite stacks, attempt <color=#2C63DC>1</color> turn of Stun after the Skill resolves. If Stun fails, apply <color=#2C63DC>-15%</color> ATK for <color=#2C63DC>1</color> turn on that target.";
                Render(size, "BoonPage-LongScroll");
                var firstCardBounds = choiceCards[0].worldBound;
                var firstScrollBounds = choiceCards[0].Q<ScrollView>("boon-card-effect-scroll").worldBound;
                Check(firstScrollBounds.yMax <= firstCardBounds.yMax - 12f && firstScrollBounds.xMin >= firstCardBounds.xMin && firstScrollBounds.xMax <= firstCardBounds.xMax,
                    "Long Boon Effect text ScrollView overflowed outside the card shape.");
                firstEffectLabel.text = originalEffectText;

                // Verify Back returns to Dungeon Route while preserving the paid draft (no double-charge on re-entry).
                PressSeriesButton(boonPage.Q<Button>("boon-page-back"));
                Check(boonPage.style.display.value == DisplayStyle.None &&
                    dungeon.GetRunSnapshot().Fragments == 20 &&
                    root.Q<Button>("route-node-" + boon.Id).ClassListContains("series-card-boon-pending"),
                    "Backing out of Choose a Boon did not preserve the paid pending draft on the Dungeon Route.");
                PressSeriesButton(root.Q<Button>("route-node-" + boon.Id));
                Check(boonPage.style.display.value == DisplayStyle.Flex && dungeon.GetRunSnapshot().Fragments == 20,
                    "Re-entering a paid Boon draft charged Fragments a second time.");

                // Confirm selection and verify return to Dungeon Route with refreshed offer and feedback.
                PressSeriesButton(boonPage.Q<Button>("boon-confirm"));

                var after = dungeon.GetRunSnapshot();
                var offerAfter = root.Q<Button>("route-node-" + boon.Id).Q<Label>(className: "series-card-title").text;
                Check(after.Fragments == 20 && root.Q<Label>("fragment-balance").text == "20" &&
                    after.CurrentNodeId == before.CurrentNodeId && after.SelectedPath.SequenceEqual(before.SelectedPath) &&
                    after.Status == RunStatus.InProgress && root.Q<Label>("route-summary").text == summary,
                    "Opening the card did not deduct exactly 60 Fragments on the same stage.");
                Check(offerBefore != offerAfter && after.FindNode(boon.Id).BoonPurchases == 1 &&
                    after.FindNode(boon.Id).Progress == RouteNodeProgress.Reachable &&
                    boonPage.style.display.value == DisplayStyle.None,
                    "Confirming the Boon choice did not return to the Dungeon Route with a fresh offer.");
                Check(store.TryLoad(out var reopened) && reopened.Fragments == 20 &&
                    DungeonRunEngine.GetSeriesBoonOffer(reopened, reopened.FindNode(boon.Id)) ==
                    DungeonRunEngine.GetSeriesBoonOffer(after, after.FindNode(boon.Id)), "The refreshed offer did not survive reload.");
                Render(size, "After");
                CheckSeriesCardBounds(root, size);

                // Verify Refresh button rerolls offers and decrements badge 2 -> 1.
                var offerPreRefresh = root.Q<Button>("route-node-" + boon.Id).Q<Label>(className: "series-card-title").text;
                PressSeriesButton(root.Q<Button>("series-refresh"));
                var afterRefresh = dungeon.GetRunSnapshot();
                var offerPostRefresh = root.Q<Button>("route-node-" + boon.Id).Q<Label>(className: "series-card-title").text;
                Check(afterRefresh.SeriesRefreshesUsed == 1 && root.Q<Label>("series-refresh-count").text == "1" &&
                    offerPostRefresh != offerPreRefresh, "Refresh button did not reroll stage cards or decrement badge.");
                Render(size, "AfterRefresh");

                PressSeriesButton(root.Q<Button>("route-node-" + boon.Id));
                Check(boonPage.style.display.value == DisplayStyle.None && dungeon.GetRunSnapshot().Fragments == 20,
                    "The refreshed offer ignored the remaining balance (20 Fragments).");

                // Also capture a 6-stage run mid-progress (Stage 3 Boss stage) + 1280x720 compact viewport.
                var sixStageProfile = DungeonFlowContext.CreateEntryProfile("series.kof", 1, 0, openCircuitStageCards: true);
                var sixRoster = catalog.Characters.Where(c => c.RuntimeReady && sixStageProfile.Accepts(c)).Take(4)
                    .Select((def, idx) => new RunFighterSeed { OwnedFighterId = "fixture-" + idx, Definition = def.Clone(), ResolvedStats = def.BaseStats.Clone(), Level = 40, ConstellationTier = 1 }).ToList();
                var sixRun = DungeonRunEngine.CreateRun("fixture-six", snapshot.subjectId, "start-six", sixStageProfile, 25, 901, catalog.ContentVersion, catalog.ContentHash, sixRoster, catalog.Characters, 320, true);
                sixRun.Fragments = 270;
                // Advance to Stage 3 (Boss stage) so boss card & connected track render.
                for (var s = 1; s <= 2; s++)
                {
                    var bNode = sixRun.Nodes.First(n => n.Row == s && n.Type == RouteNodeType.Battle);
                    Check(DungeonRunEngine.TryChooseNode(sixRun, bNode.Id, sixRun.Revision, "six-pick-" + s, out sixRun, out error), error);
                    var seedList = new[] { new RunFighterSeed { OwnedFighterId = sixRun.Roster[0].RunFighterId, Definition = sixRun.Roster[0].DefinitionSnapshot } };
                    Check(DungeonRunEngine.TrySetFormation(sixRun, seedList, catalog.Characters, sixStageProfile, sixRun.Revision, "six-form-" + s, out sixRun, out error), error);
                    var rList = sixRun.Roster.Select(f => new BattleFighterResult { RunFighterId = f.RunFighterId, CurrentHealth = f.CurrentHealth }).ToArray();
                    Check(DungeonRunEngine.TryApplyBattleResult(sixRun, sixRun.PendingBattleId, "six-rcpt-" + s, sixRun.Revision, "six-win-" + s, true, rList, out sixRun, out error), error);
                    foreach (var rw in sixRun.Rewards) { snapshot.items.ClaimedReceiptIds.Add(rw.Id); sixRun.PresentedRewardIds.Add(rw.Id); }
                }
                sixRun.Fragments = 270;
                dungeon.SetRun(sixRun);
                Render(size, "SixStage-Boss");

                // Verify frame-by-frame Card-Zoom Masked Transition into full-page Boss Stage Info.
                var bossNode = sixRun.Nodes.Single(n => n.Row == 3 && n.Type == RouteNodeType.Boss);
                var bossCard = dungeonDocument.rootVisualElement.Q<Button>("route-node-" + bossNode.Id);
                var bossLead = bossNode.EnemyTeamSnapshot.FirstOrDefault(f => !f.IsReserve);
                var bossChar = bossLead == null ? null : CharacterIconView.FindCharacter(bossLead.DefinitionId);
                var bossArt = bossChar == null ? null : (bossChar.FighterFull ?? bossChar.FighterPic ?? bossChar.FighterIcon);
                var transitionObj = dungeon.GetType().GetField("_stageTransition", Private)?.GetValue(dungeon) as SeriesDungeonStageTransition;
                Check(transitionObj != null, "SeriesDungeonStageTransition was not initialized.");
                dungeon.InspectNode(bossNode.Id);
                var stagePage = dungeonDocument.rootVisualElement.Q("series-stage-page");
                Check(stagePage != null && stagePage.style.display.value == DisplayStyle.Flex, "Clicking an Encounter card did not open the full-page Stage Info.");
                Check(stagePage.Q<Button>("enter-stage-button") != null && stagePage.Q("enemy-info-grid")?.Q("character-icon") != null,
                    "Full-page Stage Info is missing Prepare Team CTA or Enemy Preview.");
                Render(size, "StageInfo-Boss");

                // Sample deterministic transition keyframes from card zoom -> masked portal -> Stage Info enter.
                Call(dungeon, "CloseStagePageImmediate");
                Render(size, "Transition-Step0-Deck", false);
                transitionObj.BeginPreviewSample(bossCard, bossNode.Type, bossArt);
                foreach (var sample in new[] { (0.20f, "Transition-Step1-Zoom"), (0.48f, "Transition-Step2-Mask"), (0.76f, "Transition-Step3-Enter") })
                {
                    transitionObj.SampleForward(sample.Item1);
                    Render(size, sample.Item2);
                }
                transitionObj.EndPreviewSample();

                // Verify Back returns cleanly to the card deck.
                PressSeriesButton(stagePage.Q<Button>("stage-page-back"));
                Check(stagePage.style.display.value == DisplayStyle.None, "Stage Info Back did not close the full-page Stage Info.");

                // Verify Dungeon Route -> Boon Card transition keyframes and Reference-matched 140 Fragments scene.
                var sixBoonNode = sixRun.Nodes.Single(n => n.Row == 3 && n.Type == RouteNodeType.Boon);
                sixRun.Fragments = 200;
                dungeon.SetRun(sixRun);
                var sixRoot = dungeonDocument.rootVisualElement;
                var sixBoonCard = sixRoot.Q<Button>("route-node-" + sixBoonNode.Id);
                var sixBoonOffer = DungeonRunEngine.GetSeriesBoonOffer(sixRun, sixBoonNode);
                var boonTransitionObj = dungeon.GetType().GetField("_boonTransition", Private)?.GetValue(dungeon) as SeriesDungeonBoonTransition;
                Check(boonTransitionObj != null, "SeriesDungeonBoonTransition was not initialized.");
                PressSeriesButton(sixBoonCard);
                var sixBoonPage = sixRoot.Q("series-boon-page");
                PressSeriesButton(sixBoonPage.Q<Button>("boon-choice-1"));
                Render(size, "BoonPage-Reference140");
                Call(dungeon, "CloseBoonPageImmediate");
                Render(size, "BoonTransition-Step0-Deck", false);
                boonTransitionObj.BeginPreviewSample(sixBoonCard, sixBoonOffer);
                foreach (var sample in new[] { (0.20f, "BoonTransition-Step1-Zoom"), (0.44f, "BoonTransition-Step2-Portal"), (0.76f, "BoonTransition-Step3-Enter") })
                {
                    boonTransitionObj.SampleForward(sample.Item1);
                    Render(size, sample.Item2);
                }
                boonTransitionObj.EndPreviewSample();
                PressSeriesButton(sixBoonPage.Q<Button>("boon-confirm"));

                // Compact 1280x720 render of Stage 2 (3 cards) + Normal Stage Info + Boon Page.
                var compact = new Vector2Int(1280, 720);
                UnityEngine.Object.DestroyImmediate(_target);
                _target = new RenderTexture(compact.x, compact.y, 24, RenderTextureFormat.ARGB32);
                _target.Create();
                _settings.targetTexture = _target;
                afterRefresh.Fragments = 200;
                dungeon.SetRun(afterRefresh);
                Render(compact, "SeriesDungeon-Compact");
                var compactBoonNode = afterRefresh.Nodes.Single(n => n.Row == 2 && n.Type == RouteNodeType.Boon);
                PressSeriesButton(dungeonDocument.rootVisualElement.Q<Button>("route-node-" + compactBoonNode.Id));
                PressSeriesButton(dungeonDocument.rootVisualElement.Q("series-boon-page").Q<Button>("boon-choice-1"));
                Render(compact, "BoonPage-Compact");
                PressSeriesButton(dungeonDocument.rootVisualElement.Q("series-boon-page").Q<Button>("boon-confirm"));
                var normalNode = afterRefresh.Nodes.Single(n => n.Row == 2 && n.Type == RouteNodeType.Battle);
                dungeon.InspectNode(normalNode.Id);
                Render(compact, "StageInfo-Normal-Compact");

                File.WriteAllText(Folder + "/Verification.txt", "PASS: Combat scene opened the Series Dungeon UI, replayed a Normal victory, spent 80 → 20 Fragments on Stage 2 of 3, transitioned Dungeon Route → Choose a Boon with ScrollView effect text and selection feedback, verified Back pending-draft protection, replaced " +
                    offerBefore + " with " + offerAfter + ", refreshed 2 → 1, verified Stage Info & Boon transition keyframes, and rendered Boss + Compact layouts cleanly.");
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

        public static void RunSeriesDungeonAndPlayModesBatch()
        {
            try
            {
                var fmCount = FriendlyMatchChecks.Run();
                Debug.Log($"PASS FriendlyMatchChecks: {fmCount} assertions.");

                var outDir = Environment.GetEnvironmentVariable("UI_VERIFY_OUT");
                RunSeriesDungeonCheck();
                var sdReport = File.Exists(Folder + "/Verification.txt") ? File.ReadAllText(Folder + "/Verification.txt") : "";
                if (!sdReport.StartsWith("PASS:", StringComparison.Ordinal))
                    throw new Exception("SeriesDungeonCheck failed: " + sdReport);
                if (!string.IsNullOrEmpty(outDir))
                {
                    var sdDest = Path.Combine(outDir, "SeriesDungeon");
                    if (!string.Equals(Path.GetFullPath(Folder), Path.GetFullPath(sdDest), StringComparison.OrdinalIgnoreCase))
                    {
                        Directory.CreateDirectory(sdDest);
                        foreach (var f in Directory.GetFiles(Folder)) File.Copy(f, Path.Combine(sdDest, Path.GetFileName(f)), true);
                    }
                }

                CapturePlayModesAcrossSizes(string.IsNullOrEmpty(outDir) ? null : Path.Combine(outDir, "PlayModes"));
                CaptureLoadoutAcrossSizes(string.IsNullOrEmpty(outDir) ? null : Path.Combine(outDir, "CharacterLoadout"));
                Debug.Log("PASS RunSeriesDungeonAndPlayModesBatch: all UI checks & captures succeeded.");
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError("FAIL RunSeriesDungeonAndPlayModesBatch: " + ex);
                EditorApplication.Exit(1);
            }
        }

        private static void CapturePlayModesAcrossSizes(string exportFolder = null)
        {
            Folder = string.IsNullOrEmpty(exportFolder) ? "Temp/PlayModesVerification" : exportFolder;
            Directory.CreateDirectory(Folder);
            UiPreviewSession.Acquire();
            _original = PlayerInventoryService.Instance;
            try
            {
                _scene = EditorSceneManager.NewPreviewScene();
                var inventoryObject = new GameObject("PlayModes fixture inventory");
                SceneManager.MoveGameObjectToScene(inventoryObject, _scene);
                inventoryObject.SetActive(false);
                _inventory = inventoryObject.AddComponent<PlayerInventoryService>();
                var assets = CharacterObjectRegistrySO.LoadAll();
                var snapshot = new PlayerInventorySnapshot { subjectId = "guest:__playmodes-verify__", diamonds = 1600 };
                foreach (var asset in assets.Where(c => c != null && c.RuntimeReady))
                    snapshot.characters.Add(new OwnedCharacterRecord { definitionId = asset.DefinitionId, instanceId = "fixture-" + asset.DefinitionId });
                Set(_inventory, "snapshot", snapshot);
                Set(_inventory, "_catalog", assets);
                Set(_inventory, "_loadedSubjectId", snapshot.subjectId);
                InventoryInstance(_inventory);

                var captureSizes = new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720), new Vector2Int(768, 1024) };
                foreach (var sz in captureSizes)
                {
                    DisposeScreen();
                    _settings = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/Project/Scenes/Fixed1920PanelSettings.asset"));
                    _target = new RenderTexture(sz.x, sz.y, 24, RenderTextureFormat.ARGB32);
                    _target.Create();
                    _settings.targetTexture = _target;
                    _screen = new GameObject("Preview PlayModes " + sz.x + "x" + sz.y);
                    SceneManager.MoveGameObjectToScene(_screen, _scene);
                    _document = _screen.AddComponent<UIDocument>();
                    _document.panelSettings = _settings;
                    _document.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/Project/UI/MainMenu.uxml");
                    var controller = _screen.AddComponent<FightingAllstar.Presentation.Navigation.FrontEndController>();
                    Call(controller, "OnEnable");
                    Call(controller, "InitializeUI");

                    var root = _document.rootVisualElement;
                    FightingAllstar.Presentation.Navigation.PlayModesView.Open(root, animate: false);
                    Render(sz, "PlayModes");

                    var play = root.Q("play-screen");
                    Check(play != null && play.Q("arcade-moving-pattern") != null, "PlayModes moving pattern missing at " + sz);
                    Check(play.Q<Button>("play-dungeon") != null && play.Q<Button>("play-pvp") != null &&
                        play.Q<Button>("play-friendly") != null && play.Q<Button>("play-friendly-online") != null,
                        "PlayModes missing action buttons at " + sz);
                    Check(play.Q(className: "play-mode-tournament").Q<Button>() == null,
                        "Tournament card must remain button-less at " + sz);

                    if (sz.x >= 1280)
                    {
                        var viewport = play.worldBound;
                        foreach (var id in new[] { "play-card-dungeon", "play-card-pvp", "play-card-friendly", "play-card-tournament" })
                        {
                            var b = play.Q(id).worldBound;
                            Check(b.width > 0 && b.height > 0 && b.xMin >= viewport.xMin - 1 && b.xMax <= viewport.xMax + 1 &&
                                b.yMin >= viewport.yMin - 1 && b.yMax <= viewport.yMax + 1,
                                $"PlayModes card {id} clipped at {sz} (viewport {viewport}): {b}");
                        }
                    }

                    // Capture with an active saved dungeon run badge as well on 1920x1080.
                    if (sz.x == 1920)
                    {
                        var catalog = CharacterObjectCatalogBuilder.Load(null);
                        var run = DungeonRunEngine.CreateRun("pm-run", snapshot.subjectId, "pm-start",
                            DungeonFlowContext.CreateEntryProfile("series.kof", 1, 0, openCircuitStageCards: true),
                            25, 831, catalog.ContentVersion, catalog.ContentHash, new RunFighterSeed[0], catalog.Characters, 320, true);
                        FightingAllstar.Presentation.Navigation.MainMenuView.RefreshDungeon(root, run);
                        Render(sz, "PlayModes-ActiveRun");
                    }
                }
                File.WriteAllText(Folder + "/Verification.txt", "PASS: PlayModes verified & captured at 1920x1080, 1280x720, 768x1024.");
            }
            finally
            {
                Cleanup();
            }
        }

        private static void CaptureLoadoutAcrossSizes(string exportFolder = null)
        {
            Folder = string.IsNullOrEmpty(exportFolder) ? "Temp/LoadoutVerification" : exportFolder;
            Directory.CreateDirectory(Folder);
            UiPreviewSession.Acquire();
            _original = PlayerInventoryService.Instance;
            try
            {
                _scene = EditorSceneManager.NewPreviewScene();
                var inventoryObject = new GameObject("Loadout fixture inventory");
                SceneManager.MoveGameObjectToScene(inventoryObject, _scene);
                inventoryObject.SetActive(false);
                _inventory = inventoryObject.AddComponent<PlayerInventoryService>();
                var assets = CharacterObjectRegistrySO.LoadAll();
                var snapshot = new PlayerInventorySnapshot { subjectId = "guest:__loadout-verify__", diamonds = 1600 };
                foreach (var asset in assets.Where(c => c != null && c.RuntimeReady))
                    snapshot.characters.Add(new OwnedCharacterRecord { definitionId = asset.DefinitionId, instanceId = "fixture-" + asset.DefinitionId, level = 50, constellationTier = 1 });
                Set(_inventory, "snapshot", snapshot);
                Set(_inventory, "_catalog", assets);
                Set(_inventory, "_loadedSubjectId", snapshot.subjectId);
                InventoryInstance(_inventory);

                // Build realistic Series Dungeon encounter context so Enemy Preview, Fragments, and Session Roster populate.
                var catalog = CharacterObjectCatalogBuilder.Load(null);
                var profile = DungeonFlowContext.CreateEntryProfile("series.kof", 1, 0, openCircuitStageCards: true);
                var eligible = catalog.Characters.Where(c => c.RuntimeReady && profile.Accepts(c)).Take(8).ToList();
                var rosterSeeds = eligible.Select((d, idx) => new RunFighterSeed
                {
                    OwnedFighterId = "fixture-" + d.Id,
                    Definition = d.Clone(),
                    ResolvedStats = d.BaseStats.Clone(),
                    Level = 50,
                    ConstellationTier = 1
                }).ToList();
                var run = DungeonRunEngine.CreateRun("loadout-run", snapshot.subjectId, "loadout-start", profile, 25, 412,
                    catalog.ContentVersion, catalog.ContentHash, rosterSeeds, catalog.Characters, 320, true);
                run.Fragments = 270;
                var battleNode = run.Nodes.First(n => n.Row == 1 && n.Type == RouteNodeType.Battle);
                Check(DungeonRunEngine.TryChooseNode(run, battleNode.Id, run.Revision, "loadout-pick", out run, out var err), err);
                // Mark last fighter defeated and assign first two fighters to lineup slots 1 & 2.
                if (run.Roster.Count > 2)
                {
                    run.Formation[0] = run.Roster[0].RunFighterId;
                    run.Formation[1] = run.Roster[1].RunFighterId;
                    run.Roster[run.Roster.Count - 1].CurrentHealth = 0;
                    run.Roster[run.Roster.Count - 1].IsDefeated = true;
                }
                DungeonFlowContext.BeginDungeonFlow(profile, 25, snapshot.subjectId, 412, catalog.ContentVersion, catalog.ContentHash, catalog.Characters, 320);
                DungeonFlowContext.BeginDungeonFlowForEncounter(profile, run, null);

                var captureSizes = new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720), new Vector2Int(768, 1024) };
                foreach (var sz in captureSizes)
                {
                    DisposeScreen();
                    _settings = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/Project/Scenes/Fixed1920PanelSettings.asset"));
                    _target = new RenderTexture(sz.x, sz.y, 24, RenderTextureFormat.ARGB32);
                    _target.Create();
                    _settings.targetTexture = _target;
                    _screen = new GameObject("Preview Loadout " + sz.x + "x" + sz.y);
                    SceneManager.MoveGameObjectToScene(_screen, _scene);
                    _document = _screen.AddComponent<UIDocument>();
                    _document.panelSettings = _settings;
                    _document.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/Project/UI/CharacterLoadout.uxml");
                    var manager = _screen.AddComponent<CharacterSelectionManager>();
                    Set(manager, "_isInitialized", true);
                    var slots = new System.Collections.Generic.List<CharacterSlot>();
                    for (var i = 0; i < 4; i++)
                    {
                        var go = new GameObject("Fixture formation " + i);
                        go.transform.SetParent(_screen.transform);
                        go.SetActive(false);
                        slots.Add(new CharacterSlot { SlotName = "Slot " + i, LoadOutPosition = go.AddComponent<CharacterLoadOut>() });
                    }
                    Set(manager, "characterSlots", slots);
                    Call(manager, "RestoreSavedFormation");
                    var view = _screen.AddComponent<FightingAllstar.Presentation.Loadout.CharacterLoadoutView>();
                    Call(view, "OnEnable");
                    Call(view, "InitializeUI");

                    var root = _document.rootVisualElement;
                    Render(sz, "TeamSetup");

                    var viewport = root.worldBound;
                    Check(root.Q("arcade-moving-pattern") != null, "CharacterLoadout is missing moving pattern backdrop.");
                    Check(root.Q("inventory-rarity") != null && root.Q("inventory-attribute") != null &&
                        root.Q("inventory-season") != null && root.Q("inventory-sort-btn") != null && root.Q("fighter-search") != null,
                        "CharacterLoadout is missing CharacterInventory Filter/Sort/Search controls.");
                    Check(root.Q<ScrollView>("formation-scroll") == null, "Formation must stay in one horizontal row without a ScrollView.");

                    var positions = Enumerable.Range(0, 4).Select(i => root.Q("formation-position-" + i)).ToList();
                    for (var i = 0; i < positions.Count; i++)
                    {
                        Check(positions[i] != null && Math.Abs(positions[i].worldBound.y - positions[0].worldBound.y) < 1.5f,
                            "Formation positions wrapped into different rows at " + sz);
                        if (i > 0) Check(positions[i].worldBound.xMin >= positions[i - 1].worldBound.xMax - 1f, "Formation positions overlap at " + sz);
                    }
                    Check(root.Q("loadout-play").worldBound.yMax <= viewport.yMax + 1f, "Start Challenge CTA clipped at " + sz);

                    var deadDefId = run.Roster[run.Roster.Count - 1].DefinitionId;
                    var grid = root.Q("collection-grid");
                    var deadCard = grid.Q("character-" + deadDefId);
                    Check(deadCard != null && deadCard.Q("defeated-cross") != null && !deadCard.enabledSelf &&
                        grid.Children().Last().name == deadCard.name, "Defeated fighter card is not disabled, crossed out, or sorted last.");

                    if (sz.x == 1920)
                    {
                        // Verify Active Team Info opens Character Inspector for the selected slot's character.
                        PressSeriesButton(root.Q<Button>("active-character-equipment"));
                        var lookup = root.Q("character-lookup");
                        Check(lookup != null, "Active Team Info did not open Character Inspector.");
                        Render(sz, "TeamSetup-Inspector");
                        if (lookup.userData is Action closeLookup) closeLookup();
                        else lookup.RemoveFromHierarchy();

                        // Verify Sort/Order/Reset popover from CharacterInventory opens cleanly.
                        PressSeriesButton(root.Q<Button>("inventory-sort-btn"));
                        var sortScrim = root.Q("inventory-sort-scrim");
                        Check(sortScrim != null && sortScrim.style.display.value == DisplayStyle.Flex,
                            "CharacterInventory Sort popover did not open.");
                        Render(sz, "TeamSetup-SortPopover");
                        PressSeriesButton(root.Q<Button>("inventory-sort-btn"));

                        // Verify Team Suggestions opens as an absolute popup window (does not compress workspace).
                        var wsWidthBefore = root.Q("loadout-workspace").worldBound.width;
                        PressSeriesButton(root.Q<Button>("toggle-team-suggestions"));
                        var modal = root.Q("meta-suggestion-modal");
                        Check(modal != null && modal.style.display.value == DisplayStyle.Flex &&
                            modal.resolvedStyle.position == Position.Absolute,
                            "Team Suggestions did not open as an absolute popup window.");
                        Render(sz, "TeamSetup-SuggestionsPopup");
                        Check(Math.Abs(root.Q("loadout-workspace").worldBound.width - wsWidthBefore) < 1f,
                            "Team Suggestions popup compressed the main workspace.");
                        PressSeriesButton(root.Q<Button>("meta-drawer-close"));
                    }
                }
                File.WriteAllText(Folder + "/Verification.txt", "PASS: CharacterLoadout verified & captured at 1920x1080, 1280x720, 768x1024 with Inspector & Team Suggestions popup.");
            }
            finally
            {
                DungeonFlowContext.Clear();
                Cleanup();
            }
        }
    }
}
