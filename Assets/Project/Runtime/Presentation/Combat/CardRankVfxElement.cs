using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Combat
{
    /// <summary>
    /// Procedural UI Toolkit VFX for card Rank Up (flash + rising blue lines)
    /// and Rank Down (flash + falling red lines). Zero textures, no pointer interception.
    /// </summary>
    public sealed class CardRankVfxElement : VisualElement
    {
        public const float Duration = 0.56f;

        private const int StreakCount = 12;

        // Deterministic normalized horizontal offsets across the card width (with slight edge overhang).
        private static readonly float[] StreakX =
        {
            -0.06f, 0.04f, 0.14f, 0.24f, 0.34f, 0.45f,
             0.55f, 0.66f, 0.76f, 0.86f, 0.96f, 1.06f
        };

        // Staggered launch delays and relative speed/length seeds for organic anime speed-line cadence.
        private static readonly float[] StreakDelay =
        {
            0.03f, 0.14f, 0.06f, 0.19f, 0.02f, 0.11f,
            0.05f, 0.17f, 0.08f, 0.22f, 0.04f, 0.15f
        };

        private static readonly float[] StreakLengthFactor =
        {
            0.34f, 0.26f, 0.46f, 0.30f, 0.52f, 0.38f,
            0.48f, 0.28f, 0.42f, 0.32f, 0.44f, 0.27f
        };

        private static readonly float[] StreakTravelFactor =
        {
            0.95f, 0.82f, 1.12f, 0.88f, 1.18f, 1.00f,
            1.14f, 0.85f, 1.06f, 0.90f, 1.08f, 0.80f
        };

        private float _cardWidth;
        private float _cardHeight;
        private float _padX;
        private float _padY;
        private float _progress;

        public bool Upward { get; set; }

        public float Progress
        {
            get => _progress;
            set
            {
                _progress = Mathf.Clamp01(value);
                MarkDirtyRepaint();
            }
        }

        public float PadX => _padX;
        public float PadY => _padY;

        public CardRankVfxElement(float cardWidth, float cardHeight, bool upward)
        {
            name = upward ? "card-rank-up-vfx" : "card-rank-down-vfx";
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            Upward = upward;
            ConfigureSize(cardWidth, cardHeight);
            generateVisualContent += DrawVfx;
        }

        public void ConfigureSize(float cardWidth, float cardHeight)
        {
            _cardWidth = Mathf.Max(24f, cardWidth);
            _cardHeight = Mathf.Max(36f, cardHeight);
            _padX = Mathf.Max(14f, _cardWidth * 0.28f);
            _padY = Mathf.Max(28f, _cardHeight * 0.46f);
            style.width = _cardWidth + _padX * 2f;
            style.height = _cardHeight + _padY * 2f;
        }

        private void DrawVfx(MeshGenerationContext context)
        {
            var rect = contentRect;
            if (rect.width <= 0f || rect.height <= 0f) return;

            var painter = context.painter2D;
            var t = _progress;
            var card = new Rect(_padX, _padY, _cardWidth, _cardHeight);

            var glowColor = Upward ? new Color(0.14f, 0.56f, 1.00f) : new Color(0.96f, 0.14f, 0.18f);
            var coreColor = Upward ? new Color(0.50f, 0.89f, 1.00f) : new Color(1.00f, 0.44f, 0.36f);
            var hotColor = Upward ? new Color(0.92f, 0.98f, 1.00f) : new Color(1.00f, 0.90f, 0.88f);

            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;

            DrawCardFlash(painter, card, t, glowColor, coreColor, hotColor);
            DrawDirectionalSweep(painter, card, t, glowColor, coreColor, hotColor);
            DrawDirectionalLines(painter, card, t, glowColor, coreColor, hotColor);
            DrawDirectionalChevrons(painter, card, t, glowColor, coreColor, hotColor);
        }

        private void DrawCardFlash(Painter2D painter, Rect card, float t,
            Color glowColor, Color coreColor, Color hotColor)
        {
            // 1. Bright face flash that peaks rapidly and dissolves into the rank hue.
            const float flashDuration = 0.36f;
            if (t < flashDuration)
            {
                var u = t / flashDuration;
                var alpha = u < 0.18f
                    ? Mathf.Lerp(0.45f, 1f, u / 0.18f)
                    : Mathf.Pow(1f - (u - 0.18f) / 0.82f, 1.75f);
                var tint = Color.Lerp(hotColor, coreColor, Mathf.Clamp01(u * 1.4f));
                painter.fillColor = new Color(tint.r, tint.g, tint.b, alpha * 0.68f);
                painter.BeginPath();
                painter.MoveTo(new Vector2(card.xMin, card.yMin));
                painter.LineTo(new Vector2(card.xMax, card.yMin));
                painter.LineTo(new Vector2(card.xMax, card.yMax));
                painter.LineTo(new Vector2(card.xMin, card.yMax));
                painter.ClosePath();
                painter.Fill();
            }

            // 2. Expanding shock-frame outline around the card face.
            const float frameDuration = 0.44f;
            if (t < frameDuration)
            {
                var u = t / frameDuration;
                var ease = 1f - Mathf.Pow(1f - u, 3f);
                var fade = Mathf.Pow(1f - u, 1.5f);
                var expand = ease * Mathf.Max(8f, card.width * 0.16f);

                for (var pass = 1; pass >= 0; pass--)
                {
                    var pad = expand + pass * 2.5f;
                    painter.lineWidth = pass == 1 ? 6.5f : 2.2f;
                    var col = pass == 1 ? glowColor : hotColor;
                    painter.strokeColor = new Color(col.r, col.g, col.b, (pass == 1 ? 0.32f : 0.92f) * fade);
                    painter.BeginPath();
                    painter.MoveTo(new Vector2(card.xMin - pad, card.yMin - pad));
                    painter.LineTo(new Vector2(card.xMax + pad, card.yMin - pad));
                    painter.LineTo(new Vector2(card.xMax + pad, card.yMax + pad));
                    painter.LineTo(new Vector2(card.xMin - pad, card.yMax + pad));
                    painter.ClosePath();
                    painter.Stroke();
                }
            }
        }

        private void DrawDirectionalSweep(Painter2D painter, Rect card, float t,
            Color glowColor, Color coreColor, Color hotColor)
        {
            const float start = 0.02f;
            const float length = 0.46f;
            var u = (t - start) / length;
            if (u <= 0f || u >= 1f) return;

            var ease = 1f - (1f - u) * (1f - u);
            var fade = Mathf.Sin(u * Mathf.PI);
            var bandHeight = card.height * 0.24f;
            var leadY = Upward
                ? Mathf.Lerp(card.yMax, card.yMin - bandHeight * 0.15f, ease)
                : Mathf.Lerp(card.yMin, card.yMax + bandHeight * 0.15f, ease);
            var trailY = Upward ? leadY + bandHeight : leadY - bandHeight;
            var yTop = Mathf.Clamp(Mathf.Min(leadY, trailY), card.yMin, card.yMax);
            var yBottom = Mathf.Clamp(Mathf.Max(leadY, trailY), card.yMin, card.yMax);

            if (yBottom > yTop + 0.5f)
            {
                painter.fillColor = new Color(glowColor.r, glowColor.g, glowColor.b, 0.34f * fade);
                painter.BeginPath();
                painter.MoveTo(new Vector2(card.xMin, yTop));
                painter.LineTo(new Vector2(card.xMax, yTop));
                painter.LineTo(new Vector2(card.xMax, yBottom));
                painter.LineTo(new Vector2(card.xMin, yBottom));
                painter.ClosePath();
                painter.Fill();
            }

            if (leadY >= card.yMin - 2f && leadY <= card.yMax + 2f)
            {
                for (var pass = 1; pass >= 0; pass--)
                {
                    painter.lineWidth = pass == 1 ? 6f : 2f;
                    var col = pass == 1 ? coreColor : hotColor;
                    painter.strokeColor = new Color(col.r, col.g, col.b, (pass == 1 ? 0.42f : 0.95f) * fade);
                    painter.BeginPath();
                    painter.MoveTo(new Vector2(card.xMin - 3f, leadY));
                    painter.LineTo(new Vector2(card.xMax + 3f, leadY));
                    painter.Stroke();
                }
            }
        }

        private void DrawDirectionalLines(Painter2D painter, Rect card, float t,
            Color glowColor, Color coreColor, Color hotColor)
        {
            const float life = 0.62f;
            var baseWidth = Mathf.Clamp(card.width * 0.026f, 1.5f, 2.5f);

            for (var i = 0; i < StreakCount; i++)
            {
                var u = (t - StreakDelay[i]) / life;
                if (u <= 0f || u >= 1f) continue;

                var ease = 1f - Mathf.Pow(1f - u, 2.25f);
                var fade = u < 0.16f
                    ? u / 0.16f
                    : Mathf.Pow(1f - (u - 0.16f) / 0.84f, 1.35f);

                var x = card.xMin + card.width * StreakX[i];
                var lineLen = card.height * StreakLengthFactor[i] * (0.65f + 0.45f * Mathf.Sin(u * Mathf.PI));
                var travel = card.height * 1.18f * StreakTravelFactor[i];
                var staggerY = ((i % 3) - 1) * card.height * 0.09f;

                float headY;
                float tailY;
                if (Upward)
                {
                    var startY = card.yMax + card.height * 0.04f + staggerY;
                    headY = startY - travel * ease;
                    tailY = headY + lineLen;
                }
                else
                {
                    var startY = card.yMin - card.height * 0.04f - staggerY;
                    headY = startY + travel * ease;
                    tailY = headY - lineLen;
                }

                // Soft wide blue/red glow pass.
                painter.lineWidth = baseWidth * 3.3f;
                painter.strokeColor = new Color(glowColor.r, glowColor.g, glowColor.b, 0.28f * fade);
                painter.BeginPath();
                painter.MoveTo(new Vector2(x, tailY));
                painter.LineTo(new Vector2(x, headY));
                painter.Stroke();

                // Crisp main line pass.
                painter.lineWidth = baseWidth * 1.45f;
                painter.strokeColor = new Color(coreColor.r, coreColor.g, coreColor.b, 0.84f * fade);
                painter.BeginPath();
                painter.MoveTo(new Vector2(x, tailY));
                painter.LineTo(new Vector2(x, headY));
                painter.Stroke();

                // Bright hot leading tip to emphasize upward/downward motion.
                var midY = Mathf.Lerp(headY, tailY, 0.45f);
                painter.lineWidth = baseWidth * 0.85f;
                painter.strokeColor = new Color(hotColor.r, hotColor.g, hotColor.b, 0.96f * fade);
                painter.BeginPath();
                painter.MoveTo(new Vector2(x, midY));
                painter.LineTo(new Vector2(x, headY));
                painter.Stroke();
            }
        }

        private void DrawDirectionalChevrons(Painter2D painter, Rect card, float t,
            Color glowColor, Color coreColor, Color hotColor)
        {
            var cx = card.center.x;
            var halfW = card.width * 0.24f;
            var tipOffset = card.width * 0.14f;
            var baseWidth = Mathf.Clamp(card.width * 0.032f, 1.8f, 3.0f);

            for (var c = 0; c < 2; c++)
            {
                var start = 0.08f + c * 0.13f;
                const float life = 0.56f;
                var u = (t - start) / life;
                if (u <= 0f || u >= 1f) continue;

                var ease = 1f - Mathf.Pow(1f - u, 2.1f);
                var fade = Mathf.Sin(u * Mathf.PI);
                var y = Upward
                    ? Mathf.Lerp(card.yMax - card.height * 0.16f, card.yMin - card.height * 0.12f, ease)
                    : Mathf.Lerp(card.yMin + card.height * 0.16f, card.yMax + card.height * 0.12f, ease);
                var dir = Upward ? -1f : 1f;
                var left = new Vector2(cx - halfW, y - dir * tipOffset);
                var apex = new Vector2(cx, y + dir * tipOffset * 0.35f);
                var right = new Vector2(cx + halfW, y - dir * tipOffset);

                for (var pass = 1; pass >= 0; pass--)
                {
                    painter.lineWidth = pass == 1 ? baseWidth * 2.8f : baseWidth;
                    var col = pass == 1 ? glowColor : Color.Lerp(coreColor, hotColor, 0.55f);
                    painter.strokeColor = new Color(col.r, col.g, col.b, (pass == 1 ? 0.32f : 0.92f) * fade);
                    painter.BeginPath();
                    painter.MoveTo(left);
                    painter.LineTo(apex);
                    painter.LineTo(right);
                    painter.Stroke();
                }
            }
        }
    }
}
