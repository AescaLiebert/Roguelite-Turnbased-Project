param([string]$UnityEditorPath = 'C:/Program Files/Unity/Hub/Editor/6000.3.4f1/Editor/Unity.exe', [switch]$SummonIconsOnly, [switch]$FischlFollowupOnly)
$ErrorActionPreference = 'Stop'
$textRepo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$textProject = Join-Path $textRepo 'Temp/CombatTextProject'
New-Item -ItemType Directory -Force "$textProject/Assets/Project", "$textProject/Assets/Editor", "$textProject/Assets/Plugins", "$textProject/ProjectSettings" | Out-Null
dotnet build "$textRepo/Shared/FightingAllstar.Core/FightingAllstar.Core.csproj" --configuration Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Core compilation failed.' }
foreach ($textFolder in @('Runtime', 'UI', 'Resources', 'Data')) {
    Copy-Item -LiteralPath "$textRepo/Assets/Project/$textFolder" -Destination "$textProject/Assets/Project" -Recurse -Force
}
New-Item -ItemType Directory -Force "$textProject/Assets/Project/Art/Character", "$textProject/Assets/Project/Scenes" | Out-Null
Copy-Item -LiteralPath "$textRepo/Assets/Project/Art/UI" -Destination "$textProject/Assets/Project/Art" -Recurse -Force
foreach ($textSummon in @('Oz', 'Guoba')) {
    $textSummonSource = "$textRepo/Assets/Project/Art/Summons/$textSummon/Animation/$($textSummon)Presentation.asset"
    $textSummonFolder = "$textProject/Assets/Project/Art/Summons/$textSummon/Animation"
    New-Item -ItemType Directory -Force $textSummonFolder | Out-Null
    Copy-Item -LiteralPath $textSummonSource, "$textSummonSource.meta" -Destination $textSummonFolder -Force
}
if ($FischlFollowupOnly) {
    Copy-Item -LiteralPath "$textRepo/Assets/Project/Art/Summons/Oz" -Destination "$textProject/Assets/Project/Art/Summons" -Recurse -Force
    Copy-Item -LiteralPath "$textRepo/Assets/Project/Art/Summons/Shared" -Destination "$textProject/Assets/Project/Art/Summons" -Recurse -Force
}
foreach ($textFolder in @('Cut', 'Icon')) {
    $textArtFolder = "$textRepo/Assets/Project/Art/Character/$textFolder"
    if (Test-Path -LiteralPath $textArtFolder) {
        Copy-Item -LiteralPath $textArtFolder -Destination "$textProject/Assets/Project/Art/Character" -Recurse -Force
    }
}
Copy-Item -LiteralPath "$textRepo/Assets/Resources" -Destination "$textProject/Assets" -Recurse -Force
Copy-Item -LiteralPath "$textRepo/Assets/UI Toolkit" -Destination "$textProject/Assets" -Recurse -Force
Copy-Item -LiteralPath "$textRepo/Assets/Project/Scenes/Fixed1920PanelSettings.asset", "$textRepo/Assets/Project/Scenes/Fixed1920PanelSettings.asset.meta" -Destination "$textProject/Assets/Project/Scenes"
Copy-Item -LiteralPath "$PSScriptRoot/CombatTextChecks.cs", "$PSScriptRoot/StatusIconBundleChecks.cs" -Destination "$textProject/Assets/Editor"
Copy-Item -LiteralPath "$textRepo/ProjectSettings/ProjectVersion.txt" -Destination "$textProject/ProjectSettings/ProjectVersion.txt"
Copy-Item -LiteralPath "$textRepo/Assets/Project/Plugins/FightingAllstar.Core.dll", "$textRepo/Assets/Project/Plugins/FightingAllstar.Contracts.dll" -Destination "$textProject/Assets/Plugins"
foreach ($textDependency in @('UnityEngine.UI.dll', 'Unity.TextMeshPro.dll', 'Unity.InputSystem.dll', 'UnityEditor.UI.dll', 'UnityEditor.UI.Analytics.dll', 'Unity.InternalAPIEngineBridge.004.dll')) {
    Copy-Item -LiteralPath "$textRepo/Library/ScriptAssemblies/$textDependency" -Destination "$textProject/Assets/Plugins"
}
# The current combat presenter references the shared map renderer and its lighting types.
foreach ($textDependency in (Get-ChildItem "$textRepo/Library/ScriptAssemblies" -Filter '*.dll' | Where-Object {
    $_.Name -match '^Unity\.(RenderPipeline|Mathematics|Collections|Burst|Profiling)' -and $_.Name -notmatch '\.Editor|CodeGen'
})) {
    Copy-Item -LiteralPath $textDependency.FullName -Destination "$textProject/Assets/Plugins" -Force
}
foreach ($textDependencyName in @('Unity.Burst.Unsafe.dll', 'Unity.Collections.LowLevel.ILSupport.dll')) {
    $textPackageDependency = Get-ChildItem "$textRepo/Library/PackageCache" -Recurse -Filter $textDependencyName | Select-Object -First 1
    Copy-Item -LiteralPath $textPackageDependency.FullName -Destination "$textProject/Assets/Plugins" -Force
}
foreach ($textEnvironmentFolder in @('Lighting', 'Shared')) {
    $textEnvironmentSource = "$textRepo/Assets/Project/Art/Environment/TeyvatGrassland/$textEnvironmentFolder/Runtime"
    $textEnvironmentDestination = "$textProject/Assets/Project/Art/Environment/TeyvatGrassland/$textEnvironmentFolder"
    New-Item -ItemType Directory -Force $textEnvironmentDestination | Out-Null
    Copy-Item -LiteralPath $textEnvironmentSource -Destination $textEnvironmentDestination -Recurse -Force
}
$textNewtonsoft = Get-ChildItem "$textRepo/Library/PackageCache" -Recurse -Filter Newtonsoft.Json.dll | Where-Object { $_.FullName -match 'Runtime' } | Select-Object -First 1
Copy-Item -LiteralPath $textNewtonsoft.FullName -Destination "$textProject/Assets/Plugins/Newtonsoft.Json.dll"
$textEvidenceFolder = if ($FischlFollowupOnly) { 'FischlFollowup' } elseif ($SummonIconsOnly) { 'SummonStatusIcons' } else { 'CombatText' }
$textExecuteMethod = if ($FischlFollowupOnly) { 'StatusIconBundleChecks.VerifyFischlFollowup' } elseif ($SummonIconsOnly) { 'StatusIconBundleChecks.VerifySummonIcons' } else { 'CombatTextChecks.Run' }
$textResult = Join-Path $textProject "Artifacts/$textEvidenceFolder/Review.md"
$textRunStarted = [DateTime]::UtcNow
$textProcess = Start-Process -FilePath $UnityEditorPath -WindowStyle Hidden -PassThru -ArgumentList @('-batchmode', '-disable-assembly-updater', '-projectPath', ('"' + $textProject + '"'), '-executeMethod', $textExecuteMethod, '-logFile', ('"' + "$textProject/visual.log" + '"'))
Write-Output "Combat text fixture process: $($textProcess.Id)"
Write-Output "Evidence: $textProject/Artifacts/$textEvidenceFolder"
Write-Output "Log: $textProject/visual.log"
$textDeadline = [DateTime]::UtcNow.AddMinutes(4)
while (-not $textProcess.WaitForExit(30000)) {
    if ([DateTime]::UtcNow -gt $textDeadline) { throw "Combat text validation timed out. See $textProject/visual.log" }
    Write-Output 'Unity is importing the isolated fixture and validating combat descriptions.'
}
if (-not (Test-Path -LiteralPath $textResult) -or (Get-Item -LiteralPath $textResult).LastWriteTimeUtc -lt $textRunStarted) { throw "Unity did not produce a fresh description audit. See $textProject/visual.log" }
New-Item -ItemType Directory -Force "$textRepo/Artifacts/$textEvidenceFolder" | Out-Null
Copy-Item -LiteralPath $textResult -Destination "$textRepo/Artifacts/$textEvidenceFolder/Review.md" -Force
Get-Content -LiteralPath $textResult -TotalCount 1
if ($textProcess.ExitCode -ne 0) { throw "Combat text validation failed. See $textRepo/Artifacts/$textEvidenceFolder/Review.md" }

