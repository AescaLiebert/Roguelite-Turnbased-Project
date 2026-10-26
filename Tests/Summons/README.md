# Summon and Geo Construct backend checks

Run from the repository root:

```powershell
dotnet restore Tests/Summons/SummonChecks.csproj --ignore-failed-sources
dotnet build Tests/Summons/SummonChecks.csproj --no-restore -m:1 -o Temp/SummonChecksBackend
dotnet Temp/SummonChecksBackend/SummonChecks.dll
```

The separate output folder avoids writing Unity's imported plugin binaries while the Editor is loading them. After backend changes, rebuild the official shared project to update those binaries:

```powershell
dotnet build Shared/FightingAllstar.Core/FightingAllstar.Core.csproj --configuration Release -m:1
```

The harness covers entity lifetime and ownership, structural grey-status protection, deterministic recasting/actions, independent clones, snapshot JSON, public projection and replay, AI isolation, shared construct capacity, overflow, personal shields, HP caps, bypass policies, deferred defeat, actual DOT/reaction/reflection commits, source character ranks and ultimate tiers, and the saved native character packages. Run from the root because persisted-package checks read the three filesets in `Assets/Project/Data/Character/Pre-Release_Phase/PR_Genshin-Impact/`.

`AuditChecks.cs` adds generated-status origin, opening aura reconstruction, ordinary-card validation, persisted structural invariants, per-contact healing receipts, allied summon defeat credit, and AoE root-before-reaction ordering regressions.

The follow-up audit also checks zero-formula contacts versus fully construct-absorbed contacts, turn-end creation that skips the next owner-start clock to preserve its first eligible action, and both teams' entity/marker replay through start-clock expiry. The focused suite currently passes 291 assertions.

Models, animation, VFX, camera behavior, and visual game feel are outside these backend checks. Implementation and validation evidence: `Artifacts/Summons/Backend/Implementation.md`.

## Geo kit follow-up

Run the focused saved Noelle/Ningguang suite with `dotnet <output>/SummonChecks.dll --geo-only` (196 assertions). It covers after-action Star Jade counting once per enemy despite repeated hits or extra damage packets, embedded Studio graph reopening, editable shielded healing and its published coefficients, stance-entry Geo AoE at 100/200/300% DEF, all original kit fixes, Crystallize efficiency, native compilation, migration repeatability and replay. `--runtime-only` runs the independent reusable summon backend without requiring the other saved character packages (349 assertions). Default execution still includes its persisted-package checks. Studio field locations and the separate live Unity control checks are recorded in `Artifacts/GeoKits/Implementation.md`.
