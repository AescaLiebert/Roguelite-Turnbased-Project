# Anime VFX Graph Archetypes (Unity 6.7+ Pro Blueprints)

Every combat effect in *Fighting Allstar* maps to one (or a composite) of these **6 canonical Anime VFX Graph archetypes**. Build all layers as parallel systems inside **one `.vfx` asset** sharing the Standard Blackboard Contract and `SG_AnimeVFX_Uber` / `SG_AnimeVFX_CelSmoke` / `SG_AnimeVFX_Distortion`.

---

## Archetype 1: Elemental Vortex / Tornado (e.g., Hydro/Anemo/Electro Cyclone)

**Visual Signature**: Swirling multi-shell twisted energy cone, blazing HDR vertical lightning/energy core ribbons slicing through saturated elemental body, dark ink radial ground shock-ring + cracks anchoring the base, orbiting ground wisps and sparks.

| Layer # | VFX Graph Context | Mesh / Geometry | Shader & Blend | Sorting | Capacity | Motion & Timing |
| --- | --- | --- | --- | --- | --- | --- |
| **1. Ground Anchor & Dark Cracks** | `Output Particle ShaderGraph Mesh` | `M_VFX_GroundQuad` (`Y + 0.02m`) | `SG_AnimeVFX_Uber` (Premult Alpha, `T_VFX_InkPack_A.G`) | `-10` | `2` | Rapid EaseOutExpo scale pop (`0.08s`), subtle rotation, high-alpha dark ink cracks + subtle elemental rim glow. |
| **2. Outer Vortex Shell** | `Output Particle ShaderGraph Mesh` | `M_VFX_VortexCone` (wide flare) | `SG_AnimeVFX_Uber` (Premult Alpha, `Cull Off`) | `0` | `2` | Log-spiral UV scroll (`u * 2 + v * 1.6 - t * 2.8`), jagged flame/water tongue erosion (`smoothstep` width `0.04`), deep `RimColor` + `MidColor`. |
| **3. Inner Blazing Core Shell** | `Output Particle ShaderGraph Mesh` | `M_VFX_VortexCone` (tighter, 0.72x radius) | `SG_AnimeVFX_Uber` (Premult Alpha / Additive) | `+10` | `2` | Faster opposing UV twist (`1.45x` speed), bright `CoreColor` (`HDR 2.4–3.2`) concentrated at base and upward spiral spines. |
| **4. Vertical Razor Core Arcs** | `Output Particle ShaderGraph Mesh` or `ParticleStrip` | `M_VFX_SlashArc_180` / Ribbon Strips | `SG_AnimeVFX_Uber` (Additive) | `+20` | `8` | Sharp V-shaped or helical white-hot energy slashes bursting vertically out of the vortex core (`0.18–0.30s` life, high speed, crisp width taper). |
| **5. Ground Wind Wisps & Sparks** | `Output ParticleStrip ShaderGraph` + `Quad` | Strips + `T_VFX_ShapePack_A.G` | `SG_AnimeVFX_Uber` (Premult + Additive) | `+25` | `32` | Sweeping curved ground crescents + bright glowing dots orbiting outward from base (`Turbulence` + `ConformToSphere` or `Vortex` force). |

**Pro Anime Polish**:
- Keep base of vortex hottest (`CoreColor` HDR peak at bottom-center where it hits ground) and erode top flare into crisp pointed wisps.
- Add 1–2 dark ink silhouette streaks whipping around the outer vortex perimeter so the tornado reads cleanly on bright daylight skies.

---

## Archetype 2: Razor Multi-Slash Impact + Dark Ink Contrast

**Visual Signature**: Crossing X-shaped razor-sharp tapered slashes with blinding white-hot cores, neon elemental edge glow, razor-thin outer crescent rings, **paired black/deep-hue ink slash cutting behind/through the impact**, and drifting sharp sparks/petals.

| Layer # | VFX Graph Context | Mesh / Geometry | Shader & Blend | Sorting | Capacity | Motion & Timing |
| --- | --- | --- | --- | --- | --- | --- |
| **1. Dark Ink Contrast Slash** | `Output Particle ShaderGraph Mesh` | `M_VFX_SlashArc_180` / `M_VFX_SpikeNeedle` | `SG_AnimeVFX_Uber` (Alpha / Premult, `InkColor` + `RimColor` edge) | `0` | `4` | Spawned 1 frame before or simultaneous with main slash; slightly wider (`1.25x`) and offset in angle so black-red ink frames the glowing white core. |
| **2. Hero Cross-Slashes (X / Arc)** | `Output Particle ShaderGraph Mesh` | `M_VFX_SlashArc_180` (stretched along X) | `SG_AnimeVFX_Uber` (Premult Alpha, `Cull Off`) | `+15` | `6` | `0.18–0.28s` life; instant UV wipe-in (`0..0.15` age), 2-frame hold at peak `HDR 3.0`, violent tail-to-head erode-out. |
| **3. Razor Thin Outer Crescents** | `Output Particle ShaderGraph Mesh` | `M_VFX_SlashArc_270` (ultra-thin radial band) | `SG_AnimeVFX_Uber` (Additive) | `+20` | `4` | Fast spin (`360–540 deg/s`), razor-sharp white-to-element hairline rings orbiting the slash plane. |
| **4. Dark Smoke / Ink Sweep Arc** | `Output ParticleStrip ShaderGraph` | Ribbon Strip | `SG_AnimeVFX_Uber` (Alpha, `InkColor`) | `+5` | `16` | Loose wide circular ink brushstroke behind the cross-slashes adding depth and anime brushwork feel. |
| **5. Sharp Sparks & Petals** | `Output Particle ShaderGraph Quad` | `T_VFX_ShapePack_A.G` + `T_VFX_InkPack_A.B` | `SG_AnimeVFX_Uber` (Premult + Additive) | `+30` | `24` | High initial drag burst (`Linear Drag = 6..10`), velocity-aligned stretch on needles, crisp diamond embers & petals drifting after hitstop. |

**Pro Anime Polish**:
- Tilt the two primary X-slashes at asymmetric angles (e.g., `+28°` and `-42°`) with different widths (one thick hero cut, one thin secondary whip cut).
- Use `VFXB_SakugaLifeCurves`: scale pops to `1.15x` in 2 frames, holds 2 frames, then snaps/pinches along width while stretching along length!

---

## Archetype 3: Stepped Cel-Shaded Flame / Energy Aura Column

**Visual Signature**: Rising hollow column of crisp, hard-edged hand-drawn anime flames/energy with zero soft gradients, sharp jagged licking tongues, carved negative-space holes, rotating layered crescent rings at the base, and fine orbiting hairline sparks.

| Layer # | VFX Graph Context | Mesh / Geometry | Shader & Blend | Sorting | Capacity | Motion & Timing |
| --- | --- | --- | --- | --- | --- | --- |
| **1. Base Rotating Crescent Rings** | `Output Particle ShaderGraph Mesh` | `M_VFX_SlashArc_270` (3 stacked tilted rings) | `SG_AnimeVFX_Uber` (Premult Alpha, hard-stepped `Smoothness = 0.025`) | `0` | `4` | Steady opposing orbital spins (`+180°/s`, `-130°/s`, `+240°/s`); alternating bright `CoreColor` pale yellow and vivid `MidColor`/`RimColor` orange bands. |
| **2. Rising Cel Flame Cylinder** | `Output Particle ShaderGraph Mesh` | `M_VFX_VortexCone` (open vertical flare) | `SG_AnimeVFX_Uber` (Premult Alpha, `AlphaClip` or ultra-tight `smoothstep 0.02`) | `+10` | `3` | Fast upward UV scroll (`v - t * 2.2`) + dual-octave flame tongue distortion (`T_VFX_NoisePack_A.R` + `.A`). Vertical gradient erodes top into detached rising flame tips! |
| **3. Sharp Vertical Energy Spikes** | `Output Particle ShaderGraph Mesh` | `M_VFX_SpikeNeedle` (arranged in ring) | `SG_AnimeVFX_Uber` (Premult Alpha, 2-band stepped color) | `+15` | `12` | Short burst (`0.25–0.45s`) shooting upward along cone walls, tapering to needle tips. |
| **4. Hairline Orbital Sparks** | `Output ParticleStrip ShaderGraph` + `Quad` | Thin Strips + Tiny Dots | `SG_AnimeVFX_Uber` (Additive) | `+25` | `24` | Crisp 1–2px bright streaks and speckles spiraling around the lower ring. |

**Pro Anime Polish**:
- **Zero muddy alpha!** Set `ErosionSoftness = 0.02–0.04` and quantize color ramp to **2 or 3 crisp bands** (`step` / tight `smoothstep 0.04`) — pale yellow core → vivid gold → pure orange-red rim.
- Carve interior holes inside rising flames by subtracting a scrolling Voronoi/noise field (`T_VFX_NoisePack_A.B`) that grows stronger with `uv.y` (height).

---

## Archetype 4: 5-Layer Pro Anime Explosion (Ultimate / Overload / Heavy Hit)

**Visual Signature**: Blazing volumetric-feeling anime fireball core wrapped in dark cel-shaded soot/smoke lobes, razor-crisp expanding red-white shockwave disc around the base, ultra-bright 4-point anime lens star flare, subtle refraction shockwave dome, and radial speed-line debris needles.

| Layer # | VFX Graph Context | Mesh / Geometry | Shader & Blend | Sorting | Capacity | Motion & Timing |
| --- | --- | --- | --- | --- | --- | --- |
| **1. Refraction Shockwave Dome** *(PC/High Only)* | `Output Particle ShaderGraph Mesh` | `M_VFX_HalfDome` | `SG_AnimeVFX_Distortion` (Opaque Texture ON) | `-20` | `1` | Expands fastest (`1.4x Radius` in `0.25s`, EaseOutExpo); Fresnel-masked heat/air distortion edge. Skip on Mobile tier. |
| **2. Ground Shockwave Disc** | `Output Particle ShaderGraph Mesh` | `M_VFX_ShockRing` | `SG_AnimeVFX_Uber` (Premult Alpha) | `-5` | `2` | Razor-crisp bright white leading edge + thick saturated `RimColor` outer skirt expanding along ground (`0.30–0.45s`, EaseOutCubic). |
| **3. Cel Fireball & Dark Smoke Core** | `Output Particle ShaderGraph Quad` (or Icosphere Mesh) | `T_VFX_ShapePack_A.B` (CelCloudSDF) | `SG_AnimeVFX_CelSmoke` (Alpha / Premult, 2-band cel + emissive core) | `+10` | `32` | Tight hemispherical burst (`0.55–0.95s`); inner particles burn blazing yellow-orange (`HDR 2.5`), outer mantle cools fast into dark charcoal/crimson soot framing the fire. Particles erode from offset centers into C-crescents! |
| **4. 4-Point Anime Impact Star Flare** | `Output Particle ShaderGraph Quad` | `T_VFX_ShapePack_A.R` (4-Pt Cross Flare) | `SG_AnimeVFX_Uber` (Additive, `ZTest Always` or `+0.2m` camera bias) | `+30` | `3` | Ultra-short (`0.10–0.18s`), huge horizontal/vertical flare spikes at epicenter (`HDR 3.5`), instant 1-frame pop + quick pinch-out. |
| **5. Radial Speed Debris & Embers** | `Output Particle ShaderGraph Quad` | `T_VFX_ShapePack_A.G` (Stretched by Velocity) | `SG_AnimeVFX_Uber` (Additive + Dark Debris) | `+25` | `48` | High-speed radial streaks shooting `1.6x–2.2x Radius` with strong drag (`Drag = 5`), plus glowing embers rising via turbulence. |

**Pro Anime Polish**:
- **Stagger beats by 1–3 frames**: Frame 0 = Star Flare + White Core Flash (hitstop); Frame 2 = Shockwave Disc + Refraction Dome snap out; Frame 3–30 = Fireball billows + Dark Soot mantle rolls outward; Frame 15–55 = C-crescent smoke erosion & drifting embers.
- Never let smoke particles exceed `Max Particle Size` so close-up combat cameras stay fill-rate safe.

---

## Archetype 5: Twin / Directional Ground-Shatter Elemental Burst

**Visual Signature**: Violent upward-fanned eruption of jagged cel-shaded elemental shards (fire/lightning/water/ice), sweeping white-hot parabolic energy arcs, **paired black ink arcs echoing the bright arcs**, radial ground crack/splatter ring, and long fast speed needles.

| Layer # | VFX Graph Context | Mesh / Geometry | Shader & Blend | Sorting | Capacity | Motion & Timing |
| --- | --- | --- | --- | --- | --- | --- |
| **1. Radial Ground Splatter & Ring** | `Output Particle ShaderGraph Mesh` | `M_VFX_GroundQuad` | `SG_AnimeVFX_Uber` (Premult Alpha, `T_VFX_InkPack_A.G` + `.B`) | `-10` | `2` | Sharp jagged ring + radial splatter spikes on floor (`0.35–0.55s`), `MidColor` + `InkColor` contrast. |
| **2. Jagged Cel Eruption Shards** | `Output Particle ShaderGraph Quad` (Orient Velocity) | `T_VFX_NoisePack_A.R` / Jagged Variant Sheet (4x2 random fixed frame) | `SG_AnimeVFX_Uber` (Premult Alpha, hard cel cutoff) | `+5` | `28` | Cone burst (`35°–65°` upward fan), strong upward impulse + gravity, sharp angular flame/ice/water shapes — NEVER round puffs. Mix bright `MidColor` shards with `25%` dark `InkColor` shards for contrast. |
| **3. Paired Sweeping Energy & Ink Arcs** | `Output ParticleStrip ShaderGraph` | GPU Particle Strips (8–12 strips) | `SG_AnimeVFX_Uber` (Premult Alpha; half `CoreColor` HDR, half `InkColor`) | `+15` | `12` strips × `16` pts | Parabolic trajectories arcing out and slamming back down (`Gravity = -18..-25`), width curve thick-at-head tapered-to-razor-tail. |
| **4. High-Velocity Speed Needles** | `Output Particle ShaderGraph Quad` | `T_VFX_ShapePack_A.G` (Velocity Scale `X:0.06, Y:1.8`) | `SG_AnimeVFX_Uber` (Additive) | `+25` | `32` | Ultra-fast radial white-hot sparks flying beyond the burst radius (`0.15–0.30s`). |

**Pro Anime Polish**:
- Variant sheets (`2x2` or `4x2` jagged shapes) MUST pick a **random fixed frame per particle** (`texIndex = floor(VFXRAND * 8)` in Initialize), NEVER animate sequentially across unrelated shapes.

---

## Archetype 6A: Hitstop Impact Starburst (Hitspark)

**Visual Signature**: Blinding circular core + crisp outer ring + **uneven, razor-sharp tapering radial spikes** blasting outward at dynamic asymmetric angles (`0.08–0.18s` total life).

| Layer # | VFX Graph Context | Mesh / Geometry | Shader & Blend | Sorting | Capacity | Motion & Timing |
| --- | --- | --- | --- | --- | --- | --- |
| **1. Core Flash & Expanding Ring** | `Output Particle ShaderGraph Quad` | `T_VFX_ShapePack_A.A` (Ring) + Soft Disc | `SG_AnimeVFX_Uber` (Additive, `HDR 3.5`) | `+25` | `2` | 1-frame pop to `1.0x`, 2-frame hitstop hold, sharp snap-shrink/fade in `0.08–0.12s`. |
| **2. Asymmetric Impact Spikes** | `Output Particle ShaderGraph Mesh` or `Quad` | `M_VFX_SpikeNeedle` / Stretched Quad (`Pivot = Base`) | `SG_AnimeVFX_Uber` (Additive + 1 dark ring behind on daylight) | `+30` | `14` | Spawned radially around hit point: **4–5 long hero beams** (wide base, huge length `2.5x–4x`, random uneven angles) + **8–10 short sharp micro-spikes** (`0.8x–1.4x`). Width pinches to zero as length stretches outward! |

---

## Archetype 6B: Conical Elemental Breath / Beam Stream + Wind Rings

**Visual Signature**: Flowing conical cel-shaded fire/energy stream erupting from caster's mouth/weapon with 3-band stepped toon fire eroding into chunky flame tongues, encircled by **crisp matte-white / light-grey expanding stylized air-pressure rings** and drifting bright embers.

| Layer # | VFX Graph Context | Mesh / Geometry | Shader & Blend | Sorting | Capacity | Motion & Timing |
| --- | --- | --- | --- | --- | --- | --- |
| **1. Conical Toon Stream Mesh** | `Output Particle ShaderGraph Mesh` | `M_VFX_BreathCone` (narrow origin → wide billowing front) | `SG_AnimeVFX_Uber` (Premult Alpha, `Cull Off`, 3-stop stepped ramp) | `+10` | `2` (inner hot + outer rim) | Fast longitudinal UV scroll (`v - t * 3.5`), vertex-shader flutter growing toward cone mouth, hard-stepped `smoothstep(0.03)` erosion carving chunky anime flame silhouettes at the leading edge. |
| **2. Stylized Air-Pressure Wind Rings** | `Output Particle ShaderGraph Mesh` | `M_VFX_WindRing` (segmented stylized torus/arc ribbon) | `SG_AnimeVFX_Uber` (Alpha / Premult, matte pale grey-white `(0.88, 0.90, 0.94)` with subtle rim shadow) | `+15` | `6` | Periodic spawn (`every 0.10–0.16s`) traveling down the stream axis, expanding smoothly (`0.4x → 2.4x`) while rotating slightly and eroding cleanly via angular wipe. Creates iconic graphic contrast against vivid fire! |
| **3. Billowing Front Cel Puffs & Sparks** | `Output Particle ShaderGraph Quad` | `T_VFX_ShapePack_A.B` + Embers | `SG_AnimeVFX_Uber` (Premult + Additive) | `+20` | `28` | Spawned at stream impact/tip; cel fire puffs erode into C-crescents while bright sparks trail along stream bounds. |
