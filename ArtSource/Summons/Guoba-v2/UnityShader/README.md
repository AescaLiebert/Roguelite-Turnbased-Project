# Guoba v2 authored-palette toon shader — step 6

These sources provide the Unity URP counterpart to the Blender material. They remain outside Unity's `Assets` directory: no gameplay scene, prefab, renderer feature, material, rig or model import is changed by this delivery. The look is an authored approximation of the supplied references, not Genshin's original shader implementation.

## Files and texture contract

`GuobaToon.shader` plus `GuobaToonInput.hlsl` form the primary opaque shader, named `GuobaV2/AuthoredPaletteToon`. Keep both in the same folder when they are imported during the later Unity integration stage. `GuobaOutline.shader` is an independent optional hull material, disabled at its default width of zero. `ValidateGuobaShader.cs` is an Editor utility for a private validation project, not a gameplay component.

| Painted map | Unity property | Import color space | Meaning |
| --- | --- | --- | --- |
| BaseColor | `_BaseMap` | sRGB enabled | Pastel lit palette and all visible markings |
| ShadowColor | `_ShadowMap` | sRGB enabled | Authored saturated shadow palette at exactly the same UVs |
| ControlMap | `_ControlMap` | sRGB disabled | R = occlusion, G = rim weight, B = specular weight, A = outline weight |

All maps use UV0, the same UV layout and `_BaseMap` tiling/offset. One shared atlas or separate head/body atlases work through separate material instances. They must not be combined with a different unwrap. No map alpha controls surface transparency. Set **Alpha Is Transparency off**, preserve ControlMap alpha, use clamp wrapping, enable mipmaps, and begin review with uncompressed textures. Recheck the face, belly infinity symbol, ankle motifs, back motif and paw pads at gameplay distance before selecting platform compression. ControlMap's neutral data value is `(1,0,0,1)`: white AO, no rim/spec contribution, full outline participation. The material's white fallback is only a missing-map fallback and should be replaced with the delivered map.

Use a **Linear** project color space. The GPU decodes sRGB color maps once at sampling; ControlMap stays linear. Do not add another power/gamma conversion in material code. Color calculations, palette blending and fog operate in linear space, followed by the renderer's display conversion. The paired Blender setup also converts the authored sRGB palette to linear before its emission output. Different tonemapping/exposure settings can still change apparent saturation; compare neutral exposure with tonemapping and bloom disabled first.

## Shading behavior

The key light's positive N·L, distance attenuation and real-time shadow visibility select between ShadowColor and BaseColor. A narrow smooth transition with a derivative floor reduces tiny band steps. A missing or black key light selects the authored shadow palette. Direct white light preserves the painted endpoints; optional key-light hue influence adds gentle environmental color. Painted AO multiplies lighting response by `1 - 0.25 * (1 - R)` before band selection, without multiplying either painted palette. Rim blends toward the texel's own lit color using `smoothstep(0.60, 0.96, 1 - abs(N·V)) * G * 0.06 * lightingBand`. Specular is masked but disabled by default. These AO/rim/default-band formulas match the paired Blender graph; engine lighting responses, shadow filtering and derivative antialiasing still differ. The muzzle remains a closed cream shape: there is no face-cutout, dark mouth mask or emission opening in this shader.

The primary shader includes forward-only, shadow-caster, depth and depth-normal passes. `UniversalForwardOnly` also lets URP render this material in the forward section of a deferred renderer. Cascade shadow coordinates are calculated per fragment. Screen-space main-light shadows, URP soft shadow quality variants, instancing, fog, main-light cookies and optional SSAO are declared. The main directional light remains the deliberate art-direction source in Forward/Forward+; additional point/spot lights, light probes, baked GI, decals, rendering-layer filtering, motion vectors and PBR reflection lighting are outside this version. This helps retain the authored palette but is a real integration limitation to assess in the eventual game scene.

These are editable starting settings, not measured game constants:

| Parameter | Default | Review purpose |
| --- | ---: | --- |
| Toon threshold | 0.43 | Shadow/lit area balance |
| Full transition width | 0.14 | Smooth narrow terminator |
| Painted AO strength | 0.25 | Gentle shift toward the authored shadow endpoint |
| SSAO strength | 0 | Optional local contact reinforcement, disabled initially |
| Key-light hue influence | 0 | Preserve the authored palette; optionally enable scene tint |
| Rim strength | 0.06 | Soft silhouette accent toward each texel's own lit color |
| Specular strength / exponent | 0 / 64 | Optional pepper/nose accents, disabled initially |
| Outline width | 0 render pixels | Optional, disabled initially |

Use the Diagnostic control to inspect base color, shadow color, ControlMap RGB or the lighting band. Diagnostics bypass fog. The shadow texture is a second color endpoint, not a baked directional shadow; no light angle is painted into BaseColor.

## Optional outline and budget

For later integration, a second renderer can share only the body/head skin mesh and use `GuobaV2/OptionalInvertedHullOutline`. Keep the same transform (and, after rigging, bones/bounds), disable its shadow casting, and copy its ControlMap. The outline material front-culls an expanded hull, uses camera-correct projection derivatives and render-pixel width, and does not write depth. Exclude eyes, nose, chili and small separate parts when a hull would create unwanted interior contours. Begin around 0.7–1.2 render pixels and review at the intended camera size. Width depends on render scale; hard/split normals and concave overlaps can create cracks or internal strokes. A later screen-space outline is a separate integration choice if these artifacts cannot be resolved cleanly.

Do not add a second material slot as a shortcut: use an explicitly counted second renderer. Count the duplicated hull's actual evaluated triangles along with the visible model and props toward the **1,500,000** limit. Sharing the Mesh object saves storage, not draw/triangle cost. The current delivery creates no duplicated outline geometry or renderer. This outline is not a new automatically scheduled pass on the primary shader, so it cannot silently double geometry or depend on renderer-feature configuration.

## Validation

`prepare_isolated_validation.py` creates a fresh project under the OS temporary directory using only the source project's already-installed package-cache paths and engine modules. Every non-engine dependency must already exist locally; no registry package install is requested. Run it from the project root:

```powershell
& 'C:/Users/Apricha/AppData/Local/Programs/Python/Python313/python.exe' 'ArtSource/Summons/Guoba-v2/UnityShader/prepare_isolated_validation.py' --project 'E:/Program Files/Unity/RogueliteTurnbasedProject' --artifacts 'E:/Program Files/Unity/RogueliteTurnbasedProject/Artifacts/Summons/Guoba-v2/Stage05-06/UnityShader'
```

Launch the returned project path with the installed Unity editor in hidden batch mode, `-executeMethod GuobaShaderValidation.Run`, `-guobaReport` pointing to the desired JSON, and `-logFile` pointing to its log. Do not use `-nographics` when validating GPU support. The utility imports sources and synchronously compiles each pass with representative main shadow/cascade/screen shadow, soft shadow, SSAO, Forward+, depth-normal packing, punctual shadow-caster and fog variants. `GuobaShaderVisualProof.Run` with `-guobaProof <artifact-folder>` additionally renders four real-URP palette spheres under three light angles and in base-color diagnostics. The reports state the actual editor/API and compiler messages; the source SHA manifest ties the test to these files. A successful desktop import/compile is not certification of another platform, a build's variant stripping, character skinning, gameplay lighting, frame time or visual parity. Character preview renders remain the primary Blender material review until model export/integration is authorized.

Primary API references were checked against this project's installed URP **17.3.0** source: `ShaderLibrary/RealtimeLights.hlsl`, `ShaderLibrary/Shadows.hlsl`, `Shaders/ShadowCasterPass.hlsl`, `Shaders/DepthNormalsPass.hlsl` and `Shaders/Lit.shader` in `Library/PackageCache/com.unity.render-pipelines.universal@d10049dfa479/`.

The delivered sources passed the isolated Unity **6000.3.4f1 / Direct3D11 / AMD Radeon(TM) Graphics** run in Linear color space: all four primary passes under eight representative keyword settings and the optional outline pass compiled without compiler messages. Real-URP swatch renders show stable soft bands under left/front/right keys. Base-color and front-lit GPU readback matched all four authored sRGB palette samples exactly at 8-bit precision. `Artifacts/Summons/Guoba-v2/Stage05-06/UnityShader/shader_delivery_qa.json` records the final source hashes, image hashes and checks. The separate swatch image review is recorded in `visual_review.md` there. Re-run the final checks with:

```powershell
& 'C:/Users/Apricha/AppData/Local/Programs/Python/Python313/python.exe' 'ArtSource/Summons/Guoba-v2/UnityShader/verify_validation_outputs.py' 'Artifacts/Summons/Guoba-v2/Stage05-06/UnityShader'
```
