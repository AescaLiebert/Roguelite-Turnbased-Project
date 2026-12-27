# Crystallize inspection and shield VFX plan

Status: implemented following approval. The inspection below records the previous behavior. See [implementation and verification](Implementation.md) and [motion preview](shield-lifecycle.mp4) for the shipped changes.

## Implemented behavior

Crystallize now commits once after the action's owned damage effects and deferred After Action damage finish. Its grant is `floor(final resolved damage to Crystallize-triggering enemies × 30%)`, accumulated up to effective source Max HP. AoE damage to enemies without a qualifying aura is excluded. Two-turn duration and shield-efficiency absorption remain intact.

The gold visual uses a spherical Blender shell with equal XYZ dimensions and uniform runtime scaling, sized to cover the whole body. This incorporates the request to use a round shape instead of an oval. It includes entry, idle, hit, refresh, dissolve expiry and crystal-scatter break, a shared visual profile, original audio cues and pooling.

## Previous runtime formula (inspection before implementation)

For each qualifying Crystallize contact:

```text
D = actual enemy HP lost + enemy shield points spent
grant = floor(D × 3000 / 10000)
new Crystallize capacity = min(remaining Crystallize capacity + grant,
                              Geo actor's current effective Max HP)
```

The shield goes to the Geo damage source. It is a general barrier with a nominal two-turn duration; another grant accumulates capacity and refreshes the duration rather than adding two more turns. The applying owner's current turn end is skipped when applicable.

Trigger: incoming Geo normal damage against an existing Pyro, Hydro, Electro, or Cryo aura, with elemental reactions enabled for the source team. The default reaction preserves the aura. Separate qualifying AoE recipients can each contribute capacity.

Shield efficiency affects damage absorption after grant:

```text
effective absorption capacity = floor(shield points × shield efficiency)
neutral efficiency = 1.0
Noelle's +50% aura = 1.5
```

Thus 1,000 actual HP damage grants 300 shield points, absorbing 300 incoming damage normally or 450 with Noelle's aura. The aura does not change the displayed 300-point grant.

### Why it can be small

1. **The primary multi-hit card path uses only the first qualifying hit per enemy.** `Elemental.Applications` records the target after that contact, preventing later slices from creating another reaction contact. Damage is split into hit slices before this HP/shield loss is recorded. This is not a sum of the action's damage. Noelle's saved Skill 1 has six hits; while Geo-infused, an evenly split 6,000-HP-damage action yields a 300-point shield from its first 1,000-damage hit. Ningguang's saved Skill 1 has two hits. Extra sequence/passive packets have their own contact path and can produce additional grants; the first-hit restriction describes primary card hits.
2. **Actual loss is used.** Defense, resistance, reductions and damage allocation happen first. Overkill beyond remaining enemy HP does not contribute.
3. **Shield points spent are used, not damage absorbed.** An enemy shield with increased efficiency can absorb more damage than the points it loses; the formula counts the points lost.
4. **Shared construct absorption does not contribute to this basis.** A hit absorbed entirely by a construct can produce no Crystallize capacity.
5. **The Max HP value is a ceiling, not a minimum grant.** Reaching that ceiling requires enough accumulated qualifying damage.

The recipe's internal `BarrierSourceStat = Attack` label is misleading here: the reaction supplies `D` as its attack snapshot, and the generic barrier calculation takes 30% of that snapshot. It does not directly take 30% of the character's ATK. These reaction values currently come from shared C# definitions, rather than a Studio-authored reaction asset. If gameplay tuning is requested later, an explicit damage-based barrier source would make the configuration clearer before adjusting the coefficient.

Sources:

- [Reaction damage basis](</E:/Program Files/Unity/RogueliteTurnbasedProject/Shared/FightingAllstar.Core/Combat/BattleEngine.ReactionOutputs.cs:37>)
- [Crystallize recipe: coefficient, accumulation, cap and duration](</E:/Program Files/Unity/RogueliteTurnbasedProject/Shared/FightingAllstar.Core/Content/GenshinStatusRecipes.cs:36>)
- [First primary contact per target](</E:/Program Files/Unity/RogueliteTurnbasedProject/Shared/FightingAllstar.Core/Combat/BattleEngine.cs:712>)
- [Completed formula is split into hits](</E:/Program Files/Unity/RogueliteTurnbasedProject/Shared/FightingAllstar.Core/Combat/DamageResolver.cs:140>)
- [Capacity accumulation and cap](</E:/Program Files/Unity/RogueliteTurnbasedProject/Shared/FightingAllstar.Core/Combat/BattleEngine.cs:1736>)
- [Shield efficiency allocation](</E:/Program Files/Unity/RogueliteTurnbasedProject/Shared/FightingAllstar.Core/Combat/DamageResolver.cs:154>)

## Reference observations

Reference: `E:/Drive_E_Download/ScreenRecording_10-23-2569 02-07-28_1 (2).mov`, approximately 8.95 seconds, 692 × 480.

![Reference sequence](</E:/Program Files/Unity/RogueliteTurnbasedProject/Artifacts/CrystallizePlan/reference-contact-sheet.jpg>)

- The opening cast includes a bright gold/white bloom, arcing energy and fragments. The shield settles into a much quieter persistent effect.
- Its silhouette surrounds the body: a translucent angular shell, tall diamond-like gold facets, fine luminous edges and sparse sparkles. The character remains clearly visible.
- The plates shimmer with subtle motion as Noelle moves. This is visibly different from the project's current cyan front-facing shield.
- The shield is still active at the final frame. The reference establishes entry and sustained appearance; natural expiry and depletion animations below are proposed additions.

## Proposed visual lifecycle

Assumption: use the reference's gold Geo palette for Crystallize on every recipient. Visual shape scales to fighter bounds; it is not tied to Noelle's model or animation.

All durations below are **starting values**, to be adjusted using the readability checks below. They describe visual animation time, not gameplay shield duration.

| State | Visual and audio response | Starting timing |
| --- | --- | --- |
| Entry | Brief warm flash; angular edges sweep around the body; crystal facets form into an enclosing shell. Short crystalline chime. | 0.45 s |
| Active | Low-opacity gold shell, bright facet rims, restrained shimmer and sparse drifting motes. Preserve the face and attack silhouette. | Follows actual capacity/lifetime |
| Hit | Brief directional rim/plate flash with a small ripple and restrained tick sound. Existing shell stays continuous. | 0.12 s |
| Refresh | One gentle gold pulse as capacity increases. Combine grants from one action into one feedback pulse. | 0.18 s |
| Natural expiry | Edges dim; facets dissolve into drifting gold particles; soft fading tone. | 0.35 s |
| Depleted/broken | Sharp crack flash; facets separate outward and fade; short crystal-break sound. | 0.25 s |
| Death, reserve, scene cleanup | Cancel safely and release visuals. Cinematic suppression hides the effect and restores the active state without replaying entry. | Immediate state synchronization |

## Implementation sequence

1. **Author reusable assets in Blender.** Blender 5.1 is installed. Build a low-poly enclosing shell, separate angular plates, and a small shard mesh. Use UVs/vertex colors for edge masks and staggered facet reveal. Keep the editable `.blend` source outside Unity's `Assets` folder and export runtime meshes to the project. No character skeleton or baked combat duration is needed.
2. **Build the Unity URP material and prefab.** Use transparent surfaces, luminous facet edges, a controlled Fresnel rim, reveal/dissolve masks, and lightweight pooled particles. Unity controls entry/exit curves and impact pulses so the shield can refresh, break, pause, or end at any time. Keep brightness readable without depending on heavy bloom.
3. **Add a shared shield visual profile.** Extend the existing status visual registry with a profile for barrier presentation: prefab/material references, tint, opacity, bounds scaling, curves, animation times, particles and audio cues. Assign a Crystallize profile through status data. The same controller can present other shield recipes with other profiles.
4. **Connect presentation to authoritative status state.** Use status application/removal, shield changes, replay snapshots and the relevant instance's `ShieldRemaining`. Spawn on transition to active Crystallize capacity; pulse on actual capacity increases; choose expiry or break exit from the removal cause. A generic shield remaining after Crystallize expires must not keep the gold shell alive. Granting an AoE reaction must not restart the full entry once per enemy. Keep one activation dispatch path to prevent duplicate playback.
5. **Fit it into existing presentation.** Integrate with `BattleStagePresenter` status synchronization, current shield hit/break feedback, actor bounds, cinematic hiding, death/reserve cleanup, pooling and replay. Crystallize receives its own profile rather than inheriting the current cyan front-shield appearance.
6. **Review an isolated preview, then the actual battle.** Provide entry → idle → hit → refresh → expiry and a separate break demonstration before final tuning. Review from both the planning camera and attack camera.

Proposed assets: Blender source; exported shell/plate/shard meshes; URP shield shader and materials; pooled shield prefab; shared visual profile; status registry assignment; preview scene or preview tool; replay/lifecycle coverage.

## Acceptance and tuning

- At the planning camera, the viewer can distinguish shield entry, absorption, refresh, expiry and break without reading debug text. If they cannot, adjust edge brightness and silhouette before adding more particles.
- Faces, weapons, health bars and hit numbers remain legible during ordinary attacks and full-team simultaneous effects. If obscured, reduce surface opacity and bloom first.
- A six-hit attack does not restart entry six times. Several grants from an AoE become one coherent refresh pulse. If noisy, combine feedback by action while preserving every authoritative shield update.
- Validate Crystallize alone, Crystallize plus Noelle's shield, partial depletion, full depletion, refresh at the cap, expiry while another shield survives, death, reserve transitions, replay seek/reconstruction and cinematic suppression. No orphaned shell or particle object remains.
- Test different fighter sizes and both sides of the formation. Check transparent sorting and ground clipping from moving cameras.
- Entry should be clear before the next relevant impact. If too slow, shorten assembly; if unreadable, strengthen the early silhouette rather than delaying combat.
- Break should read more sharply than expiry. If they look identical, change the shard direction and audio envelope before extending their durations.

The gameplay inspection and the visual plan are independently reviewable: the first-hit damage basis is the main balance behavior to decide on before increasing the 30% coefficient.
