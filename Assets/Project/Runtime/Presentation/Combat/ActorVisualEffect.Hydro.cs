using System.Collections.Generic;
using UnityEngine;

namespace FightingAllstar.Presentation.Combat
{
    public sealed partial class ActorVisualEffect
    {
        private HydroSwordOrbitVisual _hydro;

        public bool HasHydroVisual => _hydro != null && _hydro.Active;
        public int ActiveHydroCount => _hydro != null && _hydro.Active ? 1 : 0;
        public int ActiveHydroEnterCount => _hydro != null && _hydro.Active && _hydro.Entering ? 1 : 0;
        public int ExitingHydroCount => _hydro != null && _hydro.Exiting ? 1 : 0;
        public int ActiveHydroSwordCount => _hydro != null ? _hydro.ActiveSwordCount : 0;
        public bool IsHydroVolleyActive => _hydro != null && _hydro.VolleyActive;

        private HydroSwordOrbitVisual EnsureHydro()
        {
            if (_hydro != null) return _hydro;
            var prefab = Resources.Load<GameObject>("HydroSwordOrbit");
            GameObject instance;
            if (prefab != null)
            {
                instance = Instantiate(prefab, transform, false);
                instance.name = "AVE HydroSwords";
                instance.hideFlags = HideFlags.DontSave;
            }
            else
            {
                instance = new GameObject("AVE HydroSwords");
                instance.transform.SetParent(transform, false);
                instance.hideFlags = HideFlags.DontSave;
            }
            _hydro = instance.GetComponent<HydroSwordOrbitVisual>() ?? instance.AddComponent<HydroSwordOrbitVisual>();
            _hydro.Configure(_height, _bodyRadius, _groundOffset);
            _hydro.SetHidden(_hidden);
            return _hydro;
        }

        private void SynchronizeHydro(HashSet<ActorVisualEffectKind> desired)
        {
            var wantGuhua = desired.Contains(ActorVisualEffectKind.GuhuaSword);
            var wantRaincutter = desired.Contains(ActorVisualEffectKind.Raincutter);
            if (!wantGuhua && !wantRaincutter)
            {
                if (_hydro != null) _hydro.SetStates(false, false);
                return;
            }
            EnsureHydro().SetStates(wantGuhua, wantRaincutter);
        }

        private void EnterHydro(ActorVisualEffectKind kind)
        {
            EnsureHydro().Enter(kind == ActorVisualEffectKind.Raincutter);
        }

        /// <summary>Trigger Raincutter coordinated follow-up or Guhua Sword consume volley toward target.</summary>
        public void TriggerHydroVolley(Vector3 targetWorldPosition, bool isGuhuaConsume = false)
        {
            if (!isActiveAndEnabled) return;
            Ensure();
            EnsureHydro().TriggerVolley(targetWorldPosition, isGuhuaConsume);
        }

        private void EvaluateHydro(float now, Camera camera)
        {
            if (_hydro != null) _hydro.Evaluate(now, camera);
        }

        private void ClearHydro()
        {
            if (_hydro != null) _hydro.SetImmediateInactive();
        }

        private void DisposeHydro()
        {
            if (_hydro != null)
            {
                ActorVisualEffectGeometry.Release(_hydro.gameObject);
                _hydro = null;
            }
        }
    }
}
