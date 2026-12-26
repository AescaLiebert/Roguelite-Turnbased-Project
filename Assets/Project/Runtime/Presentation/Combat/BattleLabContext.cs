using System;
using System.Collections.Generic;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Run;
using FightingAllstar.Core.Studio;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FightingAllstar.Presentation.Combat
{
    public enum BattleLabLaunchSource
    {
        EditorStudio,
        FriendlyMatch
    }

    /// <summary>Volatile lab handoff. Does not touch inventory, runs, rewards, scenes or content assets.</summary>
    public static class BattleLabContext
    {
        [Serializable]
        public sealed class VisualOverride
        {
            public GameObject Prefab;
            public float Scale = 1;
            public float Yaw;
            public ActorPresentationProfile Profile;
        }
        private static readonly Dictionary<string, VisualOverride> visuals = new Dictionary<string, VisualOverride>();
        private static BattleLabConfiguration configuration;
        private static Action onExit;
        public static bool IsReady => configuration != null;
        public static BattleLabLaunchSource LaunchSource { get; private set; }
        public static bool IsFriendlyMatch => IsReady && LaunchSource == BattleLabLaunchSource.FriendlyMatch;
        public static bool ExpertOpponent { get; private set; }
        public static int TurnTimerSeconds { get; private set; }
        public static BattleLabMode Mode => configuration?.Mode ?? BattleLabMode.RealBattle;
        public static ulong Seed { get; private set; }
        public static ulong CardSeed { get; private set; }
        public static BattleState CreateBattle(out EncounterProjection encounter)
        {
            Seed = BattleEntropy.CreateSeed();
            CardSeed = BattleEntropy.CreateSeed();
            return BattleLabSimulation.Create(configuration, out encounter, Seed, CardSeed);
        }
        public static void Prepare(BattleLabConfiguration settings)
        {
            configuration = settings?.Clone() ?? throw new ArgumentNullException(nameof(settings));
            LaunchSource = BattleLabLaunchSource.EditorStudio;
            ExpertOpponent = false;
            TurnTimerSeconds = 0;
            onExit = null;
        }
        public static void PrepareFriendlyMatch(BattleLabConfiguration settings, Action exitHandler = null,
            bool expertOpponent = false, int turnTimerSeconds = 0)
        {
            configuration = settings?.Clone() ?? throw new ArgumentNullException(nameof(settings));
            visuals.Clear();
            LaunchSource = BattleLabLaunchSource.FriendlyMatch;
            ExpertOpponent = expertOpponent;
            TurnTimerSeconds = Math.Max(0, turnTimerSeconds);
            onExit = exitHandler;
        }
        public static void SetVisual(string fighterId, GameObject prefab, float scale, float yaw, ActorPresentationProfile profile = null) => visuals[fighterId] = new VisualOverride { Prefab = prefab, Scale = scale, Yaw = yaw, Profile = profile };
        public static VisualOverride VisualFor(string fighterId) => visuals.TryGetValue(fighterId, out var value) ? value : null;
        public static void ClearVisuals() => visuals.Clear();
        public static void Clear() { configuration = null; Seed = CardSeed = 0; LaunchSource = BattleLabLaunchSource.EditorStudio; ExpertOpponent = false; TurnTimerSeconds = 0; onExit = null; visuals.Clear(); }
        public static void Restart()
        {
            if (!IsReady) return;
            if (IsFriendlyMatch) ScreenMotion.LoadScene(SceneManager.GetActiveScene().name);
            else SceneManager.LoadScene(SceneManager.GetActiveScene().path);
        }
        public static void Exit()
        {
            var customExit = onExit;
            var wasFriendlyMatch = IsFriendlyMatch;
            Clear();
            if (customExit != null)
            {
                customExit();
                return;
            }
            if (wasFriendlyMatch)
            {
                ScreenMotion.LoadScene("MainMenu");
                return;
            }
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            SceneManager.LoadScene("MainMenu");
#endif
        }
    }
}
