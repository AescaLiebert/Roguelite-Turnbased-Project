using System;
using System.Collections.Generic;
using FightingAllstar.Core.Run;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Route
{
    /// <summary>
    /// 3-beat transition from a committed Series Dungeon Boon Card on the Dungeon Route
    /// into the full-page Choose a Boon selection screen:
    /// 1) Deck chrome and sibling cards recede while the committed Boon Card lifts and zooms to center.
    /// 2) An expanding periwinkle-indigo veil portal blooms into the Choose a Boon cosmic backdrop.
    /// 3) Topbar, ornamental heading, 3 Boon choice cards (staggered), and Confirm CTA animate in.
    /// </summary>
    public sealed class SeriesDungeonBoonTransition
    {
        private const int ForwardDurationMs = 700;
        private const int ReverseDurationMs = 260;
        private const string TransitionLayerName = "series-boon-transition-layer";

        private readonly VisualElement _root;
        private readonly VisualElement _topbar;
        private readonly VisualElement _main;
        private readonly VisualElement _footer;
        private readonly VisualElement _boonPage;
        private readonly VisualElement _boonTopbar;
        private readonly VisualElement _boonHeading;
        private readonly VisualElement _boonCards;
        private readonly VisualElement _boonHint;
        private readonly VisualElement _boonFooter;

        private VisualElement _layer;
        private VisualElement _cardProxy;
        private VisualElement _portalOverlay;
        private IVisualElementScheduledItem _activeTween;
        private int _version;
        private Rect _startCardRect;
        private float _portalProgress;
        private float _portalFade;
        private readonly List<VisualElement> _siblingCards = new List<VisualElement>();
        private readonly List<VisualElement> _choiceCards = new List<VisualElement>();

        public bool IsTransitioning => _activeTween != null;

        public SeriesDungeonBoonTransition(VisualElement root)
        {
            _root = root;
            _topbar = root?.Q(className: "series-topbar");
            _main = root?.Q(className: "series-main");
            _footer = root?.Q(className: "series-footer");
            _boonPage = root?.Q("series-boon-page");
            _boonTopbar = _boonPage?.Q("boon-page-topbar");
            _boonHeading = _boonPage?.Q("boon-page-heading");
            _boonCards = _boonPage?.Q("boon-page-cards");
            _boonHint = _boonPage?.Q("boon-page-selection-hint");
            _boonFooter = _boonPage?.Q("boon-page-footer");
        }

        public void Cancel()
        {
            _version++;
            _activeTween?.Pause();
            _activeTween = null;
            CleanupOverlay();
            RestoreDeckTransforms();
            RestoreBoonPageTransforms();
        }

        public void PlayEnter(VisualElement clickedCard, SeriesBoonOffer offer, Action onComplete = null)
        {
            if (_root == null || _boonPage == null)
            {
                onComplete?.Invoke();
                return;
            }

            Cancel();
            var version = ++_version;

            if (!Application.isPlaying || _root.panel == null)
            {
                SetDeckVisible(false);
                _boonPage.style.display = DisplayStyle.Flex;
                RestoreBoonPageTransforms();
                onComplete?.Invoke();
                return;
            }

            PrepareForward(clickedCard, offer);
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
        public void BeginPreviewSample(VisualElement clickedCard, SeriesBoonOffer offer)
        {
            Cancel();
            PrepareForward(clickedCard, offer);
        }

        public void EndPreviewSample()
        {
            FinishForward();
        }

        public void PlayExit(Action onComplete = null)
        {
            if (_root == null || _boonPage == null)
            {
                onComplete?.Invoke();
                return;
            }

            Cancel();
            var version = ++_version;

            if (!Application.isPlaying || _root.panel == null || _boonPage.resolvedStyle.display == DisplayStyle.None)
            {
                _boonPage.style.display = DisplayStyle.None;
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
                _boonPage.style.opacity = 1f - eased;
                if (_boonCards != null)
                {
                    var s = Mathf.Lerp(1f, 0.94f, eased);
                    _boonCards.style.scale = new Scale(new Vector3(s, s, 1f));
                    _boonCards.style.translate = new Translate(0f, 18f * eased);
                }
                ApplyDeckVisibility(eased);
            }, () =>
            {
                if (_version != version) return;
                _activeTween = null;
                _boonPage.style.display = DisplayStyle.None;
                RestoreBoonPageTransforms();
                RestoreDeckTransforms();
                onComplete?.Invoke();
            });
        }

        private void PrepareForward(VisualElement clickedCard, SeriesBoonOffer offer)
        {
            CleanupOverlay();
            _siblingCards.Clear();
            _choiceCards.Clear();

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
                _startCardRect = new Rect(rootRect.width * 0.62f, rootRect.height * 0.18f, rootRect.width * 0.20f, rootRect.height * 0.56f);
            }

            var deck = _root.Q("series-cards");
            if (deck != null)
            {
                foreach (var child in deck.Children())
                    if (child != clickedCard) _siblingCards.Add(child);
            }

            if (_boonCards != null)
            {
                foreach (var child in _boonCards.Children())
                    _choiceCards.Add(child);
            }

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

            // Expanding periwinkle-indigo cosmic aperture overlay
            _portalOverlay = new VisualElement { pickingMode = PickingMode.Ignore };
            _portalOverlay.style.position = Position.Absolute;
            _portalOverlay.style.left = 0;
            _portalOverlay.style.right = 0;
            _portalOverlay.style.top = 0;
            _portalOverlay.style.bottom = 0;
            _portalOverlay.generateVisualContent += PaintBoonPortal;
            _layer.Add(_portalOverlay);

            // Lifting Boon card proxy drawn with the Boon Card visual silhouette + emblem
            _cardProxy = new VisualElement { pickingMode = PickingMode.Ignore };
            _cardProxy.AddToClassList("boon-transition-proxy");
            var bg = new VisualElement { pickingMode = PickingMode.Ignore };
            bg.style.position = Position.Absolute;
            bg.style.left = bg.style.right = bg.style.top = bg.style.bottom = 0;
            bg.generateVisualContent += ctx => SeriesDungeonVisuals.PaintCardBackdrop(ctx, RouteNodeType.Boon, offer);
            _cardProxy.Add(bg);

            var emblem = new VisualElement { pickingMode = PickingMode.Ignore };
            emblem.style.position = Position.Absolute;
            emblem.style.left = Length.Percent(20);
            emblem.style.right = Length.Percent(20);
            emblem.style.top = Length.Percent(20);
            emblem.style.bottom = Length.Percent(28);
            emblem.generateVisualContent += ctx => SeriesDungeonVisuals.PaintBoonEmblem(ctx, offer, selected: true);
            _cardProxy.Add(emblem);

            _layer.Add(_cardProxy);
            _root.Add(_layer);

            _boonPage.style.display = DisplayStyle.Flex;
            _boonPage.style.opacity = 0f;
            if (clickedCard != null) clickedCard.style.opacity = 0f;
        }

        public void SampleForward(float progress)
        {
            if (_root == null || _boonPage == null) return;
            var t = Mathf.Clamp01(progress);
            var rootSize = _root.contentRect.size;
            if (rootSize.x <= 1f || rootSize.y <= 1f) rootSize = new Vector2(1920f, 1080f);

            // Beat 1 (0.00 -> 0.34): Deck UI fades & slides away while clicked Boon Card glides to screen center.
            var exitEased = ScreenMotion.EaseOut(Mathf.Clamp01(t / 0.28f));
            ApplyDeckVisibility(1f - exitEased);

            var glideRaw = Mathf.Clamp01((t - 0.02f) / 0.34f);
            var glideEased = glideRaw * glideRaw * (3f - 2f * glideRaw);
            if (_cardProxy != null)
            {
                var targetW = Mathf.Clamp(rootSize.x * 0.17f, 220f, 320f);
                var targetH = targetW * 1.50f;
                var targetX = (rootSize.x - targetW) * 0.5f;
                var targetY = (rootSize.y - targetH) * 0.48f;

                _cardProxy.style.left = Mathf.Lerp(_startCardRect.x, targetX, glideEased);
                _cardProxy.style.top = Mathf.Lerp(_startCardRect.y, targetY, glideEased);
                _cardProxy.style.width = Mathf.Lerp(_startCardRect.width, targetW, glideEased);
                _cardProxy.style.height = Mathf.Lerp(_startCardRect.height, targetH, glideEased);

                var proxyFade = 1f - Mathf.Clamp01((t - 0.30f) / 0.14f);
                var proxyExpand = 1f + Mathf.Clamp01((t - 0.28f) / 0.16f) * 0.16f;
                _cardProxy.style.scale = new Scale(new Vector3(proxyExpand, proxyExpand, 1f));
                _cardProxy.style.opacity = proxyFade;
                _cardProxy.style.display = proxyFade > 0.005f ? DisplayStyle.Flex : DisplayStyle.None;
            }

            // Beat 2 (0.20 -> 0.62): Cosmic radial portal blooms outward from card center into Choose a Boon.
            var portalRaw = Mathf.Clamp01((t - 0.20f) / 0.42f);
            _portalProgress = portalRaw * portalRaw;
            _portalFade = t < 0.24f ? Mathf.Clamp01((t - 0.10f) / 0.14f) : 1f - Mathf.Clamp01((t - 0.60f) / 0.16f);
            if (_portalOverlay != null)
            {
                _portalOverlay.style.display = _portalFade > 0.005f ? DisplayStyle.Flex : DisplayStyle.None;
                _portalOverlay.MarkDirtyRepaint();
            }

            var pageAlpha = Mathf.Clamp01((t - 0.28f) / 0.16f);
            _boonPage.style.opacity = pageAlpha;
            if (t >= 0.36f) SetDeckVisible(false);

            // Beat 3 (0.46 -> 1.00): Layered Enter for Topbar, Heading, 3 Boon Cards (staggered), and Confirm CTA.
            var topEased = ScreenMotion.EaseOut(Mathf.Clamp01((t - 0.46f) / 0.32f));
            var headEased = ScreenMotion.EaseOut(Mathf.Clamp01((t - 0.50f) / 0.34f));
            var footerEased = ScreenMotion.EaseOut(Mathf.Clamp01((t - 0.68f) / 0.32f));

            if (_boonTopbar != null)
            {
                _boonTopbar.style.opacity = topEased;
                _boonTopbar.style.translate = new Translate(0f, Mathf.Lerp(-20f, 0f, topEased));
            }
            if (_boonHeading != null)
            {
                var hs = Mathf.Lerp(0.95f, 1f, headEased);
                _boonHeading.style.opacity = headEased;
                _boonHeading.style.scale = new Scale(new Vector3(hs, hs, 1f));
                _boonHeading.style.translate = new Translate(0f, Mathf.Lerp(12f, 0f, headEased));
            }

            for (var i = 0; i < _choiceCards.Count; i++)
            {
                var card = _choiceCards[i];
                if (card == null) continue;
                var startT = 0.52f + i * 0.065f;
                var cEased = ScreenMotion.EaseOut(Mathf.Clamp01((t - startT) / 0.34f));
                var cs = Mathf.Lerp(0.92f, 1f, cEased);
                card.style.opacity = cEased;
                card.style.translate = new Translate(0f, Mathf.Lerp(28f, 0f, cEased));
                card.style.scale = new Scale(new Vector3(cs, cs, 1f));
            }

            if (_boonHint != null)
            {
                _boonHint.style.opacity = footerEased;
            }
            if (_boonFooter != null)
            {
                _boonFooter.style.opacity = footerEased;
                _boonFooter.style.translate = new Translate(0f, Mathf.Lerp(16f, 0f, footerEased));
            }
        }

        private void FinishForward()
        {
            CleanupOverlay();
            SetDeckVisible(false);
            _boonPage.style.display = DisplayStyle.Flex;
            RestoreBoonPageTransforms();
        }

        private void PaintBoonPortal(MeshGenerationContext context)
        {
            var rect = context.visualElement.contentRect;
            if (rect.width <= 4f || rect.height <= 4f || _portalFade <= 0.005f) return;

            var p = context.painter2D;
            var w = rect.width;
            var h = rect.height;
            var center = Vector2.Lerp(_startCardRect.center, new Vector2(w * 0.5f, h * 0.48f), _portalProgress);
            var maxR = Mathf.Sqrt(w * w + h * h) * 0.85f;
            var openR = Mathf.Lerp(40f, maxR, _portalProgress);

            // Outer midnight indigo aperture mask
            var thickness = Mathf.Max(2f, maxR * 1.45f);
            p.strokeColor = new Color(0.06f, 0.07f, 0.14f, 0.94f * _portalFade);
            p.lineWidth = thickness;
            p.BeginPath();
            p.Arc(center, openR + thickness * 0.5f, 0f, 360f);
            p.Stroke();

            // Luminous lavender-periwinkle arcane ring blooming at the portal edge
            var rimAlpha = Mathf.Sin(Mathf.Clamp01(_portalProgress) * Mathf.PI) * _portalFade;
            if (rimAlpha > 0.01f)
            {
                p.strokeColor = new Color(0.45f, 0.58f, 1f, 0.72f * rimAlpha);
                p.lineWidth = Mathf.Lerp(12f, 28f, _portalProgress);
                p.BeginPath();
                p.Arc(center, openR, 0f, 360f);
                p.Stroke();

                p.strokeColor = new Color(0.92f, 0.95f, 1f, 0.86f * rimAlpha);
                p.lineWidth = Mathf.Lerp(3f, 6.5f, _portalProgress);
                p.BeginPath();
                p.Arc(center, openR + 3f, -25f, 145f);
                p.Stroke();
                p.BeginPath();
                p.Arc(center, openR + 3f, 165f, 320f);
                p.Stroke();
            }
        }

        private void ApplyDeckVisibility(float visible)
        {
            var inv = 1f - visible;
            if (_topbar != null)
            {
                _topbar.style.opacity = visible;
                _topbar.style.translate = new Translate(0f, -28f * inv);
            }
            if (_footer != null)
            {
                _footer.style.opacity = visible;
                _footer.style.translate = new Translate(0f, 28f * inv);
            }
            if (_main != null)
                _main.style.opacity = visible;

            for (var i = 0; i < _siblingCards.Count; i++)
            {
                var card = _siblingCards[i];
                if (card == null) continue;
                var sc = Mathf.Lerp(0.90f, 1f, visible);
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

        private void RestoreBoonPageTransforms()
        {
            ClearTransform(_boonPage);
            ClearTransform(_boonTopbar);
            ClearTransform(_boonHeading);
            ClearTransform(_boonCards);
            ClearTransform(_boonHint);
            ClearTransform(_boonFooter);
            if (_boonCards != null)
                foreach (var c in _boonCards.Children()) ClearTransform(c);
            _choiceCards.Clear();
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
            _portalOverlay = null;
        }
    }
}
