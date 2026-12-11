using System;
using System.IO;
using System.Linq;
using System.Reflection;
using FightingAllstar.Presentation.Loadout;
using FightingAllstar.Presentation.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.EditorTools
{
    public static partial class ScreenLayoutPreview
    {
        [MenuItem("Fighting Allstar/Validation/Character Lookup and Equipment")]
        public static void ValidateCharacterLookup()
        {
            if (UiPreviewSession.IsBusy || EditorApplication.isPlaying || EditorApplication.isCompiling) return;
            const string heroKey = "MainMenu.LastHeroDefinitionId";
            var hero = PlayerPrefs.GetString(heroKey, "");
            var subject = "guest:lookup-fixture-" + Guid.NewGuid().ToString("N");
            var path = PlayerInventoryService.GetSavePath(subject);
            try
            {
                Start(true);
                if (!_running) return;
                _running = false;
                Folder = "Artifacts/CharacterLookup";
                Directory.CreateDirectory(Folder);
                Set(_inventory, "_loadedSubjectId", subject);
                _inventory.Snapshot.subjectId = subject;
                _inventory.Snapshot.items.Coins = 10000000;
                Screens = new[] { "CharacterInventory", "CharacterLoadout", "GachaBanner", "DungeonEntry", "DungeonRouteMap" };
                for (_index = 0; _index < Screens.Length * Sizes.Length; _index++)
                {
                    Build();
                    var root = _document.rootVisualElement;
                    var size = Sizes[_index / Screens.Length];
                    var screen = Screens[_index % Screens.Length];
                    Render(size, screen, false);
                    switch (screen)
                    {
                        case "CharacterInventory": CheckCharacterSwitching(root, size); break;
                        case "CharacterLoadout": CheckFormationEquipment(root, size); break;
                        default: CheckLookup(root, screen, size); break;
                    }
                    Results.Add("PASS " + screen + " " + size);
                }
                File.WriteAllLines(Folder + "/Verification.txt", Results);
                Debug.Log("Character lookup and equipment checks passed.");
            }
            catch (Exception ex)
            {
                File.WriteAllLines(Folder + "/Verification.txt", Results.Concat(new[] { "FAIL " + ex }));
                Debug.LogException(ex);
            }
            finally
            {
                if (UiPreviewSession.IsBusy) Cleanup();
                if (File.Exists(path)) File.Delete(path);
                if (File.Exists(path + ".tmp")) File.Delete(path + ".tmp");
                if (string.IsNullOrEmpty(hero)) PlayerPrefs.DeleteKey(heroKey); else PlayerPrefs.SetString(heroKey, hero);
                PlayerPrefs.Save();
            }
        }

        private static void Press(Button button)
        {
            Check(button != null && button.enabledInHierarchy, "Button missing or disabled: " + button?.name);
            typeof(Clickable).GetMethod("Invoke", Private).Invoke(button.clickable, new object[] { null });
        }

        private static void CheckCharacterSwitching(VisualElement root, Vector2Int size)
        {
            var grid = root.Q("inventory-grid");
            var first = grid.Q<Button>(className: "character-grid-card");
            Check(grid.Q(className: "character-grid-name") == null && first.Q<Label>("slot-label").text.Contains("\nC"), "Inventory badge or name.");
            Render(size, "Inventory");
            Press(first);
            var hub = root.Q("character-hub");
            Render(size, "Inspector");
            Check(hub.Q<Image>("hub-attribute").sprite != null, "Attribute missing.");
            Check(!hub.Q<Label>("hub-kit-level").text.Contains("C"), "Unexpected constellation suffix on level.");
            var name = hub.Q<Label>("hub-name").text;
            Press(hub.Q<Button>("hub-next"));
            Check(hub.Q<Label>("hub-name").text != name, "Next failed.");
            Press(hub.Q<Button>("hub-previous"));
            Check(hub.Q<Label>("hub-name").text == name, "Previous failed.");
            Press(hub.Q<Button>("hub-tab-upgrade"));
            var record = _inventory.Snapshot.FindDefinition(first.name.Substring("character-".Length));
            var row = hub.Q("hub-upgrade-stats")[0];
            var level = record.level;
            for (var i = 0; i < 3; i++) Press(hub.Q<Button>("hub-upgrade-action"));
            Check(record.level == level + 3 && root.Q("cc-change-feedback").style.display == DisplayStyle.Flex, "Rapid level/CC update failed.");
            Check(grid[0] == first && (record.level == record.levelCap || hub.Q("hub-upgrade-stats")[0] == row), "Upgrade rebuilt the grid or stat rows.");
            Render(size, "Upgrade");
            Press(root.Q<Button>("account-back"));
            Check(grid.Q<Button>(first.name).Q<Label>("slot-label").text.StartsWith("Lv " + record.level + "\n"), "Stale level badge.");
        }

        private static void CheckFormationEquipment(VisualElement root, Vector2Int size)
        {
            var manager = _screen.GetComponent<CharacterSelectionManager>();
            manager.GetSlot(1).AssignedCharacter = manager.GetSlot(2).AssignedCharacter = null;
            var view = _screen.GetComponent<CharacterLoadoutView>();
            Call(view, "Refresh");
            var open = root.Q<Button>("active-character-equipment");
            Render(size, "Formation");
            Check(open.worldBound.xMin >= 0 && open.worldBound.xMax <= size.x, "Equipment button clipped.");
            Press(open);
            Render(size, "Equipment");
            var header = root.Q("account-header").worldBound;
            var navigation = root.Q("hub-navigation").worldBound;
            foreach (var tile in root.Query<Button>(className: "artifact-equipment-slot").ToList())
                Check(!tile.worldBound.Overlaps(header) && !tile.worldBound.Overlaps(navigation), "Slot obstructs the header or navigation.");
            Press(root.Q<Button>("artifact-slot-0"));
            Check(root.Q("artifact-picker-overlay") != null, "Equipment picker did not open.");
            Press(root.Q<Button>("hub-next"));
            Check(root.Q("artifact-equipment-inventory") == null && root.Q("hub-portrait").style.display != DisplayStyle.None, "Fighter switch left the equipment picker open.");
            Check(root.Q<Label>("hub-name").text == manager.GetSlot(3).AssignedCharacter.FighterName, "Did not skip empty slots.");
            Check(root.Q("hub-page-artifacts").style.display == DisplayStyle.Flex, "Lost artifacts tab.");
            Press(root.Q<Button>("hub-next"));
            Check(root.Q<Label>("hub-name").text == manager.GetSlot(0).AssignedCharacter.FighterName, "Did not wrap.");
            Press(root.Q<Button>("account-back"));
            Check(root.Q("formation-screen").style.display == DisplayStyle.Flex, "Formation not restored.");
            manager.GetSlot(3).AssignedCharacter = null;
            Call(view, "Refresh"); Press(open);
            Check(!root.Q<Button>("hub-next").enabledSelf, "Single fighter can cycle.");
            Press(root.Q<Button>("account-back"));
            manager.GetSlot(0).AssignedCharacter = null;
            Call(view, "Refresh");
            Check(!open.enabledSelf, "Empty formation can open equipment.");
        }

        private static void CheckLookup(VisualElement root, string screen, Vector2Int size)
        {
            if (screen == "GachaBanner") Press(root.Q<Button>("details"));
            if (screen == "DungeonEntry") Press(root.Q<Button>("preview-details"));
            var grid = root.Q(screen == "GachaBanner" ? "details-panel" : screen == "DungeonEntry" ? "dungeon-preview-grid" : "enemy-info-grid");
            var before = JsonUtility.ToJson(_inventory.Snapshot);
            var fighter = grid.Query<Button>(className: "character-grid-card").ToList()
                .FirstOrDefault(b => _inventory.Snapshot.FindDefinition(b.name.Substring("character-".Length)) != null);
            Check(fighter != null, "No inspectable fighter in " + screen);
            Press(fighter);
            var popup = root.Q(className: "character-lookup");
            Check(popup != null && popup.Q(className: "lookup-teams") != null && popup.Q(className: "hub-identity-tags") != null, "Missing lookup sections.");
            Render(size, screen + "Lookup");
            var bounds = popup.Q(className: "lookup-dialog").worldBound;
            Check(bounds.width > 0 && bounds.height > 0 && bounds.yMin >= 0 && bounds.yMax <= size.y + 1, "Lookup clipped.");
            Press(popup.Q<Button>("lookup-secondary-stats"));
            Check(popup.Q("hub-detail-stat-Pierce") != null, "Secondary stats missing.");
            if (screen == "GachaBanner") Render(size, "SecondaryStats");
            Press(popup.Q<Button>("hub-detail-close"));
            foreach (var button in new[] { "lookup-card-1", "lookup-card-2", "lookup-card-0", "lookup-passive" })
            {
                Press(popup.Q<Button>(button));
                if (button != "lookup-passive") Press(popup.Q<Button>("hub-detail-rank-3"));
                if (button == "lookup-card-1" && screen == "GachaBanner") Render(size, "Skill");
                Check(!string.IsNullOrWhiteSpace(popup.Q<Label>(className: "hub-tooltip-description").text), "Empty kit details.");
                Press(popup.Q<Button>("hub-detail-close"));
                Check(popup.Q("hub-detail-overlay") == null, "Card remained after close.");
            }
            Press(popup.Q<Button>(className: "lookup-close"));
            Check(popup.parent == null && before == JsonUtility.ToJson(_inventory.Snapshot), "Lookup remained open or mutated inventory.");
        }
    }
}
