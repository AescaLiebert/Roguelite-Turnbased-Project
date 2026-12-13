param(
    [string]$Series = "open-circuit",
    [int]$Level = 90,
    [int]$Constellation = 1,
    [int]$MaxTeams = 150,
    [string]$EvalEpoch = "selfplay-v2",
    [string]$ModelVersion = "local-mlagent-v2",
    [string]$RunPrefix = "fa_oc_lv90_c1",
    [string]$BaseConfig = "Tools/MlAgentsTraining/config/fighting_allstar_ppo.yaml",
    [string]$TrainerExe = "Builds/HeadlessTrainer/FightingAllstarTrainer.exe",
    [string]$UnityExe = "",
    [string]$ResultsDir = "results",
    [string]$TorchDevice = "cpu",
    [int]$TimeScale = 20,
    [int]$BasePort = 5005,
    [bool]$InitializeFromPrevious = $true,
    [ValidateSet("Launch", "Begin", "Middle", "Late", "META")]
    [string]$StartFromStage = "Launch",
    [switch]$CleanPreviousData,
    [switch]$BuildTrainer,
    [switch]$Resume,
    [switch]$Force,
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
Push-Location $repoRoot
try {
    $venvPython = Join-Path $repoRoot "Tools\MlAgentsTraining\.venv\Scripts\python.exe"
    $mlagentsExe = Join-Path $repoRoot "Tools\MlAgentsTraining\.venv\Scripts\mlagents-learn.exe"
    if (-not (Test-Path $mlagentsExe)) {
        throw "mlagents-learn.exe not found at '$mlagentsExe'. Set up Tools\MlAgentsTraining\.venv first."
    }

    $baseConfigPath = Resolve-Path $BaseConfig
    $baseConfigText = Get-Content -Raw -Path $baseConfigPath
    if ($baseConfigText -notmatch "(?m)^(\s*max_steps:\s*)\d+") {
        throw "Could not locate 'max_steps:' in '$baseConfigPath'."
    }

    $metaOutDir = Join-Path $repoRoot "Assets\StreamingAssets\MetaTierlists"
    $generatedConfigDir = Join-Path $repoRoot "Temp\MlAgentsConfigs"
    $logDir = Join-Path $ResultsDir "logs"

    if ($CleanPreviousData) {
        Write-Host "[Training] Purging deprecated previous training data..."
        if (-not $DryRun) {
            foreach ($dir in @($ResultsDir, (Join-Path $repoRoot "Tools\MlAgentsTraining\archive"))) {
                if (Test-Path $dir) {
                    Remove-Item -Recurse -Force $dir
                    Write-Host "  Deleted: $dir"
                }
            }
            if (Test-Path $metaOutDir) {
                Get-ChildItem -Path $metaOutDir -Force | Remove-Item -Recurse -Force
                Write-Host "  Cleared: $metaOutDir\*"
            }
            foreach ($timerFile in @(
                (Join-Path $repoRoot "Assets\ML-Agents\Timers\MlAgentsTeamMetaTraining_timers.json"),
                (Join-Path $repoRoot "Assets\ML-Agents\Timers\MlAgentsTeamMetaTraining_timers.json.meta")
            )) {
                if (Test-Path $timerFile) {
                    Remove-Item -Force $timerFile
                    Write-Host "  Deleted: $timerFile"
                }
            }
        }
    }

    $trainerPath = Join-Path $repoRoot $TrainerExe
    $needsBuild = $BuildTrainer -or (-not (Test-Path $trainerPath))
    if ($needsBuild) {
        $lockFile = Join-Path $repoRoot "Temp\UnityLockfile"
        if (Test-Path $lockFile) {
            $msg = "Unity Editor currently holds '$lockFile'. Either close Unity Editor so this script can build '$TrainerExe', or inside Unity Editor click 'Tools -> Fighting Allstar -> Build Headless MLagent Trainer' and re-run."
            if ($DryRun) {
                Write-Warning $msg
            } else {
                throw $msg
            }
        } else {
            if ([string]::IsNullOrWhiteSpace($UnityExe)) {
                $candidates = @(
                    "D:\Program\6000.3.4f1\Editor\Unity.exe",
                    "C:\Program Files\Unity\Hub\Editor\6000.3.4f1\Editor\Unity.exe"
                )
                $UnityExe = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
            }
            if ([string]::IsNullOrWhiteSpace($UnityExe) -or -not (Test-Path $UnityExe)) {
                throw "Unity.exe (6000.3.4f1) not found. Pass -UnityExe <path> or build via 'Tools -> Fighting Allstar -> Build Headless MLagent Trainer'."
            }

            Write-Host "[Training] Building headless trainer executable -> $trainerPath"
            if (-not $DryRun) {
                $buildLog = Join-Path $repoRoot "Logs\HeadlessTrainerBuild.log"
                $buildArgs = @(
                    "-batchmode",
                    "-quit",
                    "-nographics",
                    "-projectPath", $repoRoot,
                    "-executeMethod", "FightingAllstar.Editor.MlAgents.TeamMetaEvaluationMenu.BuildHeadlessTrainer",
                    "-trainerOut", $trainerPath,
                    "-logFile", $buildLog
                )
                $proc = Start-Process -FilePath $UnityExe -ArgumentList $buildArgs -Wait -PassThru -NoNewWindow
                if ($proc.ExitCode -ne 0 -or -not (Test-Path $trainerPath)) {
                    throw "Headless trainer build failed (exit $($proc.ExitCode)). Check '$buildLog'."
                }
            }
        }
    }

    New-Item -ItemType Directory -Force -Path $metaOutDir | Out-Null
    New-Item -ItemType Directory -Force -Path $generatedConfigDir | Out-Null
    New-Item -ItemType Directory -Force -Path $logDir | Out-Null

    $stages = @(
        [PSCustomObject]@{ Name = "WIP-Launch"; SubPhase = "Launch"; SubCode = 0; MaxSteps = 40000;  RunId = "${RunPrefix}_wip_launch" },
        [PSCustomObject]@{ Name = "WIP-Begin";  SubPhase = "Begin";  SubCode = 1; MaxSteps = 100000; RunId = "${RunPrefix}_wip_begin"  },
        [PSCustomObject]@{ Name = "WIP-Middle"; SubPhase = "Middle"; SubCode = 2; MaxSteps = 200000; RunId = "${RunPrefix}_wip_middle" },
        [PSCustomObject]@{ Name = "WIP-Late";   SubPhase = "Late";   SubCode = 3; MaxSteps = 400000; RunId = "${RunPrefix}_wip_late"   },
        [PSCustomObject]@{ Name = "WIP-META";   SubPhase = "META";   SubCode = 4; MaxSteps = 800000; RunId = "${RunPrefix}_wip_meta"   }
    )

    $stageOrder = @("Launch", "Begin", "Middle", "Late", "META")
    $startIndex = [Array]::IndexOf($stageOrder, $StartFromStage)

    Write-Host "============================================================"
    Write-Host " Fighting Allstar — Long Self-Play Training Pipeline"
    Write-Host " Series       : $Series"
    Write-Host " Condition    : Lv.$Level C$Constellation (Self-Play, MaxTeams=$MaxTeams)"
    Write-Host " Epoch/Model  : $EvalEpoch / $ModelVersion"
    Write-Host " Output Dir   : $metaOutDir"
    Write-Host " Torch Device : $TorchDevice | TimeScale: $TimeScale"
    Write-Host "============================================================"

    $previousRunId = $null
    for ($i = 0; $i -lt $stages.Count; $i++) {
        $stage = $stages[$i]
        if ($i -lt $startIndex) {
            $previousRunId = $stage.RunId
            Write-Host "[Skip] $($stage.Name) (before -StartFromStage $StartFromStage)"
            continue
        }

        $stageConfigPath = Join-Path $generatedConfigDir "$($stage.RunId).yaml"
        $stageConfigText = [regex]::Replace($baseConfigText, "(?m)^(\s*max_steps:\s*)\d+", "`${1}$($stage.MaxSteps)")
        Set-Content -Path $stageConfigPath -Value $stageConfigText -Encoding UTF8

        $mlArgs = [System.Collections.Generic.List[string]]::new()
        $mlArgs.Add($stageConfigPath)
        $mlArgs.Add("--run-id=$($stage.RunId)")
        $mlArgs.Add("--results-dir=$ResultsDir")
        $mlArgs.Add("--env=$trainerPath")
        $mlArgs.Add("--num-envs=1")
        $mlArgs.Add("--no-graphics")
        $mlArgs.Add("--time-scale=$TimeScale")
        $mlArgs.Add("--base-port=$($BasePort + $i)")
        $mlArgs.Add("--torch-device=$TorchDevice")

        if ($Resume -and ($i -eq $startIndex)) {
            $mlArgs.Add("--resume")
        } elseif ($Force) {
            $mlArgs.Add("--force")
        }

        if ($InitializeFromPrevious -and -not [string]::IsNullOrWhiteSpace($previousRunId) -and -not ($Resume -and ($i -eq $startIndex))) {
            $prevRunDir = Join-Path $ResultsDir $previousRunId
            if ((Test-Path $prevRunDir) -or $DryRun) {
                $mlArgs.Add("--initialize-from=$previousRunId")
            }
        }

        # --env-args MUST remain last because mlagents-learn forwards all trailing tokens to Unity.
        $mlArgs.Add("--env-args")
        $mlArgs.Add("--series");        $mlArgs.Add($Series)
        $mlArgs.Add("--main-phase");    $mlArgs.Add("WIP")
        $mlArgs.Add("--sub-phase");     $mlArgs.Add($stage.SubPhase)
        $mlArgs.Add("--mode");          $mlArgs.Add("route")
        $mlArgs.Add("--level");         $mlArgs.Add("$Level")
        $mlArgs.Add("--constellation"); $mlArgs.Add("$Constellation")
        $mlArgs.Add("--max-teams");     $mlArgs.Add("$MaxTeams")
        $mlArgs.Add("--eval-epoch");    $mlArgs.Add($EvalEpoch)
        $mlArgs.Add("--model-version"); $mlArgs.Add($ModelVersion)
        $mlArgs.Add("--self-play");     $mlArgs.Add("true")
        $mlArgs.Add("--meta-out-dir");  $mlArgs.Add($metaOutDir)

        Write-Host ""
        Write-Host ">>> Stage [$($i + 1)/$($stages.Count)] $($stage.Name): $($stage.MaxSteps) steps (run-id: $($stage.RunId))"
        Write-Host "    Command: `"$mlagentsExe`" $($mlArgs -join ' ')"

        if (-not $DryRun) {
            $stageLog = Join-Path $logDir "$($stage.RunId).log"
            $env:PYTHONUNBUFFERED = "1"
            & $mlagentsExe @mlArgs 2>&1 | Tee-Object -FilePath $stageLog
            if ($LASTEXITCODE -ne 0) {
                throw "Stage '$($stage.Name)' failed with exit code $LASTEXITCODE. See '$stageLog'."
            }

            $seriesGlob = if ($Series -eq "open-circuit") { "open-circuit" } else { "series_" + ($Series -replace '^series\.', '') }
            $expectedSnap = Get-ChildItem -Path $metaOutDir -Filter "meta_${seriesGlob}_1_$($stage.SubCode)_route_*.json" |
                Where-Object { $_.Name -notlike "*.ai_eval.json" } |
                Select-Object -First 1
            if ($null -eq $expectedSnap) {
                Write-Warning "Expected snapshot matching 'meta_${seriesGlob}_1_$($stage.SubCode)_route_*.json' was not found after stage '$($stage.Name)'."
            } else {
                Write-Host "    Exported: $($expectedSnap.FullName)"
            }
        }

        $previousRunId = $stage.RunId
    }

    Write-Host ""
    Write-Host "[Training] All requested WIP self-play training stages completed."
}
finally {
    Pop-Location
}
