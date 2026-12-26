using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Content;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Navigation
{
    internal static class GachaBannerView
    {
        public static void Initialize(VisualElement root, Action<int> onMilestone)
        {
            var stage = root?.Q("gacha-stage");
            if (stage == null || stage.userData != null) return;
            stage.userData = true;

            var row = root.Q("pity-row");
            if (row != null)
            {
                for (int threshold = BannerPity.Step; threshold <= BannerPity.Cycle; threshold += BannerPity.Step)
                    AddMilestone(row, threshold, onMilestone);
            }

            var close = root.Q<Button>("details-close");
            if (close != null) close.clicked += () => CloseDetails(root);

            // Bind shared Figma Top_Header utilities on the Gacha screen.
            var backpack = root.Q<Button>("backpack");
            if (backpack != null) backpack.clicked += () => BackpackView.Show(root);

            var settings = root.Q<Button>("settings");
            if (settings != null) settings.clicked += () => ShowToast(root, "Settings — coming soon");

            var levelBadge = root.Q<Button>("player-level-badge");
            if (levelBadge != null) levelBadge.clicked += () => ShowToast(root, "Player Level progression — coming soon");

            BindPullHatchHover(root, "summon-one", "summon-one-hatch", 2.0f);
            BindPullHatchHover(root, "summon-ten", "summon-ten-hatch", 2.2f);

            root.RegisterCallback<KeyDownEvent>(evt =>
            {
                var overlay = root.Q("details-overlay");
                if (evt.keyCode != KeyCode.Escape || overlay == null || overlay.style.display.value != DisplayStyle.Flex) return;
                CloseDetails(root);
                evt.StopPropagation();
            });
        }

        private static void BindPullHatchHover(VisualElement root, string buttonName, string hatchName, float speedMultiplier)
        {
            var button = root.Q<Button>(buttonName);
            var hatch = root.Q<ScrollingDiagonalHatchElement>(hatchName);
            if (button == null || hatch == null) return;

            button.RegisterCallback<PointerEnterEvent>(_ => hatch.SpeedMultiplier = speedMultiplier);
            button.RegisterCallback<PointerLeaveEvent>(_ => hatch.SpeedMultiplier = 1f);
        }

        private static void ShowToast(VisualElement root, string message)
        {
            var toast = root.Q("gb-toast");
            var label = root.Q<Label>("gb-toast-label");
            if (toast == null || label == null) return;

            label.text = message;
            toast.style.display = DisplayStyle.Flex;
            ScreenMotion.Enter(toast);

            if (toast.userData is IVisualElementScheduledItem prev) prev.Pause();
            toast.userData = toast.schedule.Execute(() => ScreenMotion.Hide(toast)).StartingIn(1800);
        }

        public static void PopulateBanners(VisualElement root, IEnumerable<SummonBannerConfigurationSO> banners,
            SummonBannerConfigurationSO selected, Action<SummonBannerConfigurationSO> select)
        {
            var grid = root?.Q("banner-list-grid");
            if (grid == null) return;
            grid.Clear();
            foreach (var banner in (banners ?? Enumerable.Empty<SummonBannerConfigurationSO>()).Where(b => b != null).Distinct())
            {
                var candidate = banner;
                var card = new Button(() => select?.Invoke(candidate)) { userData = banner };
                card.AddToClassList("banner-card");
                var art = new Image { pickingMode = PickingMode.Ignore, scaleMode = ScaleMode.ScaleAndCrop };
                art.AddToClassList("banner-card-art");
                if (banner.Thumbnail != null || banner.BannerArtwork != null)
                    art.image = banner.Thumbnail != null ? banner.Thumbnail : banner.BannerArtwork;
                else
                    art.sprite = Featured(banner)?.FighterIcon;
                card.Add(art);
                var title = new Label(banner.BannerName) { pickingMode = PickingMode.Ignore };
                title.AddToClassList("banner-card-title");
                card.Add(title);

                var valid = banner.Validate(out var error);
                card.SetEnabled(valid);
                card.tooltip = valid ? banner.BannerName : error;
                card.EnableInClassList("selected", banner == selected);
                grid.Add(card);
            }
            if (grid.childCount == 0)
            {
                var empty = new Label("No banners available.");
                empty.AddToClassList("banner-list-empty");
                grid.Add(empty);
            }
        }

        public static void Refresh(VisualElement root, SummonBannerConfigurationSO banner)
        {
            if (root?.Q("gacha-stage") == null) return;
            var inventory = PlayerInventoryService.Instance;
            var valid = banner != null && !string.IsNullOrEmpty(banner.BannerId) && banner.Validate(out _);
            RefreshPity(root, banner, inventory, valid);

            Text(root, "summon-one-count", "1x");
            Text(root, "summon-one-price", PlayerInventoryService.SingleSummonPrice.ToString());
            Text(root, "summon-ten-count", "10x");
            Text(root, "summon-ten-price", PlayerInventoryService.TenSummonPrice.ToString());
            // Keep legacy label names populated if an older template still uses them.
            Text(root, "summon-one-label", "1 PULL · " + PlayerInventoryService.SingleSummonPrice.ToString("N0"));
            Text(root, "summon-ten-label", "10 PULLS · " + PlayerInventoryService.TenSummonPrice.ToString("N0"));

            Pull(root.Q<Button>("summon-one"), valid, inventory, PlayerInventoryService.SingleSummonPrice, "Summon one fighter");
            Pull(root.Q<Button>("summon-ten"), valid, inventory, PlayerInventoryService.TenSummonPrice, "Summon ten independent draws");

            var artwork = root.Q("banner-artwork");
            if (artwork != null)
                artwork.style.backgroundImage = banner?.BannerArtwork != null ? new StyleBackground(banner.BannerArtwork) : new StyleBackground(StyleKeyword.Null);

            var hero = root.Q<Image>("hero-art");
            if (hero != null)
            {
                hero.scaleMode = ScaleMode.ScaleToFit;
                var featured = valid ? Featured(banner) : null;
                hero.sprite = featured != null ? featured.FighterPic != null ? featured.FighterPic : featured.FighterIcon : null;
                hero.style.display = banner?.BannerArtwork == null && hero.sprite != null ? DisplayStyle.Flex : DisplayStyle.None;
            }

            var cards = root.Q("banner-list-grid")?.Query<Button>(className: "banner-card").ToList() ?? new List<Button>();
            foreach (var card in cards) card.EnableInClassList("selected", card.userData == banner);

            var notice = root.Q<Label>("notice");
            if (notice != null) notice.style.display = string.IsNullOrEmpty(notice.text) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        public static string TileName(int threshold) => threshold == BannerPity.Cycle ? "selector" : "pity-" + threshold;

        private static void AddMilestone(VisualElement row, int threshold, Action<int> onMilestone)
        {
            var slot = new VisualElement();
            slot.AddToClassList("pity-slot");
            var tile = new Button(() => onMilestone(threshold)) { name = TileName(threshold) };
            tile.AddToClassList("pity-tile");
            var icon = new Image { pickingMode = PickingMode.Ignore, scaleMode = ScaleMode.ScaleToFit };
            icon.AddToClassList("pity-icon");
            tile.Add(icon);
            var art = Resources.Load<ItemIconArtSO>("UI/ItemIconArt");
            string amount;
            switch (threshold)
            {
                case 50:
                    icon.sprite = art?.Icon(ItemCatalog.Find(ItemCatalog.SubPhaseId(0)));
                    amount = "×10"; tile.tooltip = "10 random sub-phase materials"; break;
                case 150:
                    icon.name = "pity-badge";
                    amount = "×5"; tile.tooltip = "5 series badges from this banner"; break;
                case 250:
                    icon.sprite = art?.Icon(ItemCatalog.Find(ItemCatalog.PhaseId(1)));
                    amount = "×7"; tile.tooltip = "7 random phase materials"; break;
                default:
                    tile.AddToClassList("ssr");
                    var rarity = CharacterIconArtSO.Load()?.Rarity(FighterRarity.SSR);
                    if (rarity?.background != null) tile.style.backgroundImage = new StyleBackground(rarity.background);
                    icon.sprite = rarity?.label;
                    bool selector = threshold == BannerPity.Cycle;
                    amount = selector ? "PICK" : "?";
                    tile.tooltip = selector ? "View or choose an SSR from this banner" : "Random SSR from this banner";
                    break;
            }
            var count = new Label(amount) { pickingMode = PickingMode.Ignore };
            count.AddToClassList("pity-amount"); count.AddToClassList("condensed-heavy"); tile.Add(count);
            var status = new Label { pickingMode = PickingMode.Ignore };
            status.AddToClassList("pity-status"); status.AddToClassList("condensed-heavy");
            tile.Add(status);
            var mark = new Label(threshold.ToString());
            mark.AddToClassList("pity-mark"); mark.AddToClassList("condensed-heavy");
            slot.Add(tile); slot.Add(mark); row.Add(slot);
        }

        private static void RefreshPity(VisualElement root, SummonBannerConfigurationSO banner,
            PlayerInventoryService inventory, bool valid)
        {
            var pity = inventory?.GetPity(banner);
            var badge = root.Q<Image>("pity-badge");
            if (badge != null && badge.userData != banner)
            {
                badge.userData = banner;
                var fighter = valid ? banner.RarityPools.FirstOrDefault(p => p.Rarity == FighterRarity.SSR)?.Characters.FirstOrDefault() : null;
                var series = fighter?.SeriesId;
                var art = CharacterIconArtSO.Load();
                badge.sprite = fighter?.MaterialSeriesId == "series.kof"
                    ? Resources.Load<ItemIconArtSO>("UI/ItemIconArt")?.kofTournamentInsignia
                    : art?.Series(series) ?? (series == "series.sc" ? art?.Series("series.scii") : null);
            }
            int pulls = pity?.pulls ?? 0;
            if (pulls == 0 && pity?.Ready(BannerPity.Cycle) > 0) pulls = BannerPity.Cycle;
            Text(root, "guarantee-value", pulls.ToString());
            var fill = root.Q("guarantee-fill");
            if (fill != null) fill.style.width = Length.Percent(100f * pulls / BannerPity.Cycle);

            for (int threshold = BannerPity.Step; threshold <= BannerPity.Cycle; threshold += BannerPity.Step)
            {
                var tile = root.Q<Button>(TileName(threshold));
                if (tile == null) continue;
                var slot = tile.parent;
                var ready = pity?.Ready(threshold) ?? 0;
                bool claimed = ready == 0 && pulls >= threshold;
                slot.EnableInClassList("ready", ready > 0);
                slot.EnableInClassList("claimed", claimed);
                var label = tile.Q<Label>(className: "pity-status");
                if (label != null) label.text = ready > 1 ? "CLAIM ×" + ready : ready == 1 ? "CLAIM" : claimed ? "CLAIMED" : string.Empty;
                tile.SetEnabled(valid && inventory != null && (ready > 0 || threshold == BannerPity.Cycle));
            }
        }

        private static CharacterObject Featured(SummonBannerConfigurationSO banner) => banner?.RarityPools?.Where(p => p != null)
            .OrderByDescending(p => p.Rarity).SelectMany(p => p.Characters ?? Array.Empty<CharacterObject>()).FirstOrDefault(c => c != null);

        private static void Text(VisualElement root, string name, string value)
        {
            var label = root.Q<Label>(name);
            if (label != null) label.text = value ?? string.Empty;
        }

        private static void Pull(Button button, bool valid, PlayerInventoryService inventory, int cost, string action)
        {
            if (button == null) return;
            button.SetEnabled(valid && inventory != null && inventory.Diamonds >= cost);
            button.tooltip = !valid ? "Banner unavailable" : inventory == null ? "Inventory unavailable" :
                inventory.Diamonds < cost ? "Not enough Diamonds" : action + " for " + cost.ToString("N0") + " Diamonds";
        }

        public static void OpenDetails(VisualElement root, string title, string opener)
        {
            var overlay = root?.Q("details-overlay");
            if (overlay == null) return;
            overlay.userData = root.Q<Button>(opener);
            overlay.style.display = DisplayStyle.Flex;
            Text(root, "details-title", title);
            root.Q("banner-screen")?.SetEnabled(false);
            root.Q<Button>("details-close")?.Focus();
        }

        public static void CloseDetails(VisualElement root)
        {
            var overlay = root?.Q("details-overlay");
            if (overlay == null) return;
            var panel = root.Q("details-panel");
            overlay.style.display = DisplayStyle.None;
            if (panel != null) panel.style.display = DisplayStyle.None;
            root.Q("banner-screen")?.SetEnabled(true);
            (overlay.userData as Button)?.Focus();
        }
    }
}
