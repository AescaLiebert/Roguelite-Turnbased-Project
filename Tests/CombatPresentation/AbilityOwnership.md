# Ability-owned conditions and commands

Use an ability sequence for behavior specific to that card. The ability owner remains the source, and the current hit target is the operation target. Cross-character event reactions such as Saisyu's action-end passive continue to use passive rules.

In Character Studio, open a skill rank or ultimate tier and select **+ Conditional hit command**. Add its IF conditions and choose the command in DO. It runs **BeforeDamage** for each qualifying hit and target, after pre-hit dispels and before damage calculation. Supported commands increase current ATK, damage dealt, or Crit Chance; guarantee a critical hit; ignore target Crit Defense; or calculate damage bonus from a base stat. They modify the local calculation and retain the card's ownership. They create no temporary stat buff or additional damage packet.

Vice's ultimate now owns a `TargetHasStatusTag` / `status.poison` condition and `IncreaseCurrentDamageDealtPercent` command with `Amount=3000`. The old global ultimate-poison passive listener is removed so the bonus applies once. Poison tags support custom poison recipes. Skills and clean targets receive no bonus.

## Conditional targeting

Open **Conditional targeting → + Ignore Taunt rule**. Its conditions are evaluated before selecting a target and again during authoritative execution. Use owner/actor or roster conditions available at that stage. Target-specific poison conditions belong in the damage sequence because a recipient has not been chosen yet.

Vice's C0–C5 ultimate targeting rules require at least one living allied `family.mature` fighter, including reserve, excluding Vice himself. The selected non-taunting target remains selectable in the UI, draft, AI candidates and execution. Ordinary skills continue to obey taunt. Defeated or enemy Mature fighters do not satisfy the guard. If Mature dies during an earlier queued action, execution rechecks the condition and restores normal taunt targeting. The taunt status itself is preserved.

The shared selector is `CardTargetingSystem.IgnoresTaunt`. Forecast actions carry the evaluated selection policy into symbolic previews. Ultimate-only placement in `EffectDefinition.TargetingRules` makes the rule local to that ability without a global event listener.

## Validation and compatibility

`EffectKind.ExecuteCommand` sequence actions require `CardEffectTiming.BeforeDamage` and a supported current-hit command. State-changing commands, random effect batches, late calculation commands, and conditions requiring unresolved hit outcomes are rejected. New enum values are appended. Unconfigured fields are omitted from canonical JSON to preserve existing character payloads and Studio hashes.

Run `Tests/CombatPresentation/Run.ps1 -PassiveArchitectureOnly` for shared behavior, per-target multi-hit conditions, clone/JSON/Studio roundtrips, AI legality, live roster changes, and validation checks. In Unity, run `FightingAllstar.EditorTools.CharacterCreatorStudio.StudioViceAbilityChecks.Run()` against the actual saved assets. The native checks validate all six tiers, Studio/native consistency, conditional taunt selection, retained taunt, skill isolation, and ultimate-owned poison damage without changing a scene or player save.
