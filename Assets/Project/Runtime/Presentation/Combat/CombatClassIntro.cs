using UnityEngine;
using UnityEngine.UIElements;
using static FightingAllstar.Presentation.Combat.BattleSplash;

namespace FightingAllstar.Presentation.Combat
{
    public sealed class CombatClassIntro : VisualElement
    {
        public const float Duration = 2.55f;
        internal const float LockTime = 1.23f;
        private readonly Label _heading, _versus, _decision;
        private readonly VisualElement _plates;
        private readonly Lane _player, _enemy;
        private readonly bool _playerFirst;
        private float _time, _lock, _exit;
        private float _unit;

        public CombatClassIntro(long playerCC, long enemyCC, bool playerFirst, Sprite playerArt, Sprite enemyArt)
        {
            _playerFirst = playerFirst;
            Place(this, 0, 0, 1600, 900);
            generateVisualContent += Draw;
            _plates = new VisualElement();
            Place(_plates, 0, 0, 1600, 900);
            _plates.generateVisualContent += DrawPlates;
            Add(_plates);
            _player = new Lane(this, true, playerCC, playerArt);
            _enemy = new Lane(this, false, enemyCC, enemyArt);
            _heading = Caption(this, "cc-heading", "COMBAT CLASS", Color.white, 570, 253, 460, 72);
            _versus = Caption(this, "cc-vs", "VS", Color.white, 705, 359, 190, 182);
            _decision = Caption(this, "cc-decision", "", Ink, playerFirst ? 326 : 890, 563, 384, 68);
            style.opacity = 0;
        }

        private sealed class Lane
        {
            private readonly long _score;
            private readonly int _direction;
            private readonly Image _portrait;
            private readonly Label _value, _team;
            private readonly float _scoreSize;
            private long _displayed = -1;

            internal Lane(VisualElement parent, bool player, long score, Sprite sprite)
            {
                _score = score;
                _direction = player ? -1 : 1;
                var id = player ? "cc-player" : "cc-enemy";
                _portrait = new Image { name = id + "-icon", sprite = sprite, scaleMode = ScaleMode.ScaleToFit };
                Place(_portrait, player ? -105 : 1105, 132, 600, 620);
                parent.Insert(0, _portrait);
                var x = player ? 313 : 908;
                _team = Caption(parent, id, player ? "YOUR TEAM" : "ENEMY TEAM", player ? Cyan : Color.white,
                    x, 359, 379, 45);
                _value = Caption(parent, id + "-value", "", Color.white, x - 12, 387, 403, 159);
                _scoreSize = Mathf.Min(125, 660f / score.ToString("N0").Length);
            }

            internal void Size(float unit)
            {
                _team.style.fontSize = 34 * unit;
                _value.style.fontSize = _scoreSize * unit;
            }

            internal void Sample(float time, float width, float exit, bool first)
            {
                var arrival = Ease(Ramp(time, .08f, .36f));
                var count = Ease(Ramp(time, .38f, LockTime - .38f));
                var current = (long)System.Math.Round(_score * (double)count);
                if (_displayed != current)
                {
                    _displayed = current;
                    _value.text = current.ToString("N0");
                }
                var punch = first ? Mathf.Sin(Mathf.PI * Ramp(time, LockTime, .24f)) : 0;
                var drift = Ramp(time, .3f, 1.95f);
                float offset = _direction * width;
                Pose(_portrait, offset * (.27f * (1 - arrival) + .37f * exit - .014f * drift),
                    0, .94f + arrival * .06f + drift * .055f + punch * .04f, arrival * (1 - exit));
                float scoreIn = Ease(Ramp(time, .28f, .24f));
                var travel = offset * (.13f * (1 - scoreIn) + .38f * exit);
                Pose(_value, travel, 0, .82f + .18f * scoreIn + .09f * punch, scoreIn * (1 - exit));
                Pose(_team, travel, 0, 1, scoreIn * (1 - exit));
            }
        }

        public void Apply(float seconds, float width, float height)
        {
            _time = seconds;
            float unit = Mathf.Min(width / 1600, height / 900);
            if (!Mathf.Approximately(unit, _unit))
            {
                _unit = unit;
                _player.Size(unit);
                _enemy.Size(unit);
                _heading.style.fontSize = 52 * unit;
                _versus.style.fontSize = 136 * unit;
                _decision.style.fontSize = 44 * unit;
            }

            _exit = Mathf.Pow(Ramp(seconds, Duration - .32f, .32f), 2);
            _lock = Ease(Ramp(seconds, LockTime, .18f));
            style.opacity = Ease(seconds / .16f) * (1 - _exit);
            _player.Sample(seconds, width, _exit, _playerFirst);
            _enemy.Sample(seconds, width, _exit, !_playerFirst);
            var impact = Ease(Ramp(seconds, .16f, .22f));
            Pose(_versus, 0, 0, 1 + .85f * (1 - impact) + .36f * _exit, impact);
            Pose(_heading, 0, -height * (.11f * (1 - impact) + .19f * _exit), 1, impact);
            _decision.text = _lock > 0 ? (_playerFirst ? "YOU GO FIRST" : "ENEMY GOES FIRST") : "";
            Pose(_decision, 0, height * (.06f * (1 - _lock) + .18f * _exit), 1, _lock * (1 - _exit));
            MarkDirtyRepaint();
            _plates.MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext context)
        {
            var g = new BattleSplash(context);
            var slide = Ease(_time / .34f);
            g.Bar(0, 0, 1600, 900, 0, Fade(Ink, .47f));
            g.Bar(-100, 327, 1800, 244, 0, Fade(Ink, .88f * slide));
            DrawSide(g, true, slide);
            DrawSide(g, false, slide);
        }

        private void DrawPlates(MeshGenerationContext context)
        {
            var g = new BattleSplash(context);
            float shift = 980 * (1 - Ease(_time / .34f)) + 760 * _exit;
            for (int side = 0; side < 2; side++)
            {
                bool left = side == 0;
                var accent = left ? Cyan : Pink;
                float x = left ? 277 - shift : 816 + shift;
                var edge = left == _playerFirst ? Color.Lerp(accent, Gold, _lock) : accent;
                g.Bar(x, 336, 393, 228, 114, edge);
                g.Bar(x + 3, 343, 393, 214, 107, left ? new Color32(0, 54, 129, 255) : new Color32(128, 9, 51, 255));
                g.Bar(x + 3, 343, 393, 214, 107, Fade(Ink, .24f));
                g.Dots(x + (left ? 99 : 428), 363, left ? 1 : -1, Fade(accent, .22f));
                if (left == _playerFirst)
                {
                    var sweep = Ramp(_time, LockTime, .57f);
                    g.Glint(x + 113 + 393 * sweep, 338, 110 * Mathf.Sin(sweep * Mathf.PI), Gold);
                }
            }
            var hit = Ease(Ramp(_time, .16f, .22f));
            float top = 253 - 99 * (1 - hit) - 171 * _exit;
            g.Bar(601, top, 354, 72, 44, Fade(Ink, hit));
            g.Bar(579, top, 15, 72, 44, Fade(Cyan, hit));
            g.Bar(962, top, 15, 72, 44, Fade(Pink, hit));
            g.Bar(742, 465 - 140 * hit, 7, 280 * hit, 109, Fade(Color.white, .84f * hit));
            g.Glint(800, 450, 280 * Mathf.Sin(Mathf.PI * Ramp(_time, .2f, .18f)), Color.white);
            if (_lock <= 0) return;
            float tagX = _playerFirst ? 300 : 864;
            float y = 564 + 54 * (1 - _lock) + 162 * _exit;
            g.Bar(tagX, y + 7, 398, 66, 38, Fade(Ink, _lock));
            g.Bar(tagX, y, 398, 66, 38, Fade(Gold, _lock));
            for (int i = 0; i < 3; i++) g.Bar(tagX + 405 + 18 * i, y, 11, 66, 38, Fade(Gold, _lock));
        }

        private void DrawSide(BattleSplash g, bool left, float slide)
        {
            float dir = left ? -1 : 1;
            float x = (left ? -170 : 815) + dir * (980 * (1 - slide) + 760 * _exit);
            var color = left ? Cyan : Pink;
            var deep = left ? new Color32(0, 60, 157, 255) : new Color32(151, 7, 67, 255);
            var edge = left == _playerFirst ? Color.Lerp(color, Gold, _lock) : color;
            g.Bar(x, 336, 840, 228, 114, edge);
            g.Bar(x + 3, 343, 840, 214, 107, deep);
            g.Bar(x + (left ? 16 : 406), 343, 425, 214, 107, Fade(color, .62f));
            g.Bar(x + (left ? 215 : 40), 343, 590, 214, 107, Fade(Ink, .36f));

            for (int i = 0; i < 10; i++)
            {
                var phase = Mathf.Repeat(_time * (1 + i * .08f) + i * .37f, 1);
                float lead = (left ? 0 : 1600) - dir * phase * 715;
                float y = (i % 2 == 0 ? 320 - i * 6 : 570 + i * 6);
                g.Bar(lead + (left ? -240 : 0), y, 240, i % 3 == 0 ? 5 : 2, 8,
                    Fade(edge, Mathf.Sin(phase * Mathf.PI) * .77f));
            }

        }
    }
}
