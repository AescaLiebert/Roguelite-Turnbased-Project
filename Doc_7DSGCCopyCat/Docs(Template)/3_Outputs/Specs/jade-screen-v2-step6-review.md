---
slug: jade-screen-v2
status: draft
source: manual
gdd_tags: [mechanics, summon-entities, actor-camera, architecture]
owner: codex
human_checkpoint: required
next_agent: implementation-agent
blocked_by: []
---

# Jade Screen v2 — Step 6 animation and VFX review

Date: 2026-10-23. The user's “implement step6” authorizes this stage. The [task card](jade-screen-v2-task-card.md), [workflow](jade-screen-v2-art-workflow.md) and implemented [Step 5 baseline](jade-screen-v2-step5-review.md) remain the context. This record distinguishes intended behavior from executing evidence; authorization is not a claim of reference fidelity or human game-feel approval.

## Scope and authority

Implement editable rigid-part Spawn, Idle, AbsorbHit, Break and Despawn presentation with a deterministic shader/VFX timeline and integrate it with the entity view. Retain the 314,350-triangle/111-part textured architecture, 4K paint, warm anime shader, single veil, two shared surface materials and fixed team-front placement. Use the source recording's appearance order without inferring camera-driven rotation or proprietary effect internals.

Relevant GDD contracts are `@tag:summon-entities`, `@tag:actor-camera` and `@tag:architecture`. The GDD states: “Animation events present recorded impact times and never call authoritative damage logic.” ADR-003 retains owner linkage, shared capacity, overflow and removal causes. New visual callbacks may complete presentation barriers; they cannot create damage, spend capacity, change recipients or re-run an entity passive.

Step 6 does not change balance, the one-slot-per-team replacement rule, camera state architecture or project renderer settings. Target-device performance and broader production integration remain later acceptance work. Authoring/export details and rebuild entry points belong in `ArtSource/Summons/JadeScreen/V2/README-Animation.md`.

## Experience and state contract

The player should see an ornate protective screen assemble across the whole team, recognize a local absorption response while combat continues, and distinguish a depleted break from quiet expiry/replacement. No overhead text is introduced; capacity remains a filled image/bar. Camera/root pose stays independent of entry, hits and removal.

| State | Entry | Exit and chained state | Interruptions | Presentation resource / cost |
| --- | --- | --- | --- | --- |
| Spawn | Recorded entity creation has a valid view | Stable assembly releases its finite completion once, then Idle | Removal, Skip, rebuild and scene exit cancel it; missing clips use bounded fallback | Entity-owned timeline and existing part transforms; no gameplay cost |
| Idle | Spawn completes or a rebuilt current entity starts settled | Remains until removal; AbsorbHit overlays it | Removal is terminal; no stale completion can restart Idle | Loop/material controls only, never a resolver barrier |
| AbsorbHit | Recorded positive absorption against this live entity | Ripple envelope expires, leaving the underlying state unchanged | Removal/Skip clears all pulses; rapid hits reuse a bounded set | At most three independent visual ripple slots; zero blocking wait |
| Break | Authoritative capacity depletion removes the entity | Finite cleanup releases/disposes the old view | Skip/rebuild/scene exit finishes cleanup immediately | Existing rigid pieces/owned bounded VFX; no second full-detail breakup copy |
| Despawn | Authoritative expiry, replacement, owner loss or battle cleanup | Finite quiet release/disposal | Skip/rebuild/scene exit finishes cleanup immediately | Old view cannot intercept damage or grant a depletion reward |

The `TeamFrontFixed` placement root has no animated transform curves and never turns. The same root is used for all three owner slots and each team's own orientation. Part-local assembly/break motion is permitted within measured animated bounds. Idle must return to its identical start pose. Zero visibility must remove opaque color, shadows/depth residue and veil graphics together.

## Starting timings and micro-tests

These are **starting values**, not exact source-game lengths. Source timestamps establish construction order; the adapted trajectories, reveal direction and fixed-root settlement are authored choices.

| State / budget | Starting value | Pass criterion | Adjustment if it fails |
| --- | --- | --- | --- |
| Spawn | 1.35 s | Stable pose is visible before completion; opening advances once; particle tail cannot extend the wait | Move completion to actual assembly if premature; shorten nonessential tail if it drags |
| Idle | 3.00 s loop | Start/end match, fixed root, no distracting architectural drift | Match endpoint keys and reduce local/material amplitude |
| AbsorbHit | 0.42 s | Capacity updates at the event; repeated absorption adds zero blocking time | Correct state/wait ownership before tuning pulse length; then shorten pulses if the view is busy |
| Ripple slots | Maximum 3 | Ten rapid hits keep the slot count bounded and later damage playback progresses | Replace/reuse the oldest slot; never queue another blocking pose |
| Break | 0.85 s | Depletion during Spawn and Idle cleans up once; no resurrected Idle or full-screen rotation | Correct cancellation first; shorten residual fragment tail if necessary |
| Despawn | 0.65 s | Expiry/replacement/owner loss finish once and do not make two barriers appear authoritative | Correct terminal ownership; reduce quiet tail if old/new overlap confuses protection |

## Five-component review

| Component | Required behavior / evidence |
| --- | --- |
| Clarity | Whole-team fixed coverage, crest/veil reveal and capacity fill make protection readable; localized hit response does not resemble a new attack. Break and quiet release differ. |
| Motivation | Existing shared protection remains the reason to use Ningguang; animation adds no reward, damage or duration. |
| Response | Absorption never blocks. Skip, owner loss, replacement and scene exit cancel stale entry/removal waits. No added camera lock. |
| Satisfaction | Assembly/reveal and localized ripple provide visual confirmation, with existing battle audio retained where available. No new source-game audio asset is implied; visual-only fixture captures cannot establish audio or subjective feel approval. |
| Fit | Suspended ornate gold architecture, clear flowing veil artwork, pastel highlights and saturated warm shadows retain Step 5 identity. |

Tuning priority is Response, then Clarity, then polish. A frozen resolver is an ownership/cancellation defect, not a reason to shorten combat timing or alter damage values.

## Playtest and regression script

| Scenario | Procedure | Go / no-go |
| --- | --- | --- |
| New player / readability | Show opening, ordinary absorption, depletion and expiry from the battle camera without explaining them | Observer identifies protected span and distinguishes hit/break/quiet release; actors remain visible through the veil |
| Stress | Ten rapid hits, simultaneous allied/opponent screens, depletion during assembly | At most three ripple slots per view, no queued blocking absorption, no unbounded VFX/material growth, no frozen damage resolver |
| Skilled observer | Step through entry and compare source reference timestamps and neutral/battle samples | Appearance order remains legible; root is fixed; stable pose meets completion; full art remains readable under effects |
| Abuse / cancellation | Skip repeatedly, replace a screen from a different owner/category, remove owner, rebuild/exit during every state | Old waits release once, no duplicated gameplay outcome, no old Idle resurrection, no orphan objects or residual materials |
| Missing asset | Remove/omit a phase clip in an isolated fixture | Bounded fallback completes; no gameplay decision depends on an animation callback |
| Placement regression | Use all three owner slots on both teams and retained arenas; move/kill owner after creation | Cached team-frame root/span remains unchanged; enemy team independent; no negative-scale mirroring |
| Fade / pass regression | Sample entry/removal at partial and zero visibility from front, rear and grazing views | Frame, veil, shadow and depth passes disappear coherently; no opaque or black remnant at zero |

## Evidence and current status

Implementation is in progress. Do not substitute the static Step 5 captures or older playback timings for the following animation-specific evidence.

| Evidence | Current status |
| --- | --- |
| Editable animation source/config, separate animated Blender and FBX, clip metadata and source audit | Pending executing artifacts |
| Export/import count, exact texture/UV/topology preservation, positive scales, root-lock and sampled animated bounds | Pending current-run validation |
| Unity clip names/durations/loop settings, shader/VFX contract and live catalog binding | Pending current-run validation |
| Entry/idle/hit/break/despawn frame samples in neutral and battle lighting | Pending captures and inspection |
| Repeated hit/ripple bound, nonblocking waits, Skip/removal/replacement/missing clips and scene cleanup | Pending regression fixtures |
| Fixed placement/no text, shader compile, final zero-residue check | Pending current-run regression |
| Human fidelity/game feel and target-device frame/memory acceptance | Not claimed; remains separate |

Complete this record with exact output paths, measured counts/timings, test results and limitations after the executing builders and fixtures finish. Until then Step 6 is authorized, not delivered.
