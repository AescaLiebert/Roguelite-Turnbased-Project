# Fighting Allstar — ML-Agents RL Training & Win-Rate Pipeline

This directory houses the headless RL training configuration and paired-side team evaluation runner for generating Phase/Sub-Phase-isolated Team META Win Rates.

## Architecture
- **Shared Core RL Gym (`Shared/FightingAllstar.Core/Meta/Rl/BattleRlEnvironment.cs`):**
  - 186 normalized observation features sourced **exclusively** from `AiPlanningObservation.Create(state)` (zero opponent hand or live RNG leakage).
  - Single-branch flattened discrete action space (`92` actions: `0..48` card plays × targets, `49..90` card moves, `91` commit/pass) paired with an exact `bool[92]` legal action mask derived from `PlanDraft`.
- **Paired-Side Evaluator (`Shared/FightingAllstar.Core/Meta/Rl/PairedTeamEvaluator.cs`):**
  - Runs mirrored-seed side swaps (`A vs B` and `B vs A`) to eliminate first-turn/RNG skew, computes Elo ratings and smoothed Win Rates, and outputs `AiBucketEvaluationBatch` + `TeamMetaSnapshot` JSON.

## 1. Run Headless Paired-Side Evaluation Now (No Unity ML-Agents Package Required)

```powershell
dotnet run --project Tools/MlAgentsTraining/MlAgentsTrainingRunner.csproj --no-restore -- `
  --series series.genshin-impact --phase 2 --subphase 0 --pairs 2 `
  --out Assets/StreamingAssets/MetaTierlists
```

Or inside Unity Editor:
- `Tools → Fighting Allstar → MLagent Training` (opens/builds `MlAgentsTeamMetaTraining.unity` and selects `MlAgentsTrainingCoordinator`, where you configure Series, Phase, Sub-Phase, and Training Mode in the Inspector).

## 2. Enable Full Unity ML-Agents PPO + Self-Play Training (When Approved)

1. Install `com.unity.ml-agents` in Unity Package Manager and add `UNITY_MLAGENTS` to Scripting Define Symbols.
2. Create an empty training scene containing `64–128` GameObjects with `BattleArenaMlAgent` (`Assets/Project/Editor/MlAgents/BattleArenaMlAgent.cs`) + `BehaviorParameters`:
   - Behavior Name: `FightingAllstarTeamPolicy`
   - Vector Observation Space Size: `186`
   - Discrete Branches: `1` branch of size `92`
3. Build a headless Windows training binary (no 3D art/cameras needed) and launch PPO self-play:

```powershell
mlagents-learn Tools/MlAgentsTraining/config/fighting_allstar_ppo.yaml `
  --run-id=fa_phase2_launch_v1 `
  --env=Builds/HeadlessTrainer/FightingAllstarTrainer.exe `
  --num-envs=8 `
  --no-graphics
```

4. Plug the exported `.onnx` model (via `RlActionBattlePolicy`) into `PairedTeamEvaluator.EvaluateBucket(...)` and upload the resulting `AiBucketEvaluationBatch` to the server's `TeamMetaAggregationService.IngestAiEvaluationBatchAsync(...)`.

## 3. Long Multi-Stage WIP Self-Play Pipeline (Open Circuit, Lv.90 C1)

1. Build the headless Windows trainer once from Unity Editor (`Tools → Fighting Allstar → Build Headless MLagent Trainer`) or let the script build it automatically when Unity Editor is closed.
2. Run the 5-stage sequential self-play script (`WIP-Launch` 40k → `WIP-Begin` 100k → `WIP-Middle` 200k → `WIP-Late` 400k → `WIP-META` 800k steps):

```powershell
powershell -ExecutionPolicy Bypass -File Tools/MlAgentsTraining/RunLongWipSelfPlayTraining.ps1
```

Optional flags: `-CleanPreviousData` (purge old `results/`, `archive/`, and `MetaTierlists/` before starting), `-StartFromStage <Launch|Begin|Middle|Late|META>`, `-Resume`, `-Force`, `-DryRun`.
