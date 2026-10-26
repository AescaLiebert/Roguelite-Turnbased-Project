---
slug: jade-screen-v2
status: approved
source: manual
gdd_tags: [mechanics, actor-camera, architecture]
owner: codex
human_checkpoint: required
next_agent: human
blocked_by: []
---

# Jade Screen v2 — approved Steps 1–6

Date: 2026-10-23. Requested by Apricha in this chat. Workflow: `/implement-feature`. Steps 1–4 cover the reference blueprint, fixed team-wide blockout, gold/veil proof and detailed geometry/controlled sculpt, plus the single replaceable `TeamFrontFixed` slot per team. Step 5 implements UVs, bakes and painted textures with the requested smooth anime/Genshin-inspired presentation, almost no metallic response, pastel light and saturated shadows. The user's **“implement step6”** now authorizes entry/idle/absorption/break/despawn presentation and its required Unity integration. Authorization permits this implementation; it does not assert final reference fidelity, game feel or target-device performance approval.

## Requested result

Design a Blender-script production workflow for a substantially more accurate Ningguang Jade Screen, using the three supplied pictures and entry recording. The owner allows sculpting and a maximum of 1,500,000 triangles per entity. Jade Screen is first; Guoba and Oz redesigns are future tasks.

The later placement clarification is explicit: Jade Screen occupies a fixed position in front of the allied team, identical regardless of Ningguang's formation slot. Treat this as a reusable entity placement type. It faces the opposing team squarely, never turns, and spans all three active formation positions.

## Deliverables

- [Detailed workflow](jade-screen-v2-art-workflow.md), including reference analysis, scripted modeling/sculpting, UVs, textures, shaders, entry animation, budget, import, placement, and validation gates.
- Reference-only analysis under `Artifacts/Summons/JadeScreen-v2/ReferenceAnalysis/`: source picture copies, extracted recording frames, timestamp table, and contact sheet.
- Editable trace and deterministic Blender blockout source under `ArtSource/Summons/JadeScreen/V2/`, with overlay, blueprint, clay renders and measured source manifest under `Artifacts/Summons/JadeScreen-v2/Blueprint/`.
- Dedicated Unity clay review profile and blockout import; fixed team placement independent of owner position. Review evidence belongs in `Artifacts/Summons/JadeScreen-v2/UnityBlockout/` and `Artifacts/Summons/JadeScreen-v2/PlacementChecks.json`.
- Authoritative team-front replacement rule across owners, entity IDs and categories, with owner-marker cleanup and fresh lifetime/capacity.
- [Steps 1–2 implementation/review record](jade-screen-v2-step12-review.md).
- Step 3 gold/veil proof in Unity's current URP/Gamma setup, using a representative relief/bevel sample and the traced veil graphics; neutral, battle-camera and two-screen readability evidence.
- Step 4 detailed architectural geometry/controlled sculpt with editable source, neutral front/side/rear/grazing views and measured evaluated/imported triangle counts, retaining the approved span and fixed root.
- [Steps 3–4 implementation/review record](jade-screen-v2-step34-review.md), with confirmed source, proof assets, counts, captures and go/no-go checks. Final post-bind verification and human fidelity review remain distinct from generated evidence.
- Step 5 UV/bake/texture source and a near-nonmetal anime material pass, preserving detailed geometry, fixed placement, veil readability and existing fade controls.
- [Step 5 review](jade-screen-v2-step5-review.md), including reference/palette observations, actual maps and provenance, material controls, neutral/battle/both-team/transparency/fading gates and current evidence.
- Step 6 editable rigid-part animation source, exported clips, deterministic shader/VFX controls, fixed-root import and finite/nonblocking playback checks, recorded in the [Step 6 review](jade-screen-v2-step6-review.md).

## Constraints carried forward

- Backend damage, capacity, lifetime, owner linkage and overflow remain authoritative. Existing balance values remain unchanged; the approved replacement rule changes which team-front entity can coexist.
- Entity duration advances on the owner's `TargetTurnStart` clock. If a marker expires there, remove the entity during that same turn-start resolution so it cannot supply an aura or intercept damage afterward.
- Preserve the playback fixes: independent action clocks; finite entry/removal waits; nonblocking absorption; cancellation and Skip safety.
- No overhead entity text. A capacity-only filled image/bar is permitted for protective entities.
- Current Unity/URP/Gamma setup remains the integration target.
- Steps 1–5 are the retained implemented baseline. Current scope is Step 6 entry, idle, absorption, break and despawn animation/VFX plus the integration needed to play them. LOD sign-off, broader production integration and final target-device performance acceptance remain later work.
- Establish the gold/veil proof before spending the geometry detail budget. Use the lit reference for material hierarchy and the dark frontal reference for silhouette. Keep rear/detail uncertainty explicit.
- Proof tuning values are starting values with matched-view checks, not measured properties of the source game. Gold ridges, dark recesses, open scrollwork and transmitted actors must remain readable together.
- The Step 5 user direction supersedes the reflective gold/dark-recess look of the initial Step 3 proof. Target golden-ivory light, saturated amber/orange/brown shadows, soft restrained highlights and very low metallic response. Avoid black/olive shadow masses and chrome-like environment reflections.
- Preserve meaningful sculpted relief and clean graphics while using bakes/paint for internal detail. Do not increase geometry merely to create surface texture. Final texture/shader filenames, packing and completed checks must come from the executing builders.

## Team-front replacement acceptance

- Each owning team has one authoritative `TeamFrontFixed` slot, regardless of entity ID, owner or category (`Summon` or `GeoConstruct`). Placement is gameplay definition data rather than a visual-only profile choice.
- A successfully created replacement removes the previous occupant and its owner marker with removal cause `Replaced`, then occupies the same team slot with fresh duration and capacity. Replacement does not trigger depletion rewards.
- The other team's slot is independent. Owner-bound Guoba and Oz retain their existing coexistence and refresh behavior.
- A screen's fixed pose comes from its team's authored/inferred three-slot frame, captured at stage initialization. Moving the owner, dying, promoting a reserve, changing targets or moving the camera cannot move or turn that frame.

## Planning acceptance

- [x] Distinguish observed reference facts, artistic interpretation, and proposed starting values.
- [x] Specify the distinctive suspended silhouette rather than adding detail to the old rectangular scaffold.
- [x] Define a repeatable script pipeline with editable forms, checkpoints and limited rebuild scope.
- [x] Explain geometry/sculpt/texture roles and how the triangle ceiling is counted.
- [x] Plan actual URP materials and transparent-panel readability checks.
- [x] Inspect the supplied recording and identify visible entry phases with source timestamps.
- [x] Define reusable `TeamFrontFixed` placement independent of the summoner.
- [x] Define runtime review, import and performance evidence needed before completion.

## Current handoff

Steps 1–5 retain their source and review history, including the packed five-texture Blender source, Complete ray-baked maps and documented bounded UV exceptions with revised 8 px padding. Step 6 is implemented and the live catalog now binds `JadeScreenAnimatedPresentation.asset`. The separate animated Blender/FBX preserves all 111 architectural meshes/314,350 triangles, UVs and materials; owned VFX add 224 triangles and a third shared material. Five fixed-root clips import at 1.35/3.00/0.42/0.85/0.65 s with 91 safe curves each, zero skinning and zero shader errors. Current animation checks pass 320 assertions, including bounded three-slot hit ripples, zero-yield absorption, removal during partial entry, Skip/replacement/owner loss and scene cleanup. Retained playback and all 12 owner/arena placement checks pass with no text. Neutral 30 fps state frames, both-team key battle views and silent MP4/GIF previews are recorded under `Artifacts/Summons/JadeScreen-v2/Animation/`. The [Step 6 review](jade-screen-v2-step6-review.md) records exact output paths and measured limits. Human fidelity/audio/game-feel approval, broader production integration and target-device performance remain pending.
