using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FightingAllstar.Contracts.Meta;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Meta;

namespace FightingAllstar.Core.Run
{
    public static class RouteGenerator
    {
        public const int CurrentGeneratorVersion = 6;
        private const int RequiredRows = 9;
        private const int WinRateToleranceBp = 250;

        public static List<RouteNodeState> Generate(DungeonProfile profile, IReadOnlyList<CharacterDefinition> catalog,
            int difficultyBonusPercent, ulong seed, TeamMetaSnapshot meta = null, string contentVersion = TeamMetaKeyRules.DefaultContentVersion)
        {
            ValidateProfile(profile, catalog, difficultyBonusPercent);
            var pool = EligibleCandidates(profile, catalog);
            var ranked = RankedTeams(profile, pool, meta, contentVersion);
            var templates = ValidateFormationTemplates(profile, pool);
            var rng = new DeterministicRandom(seed);
            var seriesDungeon = profile.Mode == DungeonMode.SeriesDungeon;
            var stageCount = seriesDungeon ? DungeonDifficulty.SeriesStageCount(DungeonDifficulty.Level(difficultyBonusPercent)) : 0;
            var rows = seriesDungeon ? SeriesRows(stageCount) : profile.Rows;
            var nodes = new List<RouteNodeState>();
            foreach (var row in rows)
            {
                var choices = (RouteNodeType[])row.Choices.Clone();
                if (profile.Phase > 0 && !seriesDungeon)
                    for (var i = choices.Length - 1; i > 0; i--)
                    {
                        var j = rng.Next(i + 1);
                        var type = choices[i]; choices[i] = choices[j]; choices[j] = type;
                    }
                for (var column = 0; column < row.Choices.Length; column++)
                {
                    var node = new RouteNodeState { Id = "r" + row.Row + "n" + column, Row = row.Row, Column = column,
                        Type = choices[column], Progress = RouteNodeProgress.Locked };
                    if (node.Type == RouteNodeType.Battle || node.Type == RouteNodeType.Elite || node.Type == RouteNodeType.Boss)
                        node.EnemyTeamSnapshot = GenerateEnemyTeam(node, profile, pool, ranked, templates, difficultyBonusPercent, rng);
                    if (!seriesDungeon && (node.Type == RouteNodeType.Boon || node.Type == RouteNodeType.Elite))
                        node.StatBoost = DungeonStatBoost.Generate(seed, node.Id);
                    nodes.Add(node);
                }
            }

            foreach (var node in nodes)
                if (node.Row + 1 < rows.Count && !(seriesDungeon && node.Type == RouteNodeType.Boon))
                    foreach (var successor in nodes)
                        if (successor.Row == node.Row + 1)
                        {
                            var fromLane = node.Column - (rows[node.Row].Choices.Length - 1) / 2f;
                            var toLane = successor.Column - (rows[successor.Row].Choices.Length - 1) / 2f;
                            if (seriesDungeon || profile.Phase == 0 || Math.Abs(fromLane - toLane) <= 1f)
                                node.OutgoingNodeIds.Add(successor.Id);
                        }

            if (!ValidateGraph(nodes, out var graphError, profile.Mode == DungeonMode.SeriesChallengeBoss, stageCount))
                throw new InvalidOperationException(graphError);
            var start = nodes.Find(node => node.Row == 0 && node.Type == RouteNodeType.Start);
            start.Progress = RouteNodeProgress.Completed;
            foreach (var id in start.OutgoingNodeIds) nodes.Find(node => node.Id == id).Progress = RouteNodeProgress.Reachable;
            return nodes;
        }

        private static List<RouteRowDefinition> SeriesRows(int stageCount)
        {
            var rows = new List<RouteRowDefinition> { new RouteRowDefinition { Choices = new[] { RouteNodeType.Start } } };
            for (var stage = 1; stage <= stageCount; stage++)
                rows.Add(new RouteRowDefinition { Row = stage, Choices = stage % 3 == 0
                    ? new[] { RouteNodeType.Boss, RouteNodeType.Boon }
                    : new[] { RouteNodeType.Battle, RouteNodeType.Elite, RouteNodeType.Boon } });
            return rows;
        }

        public static bool ValidateGraph(IReadOnlyList<RouteNodeState> nodes, out string error, bool seriesChallengeBoss = false,
            int seriesStageCount = 0)
        {
            error = null;
            if (nodes == null || nodes.Count == 0) { error = "Route has no nodes."; return false; }
            var byId = new Dictionary<string, RouteNodeState>(StringComparer.Ordinal);
            var seriesDungeon = seriesStageCount > 0;
            var requiredRows = seriesDungeon ? seriesStageCount + 1 : seriesChallengeBoss ? 2 : RequiredRows;
            if (seriesChallengeBoss && (nodes.Count != 2 || nodes[0].Type != RouteNodeType.Start || nodes[1].Type != RouteNodeType.Boss))
            { error = "Series Challenge requires one Start and one Boss."; return false; }
            var rowCounts = new int[requiredRows];
            foreach (var node in nodes)
            {
                if (node == null || string.IsNullOrWhiteSpace(node.Id) || byId.ContainsKey(node.Id)) { error = "Route contains a missing or duplicate node id."; return false; }
                if (node.Row < 0 || node.Row >= requiredRows) { error = "Route node is outside the floor."; return false; }
                byId.Add(node.Id, node);
                rowCounts[node.Row]++;
            }
            for (var row = 0; row < rowCounts.Length; row++)
                if (rowCounts[row] == 0) { error = "Route has an empty row " + row + "."; return false; }
            if (seriesDungeon)
            {
                foreach (var row in SeriesRows(seriesStageCount))
                {
                    var cards = nodes.Where(n => n.Row == row.Row).Select(n => n.Type).OrderBy(type => type);
                    if (!cards.SequenceEqual(row.Choices.OrderBy(type => type)))
                    { error = "Series stage has invalid card choices at stage " + row.Row + "."; return false; }
                }
            }
            var starts = 0;
            var bosses = 0;
            var rests = 0;
            foreach (var node in nodes)
            {
                if (node.Row == 0 && node.Type == RouteNodeType.Start) starts++;
                if (node.Row == requiredRows - 1 && node.Type == RouteNodeType.Boss) bosses++;
                if (node.Type == RouteNodeType.Rest) rests++;
                foreach (var id in node.OutgoingNodeIds)
                {
                    if (!byId.TryGetValue(id, out var next) || next.Row != node.Row + 1)
                    { error = "Route edges must point to an existing node in the next row."; return false; }
                }
                var optionalBoon = seriesDungeon && node.Type == RouteNodeType.Boon;
                if (node.Row < requiredRows - 1 && !optionalBoon && node.OutgoingNodeIds.Count == 0)
                { error = "Every non-final route node must lead to the next row."; return false; }
                if (new HashSet<string>(node.OutgoingNodeIds, StringComparer.Ordinal).Count != node.OutgoingNodeIds.Count)
                { error = "Route node contains a duplicate outgoing edge."; return false; }
                if (seriesDungeon && node.OutgoingNodeIds.Count != (optionalBoon || node.Row == seriesStageCount ? 0 : rowCounts[node.Row + 1]))
                { error = "Each Series encounter must lead to every card in the next stage."; return false; }
            }
            var regularRoute = !seriesDungeon && !seriesChallengeBoss;
            if (starts != 1 || bosses < 1 || regularRoute && rests < 1) { error = "Route needs one start, a boss, and a Rest on regular routes."; return false; }
            if (regularRoute && !CanReach(nodes, byId, startsWithRest: true)) { error = "Route has no Start→Rest→Boss path."; return false; }
            if (!CanReach(nodes, byId, startsWithRest: false)) { error = "Route has no Start→Boss path."; return false; }
            return true;
        }

        private static void ValidateProfile(DungeonProfile profile, IReadOnlyList<CharacterDefinition> catalog, int difficulty)
        {
            if (profile == null || string.IsNullOrWhiteSpace(profile.Id)) throw new ArgumentException("A stable dungeon profile id is required.");
            if (profile.GeneratorVersion != CurrentGeneratorVersion) throw new InvalidOperationException("Unsupported route generator version.");
            if (difficulty < 0 || difficulty > 100 || difficulty % 5 != 0) throw new ArgumentOutOfRangeException(nameof(difficulty), "Difficulty must be 0-100 in five-point steps.");
            if (profile.Mode == DungeonMode.SeriesChallengeBoss && string.IsNullOrEmpty(profile.SeriesId))
                throw new InvalidOperationException("A Series Challenge Boss requires a specific series.");
            if (profile.Mode != DungeonMode.SeriesDungeon)
            {
                var requiredRows = profile.Mode == DungeonMode.SeriesChallengeBoss ? 2 : RequiredRows;
                if (profile.Rows == null || profile.Rows.Count != requiredRows) throw new InvalidOperationException("The floor has an invalid row count.");
                for (var row = 0; row < requiredRows; row++)
                    if (profile.Rows[row] == null || profile.Rows[row].Row != row || profile.Rows[row].Choices == null || profile.Rows[row].Choices.Length == 0)
                        throw new InvalidOperationException("Floor rows must be ordered and nonempty.");
                if (profile.Rows[0].Choices.Length != 1 || profile.Rows[0].Choices[0] != RouteNodeType.Start)
                    throw new InvalidOperationException("First route row must contain one Start node.");
                foreach (var type in profile.Rows[requiredRows - 1].Choices)
                    if (type != RouteNodeType.Boss) throw new InvalidOperationException("Final route row only accepts Boss nodes.");
            }
            if (profile.EnemyConstellationTier < 0 || profile.EnemyConstellationTier > 5) throw new InvalidOperationException("Enemy constellation tier must be 0-5.");
            if (profile.PresetTeamChancePercent < 0 || profile.PresetTeamChancePercent > 100)
                throw new InvalidOperationException("Preset team chance must be 0-100 percent.");
            if (profile.DifficultyIncreasePerRowPercent < 0 || profile.DifficultyIncreasePerRowPercent > 100 ||
                profile.EliteDifficultyBonusPercent < 0 || profile.EliteDifficultyBonusPercent > 100 ||
                profile.BossDifficultyBonusPercent < 0 || profile.BossDifficultyBonusPercent > 100)
                throw new InvalidOperationException("Dungeon difficulty increases must be 0-100 percent.");
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            var catalogErrors = ContentValidator.Validate(new ContentCatalog {
                ElementalRules = ElementalRuleSet.CreateDefault(),
                StatusRecipes = StandardEffectDatabase.CreateStatusRecipes(),
                AttackEffectRecipes = StandardEffectDatabase.CreateAttackEffects(),
                Characters = new List<CharacterDefinition>(catalog)
            });
            if (catalogErrors.Count > 0)
                throw new InvalidOperationException("Dungeon catalog is not runtime-ready: " + string.Join("; ", catalogErrors));
            if (profile.Restrictions == null) throw new InvalidOperationException("Dungeon restrictions must be explicit, even when empty.");
            if (!CanBuildEnemyTeam(profile, EligibleCandidates(profile, catalog)))
                throw new InvalidOperationException("The dungeon needs four eligible enemy fighters with distinct character identities that satisfy its restrictions.");
        }

        private static List<EnemyFormationTemplate> ValidateFormationTemplates(DungeonProfile profile, List<CharacterDefinition> candidates)
        {
            if (profile.EnemyFormationTemplates == null) throw new InvalidOperationException("Enemy formation templates must be explicit, even when empty.");
            var templateIds = new HashSet<string>(StringComparer.Ordinal);
            var usable = new List<EnemyFormationTemplate>();
            foreach (var template in profile.EnemyFormationTemplates)
            {
                if (template == null || string.IsNullOrWhiteSpace(template.Id) || !templateIds.Add(template.Id))
                    throw new InvalidOperationException("Enemy formation templates need unique stable ids.");
                if (template.Score < 0) throw new InvalidOperationException("Enemy formation template scores cannot be negative.");
                if (template.Fighters == null || template.Fighters.Count != 4)
                    throw new InvalidOperationException("Each enemy formation template must contain exactly four fighters.");
                var seen = new HashSet<string>(StringComparer.Ordinal);
                var selected = new List<CharacterDefinition>(4);
                foreach (var member in template.Fighters)
                {
                    if (member == null || string.IsNullOrWhiteSpace(member.FighterId) || !seen.Add(member.FighterId))
                        throw new InvalidOperationException("Enemy formation templates need four distinct fighter ids.");
                    if (member.ConstellationTier < -1 || member.ConstellationTier > 5)
                        throw new InvalidOperationException("Formation member constellation tier must be -1-5.");
                    var definition = candidates.Find(character => character.Id == member.FighterId);
                    if (definition == null)
                        throw new InvalidOperationException("Formation template fighter is not eligible for policy " + profile.Id + ": " + member.FighterId);
                    selected.Add(definition);
                }
                foreach (var restriction in profile.Restrictions)
                    if (CountMatching(selected, restriction) < restriction.MinimumCount)
                        throw new InvalidOperationException("Formation template does not satisfy policy restriction: " + template.Id);
                if (TeamIdentityRules.HasUniqueCharacters(selected)) usable.Add(template);
            }
            return usable;
        }

        internal static List<CharacterDefinition> EligibleCandidates(DungeonProfile profile, IReadOnlyList<CharacterDefinition> catalog)
        {
            var candidates = new List<CharacterDefinition>();
            foreach (var character in catalog)
            {
                if (character == null || !character.RuntimeReady || character.BaseStats == null) continue;
                if (!profile.Accepts(character)) continue;
                candidates.Add(character);
            }
            return candidates;
        }

        private static List<EnemyFormationTemplate> RankedTeams(DungeonProfile profile, List<CharacterDefinition> pool,
            TeamMetaSnapshot meta, string contentVersion)
        {
            var ranked = new List<EnemyFormationTemplate>();
            if (meta?.Teams == null || meta.SchemaVersion != 1 ||
                (meta.Status != MetaBucketStatus.AiSeededOnly && meta.Status != MetaBucketStatus.Ready) ||
                meta.BucketKey != TeamMetaKeyRules.BuildBucketKey(profile, contentVersion)) return ranked;

            // Training snapshots can outlive a fighter or a roster policy. Skip stale rows independently.
            var eligible = pool.ToDictionary(c => c.Id, StringComparer.Ordinal);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in meta.Teams)
            {
                if (entry == null || entry.AiMatchCount <= 0 || entry.AiWinRateBp < 0 || entry.AiWinRateBp > 10000 ||
                    !TeamMetaKeyRules.TryCanonicalizeTeam(entry.RecommendedSlots, out var key, out var slots) ||
                    (!string.IsNullOrEmpty(entry.TeamKey) && entry.TeamKey != key) || !seen.Add(key)) continue;
                var team = slots.Select(id => eligible.TryGetValue(id, out var fighter) ? fighter : null).ToList();
                if (!TeamIdentityRules.HasUniqueCharacters(team) ||
                    profile.Restrictions.Any(r => CountMatching(team, r) < r.MinimumCount)) continue;
                ranked.Add(new EnemyFormationTemplate { Id = key, Score = entry.AiWinRateBp,
                    Fighters = team.Select(c => new EnemyFormationMember { FighterId = c.Id }).ToList() });
            }
            return ranked.OrderBy(t => t.Score).ThenBy(t => t.Id, StringComparer.Ordinal).ToList();
        }

        private static EnemyFormationTemplate SelectMetaTeam(RouteNodeType type, List<EnemyFormationTemplate> ranked,
            int difficulty, DeterministicRandom rng)
        {
            var targetBp = type == RouteNodeType.Boss ? 7000 : type == RouteNodeType.Elite ? 6000 : 5000;
            // If the target window is empty, only the closest available win rate qualifies.
            var closest = ranked.Min(team => Math.Abs(team.Score - targetBp));
            var tolerance = Math.Max(WinRateToleranceBp, closest);
            var pool = ranked.FindAll(team => Math.Abs(team.Score - targetBp) <= tolerance);

            // Normal draws uniformly. Easy favors the lower end and harder levels favor
            // the upper end without moving an encounter into another stage's window.
            var level = DungeonDifficulty.Level(difficulty);
            var index = rng.Next(pool.Count);
            if (level == 1) index = Math.Min(index, rng.Next(pool.Count));
            for (var draw = 2; draw < level; draw++)
                index = Math.Max(index, rng.Next(pool.Count));
            return pool[index];
        }

        private static List<EncounterFighterSnapshot> GenerateEnemyTeam(RouteNodeState node, DungeonProfile profile,
            List<CharacterDefinition> pool, List<EnemyFormationTemplate> ranked, List<EnemyFormationTemplate> templates,
            int difficulty, DeterministicRandom rng)
        {
            if (ranked.Count > 0)
            {
                var team = SelectMetaTeam(node.Type, ranked, difficulty, rng);
                node.TacticalTag = "META · AI win rate " + (team.Score / 100m).ToString("0.00", CultureInfo.InvariantCulture) + "%";
                return BuildTeamFromTemplate(node, team, difficulty, profile, pool, rng);
            }

            var template = SelectFormationTemplate(node.Type, profile, templates, rng);
            if (template != null)
                return BuildTeamFromTemplate(node, template, difficulty, profile, pool, rng);

            var selected = new List<CharacterDefinition>(4);
            if (!TryCompleteEnemyTeam(selected, pool, profile.Restrictions, rng))
                throw new InvalidOperationException("Could not construct a legal enemy team.");
            for (var i = selected.Count - 1; i > 0; i--)
            {
                var j = rng.Next(i + 1);
                var swap = selected[i]; selected[i] = selected[j]; selected[j] = swap;
            }

            var result = new List<EncounterFighterSnapshot>(4);
            for (var i = 0; i < 4; i++)
            {
                var constellation = rng.Next(6);
                result.Add(DungeonEnemyFactory.Create(selected[i], node, profile, difficulty, i, constellation, rng));
            }
            return result;
        }

        internal static bool CanBuildEnemyTeam(DungeonProfile profile, List<CharacterDefinition> candidates) =>
            profile.Restrictions != null && TryCompleteEnemyTeam(new List<CharacterDefinition>(4), candidates, profile.Restrictions, null);

        private static bool TryCompleteEnemyTeam(List<CharacterDefinition> selected, List<CharacterDefinition> available,
            List<RosterRestriction> restrictions, DeterministicRandom rng)
        {
            var remaining = 4 - selected.Count;
            if (available.Select(TeamIdentityRules.Identity).Distinct().Count() < remaining) return false;

            RosterRestriction unmet = null;
            foreach (var restriction in restrictions)
            {
                var needed = restriction.MinimumCount - CountMatching(selected, restriction);
                if (needed <= 0) continue;
                if (needed > remaining || available.Where(c => Matches(c, restriction))
                    .Select(TeamIdentityRules.Identity).Distinct().Count() < needed) return false;
                if (unmet == null) unmet = restriction;
            }
            if (remaining == 0) return true;

            // Try alternatives when a variant uses a family needed by another restriction.
            var choices = unmet == null ? new List<CharacterDefinition>(available) : available.FindAll(c => Matches(c, unmet));
            while (choices.Count > 0)
            {
                var index = rng == null ? 0 : rng.Next(choices.Count);
                var fighter = choices[index];
                var identity = TeamIdentityRules.Identity(fighter);
                selected.Add(fighter);
                if (TryCompleteEnemyTeam(selected, available.FindAll(c => TeamIdentityRules.Identity(c) != identity), restrictions, rng))
                    return true;
                selected.RemoveAt(selected.Count - 1);
                choices.RemoveAt(index);
            }
            return false;
        }

        private static EnemyFormationTemplate SelectFormationTemplate(RouteNodeType nodeType, DungeonProfile profile,
            List<EnemyFormationTemplate> templates, DeterministicRandom rng)
        {
            var eligible = new List<EnemyFormationTemplate>();
            foreach (var template in templates)
            {
                if (nodeType == RouteNodeType.Battle && template.UseForBattle ||
                    nodeType == RouteNodeType.Elite && template.UseForElite ||
                    nodeType == RouteNodeType.Boss && template.UseForBoss)
                    eligible.Add(template);
            }
            if (eligible.Count == 0) return null;

            if (nodeType == RouteNodeType.Battle)
            {
                if (rng.Next(100) >= profile.PresetTeamChancePercent) return null;
                return eligible[rng.Next(eligible.Count)];
            }

            var highestScore = int.MinValue;
            foreach (var template in eligible) if (template.Score > highestScore) highestScore = template.Score;
            eligible.RemoveAll(template => template.Score != highestScore);
            return eligible[rng.Next(eligible.Count)];
        }

        private static List<EncounterFighterSnapshot> BuildTeamFromTemplate(RouteNodeState node,
            EnemyFormationTemplate template, int difficulty, DungeonProfile profile, IReadOnlyList<CharacterDefinition> catalog, DeterministicRandom rng)
        {
            var result = new List<EncounterFighterSnapshot>(4);
            for (var i = 0; i < template.Fighters.Count; i++)
            {
                var member = template.Fighters[i];
                var constellation = DungeonDifficulty.Level(difficulty) == 5 || member.ConstellationTier < 0
                    ? rng.Next(6) : member.ConstellationTier;
                result.Add(DungeonEnemyFactory.Create(FindDefinition(catalog, member.FighterId), node, profile,
                    difficulty, i, constellation, rng));
            }
            return result;
        }

        private static CharacterDefinition FindDefinition(IReadOnlyList<CharacterDefinition> catalog, string id)
        {
            foreach (var character in catalog) if (character != null && character.Id == id) return character;
            return null;
        }

        private static bool CanReach(IReadOnlyList<RouteNodeState> nodes, Dictionary<string, RouteNodeState> byId, bool startsWithRest)
        {
            var paths = new Queue<Tuple<string, bool>>();
            foreach (var node in nodes) if (node.Row == 0 && node.Type == RouteNodeType.Start) paths.Enqueue(Tuple.Create(node.Id, false));
            var visited = new HashSet<string>(StringComparer.Ordinal);
            while (paths.Count > 0)
            {
                var path = paths.Dequeue();
                if (!visited.Add(path.Item1 + ":" + path.Item2)) continue;
                var node = byId[path.Item1];
                var hasRest = path.Item2 || node.Type == RouteNodeType.Rest;
                if (node.Type == RouteNodeType.Boss && (!startsWithRest || hasRest)) return true;
                foreach (var id in node.OutgoingNodeIds) paths.Enqueue(Tuple.Create(id, hasRest));
            }
            return false;
        }

        private static int CountMatching(List<CharacterDefinition> characters, RosterRestriction restriction)
        {
            var count = 0;
            foreach (var character in characters) if (Matches(character, restriction)) count++;
            return count;
        }

        private static bool Matches(CharacterDefinition character, RosterRestriction restriction)
        {
            if (restriction == null) return false;
            if (!string.IsNullOrEmpty(restriction.AttributeId) && character.AttributeId != restriction.AttributeId) return false;
            if (!string.IsNullOrEmpty(restriction.TraitId) && (character.TraitIds == null || !character.TraitIds.Contains(restriction.TraitId))) return false;
            return true;
        }

    }
}
