param(
    [string]$SubPhase = "all",
    [string]$PairedBudget = "400,1000,2000,4000,8000",
    [string]$Policy = "expert",
    [int]$Level = 90,
    [int]$Constellation = 1,
    [string]$Mode = "pvp",
    [int]$MaxTeams = 150
)

$ErrorActionPreference = "Stop"

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$RunnerDll = Join-Path $RepoRoot "Tools\MlAgentsTraining\bin\Release\net8.0\MlAgentsTrainingRunner.dll"
$CatalogPath = Join-Path $RepoRoot "Tools\MlAgentsTraining\content_catalog.json"
$MetaOutDir = Join-Path $RepoRoot "Assets\StreamingAssets\MetaTierlists"
$ResultsDir = Join-Path $RepoRoot "Tools\MlAgentsTraining\results"
$LogPath = Join-Path $ResultsDir "battlelab_wip_c1_pipeline.log"

if (-not (Test-Path $RunnerDll)) {
    throw "Missing compiled runner at: $RunnerDll. Build Tools/MlAgentsTraining/MlAgentsTrainingRunner.csproj -c Release first."
}
if (-not (Test-Path $CatalogPath)) {
    throw "Missing exported ContentCatalog at: $CatalogPath. Run Unity menu: Tools/Fighting Allstar/Export Content Catalog for META CLI."
}

New-Item -ItemType Directory -Force -Path $MetaOutDir, $ResultsDir | Out-Null

Push-Location $RepoRoot
try {
    & dotnet $RunnerDll `
        --series open-circuit `
        --phase 1 `
        --subphase $SubPhase `
        --paired-budget $PairedBudget `
        --policy $Policy `
        --level $Level `
        --constellation $Constellation `
        --mode $Mode `
        --teams $MaxTeams `
        --epoch battlelab-ai-v1 `
        --catalog $CatalogPath `
        --out $MetaOutDir `
        --log $LogPath

    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }
}
finally {
    Pop-Location
}
