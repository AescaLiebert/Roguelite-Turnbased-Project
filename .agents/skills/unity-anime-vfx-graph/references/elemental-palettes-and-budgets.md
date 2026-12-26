# Fighting Allstar Elemental Palettes, Budgets & Critique Rubric

## 1. Canonical 8-Element HDR + Dark Ink Contrast Palettes

Every element in `FightingAllstar.Core.Content.ElementId` uses a locked **4-color harmony** so elemental reads are instant in 3v3/4v4 turn-based combat on both bright daylight (`TeyvatGrassland`) and dark (`OsakaNight`) stages.

> **HDR Calibration Note**: Values below target **URP HDR (`m_SupportsHDR: 1`)** with subtle daylight Bloom (`threshold 1.4`). If viewing in Gamma vs Linear color space, verify peak `CoreColor` reads as crisp white-tinted (not clipped flat white box) and adjust `Intensity` (`0.75x–1.25x`) globally via `AnimeVfxController`.

| Element (`ElementId`) | `CoreColor` (HDR Peak) | `MidColor` (Primary Body) | `RimColor` (Deep Silhouette) | `InkColor` (Contrast Stroke) | Signature Shape Motif |
| --- | --- | --- | --- | --- | --- |
| **Pyro** | `(2.40, 2.05, 0.85)` White-Gold | `(1.55, 0.52, 0.06)` Blazing Orange | `(0.95, 0.09, 0.02)` Deep Crimson | `(0.07, 0.015, 0.01)` Char Soot | Jagged licking flame tongues, C-crescent puffs, fiery whips |
| **Hydro** | `(1.85, 2.35, 2.60)` White-Cyan | `(0.14, 0.92, 1.55)` Electric Hydro | `(0.03, 0.16, 0.72)` Deep Sapphire | `(0.01, 0.04, 0.14)` Abyss Navy | Flowing ribbons, caustic blades, splash rings, droplets |
| **Electro** | `(2.35, 1.85, 2.75)` White-Violet | `(0.85, 0.24, 1.75)` Neon Amethyst | `(0.34, 0.04, 0.82)` Deep Indigo | `(0.04, 0.01, 0.09)` Void Purple | Sharp zigzag lightning forks, snapping X-slashes, crackling needles |
| **Cryo** | `(2.10, 2.45, 2.65)` Frost White | `(0.48, 1.18, 1.55)` Glacial Cyan | `(0.12, 0.42, 0.92)` Ice Cobalt | `(0.03, 0.08, 0.18)` Deep Frost | Faceted 6-point crystals, sharp shards, biting cold wind rings |
| **Dendro** | `(2.15, 2.55, 1.15)` Sunlit Lime | `(0.42, 1.38, 0.24)` Emerald Leaf | `(0.07, 0.52, 0.14)` Forest Viridian | `(0.02, 0.09, 0.03)` Thorn Dark | Botanical spirals, sharp leaf blades, glowing spores, rune rings |
| **Anemo** | `(2.05, 2.55, 2.25)` Mint White | `(0.26, 1.42, 1.12)` Seafoam Teal | `(0.05, 0.62, 0.58)` Deep Jade | `(0.02, 0.10, 0.11)` Storm Slate | Sweeping air-pressure wind rings, spiral cyclones, razor gust arcs |
| **Geo** | `(2.50, 2.25, 1.20)` Molten Gold | `(1.45, 0.92, 0.14)` Amber Ochre | `(0.68, 0.34, 0.04)` Bronze Umber | `(0.09, 0.05, 0.015)` Obsidian Rock | Angular geometric shockwaves, gold fractures, heavy dust plumes |
| **None (Physical / Crimson Fury)** | `(2.50, 2.35, 2.25)` Pure White | `(1.35, 0.18, 0.28)` Crimson / Steel | `(0.62, 0.05, 0.14)` Blood / Iron | `(0.04, 0.02, 0.03)` Pure Sumi Ink | Crisp anime speed-lines, white-hot cross-slashes, black ink arcs |

---

## 2. Elemental Reaction Visual Signatures (`ElementalReactionId`)

Reactions trigger layered **compound bursts** on top of the incoming hit (`VfxTier = Reaction`):

| Reaction | Dominant Visual Layering |
| --- | --- |
| **Overload** | High-impact **Archetype 4** Pyro+Electro explosion: magenta-orange shockwave disc + jagged violet lightning needles + dark soot puff. |
| **Vaporize / ReverseVaporize** | Blazing Pyro flash + billowing crisp cel-white steam rings (`M_VFX_WindRing` + `SG_AnimeVFX_CelSmoke`). |
| **Melt / ReverseMelt** | Intense golden-amber thermal flash + shattering translucent ice shards + rising heat wave. |
| **Superconduct** | Sharp Cryo-Electro radial starburst + indigo frost cracks on floor + rapid violet crackle needles. |
| **ElectroCharged** | Continuous arcing `ParticleStrip` violet lightning chains jumping between hydro-wet target + blue splash sparks. |
| **Swirl** | Instant **Archetype 1** mini-cyclone in Anemo teal tinted by the absorbed element's `MidColor` + crisp outer wind rings. |
| **Freeze / Shatter** | Freeze: crystalline cel ice shell + frosty wind rings. Shatter: violent outward burst of angular ice shards + white hitstop starburst. |
| **Burning** | Tight **Archetype 3** rising cel-shaded amber/crimson flame tongues clinging to target silhouette + soot embers. |
| **Crystallize** | Golden Geo shock-ring + flying faceted elemental crystal shards coalescing into a faceted shield orb. |

---

## 3. `VfxTier` Readability Ladder & Performance Budgets

Every VFX prefab must declare its `VfxTier` and stay inside both its **readability slot** and **performance ceiling**:

| `VfxTier` | Gameplay Role | Max Duration (+ Tail) | Peak HDR Core | PC (`MapStandardURP`) Max Particles / Draw Calls | Mobile (`MapMobileURP`) Max Particles / Draw Calls |
| --- | --- | --- | --- | --- | --- |
| **T0: Status / Idle Aura** | Persistent buffs, debuffs, ready auras | Loop (exit ≤ `0.35s`) | `1.3–1.8` | `≤ 40` / `≤ 3` DC | `≤ 18` / `≤ 2` DC |
| **T1: Basic Attack / Hitspark** | Normal slashes, hits, small projectiles | `0.18–0.35s` (tail `≤ 0.25s`) | `1.8–2.4` | `≤ 60` / `≤ 4` DC | `≤ 25` / `≤ 2` DC |
| **T2: Skill Card (Rank 1–3)** | Active skills, AoE rings, summons | `0.40–0.90s` (tail `≤ 0.40s`) | `2.2–2.8` | `≤ 140` / `≤ 6` DC | `≤ 50` / `≤ 3` DC |
| **T3: Elemental Reaction** | Overload, Swirl, Shatter, etc. | `0.35–0.70s` (tail `≤ 0.35s`) | `2.4–3.0` | `≤ 120` / `≤ 5` DC | `≤ 45` / `≤ 3` DC |
| **T4: Ultimate / Boss Burst** | Cinematic ultimates, full-field impacts | `0.80–2.20s` (tail `≤ 0.45s`) | `2.8–3.8` | `≤ 320` / `≤ 10` DC | `≤ 90` / `≤ 5` DC |

### Global Performance Rules (Unity 6.7 / VFX Graph 17.7)
- **Instancing**: `VFXManager.GetBatchedEffectInfo(asset).unbatchedInstanceCount` MUST equal `0` for all combat skills and hitsparks.
- **Capacity Discipline**: Set each Initialize Context `Capacity` to `ceil(peakAlive * 1.15)` (e.g., `4` for a 3-mesh slash, NOT `1000`). Buffer memory = `Capacity × Stored Attributes`.
- **Overdraw Discipline**: Prefer **1 deformed mesh** over 20 stacked transparent quads. Keep peak full-screen equivalents (FSE) under `0.55` for T1–T2 and under `1.20` for T4 Ultimates.
- **Sorting Cost**: Set `Sort = Off` on all Additive outputs and single-mesh outputs; keep `Sort = On` only on overlapping Alpha/Premultiplied cel smoke or layered puffs.
- **Mobile Cut Order** (when scaling `MapStandardURP` → `MapMobileURP`):
  1. Disable `SG_AnimeVFX_Distortion` dome first (avoids Opaque Texture pass).
  2. Cut secondary micro-sparks / debris count by `50%`.
  3. Halve strip segment density and cap texture `Max Size = 256`.
  4. **NEVER** cut the primary silhouette mesh or dark ink contrast stroke — those carry gameplay readability.

---

## 4. Self-Critique Rubric (Mandatory Before Sign-Off)

Open the rendered Dual-Backdrop Contact Sheet (Bright Daylight + Dark Stage) and grade every criterion PASS/FAIL:

### A. Gameplay & Readability
- [ ] **Boundary Match**: Primary silhouette matches gameplay `Radius` within `0.90x–1.15x`.
- [ ] **Tier Discipline**: Effect brightness & coverage stay strictly below higher tiers (Basic never outshines Ultimate).
- [ ] **Slot Safety**: Persistent auras/summons do not bury the character's face/torso or collide awkwardly with adjacent battle slots.
- [ ] **Clean Exit**: `0` visible particles remaining after `Duration + 0.45s`; zero abrupt pop-out.

### B. Anime / Toon Craft
- [ ] **Crisp Cel Silhouette**: Edges are sharp, graphic, and directional (no blurry Gaussian smoke blobs where anime tongues/arcs belong).
- [ ] **Daylight Contrast**: Dark ink contrast layer / deep saturated rim makes the effect pop unmistakably against bright `TeyvatGrassland` grass and sky.
- [ ] **Night Balance**: On dark `OsakaNight` backdrop, HDR core does not clip into an unreadable solid white blob and shows zero dirty alpha-box edges.
- [ ] **Sakuga Timing**: Contact sheet clearly shows Anticipation/Snap → Hitstop Peak → Fast Asymmetric Dissolve (zero mechanical linear ramps).
- [ ] **Layer Hierarchy**: Distinct roles (Ground Anchor / Dark Ink / Main Body / Blazing Core / Star Flare & Speed Needles) with zero z-fighting or sorting flicker.

### C. Unity 6.7 Technical Hygiene
- [ ] **Standard Tooling**: Uses `SG_AnimeVFX_Uber` / `SG_AnimeVFX_CelSmoke` / `SG_AnimeVFX_Distortion` and standard packed textures/meshes.
- [ ] **Shader & Import Audit**: `0` shader compile errors; all noise/mask textures have `sRGB = OFF`; no magenta frames; no Built-in legacy shaders.
- [ ] **VFX Graph Hygiene**: `unbatchedInstanceCount == 0`; explicit tight `Capacity`; explicit `Bounds` tested for culling; cached `PropertyToID` C# driver.
