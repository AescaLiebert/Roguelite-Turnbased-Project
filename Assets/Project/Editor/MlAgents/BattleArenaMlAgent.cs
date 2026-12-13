using System;
using System.IO;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Meta.Rl;
using FightingAllstar.Core.Run;
using FightingAllstar.Runtime.MlAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FightingAllstar.Editor.MlAgents
{
    /// <summary>
    /// Single editor entry point to open (or build if missing) the headless ML-Agents self-play training scene.
    /// Configure target series, phase, sub-phase, and training mode directly on MlAgentsTrainingCoordinator in the Inspector.
    /// </summary>
    public static class TeamMetaEvaluationMenu
    {
        private const string TrainingScenePath = "Assets/Project/Scenes/Training/MlAgentsTeamMetaTraining.unity";
        private const string ManualRegistryAssetPath = "Assets/Resources/Meta/ManualMetaTeamRegistry.asset";
        private const string DefaultTrainerExePath = "Builds/HeadlessTrainer/FightingAllstarTrainer.exe";

        [MenuItem("Tools/Fighting Allstar/MLagent Training")]
        public static void OpenOrBuildMlAgentTrainingScene()
        {
            if (File.Exists(TrainingScenePath))
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    return;

                EditorSceneManager.OpenScene(TrainingScenePath, OpenSceneMode.Single);
                var existingCoordinator = UnityEngine.Object.FindFirstObjectByType<MlAgentsTrainingCoordinator>();
                if (existingCoordinator != null)
                {
                    SelectCoordinator(existingCoordinator);
                    return;
                }
            }

            BuildTrainingScene();
        }

        [MenuItem("Tools/Fighting Allstar/META Manual Team Registry")]
        public static void OpenOrCreateManualTeamRegistry()
        {
            var registry = AssetDatabase.LoadAssetAtPath<ManualMetaTeamRegistrySO>(ManualRegistryAssetPath);
            if (registry == null)
            {
                var dir = Path.GetDirectoryName(ManualRegistryAssetPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                registry = ScriptableObject.CreateInstance<ManualMetaTeamRegistrySO>();
                AssetDatabase.CreateAsset(registry, ManualRegistryAssetPath);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log("[ML-Agents] Created Manual Team Registry at " + ManualRegistryAssetPath);
            }

            Selection.activeObject = registry;
            EditorGUIUtility.PingObject(registry);
        }

        [MenuItem("Tools/Fighting Allstar/Build Headless MLagent Trainer")]
        public static void BuildHeadlessTrainer()
        {
            if (!File.Exists(TrainingScenePath))
                BuildTrainingScene();

            var outputPath = DefaultTrainerExePath;
            var args = Environment.GetCommandLineArgs();
            for (var i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "-trainerOut", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(args[i], "--trainer-out", StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.IsNullOrWhiteSpace(args[i + 1]))
                        outputPath = args[i + 1].Trim();
                    break;
                }
            }

            var outDir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(outDir) && !Directory.Exists(outDir))
                Directory.CreateDirectory(outDir);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { TrainingScenePath },
                locationPathName = outputPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            Debug.Log("[ML-Agents] Building headless Windows trainer -> " + outputPath);
            var report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
            {
                Debug.LogError("[ML-Agents] Headless trainer build failed: " + report.summary.result +
                    " (errors=" + report.summary.totalErrors + ")");
                if (Application.isBatchMode)
                    EditorApplication.Exit(1);
                return;
            }

            Debug.Log("[ML-Agents] Built headless trainer (" + (report.summary.totalSize / (1024f * 1024f)).ToString("F1") +
                " MB) -> " + outputPath);
        }

        private static void BuildTrainingScene()
        {
            var dir = Path.GetDirectoryName(TrainingScenePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var coordObj = new GameObject("MlAgentsTrainingCoordinator");
            var coordinator = coordObj.AddComponent<MlAgentsTrainingCoordinator>();
            coordinator.ConfigureTarget(
                MlAgentsSeriesFilter.OpenCircuitAllSeries,
                CharacterMainPhase.PreRelease,
                CharacterSubPhase.Launch,
                DungeonMode.Route,
                candidateLimit: 96);

            const int arenaCount = 16;
            for (var i = 0; i < arenaCount; i++)
            {
                var arenaObj = new GameObject("SelfPlayArena_" + (i + 1).ToString("D2"));
                arenaObj.transform.SetParent(coordObj.transform, false);
                var arena = arenaObj.AddComponent<SelfPlayBattleArena>();

                var playerAgent = CreateDualAgentChild(arenaObj.transform, "PlayerAgent", coordinator, arena, TeamSide.Player);
                var opponentAgent = CreateDualAgentChild(arenaObj.transform, "OpponentAgent", coordinator, arena, TeamSide.Opponent);

                var arenaSo = new SerializedObject(arena);
                arenaSo.FindProperty("coordinator").objectReferenceValue = coordinator;
                arenaSo.FindProperty("playerAgent").objectReferenceValue = playerAgent;
                arenaSo.FindProperty("opponentAgent").objectReferenceValue = opponentAgent;
                arenaSo.ApplyModifiedPropertiesWithoutUndo();
            }

            EditorSceneManager.SaveScene(scene, TrainingScenePath);
            AssetDatabase.Refresh();
            SelectCoordinator(coordinator);
            Debug.Log("[ML-Agents] Built self-play training scene (" + arenaCount + " dual-agent arenas = " +
                (arenaCount * 2) + " RL agents) -> " + TrainingScenePath);
        }

        private static void SelectCoordinator(MlAgentsTrainingCoordinator coordinator)
        {
            if (coordinator == null) return;
            Selection.activeGameObject = coordinator.gameObject;
            EditorGUIUtility.PingObject(coordinator.gameObject);
        }

        private static BattleArenaMlAgent CreateDualAgentChild(
            Transform parent,
            string name,
            MlAgentsTrainingCoordinator coordinator,
            SelfPlayBattleArena arena,
            TeamSide side)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);

            var bp = obj.AddComponent<BehaviorParameters>();
            bp.BehaviorName = "FightingAllstarTeamPolicy";
            bp.BehaviorType = BehaviorType.Default;
            bp.TeamId = 0;
            bp.BrainParameters.VectorObservationSize = BattleRlEnvironment.ObservationSize;
            bp.BrainParameters.NumStackedVectorObservations = 1;
            bp.BrainParameters.ActionSpec = ActionSpec.MakeDiscrete(BattleRlEnvironment.FlatActionCount);

            var agent = obj.AddComponent<BattleArenaMlAgent>();
            var so = new SerializedObject(agent);
            so.FindProperty("coordinator").objectReferenceValue = coordinator;
            so.FindProperty("selfPlayArena").objectReferenceValue = arena;
            so.FindProperty("controlledSide").enumValueIndex = (int)side;
            so.ApplyModifiedPropertiesWithoutUndo();
            return agent;
        }
    }
}
