using System;
using System.Collections.Generic;
using FightingAllstar.Core.Run;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Route
{
    /// <summary>
    /// Frame-by-frame 3-beat transition from a clicked Series Dungeon encounter card into the
    /// full-page Stage Info screen:
    /// 1) Deck UI exits while camera zooms Ease-In into the clicked card's artwork.
    /// 2) Masked portal aperture expands Ease-In from the card picture into the Stage Info page.
    /// 3) Stage Info hero art, topbar, info panel, and Prepare Team CTA play a layered Enter animation.
    /// </summary>
    public sealed class SeriesDungeonStageTransition
    {
        private const int ForwardDurationMs = 760;
        private const int ReverseDurationMs = 300;
        private const string TransitionLayerName = "series-stage-transition-layer";

        private readonly VisualElement _root;
        private readonly VisualElement _topbar;
        private readonly VisualElement _main;
        private readonly VisualElement _footer;
        private readonly VisualElement _stagePage;
        private readonly VisualElement _stageTopbar;
        private readonly VisualElement _stageHero;
        private readonly VisualElement _stagePanel;
        private readonly VisualElement _stageCta;

        private VisualElement _layer;
        private VisualElement _cardProxy;
        private VisualElement _maskOverlay;
        private IVisualElementScheduledItem _activeTween;
        private int _version;
        private Rect _startCardRect;
        private RouteNodeType _activeType;
        private float _maskProgress;
        private float _maskFade = 1f;
        private Color _accentColor;
        private readonly List<VisualElement> _siblingCards = new List<VisualElement>();

        public bool IsTransitioning => _activeTween != null;

        public SeriesDungeonStageTransition(VisualElement root)
        {
            _root = root;
            _topbar = root?.Q(className: "series-topbar");
            _main = root?.Q(className: "series-main");
            _footer = root?.Q(className: "series-footer");
            _stagePage = root?.Q("series-stage-page");
            _stageTopbar = _stagePage?.Q(className: "stage-page-topbar");
            _stageHero = _stagePage?.Q("stage-page-hero-wrap");
            _stagePanel = _stagePage?.Q("stage-page-panel");
            _stageCta = _stagePage?.Q("stage-page-commit");
        }

        public void Cancel()
        {
            _version++;
            _activeTween?.Pause();
            _activeTween = null;
            CleanupOverlay();
            RestoreDeckTransforms();
            RestoreStagePageTransforms();
        }

        public void PlayEnter(VisualElement clickedCard, RouteNodeType type, Sprite artwork, Action onComplete = null)
        {
            if (_root == null || _stagePage == null) { onComplete?.Invoke(); return; }
            Cancel();
            var version = ++_version;
            _activeType = type;
            _accentColor = AccentFor(type);

            if (!Application.isPlaying || _root.panel == null)
            {
                SetDeckVisible(false);
                _stagePage.style.display = DisplayStyle.Flex;
                RestoreStagePageTransforms();
                onComplete?.Invoke();
                return;
            }

            PrepareForward(clickedCard, type, artwork);
            SampleForward(0f);

            _activeTween = ScreenMotion.Animate(_root, ForwardDurationMs, progress =>
            {
                if (_version != version) return;
                SampleForward(progress);
            }, () =>
            {
                if (_version != version) return;
                _activeTween = null;
                FinishForward();
                onComplete?.Invoke();
            });
        }

        /// <summary>
        /// Deterministic sampler for automated frame-by-frame verification captures (t in [0..1]).
        /// </summary>
        public void BeginPreviewSample(VisualElement clickedCard, RouteNodeType type, Sprite artwork)
        {
            Cancel();
            _activeType = type;
            _accentColor = AccentFor(type);
            PrepareForward(clickedCard, type, artwork);
        }

        public void EndPreviewSample()
        {
            FinishForward();
        }

        public void PlayExit(Action onComplete = null)
        {
            if (_root == null || _stagePage == null) { onComplete?.Invoke(); return; }
            Cancel();
            var version = ++_version;

            if (!Application.isPlaying || _root.panel == null || _stagePage.resolvedStyle.display == DisplayStyle.None)
            {
                _stagePage.style.display = DisplayStyle.None;
                SetDeckVisible(true);
                RestoreDeckTransforms();
                onComplete?.Invoke();
                return;
            }

            SetDeckVisible(true);
            _activeTween = ScreenMotion.Animate(_root, ReverseDurationMs, progress =>
            {
                if (_version != version) return;
                var eased = ScreenMotion.EaseOut(progress);
                _stagePage.style.opacity = 1f - eased;
                if (_stagePanel != null)
                    _stagePanel.style.translate = new Translate(48f * eased, 0f);
                if (_stageHero != null)
                    _stageHero.style.scale = new Scale(new Vector3(Mathf.Lerp(1f, 0.94f, eased), Mathf.Lerp(1f, 0.94f, eased), 1f));
                ApplyDeckVisibility(eased);
            }, () =>
            {
                if (_version != version) return;
                _activeTween = null;
                _stagePage.style.display = DisplayStyle.None;
                RestoreStagePageTransforms();
                RestoreDeckTransforms();
                onComplete?.Invoke();
            });
        }

        private void PrepareForward(VisualElement clickedCard, RouteNodeType type, Sprite artwork)
        {
            CleanupOverlay();
            _siblingCards.Clear();

            var rootRect = _root.worldBound;
            if (rootRect.width <= 1f || rootRect.height <= 1f)
                rootRect = new Rect(0, 0, 1920f, 1080f);

            var cardFrame = clickedCard?.Q(className: "series-card-frame") ?? clickedCard;
            if (cardFrame != null && cardFrame.worldBound.width > 10f)
            {
                var wb = cardFrame.worldBound;
                _startCardRect = new Rect(wb.x - rootRect.x, wb.y - rootRect.y, wb.width, wb.height);
            }
            else
            {
                _startCardRect = new Rect(rootRect.width * 0.38f, rootRect.height * 0.16f, rootRect.width * 0.24f, rootRect.height * 0.62f);
            }

            var deck = _root.Q("series-cards");
            if (deck != null)
            {
                foreach (var child in deck.Children())
                    if (child != clickedCard) _siblingCards.Add(child);
            }

            // Build transition overlay above deck and Stage Info.
            _layer = new VisualElement
            {
                name = TransitionLayerName,
                pickingMode = PickingMode.Ignore
            };
            _layer.style.position = Position.Absolute;
            _layer.style.left = 0;
            _layer.style.right = 0;
            _layer.style.top = 0;
            _layer.style.bottom = 0;
            _layer.style.overflow = Overflow.Hidden;

            // Masked iris/portal overlay revealing the Stage Info page underneath.
            _maskOverlay = new VisualElement { pickingMode = PickingMode.Ignore };
            _maskOverlay.style.position = Position.Absolute;
            _maskOverlay.style.left = 0;
            _maskOverlay.style.right = 0;
            _maskOverlay.style.top = 0;
            _maskOverlay.style.bottom = 0;
            _maskOverlay.generateVisualContent += PaintPortalMask;
            _layer.Add(_maskOverlay);

            // Zooming card proxy cloned from the clicked card artwork.
            _cardProxy = new VisualElement { pickingMode = PickingMode.Ignore };
            _cardProxy.AddToClassList("series-transition-card");
            _cardProxy.style.position = Position.Absolute;
            _cardProxy.style.borderTopColor =
                _cardProxy.style.borderRightColor =
                _cardProxy.style.borderBottomColor =
                _cardProxy.style.borderLeftColor = _accentColor;

            var bg = new VisualElement { pickingMode = PickingMode.Ignore };
            bg.style.position = Position.Absolute;
            bg.style.left = bg.style.right = bg.style.top = bg.style.bottom = 0;
            bg.generateVisualContent += ctx => SeriesDungeonVisuals.PaintCardBackdrop(ctx, type, default);
            _cardProxy.Add(bg);

            if (artwork != null)
            {
                var img = new VisualElement { pickingMode = PickingMode.Ignore };
                img.style.position = Position.Absolute;
                img.style.left = 0;
                img.style.right = 0;
                img.style.top = 0;
                img.style.bottom = 0;
                img.style.backgroundImage = new StyleBackground(artwork);
                img.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover);
                img.style.backgroundPositionX = new BackgroundPosition(BackgroundPositionKeyword.Center);
                img.style.backgroundPositionY = new BackgroundPosition(BackgroundPositionKeyword.Top);
                _cardProxy.Add(img);
            }

            _layer.Add(_cardProxy);
            _root.Add(_layer);

            _stagePage.style.display = DisplayStyle.Flex;
            _stagePage.style.opacity = 0f;
            if (clickedCard != null) clickedCard.style.opacity = 0f;
        }

        public void SampleForward(float progress)
        {
            if (_root == null || _stagePage == null) return;
            var t = Mathf.Clamp01(progress);
            var rootSize = _root.contentRect.size;
            if (rootSize.x <= 1f || rootSize.y <= 1f) rootSize = new Vector2(1920f, 1080f);

            // Beat 1 (0.00 -> 0.36): All deck UI exits smoothly while zooming Ease-In into Card Picture.
            var exitT = Mathf.Clamp01(t / 0.28f);
            var exitEased = ScreenMotion.EaseOut(exitT);
            ApplyDeckVisibility(1f - exitEased);

            var zoomRaw = Mathf.Clamp01((t - 0.04f) / 0.38f);
            var zoomEaseIn = zoomRaw * zoomRaw * (0.4f + 0.6f * zoomRaw); // punchy Ease-In into card art

            if (_cardProxy != null)
            {
                // Target rect converges smoothly onto the Stage Info left hero artwork frame (width 58%, full height).
                var targetW = rootSize.x * 0.62f;
                var targetH = rootSize.y * 1.04f;
                var targetX = -rootSize.x * 0.02f;
                var targetY = -rootSize.y * 0.02f;

                var x = Mathf.Lerp(_startCardRect.x, targetX, zoomEaseIn);
                var y = Mathf.Lerp(_startCardRect.y, targetY, zoomEaseIn);
                var w = Mathf.Lerp(_startCardRect.width, targetW, zoomEaseIn);
                var h = Mathf.Lerp(_startCardRect.height, targetH, zoomEaseIn);

                _cardProxy.style.left = x;
                _cardProxy.style.top = y;
                _cardProxy.style.width = w;
                _cardProxy.style.height = h;
                _cardProxy.style.borderTopLeftRadius =
                    _cardProxy.style.borderTopRightRadius =
                    _cardProxy.style.borderBottomLeftRadius =
                    _cardProxy.style.borderBottomRightRadius = Mathf.Lerp(22f, 0f, zoomEaseIn);

                var proxyFade = 1f - Mathf.Clamp01((t - 0.28f) / 0.12f);
                _cardProxy.style.opacity = proxyFade;
                _cardProxy.style.display = proxyFade > 0.005f ? DisplayStyle.Flex : DisplayStyle.None;
            }

            // Beat 2 (0.28 -> 0.70): Masked portal reveals Stage Info page in Ease-In.
            var maskRaw = Mathf.Clamp01((t - 0.28f) / 0.42f);
            _maskProgress = maskRaw * maskRaw; // Ease-In portal opening
            _maskFade = t < 0.26f ? Mathf.Clamp01((t - 0.14f) / 0.12f) : 1f - Mathf.Clamp01((t - 0.68f) / 0.14f);
            if (_maskOverlay != null)
            {
                _maskOverlay.style.display = _maskFade > 0.005f ? DisplayStyle.Flex : DisplayStyle.None;
                _maskOverlay.MarkDirtyRepaint();
            }

            // Show Stage Info canvas crisply underneath the expanding portal mask.
            var pageAlpha = Mathf.Clamp01((t - 0.28f) / 0.10f);
            _stagePage.style.opacity = pageAlpha;
            if (t >= 0.36f) SetDeckVisible(false);

            // Beat 3 (0.58 -> 1.00): Stage Info layered Enter animation (Ease-Out).
            var enterHero = ScreenMotion.EaseOut(Mathf.Clamp01((t - 0.36f) / 0.44f));
            var enterHeader = ScreenMotion.EaseOut(Mathf.Clamp01((t - 0.56f) / 0.32f));
            var enterPanel = ScreenMotion.EaseOut(Mathf.Clamp01((t - 0.60f) / 0.34f));
            var enterCta = ScreenMotion.EaseOut(Mathf.Clamp01((t - 0.70f) / 0.30f));

            if (_stageHero != null)
            {
                var hs = Mathf.Lerp(1.06f, 1f, enterHero);
                _stageHero.style.scale = new Scale(new Vector3(hs, hs, 1f));
                _stageHero.style.translate = new Translate(Mathf.Lerp(-16f, 0f, enterHero), 0f);
                _stageHero.style.opacity = 1f;
            }
            if (_stageTopbar != null)
            {
                _stageTopbar.style.translate = new Translate(0f, Mathf.Lerp(-22f, 0f, enterHeader));
                _stageTopbar.style.opacity = enterHeader;
            }
            if (_stagePanel != null)
            {
                _stagePanel.style.translate = new Translate(Mathf.Lerp(64f, 0f, enterPanel), 0f);
                _stagePanel.style.opacity = enterPanel;
            }
            if (_stageCta != null)
            {
                _stageCta.style.translate = new Translate(0f, Mathf.Lerp(18f, 0f, enterCta));
                _stageCta.style.opacity = enterCta;
            }
        }

        private void FinishForward()
        {
            CleanupOverlay();
            SetDeckVisible(false);
            _stagePage.style.display = DisplayStyle.Flex;
            RestoreStagePageTransforms();
        }

        private void PaintPortalMask(MeshGenerationContext context)
        {
            var rect = context.visualElement.contentRect;
            if (rect.width <= 4f || rect.height <= 4f || _maskFade <= 0.005f) return;
            var p = context.painter2D;
            var w = rect.width;
            var h = rect.height;

            // Portal center starts near the clicked card center and sweeps toward left-center hero focal point.
            var startCenter = _startCardRect.center;
            var endCenter = new Vector2(w * 0.36f, h * 0.50f);
            var center = Vector2.Lerp(startCenter, endCenter, _maskProgress);

            var maxRadius = Mathf.Sqrt(w * w + h * h) * 0.92f;
            var minRadius = Mathf.Min(_startCardRect.width, _startCardRect.height) * 0.22f;
            var openR = Mathf.Lerp(minRadius, maxRadius, _maskProgress);

            // Outer dark mask ring with cutout opening (built from 4 overlapping thick curved shutter petals / aperture ring)
            // Using a thick stroke circle whose inner edge = openR covers everything outside the circular/organic portal cleanly!
            var strokeThickness = Mathf.Max(2f, maxRadius * 1.45f);
            var midRadius = openR + strokeThickness * 0.5f;

            p.strokeColor = new Color(0.06f, 0.07f, 0.11f, 0.96f * _maskFade);
            p.lineWidth = strokeThickness;
            p.BeginPath();
            p.Arc(center, midRadius, 0f, 360f);
            p.Stroke();

            // Luminous anime portal rim + secondary energy ring around the opening edge!
            var rimAlpha = Mathf.Sin(Mathf.Clamp01(_maskProgress) * Mathf.PI) * _maskFade;
            if (rimAlpha > 0.01f)
            {
                p.strokeColor = new Color(_accentColor.r, _accentColor.g, _accentColor.b, 0.82f * rimAlpha);
                p.lineWidth = Mathf.Lerp(14f, 34f, _maskProgress);
                p.BeginPath();
                p.Arc(center, openR, 0f, 360f);
                p.Stroke();

                p.strokeColor = new Color(1f, 0.96f, 0.92f, 0.90f * rimAlpha);
                p.lineWidth = Mathf.Lerp(4f, 9f, _maskProgress);
                p.BeginPath();
                p.Arc(center, openR + 4f, -35f, 150f);
                p.Stroke();
                p.BeginPath();
                p.Arc(center, openR + 4f, 175f, 315f);
                p.Stroke();

                // Radial kinetic slash shards bursting outward along the mask edge
                p.fillColor = new Color(_accentColor.r, _accentColor.g, _accentColor.b, 0.70f * rimAlpha);
                for (var i = 0; i < 6; i++)
                {
                    var angle = (i * 60f + 18f + _maskProgress * 22f) * Mathf.Deg2Rad;
                    var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    var perp = new Vector2(-dir.y, dir.x);
                    var p0 = center + dir * Mathf.Max(8f, openR - 22f);
                    var p1 = center + dir * (openR + 48f) + perp * 11f;
                    var p2 = center + dir * (openR + 96f);
                    var p3 = center + dir * (openR + 48f) - perp * 11f;
                    p.BeginPath();
                    p.MoveTo(p0);
                    p.LineTo(p1);
                    p.LineTo(p2);
                    p.LineTo(p3);
                    p.ClosePath();
                    p.Fill();
                }
            }
        }

        private void ApplyDeckVisibility(float visible)
        {
            var inv = 1f - visible;
            if (_topbar != null)
            {
                _topbar.style.opacity = visible;
                _topbar.style.translate = new Translate(0f, -34f * inv);
            }
            if (_footer != null)
            {
                _footer.style.opacity = visible;
                _footer.style.translate = new Translate(0f, 34f * inv);
            }
            if (_main != null)
            {
                _main.style.opacity = visible;
            }
            for (var i = 0; i < _siblingCards.Count; i++)
            {
                var card = _siblingCards[i];
                if (card == null) continue;
                var sc = Mathf.Lerp(0.88f, 1f, visible);
                card.style.opacity = visible;
                card.style.scale = new Scale(new Vector3(sc, sc, 1f));
            }
        }

        private void SetDeckVisible(bool visible)
        {
            var d = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (_topbar != null) _topbar.style.display = d;
            if (_main != null) _main.style.display = d;
            if (_footer != null) _footer.style.display = d;
        }

        private void RestoreDeckTransforms()
        {
            ClearTransform(_topbar);
            ClearTransform(_main);
            ClearTransform(_footer);
            var deck = _root?.Q("series-cards");
            if (deck != null)
                foreach (var c in deck.Children()) ClearTransform(c);
            _siblingCards.Clear();
        }

        private void RestoreStagePageTransforms()
        {
            ClearTransform(_stagePage);
            ClearTransform(_stageTopbar);
            ClearTransform(_stageHero);
            ClearTransform(_stagePanel);
            ClearTransform(_stageCta);
        }

        private static void ClearTransform(VisualElement element)
        {
            if (element == null) return;
            element.style.opacity = StyleKeyword.Null;
            element.style.translate = StyleKeyword.Null;
            element.style.scale = StyleKeyword.Null;
        }

        private void CleanupOverlay()
        {
            if (_layer != null)
            {
                _layer.RemoveFromHierarchy();
                _layer = null;
            }
            _cardProxy = null;
            _maskOverlay = null;
        }

        private static Color AccentFor(RouteNodeType type) => type switch
        {
            RouteNodeType.Boss => new Color(0.941f, 0.353f, 0.486f, 1f),
            RouteNodeType.Elite => new Color(0.45f, 0.56f, 1.0f, 1f),
            _ => new Color(0.29f, 0.62f, 1.0f, 1f)
        };
    }
}
