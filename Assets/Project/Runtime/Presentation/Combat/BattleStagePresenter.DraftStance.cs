using System.Collections.Generic;
using FightingAllstar.Core.Combat;
using UnityEngine;

namespace FightingAllstar.Presentation.Combat
{
    public sealed partial class BattleStagePresenter
    {
        private readonly Dictionary<string, ActorDraftStanceController> _draftStances =
            new Dictionary<string, ActorDraftStanceController>();
        private readonly Dictionary<string, GameObject> _draftReadyAuras =
            new Dictionary<string, GameObject>();

        public void ConfigureDraftStance(string id, string definitionId, ActorPresentationProfile profile,
            AnimationClip idleClip, AnimationClip stanceReadyClip, AnimationClip ultStanceReadyClip, Color accentColor)
        {
            if (string.IsNullOrEmpty(id)) return;
            var controller = GetOrCreateDraftStance(id);
            controller?.Configure(definitionId, profile, idleClip, stanceReadyClip, ultStanceReadyClip, accentColor);
        }

        public ActorDraftStance GetDraftStance(string id) =>
            !string.IsNullOrEmpty(id) && _draftStances.TryGetValue(id, out var controller) && controller != null
                ? controller.CurrentStance
                : ActorDraftStance.Idle;

        public void SetDraftStance(string id, ActorDraftStance stance, bool flashModel = false, Color? flashColor = null)
        {
            if (string.IsNullOrEmpty(id) || !TryView(id, out var view) || !view.gameObject.activeInHierarchy) return;
            var controller = GetOrCreateDraftStance(id);
            if (controller == null) return;

            var isUlt = stance == ActorDraftStance.UltimateReady;
            var defaultFlash = isUlt ? new Color(1f, .95f, .68f) : Color.white;
            controller.SetStance(stance, flashModel, flashColor ?? defaultFlash);

            if (flashModel && stance != ActorDraftStance.Idle)
            {
                Pulse(id, isUlt ? new Color(1f, .86f, .35f) : new Color(.85f, .97f, 1f));
                PlayCue(isUlt ? SfxCue.UltimateLeadIn : SfxCue.DraftReadyStance);
            }

            SetDraftReadyAura(id, stance);
        }

        public void FlashModel(string id, Color color, bool intense = false)
        {
            if (string.IsNullOrEmpty(id) || !TryView(id, out var view) || !view.gameObject.activeInHierarchy) return;
            GetOrCreateDraftStance(id)?.TriggerModelFlash(color, intense);
        }

        public void ResetDraftStances(TeamSide? side = null)
        {
            if (_views == null) return;
            foreach (var pair in _views)
            {
                if (side.HasValue && _teams.TryGetValue(pair.Key, out var fighterSide) && fighterSide != side.Value)
                    continue;
                if (_draftStances.TryGetValue(pair.Key, out var controller) && controller != null)
                    controller.SetStance(ActorDraftStance.Idle, flashModel: false);
                SetDraftReadyAura(pair.Key, ActorDraftStance.Idle);
            }
        }

        private void SuspendDraftStanceForExecution(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (_draftStances.TryGetValue(id, out var controller) && controller != null)
                controller.SuspendForExecution();
            SetDraftReadyAura(id, ActorDraftStance.Idle);
        }

        private void ClearDraftStances()
        {
            foreach (var controller in _draftStances.Values)
                if (controller != null) controller.ResetImmediate();
            foreach (var aura in _draftReadyAuras.Values)
                if (aura != null) ActorVisualEffectGeometry.Release(aura);
            _draftReadyAuras.Clear();
        }

        private ActorDraftStanceController GetOrCreateDraftStance(string id)
        {
            if (!TryView(id, out var view)) return null;
            if (_draftStances.TryGetValue(id, out var existing) && existing != null && existing.transform == view)
                return existing;
            var controller = view.GetComponent<ActorDraftStanceController>();
            if (controller == null) controller = view.gameObject.AddComponent<ActorDraftStanceController>();
            _draftStances[id] = controller;
            return controller;
        }

        private void SetDraftReadyAura(string id, ActorDraftStance stance)
        {
            if (_draftReadyAuras.TryGetValue(id, out var existing))
            {
                if (existing != null) ActorVisualEffectGeometry.Release(existing);
                _draftReadyAuras.Remove(id);
            }

            if (stance == ActorDraftStance.Idle || !TryView(id, out var view) || !view.gameObject.activeInHierarchy) return;
            var color = stance == ActorDraftStance.UltimateReady
                ? new Color(1f, .76f, .18f, .95f)
                : new Color(.35f, .9f, 1f, .88f);
            var radius = FighterRadius(view) + (stance == ActorDraftStance.UltimateReady ? .22f : .12f);
            var aura = CreateEnergy(FighterGroundPosition(view), color, true, radius);
            aura.name = "Draft Ready Aura";
            aura.transform.SetParent(view, true);
            aura.SetActive(!_suppressedPersistentEffects.Contains(id));
            _draftReadyAuras[id] = aura;
        }
    }
}
