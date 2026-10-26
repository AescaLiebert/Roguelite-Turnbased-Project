# Guoba v2 — steps 7–8

`guoba_animated.blend` adds a seated presentation rig, four editable actions and a separate runtime export scene. `Export/GuobaV2.fbx` contains the rig, actions and three mutually exclusive mesh LODs. The Unity delivery is a separate `GuobaV2` prefab, controller, materials, animation clips and review scene. The existing Guoba gameplay prefab and presentation profile remain unchanged.

The character keeps a closed cream muzzle with **no visible mouth**, mouth line, cavity, jaw opening or lip animation. The fire origin is an invisible bone socket; it does not require an opening in the model.

## Open and review

- `guoba_animated.blend` opens on `GuobaV2_Animated`, with the approved seated skin, studio camera and `Guoba_Idle` active. Select `Guoba_Rig` and choose an action in Blender's Action Editor. The NLA tracks are muted for direct action playback; the exporter temporarily enables them when writing separate FBX takes.
- `GuobaV2_RuntimeExport` holds the baked LOD meshes and shared skeleton. Its three LOD collections are alternatives for export, not three characters to render together.
- `Export/GuobaV2.fbx` and `export_manifest.json` are the exported model and its bone, unit, clip, texture, source-hash and triangle contract.
- `Assets/Project/Art/Summons/GuobaV2/Prefabs/GuobaV2.prefab` is the new Unity art prefab.
- `Assets/Project/Art/Summons/GuobaV2/Scenes/GuobaV2_Review.unity` is the standalone Unity review scene. Its camera and white directional light are included. It uses the project's existing URP configuration.
- `Artifacts/Summons/Guoba-v2/Stage07-08/07_guoba_animation_preview.mp4` shows the saved Blender actions. The adjacent key-pose and Unity review boards document the source and import separately.

## Rig and skin

The bind pose is the reviewed seated pose, matching the supplied gameplay use. It is not a neutral-standing rig converted into a seated shape. A later standing/walking requirement needs its own deformation review.

The 23 bones include Root, Pelvis, Spine, Chest, Neck, Head; two upper-arm/forearm/hand chains; two thigh/shin/foot chains; Tail; two ears; Pepper; and FireSocket. Major body bones have local Y along world +Z. Arm and leg bones follow their joint centers. Root carries vertical travel and uniform scale; the animation does not move horizontally.

Weights are assigned through the reviewed anatomical socket and routing loops, with smooth transitions at shoulders, elbows, wrists, hips, knees, ankles, ears and tail. Cage indices and `GuobaUV` stay unchanged. Subdivision precedes the linear armature deformation, matching the runtime meshes baked before export. Runtime weights are pruned and normalized again **after** subdivision, with at most four bone influences per vertex. No heat-weighting, remesh, face topology change or mouth construction is used.

Eyes and nose follow Head. The pepper and stem follow Pepper, parented to Chest; the hands do not animate away from the grip. The hidden FireSocket follows Head. Bones and mesh object transforms are applied in meters, with identity armature/object scale. The working character scale is a presentation choice, not a measured canonical game height.

## Actions and timing

| Action | Source frames at 30 fps | Duration | End behavior |
| --- | --- | ---: | --- |
| Guoba_Idle | 1–61 | 2.0 s | Exact loop pose join |
| Guoba_Summon | 1–31 | 1.0 s | Airborne entrance, soft landing, exact idle join |
| Guoba_Attack | 1–46 | 1.5 s | Backward preparation, forward breath aim, exact idle recovery |
| Guoba_Despawn | 1–19 | 0.6 s | Lift and uniform shrink to 0.08 scale; external presentation can hide on completion |

These are **authored starting values**, guided by broad observations in the supplied recording. The recording's screen capture frame rate, camera and obscuring effects do not establish original production timing. The recording and source images remain preserved in `references/originals/`.

`config/guoba_animation.json` is the editable source. It stores key poses, periodic idle motion, durations, intent, review times and test criteria. The action builder samples every source frame with linear curve interpolation, avoiding export resampling overshoot. Summon and attack join the first idle pose; disappearance never scales a skin bind matrix to zero.

Exact presentation hooks are FireStart **0.48 s**, FireEnd **0.95 s**, Land **0.60 s**, Ready **1.00 s**, and Hide **0.60 s** in their respective clips. Blender pose markers round to integer frames; integration should read the exact seconds in the configuration/export manifest. These hooks do not execute damage, audio or gameplay events.

The pure-data Unity controller defaults to Idle. Its `Summon`, `Attack` and `Despawn` trigger parameters enter the corresponding states. Summon and Attack return to Idle at completion; Despawn holds its last pose. Any-state transitions allow presentation interruption by another trigger. Transition durations 0.04/0.06 s are starting settings; resources, combat eligibility and damage rules remain the game's responsibility.

The Unity prefab includes a small `FirePreview` particle effect attached to the socket. Extracted animation curves show it during 0.48–0.95 s of Attack and hide it during other clips. It is an authored timing/socket proof, not a reconstruction of Genshin's fire effect. There are no new runtime C# components. A maximum of 48 particle billboards adds at most 96 triangles. Remove or replace this preview for the final gameplay VFX.

## Runtime LODs and coordinate convention

| LOD | Mesh subdivision | Character and pepper triangles |
| --- | ---: | ---: |
| LOD0 | 2 | 217,056 |
| LOD1 | 1 | 54,264 |
| LOD2 | Cage | 13,236 |

LOD0 uses a consistent subdivision setting on small parts, so it is slightly denser than the 193,440-triangle editable source scene. Only one LOD is rendered by the prefab's LODGroup. Its initial screen-relative thresholds are 0.35 / 0.16 / 0.02, with no crossfade; inspect the intended gameplay camera before tuning them. All three LODs together occupy 284,556 stored triangles. The heaviest active character plus fire preview is at most **217,152 triangles**, below the 1,500,000 ceiling. No outline hull is added.

Blender source is Z-up with the face toward -Y. FBX export uses -Z forward/Y up and one meter per unit. The tested Unity importer produces a mesh facing -Z. The prefab retains a **180° Y visual correction** so its default appearance faces world +Z. Preserve that authored yaw when a gameplay placement system overwrites rotations; the raw model and prefab do not share an identity-facing convention. The original presentation system's model-yaw field can handle this on later integration.

The importer samples all source frames to extend each skinned mesh's local culling bounds over the airborne motion. It creates a Generic avatar, preserves the full bone hierarchy and FireSocket, disables root-motion extraction at playback, and keeps Root's baked vertical travel and scale in the pose.

## Unity materials and isolation

The main project uses Gamma color space. The staged shader include explicitly decodes authored color endpoints before mixing and encodes the result under `UNITY_COLORSPACE_GAMMA`; its Linear branch retains the earlier behavior. This integration copy is separate from the preserved step-6 shader sources. BaseColor and ShadowColor import as sRGB; ControlMap remains linear, with alpha used as independent outline data. Texture mipmaps and clamp wrapping are enabled, and the initial delivery is uncompressed for visual review.

Unity 6000.3.4f1 / URP 17.3 / Direct3D11 validation runs in a private local project made from installed package-cache paths. It checks the imported bones, bindposes, skin weights, all four clips, real Animator state playback and the URP material. Character review images render Unity's sampled `BakeMesh` geometry through URP so editor-only capture does not use stale GPU skin caches. They do not certify GPU skinning performance or another graphics/build target.

The live Unity Editor was in a user-owned Play session. No refresh command, scene switch, Play-mode toggle or ProjectSettings change was sent to it. Only generated non-script art assets and their metadata are staged under the new `GuobaV2` directory. Unity may import those files through its normal asset watcher. No existing gameplay asset is replaced.

## Validation and practical limits

Independent saved-file checks reopen the blend without saving it. They verify normalized cage weights, UV identity, finite skeleton/geometry for all 157 integer frames, grip contact, rest/landing ground contact, idle/end-state joins, root-yaw invariance and selected maximum-resolution deformation extremes. Body and head skins pass nonadjacent self-intersection checks; intentional overlaps between separate neck/head/eye objects are excluded.

Independent FBX round-trip checks verify all 21 LOD meshes, triangle counts, meter-space geometry, unique world-position/UV pairs, normalized weights, the 23-bone hierarchy and all clip durations. Prior blockout, refined and textured source SHA hashes remain unchanged. Machine-readable reports are under `Stage07-08/Review/`; Unity import/material/controller reports and screenshots are under `Stage07-08/Unity/`.

Micro-review: play summon → idle → attack at the intended camera, repeat Attack, interrupt with Despawn, then restart Summon. Pass if anticipation reads before the fire window, hands stay on the pepper, feet land without sliding through the floor, the idle seam does not jump, all LODs preserve face/pads, and no mouth appears. If the pose fails, correct skin weights before adding density; if timing is unclear, adjust anticipation or fire-window key times in small frame increments and rerun contact checks. Actual frame time, platform compression, final VFX/audio, battle-profile hookup and canonical hidden markings remain unverified.

## Rebuild

```powershell
& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' --background --factory-startup --python-exit-code 1 --python 'ArtSource/Summons/Guoba-v2/scripts/build_animated.py'

& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' --background --factory-startup --python-exit-code 1 --python 'ArtSource/Summons/Guoba-v2/scripts/render_animated_review.py'

& 'C:/Users/Apricha/AppData/Local/Programs/Python/Python313/python.exe' 'ArtSource/Summons/Guoba-v2/scripts/compose_animated_review.py'
```

The builder preserves the last replaced animated blend in the stage `Previous/` folder. Save manual animation/sculpt edits separately before regenerating. For independent QA, run `Review/independent_animation_qa.py` and `Review/independent_fbx_roundtrip.py` with the same Blender background command. `UnityIntegration/` contains the isolated importer, project preparer and guarded non-script asset staging utility; see its README before regenerating Unity assets.

Primary export reference: [Blender 5.1 FBX operators](https://docs.blender.org/api/5.1/bpy.ops.export_scene.html). Unity API behavior is verified by the private importer/controller run against the installed engine and URP packages.
