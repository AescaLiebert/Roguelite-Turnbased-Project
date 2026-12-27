# Crystallize implementation

## Gameplay

An eligible incoming Geo contact against Pyro, Hydro, Electro or Cryo queues an after-action barrier output. The root action finishes its hits, area targets, sequence effects and deferred After Action passive damage before one reaction cue and one shield grant are emitted per source/output/action.

```
D = sum of positive DamageApplied.Amount from this source/action to enemies whose aura triggered Crystallize
grant = floor(D × 3000 / 10000)
capacity = min(remaining Crystallize capacity + grant, source effective Max HP)
```

This is final resolved damage to the qualifying enemy target or targets, including overkill; it is not truncated to enemy remaining HP or enemy shield points spent. Damage to other enemies, even in the same AoE action, is excluded. Reflected damage is excluded. Different source actors and separately rooted counters/entity actions keep their own totals. No qualifying aura means no Crystallize.

The barrier uses an explicit `ResolvedDamage` snapshot/source type. `ElementalReactionDefinition.AfterActionBarrier` holds the reusable output recipe; no character-specific reaction branch is needed. Version-seven shipped elemental rules migrate to the new output. Existing coefficient, two-turn duration, accumulation, source Max HP cap and absorption efficiency are retained. For example, 10,000 final damage to an aura target grants 3,000 points even if the same AoE deals additional damage to enemies without qualifying auras; Noelle's +50% efficiency makes those points absorb 4,500 damage.

## Presentation and tuning

- Profile: `Assets/Project/Art/VFX/Crystallize/CrystallizeShieldVisual.asset`. Tune gold colors, surface/facet/shell-edge opacity, sphere diameter, plate count, curves, durations, orbit, particles and audio here.
- Prefab: `Assets/Project/Art/VFX/Crystallize/Prefabs/CrystallizeShield.prefab`.
- Registry binding: Crystallize aliases the existing `status.buff.geo-shield` visual in `Assets/Project/Data/StatusData/ElementalStatusData/em-GeoShield.asset`. It is classified as a neutral, grey barrier and retained in the Resources status catalog for player builds.
- Source art: `ArtSource/VFX/Crystallize/CrystallizeShield.blend`; source generator `Tools/Crystallize/BuildMeshes.py`.
- Gold sphere uses equal XYZ mesh dimensions and uniform runtime scaling. Parent scale is compensated, including rotated, nonuniformly scaled actor roots. Sizing encloses the body instead of stretching to an oval.
- Entry 0.45 s; hit 0.12 s; refresh 0.18 s; natural expiry 0.35 s; break 0.25 s. These are visual timings, independent of combat turns.
- Capacity follows the profiled status instances, so another remaining barrier cannot keep Crystallize alive. Generic shields retain their existing cyan presentation. Restoration from replay/state starts active without an artificial entry. Death/reserve/battle cleanup releases the effect. Cinematic hiding restores without replaying entry.
- Shared mesh/material, property blocks, pooled instances and bounded particle counts avoid per-hit shell allocation.

## Review artifacts

[Motion preview](shield-lifecycle.mp4) demonstrates entry, active, hit, refresh, expiry, another entry and break, using the actual Unity shader/meshes/controller and authored audio cues. [Contact sheet](shield-contact-sheet.jpg) includes both close and wide camera samples.

The VFX review uses a neutral full-body mannequin. Noelle's current roster prefab is a portrait-textured stand-in with a legacy Standard material; it is not a 3D Noelle model. The integration checks still use the actual authored fighter prefab. Existing character art/materials and unsaved active scene are preserved. The isolated editor renders show the shell/facet animation; runtime-only particle emission is not rendered in this clip.

## Verification

- Core build: Release, zero warnings/errors; rebuilt the plugin consumed by Unity.
- Dedicated combat suite: 45 assertions, including neutral/grey classification, single/multi-hit, AoE, extra action damage, deferred After Action passive damage, overkill, no aura, accumulation/cap, replay, snapshot round-trip, migration and the currently authored Noelle stance AoE.
- Existing summon runtime suite: 349 assertions passed.
- Unity visual/integration checks: see [machine-readable evidence](visual-evidence.json). Covers shader/assets/catalog, spherical bounds, uniform runtime scale, nonuniform actor scale, full body coverage, entry/refresh/hit/expiry/break, coexisting barriers, pooling, reserve, cinematic hiding, replay reconstruction and active-scene preservation.
- Unity console after verification: no error entries. Validation does not claim a manual full-match Play Mode review or a player build.
- The older `--geo-only` suite stops at a migration-idempotence fixture because the current user-authored Noelle stance tuning differs from the migration defaults. The implementation preserves the user's current tuning; the dedicated Crystallize suite tests that native kit dynamically. Unrelated legacy elemental-suite failures were not changed.

Rebuild meshes with Blender background mode and `Tools/Crystallize/BuildMeshes.py`; run `BuildAudio.py` if regenerating original cues. In Unity use **Tools > Fighting Allstar > Crystallize > Build Shield Assets**, then **Verify and Render Shield**. Call `CrystallizeShieldVerification.RenderAnimation()` and run `EncodePreview.py` to regenerate the motion preview.
