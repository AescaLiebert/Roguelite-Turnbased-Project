using System.Collections.Generic;
using FightingAllstar.Core.Combat;
using UnityEngine;

namespace FightingAllstar.Presentation.Combat
{
    public sealed partial class BattleStagePresenter
    {
        private readonly Dictionary<string, HitStyle> _hitStyles = new Dictionary<string, HitStyle>();
        private readonly List<HitVfxBurst> _hitPool = new List<HitVfxBurst>(12);
        private HitVfxCatalog _hitCatalog;
        private int _oldestHit;

        private void PresentHits(Dictionary<string, BattleEvent> facts, IReadOnlyList<BattleEvent> allImpacts = null)
        {
            if (!Application.isPlaying) return;
            foreach (var hit in facts.Values)
            {
                if (hit.WasDamageImmune || hit.Kind != BattleEventKind.DamageApplied ||
                    !TryView(hit.TargetId, out var target) || !target.gameObject.activeInHierarchy) continue;
                _hitStyles.TryGetValue(hit.SourceId ?? string.Empty, out var style);
                var preset = _hitCatalog != null ? _hitCatalog.Resolve(style, hit) : null;
                if (preset == null || _hitCatalog.prefab == null || _camera == null) continue;
                var bounds = FighterBounds(target);
                var normal = (_camera.transform.position - bounds.center).normalized;
                var extent = Vector3.Dot(bounds.extents, new Vector3(Mathf.Abs(normal.x), Mathf.Abs(normal.y), Mathf.Abs(normal.z)));
                var point = bounds.center + normal * (extent + .05f);
                var seed = unchecked((uint)(hit.Id * 397 + hit.HitIndex * 13 + 1));
                point += _camera.transform.up * (bounds.size.y * (.04f + .04f * ((int)(seed % 5) - 2)));
                var scale = Mathf.Clamp(bounds.size.y / 3f, .72f, 1.28f) * (facts.Count > 1 ? .85f : 1f);
                RentHit().Play(preset, point, _camera.transform.rotation, scale, seed, camera: _camera);
            }

            // Pick one contact SFX per batch across all impacts so higher-priority HitReaction
            // packets never drop a Crit, and System Damage (DOT / Punishment) never overrides
            // normal Series Hit, Crit, or Blocked SFX when they share a batch.
            // Priority: Unblocked Crit (4) > Normal/Reaction (3) > Blocked (2) > SystemPunishment (1) > DOT (0).
            BattleEvent loudestHit = null;
            var loudestStyle = HitStyle.General;
            var priority = -1;
            IEnumerable<BattleEvent> audioCandidates = allImpacts != null ? allImpacts : (IEnumerable<BattleEvent>)facts.Values;
            foreach (var hit in audioCandidates)
            {
                if (hit == null || hit.WasDamageImmune || hit.Kind != BattleEventKind.DamageApplied ||
                    !TryView(hit.TargetId, out var target) || !target.gameObject.activeInHierarchy) continue;
                var rank = SFXLibrary.IsDotDamage(hit) ? 0 :
                    SFXLibrary.IsSystemPunishment(hit) ? 1 :
                    hit.WasBlocked ? 2 :
                    hit.WasCritical ? 4 : 3;
                if (rank > priority)
                {
                    priority = rank;
                    loudestHit = hit;
                    _hitStyles.TryGetValue(hit.SourceId ?? string.Empty, out loudestStyle);
                }
            }
            if (loudestHit != null) _sfxPlayer?.PlayDamage(loudestStyle, loudestHit);
        }

        private HitVfxBurst RentHit()
        {
            foreach (var item in _hitPool) if (!item.gameObject.activeSelf) return item;
            if (_hitPool.Count < 12)
            {
                var item = Instantiate(_hitCatalog.prefab, transform);
                _hitPool.Add(item);
                return item;
            }
            var recycled = _hitPool[_oldestHit];
            _oldestHit = (_oldestHit + 1) % _hitPool.Count;
            recycled.StopBurst();
            return recycled;
        }

        private void ClearHits()
        {
            foreach (var item in _hitPool) if (item != null && item.gameObject.activeSelf) item.StopBurst();
            _sfxPlayer?.StopAll();
        }
    }
}
