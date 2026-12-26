using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Navigation
{
    /// <summary>Owned fighter details and persisted level/cap progression.</summary>
    public static class CharacterHubView
    {
        private static readonly string[] Tabs = { "kit", "upgrade", "constellation", "artifacts" };
        public static void Show(VisualElement root, CharacterObject character,
            IReadOnlyList<CharacterObject> roster = null, Action returnToFormation = null)
        {
            var panel = root?.Q("character-hub");
            if (panel == null || character == null || PlayerInventoryService.Instance?.FindOwnedByDefinition(character.DefinitionId) == null) return;
            if (!(panel.userData is Binding)) panel.userData = new Binding(root, panel);
            ((Binding)panel.userData).Show(character, roster ?? PlayerInventoryService.Instance.GetOwnedDefinitions(), returnToFormation);
        }

        private sealed class Binding
        {
            private readonly VisualElement _root, _panel, _inventory;
            private readonly CombatClassFeedback _ccFeedback;
            private readonly CharacterHubMotion _motion;
            private MainMenuCharacterPresenter _portrait;
            private CharacterObject _character;
            private int _previewTier, _index;
            private List<CharacterObject> _roster;
            private Action _returnToFormation;
            private string _tab;
            private CharacterDefinition _definition;
            private bool _open, _subscribed, _upgrading;
            private string _previousSection;
            private OwnedCharacterRecord Owned => PlayerInventoryService.Instance?.Snapshot?.FindDefinition(_character.DefinitionId);
            private int Level => Owned?.level ?? 1;
            private int Cap => Owned?.levelCap ?? 10;
            private int Tier => Mathf.Clamp(Owned?.constellationTier ?? 0, 0, 5);

            public Binding(VisualElement root, VisualElement panel)
            {
                _root = root; _panel = panel; _inventory = root.Q("character-inventory");
                _ccFeedback = new CombatClassFeedback(root);
                _motion = new CharacterHubMotion(panel);
                var page = panel.Q(className: "hub-page");
                page.RegisterCallback<GeometryChangedEvent>(evt =>
                {
                    var size = evt.newRect.size;
                    page.EnableInClassList("hub-small", size.x < 1660 || size.y < 960);
                    page.EnableInClassList("hub-tall", size.x < size.y);
                });
                panel.Q(className: "hub-top").style.display = _inventory == null ? DisplayStyle.None : DisplayStyle.Flex;
                Click("hub-close", Back);
                Click("hub-previous", () => Step(-1));
                Click("hub-next", () => Step(1));
                foreach (var tab in Tabs) { var selected = tab; Click("hub-tab-" + tab, () => SelectTab(selected)); }
                Click("hub-stat-details", () => CharacterDetailPopup.Stats(_panel, PlayerInventoryService.Instance.GetCharacterStats(_character)));
                Click("hub-passive-button", () => CharacterDetailPopup.Passive(_panel, _character, Tier, _definition));
                for (var slot = 0; slot <= 2; slot++)
                {
                    var selected = slot;
                    var card = panel.Q("hub-card-" + slot)?.Q<Button>("card-button");
                    if (card != null) card.clicked += () => CharacterDetailPopup.Card(_panel, _character, selected, selected == 0 ? Tier : 1, Tier, _definition);
                }
                Click("hub-upgrade-action", () => Upgrade(Level == Cap && Cap < CharacterProgression.MaxLevel));
                Click("hub-constellation-upgrade", UpgradeConstellation);
                for (var tier = 0; tier <= 5; tier++)
                {
                    var selected = tier; Click("hub-constellation-" + tier, () => PreviewTier(selected));
                }
                panel.RegisterCallback<KeyDownEvent>(evt =>
                {
                    if (!_open || evt.keyCode != KeyCode.Escape) return;
                    if (!ArtifactWorkshopView.CloseOverlays(_root) && !CharacterDetailPopup.Close(_panel)) Close(); evt.StopPropagation();
                }, TrickleDown.TrickleDown);
                panel.RegisterCallback<AttachToPanelEvent>(_ => Subscribe());
                panel.RegisterCallback<DetachFromPanelEvent>(_ =>
                {
                    _motion.Finish();
                    ReleasePortrait();
                    Unsubscribe();
                });
                if (panel.panel != null) Subscribe();
            }

            public void Show(CharacterObject character, IReadOnlyList<CharacterObject> roster, Action returnToFormation)
            {
                _motion.Finish();
                if (!_open) _previousSection = _root.Q<Label>("section-title")?.text;
                _returnToFormation = returnToFormation;
                _roster = roster.Where(c => c != null && c.RuntimeReady && PlayerInventoryService.Instance.Snapshot.FindDefinition(c.DefinitionId) != null)
                    .GroupBy(c => c.DefinitionId).Select(g => g.First()).ToList();
                _index = _roster.FindIndex(c => c.DefinitionId == character.DefinitionId);
                if (_index < 0) return;
                _open = true;
                var previous = _inventory ?? _root.Q("formation-screen");
                if (_inventory == null && previous != null) previous.style.display = DisplayStyle.None;
                var section = _root.Q<Label>("section-title");
                if (section != null) section.text = "FIGHTER DETAILS";
                AccountHeaderView.OverrideBack(_root, this, Back, _inventory != null ? "Back to characters" : "Back to formation");
                _panel.style.display = DisplayStyle.Flex;
                BindCharacter(_inventory != null ? "kit" : "artifacts");
                if (_inventory != null && _open)
                    _motion.Reveal(_inventory, _tab, MainMenuAttributeTheme.For(character.FighterAttribute).ShadowColor, true);
            }

            private void Step(int direction)
            {
                if (!_open || _roster.Count < 2) return;
                _motion.Finish();
                ArtifactWorkshopView.CloseAll(_root);
                _motion.Switch(_tab, direction, true, () =>
                {
                    _index = (_index + direction + _roster.Count) % _roster.Count;
                    BindCharacter(_tab);
                    _panel.Q<Button>(direction > 0 ? "hub-next" : "hub-previous").Focus();
                    return _tab;
                });
            }

            private void BindCharacter(string tab)
            {
                ArtifactWorkshopView.CloseAll(_root);
                _character = _roster[_index];
                if (Owned == null) { Close(); return; }
                _definition = Content.CharacterObjectCatalogBuilder.CreateDefinition(_character);
                _previewTier = Tier;
                _portrait ??= new MainMenuCharacterPresenter(_panel.Q<Image>("hub-art"), _panel.Q<Image>("hub-shadow"));
                _portrait.SetCharacter(_character);
                _panel.Q<Button>("hub-previous").SetEnabled(_roster.Count > 1);
                _panel.Q<Button>("hub-next").SetEnabled(_roster.Count > 1);
                KeywordText("hub-upgrade-result", "");
                KeywordText("hub-constellation-result", "");
                CharacterLookup.BindTeams(_panel.Q("hub-teams"), _character, _inventory == null ? Route.DungeonFlowContext.ActiveProfile : null);
                Refresh(true);
                DisplayTab(tab);
            }

            private void Back()
            {
                if (ArtifactWorkshopView.CloseOverlays(_root) || CharacterDetailPopup.Close(_panel)) return;
                if (_root.Q("item-tooltip-overlay") != null) { ItemRewardView.CloseTooltip(_root); return; }
                Close();
            }

            private void Close()
            {
                if (!_open) return;
                _motion.Finish();
                _open = false;
                ArtifactWorkshopView.CloseAll(_root);
                CharacterDetailPopup.Close(_panel);
                ItemRewardView.CloseTooltip(_root);
                _ccFeedback.Hide();
                if (_inventory != null)
                    _motion.Reveal(_inventory, _tab, MainMenuAttributeTheme.For(_character.FighterAttribute).ShadowColor, false, ReturnToSource);
                else ReturnToSource();
            }

            private void ReleasePortrait()
            {
                _panel.Q<Image>("hub-shadow").image = null;
                _portrait?.Dispose();
                _portrait = null;
            }

            private void ReturnToSource()
            {
                AccountHeaderView.ClearBackOverride(_root, this);
                _panel.style.display = DisplayStyle.None;
                ReleasePortrait();
                var previous = _inventory ?? _root.Q("formation-screen");
                if (previous != null) previous.style.display = DisplayStyle.Flex;
                CharacterInventoryView.RefreshIfDirty(_inventory);
                _returnToFormation?.Invoke();
                _returnToFormation = null;
                var section = _root.Q<Label>("section-title"); if (section != null) section.text = _previousSection ?? "CHARACTERS";
                var focus = _inventory == null ? _root.Q<Button>("active-character-equipment") :
                    _inventory.Q<Button>("character-" + _character.DefinitionId);
                focus?.Focus();
            }

            private void SelectTab(string selected)
            {
                if (!_open || !Tabs.Contains(selected)) return;
                _motion.Finish();
                if (selected == _tab) return;
                var direction = Math.Sign(Array.IndexOf(Tabs, selected) - Array.IndexOf(Tabs, _tab));
                _motion.Switch(_tab, direction, false, () =>
                {
                    DisplayTab(selected);
                    return selected;
                });
            }

            private void DisplayTab(string selected)
            {
                _tab = selected;
                ArtifactWorkshopView.CloseAll(_root);
                _panel.Q(className: "hub-page")?.EnableInClassList("artifact-mode", selected == "artifacts");
                CharacterDetailPopup.Close(_panel); ItemRewardView.CloseTooltip(_root);
                foreach (var tab in Tabs)
                {
                    _panel.Q<Button>("hub-tab-" + tab)?.EnableInClassList("selected", tab == selected);
                    var page = _panel.Q("hub-page-" + tab);
                    if (page != null) page.style.display = tab == selected ? DisplayStyle.Flex : DisplayStyle.None;
                }
                var scroll = _panel.Q<ScrollView>("hub-scroll"); if (scroll != null) { scroll.scrollOffset = Vector2.zero; scroll.contentContainer.EnableInClassList("hub-fitted-content", selected == "upgrade" || selected == "artifacts"); }
                var slots = _panel.Q("artifact-character-stage");
                if (slots != null) slots.style.display = selected == "artifacts" ? DisplayStyle.Flex : DisplayStyle.None;
                _panel.Q<Button>("hub-tab-" + selected)?.Focus();
            }

            private void Refresh(bool resetFeedback = false)
            {
                Text("hub-name", _character.FighterName);
                CharacterLookup.BindAttribute(_panel.Q<Image>("hub-attribute"), _character);
                CharacterLookup.BindTags(_panel.Q("hub-identity-tags"), _character);
                RefreshProgression(resetFeedback);
                RefreshCards();
                BuildConstellation();
                ArtifactWorkshopView.Display(_root, _panel.Q("hub-page-artifacts"), _character);
            }

            private void RefreshProgression(bool resetFeedback = false)
            {
                var inventory = PlayerInventoryService.Instance;
                var equipped = inventory.GetEquippedArtifacts(Owned.instanceId);
                var stats = ArtifactRules.ApplyStats(CharacterProgression.StatsAtLevel(_definition.BaseStats, _definition.StatGrowth, Level, Tier), equipped);
                var identity = inventory.SubjectId + ":" + Owned.instanceId;
                if (resetFeedback) _ccFeedback.Reset(identity, stats.CombatClass);
                else _ccFeedback.Observe(identity, stats.CombatClass);
                Text("hub-coins", inventory.Snapshot.items.Coins.ToString("N0"));
                Text("hub-kit-level", "Lv. " + Level + " / " + Cap);
                RenderStats("hub-stats", stats);
                RefreshUpgrade(stats, equipped);
            }

            private void RenderStats(string name, StatBlock current, StatBlock next = null)
            {
                var rows = _panel.Q(name);
                BasicStatPreview.Render(rows, current, next);
                rows[0].AddToClassList("hub-cc");
            }

            private void RefreshCards()
            {
                var art = Resources.Load<CharacterKitArtSO>("UI/CharacterKitArt");
                for (var slot = 0; slot <= 2; slot++)
                {
                    var card = _panel.Q("hub-card-" + slot); if (card == null) continue;
                    var face = card.Q<Button>("card-button");
                    if (face != null) { face.style.width = Length.Percent(100); face.style.height = Length.Percent(100); face.style.minHeight = 0; face.style.flexShrink = 0; }
                    var skill = slot == 1 ? _character.Skill1 : _character.Skill2;
                    var image = card.Q<Image>("artwork");
                    if (image != null) { image.sprite = slot == 0 ? (_character.Ultimate?.icon != null ? _character.Ultimate.icon : _character.FighterIcon) : (skill?.cardIcon != null ? skill.cardIcon : _character.FighterIcon); image.scaleMode = ScaleMode.ScaleAndCrop; image.pickingMode = PickingMode.Ignore; }
                    var frame = card.Q<Image>("card-rank-frame");
                    if (frame != null) { frame.image = slot == 0 ? art?.rankThree : art?.rankOne; frame.scaleMode = ScaleMode.StretchToFill; }
                    var label = card.Q<Label>("card-skill-slot"); if (label != null) label.text = slot == 0 ? "ULT" : slot.ToString();
                    var type = card.Q<Image>("card-skill-type");
                    if (type != null)
                    {
                        type.sprite = slot == 0 ? null : art?.Type(skill?.ranks?.FirstOrDefault()?.skillType ?? SkillType.Attack);
                        type.style.display = type.sprite != null ? DisplayStyle.Flex : DisplayStyle.None;
                        if (slot != 0) { type.style.top = 5; type.style.right = 5; type.style.width = 26; type.style.height = 26; }
                    }
                    var glow = card.Q("card-holo-glow"); if (glow != null) glow.style.display = slot == 0 ? DisplayStyle.Flex : DisplayStyle.None;
                    var button = card.Q<Button>("card-button"); if (button != null) button.tooltip = slot == 0 ? "Inspect ultimate · C" + Tier : "Inspect skill " + slot + " · R1–R3";
                }
                var passive = _panel.Q<Image>("hub-passive-image"); if (passive != null) { passive.sprite = _character.FighterPassive != null ? _character.FighterPassive : _character.FighterIcon; passive.scaleMode = ScaleMode.ScaleToFit; }
            }

            private void RefreshUpgrade(StatBlock current, IReadOnlyList<ArtifactInstance> equipped)
            {
                ItemRewardView.AttachStyle(_root);
                var atMax = Level >= CharacterProgression.MaxLevel;
                var limitBreak = !atMax && Level == Cap;
                StatBlock next = null;
                if (!atMax && !limitBreak)
                {
                    var basis = _definition.BaseStats;
                    next = ArtifactRules.ApplyStats(CharacterProgression.StatsAtLevel(basis, _definition.StatGrowth, Level + 1, Tier), equipped);
                }
                Text("hub-current-level", "Lv. " + Level + " / " + Cap);
                Text("hub-upgrade-cap-preview", atMax ? "Final level reached" : limitBreak ? "Level cap  " + Cap + " → " + (Cap + 10) : "Next level  " + Level + " → " + (Level + 1));
                RenderStats("hub-upgrade-stats", current, next);
                var valid = CharacterProgression.TryCosts(_character.MainPhase, _character.SubPhase, _character.MaterialSeriesId, Level, Cap, limitBreak, out var costs, out var error);
                var affordable = valid && costs.All(c => PlayerInventoryService.Instance.Snapshot.items.Amount(c.ItemId) >= c.Amount);
                Materials("hub-upgrade-materials", costs.Where(c => c.ItemId != ItemCatalog.Coin));
                var materials = _panel.Q("hub-upgrade-material-section");
                if (materials != null) materials.style.display = limitBreak ? DisplayStyle.Flex : DisplayStyle.None;
                var coinCost = costs.Where(c => c.ItemId == ItemCatalog.Coin).Sum(c => c.Amount);
                var coins = PlayerInventoryService.Instance.Snapshot.items.Coins;
                Text("hub-upgrade-coin-cost", atMax ? "—" : coinCost.ToString("N0"));
                var coinIcon = _panel.Q("hub-upgrade-coin-icon"); if (coinIcon != null) coinIcon.style.display = atMax ? DisplayStyle.None : DisplayStyle.Flex;
                var coinCopy = _panel.Q(className: "hub-upgrade-coin-copy"); if (coinCopy != null) coinCopy.style.display = atMax ? DisplayStyle.None : DisplayStyle.Flex;
                _panel.Q("hub-upgrade-coin-cost")?.EnableInClassList("material-shortage", coins < coinCost);
                var action = _panel.Q<Button>("hub-upgrade-action");
                if (action != null)
                {
                    action.text = atMax ? "Max level" : limitBreak ? "Limit break" : "Level up";
                    action.tooltip = atMax ? "Maximum level reached" : !valid ? error : !affordable ? "Missing coins or materials" : action.text;
                    action.SetEnabled(!atMax && affordable && !_upgrading);
                }
            }

            private void Materials(string name, IEnumerable<ItemAmount> costs)
            {
                var grid = _panel.Q(name); if (grid == null) return; grid.Clear();
                foreach (var cost in costs.OrderByDescending(c => ItemCatalog.Find(c.ItemId)?.FrameTier ?? 0)
                    .ThenBy(c => DungeonRewards.RewardOrder(ItemCatalog.Find(c.ItemId)?.Kind ?? ItemKind.Coin)))
                {
                    var item = ItemCatalog.Find(cost.ItemId); if (item == null) continue;
                    var amount = PlayerInventoryService.Instance.GetItemAmount(cost.ItemId);
                    var tile = ItemRewardView.CreateTile(_root, item, null, "Required: " + cost.Amount.ToString("N0"), true,
                        footerText: amount.ToString("N0") + " / " + cost.Amount.ToString("N0"));
                    tile.EnableInClassList("material-shortage", amount < cost.Amount); grid.Add(tile);
                }
            }

            private void Upgrade(bool limitBreak)
            {
                if (_upgrading || Owned == null) return;
                _upgrading = true; var previousLevel = Level; var previousCap = Cap;
                try
                {
                    var success = PlayerInventoryService.Instance.TryUpgradeCharacter(Owned.instanceId, limitBreak, out var error);
                    Text("hub-upgrade-result", success ? limitBreak ? "LIMIT BREAK COMPLETE · Level cap " + previousCap + " → " + Cap : "LEVEL UP · " + previousLevel + " → " + Level : error);
                    var result = _panel.Q("hub-upgrade-result"); if (result != null) result.style.display = DisplayStyle.Flex;
                }
                finally { _upgrading = false; RefreshProgression(); }
            }

            private void BuildConstellation()
            {
                for (var tier = 0; tier <= 5; tier++) { _panel.Q("hub-constellation-" + tier)?.EnableInClassList("unlocked", tier <= Tier); Text("hub-node-state-" + tier, tier == Tier ? "CURRENT" : tier < Tier ? "UNLOCKED" : "LOCKED"); }
                Text("hub-current-constellation", "CURRENT · C" + Tier + "/5 · +" + CharacterProgression.ConstellationBonus(Tier).ToString("N0") + " CC");
                var maxed = Tier >= CharacterProgression.MaxConstellationTier;
                var crests = Owned?.constellationCrests ?? 0;
                Text("hub-constellation-cost", maxed ? "Maximum constellation reached." : "Fighter crests  " + crests + " / 1");
                var action = _panel.Q<Button>("hub-constellation-upgrade");
                if (action != null)
                {
                    action.text = maxed ? "MAX CONSTELLATION" : "UNLOCK C" + (Tier + 1) + "  ·  +" + CharacterProgression.CombatClassPerConstellation + " CC";
                    action.SetEnabled(!maxed && crests > 0 && !_upgrading);
                }
                var current = UltimateDetails(Tier);
                Text("hub-current-ultimate", current.description);
                KeywordText("hub-current-ultimate-keywords", current.keywords);
                PreviewTier(_previewTier);
            }
            private void PreviewTier(int tier)
            {
                _previewTier = Mathf.Clamp(tier, 0, 5);
                for (var i = 0; i <= 5; i++) _panel.Q("hub-constellation-" + i)?.EnableInClassList("selected", i == _previewTier);
                Text("hub-preview-constellation", "PREVIEW · C" + _previewTier + "/5 · +" + CharacterProgression.ConstellationBonus(_previewTier).ToString("N0") + " CC");
                var preview = UltimateDetails(_previewTier);
                Text("hub-preview-ultimate", preview.description);
                KeywordText("hub-preview-ultimate-keywords", preview.keywords);
            }
            private void UpgradeConstellation()
            {
                if (_upgrading || Owned == null) return;
                _upgrading = true;
                try
                {
                    if (PlayerInventoryService.Instance.TryUpgradeConstellation(Owned.instanceId, out var error))
                    {
                        _previewTier = Tier;
                        KeywordText("hub-constellation-result", "C" + Tier + " unlocked.");
                    }
                    else KeywordText("hub-constellation-result", error);
                }
                finally { _upgrading = false; RefreshProgression(); BuildConstellation(); RefreshCards(); }
            }
            private (string description, string keywords) UltimateDetails(int tier)
            {
                var level = _character.Ultimate?.GetLevelData(tier);
                if (level == null) return ("Details have not been authored for this fighter yet.", string.Empty);
                var rawDesc = Combat.CardDescriptionText.Format(level.description, level.runtimeEffect, level.Wording, level.level);
                var highlighted = level.Wording == null ? Combat.CombatDetailFormatter.HighlightKeywords(rawDesc) : rawDesc;
                var keywords = level.Wording?.AutomaticKeywords == false
                    ? Combat.CombatDetailFormatter.FormatManualKeywordNotes(level.Wording.KeywordNotes)
                    : Combat.CombatDetailFormatter.BuildKeywordsExplanation(rawDesc, level.runtimeEffect?.KeywordId);
                return (highlighted, keywords);
            }
            private void Click(string name, Action action) { var button = _panel.Q<Button>(name); if (button != null) button.clicked += action; }
            private void Text(string name, string value) { var label = _panel.Q<Label>(name); if (label != null) label.text = value ?? string.Empty; }
            private void KeywordText(string name, string value)
            {
                var label = _panel.Q<Label>(name);
                if (label == null) return;
                label.text = value ?? string.Empty;
                label.style.display = string.IsNullOrWhiteSpace(value) ? DisplayStyle.None : DisplayStyle.Flex;
            }
            private void Subscribe() { if (_subscribed) return; PlayerInventoryService.InventoryChanged += Changed; _subscribed = true; }
            private void Unsubscribe() { _ccFeedback.Hide(); AccountHeaderView.ClearBackOverride(_root, this); if (!_subscribed) return; PlayerInventoryService.InventoryChanged -= Changed; _subscribed = false; }
            // SaveCurrent raises InventoryChanged synchronously. The local command updates its own fields once.
            private void Changed() { if (!_open || _upgrading) return; if (Owned == null) { Close(); return; } Refresh(); }
        }
    }
}
