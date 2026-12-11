#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using FightingAllstar.Core.Run;
using FightingAllstar.Core.Content;
using FightingAllstar.Presentation.Navigation;
using FightingAllstar.Presentation.Route;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

// Copied only to the isolated batch project. Account saving is disabled on the in-memory fixture.
public static class ObtainFlowIntegrationChecks
{
    private const BindingFlags IP = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags SP = BindingFlags.Static | BindingFlags.NonPublic;
    private static UIDocument _document;
    private static PanelSettings _settings;

    public static IEnumerable<object> Run()
    {
        var original = PlayerInventoryService.Instance;
        var scene = EditorSceneManager.NewPreviewScene();
        var fixture = new GameObject("Obtain flow fixture inventory"); fixture.SetActive(false);
        SceneManager.MoveGameObjectToScene(fixture, scene);
        var inventory = fixture.AddComponent<PlayerInventoryService>();
        var snapshot = new PlayerInventorySnapshot { subjectId = "__obtain_memory_fixture__", diamonds = 1600, featuredGuaranteeProgress = 299, selectorEntitlements = 1 };
        var catalog = CharacterObjectRegistrySO.LoadAll();
        snapshot.characters.Add(new OwnedCharacterRecord { instanceId = "obtain-existing-starter", definitionId = catalog.First(c => c != null && c.FighterRarity == FighterRarity.R).DefinitionId });
        Set(inventory, "snapshot", snapshot); Set(inventory, "_catalog", catalog);
        Set(inventory, "_loadedSubjectId", null); // SaveCurrent returns before touching the account filesystem.
        typeof(PlayerInventoryService).GetField("_instance", SP).SetValue(null, inventory);
        var screen = new GameObject("Obtain flow fixture UI"); SceneManager.MoveGameObjectToScene(screen, scene);
        _document = screen.AddComponent<UIDocument>();
        _settings = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/Project/Scenes/Fixed1920PanelSettings.asset"));
        var texture = new RenderTexture(1280, 720, 24); texture.Create(); _settings.targetTexture = texture;
        _document.panelSettings = _settings;
        _document.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/Project/UI/GachaBanner.uxml");
        FrontEndController front = null; DungeonRouteMapController route = null;
        var runPath = Path.GetFullPath("Temp/obtain-flow-fixture-run.json");
        var notes = new List<string>();
        try
        {
            Pump(); yield return null;
            front = screen.AddComponent<FrontEndController>();
            var banner = AssetDatabase.LoadAssetAtPath<SummonBannerConfigurationSO>("Assets/Project/Data/Economy/KofBannerConfiguration.asset");
            var other = AssetDatabase.LoadAssetAtPath<SummonBannerConfigurationSO>("Assets/Project/Data/Economy/TekkenBannerConfiguration.asset");
            Set(front, "bannerConfiguration", banner);
            Set(front, "availableBanners", new List<SummonBannerConfigurationSO> { other });
            inventory.GetOwnedDefinitions();
            Call(front, "OnEnable");
            Call(front, "InitializeUI");
            Pump(); yield return null;
            var root = _document.rootVisualElement;
            var track = inventory.GetPity(banner);
            Check(track != null && track.pulls == 299 && track.Ready(300) == 1 && track.Ready(50) == 1 &&
                inventory.GetPity(other) == null && snapshot.selectorEntitlements == 0, "Legacy pity was lost or shared.");
            Check(root.Query<Button>(className: "pity-tile").ToList().Count == 6 &&
                root.Q("banner-title") == null && root.Q("gacha-preview-grid") == null, "Incorrect banner layout.");
            var fighter = banner.RarityPools.First(p => p.Rarity == FighterRarity.SSR).Characters.First();
            var foreign = other.RarityPools.First(p => p.Rarity == FighterRarity.SSR).Characters.First();
            Check(!inventory.TryClaimPity(banner, 300, foreign, out _, out _, out _) && track.Ready(300) == 1,
                "A foreign SSR consumed the selector.");
            Check(!inventory.TryClaimPity(other, 50, null, out _, out _, out _), "Banner shared its reward.");
            Check(root.Q(className: "pity-caption") == null && root.Q("pity-50").Q(className: "pity-status") != null,
                "Claim state must overlay the icon.");
            Capture(texture, "BannerPity");
            var extra = new BannerPity();
            extra.AddPulls(610);
            Check(extra.pulls == 10 && extra.pending.All(count => count == 2),
                "Unclaimed rewards did not stack over multiple cycles.");
            track.pending[0]++;
            var materialButton = root.Q<Button>("pity-50");
            typeof(Clickable).GetMethod("Invoke", IP).Invoke(materialButton.clickable, new object[] { null });
            var materials = (SummonSequenceView)Get(front, "_summonSequence");
            materials.Skip();
            Check(materials.IsAwaitingClose && track.Ready(50) == 1 && snapshot.items.Materials.Sum(i => i.Amount) == 10,
                "Clicking a material tile must present exactly one grant.");
            materials.Close();
            var closeDeadline = EditorApplication.timeSinceStartup + 3;
            while ((bool)Get(front, "_busy") && EditorApplication.timeSinceStartup < closeDeadline) { Pump(); yield return null; }
            Check(!(bool)Get(front, "_busy"), "Material receipt kept the controls locked.");
            foreach (var threshold in new[] { 50, 100, 150, 200, 250 })
            {
                Check(inventory.TryClaimPity(banner, threshold, null, out var grant, out var items, out var error), error);
                if (threshold == 100 || threshold == 200)
                    Check(banner.RarityPools.First(p => p.Rarity == FighterRarity.SSR).Characters.Contains(grant.Character),
                        "Random SSR came from another banner.");
                else
                {
                    var kind = threshold == 50 ? ItemKind.SubPhaseMaterial : threshold == 150 ? ItemKind.SeriesMaterial : ItemKind.PhaseMaterial;
                    Check(items.Items.All(i => ItemCatalog.Find(i.ItemId).Kind == kind && snapshot.items.Amount(i.ItemId) >= i.Amount) &&
                        items.Items.Sum(i => i.Amount) == (threshold == 50 ? 10 : threshold == 150 ? 5 : 7), "Wrong material grant.");
                }
                Check(!inventory.TryClaimPity(banner, threshold, null, out _, out _, out _), "Repeated milestone granted twice.");
            }
            notes.Add("PASS Independent banner migration, materials, random SSR pools, selector eligibility and double-claim rejection.");
            snapshot.characters.RemoveAll(c => c.definitionId == fighter.DefinitionId);
            for (var scenario = 0; scenario < 3; scenario++)
            {
                if (scenario == 1) snapshot.FindDefinition(fighter.DefinitionId).constellationTier = 4;
                track.pending[5] = 1;
                var beforeCoins = inventory.Coins;
                Call(front, "ShowSelectors");
                Pump(); yield return null;
                var card = root.Q<Button>("character-" + fighter.DefinitionId);
                Check(card != null && card.enabledInHierarchy && (card.Q(className: "pity-unowned") != null) == (scenario == 0),
                    "Ownership shade or eligibility is incorrect.");
                Check(root.Q(className: "pity-ownership") == null, "Unexpected ownership text.");
                if (scenario == 1)
                {
                    var overlay = root.Q("details-overlay");
                    FightingAllstar.Presentation.ScreenMotion.Cancel(overlay);
                    FightingAllstar.Presentation.ScreenMotion.Cancel(overlay[0]);
                    Capture(texture, "PityRoster");
                }
                typeof(Clickable).GetMethod("Invoke", IP).Invoke(card.clickable, new object[] { null });
                var sequence = (SummonSequenceView)Get(front, "_summonSequence");
                Check(sequence != null && sequence.IsPlaying && (bool)Get(front, "_busy"), "Pity claim bypassed obtain presentation/input lock.");
                Call(front, "ClaimSelector", fighter);
                Check(track.Ready(300) == 0 && snapshot.diamonds == 1600 && track.pulls == 299,
                    "Pity presentation spent currency, changed paid progress or repeated the claim.");
                Call(sequence, "AdvancePlayback", 120f);
                Check(sequence.IsAwaitingRevealInput, "Pity SSR does not stop for input after its reveal.");
                var receipt = _document.rootVisualElement.Q<SummonRewardItemView>().Receipt;
                Check(receipt.IsNew == (scenario == 0), "Pity claim classified ownership after granting the fighter.");
                if (scenario == 1) Check(receipt.EarnedCrest && receipt.Coins == 0 && snapshot.FindDefinition(fighter.DefinitionId).constellationCrests == 1,
                    "Pity duplicate did not display the final crest.");
                if (scenario == 2) Check(receipt.Coins == 15000 && inventory.Coins == beforeCoins + 15000 && inventory.GetCharacterDupeAmount(fighter.DefinitionId) == 0,
                    "Post-C5 pity duplicate did not display the coin grant.");
                Call(sequence, "AdvancePremium"); Call(sequence, "AdvancePlayback", 120f);
                Check(sequence.IsAwaitingClose && (bool)Get(front, "_busy"), "Pity claim did not retain its final obtain grid.");
                sequence.Close();
                var deadline = EditorApplication.timeSinceStartup + 3;
                while ((bool)Get(front, "_busy") && EditorApplication.timeSinceStartup < deadline) { Pump(); yield return null; }
                Check(!(bool)Get(front, "_busy"), "Pity close did not restore summon input.");
            }
            notes.Add("PASS Pity claim uses X/reveal/grid for NEW, final crest and coin duplicates; repeated claim is blocked; no currency/progress change; tap holds and close restores input.");
            var previous = snapshot.diamonds;
            snapshot.diamonds += 160;
            Call(front, "Summon", 10);
            var paid = (SummonSequenceView)Get(front, "_summonSequence");
            var skip = root.Q<Button>("summon-skip");
            typeof(Clickable).GetMethod("Invoke", IP).Invoke(skip.clickable, new object[] { null });
            using (var click = ClickEvent.GetPooled()) { click.target = skip; skip.SendEvent(click); }
            Pump();
            Check(paid.IsAwaitingClose && (bool)Get(front, "_busy") && root.Query<SummonRewardItemView>().ToList().Count == 10,
                "Skip click dismissed the receipt.");
            Check(snapshot.diamonds == previous - 1440 && track.pulls == 9 && track.Ready(300) == 1, "Ten-pull rollover failed.");
            Check(inventory.TrySummon(1, other, out _, out _) && inventory.GetPity(other).pulls == 1 && track.pulls == 9,
                "Second banner advanced the first.");
            var restored = JsonUtility.FromJson<PlayerInventorySnapshot>(JsonUtility.ToJson(snapshot));
            Check(restored.bannerPity.Find(p => p.bannerId == banner.BannerId).Ready(300) == 1, "Pending reward lost on reload.");
            foreach (var rarity in new[] { FighterRarity.R, FighterRarity.SR, FighterRarity.SSR })
            {
                var copy = catalog.First(c => c != null && c.FighterRarity == rarity);
                var owned = snapshot.FindDefinition(copy.DefinitionId) ?? inventory.GrantCharacter(copy);
                owned.constellationTier = 5;
                var before = inventory.Coins;
                inventory.GrantCharacter(copy);
                Check(inventory.Coins - before == (rarity == FighterRarity.R ? 500 : rarity == FighterRarity.SR ? 1500 : 15000),
                    "Wrong overflow rate for " + rarity);
            }
            notes.Add("PASS Paid reveal-all, separate close, rollover, independent pulls, JSON reload and R/SR/SSR overflow coins.");
            ((SummonSequenceView)Get(front, "_summonSequence"))?.Dispose();
            Call(front, "OnDisable");
            UnityEngine.Object.DestroyImmediate(front); front = null;

            route = screen.AddComponent<DungeonRouteMapController>();
            Set(route, "_document", _document); Set(route, "_store", new LocalRunStateStore(runPath));
            var run = new RunState { RunId = "obtain-flow-fixture", ProfileId = "dungeon.open-circuit" };
            for (var i = 0; i < 2; i++)
            {
                var reward = FightingAllstar.EditorTools.SummonSequencePreview.CreateItemReceipt(false);
                reward.Id = "obtain-flow-receipt-" + i;
                run.Rewards.Add(reward); snapshot.items.ClaimedReceiptIds.Add(reward.Id);
            }
            Set(route, "_run", run);
            var accountBefore = JsonUtility.ToJson(snapshot);
            Call(route, "ShowPendingRewards");
            for (var i = 0; i < 2; i++)
            {
                var sequence = (SummonSequenceView)Get(route, "_rewardSequence");
                Check(sequence != null && sequence.IsPlaying, "Dungeon reward bypasses the shared animated obtain board.");
                sequence.Skip(); Pump();
                Check(sequence.IsAwaitingClose && !sequence.IsAwaitingRevealInput, "Dungeon item receipt does not wait on its white obtain panel.");
                var artifact = _document.rootVisualElement.Q<Button>(className: "artifact-item-tile");
                typeof(Clickable).GetMethod("Invoke", IP).Invoke(artifact.clickable, new object[] { null }); Pump();
                Check(_document.rootVisualElement.Q("item-tooltip-overlay") != null && sequence.IsAwaitingClose,
                    "Dungeon artifact cannot be inspected without dismissing obtain.");
                var tooltip = _document.rootVisualElement.Q("item-tooltip-overlay");
                FightingAllstar.Presentation.ItemRewardView.CloseTooltip(_document.rootVisualElement);
                var tooltipDeadline = EditorApplication.timeSinceStartup + 3;
                while (tooltip?.panel != null && EditorApplication.timeSinceStartup < tooltipDeadline) { Pump(); yield return null; }
                if (i == 0)
                {
                    var blank = _document.rootVisualElement.panel.Pick(new Vector2(12, 360));
                    var obtain = _document.rootVisualElement.Q("summon-sequence");
                    Check(blank != null && (blank == obtain || obtain.Contains(blank)), "Obtain background does not block underlying dungeon controls: " + blank?.name);
                    using (var tap = ClickEvent.GetPooled()) { tap.target = blank; blank.SendEvent(tap); }
                }
                else sequence.Close();
                var deadline = EditorApplication.timeSinceStartup + 3;
                while (route.GetRunSnapshot().PresentedRewardIds.Count <= i && EditorApplication.timeSinceStartup < deadline) { Pump(); yield return null; }
                Check(route.GetRunSnapshot().PresentedRewardIds.Count == i + 1, "Dungeon close did not acknowledge exactly its displayed receipt.");
            }
            Call(route, "ShowPendingRewards");
            Check(Get(route, "_rewardSequence") == null, "Acknowledged dungeon rewards reopen on resume.");
            Check(JsonUtility.ToJson(snapshot) == accountBefore, "Dungeon presentation or acknowledgment granted rewards again.");
            notes.Add("PASS Dungeon grants use shared white obtain, artifact inspection works, close acknowledges each saved receipt once, no inventory grant/replay.");
            File.WriteAllLines("Artifacts/SummonSequence/ObtainFlows.txt", notes.Concat(new[] { "PASS" }));
        }
        finally
        {
            if (front != null) { ((SummonSequenceView)Get(front, "_summonSequence"))?.Dispose(); UnityEngine.Object.DestroyImmediate(front); }
            if (route != null) { ((SummonSequenceView)Get(route, "_rewardSequence"))?.Dispose(); UnityEngine.Object.DestroyImmediate(route); }
            typeof(PlayerInventoryService).GetField("_instance", SP).SetValue(null, original);
            DungeonFlowContext.Clear();
            UnityEngine.Object.DestroyImmediate(screen); UnityEngine.Object.DestroyImmediate(fixture);
            texture.Release(); UnityEngine.Object.DestroyImmediate(texture); UnityEngine.Object.DestroyImmediate(_settings);
            EditorSceneManager.ClosePreviewScene(scene);
            foreach (var path in new[] { runPath, runPath + ".tmp", runPath + ".bak" }) if (File.Exists(path)) File.Delete(path);
        }
    }

    private static void Capture(RenderTexture target, string name)
    {
        var active = RenderTexture.active;
        var pixels = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
        try
        {
            RenderTexture.active = target;
            GL.Clear(true, true, Color.clear);
            Pump();
            var panel = _document.rootVisualElement.panel;
            panel.GetType().GetMethod("Repaint", IP, null, new[] { typeof(Event) }, null)?.Invoke(panel, new object[] { new Event { type = EventType.Repaint } });
            panel.GetType().GetMethod("Render", IP, null, Type.EmptyTypes, null)?.Invoke(panel, null);
            RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            pixels.Apply();
            File.WriteAllBytes("Artifacts/SummonSequence/" + name + ".png", pixels.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = active;
            UnityEngine.Object.DestroyImmediate(pixels);
        }
    }

    private static void Pump()
    {
        typeof(PanelSettings).GetMethod("ApplyPanelSettings", IP)?.Invoke(_settings, null);
        var panel = _document.rootVisualElement.panel;
        panel?.GetType().GetMethod("Update", IP, null, Type.EmptyTypes, null)?.Invoke(panel, null);
    }
    private static object Get(object target, string field) => target.GetType().GetField(field, IP).GetValue(target);
    private static void Set(object target, string field, object value) => target.GetType().GetField(field, IP).SetValue(target, value);
    private static object Call(object target, string method, params object[] args) => target.GetType().GetMethod(method, IP).Invoke(target, args);
    private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
#endif
