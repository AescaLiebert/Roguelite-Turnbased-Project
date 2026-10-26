# Newest-first taunt

Taunts resolve as a stack: the latest accepted application or refresh on a living active fighter wins. When that taunt expires, is removed, loses its parent stance, or its fighter dies/leaves the active formation, the previous remaining taunt wins. Hits do not consume priority. Existing costs, clocks, stack policies, AoE scopes, and ability-owned Ignore Taunt rules remain in effect. Rejected/ignored applications do not move priority.

The existing status application event order is cloned and serialized with statuses. Both authoritative targeting and public projections identify one active taunt per team. AI, queued targeting, elemental/spread forecasts, and visible reticles use that decision. A tied legacy application order falls back deterministically to formation order.

During the local player's planning phase, only the highest-priority enemy taunter gets the red version of the current target circle. Allied taunters never get a reticle. Waiting taunters retain their normal status icons. Both normal and taunt reticles anchor to the visible model's middle center. All reticles are hidden during enemy planning, card execution, status resolution, summons, turn changes, opening sequences, completion, and pending commits. The blue circle marks the player's chosen fallback, even while taunt redirects attacks; it is hidden only when the red circle already marks the same enemy.

Each queued action keeps the chosen enemy target. Actual execution rechecks taunt immediately before each action: an active taunt wins, followed by any older eligible taunt, then the chosen target when no taunt remains. Taunt removal, stance cancellation, or defeat therefore does not erase the player's selection. Ignore Taunt abilities still use their eligibility rules at execution.

Starting value: the red circle is 1.75 times the normal circle size (75% larger), adjustable via `TargetReticle.tauntSizeMultiplier` in the Inspector. Check that it encloses the character clearly at the normal battle camera distance without covering nearby status icons; decrease the multiplier if it overlaps HUD information, increase it if the active taunter is still hard to spot. The ordinary target circle retains its existing size.

## Design checks

- Clarity: the enemy's red circle marks forced targeting; the blue circle keeps the player's selected fallback visible. Allied taunts use their status icons.
- Response: the player's latest accepted taunt takes priority immediately when its event is displayed.
- Motivation: cast order chooses who absorbs incoming attacks; no balance values change.
- Satisfaction and fit: reuse the current circle, breathing/pop motion, and existing ability/status feedback.
- Entry: accepted taunt application or refresh. Exit: expiration, removal, stance cancellation, defeat, reserve, or battle end. Interruption: newer accepted taunt suspends priority without removing older statuses. Chaining: fallback to the newest eligible remaining status.

## Automated checks

Run `pwsh -NoProfile -File Tests/CombatPresentation/RunTauntPriorityChecks.ps1`.

Covers three taunts in one turn in non-formation order; refresh; ignored reapplication; removal; expiry; reserves; zero health; child stances and parent refresh/removal; stun cancellation; AI; draft legality; serialization; public projection; spread forecast; death between queued attacks; playback; and existing conditional Ignore Taunt ownership rules.

In Unity Edit mode, run `Tools > Fighting Allstar > Checks > Taunt Priority Presentation` for controller/reticle assertions covering model centers and planning-only visibility, and an isolated render saved to `Artifacts/TauntPriority/ActiveTauntPresentation.png`. It uses a preview scene and does not replace the open scene.

## Playtest script

1. New player/readability: give enemies taunt in positions 3, 1, then 2. Only enemy position 2 gets a red circle during player planning. Allied taunts must not create a circle.
2. Skill: end position 2's taunt, then position 1's. The red circle and enemy targeting must fall back to positions 1, then 3.
3. Stress: refresh an older taunt repeatedly; remove its parent stance or stun it; kill the newest taunter between attacks. The next eligible enemy taunt must take priority; if none remains, the next queued action must use its chosen fallback.
4. Intent: click enemy position 1 while position 2 taunts. Keep the blue circle at 1 and red at 2. Queue a taunt-removing attack then another attack: the first must hit 2 and the next must hit 1. An eligible Ignore Taunt ultimate may choose freely. AoE still hits its normal scope.
5. Visual: confirm the red circle is 75% larger than the current blue circle while retaining its shape, highlights, breathing and pop; check both teams, camera motion, and battle completion.
