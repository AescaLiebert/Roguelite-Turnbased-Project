using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Navigation
{
    /// <summary>One interruptible timeline for inspector navigation, using unscaled time.</summary>
    internal sealed class CharacterHubMotion
    {
        private readonly VisualElement _panel, _page, _portrait, _wipe;
        private readonly Image _shadow, _cutout;
        private Action _finish;
        private Action<int, Action<float>> _timeline;

        public CharacterHubMotion(VisualElement panel)
        {
            _panel = panel;
            if (Application.isPlaying)
                _timeline = (duration, frame) => ScreenMotion.Animate(panel, duration, frame);
            _page = panel.Q(className: "hub-page");
            _portrait = panel.Q("hub-portrait");
            _wipe = panel.Q("hub-wipe");
            _shadow = panel.Q<Image>("hub-shadow");
            _cutout = panel.Q<Image>("hub-cutout");
        }

        // Commit pending navigation before a new tap computes its destination.
        public void Finish() => _finish?.Invoke();

        private void Play(int duration, Action<float> sample, Action done = null)
        {
            if (_timeline == null || _panel.panel == null)
            {
                sample(1);
                done?.Invoke();
                return;
            }

            Action finish = () =>
            {
                _finish = null;
                sample(1);
                done?.Invoke();
            };
            _finish = finish;
            sample(0);
            _timeline(duration, t =>
            {
                if (_finish != finish) return;
                if (t >= 1) finish();
                else sample(t);
            });
        }

        private List<VisualElement> Blocks(string tab)
        {
            var blocks = new List<VisualElement>(_panel.Q("hub-page-" + tab).Children());
            if (tab == "artifacts") blocks.Add(_panel.Q("artifact-character-stage"));
            return blocks;
        }

        private static void Offset(VisualElement element, float x, float y, float opacity)
        {
            element.style.translate = new Translate(x, y);
            element.style.opacity = opacity;
        }

        private static void Cascade(List<VisualElement> blocks, float progress, int direction, bool entering)
        {
            for (var i = 0; i < blocks.Count; i++)
            {
                float delay = .30f * i / Mathf.Max(1, blocks.Count - 1);
                float t = Mathf.Clamp01((progress - delay) / .70f);
                float visible = entering ? ScreenMotion.EaseOut(t) : 1f - t * t;
                var shift = (1f - visible) * direction * (entering ? 1 : -1);
                Offset(blocks[i], shift * 70, shift * 34, visible);
            }
        }

        public void Switch(string from, int direction, bool changeFighter, Func<string> swap)
        {
            var blocks = Blocks(from);
            bool swapped = false;
            const float cut = .34f;
            Play(changeFighter ? 430 : 360, t =>
            {
                if (!swapped && t >= cut)
                {
                    foreach (var block in blocks) Offset(block, 0, 0, 1);
                    swapped = true;
                    blocks = Blocks(swap());
                }
                float progress = swapped ? (t - cut) / (1 - cut) : t / cut;
                Cascade(blocks, progress, direction, swapped);
                if (!changeFighter) return;
                var alpha = swapped ? ScreenMotion.EaseOut(progress) : 1 - progress * progress;
                Offset(_portrait, direction * (swapped ? 180 : -130) * (1 - alpha), 0, alpha);
            });
        }

        public void Reveal(VisualElement inventory, string tab, Color accent, bool entering, Action done = null)
        {
            var blocks = Blocks(tab);
            var bands = _wipe.Query(className: "hub-band").ToList();
            int direction = entering ? 1 : -1;
            _wipe.style.display = DisplayStyle.Flex;
            if (!entering) CharacterInventoryView.RefreshIfDirty(inventory);
            _cutout.scaleMode = ScaleMode.ScaleToFit;
            if (_shadow.image != null) _cutout.image = _shadow.image;
            else _cutout.sprite = _shadow.sprite;
            _cutout.tintColor = _shadow.tintColor;
            for (int i = 0; i < bands.Count; i++)
                bands[i].style.borderTopColor = i % 2 == 0 ? accent : new Color(.92f, .91f, .85f);
            bool crossed = false;
            Play(entering ? 770 : 570, t =>
            {
                // All five bands cover the viewport together around the midpoint.
                float width = _panel.resolvedStyle.width;
                if (!(width > 0)) width = 1920;
                for (int i = 0; i < bands.Count; i++)
                {
                    var delay = .033f * i;
                    var arrival = ScreenMotion.EaseOut((t - delay) / .29f);
                    var departure = Mathf.Clamp01((t - .51f - delay) / .31f);
                    var x = arrival - 1 + departure * departure * departure;
                    bands[i].style.translate = new Translate(direction * width * x, 0);
                }
                var appear = ScreenMotion.EaseOut((t - .12f) / .30f);
                var leave = Mathf.Clamp01((t - .54f) / .25f);
                Offset(_cutout, direction * width * (.28f * (appear - 1) + .32f * leave * leave), 0, appear * (1 - leave));
                var scale = 1.14f - .14f * appear + .08f * leave;
                _cutout.style.scale = new Scale(new Vector3(scale, scale, 1));
                if (!crossed && t >= .47f)
                {
                    crossed = true;
                    inventory.style.display = entering ? DisplayStyle.None : DisplayStyle.Flex;
                }
                _page.style.opacity = crossed == entering ? 1 : 0;
                var progress = entering ? Mathf.Clamp01((t - .62f) / .38f) : Mathf.Clamp01(t / .38f);
                Cascade(blocks, progress, direction, entering);
                var visible = entering ? ScreenMotion.EaseOut(progress) : 1 - progress * progress;
                Offset(_portrait, (1 - visible) * 160, 0, visible);
            }, () =>
            {
                _wipe.style.display = DisplayStyle.None;
                _cutout.image = null;
                _cutout.sprite = null;
                _page.style.opacity = 1;
                foreach (var block in blocks) Offset(block, 0, 0, 1);
                Offset(_portrait, 0, 0, 1);
                done?.Invoke();
            });
        }
    }
}
