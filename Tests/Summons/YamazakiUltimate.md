Yamazaki LV.5: Orochi Blood
==========================

Values follow the user's specification. Only ultimate tier 5 grants this self buff,
before action, with +60% damage dealt against attribute-advantage targets and +0.8%
base Attack per 1% current missing HP. HP scaling is continuous: 50% missing HP gives
+40% Attack, healing to full HP removes that Attack bonus, and losing HP restores it.
The static advantage bonus remains while the status exists.

The buff uses two complete owner-turn end clocks, skipping the casting turn. It ends
on expiry or buff removal; refreshes retain one instance. Ultimate gauge cost and the
existing lifesteal and primary damage are retained. The new status owns both rules;
there is no additional character passive. Lower ultimate tiers are unchanged.

The status name, duration, stat display and existing status/damage events provide the
HUD and combat feedback. A player can inspect the active buff and see Attack respond
to HP changes. Ordinary card permissions and targeting remain in the combat system.

Verification:

    dotnet run --project Tests/Summons/SummonChecks.csproj -- --yamazaki-only

Focused checks cover saved native/Studio compilation, lower-tier gating, before-hit
ordering, advantage/neutral/disadvantage damage, full/partial/near-zero HP, healing,
expiry, dispel, JSON/clone/playback, and invalid circular HP scaling.

Manual playtest: cast at LV.4 and LV.5 with half HP against advantage and neutral
targets. Only LV.5 should display Orochi Blood; its initial ultimate hit benefits
immediately. Heal and take damage while watching Attack, then pass two owner turns
or dispel the buff. Recast in the lab and confirm a single refreshed buff, ordinary
attack audiovisual feedback, and no duplicated status packets.
