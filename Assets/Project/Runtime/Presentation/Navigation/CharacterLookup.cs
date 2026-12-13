using System;
using System.Linq;
using System.Threading.Tasks;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Meta;
using FightingAllstar.Core.Run;
using FightingAllstar.Presentation.Content;
using FightingAllstar.Presentation.Route;
using FightingAllstar.Services.Meta;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Navigation
{
    /// <summary>Read-only kit preview. An encounter always supplies its own frozen stats and kit.</summary>
    public static class CharacterLookup
    {
        public static VisualElement Show(VisualElement root, CharacterObject character, VisualElement anchor = null,
            EncounterFighterSnapshot enemy = null, DungeonProfile profile = null,
            Action confirm = null, string confirmText = null, Action onClose = null, RunFighterState sessionFighter = null)
        {
            if (root == null || character == null) return null;
            if (root.Q(className: "character-lookup")?.userData is Action dismiss) dismiss();
            ItemRewardView.CloseTooltip(root);
            var previous = anchor ?? root.panel?.focusController.focusedElement as VisualElement;
            var overlay = new VisualElement { name = enemy == null ? "character-lookup" : "enemy-info-overlay", focusable = true };
            overlay.AddToClassList("character-lookup");
            overlay.styleSheets.Add(Resources.Load<StyleSheet>("UI/CharacterLookup"));
            var dialog = Box(overlay, "lookup-dialog");
            dialog.name = enemy == null ? "character-lookup-dialog" : "enemy-info-dialog";
            void Close()
            {
                if (overlay.parent == null) return;
                overlay.RemoveFromHierarchy();
                onClose?.Invoke();
                if (previous?.panel != null) previous.Focus();
            }
            overlay.userData = (Action)Close;
            overlay.RegisterCallback<ClickEvent>(evt => { evt.StopPropagation(); if (evt.target == overlay) Close(); });
            overlay.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode == KeyCode.Escape && !CharacterDetailPopup.Close(overlay)) Close();
                evt.StopPropagation();
            });

            var inventory = PlayerInventoryService.Instance;
            var owned = enemy == null && sessionFighter == null ? inventory?.FindOwnedByDefinition(character.DefinitionId) : null;
            var level = enemy?.Level ?? sessionFighter?.Level ?? owned?.level ?? 1;
            var current = enemy?.ConstellationTier ?? sessionFighter?.ConstellationTier ?? owned?.constellationTier ?? 0;
            var definition = enemy?.Definition ?? sessionFighter?.DefinitionSnapshot;
            if (definition == null && character.RuntimeReady) definition = CharacterObjectCatalogBuilder.CreateDefinition(character);
            var stats = enemy?.Stats ?? sessionFighter?.Stats;
            if (enemy == null && sessionFighter == null && definition != null)
            {
                stats = CharacterProgression.StatsAtLevel(definition.BaseStats, definition.StatGrowth, level, current);
                if (owned != null) stats = ArtifactRules.ApplyStats(stats, inventory.GetEquippedArtifacts(owned.instanceId));
            }
            var header = Box(dialog, "lookup-header");
            header.Add(CharacterIconView.Create(character, 88, enemy == null ? null :
                enemy.IsReserve ? "SUB" : (enemy.FormationSlot + 1).ToString()));
            var identity = Box(header, "lookup-identity");
            var title = Box(identity, "lookup-title");
            var attribute = new Image(); BindAttribute(attribute, character); title.Add(attribute);
            title.Add(new Label(definition?.DisplayName ?? character.FighterName));
            identity.Add(new Label(DungeonProfile.SeriesDisplayName(character.SeriesId) + "  ·  Lv " + level + "  ·  C" + current));
            var currentHealth = enemy?.CurrentHealth ?? sessionFighter?.CurrentHealth;
            if (currentHealth.HasValue) identity.Add(new Label("HP  " + currentHealth.Value.ToString("N0") + " / " + (stats?.MaxHealth ?? 0).ToString("N0")));
            var close = new Button(Close) { text = "×", name = enemy == null ? "close-character-lookup" : "close-enemy-info", tooltip = "Close" };
            close.AddToClassList("lookup-close"); header.Add(close);
            var scroll = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            scroll.AddToClassList("lookup-scroll"); dialog.Add(scroll);
            BindTags(Box(scroll, "hub-identity-tags"), character);
            if (stats != null)
            {
                var heading = Box(scroll, "lookup-stat-heading");
                heading.Add(new Label("STATS"));
                heading.Add(new Button(() => CharacterDetailPopup.Stats(overlay, stats))
                    { name = "lookup-secondary-stats", text = "SECONDARY STATS  ›" });
                BasicStatPreview.Render(Box(scroll, "lookup-stats"), stats);
            }
            if (definition != null)
            {
                var kit = Box(scroll, "lookup-kit");
                var art = Resources.Load<CharacterKitArtSO>("UI/CharacterKitArt");
                foreach (var slot in new[] { 1, 2, 0 })
                {
                    var card = new Button(() => CharacterDetailPopup.Card(overlay, character, slot, slot == 0 ? current : 1, current, definition))
                        { name = "lookup-card-" + slot };
                    card.Add(CharacterDetailPopup.CardFace(character, slot, slot == 0 ? 3 : 1, art));
                    card.Add(new Label(slot == 0 ? "ULTIMATE" : "SKILL " + slot));
                    kit.Add(card);
                }
                var passive = new Button(() => CharacterDetailPopup.Passive(overlay, character, current, definition)) { name = "lookup-passive" };
                passive.Add(new Image { sprite = character.FighterPassive != null ? character.FighterPassive : character.FighterIcon, scaleMode = ScaleMode.ScaleToFit });
                passive.Add(new Label("PASSIVE")); kit.Add(passive);
            }
            else scroll.Add(new Label("Draft fighter · Kit details unavailable"));
            var suggestions = Box(scroll, "lookup-teams");
            if (confirm != null)
            {
                var action = new Button(() => { if (overlay.parent == null) return; Close(); confirm(); })
                    { name = "lookup-confirm", text = confirmText };
                action.AddToClassList("lookup-confirm"); dialog.Add(action);
            }
            root.Add(overlay);
            overlay.Focus();
            BindTeams(suggestions, character, profile);
            return overlay;
        }

        private static VisualElement Box(VisualElement parent, string css)
        {
            var box = new VisualElement(); box.AddToClassList(css); parent.Add(box); return box;
        }

        internal static void BindAttribute(Image image, CharacterObject character)
        {
            image.sprite = CharacterIconArtSO.Load()?.Attribute(character.FighterAttribute);
            image.scaleMode = ScaleMode.ScaleToFit;
            image.tooltip = character.FighterAttribute.ToString();
            image.style.display = image.sprite == null ? DisplayStyle.None : DisplayStyle.Flex;
        }

        internal static void BindTags(VisualElement tags, CharacterObject character)
        {
            tags.Clear();

            var mainPhase = CharacterPhaseRules.MainPhaseLabel(character.MainPhase).ToUpperInvariant();
            var subPhase = CharacterPhaseRules.SubPhaseLabel(character.SubPhase).ToUpperInvariant();
            var phaseTag = new Label(mainPhase + "  ·  " + subPhase) { name = "hub-phase-tag" };
            phaseTag.AddToClassList("hub-identity-tag");
            phaseTag.AddToClassList("hub-phase-tag");
            phaseTag.tooltip = "Main Phase: " + mainPhase + "\nSub Phase: " + subPhase;
            tags.Add(phaseTag);

            foreach (var trait in character.TraitIds ?? Array.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(trait)) continue;
                var label = trait.StartsWith("trait.", StringComparison.OrdinalIgnoreCase) ? trait.Substring(6) : trait;
                label = label.Replace('.', ' ').Replace('-', ' ').ToUpperInvariant();
                var traitTag = new Label(label) { tooltip = trait };
                traitTag.AddToClassList("hub-identity-tag");
                traitTag.AddToClassList("hub-trait-tag");
                tags.Add(traitTag);
            }
        }

        internal static void BindTeams(VisualElement host, CharacterObject character, DungeonProfile profile)
        {
            host.Clear();
            var title = new Label("TEAM SUGGESTIONS"); title.AddToClassList("lookup-teams-title"); host.Add(title);
            var status = new Label("Loading teams…"); host.Add(status);
            _ = LoadTeams(host, status, character, profile);
        }

        private static async Task LoadTeams(VisualElement host, Label status, CharacterObject character, DungeonProfile profile)
        {
            try
            {
                var version = profile == null || string.IsNullOrWhiteSpace(DungeonFlowContext.ContentVersion)
                    ? CharacterObjectCatalogBuilder.DefaultContentVersion : DungeonFlowContext.ContentVersion;
                var key = profile == null
                    ? TeamMetaKeyRules.BuildBucketKey(null, CharacterPhaseRules.MainPhaseCode(character.MainPhase), CharacterPhaseRules.SubPhaseCode(character.SubPhase), DungeonMode.Route, version)
                    : TeamMetaKeyRules.BuildBucketKey(profile, version);
                var snapshot = await TeamMetaService.Instance.GetByBucketKeyAsync(key);
                // Switching fighters replaces the status label, even if the next request uses the same bucket.
                if (status.parent != host || host.panel == null) return;
                var matches = TeamSuggestionFilter.Filter(snapshot, new TeamSuggestionQuery
                    { SlottedFighterIds = new[] { character.DefinitionId }, MaxFilteredResults = 3 }).Matches;
                if (matches.Count == 0) { status.text = "No recorded teams for this fighter in this phase."; return; }
                status.RemoveFromHierarchy();
                var catalog = CharacterObjectRegistrySO.LoadAll().Where(c => c != null && !string.IsNullOrEmpty(c.DefinitionId))
                    .GroupBy(c => c.DefinitionId).ToDictionary(group => group.Key, group => group.First());
                foreach (var match in matches)
                {
                    var row = Box(host, "lookup-team");
                    var entry = match.Entry;
                    for (var i = 0; i < entry.RecommendedSlots.Length; i++)
                    {
                        var id = entry.RecommendedSlots[i];
                        catalog.TryGetValue(id, out var member);
                        var icon = CharacterIconView.Create(member, 60, i == 3 ? "SUB" : null);
                        icon.tooltip = member != null ? member.FighterName : id;
                        icon.EnableInClassList("lookup-match", id == character.DefinitionId);
                        row.Add(icon);
                    }
                    row.Add(new Label("#" + entry.Rank + "  " + entry.DisplayArchetype));
                }
            }
            catch (Exception error)
            {
                status.text = "Team suggestions unavailable.";
                Debug.LogWarning("Character suggestions: " + error.Message);
            }
        }
    }
}
