# Apply the Geo kit configuration

Run from the repository root:

```powershell
dotnet build Tools/GeoKits/MigrateGeoKits.csproj -m:1 -o output/GeoKitMigration
dotnet output/GeoKitMigration/MigrateGeoKits.dll
dotnet output/GeoKitMigration/MigrateGeoKits.dll --check
dotnet build Shared/FightingAllstar.Core/FightingAllstar.Core.csproj --configuration Release -m:1
```

Only Ningguang and Noelle are targeted. The migrator validates both complete packages and their reopened embedded Studio documents before writing. It preserves GUIDs, art, source descriptions, and unrelated authoring. The saved Star Jade graph is updated to After Action with one activation per action target and an explicit passive-owner recipient. Noelle's legacy barrier graph is upgraded and her healing is imported as an editable event rule. Semantic comparison makes repeated execution stable even after Unity folds YAML strings. Skill 2’s visible text adds the approved stance-entry AoE; its original source text is retained.

Use `--ningguang-only` or `--noelle-only` to migrate and validate only one character package.

This is an explicit content migration, not a runtime hook. Its configured defaults implement the requested kits. Subsequent tuning belongs in Studio; rerunning a content migration intentionally reapplies its configured kit values.

Backend checks:

```powershell
dotnet build Tests/Summons/SummonChecks.csproj -m:1 -o output/GeoKitChecks
dotnet output/GeoKitChecks/SummonChecks.dll --geo-only
```

Unity authoring checks: `FightingAllstar.EditorTools.CharacterCreatorStudio.GeoKitStudioChecks.Run()` from stable Edit Mode. Evidence and configuration locations are documented in `Artifacts/GeoKits/Implementation.md`.
