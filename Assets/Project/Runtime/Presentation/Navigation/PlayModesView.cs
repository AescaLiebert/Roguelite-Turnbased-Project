using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Navigation
{
    /// <summary>
    /// Presenter and Friendly-Match-standard animator for the "Choose a Game Mode" screen (PlayModes.uxml).
    /// Owns the moving arcade pattern backdrop, metallic bevel chrome, speaker grilles,
    /// responsive breakpoints, and cancellable staggered deck entrance/exit transitions.
    /// </summary>
    public static class PlayModesView
    {
        private sealed class State
        {
            public readonly VisualElement Screen;
            public readonly VisualElement Header;
            public readonly VisualElement HeroCard;
            public readonly List<VisualElement> SecondaryCards = new List<VisualElement>();
            public readonly List<IVisualElementScheduledItem> ActiveTweens = new List<IVisualElementScheduledItem>();
            public int TransitionVersion;

            public State(VisualElement screen)
            {
                Screen = screen;
                Header = screen.Q("play-header");
                HeroCard = screen.Q("play-card-dungeon");
                foreach (var name in new[] { "play-card-pvp", "play-card-friendly", "play-card-tournament" })
                {
                    var card = screen.Q(name);
                    if (card != null) SecondaryCards.Add(card);
                }

                ArcadeUiChrome.AttachMovingPattern(screen, "play-pattern");
                foreach (var card in screen.Query(className: "play-mode").ToList())
                    card.generateVisualContent += ArcadeUiChrome.DrawHardwareBevel;
                foreach (var stripes in screen.Query(className: "play-stripes").ToList())
                    stripes.generateVisualContent += ArcadeUiChrome.DrawSpeakerGrille;

                AttachWellGlow(screen.Q("play-card-dungeon"), new Color(1f, 0.80f, 0.14f, 0.22f));
                AttachWellGlow(screen.Q("play-card-pvp"), new Color(0.94f, 0.45f, 0.42f, 0.22f));
                AttachWellGlow(screen.Q("play-card-friendly"), new Color(0.54f, 0.76f, 0.98f, 0.22f));
                AttachWellGlow(screen.Q("play-card-tournament"), new Color(0.70f, 0.56f, 0.92f, 0.22f));

                screen.RegisterCallback<GeometryChangedEvent>(evt => ApplyResponsiveClasses(screen, evt.newRect.size));
                screen.RegisterCallback<DetachFromPanelEvent>(_ => CancelAnimations());
                if (screen.layout.width > 0f && screen.layout.height > 0f)
                    ApplyResponsiveClasses(screen, screen.layout.size);
            }

            public void CancelAnimations()
            {
                TransitionVersion++;
                for (var i = 0; i < ActiveTweens.Count; i++)
                    ActiveTweens[i]?.Pause();
                ActiveTweens.Clear();
                ScreenMotion.Cancel(Screen);
                ResetAuthoredTransforms();
            }

            public void ResetAuthoredTransforms()
            {
                ClearInlineTransform(Header);
                ClearInlineTransform(HeroCard);
                for (var i = 0; i < SecondaryCards.Count; i++)
                    ClearInlineTransform(SecondaryCards[i]);
            }

            private static void ClearInlineTransform(VisualElement element)
            {
                if (element == null) return;
                element.style.opacity = StyleKeyword.Null;
                element.style.translate = StyleKeyword.Null;
                element.style.scale = StyleKeyword.Null;
            }
        }

        public static void Initialize(VisualElement root)
        {
            var play = root?.Q("play-screen");
            if (play == null || play.userData is State) return;
            play.userData = new State(play);
        }

        public static void Open(VisualElement root, string focusName = null, bool animate = true)
        {
            var play = root?.Q("play-screen");
            var menu = root?.Q("menu-stage");
            if (play == null || menu == null) return;
            Initialize(root);
            var state = (State)play.userData;

            state.CancelAnimations();
            menu.style.display = DisplayStyle.None;
            play.style.display = DisplayStyle.Flex;

            if (animate && Application.isPlaying && play.panel != null)
                PlayLayeredEntrance(state);
            else
                state.ResetAuthoredTransforms();

            root.Q<Button>(focusName ?? "play-dungeon")?.Focus();
        }

        public static void Close(VisualElement root, Action onClosed = null)
        {
            var play = root?.Q("play-screen");
            var menu = root?.Q("menu-stage");
            if (play == null || menu == null) return;
            Initialize(root);
            var state = (State)play.userData;

            state.CancelAnimations();
            void Finish()
            {
                play.style.display = DisplayStyle.None;
                menu.style.display = DisplayStyle.Flex;
                root.Q<Button>("battle")?.Focus();
                onClosed?.Invoke();
            }

            if (Application.isPlaying && play.panel != null && play.resolvedStyle.display != DisplayStyle.None)
                ScreenMotion.Hide(play, Finish);
            else
                Finish();
        }

        public static void HideImmediate(VisualElement root)
        {
            var play = root?.Q("play-screen");
            if (play == null) return;
            if (play.userData is State state) state.CancelAnimations();
            play.style.display = DisplayStyle.None;
        }

        private static void PlayLayeredEntrance(State state)
        {
            var version = ++state.TransitionVersion;

            // Beat 1 (0 ms): Header glides down gently into place.
            AnimateElement(state, version, state.Header, 0, 260, 0f, -14f, 1f);

            // Beat 2 (40 ms): Featured Dungeon hero deck sweeps in from the left.
            AnimateElement(state, version, state.HeroCard, 40, 320, -34f, 0f, 0.975f);

            // Beat 3 (85 ms+): PvP, Friendly Match, and Tournament decks cascade in from the right.
            for (var i = 0; i < state.SecondaryCards.Count; i++)
                AnimateElement(state, version, state.SecondaryCards[i], 85 + i * 48, 300, 40f, 0f, 0.985f);
        }

        private static void AnimateElement(
            State state, int version, VisualElement element, int delayMs, int durationMs,
            float startX, float startY, float startScale)
        {
            if (element == null) return;
            element.style.opacity = 0f;
            element.style.translate = new Translate(startX, startY);
            if (!Mathf.Approximately(startScale, 1f))
                element.style.scale = new Scale(new Vector3(startScale, startScale, 1f));

            var tween = ScreenMotion.Animate(element, durationMs, progress =>
            {
                if (state.TransitionVersion != version) return;
                var eased = ScreenMotion.EaseOut(progress);
                element.style.opacity = eased;
                element.style.translate = new Translate(startX * (1f - eased), startY * (1f - eased));
                if (!Mathf.Approximately(startScale, 1f))
                {
                    var sc = Mathf.Lerp(startScale, 1f, eased);
                    element.style.scale = new Scale(new Vector3(sc, sc, 1f));
                }
            }, () =>
            {
                if (state.TransitionVersion != version) return;
                element.style.opacity = StyleKeyword.Null;
                element.style.translate = StyleKeyword.Null;
                element.style.scale = StyleKeyword.Null;
            }, delayMs);

            if (tween != null) state.ActiveTweens.Add(tween);
        }

        private static void AttachWellGlow(VisualElement card, Color glowColor)
        {
            var well = card?.Q(className: "play-art-well");
            if (well == null) return;
            well.generateVisualContent += context =>
            {
                var rect = well.contentRect;
                if (rect.width <= 8f || rect.height <= 8f) return;
                var p = context.painter2D;
                var center = new Vector2(rect.width * 0.5f, rect.height * 0.52f);
                var maxR = Mathf.Min(rect.width, rect.height) * 0.54f;
                const int steps = 10;
                for (var i = 0; i < steps; i++)
                {
                    var t = 1f - (float)i / steps;
                    var falloff = (1f - t) * (1f - t);
                    p.fillColor = new Color(glowColor.r, glowColor.g, glowColor.b, glowColor.a * (0.06f + 0.14f * falloff));
                    p.BeginPath();
                    p.Arc(center, maxR * t, 0f, 360f);
                    p.ClosePath();
                    p.Fill();
                }
            };
        }

        private static void ApplyResponsiveClasses(VisualElement screen, Vector2 size)
        {
            var portrait = size.y > size.x * 1.05f;
            screen.EnableInClassList("play-wide", !portrait && size.x >= 1500f && size.y >= 940f);
            screen.EnableInClassList("play-compact", !portrait && (size.y <= 820f || size.x < 1260f));
            screen.EnableInClassList("play-stacked", size.x < 980f || portrait);
            screen.EnableInClassList("play-narrow", size.x < 820f);
        }
    }
}
