<#
.SYNOPSIS
  Deploys FightingAllstar.Server.Api to Google Cloud Run (scale-to-zero free-tier friendly)
  and optionally deploys firestore.rules to the same Firebase/GCP project.

.EXAMPLE
  .\Server\FightingAllstar.Server.Api\deploy-cloud-run.ps1 -ProjectId kof-grand-cross-83da0 -Region asia-southeast1 -DeployFirestoreRules
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$ProjectId,

    [string]$Region = "asia-southeast1",
    [string]$ServiceName = "fighting-allstar-api",
    [switch]$DeployFirestoreRules,
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$catalogPath = Join-Path $PSScriptRoot "content-catalog.json"

if (-not (Test-Path $catalogPath)) {
    Write-Warning "content-catalog.json not found at $catalogPath."
    Write-Warning "In Unity, run: Tools -> Fighting Allstar -> Export Server Content Catalog (JSON) before production deployment."
}

$imageUri = "$Region-docker.pkg.dev/$ProjectId/cloud-run-source-deploy/$ServiceName`:latest"
$dockerfileRel = "Server/FightingAllstar.Server.Api/Dockerfile"

Write-Host "Repo Root : $repoRoot"
Write-Host "Project   : $ProjectId"
Write-Host "Region    : $Region"
Write-Host "Service   : $ServiceName"

if ($DeployFirestoreRules) {
    $rulesArgs = @("-y", "firebase-tools@latest", "deploy", "--only", "firestore:rules", "--project", $ProjectId, "--non-interactive")
    if ($DryRun) { $rulesArgs += "--dry-run" }
    Write-Host "`n[1/2] Deploying firestore.rules..."
    & npx.cmd @rulesArgs
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

if ($DryRun) {
    Write-Host "`n[DryRun] Skipping gcloud builds / gcloud run deploy. Commands that would run:"
    Write-Host "  gcloud builds submit `"$repoRoot`" --project $ProjectId --config <inline Dockerfile build> ($dockerfileRel)"
    Write-Host "  gcloud run deploy $ServiceName --project $ProjectId --region $Region --image $imageUri --min-instances 0 --max-instances 2 --cpu 1 --memory 512Mi --cpu-throttling --concurrency 80 --allow-unauthenticated --set-env-vars FIREBASE_PROJECT_ID=$ProjectId"
    exit 0
}

Write-Host "`n[2/2] Building container and deploying to Google Cloud Run (scale-to-zero)..."
Push-Location $repoRoot
try {
    $tempCloudBuild = Join-Path $env:TEMP "fighting-allstar-cloudbuild.yaml"
    @"
steps:
- name: 'gcr.io/cloud-builders/docker'
  args: ['build', '-f', '$dockerfileRel', '-t', '$imageUri', '.']
images:
- '$imageUri'
"@ | Set-Content -Path $tempCloudBuild -Encoding UTF8

    & gcloud builds submit "." --project $ProjectId --config $tempCloudBuild
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    & gcloud run deploy $ServiceName `
        --project $ProjectId `
        --region $Region `
        --image $imageUri `
        --platform managed `
        --allow-unauthenticated `
        --min-instances 0 `
        --max-instances 2 `
        --cpu 1 `
        --memory 512Mi `
        --cpu-throttling `
        --concurrency 80 `
        --set-env-vars "FIREBASE_PROJECT_ID=$ProjectId"
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
finally {
    Pop-Location
}
