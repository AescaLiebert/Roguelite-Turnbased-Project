Kazuya passive
==============

Numbers come directly from the user's requested kit: +20% Tekken Basic Stats,
strictly below 30% HP, one turn of Invincible, and 30% own Max HP recovery once.
The existing unrelated Rage Art rule and skill/ultimate assets are retained.

State transitions
-----------------

While Kazuya is alive and on field, his active Tekken teammates (including himself)
gain +20% ATK, DEF and Max HP through the existing Basic Stats bundle.

On a surviving damage contact below 30% current effective Max HP, the passive spends
its battle-wide activation, grants Invincible, and arms the next-attack heal together.
This runs between hits, so a crossing hit applies and subsequent contacts are immune.
DOT and generated damage can trigger it too. Battle start, turn start and field entry
check for an already-low-HP owner. A lethal hit is not reversed and 30% exactly is
ineligible. Reserves and defeated owners cannot activate it.

Invincible is a normal one-owner-turn buff. When granted during the opponent's turn,
it lasts through Kazuya's next turn end. When granted during his own turn, it skips
that applying turn end and expires at his following turn end, matching existing
status duration conventions. Dispelling the buff removes immunity. Existing debuffs
are not cleansed. DamageImmunity is independent of evasion, reductions and bypass
profiles: all incoming damage families are prevented before construct/shield loss.
Ordinary evade is unchanged.

The next attack or attack-debuff card (including an attacking ultimate) consumes the
ready flag and heals after the action for 30% current own Max HP through normal
recovery rules. It does not require damage to land. One attack with multiple hits or
targets still heals once. Passing, using non-attack cards and immunity expiry leave
the heal ready. A blocked recovery still consumes the one attempted recovery. The
used and ready states survive clones, saved battle JSON and AI planning observations.

Clarity and feedback
--------------------

Invincible has a named status with an evade icon and a description explaining all
damage immunity. Blocked contacts reuse existing evade text/impact feedback with the
label "Invincible". Recovery uses normal HP bar and heal text events. No new audio
asset is introduced; existing combat presentation handles these events.

Verification
------------

    dotnet run --project Tests/Summons/SummonChecks.csproj -- --kazuya-only

Automated checks cover the saved Studio document, aura filtering, exact threshold,
multi-hit ordering, every damage family and bypass flags, actual ultimate and DOT,
once-only recovery, duration, entry and persistence. Studio native reopen/roundtrip
and Unity console compilation are checked separately.

Manual playtest:
1. Put Kazuya just above 30%, then use a multi-hit enemy attack. Verify the crossing
   hit lands, Invincible appears, and remaining hits show Invincible with no HP loss.
2. Try an ultimate, additional packet and an existing DOT. HP and shield stay fixed.
3. Attack once with Kazuya. Verify one 30% Max HP heal, then no heal on another attack.
4. Repeat while passing through the protected turn. Immunity expires; the next attack
   still heals. Triggering low HP again must not grant another activation.
5. Compare Tekken and non-Tekken teammates and move Kazuya to reserve. Inspect the
   named status, duration, HP bar and floating feedback without internal ID labels.

Pass/fail: exact authored amounts, no protected HP/shield loss, one shared low-HP
activation per battle, one recovery per activation and no recovery before activation.
