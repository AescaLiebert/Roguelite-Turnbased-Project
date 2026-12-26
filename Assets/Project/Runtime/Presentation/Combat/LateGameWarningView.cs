using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Combat
{
    /// <summary>
    /// Dramatic full-screen warning overlay for Turn 10 (Late Game Punishment approaching)
    /// and a punchy crimson escalation alert on Turn 11+ when System Punishment fires.
    /// </summary>
    public sealed class LateGameWarningView : VisualElement
    {
        public const float MajorDuration = 2.05f;
        public const float EscalationDuration = 1.05f;

        private readonly bool _isEscalation;
        private readonly VisualElement _wash;
        private readonly VisualElement _flashOverlay;
        private readonly HazardStripeBand _topHazard;
        private readonly HazardStripeBand _bottomHazard;
        private readonly VisualElement _ribbon;
        private readonly VisualElement _topRule;
        private readonly VisualElement _bottomRule;
        private readonly VisualElement _copy;
        private readonly Label _kicker;
        private readonly Label _title;
        private readonly Label _subtitle;
        private readonly List<VisualElement> _streaks = new List<VisualElement>();

        public float Duration => _isEscalation ? EscalationDuration : MajorDuration;

        public LateGameWarningView(int roundNumber, int damagePercent, bool isEscalation)
        {
            _isEscalation = isEscalation;
            name = "late-game-warning-overlay";
            pickingMode = PickingMode.Ignore;
            AddToClassList("late-game-warning-overlay");
            if (isEscalation) AddToClassList("late-game-escalation");

            _wash = Layer("late-game-wash", "late-game-warning-wash");
            Add(_wash);

            _flashOverlay = Layer("late-game-flash", "late-game-warning-flash");
            Add(_flashOverlay);

            _topHazard = new HazardStripeBand(direction: 1f) { name = "late-game-hazard-top", pickingMode = PickingMode.Ignore };
            _topHazard.AddToClassList("late-game-hazard-band");
            _topHazard.AddToClassList("late-game-hazard-top");
            Add(_topHazard);

            _bottomHazard = new HazardStripeBand(direction: -1f) { name = "late-game-hazard-bottom", pickingMode = PickingMode.Ignore };
            _bottomHazard.AddToClassList("late-game-hazard-band");
            _bottomHazard.AddToClassList("late-game-hazard-bottom");
            Add(_bottomHazard);

            for (var i = 0; i < (isEscalation ? 4 : 8); i++)
            {
                var streak = Layer("late-game-streak-" + i, "late-game-warning-streak");
                streak.style.top = Length.Percent(isEscalation ? 32 + i * 11 : 18 + i * 9);
                streak.style.height = i % 2 == 0 ? 3 : 1;
                streak.style.backgroundColor = i % 3 == 0
                    ? new Color(1f, .82f, .24f, .85f)
                    : new Color(1f, .22f, .28f, .85f);
                Add(streak);
                _streaks.Add(streak);
            }

            _ribbon = Layer("late-game-ribbon", "late-game-warning-ribbon");
            _topRule = Layer("late-game-top-rule", "late-game-warning-rule");
            _bottomRule = Layer("late-game-bottom-rule", "late-game-warning-rule");
            _ribbon.Add(_topRule);
            _ribbon.Add(_bottomRule);
            Add(_ribbon);

            _copy = Layer("late-game-copy", "late-game-warning-copy");
            _kicker = Text("late-game-kicker",
                isEscalation
                    ? "SUDDEN DEATH  ·  TURN " + roundNumber
                    : "WARNING  ·  TURN " + roundNumber + " REACHED",
                "late-game-warning-kicker");
            _title = Text("late-game-title",
                isEscalation
                    ? "SYSTEM PUNISHMENT  -" + damagePercent + "% HP"
                    : "LATE GAME WARNING",
                "late-game-warning-title");
            _subtitle = Text("late-game-sub",
                isEscalation
                    ? "IGNORES IMMUNITY · DEF · RES · DAMAGE REDUCTION"
                    : "SUDDEN DEATH ACTIVATES THIS TURN END  ·  -10% TO -99% CURRENT HP",
                "late-game-warning-sub");

            _copy.Add(_kicker);
            _copy.Add(_title);
            _copy.Add(_subtitle);
            Add(_copy);

            Apply(0f, 1280f, 720f);
        }

        public void Apply(float seconds, float width, float height)
        {
            var total = Duration;
            var openEnd = _isEscalation ? .16f : .26f;
            var holdEnd = total - (_isEscalation ? .24f : .38f);
            var open = Ease(seconds / openEnd);
            var exit = Ease((seconds - holdEnd) / Mathf.Max(.01f, total - holdEnd));
            var visibility = open * (1f - exit);

            var sirenPulse = .5f + .5f * Mathf.Sin(seconds * (_isEscalation ? 18f : 15f));
            var initialFlash = Mathf.Clamp01(1f - seconds / (_isEscalation ? .14f : .22f));
            var secondFlash = !_isEscalation && seconds >= .62f && seconds <= .86f
                ? Mathf.Sin((seconds - .62f) / .24f * Mathf.PI) * .45f
                : 0f;

            _wash.style.opacity = visibility * (.52f + .26f * sirenPulse);
            _flashOverlay.style.opacity = Mathf.Clamp01(initialFlash * .55f + secondFlash);

            var hazardSlide = (1f - open) * 48f + exit * 48f;
            _topHazard.style.opacity = visibility * (_isEscalation ? .78f : .96f);
            _bottomHazard.style.opacity = visibility * (_isEscalation ? .78f : .96f);
            _topHazard.style.translate = new Translate(0f, -hazardSlide);
            _bottomHazard.style.translate = new Translate(0f, hazardSlide);
            _topHazard.ScrollOffset = seconds * 120f;
            _bottomHazard.ScrollOffset = seconds * 120f;

            var travel = Mathf.Clamp(width * .09f, 44f, 150f);
            _ribbon.style.opacity = visibility;
            _ribbon.style.scale = new Scale(new Vector3(Mathf.Lerp(.7f, 1f, open) + exit * .14f, Mathf.Lerp(.15f, 1f, open) * (1f - exit * .35f), 1f));
            _topRule.style.opacity = visibility * (.7f + .3f * sirenPulse);
            _bottomRule.style.opacity = visibility * (.7f + .3f * sirenPulse);

            var titleIn = Ease((seconds - .05f) / .19f);
            var slamScale = titleIn < 1f
                ? Mathf.Lerp(1.65f, 1f, titleIn)
                : 1f + (_isEscalation ? .02f : .032f) * sirenPulse;
            var shake = seconds < .34f
                ? Mathf.Sin(seconds * 72f) * (1f - seconds / .34f) * (_isEscalation ? 5f : 10f)
                : 0f;

            _copy.style.opacity = visibility;
            _kicker.style.translate = new Translate((1f - open) * -travel * .6f + exit * travel * .4f, 0f);
            _title.style.scale = new Scale(Vector3.one * slamScale);
            _title.style.translate = new Translate(shake, 0f);
            _subtitle.style.opacity = Ease((seconds - .12f) / .2f) * (1f - exit);
            _subtitle.style.translate = new Translate((1f - open) * travel * .5f - exit * travel * .35f, 0f);

            for (var i = 0; i < _streaks.Count; i++)
            {
                var dir = i % 2 == 0 ? 1f : -1f;
                var drift = ((seconds * (240f + i * 35f)) % (width * .35f)) - width * .175f;
                _streaks[i].style.opacity = visibility * (i % 2 == 0 ? .55f : .32f);
                _streaks[i].style.translate = new Translate(dir * drift, 0f);
            }
        }

        private static float Ease(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * t * (t * (t * 6f - 15f) + 10f);
        }

        private static VisualElement Layer(string elementName, string cssClass)
        {
            var el = new VisualElement { name = elementName, pickingMode = PickingMode.Ignore };
            el.AddToClassList(cssClass);
            return el;
        }

        private static Label Text(string elementName, string text, string cssClass)
        {
            var label = new Label(text) { name = elementName, pickingMode = PickingMode.Ignore };
            label.AddToClassList(cssClass);
            return label;
        }

        private sealed class HazardStripeBand : VisualElement
        {
            private readonly float _direction;
            private float _scrollOffset;

            public float ScrollOffset
            {
                get => _scrollOffset;
                set
                {
                    _scrollOffset = value;
                    MarkDirtyRepaint();
                }
            }

            public HazardStripeBand(float direction)
            {
                _direction = direction;
                generateVisualContent += OnGenerateVisualContent;
            }

            private void OnGenerateVisualContent(MeshGenerationContext context)
            {
                var rect = contentRect;
                if (rect.width <= 1f || rect.height <= 1f) return;

                var painter = context.painter2D;
                painter.fillColor = new Color(.14f, .02f, .04f, .92f);
                painter.BeginPath();
                painter.MoveTo(new Vector2(0f, 0f));
                painter.LineTo(new Vector2(rect.width, 0f));
                painter.LineTo(new Vector2(rect.width, rect.height));
                painter.LineTo(new Vector2(0f, rect.height));
                painter.ClosePath();
                painter.Fill();

                const float stripeWidth = 28f;
                const float period = stripeWidth * 2f;
                var skew = rect.height * .85f;
                var offset = ((_scrollOffset * _direction) % period + period) % period;

                painter.fillColor = new Color(.98f, .72f, .16f, .94f);
                for (var x = -period - skew + offset; x < rect.width + period + skew; x += period)
                {
                    painter.BeginPath();
                    painter.MoveTo(new Vector2(x, rect.height));
                    painter.LineTo(new Vector2(x + skew, 0f));
                    painter.LineTo(new Vector2(x + skew + stripeWidth, 0f));
                    painter.LineTo(new Vector2(x + stripeWidth, rect.height));
                    painter.ClosePath();
                    painter.Fill();
                }
            }
        }
    }
}
