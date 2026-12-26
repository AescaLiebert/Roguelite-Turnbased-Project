using UnityEngine;
using UnityEngine.UIElements;
using static FightingAllstar.Presentation.Combat.BattleSplash;

namespace FightingAllstar.Presentation.Combat
{
    /// <summary>Charge, portrait impact, title hold, then a split wipe into the battle camera.</summary>
    public sealed class UltimateCutInView : VisualElement
    {
        public const float OpeningDuration = .36f;
        public const float HoldDuration = .84f;
        public const float ExitDuration = .36f;
        public const float Duration = OpeningDuration + HoldDuration + ExitDuration;
        private readonly Color _accent, _counter;
        private readonly Image _art, _echo;
        private readonly VisualElement _copy, _foreground;
        private readonly Label _kicker, _title, _name;
        private float _time, _arrival, _exit, _hit;
        private Vector2 _size;
        private bool _portrait;

        public UltimateCutInView(Sprite art, string title, string fighterName, Color accent)
        {
            name = "ultimate-cut-in";
            Place(this, 0, 0, 1600, 900);
            style.overflow = Overflow.Hidden;
            _accent = accent;
            _counter = accent.r > accent.b ? Cyan : Pink;
            generateVisualContent += DrawBackdrop;
            _echo = Portrait("ultimate-echo", art);
            _echo.tintColor = Color.Lerp(Ink, _accent, .64f);
            _art = Portrait("ultimate-art", art);

            _copy = new VisualElement { name = "ultimate-copy" };
            _copy.generateVisualContent += DrawPlaque;
            Add(_copy);
            _kicker = Caption(_copy, "ultimate-kicker", "ULTIMATE", Ink, 130, 43, 602, 180);
            var generic = string.IsNullOrWhiteSpace(title) || title == "Ultimate Move" ||
                          title == "Ultimate" || title == fighterName + " · Ultimate";
            _title = Caption(_copy, "ultimate-title", generic ? "ACTIVATION" : title,
                Color.white, 100, 230, 1360, 415);
            _title.style.whiteSpace = WhiteSpace.Normal;
            var seriesEnd = fighterName?.IndexOf(']') ?? -1;
            var displayName = seriesEnd >= 0 ? fighterName.Substring(seriesEnd + 1).Trim() : fighterName;
            _name = Caption(_copy, "ultimate-name", displayName ?? "", Color.white, 102, 663, 1170, 144);
            _foreground = new VisualElement { name = "ultimate-sparks" };
            Place(_foreground, 0, 0, 1600, 900);
            _foreground.generateVisualContent += DrawForeground;
            Add(_foreground);
            Apply(0, 1600, 900);
        }

        private Image Portrait(string id, Sprite sprite)
        {
            var image = new Image { name = id, sprite = sprite, scaleMode = ScaleMode.ScaleToFit };
            Add(image);
            return image;
        }

        private void Resize(float width, float height)
        {
            _size = new Vector2(width, height);
            _portrait = height > width;
            float unit = Mathf.Min(width / 1600, height / 900);
            foreach (var image in new[] { _echo, _art })
            {
                if (_portrait) Place(image, 0, 40, 1600, 594);
                else Place(image, -54, 15, 1120, 872);
            }
            if (_portrait)
            {
                Place(_copy, 112, 563, 1450, 250);
                unit *= 1.85f;
            }
            else Place(_copy, 837, 339, 755, 305);
            _copy.style.rotate = new Rotate(new Angle(-5, AngleUnit.Degree));
            _kicker.style.fontSize = unit * 42;
            _title.style.fontSize = unit * Mathf.Min(99, 1310f / Mathf.Max(1, _title.text.Length));
            _name.style.fontSize = unit * Mathf.Min(37, 885f / Mathf.Max(1, _name.text.Length));
        }

        public void Apply(float seconds, float width, float height)
        {
            if (!(width > 0 && height > 0)) return;
            if (_size.x != width || _size.y != height) Resize(width, height);
            _time = seconds;
            _arrival = Ease(seconds / OpeningDuration);
            _exit = Ramp(seconds, OpeningDuration + HoldDuration, ExitDuration);
            _hit = Mathf.Sin(Mathf.PI * Ramp(seconds, .22f, .17f));
            var drift = Ramp(seconds, .29f, 1);
            float portraitIn = Ease(Ramp(seconds, .06f, .27f));
            float release = _exit * _exit;
            float focus = Ease(Ramp(seconds, .23f, .28f));
            float zoom = 1.58f - .25f * portraitIn - .38f * focus + .065f * drift + .13f * release;
            float x = width * (-.54f * (1 - portraitIn) + .022f * drift + .44f * release);
            float y = height * (.115f * (1 - focus) - .018f * drift - .12f * release);
            Pose(_echo, x - width * (.012f + .09f * (1 - portraitIn)), y, zoom * 1.025f, .88f * (1 - release));
            Pose(_art, x, y, zoom, portraitIn * (1 - release));
            float copyIn = Ease(Ramp(seconds, .19f, .26f));
            float copyOut = Mathf.Pow(Ramp(_exit, 0, .77f), 2);
            Pose(_copy, width * (.57f * (1 - copyIn) - .016f * drift + .52f * copyOut), 0,
                1 + .055f * _hit, copyIn * (1 - copyOut));
            float titleIn = Ease(Ramp(seconds, .23f, .22f));
            Pose(_title, width * .11f * (1 - titleIn), 0, 1, titleIn);
            var nameIn = Ease(Ramp(seconds, .31f, .2f));
            Pose(_name, 0, height * .035f * (1 - nameIn), 1, nameIn);
            style.opacity = Mathf.Clamp01(seconds / .09f) * (1 - Ramp(_exit, .65f, .35f));
            MarkDirtyRepaint();
            _foreground.MarkDirtyRepaint();
        }

        private void DrawPlaque(MeshGenerationContext context)
        {
            var g = new BattleSplash(context);
            g.Bar(0, 212, 1462, 648, 143, _counter);
            g.Bar(0, 169, 1486, 644, 139, Ink);
            g.Bar(85, 44, 644, 176, 56, _accent);
            g.Bar(47, 44, 23, 176, 56, Color.white);
            g.Bar(28, 652, 1264, 6, 3, _accent);
            for (var i = 0; i < 3; i++) g.Bar(1310 + i * 43, 685, 24, 87, 27, _accent);
        }

        private void DrawBackdrop(MeshGenerationContext context)
        {
            var g = new BattleSplash(context);
            float x = _portrait ? 800 : 529;
            float y = _portrait ? 320 : 446;
            float reach = _arrival * (1 - _exit);
            var baseColor = Color.Lerp(Ink, _accent, .13f);
            g.Bar(0, 0, 1600, 900, 0, Fade(Ink, reach * .56f));
            for (int i = 0; i < 5; i++)
            {
                var move = 1 - Ease(Ramp(_time, i * .018f, .24f)) + _exit * _exit;
                g.Bar(-135 + (i % 2 == 0 ? -1 : 1) * 1900 * move, 180 * i,
                    1880, 182, 0, i % 2 == 0 ? baseColor : Color.Lerp(Ink, baseColor, .82f));
            }
            var travel = 1680 * (1 - reach);
            g.Bar(-420 - travel, 0, 537, 900, 602, _accent);
            g.Bar(-330 - travel, 0, 390, 900, 571, Fade(Ink, .66f));
            g.Bar(1235 + travel, 0, 580, 900, 576, _counter);
            g.Bar(1308 + travel, 0, 385, 900, 602, Ink);
            g.Dots(139 + travel, 46, 1, Fade(Ink, .49f));
            g.Dots(1512 - travel, 731, -1, Fade(_counter, .74f));
            if (reach <= 0) return;

            // Counter-rotating segments sit behind the fighter, with a larger ring breaking outward on impact.
            float spin = _time * 64;
            for (var ring = 0; ring < 3; ring++)
            {
                var radius = (272 + ring * 65 + 48 * _hit) * _arrival + _exit * 340;
                var start = ring % 2 == 0 ? spin : -spin;
                var tint = ring == 1 ? Color.white : _accent;
                for (int sector = 0; sector < 5; sector++)
                    g.Arc(x, y, radius, start + sector * 72, 56, ring == 0 ? 12 : 3, Fade(tint, .6f * reach));
            }
            for (int i = 0; i < 27; i++)
            {
                float progress = Mathf.Repeat(_time * (1.4f + i % 5 * .19f) + i * .17f, 1);
                float tail = 167 + 830 * progress;
                float tip = tail + 54 + 48 * (i % 4);
                float dx = Mathf.Cos(i * 2.4f), dy = Mathf.Sin(i * 2.4f);
                g.Stroke(x + dx * tail, y + dy * tail, x + dx * tip, y + dy * tip,
                    i % 3 == 0 ? 9 : 2, Fade(i % 2 == 0 ? _accent : Color.white, reach * .55f * (1 - progress)));
            }
        }

        private void DrawForeground(MeshGenerationContext context)
        {
            var g = new BattleSplash(context);
            for (int i = 0; i < 10; i++)
            {
                float x = -600 + 2510 * Mathf.Repeat(_time * (1.16f + i * .058f) + i * .29f, 1);
                float y = i % 2 == 0 ? 147 - 18 * i : 1022 - 18 * i;
                g.Stroke(x, y, x + 487, y - 152, i % 4 == 0 ? 22 : 4, i % 3 == 0 ? _counter : _accent);
            }
            g.Glint(826 + 690 * Ramp(_time, .18f, .52f), _portrait ? 618 : 410, 146 * _hit, _accent);
            g.Glint(270, 654, 90 * Mathf.Sin(Mathf.PI * Ramp(_time, .48f, .55f)), _counter);
            // The ring breaks across the lower foreground as the art releases into the attack.
            if (_exit <= 0) return;
            if (_exit >= 1) return;
            var center = _portrait ? 800 : 535;
            var radius = 252 + 640 * _exit;
            for (int i = 0; i < 4; i++)
                g.Arc(center, _portrait ? 320 : 446, radius, i * 90 + _exit * 135, 68,
                    18 * (1 - _exit), i % 2 == 0 ? _accent : Color.white);
            float edge = 940 * _exit;
            g.Stroke(0, 966 - edge, 1600, 636 - edge, 24, _accent);
            g.Stroke(0, 256 + edge, 1600, -74 + edge, 12, _counter);
        }
    }
}
