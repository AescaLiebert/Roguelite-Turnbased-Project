Jin: highest-field gauge
=======================

The user's Thai request is resolved using Jin's existing saved wording: at the start
of an allied turn, gain gauge equal to the highest amount held by an on-field fighter,
once per battle. This is a gain, not a transfer or drain.

The rule reads whole gauge points across both teams at activation. Jin himself is
eligible; reserves and defeated/zero-HP fighters are excluded. The normal five-point
cap and gauge-disable rules apply. A zero-gauge activation grants nothing and uses
the once-per-battle activation. Off-field Jin and enemy turn starts are ineligible.

The generic `HighestActiveGauge` value source is editable in Studio. The saved kit
uses a team-turn-start trigger, on-field gate and battle activation limit. Other
passive clauses, skill assets and ultimate assets are preserved. No character ID is
checked during runtime combat. Existing gauge events provide the UI/bar feedback.

Verification:

    dotnet run --project Tests/Summons/SummonChecks.csproj -- --jin-only

Checks cover allied/enemy maxima, ties, zero/full gauge, self as maximum, reserves,
defeated fighters, enemy turns, reserve entry, the real turn transition, battle replay,
and the activation limit across clones, saved JSON and detached AI observations.

Manual playtest: set an enemy to four gauge before Jin's first allied turn. Jin gains
four while the enemy retains four. Repeat with an ally as highest, a reserve holding
five, and a defeated fighter. On subsequent allied turns no further gain occurs.
The gauge bar should show the same amount as the combat receipt without long internal
rule IDs appearing as player-facing status text.
