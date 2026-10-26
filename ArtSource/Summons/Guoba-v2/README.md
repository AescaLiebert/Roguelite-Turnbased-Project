# Guoba v2 — reference pack and configurable clay blockout

This document records the preserved workflow steps **1–2** checkpoint. The subsequent early shading proof and connected form/topology refinement are documented in [README_stage03-04.md](README_stage03-04.md), with a separate `guoba_refined.blend`. UVs, painted maps and Blender/Unity shaders are documented in [README_stage05-06.md](README_stage05-06.md), with `guoba_textured.blend`.

Rigging, the four presentation clips, runtime LODs and Unity export are documented in [README_stage07-08.md](README_stage07-08.md), with `guoba_animated.blend` and the separate `GuobaV2` prefab.

The subsequent production summon replacement is documented in [README_gameplay.md](README_gameplay.md). It connects a combat variant to the existing Guoba catalog profile while preserving the earlier art checkpoints.

## Review the result

- `guoba_blockout.blend`: Blender **5.1.1**, with independent `GuobaV2_Seated_Clay` and `GuobaV2_Neutral_Clay` scenes. Opens on the seated three-quarter camera.
- `references/reference_bible.md`: evidence hierarchy, visible landmarks, tentative ratios, pose requirements and uncertainties.
- `references/originals/`: verbatim supplied references, including the gameplay recording.
- `config/guoba_blockout.json`: editable proportion and pose settings.
- `scripts/build_blockout.py`: deterministic mesh/camera/studio builder.
- `scripts/compose_review.py`: assembles review boards from the rendered PNGs.
- Review images, validation reports and source boards: `Artifacts/Summons/Guoba-v2/Stage01-02/` relative to the project root.

The recording and seated image are the primary shape/pose references. The labeled fanart turnaround supplies a provisional neutral construction pose. It does not establish a canonical standing model or hidden markings.

## What is editable

Each main volume retains a small cage and an unapplied subdivision modifier. The head is a broad, cheeked profile rather than a uniform sphere; the torso has a fuller belly and tapered shoulder transition. Ear discs, a shallow lobed muzzle, short limbs, rounded flat-soled feet and the low tail remain distinct construction parts.

The chili is an independent mesh under `Chili_Independent_Pivot`, with stem and left/right hand-attachment planning empties. The neutral scene keeps a parked chili hidden from the silhouette. The seated scene includes it in the visible triangle budget.

Optional landmark collections contain removable curves locating eyes, mask boundaries and the forehead marking. These are construction guides, hidden by default. They are projected onto the evaluated head; they are not final markings or texture maps. Reference images are packed as viewport-only image empties and never used by the clay material.

Both scenes are construction layouts. There is no armature or animation. Part intersections and local cage topology are deliberately provisional until the production-topology stage.

## Regenerate

Run from the project root using an **isolated Blender process**:

```powershell
& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' --background --factory-startup --python-exit-code 1 --python 'ArtSource/Summons/Guoba-v2/scripts/build_blockout.py' -- --render

& 'C:/Users/Apricha/AppData/Local/Programs/Python/Python313/python.exe' 'ArtSource/Summons/Guoba-v2/scripts/compose_review.py'
```

The modeling script uses Blender's bundled Python. The reference/board scripts require Pillow, and reference extraction also requires OpenCV; these are available in the Python installation shown above.

Omit `--render` to build the blend and numerical report only. For a partial camera review use, for example, `--render --pose seated --view side`. Partial renders do not refresh other views: the board composer checks provenance and rejects mixed configuration versions.

Optional paths: `--config <json>`, `--output <blend>`, `--artifacts <folder>`. Use a separate output and artifact folder to keep an alternate proportion study.

Regeneration starts from an empty scene in that isolated process and replaces generated construction. Save direct manual edits as a separate review blend, or transfer corrections into the configuration before rebuilding. The latest replaced blend is also copied to `Artifacts/.../Previous/guoba_blockout.previous.blend`. The builder first saves a new staging file, then replaces its own output, avoiding Blender's existing-file overwrite issue on this workstation.

## Parameters and how to judge them

All dimensions are **starting values**, not recovered game data. `nominal_standing_height_m` is a presentation scale, not a claim about Guoba's canonical height. The builder measures the actual evaluated neutral vertices to obtain that height, then applies the same scale to the seated construction. Each pose is placed on world ground using actual evaluated vertex extrema, including rotated soles.

| Control | Review and adjustment |
|---|---|
| Head width/depth/height and cheek fullness | Compare same-pose front and three-quarter silhouettes; correct proportions before adding subdivision |
| Muzzle width/height/depth/projection | Keep a small broad pad; projection is measured beyond a ray-cast head surface, while pad depth controls its thickness |
| Ear diameter/thickness/spread | Check round silhouette and shallow side thickness; avoid ball-like or overly elongated ears |
| Body width/depth/height and belly fullness | Preserve compact volume and a soft neck transition; avoid perspective-derived anatomy corrections |
| Arm/leg length, hand size, foot dimensions | Check neutral silhouette and seated sole/body clearance; production elbows/weighting are later work |
| Pose centers, compression, foot spread/pitch, arm reach | Correct pose placement separately from anatomy |
| Chili length/girth/curve and attachment locations | Check chest-crossing silhouette and plausible palm contact in front, side and three-quarter views |
| Subdivision level | Increase only for visible faceting at the intended camera; blockout accepts levels 0–3 and enforces the evaluated budget |

The hard cap is **1,500,000 evaluated triangles per character version**. Counts include the active subdivision and visible chili, and exclude hidden construction guides/reference images. There is no outline shell at this stage. Runtime density and performance are not established by a clay blockout.

## Review gates

1. Inspect the uncluttered clay front/side/back/three-quarter views before looking at guides.
2. Compare seated anatomy with the supplied close reference and recording; camera matching remains approximate.
3. Check the head/cheek silhouette, muzzle projection, ear thickness, belly compression, forward soles and chili placement.
4. Use `blockout_validation.json` and `independent_qa.json` for measured budget, ground contact and geometry checks.
5. Resolve documented reference uncertainties before treating standing anatomy or hidden markings as final.

The existing `ArtSource/Summons/Guoba` model, Unity prefabs and gameplay assets are outside this revision's output paths.
