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
        private const float EnemyCardWidth = 52f;
        private const float EnemyCardHeight = 80f;
        private VisualElement _enemyDeckField;
        private VisualElement _enemyHandRow;
        private readonly Dictionary<string, VisualElement> _enemyHandCardViews =
            new Dictionary<string, VisualElement>();
        private List<CardState> _enemyRealigningHand;
        private List<CardState> _enemyDraftHand;
        private readonly HashSet<(string Survivor, string Consumed, int Rank)> _enemyDraftMerges =
            new HashSet<(string Survivor, string Consumed, int Rank)>();
        private readonly List<(BattleEvent Fact, List<CardState> HandAfter)> _enemyHandRealignSteps =
            new List<(BattleEvent Fact, List<CardState> HandAfter)>();

        private void BindEnemyHand(VisualElement root)
        {
            BindEnemyPlan(root);
            _enemyDeckField = root?.Q<VisualElement>("enemy-deck-field");
            _enemyHandRow = root?.Q<VisualElement>("enemy-deck-row");
            if (_enemyHandRow == null) return;
            _enemyHandRow.style.position = Position.Relative;
            _enemyHandRow.RegisterCallback<GeometryChangedEvent>(_ => LayoutEnemyHandCards());
        }

        private void SetEnemyHandVisible(bool visible)
        {
            if (_enemyDeckField != null)
                _enemyDeckField.style.visibility = visible ? Visibility.Visible : Visibility.Hidden;
        }

        private void RenderEnemyHand()
        {
            if (_enemyHandRow == null) return;
            if (!_hudRevealed || _snapshot == null)
            {
                ClearEnemyHandViews();
                return;
            }

            var team = _displayState?.Opponent ?? _snapshot.Opponent;
            if (team == null)
            {
                ClearEnemyHandViews();
                return;
            }

            var hand = _enemyRealigningHand ?? _enemyDraftHand ?? team.Hand;
            var presentIds = new HashSet<string>();
            for (var index = hand.Count - 1; index >= 0; index--)
            {
                var card = hand[index];
                if (card == null || string.IsNullOrEmpty(card.Id)) continue;
                var owner = team.FindFighter(card.OwnerFighterId);
                presentIds.Add(card.Id);
                if (!_enemyHandCardViews.TryGetValue(card.Id, out var view) || view == null)
                {
                    view = CreateEnemyCardBack(card);
                    _enemyHandCardViews[card.Id] = view;
                    _enemyHandRow.Add(view);
                }
                else UpdateEnemyCardBack(view, card);
                view.EnableInClassList("card-disabled-by-status", IsCardDisabledByStatus(card, owner));
                if (!_isPlayingEvents && !_isAnimatingCards)
                {
                    view.style.translate = new Translate(0, 0);
                    view.style.rotate = new Rotate(new Angle(0, AngleUnit.Degree));
                    view.style.scale = new Scale(Vector3.one);
                    view.style.opacity = 1f;
                    view.RemoveFromClassList("merge-colliding");
                    view.RemoveFromClassList("rank-up");
                    view.RemoveFromClassList("rank-down");
                }
            }

            foreach (var id in _enemyHandCardViews.Keys.Where(id => !presentIds.Contains(id)).ToList())
            {
                _enemyHandCardViews[id]?.RemoveFromHierarchy();
                _enemyHandCardViews.Remove(id);
            }

            for (var visualIndex = 0; visualIndex < hand.Count; visualIndex++)
            {
                var logicalIndex = hand.Count - 1 - visualIndex;
                var card = hand[logicalIndex];
                if (card == null || !_enemyHandCardViews.TryGetValue(card.Id, out var view)) continue;
                if (view.parent != _enemyHandRow || _enemyHandRow.IndexOf(view) != visualIndex)
                    _enemyHandRow.Insert(visualIndex, view);
            }
            LayoutEnemyHandCards();
        }

        private void ClearEnemyHandViews()
        {
            foreach (var view in _enemyHandCardViews.Values)
                view?.RemoveFromHierarchy();
            _enemyHandCardViews.Clear();
        }

        private VisualElement CreateEnemyCardBack(CardState card)
        {
            var root = new VisualElement
            {
                name = "Enemy Card",
                pickingMode = PickingMode.Ignore
            };
            root.AddToClassList("enemy-hand-card");
            root.style.position = Position.Absolute;
            root.style.width = EnemyCardWidth;
            root.style.height = EnemyCardHeight;
            root.style.top = 0;
            root.style.opacity = 1f;

            var back = new VisualElement { pickingMode = PickingMode.Ignore };
            back.AddToClassList("enemy-card-back");
            var inner = new VisualElement { pickingMode = PickingMode.Ignore };
            inner.AddToClassList("enemy-card-back-inner");
            var sigil = new Label("◆") { pickingMode = PickingMode.Ignore };
            sigil.AddToClassList("enemy-card-sigil");
            inner.Add(sigil);
            back.Add(inner);

            var frame = new Image { name = "enemy-card-rank-frame", pickingMode = PickingMode.Ignore };
            frame.AddToClassList("enemy-card-rank-frame");
            back.Add(frame);
            var pips = new Label { name = "enemy-card-rank-pips", pickingMode = PickingMode.Ignore };
            pips.AddToClassList("enemy-card-rank-pips");
            back.Add(pips);
            var badge = new Label { name = "enemy-card-rank-badge", pickingMode = PickingMode.Ignore };
            badge.AddToClassList("enemy-card-rank-badge");
            back.Add(badge);
            var disabledOverlay = new VisualElement
            {
                name = "enemy-card-disabled-overlay",
                pickingMode = PickingMode.Ignore
            };
            disabledOverlay.AddToClassList("enemy-card-disabled-overlay");
            back.Add(disabledOverlay);
            back.Insert(0, new CardEnergyElement());
            root.Add(back);

            UpdateEnemyCardBack(root, card);
            return root;
        }

        private void UpdateEnemyCardBack(VisualElement view, CardState card)
        {
            var isHidden = FightingAllstar.Services.Multiplayer.BattleViewHydrator.IsHiddenPlaceholderCard(card);
            var energy = view.Q<CardEnergyElement>("card-energy");
            if (energy != null) { energy.Ultimate = !isHidden && card?.Kind == CardKind.Ultimate; energy.MarkDirtyRepaint(); }
            var rank = isHidden ? 1 : Mathf.Clamp(card?.Rank ?? 1, 1, 3);
            view.EnableInClassList("rank-one", !isHidden && rank == 1);
            view.EnableInClassList("rank-two", !isHidden && rank == 2);
            view.EnableInClassList("rank-three", !isHidden && rank == 3);
            var badge = view.Q<Label>("enemy-card-rank-badge");
            if (badge != null)
            {
                badge.text = isHidden ? string.Empty : (rank == 3 ? "III" : rank == 2 ? "II" : "I");
                badge.style.display = isHidden ? DisplayStyle.None : DisplayStyle.Flex;
            }
            var pips = view.Q<Label>("enemy-card-rank-pips");
            if (pips != null)
            {
                pips.text = isHidden ? string.Empty : new string('◆', rank);
                pips.style.display = isHidden ? DisplayStyle.None : DisplayStyle.Flex;
            }
            var frame = view.Q<Image>("enemy-card-rank-frame");
            if (frame != null)
            {
                frame.image = isHidden ? null : RankFrameTexture(rank);
                frame.scaleMode = ScaleMode.StretchToFill;
                frame.style.display = frame.image == null ? DisplayStyle.None : DisplayStyle.Flex;
            }
        }

        private void LayoutEnemyHandCards()
        {
            if (_enemyHandRow == null || _enemyHandRow.childCount == 0) return;
            var rowWidth = _enemyHandRow.resolvedStyle.width;
            if (rowWidth <= 0f) return;
            var count = _enemyHandRow.childCount;
            const float leftMargin = 4f;
            const float rightMargin = 4f;
            var capacity = Mathf.Max(count, _displayState?.Opponent.HandCapacity ?? _snapshot?.Opponent.HandCapacity ?? 7);
            var step = HandStep(rowWidth, EnemyCardWidth, capacity, leftMargin + rightMargin);
            var left = Mathf.Max(leftMargin, rowWidth - rightMargin - EnemyCardWidth - (count - 1) * step);
            for (var index = 0; index < count; index++)
            {
                var card = _enemyHandRow[index];
                card.style.left = left + index * step;
                card.style.width = EnemyCardWidth;
                card.style.height = EnemyCardHeight;
            }
        }

        private Dictionary<string, VisualElement> HandCardViews(TeamSide side) =>
            side == TeamSide.Player ? _handCardViews : _enemyHandCardViews;

        private static bool IsCardDisabledByStatus(CardState card, FighterState owner)
        {
            if (card == null || owner == null ||
                FightingAllstar.Services.Multiplayer.BattleViewHydrator.IsHiddenPlaceholderCard(card)) return false;
            var hasEffect = AbilityVariantSystem.TryResolve(owner, card, out var effect);
            return StatusSystem.IsCardUseBlocked(owner, CardRules.GetEffectCategory(card), card.Rank,
                card.Kind == CardKind.Ultimate, hasEffect && effect.Sequence != null && effect.Sequence.Count > 0);
        }

        private void RefreshCardAvailability(string fighterId)
        {
            if (string.IsNullOrEmpty(fighterId) || _displayState == null) return;
            var fighter = _displayState.Player.FindFighter(fighterId) ?? _displayState.Opponent.FindFighter(fighterId);
            if (fighter == null) return;
            RenderHand(fighter.Side);
            if (fighter.Side == TeamSide.Player) RefreshPlayerActionSlotAvailability();
        }

        private void RenderHand(TeamSide side)
        {
            if (side == TeamSide.Player) RenderHand();
            else RenderEnemyHand();
        }

        private Dictionary<string, Vector2> CaptureHandPositions(TeamSide side)
        {
            if (side == TeamSide.Player) return CaptureHandPositions();
            var positions = new Dictionary<string, Vector2>();
            foreach (var pair in _enemyHandCardViews)
                if (pair.Value != null) positions[pair.Key] = new Vector2(pair.Value.style.left.value.value + pair.Value.resolvedStyle.translate.x,
                    pair.Value.resolvedStyle.translate.y);
            return positions;
        }

        private IEnumerator ReflowHand(Dictionary<string, Vector2> before, string movedId, TeamSide side)
        {
            if (side == TeamSide.Player)
            {
                yield return ReflowHand(before, movedId);
                yield break;
            }

            var offsets = new Dictionary<VisualElement, Vector2>();
            foreach (var pair in _enemyHandCardViews)
            {
                if (pair.Value == null || !before.TryGetValue(pair.Key, out var start)) continue;
                offsets[pair.Value] = start - new Vector2(pair.Value.style.left.value.value, 0);
            }
            _stage?.PlayCue(SfxCue.CardUiInteract);
            yield return BattleStagePresenter.Tween(.12f, t =>
            {
                foreach (var pair in offsets)
                {
                    var lifted = movedId != null && _enemyHandCardViews.TryGetValue(movedId, out var moved) && moved == pair.Key;
                    pair.Key.style.translate = new Translate(pair.Value.x * (1 - t), pair.Value.y * (1 - t) + (lifted ? 12 * Mathf.Sin(t * Mathf.PI) : 0));
                    pair.Key.style.scale = new Scale(Vector3.one * (lifted ? 1 + .08f * Mathf.Sin(t * Mathf.PI) : 1));
                }
            });
            foreach (var pair in offsets)
            {
                pair.Key.style.translate = new Translate(0, 0);
                pair.Key.style.scale = new Scale(Vector3.one);
            }
        }

        private IEnumerator AnimateEnemyCardUse(BattleEvent item)
        {
            var before = CaptureHandPositions(TeamSide.Opponent);
            var lookupId = item.CardId ?? string.Empty;
            string consumedHiddenId = null;
            if (!_enemyHandCardViews.TryGetValue(lookupId, out var view) && _onlineMode && _displayState?.Opponent?.Hand != null)
            {
                var hidden = _displayState.Opponent.Hand.FindLast(
                    FightingAllstar.Services.Multiplayer.BattleViewHydrator.IsHiddenPlaceholderCard);
                if (hidden != null)
                {
                    consumedHiddenId = hidden.Id;
                    _enemyHandCardViews.TryGetValue(consumedHiddenId, out view);
                }
            }
            if (view != null)
            {
                view.BringToFront();
                var visualRoot = battleDocument?.rootVisualElement;
                var destination = visualRoot == null ? new Vector2(0, 130) : visualRoot.worldBound.center - view.worldBound.center;
                _stage?.PlayCue(SfxCue.CardRemoved);
                yield return BattleStagePresenter.Tween(.24f, t =>
                {
                    view.style.translate = new Translate(destination.x * t, destination.y * t - 18 * Mathf.Sin(t * Mathf.PI));
                    view.style.scale = new Scale(Vector3.one * Mathf.Lerp(1f, .82f, t));
                    view.style.opacity = 1 - t;
                });
            }
            BattlePlaybackState.Apply(_displayState, item);
            if (!string.IsNullOrEmpty(consumedHiddenId))
                _displayState.Opponent.Hand.RemoveAll(c => c.Id == consumedHiddenId);
            RenderEnemyHand();
            yield return ReflowHand(before, null, TeamSide.Opponent);
        }

        private bool TryStageEnemyHandChange(BattleEvent item)
        {
            if (_enemyRealigningHand == null && (item.Kind != BattleEventKind.CardsMerged ||
                string.IsNullOrEmpty(item.HandRealignActionId))) return false;
            if (item.Kind != BattleEventKind.CardsMerged && item.Kind != BattleEventKind.CardRemoved &&
                item.Kind != BattleEventKind.CardDrawn) return false;

            var ownerId = item.Card?.OwnerFighterId ??
                (item.Kind == BattleEventKind.CardRemoved ? item.TargetId ?? item.SourceId : item.SourceId);
            var team = _displayState.Opponent;
            if (team.FindFighter(ownerId) == null) return false;

            // Later combat facts can refresh the HUD while the card row waits for its own safe cue.
            _enemyRealigningHand ??= team.Hand.ConvertAll(card => card.Clone());
            BattlePlaybackState.Apply(_displayState, item);
            _enemyHandRealignSteps.Add((item, team.Hand.ConvertAll(card => card.Clone())));
            return true;
        }

        private bool ApplyAlreadyPresentedEnemyHandEvent(BattleEvent item)
        {
            if (_enemyDraftHand == null) return false;
            switch (item.Kind)
            {
                case BattleEventKind.CardMoved:
                case BattleEventKind.CardsMerged:
                case BattleEventKind.CardRemoved:
                case BattleEventKind.CardRankChanged:
                case BattleEventKind.CardDrawn:
                case BattleEventKind.ActionFizzled:
                    break;
                default:
                    return false;
            }
            var ownerId = item.Card?.OwnerFighterId ?? (item.Kind == BattleEventKind.CardRemoved ||
                item.Kind == BattleEventKind.CardRankChanged ? item.TargetId ?? item.SourceId : item.SourceId);
            if (_displayState.Opponent.FindFighter(ownerId) == null &&
                !(item.Kind == BattleEventKind.ActionFizzled && _displayState.ActingSide == TeamSide.Opponent)) return false;
            if (item.Kind == BattleEventKind.CardMoved ||
                item.Kind == BattleEventKind.CardsMerged && _enemyDraftMerges.Remove((item.CardId, item.ConsumedCardId, item.Amount)))
            {
                if (item.Kind == BattleEventKind.CardMoved) AdvanceExecution(item);
                BattlePlaybackState.Apply(_displayState, item);
                UpdateDisplayedHud(ownerId);
                return true;
            }

            // An execution-side effect diverged from the draft. Restore the live hand before showing it.
            ClearEnemyDraftHand();
            return false;
        }

        private void ClearEnemyDraftHand()
        {
            _enemyDraftMerges.Clear();
            if (_enemyDraftHand == null) return;
            _enemyDraftHand = null;
            RenderEnemyHand();
        }

        private void ApplyHandPresentationEvent(BattleEvent item, List<CardState> enemyHandAfter)
        {
            if (enemyHandAfter != null) _enemyRealigningHand = enemyHandAfter;
            else BattlePlaybackState.Apply(_displayState, item);
        }

        private IEnumerator SettleEnemyHand()
        {
            if (_enemyHandRealignSteps.Count == 0) yield break;
            var previousPhase = PresentationPhase;
            SetPhase(BattlePresentationPhase.DeckRealign);
            foreach (var step in _enemyHandRealignSteps)
                yield return PresentEventCore(step.Fact, step.HandAfter);
            ClearEnemyHandRealignment();
            RenderEnemyHand();
            SetPhase(previousPhase);
        }

        private void ClearEnemyHandRealignment()
        {
            _enemyRealigningHand = null;
            _enemyHandRealignSteps.Clear();
        }
    }
}
