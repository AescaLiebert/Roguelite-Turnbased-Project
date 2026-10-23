# Jade Screen v2 — Step 5 UVs, bakes and anime paint

This pipeline retains the detailed geometry and creates `jade_screen_textured.blend`
and a separate `Models/jade_screen_v2_textured.fbx`. All 111 mesh names, 314,350
triangles, positive scales, static root and the single 14 m veil UV0 are preserved.
Only opaque mesh UV0 is replaced. Unity paint, shaders and profile integration are
owned by the separate material pipeline.

## Reproduction

Blender 5.1.1 uses Python 3.13. Dependencies remain in disposable `Temp` folders:

```powershell
python -m pip install --disable-pip-version-check --target Temp/JadeGeometryDependencies shapely==2.1.2
python -m pip install --disable-pip-version-check --target Temp/JadeAtlasDependencies xatlas==0.0.11
& 'C:\Program Files\Blender Foundation\Blender 5.1\blender.exe' --background --python ArtSource/Summons/JadeScreen/V2/uv_bake.py -- --prepare
& 'C:\Program Files\Blender Foundation\Blender 5.1\blender.exe' --background --python ArtSource/Summons/JadeScreen/V2/uv_bake.py -- --bake
```

Pillow is read from the existing Python 3.13 site-packages path listed in the script.
It writes raw numeric PNG channels; AgX/display transforms are not applied to data.

Preparation evaluates modifiers once, explicitly triangulates that mesh, and asserts
the exact original triangle count. xatlas generates one shared atlas from the opaque
parts and transfers UVs back only after verifying that its vertex mapping reproduces
the original triangle indices in the original order. The geometric mesh is not
decimated, welded or replaced by xatlas's seam-split mesh.

The saved `Texturing/uv-debug.blend` is an intermediate checkpoint. `--resume-atlas`
continues from that exact checkpoint after auditing it; it is a diagnostic/recovery
option, not a substitute for a clean `--prepare` rebuild.

## Measured atlas contract

The initial 16 px final-padding proposal was revised to **8 px final padding** after
measuring chart packing at the actual 4096² delivery size. Native xatlas dimensions
are 7596×7624; its native 16 px padding must not be advertised as 16 px at 4K. The
exact final minimum island gap is **17.729 px**, exceeding the required 16 px gap.
The geometry-derived islands cover about **23.42%** of the atlas before padding.
There are 6434 xatlas charts and 6430 UV-coordinate-connected components; packing
overhead is retained explicitly rather than hidden behind a utilization claim.

Exact GEOS triangle intersections detect six subpixel overlaps, totaling about
0.0832 pixel² at 4K; the largest is 0.03225 pixel². None exceed the measured acceptance
tolerance of a quarter-pixel area. The report preserves all six pairs and their
areas. It does **not** claim mathematical zero overlap.

There are 29,830 UV sliver triangles at or below 1e-14 UV area. They represent only
0.001107 m² of 81.886 m² of surface, or **0.00135%**. The largest has the area of a
square with a side under .6 mm; this is not a bound on elongated edge lengths.
Source triangles are retained; the UV report records this instead of
claiming zero UV slivers. Neutral map fallbacks prevent unbaked points from sampling
black normals or black AO. Mip/seam review at actual inspection and gameplay views
is recorded by material integration; the documented UV exceptions remain explicit.

Earlier Smart Projection attempts were rejected: a second high-margin pack collapsed
charts, and planar projection left larger tiny foldovers. Those attempts are not the
delivered atlas. The final audit enforces bounds, significant-overlap tolerance,
world-area sliver threshold and the final 16 px gap contract.

## Work-map contracts

All maps are 4096² numeric PNGs under `Textures/Work/`. File row zero is top; UV V
increases upward. `A` is atlas coverage including the final 8 px nearest-color pad,
unless a file is explicitly a standalone coverage mask.

| Map | Documented numeric content |
| --- | --- |
| `JadeScreen_MaterialRoles.png` | R=85 gold, 170 edge, 255 dark; G=B=0. These categorical values are copied exactly during padding, never averaged. |
| `JadeScreen_WorldPosition.png` | R/G/B = normalized source X/Y-depth/Z-height over the exact measured export bounds in `atlas-contract.json`. |
| `JadeScreen_Curvature.png` | R convex, G concave, B=128 neutral reference. Derived from signed geometric dihedral angles, length-weighted at vertices, normalized by π/2 and barycentrically rasterized. |
| `JadeScreen_Height.png` | RGB grayscale of absolute source Y depth divided by maximum absolute exported Y. This is actual assembly depth, not a fictitious fine-displacement bake. |
| `JadeScreen_AO.png` | Genuine Cycles ray-traced Ambient Occlusion node, .35 m distance, 32 samples, captured through Emit. Neutral white outside baked coverage. |
| `JadeScreen_Normal.png` | Genuine Cycles same-geometry tangent-space normal, +X/+Y/+Z convention. Near-neutral is expected because the retained sculpt already exists as geometry. Neutral (128,128,255) outside baked coverage. |
| `JadeScreen_UVCoverage.png` | Unpadded geometry texel coverage. |
| `JadeScreen_UVCoveragePadded.png` | Coverage after the final 8 px extension. |
| `JadeScreen_UVLayout.png` | Diagnostic edge layout rasterized from the delivered UVs, not a material input. |

The position, height and curvature fields are genuine measurements of evaluated
geometry, rasterized with barycentric coordinates. They are not screenshot paint or
invented fake bakes. AO and normal use one temporary joined receiver containing the
complete opaque assembly; this preserves inter-part occlusion while avoiding 110
separate full-atlas bakes. The export's 111 original parts remain separate.

There is no selected-to-active high/low cage pair in this source. The normal map is
therefore honestly labeled a same-geometry tangent bake. No random engraving, grain,
noise or additional geometry is introduced to make an otherwise neutral map appear
busy. It preserves the requested smooth anime finish.

## Provenance and delivery gates

`textured.manifest.json` retains `measurements.parts[].used_material_slot_roles`,
records the textured FBX SHA-256, UV0 hash and accepted audit, and stays Pending until
both valid ray maps have saved. `Textures/Work/atlas-contract.json` records the exact
same export hash and numeric channel contracts. Material integration must reject
Pending bakes or mismatched FBX/map provenance.

No final painted palette, Unity material, shader, presentation profile or animation
is changed by this source pipeline. The veil proof mask and its existing UV mapping
remain separate from this opaque atlas.

## Paint and Unity integration

After `--prepare` and `--bake` complete, run the separate paint stage using host
Python 3.13 with NumPy and Pillow:

```powershell
python ArtSource/Summons/JadeScreen/V2/paint_jade_screen.py
& 'C:\Program Files\Blender Foundation\Blender 5.1\blender.exe' --background --python ArtSource/Summons/JadeScreen/V2/apply_anime_paint.py
```

`paint_config.json` defines the golden-ivory light, saturated amber/orange shadows
and warm brown recesses. Optional 4096² RGBA artist correction layers belong in
`Textures/PaintLayers/BaseColor.png` and `ShadowColor.png`. The generator verifies
nonempty coverage and categorical material role codes, then records work-map,
configuration, atlas-contract and final file hashes in `paint.manifest.json`.

`apply_anime_paint.py` packs all five final images into `jade_screen_textured.blend`
and assigns editable Eevee preview graphs to the textured collection. It preserves
geometry, topology, UVs, names, transforms and existing objects/actions, and does
not re-export FBX. `Texturing/BlenderPreview.json` records those comparisons and
the identical before/after FBX hash. The target collection remains 111 mesh parts
and 314,350 triangles; retained source collections are separate authoring content.
The Eevee graph approximates colored light/shadow bands for authoring. Unity owns
the exact runtime lighting bands, shadow/depth passes, visibility and other effect
controls; Blender preview equivalence is not claimed.

Final maps live in `Assets/Project/Art/Summons/JadeScreen/V2/Textures/Anime/`:

| Map | Size / import / content |
| --- | --- |
| `JadeScreen_BaseColor.png` | 4096² sRGB; full light palette with smooth form accents |
| `JadeScreen_ShadowColor.png` | 4096² sRGB; full colored shadow palette, not a multiplier |
| `JadeScreen_Surface.png` | 4096² linear; R metallic zero, G genuine AO, B relief influence, A roughness |
| `JadeScreen_Normal.png` | 4096² tangent normal import; same-geometry bake, no green flip |
| `JadeScreen_VeilMask.png` | 4096×1024 linear; R artwork, G border, B dividers, A coverage |

Unity's **Tools > Fighting Allstar > Summons > Build Jade Screen V2 Anime Textures**
menu builds and binds `JadeScreenTexturedPresentation.asset`. The corresponding
editor entry points are `BuildJadeScreenTextured.Build(bool bind)`, `Validate()`,
`Capture(bool battle)` and `CaptureVisibility()`. Build first with `bind=false`
when reviewing a changed source; validate and inspect matched captures before
binding it. Import preserves 4K size, clamp/trilinear mipmaps and numeric masks.
The builder rejects Pending bakes and any mismatch among the textured FBX,
atlas contract, work maps, paint configuration and final texture hashes.

One shared `FightingAllstar/JadeScreenAnime` architecture material and one
`FightingAllstar/JadeScreenVeil` material preserve the 111 mesh parts and 314,350
triangles. The anime shader uses soft light bands, warm painted shadows and a
restrained broad highlight; no metallic environment-reflection path is present.
Its four opaque passes share visibility/dither clipping. Unity is the authoritative
material renderer; an FBX does not transfer arbitrary Blender shader nodes.

The live catalog now binds the textured presentation profile. Current import
validation passes with two materials, four opaque passes, zero shader errors and
correct texture/normal/tangent conventions. Current placement/playback checks pass
all 12 owner/arena combinations, fixed team replacement, finite waits, nonblocking
absorption and capacity-only UI with no text. `PlaybackChecks.txt` records windup
29 frames, recovery 19 and absorption zero.

Evidence lives in `Artifacts/Summons/JadeScreen-v2/Texturing/`. `Unity/` contains
matched neutral front/rear/grazing/crest/corner and battle player/opponent/overlap/
single/baseline captures. `Visibility/{0,25,50,75,100}/neutral-front.png` provides
five static visibility probes. `CaptureReview.json` records cream-gold light,
saturated amber/brown shadows, no obvious seam/pinhole/color bleed at the inspected
1920-pixel views, readable actors through opposing sheets and no residue at zero.
This is limited visual evidence, not arbitrary-zoom or every-mip certification.
Step 6 entry/impact/break animation and target-device performance acceptance remain
separate work, and human reference-fidelity approval is not inferred from checks.
