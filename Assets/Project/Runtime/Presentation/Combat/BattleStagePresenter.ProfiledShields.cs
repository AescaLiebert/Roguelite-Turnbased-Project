using System;
using System.Collections.Generic;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using UnityEngine;

namespace FightingAllstar.Presentation.Combat
{
    public sealed partial class BattleStagePresenter
    {
        private sealed class ProfiledShieldSlot
        {
            public string FighterId;
            public ActorShieldVisual Visual;
        }
        private readonly Dictionary<string, ProfiledShieldSlot> _profiledShields = new Dictionary<string, ProfiledShieldSlot>();
        private readonly Dictionary<ShieldVisualProfile, Queue<ActorShieldVisual>> _shieldPools = new Dictionary<ShieldVisualProfile, Queue<ActorShieldVisual>>();
        private readonly Dictionary<string, int> _genericShieldCapacity = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _genericShieldImpacts = new Dictionary<string, int>();
        private Transform _shieldPoolRoot;

        public bool UsesShieldProfile(string recipeId)
        {
            if (string.IsNullOrEmpty(recipeId)) return false;
            return StatusVisualData.Get(recipeId, StatusPolarity.Buff)?.ShieldVisualProfile != null ||
                StatusVisualData.Get(recipeId, StatusPolarity.Neutral)?.ShieldVisualProfile != null ||
                StatusVisualData.Get(recipeId, StatusPolarity.Debuff)?.ShieldVisualProfile != null;
        }

        private int SyncProfiledShields(FighterState fighter, BattleEvent cause)
        {
            var desired = new Dictionary<ShieldVisualProfile, int>();
            var visible = fighter.IsAlive && fighter.Health > 0 && !fighter.IsReserve;
            if (visible)
                foreach (var status in fighter.Statuses?.Instances ?? new List<StatusInstance>())
                {
                    if (status?.Recipe == null || status.ShieldRemaining <= 0 || (status.Recipe.Behavior & StatusBehavior.Barrier) == 0) continue;
                    var profile = StatusVisualData.Get(status.RecipeId ?? status.Recipe.Id, status.Recipe.Polarity)?.ShieldVisualProfile;
                    if (profile == null || profile.Prefab == null || profile.Material == null) continue;
                    desired.TryGetValue(profile, out var amount);
                    desired[profile] = (int)Math.Min(int.MaxValue, (long)amount + status.ShieldRemaining);
                }
            var profiledCapacity = 0L;
            foreach (var pair in desired)
            {
                profiledCapacity += pair.Value;
                var key = fighter.Id + "\0" + pair.Key.GetEntityId().ToString();
                if (!_profiledShields.TryGetValue(key, out var slot) || slot.Visual == null)
                {
                    if (!TryView(fighter.Id, out var view)) continue;
                    var profile = pair.Key;
                    var visual = AcquireShield(profile, view);
                    var hasBounds = TryGetFighterBounds(view, out var bounds);
                    var height = hasBounds ? bounds.size.y : FighterHeight(view);
                    var radius = hasBounds ? Mathf.Max(bounds.extents.x, bounds.extents.z) : FighterRadius(view);
                    var center = hasBounds ? bounds.center : view.position + Vector3.up * height * .5f;
                    slot = new ProfiledShieldSlot { FighterId = fighter.Id, Visual = visual };
                    _profiledShields[key] = slot;
                    visual.Configure(profile, height, radius, view.InverseTransformPoint(center), () => {
                        if (_profiledShields.TryGetValue(key, out var current) && current.Visual == visual) _profiledShields.Remove(key);
                        PoolShield(profile, visual);
                    });
                    visual.SetHidden(_suppressedPersistentEffects.Contains(fighter.Id));
                }
                if (cause?.Kind == BattleEventKind.DamageApplied && TryView(cause.SourceId, out var attacker))
                    slot.Visual.ImpactFrom(attacker.position);
                slot.Visual.Synchronize(BattleCharacterInspector.EffectiveShield(fighter, pair.Value), cause?.Kind == BattleEventKind.StatusApplied,
                    cause?.Kind == BattleEventKind.DamageApplied, Time.unscaledTime);
            }
            foreach (var slot in new List<ProfiledShieldSlot>(_profiledShields.Values))
                if (slot.FighterId == fighter.Id && slot.Visual != null && !desired.ContainsKey(slot.Visual.Profile))
                {
                    if (!visible)
                    {
                        var key = fighter.Id + "\0" + slot.Visual.Profile.GetEntityId().ToString();
                        _profiledShields.Remove(key); PoolShield(slot.Visual.Profile, slot.Visual);
                    }
                    else slot.Visual.Synchronize(0, false, cause?.Kind == BattleEventKind.DamageApplied, Time.unscaledTime);
                }
            var generic = Mathf.Max(0, fighter.Shield - (int)Math.Min(int.MaxValue, profiledCapacity));
            _genericShieldCapacity.TryGetValue(fighter.Id, out var previousGeneric);
            if (cause?.Kind == BattleEventKind.DamageApplied)
                _genericShieldImpacts[fighter.Id] = generic < previousGeneric ? (generic == 0 ? 2 : 1) : 0;
            _genericShieldCapacity[fighter.Id] = generic;
            return visible ? generic : 0;
        }

        private ActorShieldVisual AcquireShield(ShieldVisualProfile profile, Transform actor)
        {
            if (_shieldPools.TryGetValue(profile, out var pool))
                while (pool.Count > 0)
                {
                    var recycled = pool.Dequeue();
                    if (recycled == null) continue;
                    recycled.transform.SetParent(actor, false); recycled.gameObject.SetActive(true); return recycled;
                }
            var result = Instantiate(profile.Prefab, actor, false);
            result.name = profile.name + " Shield"; result.gameObject.hideFlags = HideFlags.DontSave;
            result.gameObject.SetActive(true); return result;
        }

        private void PoolShield(ShieldVisualProfile profile, ActorShieldVisual visual)
        {
            if (visual == null) return;
            visual.ResetForPool();
            if (_shieldPoolRoot == null)
            {
                _shieldPoolRoot = new GameObject("Reusable shield visuals").transform;
                _shieldPoolRoot.SetParent(transform, false); _shieldPoolRoot.gameObject.hideFlags = HideFlags.DontSave;
            }
            visual.transform.SetParent(_shieldPoolRoot, false);
            if (!_shieldPools.TryGetValue(profile, out var pool)) _shieldPools[profile] = pool = new Queue<ActorShieldVisual>();
            pool.Enqueue(visual);
        }

        private bool GenericShieldImpact(string id, ref bool broken)
        {
            if (!_genericShieldImpacts.TryGetValue(id, out var impact)) return true;
            _genericShieldImpacts.Remove(id); broken = impact == 2; return impact > 0;
        }

        private void HideProfiledShields(string id, bool hidden)
        {
            foreach (var slot in _profiledShields.Values)
                if (slot.FighterId == id && slot.Visual != null) slot.Visual.SetHidden(hidden);
        }

        private void ClearProfiledShields()
        {
            foreach (var slot in _profiledShields.Values)
                if (slot.Visual != null) { slot.Visual.ResetForPool(); ActorVisualEffectGeometry.Release(slot.Visual.gameObject); }
            _profiledShields.Clear(); _shieldPools.Clear(); _genericShieldCapacity.Clear(); _genericShieldImpacts.Clear();
            if (_shieldPoolRoot != null) ActorVisualEffectGeometry.Release(_shieldPoolRoot.gameObject);
            _shieldPoolRoot = null;
        }
    }
}
