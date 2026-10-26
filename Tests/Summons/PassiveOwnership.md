# Xiangling and Fischl passive ownership

The saved character passives now own every passive clause. Skill 2 and Ultimate
summon payloads retain their ordinary attacks and skill effects. Existing authored
summon IDs, damage values, durations, and Mondstadt aura availability are preserved.

Xiangling's continuous rules grant 20% Pyro damage, and, while her Guoba is present,
20% DOT Dealt and 20% less incoming damage. A dependent continuous rule grants Guoba
1% damage per 0.8% of explicit DOT Dealt: `bonusBp = max(0, DOTDealtBp) * 12500 / 10000`.
The DOT includes her Guoba presence bonus, status modifiers, and explicit family
bonuses. Guoba's landed hit dispatches the passive's two-turn -20% Pyro RES debuff.
Removing Guoba immediately removes its conditional contributions. Pyronado does not
receive the Guoba modifier or apply this debuff.

Fischl's passive listens for allied reactions involving Electro while her own Oz
marker is present. It deals one Additional Electro packet per reaction target at
80% of Fischl's current ATK, bypassing Defense and Resistance (including elemental
RES), and cannot crit or block. Shields and Additional damage immunity retain their
normal handling. Follow-ups cannot generate another generation of reaction follow-ups.
Landed elemental Additional packets now resolve elemental contact like Normal packets.
After Overload consumes the prior aura, Oz's passive applies Electro with its own damage
event as the parent, allowing the battle HUD to display the aura. It can instead react
with a remaining compatible aura, such as Hydro, without recursively triggering Oz.
Zero damage from Additional immunity applies no element; DOT and reaction-output
packets remain terminal.
Deferred Crystallize outputs dispatch in the same completed action.
The damage recipe's `ActingEntityKey = summon.oz` emits a distinct Oz action start/end
around the passive packet. These events drive Oz's Acting state, attack clip and sound;
the packet retains CharacterPassive ownership, original damage rules, and a parent
link to the triggering reaction. Nested reactions during Oz's turn-end attack use
separate action tokens so both animation states can finish correctly.

The live Editor investigation captured the old condition and missing action key in
both the loaded native passive and the open Studio buffer. Studio now upgrades this
specific legacy rule when opening, reading, and compiling a draft. Saving an older
buffer therefore retains the owner condition, entity action key, and damage profile.
The repair preserves authored coefficients, summon IDs, and durations.
Oz's lightning effect resolves its presentation profile rather than requiring a
gameplay ID of `summon.oz`; the saved rank-one summon uses `status.oz`.
Battle Lab's **Restart same setup** retains a frozen definition. Use **Apply setup &
restart** or launch a fresh session after repairing a character.

The shared modifier vocabulary now supports Elemental Damage Dealt, Elemental
Resistance, and Entity Damage Dealt. The continuous-rule editor and Inspector expose
the element/entity selectors. Entity Hit and Elemental Reaction Triggered are editable
passive events with entity and reaction-element filters.

## Verification

Run:

```powershell
dotnet run --project Tests/Summons/SummonChecks.csproj -- --summon-passives-only
dotnet run --project Tests/Summons/SummonChecks.csproj -- --runtime-only
dotnet run --project Tools/Summons/MigrateGenshinSummons.csproj -- --passives-only --check
dotnet run --project Tools/Summons/MigrateGenshinSummons.csproj -- --repair-fischl-reaction --check
dotnet run --project Tests/CharacterCreatorStudio/CharacterCreatorStudioChecks.csproj
pwsh -NoProfile -File Tests/CombatPresentation/Run.ps1 -PassiveArchitectureOnly
pwsh -NoProfile -File Tests/CombatPresentation/RunCombatTextChecks.ps1 -FischlFollowupOnly
```

The focused suite covers the damage ratio, partial units, negative DOT clamping,
explicit family modifiers, passive removal, standalone summons, ally/enemy ownership,
all five Electro-related reaction types, defensive stats, elemental continuous rules,
Studio roundtrips, and deterministic snapshot replay. Fixture numbers are test inputs;
the implemented passive values come from the requested rules and existing kit text.

The saved-package Overload regression also reads Fischl's native passive and embedded
`studioAuthoringJson`, reopens them through the Studio compile path, and resolves an
allied Pyro attack on an Electro aura while the saved Oz is present. The Oz condition
must be `TargetHasStatusTag`, subject `Owner`; `SourceHasStatusTag` checks the reaction
actor and incorrectly requires the teammate to own Oz. The repair patches both saved
representations and the damage profile, preserving other authored kit settings.
It also uses the saved Skill 1 and Ultimate unchanged, verifies the balanced Oz action
events, and covers an Overload caused by Oz's own normal attack. The isolated Unity
check runs the real presenter through Acting and back to Idle, including nested actions.

The full summon suite additionally reaches an unrelated saved Ningguang Star Jade
configuration failure in `GeoKitChecks`; this migration does not rewrite Ningguang.

## Battle Lab checks

1. Clarity/new-player/readability: inspect both Passive pages. Element, summon conditions,
   scaling, and reaction follow-up belong there. Use Skill 2 and confirm damage labels
   and existing impact audio accompany the ordinary summon attack and passive output.
2. Motivation/skill: compare Guoba damage before/after a DOT bonus and an allied reaction
   before/after summoning Oz. Preparation should change only the eligible damage.
3. Response/fit: let each summon expire, replace it, and defeat its owner. Its passive
   conditions must stop immediately, consistently with the structural summon marker.
4. Stress/abuse: use area and multi-hit attacks, Electro-Charged, and Crystallize. Expect
   one packet per eligible reaction target and no recursive follow-up chain. Removing
   the character passive while retaining the summon must remove the passive behavior.

The automated Unity check now routes saved Fischl/Oz action events through the normal
`CoreBattleSceneController.PresentEvent` path and checks ResolvingSummon, Acting,
visible lightning on the authored Oz model, nested action completion, and Idle.
The native Editor repair also saves, reopens, and saves the actual five-asset package.
Evidence is in `Artifacts/FischlFollowup/Review.md` and
`Artifacts/FischlRootCause/repair-result.json`.

These are focused combat corrections using existing hit presentation; no new input,
resource, movement state, summon lifetime, or balance value is introduced. Automated
checks cover mechanics and the controller's summon presentation; full visual/audio
Battle Lab playthrough remains a manual playtest.
