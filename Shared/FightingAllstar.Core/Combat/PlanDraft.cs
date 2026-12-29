using System;
using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    /// <summary>A disposable draft. Reset restores the captured battle and its random stream.</summary>
    public sealed class PlanDraft
    {
        private readonly BattleState _baseSnapshot;
        private BattleState _preview;
        private readonly List<PlannedAction> _actions = new List<PlannedAction>();
        private readonly List<ElementalForecastAction> _forecastActions = new List<ElementalForecastAction>();
        public IReadOnlyList<PlannedAction> Actions => _actions;
        private readonly List<BattleEvent> _lastEvents = new List<BattleEvent>();
        public IReadOnlyList<BattleEvent> LastEvents => _lastEvents;
        public BattleTeamState Preview => _preview.Team(_preview.ActingSide);
        public BattleState GetPreviewSnapshot() => _preview.Clone();
        public int RemainingActions => Math.Max(0, _baseSnapshot.ActionBudget - _actions.Count);

        public PlanDraft(BattleState snapshot)
        {
            _baseSnapshot = snapshot.Clone();
            RestorePreview();
        }

        internal PlanDraft(BattleState snapshot, BattleState preview)
        {
            _baseSnapshot = snapshot;
            _preview = preview;
        }

        public bool IgnoresTaunt(CardState card, FighterState target = null) =>
            CardTargetingSystem.IgnoresTaunt(_preview, Preview.FindFighter(card?.OwnerFighterId), card, target);

        public FighterState GetForcedTarget(FighterState owner, CardState card) =>
            CardTargetingSystem.GetForcedTarget(_preview, owner, card);

        public bool QueuePlay(string cardId, string targetId, out string reason)
        {
            _lastEvents.Clear();
            reason = null;
            if (RemainingActions == 0) { reason = "No actions remain this turn."; return false; }
            var card = Preview.Hand.Find(c => c.Id == cardId);
            if (card == null) { reason = "Card is not in the draft hand."; return false; }
            var owner = Preview.FindFighter(card.OwnerFighterId);
            if (owner == null || !owner.IsAlive || owner.IsReserve) { reason = "Card owner is not an active fighter."; return false; }
            EffectDefinition effect;
            var hasEffect = card.Kind == CardKind.Skill
                ? CardRules.TryGetSkill(owner.Definition, card.SkillId, card.Rank, out effect)
                : CardRules.TryGetUltimate(owner.Definition, card.UltimateTier, out effect);
            // A disabled card can be committed: earlier actions may cleanse its owner.
            // The live status check in BattleEngine decides whether it executes or is discarded.
            var disabled = hasEffect && StatusSystem.IsCardUseBlocked(owner,
                CardRules.GetEffectCategory(card), card.Rank,
                card.Kind == CardKind.Ultimate, effect.Sequence != null && effect.Sequence.Count > 0);
            var ultCost = PowerGaugeRules.GetUltimateCost(owner);
            if (card.Kind == CardKind.Ultimate && owner.PowerGauge < ultCost && !disabled && !Preview.TrainingDeck)
            {
                reason = $"Ultimate requires {ultCost} PG.";
                return false;
            }
            var target = ResolveDraftTarget(card, owner, targetId);
            if (target == null) { reason = card.TargetScope == EffectTargetScope.SelectedAlly
                ? "Choose a living active ally." : "Choose a living active opponent."; return false; }
            _actions.Add(new PlannedAction { CardId = cardId, TargetFighterId = target.Id });
            _forecastActions.Add(new ElementalForecastAction { CardId = cardId, OwnerId = owner.Id, TargetId = target.Id, IgnoresTaunt = IgnoresTaunt(card, target), Effect = effect?.Clone() });
            var previewTarget = ResolvePreviewTarget(card, owner, target);
            Preview.Hand.Remove(card);
            _lastEvents.Add(new BattleEvent { Kind = BattleEventKind.CardPlayed, SourceId = owner.Id,
                TargetId = previewTarget.Id, CardId = card.Id, Card = card.Clone(),
                TargetIds = ResolveDraftTargets(card, owner, previewTarget).ConvertAll(item => item.Id) });
            CardRules.MergeAdjacent(Preview, mergedCardIds: null, timeline: null, grantGauge: false,
                gaugeChanged: null, handChanged: ResolveHandChange);
            return true;
        }

        public bool QueueMove(string cardId, int destination, out string reason)
        {
            _lastEvents.Clear();
            reason = null;
            if (RemainingActions == 0) { reason = "No actions remain this turn."; return false; }
            var from = Preview.Hand.FindIndex(c => c.Id == cardId);
            if (!CardRules.TryMove(Preview, from, destination, grantGauge: false, out reason, mergedCardIds: null,
                timeline: null, gaugeChanged: null, handChanged: ResolveHandChange)) return false;
            _actions.Add(new PlannedAction { IsMove = true, CardId = cardId, DestinationIndex = destination });
            _forecastActions.Add(null);
            return true;
        }

        private FighterState ResolveDraftTarget(CardState card, FighterState owner, string requestedTargetId)
        {
            var friendly = _preview.Team(owner.Side);
            var enemy = _preview.OtherTeam(owner.Side);
            switch (card.TargetScope)
            {
                case EffectTargetScope.Self: return owner;
                case EffectTargetScope.SelectedAlly:
                    var ally = friendly.FindFighter(requestedTargetId);
                    return ally != null && ally.IsAlive && !ally.IsReserve ? ally : null;
                case EffectTargetScope.AllAllies: return friendly.LivingActive().Count > 0 ? friendly.LivingActive()[0] : null;
                case EffectTargetScope.AllEnemies: return enemy.LivingActive().Count > 0 ? enemy.LivingActive()[0] : null;
                default:
                    var target = enemy.FindFighter(requestedTargetId);
                    // Preserve player intent. The authority rechecks taunt before each action,
                    // so removing/cancelling it restores this chosen target later in the queue.
                    return target != null && target.IsAlive && !target.IsReserve ? target : null;
            }
        }

        private FighterState ResolvePreviewTarget(CardState card, FighterState owner, FighterState chosenTarget)
        {
            if (card.TargetScope == EffectTargetScope.SelectedEnemy || card.TargetScope == EffectTargetScope.AllEnemies)
            {
                var forced = CardTargetingSystem.GetForcedTarget(_preview, owner, card);
                if (forced != null) return forced;
            }
            if (card.TargetScope == EffectTargetScope.SelectedEnemy)
            {
                var autoLowest = CardTargetingSystem.GetAutoTargetLowestHealthEnemy(_preview, owner, card);
                if (autoLowest != null) return autoLowest;
            }
            return card.TargetScope == EffectTargetScope.SelectedEnemy && !IgnoresTaunt(card, chosenTarget)
                ? CardTargetingSystem.GetActiveTaunter(_preview.OtherTeam(owner.Side)) ?? chosenTarget
                : chosenTarget;
        }

        private List<FighterState> ResolveDraftTargets(CardState card, FighterState owner, FighterState anchor)
        {
            switch (card.TargetScope)
            {
                case EffectTargetScope.AllAllies: return _preview.Team(owner.Side).LivingActive();
                case EffectTargetScope.AllEnemies:
                {
                    var forced = CardTargetingSystem.GetForcedTarget(_preview, owner, card);
                    return forced != null ? new List<FighterState> { forced } : _preview.OtherTeam(owner.Side).LivingActive();
                }
                default: return new List<FighterState> { anchor };
            }
        }

        public bool UndoLast()
        {
            if (_actions.Count == 0) return false;
            _actions.RemoveAt(_actions.Count - 1);
            RebuildPreview();
            return true;
        }

        public void Reset()
        {
            _lastEvents.Clear();
            _actions.Clear();
            RebuildPreview();
        }

        public TurnPlan BuildPlan(string requestId) => new TurnPlan { RequestId = requestId,
            ExpectedRevision = _baseSnapshot.Revision, Actions = CloneActions(_actions) };

        private void RebuildPreview()
        {
            var actions = CloneActions(_actions);
            _actions.Clear();
            _forecastActions.Clear();
            RestorePreview();
            foreach (var action in actions)
            {
                if (action.IsMove) QueueMove(action.CardId, action.DestinationIndex, out _);
                else QueuePlay(action.CardId, action.TargetFighterId, out _);
            }
            _lastEvents.Clear();
        }

        private void RestorePreview()
        {
            _preview = _baseSnapshot.Clone(shareDefinitions: true);
            _preview.ActiveRandom = DeterministicRandom.Restore(_preview.RngState, _preview.RngDrawCount);
        }

        private void ResolveHandChange(BattleEvent item)
        {
            _lastEvents.Add(item);
            var start = _preview.Events.Count;
            BattleEngine.ResolveDraftGaugeGain(_preview, Preview.FindFighter(item.SourceId), item.Kind);
            for (var i = start; i < _preview.Events.Count; i++) _lastEvents.Add(_preview.Events[i]);
        }

        public ElementalForecastResult Forecast(string candidateCardId = null, string candidateTargetId = null)
        {
            var actions = new List<ElementalForecastAction>(_forecastActions);
            var card = Preview.Hand.Find(c => c.Id == candidateCardId);
            if (card != null)
            {
                var owner = Preview.FindFighter(card.OwnerFighterId);
                EffectDefinition effect;
                if (card.Kind == CardKind.Skill) CardRules.TryGetSkill(owner.Definition, card.SkillId, card.Rank, out effect);
                else CardRules.TryGetUltimate(owner.Definition, card.UltimateTier, out effect);
                actions.Add(new ElementalForecastAction { CardId = card.Id, OwnerId = owner.Id,
                    TargetId = candidateTargetId, IgnoresTaunt = IgnoresTaunt(card), Effect = effect?.Clone() });
            }
            return ElementalForecast.Build(BattleProjectionBuilder.Build(_preview, _preview.ActingSide,
                "local-forecast", long.MaxValue), _preview.ElementalRules, actions);
        }

        private static List<PlannedAction> CloneActions(List<PlannedAction> source)
        {
            var result = new List<PlannedAction>();
            foreach (var action in source) result.Add(action.Clone());
            return result;
        }

    }
}
