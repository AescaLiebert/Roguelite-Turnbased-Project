using UnityEngine;

namespace FightingAllstar.Presentation.Combat
{
    /// <summary>One instanced field. The battle owns its lifetime, including early removal.</summary>
    [RequireComponent(typeof(MeshRenderer))]
    public sealed class InspirationFieldVisual : MonoBehaviour
    {
        public const float EnterSeconds = .68f;
        public const float ExitSeconds = .65f;
        private static readonly int Age = Shader.PropertyToID("_Age");
        private static readonly int Fade = Shader.PropertyToID("_Exit");
        private MeshRenderer _surface;
        private MaterialPropertyBlock _properties;
        private float _age;
        private float _exit;
        private bool _exiting;

        private void OnEnable() => Play();

        public void Play(bool settled = false)
        {
            _exiting = false;
            Sample(settled ? EnterSeconds : 0f, 0f);
        }

        public void Exit() => _exiting = true;

        private void Update()
        {
            var dt = Time.unscaledDeltaTime;
            Sample(_age + dt, _exiting ? _exit + dt / ExitSeconds : 0f);
            if (_exit >= 1f) Destroy(gameObject);
        }

        // Absolute time also allows edit-mode frame inspection without simulating particles.
        public void Sample(float age, float exit)
        {
            if (_surface == null) _surface = GetComponent<MeshRenderer>();
            _properties ??= new MaterialPropertyBlock();
            _age = Mathf.Max(0f, age);
            _exit = Mathf.Clamp01(exit);
            _properties.SetFloat(Age, _age);
            _properties.SetFloat(Fade, _exit);
            _surface.SetPropertyBlock(_properties);
        }
    }
}
