Heihachi: critical hit against Shock
===================================

Values come from the user's supplied passive: 50% current own ATK as additional
DOT damage, +7 percentage points Crit Chance and Crit Damage, capped at +56% each
(eight permanent passive growth stacks).

The saved version-one DamageResolved/OnContact rule requires a landed critical
card hit and an enemy that already bears the Shock tag. Each action/target can
resolve the package once: one immediate DOT-family damage packet, removal of every
Shock-tagged debuff on that target regardless of source/recipe alias, then increment
the growth counter (cap eight). It is an immediate DOT-family packet, not a new
periodic status. An attacking ultimate qualifies. Multi-hit actions cannot duplicate
the package on one target; an AoE may resolve it independently for each qualifying
enemy. A Shock applied after an otherwise unqualified hit is not retroactive.

Damage uses the engine's normal DOT damage rules, never crits/blocks, and cannot
recursively activate this passive. Damage/removal continue after the growth cap.
Unrelated debuffs are retained. Shock removal emits normal removal snapshots and
crit growth emits the existing passive contribution feedback. The unrelated Rage
Art clause, skills and ultimate assets are retained.

The generic RemoveStatus operation now exposes an optional tag filter in Studio.
Existing empty filters retain their previous behavior; polarity and recipe filters
combine with the tag filter. The stable runtime kit does not branch on Heihachi's ID.

Run:

    dotnet run --project Tests/Summons/SummonChecks.csproj -- --heihachi-only

Checks cover saved Studio compilation, source/tag variants, precise packet amount,
ordering, unchanged debuffs, noncritical/unshocked/evaded attacks, multi-hit, ultimate,
AoE, nonrecursive DOT, late Shock application, the eight-stack cap, current ATK
scaling, replay and clone/JSON/AI persistence. Native reopen/roundtrip and Unity
console are checked separately.

Manual playtest: give an enemy multiple Shocks and an unrelated debuff. Critically
hit it with Heihachi; verify the DOT hit, disappearance of every Shock, retained
unrelated debuff and +7 points to each crit stat. Repeat ten times: both bonuses stop
at +56%, while the DOT hit and Shock removal continue. Repeat with a noncritical,
an ultimate and a multi-hit attack. Read the packet, status icons and stat inspector
to confirm the complete package is visible and occurs in the stated order.
