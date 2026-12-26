using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FightingAllstar.Presentation.Combat
{
    /// <summary>One activation wave per continuous Rage Art, followed by a mesh-bound ember rim.</summary>
    internal sealed class TekkenRageArtStatusVisual
    {
        private static readonly int Age = Shader.PropertyToID("_RageAge");
        private readonly GameObject _root;
        private readonly Material _flame, _rim;
        private readonly Mesh _strips;
        private readonly AudioSource _source;
        private readonly List<GameObject> _shells = new List<GameObject>();
        private bool _active, _hidden, _entering;
        private float _started;

        public static TekkenRageArtStatusVisual Create(Transform actor, float height, float ground, float radius)
            => new TekkenRageArtStatusVisual(actor, height, ground, radius);

        private TekkenRageArtStatusVisual(Transform actor, float height, float ground, float radius)
        {
            _root = new GameObject("AVE Tekken Rage Art");
            _root.transform.SetParent(actor, false);
            _root.transform.localPosition = Vector3.up * (ground + height * .53f);
            _root.SetActive(false);
            _flame = new Material(Resources.Load<Shader>("TekkenRageArtFlame")) { hideFlags = HideFlags.DontSave };
            _rim = new Material(Resources.Load<Shader>("TekkenRageArtRim")) { hideFlags = HideFlags.DontSave };
            _flame.SetFloat("_Height", height);
            _flame.SetFloat("_Width", Mathf.Clamp(radius / height, .18f, .32f));
            _rim.SetFloat("_Height", height);
            _strips = BuildStrips(height);
            _root.AddComponent<MeshFilter>().sharedMesh = _strips;
            Configure(_root.AddComponent<MeshRenderer>(), _flame);
            _source = _root.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0;

            var model = actor.Find("Model") ?? actor;
            foreach (var renderer in model.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || ActorVisualEffect.IsEffectRenderer(renderer)) continue;
                var skin = renderer as SkinnedMeshRenderer;
                var mesh = skin != null ? skin.sharedMesh : renderer.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null || (skin == null && !(renderer is MeshRenderer))) continue;

                // Follow animated bones or the original mesh transform. Never replace a fighter material.
                var shell = new GameObject("AVE Rage Art Rim");
                shell.layer = renderer.gameObject.layer;
                shell.transform.SetParent(renderer.transform, false);
                Renderer outline;
                if (skin != null)
                {
                    var copy = shell.AddComponent<SkinnedMeshRenderer>();
                    copy.sharedMesh = mesh;
                    copy.bones = skin.bones;
                    copy.rootBone = skin.rootBone;
                    copy.localBounds = skin.localBounds;
                    outline = copy;
                }
                else
                {
                    shell.AddComponent<MeshFilter>().sharedMesh = mesh;
                    outline = shell.AddComponent<MeshRenderer>();
                }
                Configure(outline, _rim);
                if (mesh.subMeshCount > 1)
                {
                    var materials = new Material[mesh.subMeshCount];
                    for (var i = 0; i < materials.Length; i++) materials[i] = _rim;
                    outline.sharedMaterials = materials;
                }
                _shells.Add(shell);
            }
        }

        private static void Configure(Renderer renderer, Material material)
        {
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }

        public void Synchronize(bool active, bool hidden)
        {
            if (_active == active) { SetHidden(hidden); return; }
            _active = active;
            _hidden = hidden;
            _entering = active && !hidden;
            _started = Time.unscaledTime;
            UpdateVisibility();
            Evaluate(_started);
            if (_entering && Application.isPlaying && _source.isActiveAndEnabled)
            {
                var library = SFXLibrary.Load();
                if (library != null)
                {
                    library.ApplyChannel(_source, AudioChannel.SFX);
                    library.tekkenRageArtActivate.PlayOneShot(_source);
                }
            }
        }

        public void SetHidden(bool hidden)
        {
            if (hidden == _hidden) return;
            _hidden = hidden;
            if (hidden) ClearEnter();
            UpdateVisibility();
            Evaluate(Time.unscaledTime);
        }

        private void UpdateVisibility()
        {
            var visible = _active && !_hidden;
            if (_root != null) _root.SetActive(visible);
            foreach (var shell in _shells) if (shell != null) shell.SetActive(visible);
        }

        public void ClearEnter()
        {
            _entering = false;
            if (_source != null && _source.isPlaying) _source.Stop();
        }

        public void Evaluate(float now)
        {
            if (!_active || _hidden) return;
            var age = Mathf.Max(0, now - _started);
            var clock = new Vector4(age, _entering ? age : 1f, 0, 0);
            _flame.SetVector(Age, clock);
            _rim.SetVector(Age, clock);
        }

        // One draw for four sweeping brush strokes and the rising flame/smoke particles.
        // Position encodes distance along the strip, side, and strip index.
        private static Mesh BuildStrips(float height)
        {
            var points = new List<Vector3>();
            var triangles = new List<int>();
            for (var strip = 0; strip < 24; strip++)
            {
                var steps = strip < 4 ? 112 : 1;
                for (var i = 0; i <= steps; i++)
                {
                    var v = points.Count;
                    points.Add(new Vector3((float)i / steps, -1, strip));
                    points.Add(new Vector3((float)i / steps, 1, strip));
                    if (i == steps) continue;
                    triangles.Add(v); triangles.Add(v+1); triangles.Add(v+2);
                    triangles.Add(v+1); triangles.Add(v+3); triangles.Add(v+2);
                }
            }
            var mesh = new Mesh { name = "AVE Rage Art Trails", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(points);
            mesh.SetTriangles(triangles, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (height * 3.8f));
            return mesh;
        }

        public void Dispose()
        {
            foreach (var shell in _shells) ActorVisualEffectGeometry.Release(shell);
            ActorVisualEffectGeometry.Release(_root);
            ActorVisualEffectGeometry.Release(_strips);
            ActorVisualEffectGeometry.Release(_flame);
            ActorVisualEffectGeometry.Release(_rim);
        }
    }
}
