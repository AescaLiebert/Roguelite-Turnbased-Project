---
slug: jade-screen-v2-step5
status: draft
source: manual
gdd_tags: [mechanics, actor-camera, architecture]
owner: codex
human_checkpoint: required
next_agent: human
blocked_by: []
---

# Jade Screen v2 — Step 5 palette, texture and material review

Date: 2026-10-23. The user authorized Step 5 UVs, bakes and painted textures and explicitly directed a smooth anime/Genshin-inspired look: almost no metallic response, pastel light and saturated shadows. Step 5 is implemented and the live catalog now binds `JadeScreenTexturedPresentation.asset`. Unity validation passes with 314,350 triangles, 111 mesh parts, two shared materials, four opaque shader passes and zero shader errors. Matched neutral/battle/fade captures and current-run placement/playback checks pass within the documented inspection limits. The [Step 3–4 record](jade-screen-v2-step34-review.md) remains the detailed geometry/proof history; the [workflow](jade-screen-v2-art-workflow.md) describes production order. Step 6 entry/impact/break animation, human fidelity approval and target-device performance acceptance remain pending.

## Direction and current visual finding

Keep the suspended long silhouette, layered corners, paired crest, pointed ornaments, flowing circular veil emblem and cloud border. Surface refinement should support those forms with smooth painted values and soft local shading. The current detailed neutral/corner captures show strong metallic relief highlights against near-black recesses; the current battle-player view pushes several recesses toward black/olive while upper rails become pale yellow-white. That is the baseline being revised, not the Step 5 target.

Aim for golden-ivory light, warm honey/gold midtones, saturated amber/orange cast shadows and warm brown recesses. The surface should read as an illustrated, softly shaded construct. Preserve ridge/recess contrast through hue and value rather than mirror-like highlights or clipped black AO. Gold remains recognizable through its warm palette and ornament hierarchy even with almost no metallic response.

## Reference palette observations

Sources inspected: `Artifacts/Summons/JadeScreen-v2/ReferenceAnalysis/reference-lit.png` and `reference-close.png`; comparison captures: `Lookdev/Detailed/neutral-front.png`, `neutral-corner.png`, `battle-player.png` and `battle-opponent.png`.

The following are **scene-lit screenshot samples, not albedo measurements or paint targets**. A read-only Pillow pass selected gold-family pixels in normalized architectural crops (HSV hue 24–60°, saturation at least 0.18, value at least 0.15), sorted by luminance and returned representative percentile pixels. Perspective, lighting, compression and the filter affect them. No screenshot pixels are copied into an asset texture.

| Source crop, normalized `(left, top, right, bottom)` | Median-luminance sample | Bright 90th-percentile sample | Use |
| --- | --- | --- | --- |
| Lit crest `(0.36, 0.13, 0.56, 0.225)` | `#765C3A` | `#CCAD59` | Warm brown/gold family; dark source shading is not a required painted floor |
| Lit lower-right ornament `(0.75, 0.455, 0.87, 0.59)` | `#825917` | `#C09E48` | Honey/amber facets and warm shadows |
| Close crest `(0.39, 0, 0.61, 0.17)` | `#CD9246` | `#EBC793` | Orange-gold body and pale warm highlight |
| Close upper trim `(0.03, 0, 0.35, 0.16)` | `#AB7944` | `#E0C8B0` | Cream/warm highlight over brown-gold structure |
| Close lower-left ornament `(0, 0.52, 0.10, 0.74)` | `#AB7B3D` | `#DFBD76` | Saturated warm midtone with pale cap edges |

The proposed palette below deliberately lifts the light range and enriches warm shadows to follow the user's new direction. It does not claim literal color matching to the original game's renderer.

## Starting painted palette

The table below preserves the initial sRGB **starting choices** used to communicate the direction. The executing paint configuration now uses the recorded palette in the next section; neither table is a source-game albedo measurement.

| Role | Starting color | Placement / reference tie |
| --- | --- | --- |
| Small brightest bevel/edge accent | `#FFF1CC` | Golden ivory on selected top-facing edges; follows the pale warm edge family in the close reference, lifted by the pastel-light direction |
| Lit broad face | `#F7DEA2` | Main light-facing rails, caps and crest planes; retain broad color rather than a white reflective streak |
| Warm gold/honey midtone | `#E9B461` | Body gradients and lower light planes, tied to close crest/ornament amber-gold |
| Saturated amber shadow | `#C77A32` | Under-caps, lower facets and soft painted transitions; keep orange warmth rather than green/gray |
| Deeper orange-brown shadow | `#8F4D2D` | Local carved channels and occluded transitions, used sparingly so relief stays readable |
| Recess field | `#6D3C2D` | Warm brown architectural backing; darker than trim but not nearly black |
| Veil artwork | `#FFF4DD` | Pale ivory flowing emblem/cloud lines; opacity remains independent from broad body transmission |

Micro-test: compare identical front/grazing/battle poses with the old proof and the new palette. Go when broad lit faces remain pale gold, recesses remain warm/colored and crest/channel edges are legible without chrome streaks. If pale faces lose gold identity, increase midtone warmth locally before increasing metallic response. If shadows become muddy or black, reduce AO/dark multiplication and move shadow hue toward amber before lifting every face equally.

## Confirmed paint/shader source and palette proof

`ArtSource/Summons/JadeScreen/V2/paint_jade_screen.py`, `paint_config.json` and `README-Texturing.md` are present. The durable configuration specifies the following sRGB byte colors and high roughness, with metallic zero. These are the actual painted starting values, superseding the earlier proposal for generation:

| Role | Light RGB / hex | Shadow RGB / hex | Roughness |
| --- | --- | --- | --- |
| Gold | `(244, 213, 154)` / `#F4D59A` | `(207, 127, 52)` / `#CF7F34` | 0.88 |
| Raised edge | `(255, 232, 183)` / `#FFE8B7` | `(225, 153, 66)` / `#E19942` | 0.85 |
| Recess | `(136, 81, 52)` / `#885134` | `(111, 52, 40)` / `#6F3428` | 0.94 |

The configuration also retains deliberate highlight/deep variants and optional editable 4K correction layers. `BaseColor` is full-color light paint; `ShadowColor` is a full-color warm palette, not a grayscale multiplier. The delivered packed surface contract is R metallic zero, G AO, B relief influence, A roughness. `paint.manifest.json` records 11,572,529 covered/padded texels, metallic maximum 0, minimum roughness byte 217 (about 0.851), mean shadow saturation about 0.720 and the hashes of the six work-map inputs, paint configuration, atlas contract and all five final PNGs.

The four opaque maps are 4096 × 4096: `JadeScreen_BaseColor.png`, `JadeScreen_ShadowColor.png`, `JadeScreen_Surface.png` and `JadeScreen_Normal.png`. `JadeScreen_VeilMask.png` is 4096 × 1024. They live under `Assets/Project/Art/Summons/JadeScreen/V2/Textures/Anime/`. Base and shadow maps import as sRGB color; surface and veil masks remain linear numeric data; the tangent normal imports as a normal map with no green-channel inversion. All use clamp, mipmaps, trilinear filtering and a 4096 maximum, with alpha-is-transparency disabled to preserve data values.

`Assets/Project/Art/Summons/JadeScreen/V2/Shaders/JadeScreenAnime.shader` is present as `FightingAllstar/JadeScreenAnime`, with its contract in `ArtSource/Summons/JadeScreen/V2/anime-shader-contract.md`. The executing Unity compile reports zero shader messages. It uses painted light/shadow palettes, restrained AO/normal/highlight response and no environment-metal reflection path. Forward, shadow, depth and depth-normal passes share the opaque clipping/visibility contract. The veil retains its separate transparent shader and mask. Map-driven import validation and the five static fade captures pass independently of compilation.

`Assets/Project/Editor/BuildJadeScreenTextured.cs` builds two final shared materials (anime architecture and transparent veil), checks texture provenance and refuses unfinished bake data. Its retained capture helper supports a profile override and static visibility samples `0`, `0.25`, `0.5`, `0.75`, `1`. `Artifacts/Summons/JadeScreen-v2/Texturing/PaletteProof/` contains neutral front/rear/grazing/crest/corner images. Read-only review of `neutral-corner.png` finds pale warm rails, brown inset fields and smooth crest/scroll shading, with the previous black/chrome appearance removed. This retained palette proof is separate from the final atlas/mip/seam captures and human fidelity approval.

## Delivered UV acceptance contract and measured limits

The UV/bake work now uses a bounded **8 px per-island padding contract**, revised from the initial 16 px request. The measured minimum gap between final island boundaries is **17.729 px**, exceeding two 8 px pads. The atlas is a 4096-pixel square; the current opaque UV audit covers 314,240 triangles, with the single veil retaining its independent UV layout.

The delivered metrics are deliberately not described as zero overlap or zero UV slivers:

| Metric | Delivered measured result |
| --- | --- |
| Positive-area overlap pairs | 6 subpixel pairs |
| Total positive overlap | About 0.0832 px² |
| Largest overlap pair | About 0.032 px² |
| Bounded acceptance tolerance | Below 0.25 px²; not an assertion of exact disjointness |
| UV triangles at/below the normalized-area threshold | 29,830 at area `≤1e-14` |
| Physical area represented by those tiny UV slivers | About 0.001107 m² of 81.886 m² opaque surface, or 0.00135% |
| Largest reported physical patch | About `3.31e-7 m²`; an equivalent square side below 0.6 mm, not a claim about every elongated edge length |

The tiny overlaps/slivers are bounded exceptions accepted for the current atlas approach, not repaired-to-zero claims. No obvious seam, pinhole or color bleed is visible in the tested 1920-pixel neutral front/crest/corner and distant grazing/battle captures. This observation does not certify arbitrary zoom, every mip level or target-device performance. If later views expose a defect, locally repair/repack the affected islands and rebake rather than loosening the tolerance or painting over a broken projection.

The delivered `Texturing/uv-audit.json` and `Textures/Work/atlas-contract.json` now record the revised 8 px contract and the measurements above. Bounds are `[0,0]` to approximately `[0.9999342,0.9999344]`. The atlas contract records 3,925,593 unpadded coverage pixels and 11,572,529 padded pixels; categorical role padding preserves codes 85/170/255 exactly. The final textured FBX SHA-256 is `2ee6f197ea0e6f0ee63bb36259fb5dbb396d5bbe7099437f62b09109c53bd01a`, shared by `textured.manifest.json` and the atlas contract. The manifest's AO/normal bake status is Complete. Earlier failed/intermediate UV reports are not delivery provenance.

The AO map is a genuine Cycles ray-traced Ambient Occlusion node capture using a 0.35 m distance and 32 samples. The tangent normal is a genuine same-geometry Cycles bake in +X/+Y/+Z convention. A temporary joined receiver allows inter-part occlusion while retaining the original separate export parts. Curvature and height are geometry-derived measurements, not screenshot paint. There is no selected-to-active high/low cage pair; a near-neutral normal map is expected because the sculpted relief already exists in the delivered geometry.

## Starting material controls and tests

These are proposed normalized **starting controls** from the direction review. The current shader contract and integration builder now provide the actual settings below; they remain tuning values rather than final visual approval.

| Control | Starting value | Micro-test / adjustment |
| --- | --- | --- |
| Metallic | 0.00 | In both battle directions, no reflected environment band should define the gold color. Keep near zero; use painted value/hue and restrained highlights to recover gold identity. |
| Specular/highlight strength | 0.08 | Sweep the neutral light over the crest. Go when highlight is broad and subtle, never a hard white chrome patch. Lower if it masks the carved channel; raise only if the surface loses form after diffuse/normal response is correct. |
| Soft light-band transition width | 0.20 of normalized light term | Check front/grazing and both teams. Go when the shadow boundary feels smooth but the sculpt still reads. Widen if it pops harshly; narrow modestly if all depth is flattened. |
| AO influence | 0.22 | Inspect the corner recess and crest channels. Go when AO separates contact without driving the brown fields to black. Reduce influence/raise the AO floor if shadow hue disappears. |
| Normal-map strength | 0.35 | Compare normal on/off in the same raking light. Go when baked internal detail supports broad forms without noisy glitter. Reduce if fine relief looks engraved metal; increase only the affected detail if it vanishes at inspection distance. |
| Veil body opacity | Retain 0.055 as the initial comparison value | Compare baseline/one/two veils. Go when all actor silhouettes remain clear. Lower tint/opacity if stacked sheets fog the view; do not brighten the whole sheet to compensate for a weak emblem. |

Final map packing, channel names, compression and shader properties must follow the actual Step 5 source/import reports. Base color uses color import; normals/data masks retain their correct numeric conventions. The established veil mask is R artwork, G border, B dividers, A coverage. Avoid introducing accidental color transforms or alpha dilation into that mask.

Current builder starting settings are `_BumpScale=0.18`, `_OcclusionStrength=0.16`, `_SpecStrength=0.012`, `_BandThreshold=0.48`, `_BandSoftness=0.20` and `_LightWrap=0.35`; palette proof uses bounded light-color influence `0.12`. These retune the earlier proposed control values. Apply the same micro-tests: soften/reduce details that look engraved/chrome, retain warm shadow hues, and repair bad bake/UV response before compensating through brightness.

## Review gates

| Gate | Go | No-go / correction |
| --- | --- | --- |
| Neutral front and crest/corner closeups | Golden-ivory light, amber/orange/brown shade, smooth painted gradients, readable channels, no obvious UV seams | Black fields, olive shading, white chrome streaks, noisy normal detail or baked lighting: tune paint/ramp/AO and inspect UV/bake source |
| Grazing light / normal convention | Relief responds in the same direction as geometry; seams/padding do not reveal an inverted or discontinuous normal | Inverted ridges, dark seams, cage bleed or inter-part projections: repair UV/cage/normal import before color tuning |
| Player and opponent battle cameras | The same warm hue hierarchy survives both views; no team direction becomes black/green or uniformly white; fixed screen pose remains unchanged | Direction-dependent material failure: tune shadow/light/reflection handling, not the root transform or project lighting configuration |
| One and two screens / veil back side | Actors, target shapes and combat feedback stay visible; emblem/clouds remain pale and bounded; near/far order is coherent | Fog wall, doubled dominant emblem, missing back face or sorting pops: adjust alpha/order and inspect both faces without negative scale |
| Static fade samples | At visibility `1`, `0.75`, `0.5`, `0.25`, `0`, all opaque slots and veil graphics follow the same envelope; zero leaves no colored/black residue | Trim or shadow passes remain after the veil fades, fade darkens toward black, or masks ignore visibility: fix the material contract before capture acceptance |
| Import/authoring validation | Correct color/data maps, UV bounds/padding, documented bake provenance and actual packing; no lost submesh material assignments | Missing/misread maps or mesh-slot changes: correct builder/import validation; do not infer a pass from an older Step 3–4 report |
| Gameplay integration | Fixed team slot/replacement, capacity-only UI, finite playback and nonblocking absorption remain intact | New waits, root movement or overhead text: correct integration; Step 5 does not add new animation timing |

The static fade samples are fixture probes, not a new animation duration or choreography. Existing lifecycle fading must keep working; Step 6 entry/impact/break animation remains pending.

## Evidence slots and status

| Evidence slot | Current status / required output |
| --- | --- |
| Step 4 detailed source and `Lookdev/Detailed/` captures | Confirmed baseline; preserve for before/after comparison |
| `ArtSource/Summons/JadeScreen/V2/uv_bake.py`, `Artifacts/Summons/JadeScreen-v2/Texturing/uv-audit.json` | Final UV/export audit and Complete ray-bake manifest; revised 8 px contract and bounded metrics recorded above. Textured FBX hash matches work-map provenance. |
| `ArtSource/Summons/JadeScreen/V2/paint_jade_screen.py`, `paint_config.json`, `paint.manifest.json`, `README-Texturing.md` | Paint generation source/config and all five final PNGs generated from verified work maps; exact input/config/atlas/output hashes recorded. |
| `Assets/Project/Art/Summons/JadeScreen/V2/Shaders/JadeScreenAnime.shader`, `anime-shader-contract.md` | Confirmed shader/contract; executing Unity compile reports zero messages. Four opaque passes, map-driven import checks and static fade review pass. |
| `Assets/Project/Editor/BuildJadeScreenTextured.cs`, `Texturing/Validation.json`, `Texturing/UnityImport.json` | Build and import validation PASS: 314,350 triangles, 111 mesh parts, two shared materials, correct color/data maps and normals/tangents. Provenance guards reject incomplete or mismatched data. Live catalog binds the textured profile. |
| `Artifacts/Summons/JadeScreen-v2/Texturing/PaletteProof/` | Confirmed neutral palette-proof front/rear/grazing/crest/corner captures; reads as pastel warm nonmetal in the reviewed corner capture. |
| `Texturing/Unity/`, `Texturing/Visibility/{0,25,50,75,100}/neutral-front.png`, `Texturing/CaptureReview.json` | Matched neutral front/rear/grazing/crest/corner and battle player/opponent/overlap/single/baseline views reviewed. Cream-gold light and amber/brown shade, no obvious UV bleed at tested 1920-pixel views, actor visibility through opposing sheets and no frame/veil residue at visibility zero. |
| `Texturing/PlaybackChecks.txt` | PASS: 12 owner/arena placement combinations, cross-owner/category replacement and canceled old waits, capacity-only UI/no text. Playback PASS: windup 29 frames, recovery 19, absorption 0; interleaved clocks, Skip/rebuild and owner removal checked. |
| `ArtSource/Summons/JadeScreen/V2/apply_anime_paint.py`, `Texturing/BlenderPreview.json` | Five final images packed into editable `jade_screen_textured.blend`; target geometry remains 111 parts/314,350 triangles. Exact topology/UV/names/transforms and existing objects/actions preserved. FBX hash unchanged. Eevee material is an authoring approximation; Unity remains authoritative. |
| Human fidelity approval / target-device performance | Not claimed by this draft |

Current handoff: Step 5 is implemented, validated and bound for in-game review. Editable packed Blender source, final textured FBX, Complete AO/normal work maps, five generated textures, the anime shader, matched visual/fade evidence and passing placement/playback checks are present. Human fidelity approval and target-device performance are not inferred from these checks. Step 6 animation and later production acceptance remain separate work.
