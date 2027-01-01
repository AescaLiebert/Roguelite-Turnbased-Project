using System;
using System.Collections;
using System.Collections.Generic;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FightingAllstar.Presentation.Combat
{
    public sealed partial class CoreFighterHud
    {
        private sealed class SidePassiveViewEntry
        {
            public string Key;
            public GameObject Root;
            public RectTransform Rect;
            public Image FrameImage;
            public Image BadgeFillImage;
            public Image IconImage;
            public TMP_Text AmountText;
            public CanvasGroup Opacity;
            public int LastAmount;
            public Coroutine PulseRoutine;
        }

        private sealed class UpperPassiveBarEntry
        {
            public string Key;
            public GameObject Root;
            public RectTransform Rect;
            public RectTransform FillRect;
            public Image FillImage;
            public float CurrentRatio;
            public float TargetRatio;
        }

        private GameObject _sidePassivePanel;
        private GameObject _upperPassivePanel;
        private readonly Dictionary<string, SidePassiveViewEntry> _sidePassiveViews =
            new Dictionary<string, SidePassiveViewEntry>(StringComparer.Ordinal);
        private readonly Dictionary<string, UpperPassiveBarEntry> _upperPassiveBars =
            new Dictionary<string, UpperPassiveBarEntry>(StringComparer.Ordinal);
        private static Sprite _passiveCircleSprite;
        private static Sprite _passiveRingSprite;

        private const float SideBadgeSize = 26f;
        private const float SideEntryWidth = 54f;
        private const float UpperBarHeight = 9f;
        private const float UpperBarLerpSpeed = 12f;

        public void SetPassiveIndicators(FighterState fighter) =>
            SetPassiveIndicators(PassiveHudResolver.Build(fighter));

        public void SetPassiveIndicators(PassiveHudSnapshot snapshot)
        {
            if (_statusPanel == null && _sidePassivePanel == null && _upperPassivePanel == null)
                BindAuthoredUnitUi();

            var sideItems = snapshot?.SideIndicators;
            var upperItems = snapshot?.UpperBars;

            UpdateSidePassiveViews(sideItems);
            UpdateUpperPassiveBars(upperItems);
            ArrangeStatusPanels();
        }

        private void BindPassivePanels(Transform unitUi)
        {
            BindUpperPassivePanel(unitUi);
            BindSidePassivePanel(unitUi);
        }

        private void BindUpperPassivePanel(Transform unitUi)
        {
            if (_upperPassivePanel != null) return;
            var authored = FindChildDirectOrRecursive(unitUi, "UpperPassivePanel");
            if (authored != null)
            {
                _upperPassivePanel = authored.gameObject;
                EnsureUpperPanelLayout(_upperPassivePanel);
                return;
            }
            if (_statusPanel == null) return;

            _upperPassivePanel = new GameObject("UpperPassivePanel", typeof(RectTransform),
                typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            _upperPassivePanel.layer = _statusPanel.layer;
            _upperPassivePanel.transform.SetParent(_statusPanel.transform.parent, false);
            var ordinary = (RectTransform)_statusPanel.transform;
            var rect = (RectTransform)_upperPassivePanel.transform;
            rect.anchorMin = ordinary.anchorMin;
            rect.anchorMax = ordinary.anchorMax;
            rect.pivot = ordinary.pivot;
            rect.anchoredPosition = _statusPanelBasePosition;
            rect.sizeDelta = new Vector2(ordinary.sizeDelta.x > 1f ? ordinary.sizeDelta.x : 193.18f, 0f);
            EnsureUpperPanelLayout(_upperPassivePanel);
            _upperPassivePanel.SetActive(false);
        }

        private static void EnsureUpperPanelLayout(GameObject panel)
        {
            var layout = panel.GetComponent<VerticalLayoutGroup>();
            if (layout == null) layout = panel.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(4, 4, 0, 2);
            layout.spacing = 2f;
            layout.childAlignment = TextAnchor.LowerCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var fitter = panel.GetComponent<ContentSizeFitter>();
            if (fitter == null) fitter = panel.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        private void BindSidePassivePanel(Transform unitUi)
        {
            if (_sidePassivePanel != null) return;
            var authored = FindChildDirectOrRecursive(unitUi, "SidePassivePanel");
            if (authored != null)
            {
                _sidePassivePanel = authored.gameObject;
                EnsureSidePanelLayout(_sidePassivePanel);
                return;
            }
            if (unitUi == null) return;

            _sidePassivePanel = new GameObject("SidePassivePanel", typeof(RectTransform),
                typeof(VerticalLayoutGroup), typeof(ContentSizeFitter), typeof(LayoutElement));
            _sidePassivePanel.layer = unitUi.gameObject.layer;
            _sidePassivePanel.transform.SetParent(unitUi, false);
            var rect = (RectTransform)_sidePassivePanel.transform;
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(10f, 14f);
            rect.sizeDelta = new Vector2(SideEntryWidth, 0f);
            EnsureSidePanelLayout(_sidePassivePanel);
            _sidePassivePanel.SetActive(false);
        }

        private static void EnsureSidePanelLayout(GameObject panel)
        {
            var le = panel.GetComponent<LayoutElement>();
            if (le == null) le = panel.AddComponent<LayoutElement>();
            le.ignoreLayout = true;

            var layout = panel.GetComponent<VerticalLayoutGroup>();
            if (layout == null) layout = panel.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(0, 0, 0, 0);
            layout.spacing = 4f;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            var fitter = panel.GetComponent<ContentSizeFitter>();
            if (fitter == null) fitter = panel.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        private void UpdateSidePassiveViews(IReadOnlyList<PassiveSideIndicator> items)
        {
            if (_sidePassivePanel == null) return;
            if (items == null || items.Count == 0)
            {
                ClearSidePassiveViews();
                _sidePassivePanel.SetActive(false);
                return;
            }

            if (!_sidePassivePanel.activeSelf) _sidePassivePanel.SetActive(true);
            var activeKeys = new HashSet<string>(StringComparer.Ordinal);

            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item == null || string.IsNullOrEmpty(item.Key)) continue;
                activeKeys.Add(item.Key);

                var created = false;
                if (!_sidePassiveViews.TryGetValue(item.Key, out var entry) || entry?.Root == null)
                {
                    entry = CreateSidePassiveEntry(item);
                    _sidePassiveViews[item.Key] = entry;
                    created = true;
                }

                ApplySidePassiveState(entry, item, animateChange: !created && isActiveAndEnabled);
                entry.Root.transform.SetSiblingIndex(i);
            }

            var toRemove = new List<string>();
            foreach (var kv in _sidePassiveViews)
                if (!activeKeys.Contains(kv.Key)) toRemove.Add(kv.Key);
            foreach (var key in toRemove)
            {
                var dead = _sidePassiveViews[key];
                _sidePassiveViews.Remove(key);
                if (dead?.PulseRoutine != null) StopCoroutine(dead.PulseRoutine);
                if (dead?.Root != null)
                {
                    if (Application.isPlaying) Destroy(dead.Root);
                    else DestroyImmediate(dead.Root);
                }
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)_sidePassivePanel.transform);
        }

        private SidePassiveViewEntry CreateSidePassiveEntry(PassiveSideIndicator item)
        {
            var root = new GameObject("SidePassive_" + item.Key, typeof(RectTransform), typeof(CanvasGroup));
            root.layer = _sidePassivePanel.layer;
            root.transform.SetParent(_sidePassivePanel.transform, false);
            var rootRect = (RectTransform)root.transform;
            rootRect.sizeDelta = new Vector2(SideEntryWidth, SideBadgeSize);
            rootRect.localScale = Vector3.one;

            var badgeGo = new GameObject("Badge", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            badgeGo.layer = root.layer;
            badgeGo.transform.SetParent(root.transform, false);
            var badgeRect = (RectTransform)badgeGo.transform;
            badgeRect.anchorMin = new Vector2(0f, 0.5f);
            badgeRect.anchorMax = new Vector2(0f, 0.5f);
            badgeRect.pivot = new Vector2(0f, 0.5f);
            badgeRect.anchoredPosition = Vector2.zero;
            badgeRect.sizeDelta = new Vector2(SideBadgeSize, SideBadgeSize);
            var frameImg = badgeGo.GetComponent<Image>();
            frameImg.sprite = PassiveCircleSprite();
            frameImg.color = new Color(0.06f, 0.08f, 0.12f, 0.96f);
            frameImg.raycastTarget = false;

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            fillGo.layer = root.layer;
            fillGo.transform.SetParent(badgeGo.transform, false);
            var fillRect = (RectTransform)fillGo.transform;
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = new Vector2(2f, 2f);
            fillRect.offsetMax = new Vector2(-2f, -2f);
            var fillImg = fillGo.GetComponent<Image>();
            fillImg.sprite = PassiveCircleSprite();
            fillImg.raycastTarget = false;

            var ringGo = new GameObject("Rim", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            ringGo.layer = root.layer;
            ringGo.transform.SetParent(badgeGo.transform, false);
            var ringRect = (RectTransform)ringGo.transform;
            ringRect.anchorMin = Vector2.zero;
            ringRect.anchorMax = Vector2.one;
            ringRect.offsetMin = Vector2.zero;
            ringRect.offsetMax = Vector2.zero;
            var ringImg = ringGo.GetComponent<Image>();
            ringImg.sprite = PassiveRingSprite();
            ringImg.color = new Color(1f, 1f, 1f, 0.35f);
            ringImg.raycastTarget = false;

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            iconGo.layer = root.layer;
            iconGo.transform.SetParent(badgeGo.transform, false);
            var iconRect = (RectTransform)iconGo.transform;
            iconRect.anchorMin = Vector2.zero;
            iconRect.anchorMax = Vector2.one;
            iconRect.offsetMin = new Vector2(4f, 4f);
            iconRect.offsetMax = new Vector2(-4f, -4f);
            var iconImg = iconGo.GetComponent<Image>();
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            var labelGo = new GameObject("Amount", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            labelGo.layer = root.layer;
            labelGo.transform.SetParent(root.transform, false);
            var labelRect = (RectTransform)labelGo.transform;
            labelRect.anchorMin = new Vector2(0f, 0f);
            labelRect.anchorMax = new Vector2(1f, 1f);
            labelRect.offsetMin = new Vector2(SideBadgeSize + 2f, -2f);
            labelRect.offsetMax = new Vector2(0f, 2f);
            var amountText = labelGo.GetComponent<TextMeshProUGUI>();
            if (levelText != null && levelText.font != null) amountText.font = levelText.font;
            amountText.fontSize = 18f;
            amountText.fontStyle = FontStyles.Bold;
            amountText.alignment = TextAlignmentOptions.MidlineLeft;
            amountText.textWrappingMode = TextWrappingModes.NoWrap;
            amountText.overflowMode = TextOverflowModes.Overflow;
            amountText.color = Color.white;
            amountText.outlineWidth = 0.25f;
            amountText.outlineColor = new Color32(10, 14, 22, 240);
            amountText.raycastTarget = false;

            return new SidePassiveViewEntry
            {
                Key = item.Key,
                Root = root,
                Rect = rootRect,
                FrameImage = frameImg,
                BadgeFillImage = fillImg,
                IconImage = iconImg,
                AmountText = amountText,
                Opacity = root.GetComponent<CanvasGroup>(),
                LastAmount = item.Amount
            };
        }

        private void ApplySidePassiveState(SidePassiveViewEntry entry, PassiveSideIndicator item, bool animateChange)
        {
            var accent = ParseHexColor(item.ColorHex, new Color(0.55f, 0.62f, 0.72f, 1f));
            if (entry.BadgeFillImage != null) entry.BadgeFillImage.color = accent;

            if (entry.IconImage != null)
            {
                Sprite sprite = null;
                if (!string.IsNullOrEmpty(item.IconKey)) sprite = LoadSpriteByName(item.IconKey);
                if (sprite == null && !string.IsNullOrEmpty(item.RecipeId))
                    sprite = ResolveStatusSprite(item.RecipeId, StatusPolarity.Buff);
                entry.IconImage.sprite = sprite;
                entry.IconImage.enabled = sprite != null;
                entry.IconImage.color = Color.white;
            }

            if (entry.AmountText != null)
            {
                entry.AmountText.gameObject.SetActive(item.ShowAmountLabel);
                entry.AmountText.text = item.Amount.ToString();
                entry.AmountText.color = item.Amount > 1
                    ? Color.Lerp(Color.white, accent, 0.35f)
                    : Color.white;
            }

            if (entry.Opacity != null)
                entry.Opacity.alpha = item.Amount <= 0 && item.ShowWhenZero ? 0.38f : 1f;

            if (animateChange && item.Amount != entry.LastAmount)
            {
                if (entry.PulseRoutine != null) StopCoroutine(entry.PulseRoutine);
                entry.PulseRoutine = StartCoroutine(AnimateSidePassivePulse(entry, item.Amount > entry.LastAmount));
            }
            entry.LastAmount = item.Amount;
        }

        private IEnumerator AnimateSidePassivePulse(SidePassiveViewEntry entry, bool increased)
        {
            if (entry?.Rect == null) yield break;
            var peak = increased ? 1.32f : 0.88f;
            const float duration = 0.22f;
            var elapsed = 0f;
            while (elapsed < duration && entry.Root != null)
            {
                elapsed += Time.unscaledDeltaTime;
                var t = Mathf.Clamp01(elapsed / duration);
                var wave = Mathf.Sin(t * Mathf.PI);
                entry.Rect.localScale = Vector3.one * Mathf.Lerp(1f, peak, wave);
                yield return null;
            }
            if (entry.Rect != null) entry.Rect.localScale = Vector3.one;
            entry.PulseRoutine = null;
        }

        private void UpdateUpperPassiveBars(IReadOnlyList<PassiveUpperBarIndicator> items)
        {
            if (_upperPassivePanel == null) return;
            if (items == null || items.Count == 0)
            {
                ClearUpperPassiveBars();
                _upperPassivePanel.SetActive(false);
                return;
            }

            if (!_upperPassivePanel.activeSelf) _upperPassivePanel.SetActive(true);
            var activeKeys = new HashSet<string>(StringComparer.Ordinal);

            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item == null || string.IsNullOrEmpty(item.Key)) continue;
                activeKeys.Add(item.Key);

                var created = false;
                if (!_upperPassiveBars.TryGetValue(item.Key, out var entry) || entry?.Root == null)
                {
                    entry = CreateUpperPassiveBarEntry(item);
                    _upperPassiveBars[item.Key] = entry;
                    created = true;
                }

                var fillColor = ParseHexColor(item.ColorHex, new Color(0.882f, 0.114f, 0.282f, 1f));
                if (entry.FillImage != null) entry.FillImage.color = fillColor;
                entry.TargetRatio = Mathf.Clamp01(item.Ratio);
                if (created || !isActiveAndEnabled)
                {
                    entry.CurrentRatio = entry.TargetRatio;
                    ApplyUpperBarFill(entry);
                }
                entry.Root.transform.SetSiblingIndex(i);
            }

            var toRemove = new List<string>();
            foreach (var kv in _upperPassiveBars)
                if (!activeKeys.Contains(kv.Key)) toRemove.Add(kv.Key);
            foreach (var key in toRemove)
            {
                var dead = _upperPassiveBars[key];
                _upperPassiveBars.Remove(key);
                if (dead?.Root != null)
                {
                    if (Application.isPlaying) Destroy(dead.Root);
                    else DestroyImmediate(dead.Root);
                }
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)_upperPassivePanel.transform);
        }

        private UpperPassiveBarEntry CreateUpperPassiveBarEntry(PassiveUpperBarIndicator item)
        {
            var root = new GameObject("UpperPassiveBar_" + item.Key, typeof(RectTransform),
                typeof(CanvasRenderer), typeof(Image), typeof(LayoutElement));
            root.layer = _upperPassivePanel.layer;
            root.transform.SetParent(_upperPassivePanel.transform, false);
            var rootRect = (RectTransform)root.transform;
            rootRect.sizeDelta = new Vector2(0f, UpperBarHeight);
            rootRect.localScale = Vector3.one;

            var le = root.GetComponent<LayoutElement>();
            le.minHeight = UpperBarHeight;
            le.preferredHeight = UpperBarHeight;

            var frame = root.GetComponent<Image>();
            frame.color = new Color(0.06f, 0.08f, 0.11f, 0.96f);
            frame.raycastTarget = false;

            var trackGo = new GameObject("Track", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            trackGo.layer = root.layer;
            trackGo.transform.SetParent(root.transform, false);
            var trackRect = (RectTransform)trackGo.transform;
            trackRect.anchorMin = Vector2.zero;
            trackRect.anchorMax = Vector2.one;
            trackRect.offsetMin = new Vector2(1.5f, 1.5f);
            trackRect.offsetMax = new Vector2(-1.5f, -1.5f);
            var trackImg = trackGo.GetComponent<Image>();
            trackImg.color = new Color(0.15f, 0.17f, 0.21f, 0.95f);
            trackImg.raycastTarget = false;

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            fillGo.layer = root.layer;
            fillGo.transform.SetParent(trackGo.transform, false);
            var fillRect = (RectTransform)fillGo.transform;
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = new Vector2(Mathf.Clamp01(item.Ratio), 1f);
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            var fillImg = fillGo.GetComponent<Image>();
            fillImg.color = ParseHexColor(item.ColorHex, new Color(0.882f, 0.114f, 0.282f, 1f));
            fillImg.raycastTarget = false;

            var sheenGo = new GameObject("Sheen", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            sheenGo.layer = root.layer;
            sheenGo.transform.SetParent(fillGo.transform, false);
            var sheenRect = (RectTransform)sheenGo.transform;
            sheenRect.anchorMin = new Vector2(0f, 0.55f);
            sheenRect.anchorMax = new Vector2(1f, 1f);
            sheenRect.offsetMin = Vector2.zero;
            sheenRect.offsetMax = Vector2.zero;
            var sheenImg = sheenGo.GetComponent<Image>();
            sheenImg.color = new Color(1f, 1f, 1f, 0.26f);
            sheenImg.raycastTarget = false;

            return new UpperPassiveBarEntry
            {
                Key = item.Key,
                Root = root,
                Rect = rootRect,
                FillRect = fillRect,
                FillImage = fillImg,
                CurrentRatio = Mathf.Clamp01(item.Ratio),
                TargetRatio = Mathf.Clamp01(item.Ratio)
            };
        }

        private void UpdatePassiveBarAnimation()
        {
            if (_upperPassiveBars.Count == 0) return;
            var step = Time.unscaledDeltaTime * UpperBarLerpSpeed;
            foreach (var entry in _upperPassiveBars.Values)
            {
                if (entry?.FillRect == null) continue;
                if (Mathf.Approximately(entry.CurrentRatio, entry.TargetRatio)) continue;
                entry.CurrentRatio = Mathf.MoveTowards(entry.CurrentRatio, entry.TargetRatio,
                    Mathf.Max(step, Mathf.Abs(entry.TargetRatio - entry.CurrentRatio) * Mathf.Clamp01(step)));
                ApplyUpperBarFill(entry);
            }
        }

        private static void ApplyUpperBarFill(UpperPassiveBarEntry entry)
        {
            if (entry?.FillRect == null) return;
            entry.FillRect.anchorMax = new Vector2(Mathf.Clamp01(entry.CurrentRatio), 1f);
        }

        private void CleanupPassivePanelsOnDisable()
        {
            foreach (var entry in _sidePassiveViews.Values)
            {
                if (entry?.PulseRoutine != null)
                {
                    StopCoroutine(entry.PulseRoutine);
                    entry.PulseRoutine = null;
                }
                if (entry?.Rect != null) entry.Rect.localScale = Vector3.one;
            }
        }

        private void ClearSidePassiveViews()
        {
            foreach (var entry in _sidePassiveViews.Values)
            {
                if (entry?.PulseRoutine != null) StopCoroutine(entry.PulseRoutine);
                if (entry?.Root != null)
                {
                    if (Application.isPlaying) Destroy(entry.Root);
                    else DestroyImmediate(entry.Root);
                }
            }
            _sidePassiveViews.Clear();
        }

        private void ClearUpperPassiveBars()
        {
            foreach (var entry in _upperPassiveBars.Values)
            {
                if (entry?.Root != null)
                {
                    if (Application.isPlaying) Destroy(entry.Root);
                    else DestroyImmediate(entry.Root);
                }
            }
            _upperPassiveBars.Clear();
        }

        private static Color ParseHexColor(string hex, Color fallback)
        {
            if (!string.IsNullOrWhiteSpace(hex) && ColorUtility.TryParseHtmlString(hex, out var parsed))
                return parsed;
            return fallback;
        }

        private static Sprite PassiveCircleSprite()
        {
            if (_passiveCircleSprite != null) return _passiveCircleSprite;
            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "PassiveBadgeCircle",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color[size * size];
            var center = (size - 1) * 0.5f;
            var radius = size * 0.48f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var d = Vector2.Distance(new Vector2(x, y), new Vector2(center, center));
                    var alpha = Mathf.Clamp01((radius - d) * 1.4f + 0.5f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            _passiveCircleSprite = Sprite.Create(tex, new Rect(0, 0, size, size), Vector2.one * 0.5f);
            _passiveCircleSprite.hideFlags = HideFlags.HideAndDontSave;
            return _passiveCircleSprite;
        }

        private static Sprite PassiveRingSprite()
        {
            if (_passiveRingSprite != null) return _passiveRingSprite;
            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "PassiveBadgeRing",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color[size * size];
            var center = (size - 1) * 0.5f;
            var outer = size * 0.48f;
            var inner = size * 0.39f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var d = Vector2.Distance(new Vector2(x, y), new Vector2(center, center));
                    var aOuter = Mathf.Clamp01((outer - d) * 1.4f + 0.5f);
                    var aInner = Mathf.Clamp01((d - inner) * 1.4f + 0.5f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, aOuter * aInner);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            _passiveRingSprite = Sprite.Create(tex, new Rect(0, 0, size, size), Vector2.one * 0.5f);
            _passiveRingSprite.hideFlags = HideFlags.HideAndDontSave;
            return _passiveRingSprite;
        }
    }
}
