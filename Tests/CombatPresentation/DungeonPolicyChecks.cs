using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Contracts.Meta;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Meta;
using FightingAllstar.Core.Run;

internal static partial class BattlePlaybackChecks
{
    private static void DungeonPolicyChecks()
    {
        for (var phase = 1; phase <= 9; phase++)
            for (var sub = 0; sub <= 4; sub++)
            {
                var profile = DungeonProfile.Filtered("series.kof", phase, sub);
                var fighter = new CharacterDefinition { CategoryId = phase * 1000 + sub * 100 + 99, SeriesId = "series.kof96", TraitIds = { "trait.series-kof" } };
                Check(profile.Accepts(fighter), "Phase category should match.");
                Check(profile.Clone().Accepts(fighter.Clone()), "Clones lost category filters.");
                for (var earlierPhase = 1; earlierPhase <= phase; earlierPhase++)
                    for (var earlierSub = 0; earlierSub <= 4; earlierSub++)
                    {
                        var candidate = new CharacterDefinition { CategoryId = earlierPhase * 1000 + earlierSub * 100 + 99, TraitIds = { "trait.kof" } };
                        Check(profile.Accepts(candidate) == (earlierPhase < phase || earlierSub <= sub), "Stage cutoff does not follow the ID order.");
                    }
                fighter.CategoryId += 100;
                Check(!profile.Accepts(fighter), "Future or invalid sub-phase leaked into the stage cutoff.");
                fighter.CategoryId -= 100; fighter.TraitIds.Clear(); fighter.SeriesId = "series.kof";
                Check(!profile.Accepts(fighter), "Other series leaked into category.");
            }
        var season2Begin = DungeonProfile.Filtered("series.kof", 4, 1);
        foreach (var id in new[] { 1000, 1499, 2000, 2499, 3000, 3499, 4000, 4099, 4100, 4199 })
            Check(season2Begin.Accepts(new CharacterDefinition { CategoryId = id, TraitIds = { "trait.series-kof" } }), "Season 2 Begin lost a current or past character: " + id);
        foreach (var id in new[] { 0, 999, 1500, 1999, 2500, 3500, 4200, 5000, 9500, 10000 })
            Check(!season2Begin.Accepts(new CharacterDefinition { CategoryId = id, TraitIds = { "trait.series-kof" } }), "Future or malformed ID accepted: " + id);
        var openCircuit = DungeonProfile.Filtered(null, 4, 1);
        Check(openCircuit.SeriesId == null && openCircuit.Id == "dungeon.filter:*:4:1", "Open Circuit must persist an all-series cutoff.");
        Check(openCircuit.Accepts(new CharacterDefinition { CategoryId = 1000, SeriesId = "series.tekken" }), "Open Circuit excluded a past fighter from another series.");
        Check(!openCircuit.Accepts(new CharacterDefinition { CategoryId = 4200, SeriesId = "series.tekken" }), "Open Circuit ignored its stage cutoff.");
        Check(DungeonProfile.Filtered("*", 4, 1).Clone().Accepts(new CharacterDefinition { CategoryId = 4199, SeriesId = "series.genshin-impact" }), "Restored all-series policy lost the cutoff.");
        var catalog = new List<CharacterDefinition>();
        for (var i = 0; i < 8; i++)
        {
            var fighter = Fighter("filter-" + i);
            fighter.RuntimeReady = true; fighter.SourceId = "source." + i;
            fighter.PassiveId = "passive." + i; fighter.SeriesId = "series.kof";
            fighter.TraitIds.Add("trait.series-kof");
            fighter.CategoryId = 1001 + i;
            for (var tier = 1; tier < 6; tier++)
                fighter.UltimateTiers.Add(new UltimateTierDefinition { Tier = tier, Effect = fighter.UltimateTiers[0].Effect.Clone() });
            catalog.Add(fighter);
        }
        var other = catalog[0].Clone(); other.Id = "other"; other.CategoryId = 1100; catalog.Add(other);
        var policy = DungeonProfile.Filtered("series.kof", 1, 0);
        DungeonMetaChecks(policy, catalog);
        string Fingerprint(List<RouteNodeState> nodes) => string.Join("|", nodes.Select(n => n.Id + n.Type +
            string.Join(",", n.EnemyTeamSnapshot.Select(e => e.DefinitionId + ":" + e.FormationSlot + ":" + e.IsReserve))));
        var original = RouteGenerator.Generate(policy, catalog, 0, 7);
        Check(Fingerprint(original) == Fingerprint(RouteGenerator.Generate(policy, catalog, 0, 7)), "Same seed changed route or formation.");
        Check(Fingerprint(original) != Fingerprint(RouteGenerator.Generate(policy, catalog, 0, 8)), "New seed did not change formations.");
        foreach (var node in original.Where(n => n.EnemyTeamSnapshot.Count > 0))
        {
            Check(node.EnemyTeamSnapshot.Count == 4, "Enemy team must have four fighters.");
            Check(node.EnemyTeamSnapshot.Select(e => e.DefinitionId).Distinct().Count() == 4, "Enemy definitions repeat.");
            Check(node.EnemyTeamSnapshot.Count(e => e.IsReserve) == 1, "Enemy reserve missing.");
            Check(node.EnemyTeamSnapshot.All(e => policy.Accepts(e.Definition)), "Enemy category leak.");
        }
        var run = DungeonRunEngine.CreateRun("filter-run", "test", "start", policy, 0, 7, "v1", "hash",
            new List<RunFighterSeed>(), catalog, deferFormation: true);
        Check(run.Roster.Count == 0 && run.Status == RunStatus.InProgress && run.CurrentNodeId == "r0n0", "Map must open before formation or battle.");
        run.Formation[0] = "owned-test";
        var saved = SnapshotJson.Serialize(run);
        var loaded = SnapshotJson.Deserialize<RunState>(saved);
        Check(loaded.Seed == run.Seed && loaded.Formation[0] == "owned-test", "Run seed or formation lost on save.");
        Check(Fingerprint(loaded.Nodes) == Fingerprint(run.Nodes), "Saved enemy formations changed on load.");
        Check(SnapshotJson.Serialize(loaded) == saved, "Snapshot serialization is not stable.");
        var nested = new EffectConditionDefinition { Tag = "root" };
        var cursor = nested;
        for (var depth = 0; depth < 20; depth++)
        {
            var child = new EffectConditionDefinition { Tag = "depth-" + depth };
            cursor.Children.Add(child); cursor = child;
        }
        var loadedCondition = SnapshotJson.Deserialize<EffectConditionDefinition>(SnapshotJson.Serialize(nested));
        for (var depth = 0; depth < 20; depth++)
        {
            Check(loadedCondition.Children.Count == 1, "Nested condition truncated at " + depth);
            loadedCondition = loadedCondition.Children[0];
            Check(loadedCondition.Tag == "depth-" + depth, "Nested condition data changed.");
        }
        var legacy = SnapshotJson.Deserialize<RunState>("{\"RunId\":\"legacy\",\"Seed\":7,\"Status\":0,\"Roster\":[],\"Nodes\":[]}");
        Check(legacy.RunId == "legacy" && legacy.Seed == 7, "Legacy Unity field JSON cannot be loaded.");
        var clone = run.Clone(); clone.Formation[0] = "other";
        Check(run.Formation[0] == "owned-test", "Run formation clone aliases the save.");
        var rejected = false;
        Check(RouteGenerator.Generate(DungeonProfile.Filtered("series.kof", 9, 4), catalog, 0, 1).Count > 0,
            "Later stage should generate a route using past characters.");
        try { RouteGenerator.Generate(DungeonProfile.Filtered("series.missing", 9, 4), catalog, 0, 1); }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "Empty category must not fall back to the full catalog.");
    }

    private static void DungeonMetaChecks(DungeonProfile policy, List<CharacterDefinition> catalog)
    {
        var meta = new TeamMetaSnapshot { Status = MetaBucketStatus.AiSeededOnly,
            BucketKey = TeamMetaKeyRules.BuildBucketKey(policy, "test") };
        var rates = new[] { 4749, 4750, 5250, 5251, 5750, 6250, 6251, 7250 };
        for (int i = rates.Length - 1; i >= 0; i--)
        {
            var slots = Enumerable.Range(0, 4).Select(j => catalog[(i + j) % 8].Id).ToArray();
            meta.Teams.Add(new TeamMetaEntry { RecommendedSlots = slots, AiMatchCount = 40,
                AiWinRateBp = rates[i], CompositeScoreBp = 9000 - 1000 * i });
        }
        var valid = meta.Teams.AsEnumerable().Reverse().ToArray();
        meta.Teams.Add(null);
        meta.Teams.Add(new TeamMetaEntry { RecommendedSlots = new[] { "invalid" }, AiMatchCount = 20 });
        meta.Teams.Add(new TeamMetaEntry { RecommendedSlots = new[] { "other", catalog[1].Id, catalog[2].Id, catalog[3].Id }, AiMatchCount = 20 });
        for (int level = 1; level <= 5; level++)
        {
            var difficulty = DungeonDifficulty.BonusPercent(level);
            var run = DungeonRunEngine.CreateRun("ranked", "player", "start", policy, difficulty, 7, "test", "hash",
                Array.Empty<RunFighterSeed>(), catalog, deferFormation: true, meta: meta);
            foreach (var node in run.Nodes.Where(n => DungeonRewards.IsBattle(n.Type)))
            {
                var target = node.Type == RouteNodeType.Boss ? 7000 : node.Type == RouteNodeType.Elite ? 6000 : 5000;
                var team = valid.Single(t => node.EnemyTeamSnapshot.Select(e => e.DefinitionId).SequenceEqual(t.RecommendedSlots));
                Check(Math.Abs(team.AiWinRateBp - target) <= 250 && node.EnemyTeamSnapshot[3].IsReserve,
                    "META teams must stay within 2.5 percentage points of their stage target and preserve the reserve.");
                Check(node.TacticalTag.Contains((team.AiWinRateBp / 100m).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "%"),
                    "The route preview must show the actual team win rate.");
            }
            Check(SnapshotJson.Serialize(run.Nodes) == SnapshotJson.Serialize(RouteGenerator.Generate(policy, catalog, difficulty, 7, meta, "test")),
                "Seeded META routes should replay exactly.");
        }
        var fallback = SnapshotJson.Serialize(RouteGenerator.Generate(policy, catalog, 0, 7));
        Check(fallback == SnapshotJson.Serialize(RouteGenerator.Generate(policy, catalog, 0, 7, meta, "other-version")),
            "Mismatched META content must preserve the original route RNG.");
        meta.Teams.RemoveAll(t => valid.Contains(t) && t != valid[0] && t != valid[6]);
        foreach (var node in RouteGenerator.Generate(policy, catalog, 25, 7, meta, "test").Where(n => DungeonRewards.IsBattle(n.Type)))
        {
            var nearest = node.Type == RouteNodeType.Battle ? valid[0] : valid[6];
            Check(node.EnemyTeamSnapshot.Select(e => e.DefinitionId).SequenceEqual(nearest.RecommendedSlots),
                "A sparse META bucket must use the nearest legal team when the target window is empty.");
        }
        meta.Teams.RemoveAll(t => valid.Contains(t));
        Check(fallback == SnapshotJson.Serialize(RouteGenerator.Generate(policy, catalog, 0, 7, meta, "test")),
            "Stale or out-of-phase META teams must not affect the original generator.");
    }
}
