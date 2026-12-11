param([switch]$SpreadOnly, [switch]$TrainingOnly, [switch]$DungeonPolicyOnly, [switch]$NeutralStatusOnly, [switch]$DungeonRewardsOnly, [switch]$DungeonArchitectureOnly, [switch]$DungeonEnemiesOnly, [switch]$ElementalOnly, [switch]$ElementalAiOnly, [switch]$CurrentDamageOnly, [switch]$DamageStagesOnly, [switch]$FamilyPassiveOnly, [switch]$RalfUltimateOnly, [switch]$KasumiGaugeOnly, [switch]$Kensou98PassiveOnly, [switch]$PassiveArchitectureOnly, [switch]$TeamFamilyOnly)
$ErrorActionPreference = 'Stop'
$battleRepo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$battleScratch = Join-Path $battleRepo 'Temp/BattlePlaybackChecks'
New-Item -ItemType Directory -Force $battleScratch | Out-Null
$battleCore = Join-Path $battleRepo 'Shared/FightingAllstar.Core/FightingAllstar.Core.csproj'
$battleChecks = Join-Path $PSScriptRoot '*.cs'
@"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup>
  <ItemGroup><ProjectReference Include="$battleCore"/><Compile Include="$battleChecks"/></ItemGroup>
</Project>
"@ | Set-Content (Join-Path $battleScratch 'Checks.csproj')
if ($PassiveArchitectureOnly) {
    dotnet run --project (Join-Path $battleScratch 'Checks.csproj') --configuration Release -- --passive-architecture
} elseif ($SpreadOnly) {
    dotnet run --project (Join-Path $battleScratch 'Checks.csproj') --configuration Release --nologo -- --spread
} elseif ($Kensou98PassiveOnly) {
    dotnet run --project (Join-Path $battleScratch 'Checks.csproj') --configuration Release --nologo -- --kensou98-passive
} elseif ($KasumiGaugeOnly) {
    dotnet run --project (Join-Path $battleScratch 'Checks.csproj') --configuration Release --nologo -- --kasumi-gauge
} elseif ($RalfUltimateOnly) {
    dotnet run --project (Join-Path $battleScratch 'Checks.csproj') --configuration Release --nologo -- --ralf-ultimate
} elseif ($FamilyPassiveOnly) {
    dotnet run --project (Join-Path $battleScratch 'Checks.csproj') --configuration Release --nologo -- --family-passive
} elseif ($DamageStagesOnly) {
    dotnet run --project (Join-Path $battleScratch 'Checks.csproj') --configuration Release --nologo -- --damage-stages
} elseif ($CurrentDamageOnly) {
    dotnet run --project (Join-Path $battleScratch 'Checks.csproj') --configuration Release --nologo -- --current-damage
} elseif ($ElementalAiOnly) {
    dotnet run --project (Join-Path $battleScratch 'Checks.csproj') --configuration Release --nologo -- --elemental-ai
} elseif ($ElementalOnly) {
    dotnet run --project (Join-Path $battleScratch 'Checks.csproj') --configuration Release --nologo -- --elemental
} elseif ($DungeonEnemiesOnly) {
    dotnet run --project (Join-Path $battleScratch 'Checks.csproj') --configuration Release --nologo -- --dungeon-enemies
} elseif ($TeamFamilyOnly) {
    dotnet run --project (Join-Path $battleScratch 'Checks.csproj') --configuration Release --nologo -- --team-family
} elseif ($DungeonArchitectureOnly) {
    dotnet run --project (Join-Path $battleScratch 'Checks.csproj') --configuration Release --nologo -- --dungeon-architecture
} elseif ($DungeonRewardsOnly) {
    dotnet run --project (Join-Path $battleScratch 'Checks.csproj') --configuration Release --nologo -- --dungeon-rewards
} elseif ($NeutralStatusOnly) {
    dotnet run --project (Join-Path $battleScratch 'Checks.csproj') --configuration Release --nologo -- --neutral-status
} elseif ($DungeonPolicyOnly) {
    dotnet run --project (Join-Path $battleScratch 'Checks.csproj') --configuration Release --nologo -- --dungeon-policy
} elseif ($TrainingOnly) {
    dotnet run --project (Join-Path $battleScratch 'Checks.csproj') --configuration Release --nologo -- --training
} else {
    dotnet run --project (Join-Path $battleScratch 'Checks.csproj') --configuration Release --nologo
}
if ($LASTEXITCODE -ne 0) { throw 'Battle playback checks failed.' }
