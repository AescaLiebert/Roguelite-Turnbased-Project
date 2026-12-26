using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Navigation
{
    /// <summary>
    /// Procedural, continuously moving diagonal hatch stripe overlay matching the Figma
    /// "Diagonal hatch" shader (angle, spacing, thickness, lineColor, opacity).
    /// Clips every stripe geometrically against the element's rounded-rectangle boundary
    /// so stripes NEVER bleed outside rounded pill buttons or header bars.
    /// </summary>
    [UxmlElement]
    public sealed partial class ScrollingDiagonalHatchElement : VisualElement
    {
        [UxmlAttribute("angle-degrees")]
        public float AngleDegrees { get; set; } = 128f;

        [UxmlAttribute("spacing")]
        public float Spacing { get; set; } = 20f;

        [UxmlAttribute("thickness")]
        public float Thickness { get; set; } = 12f;

        [UxmlAttribute("line-color")]
        public Color LineColor { get; set; } = Color.white;

        [UxmlAttribute("line-opacity")]
        public float LineOpacity { get; set; } = 0.14f;

        [UxmlAttribute("scroll-speed")]
        public float ScrollSpeed { get; set; } = 24f;

        [UxmlAttribute("corner-radius")]
        public float CornerRadius { get; set; } = 0f;

        /// <summary>Dynamic multiplier (e.g. boosted on button hover for extra kinetic feel).</summary>
        public float SpeedMultiplier { get; set; } = 1f;

        private float _phase;
        private double _lastTickTime;
        private IVisualElementScheduledItem _ticker;

        private readonly List<Vector2> _clipPoly = new List<Vector2>(40);
        private readonly List<Vector2> _workA = new List<Vector2>(48);
        private readonly List<Vector2> _workB = new List<Vector2>(48);
        private readonly List<Vector2> _allVerts = new List<Vector2>(512);
        private readonly List<ushort> _allIndices = new List<ushort>(1024);

        public ScrollingDiagonalHatchElement()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += OnGenerateVisualContent;
            RegisterCallback<AttachToPanelEvent>(OnAttach);
            RegisterCallback<DetachFromPanelEvent>(OnDetach);
        }

        private void OnAttach(AttachToPanelEvent _)
        {
            _lastTickTime = Time.realtimeSinceStartupAsDouble;
            _ticker?.Pause();
            _ticker = schedule.Execute(Step).Every(16);
        }

        private void OnDetach(DetachFromPanelEvent _)
        {
            _ticker?.Pause();
            _ticker = null;
        }

        private void Step()
        {
            if (panel == null || resolvedStyle.display == DisplayStyle.None) return;
            var now = Time.realtimeSinceStartupAsDouble;
            var dt = Mathf.Clamp((float)(now - _lastTickTime), 0f, 0.1f);
            _lastTickTime = now;

            var period = Mathf.Max(2f, Spacing);
            if (Mathf.Abs(ScrollSpeed * SpeedMultiplier) > 0.001f)
            {
                _phase = (_phase + ScrollSpeed * SpeedMultiplier * dt) % period;
                if (_phase < 0f) _phase += period;
                MarkDirtyRepaint();
            }
        }

        private void OnGenerateVisualContent(MeshGenerationContext context)
        {
            var rect = contentRect;
            if (rect.width <= 1f || rect.height <= 1f) return;

            var period = Mathf.Max(2f, Spacing);
            var thick = Mathf.Clamp(Thickness, 0.5f, period - 0.5f);
            var alpha = Mathf.Clamp01(LineOpacity) * LineColor.a;
            if (alpha <= 0.001f) return;

            var radius = CornerRadius;
            if (radius <= 0f)
            {
                radius = resolvedStyle.borderTopLeftRadius;
                if (radius <= 0f && parent != null)
                    radius = parent.resolvedStyle.borderTopLeftRadius;
            }
            radius = Mathf.Clamp(radius, 0f, Mathf.Min(rect.width, rect.height) * 0.5f);

            BuildRoundedRectPolygon(rect, radius, _clipPoly);
            if (_clipPoly.Count < 3) return;

            var rad = AngleDegrees * Mathf.Deg2Rad;
            var dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            var normal = new Vector2(-dir.y, dir.x);

            var c0 = new Vector2(rect.xMin, rect.yMin);
            var c1 = new Vector2(rect.xMax, rect.yMin);
            var c2 = new Vector2(rect.xMax, rect.yMax);
            var c3 = new Vector2(rect.xMin, rect.yMax);

            var n0 = Vector2.Dot(c0, normal);
            var n1 = Vector2.Dot(c1, normal);
            var n2 = Vector2.Dot(c2, normal);
            var n3 = Vector2.Dot(c3, normal);
            var minN = Mathf.Min(Mathf.Min(n0, n1), Mathf.Min(n2, n3)) - period;
            var maxN = Mathf.Max(Mathf.Max(n0, n1), Mathf.Max(n2, n3)) + period;

            var firstIndex = Mathf.FloorToInt((minN - _phase) / period);
            var lastIndex = Mathf.CeilToInt((maxN - _phase) / period);
            var count = Mathf.Clamp(lastIndex - firstIndex + 1, 0, 256);
            if (count <= 0) return;

            _allVerts.Clear();
            _allIndices.Clear();

            var halfThick = thick * 0.5f;
            for (var i = 0; i < count; i++)
            {
                var centerN = (firstIndex + i) * period + _phase;
                var lo = centerN - halfThick;
                var hi = centerN + halfThick;

                // Clip the convex rounded-rect polygon by two half-planes:
                // dot(p, normal) >= lo  AND  dot(p, normal) <= hi
                ClipPolygonHalfPlane(_clipPoly, normal, lo, true, _workA);
                if (_workA.Count < 3) continue;
                ClipPolygonHalfPlane(_workA, normal, hi, false, _workB);
                if (_workB.Count < 3) continue;

                var vBase = _allVerts.Count;
                if (vBase + _workB.Count > 60000) break;

                for (var v = 0; v < _workB.Count; v++)
                    _allVerts.Add(_workB[v]);

                for (var v = 1; v < _workB.Count - 1; v++)
                {
                    _allIndices.Add((ushort)vBase);
                    _allIndices.Add((ushort)(vBase + v));
                    _allIndices.Add((ushort)(vBase + v + 1));
                }
            }

            if (_allVerts.Count < 3 || _allIndices.Count < 3) return;

            var tint = new Color(LineColor.r, LineColor.g, LineColor.b, alpha);
            var mesh = context.Allocate(_allVerts.Count, _allIndices.Count);
            for (var i = 0; i < _allVerts.Count; i++)
            {
                var p = _allVerts[i];
                mesh.SetNextVertex(new Vertex { position = new Vector3(p.x, p.y, Vertex.nearZ), tint = tint });
            }
            for (var i = 0; i < _allIndices.Count; i++)
                mesh.SetNextIndex(_allIndices[i]);
        }

        private static void BuildRoundedRectPolygon(Rect rect, float radius, List<Vector2> output)
        {
            output.Clear();
            if (radius <= 0.5f)
            {
                output.Add(new Vector2(rect.xMin, rect.yMin));
                output.Add(new Vector2(rect.xMax, rect.yMin));
                output.Add(new Vector2(rect.xMax, rect.yMax));
                output.Add(new Vector2(rect.xMin, rect.yMax));
                return;
            }

            const int arcSegments = 6;
            AddCornerArc(output, new Vector2(rect.xMax - radius, rect.yMin + radius), radius, -Mathf.PI * 0.5f, 0f, arcSegments);
            AddCornerArc(output, new Vector2(rect.xMax - radius, rect.yMax - radius), radius, 0f, Mathf.PI * 0.5f, arcSegments);
            AddCornerArc(output, new Vector2(rect.xMin + radius, rect.yMax - radius), radius, Mathf.PI * 0.5f, Mathf.PI, arcSegments);
            AddCornerArc(output, new Vector2(rect.xMin + radius, rect.yMin + radius), radius, Mathf.PI, Mathf.PI * 1.5f, arcSegments);
        }

        private static void AddCornerArc(List<Vector2> output, Vector2 center, float radius, float startAngle, float endAngle, int segments)
        {
            for (var i = 0; i <= segments; i++)
            {
                var a = Mathf.Lerp(startAngle, endAngle, (float)i / segments);
                output.Add(new Vector2(center.x + Mathf.Cos(a) * radius, center.y + Mathf.Sin(a) * radius));
            }
        }

        private static void ClipPolygonHalfPlane(List<Vector2> input, Vector2 normal, float bound, bool keepGreaterOrEqual, List<Vector2> output)
        {
            output.Clear();
            var n = input.Count;
            if (n < 3) return;

            var prev = input[n - 1];
            var prevDist = Vector2.Dot(prev, normal) - bound;
            var prevInside = keepGreaterOrEqual ? prevDist >= 0f : prevDist <= 0f;

            for (var i = 0; i < n; i++)
            {
                var curr = input[i];
                var currDist = Vector2.Dot(curr, normal) - bound;
                var currInside = keepGreaterOrEqual ? currDist >= 0f : currDist <= 0f;

                if (currInside != prevInside)
                {
                    var denom = prevDist - currDist;
                    var t = Mathf.Abs(denom) > 1e-6f ? prevDist / denom : 0.5f;
                    output.Add(Vector2.Lerp(prev, curr, Mathf.Clamp01(t)));
                }

                if (currInside)
                    output.Add(curr);

                prev = curr;
                prevDist = currDist;
                prevInside = currInside;
            }
        }
    }

    /// <summary>
    /// Continuously scrolling seamless texture pattern layer for UI Toolkit.
    /// Uses mirrored tiling so even non-seamless grunge textures scroll infinitely with ZERO seams.
    /// Reads its source texture from a hidden sibling USS-styled element (source-element)
    /// so no duplicate static background image is drawn underneath.
    /// </summary>
    [UxmlElement]
    public sealed partial class ScrollingTexturePatternElement : VisualElement
    {
        private const string MultiplyShaderResource = "UI/MainMenuMultiplyToAlpha";
        private static readonly int TintId = Shader.PropertyToID("_Tint");

        [UxmlAttribute("source-element")]
        public string SourceElementName { get; set; }

        [UxmlAttribute("scroll-x")]
        public float ScrollSpeedX { get; set; } = 0.014f;

        [UxmlAttribute("scroll-y")]
        public float ScrollSpeedY { get; set; } = 0.008f;

        [UxmlAttribute("tile-x")]
        public float TileX { get; set; } = 1.25f;

        [UxmlAttribute("tile-y")]
        public float TileY { get; set; } = 1.25f;

        [UxmlAttribute("tint-color")]
        public Color TintColor { get; set; } = new Color(1f, 1f, 1f, 0.25f);

        [UxmlAttribute("multiply-to-alpha")]
        public bool MultiplyToAlpha { get; set; }

        [UxmlAttribute("mirror-tile")]
        public bool MirrorTile { get; set; } = true;

        private Texture2D _explicitTexture;
        private Texture2D _convertedSource;
        private RenderTexture _convertedRt;
        private Material _multiplyMaterial;
        private Vector2 _uvOffset;
        private double _lastTickTime;
        private IVisualElementScheduledItem _ticker;

        public Texture2D PatternTexture
        {
            get => _explicitTexture;
            set
            {
                _explicitTexture = value;
                ReleaseConverted();
                MarkDirtyRepaint();
            }
        }

        public ScrollingTexturePatternElement()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += OnGenerateVisualContent;
            RegisterCallback<AttachToPanelEvent>(OnAttach);
            RegisterCallback<DetachFromPanelEvent>(OnDetach);
        }

        private void OnAttach(AttachToPanelEvent _)
        {
            _lastTickTime = Time.realtimeSinceStartupAsDouble;
            _ticker?.Pause();
            _ticker = schedule.Execute(Step).Every(16);
        }

        private void OnDetach(DetachFromPanelEvent _)
        {
            _ticker?.Pause();
            _ticker = null;
            ReleaseConverted();
            if (_multiplyMaterial != null)
            {
                UnityEngine.Object.DestroyImmediate(_multiplyMaterial);
                _multiplyMaterial = null;
            }
        }

        private void Step()
        {
            if (panel == null || resolvedStyle.display == DisplayStyle.None) return;
            var now = Time.realtimeSinceStartupAsDouble;
            var dt = Mathf.Clamp((float)(now - _lastTickTime), 0f, 0.1f);
            _lastTickTime = now;

            // Mirror-tiled period is 2.0 tiles so mirrored parity loops seamlessly with zero pop.
            var wrapPeriod = MirrorTile ? 2f : 1f;
            if (Mathf.Abs(ScrollSpeedX) > 0.00001f || Mathf.Abs(ScrollSpeedY) > 0.00001f)
            {
                _uvOffset.x = (_uvOffset.x + ScrollSpeedX * dt) % wrapPeriod;
                _uvOffset.y = (_uvOffset.y + ScrollSpeedY * dt) % wrapPeriod;
                if (_uvOffset.x < 0f) _uvOffset.x += wrapPeriod;
                if (_uvOffset.y < 0f) _uvOffset.y += wrapPeriod;
                MarkDirtyRepaint();
            }
        }

        private Texture ResolveDrawableTexture(out Color vertexTint)
        {
            var raw = _explicitTexture;
            if (raw == null && !string.IsNullOrEmpty(SourceElementName) && parent != null)
                raw = parent.Q(SourceElementName)?.resolvedStyle.backgroundImage.texture;
            if (raw == null)
                raw = resolvedStyle.backgroundImage.texture;
            if (raw == null)
            {
                vertexTint = Color.clear;
                return null;
            }

            if (!MultiplyToAlpha)
            {
                vertexTint = TintColor;
                return raw;
            }

            if (_convertedSource != raw || _convertedRt == null)
                ConvertMultiplyTexture(raw);

            if (_convertedRt != null)
            {
                vertexTint = Color.white;
                return _convertedRt;
            }

            vertexTint = TintColor;
            return raw;
        }

        private void ConvertMultiplyTexture(Texture2D source)
        {
            ReleaseConverted();
            if (_multiplyMaterial == null)
            {
                var shader = Resources.Load<Shader>(MultiplyShaderResource)
                             ?? Shader.Find("Hidden/FightingAllstar/MainMenuMultiplyToAlpha");
                if (shader == null) return;
                _multiplyMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }

            var w = Mathf.Clamp(source.width, 64, 1024);
            var h = Mathf.Clamp(source.height, 64, 1024);
            _convertedRt = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32)
            {
                name = "MainMenuWallPatternAlphaRT",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Repeat,
                hideFlags = HideFlags.HideAndDontSave
            };
            _convertedRt.Create();

            _multiplyMaterial.SetColor(TintId, TintColor);

            var prevActive = RenderTexture.active;
            try
            {
                RenderTexture.active = _convertedRt;
                GL.Clear(true, true, Color.clear);
                Graphics.Blit(source, _convertedRt, _multiplyMaterial);
                _convertedSource = source;
            }
            finally
            {
                RenderTexture.active = prevActive;
            }
        }

        private void ReleaseConverted()
        {
            _convertedSource = null;
            if (_convertedRt == null) return;
            _convertedRt.Release();
            UnityEngine.Object.DestroyImmediate(_convertedRt);
            _convertedRt = null;
        }

        private void OnGenerateVisualContent(MeshGenerationContext context)
        {
            var rect = contentRect;
            if (rect.width <= 1f || rect.height <= 1f) return;

            var tex = ResolveDrawableTexture(out var tint);
            if (tex == null) return;

            var tileW = rect.width / Mathf.Max(0.25f, TileX);
            var tileH = rect.height / Mathf.Max(0.25f, TileY);
            if (tileW <= 2f || tileH <= 2f) return;

            var shiftX = _uvOffset.x * tileW;
            var shiftY = _uvOffset.y * tileH;

            // Start 2 tiles off-edge so mirrored offset [0..2) always covers the full rect.
            var startCol = -2;
            var startRow = -2;
            var cols = Mathf.CeilToInt(rect.width / tileW) + 4;
            var rows = Mathf.CeilToInt(rect.height / tileH) + 4;
            var total = Mathf.Clamp(cols * rows, 1, 256);

            var mesh = context.Allocate(total * 4, total * 6, tex);
            var region = mesh.uvRegion;

            var quadIndex = 0;
            for (var ri = 0; ri < rows && quadIndex < total; ri++)
            {
                var rowIdx = startRow + ri;
                var y0 = rect.yMin + rowIdx * tileH + shiftY;
                var y1 = y0 + tileH;
                var flipV = MirrorTile && ((rowIdx & 1) != 0);

                var vTop = flipV ? region.yMin : region.yMax;
                var vBottom = flipV ? region.yMax : region.yMin;

                for (var ci = 0; ci < cols && quadIndex < total; ci++)
                {
                    var colIdx = startCol + ci;
                    var x0 = rect.xMin + colIdx * tileW + shiftX;
                    var x1 = x0 + tileW;
                    var flipU = MirrorTile && ((colIdx & 1) != 0);

                    var uLeft = flipU ? region.xMax : region.xMin;
                    var uRight = flipU ? region.xMin : region.xMax;

                    var vBase = (ushort)(quadIndex * 4);
                    mesh.SetNextVertex(new Vertex { position = new Vector3(x0, y0, Vertex.nearZ), tint = tint, uv = new Vector2(uLeft, vTop) });
                    mesh.SetNextVertex(new Vertex { position = new Vector3(x1, y0, Vertex.nearZ), tint = tint, uv = new Vector2(uRight, vTop) });
                    mesh.SetNextVertex(new Vertex { position = new Vector3(x1, y1, Vertex.nearZ), tint = tint, uv = new Vector2(uRight, vBottom) });
                    mesh.SetNextVertex(new Vertex { position = new Vector3(x0, y1, Vertex.nearZ), tint = tint, uv = new Vector2(uLeft, vBottom) });

                    mesh.SetNextIndex(vBase);
                    mesh.SetNextIndex((ushort)(vBase + 1));
                    mesh.SetNextIndex((ushort)(vBase + 2));
                    mesh.SetNextIndex(vBase);
                    mesh.SetNextIndex((ushort)(vBase + 2));
                    mesh.SetNextIndex((ushort)(vBase + 3));
                    quadIndex++;
                }
            }
        }
    }
}
