# Shared passive architecture

The runtime and Character Creator Studio support the mechanics below. Kyo95 and Saisyu95 now have authored examples; other character assets still need their own settings.

## Architecture and timing

Use event rules for discrete changes (apply Ignite, add a reflection stack) and continuous rules for derived bonuses (current HP, missing HP, counter-based resistance). Damage calculations consume those contributions and synchronous `BeforeDamage` modifiers. Presentation consumes the committed hit events; animation callbacks never grant passive effects.

Studio rules use the current runtime automatically. The saved runtime version is an internal compatibility marker for older native passives; it is not a gameplay setting. When an editable legacy lifecycle rule is opened, Studio provides an upgrade action instead of exposing the version number.

New event rules use the current runtime automatically. Imported version-zero lifecycle rules can be upgraded in Studio with **Upgrade legacy event rule**; this avoids exposing an implementation version field and avoids creating a duplicate rule.

## Authoring settings

| Mechanic | Configuration |
| --- | --- |
| Kyo95: immediate DOT damage on the final hit | `DamageResolved`, `FinalHit`, actor `Self`, target `Enemies`, `CardOriginOnly=true`, normal input damage family, limit `RootActionTarget`, maximum activations `1`. Execute a `Damage` operation targeting `TriggerTarget`, with `DamageEffectRecipe.Family=DamageOverTime`, `Scaling=Attack`, `CoefficientBp=7000`. This is an immediate DOT-family packet, separate from applying a periodic status. |
| Kyo95: 20% ATK for an attack against Iori | `BeforeDamage`, actor `Self`, target `Enemies`, `CardOriginOnly=true`; condition `TargetFamilyIs`, subject `OperationTarget`, identity `family.iori`; command `IncreaseCurrentAttackPercent`, amount `2000`. All Iori variants qualify. Each recipient of an area attack is checked separately; no permanent ATK buff is granted. |
| Saisyu: low-HP action-end Ignite | `AfterAction`, actor `Any`, event target `Any`, limit `Battle`, maximum `1`. Condition `TargetHealthAtMost`, subject `Owner`, threshold `5000` (50% HP). Use `ApplyStatus` with standard `status.debuff.ignite`, 2 stacks for 3 turns. Set the operation's target query to `AllEnemies`, anchor `Owner`, filter `Enemies`: the recipients stay Saisyu's enemies even when an enemy caused the action event. Standard Ignite has no periodic damage packet. |
| Saisyu: damage increase while low HP | Continuous rule, scaling `Constant`, recipients `Self`, the same HP condition, modifier `AnyDamageDealt` / `PercentagePoints`. This switches off when HP recovers; it does not stack on each action. If the intended bonus should persist after activation instead, have the event rule grant an explicitly timed status. |
| Ryo: resistance after reflecting damage | `DamageResolved`, actor `Self`, target `Enemies`, `FilterDamageOrigin=true`, origin `Reflection`. Leave `CardOriginOnly=false` and `OwnTeamTurnOnly=false`: the enemy owns the triggering card and turn. Increment an owner counter with a cap; use an `OwnerCounter` continuous rule with the same key, recipients `Self`, modifier `Stat=Resistance`. A root-action limit of `1` grants once per reflected attack, regardless of its hit count. |
| Mary / Yamazaki: any stat based on remaining / missing HP | Continuous rule scaling `OwnerRemainingHealth` or `OwnerMissingHealth`. `HealthStepBp` defines HP per unit; each modifier is the bonus per unit. `WholeHealthSteps=false` includes partial units; `true` floors to completed units. `MaximumUnits` caps the units. Choose any `StatId`, stat bundle, or supported damage modifier; there is no character-specific stat list. |
| Mature: conditional guaranteed crit on ultimate | `BeforeDamage`, actor `Self`, `CardOriginOnly=true`, category filter `Ultimate`, desired roster condition (e.g. a living Vice family ally), command `GuaranteeCurrentCritical`, fixed amount left at its positive default. This guarantees each eligible hit independently of crit resistance. It is distinct from increasing Crit Chance by 100 percentage points. |
| Vice: ultimate damage against poisoned targets | Ultimate sequence → conditional hit command, timing `BeforeDamage`, condition `TargetHasStatusTag`, tag `status.poison`, command `IncreaseCurrentDamageDealtPercent`, amount `3000`. The saved C0–C5 ultimate owns the calculation; its former global passive listener is removed. |
| Vice: ignore Taunt with Mature | Ultimate → conditional targeting → `IgnoreTaunt`; condition `RosterCountAtLeast`, count `1`, allies, family `family.mature`, include reserve, exclude owner. Eligibility is checked during draft selection, AI planning and authoritative execution. See [AbilityOwnership.md](AbilityOwnership.md). |

The HP step, threshold, bonus, stack cap, presence, and roster requirement are authoring choices. The 70% DOT and 30% poison bonus above come from the requested mechanics. Other numbers in automated fixtures are test inputs, not balance recommendations.

For example, a **test input** of `HealthStepBp=1000`, modifier amount `200` percentage points, and 45% remaining HP gives `4.5 × 200 = 900 bp` (9 percentage points). With complete units selected, it gives `800 bp`. Use `PercentOfBase` for percentage growth of ATK/DEF/HP and `PercentagePoints` for substats.

## Fixes and boundaries

- Ultimate card identity is normalized to attack behavior when an older asset also saved `Ultimate` as its effect category. Shared six-hit choreography now reaches the normal damage and playback paths. Explicit Recovery, Buff, and Stance effect categories keep their behavior.
- Direct DOT recipes apply their coefficient in the exact damage calculation before the final floor. Periodic DOT ticks already carry their snapshot amount and use the neutral coefficient, so their existing calculation remains unchanged.
- On-damage DOT and Additional programs settle atomically in the final-hit window, including conditions, branches and resource costs. An explicit `AfterActionFollowUp` stays delayed. Root-action-target receipts prevent duplicate activations.
- Reflected contacts retain `DamageOrigin=Reflection` in passive facts, independently of damage family and element. Zero reflected damage does not grant a stack. Defeated owners do not receive living-owner bonuses.
- HP scaling uses a frozen pre-refresh HP ratio, before rebuilding contributions. Refresh replaces derived contributions, preserves HP percentage when maximum HP changes, and does not accumulate bonuses. Ratios use basis points. Conditions are evaluated from the pre-refresh combat state, so event- or hit-dependent predicates are rejected for continuous rules.
- Guaranteed crit bypasses crit resistance; explicit `CannotCrit` and families that cannot crit retain precedence. A guarantee does not override evasion or damage immunity.

## Validation

Run `pwsh -File Tests/CombatPresentation/Run.ps1 -PassiveArchitectureOnly` or the generated check project with `--passive-architecture`. The focused checks use in-memory definitions and cover final-hit DOT on area multi-hit attacks, DOT-family bonuses, action-end Ignite, HP conditions, continuous/complete/capped HP scaling, healing, snapshot roundtrips, reflection-origin stacks, six-hit ultimate events, guaranteed crit, poison per target, and validation boundaries.

In Unity, `FightingAllstar.EditorTools.CharacterCreatorStudio.StudioSaisyuPassiveChecks.Run()` also loads the saved Saisyu CharacterObject through the normal catalog builder and checks its Studio bundle against the runtime package. It resolves actual card actions for owner, teammate and enemy actors on either side, verifies the HP threshold and enemy recipients, and retries after snapshot reload to check the battle limit. It does not change a scene or player save.

The broader combat suite also reports a pre-existing failure: `MultiHitChecks` → `First-hit status ran late.` The same failure was reproduced with the pre-change shared core in an isolated temporary project. It is unrelated to these passive additions.

## Battle Lab playtest

After authoring your assets:

1. New-player/readability: use each skill once and inspect the log. Verify that six ultimate contacts, crit labels, Ignite application and reflected damage match the wording and visible hit timing. Hit numbers and impact audio should occur together.
2. Boundaries: cross the exact HP threshold, heal above it, reach full HP, reach one HP, and change maximum HP. Inspect effective stats: bonuses should recompute without stacking or drifting.
3. Stress/abuse: use multi-hit and area cards, repeat actions, reflect a multi-hit ultimate, kill a target on an early hit, and skip playback. Expect one authored DOT packet per contacted target and one reflection counter increment per attack, with the same final authority state when playback is skipped.
4. Skill: compare a poisoned target with a clean one, a team with Vice against one without Vice, and low HP against recovered HP. Bonuses must follow the selected conditions, so preparation and target selection matter.

The player-facing priorities are predictable activation conditions, visible final-hit timing, and matching damage/stat feedback. No damage values or animation timings were tuned by this architecture change.
