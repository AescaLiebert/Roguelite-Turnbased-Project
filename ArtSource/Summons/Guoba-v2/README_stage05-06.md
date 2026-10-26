# Guoba v2 — steps 5–6

`guoba_textured.blend` adds unique UVs, authored painted color maps and the finished UV-driven EEVEE toon material to the refined character. `guoba_refined.blend` remains the unchanged step 3–4 checkpoint. The cream muzzle is closed, with **no visible mouth**, mouth line or interior.

The supplied seated image and recording guide the visible markings. The fanart provides provisional belly-knot, back, shoulder and cuff motifs; these remain editable interpretations rather than verified game artwork. This is a reference-guided fan recreation, not an extraction of original textures or shader code.

## Files

- `guoba_textured.blend`: neutral and seated textured scenes plus the preserved Multires master with matching UVs.
- `Textures/Guoba_BaseColor.png`: 4096² sRGB lit palette, facial markings, cheeks, belly, limb patterns and paw pads.
- `Textures/Guoba_ShadowColor.png`: 4096² sRGB independently authored shadow palette, using the identical UV layout.
- `Textures/Guoba_ControlMap.png`: 4096² linear RGBA; R occlusion, G rim weight, B specular weight, A optional outline weight. Alpha is data, not transparency.
- `Textures/Guoba_UVChecker.png`: numbered directional checker for UV review; not a production color map.
- `Textures/Guoba_UVCoverage.png`: UV occupancy diagnostic.
- `config/guoba_texture_paint.json`: palette, edge and reference-policy controls.
- `config/guoba_final_shader.json`: EEVEE material controls.
- `scripts/guoba_uv_layout.py`: anatomical cuts, unique atlas packing and UV transfer without changing cage indices.
- `scripts/paint_guoba_atlas.py`: editable shape strokes and soft washes rasterized in the neutral bind pose.
- `scripts/guoba_final_shader.py`: final UV material and diagnostic switches.
- `UnityShader/`: matching URP 17.3 shader, material contract, optional outline source and independent Unity validation utility.

All three material maps are packed into the blend and also supplied as ordinary PNGs. The final materials use `GuobaUV`, not procedural object coordinates. The earlier reference planes are viewport aids; they are not color maps.

## UVs and painting

The atlas uses anatomical material boundaries and hidden-back cuts, with separate sole islands to keep the pad patterns continuous. Mirrored limbs occupy separate UV space. Face UV density is prioritized over small hidden parts. UVs are shared by the two construction poses and the sculpt cage. The pose-correction report records any anatomical ring correspondence adjustment required before pose transfer.

Paint consists of clean shape strokes, two authored color endpoints and soft cheek washes. It includes four small toe pads and one main pad on each sole, muted ochre ear centers, detached brows, an open-bottom ivory forehead arch, cocoa eye-mask lobes, and cream mitten ends. No fur noise, pores, directional illumination or cast shadows are painted into the maps. No normal map is needed for the approved broad smooth forms at this stage.

The 4K atlas has 16-pixel nearest-color extension around islands; packing allows a larger gutter. Review artifacts include an atlas overlay, numbered checker renders, unlit views and 1K downsample studies. The `last_repaint_regions` field, when present, records a targeted stroke revision using the same UVs; a full rebuild produces the same authored regions.

The two PNG color endpoints are authored sRGB bytes. Blender's image nodes decode them into linear shading values. The ControlMap remains Non-Color with channel-packed alpha. This prevents masks from receiving an sRGB conversion or premultiplication.

## Material behavior

The EEVEE group uses white Diffuse → Shader to RGB → a softened lighting threshold → the painted shadow/lit endpoints → Emission. Low painted AO influences the light response, while an optional restrained rim blends toward the texel's own lit color. Fur specular is disabled initially. There are no procedural anatomy masks in the final material. Base, Shadow and Control diagnostics bypass the toon result for review.

Starting settings are threshold 0.43, full transition width 0.14, AO strength 0.25, rim strength 0.06 and specular strength 0. Tune them against the locked Standard view transform, neutral exposure and white studio key. Blender's area-light response and Unity's directional-light N·L response are different; compare palette endpoints first, then tune the band position. These settings are not measured game constants.

The Unity counterpart preserves the map/color-space contract and supports main-light real-time shadows, fog, depth, depth normals and diagnostic views. Its default palette/rim/AO controls match the Blender source. It was tested in a separate local Unity project; the current gameplay Assets, scenes and prefabs are unchanged. See `UnityShader/README.md` and the compile/GPU reports for the exact supported target and limits.

The optional Unity outline uses an explicitly separate hull renderer and is disabled at zero width by default. No outline geometry is added to this blend. Count any future hull's rendered triangles with the character and prop before enabling it. This material remains EEVEE-specific in Blender; Cycles needs a different lighting implementation.

## Rebuild and review

Run from the project root with Blender 5.1.1 and the existing Python/Pillow/NumPy/OpenCV runtime:

```powershell
& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' --background --factory-startup --python-exit-code 1 --python 'ArtSource/Summons/Guoba-v2/scripts/build_textured.py' -- --render

& 'C:/Users/Apricha/AppData/Local/Programs/Python/Python313/python.exe' 'ArtSource/Summons/Guoba-v2/scripts/compose_textured_review.py'

& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' --background --factory-startup --python-exit-code 1 --python 'Artifacts/Summons/Guoba-v2/Stage05-06/Review/independent_texture_qa.py'
```

`--quick --render` renders only the seated front, three-quarter and base-color views. Omit `--render` for source generation only. `--reuse-uv-paint` reuses the generated UV/paint checkpoint for shader or render changes; use a full rebuild after changing the neutral mesh, UV algorithm or paint controls. Save manual texture/sculpt edits separately before regenerating. The builder preserves the most recently replaced textured blend under the stage artifact `Previous/` folder.

`Artifacts/Summons/Guoba-v2/Stage05-06/` contains renders, paint/UV reports, source hashes, shader smoke tests, independent saved-file QA and review boards. The review composer rejects stale renders or maps whose recorded source/content hashes do not match. The independent checker reopens the saved blend and checks finite in-range UVs, exact UV triangle overlap, zero-area UVs, pose UV correspondence, image availability/color spaces, closed-muzzle policy and maximum evaluated triangle counts.

With no outline geometry, the neutral version remains 181,088 triangles, the seated version including pepper 193,440, and the maximum Multires master 724,352. Each is below the 1,500,000 ceiling. Rigging, animation stress tests, runtime LOD choice and model export remain the subsequent steps.

Primary Blender API references: [UV operators](https://docs.blender.org/api/5.1/bpy.ops.uv.html) and [Shader to RGB](https://docs.blender.org/manual/en/5.1/render/shader_nodes/color/shader_to_rgb.html). Unity APIs were checked against the project's installed URP 17.3 package sources; see the shader README.
