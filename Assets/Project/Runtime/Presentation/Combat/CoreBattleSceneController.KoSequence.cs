using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Combat
{
    public sealed partial class CoreBattleSceneController
    {
        private const float KoSlowMotionScale = 0.1f;
        private const float KoSlowMotionDurationSeconds = 1.5f;

        private bool _koSequenceActive;
        private bool _koSequenceCompleted;
        private bool _koTimeScaleOverridden;
        private float _koSavedTimeScale = 1f;
        private VisualElement _koBannerElement;
        private Label _koLabelElement;
        private VisualElement _koExitFlashElement;

        private void InspectFollowingImpactDefeats(IReadOnlyList<BattleEvent> events, int batchEndIndex,
            IReadOnlyList<BattleEvent> batch, out HashSet<string> lethalTargetIds, out bool isKoFinish)
        {
            lethalTargetIds = null;
            isKoFinish = false;
            if (events == null || batch == null || batch.Count == 0) return;

            var hasRealDamage = false;
            for (var i = 0; i < batch.Count; i++)
            {
                var evt = batch[i];
                if (evt.Kind == BattleEventKind.DamageApplied && !evt.WasDamageImmune &&
                    !ImpactPresentationRules.IsReflectedDamage(evt))
                {
                    hasRealDamage = true;
                    break;
                }
            }
            if (!hasRealDamage) return;

            for (var i = batchEndIndex + 1; i < events.Count; i++)
            {
                var next = events[i];
                if (next.Kind == BattleEventKind.ActionTiming || next.Kind == BattleEventKind.HitStarted ||
                    next.Kind == BattleEventKind.CardPlayed || next.Kind == BattleEventKind.CounterStarted ||
                    next.Kind == BattleEventKind.ActionCompleted || next.Kind == BattleEventKind.CounterEnded ||
                    next.Kind == BattleEventKind.BattleCompleted || next.Kind == BattleEventKind.TurnEnded ||
                    next.Kind == BattleEventKind.TurnStarted || next.Kind == BattleEventKind.StatusResolutionStarted)
                    break;
                if (next.Kind == BattleEventKind.FighterDefeated && !string.IsNullOrEmpty(next.SourceId))
                {
                    if (lethalTargetIds == null) lethalTargetIds = new HashSet<string>();
                    lethalTargetIds.Add(next.SourceId);
                }
            }

            if (lethalTargetIds == null || lethalTargetIds.Count == 0 || _beforeActionWindow || _koSequenceCompleted)
                return;

            var finalState = _session?.GetSnapshot() ?? _snapshot;
            if (finalState == null || finalState.Phase != BattlePhase.Complete || finalState.IsDraw ||
                finalState.Winner != TeamSide.Player)
                return;

            var display = _displayState ?? _snapshot;
            if (display == null) return;

            var killedOpponent = false;
            var opponentHasSurvivor = false;
            foreach (var enemy in display.Opponent.Fighters)
            {
                if (!enemy.IsAlive) continue;
                if (lethalTargetIds.Contains(enemy.Id)) killedOpponent = true;
                else opponentHasSurvivor = true;
            }
            if (!killedOpponent || opponentHasSurvivor) return;

            var playerHasSurvivor = false;
            foreach (var ally in display.Player.Fighters)
            {
                if (ally.IsAlive && !lethalTargetIds.Contains(ally.Id))
                {
                    playerHasSurvivor = true;
                    break;
                }
            }
            isKoFinish = playerHasSurvivor;
        }

        private IEnumerator PlayKoSequence(IReadOnlyList<BattleEvent> batch, HashSet<string> lethalTargetIds)
        {
            var previousPhase = PresentationPhase;
            _koSequenceActive = true;
            _koSequenceCompleted = true;
            SetPhase(BattlePresentationPhase.KoSequence);

            // Hide all UI except Total DMG and FCT immediately at the start of the KO Sequence.
            HideAllUiForKoSequence();
            _damageTotalActionOpen = true;

            // Identify attacker and KO victims for instant zoom framing.
            string attackerId = null;
            for (var i = 0; i < batch.Count; i++)
            {
                var evt = batch[i];
                if (evt.Kind == BattleEventKind.DamageApplied && !string.IsNullOrEmpty(evt.SourceId) &&
                    !ImpactPresentationRules.IsReflectedDamage(evt))
                {
                    attackerId = evt.SourceId;
                    break;
                }
            }
            var victimList = lethalTargetIds.ToList();

            // Override all background with white flash behind Character Models & FCT, and instant zoom-in.
            _stage.BeginKoSequence(attackerId, victimList);

            // Apply final lethal hit batch so FCT and Total DMG spawn immediately on top of the KO flash.
            var (impacts, hitCount, _) = ApplyFeedbackBatch(batch);

            // Enter 0.1x slow motion and kick off KnockUp/KnockBack/KnockDown death reaction in scaled time.
            SetKoSlowMotion(true);
            if (impacts.Count > 0)
            {
                yield return _stage.ReactMultiple(impacts, HitImpactScale(hitCount), lethalTargetIds,
                    isKoFinish: true, waitForCompletion: false);
            }
            _stage.PlayCue(4);

            // Display centered KO! label during the 3.0s real-time slow-motion hold.
            ShowKoLabel();
            var elapsed = 0f;
            while (elapsed < KoSlowMotionDurationSeconds)
            {
                elapsed += Time.unscaledDeltaTime;
                UpdateKoLabelDuringSlowMo(elapsed);
                yield return null;
            }

            // Exit slow motion, restore arena behind a smooth fading white flash, and ease camera back
            // so Card Execution / Camera recovery can finish its sequence naturally before You Win.
            SetKoSlowMotion(false);
            yield return FadeOutKoOverlayAndCamera(0.28f);

            _koSequenceActive = false;
            SetPhase(previousPhase);
        }

        private void HideAllUiForKoSequence()
        {
            _hudRevealed = false;
            SetControls(false);
            HideTooltip();
            DismissExecutionOverlayImmediate();
            ClearEnemyPlan();

            if (_tray != null) _tray.style.visibility = Visibility.Hidden;
            SetEnemyHandVisible(false);
            if (_topRightControls != null) _topRightControls.style.visibility = Visibility.Hidden;
            if (_executionLabel != null) _executionLabel.style.display = DisplayStyle.None;
            if (_turnBanner != null) _turnBanner.style.display = DisplayStyle.None;

            var root = battleDocument?.rootVisualElement;
            foreach (var name in new[] { "enemy-deck-field", "enemy-plan-field", "phase-container", "ultimate-ready-sidebar" })
            {
                var element = root?.Q<VisualElement>(name);
                if (element != null) element.style.visibility = Visibility.Hidden;
            }

            foreach (var hud in _fighterBillboards.Values)
                if (hud != null) hud.gameObject.SetActive(false);
            if (_targetReticle != null) _targetReticle.SetVisible(false);
            if (_opponentTauntReticle != null) _opponentTauntReticle.SetVisible(false);

            foreach (var transform in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (transform.name == "UnitUICanvas") transform.gameObject.SetActive(false);
            }

            // Ensure FCT and Total DMG layer stays visible above the white backdrop and characters.
            if (_effectsLayer != null)
            {
                _effectsLayer.style.display = DisplayStyle.Flex;
                _effectsLayer.style.visibility = Visibility.Visible;
            }
        }

        private void RestoreKoHiddenElements()
        {
            var root = battleDocument?.rootVisualElement;
            foreach (var name in new[] { "enemy-deck-field", "enemy-plan-field", "phase-container", "ultimate-ready-sidebar" })
            {
                var element = root?.Q<VisualElement>(name);
                if (element != null) element.style.visibility = StyleKeyword.Null;
            }
        }

        private void SetKoSlowMotion(bool active)
        {
            if (active)
            {
                if (!_koTimeScaleOverridden)
                {
                    _koSavedTimeScale = Time.timeScale > 0.01f ? Time.timeScale : 1f;
                    _koTimeScaleOverridden = true;
                }
                Time.timeScale = KoSlowMotionScale;
            }
            else if (_koTimeScaleOverridden)
            {
                Time.timeScale = _koSavedTimeScale;
                _koTimeScaleOverridden = false;
            }
        }

        private void ShowKoLabel()
        {
            if (_effectsLayer == null) return;
            ClearKoVisualElements();

            _koBannerElement = new VisualElement { name = "ko-banner", pickingMode = PickingMode.Ignore };
            _koBannerElement.AddToClassList("ko-banner");

            var slash = new VisualElement { name = "ko-banner-slash", pickingMode = PickingMode.Ignore };
            slash.AddToClassList("ko-banner-slash");
            _koBannerElement.Add(slash);

            _koLabelElement = new Label("KO!") { name = "ko-banner-label", pickingMode = PickingMode.Ignore };
            _koLabelElement.AddToClassList("ko-banner-label");
            _koBannerElement.Add(_koLabelElement);

            _koBannerElement.style.opacity = 0f;
            _koBannerElement.style.scale = new Scale(Vector3.one * 1.9f);
            _effectsLayer.Add(_koBannerElement);
            _koBannerElement.BringToFront();
        }

        private void UpdateKoLabelDuringSlowMo(float elapsedSeconds)
        {
            if (_koBannerElement == null) return;
            const float slamDuration = 0.18f;
            if (elapsedSeconds < slamDuration)
            {
                var slam = Mathf.Clamp01(elapsedSeconds / slamDuration);
                var eased = 1f - (1f - slam) * (1f - slam) * (1f - slam);
                _koBannerElement.style.opacity = Mathf.Clamp01(slam * 2.5f);
                _koBannerElement.style.scale = new Scale(Vector3.one * Mathf.Lerp(1.9f, 0.96f, eased));
            }
            else
            {
                var pulse = 1f + Mathf.Sin((elapsedSeconds - slamDuration) * 3.5f) * 0.04f;
                _koBannerElement.style.opacity = 1f;
                _koBannerElement.style.scale = new Scale(Vector3.one * pulse);
            }
        }

        private IEnumerator FadeOutKoOverlayAndCamera(float duration)
        {
            // Bridge the restoration of the 3D background with a quick fading white flash so there is no harsh pop.
            if (_effectsLayer != null)
            {
                _koExitFlashElement?.RemoveFromHierarchy();
                _koExitFlashElement = new VisualElement { name = "ko-exit-flash", pickingMode = PickingMode.Ignore };
                _koExitFlashElement.AddToClassList("ko-exit-flash");
                _koExitFlashElement.style.opacity = 0.85f;
                _effectsLayer.Insert(0, _koExitFlashElement);
            }

            _stage?.RestoreKoBackgroundAndLayers();
            Coroutine cameraEase = _stage != null ? StartCoroutine(_stage.EaseOutKoCamera(duration)) : null;

            yield return BattleStagePresenter.Tween(duration, t =>
            {
                if (_koExitFlashElement != null)
                    _koExitFlashElement.style.opacity = Mathf.Lerp(0.85f, 0f, t * t);
                if (_koBannerElement != null)
                {
                    _koBannerElement.style.opacity = 1f - t;
                    _koBannerElement.style.scale = new Scale(Vector3.one * Mathf.Lerp(1.02f, 1.18f, t));
                }
            }, smooth: false);

            if (cameraEase != null) yield return cameraEase;
            ClearKoVisualElements();
        }

        private void ClearKoVisualElements()
        {
            _koBannerElement?.RemoveFromHierarchy();
            _koBannerElement = null;
            _koLabelElement = null;
            _koExitFlashElement?.RemoveFromHierarchy();
            _koExitFlashElement = null;
        }

        private void ResetKoSequenceState()
        {
            SetKoSlowMotion(false);
            _koSequenceActive = false;
            _koSequenceCompleted = false;
            ClearKoVisualElements();
            RestoreKoHiddenElements();
            _stage?.EndKoSequenceImmediate();
        }
    }
}
