using System.Collections;
using UnityEngine;

namespace FightingAllstar.Presentation.Combat
{
    public sealed partial class BattleStagePresenter
    {
        public void ReserveImpactTargets(string sourceId, System.Collections.Generic.IReadOnlyList<string> ids,
            FightingAllstar.Core.Content.HitReaction reaction)
        {
            if (_execution == null || ids == null) return;
            foreach (var target in ResolveViews(ids)) _execution.TargetBounds.Encapsulate(FighterBounds(target));
            SnapshotReactionPath(sourceId, ids, reaction);
        }

        /// <summary>Cosmetic outward pulse. Starts at contact and never delays damage or actor recovery.</summary>
        public IEnumerator SpreadBurst(string originId, bool final)
        {
            if (string.IsNullOrEmpty(originId) || !TryView(originId, out var origin)) yield break;
            EnsureEnergyMaterial();
            if (_energyMaterial == null) yield break;
            var bounds = _formationBounds.TryGetValue(originId, out var home) ? home : FighterBounds(origin);
            var center = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            var radius = Mathf.Max(bounds.extents.x, bounds.extents.z);
            foreach (var entry in _formationBounds)
                if (entry.Key != originId && SameTeam(originId, entry.Key))
                    radius = Mathf.Max(radius, Vector3.Distance(bounds.center, entry.Value.center));
            var root = new GameObject(final ? "Final Spread Burst" : "Normal Spread Pulse");
            root.transform.SetParent(transform, false);
            _electrifySpreads.Add(root); // Existing skip/disable cleanup owns cosmetic tails too.
            var color = final ? new Color(1f, .8f, .3f) : new Color(.9f, .95f, 1f);
            var ring = ElectrifyLine(root.transform, "Outward pulse", color, final ? .13f : .035f);
            ring.positionCount = 64; ring.loop = true;
            var positions = new Vector3[ring.positionCount];
            var elapsed = 0f;
            // Reuse the established feedback duration; no additional gameplay or playback timer.
            var duration = Mathf.Max(.05f, final ? reactionDuration : .28f);
            PlayCue(final ? SfxCue.SpreadFinalBurst : SfxCue.SpreadPulse);
            try
            {
                while (root != null && root.activeSelf && elapsed < duration)
                {
                    var t = Mathf.Clamp01(elapsed / duration);
                    for (var i = 0; i < positions.Length; i++)
                    {
                        var angle = i * Mathf.PI * 2 / positions.Length;
                        positions[i] = center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * Mathf.Lerp(bounds.extents.x, radius, t);
                    }
                    ring.SetPositions(positions);
                    ring.startColor = ring.endColor = new Color(color.r, color.g, color.b, 1 - t);
                    elapsed += Time.unscaledDeltaTime;
                    yield return null;
                }
            }
            finally
            {
                _electrifySpreads.Remove(root);
                if (root != null) { root.SetActive(false); ActorVisualEffectGeometry.Release(root); }
            }
        }
    }
}
