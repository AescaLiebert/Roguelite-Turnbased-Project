#if UNITY_EDITOR
using System;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;
using FightingAllstar.Core.Studio;
using FightingAllstar.Presentation.Combat;
using FightingAllstar.Presentation.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.EditorTools
{
    public static class FriendlyMatchChecks
    {
        [MenuItem("Fighting Allstar/Validate Friendly Match")]
        public static void RunMenu()
        {
            var count = Run();
            Debug.Log($"PASS: {count} Friendly Match assertions.");
        }

        public static void RunBatch()
        {
            try
            {
                var count = Run();
                Debug.Log($"PASS: {count} Friendly Match assertions.");
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError("FAIL FriendlyMatchChecks: " + ex);
                EditorApplication.Exit(1);
            }
        }

        public static int Run()
        {
            var checks = 0;
            void Check(bool ok, string message)
            {
                if (!ok) throw new InvalidOperationException("FriendlyMatch: " + message);
                checks++;
            }

            // 1. Assets exist and load cleanly.
            var friendlyUxml = Resources.Load<VisualTreeAsset>("UI/FriendlyMatch");
            var friendlyUss = Resources.Load<StyleSheet>("UI/FriendlyMatchStyles");
            var playModesUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/Project/UI/PlayModes.uxml");
            Check(friendlyUxml != null && friendlyUss != null, "FriendlyMatch UXML and USS must load from Resources/UI.");
            Check(playModesUxml != null, "PlayModes.uxml must exist.");

            var playTree = playModesUxml.CloneTree();
            Check(playTree.Q<Button>("play-friendly") != null, "PlayModes must expose play-friendly launch button.");
            Check(playTree.Q<Button>("play-dungeon") != null, "PlayModes must preserve play-dungeon button.");
            Check(playTree.Q(className: "play-mode-tournament")?.Q<Button>() == null, "Tournament card must remain button-less.");

            // 2. Setup model: formation, duplicates, mirror matches, Lv, Ult Tier, Artifacts, Opening State.
            var ready = CharacterObjectRegistrySO.LoadAll().Where(c => c != null && c.RuntimeReady).ToList();
            Check(ready.Count >= 2, "Need at least 2 runtime-ready fighters in registry to verify Friendly Match.");

            var setup = new FriendlyMatchSetup();
            setup.EnsureInitialized(ready);
            Check(setup.CanLaunch, "Default Friendly Match setup must be launchable.");
            Check(setup.Allies[0].Occupied && setup.Enemies[0].Occupied, "Default setup occupies POS 1 on both squads.");

            // Mirror match allowed (same fighter on Allies and Enemies), duplicate on same squad rejected.
            Check(setup.AssignFighter(true, 0, ready[0]), "Assign fighter to Ally POS 1.");
            Check(setup.AssignFighter(false, 0, ready[0]), "Mirror match must allow the same fighter on Opponent POS 1.");
            Check(!setup.AssignFighter(true, 1, ready[0]), "Cannot assign duplicate fighter on the same squad.");
            Check(setup.AssignFighter(true, 1, ready[1]), "Assign second distinct fighter to Ally POS 2.");

            // Level, Ultimate Tier, and Artifact progression impact stats and CC.
            var allySlot = setup.Allies[0];
            var baseStats = setup.ResolveSlotStats(true, 0);
            allySlot.Level = 90;
            allySlot.Tier = 5;
            var highStats = setup.ResolveSlotStats(true, 0);
            Check(highStats.MaxHealth > baseStats.MaxHealth && highStats.Attack > baseStats.Attack &&
                  highStats.CombatClass > baseStats.CombatClass,
                "Raising Level to 90 and Ultimate Tier to C5 must increase resolved stats and CC.");

            var flower = setup.EquipOrUpdateArtifact(allySlot, ArtifactSlot.Flower, ArtifactSet.Striker, ArtifactRarity.SSR, StatId.MaxHealth, 0);
            var feather = setup.EquipOrUpdateArtifact(allySlot, ArtifactSlot.Feather, ArtifactSet.Striker, ArtifactRarity.SSR, StatId.Attack, 20);
            Check(allySlot.Artifacts.Count == 2 && flower.MainStat.Stat == StatId.MaxHealth && feather.MainStat.Stat == StatId.Attack,
                "Artifacts must equip cleanly with valid main stats.");
            var gearedStats = setup.ResolveSlotStats(true, 0);
            Check(gearedStats.Attack > highStats.Attack && gearedStats.MaxHealth > highStats.MaxHealth,
                "Equipped Striker artifacts (including 2-piece set bonus) must increase Attack and Max Health.");

            // Upgrading level on same piece preserves its piece identity and increases main stat.
            var previousId = flower.InstanceId;
            var upgradedFlower = setup.EquipOrUpdateArtifact(allySlot, ArtifactSlot.Flower, ArtifactSet.Striker, ArtifactRarity.SSR, StatId.MaxHealth, 20);
            Check(upgradedFlower.InstanceId == previousId && upgradedFlower.Level == 20 && upgradedFlower.MainStat.Value > flower.MainStat.Value,
                "Applying level on the same artifact piece must preserve instance identity and scale stats.");
            var finalStats = setup.ResolveSlotStats(true, 0);
            Check(finalStats.MaxHealth > gearedStats.MaxHealth,
                "Upgrading Flower from +0 to +20 must increase resolved Max Health.");

            // Opening state overrides & Match Rules flow into BattleLabSimulation.
            allySlot.Hp = 75;
            allySlot.Gauge = 4;
            allySlot.Shield = 500;
            setup.FirstTurn = BattleLabFirstTurn.Opponent;
            setup.PassiveMode = BattleModeMask.PvE;
            setup.ExpertOpponent = true;
            setup.StageIndex = 1;
            Check(setup.StageScene == "BattleTeyvat", "Stage index 1 selects BattleTeyvat.");

            var config = setup.BuildConfiguration();
            var battle = BattleLabSimulation.Create(config, out var encounter);
            Check(battle.Mode == BattleModeMask.PvE && battle.ActingSide == TeamSide.Opponent,
                "Battle simulation honors PassiveMode and FirstTurn.");
            var spawnedAlly = battle.Player.Fighters[0];
            var expectedHp = Math.Max(1, (int)((long)finalStats.MaxHealth * 75 / 100));
            Check(spawnedAlly.Level == 90 && spawnedAlly.ConstellationTier == 5 &&
                  spawnedAlly.Definition.ArtifactLoadout.Count == 2 &&
                  spawnedAlly.PowerGauge == 4 && spawnedAlly.Shield >= 500 &&
                  encounter.PlayerTeam[0].CurrentHealth == expectedHp,
                $"Level({spawnedAlly.Level}), UltTier({spawnedAlly.ConstellationTier}), Artifacts({spawnedAlly.Definition.ArtifactLoadout.Count}), HP({encounter.PlayerTeam[0].CurrentHealth}/{expectedHp}), Gauge({spawnedAlly.PowerGauge}), Shield({spawnedAlly.Shield}) must reach the authoritative BattleState.");

            // Reserve-only squad cannot launch.
            setup.Swap(false, 0, false, FriendlyMatchSetup.ReservePosition);
            Check(!setup.CanLaunch, "Squad with only a SUB fighter must not be launchable.");
            setup.Swap(false, FriendlyMatchSetup.ReservePosition, false, 0);
            Check(setup.CanLaunch, "Swapping fighter back to active slot restores launchability.");

            // 3. BattleLabContext Friendly Match handoff & exit isolation.
            var exitInvoked = false;
            BattleLabContext.PrepareFriendlyMatch(config, () => exitInvoked = true, expertOpponent: true);
            Check(BattleLabContext.IsReady && BattleLabContext.IsFriendlyMatch && BattleLabContext.ExpertOpponent,
                "PrepareFriendlyMatch sets Friendly Match flags.");
            BattleLabContext.Exit();
            Check(exitInvoked && !BattleLabContext.IsReady && !BattleLabContext.IsFriendlyMatch,
                "Friendly Match Exit invokes return callback and clears volatile BattleLabContext.");

            // 4. UI instantiation smoke test.
            var host = new VisualElement();
            FriendlyMatchView.Show(host);
            Check(FriendlyMatchView.IsOpen(host), "FriendlyMatchView.Show mounts the setup overlay.");
            Check(host.Q("friendly-allies") != null && host.Q("friendly-enemies") != null &&
                  host.Q<Button>("friendly-launch") != null && host.Q("friendly-slot-inspector") != null &&
                  host.Q<Button>("friendly-tab-artifacts") != null && host.Q<Button>("friendly-tier-5") != null &&
                  host.Q<Button>("friendly-level-preset-1") != null && host.Q<Button>("friendly-level-preset-50") != null &&
                  host.Q<Button>("friendly-level-preset-90") != null && host.Q<IntegerField>() == null &&
                  host.Q("friendly-stat-summary")?.childCount == 4 && host.Q<DropdownField>("friendly-position") == null,
                "Friendly Match renders three level presets, tier, four basic stats, artifacts and launch controls.");
            FriendlyMatchView.Close(host);
            Check(!FriendlyMatchView.IsOpen(host), "FriendlyMatchView.Close removes the overlay.");

            return checks;
        }
    }
}
#endif
