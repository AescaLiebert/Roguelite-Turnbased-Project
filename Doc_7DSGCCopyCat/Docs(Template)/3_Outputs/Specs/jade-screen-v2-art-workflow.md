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

# Jade Screen v2 — reference-led Blender production workflow

Date: 2026-10-23. Steps 1–4 have reference, blockout, material proof and detailed geometry evidence in the [Step 1–2 record](jade-screen-v2-step12-review.md) and [Step 3–4 record](jade-screen-v2-step34-review.md), including the approved single replaceable `TeamFrontFixed` slot per team. The [Step 5 review](jade-screen-v2-step5-review.md) records the implemented UV/bake/paint source, packed editable Blender preview, matched captures and passing Unity import/placement/playback checks under the user's pastel, saturated-shadow, almost-nonmetal anime direction. The user's **“implement step6”** authorized fixed-root animation/VFX and the integration needed to play it. Step 6 is now implemented and bound, with current-run source/import/capture/playback evidence in the [Step 6 review](jade-screen-v2-step6-review.md). These checks do not establish human fidelity/game-feel or target-device performance approval. Related intake: [task card](jade-screen-v2-task-card.md).

Production step numbers are separate from this document's section headings:

| Production step | Scope / status |
| --- | --- |
| 1 | Reference trace and blueprint — retained baseline |
| 2 | Fixed team-wide clay blockout and placement — retained baseline |
| 3 | Gold/veil material proof — implemented with neutral/battle/two-screen captures |
| 4 | Detailed architectural geometry and controlled sculpt — source/export/import verified; post-bind checks pass |
| 5 | UV layout, bakes, painted textures and near-nonmetal anime material response — implemented and bound; import, inspected captures, placement and playback checks pass |
| 6 | Fixed-root entry/idle/absorption/break/despawn animation and VFX — implemented and bound; source/import/playback checks and visual fixtures recorded |
| 7 | Full production Unity integration — pending |
| 8 | Final gameplay/asset/target-device performance acceptance — pending |

## 1. Visual target and reference evidence

Build a long, suspended architectural construct: warm gold raised edges, dark brown recessed faces, stepped meander brackets, open scrollwork, a paired sweeping center crest, hanging faceted ornaments, and a faint transparent veil with a flowing circular emblem and a curved lower cloud border. The veil has three interior dark divisions forming four fields. It is not a standing gate with opaque full-height posts, a solid bottom beam, and conventional supporting feet.

**Current Step 5 art direction:** retain that shape/graphic identity while making the surface smooth and anime-styled. Light is golden ivory/pastel; shadows remain saturated amber, orange and warm brown. The almost-nonmetal response and softened palette are explicit user direction, superseding the more reflective Step 3 proof. The lit reference guides warm hue relationships; its scene lighting and the dark frontal image are not albedo targets. Avoid black/olive masses, mirror-like cubemap streaks and white specular patches that erase carved forms.

Reference roles:

| Input | Use | Limits |
| --- | --- | --- |
| Supplied lit wide picture | Overall assembly, suspended placement, gold/recess contrast, veil transparency relative to the environment | Perspective and foreground character obscure some detail |
| Supplied dark frontal picture | Symmetry, long silhouette, crest, brackets, pendants, veil contour and panel divisions | Its dark presentation is not a reliable base-color palette |
| Supplied close picture | Gold trim depth, relief, circular flowing emblem, cloud border and transmitted scene readability | Cropped top/side details and watermark cannot become textures |
| `E:/Drive_E_Download/ScreenRecording_10-23-2569 02-07-28_1.mov` | Entry order, brightness changes, construction reveal, particles and settling | Low-resolution, moving-camera recording; not an orthographic geometry source |

Picture copies, extracted frames and decoded timestamps are stored in `Artifacts/Summons/JadeScreen-v2/ReferenceAnalysis/`. The recording decodes to 161 frames at 692 × 480, with an average frame rate around 59.01 and duration around 2.73 seconds. Use the decoded timestamp table, not a hard-coded assumption of exactly 60 fps.

The supplied frontal silhouettes suggest an outer width:height ratio around **2.9:1**, an approximate tracing observation rather than an approved dimension. Trace the outer gold envelope and the usable veil envelope separately. UI, backgrounds, character overlap and watermarks must be excluded. Rear relief and hidden depth remain marked artistic interpretations until supported by another view.

Accuracy priorities, in order: silhouette and negative spaces; recognizable crest/brackets/pendants; correct emblem and cloud lines; gold response and transparent veil; entry presentation; close-up microdetail. Subdivision cannot correct a wrong silhouette or emblem.

## 2. Project constraints to respect

Current inspected setup: Unity 6000.3.4f1, URP 17.3.0, Gamma color space. The active pipeline enables depth texture, disables opaque texture, and enables HDR. Do not migrate the renderer or color space for this asset.

The prototype screen currently has a 1K atlas and 2,684 source triangles. Its imported presentation width is roughly **5.71 world units**, versus **10.84 units between the outer formation slot centers** in `BattleTeyvat.unity`. That slot-center span is only a lower bound: full coverage also includes the characters' lateral extents and a margin. These are inspected current values, not proposed final dimensions.

Prototype findings and their disposition:

- The old `BattleStagePresenter.Entities.cs` path derived facing from the owner and then substituted a team-average position. Steps 1–2 replace that path with a cached three-slot team frame for `TeamFrontFixed`; reserves and later owner movement cannot change the result.
- `BuildBattleEntityArt.cs` caps textures at 1024 and reapplies prototype import/material/profile settings. A v2 rebuild must not silently downsize new textures or overwrite tuned settings.
- `SummonPaint.shader` has no normal-map, metallic/smoothness, reflection or shadow implementation. Its documented opacity mask channel is not actually sampled. More detailed textures alone will not produce the requested surface response.
- Prototype impact/break clips rotate the root. Every v2 clip must keep the root's position, rotation and scale invariant.

## 3. Placement contract: `TeamFrontFixed`

`TeamFrontFixed` is a reusable placement policy stored in the authoritative entity definition. The presentation profile retains compatibility fields and the authored usable model width, but the gameplay definition governs placement and slot ownership. Owner-relative fixed placement and owner-formation following remain separate policies. The resolver returns the cached team position, rotation and required usable span; placement does not change targeting, damage or absorption calculations.

Each owning team has **one `TeamFrontFixed` slot across entity IDs, owners and categories**. A successful new effect removes the old occupant and its owner marker with `Replaced`, then receives fresh duration and capacity. It does not receive depletion rewards from that removal. The opposing team has its own independent slot. Owner-bound Guoba and Oz are unaffected by this team-front occupancy rule.

For Jade Screen:

1. Read the team's three authored active-slot anchors and its team-front anchor/offset, plus the opposing formation anchor. Do not read Ningguang's current transform, attack target, camera direction or the current list of living fighters.
2. Derive horizontal team-forward from the team formation toward the opposing formation; derive team-right perpendicular to it. Use an explicitly authored team axis as fallback if centers coincide. A dedicated authored front anchor is authoritative when provided.
3. Measure the full three-slot lateral envelope in that basis: `usableWidth = max(slotRightExtent) − min(slotLeftExtent) + leftMargin + rightMargin`. Include empty/dead active slots, exclude reserve positions, and use authored maximum presentation extents so different roster choices do not shift the anchor.
4. The center of that envelope defines the lateral center; place the screen ahead of the row on the fixed team-forward axis. The plane spans team-right and world-up; its normal points at the opposing team. All Ningguang slots resolve to this same team placement.
5. Cache the team frame at stage initialization and reuse it for creation/replacement. Camera changes, actor lunges, target changes, deaths, reserve promotions, absorption and break presentation cannot translate or rotate the placement root. A new encounter/arena may have a different authored team placement.
6. On the other team, use the opposite orientation with positive scale. Do not mirror the mesh with negative scale or reverse the texture to change team allegiance.

**Coverage means the translucent protective opening covers all three slot volumes**, not merely that the extreme ornament tips reach the outer slots. Validate the narrower curved lower corners at relevant character heights as well.

Author ornament proportions and height from the references. If the wide game formation needs more horizontal span at that height, extend the central rail sections and the four veil fields parametrically; keep crest, endcaps, pendants and circular emblem proportions intact. Do not stretch the entire finished model along X. Validate the resulting long composition in the actual battle camera before sculpting. No runtime resizing as fighters move or die.

No overhead entity text. Preserve the existing capacity-only `Image.fillAmount` bar. That UI may face the camera independently; the screen never does.

## 4. Script and source structure

Use staged, data-driven generation with stable part names. The source bundle under `ArtSource/Summons/JadeScreen/V2/` now includes Steps 1–4; the table distinguishes created artifacts from future responsibilities:

| Artifact / stage | Responsibility |
| --- | --- |
| `reference_landmarks.json` | Normalized traced silhouette, crest outlines, negative spaces, veil boundary and ornament anchors; provenance for each trace |
| `author_reference_trace.py` — created in Steps 1–2 | Authored path control points and reference overlay/blueprint generation |
| `shape_config.json` | Dimensions, team-span variant, bevel profiles, depth tiers, relief amplitudes, tessellation tolerance and material slots |
| `build_jade_screen.py` | Orchestrates explicit stages and entity-owned output paths; deterministic seed only where needed |
| `geometry.py` / `relief.py` — created in Step 4 | Closed profile solids, layered rims, domain-clipped tessellation and controlled relief |
| `build_detailed_jade_screen.py` / `detailed_shape_config.json` — created in Step 4 | Separate detailed collection/export and configurable sculpt/bevel/depth settings |
| `textures.py` / `veil-proof.md` — created in Step 3 | Retained-curve numeric veil mask and documented shader/UV/import contract; no final painted maps |
| `uv_bake.py` — created in Step 5 | Audited unique UV atlas, genuine same-geometry Cycles AO/normal maps and geometric curvature/height/position/role maps; no high/low cage pair |
| `paint_jade_screen.py` / `paint_config.json` — created in Step 5 | Rebuildable light/shadow palettes, packed surface/normal/veil maps, artist correction layers and exact paint provenance |
| `apply_anime_paint.py` / `jade_screen_textured.blend` — created in Step 5 | Final images packed into editable Eevee preview graphs; geometry/UV/transforms and exported FBX preserved |
| `animate_jade_screen.py` / `animation_config.json` / `audit_animated_export.py` — created in Step 6 | Editable rigid-part Actions/NLA, baked ordinary transform clips, marker metadata, root-lock and independent rest UV/geometry audit |
| `jade_screen_animated.blend` / `animation.manifest.json` / `README-Animation.md` — created in Step 6 | Separate packed animated source, exact provenance and rebuild/playback contracts |
| `make_animation_previews.py` — created in Step 6 | Silent MP4/GIF review previews rebuilt from deterministic Unity frame captures |
| `jade_screen_v2_blockout.blend` — created in Steps 1–2 | Editable source curves, clay geometry, export collection and reference cameras; no final sculpt |
| `jade_screen_master.blend` — created in Step 4 | Detailed collection, retained blockout/curves, controlled relief and matched neutral cameras; later final texture/animation work remains |
| `Textures/`, `Exports/`, `manifest.json`, `README.md` | Paintable maps, explicit FBX, dependency hashes, settings, counts and reproduction instructions |

The baseline `manifest.json`, `README.md`, trace/config/build scripts and blockout `.blend` document Steps 1–2. Step 4's separate master/export, `detailed.manifest.json` and `README-Detailed.md` preserve that baseline for comparison. UV/bake/paint work is now authorized in Step 5; record its actual sources, maps and packing after generation. Animation modules remain future responsibilities. Keep source `.blend` files outside Unity `Assets`. Store manual artistic corrections in durable curves/control points, masks or sculpt delta layers; regeneration must not erase them. Rebuilding one stage must not reconstruct unrelated entities or delete their materials.

## 5. Geometry and controlled sculpting

### Stage A — trace and proportion proof

Trace the frontal image into editable curves: outer canopy, inner openings, endcap steps, paired crest, large scrolls, hanging ornaments and rounded veil boundary. Keep the flowing central emblem as its own traced graphic. Use symmetry as a construction aid, then verify observed asymmetry. Avoid generic spiral/noise substitutions for distinctive motifs.

Create a simple untextured assembly at the intended team-wide span. Review front orthographic overlays, side thickness, rear and the real planning/opponent cameras. Establish the correct silhouette before spending the detail budget.

Steps 1–2 result: 36 normalized trace groups and 63 editable source curves; 17.575 m outer width and 14 m maximum veil opening. The source-scale opening was 7.645 m; the central spans extend by 6.355 m while the crest/endcaps/pendants/emblem retain their proportions. The source manifest records 32,428 evaluated triangles; Unity's current import report separately records 30,636 imported triangles. This is a clay proportion proof, far below the eventual 1.5 million ceiling. See the review record for lower-corner coverage limits and exact artifact paths.

### Stage B — architectural solids

Generate extruded stepped profiles with intentional depth tiers: dark backing, main gold structure, raised trim and relief. Use true openings where they define negative space. Model the large corner brackets, projecting eaves, hanging upper pendants and separate pointed lower ornaments as recognizable three-dimensional forms. Preserve their suspended gaps. Do not add an invented continuous bottom rail or full-height posts.

Use rounded bevels only where they support the reference highlights. Resolve booleans and self-intersections before final shading. Keep enough supporting topology to retain sharp architectural steps and graceful curved crests.

Step 4 fidelity priorities from the supplied images and clay review:

1. Give paired crest and rail scrolls tapered, rounded relief while preserving their distinctive tips and open negative spaces. The clay's broad flat plates are a baseline, not the finished carving.
2. Layer the stepped endcap/meander brackets with broad dark inset faces and thin raised gold rims. Avoid reducing the entire corner motif to thin outlined curves.
3. Refine the lower pointed ornaments with stepped double-tier caps, inset V shapes and faceted points. Preserve their suspension gaps; do not introduce supporting posts or a bottom beam.

Detail is retained when it changes silhouette, relief parallax or legible highlights in matched views. Uniform subdivision of broad flat rail faces is not a fidelity objective. Rear carving is uncertain and must remain a restrained interpretation rather than introducing a new motif.

Step 4 output now has 314,350 evaluated, FBX round-trip and Unity-imported triangles across 111 meshes, with zero degenerate triangles. All solids are manifold; the single veil intentionally retains 112 boundary edges. The FBX round-trip verifies maximum veil UV0 error of about `3.39e-8`, positive scales and no animation/camera/light payload. Neutral clay comparisons and detailed reports are in `Artifacts/Summons/JadeScreen-v2/DetailedGeometry/`. These measurements establish geometry/import consistency, not human fidelity approval or target-device performance.

### Stage C — sculpt selected forms

Use controlled high-resolution sculpting or displacement on the paired crest, curling relief, carved transitions and selected edge wear. Curves and clean solids remain the dimensional source. Do not voxel-remesh the whole asset into a smoothed shape that erases the bracket steps or holes. Fine engraving can be sculpted in the source and baked, while silhouette-changing relief remains geometry in the highest-detail export.

### Stage D — export topology and budget

The owner's **1,500,000-triangle ceiling applies to the complete delivered highest-detail entity**, counted after evaluated modifiers and triangulation, including mirrored copies, submeshes and any simultaneously visible break/debris geometry. Report evaluated master and imported mesh counts separately. Count the worst simultaneous representation during transitions rather than assuming only one LOD or intact/break representation is visible.

Proposed allocation envelopes below are **starting values**, not a requirement to fill the budget:

| Assembly, including both sides where paired | Triangle envelope |
| --- | ---: |
| Long rails, backing and raised trim | 280,000 |
| Endcaps, layered brackets and scroll relief | 480,000 |
| Paired center crest | 360,000 |
| Hanging and lower ornaments | 160,000 |
| Veil and its curved boundary | 4,000 |
| Unallocated reserve, including any simultaneous shards | 216,000 |
| Maximum total | **1,500,000** |

Micro-test: render front/grazing closeups and gameplay shots before/after adding a detail band. Retain geometry when it improves silhouette, relief parallax or highlights at the relevant view; otherwise bake it. If the allocation is exceeded, reduce hidden surfaces and invisible subdivision first. The veil should remain geometrically simple; its detail comes from artwork and shading.

Retain the permitted high-detail master and derive optional gameplay LODs. Candidate reduced budgets of roughly 400K and 100K are **starting values**: compare matched screenshots and silhouette/crest readability at actual distances, revise upward where visible forms fail and downward where the added triangles have no visible benefit. Measure one screen on each team plus entry/absorption VFX against the same encounter without screens. Target-device frame/memory acceptance must be recorded before a performance sign-off; the triangle allowance alone does not establish it.

Use non-overlapping LOD changes unless both simultaneously rendered LODs fit inside the same ceiling. Likewise, retire intact pieces as their replacement fragments appear; do not duplicate an entire intact screen and a second full-detail breakup copy.

## 6. UV, texture and bake workflow

The [Step 5 review](jade-screen-v2-step5-review.md) gives the reference-informed golden-ivory/amber palette, actual controls and go/no-go tests. It distinguishes sampled scene-lit colors from the new painted targets. The actual bake/paint/import run confirms the final work maps, five generated textures and passing Unity import validation. Separate current-run visual/fade inspection and placement/playback checks also pass within the recorded limits.

Delivered outputs include the compiled `JadeScreenAnime` shader, paint source/config/manifest, Complete ray-baked work maps, textured FBX, packed editable Blender preview and texturing builder. The unique UV atlas uses revised 8 px padding, a measured 17.729 px minimum island gap, six bounded subpixel overlaps (about 0.0832 px² total, 0.032 px² maximum) and tiny UV slivers covering about 0.00135% of opaque physical area. Do not describe it as zero-overlap/zero-sliver. Final work-map and textured FBX provenance matches; map-driven Unity validation passes with 314,350 triangles, 111 meshes, two materials, four opaque shader passes and zero shader errors. Matched 1920-pixel neutral/battle views show no obvious UV seams or color bleed at inspected distances; five static fade samples leave no residue at zero. This does not certify arbitrary zoom, every mip level or target-device performance.

- Separate the opaque architectural surfaces from the veil artwork. Use trim-compatible UV strips on long rails, unique UV space for the crest/endcaps, and a dedicated full-veil UV layout. Keep emblem proportions independent of any arena-width adjustment.
- The delivered sculpt remains actual geometry. Bake genuine Cycles AO and a same-geometry tangent normal using one temporary joined receiver; derive curvature/height from geometry. No high/low cage pair is claimed for this run. If a future LOD bakes down sculpt relief, author an explicit matched cage for that transfer. Triangulate consistently and verify the normal convention in Unity with a raking-light sample; maps cannot correct missing silhouette geometry.
- Paint broad golden-ivory values, pale warm edge highlights and saturated amber/orange/brown recesses. Keep gradients and internal accents smooth. Derive hue relationships from the lit references, then apply the user's lighter anime direction; do not bake scene lighting, HUD, background, watermark, harsh black AO or environment reflections into the texture.
- Rasterize the traced circular flowing emblem, cloud scrolls, rounded border and dividers into their own clean graphic masks. They are not generic Geo diamonds and must not be replaced with the prototype symbol. Preserve line weight at battle distance and under mipmapping.
- Proposed **starting texture sizes**: 4K opaque base/normal/packed surface set, plus a dedicated 4K veil graphic/mask set. Micro-test at gameplay and inspection distance; reduce resolution if detail remains unchanged, increase only the affected region if fine ornament loses readability. A lower-resolution platform variant can share the same UVs.
- Base color imports as color; normal and numeric masks use their appropriate normal/data import settings. Document actual opaque packing against the new anime shader; the almost-nonmetal direction does not require reserving a channel for a mostly constant metallic value. Preserve the established veil mask contract: R emblem/cloud artwork, G curved border, B three dividers, A inside coverage. Keep unrelated masks and color in separate documented maps when necessary.
- Add padded UV islands and test mip seams at long-rail joins. Do not reuse the prototype's small shared tile for the entire screen.

## 7. Materials and shader proof

Use separate opaque and translucent rendering paths with a small shared-material set. Blender preview materials are look-development references; the final surface must be authored and verified in Unity URP. An FBX export does not transfer an arbitrary Blender node graph into a matching game shader.

**Gold / dark architectural material:** opaque depth-writing material with painted base color, normal-map relief, controlled metallic/smoothness, occlusion and restrained reflection/specular response. Keep the dark recessed fields readable under the warm gold ridges. Evaluate a URP Lit proof first; add a dedicated stylized URP shader only where its highlight/light response needs control. Include appropriate depth/shadow support rather than treating gold as an unlit orange surface. [Unity's Lit material reference](https://docs.unity3d.com/6000.0/Documentation/Manual/urp/lit-shader.html) documents these surface inputs.

That paragraph records the initial Step 3 proof approach. **Step 5 now uses the user's smooth anime direction:** zero metallic texture values, saturated warm shadow tones, broad restrained highlight and pale golden-ivory light. The delivered `JadeScreenAnime` material/shader preserves normal-map relief, opaque depth/shadow behavior and the presenter's visibility/fading contract. It has no environment-metal reflection path. AO remains a soft local separator rather than turning inset faces black; both teams are checked under the existing battle environment.

**Energy veil:** a single two-sided sheet following the curved lower boundary, with deliberately controlled alpha/transmission, separate graphic opacity, restrained emissive lines, border glow, reveal and localized hit ripple. Begin with ordinary alpha blending, depth test enabled and transparent depth writes disabled; verify against actual allies and effects from both cameras. Do not place two nearly coincident transparent shells on top of each other. If separate graphic rendering is needed for readability, add it deliberately and measure the extra transparent work.

Use the existing depth texture for soft intersections only if it improves the reference match. Avoid making screen-color refraction a baseline dependency: the current opaque texture is disabled. [Unity's URP asset reference](https://docs.unity3d.com/6000.0/Documentation/Manual/urp/universalrp-asset.html) describes the scene copy required for those effects. Any future renderer-feature change should have a separate measured justification.

**Entry / impact VFX:** reusable gold sparkle, low-opacity construction wave, brief ground burst and floating fragments. Keep bright exposure localized so the pattern remains readable; validate HDR/bloom in the current Gamma project. The recording's strong entry flash is a timed effect, not the idle veil's permanent brightness.

Material parameters should include reveal, visibility, hit position/strength and breakup progress. Share materials across instances, cache renderer references, and avoid per-frame material cloning or text formatting. Verify the chosen property mechanism against the project's batching behavior rather than claiming it is free.

### Step 3 proof priorities and acceptance

Use `reference-lit.png` for warm raised gold, thin bright edges and deep brown recesses; use the dark frontal picture for silhouette, not its darkness as the material palette. The idle veil is mostly clear, with faint body tint, separately controlled pale emblem/cloud artwork and darker dividers. Preserve the authored flowing circular motif. Neither generic Geo diamonds nor permanently bright entry-flash emission are acceptable substitutions.

The [Step 3–4 record](jade-screen-v2-step34-review.md) records the actual retuned proof settings as starting values with micro-tests; final material acceptance remains later work. `FightingAllstar/JadeScreenVeil` and a 4096 × 1024 numeric RGBA mask supply the traced veil proof. `BuildJadeScreenLookdev` creates the separate material/detailed profiles and captures under `Artifacts/Summons/JadeScreen-v2/Lookdev/`. Match neutral front/grazing, battle-camera and two-screen views: gold ridges and dark recesses stay separate, all three actors and target/impact silhouettes remain readable through the veil, and overlapping emblems do not become the dominant white shape. Check front and rear independently. Fix material/transparency response without rotating the root, stretching the model or adding overhead text.

## 8. Entry animation from the supplied recording

The following are **observations at decoded source timestamps**, relative to the beginning of the supplied clip; they are not final clip settings:

| Frame / source time | Visible evidence |
| --- | --- |
| 0 / 0.000 s | Ningguang ready; no screen visible |
| 8–16 / 0.135–0.272 s | Casting preparation/gesture |
| 24 / 0.407 s | Strong gold vertical burst, circular energy and flying fragments |
| 32–40 / 0.542–0.678 s | Suspended architectural pieces become legible amid gold construction effects; screen is seen at a narrow angle |
| 48 / 0.813 s | Bright flare around the forming veil |
| 64 / 1.085 s | Broad veil, flowing emblem and lower border are visible |
| 80 / 1.357 s | Wide screen is clearly assembled; residual particles continue |
| 104–160 / 1.763–2.712 s | Stable screen, diminishing entry effects and settling view |

The view changes during entry. Do not infer a required screen-root spin from its initially narrow apparent width. The user's no-turning requirement governs the game adaptation.

**Proposed fixed-root choreography, not a measured trajectory from the footage:** timed gold burst, local movement of discrete architectural parts into their final positions, a traveling veil reveal and graphic illumination, then a settling effect tail. The recording supports the appearance order and assembly timing; the precise part paths and reveal direction are design choices to review against it. Use reveal masks and local part transforms rather than scaling the entire ornamented screen from zero into a stretched object. Do not rotate the whole construct toward the camera or target.

Proposed hierarchy:

```text
EntityRoot                     frozen TeamFrontFixed placement; no animated curves
  OrientationCorrection        fixed import correction
    Assembly                   rigid architectural parts / minimal Generic hierarchy
      Canopy / Crest / Endcaps / Pendants
    Veil                       simple mesh + shader parameters
  VFX                          pooled/owned entry, ripple and breakup effects
  CapacityUI                   fill only; no text
```

Required clips/states:

| State | Entry and completion | Interruption / rules |
| --- | --- | --- |
| Spawn | Recorded creation begins assembly; exits when the stable screen is assembled | Skip/owner removal cancels its wait; partial assembly cannot leave orphan views |
| Idle | Settled assembly; loop only subtle veil/material motion | Never blocks the resolver; root and team span stay invariant |
| AbsorbHit | Recorded absorption updates the capacity fill immediately and starts a localized ripple | Nonblocking overlay; rapid hits update a bounded ripple set rather than pushing blocking pose layers |
| Break | Capacity-depleted removal triggers localized fragments/crack/dissolve | Pending waits cancel; finite completion releases the view; no whole-screen yaw/roll |
| Despawn | Expiry, replacement or owner loss uses a quieter release | Finite cleanup; no break reward generated by animation |

The following **starting values** adapt the entry observation and provide a bounded first implementation. They are authored timing choices, not measured source-game clip lengths. `AbsorbHit` is an independent overlay, so its duration cannot become a damage-resolver wait.

| State | Starting duration | Micro-test and adjustment direction |
| --- | --- | --- |
| Spawn | 1.35 s | Step the entry and repeat opening/Skip. Stable geometry and veil must be present by completion, and the gate must release exactly once. Move the completion marker to the true stable pose if premature; trim nonessential tail if too slow. |
| Idle | 3.00 s loop | Compare loop start/end and both teams. No architecture/root drift or distracting breath. Match end keys and reduce material motion if it appears to swim. |
| AbsorbHit | 0.42 s overlay | Rapidly apply at least ten recorded impacts while following resolver progress. Capacity changes immediately, the action keeps progressing, and no more than three ripple slots are alive. Shorten/fade weaker pulses if repeated hits obscure actors; preserve zero blocking wait. |
| Break | 0.85 s | Deplete during entry and idle. Cleanup must complete once, without a second intact full-detail screen or changed gameplay outcome. Shorten residual fragments if they outlive the readable break. |
| Despawn | 0.65 s | Trigger expiry, owner loss and cross-owner replacement. Old waits cancel and only the new authoritative screen remains active; reduce quiet-tail duration if replacement reads as two active barriers. |

Removal is terminal for the old view. Skip/rebuild/scene exit cancel its timelines and release any wait; a later callback cannot restore it. Idle cannot restart after Break or Despawn. Impact positions are projected to the existing veil's local coordinates; no target-following or screen-root turning is introduced. The bounded ripple set is presentation-only and cannot spend capacity, deal damage or hold combat events.

**Starting value for Spawn completion:** around the first clearly assembled source pose, approximately 1.35 seconds; carry the remaining particle tail independently. Micro-test: single-step the timeline and play repeated openings with Skip and missing assets. Pass if the stable assembly is present when the next stage begins, each gate releases once, and lingering particles do not keep the resolver waiting. Move the completion marker to the actual stable pose if assembly is premature; shorten only the nonessential tail if the sequence drags. The recording's entire 2.73-second duration is not automatically a blocking Spawn duration.

Use a single explicit assembly time source. Bake/export named transform clips and store shader/VFX curves or a deterministic visual timeline alongside them. Do not depend on unsupported arbitrary Blender custom-property animation being transferred through FBX. Markers never apply damage, consume capacity or run gameplay passives. Generic rigid animation/part hierarchy should be proved with one bracket/pendant/veil sample before the complete asset is exported; avoid skinning every high-detail vertex when the architecture only needs rigid motion.

## 9. Unity import and delivery gates

Before replacing the live asset, prove the axes, units, positive scales, static root and clip bindings on a small export. The existing generator's corrected FBX scale settings are a starting point, not permission to skip another import proof with the new rigid hierarchy. Export only the intended collection, clips and sockets. Preserve established Unity GUIDs when performing the eventual replacement.

Use a v2-specific import configuration or a versioned builder configuration. It must preserve configured map sizes, color/data flags, normals/tangents, material assignments, wrap/mipmap behavior, clip names and loop settings. Guard against the old builder's automatic 1K cap and prototype material reset. FBX and preview material files are not a substitute for the actual Unity material/shader assets.

Measure animated bounds over assembly and breakup poses and shader displacement envelopes. The wide screen must not disappear when its center is offscreen but an endcap remains visible. Preserve usable opening dimensions and stable placement independently of culling/LOD bounds.

Review in this order:

| Gate | Evidence required before the next production stage |
| --- | --- |
| Reference/trace | Annotated frontal silhouette and emblem paths, positive/negative spaces, uncertainty list; no invented feet/posts/bottom rail |
| Team-wide blockout | All three slot volumes inside the usable veil; same root pose for Ningguang in every slot; stable dimensions after death/promotion; both teams |
| Initial gold/veil proof | Simple representative bevel/relief piece and veil sample in neutral and battle lighting; confirm the required surface and transparency response before detailed sculpting |
| Geometry/sculpt | Neutral clay front/side/rear/grazing views and reference overlays; crest and brackets remain accurate after triangulation |
| Final materials/textures | Same pose in neutral and battle lighting; gold relief readable; emblem/veil legible through overlapping allies/projectiles and a second screen |
| Entry proof | Frame-by-frame comparison against source timestamps; fixed root in every clip; stable reveal and finite completion |
| Runtime regression | Actual battle entry reaches the next stage; repeated absorption remains nonblocking; Skip, owner death, replacement, depletion, missing clip and scene exit all clean up; no text |
| Asset/performance | Evaluated and imported triangle counts; all material/texture/pass counts; worst simultaneous transition cost; matching rebuild outputs and preserved GUIDs; measured target-device comparison |

Five-component review: Clarity—shape, emblem, protected span and capacity bar communicate purpose; Response—Skip and resolver progress remain responsive; Satisfaction—reference-shaped entry and localized hits provide visual confirmation, with existing battle audio retained where available and audio feel still requiring review; Fit—suspended ornate gold/veil composition matches Ningguang; Motivation—existing protection mechanics and balance remain unchanged. New-player, stress, skilled observer and abuse checks should ask whether coverage, depletion and expiry are understandable without adding overhead labels. Silent visual fixtures cannot establish audio/game-feel approval.

Production order is **trace → fixed team-wide blockout → gold/veil proof → detailed geometry/sculpt → UV/bakes/paint → entry animation → full Unity integration → gameplay/performance verification**. Steps 1–6 are implemented. The live catalog now uses `JadeScreenAnimatedPresentation.asset`; the separate animated source preserves 111 architectural meshes/314,350 triangles and adds 224 owned FX triangles without duplicating the intact screen. Source/import checks confirm five fixed-root clips, safe curves, positive scales, zero skinning/events/root motion and zero shader errors. Animation checks pass 320 assertions; retained playback and all 12 owner/arena placement checks also pass. Neutral 30 fps sequences, both-team key battle views and silent previews are recorded in `Artifacts/Summons/JadeScreen-v2/Animation/`. Human fidelity/audio/game-feel approval, broader production integration and target-device frame/memory acceptance remain pending.
