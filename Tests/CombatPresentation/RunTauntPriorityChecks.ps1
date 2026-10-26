param([switch]$ElementalAi)
$ErrorActionPreference = 'Stop'
$tauntRepo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$tauntScratch = Join-Path $tauntRepo 'Temp/TauntPriorityChecks'
New-Item -ItemType Directory -Force $tauntScratch | Out-Null
$tauntCore = [System.Security.SecurityElement]::Escape((Join-Path $tauntRepo 'Shared/FightingAllstar.Core/FightingAllstar.Core.csproj'))
$tauntChecks = [System.Security.SecurityElement]::Escape((Join-Path $PSScriptRoot '*.cs'))
@"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup>
  <ItemGroup><ProjectReference Include="$tauntCore"/><Compile Include="$tauntChecks"/></ItemGroup>
</Project>
"@ | Set-Content -LiteralPath (Join-Path $tauntScratch 'Checks.csproj')
$tauntSuite = if ($ElementalAi) { '--elemental-ai' } else { '--taunt-priority' }
dotnet run --project (Join-Path $tauntScratch 'Checks.csproj') --configuration Release --nologo -- $tauntSuite
if ($LASTEXITCODE -ne 0) { throw 'Taunt priority checks failed.' }
