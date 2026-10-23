using UnityEngine;

namespace FightingAllstar.Presentation.Combat
{
    /// <summary>Deterministic fixed-root construction, three hit rings, and owned low-cost fragments.</summary>
    public sealed class JadeScreenVisualTimeline : BattleEntityVisualTimeline
    {
        // Starting values: entry is fully assembled at 1.35 s. Scrub, rapid hits, Skip and
        // removal checks must pass without extending combat gates or moving the team root.
        [Min(0)] public float visibleStart = .27f;
        [Min(.01f)] public float visibleEnd = .52f;
        [Min(0)] public float revealStart = .55f;
        [Min(.01f)] public float revealEnd = 1.10f;
        [Min(0)] public float entryFlash = .35f;
        [Min(.01f)] public float rippleDuration = .42f;
        public Transform constructionRing;
        public Renderer constructionRingRenderer;
        public Transform[] shards;
        public Renderer[] shardRenderers;

        private struct Ripple { public Vector2 uv; public float time; public bool active; }
        private readonly Ripple[] _ripples = new Ripple[3];
        private MaterialPropertyBlock _properties;
        private bool _initialized;
        private Renderer[] _renderers;
        private Renderer _veil;
        private int _nextRipple;
        private Vector3 _uvOrigin, _uvEdgeA, _uvEdgeB;
        private Vector2 _uvAtOrigin, _uvDeltaA, _uvDeltaB;
        private float _uvAA, _uvAB, _uvBB, _uvDet;
        private bool _hasUvProjection;
        private Vector3 _ringPosition, _ringScale;
        private Quaternion _ringRotation;
        private Vector3[] _shardPositions, _shardScales;
        private Quaternion[] _shardRotations;
        private float _reveal = 1, _removalReveal = 1;

        private static readonly int Visibility = Shader.PropertyToID("_Visibility");
        private static readonly int Pulse = Shader.PropertyToID("_Pulse");
        private static readonly int Reveal = Shader.PropertyToID("_Reveal");
        private static readonly int Breakup = Shader.PropertyToID("_Breakup");
        private static readonly int EntryGlow = Shader.PropertyToID("_EntryGlow");
        private static readonly int[] HitPositions = { Shader.PropertyToID("_HitPosition"), Shader.PropertyToID("_HitPosition1"), Shader.PropertyToID("_HitPosition2") };
        private static readonly int[] HitStrengths = { Shader.PropertyToID("_HitStrength"), Shader.PropertyToID("_HitStrength1"), Shader.PropertyToID("_HitStrength2") };
        private static readonly int[] HitRadii = { Shader.PropertyToID("_HitRadius"), Shader.PropertyToID("_HitRadius1"), Shader.PropertyToID("_HitRadius2") };

        public override bool UsesPresenterEffects => false;
        public int ActiveRippleCount { get; private set; }
        public float RevealAmount => _reveal;

        public override float EvaluateVisibility(BattleEntityVisualState state, float elapsed, float duration, float fallback)
        { return state == BattleEntityVisualState.Appearing ? Smooth(Mathf.InverseLerp(visibleStart, Mathf.Max(visibleStart + .01f, visibleEnd), elapsed)) : fallback; }

        public override void Initialize(Renderer[] renderers)
        {
            if (_properties == null) _properties = new MaterialPropertyBlock();
            _renderers = renderers;
            if (_initialized) { Clear(); return; }
            _initialized = true;
            _veil = null;
            if (_renderers != null)
                foreach (var renderer in _renderers)
                    if (renderer != null)
                        foreach (var material in renderer.sharedMaterials)
                            if (material != null && material.shader != null && material.shader.name == "FightingAllstar/JadeScreenVeil")
                            { _veil = renderer; break; }
            CacheUvProjection();
            if (constructionRing != null)
            {
                _ringPosition = constructionRing.localPosition; _ringScale = constructionRing.localScale;
                _ringRotation = constructionRing.localRotation;
            }
            var count = shards != null ? shards.Length : 0;
            _shardPositions = new Vector3[count]; _shardScales = new Vector3[count]; _shardRotations = new Quaternion[count];
            for (var i = 0; i < count; i++) if (shards[i] != null)
            { _shardPositions[i] = shards[i].localPosition; _shardScales[i] = shards[i].localScale; _shardRotations[i] = shards[i].localRotation; }
            Clear();
        }

        private void CacheUvProjection()
        {
            _hasUvProjection = false;
            var filter = _veil != null ? _veil.GetComponent<MeshFilter>() : null;
            var mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null || !mesh.isReadable) return;
            var vertices = mesh.vertices; var uv = mesh.uv;
            if (vertices.Length < 3 || uv.Length != vertices.Length) return;
            var origin = 0; var a = 0; var b = 0;
            for (var i = 1; i < uv.Length; i++)
                if (uv[i].x + uv[i].y < uv[origin].x + uv[origin].y) origin = i;
            var distance = 0f;
            for (var i = 0; i < uv.Length; i++)
            { var d = (uv[i] - uv[origin]).sqrMagnitude; if (d > distance) { distance = d; a = i; } }
            var area = 0f; var edge = uv[a] - uv[origin];
            for (var i = 0; i < uv.Length; i++)
            {
                var other = uv[i] - uv[origin]; var d = Mathf.Abs(edge.x * other.y - edge.y * other.x);
                if (d > area) { area = d; b = i; }
            }
            _uvOrigin = vertices[origin]; _uvEdgeA = vertices[a] - _uvOrigin; _uvEdgeB = vertices[b] - _uvOrigin;
            _uvAtOrigin = uv[origin]; _uvDeltaA = uv[a] - _uvAtOrigin; _uvDeltaB = uv[b] - _uvAtOrigin;
            _uvAA = Vector3.Dot(_uvEdgeA, _uvEdgeA); _uvAB = Vector3.Dot(_uvEdgeA, _uvEdgeB); _uvBB = Vector3.Dot(_uvEdgeB, _uvEdgeB);
            _uvDet = _uvAA * _uvBB - _uvAB * _uvAB; _hasUvProjection = area > .0001f && _uvDet > .000001f;
        }

        private Vector2 HitUv(Vector3 world)
        {
            if (!_hasUvProjection || _veil == null) return new Vector2(.5f, .5f);
            var p = _veil.transform.InverseTransformPoint(world) - _uvOrigin;
            var pa = Vector3.Dot(p, _uvEdgeA); var pb = Vector3.Dot(p, _uvEdgeB);
            var uv = _uvAtOrigin + _uvDeltaA * ((pa * _uvBB - pb * _uvAB) / _uvDet)
                + _uvDeltaB * ((pb * _uvAA - pa * _uvAB) / _uvDet);
            return new Vector2(Mathf.Clamp(uv.x, .025f, .975f), Mathf.Clamp(uv.y, .025f, .975f));
        }

        public override void OnState(BattleEntityVisualState state, float presentationTime)
        {
            if (state == BattleEntityVisualState.Breaking || state == BattleEntityVisualState.Despawning)
            { _removalReveal = _reveal; ClearRipples(); }
        }
        public override void OnAbsorb(Vector3 worldPosition, float presentationTime)
        {
            _ripples[_nextRipple] = new Ripple { uv = HitUv(worldPosition), time = presentationTime, active = true };
            _nextRipple = (_nextRipple + 1) % _ripples.Length;
        }

        public override void Sample(BattleEntityVisualState state, float elapsed, float duration,
            float presentationTime, float visibility, float pulse)
        {
            var appearing = state == BattleEntityVisualState.Appearing;
            var breaking = state == BattleEntityVisualState.Breaking;
            var removing = breaking || state == BattleEntityVisualState.Despawning;
            var progress = Mathf.Clamp01(elapsed / Mathf.Max(.01f, duration));
            _reveal = appearing ? Smooth(Mathf.InverseLerp(revealStart, Mathf.Max(revealStart + .01f, revealEnd), elapsed)) : removing ? _removalReveal : 1;
            var glow = appearing ? Mathf.Exp(-Mathf.Pow((elapsed - entryFlash) / .16f, 2)) * .65f : 0;
            if (appearing) glow = Mathf.Max(glow, Mathf.Sin(_reveal * Mathf.PI) * .35f);
            var breakup = breaking ? Smooth(progress) : 0;
            ActiveRippleCount = 0;
            if (_renderers != null) foreach (var renderer in _renderers)
            {
                if (renderer == null) continue;
                renderer.GetPropertyBlock(_properties); _properties.SetFloat(Reveal, _reveal);
                _properties.SetFloat(Breakup, breakup); _properties.SetFloat(EntryGlow, glow);
                renderer.SetPropertyBlock(_properties);
            }
            if (_veil != null)
            {
                _veil.GetPropertyBlock(_properties);
                for (var i = 0; i < _ripples.Length; i++)
                {
                    var ripple = _ripples[i]; var age = Mathf.Max(0, presentationTime - ripple.time);
                    var t = Mathf.Clamp01(age / Mathf.Max(.01f, rippleDuration));
                    var strength = ripple.active && !removing && age < rippleDuration ? (1 - t) * Mathf.Min(1, t * 12 + .15f) : 0;
                    if (strength > 0) ActiveRippleCount++;
                    else if (ripple.active) { ripple.active = false; _ripples[i] = ripple; }
                    _properties.SetVector(HitPositions[i], new Vector4(ripple.uv.x, ripple.uv.y, 0, 0));
                    _properties.SetFloat(HitStrengths[i], strength); _properties.SetFloat(HitRadii[i], .025f + t * 1.8f);
                }
                _veil.SetPropertyBlock(_properties);
            }
            SampleEffects(appearing, breaking, elapsed, duration);
        }

        private void SampleEffects(bool appearing, bool breaking, float elapsed, float duration)
        {
            var entry = Mathf.Clamp01(elapsed / .85f); var release = Mathf.Clamp01(elapsed / Mathf.Max(.01f, duration));
            if (constructionRing != null)
            {
                constructionRing.localPosition = _ringPosition; constructionRing.localRotation = _ringRotation;
                constructionRing.localScale = _ringScale * (appearing ? Mathf.Lerp(.3f, 1.5f, entry) : 1);
                SetEffect(constructionRingRenderer, appearing ? Mathf.Sin(Mathf.Clamp01(elapsed / .7f) * Mathf.PI) * .58f : 0);
            }
            if (shards == null) return;
            for (var i = 0; i < shards.Length; i++)
            {
                var shard = shards[i]; if (shard == null) continue;
                var t = breaking ? release : appearing ? entry : 0; var phase = i * 2.399963f;
                var direction = new Vector3(Mathf.Cos(phase), 0, Mathf.Sin(phase));
                var displacement = Vector3.zero;
                if (appearing) displacement = Vector3.up * (entry * (1.25f + (i % 3) * .24f)) + direction * (entry * .42f);
                else if (breaking) displacement = Vector3.up * (1.2f + Mathf.Sin(phase) * .4f + t * .5f - t * t * 2.2f) + direction * (t * 1.1f);
                shard.localPosition = _shardPositions[i] + displacement;
                shard.localRotation = _shardRotations[i] * Quaternion.Euler(t * (65 + i * 7), t * 35, t * (i % 2 == 0 ? 80 : -80));
                shard.localScale = _shardScales[i] * Mathf.Max(.001f, 1 - t * .65f);
                var opacity = appearing ? Mathf.Sin(entry * Mathf.PI) * .75f : breaking ? (1 - release) * .72f : 0;
                SetEffect(shardRenderers != null && i < shardRenderers.Length ? shardRenderers[i] : null, opacity);
            }
        }
        private void SetEffect(Renderer renderer, float visibility)
        {
            if (renderer == null) return;
            renderer.enabled = visibility > .0001f;
            if (_properties == null) return;
            renderer.GetPropertyBlock(_properties); _properties.SetFloat(Visibility, Mathf.Clamp01(visibility));
            _properties.SetFloat(Pulse, 0); renderer.SetPropertyBlock(_properties);
        }
        private static float Smooth(float t) => t * t * (3 - 2 * t);
        private void ClearRipples()
        { for (var i = 0; i < _ripples.Length; i++) _ripples[i] = default; ActiveRippleCount = 0; _nextRipple = 0; }
        public override void Clear()
        {
            ClearRipples(); _reveal = _removalReveal = 1;
            if (_properties != null && _renderers != null) foreach (var renderer in _renderers)
            {
                if (renderer == null) continue;
                renderer.GetPropertyBlock(_properties); _properties.SetFloat(Reveal, 1);
                _properties.SetFloat(Breakup, 0); _properties.SetFloat(EntryGlow, 0);
                for (var i = 0; i < _ripples.Length; i++) _properties.SetFloat(HitStrengths[i], 0);
                renderer.SetPropertyBlock(_properties);
            }
            SetEffect(constructionRingRenderer, 0);
            if (_initialized && constructionRing != null)
            { constructionRing.localPosition = _ringPosition; constructionRing.localRotation = _ringRotation; constructionRing.localScale = _ringScale; }
            if (shardRenderers != null) foreach (var renderer in shardRenderers) SetEffect(renderer, 0);
            if (_initialized && shards != null) for (var i = 0; i < shards.Length; i++) if (shards[i] != null)
            { shards[i].localPosition = _shardPositions[i]; shards[i].localRotation = _shardRotations[i]; shards[i].localScale = _shardScales[i]; }
        }
    }
}
