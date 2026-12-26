using System.Collections.Generic;
using FightingAllstar.Core.Combat;
using UnityEngine;

namespace FightingAllstar.Presentation.Combat
{
    public sealed partial class BattleStagePresenter
    {
        private const string InspirationId = "field.bennett.inspiration-field";
        private readonly Dictionary<TeamSide, (string id, InspirationFieldVisual visual)> _fields = new();
        private InspirationFieldVisual _inspirationPrefab;

        public void PresentField(BattleEvent item)
        {
            var owner = item.FieldOwnerFighterId ?? item.SourceId;
            if (string.IsNullOrEmpty(owner) || !_teams.TryGetValue(owner, out var side)) return;
            if (item.Kind == BattleEventKind.FieldRemoved)
            {
                if (_fields.TryGetValue(side, out var active) && active.id == item.FieldId)
                    RetireField(side);
                return;
            }
            SetField(side, item.FieldDefinitionId == InspirationId ? item.FieldId : null, false);
        }

        // Snapshots restore a running loop. Only creation events should play the slam.
        public void SyncFields(BattleState state)
        {
            SyncField(TeamSide.Player, state?.Player.ActiveField);
            SyncField(TeamSide.Opponent, state?.Opponent.ActiveField);
        }

        private void SyncField(TeamSide side, BattleFieldInstance field)
        {
            var definition = field?.Definition;
            var matches = definition?.Id == InspirationId || definition?.PresentationKey == "vfx.field.inspiration-field";
            SetField(side, matches && field.RemainingDuration > 0 ? field.Id : null, true);
        }

        private void SetField(TeamSide side, string id, bool settled)
        {
            if (_fields.TryGetValue(side, out var active) && active.id == id && active.visual != null) return;
            RetireField(side);
            var other = side == TeamSide.Player ? TeamSide.Opponent : TeamSide.Player;
            if (string.IsNullOrEmpty(id) || !_entityTeamFronts.TryGetValue(side, out var row) ||
                !_entityTeamFronts.TryGetValue(other, out var opposite)) return;
            if (_inspirationPrefab == null)
                _inspirationPrefab = Resources.Load<InspirationFieldVisual>("InspirationField");
            if (_inspirationPrefab == null) return;

            var visual = Instantiate(_inspirationPrefab, row.rowCenter + Vector3.up * .045f, row.pose.rotation, transform);
            // Keep both teams' boundaries on their own half of the arena.
            var separation = Mathf.Abs(Vector3.Dot(opposite.rowCenter - row.rowCenter, row.pose.forward));
            var radius = row.usableWidth * .5f;
            visual.transform.localScale = new Vector3(radius, 1f, Mathf.Clamp(separation * .44f, 1f, radius));
            visual.Play(settled);
            _fields[side] = (id, visual);
        }

        private void RetireField(TeamSide side)
        {
            if (!_fields.TryGetValue(side, out var active)) return;
            if (active.visual != null) active.visual.Exit();
            _fields.Remove(side);
        }

        public void ClearFields()
        {
            _fields.Clear();
            foreach (var field in GetComponentsInChildren<InspirationFieldVisual>(true))
            {
                field.gameObject.SetActive(false);
                Destroy(field.gameObject);
            }
        }
    }
}
