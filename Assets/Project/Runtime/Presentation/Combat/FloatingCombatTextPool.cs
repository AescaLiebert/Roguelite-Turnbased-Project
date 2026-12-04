using System.Collections.Generic;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Combat
{
    /// <summary>
    /// Object pool for UI Toolkit Floating Combat Text (FCT) elements.
    /// Manages reusable visual element groups, kickers, content rows, attribute affinity arrows,
    /// and labels to handle concurrent multi-text display without allocations.
    /// </summary>
    public sealed class FloatingCombatTextPool
    {
        public sealed class Item
        {
            public VisualElement Group { get; }
            public Label Kicker { get; }
            public VisualElement ContentRow { get; }
            public VisualElement Arrow { get; }
            public Label Label { get; }
            public string CurrentKind { get; set; }
            public AttributeAffinity CurrentAffinity { get; set; }
            internal string StackKey;
            internal System.Action StackLayoutChanged;

            public Item(VisualElement group, Label kicker, VisualElement contentRow, VisualElement arrow, Label label)
            {
                Group = group;
                Kicker = kicker;
                ContentRow = contentRow;
                Arrow = arrow;
                Label = label;
                Group.RegisterCallback<GeometryChangedEvent>(_ => StackLayoutChanged?.Invoke());
            }

            public void SetVisible(bool visible)
            {
                Group.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            }

            public void ResetStyle()
            {
                if (!string.IsNullOrEmpty(CurrentKind))
                {
                    Group.RemoveFromClassList(CurrentKind);
                    Kicker.RemoveFromClassList(CurrentKind);
                    Label.RemoveFromClassList(CurrentKind);
                    CurrentKind = null;
                }

                Arrow.RemoveFromClassList("advantage");
                Arrow.RemoveFromClassList("disadvantage");
                Arrow.style.backgroundImage = StyleKeyword.Null;
                Arrow.style.display = DisplayStyle.None;
                CurrentAffinity = AttributeAffinity.Neutral;

                Group.style.opacity = 0f;
                Group.style.scale = new Scale(Vector3.one);
                Group.style.width = StyleKeyword.Null;
                Group.style.position = StyleKeyword.Null;
                Group.style.left = StyleKeyword.Null;
                Group.style.top = StyleKeyword.Null;
                Group.style.marginTop = StyleKeyword.Null;
                Group.style.marginBottom = StyleKeyword.Null;
                Group.style.flexShrink = StyleKeyword.Null;
                Group.style.translate = StyleKeyword.Null;
                StackKey = null;
                StackLayoutChanged = null;
                Kicker.text = string.Empty;
                Kicker.style.display = DisplayStyle.None;
                Label.text = string.Empty;
                Kicker.style.color = StyleKeyword.Null;
                Kicker.style.unityTextOutlineColor = StyleKeyword.Null;
                Kicker.style.unityTextOutlineWidth = StyleKeyword.Null;
                Kicker.style.unityFont = StyleKeyword.Null;
                Kicker.style.unityFontDefinition = StyleKeyword.Null;
                Kicker.style.unityFontStyleAndWeight = StyleKeyword.Null;
                Kicker.style.fontSize = StyleKeyword.Null;
                Label.style.color = StyleKeyword.Null;
                Label.style.unityTextOutlineColor = StyleKeyword.Null;
                Label.style.unityTextOutlineWidth = StyleKeyword.Null;
                Label.style.unityFont = StyleKeyword.Null;
                Label.style.unityFontDefinition = StyleKeyword.Null;
                Label.style.unityFontStyleAndWeight = StyleKeyword.Null;
                Label.style.fontSize = StyleKeyword.Null;
                SetVisible(false);
            }
        }

        private readonly Stack<Item> _inactive = new Stack<Item>();
        private readonly List<Item> _active = new List<Item>();
        private VisualElement _parentLayer;
        private sealed class GeneralStack
        {
            public VisualElement Root;
            public Vector2 Anchor;
            public Vector2 LayerSize;
            public float RiseClearance;
            public float TopExtent;
            public float BottomExtent;
            public readonly List<Item> Items = new List<Item>();
        }
        private readonly Dictionary<string, GeneralStack> _generalStacks = new Dictionary<string, GeneralStack>();

        private static Sprite _advantageSprite;
        private static Sprite _disadvantageSprite;
        private static Texture2D _advantageTexture;
        private static Texture2D _disadvantageTexture;
        private static bool _spritesLoaded;

        private static readonly string[] KnownKinds =
        {
            "damage", "critical", "blocked", "heal", "status", "passive", "evade", "immunity", "reaction"
        };

        public int ActiveCount => _active.Count;
        public int InactiveCount => _inactive.Count;
        public int TotalCount => _active.Count + _inactive.Count;
        public FloatingCombatTextSettingsSO Settings { get; set; }

        public void Initialize(VisualElement parentLayer, int initialCapacity = 24, FloatingCombatTextSettingsSO settings = null)
        {
            _parentLayer?.UnregisterCallback<GeometryChangedEvent>(OnLayerGeometryChanged);
            _parentLayer = parentLayer;
            if (settings != null) Settings = settings;
            LoadSprites();
            if (_parentLayer == null) return;
            _parentLayer.RegisterCallback<GeometryChangedEvent>(OnLayerGeometryChanged);

            // Ensure existing items belong to new parent
            foreach (var item in _inactive)
            {
                if (item.Group.parent != _parentLayer)
                    _parentLayer.Add(item.Group);
            }
            foreach (var item in _active)
            {
                if (item.StackKey == null && item.Group.parent != _parentLayer)
                    _parentLayer.Add(item.Group);
            }
            foreach (var stack in _generalStacks.Values)
                if (stack.Root.parent != _parentLayer) _parentLayer.Add(stack.Root);

            while (TotalCount < initialCapacity)
            {
                var item = CreateItem();
                _inactive.Push(item);
            }
        }

        private static void LoadSprites()
        {
            if (_spritesLoaded) return;
            _spritesLoaded = true;

            _advantageSprite = Resources.Load<Sprite>("UI/Arrow_Advantage_Red");
            _disadvantageSprite = Resources.Load<Sprite>("UI/Arrow_Disadvantage_Blue");

            _advantageTexture = Resources.Load<Texture2D>("UI/Arrow_Advantage_Red");
            _disadvantageTexture = Resources.Load<Texture2D>("UI/Arrow_Disadvantage_Blue");

#if UNITY_EDITOR
            if (_advantageSprite == null)
                _advantageSprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Project/Art/UI/Arrow_Advantage_Red.png");
            if (_disadvantageSprite == null)
                _disadvantageSprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Project/Art/UI/Arrow_Disadvantage_Blue.png");
            if (_advantageTexture == null)
                _advantageTexture = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Project/Art/UI/Arrow_Advantage_Red.png");
            if (_disadvantageTexture == null)
                _disadvantageTexture = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Project/Art/UI/Arrow_Disadvantage_Blue.png");
#endif

            if (_advantageTexture == null && _advantageSprite != null)
                _advantageTexture = _advantageSprite.texture;
            if (_disadvantageTexture == null && _disadvantageSprite != null)
                _disadvantageTexture = _disadvantageSprite.texture;

            if (_advantageTexture == null && _advantageSprite == null)
                _advantageTexture = CreateProceduralArrow(true);
            if (_disadvantageTexture == null && _disadvantageSprite == null)
                _disadvantageTexture = CreateProceduralArrow(false);
        }

        private static Texture2D CreateProceduralArrow(bool isUp)
        {
            var width = 32;
            var height = 40;
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            var fillColor = isUp ? new Color(0.94f, 0.18f, 0.18f, 1f) : new Color(0.18f, 0.58f, 0.98f, 1f);
            var outlineColor = isUp ? new Color(0.48f, 0.04f, 0.04f, 1f) : new Color(0.06f, 0.20f, 0.48f, 1f);
            var clear = new Color(0f, 0f, 0f, 0f);

            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var nx = (x - (width / 2f - 0.5f)) / (width / 2f);
                    var ny = isUp ? ((float)y / height) : (1f - ((float)y / height));

                    var inside = false;
                    var onEdge = false;
                    if (ny >= 0.42f)
                    {
                        var headWidth = (1f - ny) / 0.58f;
                        if (Mathf.Abs(nx) <= headWidth)
                        {
                            inside = true;
                            if (Mathf.Abs(nx) >= headWidth - 0.20f || ny >= 0.92f) onEdge = true;
                        }
                    }
                    else
                    {
                        if (Mathf.Abs(nx) <= 0.40f)
                        {
                            inside = true;
                            if (Mathf.Abs(nx) >= 0.26f || ny <= 0.08f) onEdge = true;
                        }
                    }

                    tex.SetPixel(x, y, inside ? (onEdge ? outlineColor : fillColor) : clear);
                }
            }
            tex.Apply();
            return tex;
        }

        private Item CreateItem()
        {
            var group = new VisualElement { pickingMode = PickingMode.Ignore };
            group.AddToClassList("combat-text-group");
            group.style.display = DisplayStyle.None;

            var kicker = new Label { pickingMode = PickingMode.Ignore };
            kicker.AddToClassList("combat-text-kicker");
            kicker.style.display = DisplayStyle.None;
            group.Add(kicker);

            var contentRow = new VisualElement { pickingMode = PickingMode.Ignore };
            contentRow.AddToClassList("combat-text-content");

            var arrow = new VisualElement { pickingMode = PickingMode.Ignore };
            arrow.AddToClassList("combat-text-arrow");
            arrow.style.display = DisplayStyle.None;
            contentRow.Add(arrow);

            var label = new Label { pickingMode = PickingMode.Ignore };
            label.AddToClassList("combat-text");
            contentRow.Add(label);

            group.Add(contentRow);

            if (_parentLayer != null)
            {
                _parentLayer.Add(group);
            }

            return new Item(group, kicker, contentRow, arrow, label);
        }

        public Item Acquire(string text, string kind, AttributeAffinity affinity = AttributeAffinity.Neutral,
            ElementId element = ElementId.None, ElementalReactionId reaction = ElementalReactionId.None, bool genshin = false,
            DotType dotType = DotType.None)
        {
            Item item;
            if (_inactive.Count > 0)
            {
                item = _inactive.Pop();
                if (_parentLayer != null && item.Group.parent != _parentLayer)
                {
                    _parentLayer.Add(item.Group);
                }
            }
            else
            {
                item = CreateItem();
            }

            _active.Add(item);

            // Clean previous kind classes
            foreach (var k in KnownKinds)
            {
                item.Kicker.RemoveFromClassList(k);
                item.Label.RemoveFromClassList(k);
            }

            // Apply new kind class
            item.CurrentKind = kind;
            if (!string.IsNullOrEmpty(kind))
            {
                item.Kicker.AddToClassList(kind);
                item.Label.AddToClassList(kind);
            }

            if (!genshin && kind == "critical" && !(text ?? "").Contains("\n")) text = "CRITICAL\n" + text;
            // BLOCK remains an explicit cue; Genshin criticals communicate intensity through scale.
            var parts = (text ?? string.Empty).Split('\n');
            var criticalKicker = parts[0].Equals("CRITICAL", System.StringComparison.OrdinalIgnoreCase) ||
                parts[0].Equals("CRITCAL", System.StringComparison.OrdinalIgnoreCase);
            if (parts.Length > 1 && !(genshin && criticalKicker))
            {
                item.Kicker.text = parts[0];
                item.Kicker.style.display = DisplayStyle.Flex;
                item.Label.text = parts[parts.Length - 1];
            }
            else
            {
                item.Kicker.text = string.Empty;
                item.Kicker.style.display = DisplayStyle.None;
                item.Label.text = parts[parts.Length - 1];
            }

            if (genshin && GenshinCombatTextStyle.IsNumeric(kind))
                item.Label.text = GenshinCombatTextStyle.FormatNumber(item.Label.text);
            var genshinFont = genshin ? GenshinCombatTextStyle.Font : null;
            var combatFont = genshin && genshinFont != null ? genshinFont : Settings?.FontAsset;
            if (combatFont != null)
            {
                var fontDefinition = FontDefinition.FromFont(combatFont);
                item.Label.style.unityFontDefinition = fontDefinition;
                item.Kicker.style.unityFontDefinition = fontDefinition;
            }
            if (Settings != null)
            {
                item.Label.style.unityFontStyleAndWeight = Settings.FontStyle;
                item.Kicker.style.unityFontStyleAndWeight = Settings.FontStyle;
            }

            if (Settings != null && Settings.OverrideColors)
            {
                Color textColor;
                Color? outlineColor = null;
                switch (kind)
                {
                    case "critical":
                        textColor = Settings.CriticalColor;
                        outlineColor = Settings.CriticalOutlineColor;
                        break;
                    case "blocked":
                        textColor = Settings.BlockedColor;
                        break;
                    case "heal":
                        textColor = Settings.HealColor;
                        break;
                    case "status":
                        textColor = Settings.StatusColor;
                        break;
                    default:
                        textColor = Settings.DamageColor;
                        break;
                }

                item.Label.style.color = textColor;
                if (outlineColor.HasValue)
                    item.Label.style.unityTextOutlineColor = outlineColor.Value;

                if (parts.Length > 1)
                {
                    item.Kicker.style.color = Settings.KickerColor;
                    item.Kicker.style.unityTextOutlineColor = Settings.KickerOutlineColor;
                }
            }

            if (genshin)
            {
                item.Group.style.width = GenshinCombatTextStyle.Width;
                item.Label.style.unityFontStyleAndWeight = FontStyle.Normal;
                item.Kicker.style.unityFontStyleAndWeight = FontStyle.Normal;
                if (kind == "reaction")
                {
                    item.Label.style.color = GenshinCombatTextStyle.ReactionColor(reaction);
                }
                else if (kind == "damage" || kind == "critical" || kind == "blocked")
                    item.Label.style.color = reaction == ElementalReactionId.Overload
                        ? GenshinCombatTextStyle.ReactionColor(reaction) : GenshinCombatTextStyle.ElementColor(element);
                else if (kind == "status" && element != ElementId.None) item.Label.style.color = GenshinCombatTextStyle.ElementColor(element);
                else if (kind == "heal") item.Label.style.color = (Color)new Color32(145, 242, 124, 255);
                item.Label.style.unityTextOutlineColor = GenshinCombatTextStyle.Outline(item.Label.style.color.value);
                item.Label.style.unityTextOutlineWidth = .8f;
            }

            // Setup attribute affinity arrow for damage hits
            item.CurrentAffinity = affinity;
            var isDamage = kind == "damage" || kind == "critical" || kind == "blocked";
            if (isDamage && dotType != DotType.None &&
                (Settings ?? FloatingCombatTextSettingsSO.GetDefault()).DotDamageColor(dotType) is Color dotColor)
            {
                item.Label.style.color = dotColor;
                item.Label.style.unityTextOutlineColor = GenshinCombatTextStyle.Outline(dotColor);
            }
            var advantageSprite = (Settings != null && Settings.AdvantageArrowSprite != null) ? Settings.AdvantageArrowSprite : _advantageSprite;
            var disadvantageSprite = (Settings != null && Settings.DisadvantageArrowSprite != null) ? Settings.DisadvantageArrowSprite : _disadvantageSprite;

            if (isDamage && affinity == AttributeAffinity.Advantage)
            {
                item.Arrow.RemoveFromClassList("disadvantage");
                item.Arrow.AddToClassList("advantage");
                item.Arrow.style.display = DisplayStyle.Flex;
                if (advantageSprite != null)
                    item.Arrow.style.backgroundImage = new StyleBackground(advantageSprite);
                else if (_advantageTexture != null)
                    item.Arrow.style.backgroundImage = new StyleBackground(_advantageTexture);
            }
            else if (isDamage && affinity == AttributeAffinity.Disadvantage)
            {
                item.Arrow.RemoveFromClassList("advantage");
                item.Arrow.AddToClassList("disadvantage");
                item.Arrow.style.display = DisplayStyle.Flex;
                if (disadvantageSprite != null)
                    item.Arrow.style.backgroundImage = new StyleBackground(disadvantageSprite);
                else if (_disadvantageTexture != null)
                    item.Arrow.style.backgroundImage = new StyleBackground(_disadvantageTexture);
            }
            else
            {
                item.Arrow.RemoveFromClassList("advantage");
                item.Arrow.RemoveFromClassList("disadvantage");
                item.Arrow.style.backgroundImage = StyleKeyword.Null;
                item.Arrow.style.display = DisplayStyle.None;
            }

            var arrowSize = Settings != null ? Settings.GetArrowSize(kind) : new Vector2(kind == "critical" ? 30f : (kind == "blocked" ? 21f : 26f), kind == "critical" ? 38f : (kind == "blocked" ? 26f : 32f));
            item.Arrow.style.width = arrowSize.x;
            item.Arrow.style.height = arrowSize.y;
            item.Arrow.style.marginRight = Settings != null ? Settings.ArrowRightMargin : 6f;

            item.Label.style.fontSize = genshin ? GenshinCombatTextStyle.FontSize(kind) : CalculateFontSize(item.Label.text, kind, Settings);
            if (parts.Length > 1 && Settings != null)
                item.Kicker.style.fontSize = Settings.KickerFontSize;

            item.SetVisible(true);
            return item;
        }

        public void Release(Item item)
        {
            if (item == null) return;
            if (_active.Remove(item))
            {
                RemoveFromGeneralStack(item);
                item.ResetStyle();
                _inactive.Push(item);
            }
        }

        public void Clear()
        {
            for (var i = _active.Count - 1; i >= 0; i--)
            {
                var item = _active[i];
                RemoveFromGeneralStack(item);
                item.ResetStyle();
                _inactive.Push(item);
            }
            _active.Clear();
        }

        /// <summary>Compact Y offsets per target, oldest above newest, independent of animation.</summary>
        public void PlaceInGeneralStack(Item item, string fighterId, Vector2 anchor, Vector2 layerSize)
        {
            if (item == null || string.IsNullOrEmpty(fighterId) || _parentLayer == null) return;
            if (!_generalStacks.TryGetValue(fighterId, out var stack))
            {
                stack = new GeneralStack { Root = new VisualElement { pickingMode = PickingMode.Ignore } };
                stack.Root.AddToClassList("combat-text-stack");
                stack.Root.style.position = Position.Absolute;
                stack.Root.style.width = 280f;
                stack.Root.style.height = 0f;
                _generalStacks.Add(fighterId, stack);
                _parentLayer.Add(stack.Root);
                // Freeze the impact anchor until the stack empties: camera shake/moving actors
                // must not pull older captions around when a follow-up packet arrives.
                stack.Anchor = anchor;
                stack.LayerSize = layerSize;
                stack.RiseClearance = (Settings?.InitialRisePixels ?? 22f) + (Settings?.DriftRisePixels ?? 26f);
            }
            item.StackKey = fighterId;
            item.StackLayoutChanged = () => LayoutGeneralStack(stack);
            item.Group.style.position = Position.Absolute;
            item.Group.style.left = 0f;
            item.Group.style.top = 0f;
            item.Group.style.flexShrink = 0f;
            stack.Root.Add(item.Group);
            stack.Items.Add(item);
            LayoutGeneralStack(stack);
        }

        private void LayoutGeneralStack(GeneralStack stack)
        {
            var offset = 0f;
            stack.TopExtent = 0f;
            for (var i = stack.Items.Count - 1; i >= 0; i--)
            {
                var item = stack.Items[i];
                var fontSize = item.Label.style.fontSize.value.value;
                var labelHeight = item.Label.layout.height;
                if (float.IsNaN(labelHeight) || labelHeight <= 0f) labelHeight = fontSize;
                var groupHeight = item.Group.layout.height;
                var kickerHeight = float.IsNaN(groupHeight) ? 0f : Mathf.Max(0f, groupHeight - labelHeight);
                // Align the number. Use a compact glyph step and only the kicker's actual
                // extra height; do not reserve full line boxes or the brief scale pop.
                item.Group.style.translate = new Translate(0f, -offset - kickerHeight);
                stack.TopExtent = Mathf.Max(stack.TopExtent, offset + kickerHeight);
                if (i == stack.Items.Count - 1) stack.BottomExtent = labelHeight;
                if (i > 0)
                {
                    var nextFontSize = stack.Items[i - 1].Label.style.fontSize.value.value;
                    offset += Mathf.Max(fontSize, nextFontSize) * (Settings?.GeneralStackLineHeight ?? .72f)
                        + kickerHeight + (Settings?.GeneralStackSpacing ?? 0f);
                }
            }
            PositionGeneralStack(stack);
        }

        private static void PositionGeneralStack(GeneralStack stack)
        {
            var size = stack.Root.parent?.layout.size ?? stack.LayerSize;
            if (float.IsNaN(size.x) || float.IsNaN(size.y) || size.x <= 0 || size.y <= 0) size = stack.LayerSize;
            var anchor = new Vector2(stack.Anchor.x * size.x / Mathf.Max(1f, stack.LayerSize.x),
                stack.Anchor.y * size.y / Mathf.Max(1f, stack.LayerSize.y));
            var position = GeneralStackPosition(stack, anchor, size);
            stack.Root.style.left = position.x;
            stack.Root.style.top = position.y;
        }

        // A following row shares the stack's spacing while retaining its own projected anchor.
        internal Vector2 GeneralStackAnchorOffset(Item item, Vector2 anchor, Vector2 layerSize)
        {
            if (item.StackKey == null || !_generalStacks.TryGetValue(item.StackKey, out var stack))
                return Vector2.zero;
            var position = GeneralStackPosition(stack, anchor, layerSize);
            return position - new Vector2(stack.Root.style.left.value.value, stack.Root.style.top.value.value);
        }

        private static Vector2 GeneralStackPosition(GeneralStack stack, Vector2 anchor, Vector2 size)
        {
            var left = Mathf.Clamp(anchor.x - 140f, 4f, Mathf.Max(4f, size.x - 284f));
            var maxTop = Mathf.Max(4f, size.y - stack.BottomExtent - 4f);
            var minTop = Mathf.Min(maxTop, stack.TopExtent + stack.RiseClearance + 4f);
            return new Vector2(left, Mathf.Clamp(anchor.y, minTop, maxTop));
        }

        private void OnLayerGeometryChanged(GeometryChangedEvent evt)
        {
            foreach (var stack in _generalStacks.Values) PositionGeneralStack(stack);
        }

        private void RemoveFromGeneralStack(Item item)
        {
            if (item.StackKey == null) return;
            var key = item.StackKey;
            item.StackLayoutChanged = null;
            if (_generalStacks.TryGetValue(key, out var stack)) stack.Items.Remove(item);
            _parentLayer?.Add(item.Group);
            if (stack != null && stack.Items.Count == 0)
            {
                stack.Root.RemoveFromHierarchy();
                _generalStacks.Remove(key);
            }
            else if (stack != null) LayoutGeneralStack(stack);
        }

        public static float CalculateFontSize(string text, string kind, FloatingCombatTextSettingsSO settings = null)
        {
            var baseSize = settings != null ? settings.GetFontSize(kind) :
                           kind == "critical" ? 46f :
                           (kind == "blocked" || kind == "evade" || kind == "immunity") ? 34f :
                           kind == "heal" ? 38f :
                           kind == "reaction" ? 25f : kind == "passive" ? 23f :
                           kind == "status" ? 21f : 40f;
            var longestLine = 1;
            foreach (var line in (text ?? string.Empty).Split('\n'))
                longestLine = Mathf.Max(longestLine, line.Length);
            return Mathf.Clamp(Mathf.Min(baseSize, 320f / (longestLine * .60f)), 16f, baseSize);
        }
    }
}
