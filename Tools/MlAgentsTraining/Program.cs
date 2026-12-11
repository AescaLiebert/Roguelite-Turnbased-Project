using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FightingAllstar.Contracts.Meta;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Meta;
using FightingAllstar.Core.Meta.Rl;
using FightingAllstar.Core.Run;
using Newtonsoft.Json;

namespace MlAgentsTrainingRunner
{
    /// <summary>
    /// Headless paired-side AI evaluation & snapshot exporter for Phase/Sub-Phase META Tierlists.
    /// Runs pure FightingAllstar.Core simulations (zero Unity runtime needed) and emits both
    /// AiBucketEvaluationBatch JSON and ready-to-load TeamMetaSnapshot JSON.
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            var series = GetArg(args, "--series", "series.genshin-impact");
            var phase = int.Parse(GetArg(args, "--phase", "2"));
            var subPhase = int.Parse(GetArg(args, "--subphase", "0"));
            var version = GetArg(args, "--version", "scriptable-object-cards-v1");
            var pairs = int.Parse(GetArg(args, "--pairs", "2"));
            var policyName = GetArg(args, "--policy", "fast");
            var outDir = GetArg(args, "--out", Path.Combine("Assets", "StreamingAssets", "MetaTierlists"));
            var catalogPath = GetArg(args, "--catalog", null);

            var profile = DungeonProfile.Filtered(series == "open-circuit" ? null : series, phase, subPhase);
            var catalog = LoadCatalog(catalogPath);
            var eligible = catalog.Where(c => c != null && c.RuntimeReady && c.BaseStats != null && profile.Accepts(c)).ToList();

            var distinctFighters = eligible.Select(TeamIdentityRules.Identity).Distinct().Count();
            if (distinctFighters < 4)
            {
                Console.Error.WriteLine($"Not enough distinct eligible character identities ({distinctFighters}) for {profile.DisplayName}.");
                return 1;
            }

            var genCfg = TeamCandidateGenerationConfig.Default;
            genCfg.MaxTeams = int.Parse(GetArg(args, "--teams", "48"));
            var modeArg = GetArg(args, "--mode", "pve");
            genCfg.PassiveMode = string.Equals(modeArg, "pvp", StringComparison.OrdinalIgnoreCase)
                ? BattleModeMask.PvP
                : string.Equals(modeArg, "all", StringComparison.OrdinalIgnoreCase)
                    ? BattleModeMask.All
                    : BattleModeMask.PvE;
            var candidates = TeamCandidateGenerator.GenerateCandidates(eligible, profile, null, genCfg)
                .Select(c => c.Slots)
                .ToList();
            var cfg = PairedEvaluationConfig.Default;
            cfg.PairedSeedsPerMatchup = Math.Max(1, pairs);
            cfg.MaxOpponentsPerTeam = Math.Min(6, Math.Max(1, candidates.Count - 1));
            IBattlePolicy policy = string.Equals(policyName, "expert", StringComparison.OrdinalIgnoreCase)
                ? (IBattlePolicy)EnemyAiBattlePolicy.Instance
                : string.Equals(policyName, "dungeon", StringComparison.OrdinalIgnoreCase)
                    ? (IBattlePolicy)DungeonFastPlannerPolicy.Instance
                    : FastHeuristicBattlePolicy.Instance;

            Console.WriteLine($"Evaluating {candidates.Count} teams ({policyName} policy) for {profile.DisplayName} ({TeamMetaKeyRules.BuildBucketKey(profile, version)})...");
            var batch = PairedTeamEvaluator.EvaluateBucket(
                profile, version, eligible, candidates, policy,
                baseSeed: 20261208UL, config: cfg, modelVersion: "cli-" + policyName + "-eval-v1",
                onMatchCompleted: (done, total) =>
                {
                    if (done == total || done % 10 == 0)
                        Console.WriteLine($"  Progress: {done}/{total} paired matches completed");
                });

            var rankCfg = TeamMetaRankingConfig.Default;
            rankCfg.MinBucketAiMatches = Math.Min(rankCfg.MinBucketAiMatches, Math.Max(4, batch.Results.Sum(r => r.TotalMatches)));
            rankCfg.MinTeamAiMatches = 2;
            rankCfg.AllowAiSeededColdStart = true;

            var snapshot = TeamMetaRankingEngine.BuildSnapshot(
                profile, version, playerSamples: null, aiEvaluations: batch.Results,
                generatedAtUnixSeconds: batch.EvaluatedAtUnixSeconds, config: rankCfg);

            Directory.CreateDirectory(outDir);
            var safeName = TeamMetaKeyRules.ToSafeFileName(snapshot.BucketKey);
            var snapPath = Path.Combine(outDir, safeName + ".json");
            var evalPath = Path.Combine(outDir, safeName + ".ai_eval.json");

            File.WriteAllText(snapPath, JsonConvert.SerializeObject(snapshot, Formatting.Indented));
            File.WriteAllText(evalPath, JsonConvert.SerializeObject(batch, Formatting.Indented));

            Console.WriteLine($"Exported {snapshot.Teams.Count} ranked teams ({snapshot.TotalAiMatches} total AI matches).");
            Console.WriteLine($"  Snapshot: {snapPath}");
            Console.WriteLine($"  AI Batch: {evalPath}");
            return 0;
        }

        private static List<CharacterDefinition> LoadCatalog(string catalogPath)
        {
            if (!string.IsNullOrWhiteSpace(catalogPath) && File.Exists(catalogPath))
            {
                var loaded = JsonConvert.DeserializeObject<ContentCatalog>(File.ReadAllText(catalogPath));
                if (loaded?.Characters != null && loaded.Characters.Count > 0)
                    return loaded.Characters;
            }
            var defaults = GenshinStarterRoster.Create();
            foreach (var c in defaults)
            {
                if (c.MainPhase == CharacterMainPhase.Unassigned) c.MainPhase = CharacterMainPhase.PreRelease;
                if (c.SubPhase == CharacterSubPhase.Unassigned) c.SubPhase = CharacterSubPhase.Launch;
            }
            return defaults;
        }

        private static string GetArg(string[] args, string flag, string fallback)
        {
            for (var i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            return fallback;
        }
    }
}
