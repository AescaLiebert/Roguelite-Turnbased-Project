using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Navigation
{
    /// <summary>
    /// Shared arcade hardware visual language (moving tiled pattern, beveled chassis rim,
    /// and perforated speaker grille) used across Friendly Match, Choose a Game Mode, and Series Dungeon.
    /// </summary>
    public static class ArcadeUiChrome
    {
        public const float DefaultTileSize = 384f;
        public const float DefaultSpeedX = 10f;
        public const float DefaultSpeedY = 5f;
        private const string PatternElementName = "arcade-moving-pattern";

        /// <summary>
        /// Inserts a seamlessly scrolling tiled pattern layer at index 0 of <paramref name="screen"/>.
        /// Idempotent: calling twice on the same screen reuses the existing pattern layer.
        /// </summary>
        public static VisualElement AttachMovingPattern(
            VisualElement screen,
            string patternClassName,
            float tileSize = DefaultTileSize,
            float speedX = DefaultSpeedX,
            float speedY = DefaultSpeedY)
        {
            if (screen == null) return null;
            var existing = screen.Q(PatternElementName);
            if (existing != null) return existing;

            var pattern = new VisualElement
            {
                name = PatternElementName,
                pickingMode = PickingMode.Ignore
            };
            if (!string.IsNullOrEmpty(patternClassName))
                pattern.AddToClassList(patternClassName);
            pattern.style.position = Position.Absolute;
            pattern.style.left = 0;
            pattern.style.top = 0;
            // Extend by one full repeat tile in each direction so modulo wrap lands on identical texels.
            pattern.style.right = -tileSize;
            pattern.style.bottom = -tileSize;
            pattern.style.backgroundSize = new BackgroundSize(tileSize, tileSize);
            screen.Insert(0, pattern);

            pattern.schedule.Execute(() =>
            {
                if (pattern.panel == null || screen.resolvedStyle.display == DisplayStyle.None) return;
                var time = Time.realtimeSinceStartupAsDouble;
                var dx = -(float)(time * speedX % tileSize);
                var dy = -(float)(time * speedY % tileSize);
                pattern.style.translate = new Translate(dx, dy);
            }).Every(33);

            return pattern;
        }

        /// <summary>
        /// Paints Friendly Match's layered outer shadow + recessed inner bevel rim on a rounded hardware surface.
        /// </summary>
        public static void DrawHardwareBevel(MeshGenerationContext context)
        {
            var element = context.visualElement;
            var size = element.layout.size;
            var painter = context.painter2D;
            var radius = element.resolvedStyle.borderTopLeftRadius;
            if (radius <= 1f || Mathf.Min(size.x, size.y) < 2f * radius) return;

            void Rim(float inset, float offset, float width, Color color)
            {
                painter.lineWidth = width;
                painter.strokeColor = color;
                painter.BeginPath();
                var r = Mathf.Max(1f, radius - inset);
                painter.Arc(new Vector2(radius, radius + offset), r, 180, 270);
                painter.Arc(new Vector2(size.x - radius, radius + offset), r, 270, 360);
                painter.Arc(new Vector2(size.x - radius, size.y - radius + offset), r, 0, 90);
                painter.Arc(new Vector2(radius, size.y - radius + offset), r, 90, 180);
                painter.ClosePath();
                painter.Stroke();
            }

            Rim(-5, 4, 9, new Color(0f, 0f, 0f, 0.28f));
            Rim(-2, 2, 4, new Color(0f, 0f, 0f, 0.62f));
            Rim(5, 0, 3, new Color(0.03f, 0.02f, 0.02f, 0.8f));
            Rim(7, 0, 1, new Color(1f, 0.86f, 0.74f, 0.32f));
        }

        /// <summary>
        /// Paints the diagonal fading speaker-grille dot matrix used on Friendly Match & Game Mode deck headers.
        /// </summary>
        public static void DrawSpeakerGrille(MeshGenerationContext context)
        {
            var width = context.visualElement.layout.width;
            var p = context.painter2D;
            for (int i = 0; i < 12 && width - i * 11 > 104; i++)
            {
                p.fillColor = new Color(1f, 0.8f, 0.62f, 0.62f - i * 0.05f);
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
    }
}
