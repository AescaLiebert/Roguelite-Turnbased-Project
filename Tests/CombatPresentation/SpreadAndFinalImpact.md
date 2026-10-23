# Spread and final impact

Implemented 2026-10-23 from the approved [design](../../ArtDirection/Combat/SpreadAndFinalImpactDesign.md).

## Authoring

In Character Creator Studio, select the primary damage action and enable **Spread**. Choose **Normal** or **Final**, then enter its percentage. Counter damage has the same controls inside its stance counter action. Ordinary Unity inspectors show the Spread settings on the runtime effect too.

The default percentage is zero, which disables delivery. Existing skills do not acquire Spread automatically. Ratios are stored in basis points; 10000 means 100%. The percentage below is an authoring example, not a balance recommendation:

```csharp
effect.Spread = new SpreadDefinition {
    Timing = SpreadTiming.Final,
    RatioBp = 5000
};
```

Player descriptions stay short and include the authored damage type:

> Spread 50% Pyro damage to surrounding enemies.

Non-elemental actions use their family label, such as normal, additional, true, or DOT. No timing, per-hit rules, or exclusions are appended to the Spread clause. Authored/custom prose also receives the short clause when necessary. Timing and accounting details remain in authoring controls and this document.

Normal Spread delivers after each direct hit. Additional damage is excluded unless its explicit authoring option is enabled. Final Spread includes direct and on-attack additional damage and delivers once on the last hit. Spread inherits the action's element for damage feedback and defensive interception context; its transferred amount never reruns the originating offensive formula.

## Resolution and presentation

All direct recipients finish each hit before local splash. Elemental aura selection and consumption remain on contact. Shatter, Overload, Superconduct, Electro-Charged, and Burning outputs wait for the action's final impact. Shatter still removes an existing Freeze shell immediately; its extra damage waits. Melt/Vaporize amplification, Swirl/Crystallize timing, persistent reaction coefficients/durations, and deferred Freeze retain their established rules.

At final impact the core resolves eligible additional damage, seals the per-origin totals, delivers Final Spread, and drains queued elemental outputs. This calculation order has no presentation waits. Final direct damage, additional damage, Spread, elemental captions/output damage, and their actor reactions share the last contact's `ImpactBatchId`. Numbers remain separate and appear together. Body reactions run concurrently, with one selected response per recipient and shared recovery rather than one wait per damage category. Existing stance/cancellation tolerance applies independently to each recipient.

Cards, counters, generated attacks, and entity attacks use the same action-scoped accounting. Generated attack support healing waits for the relevant reaction children and counts each owned receipt once. Deferred defeat preserves the actual lethal source, including defensive additional damage and entity kills. Utility actions do not open an impact scope that they cannot finalize.

An on-attack passive program containing additional damage executes atomically at final hit, including its conditions, branches, and resource costs. Sequence additional damage authored in After Damage/After Action also participates once at final impact. Effects intentionally meant to remain delayed can set `DamageEffectRecipe.AfterActionFollowUp`; those retain a later delivery and stay outside the sealed total. Ordinary utility sequence operations retain their authored windows.

## Damage and targeting rules

- Recipients are living active enemies in occupied adjacent formation slots. The origin and reserves are excluded. Empty slots never compress. Visual displacement does not change formation targeting.
- Final damage is accumulated per origin, after its mitigation/caps and excluding construct interception, before HP clipping. Ordinary shield absorption remains in the basis, so overkill and shielded combos retain their payoff.
- An origin defeated early still supplies its captured final explosion. No queued explosion retargets to a replacement fighter.
- Overlapping origins use the strongest contribution per recipient per Spread definition/batch. Equal contributions use stable formation/ID order.
- Copies do not reroll offense, crit, block, defense, resistance, or damage-taken increases. Recipient reduction, interception, shields, caps, and survival protection still apply.
- Spread is terminal: no extra Spread, aura application, attack keywords, lifesteal, reflect, or generic offensive damage callbacks. Existing frozen shells may break once and queue Shatter.
- DOT ticks, reactions, Spread, retaliation, intentionally delayed damage, and defensive additional damage do not feed the attacker's Spread total. A defensive packet cannot splash the attacker's allies.
- Public projections, cloning/JSON, presentation timelines, and symbolic forecasts preserve the new contact facts. Spread forecast recipients are available independently of the elemental-team gate. AI uses the existing detached outcome evaluator when a hand contains Spread.

Default elemental content is versioned `elemental-auras-v7-final-impact`. Restored v6 defaults receive the new version without rebalance; older supported default migrations retain their existing coefficient/cap migration behavior. Serialized enum additions are appended.

## Verification

Verified: 301 focused Spread/final-impact assertions, 24 isolated Unity visual/state checks, 873 existing elemental/kit assertions, 734 elemental AI/save/replay/privacy assertions, 291 summon assertions, and the Studio compiler/authoring/presentation suites. The main Unity Editor finished compilation with no console errors.

```powershell
./Tests/CombatPresentation/Run.ps1 -SpreadOnly
./Tests/CombatPresentation/Run.ps1 -ElementalOnly
./Tests/CombatPresentation/Run.ps1 -ElementalAiOnly
./Tests/CombatPresentation/RunSpreadVisualChecks.ps1
dotnet run --project Tests/Summons/SummonChecks.csproj --configuration Release
dotnet run --project Tests/CharacterCreatorStudio/CharacterCreatorStudioChecks.csproj --configuration Release
```

The core Spread suite covers both teams, different hit counts, normal/final accounting, optional additional damage, overkill, shield absorption, overlap, stance resistance, frozen neighbors, counters, zero/evaded contacts, delayed effects, defensive damage, defeat credit, utility scope closure, projection, save/replay, and shared presentation timestamps.

The isolated Unity fixture verifies simultaneous numeric/caption/VFX emission in the same frame, one concurrent body response per enemy, recovery to home positions, cleanup, and descriptions with damage types. Its built-in-renderer map stub is confined to the temporary fixture; production map/rendering code compiles in the main Unity Editor. It does not replace a production-rig or subjective balance playtest.

Evidence: [visual audit](../../Artifacts/SpreadFinalImpact/result.txt) and [final-impact capture](../../Artifacts/SpreadFinalImpact/01-final-impact.png).

Broader regression limits: the full combat runner reaches the previously documented `MultiHitChecks: First-hit status ran late` assertion. The neutral-status runner also fails the rank-merge category/target-scope assertion in `CardKindChecks`; that assertion exercises the existing `CardRules` shared-card settings path, which this implementation does not edit. These failures are not counted as passing checks.

Manual production playtest: compare Normal and Final on an edge and central target, then combine a multi-hit attack, additional damage, an elemental setup, a frozen neighbor, and a stance holder. Verify one finishing beat, distinct concurrent numbers, correct recipients, no restarted launches, and clean skip/recovery. Tune audiovisual placement before damage ratios. No new balance percentages or periodic ticks are imposed by this implementation.
