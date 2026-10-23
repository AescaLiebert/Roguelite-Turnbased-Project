---
slug: jade-screen-v2-step12
status: draft
source: manual
gdd_tags: [mechanics, actor-camera, architecture]
owner: codex
human_checkpoint: required
next_agent: human
blocked_by: []
---

# Jade Screen v2 — Steps 1–2 implementation and review

Date: 2026-10-23. Scope approved in chat: reference blueprint, team-wide clay blockout and one replaceable `TeamFrontFixed` entity slot per team. This record accompanies the [task card](jade-screen-v2-task-card.md) and [production workflow](jade-screen-v2-art-workflow.md). It is a review handoff for this slice, not final art acceptance.

## Implemented slice

The source bundle at `ArtSource/Summons/JadeScreen/V2/` contains authored reference paths, normalized `reference_landmarks.json`, dimension/depth `shape_config.json`, `author_reference_trace.py`, `build_jade_screen.py`, the editable `jade_screen_v2_blockout.blend` and a measured `manifest.json`. There are 36 semantic trace groups and 63 source curves. The exported model is `Assets/Project/Art/Summons/JadeScreen/V2/Models/jade_screen_v2_blockout.fbx`.

The assembly preserves the suspended canopy, open scrollwork, paired crest, stepped corners, separate pendants, four veil fields and flowing emblem/cloud trace. It adds no full-height supporting posts, feet or solid lower rail. Hidden rear relief/depth and some graphic details remain interpretations of the supplied limited-resolution references.

| Measurement | Source manifest / import evidence |
| --- | --- |
| Outer width × depth × vertical size | 17.5749 × 0.5200 × 3.9915 m |
| Bottom / top of geometry above root | 0.2242 / 4.2157 m |
| Maximum usable veil width | 14.0000 m |
| Veil bottom / top | 0.3182 / 3.2148 m |
| Source-scale opening / added central span | 7.6453 / 6.3547 m |
| Evaluated source triangles | 32,428, including 1,800 zero-area tessellation triangles |
| Unity imported triangles | 30,636; Unity removes 896 zero-area triangles from each upper corner scroll, with no visible geometry loss |

The arena variant extends central rails and veil fields while translating the end ornaments outward. It does not stretch the entire finished model along X. The crest, endcaps, pendants and emblem keep their source proportions.

The rounded lower veil corners narrow the opening: 12.7535 m at 0.4 m height, 13.4299 m at 0.6 m, 13.7669 m at 0.8 m and 13.9378 m at 1 m; the opening reaches 14 m at 1.5–3 m. Thus the current 13.44 m formation envelope clears the measured torso/head band from 0.8 m upward, while ground-level feet and the lowest curved corners sit outside that coverage claim. These are visual span measurements; backend protection is governed by the effect rather than mesh collision.

## Team-front behavior

`BattleEntityPlacement.TeamFrontFixed` belongs to the authoritative entity definition. One slot is available per owning team across owners, definition IDs and both `Summon`/`GeoConstruct` categories. A successful new team-front effect removes its prior occupant and owner marker with `Replaced`, without a depletion reward, then starts fresh duration and capacity. The opposing team's slot and owner-bound Oz/Guoba are independent.

`BattleStagePresenter` captures each team's three-slot frame once at initialization. Optional `BattleTeamFrontAnchor` scene data can provide the exact front pose, slot anchors and envelope settings; the existing arena's named active-slot anchors are the default source. Owner offset, current target, camera, lunges, death and reserve changes cannot translate or rotate the cached front pose. Opposing teams use opposite facing with positive scale. Different arena widths require an authored span variant rather than stretching the model as actors change.

The separate Unity builder, `Assets/Project/Editor/BuildJadeScreenBlockout.cs`, creates a dedicated clay review prefab/profile and binds `Assets/Project/Art/Summons/JadeScreen/V2/JadeScreenBlockoutPresentation.asset` through the presentation catalog. The Blender generator itself does not alter the live profile. Current imported materials are diagnostic clay and transparent veil aids; they are not Ningguang's final gold/energy shader. This profile carries no new animation clips. The capacity UI remains fill-only, without overhead text.

## Review evidence

All paths below are relative to the repository root.

| Evidence | Purpose |
| --- | --- |
| `Artifacts/Summons/JadeScreen-v2/ReferenceAnalysis/` | Supplied picture copies, entry-frame contact sheet and decoded source timestamps |
| `Artifacts/Summons/JadeScreen-v2/Blueprint/reference-overlay.svg` | Source picture and authored contours; excludes HUD/watermark from asset artwork |
| `Artifacts/Summons/JadeScreen-v2/Blueprint/reference-trace.svg` | Reference-proportion silhouette and separate graphic trace |
| `Artifacts/Summons/JadeScreen-v2/Blueprint/team-wide-blueprint.svg` | Central-span adaptation to the 14 m opening |
| `Artifacts/Summons/JadeScreen-v2/Blueprint/clay-front.png`, `clay-three-quarter.png`, `clay-side.png`, `clay-rear.png` | Source clay silhouette, depth and suspended ornaments |
| `Artifacts/Summons/JadeScreen-v2/Blueprint/manifest.json` | Evaluated triangles, part counts, bounds and veil cross sections |
| `Artifacts/Summons/JadeScreen-v2/UnityBlockout/Import.json` | Imported mesh count, dimensions and bound clay profile |
| `Artifacts/Summons/JadeScreen-v2/UnityBlockout/player.png`, `opponent.png`, `front.png`, `side.png` | Unity blockout fixture from both sides and inspection views |
| `Artifacts/Summons/JadeScreen-v2/PlacementChecks.json` | Passing placement/lifecycle integration fixture using the deployed Core DLL |
| `Artifacts/Summons/JadeScreen-v2/SummonChecks.txt`, `StudioChecks.json` | 354 passing summon assertions and 14 passing Studio suites / 570 assertions; Studio parity matches baseline |
| `Assets/Project/Editor/TeamFrontEntityPlacementChecks.cs` | Reproducible placement fixture |
| `Tests/Summons/TeamFrontChecks.cs` | Reproducible core slot ownership/replacement coverage |

The Blender source manifest and Unity import report describe different stages; neither is a final target-device performance result. `Blueprint/source-triangle-audit.json` and `unity-mesh-counts.json` explain the import cleanup per mesh. The fixed-placement fixture checks 12 owner/arena combinations, both facing directions, missing slot inference, reserve exclusion and fixed poses after owner movement/death. Playback checks also pass interleaved completion clocks, Skip/rebuild, owner removal, nonblocking absorption (zero waited frames), capacity fill and absence of overhead text. The Unity prefab keeps the FBX axis conversion below an identity presentation root so runtime yaw cannot lay the screen flat.

## Pending visual stages

Step 3 is a representative gold/veil material proof under neutral and battle lighting. Detailed architectural geometry/sculpt, final relief, UV layout, normal/AO bakes, paintable textures, production shaders, reference-shaped entry/impact/break animation, animated bounds, LOD decisions and target-device performance acceptance remain pending. The present clay asset establishes proportions, span and placement only.
