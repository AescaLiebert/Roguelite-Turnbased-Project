using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using FightingAllstar.Core.Run;
using FightingAllstar.Core.Content;
using UnityEngine;

namespace FightingAllstar.Presentation.Route
{
    /// <summary>Offline development persistence only. Online runs must be read from the trusted run service.</summary>
    public sealed class LocalRunStateStore
    {
        private readonly string _path;
        public LocalRunStateStore(string fileName = "fighting-allstar-local-run.json")
        {
            var subjectId = PlayerInventoryService.Instance == null
                ? "guest:local-development"
                : PlayerInventoryService.Instance.SubjectId;
            using (var sha = SHA256.Create())
            {
                var key = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(subjectId ?? "guest:local-development")))
                    .Replace("-", string.Empty).ToLowerInvariant();
                _path = Path.Combine(Application.persistentDataPath, "FightingAllstar", "Profiles", key, fileName);
            }
        }

        public void Save(RunState run)
        {
            if (run == null) throw new ArgumentNullException(nameof(run));
            var directory = Path.GetDirectoryName(_path);
            if (string.IsNullOrEmpty(directory)) throw new InvalidOperationException("Local run profile path has no parent directory.");
            Directory.CreateDirectory(directory);
            var temp = _path + ".tmp";
            var backup = _path + ".bak";
            File.WriteAllText(temp, SnapshotJson.Serialize(run));
            if (!File.Exists(_path))
            {
                File.Move(temp, _path);
                return;
            }
            if (File.Exists(backup)) File.Delete(backup);
            File.Replace(temp, _path, backup);
            try { if (File.Exists(backup)) File.Delete(backup); }
            catch (IOException) { /* The new snapshot is committed; a stale backup is safe to keep. */ }
        }

        public bool TryLoad(out RunState run)
        {
            run = null;
            var backup = _path + ".bak";
            var candidates = new[] { _path, backup };
            foreach (var candidate in candidates)
            {
                if (!File.Exists(candidate)) continue;
                try
                {
                    var json = File.ReadAllText(candidate);
                    run = SnapshotJson.Deserialize<RunState>(json);
                    if (run != null && !string.IsNullOrWhiteSpace(run.RunId))
                    {
                        if (json.IndexOf("\"RewardPhase\"", StringComparison.Ordinal) < 0)
                        {
                            var profile = DungeonFlowContext.GetProfileForId(run.ProfileId);
                            run.RewardPhase = Math.Max(1, profile.Phase);
                            run.RewardSubPhase = profile.SubPhase;
                            run.Mode = profile.Mode == DungeonMode.SeriesChallengeBoss ? profile.Mode : DungeonMode.Route;
                        }
                        if (run.Formation == null || run.Formation.Count != 4 || json.IndexOf("\"Formation\"", StringComparison.Ordinal) < 0)
                        {
                            run.Formation = new System.Collections.Generic.List<string> { "", "", "", "" };
                            if (run.Roster != null)
                                foreach (var fighter in run.Roster)
                                    if (!fighter.IsDefeated && fighter.CurrentHealth > 0 && fighter.OriginalFormationIndex >= 0 && fighter.OriginalFormationIndex < 4)
                                        run.Formation[fighter.OriginalFormationIndex] =
                                            run.Mode == DungeonMode.SeriesDungeon ? fighter.RunFighterId :
                                            PlayerInventoryService.Instance?.FindOwnedByDefinition(fighter.DefinitionId)?.instanceId ?? fighter.RunFighterId;
                        }
                        // Keep legacy routes/enemies/receipts intact while migrating run behavior.
                        if (run.Status == RunStatus.Defeated) run.Status = RunStatus.InProgress;
                        foreach (var fighter in run.Roster)
                            if (fighter.IsDefeated || fighter.CurrentHealth <= 0)
                                for (var slot = 0; slot < run.Formation.Count; slot++)
                                    if (run.Formation[slot] == fighter.RunFighterId || run.Mode != DungeonMode.SeriesDungeon &&
                                        run.Formation[slot] == PlayerInventoryService.Instance?.FindOwnedByDefinition(fighter.DefinitionId)?.instanceId)
                                        run.Formation[slot] = string.Empty;
                        var current = run.FindNode(run.CurrentNodeId);
                        foreach (var node in run.Nodes)
                        {
                            if (run.Mode != DungeonMode.SeriesDungeon &&
                                (node.Type == RouteNodeType.Boon || node.Type == RouteNodeType.Elite) && node.StatBoost == null)
                                node.StatBoost = DungeonStatBoost.Generate(run.Seed, node.Id);
                            else if (run.Mode == DungeonMode.SeriesDungeon && node.Type == RouteNodeType.Boon &&
                                node.Progress == RouteNodeProgress.Completed)
                            {
                                // Older card saves already paid for this offer and marked the slot complete.
                                node.BoonPurchases = Math.Max(1, node.BoonPurchases);
                                node.Progress = current?.Progress == RouteNodeProgress.Completed && current.OutgoingNodeIds.Contains(node.Id)
                                    ? RouteNodeProgress.Reachable : RouteNodeProgress.Bypassed;
                            }
                        }
                        run.DataVersion = 2;
                        return true;
                    }
                    run = null;
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("Local run snapshot could not be read from " + candidate + ": " + exception.Message);
                }
            }
            return false;
        }

        public void Clear()
        {
            try
            {
                if (File.Exists(_path)) File.Delete(_path);
                if (File.Exists(_path + ".bak")) File.Delete(_path + ".bak");
                if (File.Exists(_path + ".tmp")) File.Delete(_path + ".tmp");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Could not completely clear local run snapshot: " + ex.Message);
            }
        }
    }
}
