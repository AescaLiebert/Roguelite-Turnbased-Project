using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Combat
{
    /// <summary>Animated vector energy behind card artwork. No textures or pointer interception.</summary>
    public sealed class CardEnergyElement : VisualElement
    {
        public bool Ultimate { get; set; }
        public bool Merge { get; set; }
        public bool Landing { get; set; }
        public bool Foreground { get; set; }
        public bool MergeReady { get; set; }
        public bool DisableBypass { get; set; }
        public float Burst { get; set; }
        private readonly IVisualElementScheduledItem _animation;

        public CardEnergyElement()
        {
            name = "card-energy";
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = style.right = -14;
            style.top = style.bottom = -16;
            _animation = schedule.Execute(() => { if (Ultimate || Merge || Landing || DisableBypass) MarkDirtyRepaint(); }).Every(33);
            RegisterCallback<DetachFromPanelEvent>(_ => _animation.Pause());
            RegisterCallback<AttachToPanelEvent>(_ => _animation.Resume());
            generateVisualContent += DrawEnergy;
        }

        private void DrawEnergy(MeshGenerationContext context)
        {
            if (!Ultimate && !Merge && !Landing && !DisableBypass) return;
            var painter = context.painter2D;
            var time = Time.unscaledTime;
            var rect = contentRect;
            if (rect.width <= 0 || rect.height <= 0) return;
            if (DisableBypass)
            {
                DrawDisableBypass(painter, rect, time);
                return;
            }
            if (Foreground)
            {
                DrawMergeHint(painter, rect, time);
                return;
            }
            var color = Merge || Landing ? new Color(.35f, 1f, .86f) : new Color(1f, .58f, .1f);
            var pulse = .65f + .18f * Mathf.Sin(time * 4f);
            var x = 12f; var y = 14f; var w = rect.width - 24f; var h = rect.height - 28f;
            for (var layer = 3; layer >= 0; layer--)
            {
                var pad = layer * 3f + Burst * 5f;
                painter.lineWidth = layer == 0 ? 2.5f : 5f;
                painter.strokeColor = new Color(color.r, color.g, color.b, (layer == 0 ? .8f : .09f) * pulse);
                painter.BeginPath();
                painter.MoveTo(new Vector2(x - pad, y - pad));
                painter.LineTo(new Vector2(x + w + pad, y - pad));
                painter.LineTo(new Vector2(x + w + pad, y + h + pad));
                painter.LineTo(new Vector2(x - pad, y + h + pad));
                painter.ClosePath(); painter.Stroke();
            }
            if (!Ultimate) return;
            // Flames rise outside the face; thin arcs keep titles and ranks readable.
            for (var i = 0; i < 10; i++)
            {
                var phase = Mathf.Repeat(time * .6f + i * .137f, 1f);
                var side = i % 2 == 0 ? -1f : 1f;
                var edge = side < 0 ? x : x + w;
                var baseY = y + h * (1 - phase);
                var length = 16f + 12f * Mathf.Sin(time * 3f + i);
                painter.fillColor = new Color(1f, .32f + phase * .4f, .05f, (1 - phase) * .55f);
                painter.BeginPath(); painter.MoveTo(new Vector2(edge, baseY));
                painter.BezierCurveTo(new Vector2(edge + side * 16f, baseY - 6f),
                    new Vector2(edge + side * 4f, baseY - length), new Vector2(edge + side * 9f, baseY - length - 7f));
                painter.LineTo(new Vector2(edge, baseY - 6)); painter.ClosePath(); painter.Fill();
            }
            painter.lineWidth = 1.5f;
            painter.strokeColor = new Color(1f, .95f, .7f, .7f * pulse);
            painter.BeginPath();
            for (var i = 0; i < 13; i++)
            {
                var point = new Vector2(x + w + Mathf.Sin(time * 8f + i * 2.3f) * 5f, y + h * i / 12f);
                if (i == 0) painter.MoveTo(point); else painter.LineTo(point);
            }
            painter.Stroke();
        }

        private void DrawMergeHint(Painter2D painter, Rect rect, float time)
        {
            if (!Merge) return;
            var pulse = .75f + .25f * Mathf.Sin(time * 5f);
            var color = MergeReady ? new Color(.75f, 1f, .92f) : new Color(1f, .79f, .28f);
            var bounds = new Rect(11, 13, rect.width - 22, rect.height - 26);
            // Draw above the frame, leaving the art, rank stars, and skill icon unobscured.
            for (var corner = 0; corner < 4; corner++)
            {
                var right = corner % 2 != 0;
                var bottom = corner >= 2;
                var point = new Vector2(right ? bounds.xMax : bounds.xMin, bottom ? bounds.yMax : bounds.yMin);
                for (var glow = 1; glow >= 0; glow--)
                {
                    painter.lineWidth = glow == 0 ? (MergeReady ? 3f : 2f) : 8f;
                    painter.strokeColor = new Color(color.r, color.g, color.b, (glow == 0 ? .95f : .18f) * pulse);
                    painter.BeginPath();
                    painter.MoveTo(point + new Vector2(right ? -13 : 13, 0));
                    painter.LineTo(point);
                    painter.LineTo(point + new Vector2(0, bottom ? -14 : 14));
                    painter.Stroke();
                }
            }
            if (!MergeReady) return;
            painter.lineWidth = 2;
            painter.strokeColor = new Color(.9f, 1f, .97f, pulse);
            painter.BeginPath();
            painter.MoveTo(new Vector2(bounds.xMin, bounds.yMin));
            painter.LineTo(new Vector2(bounds.xMax, bounds.yMin));
            painter.LineTo(new Vector2(bounds.xMax, bounds.yMax));
            painter.LineTo(new Vector2(bounds.xMin, bounds.yMax));
            painter.ClosePath(); painter.Stroke();
        }

        private void DrawDisableBypass(Painter2D painter, Rect rect, float time)
        {
            var x = 12f;
            var y = 14f;
            var w = rect.width - 24f;
            var h = rect.height - 28f;
            if (w <= 4f || h <= 4f) return;

            var pulse = .72f + .28f * Mathf.Sin(time * 4.2f);
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;

            // 1. Soft radiant halo leaking around the darkened frame edges.
            for (var layer = 2; layer >= 0; layer--)
            {
                var pad = layer == 2 ? 4f : layer == 1 ? 1.5f : 0f;
                painter.lineWidth = layer == 2 ? 7f : layer == 1 ? 3.5f : 1.5f;
                painter.strokeColor = layer == 2
                    ? new Color(1f, .90f, .56f, .14f * pulse)
                    : layer == 1
                        ? new Color(1f, .97f, .82f, .34f * pulse)
                        : new Color(1f, 1f, .95f, .82f * pulse);
                painter.BeginPath();
                painter.MoveTo(new Vector2(x - pad, y - pad));
                painter.LineTo(new Vector2(x + w + pad, y - pad));
                painter.LineTo(new Vector2(x + w + pad, y + h + pad));
                painter.LineTo(new Vector2(x - pad, y + h + pad));
                painter.ClosePath();
                painter.Stroke();
            }

            // 2. Ethereal white-gold mist wisps rising past the dark overlay along both edges.
            for (var i = 0; i < 8; i++)
            {
                var phase = Mathf.Repeat(time * .42f + i * .173f, 1f);
                var fade = Mathf.Sin(phase * Mathf.PI);
                var side = i % 2 == 0 ? -1f : 1f;
                var edge = side < 0 ? x + 1f : x + w - 1f;
                var baseY = y + h * (1f - phase * .88f);
                var sway = Mathf.Sin(time * 3.1f + i * 1.9f) * 4.5f;
                var height = 18f + 10f * Mathf.Sin(time * 2.4f + i);

                painter.fillColor = new Color(1f, .96f, .84f, fade * .34f);
                painter.BeginPath();
                painter.MoveTo(new Vector2(edge - side * 2f, baseY));
                painter.BezierCurveTo(
                    new Vector2(edge + side * (11f + sway * .35f), baseY - height * .32f),
                    new Vector2(edge + side * (3f - sway * .45f), baseY - height * .72f),
                    new Vector2(edge + side * (7f + sway * .5f), baseY - height));
                painter.BezierCurveTo(
                    new Vector2(edge - side * 4f, baseY - height * .62f),
                    new Vector2(edge - side * 5f, baseY - height * .25f),
                    new Vector2(edge - side * 2f, baseY));
                painter.ClosePath();
                painter.Fill();
            }

            // Soft bottom-edge radiant bleed breaking upward into the dark veil.
            for (var corner = 0; corner < 2; corner++)
            {
                var side = corner == 0 ? -1f : 1f;
                var originX = corner == 0 ? x + 4f : x + w - 4f;
                var bloomH = h * (.24f + .05f * Mathf.Sin(time * 3.5f + corner * 2.1f));
                painter.fillColor = new Color(1f, .94f, .76f, .16f * pulse);
                painter.BeginPath();
                painter.MoveTo(new Vector2(originX, y + h + 2f));
                painter.BezierCurveTo(
                    new Vector2(originX - side * 14f, y + h - bloomH * .45f),
                    new Vector2(originX - side * 18f, y + h - bloomH),
                    new Vector2(originX - side * 4f, y + h - bloomH * .88f));
                painter.BezierCurveTo(
                    new Vector2(originX + side * 6f, y + h - bloomH * .35f),
                    new Vector2(originX + side * 6f, y + h + 1f),
                    new Vector2(originX, y + h + 2f));
                painter.ClosePath();
                painter.Fill();
            }

            // 3. Animated radiant light cracks fracturing across the black overlay.
            DrawLightCrack(painter, time, 0,
                new Vector2(x + 1f, y + h * .24f),
                new Vector2(x + w * .26f, y + h * .19f),
                new Vector2(x + w * .42f, y + h * .30f),
                new Vector2(x + w * .56f, y + h * .24f));
            DrawLightCrack(painter, time, 1,
                new Vector2(x + w - 1f, y + h * .46f),
                new Vector2(x + w * .72f, y + h * .42f),
                new Vector2(x + w * .54f, y + h * .53f),
                new Vector2(x + w * .38f, y + h * .48f));
            DrawLightCrack(painter, time, 2,
                new Vector2(x + 2f, y + h * .78f),
                new Vector2(x + w * .28f, y + h * .70f),
                new Vector2(x + w * .48f, y + h * .76f),
                new Vector2(x + w * .68f, y + h * .64f));
            DrawLightCrack(painter, time, 3,
                new Vector2(x + w - 2f, y + h * .84f),
                new Vector2(x + w * .76f, y + h * .77f),
                new Vector2(x + w * .66f, y + h * .86f),
                new Vector2(x + w * .52f, y + h * .92f));

            // 4. Escaping starlight glints drifting upward from the cracks and frame.
            for (var s = 0; s < 6; s++)
            {
                var phase = Mathf.Repeat(time * .55f + s * .211f, 1f);
                var twinkle = Mathf.Sin(phase * Mathf.PI);
                var sx = x + w * (.14f + .72f * Mathf.Repeat(s * .37f + .11f, 1f)) + Mathf.Sin(time * 2.7f + s * 2.1f) * 3f;
                var sy = y + h * (.88f - phase * .76f);
                var r = (2.2f + (s % 2) * 1.1f) * (.55f + .45f * twinkle);
                painter.fillColor = new Color(1f, .98f, .90f, twinkle * .85f);
                painter.BeginPath();
                painter.MoveTo(new Vector2(sx, sy - r));
                painter.LineTo(new Vector2(sx + r * .32f, sy - r * .32f));
                painter.LineTo(new Vector2(sx + r, sy));
                painter.LineTo(new Vector2(sx + r * .32f, sy + r * .32f));
                painter.LineTo(new Vector2(sx, sy + r));
                painter.LineTo(new Vector2(sx - r * .32f, sy + r * .32f));
                painter.LineTo(new Vector2(sx - r, sy));
                painter.LineTo(new Vector2(sx - r * .32f, sy - r * .32f));
                painter.ClosePath();
                painter.Fill();
            }
        }

        private static void DrawLightCrack(Painter2D painter, float time, int index,
            Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
        {
            var breath = .48f + .52f * (.5f + .5f * Mathf.Sin(time * 3.4f + index * 1.7f));
            var jitter1 = new Vector2(Mathf.Sin(time * 7.5f + index * 2.3f) * 1.2f, Mathf.Cos(time * 6.8f + index) * 1.2f);
            var jitter2 = new Vector2(Mathf.Cos(time * 8.1f + index * 1.4f) * 1.4f, Mathf.Sin(time * 7.2f + index * 2.1f) * 1.1f);
            var q1 = p1 + jitter1;
            var q2 = p2 + jitter2;
            var q3 = p3 + jitter1 * .7f;

            for (var pass = 2; pass >= 0; pass--)
            {
                painter.lineWidth = pass == 2 ? 6.2f : pass == 1 ? 2.4f : 1.05f;
                painter.strokeColor = pass == 2
                    ? new Color(1f, .88f, .52f, .22f * breath)
                    : pass == 1
                        ? new Color(1f, .96f, .80f, .58f * breath)
                        : new Color(1f, 1f, 1f, .92f * breath);
                painter.BeginPath();
                painter.MoveTo(p0);
                painter.LineTo(q1);
                painter.LineTo(q2);
                painter.LineTo(q3);
                painter.Stroke();
            }
        }
    }
}
