# Guoba v2 gameplay integration

The production `summon.guoba` catalog entry now uses `Assets/Project/Art/Summons/GuobaV2/Prefabs/GuobaV2_Combat.prefab` and the four reviewed v2 clips. Xiangling's existing Skill 2, periodic attack and entity removal events use this profile automatically in every battle scene. No combat coefficients, durations, targeting rules or scene files are changed by this integration.

## Combat adaptation

The combat prefab is a variant of the reviewed `GuobaV2.prefab`. Its review-only `FirePreview` is inactive. An active unit-scale `Emit` transform beneath the animated `FireSocket` supplies the existing presenter's single burst emitter. The presenter's attack gate remains at 0.48 seconds. Its existing fire burst and sound remain in use; this is not a new final flame VFX asset.

The existing `BattleEntityPresenter` disables the prefab Animator and samples the four clips against its own presentation clocks. The reviewed Animator controller remains available for standalone art review. Gameplay never depends on animation events or root-motion authority.

The profile uses scale 1.2 and owner-relative offset `(1, 0, 2.4)`: approximately 67% larger, 1 m beside and 2.4 m in front of Xiangling, following the requested battle-view adjustments. All owner summons, including Oz, now share the captured team forward axis instead of turning diagonally toward the arena center from outer slots. The opposing team uses the reversed axis. Guoba's yaw correction remains 180 degrees; portrait and audio remain. The yaw replaces the prefab root's yaw, giving one correction from the raw FBX's -Z facing. Rest bounds are measured from LOD0; the separately authored animated skin culling bounds remain intact. Seated rest height before profile scale is approximately 1.585 m, or 1.902 m in battle.

`groundToFormation` is enabled only for Guoba. His placement projects onto a solid upward-facing floor collider at the summon position, ignoring fighter colliders and triggers, and applies the rest bounds' sole offset. Captured formation-slot floors provide the fallback when there is no floor collider, including reserve promotion. Xiangling's fighter root is 1.5 m above its formation marker because of its mesh-pivot correction; inheriting that root height caused the observed floating. The Training formation markers also have roughly 0.212 m of clearance above the physical Land surface, so using only their height still left a visible gap. The ground placement does not cancel the animated entry hop or quiet despawn lift. Other summon profiles keep their existing placement behavior.

The staged Unity toon shader adds `_Visibility` support for the presenter's entry/removal envelope. One local-cell dither function runs in color, shadow, depth and normals passes. Full visibility retains the reviewed palette. The three painted texture files and all Blender/FBX checkpoints are unchanged. The face remains a closed cream muzzle with no mouth.

## Reconnect after rebuilding art

Use **Tools > Fighting Allstar > Summons > Connect Guoba V2 to Gameplay**, or call `BuildGuobaV2Gameplay.Build()` in Edit Mode. This rebuilds the combat variant from the review prefab and reconnects the existing profile. Save manual combat-variant overrides separately before regenerating. The older **Build Presentation Assets** menu routes Guoba through this builder when the v2 delivery is present, preventing restoration of the legacy model.

Stage 7–8 validation describes the isolated art checkpoint. Its staged-file hashes intentionally predate the gameplay shader adaptation and new combat variant. After a fresh isolated import/staging operation, retain the gameplay `_Visibility` shader adaptation and reconnect with this builder.

## Verification

Run `GuobaV2GameplayChecks.Run()`, `BattleEntityPlaybackChecks.Run()` and `TeamFrontEntityPlacementChecks.Run()` from the Unity editor. The first uses a temporary unsaved additive scene and explicit deltas to check both teams, real bone movement, physical ground contact below raised formation markers, reserve entry, head emission, a single active emitter, idle recovery, cancellation/rebuild and expiry/owner removal. Results are recorded under `Artifacts/Summons/Guoba-v2/Gameplay/`.

The live verification uses the existing disposable Battle Lab bridge with Xiangling versus Kyo in the actual Training scene. It plays Xiangling's rank-one Skill 2 through `LabPlayCard` and, if the authored summon duration requires another turn, advances through `LabPassTurn`. This exercises production Core events and controller coroutines without changing the character's configured summon lifetime. Captures use actual runtime skinned renderers through the project's URP renderer. The observer slows only the presenter's visual clock for capture; production defaults remain unchanged.

The capture snippet `UnityIntegration/capture_gameplay.cs.txt` is executed after the lab reaches planning. It belongs outside `Assets` and is not shipped as runtime code. It writes screenshots and facts, and detaches its editor observer after completion. Stop the Battle Lab normally to restore the previous editor play-start configuration.

Runtime integration verification does not constitute a packaged player build or a GPU frame-time benchmark.
