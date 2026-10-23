---
slug: jade-screen-v2-step34
status: draft
source: manual
gdd_tags: [mechanics, actor-camera, architecture]
owner: codex
human_checkpoint: required
next_agent: human
blocked_by: []
---

# Jade Screen v2 — Steps 3–4 implementation and review

Date: 2026-10-23. The user authorized Step 3 (gold/veil material proof) and Step 4 (detailed architectural geometry/controlled sculpt). Both stages now have confirmed source, exported/imported assets, measured reports and matched captures. Final post-bind checks are pending confirmation; human fidelity approval and final target-device performance are not claimed. The [Step 1–2 record](jade-screen-v2-step12-review.md) preserves the blueprint, clay blockout and fixed-placement baseline; the [workflow](jade-screen-v2-art-workflow.md) defines the complete later pipeline.

The gold/veil proof precedes the detailed geometry review. Current permission covers proof materials/shader controls, clean traced graphic masks and detailed geometry source/export. Final UV/bakes/paint, entry/impact/break clips, full production integration and final performance acceptance are Step 5 onward and remain pending.

## Confirmed outputs

`ArtSource/Summons/JadeScreen/V2/` now contains the separate `jade_screen_master.blend`, `build_detailed_jade_screen.py`, `geometry.py`, `relief.py`, `detailed_shape_config.json`, `detailed.manifest.json` and `README-Detailed.md`. The retained reference curves define the silhouettes. Controlled analytic relief adds rounded ridges/channels without moving their X/Z outline; layered lips/rims, recessed faces, faceted pendants and lower cap depth refine the architectural assembly. The original blockout remains available for matched comparison.

| Detailed geometry measurement | Confirmed result |
| --- | --- |
| Evaluated Blender / FBX round-trip / Unity triangles | **314,350 / 314,350 / 314,350** |
| Mesh parts / Unity renderers | 111 |
| Degenerate triangles | 0 |
| Closed-solid validation | Every solid manifold; one intentional veil sheet has 112 boundary edges |
| Maximum FBX round-trip veil UV0 error | `3.3897607387700646e-8` |
| Unity width × height × depth | 17.5844688 × 3.99504232 × 0.5675342 m |
| Source geometry bottom / top | 0.2207743 / 4.2158165 m above source root; the integration run samples the imported crest near 4.21926 m |
| Maximum usable veil width | 14 m, unchanged |
| Export payload | Positive scales, one veil, no animation actions, cameras or lights |

The complete intact entity is below the approved 1.5 million-triangle ceiling. It contains no simultaneous breakup copy or LOD cross-fade. Source and imported dimensions are identified separately rather than assuming axis/import sampling produces the same top value. Geometry validation and triangle consistency are not a device performance result.

`textures.py` creates `Assets/Project/Art/Summons/JadeScreen/V2/Textures/Proof/JadeScreenVeilMask.png`, a **4096 × 1024 numeric RGBA** mask sampled from the retained curves, not screenshot pixels. R is emblem/cloud artwork, G curved border, B the three dividers and A curved inside coverage. It imports with sRGB and alpha dilation off, Clamp, Trilinear, mipmaps and maximum size 4096. `veil-proof.md` documents the channels, UV0 rectangle and shader contract. The detailed export omits the clay graphic/divider ribbon meshes and uses one veil sheet.

`Assets/Project/Art/Summons/JadeScreen/V2/Shaders/JadeScreenVeil.shader` provides the `FightingAllstar/JadeScreenVeil` proof. Separate opaque gold/recess materials use URP Lit. The veil uses one two-sided alpha-blended pass, depth testing and no depth writes, without a scene-color/depth texture dependency. Reveal/hit/break controls are available as static proof parameters; no automatic animation or gameplay timer is introduced.

## Visual review priorities

| Priority | Reference evidence / improvement |
| --- | --- |
| Gold hierarchy | `ReferenceAnalysis/reference-lit.png` shows warm gold raised edges, restrained bright bevels and deep brown inset faces. Avoid flat orange, chrome-like glare or loss of the recess pattern. |
| Veil transmission | Lit and close references keep the environment visible through a faint sheet. Tune body tint independently from pale flowing emblem/cloud lines and darker dividers. Idle should not reproduce the entry burst's brightness. |
| Graphic identity | Preserve the circular flowing emblem, curved cloud border, three dividers/four fields and rounded lower outline. Use the authored trace; do not replace them with generic Geo diamonds or random curls. |
| Crest/openwork | Taper and round the paired crest and rail relief while preserving distinctive tips, holes and negative spaces. Broad flat clay plates need intentional depth. |
| Layered endcaps | Broad recessed faces, stepped meanders and raised gold rims must read as layered architecture rather than a thin wire outline. |
| Lower ornaments | Add the reference's stepped double-tier cap, inset V and faceted point. Retain suspended gaps and avoid invented supports. |

Rear carving, hidden depth and unresolved low-resolution graphic detail are interpretations. Keep those choices explicit. Extra triangles on flat faces do not compensate for a wrong motif or silhouette.

## Recorded proof tuning

These are the **actual retuned proof settings, retained as starting values**, not measured Genshin material properties or final material approval. The project remains in its current URP/Gamma setup. Neutral captures use a controlled gray softbox cubemap and two directional lights. Battle captures clone the current arena into an unsaved additive scene and use its existing custom reflection; cloned native reflection-probe components are disabled to avoid the URP preview/native probe-null issue. No project renderer configuration or package change is part of the proof.

| Control | Starting value | Micro-test, pass condition and adjustment |
| --- | --- | --- |
| Gold RGB / metallic / smoothness | `(0.88, 0.61, 0.20)` / 0.42 / 0.38 | Sweep the proof light across relief. Pass when a localized warm highlight travels over relief while the face remains gold. If it becomes a white/chrome patch, lower smoothness/reflection intensity; if relief stays dull, adjust lighting and bevel first, then smoothness. |
| Raised gold RGB / metallic / smoothness | `(0.98, 0.76, 0.34)` / 0.46 / 0.42 | Pass when thin rims separate from broad gold faces without washing the crest/corner into one bright patch. Reduce edge value or reflection contribution if it dominates; inspect bevel form before increasing brightness. |
| Recess RGB / metallic / smoothness | `(0.095, 0.054, 0.025)` / 0.30 / 0.30 | Compare front and grazing neutral views. Pass when inset shapes remain darker than rims without turning featureless black. Raise base value/ambient contribution if lost; reduce smoothness if recess highlights compete with trim. |
| Idle veil body opacity | 0.055 | Compare no screen, one screen and two screens with the same actors/background. Pass when actor contours and floor/environment cues remain clear. Lower body opacity/tint if overlapping sheets create fog; raise only if the sheet cannot be located after its border/graphics are readable. |
| Emblem/cloud graphic opacity | 0.48 | Inspect at battle distance, light and dark backgrounds, from both sides. Pass when the flowing motif is recognizable but does not overpower actors/impact feedback. Lower opacity/emission if two emblems form a dominant white knot; raise line weight/mip support before raising glow if distant lines vanish. |
| Curved border opacity | 0.62 | Pass when the suspended lower contour can be followed without becoming an opaque structural bottom rail. Lower opacity/line intensity if it reads as a beam; keep the actual mesh contour unchanged. |
| Divider opacity | 0.32 | Pass when the three divisions remain visible as four fields without looking like solid structural bars. Lower if they cut actor silhouettes; raise gently if the four-field organization disappears. |
| Idle artwork emission gain | 0.12 | Check with the normal exposure and bloom configuration. Pass when artwork remains pale and bounded. Reduce toward zero if it blooms into an opaque veil or obscures contours; do not use emission to hide missing artwork. |

These values apply only to controls with the stated normalized meanings. If the proof shader exposes different units, document the conversion or replace the row with an equivalently tested starting value. Geometry depth/bevel/tessellation choices should be recorded by the detailed-source configuration rather than inferred as source-game measurements.

## Go/no-go review

| View / scenario | Go | No-go / response |
| --- | --- | --- |
| Neutral front, then grazing light | Gold ridge, dark recess, hole and silhouette are distinguishable; large curved crest lines remain smooth after triangulation. | Flatness, sealed holes, self-intersections or highlights hiding the motif: revise local forms/bevels before adding subdivision. |
| Reference overlay | Major contour, stepped corners, suspended gaps and flowing graphic identity remain recognizable; central-span extension preserves ornament proportions. | New supports, solid bottom rail, generic motifs or whole-model X stretch: restore the authored silhouette/span policy. |
| Actual player battle camera | All three slot actors, opposing target outline and ordinary combat feedback remain readable. The veil opening covers the existing measured torso/head envelope. | Dense tint/glow or architectural parts concealing the important silhouettes: tune material hierarchy and inspect the fixed pose; do not turn the screen toward the camera. |
| Opponent camera / back side | Appropriate back-side gold/veil response, readable capacity fill and stable positive-scale orientation. | Vanished faces, black shading, mirrored text-like graphics or one-sided transparency: fix culling/normals/art orientation without negative scale. |
| One screen on each team | Both frames can be located; actors and floor remain readable through overlapping sheets; near/far ordering is coherent. | Opaque fog, sorting pops, far actors drawn through opaque trim or two emblems merging into a dominant bright shape: revise transparency/order/line opacity and recapture. |
| Root and lifecycle regression | Fixed placement, single slot per team, fill-only capacity UI and existing finite/nonblocking playback remain intact. | Root yaw/scale animation, added overhead text, waiting on a looping idle or leaked replaced view: fix the integration before visual sign-off. |

Current `UnityBlockout/front.png` provides a useful overlapping-emblem baseline, not a material acceptance image. Test the proof at the same camera before judging whether visibility improved. Target-device performance acceptance and animation feedback remain later gates.

## Confirmed evidence and current status

Paths in this section are relative to the repository root. Source/export/import reports and capture files below are confirmed. Their presence does not substitute for human fidelity approval or later target-device performance acceptance.

| Slot | Expected evidence / status |
| --- | --- |
| `ArtSource/Summons/JadeScreen/V2/` | Confirmed baseline editable trace/config/blockout source; preserve it for comparison. |
| `ArtSource/Summons/JadeScreen/V2/detailed.manifest.json`, `README-Detailed.md` | Detailed source/config, evaluated counts, bounds, mesh roles, uncertainty and rebuild commands. |
| `ArtSource/Summons/JadeScreen/V2/textures.py`, `veil-proof.md` | Traced numeric mask generation, channel/UV/import/shader contract. |
| `Artifacts/Summons/JadeScreen-v2/DetailedGeometry/` | `clay-front.png`, `clay-rear.png`, `clay-side.png`, `clay-three-quarter.png`, crest/corner grazing and blockout matched views, `clay-pendant-close.png`, evaluation and manifest. |
| `Artifacts/Summons/JadeScreen-v2/DetailedGeometry/fbx-round-trip-audit.json` | Exact export hash, 314,350 triangles, 111 meshes, zero degenerates, positive scales, one veil and UV0 consistency. |
| `Assets/Project/Editor/BuildJadeScreenLookdev.cs`, `BuildJadeScreenLookdev.Captures.cs` | Reproducible Unity import/material/profile builder and isolated neutral/battle capture fixtures. |
| `Artifacts/Summons/JadeScreen-v2/Lookdev/MaterialProofImport.json`, `DetailedImport.json` | Separate proof/detailed profiles; detailed import has 314,350 triangles and 111 renderers. The detailed profile is bound in the live presentation catalog. |
| `Artifacts/Summons/JadeScreen-v2/Lookdev/MaterialProof/` | `neutral-front.png`, `neutral-grazing.png`, `neutral-rear.png`, `neutral-crest.png`, `neutral-corner.png`; `battle-baseline.png`, `battle-single.png`, `battle-player.png`, `battle-opponent.png`, `battle-overlap.png`. |
| `Artifacts/Summons/JadeScreen-v2/Lookdev/Detailed/` | Same neutral/battle matched views using the detailed geometry. |
| `Assets/Project/Art/Summons/JadeScreen/V2/JadeScreenMaterialProofPresentation.asset`, `JadeScreenDetailedPresentation.asset` | Separate review profiles; original blockout preserved. The detailed profile replaces the clay binding for in-game review. |
| `Artifacts/Summons/JadeScreen-v2/PlacementChecks.json` | Post-bind PASS: 12 owner/arena combinations, opposing teams, sparse/rotated anchors, no turning, cross-owner/category replacement, wait cancellation, preserved Oz/Guoba and capacity-only UI. |
| `Artifacts/Summons/JadeScreen-v2/Lookdev/PlaybackChecks.txt` | Post-bind PASS: independent completion clocks, finite windup/recovery, nonblocking absorption (zero wait frames), Skip/rebuild, owner removal and no overhead text. |
| `Artifacts/Summons/JadeScreen-v2/Lookdev/Validation.json` | PASS: triangle count, four shared materials, one veil, shader compilation, numeric texture/mip/Trilinear import contract, submesh slot ordering, positive scales, opaque depth/shadow passes. |

## Current handoff

- Material proof assets, retuned settings and matched captures: generated and recorded above; final fidelity acceptance remains reviewable.
- Detailed source/export/import: verified at 314,350 triangles with the geometry/UV contract above.
- Neutral/battle-camera/two-screen evidence: generated; human fidelity approval is not claimed.
- Detailed catalog binding and post-bind placement/lifecycle/playback checks: complete and passing. Final captures and checks produced zero Unity errors; the original MainMenu scene was restored with only one scene loaded.
- Step 5 onward: pending, outside this slice.

The battle captures use native opening entity state and three capsule slot volumes in an unsaved clone of the battle environment. `battle-single` and `battle-baseline` compare one active veil and no active veil while retaining both opaque frames; they are transparency comparisons, not a no-entity performance baseline. Full roster animation, projectiles and target-device performance remain later integration gates. Import removes 14 unused dark material slots on carved gold meshes; the builder uses `used_material_slot_roles` so those surfaces are not redundantly rendered.
