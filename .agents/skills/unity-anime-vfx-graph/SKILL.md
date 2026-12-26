---
name: unity-anime-vfx-graph
description: >-
  Use when designing, building, fixing, or optimizing Anime / Toon-shaded real-time VFX in
  Unity 6.7+ (6000.7.0f1+, URP 17.7+, VFX Graph 17.7+) for Fighting Allstar: slashes, impacts,
  hitsparks, explosions, elemental vortices, breath streams, shockwaves, status auras, projectiles,
  and elemental reactions. Enforces the game-wide Standard Anime VFX Shader Graph + VFX Graph
  toolkit, sakuga timing, dark-ink contrast for bright daylight and night stages, GPU instancing,
  and offscreen contact-sheet verification.
---

# Unity 6.7+ Anime / Toon VFX Graph Skill (Fighting Allstar Standard)

Author studio-grade **Anime / Toon-shaded** real-time VFX in **Unity 6.7+ (`6000.7.0f1`)**, **URP 17.7+**, and **VFX Graph 17.7+** using one unified, game-wide Shader + VFX Graph toolset.

Target look: crisp sakuga cel-shaded shapes, blazing HDR white-cores framed by saturated elemental mid-tones and **dark ink contrast strokes**, explosive snap-and-hitstop timing, and instant combat readability across both bright daylight maps (`TeyvatGrassland`) and dark stages (`OsakaNight`).

## Project & Engine Baseline (Verified)

| Layer | Project Standard | Hard Implication for VFX |
| --- | --- | --- |
| **Engine / Packages** | Unity `6000.7.0f1`, URP `17.7.0`, VFX Graph `17.7.0`, Timeline `6.7.0` | Use URP Shader Graph with **Support VFX Graph** enabled; Dynamic Batching is obsolete (6.6+); rely on VFX Graph GPU Instancing + SRP Batcher. |
| **Renderers** | `MapStandardURP` (PC, Forward+, HDR ON, Depth ON, Opaque OFF, MSAA 4x), `MapMobileURP` (Mobile/Low) | Soft particles work out-of-box (Depth ON). **Opaque Texture is OFF by default**: do not assume screen-space refraction without checking/enabling it on the PC tier. |
| **Decals** | `MapTerrainRenderer` has `m_RendererFeatures: []` (no Decal Feature yet) | Default ground cracks/scorch/rings to a horizontal `QuadXZ` mesh (`Y + 0.02m`, ZWrite Off) until URP Decal Renderer Feature is added. |
| **Post-Processing** | Subtle daylight Bloom (`TG_ReferenceDayVolume`: threshold `1.4`, intensity `0.035`) | **Never rely on Bloom alone for glow.** Bake optical glow halos and premultiplied HDR cores into the shader so effects pop even with Bloom off/low. |
| **Color Space** | Check `PlayerSettings.colorSpace` (`0` = Gamma currently in main project; Linear in Teyvat look-dev) | Verify active color space before tuning HDR core multipliers and Bloom thresholds. Channel-packed noise/mask textures MUST always import with **sRGB OFF**. |
| **Gameplay Context** | Turn-based Anime RPG (`Fighting Allstar`): 8 elements (`None`, `Pyro`, `Hydro`, `Electro`, `Cryo`, `Dendro`, `Anemo`, `Geo`), 12 reactions, `Enter / Loop / Act / Exit` + One-Shot skills | Every VFX prefab obeys battle-slot spacing, gameplay boundary = primary silhouette, and ends cleanly with its combat state. |

## Core Stance (The Pro Anime VFX Delta)

1. **Crisp Graphic Silhouettes — Never Muddy Clouds.** Anime VFX reads like hand-drawn sakuga animation, not soft Gaussian fog. Drive shape edges with distorted UV noise + **tight stepped erosion** (`smoothstep(edge, edge + 0.03..0.06, field)`). Carve negative-space C-crescents and jagged flame tongues as particles dissolve.
2. **3-Stop HDR Ramp + Dark Ink Contrast.** Bright white-hot cores wash out on daylight grass/sky unless anchored by contrast. Pair every blazing core (`HDR 1.8–3.5`) with a saturated mid-tone (`HDR 1.1–1.5`), a deep dark-hue rim, and **deliberate black/near-black ink contrast arcs, soot caps, or ground cracks** behind or framing the hero shape.
3. **Premultiplied Alpha First (`Blend One OneMinusSrcAlpha`).** One draw call delivers both opaque dark ink silhouettes (`alpha ~0.85–0.95`) AND additive-style glowing cores (`color > 1.0`, `alpha ~0.15–0.35`) without muddy blending or double-pass overdraw. Reserve pure `Additive` for thin secondary flares, star glints, and sparks.
4. **Sakuga Timing & Asymmetric Motion.** Ban linear curves (except steady orbital loops). Use:
   - **Anticipation** (0.05–0.12s inward pull/charge) → **1-Frame Snap Burst** (EaseOutExpo) → **Hitstop Hold** (2–3 frames / 0.03–0.06s at peak scale & brightness) → **Snappy Dissolve** (fast cellular carve-out, tail ≤ 0.45s).
   - Mix speeds: ultra-fast razor hitsparks (`0.08–0.18s`), medium slash/shockwave arcs (`0.22–0.40s`), lingering embers/smoke (`0.50–1.10s`).
   - Make radial spikes, arcs, and shards **asymmetric** in length, width, and angle — never evenly spaced spokes.
5. **Mesh + Strip + Quad Tri-Architecture (VFX Graph First).**
   - **Deformed/Scrolling Meshes** (`Output Particle ShaderGraph Mesh`): slashes, vortex cones, ground shockwave rings, air-pressure wind rings, breath cones, impact domes. Beats particle clouds by 5x–10x less overdraw and yields razor-sharp silhouettes.
   - **GPU Particle Strips** (`Output ParticleStrip ShaderGraph`): sweeping parabolic energy arcs, whip trails, orbiting weapon wakes, lightning ribbons.
   - **Billboards / Stretched Quads** (`Output Particle ShaderGraph Quad`): 4-point anime star flares, cel fire/smoke puffs, velocity-stretched speed needles, embers/petals.
   - Use **Shuriken (`ParticleSystem`)** ONLY when targeting non-compute low-tier devices or needing per-particle C# physics callbacks.
6. **One Standard Toolset Across the Whole Game.** Do NOT write bespoke per-skill shaders for standard effects. Author 95% of game VFX by combining the **Standard Shader Graph Suite**, **Standard VFX Mesh Kit**, **Standard Channel-Packed Texture Kit**, and **Standard VFX Graph Subgraphs** inside multi-system `.vfx` assets.
7. **Gameplay Hierarchy (`VfxTier`) Over Spectacle.** Brightness, screen coverage, and particle budget scale strictly by gameplay importance:
   `Status/Idle` < `Basic Attack` < `Skill Rank 1–3` < `Elemental Reaction` < `Ultimate / Burst`.

## Whole-Game Standard Shader & VFX Toolset

All game VFX must be built on these standardized, shared assets under `Assets/Project/Art/VFX/Standard/`:

| Standard Asset | Path | Purpose & Reuse Rule |
| --- | --- | --- |
| **Uber Anime VFX Shader** | `Shaders/SG_AnimeVFX_Uber.shadergraph` | Primary URP Unlit Shader Graph (**Support VFX Graph = ON**) for Meshes, Quads, and Strips. Supports scrolling dual-noise UV distortion, stepped cel alpha erosion, 3-stop HDR ramp + ink contrast edge, Fresnel rim, optical glow halo, Soft Particles, and Premultiplied / Alpha / Additive modes. |
| **Cel Smoke & Explosion Shader** | `Shaders/SG_AnimeVFX_CelSmoke.shadergraph` | URP SimpleLit/Custom-Toon Shader Graph (**Support VFX Graph = ON**) with 2-band stepped cel lighting, emissive inner fire core driven by particle age/heat, and dark soot outer contour. |
| **Shockwave Distortion Shader** | `Shaders/SG_AnimeVFX_Distortion.shadergraph` | URP Unlit Shader Graph (**Support VFX Graph = ON**) using `Scene Color` + radial normal/Fresnel offset. **PC/High tier only** when URP Opaque Texture is enabled; render at lower `Sorting Priority` (`-20`) before additive layers. |
| **Shared HLSL Include** | `Shaders/AnimeVFX_Common.hlsl` | Reusable HLSL functions for Shader Graph `Custom Function` nodes AND VFX Graph `Custom HLSL` Blocks/Operators (`SteppedErosion`, `ThreeStopHDRRamp`, `PremultiplyAnime`, `LogSpiralUV`, `SakugaEaseOut`). |
| **VFX Subgraphs** | `Subgraphs/` | Standard VFX Graph Blocks (`VFXB_SakugaLifeCurves`, `VFXB_VortexOrbit`, `VFXB_HitsparkBurst`, `VFXB_CelErosionDrive`) & Operators (`VFXO_ElementPalette`, `VFXO_EaseOutExpo`). |
| **Procedural Mesh Kit** | `Meshes/` | Author once with `[0..1]` flow UVs and `Color32` seam-fade vertex alpha: `M_VFX_SlashArc_180`, `M_VFX_SlashArc_270`, `M_VFX_VortexCone`, `M_VFX_ShockRing`, `M_VFX_WindRing`, `M_VFX_BreathCone`, `M_VFX_HalfDome`, `M_VFX_SpikeNeedle`, `M_VFX_GroundQuad`. |
| **Channel-Packed Textures** | `Textures/` | Linear (**sRGB OFF**), `256–512px`, `Clamp` for masks / `Repeat` for noise: `T_VFX_NoisePack_A` (R:FlameTongues, G:WhipFilaments, B:VoronoiCell, A:SoftNoise), `T_VFX_ShapePack_A` (R:4PtStarFlare, G:SpeedNeedle, B:CelCloudSDF, A:ShockRing), `T_VFX_InkPack_A` (R:BrushSlash, G:RadialCrack, B:InkSplatter, A:ArcTaper). |
| **Standard Runtime Driver** | `Assets/Project/Runtime/Presentation/VFX/AnimeVfxController.cs` | Unified `VisualEffect` wrapper with cached `Shader.PropertyToID` keys, pooling (`Stop()` / `Reinit()` / `Play()`), deterministic verification seeds, and `BattleEntityVisualState` (`Enter`/`Loop`/`Act`/`Exit`) hooks. |

> For exact Shader Graph node graphs, HLSL snippets, and mesh UV contracts, read [`references/standard-shader-spec.md`](references/standard-shader-spec.md).

## Standard VFX Graph Public API Contract

Every `.vfx` asset in *Fighting Allstar* MUST expose only the relevant subset of these exact Blackboard names so combat code, Timeline, and VFX verification stay uniform:

| Kind | Exact Name | Type | Contract |
| --- | --- | --- | --- |
| **Event** | `OnPlay` / `OnEnter` | Event | Starts one-shot burst or summon entrance. |
| **Event** | `OnAct` / `OnImpact` | Event | Triggers combat surge, hitspark burst, or shockwave at `TargetPosition`. |
| **Event** | `OnStop` / `OnExit` | Event | Halts looping emitters and triggers crisp exit dissolve (tail ≤ `0.45s`). |
| **Property** | `CoreColor` | Color (HDR) | White-hot inner highlight (`HDR 1.8–3.5`). |
| **Property** | `MidColor` | Color (HDR) | Primary elemental body hue (`HDR 1.1–1.6`). |
| **Property** | `RimColor` | Color (HDR) | Saturated deep outline/edge hue (`HDR 0.8–1.2`). |
| **Property** | `InkColor` | Color | Dark contrast ink/soot color (near-black tinted to complementary/deep element hue). |
| **Property** | `Scale` | Float | Uniform gameplay scale multiplier (default `1.0`). |
| **Property** | `Radius` | Float | Gameplay damage/aura radius in meters — primary silhouette MUST match within `0.90x–1.15x`. |
| **Property** | `Intensity` | Float | Combat surge / tier brightness multiplier (default `1.0`). |
| **Property** | `TargetPosition` | Vector3 | World/local impact or beam target point. |
| **Property** | `HitNormal` | Vector3 | Surface normal for impact alignment and normal-offset (`+0.05m`) to prevent clipping. |
| **Property** | `Seed` | UInt / Float | Deterministic seed for captures; randomized on runtime spawn. |
| **Property** | `Visibility` | Float (`0..1`) | Presentation master visibility (matches `BattleEntityPresentationProfile`). |

## Production Workflow (With Mandatory Gates)

Follow this 7-step loop for every new or upgraded VFX:

### 1. Brief & Archetype Selection
Define in numbers before opening Unity:
- **Archetype**: Pick from the 6 canonical anime recipes in [`references/anime-vfx-archetypes.md`](references/anime-vfx-archetypes.md) (1. Vortex/Tornado, 2. Multi-Slash + Dark Ink, 3. Stepped Toon Aura/Flame Column, 4. 5-Layer Anime Explosion, 5. Ground-Shatter Elemental Burst, 6. Hitstop Starburst / Conical Breath Stream).
- **Element & Tier**: Look up exact 4-stop HDR + Ink colors and budgets in [`references/elemental-palettes-and-budgets.md`](references/elemental-palettes-and-budgets.md).
- **Gameplay Contract**: Exact `Radius`, `Duration`, hitstop window, `VfxTier`, and worst-case simultaneous copies (`N`).
- **GATE 1**: Written spec has Element, Tier, Archetype, Radius, Duration, and Layer Stack (typically 3–6 layers inside one `.vfx` asset).

### 2. Reuse-First Standard Asset Check
Check `Assets/Project/Art/VFX/Standard/` first.
- Use `SG_AnimeVFX_Uber`, `SG_AnimeVFX_CelSmoke`, or `SG_AnimeVFX_Distortion`.
- Reuse meshes from `Meshes/` and packed maps from `Textures/`.
- Only create a new mesh or packed texture if the silhouette genuinely cannot be achieved via UV distortion + existing kit. Never duplicate shaders per character.
- **GATE 2**: Zero bespoke shaders unless an approved rendering technique is absent from the Standard Suite.

### 3. Build the Multi-System VFX Graph (Unity 6.7 / 17.7)
Combine related layers into **one `.vfx` asset** (e.g., 1. Dark Ink Contrast -> 2. Main Body Mesh/Puffs -> 3. HDR Core Slash/Arc Strips -> 4. Ground Ring -> 5. Star Flare & Stretched Sparks) so they share one component, one bounding box, one event API, and batch together via GPU Instancing:
- Use `Output Particle ShaderGraph Mesh`, `Output ParticleStrip ShaderGraph`, and `Output Particle ShaderGraph Quad`.
- Set **Capacity** tightly to `1.15x` observed peak alive particles (never leave default `10000` on a 3-mesh slash!).
- Set explicit **Sorting Priority** (`-50` to `+50`) per Output Context so layers never z-fight or flicker:
  - Distortion dome (`-20`) → Ground Ring (`-10`) → Dark Ink / Smoke Body (`0`) → Main Elemental Mesh/Slash (`+10`) → HDR Core / Strips (`+20`) → Star Flare / Speed Needles (`+30`).
- Enable **Indirect Draw** on Mesh outputs; disable **Sort** (`Sort = Off`) on Additive and non-overlapping single-mesh outputs to skip the GPU sort dispatch.
- Keep **Instancing Mode** enabled (`Automatic` or `Custom` sized to max simultaneous copies); NEVER add non-particle `Output Mesh` or `Output Event Handlers` if the effect will be instanced many times.
- Configure **Bounds** (`Bounds Setting Mode = Recorded` or explicit manual AABB enclosing peak `Radius`) so frustum culling is exact and never pops off-screen early.
- Use **Custom HLSL Blocks** (`void Fn(inout VFXAttributes attributes, ...)`) with `VFXRAND`..`VFXRAND4` and `#if defined(VFX_USE_...)` guards when standard blocks cannot express spiral/hitstop kinematics cleanly.
- **GATE 3**: Graph compiles with 0 errors/warnings; Blackboard strictly matches Standard Contract; `Instancing` active.

### 4. Wire Runtime Controller & Tooling
- Attach `VisualEffect` + `AnimeVfxController` on the prefab under `Assets/Project/Prefabs/VFX/<Category>/`.
- Use **Unity MCP** (`manage_vfx` with `vfx_*` actions, `manage_shader`, `manage_material`, `manage_asset`, `execute_code`) or Editor C# builders to wire prefab properties, verify shader compilation (`!ShaderUtil.ShaderHasError`), and register in `BattleEntityPresentationCatalog` / skill data.
- Pool high-frequency impacts/projectiles via `Stop()` + `Reinit()` + `Play()`; never `Instantiate`/`Destroy` per hit.
- **GATE 4**: Prefab validates cleanly in Editor; C# driver uses cached `Shader.PropertyToID` IDs only (zero string lookups per frame).

### 5. Dual-Backdrop Offscreen Contact-Sheet Inspection
Never judge an anime VFX from a single frame or only on a dark gray viewport!
- Capture a deterministic multi-frame contact sheet (`6–8 frames` across Anticipation, Peak/Hitstop, Mid-Action, Dissolve, Post-Tail) by stepping with `VisualEffect.Simulate(1f / 60f, steps)` or `Time.captureDeltaTime = 1f / 60f` (modeled on `Assets/Project/Editor/PyronadoAndHydroVfxVerification.cs`).
- Render **both**:
  1. **Bright Daylight Backdrop** (Teyvat Grassland sky/grass luminance) — verifies dark ink contrast, rim definition, and non-washed-out silhouette.
  2. **Dark Stage Backdrop** (Osaka Night luminance) — verifies HDR core balance, Bloom restraint, and clean alpha edges (no black box/dirty fringes).
- Visually inspect the generated PNG contact sheet using `read_file`.
- **GATE 5**: Zero magenta/blank frames; silhouette reads instantly at combat camera distance on BOTH bright and dark backdrops; hitstop peak is unmistakable; zero lingering particles after `Duration + 0.45s`.

### 6. Measure Budget, Instancing & Crowd Readability
Verify in Play Mode / verification test:
- **Instancing**: `VFXManager.GetBatchedEffectInfo(vfxAsset)` reports `unbatchedInstanceCount == 0` when spawning `N` copies.
- **Readback Caveat**: Wait at least 2 frames + readback window before asserting `vfx.aliveParticleCount` (returns `-1` or stale values on the trigger frame).
- **Culling**: Turn camera away and confirm the VFX culls cleanly; check bounds do not clip peak arcs.
- **Budget**: Check particle count, draw calls, texture memory, and overdraw against [`references/elemental-palettes-and-budgets.md`](references/elemental-palettes-and-budgets.md).
- **GATE 6**: Within target PC & Mobile tier budgets; `unbatchedInstanceCount == 0`; visual radius matches gameplay `Radius` within `0.90x–1.15x`.

### 7. Iterate One Variable at a Time
When refining, change ONE lever per capture (timing curve, erosion sharpness, ink contrast weight, or HDR core ratio), re-capture the contact sheet, and compare side-by-side.

## Unity 6.7 / VFX Graph 17.7 / URP 17.7 Traps & Rules

| Trap / Engine Change | Symptom | Correct 6.7+ Solution |
| --- | --- | --- |
| Deprecated **Visual Effect Target** in Shader Graph | Missing vertex stage, broken URP lighting/fog, legacy warnings | Always use **Universal Target** + check **Support VFX Graph** in Graph Settings. |
| **VFX Graph Distortion Output** in URP | Node missing or renders nothing (HDRP-only in 17.7) | Use `SG_AnimeVFX_Distortion` (URP Unlit + Support VFX Graph + `Scene Color` node) and ensure `Opaque Texture` is ON for that URP tier. |
| **ShaderFeature** keyword driven dynamically in VFX Graph | Keyword ignored or shader compile failure | Dynamic VFX-driven Shader Graph keywords MUST be **MultiCompile**; constant slots strip automatically. |
| Unsupported Shader Graph Blackboard types | Property missing from VFX Output Context | Never expose `Gradient`, `Virtual Texture`, or `Diffusion Profile` on a VFX-bound Shader Graph; sample a `1D/2D Ramp Texture` or compute 3-stop ramp in HLSL/VFX Graph. |
| **Output Particle URP Lit Decal** without Renderer Feature | Decal renders invisible while still spending simulation cost | Add URP Decal Renderer Feature to `MapTerrainRenderer`/`MapStreetRenderer`, OR use `M_VFX_GroundQuad` (`Y + 0.02m`). |
| `Output Mesh` or `Output Event Handlers` inside instanced VFX | Silent fallback to `unbatchedInstanceCount > 0`, CPU spike | Use `Output Particle ShaderGraph Mesh` (capacity 1–4) instead of `Output Mesh`; drive audio/camera shakes from C# Timeline/Combat events. |
| **Channel-packed masks imported as sRGB** | Crushed dark erosion, broken Fresnel/noise thresholds (`0.5` reads as `0.21`) | Force `sRGB (Color Texture) = OFF` on every noise, erosion, SDF, and mask texture. |
| **Pure Additive VFX on bright daylight stages** | Effect turns invisible/white-washed on `TeyvatGrassland` | Use **Premultiplied Alpha** (`Blend One OneMinusSrcAlpha`) + dark ink contrast layer so silhouette stays readable at 100% daylight. |
| **Soft-edged Gaussian clouds for anime fire/slashes** | Looks cheap, blurry, and muddy instead of anime | Tighten erosion `smoothstep` width to `0.02–0.06` and layer hard-cut jagged tongues + crisp thin arcs. |
| **Float vertex colors on mesh particles** | Wrong dark tint / broken alpha in Shuriken fallback | Author procedural meshes with `Mesh.SetColors(List<Color32>)`. |
| **Asserting `aliveParticleCount` on trigger frame** | Reads `-1` or `0` immediately after `SendEvent` | Step/wait past deferred command submission & readback refresh before asserting counts. |
| **Dynamic Batching assumptions** | Obsolete in Unity 6.6+ (`m_SupportsDynamicBatching: 0`) | Rely on VFX Graph GPU Instancing, SRP Batcher, and GPU Resident Drawer. |

## Reference Guides (Load On Demand)

- [`references/anime-vfx-archetypes.md`](references/anime-vfx-archetypes.md) — Exact multi-layer VFX Graph blueprints for all 6 pro anime VFX archetypes (Vortex/Tornado, Crimson Multi-Slash + Dark Ink, Stepped Toon Flame Column, 5-Layer Anime Explosion, Twin Ground-Shatter Burst, Hitstop Starburst & Breath Stream with Wind Rings).
- [`references/standard-shader-spec.md`](references/standard-shader-spec.md) — Complete architecture for `SG_AnimeVFX_Uber`, `SG_AnimeVFX_CelSmoke`, `SG_AnimeVFX_Distortion`, `AnimeVFX_Common.hlsl`, procedural mesh UV specs, and channel-packed texture layouts.
- [`references/elemental-palettes-and-budgets.md`](references/elemental-palettes-and-budgets.md) — Fighting Allstar's 8 Elemental HDR + Dark Ink palettes, 12 Elemental Reaction visual signatures, PC/Mobile budgets, `VfxTier` hierarchy, and the Contact-Sheet Self-Critique Rubric.
