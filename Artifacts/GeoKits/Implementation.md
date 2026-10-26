# Geo kits and shared authoring systems

The saved Ningguang and Noelle five-asset packages use generic runtime definitions. Runtime combat contains no character-ID branches for these mechanics. `GenshinGeoKits` is an explicit content migration, also used by the roster builder. It is not invoked when a fighter acts.

## Configured rules

- Jade Screen: team-front Geo construct, shared capacity based on 20% owner Max HP. Its capacity is shield-like: protected allies’ current shield efficiency applies. Natural expiry and capacity depletion grant the authored +12% Geo damage status for two turns to living active Geo allies. Replacement, owner defeat, and battle cleanup do not grant it.
- Star Jade: allied Geo actions grant one layer per enemy hit after the action. Repeated hits and extra damage packets against the same enemy count once; a multi-hit AoE hitting three enemies grants three layers, and a multi-hit single-target attack grants one. Each layer grants Ningguang +3% Geo damage, capped at ten. The recipient is explicitly the passive owner. The saved Studio graph uses the same policy as the native kit.
- Ningguang Skill 2 and Ultimate: `base coefficient × [1 + (snapshot layers × 40% × (1 + explicit DOT Dealt))]`. DOT Dealt scales the stack multiplier above its baseline, so 0% DOT still grants 40% per layer. The first hit snapshots after Before Action grants. All remaining layers, including newly gained layers, are consumed after the action. Ultimate grants ten layers before damage at every tier.
- Noelle: active-field aura grants active allies +50% shield efficiency. A damaged living ally at or below 40% HP grants the 300% source-DEF team barrier once per battle. Contact timing lets it protect subsequent hits in the same combo.
- Noelle’s shielded attacks heal each active ally once per resolved target by `10% damage dealt + 25% current source DEF`, as one recovery event. Shared shield constructs also qualify as protection.
- Noelle Skill 2: two-turn taunt stance with team shields as owned children, using 600% source DEF. Breaking, expiring, replacing, or losing the parent removes linked shields. Recasting replaces capacity rather than duplicating it.
- Noelle Skill 2 then deals one Geo normal-damage packet to every enemy: rank 1/2/3 uses 100/200/300% DEF, as requested. This is an After Action operation, after shields are active. It fires once per cast, triggers ordinary elemental reactions, grants allied Star Jade, heals while shielded, and can defeat enemies. It is not a periodic status.
- Execution Girl: applied before Ultimate damage; grants flat ATK equal to 100% of Noelle's DEF captured at cast, infuses owned damage into Geo, and grants +20% Geo damage for its authored lifetime.

## Studio locations

| Mechanic | Location |
| --- | --- |
| Jade Screen | Passive → opening Jade Screen mechanic → DO → Summon / Geo Construct |
| Construct capacity and shield behavior | Absorption & shields |
| Expiry/break reward | Removal reward → removal causes, recipients and status |
| Star Jade +3% Geo | Passive → Star Jade → DO → inline status → Stat & damage modifiers → Elemental modifiers |
| Allied Geo hit policy | Passive mechanic → WHO → allied actor and required Geo element; Damage timing = After Action; maximum activations = 1 per Root Action Target |
| Stack formula and consumption | Skill 2 / Ultimate damage action → Owner stacks · damage & consumption |
| Noelle shield efficiency | Passive aura → Stat modifier → Shield Efficiency |
| Emergency barrier | Passive → low health barrier → IF and DO → inline status → Barrier |
| Shielded healing | Passive → shielded healing (supported event rule) → IF owner has shield; DO → Damage dealt healed (%) and Added source stat (%) |
| Team child shields | Skill 2 → root stance → Stance children → recipients and child shield |
| Stance entry AoE | Skill 2 → After Action → entry Geo damage packet; edit target, element, scaling and coefficient |
| Execution Girl | Ultimate → Before Action status → snapshot-based DEF-to-ATK stat modifier, damage infusion and elemental modifiers |

Inline passive statuses and ability statuses use the same full status editor. New fields are cloned and serialized through the shared model. New enum entries are appended to preserve existing numeric IDs.

## Verification

- Focused backend: 196 assertions, including embedded Studio graph reopening, supported editable healing/barrier rules, edited healing publication, after-action per-enemy layers across repeated hits and different damage families, queue serialization/isolation, arithmetic, Ultimate ordering, efficiency/overflow, expiry filtering, HP crossings between combo hits, combined healing, stance break/recast, infusion expiry, Crystallize, replay parity, all stance-entry coefficients and lethal outcomes.
- Reusable summon runtime suite: 349 assertions pass.
- Shared Character Creator Studio regression suite passes.
- Unity-facing shared Core Release build succeeds with zero warnings and zero errors.
- Prior live Studio baseline: 21 checks passed through attached Unity Toolkit controls; evidence is retained in `studio-ui-evidence.json`. The live check has been extended with the corrected Star Jade policy, editable healing widgets, and DEF-to-ATK control. These added live widget checks were not rerun for this follow-up because the background Editor did not reload; the current shared import/edit/compile checks pass.

Studio's target-query validator now accepts a missing optional filter, matching runtime selection. The selector editor exposes an optional filter toggle. This removes the compatibility fallback for Noelle's owner-relative all-ally healing and barrier. The saved legacy barrier graph is upgraded to Damage Resolved / On Contact with living-ally targeting, so reopening and saving cannot restore its earlier calculation-time workaround.

The broad legacy summon harness currently also reads Fischl/Xiangling packages and stops at its saved-package summon expectation; the elemental expansion harness stops at its Swirl expectation after its first 282 aura checks. Those broader failures are not reported as passing.

## Playtest

Use Noelle and Ningguang together against three enemies. Cast Noelle’s stance and confirm one damage number per enemy, three Star Jade, shields first, and team recovery. Pass turns to confirm the AoE does not repeat. Recast and confirm one new AoE without duplicated shield capacity. Break Noelle’s stance and verify all linked shields disappear. Let Jade Screen expire and inspect Geo-only recipients. Use Ningguang Skill 2 at known layer/DOT values; use Ultimate to verify the ten-layer grant precedes damage and consumption follows it. Use Execution Girl and confirm Geo damage and Crystallize, then confirm infusion ends with the status.

The existing combat events feed damage text, HP/shield displays, status icons and normal presentation/audio. Dedicated new stance-entry animation/VFX is not authored here.
