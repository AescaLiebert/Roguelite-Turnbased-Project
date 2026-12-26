using FightingAllstar.Core.Content;
using UnityEngine;
using UnityEngine.Rendering;

namespace FightingAllstar.Presentation.Combat
{
    public sealed partial class ActorVisualEffect
    {
        private ArtifactSet? _activeArtifact;
        private GameObject _artifactRoot;
        private Mesh _artifactMesh;
        private Material _artifactMaterial;
        private float _artifactStarted;
        private bool _artifactEntering;
        private static readonly int ArtifactTime = Shader.PropertyToID("_AgeAndPulse");

        public void SynchronizeArtifact(ArtifactSet? set)
        {
            if (_activeArtifact == set) return;
            _activeArtifact = set;
            if (!set.HasValue)
            {
                if (_artifactRoot != null) _artifactRoot.SetActive(false);
                return;
            }

            Ensure();
            if (_artifactRoot == null) BuildArtifact();
            _artifactStarted = Time.unscaledTime;
            _artifactEntering = !_hidden;
            _artifactMaterial.SetFloat("_Set", (int)set.Value);
            _artifactMaterial.SetColor("_Tint", set == ArtifactSet.Striker ? _settings.Striker :
                set == ArtifactSet.Bulwark ? _settings.Bulwark : _settings.Lifebloom);
            EvaluateArtifact(_artifactStarted);
            _artifactRoot.SetActive(!_hidden);
        }

        private void EvaluateArtifact(float now)
        {
            if (!_activeArtifact.HasValue || _hidden) return;
            var age = now - _artifactStarted;
            // Starting value: one short lift, then only the staggered idle glints.
            var t = Mathf.Clamp01(age / .58f);
            var pulse = _artifactEntering ? Mathf.Sin(Mathf.PI * t) : 0f;
            _artifactMaterial.SetVector(ArtifactTime, new Vector4(age, pulse, 0, 0));
        }

        private void BuildArtifact()
        {
            _artifactRoot = new GameObject("AVE Artifact");
            _artifactRoot.transform.SetParent(transform, false);
            _artifactRoot.transform.localPosition = Vector3.up * _groundOffset;

            // One draw for both wisps and all sparks. The shader expands the corners in view space.
            const int count = 12;
            var vertices = new Vector3[count * 4];
            var indices = new int[count * 6];
            for (var i = 0; i < count; i++)
            {
                var v = i * 4;
                vertices[v] = new Vector3(-1, -1, i);
                vertices[v+1] = new Vector3(-1, 1, i);
                vertices[v+2] = new Vector3(1, 1, i);
                vertices[v+3] = new Vector3(1, -1, i);
                var k = i * 6;
                indices[k] = v; indices[k+1] = v+1; indices[k+2] = v+2;
                indices[k+3] = v; indices[k+4] = v+2; indices[k+5] = v+3;
            }
            _artifactMesh = new Mesh { name = "AVE Artifact Motes", hideFlags = HideFlags.DontSave };
            _artifactMesh.vertices = vertices;
            _artifactMesh.triangles = indices;
            _artifactMesh.bounds = new Bounds(Vector3.up * (.4f * _height), Vector3.one * _height);
            _artifactRoot.AddComponent<MeshFilter>().sharedMesh = _artifactMesh;
            _artifactMaterial = new Material(Resources.Load<Shader>("ArtifactAura")) { hideFlags = HideFlags.DontSave };
            _artifactMaterial.SetFloat("_Height", _height);
            _artifactMaterial.SetFloat("_Radius", Mathf.Clamp(_bodyRadius, _height * .19f, _height * .31f));
            var renderer = _artifactRoot.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _artifactMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private void DisposeArtifact()
        {
            ActorVisualEffectGeometry.Release(_artifactRoot);
            ActorVisualEffectGeometry.Release(_artifactMesh);
            ActorVisualEffectGeometry.Release(_artifactMaterial);
        }
    }
}
