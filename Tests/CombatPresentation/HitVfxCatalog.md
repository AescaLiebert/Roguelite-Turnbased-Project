# Hit VFX Catalog

Physical contact uses the Basic Attack tier and starburst recipe 6A. The incoming combat event is the contact frame. The flash starts on contact. The spray continues after the main burst and the pool retires each instance after 360 ms. The richest case is twelve pooled bursts with three simultaneous recipients per strike.

| Source | Normal / alternate or heavy | Approximate radius |
| --- | --- | --- |
| General | Gold needle burst / orange cross flare | 0.85 / 1.12 m |
| Tekken | Violet electric fork / vermilion launcher | 1.05 / 1.22 m |
| Soul Calibur | Curved silver sword cut | 1.12 m |
| Blocked, any source | Blue shield and short glints | 0.55 m |

The attacker’s combat franchise controls the style. Blocks take priority. VFX Graph supplies the pinpoint flare, a short swirl and glints. The mesh uses five color samples across each stroke for feathered edges, and the pressure front bends in depth. Shuriken emits a three-dimensional spray. All six presets use the same layers with distinct direction, width and reach.

| Layer | Motion after contact |
| --- | --- |
| Pressure wave | A twisted, broken ring spreads for 240 ms. |
| Glow gradient | A second inner ring swells and clears by 157 ms. |
| Highlight | The graph and a broad, soft flash peak first. The soft flash lasts 124 ms. |
| Rays | Shafts open outward then recede over 146 ms. |
| Hit sparks | Staggered, pointed fragments detach and thin over 185 ms. |
| Spray | Shuriken particles travel in depth with gravity for up to 345 ms. |
| Air distortion | A refractive half dome leads the ring for 190 ms. |

Refraction requests URP scene color on the base camera while any participating dome is active. Mobile cameras retain their existing scene color budget, so distortion appears there only when opaque texture is already available. The other layers work without a camera color copy. The mesh and Shuriken provide the fallback on devices without compute shaders.

Review on both light and dark backdrops at 60 fps. The first two frames should identify the contact point, a shield should stay smaller than the weakest strike, and no particles should survive the tail. Lower scale or the number of fragments if simultaneous hits obscure the damage text. In battle, check a mixed team against the same target, rapid hits, blocked criticals, an immune target, a multi-target finisher, skip and replay. Expect one sound per contact batch, no extra gameplay delay, and a silent clear on skip.

## Unity review

The catalog lives in `Assets/Project/Resources/HitVfxCatalog.asset`. Edit color, size and fragment count there. **Tools → Fighting Allstar → VFX → Rebuild Hit Burst Prefab** refreshes the mesh, spray and air materials and keeps the current catalog presets. The menu command **Tools → Fighting Allstar → VFX → Build Hit VFX Catalog** resets the prefab, catalog presets, graph and library defaults. Use it only when regenerating these assets.

Run **Fighting Allstar → Validation → Hit VFX Visuals Only** for an independent capture, or **Hit VFX Catalog** for both audio and visual checks in Play Mode on a compute-capable machine. The checker exercises normal hits, criticals, combo finishes and blocks. It reuses a burst after testing its CPU fallback, advances the graph and Shuriken at 60 Hz, checks for live particles, batching and retirement, and compares the grid with and without refraction at frame five. It checks that the camera returns to the original opaque texture setting. It saves the frame sequence, seven-sample contact sheet and counts under `Logs/HitVfx` and the peak comparison in `Artifacts/CombatPresentation/HitCatalog.png`.

## Sound

The SFX library routes clips by series and hit reaction. The shared fallback library uses Smack and Breaker. The Team CC comparison plays the draw cue as the panels enter and Versus at the score lock. The late game warning and subsequent escalation use different recordings. The ultimate cut-in fires the Ultimate clip once and the attack windup uses Stance. Battle audio is imported from `Resources/Audio/Battle` and the summon, shield and head status audio folders.

The preview reel plays Smack, Breaker, Arc, Drive, Steel, Guard, Versus, Warning, Escalation, Ultimate and Finish, in order. The assets use original Sound-generated effects with trimming, level matching and layered edits. The reference videos guided timing and sound design.
