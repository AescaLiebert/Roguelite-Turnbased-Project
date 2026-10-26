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
    /// <summary>Core adapter for the authored UnitUI prefab.</summary>
    public sealed class CoreFighterHud : MonoBehaviour
    {
        [SerializeField] private Slider healthSlider;
        [SerializeField] private Slider powerGaugeSlider;
        [SerializeField] private WorldBillboardFollower followScript;

        [Header("Team Health Colors")]
        [SerializeField] private Color opponentHealthColor = new Color32(193, 73, 232, 255);
        private Color? _authoredHealthColor;

        [Header("Level Handle & Attribute Visuals")]
        [SerializeField] private Image levelHandleFill;
        [SerializeField] private Image levelHandleBorder;
        [SerializeField] private TMP_Text levelText;
        [SerializeField] private bool tintBorderWithAttribute = false;

        [Header("8 Attribute Colors")]
        [SerializeField] private Color blueAttributeColor = new Color(0.145f, 0.388f, 0.922f, 1f);     // #2563EB Blue
        [SerializeField] private Color redAttributeColor = new Color(0.863f, 0.149f, 0.149f, 1f);      // #DC2626 Red
        [SerializeField] private Color greenAttributeColor = new Color(0.086f, 0.639f, 0.290f, 1f);    // #16A34A Green
        [SerializeField] private Color yellowAttributeColor = new Color(0.918f, 0.702f, 0.031f, 1f);   // #EAB308 Yellow
        [SerializeField] private Color purpleAttributeColor = new Color(0.659f, 0.333f, 0.969f, 1f);   // #A855F7 Purple
        [SerializeField] private Color darknessAttributeColor = new Color(0.231f, 0.110f, 0.329f, 1f); // #3B1C54 Darkness
        [SerializeField] private Color lightAttributeColor = new Color(0.996f, 0.941f, 0.541f, 1f);    // #FEF08A Light
        [SerializeField] private Color infinityAttributeColor = new Color(0.92f, 0.97f, 1f, 1f);       // White Crystal

        [Header("Status Visuals")]
        [SerializeField] private GameObject statusIconPrefab;

        private Text _levelTextFallback;
        private TMP_Text _artifactActiveText;

        private Image _powerGaugeFill;
        private Image _shieldFill;
        private Slider _shieldSlider;
        private GameObject _shieldRoot;
        private GameObject _statusPanel;
        private GameObject _statusTemplate;
        private GameObject _elementStatusPanel;
        private Vector2 _statusPanelBasePosition;
        private Vector2 _elementStatusPanelBasePosition;
        private bool _statusPanelPositionBound;
        private bool _elementStatusPanelPositionBound;

        private sealed class PGSegment
        {
            public GameObject Root;
            public RectTransform Rect;
            public Image FillImage;
            public Coroutine Routine;
            public bool IsTrue;
            public bool IsDraft;
        }

        private sealed class StatusViewEntry
        {
            public string InstanceId;
            public string RecipeId;
            public int StackIndex;
            public int StackCount;
            public GameObject Root;
            public RectTransform Rect;
            public Image IconImage;
            public TMP_Text StackText;
            public Image CooldownOverlay;
            public CanvasGroup Opacity;
            public Image ApplicationFlash;
            public RectTransform[] FeedbackParts;
            public Vector2[] FeedbackPartPositions;
            public int RemainingDuration;
            public int MaxDuration;
            public bool IsPermanent;
            public Coroutine Routine;
        }

        private readonly PGSegment[] _pgSegments = new PGSegment[5];
        private int _currentTruePG;
        private int _currentPreviewPG;
        private bool _pgInitialized;
        private Color _pgBaseColor = new Color(1f, 0.59f, 0f, 1f);
        private readonly Color _pgFlashColor = Color.white;
        private readonly Dictionary<string, StatusViewEntry> _statusViews = new Dictionary<string, StatusViewEntry>();
        private readonly Dictionary<string, StatusViewEntry> _elementStatusViews = new Dictionary<string, StatusViewEntry>();
        private readonly List<StatusViewEntry> _departingStatusViews = new List<StatusViewEntry>();
        private static readonly Dictionary<string, Sprite> _statusSpriteCache = new Dictionary<string, Sprite>();
        private static Sprite _statusSettlingLight;
        // Starting values: lean status feedback is shorter and quieter than reward reveals.
        private const float StatusEnterDuration = 0.26f;
        private const float StatusRefreshDuration = 0.22f;

        private void Awake()
        {
            if (followScript == null) followScript = GetComponent<WorldBillboardFollower>();
            BindAuthoredUnitUi();
            EnsureSegments();
        }

        public void SetPowerGaugeVisible(bool visible)
        {
            if (powerGaugeSlider != null) powerGaugeSlider.gameObject.SetActive(visible);
        }

        public void SetTeamSide(TeamSide side)
        {
            if (healthSlider == null || healthSlider.fillRect == null) return;
            var fill = healthSlider.fillRect.GetComponent<Image>();
            if (fill == null) return;
            if (!_authoredHealthColor.HasValue) _authoredHealthColor = fill.color;
            fill.color = side == TeamSide.Opponent ? opponentHealthColor : _authoredHealthColor.Value;
        }

        private void Update()
        {
            UpdateDraftFlicker();
        }

        private void OnDisable()
        {
            for (var i = 0; i < 5; i++)
            {
                if (_pgSegments[i]?.Routine != null)
                {
                    StopCoroutine(_pgSegments[i].Routine);
                    _pgSegments[i].Routine = null;
                }
            }

            foreach (var entry in AllStatusViews())
            {
                if (entry.Routine != null)
                {
                    StopCoroutine(entry.Routine);
                    entry.Routine = null;
                }
                ResetStatusFeedbackVisual(entry);
            }
            foreach (var entry in _departingStatusViews)
            {
                if (entry.Routine != null) StopCoroutine(entry.Routine);
                if (entry.Root != null) Destroy(entry.Root);
            }
            _departingStatusViews.Clear();
        }

        public void InitializeCore(Transform target, string fighterName, int currentHealth, int currentMaxHealth,
            int shield, int powerGauge) => InitializeCore(target, fighterName, currentHealth, currentMaxHealth, shield, powerGauge, null, 1);

        public void InitializeCore(Transform target, string fighterName, int currentHealth, int currentMaxHealth,
            int shield, int powerGauge, string attributeId, int level = 1)
        {
            if (followScript == null) followScript = GetComponent<WorldBillboardFollower>();
            if (followScript == null) followScript = gameObject.AddComponent<WorldBillboardFollower>();
            followScript.SetTarget(target);
            BindAuthoredUnitUi();
            EnsureSegments();
            SetCoreHealth(currentHealth, currentMaxHealth);
            SetShield(shield, currentMaxHealth);
            SetPowerGauge(powerGauge);
            if (!string.IsNullOrEmpty(attributeId)) SetAttribute(attributeId);
            if (level > 0) SetLevel(level);
        }

        public Color GetAttributeColor(string attributeId)
        {
            if (string.IsNullOrEmpty(attributeId)) return Color.white;
            var lower = attributeId.ToLowerInvariant().Replace("attribute.", string.Empty).Trim();

            if (lower.Contains("blue")) return blueAttributeColor;
            if (lower.Contains("red")) return redAttributeColor;
            if (lower.Contains("green")) return greenAttributeColor;
            if (lower.Contains("yellow") || lower.Contains("gold")) return yellowAttributeColor;
            if (lower.Contains("purple")) return purpleAttributeColor;
            if (lower.Contains("darkness") || lower.Contains("dark") || lower.Contains("shadow") || lower.Contains("void")) return darknessAttributeColor;
            if (lower.Contains("light") || lower.Contains("holy") || lower.Contains("sun")) return lightAttributeColor;
            if (lower.Contains("infinity") || lower.Contains("crystal")) return infinityAttributeColor;

            return Color.white;
        }

        public void SetAttribute(string attributeId) => SetAttributeColor(GetAttributeColor(attributeId));
        public void SetAttribute(FighterAttribute attribute) => SetAttributeColor(GetAttributeColor(attribute.ToString()));

        public void SetAttributeColor(Color color)
        {
            if (levelHandleFill != null)
            {
                levelHandleFill.color = color;
            }

            if (levelHandleBorder != null && tintBorderWithAttribute)
            {
                levelHandleBorder.color = Color.Lerp(color, Color.black, 0.45f);
            }

            if (levelText != null)
            {
                var luminance = 0.299f * color.r + 0.587f * color.g + 0.114f * color.b;
                levelText.color = luminance > 0.65f ? Color.black : Color.white;
            }
            else if (_levelTextFallback != null)
            {
                var luminance = 0.299f * color.r + 0.587f * color.g + 0.114f * color.b;
                _levelTextFallback.color = luminance > 0.65f ? Color.black : Color.white;
            }
        }

        public void SetLevel(int level)
        {
            var textVal = level > 0 ? level.ToString() : "1";
            if (levelText != null) levelText.text = textVal;
            if (_levelTextFallback != null) _levelTextFallback.text = textVal;
        }

        public void SetCoreHealth(int currentHealth, int currentMaxHealth)
        {
            if (healthSlider == null) return;
            healthSlider.minValue = 0;
            healthSlider.maxValue = Mathf.Max(1, currentMaxHealth);
            healthSlider.SetValueWithoutNotify(Mathf.Clamp(currentHealth, 0, healthSlider.maxValue));
        }

        public void SetArtifactState(FighterState fighter)
        {
            var active = ArtifactRules.ActiveSets(fighter);
            if (_artifactActiveText == null && active.Count > 0)
            {
                var label = new GameObject("Artifact Active", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
                label.transform.SetParent(healthSlider != null ? healthSlider.transform : transform, false);
                var rect = label.GetComponent<RectTransform>();
                rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1);
                rect.pivot = new Vector2(.5f, 0); rect.anchoredPosition = new Vector2(0, 7); rect.sizeDelta = new Vector2(230, 30);
                _artifactActiveText = label.GetComponent<TextMeshProUGUI>();
                if (levelText != null && levelText.font != null) _artifactActiveText.font = levelText.font;
                _artifactActiveText.fontSize = 14; _artifactActiveText.color = new Color(1, .84f, .5f);
                _artifactActiveText.alignment = TextAlignmentOptions.Center; _artifactActiveText.raycastTarget = false;
            }
            if (_artifactActiveText == null) return;
            _artifactActiveText.gameObject.SetActive(active.Count > 0);
            if (active.Count > 0) _artifactActiveText.text = "Artifact Active · " + string.Join(" / ", active);
        }

        public void SetPowerGauge(int powerGauge) => SetPowerGauge(powerGauge, -1);

        public void SetPowerGaugeRemainder(int remainderBp)
        {
            EnsureSegments();
            foreach (var segment in _pgSegments)
                if (segment?.FillImage != null) { segment.FillImage.type = Image.Type.Filled; segment.FillImage.fillMethod = Image.FillMethod.Horizontal; segment.FillImage.fillAmount = 1; }
            if (remainderBp <= 0 || _currentPreviewPG >= 5) return;
            var partial = _pgSegments[_currentPreviewPG];
            if (partial == null) return;
            if (partial.Routine != null) StopCoroutine(partial.Routine);
            partial.Routine = null;
            partial.Root.SetActive(true);
            partial.Rect.localScale = Vector3.one;
            partial.FillImage.fillAmount = Mathf.Clamp01(remainderBp / 10000f);
            partial.FillImage.color = _pgBaseColor;
        }

        public void SetPowerGauge(int truePowerGauge, int previewPowerGauge)
        {
            truePowerGauge = Mathf.Clamp(truePowerGauge, 0, 5);
            var effectivePreview = previewPowerGauge >= 0 ? Mathf.Clamp(previewPowerGauge, 0, 5) : truePowerGauge;

            if (powerGaugeSlider != null)
            {
                powerGaugeSlider.minValue = 0;
                powerGaugeSlider.maxValue = 5;
                powerGaugeSlider.wholeNumbers = true;
                powerGaugeSlider.SetValueWithoutNotify(0);
                powerGaugeSlider.SetValueWithoutNotify(effectivePreview);
            }

            EnsureSegments();

            // Opening/cinematic HUDs can be hidden while playback updates their gauge.
            if (!_pgInitialized || !isActiveAndEnabled)
            {
                _pgInitialized = true;
                _currentTruePG = truePowerGauge;
                _currentPreviewPG = effectivePreview;
                ApplyImmediateVisuals(truePowerGauge, effectivePreview);
                return;
            }

            var oldTrue = _currentTruePG;
            _currentTruePG = truePowerGauge;
            _currentPreviewPG = effectivePreview;

            // Handle True PG gains (Enter animation: flash white, scale down a bit)
            if (truePowerGauge > oldTrue)
            {
                for (var i = oldTrue; i < truePowerGauge; i++)
                {
                    var seg = _pgSegments[i];
                    if (seg == null) continue;
                    if (seg.Routine != null) StopCoroutine(seg.Routine);
                    seg.Routine = StartCoroutine(AnimateEnter(seg));
                }
            }
            // Handle True PG losses (Exit animation: slowly scale up a bit, flash white, remove)
            else if (truePowerGauge < oldTrue)
            {
                for (var i = truePowerGauge; i < oldTrue; i++)
                {
                    var seg = _pgSegments[i];
                    if (seg == null) continue;
                    if (seg.Routine != null) StopCoroutine(seg.Routine);
                    seg.Routine = StartCoroutine(AnimateExit(seg));
                }
            }

            // Existing True PG segments below min(oldTrue, truePowerGauge) that aren't animating
            for (var i = 0; i < Mathf.Min(oldTrue, truePowerGauge); i++)
            {
                var seg = _pgSegments[i];
                if (seg == null || seg.Routine != null) continue;
                seg.IsTrue = true;
                seg.IsDraft = false;
                seg.Root.SetActive(true);
                seg.Rect.localScale = Vector3.one;
                seg.FillImage.color = _pgBaseColor;
            }

            // Handle draft preview segments (slowly flicker in draft state)
            if (effectivePreview > truePowerGauge)
            {
                for (var i = truePowerGauge; i < effectivePreview; i++)
                {
                    var seg = _pgSegments[i];
                    if (seg == null) continue;
                    if (seg.Routine != null)
                    {
                        StopCoroutine(seg.Routine);
                        seg.Routine = null;
                    }
                    seg.IsTrue = false;
                    seg.IsDraft = true;
                    seg.Root.SetActive(true);
                    seg.Rect.localScale = Vector3.one;
                }
            }
            else if (effectivePreview < truePowerGauge)
            {
                for (var i = effectivePreview; i < truePowerGauge; i++)
                {
                    var seg = _pgSegments[i];
                    if (seg == null || seg.Routine != null) continue;
                    seg.IsDraft = true;
                }
            }

            // Inactive segments (above max of true and preview, not currently animating exit)
            var highestActive = Mathf.Max(truePowerGauge, effectivePreview);
            for (var i = highestActive; i < 5; i++)
            {
                var seg = _pgSegments[i];
                if (seg == null || seg.Routine != null) continue;
                seg.IsTrue = false;
                seg.IsDraft = false;
                seg.Root.SetActive(false);
            }
        }

        private void UpdateDraftFlicker()
        {
            var hasDraft = false;
            for (var i = 0; i < 5; i++)
            {
                var s = _pgSegments[i];
                if (s != null && s.IsDraft)
                {
                    hasDraft = true;
                    break;
                }
            }
            if (!hasDraft) return;

            var wave = (Mathf.Sin(Time.unscaledTime * 4.0f) + 1f) * 0.5f;
            var alpha = Mathf.Lerp(0.05f, 0.95f, wave);
            var tint = Color.Lerp(_pgBaseColor, new Color(1f, 0.95f, 0.8f, 1f), 0.25f);
            var draftColor = new Color(tint.r, tint.g, tint.b, alpha);

            for (var i = 0; i < 5; i++)
            {
                var s = _pgSegments[i];
                if (s != null && s.IsDraft && s.FillImage != null && s.Routine == null)
                {
                    s.FillImage.color = draftColor;
                }
            }
        }

        private IEnumerator AnimateEnter(PGSegment seg)
        {
            seg.IsTrue = true;
            seg.IsDraft = false;
            seg.Root.SetActive(true);
            seg.Root.transform.SetAsLastSibling();
            seg.Rect.localScale = Vector3.one * 1.35f;
            seg.FillImage.color = _pgFlashColor;

            var duration = 0.30f;
            var elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                var t = Mathf.Clamp01(elapsed / duration);

                var easeOut = Mathf.Sin(t * Mathf.PI * 0.5f);
                var scale = Mathf.Lerp(1.35f, 1f, easeOut);
                seg.Rect.localScale = Vector3.one * scale;

                Color color;
                if (t < 0.25f)
                {
                    color = _pgFlashColor;
                }
                else
                {
                    var colorT = (t - 0.25f) / 0.75f;
                    color = Color.Lerp(_pgFlashColor, _pgBaseColor, colorT);
                }
                seg.FillImage.color = color;

                yield return null;
            }

            seg.Rect.localScale = Vector3.one;
            seg.FillImage.color = _pgBaseColor;
            seg.Routine = null;
        }

        private IEnumerator AnimateExit(PGSegment seg)
        {
            seg.IsTrue = false;
            seg.IsDraft = false;
            seg.Root.SetActive(true);
            seg.Root.transform.SetAsLastSibling();

            var duration = 0.40f;
            var elapsed = 0f;
            var startColor = seg.FillImage.color;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                var t = Mathf.Clamp01(elapsed / duration);

                var scale = Mathf.Lerp(1f, 1.35f, t);
                seg.Rect.localScale = Vector3.one * scale;

                Color color;
                if (t < 0.35f)
                {
                    color = Color.Lerp(startColor, _pgFlashColor, t / 0.35f);
                }
                else
                {
                    var fadeT = (t - 0.35f) / 0.65f;
                    color = new Color(_pgFlashColor.r, _pgFlashColor.g, _pgFlashColor.b, 1f - fadeT);
                }
                seg.FillImage.color = color;

                yield return null;
            }

            seg.Rect.localScale = Vector3.one;
            seg.Root.SetActive(false);
            seg.Routine = null;
        }

        private void ApplyImmediateVisuals(int truePG, int previewPG)
        {
            for (var i = 0; i < 5; i++)
            {
                var seg = _pgSegments[i];
                if (seg == null) continue;
                if (seg.Routine != null)
                {
                    StopCoroutine(seg.Routine);
                    seg.Routine = null;
                }
                seg.Rect.localScale = Vector3.one;
                if (i < truePG)
                {
                    seg.IsTrue = true;
                    seg.IsDraft = false;
                    seg.Root.SetActive(true);
                    seg.FillImage.color = _pgBaseColor;
                }
                else if (i < previewPG)
                {
                    seg.IsTrue = false;
                    seg.IsDraft = true;
                    seg.Root.SetActive(true);
                    seg.FillImage.color = _pgBaseColor;
                }
                else
                {
                    seg.IsTrue = false;
                    seg.IsDraft = false;
                    seg.Root.SetActive(false);
                }
            }
        }

        private void EnsureSegments()
        {
            if (_pgSegments[0] != null) return;
            if (powerGaugeSlider == null && _powerGaugeFill == null) return;

            var parent = _powerGaugeFill != null ? _powerGaugeFill.transform.parent : powerGaugeSlider?.transform;
            if (parent == null) return;

            if (_powerGaugeFill != null)
            {
                _pgBaseColor = _powerGaugeFill.color;
                _powerGaugeFill.enabled = false;
            }

            for (var i = 0; i < 5; i++)
            {
                var segName = $"PGSegment_{i}";
                var existing = parent.Find(segName);
                GameObject segGo;
                if (existing != null)
                {
                    segGo = existing.gameObject;
                }
                else
                {
                    segGo = new GameObject(segName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                    segGo.transform.SetParent(parent, false);
                }

                var rect = segGo.GetComponent<RectTransform>();
                rect.anchorMin = new Vector2(i / 5f, 0f);
                rect.anchorMax = new Vector2((i + 1) / 5f, 1f);
                rect.offsetMin = new Vector2(1.5f, 0.5f);
                rect.offsetMax = new Vector2(-1.5f, -0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.localScale = Vector3.one;

                var img = segGo.GetComponent<Image>();
                if (_powerGaugeFill != null)
                {
                    img.sprite = _powerGaugeFill.sprite;
                    img.material = _powerGaugeFill.material;
                }
                img.type = Image.Type.Simple;
                img.color = _pgBaseColor;
                img.raycastTarget = false;

                _pgSegments[i] = new PGSegment
                {
                    Root = segGo,
                    Rect = rect,
                    FillImage = img,
                    IsTrue = false,
                    IsDraft = false
                };
                segGo.SetActive(false);
            }
        }

        public void SetShield(int shield, int currentMaxHealth)
        {
            if (_shieldRoot != null) _shieldRoot.SetActive(shield > 0);
            var safeMaximum = Mathf.Max(1, currentMaxHealth);
            if (_shieldSlider != null)
            {
                _shieldSlider.minValue = 0;
                _shieldSlider.maxValue = safeMaximum;
                _shieldSlider.SetValueWithoutNotify(Mathf.Clamp(shield, 0, safeMaximum));
            }
            if (_shieldFill == null) return;
            _shieldFill.fillAmount = Mathf.Clamp01(shield / (float)safeMaximum);
        }

        public static List<StatusInstance> DisplayStatuses(FighterState fighter)
        {
            return fighter.Statuses.Instances.ConvertAll(s => s.Clone());
        }

        public void SetStatuses(IReadOnlyList<StatusInstance> statuses)
        {
            if (_statusPanel == null && _statusTemplate == null)
            {
                BindAuthoredUnitUi();
            }
            if (_statusPanel == null && _statusTemplate == null) return;
            SetStatusViews(statuses, _statusPanel, _statusViews, false);
            ArrangeStatusPanels();
        }

        public void SetElementStatuses(IReadOnlyList<ElementStatusInstance> elements,
            IReadOnlyList<ElementalReactionStatusInstance> reactions = null)
        {
            if (_elementStatusPanel == null) BindAuthoredUnitUi();
            if (_elementStatusPanel == null) return;
            var display = new List<StatusInstance>();
            if (elements != null)
                foreach (var element in elements)
                    if (element != null && element.RemainingDuration > 0)
                        display.Add(element.ToDisplayStatus());
            if (reactions != null)
                foreach (var reaction in reactions)
                    if (reaction != null && reaction.RemainingDuration > 0)
                        display.Add(reaction.ToDisplayStatus());
            SetStatusViews(display, _elementStatusPanel, _elementStatusViews, true);
            ArrangeStatusPanels();
        }

        private IEnumerable<StatusViewEntry> AllStatusViews()
        {
            foreach (var entry in _statusViews.Values) yield return entry;
            foreach (var entry in _elementStatusViews.Values) yield return entry;
        }

        private void BindElementStatusPanel(Transform unitUi)
        {
            if (_statusPanel != null && !_statusPanelPositionBound)
            {
                _statusPanelBasePosition = ((RectTransform)_statusPanel.transform).anchoredPosition;
                _statusPanelPositionBound = true;
            }
            if (_elementStatusPanel != null) return;
            var authored = FindChildDirectOrRecursive(unitUi, "ElementStatusPanel");
            if (authored != null)
            {
                _elementStatusPanel = authored.gameObject;
                _elementStatusPanelBasePosition = ((RectTransform)authored).anchoredPosition;
                _elementStatusPanelPositionBound = true;
                return;
            }
            // Older HUD prefabs receive the same independent row as CharacterStatUI.
            if (_statusPanel == null || !Application.isPlaying) return;
            _elementStatusPanel = new GameObject("ElementStatusPanel", typeof(RectTransform),
                typeof(GridLayoutGroup), typeof(ContentSizeFitter));
            _elementStatusPanel.layer = _statusPanel.layer;
            _elementStatusPanel.transform.SetParent(_statusPanel.transform.parent, false);
            var ordinary = (RectTransform)_statusPanel.transform;
            var rect = (RectTransform)_elementStatusPanel.transform;
            rect.anchorMin = ordinary.anchorMin;
            rect.anchorMax = ordinary.anchorMax;
            rect.pivot = ordinary.pivot;
            rect.anchoredPosition = _statusPanelBasePosition;
            rect.sizeDelta = ordinary.sizeDelta;
            _elementStatusPanelBasePosition = rect.anchoredPosition;
            _elementStatusPanelPositionBound = true;
            var ordinaryGrid = _statusPanel.GetComponent<GridLayoutGroup>();
            var grid = _elementStatusPanel.GetComponent<GridLayoutGroup>();
            grid.cellSize = ordinaryGrid != null ? ordinaryGrid.cellSize : new Vector2(25f, 25f);
            grid.spacing = ordinaryGrid != null ? ordinaryGrid.spacing : new Vector2(1.3f, 3.84f);
            grid.padding = ordinaryGrid != null ? ordinaryGrid.padding : new RectOffset();
            grid.childAlignment = TextAnchor.LowerLeft;
            grid.startCorner = GridLayoutGroup.Corner.LowerLeft;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 5;
            _elementStatusPanel.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _elementStatusPanel.SetActive(false);
        }

        private void ArrangeStatusPanels()
        {
            if (_elementStatusPanel == null || !_elementStatusPanelPositionBound) return;
            if (_statusPanel == null)
            {
                ((RectTransform)_elementStatusPanel.transform).anchoredPosition = _elementStatusPanelBasePosition;
                return;
            }
            var elementRect = (RectTransform)_elementStatusPanel.transform;
            var ordinaryRect = (RectTransform)_statusPanel.transform;
            ordinaryRect.anchoredPosition = _statusPanelBasePosition;
            var grid = _statusPanel.GetComponent<GridLayoutGroup>();
            var offset = _statusViews.Count > 0
                ? LayoutUtility.GetPreferredHeight(ordinaryRect) + (grid != null ? grid.spacing.y : 0f)
                : 0f;
            // Keep elemental icons above the ordinary-status grid as it grows upward from the health bar.
            elementRect.anchoredPosition = _elementStatusPanelBasePosition + Vector2.up * offset;
        }

        private void SetStatusViews(IReadOnlyList<StatusInstance> statuses, GameObject panel,
            Dictionary<string, StatusViewEntry> views, bool elemental)
        {

            if (statuses == null || statuses.Count == 0)
            {
                foreach (var entry in views.Values)
                {
                    if (entry.Routine != null) StopCoroutine(entry.Routine);
                    if (entry.Root != null)
                    {
                        entry.Root.transform.SetParent(panel != null ? panel.transform.parent : transform, true);
                        if (Application.isPlaying) Destroy(entry.Root);
                        else DestroyImmediate(entry.Root);
                    }
                }
                views.Clear();
                if (panel != null) panel.SetActive(false);
                return;
            }

            if (panel != null && !panel.activeSelf)
                panel.SetActive(true);

            var currentIds = new HashSet<string>();
            var seenBaseIds = new HashSet<string>();
            var recipeStackCounts = new Dictionary<string, int>();
            // GridLayoutGroup follows sibling order. Keep each category stable in source order.
            var orderedViews = new List<StatusViewEntry>[4]
            {
                new List<StatusViewEntry>(), new List<StatusViewEntry>(),
                new List<StatusViewEntry>(), new List<StatusViewEntry>()
            };
            var parentDurationViews = new Dictionary<string, StatusViewEntry>(StringComparer.Ordinal);
            foreach (var status in statuses)
            {
                if (status == null || !string.IsNullOrEmpty(status.ParentInstanceId) || string.IsNullOrEmpty(status.InstanceId)) continue;
                var isPermanent = status.Recipe?.DurationClock == StatusDurationClock.Permanent;
                var existingParent = FindStatusView(views, status.InstanceId);
                var maxDuration = isPermanent ? int.MaxValue :
                    existingParent != null && !existingParent.IsPermanent
                        ? Mathf.Max(existingParent.MaxDuration, status.RemainingDuration) :
                    status.RemainingDuration > 0 ? status.RemainingDuration :
                    status.Recipe?.DefaultDuration > 0 ? status.Recipe.DefaultDuration : 2;
                parentDurationViews[status.InstanceId] = new StatusViewEntry
                {
                    InstanceId = status.InstanceId,
                    RemainingDuration = isPermanent ? int.MaxValue : Mathf.Max(0, status.RemainingDuration),
                    MaxDuration = maxDuration,
                    IsPermanent = isPermanent
                };
            }

            for (var i = 0; i < statuses.Count; i++)
            {
                var status = statuses[i];
                if (status == null) continue;

                var recipeId = !string.IsNullOrEmpty(status.RecipeId)
                    ? status.RecipeId
                    : (!string.IsNullOrEmpty(status.InstanceId) ? status.InstanceId : "unknown");

                var maxStacks = (status.Recipe != null && status.Recipe.MaxStacks > 0)
                    ? status.Recipe.MaxStacks
                    : 10;

                recipeStackCounts.TryGetValue(recipeId, out var currentRecipeStacks);
                if (currentRecipeStacks >= maxStacks)
                {
                    continue;
                }

                var isPermanent = status.Recipe != null && status.Recipe.DurationClock == StatusDurationClock.Permanent;
                var remDur = isPermanent ? int.MaxValue : Mathf.Max(0, status.RemainingDuration);
                int maxDur;
                if (isPermanent)
                {
                    maxDur = int.MaxValue;
                }
                else if (status.RemainingDuration > 0)
                {
                    maxDur = status.RemainingDuration;
                }
                else
                {
                    maxDur = status.Recipe?.DefaultDuration > 0 ? status.Recipe.DefaultDuration : 2;
                }
                if (!string.IsNullOrEmpty(status.ParentInstanceId) &&
                    parentDurationViews.TryGetValue(status.ParentInstanceId, out var parentDuration))
                {
                    isPermanent = parentDuration.IsPermanent;
                    remDur = parentDuration.RemainingDuration;
                    maxDur = parentDuration.MaxDuration;
                }

                var isIndependent = status.Recipe != null && status.Recipe.Stacking == StatusStackingPolicy.IndependentStacks;
                var instanceStacks = isIndependent ? 1 : Mathf.Max(1, status.StackCount);
                var allowedStacks = Mathf.Min(instanceStacks, maxStacks - currentRecipeStacks);

                var rawId = !string.IsNullOrEmpty(status.InstanceId) ? status.InstanceId : recipeId;
                var baseId = seenBaseIds.Add(rawId) ? rawId : $"{rawId}_{i}";
                var isGrey = status.Recipe != null && status.Recipe.Color == StatusColor.Grey;
                var polarity = status.Recipe?.Polarity ?? StatusPolarity.Neutral;
                // Buff and Neutral statuses share one floor, retaining source order.
                // Debuffs follow them in a separate floor for each color group.
                var polarityOrder = polarity == StatusPolarity.Debuff ? 1 : 0;
                var category = (isGrey ? 0 : 2) + polarityOrder;
                var bundleIcons = CombatDetailFormatter.BasicStatBundleIcons(status);

                for (var s = 0; s < allowedStacks; s++)
                {
                    var stackIndex = currentRecipeStacks + s;
                    for (var visualIndex = 0; visualIndex < Math.Max(1, bundleIcons.Count); visualIndex++)
                    {
                        var stackKey = $"{baseId}_{s}" + (bundleIcons.Count == 0 ? "" : "_basic_" + visualIndex);
                        currentIds.Add(stackKey);

                        if (views.TryGetValue(stackKey, out var entry) && entry != null && entry.Root != null)
                        {
                            entry.RemainingDuration = remDur;
                            if (entry.IsPermanent && !isPermanent)
                                entry.MaxDuration = maxDur;
                            else if (remDur > entry.MaxDuration && !isPermanent)
                                entry.MaxDuration = remDur;
                            entry.IsPermanent = isPermanent;
                            UpdateDurationFill(entry, remDur, entry.MaxDuration);
                            orderedViews[category].Add(entry);
                        }
                        else
                        {
                            var newEntry = CreateStatusView(status, stackIndex, panel?.transform,
                                bundleIcons.Count == 0 ? (CombatStatusBadgeData?)null : bundleIcons[visualIndex]);
                            if (newEntry != null)
                            {
                                // Child recipes are permanent by design; their displayed duration
                                // is inherited from the temporary root stance.
                                newEntry.RemainingDuration = remDur;
                                newEntry.MaxDuration = maxDur;
                                newEntry.IsPermanent = isPermanent;
                                UpdateDurationFill(newEntry, remDur, maxDur);
                                if (elemental)
                                {
                                    newEntry.Root.name = "ElementStatus_" + status.Recipe.NameKey;
                                    newEntry.MaxDuration = status.Recipe.DefaultDuration > 0
                                        ? status.Recipe.DefaultDuration : ElementStatusContainer.Duration;
                                    UpdateDurationFill(newEntry, remDur, newEntry.MaxDuration);
                                }
                                views[stackKey] = newEntry;
                                orderedViews[category].Add(newEntry);
                                if (isActiveAndEnabled) newEntry.Routine = StartCoroutine(AnimateStatusEnter(newEntry));
                                else ResetStatusFeedbackVisual(newEntry);
                            }
                        }
                    }
                }

                recipeStackCounts[recipeId] = currentRecipeStacks + allowedStacks;
            }

            var toRemove = new List<string>();
            foreach (var pair in views)
            {
                if (!currentIds.Contains(pair.Key))
                    toRemove.Add(pair.Key);
            }

            foreach (var id in toRemove)
            {
                var entry = views[id];
                views.Remove(id);
                if (entry != null && entry.Root != null)
                {
                    if (entry.Routine != null) StopCoroutine(entry.Routine);
                    ResetStatusFeedbackVisual(entry);
                    // The exit animation must not occupy a grid cell while survivors close the gap.
                    if (panel != null)
                        entry.Root.transform.SetParent(panel.transform.parent, true);
                    if (isActiveAndEnabled)
                    {
                        _departingStatusViews.Add(entry);
                        entry.Routine = StartCoroutine(AnimateStatusExit(entry));
                    }
                    else if (Application.isPlaying) Destroy(entry.Root);
                    else DestroyImmediate(entry.Root);
                }
            }

            if (panel != null)
            {
                var siblingIndex = 0;
                foreach (var category in orderedViews)
                    foreach (var entry in category)
                        entry.Root.transform.SetSiblingIndex(siblingIndex++);

                var panelRect = panel.GetComponent<RectTransform>();
                if (panelRect != null)
                {
                    LayoutRebuilder.ForceRebuildLayoutImmediate(panelRect);
                }
            }
        }

        private static StatusViewEntry FindStatusView(Dictionary<string, StatusViewEntry> views, string instanceId)
        {
            foreach (var entry in views.Values)
                if (entry != null && entry.InstanceId == instanceId) return entry;
            return null;
        }

        public RectTransform CreateInspectorStatusIcon(StatusInstance status, Transform parent)
        {
            var duration = Math.Max(status.RemainingDuration, status.Recipe?.DefaultDuration ?? 1);
            foreach (var live in AllStatusViews())
                if (!string.IsNullOrEmpty(status.InstanceId) && live.InstanceId == status.InstanceId)
                { duration = live.MaxDuration; break; }
            var bundleIcons = CombatDetailFormatter.BasicStatBundleIcons(status);
            if (bundleIcons.Count > 0)
            {
                var group = new GameObject("BasicStatsIcons", typeof(RectTransform)).GetComponent<RectTransform>();
                group.SetParent(parent, false);
                for (var i = 0; i < bundleIcons.Count; i++)
                {
                    var icon = CreateStatusView(status, 0, group, bundleIcons[i]);
                    if (icon?.Rect == null) continue;
                    UpdateDurationFill(icon, status.RemainingDuration, duration);
                    icon.Rect.anchorMin = new Vector2((float)i / bundleIcons.Count, 0.25f);
                    icon.Rect.anchorMax = new Vector2((float)(i + 1) / bundleIcons.Count, 0.75f);
                    icon.Rect.offsetMin = icon.Rect.offsetMax = Vector2.zero;
                }
                return group;
            }
            var entry = CreateStatusView(status, 0);
            if (entry == null) return null;
            entry.Root.transform.SetParent(parent, false);
            UpdateDurationFill(entry, status.RemainingDuration, duration);
            return entry.Rect;
        }

        public void PlayStatusRefreshFeedback(string recipeId, bool succeeded)
        {
            if (string.IsNullOrEmpty(recipeId)) return;
            foreach (var entry in _statusViews.Values)
            {
                if (entry == null || entry.Root == null ||
                    !string.Equals(entry.RecipeId, recipeId, StringComparison.OrdinalIgnoreCase)) continue;
                if (entry.Routine != null) StopCoroutine(entry.Routine);
                ResetStatusFeedbackVisual(entry);
                if (isActiveAndEnabled) entry.Routine = StartCoroutine(AnimateStatusRefresh(entry, succeeded));
            }
        }

        private static void ResetStatusFeedbackVisual(StatusViewEntry entry)
        {
            if (entry?.Rect != null)
            {
                entry.Rect.localScale = Vector3.one;
                entry.Rect.localRotation = Quaternion.identity;
            }
            if (entry?.IconImage != null) entry.IconImage.color = Color.white;
            if (entry?.Opacity != null) entry.Opacity.alpha = 1f;
            SetStatusFeedbackOffset(entry, 0f);
            if (entry?.ApplicationFlash != null)
            {
                entry.ApplicationFlash.color = new Color(1f, 1f, 1f, 0f);
                entry.ApplicationFlash.enabled = false;
            }
        }

        private static void SetStatusFeedbackOffset(StatusViewEntry entry, float offsetY)
        {
            if (entry?.FeedbackParts == null) return;
            for (var i = 0; i < entry.FeedbackParts.Length; i++)
                if (entry.FeedbackParts[i] != null)
                    entry.FeedbackParts[i].anchoredPosition = entry.FeedbackPartPositions[i] + Vector2.up * offsetY;
        }

        private StatusViewEntry CreateStatusView(StatusInstance status, int stackIndex, Transform parent = null, CombatStatusBadgeData? badge = null)
        {
            var targetParent = parent != null ? parent : (_statusPanel != null ? _statusPanel.transform : transform);
            GameObject obj = null;
            if (_statusTemplate != null)
            {
                obj = Instantiate(_statusTemplate, targetParent);
            }
            else if (statusIconPrefab != null)
            {
                obj = Instantiate(statusIconPrefab, targetParent);
            }
            else if (targetParent != null)
            {
                obj = new GameObject("StatusIcon", typeof(RectTransform), typeof(CanvasRenderer));
                obj.transform.SetParent(targetParent, false);

                var iconObj = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                iconObj.transform.SetParent(obj.transform, false);
                var iconR = iconObj.GetComponent<RectTransform>();
                iconR.anchorMin = Vector2.zero;
                iconR.anchorMax = Vector2.one;
                iconR.sizeDelta = Vector2.zero;

                var cdObj = new GameObject("Cooldown", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                cdObj.transform.SetParent(obj.transform, false);
                var cdR = cdObj.GetComponent<RectTransform>();
                cdR.anchorMin = Vector2.zero;
                cdR.anchorMax = Vector2.one;
                cdR.sizeDelta = Vector2.zero;
                var cdImg = cdObj.GetComponent<Image>();
                cdImg.color = new Color(0.11f, 0.11f, 0.11f, 0.78f);
                cdImg.type = Image.Type.Filled;
                cdImg.fillMethod = Image.FillMethod.Radial360;
                cdImg.fillOrigin = (int)Image.Origin360.Top;
                cdImg.fillClockwise = false;
                cdImg.fillAmount = 0f;
            }
            if (obj == null) return null;

            obj.SetActive(true);
            obj.name = $"Status_{status.RecipeId ?? "Unknown"}_{stackIndex}";

            var rect = obj.GetComponent<RectTransform>();
            if (rect != null)
            {
                rect.localScale = Vector3.one;
                if (targetParent == null || targetParent.GetComponent<LayoutGroup>() == null)
                {
                    if (rect.sizeDelta == Vector2.zero)
                        rect.sizeDelta = new Vector2(25f, 25f);
                }
            }

            var iconTrans = obj.transform.Find("Icon") ?? FindChildDirectOrRecursive(obj.transform, "Icon");
            var iconImage = iconTrans != null ? iconTrans.GetComponent<Image>() : null;
            if (iconImage == null)
            {
                iconImage = obj.GetComponent<Image>();
                if (iconImage == null) iconImage = obj.AddComponent<Image>();
            }

            var cooldownTrans = obj.transform.Find("Cooldown") ?? FindChildDirectOrRecursive(obj.transform, "Cooldown");
            var cooldownImage = cooldownTrans != null ? cooldownTrans.GetComponent<Image>() : null;

            var polarity = status.Recipe?.Polarity ?? StatusPolarity.Debuff;
            if (iconImage != null)
            {
                iconImage.enabled = true;
                iconImage.color = Color.white;
                iconImage.sprite = badge?.Icon ?? ResolveStatusSprite(status.RecipeId, polarity);
                if (iconImage.type == Image.Type.Filled)
                {
                    iconImage.fillAmount = 1f;
                }
            }

            var isPermanent = status.Recipe != null && status.Recipe.DurationClock == StatusDurationClock.Permanent;
            int maxDur;
            if (isPermanent)
            {
                maxDur = int.MaxValue;
            }
            else if (status.RemainingDuration > 0)
            {
                maxDur = status.RemainingDuration;
            }
            else
            {
                maxDur = status.Recipe?.DefaultDuration > 0 ? status.Recipe.DefaultDuration : 2;
            }
            var remDur = isPermanent ? int.MaxValue : (status.RemainingDuration > 0 ? status.RemainingDuration : maxDur);

            var entry = new StatusViewEntry
            {
                InstanceId = status.InstanceId,
                RecipeId = status.RecipeId,
                StackIndex = stackIndex,
                StackCount = status.StackCount,
                Root = obj,
                Rect = rect,
                IconImage = iconImage,
                CooldownOverlay = cooldownImage,
                RemainingDuration = remDur,
                MaxDuration = maxDur,
                IsPermanent = isPermanent
            };

            BindStatusFeedbackVisual(entry);
            UpdateDurationFill(entry, remDur, maxDur);
            return entry;
        }

        private static void BindStatusFeedbackVisual(StatusViewEntry entry)
        {
            entry.Opacity = entry.Root.GetComponent<CanvasGroup>();
            if (entry.Opacity == null) entry.Opacity = entry.Root.AddComponent<CanvasGroup>();
            var flashRoot = new GameObject("ApplicationFlash", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            flashRoot.layer = entry.Root.layer;
            flashRoot.transform.SetParent(entry.Root.transform, false);
            var flashRect = flashRoot.GetComponent<RectTransform>();
            flashRect.anchorMin = Vector2.zero;
            flashRect.anchorMax = Vector2.one;
            flashRect.sizeDelta = Vector2.zero;
            entry.ApplicationFlash = flashRoot.GetComponent<Image>();
            entry.ApplicationFlash.raycastTarget = false;
            entry.ApplicationFlash.color = new Color(1f, 1f, 1f, 0f);
            entry.ApplicationFlash.enabled = false;

            // Animate artwork inside its stable grid cell, so a layout rebuild cannot cancel the rise.
            var parts = new List<RectTransform>();
            var positions = new List<Vector2>();
            foreach (Transform child in entry.Root.transform)
                if (child is RectTransform part)
                {
                    parts.Add(part);
                    positions.Add(part.anchoredPosition);
                }
            entry.FeedbackParts = parts.ToArray();
            entry.FeedbackPartPositions = positions.ToArray();
            ResetStatusFeedbackVisual(entry);
        }

        private static Sprite StatusSettlingLight()
        {
            if (_statusSettlingLight != null) return _statusSettlingLight;
            const int size = 32;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Status Settling Light", hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color[size * size];
            for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    var u = (x + 0.5f) / size;
                    var v = (y + 0.5f) / size;
                    var diagonal = u + v - 1f;
                    var edge = Mathf.Clamp01(Mathf.Min(u, v, 1f - u, 1f - v) * 12f);
                    var alpha = Mathf.Exp(-diagonal * diagonal * 90f) * edge;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            _statusSettlingLight = Sprite.Create(texture, new Rect(0f, 0f, size, size), Vector2.one * 0.5f);
            _statusSettlingLight.name = texture.name;
            _statusSettlingLight.hideFlags = HideFlags.HideAndDontSave;
            return _statusSettlingLight;
        }

        private static void UpdateDurationFill(StatusViewEntry entry, int remaining, int maxDuration)
        {
            if (entry == null) return;

            float ratio = 0f;
            if (entry.IsPermanent)
            {
                ratio = 0f;
            }
            else if (maxDuration > 0)
            {
                ratio = Mathf.Clamp01((float)(maxDuration - remaining) / maxDuration);
            }

            if (entry.CooldownOverlay != null)
            {
                entry.CooldownOverlay.fillAmount = ratio;
            }
            else if (entry.IconImage != null)
            {
                entry.IconImage.type = Image.Type.Filled;
                entry.IconImage.fillMethod = Image.FillMethod.Radial360;
                entry.IconImage.fillOrigin = (int)Image.Origin360.Top;
                entry.IconImage.fillClockwise = true;
                entry.IconImage.fillAmount = Mathf.Clamp01((float)remaining / Mathf.Max(1, maxDuration));
            }
        }

        private IEnumerator AnimateStatusEnter(StatusViewEntry entry)
        {
            if (entry?.Rect == null) yield break;
            var elapsed = 0f;
            while (elapsed < StatusEnterDuration && entry.Root != null)
            {
                ApplyStatusApplicationFrame(entry, elapsed, true);
                yield return null;
                elapsed += Time.unscaledDeltaTime;
            }
            ResetStatusFeedbackVisual(entry);
            entry.Routine = null;
        }

        private static void ApplyStatusApplicationFrame(StatusViewEntry entry, float age, bool entering)
        {
            var duration = entering ? StatusEnterDuration : StatusRefreshDuration;
            var slideDuration = duration - 0.09f;
            var slideT = Mathf.Clamp01(age / slideDuration);
            var ease = 1f - Mathf.Pow(1f - slideT, 3f);
            entry.Rect.localScale = Vector3.one;
            entry.Rect.localRotation = Quaternion.identity;
            SetStatusFeedbackOffset(entry, -(entering ? 5f : 2f) * (1f - ease));
            if (entry.Opacity != null)
            {
                var fadeT = Mathf.Clamp01(age / (entering ? 0.13f : 0.10f));
                entry.Opacity.alpha = Mathf.Lerp(entering ? 0f : 0.65f, 1f, fadeT * (2f - fadeT));
            }
            if (entry.ApplicationFlash != null)
            {
                var settled = age >= slideDuration;
                var glintT = Mathf.Clamp01((age - slideDuration) / 0.09f);
                var alpha = settled ? Mathf.Sin(glintT * Mathf.PI) * 0.55f :
                    (1f - Mathf.Clamp01(age / 0.07f)) * 0.7f;
                entry.ApplicationFlash.sprite = settled ? StatusSettlingLight() : null;
                entry.ApplicationFlash.color = new Color(1f, 1f, 1f, Mathf.Max(0f, alpha));
                entry.ApplicationFlash.enabled = alpha > 0.001f;
            }
        }

        private IEnumerator AnimateStatusRefresh(StatusViewEntry entry, bool succeeded)
        {
            if (entry?.Rect == null) yield break;
            var duration = succeeded ? StatusRefreshDuration : 0.20f;
            var elapsed = 0f;
            while (elapsed < duration && entry.Root != null)
            {
                if (succeeded) ApplyStatusApplicationFrame(entry, elapsed, false);
                else ApplyStatusRejectedFrame(entry, elapsed);
                yield return null;
                elapsed += Time.unscaledDeltaTime;
            }
            ResetStatusFeedbackVisual(entry);
            entry.Routine = null;
        }

        private static void ApplyStatusRejectedFrame(StatusViewEntry entry, float age)
        {
            // Rejection stays legible without a bounce, rotation or a success glint.
            var pulse = Mathf.Sin(Mathf.Clamp01(age / 0.20f) * Mathf.PI);
            entry.Rect.localScale = Vector3.one;
            entry.Rect.localRotation = Quaternion.identity;
            if (entry.IconImage != null)
                entry.IconImage.color = Color.Lerp(Color.white, new Color(1f, 0.52f, 0.42f, 1f), pulse * 0.55f);
            if (entry.Opacity != null) entry.Opacity.alpha = 1f - pulse * 0.12f;
        }

        private IEnumerator AnimateStatusExit(StatusViewEntry entry)
        {
            var elapsed = 0f;
            const float duration = 0.14f;
            while (elapsed < duration && entry.Root != null)
            {
                entry.Rect.localScale = Vector3.one;
                if (entry.Opacity != null) entry.Opacity.alpha = 1f - Mathf.Clamp01(elapsed / duration);
                yield return null;
                elapsed += Time.unscaledDeltaTime;
            }
            _departingStatusViews.Remove(entry);
            if (entry.Root != null) Destroy(entry.Root);
            entry.Routine = null;
        }

        private static Sprite ResolveStatusSprite(string recipeId, StatusPolarity polarity)
        {
            if (!string.IsNullOrEmpty(recipeId) && recipeId.EndsWith(".marker", StringComparison.Ordinal))
            {
                var catalog = Resources.Load<BattleEntityPresentationCatalog>("BattleEntityPresentationCatalog");
                var profile = catalog?.FindForStatusMarker(recipeId);
                var statusIcon = profile?.statusVisualData?.Icon;
                if (statusIcon != null) return statusIcon;
                var entityPortrait = profile?.portrait;
                if (entityPortrait != null) return entityPortrait;
            }
            var key = recipeId ?? "";
            if (_statusSpriteCache.TryGetValue(key, out var cached) && cached != null)
                return cached;

            var sprite = StatusVisualData.GetSprite(recipeId, polarity);
            if (sprite == null)
            {
                var isElemental = !string.IsNullOrWhiteSpace(recipeId) && recipeId.StartsWith("status.element.", System.StringComparison.OrdinalIgnoreCase);
                if (isElemental)
                {
                    sprite = StatusVisualData.GetSprite("stat_down", StatusPolarity.Debuff);
                    if (sprite == null) sprite = LoadSpriteByName("icon_buff_eternal_all_stat_dec_per");
                }
                if (sprite == null)
                {
                    var fallbackKey = StatusLibrary.GetIconKey(recipeId, isElemental ? StatusPolarity.Debuff : polarity);
                    sprite = LoadSpriteByName(fallbackKey);
                }
            }

            if (sprite != null)
                _statusSpriteCache[key] = sprite;
            return sprite;
        }

        private static Sprite LoadSpriteByName(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;

            string[] subfolders = { "Stats_Icon", "StatusIcon", "Card_Icon", "" };
#if UNITY_EDITOR
            foreach (var sub in subfolders)
            {
                var path = string.IsNullOrEmpty(sub)
                    ? $"Assets/Project/Art/UI/{name}.png"
                    : $"Assets/Project/Art/UI/{sub}/{name}.png";
                var edSprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (edSprite != null) return edSprite;
                var allAssets = UnityEditor.AssetDatabase.LoadAllAssetsAtPath(path);
                if (allAssets != null)
                {
                    for (var i = 0; i < allAssets.Length; i++)
                    {
                        if (allAssets[i] is Sprite spr) return spr;
                    }
                }
            }
#endif
            foreach (var sub in subfolders)
            {
                var resPath = string.IsNullOrEmpty(sub) ? $"UI/{name}" : $"UI/{sub}/{name}";
                var res = Resources.Load<Sprite>(resPath);
                if (res != null) return res;
            }

            foreach (var sub in subfolders)
            {
                var filePath = string.IsNullOrEmpty(sub)
                    ? System.IO.Path.Combine(Application.dataPath, "Project", "Art", "UI", name + ".png")
                    : System.IO.Path.Combine(Application.dataPath, "Project", "Art", "UI", sub, name + ".png");
                if (System.IO.File.Exists(filePath))
                {
                    try
                    {
                        var bytes = System.IO.File.ReadAllBytes(filePath);
                        var tex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
                        if (tex.LoadImage(bytes))
                        {
                            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                        }
                    }
                    catch { }
                }
            }
            return null;
        }

        private static Transform FindChildDirectOrRecursive(Transform parent, string targetName)
        {
            if (parent == null) return null;
            for (var i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (string.Equals(child.name, targetName, System.StringComparison.OrdinalIgnoreCase))
                    return child;
            }
            for (var i = 0; i < parent.childCount; i++)
            {
                var found = FindChildDirectOrRecursive(parent.GetChild(i), targetName);
                if (found != null) return found;
            }
            return null;
        }

        private void BindAuthoredUnitUi()
        {
            var unitUi = FindChildDirectOrRecursive(transform, "UnitUI") ?? transform;
            if (unitUi != null)
            {
                unitUi.gameObject.SetActive(true);
                var h = FindChildDirectOrRecursive(unitUi, "HealthBar");
                if (h != null && healthSlider == null) healthSlider = h.GetComponent<Slider>();

                if (levelHandleFill == null || levelHandleBorder == null || (levelText == null && _levelTextFallback == null))
                {
                    var handleParent = FindChildDirectOrRecursive(h ?? unitUi, "LevelHandle") ?? FindChildDirectOrRecursive(transform, "LevelHandle");
                    if (handleParent != null)
                    {
                        if (levelHandleBorder == null)
                            levelHandleBorder = handleParent.GetComponent<Image>();

                        if (levelHandleFill == null)
                        {
                            var fillTransform = handleParent.Find("LevelHandle") ?? FindChildDirectOrRecursive(handleParent, "LevelHandle");
                            levelHandleFill = fillTransform != null ? fillTransform.GetComponent<Image>() : null;
                            if (levelHandleFill == null)
                                levelHandleFill = levelHandleBorder;
                        }

                        if (levelText == null && _levelTextFallback == null)
                        {
                            var txtTransform = handleParent.Find("Level-Text") ?? FindChildDirectOrRecursive(handleParent, "Level-Text");
                            if (txtTransform != null)
                            {
                                levelText = txtTransform.GetComponent<TMP_Text>();
                                if (levelText == null)
                                    _levelTextFallback = txtTransform.GetComponent<Text>();
                            }
                        }
                    }
                }

                var shield = FindChildDirectOrRecursive(unitUi, "ShieldBar")
                    ?? FindChildDirectOrRecursive(unitUi, "Ex-Healthbar")
                    ?? unitUi.Find("HealthPanel/Ex-Healthbar");
                _shieldRoot = shield == null ? null : shield.gameObject;
                var shieldSliderTransform = shield == null ? null :
                    (FindChildDirectOrRecursive(shield, "ShieldSlider") ?? shield);
                _shieldSlider = shieldSliderTransform?.GetComponent<Slider>()
                    ?? shield?.GetComponentInChildren<Slider>(true);
                _shieldFill = _shieldSlider != null && _shieldSlider.fillRect != null
                    ? _shieldSlider.fillRect.GetComponent<Image>()
                    : shieldSliderTransform?.Find("Fill Area/Fill")?.GetComponent<Image>();

                var panel = FindChildDirectOrRecursive(unitUi, "Buff/DebuffPanel") ?? FindChildDirectOrRecursive(transform, "Buff/DebuffPanel");
                if (panel != null)
                {
                    _statusPanel = panel.gameObject;
                    var t = FindChildDirectOrRecursive(panel, "StatusIcon")
                        ?? panel.Find("StatusIcon")
                        ?? FindChildDirectOrRecursive(panel, "Image")
                        ?? panel.Find("Image");
                    if (t != null)
                    {
                        _statusTemplate = t.gameObject;
                        _statusTemplate.SetActive(false);
                    }
                }

                if (_statusTemplate == null && statusIconPrefab != null)
                {
                    _statusTemplate = statusIconPrefab;
                }
#if UNITY_EDITOR
                if (_statusTemplate == null)
                {
                    _statusTemplate = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Project/Prefabs/StatusIcon.prefab");
                    if (statusIconPrefab == null && _statusTemplate != null)
                    {
                        statusIconPrefab = _statusTemplate;
                    }
                }
#endif
                BindElementStatusPanel(unitUi);
            }

            if (powerGaugeSlider == null)
            {
                var pg = transform.Find("UI/Healthbar/PG")
                    ?? unitUi?.Find("HealthBar/GaugePanel/GaugeSlider")
                    ?? unitUi?.Find("GaugePanel/GaugeSlider");
                powerGaugeSlider = pg?.GetComponent<Slider>() ?? pg?.GetComponentInChildren<Slider>(true);
            }
            _powerGaugeFill = powerGaugeSlider != null && powerGaugeSlider.fillRect != null
                ? powerGaugeSlider.fillRect.GetComponent<Image>() : null;
            if (_powerGaugeFill == null)
                _powerGaugeFill = powerGaugeSlider?.transform.Find("Fill Area/Fill")?.GetComponent<Image>();
            if (powerGaugeSlider != null)
            {
                powerGaugeSlider.interactable = false;
                if (_powerGaugeFill != null)
                {
                    powerGaugeSlider.fillRect = null;
                    var fillRect = _powerGaugeFill.rectTransform;
                    fillRect.anchorMin = Vector2.zero;
                    fillRect.anchorMax = Vector2.zero;
                    fillRect.offsetMin = Vector2.zero;
                    fillRect.offsetMax = Vector2.zero;
                    _powerGaugeFill.type = Image.Type.Simple;
                }
            }
            if (powerGaugeSlider == null || _powerGaugeFill == null)
                Debug.LogError("Power Gauge Slider is unassigned or has no fill image. Assign the PG Slider in Core Fighter Hud.", this);
        }

#if UNITY_EDITOR
        [SerializeField] private string previewAttribute = "";
        private void OnValidate()
        {
            if (Application.isPlaying) return;
            try
            {
                BindAuthoredUnitUi();
                if (!string.IsNullOrEmpty(previewAttribute))
                {
                    SetAttribute(previewAttribute);
                }
            }
            catch { }
        }
#endif
    }
}
