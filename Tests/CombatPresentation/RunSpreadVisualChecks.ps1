param([string]$UnityEditorPath = 'C:/Program Files/Unity/Hub/Editor/6000.3.4f1/Editor/Unity.exe')
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'RunElementalAuraVisualChecks.ps1') -UnityEditorPath $UnityEditorPath -CheckName SpreadVisualChecks -EvidenceName SpreadFinalImpact
