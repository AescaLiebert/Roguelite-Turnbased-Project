# Standard Anime VFX Shader & Toolset Specification (Unity 6.7+ / URP 17.7+)

To keep look-dev consistent, SRP Batcher / GPU Instancing healthy, and AI authoring fast, **every VFX in Fighting Allstar** builds on this unified standard suite under `Assets/Project/Art/VFX/Standard/`.

---

## 1. `SG_AnimeVFX_Uber.shadergraph` (The Whole-Game Primary Shader)

### Graph Settings (Mandatory for Unity 6.7 / URP 17.7)
- **Active Target**: `Universal` (`Unlit`)
- **Support VFX Graph**: **ENABLED** (NEVER use deprecated `Visual Effect` target)
- **Surface Type**: `Transparent`
- **Blending Mode**: Configurable per VFX Output Context Inspector (default **Premultiply** for hero anime silhouettes; **Additive** for thin glints/star flares; **Alpha** for pure dark ink/smoke).
- **Depth Write**: `Force Disabled` (`ZWrite Off`)
- **Render Face**: `Both` (`Cull Off`) for slashes, cones, ribbons; `Front` for closed domes.
- **Alpha Clipping**: Optional per output (`Use Alpha Clipping`) when crisp hard-cut silhouettes or shadow/motion-vector passes are needed.

### Blackboard Properties (VFX-Compatible Types ONLY)
> Never expose `Gradient`, `Virtual Texture`, or `Diffusion Profile` (unsupported by VFX Graph 17.7 Blackboard integration). Use `Color (HDR)` stops + `Float` thresholds instead.

| Property | Type | Default | Role |
| --- | --- | --- | --- |
| `_NoisePack` | Texture2D | `T_VFX_NoisePack_A` | Linear RGBA: R=FlameTongues, G=WhipFilaments, B=VoronoiCell, A=SoftDistort |
| `_ShapeMask` | Texture2D | `T_VFX_ShapePack_A` | Linear RGBA: Primary silhouette mask / ramp / arc taper |
| `_MaskChannel` | Vector4 | `(1,0,0,0)` | Dot-product selector for R/G/B/A mask channel (lets one packed sheet drive 4 shapes!) |
| `_NoiseChannel` | Vector4 | `(1,0,0,0)` | Dot-product selector for R/G/B/A noise channel |
| `_UVTilingScroll` | Vector4 | `(1,1,0,-1.5)` | `XY` = Noise tiling, `ZW` = Noise scroll speed (`U`, `V`) |
| `_PolarTwist` | Vector2 | `(0, 0)` | `X` = Polar UV toggle (`0..1`), `Y` = Log-spiral twist factor (for vortices/rings) |
| `_DistortStrength` | Float | `0.15` | UV warp amplitude from `_NoisePack.A` |
| `_CoreColor` | Color (HDR) | `(2.4, 2.1, 1.0, 1)` | Blazing white-hot center highlight |
| `_MidColor` | Color (HDR) | `(1.4, 0.5, 0.06, 1)` | Saturated primary element hue |
| `_RimColor` | Color (HDR) | `(0.85, 0.08, 0.02, 1)` | Deep outer silhouette / edge hue |
| `_InkColor` | Color | `(0.05, 0.02, 0.03, 1)` | Dark anime ink contrast stroke / rim |
| `_Erosion` | Float (`0..1`) | `0.0` | Driven per-particle from VFX Graph (`Age / Lifetime` curve!) |
| `_ErosionSoftness` | Float (`0.005..0.5`) | `0.035` | **Anime Key**: `0.02–0.05` = razor cel edge; `0.15–0.30` = soft glow halo |
| `_RampThresholds` | Vector4 | `(0.22, 0.58, 0.78, 0.04)` | `X`=Rim→Mid, `Y`=Mid→Core, `Z`=CoreHDRBoost, `W`=BandSoftness (`0.03` cel-stepped) |
| `_InkWeight` | Float (`0..1`) | `0.0` | Mixes `_InkColor` into outer rim / edge band for daylight readability |
| `_OpticalGlow` | Float (`0..1`) | `0.25` | Bloom-independent soft halo around bright zones (essential on `TeyvatGrassland`!) |
| `_FresnelPower` | Float (`0..8`) | `0.0` | `0` = off; `> 0` = boosts rim/silhouette on 3D vortex/dome/sword meshes |
| `_CoreAdditiveFactor` | Float (`0..1`) | `0.65` | Premultiplied alpha drop on hottest core pixels (renders opaque rim + additive core in 1 draw call!) |
| `_SoftParticleDist` | Float (`0..2`) | `0.35` | Scene Depth fade distance (0 disables; works out-of-box since `MapStandardURP` has Depth ON) |
| `_Seed` | Float | `0.0` | Per-particle UV offset fed from VFX Graph (`particleId` / `VFXRAND`) |

### Fragment Logic (`AnimeVFX_Common.hlsl` Custom Function)

```hlsl
#ifndef FIGHTING_ALLSTAR_ANIME_VFX_COMMON_INCLUDED
#define FIGHTING_ALLSTAR_ANIME_VFX_COMMON_INCLUDED

// Compute distorted UV (optional polar + log-spiral for vortices/shockwaves)
float2 AnimeVFX_ComputeFlowUV(
    float2 uv, float2 tiling, float2 scroll, float time,
    float polarAmount, float spiralTwist, float seed)
{
    float2 centered = uv * 2.0 - 1.0;
    float radius = length(centered);
    float angle = atan2(centered.y, centered.x) * (1.0 / 6.2831853) + 0.5;
    float2 polarUV = float2(angle + radius * spiralTwist, radius);

    float2 baseUV = lerp(uv, polarUV, saturate(polarAmount));
    return baseUV * tiling + scroll * time + float2(seed * 0.731, seed * 0.419);
}

// Stepped Anime Cel Erosion + 3-Stop HDR Ramp + Dark Ink Contrast + Premultiplied Output
void AnimeVFX_Evaluate_float(
    float shapeMask,
    float noiseVal,
    float erosion,
    float erosionSoftness,
    float4 rampThresholds, // x: Rim->Mid, y: Mid->Core, z: CoreBoost, w: BandSoftness
    float3 coreColor,
    float3 midColor,
    float3 rimColor,
    float3 inkColor,
    float inkWeight,
    float fresnelRim,
    float opticalGlow,
    float coreAdditiveFactor,
    float4 vertexColor,
    out float3 outColor,
    out float outAlpha)
{
    float soft = max(0.004, erosionSoftness);
    float bandSoft = max(0.008, rampThresholds.w);

    // 1. Hard-edged stepped anime silhouette field
    float field = shapeMask * lerp(0.55, 1.35, noiseVal);
    float alphaCut = smoothstep(erosion, erosion + soft, field);

    // 2. Stepped 3-stop cel color ramp (Rim -> Mid -> HDR Core)
    float heat = saturate(field - erosion * 0.65);
    float midBand = smoothstep(rampThresholds.x, rampThresholds.x + bandSoft, heat);
    float coreBand = smoothstep(rampThresholds.y, rampThresholds.y + bandSoft, heat);

    float3 col = lerp(rimColor, midColor, midBand);
    col = lerp(col, coreColor, coreBand);

    // 3. Dark Ink Contrast rim (outer silhouette & Fresnel edge) for bright daylight maps
    float outerEdge = saturate(1.0 - smoothstep(erosion + soft, erosion + soft + 0.16, field));
    float inkMask = saturate(max(outerEdge, fresnelRim) * inkWeight * (1.0 - coreBand));
    col = lerp(col, inkColor, inkMask);

    // 4. Optical glow halo (works even when URP Bloom intensity is low/off)
    float halo = saturate(shapeMask * (1.0 - coreBand) * opticalGlow);
    col += midColor * halo * 0.45;

    // 5. Premultiplied Alpha output:
    //    Dark ink & saturated rim keep high alpha (0.85..0.95) to block bright grass/sky;
    //    HDR core drops alpha by coreAdditiveFactor so it glows additively in the same pass!
    float vis = alphaCut * vertexColor.a;
    outColor = col * vertexColor.rgb * vis;
    outAlpha = saturate(vis * (1.0 - coreBand * coreAdditiveFactor * (1.0 - inkMask)));
}

// Sakuga EaseOutExpo curve (usable in VFX Graph Custom HLSL Operator/Block)
float AnimeVFX_EaseOutExpo(float t)
{
    t = saturate(t);
    return t >= 1.0 ? 1.0 : 1.0 - pow(2.0, -10.0 * t);
}

#endif
```

---

## 2. `SG_AnimeVFX_CelSmoke.shadergraph` (Explosions, Debris Clouds & Impact Smoke)

- **Target**: `Universal` (`Unlit` with custom Main Light dot-product via `MainLight` Custom Function, **Support VFX Graph = ON**) — gives 100% deterministic anime 2-band cel shading that matches `GuobaToon.shader` without PBR specular artifacts!
- **Key Features**:
  - **2-Band Toon Lighting**: `smoothstep(0.42, 0.48, NdotL)` blends between Lit Smoke Tint and Cool Shadow/Soot Tint.
  - **Inner Emissive Fire Injection**: Particle `Alpha` or custom `Heat` attribute (`1 → 0` over life) injects `CoreColor`/`MidColor` fire into the hottest cloud lobes while edges cool into dark charcoal soot.
  - **Offset C-Crescent Erosion**: Carves an offset hole (`length(uv*2-1 - holeOffset)`) as `Age / Lifetime` increases so anime smoke puffs turn into iconic graphic C-rings before vanishing!

---

## 3. `SG_AnimeVFX_Distortion.shadergraph` (URP Heat / Shockwave Refraction)

> Remember: Built-in VFX Graph `Output Distortion` is **HDRP-only** in 17.7.

- **Target**: `Universal` (`Unlit`, **Support VFX Graph = ON**), `Transparent`, `Blend = Alpha`, `ZWrite Off`.
- **Node Chain**:
  1. Compute radial/Fresnel distortion vector (`ScreenPosition` + `(Normal.xy * _DistortStrength * Fresnel * ParticleAlpha)`).
  2. Sample `Scene Color` node with offset Screen UV.
  3. Output `Scene Color` RGB with radial edge-faded Alpha.
- **Pipeline Requirement**: `MapStandardURP` (`m_RequireOpaqueTexture: 0` currently) MUST have **Opaque Texture = ON** on the PC/High URP Asset to render distortion. On `MapMobileURP`, disable the Distortion Output Context (or drive `_DistortStrength = 0` via quality tier).
- **Sorting Rule**: ALWAYS set `Sorting Priority = -20` (draw BEFORE all additive/premultiplied glows, otherwise refraction erases transparent VFX drawn behind it!).

---

## 4. Standard Procedural VFX Mesh Kit (`Assets/Project/Art/VFX/Standard/Meshes/`)

Author every reusable mesh with **normalized `[0..1]` flow UVs** and **`Color32` vertex alpha** (`0` at hard geometry seams, `255` in body) so no polygon border ever shows a sharp straight cut:

| Mesh Asset | UV Layout Contract | Primary Use |
| --- | --- | --- |
| `M_VFX_SlashArc_180` | `U`: `0` tail → `1` leading tip; `V`: `0` inner edge → `1` outer edge | Cross-slashes, sword swings, dark ink arcs |
| `M_VFX_SlashArc_270` | `U`: `0..1` around 270° crescent; `V`: `0..1` radial width | Orbiting rings, Pyronado/aura base crescents |
| `M_VFX_VortexCone` | `U`: `0..1` seamless circumference; `V`: `0` bottom apex → `1` top flared rim | Tornadoes, flame columns, rising aura cylinders |
| `M_VFX_ShockRing` | `U`: `0..1` circumference; `V`: `0` inner hole → `1` outer beveled skirt | Ground explosion shockwave discs, impact ripples |
| `M_VFX_WindRing` | `U`: `0..1` around segmented stylized torus; `V`: `0..1` cross-section | Anime air-pressure wind rings around fireballs/beams |
| `M_VFX_BreathCone` | `U`: `0..1` circumference; `V`: `0` mouth origin → `1` billowing front | Fireball breath streams, conical beams, directional blasts |
| `M_VFX_HalfDome` | `U`: `0..1` azimuth; `V`: `0` ground rim → `1` apex | Refraction shockwave domes, energy barriers |
| `M_VFX_SpikeNeedle` | `U`: `0..1` width; `V`: `0` base pivot → `1` razor tip | Hitstop starburst spikes, radial energy spears |
| `M_VFX_GroundQuad` | Standard `0..1` XZ plane facing `+Y`, pivot at center | Ground cracks, scorch marks, elemental circles (Decal-free URP fallback) |

---

## 5. Standard Channel-Packed Texture Spec (`Assets/Project/Art/VFX/Standard/Textures/`)

Import Rules (strictly enforced):
- **sRGB (Color Texture)**: **OFF** for all noise/mask/SDF packs (prevents gamma-crushed erosion).
- **Resolution**: `512x512` max for hero noise/crack sheets (`256x256` for sparks/masks); `Generate Mip Maps = ON` (except 1D LUTs); `Max Size = 256` override on Mobile platform.
- **Wrap Mode**: `Repeat` for tiling noise packs (`T_VFX_NoisePack_A`); `Clamp` for centered masks/flares (`T_VFX_ShapePack_A`, `T_VFX_InkPack_A`) with a **4px black safety margin** around borders so bilinear filtering never streaks edges.

| Texture Asset | R Channel | G Channel | B Channel | A Channel |
| --- | --- | --- | --- | --- |
| `T_VFX_NoisePack_A` (`Repeat`) | Stylized directional flame/water tongues | Fine whip filaments / speed streaks | Cellular Voronoi dissolve mask | Smooth Perlin UV distortion noise |
| `T_VFX_ShapePack_A` (`Clamp`) | 4-Point Anime Cross Star Flare | Razor Tapered Speed Needle | Fluffy Cel-Cloud SDF (for C-crescent puffs) | Crisp Tapered Shockwave Ring |
| `T_VFX_InkPack_A` (`Clamp`) | Dry-Brush Ink Slash Stroke | Radial Ground Impact Cracks | Stylized Ink Splatter / Petal Silhouette | Crescent Arc Width Taper |

---

## 6. VFX Graph 17.7 Custom HLSL Block Pattern

Use `Custom HLSL` Blocks in Initialize/Update when built-in blocks cannot cleanly encode sakuga kinematics (e.g., hitstop time-dilation or log-spiral vortex pull). Always wrap attribute access in `#if defined(VFX_USE_...)` guards:

```hlsl
// Assets/Project/Art/VFX/Standard/Shaders/AnimeVFX_Blocks.hlsl
#if defined(VFX_USE_POSITION_CURRENT) && defined(VFX_USE_VELOCITY_CURRENT) && defined(VFX_USE_AGE_CURRENT) && defined(VFX_USE_LIFETIME_CURRENT)
void SakugaVortexPull(
    inout VFXAttributes attributes,
    in float swirlSpeed,
    in float upwardSpeed,
    in float radialExpand,
    in float dt)
{
    float3 p = attributes.position;
    float2 xz = p.xz;
    float r = max(0.05, length(xz));
    float2 tangent = float2(-xz.y, xz.x) / r;
    float2 outward = xz / r;

    float lifeT = saturate(attributes.age / max(0.0001, attributes.lifetime));
    float flare = 1.0 + lifeT * radialExpand;

    attributes.velocity.xz = tangent * (swirlSpeed * flare) + outward * (radialExpand * 0.6);
    attributes.velocity.y = upwardSpeed * (0.7 + 0.6 * lifeT);
    attributes.position += attributes.velocity * dt;
}
#endif
```

---

## 7. Unity MCP & Editor Automation Workflow

When authoring or verifying VFX from an AI agent session:
1. **Shaders**: Create/update `.hlsl` or custom `.shader` via `write_file` / `manage_shader`; verify compilation via Unity `ShaderUtil.ShaderHasError` (zero errors, zero magenta).
2. **VFX Component Wiring**: Use `unityMCP` `manage_vfx` (`vfx_*` actions: assign `VisualEffectAsset`, set exposed properties/colors/floats/vectors, send events, inspect state) and `manage_material` / `manage_texture` for import settings (`sRGBTexture = false`, `wrapMode`, `maxTextureSize`).
3. **Offscreen Verification**: Run an Editor verification menu script (modeled on `Assets/Project/Editor/PyronadoAndHydroVfxVerification.cs`) that instantiates the VFX prefab in an isolated Preview scene, steps `VisualEffect.Simulate(1f / 60f, steps)` across key beats, renders on BOTH **Bright Daylight** and **Dark Night** backdrops, saves a PNG contact sheet to `Artifacts/<EffectName>/`, and inspects the PNG with `read_file`.
