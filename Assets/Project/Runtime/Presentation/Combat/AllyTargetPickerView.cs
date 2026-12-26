using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Combat
{
    /// <summary>
    /// Full-screen ally target selection overlay modeled after the circular cyan target-ring reference:
    /// glowing blue arcane rings with bouncing cyan arrows and "TARGET" labels positioned over each
    /// living active ally, paired with a sleek dark bottom skill-info bar and bottom-right card preview.
    /// </summary>
    public sealed class AllyTargetPickerView : VisualElement
    {
        public sealed class AllyEntry
        {
            public string FighterId;
            public string DisplayName;
            public Sprite Portrait;
            public Transform WorldTarget;
        }

        private sealed class TargetRingNode
        {
            public AllyEntry Entry;
            public Button Root;
            public TargetChevronElement Arrow;
            public ArcaneRingElement Ring;
        }

        private readonly List<TargetRingNode> _nodes = new List<TargetRingNode>();
        private readonly VisualElement _backdrop;
        private readonly VisualElement _ringLayer;
        private readonly VisualElement _bottomBar;
        private readonly VisualElement _cardPreviewHost;

        public AllyTargetPickerView(
            IReadOnlyList<AllyEntry> allies,
            Sprite skillTypeIcon,
            string skillTitle,
            string skillDescription,
            VisualElement cardPreview,
            Action<string> onSelect,
            Action onCancel)
        {
            name = "ally-target-picker";
            AddToClassList("ally-target-picker-overlay");

            // Clicking empty space outside ally rings or the bottom bar cancels cleanly.
            _backdrop = new VisualElement { name = "ally-target-backdrop" };
            _backdrop.AddToClassList("ally-target-backdrop");
            _backdrop.RegisterCallback<ClickEvent>(_ => onCancel?.Invoke());
            Add(_backdrop);

            _ringLayer = new VisualElement { name = "ally-target-ring-layer", pickingMode = PickingMode.Ignore };
            _ringLayer.AddToClassList("ally-target-ring-layer");
            Add(_ringLayer);

            if (allies != null)
            {
                for (var i = 0; i < allies.Count; i++)
                {
                    var ally = allies[i];
                    if (ally == null) continue;
                    var fighterId = ally.FighterId;

                    var nodeButton = new Button(() => onSelect?.Invoke(fighterId))
                    {
                        name = "ally-target-node-" + fighterId
                    };
                    nodeButton.AddToClassList("ally-target-node");

                    var arrow = new TargetChevronElement { pickingMode = PickingMode.Ignore };
                    arrow.AddToClassList("ally-target-arrow");
                    nodeButton.Add(arrow);

                    var ringContainer = new VisualElement { pickingMode = PickingMode.Ignore };
                    ringContainer.AddToClassList("ally-target-ring-box");

                    var ring = new ArcaneRingElement { pickingMode = PickingMode.Ignore };
                    ring.AddToClassList("ally-target-arcane-ring");
                    ringContainer.Add(ring);

                    var portraitMask = new VisualElement { pickingMode = PickingMode.Ignore };
                    portraitMask.AddToClassList("ally-target-portrait-mask");
                    var portrait = new Image
                    {
                        sprite = ally.Portrait,
                        scaleMode = ScaleMode.ScaleAndCrop,
                        pickingMode = PickingMode.Ignore
                    };
                    portrait.AddToClassList("ally-target-portrait");
                    portraitMask.Add(portrait);
                    ringContainer.Add(portraitMask);

                    var targetLabel = new Label("TARGET") { pickingMode = PickingMode.Ignore };
                    targetLabel.AddToClassList("ally-target-word");
                    ringContainer.Add(targetLabel);

                    nodeButton.Add(ringContainer);
                    _ringLayer.Add(nodeButton);

                    _nodes.Add(new TargetRingNode
                    {
                        Entry = ally,
                        Root = nodeButton,
                        Arrow = arrow,
                        Ring = ring
                    });
                }
            }

            // Bottom dark translucent skill-info bar + bottom-right card preview.
            _bottomBar = new VisualElement { name = "ally-target-bottom-bar" };
            _bottomBar.AddToClassList("ally-target-bottom-bar");

            var cancelButton = new Button(() => onCancel?.Invoke())
            {
                name = "ally-target-cancel",
                text = "✕ Cancel"
            };
            cancelButton.AddToClassList("ally-target-cancel-button");
            _bottomBar.Add(cancelButton);

            var infoColumn = new VisualElement { pickingMode = PickingMode.Ignore };
            infoColumn.AddToClassList("ally-target-info-column");

            var headerRow = new VisualElement { pickingMode = PickingMode.Ignore };
            headerRow.AddToClassList("ally-target-header-row");
            if (skillTypeIcon != null)
            {
                var typeImg = new Image
                {
                    sprite = skillTypeIcon,
                    scaleMode = ScaleMode.ScaleToFit,
                    pickingMode = PickingMode.Ignore
                };
                typeImg.AddToClassList("ally-target-type-icon");
                headerRow.Add(typeImg);
            }
            var titleLabel = new Label(string.IsNullOrWhiteSpace(skillTitle) ? "Select Ally" : skillTitle)
            {
                pickingMode = PickingMode.Ignore
            };
            titleLabel.AddToClassList("ally-target-skill-title");
            headerRow.Add(titleLabel);
            infoColumn.Add(headerRow);

            var divider = new VisualElement { pickingMode = PickingMode.Ignore };
            divider.AddToClassList("ally-target-divider");
            infoColumn.Add(divider);

            var descLabel = new Label(string.IsNullOrWhiteSpace(skillDescription) ? "Choose an ally target." : skillDescription)
            {
                pickingMode = PickingMode.Ignore
            };
            descLabel.AddToClassList("ally-target-skill-desc");
            infoColumn.Add(descLabel);

            _bottomBar.Add(infoColumn);

            _cardPreviewHost = new VisualElement { name = "ally-target-card-preview", pickingMode = PickingMode.Ignore };
            _cardPreviewHost.AddToClassList("ally-target-card-preview");
            if (cardPreview != null)
            {
                cardPreview.pickingMode = PickingMode.Ignore;
                _cardPreviewHost.Add(cardPreview);
            }
            _bottomBar.Add(_cardPreviewHost);

            Add(_bottomBar);
        }

        public void UpdateProjection(Func<Vector3, (bool ok, Vector2 point, Vector2 layerSize)> projector, float unscaledTime)
        {
            if (_nodes.Count == 0) return;

            var layerSize = layout.size;
            var fallbackWidth = layerSize.x > 1f ? layerSize.x : 1280f;
            var fallbackHeight = layerSize.y > 1f ? layerSize.y : 720f;
            var nodeHalfW = 72f;
            var nodeHalfH = 84f;

            var arrowBob = Mathf.Sin(unscaledTime * 6.5f) * 6f;
            var ringPhase = unscaledTime;

            for (var i = 0; i < _nodes.Count; i++)
            {
                var node = _nodes[i];
                var placed = false;
                if (projector != null && node.Entry.WorldTarget != null && node.Entry.WorldTarget.gameObject.activeInHierarchy)
                {
                    var result = projector(node.Entry.WorldTarget.position + Vector3.up * 1.15f);
                    if (result.ok)
                    {
                        var clampedX = Mathf.Clamp(result.point.x, nodeHalfW + 12f, Mathf.Max(nodeHalfW + 12f, result.layerSize.x - nodeHalfW - 12f));
                        var clampedY = Mathf.Clamp(result.point.y, nodeHalfH + 16f, Mathf.Max(nodeHalfH + 16f, result.layerSize.y - 230f));
                        node.Root.style.left = clampedX - nodeHalfW;
                        node.Root.style.top = clampedY - nodeHalfH;
                        placed = true;
                    }
                }

                if (!placed)
                {
                    var spacing = Mathf.Min(210f, (fallbackWidth - 160f) / Mathf.Max(1, _nodes.Count));
                    var startX = fallbackWidth * .5f - spacing * (_nodes.Count - 1) * .5f;
                    node.Root.style.left = startX + i * spacing - nodeHalfW;
                    node.Root.style.top = fallbackHeight * .44f - nodeHalfH;
                }

                node.Arrow.style.translate = new Translate(0f, arrowBob);
                node.Ring.Phase = ringPhase + i * .7f;
            }
        }

        private sealed class TargetChevronElement : VisualElement
        {
            public TargetChevronElement()
            {
                generateVisualContent += OnGenerate;
            }

            private void OnGenerate(MeshGenerationContext context)
            {
                var r = contentRect;
                if (r.width <= 1f || r.height <= 1f) return;
                var painter = context.painter2D;
                var cx = r.width * .5f;

                // Soft cyan outer glow arrow.
                painter.fillColor = new Color(.25f, .86f, 1f, .45f);
                painter.BeginPath();
                painter.MoveTo(new Vector2(cx, r.height));
                painter.LineTo(new Vector2(cx - 19f, r.height * .32f));
                painter.LineTo(new Vector2(cx - 7f, r.height * .32f));
                painter.LineTo(new Vector2(cx - 7f, 0f));
                painter.LineTo(new Vector2(cx + 7f, 0f));
                painter.LineTo(new Vector2(cx + 7f, r.height * .32f));
                painter.LineTo(new Vector2(cx + 19f, r.height * .32f));
                painter.ClosePath();
                painter.Fill();

                // Crisp bright cyan-white inner arrow.
                painter.fillColor = new Color(.62f, .96f, 1f, .98f);
                painter.BeginPath();
                painter.MoveTo(new Vector2(cx, r.height - 3f));
                painter.LineTo(new Vector2(cx - 14f, r.height * .38f));
                painter.LineTo(new Vector2(cx - 4.5f, r.height * .38f));
                painter.LineTo(new Vector2(cx - 4.5f, 3f));
                painter.LineTo(new Vector2(cx + 4.5f, 3f));
                painter.LineTo(new Vector2(cx + 4.5f, r.height * .38f));
                painter.LineTo(new Vector2(cx + 14f, r.height * .38f));
                painter.ClosePath();
                painter.Fill();
            }
        }

        private sealed class ArcaneRingElement : VisualElement
        {
            private float _phase;
            public float Phase
            {
                get => _phase;
                set { _phase = value; MarkDirtyRepaint(); }
            }

            public ArcaneRingElement()
            {
                generateVisualContent += OnGenerate;
            }

            private void OnGenerate(MeshGenerationContext context)
            {
                var r = contentRect;
                if (r.width <= 1f || r.height <= 1f) return;
                var painter = context.painter2D;
                var center = r.center;
                var maxRadius = Mathf.Min(r.width, r.height) * .5f;
                var pulse = .5f + .5f * Mathf.Sin(_phase * 4.2f);

                // Outer luminous blue aura halo.
                painter.strokeColor = new Color(.14f, .52f, 1f, .28f + .16f * pulse);
                painter.lineWidth = 14f;
                painter.BeginPath();
                painter.Arc(center, maxRadius - 8f, 0f, 360f);
                painter.Stroke();

                // Primary electric-blue magic ring.
                painter.strokeColor = new Color(.22f, .68f, 1f, .92f);
                painter.lineWidth = 5f;
                painter.BeginPath();
                painter.Arc(center, maxRadius - 9f, 0f, 360f);
                painter.Stroke();

                // Inner bright cyan ring.
                painter.strokeColor = new Color(.64f, .95f, 1f, .95f);
                painter.lineWidth = 2.2f;
                painter.BeginPath();
                painter.Arc(center, maxRadius - 17f, 0f, 360f);
                painter.Stroke();

                // Rotating arcane rune ticks between outer & inner rings.
                painter.strokeColor = new Color(.68f, .94f, 1f, .78f);
                painter.lineWidth = 2f;
                var rot = _phase * .65f;
                for (var i = 0; i < 12; i++)
                {
                    var angle = rot + i * (Mathf.PI * 2f / 12f);
                    var cos = Mathf.Cos(angle);
                    var sin = Mathf.Sin(angle);
                    var p0 = center + new Vector2(cos, sin) * (maxRadius - 16f);
                    var p1 = center + new Vector2(cos, sin) * (maxRadius - 10f);
                    painter.BeginPath();
                    painter.MoveTo(p0);
                    painter.LineTo(p1);
                    painter.Stroke();
                }
            }
        }
    }
}
