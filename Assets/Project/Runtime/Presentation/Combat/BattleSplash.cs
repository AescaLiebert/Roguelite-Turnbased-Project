using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Combat
{
    // Both splashes use the panel's logical pixels. Draw the graphic shapes in a
    // 1600 x 900 design space, but keep the portrait sprites and fonts undistorted.
    internal readonly struct BattleSplash
    {
        internal static readonly Color Ink = new Color32(10, 12, 23, 255);
        internal static readonly Color Cyan = new Color32(28, 234, 255, 255);
        internal static readonly Color Pink = new Color32(255, 37, 113, 255);
        internal static readonly Color Gold = new Color32(255, 216, 53, 255);
        private readonly Painter2D _pen;
        private readonly float _x, _y;

        internal BattleSplash(MeshGenerationContext context)
        {
            _pen = context.painter2D;
            var rect = context.visualElement.contentRect;
            _x = rect.width / 1600f;
            _y = rect.height / 900f;
        }

        internal static float Ease(float t) => 1 - Mathf.Pow(1 - Mathf.Clamp01(t), 3);
        internal static float Ramp(float time, float start, float duration) => Mathf.Clamp01((time - start) / duration);
        internal static Color Fade(Color c, float opacity) => new Color(c.r, c.g, c.b, c.a * opacity);
        internal static Sprite Art(CharacterObject fighter) =>
            fighter?.FighterFull != null ? fighter.FighterFull :
            fighter?.FighterPic != null ? fighter.FighterPic : fighter?.FighterIcon;

        internal static void Place(VisualElement element, float x, float y, float w, float h)
        {
            element.style.position = Position.Absolute;
            element.style.left = Length.Percent(x / 16);
            element.style.top = Length.Percent(y / 9);
            element.style.width = Length.Percent(w / 16);
            element.style.height = Length.Percent(h / 9);
            element.pickingMode = PickingMode.Ignore;
        }

        internal static Label Caption(VisualElement parent, string name, string copy, Color color,
            float x, float y, float width, float height)
        {
            var label = new Label(copy) { name = name, enableRichText = false };
            label.AddToClassList("battle-splash-type");
            label.style.color = color;
            Place(label, x, y, width, height);
            parent.Add(label);
            return label;
        }

        internal static void Pose(VisualElement element, float x, float y, float zoom, float opacity)
        {
            element.style.translate = new Translate(x, y);
            element.style.scale = new Scale(new Vector3(zoom, zoom, 1));
            element.style.opacity = Mathf.Clamp01(opacity);
        }

        // Opposing bars can share the same slant even when their ends travel independently.
        internal void Bar(float x, float y, float width, float height, float slant, Color color)
        {
            if (height <= 0 || width <= 0 || color.a <= 0) return;
            _pen.fillColor = color;
            _pen.BeginPath();
            _pen.MoveTo(new Vector2((x + slant) * _x, y * _y));
            _pen.LineTo(new Vector2((x + width + slant) * _x, y * _y));
            _pen.LineTo(new Vector2((x + width) * _x, (y + height) * _y));
            _pen.LineTo(new Vector2(x * _x, (y + height) * _y));
            _pen.ClosePath();
            _pen.Fill();
        }

        internal void Stroke(float x, float y, float endX, float endY, float thickness, Color color)
        {
            if (color.a <= 0 || thickness <= 0) return;
            _pen.strokeColor = color;
            _pen.lineWidth = thickness * _y;
            _pen.BeginPath();
            _pen.MoveTo(new Vector2(x * _x, y * _y));
            _pen.LineTo(new Vector2(endX * _x, endY * _y));
            _pen.Stroke();
        }

        internal void Arc(float x, float y, float radius, float from, float sweep, float thickness, Color color)
        {
            _pen.strokeColor = color;
            _pen.lineWidth = thickness * _y;
            _pen.BeginPath();
            _pen.Arc(new Vector2(x * _x, y * _y), radius * _y, from, from + sweep);
            _pen.Stroke();
        }

        internal void Glint(float x, float y, float length, Color color)
        {
            if (length < 1) return;
            Stroke(x - length, y, x + length, y, 5, Fade(color, .48f));
            Stroke(x - length * .65f, y, x + length * .65f, y, 2, Color.white);
            Stroke(x - length * .1f, y + length * .23f, x + length * .1f, y - length * .23f, 3, Color.white);
        }

        internal void Dots(float x, float y, int direction, Color color)
        {
            for (int row = 0; row < 9; row++)
            {
                _pen.fillColor = color;
                _pen.BeginPath();
                for (int col = 0; col < 12; col++)
                {
                    float cx = x + direction * (col * 15 + (row % 2) * 7) - row * 6;
                    float cy = y + row * 15;
                    float radius = 5.4f - col * .41f;
                    _pen.MoveTo(new Vector2((cx - radius) * _x, cy * _y));
                    _pen.LineTo(new Vector2(cx * _x, (cy - radius) * _y));
                    _pen.LineTo(new Vector2((cx + radius) * _x, cy * _y));
                    _pen.LineTo(new Vector2(cx * _x, (cy + radius) * _y));
                    _pen.ClosePath();
                }
                _pen.Fill();
            }
        }
    }
}
