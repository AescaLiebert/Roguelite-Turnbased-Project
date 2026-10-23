# Jade Screen v2 — Step 6 rigid animation source

`jade_screen_animated.blend` is a separate copy of the completed Step 5 painted
source. The Step 5 blend, FBX, UV atlas and textures remain unchanged. All five
final images remain packed in the animated blend for editable material previews.

## Rebuild and read-only audit

Run from the project root with Blender 5.1.1:

```powershell
& 'C:\Program Files\Blender Foundation\Blender 5.1\blender.exe' --background --python ArtSource/Summons/JadeScreen/V2/animate_jade_screen.py -- --proof
& 'C:\Program Files\Blender Foundation\Blender 5.1\blender.exe' --background --python ArtSource/Summons/JadeScreen/V2/animate_jade_screen.py
& 'C:\Program Files\Blender Foundation\Blender 5.1\blender.exe' --background --python ArtSource/Summons/JadeScreen/V2/audit_animated_export.py
```

The first command uses a tiny two-group fixture to verify the NLA/driver/baked-FBX
pipeline. The second builds the full source and FBX and verifies actual imported
pose trajectories for every clip. The last command independently checks assembled
world-space triangle corners and ordered UV0 corners without exporting or saving.
The scripts require only Blender's bundled Python/NumPy; no additional package is
installed by this stage.

`animation_config.json` owns clip durations, sample rate, markers and the runtime
shader contract. Local pose offsets, stagger and easing are editable in
`pose_keys()` inside `animate_jade_screen.py`. These are **starting values**,
not claimed exact captures of the reference animation. The reference contact sheet
shows the broad sequence: gold burst, architecture assembly, veil reveal, stable
wall. Unity owns visibility, the burst and the stationary localized impact ring.

## Hierarchy and authoring

The fixed identity root is `JadeScreenRig`. It has no keyed transform, root motion,
overall yaw, scale animation or following behavior. Its direct children are:

- `Rigid_Canopy_Left` and `Rigid_Canopy_Right`.
- `Rigid_Endcap_Left` and `Rigid_Endcap_Right`.
- `Rigid_Crest_Left` and `Rigid_Crest_Right`.
- `Rigid_SmallPendant_Left` and `Rigid_SmallPendant_Right`.
- `Rigid_Pendant_Left` and `Rigid_Pendant_Right`.
- `Rigid_LowerOrnament_Left` and `Rigid_LowerOrnament_Right`.
- `VeilFixed`, containing the original single `Veil` mesh.
- `MotionClock`, an empty authoring controller with no moving transform.

All original 111 mesh names remain intact under those groups. Group pivots move
to the bounding center of their own members; inverse local mesh offsets preserve
the exact assembled world pose. Geometry, triangle topology, UVs, material slots
and material assignments are content-hashed before and after grouping. The entity
retains **314,350 triangles**, without a second full-mesh breakup representation,
skinning, shape keys, vertex deformation or added decorative polygons.

`MotionClock` contains five editable custom-property Actions, also exposed as five
NLA tracks. Their names are `Spawn`, `Idle`, `AbsorbHit`, `Break` and `Despawn`.
Each Action includes every rigid group's translation and local Euler offsets.
Simple single-property drivers transfer these offsets to the rigid group
transforms. The FBX exporter evaluates those drivers and bakes ordinary local
transform curves into exactly five takes; no Blender driver/custom-property
execution is required in Unity.

The saved source opens in the assembled Idle pose. To preview a different clip in
Blender, unmute its NLA track on `MotionClock` and mute the others. Keep only one
track active. The export script temporarily enables all five tracks and uses
Blender's per-strip export isolation, then restores the Idle authoring pose.

| Clip | Starting duration | Authored rigid motion |
| --- | --- | --- |
| Spawn | 1.35 s | Holds before the .35 s burst marker, staggered local rise/inward assembly, slight settle, exact assembled rest at the end. |
| Idle | 3.00 s loop | All solid geometry and the veil remain stationary; endpoints match. |
| AbsorbHit | .42 s | All transforms remain at rest; Unity supplies the local veil hit response. |
| Break | .85 s | Existing groups release outward and downward with modest local tilt, then disappear through runtime visibility. |
| Despawn | .65 s | Existing groups settle gently downward with a small outward drift, then fade. |

Only local part rotations are used, chiefly in the screen's own front plane. All
scales remain positive unit values; the full wall never rotates toward a target.
The veil mesh does not move during any clip, keeping its UV hit/reveal coordinates
stable. The prefab's fixed team-front placement belongs to runtime presentation.

## Import contract and evidence

`animation.manifest.json` and
`Artifacts/Summons/JadeScreen-v2/Animation/source-export.json` record exact source,
config and FBX hashes, the unchanged Step 5 provenance, group membership/pivots,
part material roles and sampled source/FBX poses. The miniature proof lives beside
that report as `pipeline-proof.json`/`.fbx`.

FBX export force-keeps ordinary translation, rotation and scale tracks. Constant
root/import-correction/controller tracks and proven constant identity scale tracks
can be removed during Unity clip extraction. Mesh-local transforms are never
animated, so their proven constant tracks can also be omitted. Keep the explicit
rest location/rotation curves on rigid groups in Idle and AbsorbHit: they reset a
previous removal pose. Any varying root/scale track should fail import validation.

The full roundtrip verifies exactly five named takes at their configured lengths,
ordinary transform channels, 111 matching mesh names and 314,350 triangles. Actual
sampled pose matrix errors are below .000151 in world matrix units; Spawn, Idle and
AbsorbHit are below .000001. Idle/AbsorbHit show no authored movement. The source
assembled pose differs by less than .00000006 in matrix values after grouping.
These are measured serialization checks, not a claim of visual or performance
approval. Unity playback, shader timing, interruption/Skip and formation readability
are verified by the separate runtime integration fixtures and captures.

## Unity build, binding and effects

Unity's **Tools > Fighting Allstar > Summons > Build Jade Screen V2 Animation**
menu runs `BuildJadeScreenAnimated.Build(true)` and `Validate()`. For a changed
source, first use `Build(false)`, validate and inspect captures, then bind it. The
animated FBX is `Assets/Project/Art/Summons/JadeScreen/V2/Models/jade_screen_v2_animated.fbx`.
The live catalog now binds `V2/JadeScreenAnimatedPresentation.asset`, using
`V2/Prefabs/JadeScreenAnimated.prefab` and native clips under `V2/Animation/` named
`JadeScreen_{Spawn,Idle,AbsorbHit,Break,Despawn}.anim`.

The builder checks animated FBX and retained textured FBX provenance. It extracts
91 safe local-transform curves per clip across 13 groups and removes only proven
constant root/controller/scale tracks. All five bindings resolve; no AnimationEvents,
root motion or varying root/scale curves are accepted. The independently audited
animated FBX SHA-256 is
`27bf6771aa1c7a2537372e11f4e5bae33ad4d2d9873330073463b65884521a85`.

`JadeScreenVisualTimeline` implements the optional `BattleEntityVisualTimeline`
contract. `BattleEntityPresenter` supplies the sole presentation clock; the component
does not run another animation timer. Starting visibility is 0.27–0.52 s; the veil
reveals from 0.55–1.10 s, with the gold burst at 0.35 s and a glow at the reveal edge.
The veil's breakup cell scale is 18. These are editable visual starting controls,
not exact source-game measurements.

Three fixed shader ripple slots project impact positions onto the original veil UVs.
Rapid hits reuse the slots and absorption yields zero blocking frames. Removal clears
the pulses. A removal during partial entry first freezes the current part-local pose,
then fades its current opacity and reveal, preventing a snap to the assembled pose.
Settled removal uses the authored Break/Despawn curves. Skip, replacement, owner loss
and scene cleanup cancel the old timeline/wait; stale completion cannot restore Idle.
Removal completion checks current-view identity, so Skip during Break or Despawn
cannot delete a rebuilt view. Action completion/cancellation also checks current
action-token identity; an old completion cannot clear a newer reused action gate.
The placement root stays fixed for both teams. Capacity remains a fill-only UI with
no overhead text.

Owned entry/break VFX add one 128-triangle ring and twelve eight-triangle shards:
**224 FX triangles**, or **314,574 total mesh triangles**, with zero skinned meshes.
They share a third material; the architecture/veil retain their two shared materials.
Sampled animated architectural bounds are about 19.59 × 5.49 × 0.70. This motion
envelope is separate from the stable usable protective opening and is not a claim
that every hardware performance target is met.

## Captures and verification

`BuildJadeScreenAnimated.CaptureFrame(stateName, elapsed, battle, shot)` scrubs the
same imported curves and explicit visual clock used by the presenter.
`CaptureSequence(stateName, battle)` records key frames. State names are `Appearing`,
`Idle`, `Absorbing`, `Breaking` and `Despawning`. Full neutral state captures are
stored at 30 fps under `Artifacts/Summons/JadeScreen-v2/Animation/Frames/`, alongside
both-team key battle views. Fixtures use temporary unsaved scenes and restore the
existing scene/lighting state.

After those Unity frames exist, rebuild silent review previews with host Python
(Pillow and `imageio_ffmpeg`):

```powershell
python ArtSource/Summons/JadeScreen/V2/make_animation_previews.py
```

`JadeScreen-{Spawn,Break,Despawn,AbsorbHit}.{mp4,gif}` are 1280 × 480 at 30 fps.
The additional 0.6 s end hold is review padding, not an animation/resolver wait.
`previews.json` records the outputs. Previews are silent; they do not establish
audio feel or source-game sound fidelity.

`Animation/CaptureReview.json` records the inspected warm assembly/reveal, localized
hit response, distinct break/quiet release and readable actors in both battle
directions. Break and Despawn endpoints exactly match the empty neutral fixture:
maximum pixel difference 0, with zero pixels differing by more than 3. This is a
limited fixture comparison, not certification of every camera or occluder.

Current-run `Animation/UnityImport.json` and `Validation.json` pass with 111
architectural meshes/314,350 triangles, five expected clips, positive scales,
resolved curves, no root/scale curves or events, and zero shader errors.
`JadeScreenAnimationChecks.Run()` passes 320 assertions: fixed roots on both teams,
entry/stable reveal, three bounded rapid-hit ripples, immediate capacity fill,
zero-yield absorption, break, owner loss, Skip during entry/break/despawn, replacement,
stale view/action completions (including same-instance action reuse), invalid deltas
and scene cleanup. At 60 Hz fixture stepping Spawn takes 82 frames and Despawn 39.
`BattleEntityPlaybackChecks.Run()` and `TeamFrontEntityPlacementChecks.Run()` also
pass: windup/recovery/absorption 29/19/0 frames and all 12 owner/arena combinations,
including cross-owner/category replacement and no text. Results are retained in
`Animation/PlaybackChecks.txt`.

Step 6 is implemented and bound for in-game review. The detailed review record is
`Doc_7DSGCCopyCat/Docs(Template)/3_Outputs/Specs/jade-screen-v2-step6-review.md`.
Human reference-fidelity/game-feel approval, broader production integration and
target-device frame/memory acceptance remain separate.
