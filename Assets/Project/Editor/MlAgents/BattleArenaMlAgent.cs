using System.IO;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Meta.Rl;
using FightingAllstar.Core.Run;
using FightingAllstar.Presentation.Content;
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
        private const string HeadlessBuildOutputPath = "Builds/HeadlessTrainer/FightingAllstarTrainer.exe";
        private const string CatalogExportPath = "Tools/MlAgentsTraining/content_catalog.json";

        [MenuItem("Tools/Fighting Allstar/Export Content Catalog for META CLI")]
        public static void ExportContentCatalogForCli()
        {
            var catalog = CharacterObjectCatalogBuilder.Load(null);
            var dir = Path.GetDirectoryName(CatalogExportPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            var json = SnapshotJson.Serialize(catalog);
            File.WriteAllText(CatalogExportPath, json);
            Debug.Log("[META CLI] Exported ContentCatalog (" + (catalog?.Characters?.Count ?? 0) +
                " runtime-ready characters, version=" + (catalog?.ContentVersion ?? "default") + ") -> " +
                Path.GetFullPath(CatalogExportPath));
        }

        [MenuItem("Tools/Fighting Allstar/MLagent Training")]
        public static void OpenOrBuildMlAgentTrainingScene()
        {
            if (File.Exists(TrainingScenePath))
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    return;

                EditorSceneManager.OpenScene(TrainingScenePath, OpenSceneMode.Single);
                var existingCoordinator = Object.FindFirstObjectByType<MlAgentsTrainingCoordinator>();
                if (existingCoordinator != null)
                {
                    SelectCoordinator(existingCoordinator);
                    return;
                }
            }

            BuildTrainingScene();
        }

        [MenuItem("Tools/Fighting Allstar/Build Headless ML-Agents Trainer")]
        public static void BuildHeadlessTrainer()
        {
            if (!File.Exists(TrainingScenePath))
                BuildTrainingScene();

            var dir = Path.GetDirectoryName(HeadlessBuildOutputPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { TrainingScenePath },
                locationPathName = HeadlessBuildOutputPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            var report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
                throw new System.InvalidOperationException("Headless ML-Agents Trainer build failed: " + report.summary.result);

            Debug.Log("[ML-Agents] Built Headless Trainer -> " + Path.GetFullPath(HeadlessBuildOutputPath) +
                " (" + report.summary.totalSize + " bytes)");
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
