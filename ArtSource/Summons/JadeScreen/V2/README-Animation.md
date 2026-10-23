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
