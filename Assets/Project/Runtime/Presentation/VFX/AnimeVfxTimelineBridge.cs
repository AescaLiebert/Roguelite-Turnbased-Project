using FightingAllstar.Presentation.Combat;
using UnityEngine;

namespace FightingAllstar.Presentation.VFX
{
    /// <summary>
    /// Bridges any Standard VFX Graph prefab (with AnimeVfxController) into Fighting Allstar's
    /// BattleEntityPresentationProfile lifecycle (Appearing -> OnEnter, Acting -> OnAct, Despawning -> OnExit).
    /// </summary>
    [RequireComponent(typeof(AnimeVfxController))]
    public sealed class AnimeVfxTimelineBridge : BattleEntityVisualTimeline
    {
        private AnimeVfxController _controller;
        private BattleEntityVisualState _lastState = (BattleEntityVisualState)(-1);
        private float _lastSampleTime;

        public override bool UsesPresenterEffects => false;

        private AnimeVfxController Controller
        {
            get
            {
                if (_controller == null) _controller = GetComponent<AnimeVfxController>();
                return _controller;
            }
        }

        public override void Initialize(Renderer[] renderers)
        {
            _lastState = (BattleEntityVisualState)(-1);
            _lastSampleTime = 0f;
            if (Controller != null)
                Controller.ApplyElement(Controller.element, Controller.intensityMultiplier);
        }

        public override float EvaluateVisibility(BattleEntityVisualState state, float elapsed, float duration, float fallback)
        {
            if (state == BattleEntityVisualState.Appearing)
                return Mathf.Clamp01(elapsed / Mathf.Max(0.05f, duration * 0.20f));
            if (state == BattleEntityVisualState.Despawning || state == BattleEntityVisualState.Breaking)
                return 1f - Mathf.Clamp01(elapsed / Mathf.Max(0.05f, duration));
            return 1f;
        }

        public override void OnState(BattleEntityVisualState state, float presentationTime)
        {
            if (_lastState == state) return;
            _lastState = state;
            _lastSampleTime = presentationTime;

            var ctrl = Controller;
            if (ctrl == null) return;

            switch (state)
            {
                case BattleEntityVisualState.Appearing:
                    ctrl.TriggerEnter();
                    break;
                case BattleEntityVisualState.Despawning:
                case BattleEntityVisualState.Breaking:
                    ctrl.TriggerExit();
                    break;
            }
        }

        public override void OnAction(Vector3 targetWorldPosition, float presentationTime)
        {
            var ctrl = Controller;
            if (ctrl == null) return;
            var dir = (targetWorldPosition - transform.position);
            dir.y = 0f;
            var normal = dir.sqrMagnitude > 0.001f ? -dir.normalized : Vector3.up;
            ctrl.TriggerAct(targetWorldPosition, normal);
        }

        public override void Sample(BattleEntityVisualState state, float elapsed, float duration,
            float presentationTime, float visibility, float pulse)
        {
            var ctrl = Controller;
            if (ctrl == null) return;

            ctrl.SetVisibility(visibility);

            // In deterministic offscreen preview mode, advance VFX Graph explicitly when time moves forward.
            if (!Application.isPlaying)
            {
                var dt = presentationTime - _lastSampleTime;
                if (dt > 0.0001f)
                {
                    var steps = (uint)Mathf.Clamp(Mathf.CeilToInt(dt * 60f), 1, 120);
                    ctrl.SimulateDeterministic(dt / steps, steps);
                    _lastSampleTime = presentationTime;
                }
            }
        }

        public override void Clear()
        {
            _lastState = (BattleEntityVisualState)(-1);
            _lastSampleTime = 0f;
            if (Controller != null)
                Controller.ResetForPool();
        }
    }
}
