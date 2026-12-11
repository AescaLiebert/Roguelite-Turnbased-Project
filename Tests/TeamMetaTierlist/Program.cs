using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FightingAllstar.Contracts.Meta;
using FightingAllstar.Contracts.Security;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Meta;
using FightingAllstar.Core.Meta.Rl;
using FightingAllstar.Core.Run;
using FightingAllstar.Core.Studio;
using FightingAllstar.Server.Application;
using FightingAllstar.Server.Application.Meta;

namespace TeamMetaTierlistChecks
{
    internal static class Program
    {
        private static int _passed;

        private static int Main()
        {
            TestBucketKeyNormalizationAndFileName();
            TestCanonicalTeamKeyActiveOrderVsReserve();
            TestStrictPhaseIsolationNoInheritance();
            TestEmpiricalBayesSmoothingAndCompositeRanking();
            TestColdStartAndNotEnoughDataThresholds();
            TestReactiveSlotFilteringAndOrderPreservation();
            TestStrictRoleMatchAndOwnedOnlyFiltering();
            TestRlEnvironmentPrivacyAndActionMasking();
            TestPairedTeamEvaluatorReproducibility();
            TestServerAggregationAndAntiSpamDedupe().GetAwaiter().GetResult();
            TestPreviousSubPhaseNavigationAndSoftResetCarryover();
            TestPhaseMetaTrendDeltasAndNewFlag();
            TestRlEnvironmentTwoAgentSelfPlay();
            TestPerCharacterTop10PruningAndMaxResultsCap();
            TestSameFourRosterDedupeKeepsHighestRank();
            TestRoleAndRarityAwareGeneratorFindsFullSsrTeam();
            TestTeamCandidateFamilyUniqueness();
            TestEloAndDominanceSeparatesEqualWinRateFourthSlots();
            TestActiveCoreDeduplicationKeepsStrongestFourthSlot();

            Console.WriteLine($"ALL {_passed} TEAM META TIERLIST CHECKS PASSED.");
            return 0;
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("ASSERT FAILED: " + message);
        }

        private static void Pass(string name)
        {
            _passed++;
            Console.WriteLine("  [PASS] " + name);
        }

        private static void TestBucketKeyNormalizationAndFileName()
        {
            var open = DungeonProfile.Filtered(null, 2, 0);
            var openKey = TeamMetaKeyRules.BuildBucketKey(open);
            Assert(openKey == "meta:open-circuit:2:0:route:v1", "Unexpected open-circuit bucket key: " + openKey);

            var genshinBoss = DungeonProfile.SeriesChallengeBoss("series.genshin-impact", 2, 1);
            var bossKey = TeamMetaKeyRules.BuildBucketKey(genshinBoss, "V2");
            Assert(bossKey == "meta:series.genshin-impact:2:1:series-boss:v2", "Unexpected series-boss bucket key: " + bossKey);

            var scLegacy = DungeonProfile.Filtered("series.sc", 1, 4);
            var scKey = TeamMetaKeyRules.BuildBucketKey(scLegacy);
            Assert(scKey == "meta:series.soulcalibur:1:4:route:v1", "Legacy series.sc must normalize to series.soulcalibur: " + scKey);

            var safe = TeamMetaKeyRules.ToSafeFileName(bossKey);
            Assert(!safe.Contains(":") && !safe.Contains("."), "Safe filename must not contain colons or dots: " + safe);
            Pass("BucketKeyNormalizationAndFileName");
        }

        private static void TestCanonicalTeamKeyActiveOrderVsReserve()
        {
            var ok1 = TeamMetaKeyRules.TryCanonicalizeTeam(
                new[] { "fighter.kaeya", "fighter.barbara", "fighter.lumine", "fighter.razor" },
                out var key1, out _);
            var ok2 = TeamMetaKeyRules.TryCanonicalizeTeam(
                new[] { "fighter.lumine", "fighter.kaeya", "fighter.barbara", "fighter.razor" },
                out var key2, out _);
            var ok3 = TeamMetaKeyRules.TryCanonicalizeTeam(
                new[] { "fighter.kaeya", "fighter.barbara", "fighter.razor", "fighter.lumine" },
                out var key3, out _);

            Assert(ok1 && ok2 && ok3, "Valid 4-unit teams must canonicalize.");
            Assert(key1 == key2, "Active permutations must share canonical key.");
            Assert(key1 != key3, "Swapping active with reserve must produce a distinct canonical key.");

            Assert(!TeamMetaKeyRules.TryCanonicalizeTeam(new[] { "a", "b", "c" }, out _, out _), "Partial team must be rejected.");
            Assert(!TeamMetaKeyRules.TryCanonicalizeTeam(new[] { "a", "b", "a", "d" }, out _, out _), "Duplicate fighter must be rejected.");
            Assert(!TeamMetaKeyRules.TryCanonicalizeTeam(new[] { "a", "", "c", "d" }, out _, out _), "Empty slot must be rejected.");
            Pass("CanonicalTeamKeyActiveOrderVsReserve");
        }

        private static void TestStrictPhaseIsolationNoInheritance()
        {
            var prevPhase = DungeonProfile.Filtered("series.genshin-impact", 2, 0);
            var nextPhase = DungeonProfile.Filtered("series.genshin-impact", 2, 1);
            var prevKey = TeamMetaKeyRules.BuildBucketKey(prevPhase);

            var playerSamples = new List<TeamUsageSample>
            {
                new TeamUsageSample { BucketKey = prevKey, Slots = new[] { "f.a", "f.b", "f.c", "f.d" }, RunCount = 120 }
            };
            var aiEvals = new List<AiTeamEvaluationRecord>
            {
                new AiTeamEvaluationRecord { BucketKey = prevKey, Slots = new[] { "f.a", "f.b", "f.c", "f.d" }, Wins = 180, Losses = 60 }
            };

            var prevSnap = TeamMetaRankingEngine.BuildSnapshot(prevPhase, "v1", playerSamples, aiEvals, 1000);
            var nextSnap = TeamMetaRankingEngine.BuildSnapshot(nextPhase, "v1", playerSamples, aiEvals, 1000);

            Assert(prevSnap.Status == MetaBucketStatus.Ready && prevSnap.Teams.Count == 1, "Previous phase should be Ready.");
            Assert(nextSnap.Status == MetaBucketStatus.NotEnoughData && nextSnap.Teams.Count == 0,
                "Next sub-phase MUST NOT inherit previous sub-phase data.");
            Assert(nextSnap.TotalPlayerRuns == 0 && nextSnap.TotalAiMatches == 0, "Next sub-phase totals must remain 0.");
            Pass("StrictPhaseIsolationNoInheritance");
        }

        private static void TestEmpiricalBayesSmoothingAndCompositeRanking()
        {
            var profile = DungeonProfile.Filtered("series.genshin-impact", 2, 0);
            var key = TeamMetaKeyRules.BuildBucketKey(profile);

            // Team 1: Small sample 10/10 (100% raw, shrinks via m=20 prior to (10+10)/30 = 66.67%) + low use
            // Team 2: Large sample 75/100 (75% raw, shrinks via m=20 prior to (75+10)/120 = 70.83%) + high use
            // Team 3: Popular starter 50/100 (50% raw, 50% smoothed) + highest use
            var playerSamples = new List<TeamUsageSample>
            {
                new TeamUsageSample { BucketKey = key, Slots = new[] { "f.a", "f.b", "f.c", "f.d" }, RunCount = 10 },
                new TeamUsageSample { BucketKey = key, Slots = new[] { "f.e", "f.f", "f.g", "f.h" }, RunCount = 80 },
                new TeamUsageSample { BucketKey = key, Slots = new[] { "f.i", "f.j", "f.k", "f.l" }, RunCount = 110 }
            };
            var aiEvals = new List<AiTeamEvaluationRecord>
            {
                new AiTeamEvaluationRecord { BucketKey = key, Slots = new[] { "f.a", "f.b", "f.c", "f.d" }, Wins = 10, Losses = 0, EloRating = 1600 },
                new AiTeamEvaluationRecord { BucketKey = key, Slots = new[] { "f.e", "f.f", "f.g", "f.h" }, Wins = 75, Losses = 25, EloRating = 1720, DisplayArchetype = "Freeze Core" },
                new AiTeamEvaluationRecord { BucketKey = key, Slots = new[] { "f.i", "f.j", "f.k", "f.l" }, Wins = 50, Losses = 50, EloRating = 1500 }
            };

            var snap = TeamMetaRankingEngine.BuildSnapshot(profile, "v1", playerSamples, aiEvals, 2000);
            Assert(snap.Status == MetaBucketStatus.Ready, "Bucket must be Ready.");
            Assert(snap.Teams.Count == 3, "All 3 teams qualify.");
            Assert(snap.Teams[0].DisplayArchetype == "Freeze Core", "High-sample strong + popular team must rank #1 over 10-0 fluke.");
            Assert(snap.Teams[0].Rank == 1 && snap.Teams[1].Rank == 2 && snap.Teams[2].Rank == 3, "Ranks must be 1..3.");
            Assert(snap.Teams[0].AiWinRateBp == 7083, "Expected smoothed winrate 7083 bp, got " + snap.Teams[0].AiWinRateBp);
            Assert(snap.Teams[0].Tier == MetaTier.SPlus, "Top team >= 60% winrate must earn S+.");
            Assert(snap.Teams[1].RecommendedSlots[0] == "f.i" && snap.Teams[1].Badges.Contains(MetaBadgeIds.HighUsage),
                "Highest-use team must rank #2 and receive HIGH_USAGE badge.");
            Assert(snap.Teams[2].RecommendedSlots[0] == "f.a", "Low-sample 10-0 team must rank #3 behind well-sampled teams.");
            Pass("EmpiricalBayesSmoothingAndCompositeRanking");
        }

        private static void TestColdStartAndNotEnoughDataThresholds()
        {
            var profile = DungeonProfile.Filtered("series.kof", 2, 0);
            var key = TeamMetaKeyRules.BuildBucketKey(profile);

            var aiOnly = new List<AiTeamEvaluationRecord>
            {
                new AiTeamEvaluationRecord { BucketKey = key, Slots = new[] { "f.kyo", "f.chin", "f.king", "f.kensou" }, Wins = 140, Losses = 70 }
            };

            // Option A default: AI-seeded cold start allowed
            var aiSeeded = TeamMetaRankingEngine.BuildSnapshot(profile, "v1", null, aiOnly, 3000);
            Assert(aiSeeded.Status == MetaBucketStatus.AiSeededOnly, "Expected AiSeededOnly when AI matches >= 200 and player runs == 0.");
            Assert(aiSeeded.Teams.Count == 1 && aiSeeded.Teams[0].UseRateBp == 0, "AI-seeded entry must have 0 UseRateBp.");

            // Option B strict: disallow AI-seeded cold start
            var strictCfg = TeamMetaRankingConfig.Default;
            strictCfg.AllowAiSeededColdStart = false;
            var strictSnap = TeamMetaRankingEngine.BuildSnapshot(profile, "v1", null, aiOnly, 3000, strictCfg);
            Assert(strictSnap.Status == MetaBucketStatus.NotEnoughData && strictSnap.Teams.Count == 0, "Strict mode must return NotEnoughData.");

            // Insufficient AI matches
            var tinyAi = new List<AiTeamEvaluationRecord>
            {
                new AiTeamEvaluationRecord { BucketKey = key, Slots = new[] { "f.kyo", "f.chin", "f.king", "f.kensou" }, Wins = 5, Losses = 2 }
            };
            var emptySnap = TeamMetaRankingEngine.BuildSnapshot(profile, "v1", null, tinyAi, 3000);
            Assert(emptySnap.Status == MetaBucketStatus.NotEnoughData, "Insufficient AI matches must return NotEnoughData.");
            Pass("ColdStartAndNotEnoughDataThresholds");
        }

        private static void TestReactiveSlotFilteringAndOrderPreservation()
        {
            var profile = DungeonProfile.Filtered("series.genshin-impact", 2, 0);
            var key = TeamMetaKeyRules.BuildBucketKey(profile);

            var samples = new List<TeamUsageSample>
            {
                new TeamUsageSample { BucketKey = key, Slots = new[] { "kaeya", "barbara", "lumine", "razor" }, RunCount = 50 },
                new TeamUsageSample { BucketKey = key, Slots = new[] { "ningguang", "noelle", "fischl", "barbara" }, RunCount = 40 },
                new TeamUsageSample { BucketKey = key, Slots = new[] { "fischl", "kaeya", "razor", "ningguang" }, RunCount = 30 }
            };
            var evals = new List<AiTeamEvaluationRecord>
            {
                new AiTeamEvaluationRecord { BucketKey = key, Slots = new[] { "kaeya", "barbara", "lumine", "razor" }, Wins = 75, Losses = 25 },
                new AiTeamEvaluationRecord { BucketKey = key, Slots = new[] { "ningguang", "noelle", "fischl", "barbara" }, Wins = 65, Losses = 35 },
                new AiTeamEvaluationRecord { BucketKey = key, Slots = new[] { "fischl", "kaeya", "razor", "ningguang" }, Wins = 55, Losses = 45 }
            };
            var snap = TeamMetaRankingEngine.BuildSnapshot(profile, "v1", samples, evals, 4000);

            // 0 slots -> Unfiltered Tierlist (all 3 in exact rank order)
            var unfiltered = TeamSuggestionFilter.Filter(snap, new TeamSuggestionQuery());
            Assert(unfiltered.HasEnoughData && unfiltered.Matches.Count == 3, "0 slots must return full unfiltered tierlist.");
            Assert(unfiltered.Matches[0].Entry.Rank == 1 && unfiltered.Matches[1].Entry.Rank == 2 && unfiltered.Matches[2].Entry.Rank == 3, "Must preserve bucket rank order.");

            // Slot 0 = barbara -> matches team #1 (active) and team #2 (reserve), preserving rank 1 then rank 2
            var barbaraFilter = TeamSuggestionFilter.Filter(snap, new TeamSuggestionQuery
            {
                SlottedFighterIds = new[] { "barbara", null, null, null }
            });
            Assert(barbaraFilter.HasEnoughData && barbaraFilter.Matches.Count == 2, "Barbara should match 2 teams.");
            Assert(barbaraFilter.Matches[0].Entry.Rank == 1 && barbaraFilter.Matches[1].Entry.Rank == 2, "Filtered results must keep actual bucket rank order.");

            // Slot 0 = barbara, Slot 1 = fischl -> only team #2
            var pairFilter = TeamSuggestionFilter.Filter(snap, new TeamSuggestionQuery
            {
                SlottedFighterIds = new[] { "barbara", "fischl", null, null }
            });
            Assert(pairFilter.HasEnoughData && pairFilter.Matches.Count == 1 && pairFilter.Matches[0].Entry.Rank == 2, "Pair filter should isolate rank #2.");

            // Slot 0 = unknown fighter -> Not Enough Data (IsFilterEmpty = true)
            var noMatch = TeamSuggestionFilter.Filter(snap, new TeamSuggestionQuery
            {
                SlottedFighterIds = new[] { "unseen_char", null, null, null }
            });
            Assert(!noMatch.HasEnoughData && noMatch.IsFilterEmpty && !noMatch.IsBucketEmpty, "Unmatched filter must report Not Enough Data (filter empty).");
            Pass("ReactiveSlotFilteringAndOrderPreservation");
        }

        private static void TestStrictRoleMatchAndOwnedOnlyFiltering()
        {
            var snap = new TeamMetaSnapshot
            {
                BucketKey = "meta:series.genshin-impact:2:0:route:v1",
                Status = MetaBucketStatus.Ready,
                Teams = new List<TeamMetaEntry>
                {
                    new TeamMetaEntry { TeamKey = "t1", Rank = 1, RecommendedSlots = new[] { "kaeya", "barbara", "lumine", "razor" } },
                    new TeamMetaEntry { TeamKey = "t2", Rank = 2, RecommendedSlots = new[] { "ningguang", "noelle", "fischl", "barbara" } }
                }
            };

            // StrictRoleMatch with barbara in Reserve (slot 3) -> only t2
            var strictRes = TeamSuggestionFilter.Filter(snap, new TeamSuggestionQuery
            {
                SlottedFighterIds = new[] { null, null, null, "barbara" },
                RoleMatch = TeamSuggestionRoleMatch.StrictRoleMatch
            });
            Assert(strictRes.Matches.Count == 1 && strictRes.Matches[0].Entry.TeamKey == "t2", "StrictRoleMatch must match Reserve slot only.");

            // OwnedOnly + defeated check
            var owned = new HashSet<string>(StringComparer.Ordinal) { "kaeya", "barbara", "lumine", "razor", "ningguang", "noelle", "fischl" };
            var defeated = new HashSet<string>(StringComparer.Ordinal) { "razor" };
            var ownedRes = TeamSuggestionFilter.Filter(snap, new TeamSuggestionQuery
            {
                OwnedOnly = true,
                OwnedFighterIds = owned,
                DefeatedFighterIds = defeated
            });
            Assert(ownedRes.Matches.Count == 1 && ownedRes.Matches[0].Entry.TeamKey == "t2" && ownedRes.Matches[0].CanQuickApply,
                "OwnedOnly must exclude teams with a defeated fighter in the active run.");
            Pass("StrictRoleMatchAndOwnedOnlyFiltering");
        }

        private static void TestRlEnvironmentPrivacyAndActionMasking()
        {
            var chars = GenshinStarterRoster.Create();
            Assert(chars.Count >= 4, "Need at least 4 Genshin starter characters.");

            var labCfg = new BattleLabConfiguration
            {
                Mode = BattleLabMode.RealBattle,
                PassiveMode = BattleModeMask.PvE,
                FirstTurn = BattleLabFirstTurn.Player,
                Seed = 777UL
            };
            for (var i = 0; i < 4; i++)
            {
                labCfg.Actors.Add(new BattleLabFighter { Definition = chars[i].Clone(), Position = i, Level = 40 });
                labCfg.Targets.Add(new BattleLabFighter { Definition = chars[(i + 1) % chars.Count].Clone(), Position = i, Level = 40 });
            }

            var battleA = BattleLabSimulation.Create(labCfg, out _, 777UL, 888UL);
            var battleB = battleA.Clone();
            // Mutate opponent private hand and live RNG in battleB; RL observation & mask MUST remain identical!
            battleB.Opponent.Hand.Reverse();
            battleB.RngState ^= 0x123456789ABCDEFUL;
            battleB.CardRngState ^= 0xFEDCBA987654321UL;

            var envA = new BattleRlEnvironment();
            var envB = new BattleRlEnvironment();
            envA.Reset(battleA, TeamSide.Player, selfPlayMode: false);
            envB.Reset(battleB, TeamSide.Player, selfPlayMode: false);

            var obsA = envA.EncodeObservation();
            var obsB = envB.EncodeObservation();
            var maskA = envA.GetActionMask();
            var maskB = envB.GetActionMask();

            Assert(obsA.Length == BattleRlEnvironment.ObservationSize, "Observation vector must match ObservationSize.");
            Assert(maskA.Length == BattleRlEnvironment.FlatActionCount, "Action mask must match FlatActionCount.");
            Assert(maskA.Any(x => x), "At least one legal action must be unmasked.");

            for (var i = 0; i < obsA.Length; i++)
            {
                Assert(!float.IsNaN(obsA[i]) && !float.IsInfinity(obsA[i]), "Observation must not contain NaN/Infinity.");
                Assert(obsA[i] == obsB[i], "RL observation leaked opponent private hand or live RNG at index " + i);
            }
            for (var i = 0; i < maskA.Length; i++)
            {
                Assert(maskA[i] == maskB[i], "RL action mask leaked opponent private state at index " + i);
            }

            // Step through multiple turns choosing only unmasked legal actions
            var steps = 0;
            while (!envA.IsDone && steps < 45)
            {
                var mask = envA.GetActionMask();
                var action = Array.IndexOf(mask, true);
                Assert(action >= 0, "Legal action must always exist.");
                var res = envA.Step(action, EnemyAiBattlePolicy.Instance);
                Assert(!float.IsNaN(res.Reward), "Step reward must be finite.");
                steps++;
            }
            Assert(steps > 0, "RL environment must advance battle steps cleanly.");
            Pass("RlEnvironmentPrivacyAndActionMasking");
        }

        private static void TestPairedTeamEvaluatorReproducibility()
        {
            var chars = GenshinStarterRoster.Create();
            foreach (var c in chars)
            {
                c.MainPhase = CharacterMainPhase.PreRelease;
                c.SubPhase = CharacterSubPhase.Launch;
            }
            var profile = DungeonProfile.Filtered("series.genshin-impact", 2, 0);
            var candidates = new List<string[]>
            {
                new[] { chars[0].Id, chars[1].Id, chars[2].Id, chars[3].Id },
                new[] { chars[1].Id, chars[2].Id, chars[3].Id, chars[0].Id }
            };

            var cfg = PairedEvaluationConfig.Default;
            cfg.PairedSeedsPerMatchup = 1;
            cfg.MaxOpponentsPerTeam = 1;
            cfg.MaxTurnsPerBattle = 20;

            var run1 = PairedTeamEvaluator.EvaluateBucket(profile, "v1", chars, candidates, EnemyAiBattlePolicy.Instance, 999UL, cfg);
            var run2 = PairedTeamEvaluator.EvaluateBucket(profile, "v1", chars, candidates, EnemyAiBattlePolicy.Instance, 999UL, cfg);

            Assert(run1.Results.Count == 2, "Expected 2 evaluated candidate teams.");
            Assert(run1.Results[0].TotalMatches == 2 && run1.Results[1].TotalMatches == 2, "Paired-side swap must run 2 matches per team.");
            Assert(run1.Results[0].Wins == run2.Results[0].Wins && run1.Results[0].EloRating == run2.Results[0].EloRating,
                "Paired-side evaluation must be deterministically reproducible.");
            Pass("PairedTeamEvaluatorReproducibility");
        }

        private sealed class FakeClock : IServerClock
        {
            public long UtcNowUnixSeconds { get; set; } = 1796745600;
        }

        private sealed class FakeTokenValidator : ITokenIdentityValidator
        {
            public Task<VerifiedIdentity> ValidateAsync(string bearerToken, CancellationToken cancellationToken)
            {
                if (bearerToken == "valid-token")
                    return Task.FromResult(new VerifiedIdentity { SubjectId = "uid-player-1", ExpiresAtUnixSeconds = 2000000000 });
                return Task.FromResult<VerifiedIdentity>(null);
            }
        }

        private static async Task TestServerAggregationAndAntiSpamDedupe()
        {
            var repo = new InMemoryTeamMetaRepository();
            var clock = new FakeClock();
            var validator = new FakeTokenValidator();
            var service = new TeamMetaAggregationService(repo, validator, clock);

            var phase2Launch = DungeonProfile.Filtered("series.genshin-impact", 2, 0);
            var phase2Begin = DungeonProfile.Filtered("series.genshin-impact", 2, 1);
            var bucketLaunch = TeamMetaKeyRules.BuildBucketKey(phase2Launch, "v1");
            var teamA = new[] { "f.a", "f.b", "f.c", "f.d" };
            var teamB = new[] { "f.b", "f.a", "f.c", "f.d" }; // Same canonical team, permuted active slots

            var player1 = new VerifiedIdentity { SubjectId = "uid-1", ExpiresAtUnixSeconds = 2000000000 };
            var player2 = new VerifiedIdentity { SubjectId = "uid-2", ExpiresAtUnixSeconds = 2000000000 };

            // Anti-spam: player 1 submitting same canonical team twice on same UTC day counts only once
            var first = await service.RecordAuthoritativeRunUsageAsync(player1, phase2Launch, "v1", teamA, "run-1", 20, CancellationToken.None);
            var spam = await service.RecordAuthoritativeRunUsageAsync(player1, phase2Launch, "v1", teamB, "run-2", 20, CancellationToken.None);
            var otherPlayer = await service.RecordAuthoritativeRunUsageAsync(player2, phase2Launch, "v1", teamA, "run-3", 20, CancellationToken.None);
            Assert(first && !spam && otherPlayer, "Daily per-player canonical team deduplication must block same-day spam while counting distinct players.");

            // Advance 1 day: same player now counts again
            clock.UtcNowUnixSeconds += 86400;
            var nextDay = await service.RecordAuthoritativeRunUsageAsync(player1, phase2Launch, "v1", teamA, "run-4", 20, CancellationToken.None);
            Assert(nextDay, "Same player on next UTC day should be accepted.");

            await service.IngestAiEvaluationBatchAsync(new AiBucketEvaluationBatch
            {
                BucketKey = bucketLaunch,
                ContentVersion = "v1",
                ModelVersion = "ppo-v1",
                Results = new List<AiTeamEvaluationRecord>
                {
                    new AiTeamEvaluationRecord { BucketKey = bucketLaunch, Slots = teamA, Wins = 15, Losses = 5, EloRating = 1650 }
                }
            }, CancellationToken.None);

            var cfg = TeamMetaRankingConfig.Default;
            cfg.MinBucketPlayerRuns = 3;
            cfg.MinBucketAiMatches = 10;
            cfg.MinTeamPlayerRuns = 1;
            cfg.MinTeamAiMatches = 5;

            var published = await service.RebuildAndPublishBucketAsync(phase2Launch, "v1", rankingConfig: cfg);
            Assert(published.Status == MetaBucketStatus.Ready && published.TotalPlayerRuns == 3 && published.Teams.Count == 1,
                "Server rollup must combine deduplicated player runs with AI evaluations.");

            // Unauthenticated request rejected
            var unauth = await service.GetPublishedTierlistAsync(null, bucketLaunch, CancellationToken.None);
            Assert(!unauth.Succeeded && unauth.Error.Code == "unauthenticated", "Unauthenticated query must fail.");

            // Authenticated read returns published bucket
            var authLaunch = await service.GetPublishedTierlistAsync("valid-token", bucketLaunch, CancellationToken.None);
            Assert(authLaunch.Succeeded && authLaunch.Snapshot.Status == MetaBucketStatus.Ready, "Authenticated read must return Ready bucket.");

            // Strict isolation: Phase 2 Begin returns NotEnoughData
            var bucketBegin = TeamMetaKeyRules.BuildBucketKey(phase2Begin, "v1");
            var authBegin = await service.GetPublishedTierlistAsync("valid-token", bucketBegin, CancellationToken.None);
            Assert(authBegin.Succeeded && authBegin.Snapshot.Status == MetaBucketStatus.NotEnoughData,
                "Unpublished next sub-phase must return NotEnoughData without inheriting previous sub-phase.");
            Pass("ServerAggregationAndAntiSpamDedupe");
        }

        private static void TestPreviousSubPhaseNavigationAndSoftResetCarryover()
        {
            Assert(TeamMetaKeyRules.TryGetPreviousSubPhase(2, 1, out var p1, out var s1) && p1 == 2 && s1 == 0,
                "Phase 2 Sub 1 must trace back to Phase 2 Sub 0.");
            Assert(TeamMetaKeyRules.TryGetPreviousSubPhase(2, 0, out var p2, out var s2) && p2 == 1 && s2 == 4,
                "Phase 2 Sub 0 (Launch) must trace back to Phase 1 Sub 4 (META).");
            Assert(!TeamMetaKeyRules.TryGetPreviousSubPhase(1, 0, out _, out _),
                "Phase 1 Sub 0 (WIP/Launch) has no predecessor.");

            var prevProfile = DungeonProfile.Filtered(null, 1, 0);
            var nextProfile = DungeonProfile.Filtered(null, 1, 1);
            var prevKey = TeamMetaKeyRules.BuildBucketKey(prevProfile, "v1");
            var nextKey = TeamMetaKeyRules.BuildBucketKey(nextProfile, "v1");

            Assert(TeamMetaKeyRules.TryBuildPreviousBucketKey(nextProfile, "v1", out var resolvedPrev) && resolvedPrev == prevKey,
                "Previous bucket key must resolve identically.");

            // Old champion with 200W / 50L (80%, Elo 1700) soft-resets to 6W/2L (8 matches max, Elo 1600)
            var prevBatch = new AiBucketEvaluationBatch
            {
                BucketKey = prevKey,
                ContentVersion = "v1",
                Results = new List<AiTeamEvaluationRecord>
                {
                    new AiTeamEvaluationRecord { BucketKey = prevKey, Slots = new[] { "f.a", "f.b", "f.c", "f.d" }, Wins = 200, Losses = 50, EloRating = 1700, DisplayArchetype = "Old Champ" }
                }
            };

            var carried = TeamMetaRankingEngine.CreateSoftResetCarryover(prevBatch, nextKey, topK: 16, eloRetention: 0.5, maxSeedMatches: 8);
            Assert(carried.Count == 1, "Expected 1 soft-reset team.");
            Assert(carried[0].BucketKey == nextKey, "Carried record must be re-tagged to the next bucket.");
            Assert(carried[0].EloRating == 1600, "Elo 1700 with 0.5 retention must compress to 1600, got " + carried[0].EloRating);
            Assert(carried[0].TotalMatches == 8 && carried[0].Wins == 6 && carried[0].Losses == 2,
                "200W/50L capped at 8 seed matches must compress to 6W/2L.");

            // Now simulate the old champion losing 12 games to a strong new-phase challenger (14W / 2L)
            carried[0].Losses += 12;
            carried[0].EloRating = 1440;
            carried.Add(new AiTeamEvaluationRecord
            {
                BucketKey = nextKey,
                Slots = new[] { "f.new1", "f.b", "f.c", "f.d" },
                Wins = 14,
                Losses = 2,
                EloRating = 1650,
                DisplayArchetype = "New Challenger"
            });

            var cfg = TeamMetaRankingConfig.Default;
            cfg.MinBucketAiMatches = 20;
            cfg.MinTeamAiMatches = 5;
            var nextSnap = TeamMetaRankingEngine.BuildSnapshot(nextProfile, "v1", playerSamples: null, aiEvaluations: carried, generatedAtUnixSeconds: 5000, config: cfg);
            Assert(nextSnap.Status == MetaBucketStatus.AiSeededOnly && nextSnap.TotalPlayerRuns == 0,
                "Soft-reset carryover must NEVER carry over player Use Rate.");
            Assert(nextSnap.Teams[0].DisplayArchetype == "New Challenger" && nextSnap.Teams[1].DisplayArchetype == "Old Champ",
                "Old champion losing in the new sub-phase must naturally fall below the strong new challenger.");
            Pass("PreviousSubPhaseNavigationAndSoftResetCarryover");
        }

        private static void TestPhaseMetaTrendDeltasAndNewFlag()
        {
            var prevProfile = DungeonProfile.Filtered(null, 1, 0);
            var nextProfile = DungeonProfile.Filtered(null, 1, 1);
            var prevKey = TeamMetaKeyRules.BuildBucketKey(prevProfile, "v1");
            var nextKey = TeamMetaKeyRules.BuildBucketKey(nextProfile, "v1");

            var cfg = TeamMetaRankingConfig.Default;
            cfg.MinBucketAiMatches = 20;
            cfg.MinTeamAiMatches = 5;

            var prevSnap = TeamMetaRankingEngine.BuildSnapshot(prevProfile, "v1", null, new List<AiTeamEvaluationRecord>
            {
                new AiTeamEvaluationRecord { BucketKey = prevKey, Slots = new[] { "f.a", "f.b", "f.c", "f.d" }, Wins = 20, Losses = 5, EloRating = 1650, DisplayArchetype = "Falling Champ" },
                new AiTeamEvaluationRecord { BucketKey = prevKey, Slots = new[] { "f.e", "f.f", "f.g", "f.h" }, Wins = 12, Losses = 13, EloRating = 1480, DisplayArchetype = "Rising Team" }
            }, 1000, cfg);

            // First phase with no predecessor must not mark teams as NEW
            Assert(!prevSnap.Teams[0].IsNewInPhase && prevSnap.Teams[0].PreviousRank == 0,
                "Initial phase without predecessor must keep neutral trend state.");

            // Next sub-phase: Rising Team climbs #2 -> #1, brand new team debuts at #2, Falling Champ drops #1 -> #3
            var nextSnap = TeamMetaRankingEngine.BuildSnapshot(nextProfile, "v1", null, new List<AiTeamEvaluationRecord>
            {
                new AiTeamEvaluationRecord { BucketKey = nextKey, Slots = new[] { "f.e", "f.f", "f.g", "f.h" }, Wins = 22, Losses = 3, EloRating = 1700, DisplayArchetype = "Rising Team" },
                new AiTeamEvaluationRecord { BucketKey = nextKey, Slots = new[] { "f.new", "f.f", "f.g", "f.h" }, Wins = 18, Losses = 7, EloRating = 1600, DisplayArchetype = "Debut Team" },
                new AiTeamEvaluationRecord { BucketKey = nextKey, Slots = new[] { "f.a", "f.b", "f.c", "f.d" }, Wins = 8, Losses = 17, EloRating = 1400, DisplayArchetype = "Falling Champ" }
            }, 2000, cfg, previousPhaseSnapshot: prevSnap);

            Assert(nextSnap.Teams[0].DisplayArchetype == "Rising Team" && nextSnap.Teams[0].PreviousRank == 2 && nextSnap.Teams[0].Rank == 1 && !nextSnap.Teams[0].IsNewInPhase,
                "Rising Team must record PreviousRank=2 -> Rank=1.");
            Assert(nextSnap.Teams[1].DisplayArchetype == "Debut Team" && nextSnap.Teams[1].IsNewInPhase && nextSnap.Teams[1].PreviousRank == 0,
                "Debut Team must be flagged IsNewInPhase=true.");
            Assert(nextSnap.Teams[2].DisplayArchetype == "Falling Champ" && nextSnap.Teams[2].PreviousRank == 1 && nextSnap.Teams[2].Rank == 3 && !nextSnap.Teams[2].IsNewInPhase,
                "Falling Champ must record PreviousRank=1 -> Rank=3.");
            Pass("PhaseMetaTrendDeltasAndNewFlag");
        }

        private static void TestRlEnvironmentTwoAgentSelfPlay()
        {
            var chars = GenshinStarterRoster.Create();
            var labCfg = new BattleLabConfiguration
            {
                Mode = BattleLabMode.RealBattle,
                PassiveMode = BattleModeMask.PvE,
                FirstTurn = BattleLabFirstTurn.Player,
                Seed = 4242UL
            };
            for (var i = 0; i < 4; i++)
            {
                labCfg.Actors.Add(new BattleLabFighter { Definition = chars[i].Clone(), Position = i, Level = 90 });
                labCfg.Targets.Add(new BattleLabFighter { Definition = chars[(i + 1) % chars.Count].Clone(), Position = i, Level = 90 });
            }

            var battle = BattleLabSimulation.Create(labCfg, out _, 4242UL, 8484UL);
            var env = new BattleRlEnvironment();
            env.Reset(battle, TeamSide.Player, selfPlayMode: true);

            var playerSteps = 0;
            var opponentSteps = 0;
            BattleRlStepResult last = null;
            var guard = 0;
            while (!env.IsDone && guard++ < 400)
            {
                if (env.ActingSide == TeamSide.Player) playerSteps++;
                else opponentSteps++;

                var mask = env.GetActionMask();
                var action = Array.IndexOf(mask, true);
                Assert(action >= 0, "Self-play legal action must exist.");
                last = env.Step(action);
                Assert(!float.IsNaN(last.Reward), "Self-play reward must be finite.");
            }

            Assert(env.IsDone && last != null && last.Done, "Two-agent self-play episode must terminate cleanly.");
            Assert(playerSteps > 0 && opponentSteps > 0, "Both Player and Opponent agents must act during self-play.");
            Pass("RlEnvironmentTwoAgentSelfPlay");
        }

        private static void TestPerCharacterTop10PruningAndMaxResultsCap()
        {
            var snap = new TeamMetaSnapshot
            {
                BucketKey = "meta:open-circuit:1:0:route:v1",
                Status = MetaBucketStatus.AiSeededOnly,
                Teams = new List<TeamMetaEntry>()
            };

            // 15 teams containing Athena94 (#1..#15) + 1 team without Athena94 (#16)
            for (var i = 1; i <= 15; i++)
            {
                snap.Teams.Add(new TeamMetaEntry
                {
                    TeamKey = "athena_" + i,
                    Rank = i,
                    CompositeScoreBp = 8000 - i * 100,
                    RecommendedSlots = new[] { "fighter.athena94", "f.x" + i, "f.y" + i, "f.z" + i }
                });
            }
            snap.Teams.Add(new TeamMetaEntry
            {
                TeamKey = "non_athena_16",
                Rank = 16,
                CompositeScoreBp = 6000,
                RecommendedSlots = new[] { "fighter.kyo94", "fighter.mai95", "fighter.ryo94", "fighter.yuri94" }
            });

            // 1. AllMeta: Athena94 capped at top 10 (#1..#10), #11..#15 filtered out, #16 (non-Athena) still shown!
            var allRes = TeamSuggestionFilter.Filter(snap, new TeamSuggestionQuery
            {
                Mode = TeamSuggestionFilterMode.AllMeta,
                MaxTeamsPerCharacter = 10,
                MaxAllMetaResults = 30
            });
            Assert(allRes.Matches.Count == 11, "Expected 10 Athena teams + 1 non-Athena team, got " + allRes.Matches.Count);
            Assert(allRes.Matches[9].Entry.Rank == 10, "10th team should be Athena #10.");
            Assert(allRes.Matches[10].Entry.TeamKey == "non_athena_16", "Non-Athena #16 must still appear after Athena's lower teams are pruned.");
            Assert(allRes.FilteredOutByCapCount == 5, "Expected 5 redundant lower Athena teams filtered out.");

            // 2. MatchFormation with Athena94 slotted: capped at Top 10 (#1..#10)
            var filteredRes = TeamSuggestionFilter.Filter(snap, new TeamSuggestionQuery
            {
                Mode = TeamSuggestionFilterMode.MatchFormation,
                SlottedFighterIds = new[] { "fighter.athena94", null, null, null },
                MaxFilteredResults = 10
            });
            Assert(filteredRes.Matches.Count == 10 && filteredRes.Matches[9].Entry.Rank == 10,
                "MatchFormation with Athena94 must return only Top 10 ranked teams.");

            // 3. Raw snapshot is NEVER mutated/deleted
            Assert(snap.Teams.Count == 16, "Underlying snapshot data must remain untouched (non-destructive).");
            Pass("PerCharacterTop10PruningAndMaxResultsCap");
        }

        private static void TestSameFourRosterDedupeKeepsHighestRank()
        {
            var snap = new TeamMetaSnapshot
            {
                BucketKey = "meta:open-circuit:1:0:route:v1",
                Status = MetaBucketStatus.AiSeededOnly,
                Teams = new List<TeamMetaEntry>
                {
                    new TeamMetaEntry
                    {
                        TeamKey = "core_sub_shingo",
                        Rank = 1,
                        CompositeScoreBp = 6275,
                        RecommendedSlots = new[] { "fighter.yuri94", "fighter.mai95", "fighter.athena94", "fighter.shingo97" }
                    },
                    new TeamMetaEntry
                    {
                        TeamKey = "core_sub_mai",
                        Rank = 2,
                        CompositeScoreBp = 5816,
                        RecommendedSlots = new[] { "fighter.shingo97", "fighter.yuri94", "fighter.athena94", "fighter.mai95" }
                    },
                    new TeamMetaEntry
                    {
                        TeamKey = "core_sub_athena",
                        Rank = 3,
                        CompositeScoreBp = 5612,
                        RecommendedSlots = new[] { "fighter.shingo97", "fighter.mai95", "fighter.yuri94", "fighter.athena94" }
                    },
                    new TeamMetaEntry
                    {
                        TeamKey = "distinct_benimaru",
                        Rank = 4,
                        CompositeScoreBp = 5500,
                        RecommendedSlots = new[] { "fighter.mai95", "fighter.kyo94", "fighter.athena94", "fighter.benimaru94" }
                    }
                }
            };

            // 1. AllMeta: keeps #1 (sub:shingo97) and #4 (distinct_benimaru); filters out #2 & #3 sub-swaps
            var allRes = TeamSuggestionFilter.Filter(snap, new TeamSuggestionQuery
            {
                Mode = TeamSuggestionFilterMode.AllMeta,
                DeduplicateSameFourRoster = true
            });
            Assert(allRes.Matches.Count == 2, "Expected 2 unique 4-fighter rosters, got " + allRes.Matches.Count);
            Assert(allRes.Matches[0].Entry.TeamKey == "core_sub_shingo", "Highest-ranked #1 variant must win dedupe.");
            Assert(allRes.Matches[1].Entry.TeamKey == "distinct_benimaru", "Distinct 4-fighter team #4 must be preserved.");
            Assert(allRes.FilteredOutByDuplicateRosterCount == 2, "Expected 2 sub-swap duplicates filtered out.");

            // 2. Filtered by slotted character (e.g. mai95): still keeps only the highest-ranked #1 and #4
            var filteredRes = TeamSuggestionFilter.Filter(snap, new TeamSuggestionQuery
            {
                Mode = TeamSuggestionFilterMode.MatchFormation,
                SlottedFighterIds = new[] { "fighter.mai95", null, null, null },
                DeduplicateSameFourRoster = true
            });
            Assert(filteredRes.Matches.Count == 2 && filteredRes.Matches[0].Entry.Rank == 1 && filteredRes.Matches[1].Entry.Rank == 4,
                "MatchFormation must also deduplicate 4th-sub-slot swaps.");

            // 3. StrictRoleMatch with Athena specifically in Reserve (slot 3): falls through to #3 (sub:athena94) cleanly
            var strictReserveRes = TeamSuggestionFilter.Filter(snap, new TeamSuggestionQuery
            {
                Mode = TeamSuggestionFilterMode.MatchFormation,
                RoleMatch = TeamSuggestionRoleMatch.StrictRoleMatch,
                SlottedFighterIds = new[] { null, null, null, "fighter.athena94" },
                DeduplicateSameFourRoster = true
            });
            Assert(strictReserveRes.Matches.Count == 1 && strictReserveRes.Matches[0].Entry.TeamKey == "core_sub_athena",
                "StrictRoleMatch must still allow the reserve-matched #3 variant when higher variants don't match Reserve.");

            // 4. Dedupe disabled preserves all 4 variants + raw snapshot untouched
            var rawRes = TeamSuggestionFilter.Filter(snap, new TeamSuggestionQuery
            {
                Mode = TeamSuggestionFilterMode.AllMeta,
                DeduplicateSameFourRoster = false
            });
            Assert(rawRes.Matches.Count == 4 && snap.Teams.Count == 4, "Disabling dedupe or reading snapshot must keep all variants.");
            Pass("SameFourRosterDedupeKeepsHighestRank");
        }

        private static void TestRoleAndRarityAwareGeneratorFindsFullSsrTeam()
        {
            CharacterDefinition MakeFighter(string id, string name, string rarity, string role, int cc, CharacterSubPhase sub = CharacterSubPhase.Begin) =>
                new CharacterDefinition
                {
                    Id = id,
                    DisplayName = name,
                    RarityId = rarity,
                    Role = role,
                    SeriesId = "series.kof",
                    AttributeId = "attribute.red",
                    MainPhase = CharacterMainPhase.WIP,
                    SubPhase = sub,
                    RuntimeReady = true,
                    BaseStats = new StatBlock { Attack = 5000, Defense = 3000, MaxHealth = 40000, CombatClass = cc }
                };

            var roster = new List<CharacterDefinition>
            {
                // 4 SSRs matching WIP-Begin (3 actives + 1 dedicated 4th-slot Reserve support)
                MakeFighter("fighter.benimaru99", "Benimaru 99", "rarity.ssr", "Crowd Control", 42000),
                MakeFighter("fighter.kyo98", "Kusanagi Kyo 98", "rarity.ssr", "Tanky Attacker", 43000),
                MakeFighter("fighter.mai95", "Mai Shiranui 95", "rarity.ssr", "Glass Attacker", 41500, CharacterSubPhase.Launch),
                MakeFighter("fighter.athena94", "Athena 94", "rarity.ssr", "4th Slot Support (Sub)", 41000, CharacterSubPhase.Launch),
                // 10 SR/R units including other 4th-slot subs
                MakeFighter("fighter.benimaru94", "Benimaru 94", "rarity.sr", "4th Slot Support (Sub)", 31000, CharacterSubPhase.Launch),
                MakeFighter("fighter.yuri94", "Yuri 94", "rarity.sr", "4th Slot Support (Sub)", 30500, CharacterSubPhase.Launch),
                MakeFighter("fighter.kyo94", "Kyo 94", "rarity.sr", "Glass Attacker", 32000, CharacterSubPhase.Launch),
                MakeFighter("fighter.ryo94", "Ryo 94", "rarity.sr", "Heavy Tank", 31500, CharacterSubPhase.Launch),
                MakeFighter("fighter.goro94", "Goro 94", "rarity.r", "Crowd Control, 4th Slot Support (Sub)", 25000, CharacterSubPhase.Launch),
                MakeFighter("fighter.shingo97", "Shingo 97", "rarity.sr", "Crowd Control", 30000, CharacterSubPhase.Launch),
                MakeFighter("fighter.andy94", "Andy 94", "rarity.r", "Glass Attacker", 24000),
                MakeFighter("fighter.joe94", "Joe 94", "rarity.r", "4th Slot Support (Sub)", 23000),
                MakeFighter("fighter.choi94", "Choi 94", "rarity.r", "4th Slot Support (Sub)", 22000),
                MakeFighter("fighter.chin94", "Chin 94", "rarity.r", "4th Slot Support (Sub)", 22500)
            };

            var profile = DungeonProfile.Filtered(null, 1, 1);
            var cfg = TeamCandidateGenerationConfig.Default;
            cfg.MaxTeams = 32;
            var generated = TeamCandidateGenerator.GenerateCandidates(roster, profile, null, cfg, new System.Random(12345));

            Assert(generated.Count >= 16, "Expected rich candidate pool, got " + generated.Count);
            TeamMetaKeyRules.TryCanonicalizeTeam(
                new[] { "fighter.benimaru99", "fighter.kyo98", "fighter.mai95", "fighter.athena94" },
                out var fullSsrKey, out _);

            var keys = new HashSet<string>(generated.Select(g =>
            {
                TeamMetaKeyRules.TryCanonicalizeTeam(g.Slots, out var k, out _);
                return k;
            }), StringComparer.Ordinal);

            Assert(keys.Contains(fullSsrKey), "Generator MUST automatically discover Full-SSR [benimaru99, kyo98, mai95 | sub: athena94].");

            // Also verify sibling 4th-slot playoff variants exist for that top 3-active core
            TeamMetaKeyRules.TryBuildActiveCoreKey(new[] { "fighter.benimaru99", "fighter.kyo98", "fighter.mai95" }, out var ssrCore);
            var ssrCoreVariants = generated.Count(g =>
                TeamMetaKeyRules.TryBuildActiveCoreKey(g.Slots, out var ck) && ck == ssrCore);
            Assert(ssrCoreVariants >= 2, "Top 3-active SSR core must seed sibling 4th-slot playoff variants, got " + ssrCoreVariants);
            Pass("RoleAndRarityAwareGeneratorFindsFullSsrTeam");
        }

        private static void TestTeamCandidateFamilyUniqueness()
        {
            var roster = Enumerable.Range(0, 6).Select(i => new CharacterDefinition
            {
                Id = "variant-" + i,
                FamilyId = i < 3 ? "family.same-person" : null,
                Role = i == 1 ? "4th Slot Support (Sub)" : "Attacker",
                RuntimeReady = true,
                BaseStats = new StatBlock { MaxHealth = 100 }
            }).ToList();
            var byId = roster.ToDictionary(c => c.Id);
            var profile = DungeonProfile.Filtered(null, 1, 0);
            var invalid = new[] { roster[0].Id, roster[3].Id, roster[4].Id, roster[1].Id };
            profile.EnemyFormationTemplates.Add(new EnemyFormationTemplate { Id = "invalid-preset",
                Fighters = invalid.Select(id => new EnemyFormationMember { FighterId = id }).ToList() });

            var rng = new System.Random(741);
            bool IsLegal(GeneratedCandidateTeam team) => TeamIdentityRules.HasUniqueCharacters(team.Slots.Select(id => byId[id]));
            var generated = TeamCandidateGenerator.GenerateCandidates(roster, profile, rng: rng);
            Assert(generated.Count > 0 && generated.All(IsLegal), "Candidate generation must filter conflicting templates and fill with unique families.");
            Assert(generated.SelectMany(team => team.Slots).Contains(roster[1].Id), "An alternate version must stay eligible for other teams.");
            Assert(TeamCandidateGenerator.GenerateCandidates(roster.Take(5).ToList(), profile).Count == 0,
                "The candidate generator must handle fewer than four distinct identities.");

            var playoffs = TeamCandidateGenerator.GenerateFourthSlotPlayoffVariants(invalid, roster, null);
            Assert(playoffs.Count == 1 && playoffs.All(IsLegal), "Reserve playoffs must exclude families in the active core.");
            var invalidCore = new[] { roster[0].Id, roster[1].Id, roster[3].Id };
            Assert(TeamCandidateGenerator.GenerateFourthSlotPlayoffVariants(invalidCore, roster, null).Count == 0,
                "A conflicting active core must not produce playoff variants.");

            var mutations = Enumerable.Range(0, 40)
                .Select(_ => TeamCandidateGenerator.TryMutateTeam(playoffs[0].Slots, roster, null, rng))
                .Where(team => team != null).ToList();
            Assert(mutations.Count > 0 && mutations.All(IsLegal), "Mutation must allow replacing a version and exclude retained families.");
            Assert(TeamCandidateGenerator.TryMutateTeam(invalid, roster, null, rng) == null, "A conflicting parent must not enter evolution.");
            Pass("TeamCandidateFamilyUniqueness");
        }

        private static void TestEloAndDominanceSeparatesEqualWinRateFourthSlots()
        {
            var profile = DungeonProfile.Filtered(null, 1, 1);
            var key = TeamMetaKeyRules.BuildBucketKey(profile, "v1");

            // Two 4th-slot variants of the same OP 3-active core with IDENTICAL 90% win rate (36W/4L),
            // plus a stall draw team (15W/5L/20D).
            var evals = new List<AiTeamEvaluationRecord>
            {
                // Stronger 4th slot: beat tougher opponents (Elo 1840), faster wins (6.0 turns), higher surviving HP (82%), 28 clean wins
                new AiTeamEvaluationRecord
                {
                    BucketKey = key,
                    Slots = new[] { "fighter.benimaru99", "fighter.kyo98", "fighter.mai95", "fighter.athena94" },
                    DisplayArchetype = "KOF Premium (Athena94 Sub)",
                    Wins = 36, Losses = 4, Draws = 0,
                    EloRating = 1840,
                    AvgRemainingHpBp = 8200,
                    AvgWinTurnsX10 = 60,
                    CleanWinCount = 28,
                    IsManualTeam = true
                },
                // Weaker 4th slot: same 90% win rate vs weaker schedule (Elo 1720), slower grind (18.0 turns), lower HP (45%), 6 clean wins
                new AiTeamEvaluationRecord
                {
                    BucketKey = key,
                    Slots = new[] { "fighter.benimaru99", "fighter.kyo98", "fighter.mai95", "fighter.choi94" },
                    DisplayArchetype = "KOF Core (Choi94 Sub)",
                    Wins = 36, Losses = 4, Draws = 0,
                    EloRating = 1720,
                    AvgRemainingHpBp = 4500,
                    AvgWinTurnsX10 = 180,
                    CleanWinCount = 6
                },
                // Stall/turtle team with 20 draws out of 40 matches
                new AiTeamEvaluationRecord
                {
                    BucketKey = key,
                    Slots = new[] { "fighter.goro94", "fighter.ryo94", "fighter.shingo97", "fighter.kensou94" },
                    DisplayArchetype = "Stall Core",
                    Wins = 15, Losses = 5, Draws = 20,
                    EloRating = 1540,
                    AvgRemainingHpBp = 5000,
                    AvgWinTurnsX10 = 320,
                    CleanWinCount = 2
                }
            };

            var cfg = TeamMetaRankingConfig.Default;
            cfg.MinBucketAiMatches = 20;
            cfg.MinTeamAiMatches = 5;
            var snap = TeamMetaRankingEngine.BuildSnapshot(profile, "v1", null, evals, 6000, cfg);

            Assert(snap.Teams.Count == 3, "Expected all 3 teams ranked.");
            Assert(snap.Teams[0].DisplayArchetype == "KOF Premium (Athena94 Sub)",
                "Higher Elo + faster/cleaner dominance must rank #1 over equal-winrate weaker 4th slot.");
            Assert(snap.Teams[0].DominanceScoreBp > snap.Teams[1].DominanceScoreBp,
                "Stronger 4th slot must have higher DominanceScoreBp.");
            Assert(snap.Teams[0].CompositeScoreBp > snap.Teams[1].CompositeScoreBp,
                "Stronger 4th slot must have strictly higher CompositeScoreBp despite identical W/L.");
            Assert(snap.Teams[0].IsManualTeam, "IsManualTeam flag must propagate to TeamMetaEntry.");
            // DrawCredit=0.35: Stall Core raw effective win rate = (15 + 0.35*20)/40 = 22/40 = 55.0%, not 62.5%!
            Assert(snap.Teams[2].RawAiWinRateBp == 5500,
                "DrawCredit 0.35 must value 15W/5L/20D at 5500 bp (not 6250 bp), got " + snap.Teams[2].RawAiWinRateBp);
            Pass("EloAndDominanceSeparatesEqualWinRateFourthSlots");
        }

        private static void TestActiveCoreDeduplicationKeepsStrongestFourthSlot()
        {
            var snap = new TeamMetaSnapshot
            {
                BucketKey = "meta:open-circuit:1:1:route:v1",
                Status = MetaBucketStatus.AiSeededOnly,
                Teams = new List<TeamMetaEntry>
                {
                    new TeamMetaEntry
                    {
                        TeamKey = "ssr_sub_athena",
                        Rank = 1,
                        CompositeScoreBp = 8900,
                        RecommendedSlots = new[] { "fighter.benimaru99", "fighter.kyo98", "fighter.mai95", "fighter.athena94" }
                    },
                    new TeamMetaEntry
                    {
                        TeamKey = "ssr_sub_benimaru94",
                        Rank = 2,
                        CompositeScoreBp = 8400,
                        RecommendedSlots = new[] { "fighter.kyo98", "fighter.mai95", "fighter.benimaru99", "fighter.benimaru94" }
                    },
                    new TeamMetaEntry
                    {
                        TeamKey = "ssr_sub_choi",
                        Rank = 3,
                        CompositeScoreBp = 8100,
                        RecommendedSlots = new[] { "fighter.mai95", "fighter.benimaru99", "fighter.kyo98", "fighter.choi94" }
                    },
                    new TeamMetaEntry
                    {
                        TeamKey = "other_core",
                        Rank = 4,
                        CompositeScoreBp = 6700,
                        RecommendedSlots = new[] { "fighter.kyo94", "fighter.mai95", "fighter.ryo94", "fighter.athena94" }
                    }
                }
            };

            // 1. AllMeta with MaxVariantsPerActiveCore = 1 keeps ONLY the strongest 4th slot (Athena94) + other_core
            var allRes = TeamSuggestionFilter.Filter(snap, new TeamSuggestionQuery
            {
                Mode = TeamSuggestionFilterMode.AllMeta,
                MaxVariantsPerActiveCore = 1
            });
            Assert(allRes.Matches.Count == 2, "Expected 1 best variant for SSR core + 1 other core, got " + allRes.Matches.Count);
            Assert(allRes.Matches[0].Entry.TeamKey == "ssr_sub_athena", "Strongest 4th slot (athena94) must represent the 3-active core.");
            Assert(allRes.Matches[1].Entry.TeamKey == "other_core", "Distinct 3-active core must be shown right after.");
            Assert(allRes.FilteredOutByActiveCoreCount == 2, "Expected 2 weaker 4th-slot variants consolidated.");

            // 2. Filtering specifically for choi94 STILL surfaces ssr_sub_choi (non-destructive!)
            var choiFilter = TeamSuggestionFilter.Filter(snap, new TeamSuggestionQuery
            {
                Mode = TeamSuggestionFilterMode.MatchFormation,
                SlottedFighterIds = new[] { null, null, null, "fighter.choi94" },
                MaxVariantsPerActiveCore = 1
            });
            Assert(choiFilter.Matches.Count == 1 && choiFilter.Matches[0].Entry.TeamKey == "ssr_sub_choi",
                "Filtering for a specific 4th-slot character must still return its matching team.");
            Pass("ActiveCoreDeduplicationKeepsStrongestFourthSlot");
        }
    }
}
