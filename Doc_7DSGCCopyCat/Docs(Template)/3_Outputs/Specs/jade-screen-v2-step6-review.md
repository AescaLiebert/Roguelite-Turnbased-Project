---
slug: jade-screen-v2
status: needs-human
source: manual
gdd_tags: [mechanics, summon-entities, actor-camera, architecture]
owner: codex
human_checkpoint: required
next_agent: human
blocked_by: []
---

# Jade Screen v2 — Step 6 animation and VFX review

Date: 2026-10-23. The user's “implement step6” authorized this stage. Implementation, binding, import and automated playback validation are complete. The [task card](jade-screen-v2-task-card.md), [workflow](jade-screen-v2-art-workflow.md) and implemented [Step 5 baseline](jade-screen-v2-step5-review.md) remain the context. `needs-human` marks the delivered result for fidelity/game-feel review; it is not a claim of reference approval or a blocker on the authorized work already completed.

## Scope and authority

Implemented editable rigid-part Spawn, Idle, AbsorbHit, Break and Despawn presentation with a deterministic shader/VFX timeline integrated with the entity view. The 314,350-triangle/111-part textured architecture, 4K paint, warm anime shader, single veil, two shared surface materials and fixed team-front placement remain intact. One shared construction-effects material brings the animated prefab to three materials total. Owned VFX add 224 triangles: a 128-triangle ring and twelve eight-triangle shards, for 314,574 total mesh triangles. No second intact full-detail screen is added. The appearance order adapts the supplied recording without inferring camera-driven rotation or proprietary effect internals.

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

`JadeScreenAnimatedPresentation.asset` is bound in the live catalog. Its prefab is `Assets/Project/Art/Summons/JadeScreen/V2/Prefabs/JadeScreenAnimated.prefab`; the five native clips are `V2/Animation/JadeScreen_{Spawn,Idle,AbsorbHit,Break,Despawn}.anim`. `BuildJadeScreenAnimated.Build(bool bind)` imports the verified animated FBX, extracts only safe local transform curves, constructs owned effects and binds the profile when requested. `Validate()` checks clip bindings, finite lengths, no events/root/scale curves and shader compilation.

`JadeScreenVisualTimeline` implements the optional `BattleEntityVisualTimeline` contract and receives its clock from `BattleEntityPresenter`. There is no separate component animation timer. Visibility ramps from 0.27–0.52 s, veil reveal from 0.55–1.10 s, and the localized entry flash peaks around the 0.35 s authored burst; these are starting controls. Three veil-UV shader rings reuse fixed slots. The veil's breakup cell scale is 18, a visual tuning value rather than a gameplay subdivision.

Removal during partial entry freezes the current part-local pose on the first removal frame and fades the current opacity/reveal. It therefore avoids jumping to the assembled removal start. A settled screen uses the normal authored Break/Despawn clips. Removal clears hit ripples, remains terminal and cannot resurrect Idle.

Final runtime review also guards stale removal coroutines by current-view identity: Skip during Break or Despawn cannot let an old completion delete the rebuilt view. Action completion/cancellation checks the current action-token identity, so an old completion cannot clear a new gate when an action instance is reused after Skip. The expanded 320-assertion run covers both cases, including same-instance reuse. The final Editor is ready on MainMenu with no reported errors.

| Evidence | Current status |
| --- | --- |
| `ArtSource/Summons/JadeScreen/V2/animate_jade_screen.py`, `animation_config.json`, `jade_screen_animated.blend`, `animation.manifest.json` | Separate editable source with five Actions/NLA tracks and baked ordinary FBX transforms. All five Step 5 images remain packed. Exact geometry/topology/UV/material hashes are preserved before/after grouping. |
| `Animation/source-export.json`, `pipeline-proof.json`, `fbx-rest-audit.json` | Five named takes verified. Animated FBX SHA-256 `27bf6771aa1c7a2537372e11f4e5bae33ad4d2d9873330073463b65884521a85`. Independent rest audit: 111 meshes/314,350 triangles, ordered UV error 0, maximum ordered world-corner error about `6.86e-7`, positive scales and unkeyed root. Sampled pose matrix error stays below 0.000151; Spawn/Idle/AbsorbHit below 0.000001. |
| `Animation/UnityImport.json` | PASS and bound in live catalog. Five durations 1.35/3.00/0.42/0.85/0.65 s, Idle alone loops, 91 curves per clip across 13 local groups, zero skinned meshes, 224 owned FX triangles. Sampled animated architecture bounds are approximately 19.59 × 5.49 × 0.70, distinct from the usable protective opening. |
| `Animation/Validation.json` | PASS: five bound clips, no root or scale curves, no AnimationEvents/root motion, zero shader errors. |
| `Animation/Frames/` and `JadeScreen-{Spawn,Break,Despawn,AbsorbHit}.{mp4,gif}` | Neutral state sequences sampled at 30 fps plus both-team key battle views. `previews.json` records silent 1280 × 480 previews; their 0.6 s end holds are review padding, never resolver waits. `make_animation_previews.py` rebuilds these previews from Unity frame captures. |
| `Animation/CaptureReview.json` | PASS at inspected fixture views: fixed long silhouette, retained pastel palette, rising veil reveal, localized ripple and readable actors in both battle directions. Break and Despawn endpoints exactly match the empty neutral fixture: maximum pixel delta 0 and zero pixels changed by more than 3. This establishes no visible residue in that comparison, not every camera/occluder. |
| `Animation/PlaybackChecks.txt` | PASS: 320 animation assertions covering native catalog, fixed roots on both teams, stable reveal, three bounded rapid-hit ripples, immediate capacity fill, zero-yield absorption, break, owner loss, Skip, replacement, invalid deltas and scene cleanup. At the fixture's 60 Hz stepping Spawn releases in 82 frames and Despawn in 39. |
| Retained playback and placement checks in the same current-run report | PASS: windup 29 frames/recovery 19/absorption 0; interleaved clocks, Skip/rebuild, owner removal, no text. All 12 owner/arena combinations pass fixed span/owner independence/opposing teams and cross-owner/category replacement with canceled old waits. |
| Human fidelity/game feel and target-device frame/memory acceptance | Not claimed; remains separate |

Step 6 is implemented and bound for in-game review. Automated/import evidence establishes finite, cancelable and nonblocking presentation under the tested fixtures; the silent captures do not establish audible feedback, subjective feel or target-device performance. The starting choreography and timing remain available for human review against the recording. Step 7 broader production integration and Step 8 final performance acceptance remain later workflow stages.
