using UnityEngine;

namespace FightingAllstar.Presentation.Combat
{
    /// <summary>Optional prefab-owned visual envelope. The presenter owns every clock and lifetime.</summary>
    public abstract class BattleEntityVisualTimeline : MonoBehaviour
    {
        public virtual bool UsesPresenterEffects => true;
        public abstract void Initialize(Renderer[] renderers);
        public virtual float EvaluateVisibility(BattleEntityVisualState state, float elapsed, float duration, float fallback) => fallback;
        public virtual void OnState(BattleEntityVisualState state, float presentationTime) { }
        public virtual void OnAction(Vector3 targetWorldPosition, float presentationTime) { }
        public virtual void OnAbsorb(Vector3 worldPosition, float presentationTime) { }
        public abstract void Sample(BattleEntityVisualState state, float elapsed, float duration,
            float presentationTime, float visibility, float pulse);
        public abstract void Clear();
    }
}
