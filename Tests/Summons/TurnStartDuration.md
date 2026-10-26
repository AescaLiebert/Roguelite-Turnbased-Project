Turn-start status duration boundary
===================================

At BeginTurn, capture the event order before reserve-entry effects and turn-start
passives. TargetTurnStart duration clocks only advance statuses applied/refreshed
before that boundary. A new five-turn status therefore remains at five when its
granting turn starts. It ages to four on the next eligible start. An accepted refresh
also keeps its full authored duration during the granting start. A weaker rejected
application does not postpone the existing status's clock.

LastAppliedOrder records accepted applications independently from AppliedOrder,
which remains the stable passive/taunt ordering field. Both survive status clones,
event snapshots and saved battle JSON. Legacy statuses fall back to AppliedOrder.
DOT/healing resolution and other clock timings retain their existing ordering.

Verify:

    dotnet run --project Tests/Summons/SummonChecks.csproj -- --armorking-only

Tests reproduce the saved Armor King passive, check initial/refreshed duration five,
then stop reapplying it and verify countdown 4, 3, 2, 1, expiry across real turns.
Generic clock checks cover existing/fresh/refreshed/final-turn/legacy statuses and
cloned/serialized state. Feedback remains the existing status application and duration
events; playback retains the full initial duration.
