using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Combat
{
    public sealed partial class CoreBattleSceneController
    {
        private CardState _pendingGaugeCard;

        private void ShowPowerGauge(CoreFighterHud hud, FighterState fighter)
        {
            const int pointsPerOrb = 10000;
            var maxOrbs = PowerGaugeRules.GetUltimateCost(fighter);
            var cap = maxOrbs * pointsPerOrb;
            var forecast = Mathf.Clamp(fighter.PowerGauge * pointsPerOrb + fighter.PowerGaugeRemainderBp, 0, cap);
            void Project(CardState card)
            {
                if (card?.OwnerFighterId != fighter.Id) return;
                if (card.Kind == CardKind.Ultimate && !IsCardDisabledByStatus(card, fighter))
                {
                    if (forecast >= cap || _displayState?.Team(fighter.Side)?.TrainingDeck == true) forecast = 0;
                }
                else forecast = (int)System.Math.Min(cap, (long)forecast + PowerGaugeRules.GainRateBp(fighter));
            }

            if (fighter.IsAlive && !fighter.IsReserve && !fighter.PowerGaugeDisabled)
            {
                if (!_isPlayingEvents)
                    _draftCards.ForEach(Project);
                else if (_executionIndex >= 0)
                {
                    Project(_pendingGaugeCard);
                    var count = _enemyDraftChoiceCount >= 0 ? _enemyDraftChoiceCount : _executionEvents.Count;
                    for (var i = _executionIndex; i < count; i++)
                        if (_executionEvents[i].Kind == BattleEventKind.CardPlayed) Project(_executionEvents[i].Card);
                }
            }
            hud.SetPowerGaugePreview(fighter.PowerGauge, fighter.PowerGaugeRemainderBp, forecast, maxOrbs);
        }

        private void RefreshGaugePreviews()
        {
            if (_displayState == null) return;
            foreach (var fighter in _displayState.Player.Fighters.Concat(_displayState.Opponent.Fighters))
                if (_fighterBillboards.TryGetValue(fighter.Id, out var hud) && hud != null) ShowPowerGauge(hud, fighter);
        }

        private void SettleCardGaugePreview(BattleEvent item)
        {
            if (_pendingGaugeCard != null && item.Kind == BattleEventKind.PowerGaugeChanged &&
                item.CardId == _pendingGaugeCard.Id && item.TargetId == _pendingGaugeCard.OwnerFighterId)
                _pendingGaugeCard = null;
        }

        private void PlayPowerGaugeFeedback(BattleEvent item)
        {
            if (!_hudRevealed || item == null || item.Kind != BattleEventKind.PowerGaugeChanged) return;
            if (item.GaugeDeltaBp > 0 || (item.GaugeDeltaBp == 0 && item.Amount > 0))
                _stage?.PlayCue(SfxCue.GaugeIncrease);
        }

        private void SyncUltimateReady()
        {
            if (_stage == null) return;
            var state = _displayState ?? _snapshot;
            if (state == null) return;
            foreach (var fighter in state.Player.Fighters)
            {
                var hasCard = state.Player.Hand.Any(c => c.OwnerFighterId == fighter.Id && c.Kind == CardKind.Ultimate);
                if (_draft != null)
                    hasCard |= _draftCards.Any(c => c?.OwnerFighterId == fighter.Id && c.Kind == CardKind.Ultimate);
                if (_isPlayingEvents && _executionIndex >= 0)
                    hasCard |= _executionEvents.Skip(_executionIndex).Any(e => e.Kind == BattleEventKind.CardPlayed &&
                        e.SourceId == fighter.Id && e.Card?.Kind == CardKind.Ultimate);
                var active = _hudRevealed && state.Phase != BattlePhase.Complete && fighter.IsAlive && !fighter.IsReserve;
                _stage.SetUltimateReady(fighter.Id, active && hasCard);
            }
            if (state.Opponent?.Fighters != null)
            {
                foreach (var fighter in state.Opponent.Fighters)
                {
                    var hasCard = state.Opponent.Hand.Any(c => c.OwnerFighterId == fighter.Id && c.Kind == CardKind.Ultimate);
                    if (_enemyDraftChoiceCount >= 0)
                        hasCard |= _executionEvents.Skip(Mathf.Max(0, _executionIndex)).Any(e =>
                            e.Kind == BattleEventKind.CardPlayed && e.SourceId == fighter.Id && e.Card?.Kind == CardKind.Ultimate);
                    _stage.SetUltimateReady(fighter.Id,
                        hasCard && _hudRevealed && state.Phase != BattlePhase.Complete && fighter.IsAlive && !fighter.IsReserve);
                }
            }
        }

        private IEnumerator UltimateCutIn(BattleEvent item)
        {
            SetUltimateHud(true);
            var fighter = _displayState.Player.FindFighter(item.SourceId) ?? _displayState.Opponent.FindFighter(item.SourceId);
            _stage?.PlayCue(SfxCue.UltimateCutIn);
            if (_effectsLayer == null) yield break;
            var character = fighter == null ? null : LoadCharacter(fighter.Definition.Id);
            var art = BattleSplash.Art(character);
            var accent = UltimateAccent(character?.FighterAttribute ?? FighterAttribute.Purple);
            var overlay = new UltimateCutInView(art, character?.Ultimate?.ultimateName ?? "Ultimate Move",
                character?.FighterName ?? fighter?.Definition.DisplayName ?? "", accent);
            _ultimateOverlay = overlay;
            _effectsLayer.Add(overlay);
            var executionVisibility = _executionOverlay?.style.visibility;
            if (_executionOverlay != null) _executionOverlay.style.visibility = Visibility.Hidden;
            try
            {
                var speed = _stage != null ? _stage.UltimateAnimationSpeed : BattleStagePresenter.DefaultUltimateSpeed;
                yield return BattleStagePresenter.Tween(UltimateCutInView.Duration / speed, t =>
                {
                    var width = Mathf.Max(1, _effectsLayer.resolvedStyle.width);
                    var height = Mathf.Max(1, _effectsLayer.resolvedStyle.height);
                    overlay.Apply(t * UltimateCutInView.Duration, width, height);
                }, smooth: false);
            }
            finally
            {
                overlay.RemoveFromHierarchy();
                if (_ultimateOverlay == overlay) _ultimateOverlay = null;
                if (_executionOverlay != null && executionVisibility.HasValue)
                    _executionOverlay.style.visibility = executionVisibility.Value;
            }
        }

        private static Color UltimateAccent(FighterAttribute attribute) => attribute switch
        {
            FighterAttribute.Blue => new Color(.25f, .65f, 1f),
            FighterAttribute.Red => new Color(1f, .3f, .38f),
            FighterAttribute.Green => new Color(.3f, .95f, .65f),
            FighterAttribute.Yellow => new Color(1f, .8f, .3f),
            FighterAttribute.Light => new Color(1f, .88f, .65f),
            _ => new Color(.72f, .4f, 1f)
        };

        private Dictionary<string, Vector2> CaptureHandPositions()
        {
            if (_releasedHandPositions != null)
            {
                var released = _releasedHandPositions;
                _releasedHandPositions = null;
                return released;
            }
            var positions = new Dictionary<string, Vector2>();
            foreach (var pair in _handCardViews)
                if (pair.Value != null) positions[pair.Key] = new Vector2(pair.Value.style.left.value.value + pair.Value.resolvedStyle.translate.x,
                    pair.Value.resolvedStyle.translate.y);
            return positions;
        }

        private IEnumerator ReflowHand(Dictionary<string, Vector2> before, string movedId = null)
        {
            var offsets = new Dictionary<VisualElement, Vector2>();
            foreach (var pair in _handCardViews)
            {
                if (!before.TryGetValue(pair.Key, out var start)) continue;
                offsets[pair.Value] = start - new Vector2(pair.Value.style.left.value.value, 0);
            }
            _stage.PlayCue(SfxCue.CardUiInteract);
            yield return BattleStagePresenter.Tween(.12f, t =>
            {
                foreach (var pair in offsets)
                {
                    var lifted = movedId != null && _handCardViews.TryGetValue(movedId, out var moved) && moved == pair.Key;
                    pair.Key.style.translate = new Translate(pair.Value.x * (1 - t), pair.Value.y * (1 - t) + (lifted ? -12 * Mathf.Sin(t * Mathf.PI) : 0));
                    pair.Key.style.scale = new Scale(Vector3.one * (lifted ? 1 + .08f * Mathf.Sin(t * Mathf.PI) : 1));
                }
            });
            foreach (var pair in offsets) { pair.Key.style.translate = new Translate(0, 0); pair.Key.style.scale = new Scale(Vector3.one); }
        }

        private IEnumerator MergeImpact(Vector2 position, float width, float height)
        {
            if (_effectsLayer == null) yield break;
            var flash = new VisualElement { name = "merge-impact", pickingMode = PickingMode.Ignore };
            flash.AddToClassList("merge-flash");
            flash.style.width = width + 8;
            flash.style.height = height + 8;
            flash.style.left = position.x - (width + 8) * .5f;
            flash.style.top = position.y - (height + 8) * .5f;
            _effectsLayer.Add(flash);
            _stage?.PlayCue(SfxCue.CardRankUp);
            yield return BattleStagePresenter.Tween(.18f, t =>
            {
                flash.style.scale = new Scale(new Vector3(1 + t * .45f, 1 + t * .2f, 1));
                flash.style.opacity = t < .2f ? 1 : Mathf.Pow((1 - t) / .8f, 2);
            }, false);
            flash.RemoveFromHierarchy();
        }

        private IEnumerator PlayCardRankVfx(VisualElement view, bool upward, bool playCue = false)
        {
            if (_effectsLayer == null || view == null) yield break;
            if (view.worldBound.width <= 1f || view.worldBound.height <= 1f) yield return null;
            if (_effectsLayer == null || view.panel == null) yield break;

            var bounds = view.worldBound;
            var width = bounds.width > 1f ? bounds.width : CardWidth;
            var height = bounds.height > 1f ? bounds.height : CardHeight;
            var vfx = new CardRankVfxElement(width, height, upward);
            var local = _effectsLayer.WorldToLocal(bounds.position);
            vfx.style.left = local.x - vfx.PadX;
            vfx.style.top = local.y - vfx.PadY;
            _effectsLayer.Add(vfx);
            if (playCue) _stage?.PlayCue(upward ? SfxCue.CardRankUp : SfxCue.CardRankDown);

            try
            {
                yield return BattleStagePresenter.Tween(CardRankVfxElement.Duration, t =>
                {
                    if (view.panel != null && view.worldBound.width > 1f && view.worldBound.height > 1f)
                    {
                        var live = view.worldBound;
                        var pos = _effectsLayer.WorldToLocal(live.position);
                        vfx.style.left = pos.x - vfx.PadX;
                        vfx.style.top = pos.y - vfx.PadY;
                    }
                    vfx.Progress = t;
                    var kick = Mathf.Sin(Mathf.Clamp01(t / 0.42f) * Mathf.PI);
                    var scale = upward ? 1f + 0.11f * kick : 1f - 0.07f * kick;
                    view.style.scale = new Scale(Vector3.one * scale);
                }, smooth: false);
            }
            finally
            {
                if (view != null) view.style.scale = new Scale(Vector3.one);
                vfx.RemoveFromHierarchy();
            }
        }

        private string FeedbackName(BattleEvent item)
        {
            var id = item.StatusRecipeId ?? item.Message;
            var status = item.StatusesAfter?.Find(s => s.RecipeId == id);
            var recipeName = status?.Recipe?.NameKey;
            if (!string.IsNullOrWhiteSpace(recipeName) && !recipeName.StartsWith("status.", System.StringComparison.OrdinalIgnoreCase))
                return CombatTextCatalog.Normalize(recipeName);
            var polarity = status?.Recipe?.Polarity ?? StatusPolarity.Debuff;
            var visual = StatusVisualData.Get(id, polarity);
            if (visual != null && !string.IsNullOrWhiteSpace(visual.DisplayName) && !visual.DisplayName.StartsWith("status.", System.StringComparison.OrdinalIgnoreCase))
                return CombatTextCatalog.Normalize(visual.DisplayName);
            if (status?.Recipe != null && (status.Recipe.Behavior & StatusBehavior.Stance) != 0)
                return "Stance";
            return string.Empty;
        }

        private static string FeedbackName(string value)
        {
            return StatusVisualData.GetDisplayName(value);
        }
    }
}
