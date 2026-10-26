# Guoba reference bible — stages 01–02

This package establishes evidence and an adjustable clay blockout. It does not claim access to an original production mesh, model sheet, shader, or animation data. User approval covers reference preparation and blockout only. Texture, shader, detailed sculpt, rig, animation, VFX and Unity scene changes are later work.

## Source priority

1. **Supplied gameplay recording:** primary evidence for seated posture, relative visible proportions, summon/attack silhouettes, contact and broad motion sequence. The camera moves; effects, UI and low character pixel coverage limit measurement.
2. **Supplied seated color reference:** useful close reading of facial mask, circular ears, broad muzzle, cheek color, forward-facing sole markings, and the curved chili. Treat its exact pixel colors and provenance as unverified.
3. **Labeled fanart turnaround:** secondary shape hypothesis for standing front, side and back. Its own title says "Guoba (Fanart)". Standing proportions and hidden markings are provisional.

The chili is a separate curved pepper with green stem and red pointed tip, held across the chest. It is not a scarf. Its exact surface construction and curvature are not established by the clip alone.

## Files and reproducibility

- `originals/01_seated_color.png`, `02_fanart_turnaround.png`, `03_gameplay_clip.mov`: byte-for-byte copies of supplied files.
- `prepare_references.py`: rerunnable source preservation, timestamp extraction, boards and this document.
- `manifest.json`: source SHA-256 hashes, dimensions, clip metadata, timestamp observations, estimated ratio controls, outputs and output hashes.
- Boards and extracted full frames/crops are in `Artifacts/Summons/Guoba-v2/Stage01-02/References`.

Run from the project root with a Python that has Pillow and OpenCV:

```powershell
& 'C:/Users/Apricha/AppData/Local/Programs/Python/Python313/python.exe' 'ArtSource/Summons/Guoba-v2/references/prepare_references.py'
```

On rerun, preserved copies are used if the original external paths are unavailable. Optional `--source-seated-color`, `--source-fanart-turnaround`, `--source-gameplay-clip` allow explicit replacement inputs. Replacement sources change the manifest hashes. Preserve old source packages before deliberately replacing them.

## Clearly observed visual landmarks

- A wide rounded golden head, narrowing toward the short neck/shoulder transition; two rounded raised ears with darker inner areas.
- Short broad cream muzzle; dark connected eye-mask shapes; pale eyes; a lighter forehead marking. Small dark marks above the eyes are visible in the close reference.
- Orange cheek areas with a soft painted transition; they describe color more than surface relief.
- Rounded cream belly framed by golden torso; compact limbs, dark distal markings and cream edges.
- Large forward-facing soles in the seated pose, with contrasting paw-pad motifs.
- Chili crosses the front of the upper torso. Both hands should meet its underside/front region when seated.
- Summon includes an airborne body tilt and feet lifted forward; attack includes a lean and mouth region directed toward the fire.

These are visual observations, not a proposed final topology, texture allocation or shader implementation.

## Initial normalized shape controls

The following values are **art-direction starting estimates**, not measured original model proportions. Ratios mix a close three-quarter reference with a provisional fanart standing view. They are intentionally adjustable and require view-matched clay validation. Linear ratios refer to object-space spans defined below; do not directly convert perspective pixels into geometry.

| Control | Start | Explore range | Confidence | Definition and adjustment criterion |
|---|---:|---:|---|---|
| `head_width / torso_width` | 1.06 | 1.00–1.12 | medium | Widest head excluding ears / torso excluding arms; neutral shape. Match seated cheek-to-belly silhouette; do not use perspective width as orthographic truth. |
| `head_height / torso_height` | 0.90 | 0.82–0.98 | low-medium | Head chin-to-crown excluding ears / shoulder-to-hip torso. Compare standing clay only to provisional fanart; prioritize seated camera match. |
| `head_depth / head_width` | 0.78 | 0.70–0.86 | low | Head front-to-back depth excluding muzzle / head width. Keep rounded three-quarter cheek volume; side fanart is not authoritative. |
| `ear_diameter / head_width` | 0.29 | 0.27–0.32 | medium | Visible rounded outer ear diameter / head width. Compare circular silhouette and ear gaps in front and three-quarter views. |
| `muzzle_width / head_width` | 0.39 | 0.36–0.42 | medium | Cream muzzle projected width / head width. Muzzle must read as a short broad protrusion; avoid long snout. |
| `muzzle_projection / head_width` | 0.11 | 0.08–0.15 | low | Muzzle protrusion beyond head front surface / head width. Use three-quarter seated ref to avoid a flat decal or long projecting snout. |
| `foot_length / head_width` | 0.46 | 0.40–0.52 | low-medium | Heel-to-toe foot length / head width; not screen height of foreshortened sole. Seated soles should read clearly, with feet spread forward and no belly intersection. |
| `chili_length / head_width` | 1.30 | 1.20–1.42 | medium | Curved prop total end-to-end span / head width. Match seated chest-crossing span and pointed red tip; check hand contact. |

The model's neutral construction height is arbitrary; a consistent working unit can be chosen in the blockout config. All estimates must scale together. Do not treat 1.5 million triangles as a target density: it is the hard ceiling for each evaluated character version, including prop and any geometry-based outline.

## Recording observations

Reported metadata: 692 x 480 pixels; 552 decoded frames; reported average 58.785942 fps; nominal duration 9.390 seconds. Average rate and screen-recording timestamps do not establish original game animation timing.

| Recording timestamp | Observed state | Modeling implication / limitation |
|---:|---|---|
| 0.40 s | Before summon; Xiangling and scene context | Environment perspective only; no Guoba measurement. |
| 1.65 s | Airborne Guoba in white swirl | Head/body relationship and raised soles; effects obscure contour. |
| 2.05 s | Groundward landing/settle in swirl | A compression/contact hypothesis, not a clean anatomy frame. |
| 2.65 s | Seated attention/anticipation; marker above head | Chili position and seated torso; soles partly off-screen. |
| 3.25 s | Fire breath and forward lean | Preserve head/muzzle direction and belly readability; fire obscures mouth. |
| 3.85 s | Seated recovery/rest | Best early stable pose for forward feet and compact silhouette. |
| 8.50 s | Late seated rest | Additional silhouette comparison at smaller screen size. |
| 9.10 s | White disappearance swirl | Character contour unavailable; VFX is later work. |

Sample names describe what is visible near those timestamps. They do not claim exact animation event boundaries, durations, keyframes or loop counts.

## Pose requirements for the blockout

**Neutral construction view:** symmetric editable volumes, arms relaxed away from body, readable head/body boundary. Standing arrangement is useful for construction and comparison with the fanart; it is provisional.

**Seated reference pose:** compact belly, forward-spread feet with soles visible, arms bent toward the chest, chili held across the upper belly. Test foot/belly clearance and hand/prop contact in front, side and three-quarter views.

**Later deformation planning only:** keep enough separation and future topology space for belly squash, shoulder lift, torso lean, muzzle/mouth opening, ear and tail response. Do not add a rig or animation in stages 01–02.

## Uncertainty register

| Topic | Confidence | Current decision | How to resolve |
|---|---|---|---|
| Seated silhouette and chili identity | High | Use recording and supplied close image | Match 3.85 s camera and close reference separately. |
| Exact head depth and muzzle projection | Low–medium | Parameterized round head and short broad muzzle | Compare side/three-quarter clay; seek clearer in-game side capture before final topology. |
| Neutral standing height/limb lengths | Low | Use fanart only as construction hypothesis | Do not approve as game-accurate from this clip; require matching in-game stance if needed. |
| Back emblem, side star, rear limb markings | Low | Document for later; not modeled as relief | Obtain unobscured in-game back/side reference before painting final texture. |
| Tail position, shape and attachment | Low–medium | Provisional short rounded tail based on fanart/partial silhouette | Check in-game rear and side views. |
| Exact paw-pad arrangement and depth | Medium color / low relief | Shape from supplied close image; keep as future texture detail | Inspect closer sole reference before sculpting pads. |
| Mouth interior and attack expression | Low | Broad muzzle and future mouth space only | Fire-obscured clip cannot establish teeth/tongue/interior. |
| Exact material colors and light response | Low | Clay only at this stage | Later compare controlled lit renders with game captures; avoid sampling screen colors as final albedo. |
| Original animation timing | Low | Store recording timestamps and broad pose order | Measure from a suitable original-rate capture in animation stage. |
| Target hardware and runtime density | Unspecified | Enforce user ceiling; preserve adjustable subdivision | Choose runtime LODs after camera and performance targets are known. |

## Stage 02 review criteria

1. Clay renders from front, side, back and three-quarter views have smooth rounded silhouettes with no unintended pinching.
2. Seated clay pose reads at thumbnail/gameplay scale: large head, compact belly, feet forward, chili and hands clearly separated.
3. Match pose and camera before assessing differences. Do not compare standing fanart height against a seated screen capture.
4. Verify actual evaluated triangles, including active subdivision modifiers and chili. Report count and remain below 1,500,000.
5. Shape controls can be rerun without silently deleting reviewed work; outputs live in the isolated Guoba-v2 source/artifact package.
6. Markings are documented, not treated as raised anatomy. No final shader or texture approval is implied by a clay blockout.
