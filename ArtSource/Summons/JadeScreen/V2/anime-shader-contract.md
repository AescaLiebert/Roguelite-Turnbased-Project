# Jade Screen painted anime surface contract

`Assets/Project/Art/Summons/JadeScreen/V2/Shaders/JadeScreenAnime.shader` → `FightingAllstar/JadeScreenAnime`.

This is a stylized painted approximation based on the approved direction: almost nonmetallic, soft pastel light, saturated warm shadow and subdued cream highlights. It does not reproduce a proprietary shader. The architecture remains opaque; the existing veil keeps its separate transparent shader.

## Texture inputs

All maps share UV0 and the same `_BaseMap_ST` transform. No automatic triplanar, screen-space or world-projected paint is used. Keep imported FBX UVs, normals and tangents consistent with the bake. The shader orthogonalizes the interpolated tangent and uses tangent.w × GetOddNegativeScale for the bitangent sign.

| Property | Import | Content |
| --- | --- | --- |
| `_BaseMap` | Default, sRGB on | Full RGB light palette paint; warm pastel gold, painted trim and deliberate recess colors. A is cutout coverage, normally 1. |
| `_ShadowMap` | Default, sRGB on | Full RGB saturated warm shadow palette for the same UVs. **A color palette, not a grayscale multiplier.** Avoid painting pitch black into it. Alpha unused. |
| `_BumpMap` | Normal Map | Tangent-space baked relief. Default `_BumpScale=.22`; delicate line details should not dominate broad planes. |
| `_SurfaceMap` | Default, sRGB off, alphaIsTransparency off | Numeric R reserved metallic (paint 0; intentionally ignored), G AO (1 unoccluded), B relief influence (0 flat, 1 full normal strength), A **roughness** (1 matte/broad highlight, 0 narrower highlight). |

Use Clamp and padded islands for unique paint atlases; select mip/filter/compression settings as part of texture validation. The shader does not create or change import settings. Metallic R is explicitly ignored: there is no environment cubemap, Fresnel metal, chrome reflection or PBR metallic evaluation. Default-white surface data is safe and matte; correct painted masks remain required for the final asset.

## Palette / lighting controls

- `_BaseColor`, `_Color`: multiplicative light/shadow RGB tint. Both default white; either caller may set its known property. Alpha participates in cutout only, not transparent blending.
- `_ShadowTint`: a mild warm multiplier applied to the full shadow map; default `(1,.9,.76)` retains its hue/saturation. Base paint is not repeatedly darkened to derive a black shadow.
- `_BandThreshold=.48`, `_BandSoftness=.18`, `_LightWrap=.35`: broad smooth transitions. `_UseMidBand=1` creates three palette fields; 0 blends two fields. `_MidToneMix=.58`, `_UpperBandThreshold=.78` control the soft middle/light field.
- `_ShadowStrength=1`: receives the actual URP main-light shadow, including shadow distance fading. Directional/cascade/screen-space shadow and soft-shadow variants are compiled. Shadowing selects the painted palette rather than multiplying its RGB toward black.
- `_LightColorInfluence=.3`: blends a deliberately bounded main-light color response. A zero/black direct light does not erase painted shadow colors. This is artistic surface shading, not physically measured illumination.
- `_OcclusionStrength=.2`: restrained AO. Even zero G only reduces the surface by the configured strength.
- `_HighlightColor`: soft cream. `_SpecStrength=.018` adds a broad restrained direct highlight; 0 disables it. Roughness controls the width. No environmental specular lookup is present.
- `_Pulse`: current presentation absorb envelope; adds at most a small `.035` cream accent. It has no timer or gameplay effect.

## Opaque visibility and support passes

All passes use a single constant-buffer layout and a shared clipping function. `_Visibility=1` renders the full opaque surface; values below 1 remove bounded deterministic **object-space** cells, and 0 removes all fragments. `_FadeCellSize=.012` is in model-local units. This is an opaque dither fade: retained fragments write depth normally, alpha output remains 1, and no transparent queue/blending is introduced. The pattern is independent of time, camera and light, so forward/shadow/depth draws agree in surface space. Normal rasterization differences between shadow and camera pixels still apply.

`_Cutoff=.01` clips `_BaseMap.a × _BaseColor.a × _Color.a` in the same shared path. `_Cull` defaults Back. Each pass uses the imported geometric normal for shadow bias; detailed tangent normals affect forward and depth-normal output.

| Pass | URP LightMode | Behavior |
| --- | --- | --- |
| AnimeForward | UniversalForwardOnly | Opaque forward surface, main-light/shadow palette, restrained highlight, fog |
| ShadowCaster | ShadowCaster | URP ApplyShadowBias / ApplyShadowClamping, directional + punctual caster variants, identical visibility/alpha clip |
| DepthOnly | DepthOnly | Depth write and identical clipping |
| DepthNormals | DepthNormalsOnly | Correct baked tangent normal; standard octahedral encoding variant and optional rendering-layer output |

The shader uses the installed URP 17.3.0 / Unity 6000.3 `Core.hlsl`, `RealtimeLights.hlsl`, shadow bias/clamping and packing APIs, inspected locally. It does not alter renderer configuration, lighting assets, entity placement or resolver behavior. UniversalForwardOnly ensures the custom painted lighting path remains available with forward or deferred renderers. Shared materials plus existing MaterialPropertyBlock values are supported; no per-frame material creation is necessary.

This slice does not implement additional-light loops, baked lightmap evaluation, environment reflections, a Meta lightmap bake pass, decals or vertex displacement. These are deliberate limits for the current painted surface; the existing realtime main light and cast/received shadow path are retained. Camera captures in the project's Gamma configuration and shader compiler validation are required before final material acceptance. Do not add manual gamma conversions: sRGB texture/color handling follows Unity's active project color space.
