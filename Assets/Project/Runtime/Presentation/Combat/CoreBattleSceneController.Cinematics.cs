using System.Collections;
using System.Collections.Generic;
using FightingAllstar.Core.Combat;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Combat
{
    public sealed partial class CoreBattleSceneController
    {
        private VisualElement _damageTotalElement;
        private Label _damageTotalTitle;
        private Label _damageTotalLabel;
        private bool _damageTotalActionOpen;
        private float _damageTotalLastImpact;
        private VisualElement _ultimateOverlay;
        private bool _ultimateHudHidden;

        private static bool HasQueuedExecution(IReadOnlyList<BattleEvent> events, int index)
        {
            for (var i = index + 1; i < events.Count; i++)
            {
                var kind = events[i].Kind;
                if (kind == BattleEventKind.TurnEnded || kind == BattleEventKind.TurnStarted ||
                    kind == BattleEventKind.StatusResolutionStarted || kind == BattleEventKind.BattleCompleted) return false;
                if (kind == BattleEventKind.CardPlayed || kind == BattleEventKind.CounterStarted) return true;
            }
            return false;
        }

        private IEnumerator PresentTurnChange(TeamSide side)
        {
            yield return _stage.RecoverAttacker();
            // Announce the incoming side while the arena orbits to its overhead view.
            var cameraMove = _stage.StartCoroutine(_stage.Turn(side, .75f));
            yield return Banner(side == TeamSide.Player ? "YOUR TURN" : "ENEMY TURN", side == TeamSide.Opponent, .55f);
            yield return cameraMove;
        }

        private void SetUltimateHud(bool cinematic)
        {
            _ultimateHudHidden = cinematic;
            if (_tray != null) _tray.style.opacity = cinematic ? 0 : 1;
            if (_topRightControls != null) _topRightControls.style.opacity = cinematic ? 0 : 1;
            var root = battleDocument?.rootVisualElement;
            foreach (var name in new[] { "enemy-deck-field", "enemy-plan-field", "phase-container", "ultimate-ready-sidebar" })
            {
                var element = root?.Q<VisualElement>(name);
                if (element != null) element.style.opacity = cinematic ? 0 : 1;
            }
        }

        private static bool IsFinalDamageBatch(IReadOnlyList<BattleEvent> events, int batchEndIndex,
            List<BattleEvent> batch)
        {
            if (!batch.Exists(item => item.Kind == BattleEventKind.DamageApplied &&
                !ImpactPresentationRules.IsReflectedDamage(item))) return false;

            for (var i = batchEndIndex + 1; i < events.Count; i++)
            {
                var next = events[i];
                if (next.Kind == BattleEventKind.ActionTiming || next.Kind == BattleEventKind.ActionCompleted ||
                    next.Kind == BattleEventKind.CardPlayed || next.Kind == BattleEventKind.CounterStarted ||
                    next.Kind == BattleEventKind.BattleCompleted) break;
                if (next.Kind == BattleEventKind.HitStarted || next.Kind == BattleEventKind.DamageApplied &&
                    !ImpactPresentationRules.IsReflectedDamage(next)) return false;
            }
            return true;
        }

        private void ResetDamageTotal(bool actionOpen = false)
        {
            if (_damageTotalHideCoroutine != null) StopCoroutine(_damageTotalHideCoroutine);
            _damageTotalHideCoroutine = null;
            _damageTotalOwnerId = null;
            _damageTotalAmount = 0;
            _damageTotalActionOpen = actionOpen;
            if (damageTotalPanel != null) damageTotalPanel.SetActive(false);
            if (_damageTotalElement != null) _damageTotalElement.style.display = DisplayStyle.None;
        }

        private void EnsureDamageTotal()
        {
            if (_effectsLayer == null || _damageTotalElement != null && _damageTotalElement.parent == _effectsLayer) return;
            _damageTotalElement = new VisualElement { name = "damage-total", pickingMode = PickingMode.Ignore };
            _damageTotalElement.AddToClassList("damage-total");
            var burst = new ImpactBurst { pickingMode = PickingMode.Ignore };
            burst.AddToClassList("damage-total-burst");
            _damageTotalElement.Add(burst);
            _damageTotalTitle = new Label { pickingMode = PickingMode.Ignore };
            _damageTotalTitle.AddToClassList("damage-total-title");
            _damageTotalElement.Add(_damageTotalTitle);
            _damageTotalLabel = new Label { name = "damage-total-value", pickingMode = PickingMode.Ignore };
            _damageTotalLabel.AddToClassList("damage-total-value");
            _damageTotalElement.Add(_damageTotalLabel);
            _effectsLayer.Add(_damageTotalElement);
        }

        private sealed class ImpactBurst : VisualElement
        {
            public ImpactBurst()
            {
                generateVisualContent += context =>
                {
                    var painter = context.painter2D;
                    var center = contentRect.center;
                    painter.fillColor = new Color(1f, .24f, .3f, .45f);
                    painter.BeginPath();
                    for (var i = 0; i < 24; i++)
                    {
                        var angle = i * Mathf.PI / 12f - .2f;
                        var radius = i % 2 == 0 ? 1f : .55f;
                        var point = center + new Vector2(Mathf.Cos(angle) * contentRect.width * .5f,
                            Mathf.Sin(angle) * contentRect.height * .5f) * radius;
                        if (i == 0) painter.MoveTo(point); else painter.LineTo(point);
                    }
                    painter.ClosePath(); painter.Fill();
                };
            }
        }

        private void ClearCinematicHud()
        {
            ResetDamageTotal();
            ClearKoVisualElements();
            _ultimateOverlay?.RemoveFromHierarchy();
            _ultimateOverlay = null;
            if (_executionOverlay != null) _executionOverlay.style.visibility = StyleKeyword.Null;
            SetUltimateHud(false);
        }
    }
}
