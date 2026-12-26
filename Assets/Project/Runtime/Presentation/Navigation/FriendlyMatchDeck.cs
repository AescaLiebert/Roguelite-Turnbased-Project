using System;
using System.Collections.Generic;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;
using UnityEngine;
using UnityEngine.UIElements;
namespace FightingAllstar.Presentation.Navigation
{
    /// <summary>Shared formation, fighter preview and controls for local and live matches.</summary>
    internal sealed class FriendlyMatchDeck
    {
        private readonly VisualElement _stage;
        private readonly VisualElement _art;
        private readonly VisualElement _pane;
        private readonly ScrollView _scroll;
        private MainMenuCharacterPresenter _presenter;
        private CharacterObject _character;
        private int _reveal;
        private const float TileSize = 384f;
        private const float DragThreshold = 8f;

        public static void StyleScreen(VisualElement screen)
        {
            screen.AddToClassList("friendly-battle-lab");
            var pattern = new VisualElement { pickingMode = PickingMode.Ignore };
            pattern.AddToClassList("friendly-pattern");
            screen.Insert(0, pattern);
            // Move a single extra repeat in each direction. The wrap lands on the same texels.
            pattern.style.right = -TileSize;
            pattern.style.bottom = -TileSize;
            pattern.style.backgroundSize = new BackgroundSize(TileSize, TileSize);
            pattern.schedule.Execute(() =>
            {
                var time = Time.realtimeSinceStartupAsDouble;
                pattern.style.translate = new Translate(-(float)(time * 10 % TileSize), -(float)(time * 5 % TileSize));
            }).Every(33);

            screen.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                var size = evt.newRect.size;
                screen.EnableInClassList("friendly-compact", size.y <= 860 || size.x < 1200);
                screen.EnableInClassList("friendly-stacked", size.x < 920 && size.y > size.x);
                screen.EnableInClassList("friendly-narrow", size.x < 920);
                screen.EnableInClassList("friendly-wide", size.x >= 1500 && size.y >= 1024);
            });
        }

        public FriendlyMatchDeck(VisualElement root)
        {
            _stage = root.Q("friendly-fighter-stage");
            _art = _stage.Q("friendly-fighter-art");
            _pane = _stage.Q("friendly-inspector-pane");
            _scroll = _pane.Q<ScrollView>("friendly-inspector-scroll");
            _stage.RegisterCallback<AttachToPanelEvent>(_ => RefreshArt());
            _stage.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                _presenter?.Dispose();
                _presenter = null;
            });

            var rules = root.Q("friendly-rules-row");
            var toggle = root.Q<Button>("friendly-toggle-rules");
            var teams = root.Q<ScrollView>("friendly-teams-scroll");
            teams.contentContainer.AddToClassList("friendly-tray-stack");
            foreach (var tray in new[] { root.Q("friendly-allies"), root.Q("friendly-enemies") })
                tray.generateVisualContent += DrawBevel;
            _pane.generateVisualContent += DrawBevel;
            root.Q(className: "friendly-launch-bar").generateVisualContent += DrawBevel;
            toggle.clicked += () =>
            {
                var open = rules.style.display.value == DisplayStyle.None;
                rules.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
                toggle.EnableInClassList("friendly-active", open);
            };
        }

        private void RefreshArt()
        {
            if (_stage.panel == null) return;
            _presenter ??= new MainMenuCharacterPresenter(_art);
            if (_character != _presenter.CurrentCharacter) _presenter.SetCharacter(_character);
        }

        public void Show(CharacterObject character, bool pickingFighter, bool artifacts)
        {
            _character = character;
            RefreshArt();
            var empty = character == null || (character.FighterFull == null &&
                character.FighterPic == null && character.FighterIcon == null);
            var sprite = empty ? null : character.FighterFull ?? character.FighterPic;
            _art.EnableInClassList("friendly-splash", sprite != null && sprite.rect.width >= sprite.rect.height);
            _art.style.display = empty ? DisplayStyle.None : DisplayStyle.Flex;
            _stage.EnableInClassList("friendly-no-fighter-art", empty);
            _stage.EnableInClassList("friendly-editing", pickingFighter);
            _stage.EnableInClassList("friendly-artifacts", artifacts && !pickingFighter);
        }

        public void Reveal()
        {
            _scroll.scrollOffset = Vector2.zero;
            if (_stage.panel == null) return;
            var reveal = ++_reveal;
            void Apply(float progress)
            {
                if (reveal != _reveal) return;
                var eased = ScreenMotion.EaseOut(progress);
                _art.style.translate = new Translate(72f * (1f - eased), 0f);
                _art.style.opacity = eased;
                _pane.style.translate = new Translate(28f * (1f - eased), 0f);
                _pane.style.opacity = Mathf.Lerp(.55f, 1f, eased);
            }
            Apply(0f);
            ScreenMotion.Animate(_stage, 280, Apply);
        }

        private static Label AddLabel(VisualElement parent, string text, string style)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(style);
            parent.Add(label);
            return label;
        }

        public static VisualElement Formation(VisualElement card, bool ally, string title, string power)
        {
            card.Clear();
            var header = new VisualElement();
            header.AddToClassList("friendly-team-header");
            card.Add(header);
            AddLabel(header, title, "friendly-team-title");
            var stripes = new VisualElement { pickingMode = PickingMode.Ignore };
            stripes.AddToClassList("friendly-stripes");
            for (int i = 0; i < 3; i++) stripes.Add(new VisualElement());
            stripes.generateVisualContent += DrawGrille;
            header.Add(stripes);
            AddLabel(header, power, "friendly-team-cc").name = ally ? "friendly-ally-cc" : "friendly-enemy-cc";

            var row = new VisualElement();
            row.AddToClassList("friendly-formation");
            card.Add(row);
            for (int i = 0; i < 2; i++)
            {
                var reel = new VisualElement { pickingMode = PickingMode.Ignore };
                reel.AddToClassList("friendly-reel");
                if (i == 1) reel.AddToClassList("friendly-reel-right");
                var hub = new VisualElement { pickingMode = PickingMode.Ignore };
                hub.AddToClassList("friendly-hub");
                reel.generateVisualContent += DrawReel;
                reel.Add(hub);
                row.Add(reel);
            }
            return row;
        }

        // Only static surfaces paint these details. Moving the tile or portrait reuses the mesh.
        private static void DrawBevel(MeshGenerationContext context)
        {
            var element = context.visualElement;
            var size = element.layout.size;
            var painter = context.painter2D;
            var radius = element.resolvedStyle.borderTopLeftRadius;
            if (Mathf.Min(size.x, size.y) < 2f * radius) return;

            void Rim(float inset, float offset, float width, Color color)
            {
                painter.lineWidth = width;
                painter.strokeColor = color;
                painter.BeginPath();
                var r = radius - inset;
                painter.Arc(new Vector2(radius, radius + offset), r, 180, 270);
                painter.Arc(new Vector2(size.x - radius, radius + offset), r, 270, 360);
                painter.Arc(new Vector2(size.x - radius, size.y - radius + offset), r, 0, 90);
                painter.Arc(new Vector2(radius, size.y - radius + offset), r, 90, 180);
                painter.ClosePath();
                painter.Stroke();
            }

            Rim(-5, 4, 9, new Color(0, 0, 0, .28f));
            Rim(-2, 2, 4, new Color(0, 0, 0, .62f));
            Rim(5, 0, 3, new Color(.03f, .02f, .02f, .8f));
            Rim(7, 0, 1, new Color(1f, .86f, .74f, .32f));
        }

        private static void DrawGrille(MeshGenerationContext context)
        {
            var width = context.visualElement.layout.width;
            var p = context.painter2D;
            for (int i = 0; i < 12 && width - i * 11 > 104; i++)
            {
                p.fillColor = new Color(1, .8f, .62f, .62f - i * .05f);
                p.BeginPath();
                for (int row = 0; row < 3; row++)
                {
                    var center = new Vector2(width - 16 - i * 11 - row * 5, 4 + row * 9);
                    p.MoveTo(center + Vector2.right * 2.6f);
                    p.Arc(center, 2.6f, 0, 360);
                    p.ClosePath();
                }
                p.Fill();
            }
        }

        private static void DrawReel(MeshGenerationContext context)
        {
            var center = context.visualElement.layout.size * .5f;
            var p = context.painter2D;
            for (int i = 0; i < 5; i++)
            {
                p.strokeColor = i % 2 == 0 ? new Color(0, 0, 0, .55f) : new Color(1, .84f, .68f, .22f);
                p.lineWidth = i == 0 ? 3f : 1f;
                p.BeginPath();
                p.Arc(center, center.x * (1.03f - i * .1f), 0, 360);
                p.Stroke();
            }
        }

        public static void AddSlot(VisualElement row, VisualElement tile, int position,
            CharacterObject fighter, int level, int tier, bool selected)
        {
            var cell = new VisualElement();
            cell.AddToClassList("friendly-cell");
            row.Insert(row.childCount - 1, cell);
            cell.Add(tile);
            tile.AddToClassList("friendly-slot");
            tile.style.flexGrow = 0;
            tile.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                var width = evt.newRect.width;
                if (width > 0 && !Mathf.Approximately(width, evt.newRect.height))
                    tile.style.height = width;
            });
            tile.EnableInClassList("friendly-selected", selected);
            AddLabel(cell, FriendlyMatchSetup.PositionLabels[position], "friendly-pos-label");
            if (fighter == null)
            {
                if (tile is Button button) button.text = "+";
                else AddLabel(tile, "—", "friendly-unavailable");
                return;
            }

            var icon = CharacterIconView.CreateFilling(fighter, $"Lv {level} · C{tier}");
            icon.pickingMode = PickingMode.Ignore;
            tile.Add(icon);
            tile.tooltip = $"{fighter.FighterName} · Lv {level} · C{tier}";
        }

        public static void AddName(VisualElement inspector, CharacterObject fighter)
        {
            var name = fighter?.FighterName ?? "Empty Slot";
            // Series tags are long on the small inspector. Keep the full name available on hover.
            var end = name.StartsWith("[", StringComparison.Ordinal) ? name.IndexOf(']') : -1;
            var display = end >= 0 && end + 1 < name.Length ? name.Substring(end + 1).Trim() : name;
            var heading = AddLabel(inspector, display, "friendly-inspector-heading");
            heading.tooltip = name;
            heading.EnableInClassList("friendly-long-name", display.Length > 11);
            var line = new VisualElement();
            line.AddToClassList("friendly-title-accent");
            inspector.Add(line);
        }

        public static void AddArtifactTray(VisualElement inspector, string prefix, List<ArtifactInstance> artifacts,
            ArtifactSlot selected, Action<ArtifactSlot> select)
        {
            var tray = new VisualElement { name = prefix + "-artifact-tray" };
            tray.AddToClassList("friendly-artifact-strip");
            inspector.Add(tray);

            foreach (ArtifactSlot slot in Enum.GetValues(typeof(ArtifactSlot)))
            {
                var artifact = artifacts.Find(piece => piece.Slot == slot);
                var slotName = ArtifactRules.SlotName(slot);
                var cell = new VisualElement();
                cell.AddToClassList("friendly-artifact-cell");
                tray.Add(cell);

                var button = new Button(() => select(slot))
                {
                    text = artifact == null ? "+" : "",
                    name = prefix + "-artifact-" + slot,
                    tooltip = artifact == null ? slotName : $"{slotName} · {ArtifactItemView.Name(artifact)} +{artifact.Level}"
                };
                button.AddToClassList("friendly-artifact-slot-btn");
                button.EnableInClassList("friendly-selected", slot == selected);
                if (artifact != null)
                {
                    var frame = ArtifactItemView.CreateFrame(artifact, showOwner: false, iconSize: 60);
                    frame.style.width = Length.Percent(100);
                    frame.style.height = Length.Percent(100);
                    frame.Q(className: "artifact-item-icon").style.height = Length.Percent(100);
                    button.Add(frame);
                }
                cell.Add(button);
                AddLabel(cell, slot == ArtifactSlot.SandClock ? "Sand" : slotName, "friendly-artifact-slot-label");
            }
        }

        public static VisualElement CreateArtifactLevelPresets(string prefix, int level,
            Action<int> select)
        {
            var row = new VisualElement { name = prefix + "-artifact-level" };
            row.AddToClassList("friendly-setting");
            var presets = new[] { 0, 10, ArtifactRules.MaxLevel };
            // Show the exact level of a previously equipped piece even if it falls between presets.
            var label = AddLabel(row, Array.IndexOf(presets, level) >= 0 ? "Level" : $"Level +{level}",
                "friendly-setting-label");

            foreach (var preset in presets)
            {
                var button = new Button
                {
                    text = "+" + preset,
                    name = prefix + "-artifact-level-preset-" + preset
                };
                button.AddToClassList("friendly-choice");
                button.EnableInClassList("friendly-selected", level == preset);
                button.clicked += () =>
                {
                    select(preset);
                    label.text = "Level";
                    foreach (var choice in row.Children())
                        if (choice is Button)
                            choice.EnableInClassList("friendly-selected", choice == button);
                };
                row.Add(button);
            }

            return row;
        }

        public static void AddSettings(VisualElement inspector, string prefix, int level, int tier,
            StatBlock stats, Action<int> changeLevel, Action<int> changeTier)
        {
            void AddChoice(VisualElement parent, string id, int value, bool active, Action<int> select)
            {
                var button = new Button(() => select(value)) { name = prefix + id + value, text = value.ToString() };
                button.AddToClassList("friendly-choice");
                button.EnableInClassList("friendly-selected", active);
                parent.Add(button);
            }

            var levels = new VisualElement();
            levels.AddToClassList("friendly-setting");
            inspector.Add(levels);
            AddLabel(levels, "Level", "friendly-setting-label");
            foreach (var value in new[] { 1, 50, CharacterProgression.MaxLevel })
                AddChoice(levels, "-level-preset-", value, level == value, changeLevel);

            var tiers = new VisualElement();
            tiers.AddToClassList("friendly-setting");
            inspector.Add(tiers);
            AddLabel(tiers, "Ultimate Tier", "friendly-setting-label");
            for (var i = 0; i <= CharacterProgression.MaxConstellationTier; i++)
                AddChoice(tiers, "-tier-", i, i == tier, changeTier);

            if (stats == null) return;
            var box = new VisualElement { name = prefix + "-stat-summary" };
            box.AddToClassList("friendly-stat-summary");
            inspector.Add(box);
            void Stat(string label, long number)
            {
                var cell = new VisualElement();
                cell.AddToClassList("friendly-stat-cell");
                AddLabel(cell, label, "friendly-stat-cell-name");
                AddLabel(cell, number.ToString("N0"), "friendly-stat-cell-val");
                box.Add(cell);
            }
            Stat("CC", stats.CombatClass);
            Stat("HP", stats.MaxHealth);
            Stat("ATK", stats.Attack);
            Stat("DEF", stats.Defense);
        }

        public static void BindDrag(Button tile, Action tap, Func<bool, int, bool> valid, Action<bool, int> drop)
        {
            var pointer = -1;
            Vector2 start = default;
            Button highlighted = null;
            Image ghost = null;
            VisualElement layer = null;
            Button Pick(Vector2 point)
            {
                var hit = tile.panel?.Pick(point);
                while (hit != null && !hit.ClassListContains("friendly-slot")) hit = hit.parent;
                return hit as Button;
            }

            void Highlight(Button target)
            {
                if (target == highlighted) return;
                highlighted?.RemoveFromClassList("friendly-drop");
                highlighted = target;
                highlighted?.AddToClassList("friendly-drop");
            }

            void Reset()
            {
                pointer = -1;
                Highlight(null);
                ghost?.RemoveFromHierarchy();
                ghost = null;
                tile.RemoveFromClassList("friendly-dragging");
                tile.RemoveFromClassList("friendly-pressed");
            }

            tile.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0 || pointer >= 0) return;
                tile.AddToClassList("friendly-pressed");
                start = evt.position;
                pointer = evt.pointerId;
                tile.Focus();
                tile.CapturePointer(pointer);
                evt.StopImmediatePropagation();
            }, TrickleDown.TrickleDown);
            tile.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (evt.pointerId != pointer) return;
                evt.StopImmediatePropagation();
                if (ghost == null)
                {
                    if (Vector2.Distance(start, evt.position) < DragThreshold) return;
                    layer = tile;
                    while (layer.parent != null && !layer.ClassListContains("friendly-screen")) layer = layer.parent;
                    ghost = new Image
                    {
                        sprite = tile.Q<Image>("char-icon")?.sprite,
                        scaleMode = ScaleMode.ScaleAndCrop,
                        pickingMode = PickingMode.Ignore
                    };
                    ghost.AddToClassList("friendly-drag-ghost");
                    ghost.style.width = tile.layout.width;
                    ghost.style.height = tile.layout.height;
                    layer.Add(ghost);
                    tile.AddToClassList("friendly-dragging");
                }
                var point = layer.WorldToLocal(evt.position) - tile.layout.size * .5f;
                ghost.style.translate = new Translate(point.x, point.y);
                var target = Pick(evt.position);
                Highlight(target != tile && target?.userData is ValueTuple<bool, int> dest &&
                    valid(dest.Item1, dest.Item2) ? target : null);
            }, TrickleDown.TrickleDown);
            tile.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (evt.button != 0 || evt.pointerId != pointer) return;
                var target = Pick(evt.position);
                var dragged = ghost != null || Vector2.Distance(start, evt.position) >= DragThreshold;
                Reset();
                tile.ReleasePointer(evt.pointerId);
                evt.StopImmediatePropagation();
                if (!dragged && target == tile) tap();
                else if (dragged && target != tile && target?.userData is ValueTuple<bool, int> dest)
                    drop(dest.Item1, dest.Item2);
            }, TrickleDown.TrickleDown);
            tile.RegisterCallback<PointerCaptureOutEvent>(evt => { if (evt.pointerId == pointer) Reset(); });
            tile.RegisterCallback<PointerCancelEvent>(evt =>
            {
                if (evt.pointerId != pointer) return;
                Reset();
                tile.ReleasePointer(evt.pointerId);
            });
            tile.RegisterCallback<DetachFromPanelEvent>(_ => Reset());
        }
    }
}
