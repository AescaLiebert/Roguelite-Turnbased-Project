using System.Collections.Generic;
using FightingAllstar.Core.Run;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Route
{
    /// <summary>
    /// Procedural vector graphics and card/screen animations for the Series Dungeon UI:
    /// perforated ticket edges, coral barcode tabs, segmented title underline, faceted
    /// Fragment crystal icons, boss skull emblems, action pill icons, and atmospheric backdrops.
    /// </summary>
    internal static class SeriesDungeonVisuals
    {
        private static readonly Color CoralAccent = new Color(0.941f, 0.353f, 0.486f, 1f);
        private static readonly Color CoralSoft = new Color(0.941f, 0.353f, 0.486f, 0.45f);
        private static readonly Color CreamTicket = new Color(0.949f, 0.933f, 0.902f, 1f);
        private static readonly Color DarkInk = new Color(0.098f, 0.094f, 0.114f, 1f);
        private static readonly Color GoldAccent = new Color(0.953f, 0.722f, 0.294f, 1f);

        public static void PaintTitleAccent(MeshGenerationContext context)
        {
            var rect = context.visualElement.contentRect;
            if (rect.width <= 4f || rect.height <= 1f) return;
            var p = context.painter2D;
            var h = Mathf.Max(3f, rect.height);
            var y = (rect.height - h) * 0.5f;
            var solidW = Mathf.Max(24f, rect.width - 54f);

            p.fillColor = CoralAccent;
            FillRoundedRect(p, new Rect(0, y, solidW, h), h * 0.5f);

            var dashX = solidW + 7f;
            float[] widths = { 12f, 9f, 7f, 5f };
            float[] alphas = { 0.92f, 0.76f, 0.56f, 0.36f };
            for (var i = 0; i < widths.Length && dashX + widths[i] <= rect.width + 1f; i++)
            {
                p.fillColor = new Color(CoralAccent.r, CoralAccent.g, CoralAccent.b, alphas[i]);
                FillRoundedRect(p, new Rect(dashX, y, widths[i], h), h * 0.45f);
                dashX += widths[i] + 4f;
            }
        }

        public static void PaintTrayChrome(MeshGenerationContext context)
        {
            var el = context.visualElement;
            var size = el.layout.size;
            var radius = el.resolvedStyle.borderTopLeftRadius;
            if (radius <= 2f || Mathf.Min(size.x, size.y) < radius * 2f) return;
            var p = context.painter2D;

            void StrokeRim(float inset, float offsetY, float width, Color color)
            {
                p.lineWidth = width;
                p.strokeColor = color;
                p.BeginPath();
                var r = Mathf.Max(2f, radius - inset);
                p.Arc(new Vector2(radius, radius + offsetY), r, 180, 270);
                p.Arc(new Vector2(size.x - radius, radius + offsetY), r, 270, 360);
                p.Arc(new Vector2(size.x - radius, size.y - radius + offsetY), r, 0, 90);
                p.Arc(new Vector2(radius, size.y - radius + offsetY), r, 90, 180);
                p.ClosePath();
                p.Stroke();
            }

            StrokeRim(-4f, 5f, 10f, new Color(0f, 0f, 0f, 0.24f));
            StrokeRim(-1f, 2f, 3f, new Color(0f, 0f, 0f, 0.45f));
            StrokeRim(2f, 0f, 1.5f, new Color(0.68f, 0.76f, 0.98f, 0.26f));
        }

        public static void PaintBarcodeTab(MeshGenerationContext context)
        {
            var rect = context.visualElement.contentRect;
            if (rect.width <= 8f || rect.height <= 6f) return;
            var p = context.painter2D;
            var r = Mathf.Min(10f, rect.height * 0.45f);

            p.fillColor = CoralAccent;
            FillRoundedRect(p, new Rect(0, 0, rect.width, rect.height), r);

            // Crisp barcode stripes matching the mockup's top-left card tag.
            float[] bars = { 2.5f, 4.5f, 2f, 2f, 4f, 2f, 3.5f, 2f, 4.5f, 2f };
            float[] gaps = { 3f, 3f, 2.5f, 4f, 2.5f, 3f, 2.5f, 3.5f, 2.5f, 0f };
            var totalW = 0f;
            for (var i = 0; i < bars.Length; i++) totalW += bars[i] + gaps[i];
            var x = (rect.width - totalW) * 0.5f;
            var top = rect.height * 0.22f;
            var barH = rect.height * 0.50f;
            p.fillColor = DarkInk;
            for (var i = 0; i < bars.Length; i++)
            {
                FillRect(p, new Rect(x, top, bars[i], barH));
                x += bars[i] + gaps[i];
            }
        }

        public static void PaintTicketFooter(MeshGenerationContext context)
        {
            var rect = context.visualElement.contentRect;
            if (rect.width <= 8f || rect.height <= 8f) return;
            var p = context.painter2D;

            const float notchRadius = 4.2f;
            const float step = 13.5f;
            var notchY = 4.5f;

            // Draw solid cream stub body from the perforation baseline to the card bottom.
            p.fillColor = CreamTicket;
            p.BeginPath();
            p.MoveTo(new Vector2(0, notchY));
            var count = Mathf.Max(2, Mathf.FloorToInt((rect.width - 14f) / step));
            var span = count * step;
            var startX = (rect.width - span) * 0.5f;
            for (var i = 0; i <= count; i++)
            {
                var cx = startX + i * step;
                p.LineTo(new Vector2(cx - notchRadius, notchY));
                // Semicircular dip downward into the cream stub = dark perforation bite along top edge.
                p.Arc(new Vector2(cx, notchY), notchRadius, 180f, 0f, ArcDirection.CounterClockwise);
            }
            p.LineTo(new Vector2(rect.width, notchY));
            p.LineTo(new Vector2(rect.width, rect.height));
            p.LineTo(new Vector2(0, rect.height));
            p.ClosePath();
            p.Fill();

            // Subtle warm bottom shading line inside the stub.
            p.fillColor = new Color(0.84f, 0.80f, 0.74f, 0.55f);
            FillRect(p, new Rect(0, rect.height - 4f, rect.width, 4f));
        }

        public static void PaintFragmentCrystal(MeshGenerationContext context)
        {
            var rect = context.visualElement.contentRect;
            var s = Mathf.Min(rect.width, rect.height);
            if (s <= 4f) return;
            var ox = (rect.width - s) * 0.5f;
            var oy = (rect.height - s) * 0.5f;
            var p = context.painter2D;

            Vector2 Pt(float u, float v) => new Vector2(ox + u * s, oy + v * s);

            // Outer crystal silhouette (tilted hexagonal prism gem).
            var top = Pt(0.58f, 0.05f);
            var rightTop = Pt(0.86f, 0.30f);
            var rightBot = Pt(0.74f, 0.78f);
            var bottom = Pt(0.38f, 0.96f);
            var leftBot = Pt(0.14f, 0.68f);
            var leftTop = Pt(0.24f, 0.24f);
            var center = Pt(0.50f, 0.48f);

            // Base violet body.
            p.fillColor = new Color(0.53f, 0.33f, 0.84f, 1f);
            FillPoly(p, top, rightTop, rightBot, bottom, leftBot, leftTop);

            // Bright top-left highlight facet.
            p.fillColor = new Color(0.88f, 0.77f, 1.0f, 1f);
            FillPoly(p, top, center, leftTop);

            // Mid lavender upper-right facet.
            p.fillColor = new Color(0.73f, 0.55f, 0.96f, 1f);
            FillPoly(p, top, rightTop, center);

            // Bright left-side catchlight facet.
            p.fillColor = new Color(0.79f, 0.64f, 0.98f, 1f);
            FillPoly(p, leftTop, center, leftBot);

            // Deep amethyst lower-right shadow facet.
            p.fillColor = new Color(0.38f, 0.21f, 0.67f, 1f);
            FillPoly(p, rightTop, rightBot, bottom, center);

            // Lower-left rich violet facet.
            p.fillColor = new Color(0.52f, 0.34f, 0.82f, 1f);
            FillPoly(p, leftBot, center, bottom);

            // Crisp specular edge highlight.
            p.strokeColor = new Color(0.97f, 0.92f, 1f, 0.85f);
            p.lineWidth = Mathf.Max(1f, s * 0.045f);
            p.BeginPath();
            p.MoveTo(leftTop);
            p.LineTo(top);
            p.LineTo(center);
            p.Stroke();
        }

        public static void PaintCardBackdrop(MeshGenerationContext context, RouteNodeType type, SeriesBoonOffer boonOffer)
        {
            var rect = context.visualElement.contentRect;
            if (rect.width <= 4f || rect.height <= 4f) return;
            var p = context.painter2D;
            var w = rect.width;
            var h = rect.height;

            Color bgDark, glowColor, slashColor;
            if (type == RouteNodeType.Boss)
            {
                bgDark = new Color(0.14f, 0.09f, 0.12f, 1f);
                glowColor = new Color(0.72f, 0.16f, 0.28f, 0.34f);
                slashColor = new Color(0.95f, 0.28f, 0.42f, 0.52f);
            }
            else if (type == RouteNodeType.Elite)
            {
                bgDark = new Color(0.09f, 0.13f, 0.22f, 1f);
                glowColor = new Color(0.20f, 0.52f, 0.94f, 0.34f);
                slashColor = new Color(0.36f, 0.72f, 1.0f, 0.48f);
            }
            else if (type == RouteNodeType.Boon)
            {
                switch (boonOffer)
                {
                    case SeriesBoonOffer.EmberSeal:
                        bgDark = new Color(0.20f, 0.10f, 0.10f, 1f);
                        glowColor = new Color(0.95f, 0.46f, 0.18f, 0.34f);
                        slashColor = new Color(1.0f, 0.72f, 0.36f, 0.48f);
                        break;
                    case SeriesBoonOffer.IronWard:
                        bgDark = new Color(0.10f, 0.15f, 0.22f, 1f);
                        glowColor = new Color(0.42f, 0.72f, 0.96f, 0.32f);
                        slashColor = new Color(0.76f, 0.88f, 0.98f, 0.46f);
                        break;
                    case SeriesBoonOffer.StarEcho:
                        bgDark = new Color(0.15f, 0.10f, 0.23f, 1f);
                        glowColor = new Color(0.68f, 0.42f, 0.96f, 0.34f);
                        slashColor = new Color(0.88f, 0.74f, 1.0f, 0.48f);
                        break;
                    default: // Lifebloom
                        bgDark = new Color(0.08f, 0.20f, 0.18f, 1f);
                        glowColor = new Color(0.28f, 0.88f, 0.66f, 0.32f);
                        slashColor = new Color(0.64f, 0.96f, 0.74f, 0.52f);
                        break;
                }
            }
            else // Normal Encounter
            {
                bgDark = new Color(0.15f, 0.13f, 0.12f, 1f);
                glowColor = new Color(0.84f, 0.58f, 0.26f, 0.28f);
                slashColor = new Color(0.96f, 0.74f, 0.42f, 0.36f);
            }

            p.fillColor = bgDark;
            FillRect(p, rect);

            // Smooth radial atmosphere glow (14 low-alpha steps eliminate concentric banding).
            var center = new Vector2(w * 0.5f, h * 0.47f);
            var maxR = Mathf.Max(w, h) * 0.64f;
            const int glowSteps = 14;
            for (var ring = 0; ring < glowSteps; ring++)
            {
                var t = 1f - (float)ring / glowSteps;
                var falloff = (1f - t) * (1f - t);
                p.fillColor = new Color(glowColor.r, glowColor.g, glowColor.b, glowColor.a * (0.045f + 0.095f * falloff));
                p.BeginPath();
                p.Arc(center, maxR * t, 0f, 360f);
                p.ClosePath();
                p.Fill();
            }

            if (type == RouteNodeType.Boon)
            {
                // Stylized metallic suspension clamp + circular halo ring matching the Lifebloom mockup card.
                var ringR = Mathf.Min(w, h) * 0.34f;
                var stemTop = 0f;
                var stemBot = Mathf.Max(14f, center.y - ringR + 4f);
                p.fillColor = new Color(0.62f, 0.68f, 0.72f, 0.55f);
                FillRect(p, new Rect(center.x - 5.5f, stemTop, 11f, stemBot));
                p.fillColor = new Color(0.84f, 0.89f, 0.93f, 0.65f);
                FillRoundedRect(p, new Rect(center.x - 12f, Mathf.Max(4f, stemBot - 16f), 24f, 14f), 4f);

                // Outer mechanical ring with subtle specular arc
                p.strokeColor = new Color(0.78f, 0.85f, 0.89f, 0.62f);
                p.lineWidth = 7f;
                p.BeginPath();
                p.Arc(center, ringR, -74f, 254f);
                p.Stroke();

                // Secondary accent orbital arcs
                p.strokeColor = slashColor;
                p.lineWidth = 2.2f;
                p.BeginPath();
                p.Arc(center, ringR + 12f, 18f, 148f);
                p.Stroke();
                p.BeginPath();
                p.Arc(center, ringR + 12f, 198f, 330f);
                p.Stroke();

                // Floating stylized leaves / sparks around the ring
                var leafOffsets = new[]
                {
                    new Vector3(-ringR * 0.88f, -ringR * 0.72f, -35f),
                    new Vector3(ringR * 0.86f, -ringR * 0.60f, 32f),
                    new Vector3(-ringR * 0.76f, ringR * 0.82f, 25f),
                    new Vector3(ringR * 0.74f, ringR * 0.76f, -28f)
                };
                p.fillColor = new Color(slashColor.r, slashColor.g, slashColor.b, 0.55f);
                foreach (var lo in leafOffsets)
                {
                    var lx = center.x + lo.x;
                    var ly = center.y + lo.y;
                    var rad = lo.z * Mathf.Deg2Rad;
                    var dx = Mathf.Cos(rad) * 11f;
                    var dy = Mathf.Sin(rad) * 11f;
                    var nx = -Mathf.Sin(rad) * 4.5f;
                    var ny = Mathf.Cos(rad) * 4.5f;
                    FillPoly(p,
                        new Vector2(lx - dx, ly - dy),
                        new Vector2(lx + nx, ly + ny),
                        new Vector2(lx + dx, ly + dy),
                        new Vector2(lx - nx, ly - ny));
                }
            }
            else
            {
                // Diagonal dynamic sakuga energy slashes behind character art.
                p.fillColor = slashColor;
                FillPoly(p,
                    new Vector2(-w * 0.1f, h * 0.86f),
                    new Vector2(w * 1.1f, h * 0.18f),
                    new Vector2(w * 1.1f, h * 0.25f),
                    new Vector2(-w * 0.1f, h * 0.94f));

                p.fillColor = new Color(slashColor.r, slashColor.g, slashColor.b, slashColor.a * 0.55f);
                FillPoly(p,
                    new Vector2(-w * 0.1f, h * 0.64f),
                    new Vector2(w * 0.95f, h * 0.04f),
                    new Vector2(w * 0.95f, h * 0.09f),
                    new Vector2(-w * 0.1f, h * 0.69f));
            }
        }

        public static void PaintBossSkull(MeshGenerationContext context)
        {
            var rect = context.visualElement.contentRect;
            var s = Mathf.Min(rect.width, rect.height);
            if (s <= 4f) return;
            var ox = (rect.width - s) * 0.5f;
            var oy = (rect.height - s) * 0.5f;
            var p = context.painter2D;

            // Cranium
            p.fillColor = GoldAccent;
            p.BeginPath();
            p.Arc(new Vector2(ox + s * 0.50f, oy + s * 0.44f), s * 0.34f, 0f, 360f);
            p.ClosePath();
            p.Fill();

            // Jaw block
            FillRoundedRect(p, new Rect(ox + s * 0.29f, oy + s * 0.58f, s * 0.42f, s * 0.26f), s * 0.08f);

            // Small devil horns matching mockup's boss skull emblem
            FillPoly(p,
                new Vector2(ox + s * 0.24f, oy + s * 0.26f),
                new Vector2(ox + s * 0.16f, oy + s * 0.08f),
                new Vector2(ox + s * 0.36f, oy + s * 0.17f));
            FillPoly(p,
                new Vector2(ox + s * 0.76f, oy + s * 0.26f),
                new Vector2(ox + s * 0.84f, oy + s * 0.08f),
                new Vector2(ox + s * 0.64f, oy + s * 0.17f));

            // Dark eye sockets & teeth slits
            p.fillColor = DarkInk;
            p.BeginPath();
            p.Arc(new Vector2(ox + s * 0.38f, oy + s * 0.46f), s * 0.085f, 0f, 360f);
            p.ClosePath();
            p.Fill();
            p.BeginPath();
            p.Arc(new Vector2(ox + s * 0.62f, oy + s * 0.46f), s * 0.085f, 0f, 360f);
            p.ClosePath();
            p.Fill();
            FillRect(p, new Rect(ox + s * 0.42f, oy + s * 0.72f, s * 0.045f, s * 0.12f));
            FillRect(p, new Rect(ox + s * 0.535f, oy + s * 0.72f, s * 0.045f, s * 0.12f));
        }

        public static void PaintBackChevron(MeshGenerationContext context)
        {
            var rect = context.visualElement.contentRect;
            var s = Mathf.Min(rect.width, rect.height);
            if (s <= 4f) return;
            var cx = rect.width * 0.5f;
            var cy = rect.height * 0.5f;
            var p = context.painter2D;
            p.strokeColor = new Color(0.95f, 0.94f, 0.91f, 1f);
            p.lineWidth = Mathf.Max(2.2f, s * 0.14f);
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;
            p.BeginPath();
            p.MoveTo(new Vector2(cx + s * 0.16f, cy - s * 0.28f));
            p.LineTo(new Vector2(cx - s * 0.18f, cy));
            p.LineTo(new Vector2(cx + s * 0.16f, cy + s * 0.28f));
            p.Stroke();
        }

        public static void PaintCloseCross(MeshGenerationContext context)
        {
            var rect = context.visualElement.contentRect;
            var s = Mathf.Min(rect.width, rect.height);
            if (s <= 4f) return;
            var cx = rect.width * 0.5f;
            var cy = rect.height * 0.5f;
            var d = s * 0.24f;
            var p = context.painter2D;
            p.strokeColor = new Color(0.95f, 0.94f, 0.91f, 1f);
            p.lineWidth = Mathf.Max(2.2f, s * 0.13f);
            p.lineCap = LineCap.Round;
            p.BeginPath();
            p.MoveTo(new Vector2(cx - d, cy - d));
            p.LineTo(new Vector2(cx + d, cy + d));
            p.MoveTo(new Vector2(cx + d, cy - d));
            p.LineTo(new Vector2(cx - d, cy + d));
            p.Stroke();
        }

        public static void PaintListIcon(MeshGenerationContext context)
        {
            var rect = context.visualElement.contentRect;
            var s = Mathf.Min(rect.width, rect.height);
            if (s <= 4f) return;
            var ox = (rect.width - s) * 0.5f;
            var oy = (rect.height - s) * 0.5f;
            var p = context.painter2D;
            p.fillColor = DarkInk;
            float[] ys = { 0.25f, 0.50f, 0.75f };
            var barH = Mathf.Max(2.2f, s * 0.13f);
            for (var i = 0; i < ys.Length; i++)
            {
                var cy = oy + ys[i] * s;
                p.BeginPath();
                p.Arc(new Vector2(ox + s * 0.18f, cy), barH * 0.55f, 0f, 360f);
                p.ClosePath();
                p.Fill();
                FillRoundedRect(p, new Rect(ox + s * 0.34f, cy - barH * 0.5f, s * 0.54f, barH), barH * 0.45f);
            }
        }

        public static void PaintRefreshIcon(MeshGenerationContext context)
        {
            var rect = context.visualElement.contentRect;
            var s = Mathf.Min(rect.width, rect.height);
            if (s <= 4f) return;
            var c = new Vector2(rect.width * 0.5f, rect.height * 0.5f);
            var r = s * 0.32f;
            var p = context.painter2D;
            p.strokeColor = DarkInk;
            p.lineWidth = Mathf.Max(2.2f, s * 0.125f);
            p.lineCap = LineCap.Round;
            p.BeginPath();
            p.Arc(c, r, -155f, -20f);
            p.Stroke();
            p.BeginPath();
            p.Arc(c, r, 25f, 160f);
            p.Stroke();

            // Two crisp triangular arrowheads
            p.fillColor = DarkInk;
            var a1 = new Vector2(c.x + Mathf.Cos(-20f * Mathf.Deg2Rad) * r, c.y + Mathf.Sin(-20f * Mathf.Deg2Rad) * r);
            FillPoly(p, a1 + new Vector2(s * 0.08f, s * 0.04f), a1 + new Vector2(-s * 0.14f, s * 0.04f), a1 + new Vector2(s * 0.02f, -s * 0.15f));
            var a2 = new Vector2(c.x + Mathf.Cos(160f * Mathf.Deg2Rad) * r, c.y + Mathf.Sin(160f * Mathf.Deg2Rad) * r);
            FillPoly(p, a2 + new Vector2(-s * 0.08f, -s * 0.04f), a2 + new Vector2(s * 0.14f, -s * 0.04f), a2 + new Vector2(-s * 0.02f, s * 0.15f));
        }

        /// <summary>
        /// Deals Series Dungeon stage cards in with a crisp staggered cubic ease-out reveal
        /// following the Friendly Match Animating standard. In Edit Mode preview captures,
        /// settles immediately at final transforms.
        /// </summary>
        public static void RevealCards(VisualElement deck, bool animate)
        {
            if (deck == null) return;
            var cards = new List<VisualElement>();
            foreach (var child in deck.Children()) cards.Add(child);
            if (cards.Count == 0) return;

            if (!animate || !Application.isPlaying || deck.panel == null)
            {
                foreach (var card in cards)
                {
                    ScreenMotion.Cancel(card);
                    card.style.opacity = StyleKeyword.Null;
                    card.style.translate = StyleKeyword.Null;
                    card.style.scale = StyleKeyword.Null;
                }
                return;
            }

            for (var i = 0; i < cards.Count; i++)
            {
                var card = cards[i];
                ScreenMotion.Cancel(card);
                card.style.opacity = 0f;
                card.style.translate = new Translate(0f, 24f);
                card.style.scale = new Scale(new Vector3(0.96f, 0.96f, 1f));
                var delay = 35 + i * 55;
                ScreenMotion.Animate(card, 300, progress =>
                {
                    var eased = ScreenMotion.EaseOut(progress);
                    card.style.opacity = eased;
                    card.style.translate = new Translate(0f, 24f * (1f - eased));
                    var sc = Mathf.Lerp(0.96f, 1f, eased);
                    card.style.scale = new Scale(new Vector3(sc, sc, 1f));
                }, () =>
                {
                    card.style.opacity = StyleKeyword.Null;
                    card.style.translate = StyleKeyword.Null;
                    card.style.scale = StyleKeyword.Null;
                }, delay);
            }
        }

        private static void FillRect(Painter2D p, Rect r)
        {
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin, r.yMin));
            p.LineTo(new Vector2(r.xMax, r.yMin));
            p.LineTo(new Vector2(r.xMax, r.yMax));
            p.LineTo(new Vector2(r.xMin, r.yMax));
            p.ClosePath();
            p.Fill();
        }

        private static void FillRoundedRect(Painter2D p, Rect r, float radius)
        {
            var rad = Mathf.Clamp(radius, 0f, Mathf.Min(r.width, r.height) * 0.5f);
            if (rad <= 0.5f)
            {
                FillRect(p, r);
                return;
            }
            p.BeginPath();
            p.Arc(new Vector2(r.xMin + rad, r.yMin + rad), rad, 180f, 270f);
            p.Arc(new Vector2(r.xMax - rad, r.yMin + rad), rad, 270f, 360f);
            p.Arc(new Vector2(r.xMax - rad, r.yMax - rad), rad, 0f, 90f);
            p.Arc(new Vector2(r.xMin + rad, r.yMax - rad), rad, 90f, 180f);
            p.ClosePath();
            p.Fill();
        }

        private static void FillPoly(Painter2D p, params Vector2[] pts)
        {
            if (pts == null || pts.Length < 3) return;
            p.BeginPath();
            p.MoveTo(pts[0]);
            for (var i = 1; i < pts.Length; i++) p.LineTo(pts[i]);
            p.ClosePath();
            p.Fill();
        }

        // ====================================================================
        // Choose a Boon Page — Cosmic Backdrop, Notched Cards, Emblems & Glow
        // ====================================================================

        private const float BoonCardPad = 8f;
        private const float BoonCardSplitRatio = 0.575f;

        public static void PaintBoonBackdrop(MeshGenerationContext context)
        {
            var rect = context.visualElement.contentRect;
            if (rect.width <= 4f || rect.height <= 4f) return;
            var p = context.painter2D;
            var w = rect.width;
            var h = rect.height;

            // Deep midnight indigo base
            p.fillColor = new Color(0.071f, 0.075f, 0.133f, 1f);
            FillRect(p, rect);

            // Soft radial center atmosphere halo behind the 3 cards (multi-step, zero banding)
            var center = new Vector2(w * 0.50f, h * 0.46f);
            var maxR = Mathf.Max(w, h) * 0.56f;
            for (var i = 0; i < 12; i++)
            {
                var t = 1f - (float)i / 12f;
                p.fillColor = new Color(0.16f, 0.18f, 0.34f, 0.022f);
                p.BeginPath();
                p.Arc(center, maxR * t, 0f, 360f);
                p.ClosePath();
                p.Fill();
            }

            // Subtle sweeping translucent dark ribbon silhouettes (top-left & bottom-right)
            p.strokeColor = new Color(0.14f, 0.15f, 0.26f, 0.46f);
            p.lineWidth = Mathf.Max(22f, h * 0.032f);
            p.lineCap = LineCap.Round;
            p.BeginPath();
            p.MoveTo(new Vector2(-w * 0.04f, h * 0.24f));
            p.BezierCurveTo(new Vector2(w * 0.14f, h * 0.12f), new Vector2(w * 0.32f, h * 0.04f), new Vector2(w * 0.58f, -h * 0.02f));
            p.Stroke();

            p.strokeColor = new Color(0.13f, 0.14f, 0.25f, 0.42f);
            p.lineWidth = Mathf.Max(28f, h * 0.042f);
            p.BeginPath();
            p.MoveTo(new Vector2(w * 0.78f, h * 1.04f));
            p.BezierCurveTo(new Vector2(w * 0.88f, h * 0.82f), new Vector2(w * 0.94f, h * 0.68f), new Vector2(w * 1.04f, h * 0.54f));
            p.Stroke();

            p.strokeColor = new Color(0.12f, 0.14f, 0.24f, 0.36f);
            p.lineWidth = Mathf.Max(18f, h * 0.024f);
            p.BeginPath();
            p.MoveTo(new Vector2(w * 0.88f, h * 1.04f));
            p.BezierCurveTo(new Vector2(w * 0.93f, h * 0.86f), new Vector2(w * 0.98f, h * 0.74f), new Vector2(w * 1.04f, h * 0.64f));
            p.Stroke();

            // Luminous lavender-blue cosmic light ribbon: top-left arc
            PaintGlowingArc(p,
                new Vector2(-w * 0.03f, h * 0.165f),
                new Vector2(w * 0.20f, h * 0.105f),
                new Vector2(w * 0.42f, h * 0.025f),
                new Vector2(w * 0.64f, -h * 0.02f),
                new Color(0.45f, 0.52f, 0.96f, 1f),
                new Color(0.92f, 0.95f, 1f, 1f),
                1.0f);

            // Subtle secondary top-left echo strand
            PaintGlowingArc(p,
                new Vector2(-w * 0.02f, h * 0.195f),
                new Vector2(w * 0.16f, h * 0.120f),
                new Vector2(w * 0.34f, h * 0.045f),
                new Vector2(w * 0.52f, -h * 0.01f),
                new Color(0.40f, 0.46f, 0.88f, 1f),
                new Color(0.76f, 0.82f, 1f, 1f),
                0.38f);

            // Luminous lavender-blue cosmic light ribbon: bottom-right arc
            PaintGlowingArc(p,
                new Vector2(w * 0.34f, h * 1.015f),
                new Vector2(w * 0.64f, h * 0.945f),
                new Vector2(w * 0.86f, h * 0.915f),
                new Vector2(w * 1.04f, h * 0.895f),
                new Color(0.45f, 0.52f, 0.96f, 1f),
                new Color(0.93f, 0.95f, 1f, 1f),
                0.85f);

            // Soft elongated highlight shimmer along the bottom-right cosmic ribbon (zero bullseye rings)
            PaintGlowingArc(p,
                new Vector2(w * 0.72f, h * 0.935f),
                new Vector2(w * 0.80f, h * 0.922f),
                new Vector2(w * 0.87f, h * 0.912f),
                new Vector2(w * 0.94f, h * 0.904f),
                new Color(0.58f, 0.70f, 1f, 1f),
                new Color(0.98f, 0.99f, 1f, 1f),
                0.72f);
        }

        private static void PaintGlowingArc(Painter2D p, Vector2 a, Vector2 c1, Vector2 c2, Vector2 b,
            Color outerColor, Color coreColor, float intensity)
        {
            p.lineCap = LineCap.Round;
            float[] widths = { 18f, 9f, 4f, 1.6f };
            float[] alphas = { 0.07f, 0.16f, 0.34f, 0.82f };
            for (var i = 0; i < widths.Length; i++)
            {
                var col = i == widths.Length - 1 ? coreColor : outerColor;
                p.strokeColor = new Color(col.r, col.g, col.b, alphas[i] * intensity);
                p.lineWidth = widths[i];
                p.BeginPath();
                p.MoveTo(a);
                p.BezierCurveTo(c1, c2, b);
                p.Stroke();
            }
        }

        public static void PaintBoonBackArrow(MeshGenerationContext context)
        {
            var rect = context.visualElement.contentRect;
            var s = Mathf.Min(rect.width, rect.height);
            if (s <= 4f) return;
            var cx = rect.width * 0.5f;
            var cy = rect.height * 0.5f;
            var p = context.painter2D;

            p.strokeColor = new Color(0.95f, 0.94f, 0.91f, 1f);
            p.lineWidth = Mathf.Max(2.0f, s * 0.115f);
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;

            // Horizontal shaft
            p.BeginPath();
            p.MoveTo(new Vector2(cx + s * 0.28f, cy));
            p.LineTo(new Vector2(cx - s * 0.24f, cy));
            p.Stroke();

            // Left-pointing arrowhead
            p.BeginPath();
            p.MoveTo(new Vector2(cx - s * 0.02f, cy - s * 0.24f));
            p.LineTo(new Vector2(cx - s * 0.27f, cy));
            p.LineTo(new Vector2(cx - s * 0.02f, cy + s * 0.24f));
            p.Stroke();
        }

        public static void PaintBoonFragmentEmblem(MeshGenerationContext context)
        {
            var rect = context.visualElement.contentRect;
            var s = Mathf.Min(rect.width, rect.height);
            if (s <= 4f) return;
            var c = new Vector2(rect.width * 0.5f, rect.height * 0.5f);
            var r = s * 0.44f;
            var p = context.painter2D;

            // Soft violet outer aura
            p.fillColor = new Color(0.56f, 0.36f, 0.96f, 0.26f);
            p.BeginPath();
            p.Arc(c, r * 1.18f, 0f, 360f);
            p.ClosePath();
            p.Fill();

            // Hexagonal faceted violet crystal
            var hex = new Vector2[6];
            for (var i = 0; i < 6; i++)
            {
                var ang = (-90f + i * 60f) * Mathf.Deg2Rad;
                hex[i] = new Vector2(c.x + Mathf.Cos(ang) * r, c.y + Mathf.Sin(ang) * r);
            }
            p.fillColor = new Color(0.52f, 0.34f, 0.88f, 1f);
            FillPoly(p, hex);

            // Top-left bright facet & lower-right deep facet
            p.fillColor = new Color(0.78f, 0.65f, 1f, 0.92f);
            FillPoly(p, hex[0], hex[1], c, hex[5]);
            p.fillColor = new Color(0.35f, 0.20f, 0.68f, 0.88f);
            FillPoly(p, hex[2], hex[3], hex[4], c);

            // Crisp luminous rim
            p.strokeColor = new Color(0.90f, 0.82f, 1f, 0.85f);
            p.lineWidth = Mathf.Max(1.1f, s * 0.055f);
            p.BeginPath();
            p.MoveTo(hex[0]);
            for (var i = 1; i < 6; i++) p.LineTo(hex[i]);
            p.ClosePath();
            p.Stroke();

            // Inner glowing star sparkle
            p.fillColor = new Color(1f, 0.98f, 1f, 0.96f);
            FillFourPointStar(p, c, r * 0.64f, r * 0.22f);
        }

        public static void PaintBoonHeadingOrnament(MeshGenerationContext context, bool starOnRight)
        {
            var rect = context.visualElement.contentRect;
            if (rect.width <= 8f || rect.height <= 4f) return;
            var p = context.painter2D;
            var cy = rect.height * 0.5f;
            var starX = starOnRight ? rect.width - 10f : 10f;
            var lineStart = starOnRight ? 0f : 24f;
            var lineEnd = starOnRight ? rect.width - 24f : rect.width;
            var span = Mathf.Max(1f, lineEnd - lineStart);

            // Smoothly tapering hairline leading to the 4-point star
            const int segs = 14;
            for (var i = 0; i < segs; i++)
            {
                var t0 = (float)i / segs;
                var t1 = (float)(i + 1) / segs;
                var fade = starOnRight ? (t0 + t1) * 0.5f : 1f - (t0 + t1) * 0.5f;
                p.strokeColor = new Color(0.88f, 0.86f, 0.82f, fade * fade * 0.58f);
                p.lineWidth = Mathf.Lerp(0.8f, 1.5f, fade);
                p.BeginPath();
                p.MoveTo(new Vector2(lineStart + span * t0, cy));
                p.LineTo(new Vector2(lineStart + span * t1, cy));
                p.Stroke();
            }

            // Crisp 4-point star sparkle
            var starCenter = new Vector2(starX, cy);
            p.fillColor = new Color(0.88f, 0.86f, 0.98f, 0.22f);
            p.BeginPath();
            p.Arc(starCenter, 8f, 0f, 360f);
            p.ClosePath();
            p.Fill();

            p.fillColor = new Color(0.94f, 0.92f, 0.88f, 0.95f);
            FillFourPointStar(p, starCenter, 7.2f, 2.0f);
        }

        public static void PaintBoonCardSurface(MeshGenerationContext context, bool selected, bool hovered)
        {
            var rect = context.visualElement.contentRect;
            var cardW = rect.width - BoonCardPad * 2f;
            var cardH = rect.height - BoonCardPad * 2f;
            if (cardW <= 20f || cardH <= 20f) return;

            var p = context.painter2D;
            var x0 = BoonCardPad;
            var y0 = BoonCardPad;
            var x1 = x0 + cardW;
            var y1 = y0 + cardH;
            var topR = Mathf.Clamp(cardW * 0.056f, 11f, 17f);
            var notchR = Mathf.Clamp(cardW * 0.054f, 10f, 16f);
            var splitY = y0 + cardH * BoonCardSplitRatio;

            // Soft ambient drop shadow behind the card
            p.fillColor = new Color(0.02f, 0.02f, 0.06f, selected ? 0.44f : 0.30f);
            TraceBoonCardContour(p, x0, y0 + 5f, x1, y1 + 5f, topR, notchR);
            p.Fill();

            // 1) Upper dark indigo-slate panel (rounded top, flat bottom at splitY)
            var topLight = selected ? new Color(0.184f, 0.200f, 0.298f, 1f)
                : hovered ? new Color(0.168f, 0.182f, 0.268f, 1f)
                : new Color(0.155f, 0.167f, 0.245f, 1f);
            var topDeep = selected ? new Color(0.106f, 0.118f, 0.192f, 1f)
                : new Color(0.098f, 0.106f, 0.168f, 1f);

            p.fillColor = topLight;
            TraceBoonUpperHalf(p, x0, y0, x1, splitY, topR);
            p.Fill();

            // Smooth vertical darkening bands starting seamlessly from topLight at y0 + topR (zero seam)
            const int gradSteps = 18;
            var gradTop = y0 + topR;
            var gradSpan = Mathf.Max(1f, splitY - gradTop);
            var bandH = gradSpan / gradSteps;
            for (var i = 0; i < gradSteps; i++)
            {
                var t = (float)i / (gradSteps - 1);
                p.fillColor = Color.Lerp(topLight, topDeep, t * t);
                FillRect(p, new Rect(x0 + 0.5f, gradTop + i * bandH, cardW - 1f, bandH + 0.9f));
            }

            // Ultra-smooth radial glow behind emblem (16 low-alpha steps eliminate concentric rings)
            var emblemGlowCenter = new Vector2((x0 + x1) * 0.5f, y0 + (splitY - y0) * 0.36f);
            const int haloSteps = 16;
            for (var i = 0; i < haloSteps; i++)
            {
                var r = Mathf.Lerp(cardW * 0.44f, cardW * 0.08f, (float)i / (haloSteps - 1));
                p.fillColor = selected
                    ? new Color(0.46f, 0.58f, 0.98f, 0.010f)
                    : new Color(0.55f, 0.60f, 0.86f, 0.006f);
                p.BeginPath();
                p.Arc(emblemGlowCenter, r, 0f, 360f);
                p.ClosePath();
                p.Fill();
            }

            // 2) Luminous curved lavender-periwinkle wave right above splitY (signature reference detail!)
            var waveEdgeY = splitY - Mathf.Clamp(cardH * 0.056f, 16f, 26f);
            var waveDipY = splitY - 2.5f;
            var waveStrength = selected ? 1.0f : hovered ? 0.78f : 0.62f;

            // Translucent glowing crescent wedge under the swooping curve down to splitY
            p.fillColor = new Color(0.52f, 0.56f, 0.92f, 0.28f * waveStrength);
            p.BeginPath();
            p.MoveTo(new Vector2(x0 + 0.5f, waveEdgeY));
            p.BezierCurveTo(
                new Vector2(x0 + cardW * 0.28f, waveDipY + 2f),
                new Vector2(x0 + cardW * 0.72f, waveDipY + 2f),
                new Vector2(x1 - 0.5f, waveEdgeY));
            p.LineTo(new Vector2(x1 - 0.5f, splitY));
            p.LineTo(new Vector2(x0 + 0.5f, splitY));
            p.ClosePath();
            p.Fill();

            // Secondary brighter lower crescent band for soft pearlescent buildup
            p.fillColor = new Color(0.76f, 0.80f, 1f, 0.24f * waveStrength);
            p.BeginPath();
            p.MoveTo(new Vector2(x0 + 0.5f, waveEdgeY + 8f));
            p.BezierCurveTo(
                new Vector2(x0 + cardW * 0.30f, splitY + 1f),
                new Vector2(x0 + cardW * 0.70f, splitY + 1f),
                new Vector2(x1 - 0.5f, waveEdgeY + 8f));
            p.LineTo(new Vector2(x1 - 0.5f, splitY));
            p.LineTo(new Vector2(x0 + 0.5f, splitY));
            p.ClosePath();
            p.Fill();

            // Multi-pass luminous arc rim along the crescent wave
            PaintGlowingArc(p,
                new Vector2(x0 + 2f, waveEdgeY + 3f),
                new Vector2(x0 + cardW * 0.28f, waveDipY + 3f),
                new Vector2(x0 + cardW * 0.72f, waveDipY + 3f),
                new Vector2(x1 - 2f, waveEdgeY + 3f),
                selected ? new Color(0.48f, 0.66f, 1f, 1f) : new Color(0.56f, 0.58f, 0.96f, 1f),
                new Color(0.95f, 0.96f, 1f, 1f),
                waveStrength);

            // 3) Lower warm parchment/cream section with concave notched bottom corners
            p.fillColor = selected
                ? new Color(0.902f, 0.878f, 0.843f, 1f)
                : new Color(0.878f, 0.851f, 0.812f, 1f);
            TraceBoonLowerHalf(p, x0, splitY, x1, y1, notchR);
            p.Fill();

            // Subtle warm shadow lip directly below the dark-to-cream seam
            p.fillColor = new Color(0.28f, 0.26f, 0.34f, 0.11f);
            FillRect(p, new Rect(x0 + 0.5f, splitY, cardW - 1f, 3.5f));

            // 4) Crisp dotted perforation line just below splitY inside the cream panel
            var dotY = splitY + 10.5f;
            var dotMargin = 11f;
            var dotSpacing = 10.5f;
            var dotSpan = Mathf.Max(8f, cardW - dotMargin * 2f);
            var dotCount = Mathf.Max(4, Mathf.FloorToInt(dotSpan / dotSpacing));
            var actualStep = dotSpan / dotCount;
            p.fillColor = new Color(0.49f, 0.46f, 0.51f, 0.76f);
            for (var i = 0; i <= dotCount; i++)
            {
                var cx = x0 + dotMargin + i * actualStep;
                p.BeginPath();
                p.Arc(new Vector2(cx, dotY), 1.9f, 0f, 360f);
                p.ClosePath();
                p.Fill();
            }
        }

        public static void PaintBoonCardOutline(MeshGenerationContext context, bool selected, bool hovered)
        {
            var rect = context.visualElement.contentRect;
            var cardW = rect.width - BoonCardPad * 2f;
            var cardH = rect.height - BoonCardPad * 2f;
            if (cardW <= 20f || cardH <= 20f) return;

            var p = context.painter2D;
            var x0 = BoonCardPad;
            var y0 = BoonCardPad;
            var x1 = x0 + cardW;
            var y1 = y0 + cardH;
            var topR = Mathf.Clamp(cardW * 0.056f, 11f, 17f);
            var notchR = Mathf.Clamp(cardW * 0.054f, 10f, 16f);

            p.lineJoin = LineJoin.Round;

            if (selected)
            {
                // Layered outer periwinkle-blue bloom tracing the exact notched card silhouette
                float[] glowWidths = { 13f, 8.5f, 5.2f };
                float[] glowAlphas = { 0.11f, 0.21f, 0.38f };
                for (var i = 0; i < glowWidths.Length; i++)
                {
                    p.strokeColor = new Color(0.38f, 0.58f, 1f, glowAlphas[i]);
                    p.lineWidth = glowWidths[i];
                    TraceBoonCardContour(p, x0, y0, x1, y1, topR, notchR);
                    p.Stroke();
                }

                // Crisp primary cornflower-blue frame outline
                p.strokeColor = new Color(0.46f, 0.63f, 0.99f, 1f);
                p.lineWidth = 3.2f;
                TraceBoonCardContour(p, x0, y0, x1, y1, topR, notchR);
                p.Stroke();

                // Bright ice-blue specular inner hairline
                p.strokeColor = new Color(0.86f, 0.92f, 1f, 0.55f);
                p.lineWidth = 1.0f;
                TraceBoonCardContour(p, x0 + 1.5f, y0 + 1.5f, x1 - 1.5f, y1 - 1.5f, topR - 1.2f, notchR + 1.2f);
                p.Stroke();
            }
            else if (hovered)
            {
                p.strokeColor = new Color(0.48f, 0.64f, 1f, 0.18f);
                p.lineWidth = 6.5f;
                TraceBoonCardContour(p, x0, y0, x1, y1, topR, notchR);
                p.Stroke();

                p.strokeColor = new Color(0.64f, 0.74f, 0.98f, 0.74f);
                p.lineWidth = 2.0f;
                TraceBoonCardContour(p, x0, y0, x1, y1, topR, notchR);
                p.Stroke();
            }
            else
            {
                p.strokeColor = new Color(0.78f, 0.82f, 0.92f, 0.24f);
                p.lineWidth = 1.4f;
                TraceBoonCardContour(p, x0, y0, x1, y1, topR, notchR);
                p.Stroke();
            }
        }

        public static void PaintBoonEmblem(MeshGenerationContext context, SeriesBoonOffer offer, bool selected)
        {
            var rect = context.visualElement.contentRect;
            var s = Mathf.Min(rect.width, rect.height);
            if (s <= 8f) return;

            var ox = (rect.width - s) * 0.5f;
            var oy = (rect.height - s) * 0.5f;
            var c = new Vector2(ox + s * 0.5f, oy + s * 0.5f);
            var p = context.painter2D;
            Vector2 Pt(float u, float v) => new Vector2(ox + u * s, oy + v * s);

            var silverBright = selected ? new Color(0.94f, 0.93f, 0.90f, 1f) : new Color(0.84f, 0.82f, 0.78f, 1f);
            var silverMid = selected ? new Color(0.76f, 0.75f, 0.73f, 1f) : new Color(0.64f, 0.62f, 0.59f, 1f);
            var ringColor = selected ? new Color(0.82f, 0.86f, 0.98f, 0.72f) : new Color(0.76f, 0.75f, 0.74f, 0.46f);
            var darkCut = new Color(0.115f, 0.125f, 0.195f, 1f);

            // Ultra-smooth ambient halo glow behind the emblem (14 subtle steps, zero banding)
            for (var i = 0; i < 14; i++)
            {
                var r = Mathf.Lerp(s * 0.45f, s * 0.12f, i / 13f);
                p.fillColor = selected
                    ? new Color(0.54f, 0.70f, 1f, 0.012f)
                    : new Color(0.82f, 0.82f, 0.90f, 0.007f);
                p.BeginPath();
                p.Arc(c, r, 0f, 360f);
                p.ClosePath();
                p.Fill();
            }

            // Thin circular orbital ring with top/side breaks for the 4-point stars
            var ringR = s * 0.375f;
            p.strokeColor = ringColor;
            p.lineWidth = Mathf.Max(1.3f, s * 0.015f);
            p.lineCap = LineCap.Round;
            // Upper-right arc (-72 deg to -14 deg), lower-right (14 to 166), upper-left (194 to 252)
            StrokeSampledArc(p, c, ringR, -72f, -14f, 14);
            StrokeSampledArc(p, c, ringR, 14f, 166f, 26);
            StrokeSampledArc(p, c, ringR, 194f, 252f, 14);

            // Top 4-point star sparkle + twin side micro-stars
            p.fillColor = silverBright;
            FillFourPointStar(p, new Vector2(c.x, c.y - ringR), s * 0.088f, s * 0.025f);
            FillFourPointStar(p, new Vector2(c.x - ringR, c.y), s * 0.044f, s * 0.014f);
            FillFourPointStar(p, new Vector2(c.x + ringR, c.y), s * 0.044f, s * 0.014f);

            switch (offer)
            {
                case SeriesBoonOffer.EmberSeal:
                    // Sculpted twin-tongue silver-champagne Flame matching reference left card
                    p.fillColor = silverMid;
                    p.BeginPath();
                    p.MoveTo(Pt(0.50f, 0.80f));
                    p.BezierCurveTo(Pt(0.28f, 0.76f), Pt(0.25f, 0.50f), Pt(0.42f, 0.34f));
                    p.BezierCurveTo(Pt(0.47f, 0.28f), Pt(0.49f, 0.22f), Pt(0.47f, 0.18f));
                    p.BezierCurveTo(Pt(0.60f, 0.25f), Pt(0.64f, 0.38f), Pt(0.61f, 0.47f));
                    p.BezierCurveTo(Pt(0.66f, 0.44f), Pt(0.70f, 0.40f), Pt(0.71f, 0.36f));
                    p.BezierCurveTo(Pt(0.76f, 0.50f), Pt(0.73f, 0.76f), Pt(0.50f, 0.80f));
                    p.ClosePath();
                    p.Fill();

                    // Bright sunlit outer flame ridge
                    p.fillColor = silverBright;
                    p.BeginPath();
                    p.MoveTo(Pt(0.48f, 0.77f));
                    p.BezierCurveTo(Pt(0.32f, 0.72f), Pt(0.31f, 0.50f), Pt(0.45f, 0.34f));
                    p.BezierCurveTo(Pt(0.49f, 0.28f), Pt(0.50f, 0.23f), Pt(0.48f, 0.20f));
                    p.BezierCurveTo(Pt(0.58f, 0.28f), Pt(0.60f, 0.40f), Pt(0.56f, 0.50f));
                    p.BezierCurveTo(Pt(0.64f, 0.48f), Pt(0.68f, 0.68f), Pt(0.48f, 0.77f));
                    p.ClosePath();
                    p.Fill();

                    // Dark sculpted inner flame hollow
                    p.fillColor = darkCut;
                    p.BeginPath();
                    p.MoveTo(Pt(0.50f, 0.75f));
                    p.BezierCurveTo(Pt(0.39f, 0.70f), Pt(0.40f, 0.54f), Pt(0.50f, 0.41f));
                    p.BezierCurveTo(Pt(0.60f, 0.54f), Pt(0.61f, 0.70f), Pt(0.50f, 0.75f));
                    p.ClosePath();
                    p.Fill();

                    // Luminous inner core tongue
                    p.fillColor = silverBright;
                    p.BeginPath();
                    p.MoveTo(Pt(0.50f, 0.73f));
                    p.BezierCurveTo(Pt(0.44f, 0.68f), Pt(0.45f, 0.58f), Pt(0.50f, 0.50f));
                    p.BezierCurveTo(Pt(0.55f, 0.58f), Pt(0.56f, 0.68f), Pt(0.50f, 0.73f));
                    p.ClosePath();
                    p.Fill();
                    break;

                case SeriesBoonOffer.IronWard:
                    // Subtle side wing-sparkle flourishes matching reference middle card
                    p.fillColor = silverMid;
                    FillPoly(p, Pt(0.11f, 0.50f), Pt(0.20f, 0.46f), Pt(0.23f, 0.50f), Pt(0.20f, 0.54f));
                    FillPoly(p, Pt(0.89f, 0.50f), Pt(0.80f, 0.46f), Pt(0.77f, 0.50f), Pt(0.80f, 0.54f));

                    // Outer metallic heraldic shield silhouette
                    p.fillColor = silverBright;
                    p.BeginPath();
                    p.MoveTo(Pt(0.50f, 0.20f));
                    p.BezierCurveTo(Pt(0.57f, 0.25f), Pt(0.66f, 0.27f), Pt(0.74f, 0.27f));
                    p.BezierCurveTo(Pt(0.74f, 0.50f), Pt(0.69f, 0.69f), Pt(0.50f, 0.81f));
                    p.BezierCurveTo(Pt(0.31f, 0.69f), Pt(0.26f, 0.50f), Pt(0.26f, 0.27f));
                    p.BezierCurveTo(Pt(0.34f, 0.27f), Pt(0.43f, 0.25f), Pt(0.50f, 0.20f));
                    p.ClosePath();
                    p.Fill();

                    // Inner recessed dark shield face
                    p.fillColor = darkCut;
                    p.BeginPath();
                    p.MoveTo(Pt(0.50f, 0.265f));
                    p.BezierCurveTo(Pt(0.56f, 0.305f), Pt(0.63f, 0.32f), Pt(0.685f, 0.32f));
                    p.BezierCurveTo(Pt(0.685f, 0.495f), Pt(0.64f, 0.64f), Pt(0.50f, 0.745f));
                    p.BezierCurveTo(Pt(0.36f, 0.64f), Pt(0.315f, 0.495f), Pt(0.315f, 0.32f));
                    p.BezierCurveTo(Pt(0.37f, 0.32f), Pt(0.44f, 0.305f), Pt(0.50f, 0.265f));
                    p.ClosePath();
                    p.Fill();

                    // Delicate inner silver border line
                    p.strokeColor = new Color(silverMid.r, silverMid.g, silverMid.b, 0.70f);
                    p.lineWidth = Mathf.Max(1.1f, s * 0.014f);
                    p.BeginPath();
                    p.MoveTo(Pt(0.50f, 0.295f));
                    p.BezierCurveTo(Pt(0.55f, 0.33f), Pt(0.61f, 0.345f), Pt(0.655f, 0.345f));
                    p.BezierCurveTo(Pt(0.655f, 0.49f), Pt(0.615f, 0.615f), Pt(0.50f, 0.71f));
                    p.BezierCurveTo(Pt(0.385f, 0.615f), Pt(0.345f, 0.49f), Pt(0.345f, 0.345f));
                    p.BezierCurveTo(Pt(0.39f, 0.345f), Pt(0.45f, 0.33f), Pt(0.50f, 0.295f));
                    p.ClosePath();
                    p.Stroke();

                    // Bold centered 4-point star emblem inside shield
                    p.fillColor = silverBright;
                    FillFourPointStar(p, Pt(0.50f, 0.50f), s * 0.145f, s * 0.036f);
                    break;

                case SeriesBoonOffer.Lifebloom:
                    // Curved central stem
                    p.strokeColor = silverMid;
                    p.lineWidth = Mathf.Max(2.2f, s * 0.028f);
                    p.lineCap = LineCap.Round;
                    p.BeginPath();
                    p.MoveTo(Pt(0.49f, 0.80f));
                    p.BezierCurveTo(Pt(0.49f, 0.66f), Pt(0.50f, 0.54f), Pt(0.53f, 0.44f));
                    p.Stroke();

                    // Left sweeping leaf
                    p.fillColor = silverBright;
                    p.BeginPath();
                    p.MoveTo(Pt(0.49f, 0.62f));
                    p.BezierCurveTo(Pt(0.36f, 0.59f), Pt(0.26f, 0.47f), Pt(0.24f, 0.34f));
                    p.BezierCurveTo(Pt(0.37f, 0.35f), Pt(0.49f, 0.46f), Pt(0.49f, 0.62f));
                    p.ClosePath();
                    p.Fill();
                    p.strokeColor = darkCut;
                    p.lineWidth = Mathf.Max(1.3f, s * 0.015f);
                    p.BeginPath();
                    p.MoveTo(Pt(0.48f, 0.60f));
                    p.BezierCurveTo(Pt(0.40f, 0.51f), Pt(0.34f, 0.44f), Pt(0.28f, 0.38f));
                    p.Stroke();

                    // Tall upper-right leaf
                    p.fillColor = silverBright;
                    p.BeginPath();
                    p.MoveTo(Pt(0.50f, 0.54f));
                    p.BezierCurveTo(Pt(0.52f, 0.38f), Pt(0.62f, 0.27f), Pt(0.77f, 0.25f));
                    p.BezierCurveTo(Pt(0.75f, 0.40f), Pt(0.65f, 0.52f), Pt(0.50f, 0.54f));
                    p.ClosePath();
                    p.Fill();
                    p.strokeColor = darkCut;
                    p.lineWidth = Mathf.Max(1.3f, s * 0.015f);
                    p.BeginPath();
                    p.MoveTo(Pt(0.51f, 0.52f));
                    p.BezierCurveTo(Pt(0.59f, 0.43f), Pt(0.66f, 0.36f), Pt(0.73f, 0.30f));
                    p.Stroke();

                    // Small lower-right secondary leaf
                    p.fillColor = silverMid;
                    p.BeginPath();
                    p.MoveTo(Pt(0.50f, 0.67f));
                    p.BezierCurveTo(Pt(0.56f, 0.58f), Pt(0.66f, 0.55f), Pt(0.75f, 0.57f));
                    p.BezierCurveTo(Pt(0.70f, 0.66f), Pt(0.60f, 0.70f), Pt(0.50f, 0.67f));
                    p.ClosePath();
                    p.Fill();
                    break;

                default: // StarEcho
                    // Twin orbital crescent echo arcs + radiant 4-point celestial star
                    p.strokeColor = silverMid;
                    p.lineWidth = Mathf.Max(1.8f, s * 0.022f);
                    StrokeSampledArc(p, c, s * 0.24f, -40f, 115f, 16);
                    StrokeSampledArc(p, c, s * 0.24f, 140f, 295f, 16);

                    p.fillColor = silverMid;
                    FillFourPointStar(p, c, s * 0.27f, s * 0.082f);
                    p.fillColor = darkCut;
                    FillFourPointStar(p, c, s * 0.16f, s * 0.048f);
                    p.fillColor = silverBright;
                    FillFourPointStar(p, c, s * 0.105f, s * 0.032f);
                    break;
            }
        }

        /// <summary>
        /// Plays a crisp silver-periwinkle sparkle glint burst across a newly selected Boon card.
        /// </summary>
        public static void PlayBoonSelectionSparkle(VisualElement card)
        {
            if (card == null || !Application.isPlaying || card.panel == null) return;
            for (var i = card.hierarchy.childCount - 1; i >= 0; i--)
                if (card.hierarchy[i].name == "boon-select-sparkle") card.hierarchy[i].RemoveFromHierarchy();

            var fx = new VisualElement { name = "boon-select-sparkle", pickingMode = PickingMode.Ignore };
            fx.style.position = Position.Absolute;
            fx.style.left = fx.style.right = fx.style.top = fx.style.bottom = 0;
            fx.style.overflow = Overflow.Visible;
            card.hierarchy.Add(fx);

            var phase = 0f;
            Vector2[] anchors =
            {
                new Vector2(0.14f, 0.12f),
                new Vector2(0.86f, 0.16f),
                new Vector2(0.08f, 0.56f),
                new Vector2(0.92f, 0.56f),
                new Vector2(0.24f, 0.88f),
                new Vector2(0.78f, 0.86f)
            };

            fx.generateVisualContent += ctx =>
            {
                var rect = fx.contentRect;
                if (rect.width <= 4f || rect.height <= 4f) return;
                var p = ctx.painter2D;
                for (var i = 0; i < anchors.Length; i++)
                {
                    var t = Mathf.Clamp01(phase * 1.35f - i * 0.045f);
                    if (t <= 0f || t >= 1f) continue;
                    var pulse = Mathf.Sin(t * Mathf.PI);
                    var cx = rect.width * anchors[i].x;
                    var cy = rect.height * anchors[i].y - 12f * ScreenMotion.EaseOut(t);
                    var outerR = pulse * (i % 2 == 0 ? 10f : 7.5f);
                    p.fillColor = new Color(0.78f, 0.88f, 1f, pulse * 0.92f);
                    FillFourPointStar(p, new Vector2(cx, cy), outerR, outerR * 0.28f);
                }
            };

            ScreenMotion.Animate(fx, 440, progress =>
            {
                phase = progress;
                fx.MarkDirtyRepaint();
            }, fx.RemoveFromHierarchy);
        }

        private static void TraceBoonCardContour(Painter2D p, float x0, float y0, float x1, float y1, float topR, float notchR)
        {
            p.BeginPath();
            // Top-left convex rounded corner (180 -> 270 deg)
            AppendArcPoints(p, new Vector2(x0 + topR, y0 + topR), topR, 180f, 270f, 12, moveFirst: true);
            // Top-right convex rounded corner (270 -> 360 deg)
            AppendArcPoints(p, new Vector2(x1 - topR, y0 + topR), topR, 270f, 360f, 12, moveFirst: false);
            // Bottom-right concave notched corner centered at (x1, y1): 270 -> 180 deg (inward scoop)
            AppendArcPoints(p, new Vector2(x1, y1), notchR, 270f, 180f, 12, moveFirst: false);
            // Bottom-left concave notched corner centered at (x0, y1): 360 -> 270 deg (inward scoop)
            AppendArcPoints(p, new Vector2(x0, y1), notchR, 360f, 270f, 12, moveFirst: false);
            p.ClosePath();
        }

        private static void TraceBoonUpperHalf(Painter2D p, float x0, float y0, float x1, float splitY, float topR)
        {
            p.BeginPath();
            AppendArcPoints(p, new Vector2(x0 + topR, y0 + topR), topR, 180f, 270f, 12, moveFirst: true);
            AppendArcPoints(p, new Vector2(x1 - topR, y0 + topR), topR, 270f, 360f, 12, moveFirst: false);
            p.LineTo(new Vector2(x1, splitY));
            p.LineTo(new Vector2(x0, splitY));
            p.ClosePath();
        }

        private static void TraceBoonLowerHalf(Painter2D p, float x0, float splitY, float x1, float y1, float notchR)
        {
            p.BeginPath();
            p.MoveTo(new Vector2(x0, splitY));
            p.LineTo(new Vector2(x1, splitY));
            AppendArcPoints(p, new Vector2(x1, y1), notchR, 270f, 180f, 12, moveFirst: false);
            AppendArcPoints(p, new Vector2(x0, y1), notchR, 360f, 270f, 12, moveFirst: false);
            p.ClosePath();
        }

        private static void AppendArcPoints(Painter2D p, Vector2 center, float radius, float startDeg, float endDeg, int steps, bool moveFirst)
        {
            for (var i = 0; i <= steps; i++)
            {
                var ang = Mathf.Lerp(startDeg, endDeg, (float)i / steps) * Mathf.Deg2Rad;
                var pt = new Vector2(center.x + Mathf.Cos(ang) * radius, center.y + Mathf.Sin(ang) * radius);
                if (i == 0 && moveFirst) p.MoveTo(pt);
                else p.LineTo(pt);
            }
        }

        private static void StrokeSampledArc(Painter2D p, Vector2 center, float radius, float startDeg, float endDeg, int steps)
        {
            p.BeginPath();
            AppendArcPoints(p, center, radius, startDeg, endDeg, steps, moveFirst: true);
            p.Stroke();
        }

        private static void FillFourPointStar(Painter2D p, Vector2 center, float outerR, float innerR)
        {
            p.BeginPath();
            for (var i = 0; i < 8; i++)
            {
                var r = i % 2 == 0 ? outerR : innerR;
                var ang = (-90f + i * 45f) * Mathf.Deg2Rad;
                var pt = new Vector2(center.x + Mathf.Cos(ang) * r, center.y + Mathf.Sin(ang) * r);
                if (i == 0) p.MoveTo(pt);
                else p.LineTo(pt);
            }
            p.ClosePath();
            p.Fill();
        }
    }
}
