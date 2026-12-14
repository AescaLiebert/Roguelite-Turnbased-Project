using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FightingAllstar.Contracts.Meta;
using FightingAllstar.Contracts.Security;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Combat.AI;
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
            TestAttributePassiveAndArchetypeAwareGeneration();
            TestActiveCoreFilterDoesNotBurnCoreWhenPerCharCapRejectsFirstVariant();
            TestPairSynergyOrchestratorAnd300EvolutionDiversityCaps();
            TestAllMetaRankingEnforcesTop20AndBucketCharacterCaps();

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

        private static void TestAttributePassiveAndArchetypeAwareGeneration()
        {
            CharacterDefinition MakeUnit(
                string id, string name, string family, string rarity, string attr, string series, string role,
                int atk, int def, int hp, int cc, string[] traits = null, PassiveDefinition passive = null,
                PassiveSourceDefinition passiveSource = null, CharacterSubPhase sub = CharacterSubPhase.Launch)
            {
                var c = new CharacterDefinition
                {
                    Id = id,
                    DisplayName = name,
                    FamilyId = family,
                    RarityId = rarity,
                    AttributeId = attr,
                    SeriesId = series,
                    Role = role,
                    MainPhase = CharacterMainPhase.WIP,
                    SubPhase = sub,
                    RuntimeReady = true,
                    BaseStats = new StatBlock { Attack = atk, Defense = def, MaxHealth = hp, CombatClass = cc },
                    Passive = passive,
                    PassiveSource = passiveSource
                };
                if (traits != null) c.TraitIds.AddRange(traits);
                return c;
            }

            PassiveDefinition MakeAuraPassive(string id, PassivePresence presence, PassiveRelation rel,
                BattleModeMask modes, string attr, string trait, StatId stat, int amount,
                ModifierTarget target = ModifierTarget.Stat, StatBundleKind bundle = StatBundleKind.None,
                EffectConditionDefinition rosterReq = null)
            {
                return new PassiveDefinition
                {
                    Id = id,
                    Auras = new List<PassiveAuraDefinition>
                    {
                        new PassiveAuraDefinition
                        {
                            Id = id + ".aura",
                            Gate = new PassiveGate { Presence = presence, Modes = modes },
                            Targets = new PassiveTargetFilter { Relation = rel, AttributeId = attr, TraitId = trait },
                            RequireRoster = rosterReq != null,
                            RosterRequirement = rosterReq,
                            Modifiers = new List<StatModifierDefinition>
                            {
                                new StatModifierDefinition { Target = target, Stat = stat, Bundle = bundle, Amount = amount }
                            }
                        }
                    }
                };
            }

            var roster = new List<CharacterDefinition>
            {
                // Robert 94 (Blue SSR Glass Attacker, 100% self-crit)
                MakeUnit("fighter.robert94", "Robert Garcia 94", "family.robert", "rarity.ssr", "attribute.blue", "series.kof94", "Glass Attacker",
                    550, 310, 4200, 44000, new[] { "trait.art-of-fighting", "trait.male" },
                    MakeAuraPassive("robert.p", PassivePresence.LivingActive, PassiveRelation.Self, BattleModeMask.All, null, null, StatId.CritChance, 10000)),

                // Terry 96 (Blue SSR Crowd Control / Heavy Tank, enemy ATK/Pierce down)
                MakeUnit("fighter.terry96", "Terry 96", "family.terry", "rarity.ssr", "attribute.blue", "series.kof96", "Crowd Control, Heavy Tank",
                    430, 450, 5600, 43500, new[] { "trait.fatal-fury", "trait.american", "trait.male" },
                    MakeAuraPassive("terry.p", PassivePresence.LivingRoster, PassiveRelation.Enemies, BattleModeMask.All, null, null, StatId.Attack, -2400)),

                // Kaeya (Blue SR, BLANK Role!, Mondstadt, Opening team gauge + Crit support)
                MakeUnit("fighter.kaeya", "Kaeya", "family.kaeya", "rarity.sr", "attribute.blue", "series.genshin-impact", "",
                    390, 260, 4100, 34000, new[] { "trait.region.mondstadt", "trait.genshin-impact" },
                    new PassiveDefinition
                    {
                        Id = "kaeya.p",
                        Support = new CombatSupportDefinition { Presence = PassivePresence.LivingActive, OpeningTeamGauge = 1, BonusCritChanceBp = 1500 }
                    }),

                // Barbara (Blue SR, BLANK Role!, Mondstadt +30% HP aura + 30% damage heal)
                MakeUnit("fighter.barbara", "Barbara", "family.barbara", "rarity.sr", "attribute.blue", "series.genshin-impact", "",
                    310, 300, 5200, 33000, new[] { "trait.region.mondstadt", "trait.women", "trait.genshin-impact" },
                    new PassiveDefinition
                    {
                        Id = "barbara.p",
                        Auras = new List<PassiveAuraDefinition>
                        {
                            new PassiveAuraDefinition
                            {
                                Id = "mondstadt-hp",
                                Gate = new PassiveGate { Presence = PassivePresence.LivingRoster, Modes = BattleModeMask.All },
                                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies, TraitId = "trait.region.mondstadt" },
                                Modifiers = new List<StatModifierDefinition> { new StatModifierDefinition { Stat = StatId.MaxHealth, Amount = 3000 } }
                            }
                        },
                        Support = new CombatSupportDefinition { Presence = PassivePresence.LivingActive, DamageHealLowestAllyBp = 3000 }
                    }),

                // Joe 96 (Blue SR, 4th Slot Blue +60% DEF)
                MakeUnit("fighter.joe96", "Joe 96", "family.joe", "rarity.sr", "attribute.blue", "series.kof96", "4th Slot Support (Sub)",
                    250, 200, 3200, 28000, new[] { "trait.fatal-fury" },
                    MakeAuraPassive("joe96.p", PassivePresence.LivingRoster, PassiveRelation.Allies, BattleModeMask.All, "attribute.blue", null, StatId.Defense, 6000),
                    new PassiveSourceDefinition { SourceType = "Off-Field" }),

                // Brian 94 (Blue SR, 4th Slot Team +40% Block Chance)
                MakeUnit("fighter.brian94", "Brian 94", "family.brian", "rarity.sr", "attribute.blue", "series.kof94", "4th Slot Support (Sub)",
                    260, 250, 3400, 28500, new[] { "trait.american" },
                    MakeAuraPassive("brian94.p", PassivePresence.LivingRoster, PassiveRelation.Allies, BattleModeMask.All, null, null, StatId.BlockChance, 4000),
                    new PassiveSourceDefinition { SourceType = "Off-Field" }),

                // Yuri 98 (Blue SSR, high CC, PG drain)
                MakeUnit("fighter.yuri98", "Yuri 98", "family.yuri", "rarity.ssr", "attribute.blue", "series.kof98", "4th Slot Support (Sub)",
                    460, 350, 4400, 45000, new[] { "trait.art-of-fighting", "trait.women" },
                    new PassiveDefinition
                    {
                        Id = "yuri98.p",
                        Reactions = new List<PassiveReactionDefinition>
                        {
                            new PassiveReactionDefinition
                            {
                                Id = "drain-enemy-pg-at-team-turn-end",
                                Gate = new PassiveGate { Presence = PassivePresence.LivingRoster, Modes = BattleModeMask.All },
                                Trigger = PassiveEventKind.TeamTurnEnded
                            }
                        }
                    }),

                // Leona 96 (Green SSR, High-CC Burst Nuke)
                MakeUnit("fighter.leona96", "Leona 96", "family.leona", "rarity.ssr", "attribute.green", "series.kof96", "Glass Attacker",
                    560, 300, 4100, 46000, new[] { "trait.ikari", "trait.women" },
                    MakeAuraPassive("leona96.p", PassivePresence.LivingRoster, PassiveRelation.Self, BattleModeMask.All, null, null, StatId.Attack, 2500)),

                // Yuri 94 (Green R, 4th Slot Green +10% ATK-related)
                MakeUnit("fighter.yuri94", "Yuri 94", "family.yuri", "rarity.r", "attribute.green", "series.kof94", "4th Slot Support (Sub)",
                    250, 130, 2600, 22000, new[] { "trait.art-of-fighting", "trait.women" },
                    MakeAuraPassive("yuri94.p", PassivePresence.LivingRoster, PassiveRelation.Allies, BattleModeMask.All, "attribute.green", null, StatId.Attack, 1000, ModifierTarget.StatBundle, StatBundleKind.AttackRelated),
                    new PassiveSourceDefinition { SourceType = "Off-Field", Restriction = "Green attribute" }),

                // Clark 94 (Blue SR, 4th Slot Blue +10% ATK-related)
                MakeUnit("fighter.clark94", "Clark 94", "family.clark", "rarity.sr", "attribute.blue", "series.kof94", "4th Slot Support (Sub)",
                    270, 220, 3200, 29000, new[] { "trait.ikari" },
                    MakeAuraPassive("clark94.p", PassivePresence.LivingRoster, PassiveRelation.Allies, BattleModeMask.All, "attribute.blue", null, StatId.Attack, 1000, ModifierTarget.StatBundle, StatBundleKind.AttackRelated),
                    new PassiveSourceDefinition { SourceType = "Off-Field" }),

                // Joe 94 (Red R, 4th Slot Universal +15% Damage Dealt)
                MakeUnit("fighter.joe94", "Joe 94", "family.joe", "rarity.r", "attribute.red", "series.kof94", "4th Slot Support (Sub)",
                    250, 200, 2700, 23000, new[] { "trait.fatal-fury" },
                    MakeAuraPassive("joe94.p", PassivePresence.LivingRoster, PassiveRelation.Allies, BattleModeMask.All, null, null, StatId.DamageDealt, 1500, ModifierTarget.AnyDamageDealt),
                    new PassiveSourceDefinition { SourceType = "Off-Field" }),

                // Clark 98 + Ralf 98 (RosterRequirement pair, BLANK Role!)
                MakeUnit("fighter.clark98", "Clark 98", "family.clark", "rarity.ssr", "attribute.purple", "series.kof98", "",
                    520, 350, 4500, 44500, new[] { "trait.ikari-team", "trait.male" },
                    MakeAuraPassive("clark98.p", PassivePresence.LivingActive, PassiveRelation.Self, BattleModeMask.All, null, null, StatId.Attack, 3000,
                        rosterReq: new EffectConditionDefinition
                        {
                            Kind = EffectConditionKind.RosterCountAtLeast,
                            Threshold = 1,
                            RosterFilter = new PassiveTargetFilter { Relation = PassiveRelation.Allies, FamilyId = "family.ralf" }
                        })),
                MakeUnit("fighter.ralf98", "Ralf 98", "family.ralf", "rarity.ssr", "attribute.purple", "series.kof98", "",
                    500, 370, 4700, 44200, new[] { "trait.ikari-team", "trait.male" },
                    MakeAuraPassive("ralf98.p", PassivePresence.LivingActive, PassiveRelation.Allies, BattleModeMask.All, null, null, StatId.Attack, 2000, ModifierTarget.UltimateDamageDealt,
                        rosterReq: new EffectConditionDefinition
                        {
                            Kind = EffectConditionKind.RosterCountAtLeast,
                            Threshold = 1,
                            RosterFilter = new PassiveTargetFilter { Relation = PassiveRelation.Allies, FamilyId = "family.clark" }
                        })),

                // Andy 96 (Green SR, PvP-ONLY passive!)
                MakeUnit("fighter.andy96", "Andy 96", "family.andy", "rarity.sr", "attribute.green", "series.kof96", "",
                    310, 290, 3900, 31000, new[] { "trait.fatal-fury" },
                    MakeAuraPassive("andy96.p", PassivePresence.LivingRoster, PassiveRelation.Allies, BattleModeMask.PvP, null, null, StatId.Defense, 2000, ModifierTarget.StatBundle, StatBundleKind.DefenseRelated),
                    new PassiveSourceDefinition { SourceType = "Off-Field", Restriction = "PVP" }),

                // Benimaru 99 (Green SSR CC), Mai 95 (Red SSR Attacker), Athena 94 (Yellow SSR Women ATK Sub)
                MakeUnit("fighter.benimaru99", "Benimaru 99", "family.benimaru", "rarity.ssr", "attribute.green", "series.kof99", "Crowd Control",
                    430, 340, 4300, 43000, new[] { "trait.japan", "trait.male" },
                    MakeAuraPassive("beni99.p", PassivePresence.LivingRoster, PassiveRelation.Enemies, BattleModeMask.All, null, "trait.women", StatId.Avoidance, -3500)),
                MakeUnit("fighter.mai95", "Mai 95", "family.mai", "rarity.ssr", "attribute.red", "series.kof95", "Glass Attacker",
                    530, 375, 4200, 44800, new[] { "trait.women" }),
                MakeUnit("fighter.athena94", "Athena 94", "family.athena", "rarity.ssr", "attribute.yellow", "series.kof94", "4th Slot Support (Sub)",
                    320, 290, 3900, 41000, new[] { "trait.women" },
                    MakeAuraPassive("athena94.p", PassivePresence.LivingRoster, PassiveRelation.Allies, BattleModeMask.All, null, "trait.women", StatId.Attack, 1500, ModifierTarget.StatBundle, StatBundleKind.AttackRelated),
                    new PassiveSourceDefinition { SourceType = "Off-Field", Restriction = "Women" })
            };

            var profile = DungeonProfile.Filtered(null, 1, 4);
            var cfg = TeamCandidateGenerationConfig.Default;
            cfg.MaxTeams = 64;
            cfg.PassiveMode = BattleModeMask.PvE;

            var generated = TeamCandidateGenerator.GenerateCandidates(roster, profile, null, cfg, new System.Random(2026));
            Assert(generated.Count >= 40, "Expected rich multi-archetype pool, got " + generated.Count);

            // 1. Diversity check: multiple distinct archetypes must exist (OTK, Stall, Blue/Green Attribute, Pair/Trait)
            Assert(generated.Any(g => g.Archetype.IndexOf("OTK", StringComparison.OrdinalIgnoreCase) >= 0),
                "Pool must explicitly contain OTK High-CC teams.");
            Assert(generated.Any(g => g.Archetype.IndexOf("Stall", StringComparison.OrdinalIgnoreCase) >= 0),
                "Pool must explicitly contain Stall / Sustain teams.");
            Assert(generated.Any(g => g.Archetype.IndexOf("Pair", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                      g.Slots.Contains("fighter.clark98") && g.Slots.Contains("fighter.ralf98")),
                "Pool must automatically pair RosterRequirement units (clark98 + ralf98).");

            // 2. Robert Stall / Blue Stall presence (even though Kaeya & Barbara have BLANK Role!)
            var hasRobertStall = generated.Any(g =>
                g.Slots.Take(3).Contains("fighter.robert94") &&
                (g.Slots.Contains("fighter.terry96") || g.Slots.Contains("fighter.barbara") || g.Slots.Contains("fighter.kaeya")) &&
                (g.Slots[3] == "fighter.joe96" || g.Slots[3] == "fighter.brian94" || g.Slots.Contains("fighter.barbara")));
            Assert(hasRobertStall, "Generator must discover Robert Stall / Blue defensive synergy teams.");

            // 3. Anti-flooding check: no 3-active core may hog > MaxInitialVariantsPerActiveCore slots
            var maxPerCore = generated
                .GroupBy(g => { TeamMetaKeyRules.TryBuildActiveCoreKey(g.Slots, out var ck); return ck; })
                .Max(grp => grp.Count());
            Assert(maxPerCore <= cfg.MaxInitialVariantsPerActiveCore,
                "Initial candidate pool must not flood one 3-active core, maxPerCore=" + maxPerCore);

            // 4. Synergy-aware 4th-slot playoff check:
            //    For a 3-Blue core [robert94, terry96, kaeya], Blue-compatible subs (joe96/brian94/clark94/yuri98)
            //    must outrank Green-only yuri94 and PvP-only andy96 in PvE mode!
            var blueCore = new[] { "fighter.robert94", "fighter.terry96", "fighter.kaeya" };
            var bluePlayoffs = TeamCandidateGenerator.GenerateFourthSlotPlayoffVariants(blueCore, roster, null, maxVariants: 4, passiveMode: BattleModeMask.PvE);
            var blueSubs = bluePlayoffs.Select(p => p.Slots[3]).ToList();
            Assert(blueSubs.Contains("fighter.joe96") || blueSubs.Contains("fighter.brian94"),
                "Blue Stall core 4th-slot playoff must pick Blue-compatible subs (joe96/brian94), got: " + string.Join(", ", blueSubs));
            Assert(!blueSubs.Contains("fighter.yuri94"),
                "Blue core must NOT select Green-only yuri94 in top 4th-slot playoffs, got: " + string.Join(", ", blueSubs));
            Assert(!blueSubs.Contains("fighter.andy96"),
                "PvE mode must NOT select PvP-only andy96 in top 4th-slot playoffs, got: " + string.Join(", ", blueSubs));

            // 5. Green core [leona96, benimaru99, mai95] (2 Green) must rank Green-ATK yuri94 above Blue-only joe96!
            var profilesPve = UnitCombatProfile.AnalyzeRoster(roster, BattleModeMask.PvE);
            var greenCoreProfiles = new[] { profilesPve["fighter.leona96"], profilesPve["fighter.benimaru99"], profilesPve["fighter.mai95"] };
            var yuri94FitOnGreen = TeamSynergyEvaluator.ScoreReserveFit(greenCoreProfiles, profilesPve["fighter.yuri94"], TeamPlaystyleArchetype.OtkHighCc);
            var joe96FitOnGreen = TeamSynergyEvaluator.ScoreReserveFit(greenCoreProfiles, profilesPve["fighter.joe96"], TeamPlaystyleArchetype.OtkHighCc);
            Assert(yuri94FitOnGreen > joe96FitOnGreen + 100.0,
                $"Green-ATK yuri94 ({yuri94FitOnGreen:F1}) must decisively outscore Blue-only joe96 ({joe96FitOnGreen:F1}) on a Green OTK core.");

            // 6. PvP vs PvE passive mode check for andy96 (PvP-only passive)
            var profilesPvp = UnitCombatProfile.AnalyzeRoster(roster, BattleModeMask.PvP);
            var andyPveFit = TeamSynergyEvaluator.ScoreReserveFit(greenCoreProfiles, profilesPve["fighter.andy96"], TeamPlaystyleArchetype.StallSustain);
            var andyPvpFit = TeamSynergyEvaluator.ScoreReserveFit(
                new[] { profilesPvp["fighter.leona96"], profilesPvp["fighter.benimaru99"], profilesPvp["fighter.mai95"] },
                profilesPvp["fighter.andy96"], TeamPlaystyleArchetype.StallSustain);
            Assert(andyPvpFit > andyPveFit + 150.0,
                $"PvP-only andy96 must score much higher in PvP ({andyPvpFit:F1}) than PvE ({andyPveFit:F1}).");

            Pass("AttributePassiveAndArchetypeAwareGeneration");
        }

        private static void TestActiveCoreFilterDoesNotBurnCoreWhenPerCharCapRejectsFirstVariant()
        {
            // Suppose fighter.a already appeared in 1 team (MaxTeamsPerCharacter = 1).
            // Next two entries share core (b, c, d): variant 1 uses sub 'a' (rejected by per-char cap),
            // variant 2 uses sub 'e' (valid). Variant 2 MUST survive instead of having core (b,c,d) burned by variant 1!
            var snap = new TeamMetaSnapshot
            {
                BucketKey = "meta:open-circuit:1:1:route:v1",
                Status = MetaBucketStatus.AiSeededOnly,
                Teams = new List<TeamMetaEntry>
                {
                    new TeamMetaEntry { TeamKey = "t1", Rank = 1, CompositeScoreBp = 9000, RecommendedSlots = new[] { "f.a", "f.x", "f.y", "f.z" } },
                    new TeamMetaEntry { TeamKey = "core_sub_a", Rank = 2, CompositeScoreBp = 8500, RecommendedSlots = new[] { "f.b", "f.c", "f.d", "f.a" } },
                    new TeamMetaEntry { TeamKey = "core_sub_e", Rank = 3, CompositeScoreBp = 8200, RecommendedSlots = new[] { "f.b", "f.c", "f.d", "f.e" } }
                }
            };

            var res = TeamSuggestionFilter.Filter(snap, new TeamSuggestionQuery
            {
                Mode = TeamSuggestionFilterMode.AllMeta,
                MaxVariantsPerActiveCore = 1,
                MaxTeamsPerCharacter = 1
            });

            Assert(res.Matches.Count == 2 && res.Matches[1].Entry.TeamKey == "core_sub_e",
                "Rejecting core_sub_a by per-character cap must NOT burn core (b,c,d) and hide core_sub_e.");
            Pass("ActiveCoreFilterDoesNotBurnCoreWhenPerCharCapRejectsFirstVariant");
        }

        private static void TestPairSynergyOrchestratorAnd300EvolutionDiversityCaps()
        {
            // Build a 36-unit diverse roster spanning Attack (Reckless), Recovery/Buff (Defensive), Debuff (Tactical), and Mixed (Genius) kits
            var roster = new List<CharacterDefinition>();
            for (var i = 0; i < 36; i++)
            {
                var cat1 = i % 4 == 0 ? CardCategory.Attack
                    : i % 4 == 1 ? CardCategory.Recovery
                    : i % 4 == 2 ? CardCategory.Debuff
                    : CardCategory.Attack;
                var cat2 = i % 4 == 0 ? CardCategory.Attack
                    : i % 4 == 1 ? CardCategory.Buff
                    : i % 4 == 2 ? CardCategory.AttackDebuff
                    : CardCategory.Recovery;
                roster.Add(new CharacterDefinition
                {
                    Id = "fighter.u" + i.ToString("D2"),
                    DisplayName = "Unit " + i.ToString("D2"),
                    SeriesId = "series.kof",
                    RarityId = i % 3 == 0 ? "rarity.ssr" : "rarity.sr",
                    AttributeId = i % 3 == 0 ? "attribute.red" : i % 3 == 1 ? "attribute.blue" : "attribute.green",
                    MainPhase = CharacterMainPhase.WIP,
                    SubPhase = CharacterSubPhase.META,
                    RuntimeReady = true,
                    BaseStats = new StatBlock { MaxHealth = 12000 + i * 50, Attack = 1600 + i * 10, Defense = 900 + i * 5, CombatClass = 10000 + i * 100 },
                    Skills = new List<SkillDefinition>
                    {
                        new SkillDefinition { Id = "s1_" + i, Category = cat1 },
                        new SkillDefinition { Id = "s2_" + i, Category = cat2 }
                    }
                });
            }

            var byId = roster.ToDictionary(c => c.Id, StringComparer.Ordinal);
            var profile = DungeonProfile.Filtered(null, 1, 4);
            var cfg = TeamCandidateGenerationConfig.Default;
            cfg.MaxTeams = 100;
            cfg.MaxPerCharacterPoolRatio = 0.12; // max 14..16 (auto-floored only if needed; here 400/36 + 2 = 14)
            cfg.MaxInitialVariantsPerActiveCore = 2;
            cfg.EnforcePersonalityQuotas = true;

            var rng = new System.Random(20261212);
            var pool = TeamCandidateGenerator.GenerateCandidates(roster, profile, null, cfg, rng);
            Assert(pool.Count >= 80, "Expected rich initial pool, got " + pool.Count);

            // Feed learned pair synergy where (u00, u04) wins strongly together while losing apart
            var matrix = new PairSynergyMatrix();
            for (var m = 0; m < 12; m++)
            {
                matrix.RecordTeamMatch(new[] { "fighter.u00", "fighter.u04", "fighter.u08", "fighter.u12" }, 1.0);
                matrix.RecordTeamMatch(new[] { "fighter.u00", "fighter.u01", "fighter.u02", "fighter.u03" }, 0.0);
                matrix.RecordTeamMatch(new[] { "fighter.u04", "fighter.u05", "fighter.u06", "fighter.u07" }, 0.0);
            }
            var lift = matrix.GetPairLift("fighter.u00", "fighter.u04");
            Assert(lift > 0.10, $"Expected strong positive pair lift for (u00, u04), got {lift:F3}.");

            // Simulate 300 evolution cycles with same-personality replacement + strict per-char & per-core caps
            const int maxPerChar = 16;
            const int maxPerCore = 2;
            var existingKeys = new HashSet<string>(StringComparer.Ordinal);
            var charCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            var coreCounts = new Dictionary<string, int>(StringComparer.Ordinal);

            foreach (var t in pool)
            {
                TeamMetaKeyRules.TryCanonicalizeTeam(t.Slots, out var k, out _);
                existingKeys.Add(k);
                foreach (var id in t.Slots) charCounts[id] = charCounts.TryGetValue(id, out var c) ? c + 1 : 1;
                TeamMetaKeyRules.TryBuildActiveCoreKey(t.Slots, out var ck);
                coreCounts[ck] = coreCounts.TryGetValue(ck, out var cc) ? cc + 1 : 1;
            }

            var personalities = new[] { AiPersonality.Reckless, AiPersonality.Defensive, AiPersonality.Tactical, AiPersonality.Genius };
            for (var step = 0; step < 300; step++)
            {
                var targetP = personalities[step % personalities.Length];
                var victim = pool.LastOrDefault(t => t.Personality == targetP);
                if (victim == null) continue;

                foreach (var id in victim.Slots) charCounts[id]--;
                TeamMetaKeyRules.TryBuildActiveCoreKey(victim.Slots, out var vck);
                coreCounts[vck]--;

                var challenger = TeamCandidateGenerator.BuildPairSynergyChallenger(
                    roster, matrix, targetP, existingKeys, charCounts, maxPerChar, coreCounts, maxPerCore, BattleModeMask.PvP, rng);

                if (challenger != null && TeamMetaKeyRules.TryCanonicalizeTeam(challenger.Slots, out var newKey, out _))
                {
                    TeamMetaKeyRules.TryCanonicalizeTeam(victim.Slots, out var oldKey, out _);
                    existingKeys.Remove(oldKey);
                    pool.Remove(victim);

                    existingKeys.Add(newKey);
                    pool.Add(challenger);
                    foreach (var id in challenger.Slots) charCounts[id] = charCounts.TryGetValue(id, out var c) ? c + 1 : 1;
                    TeamMetaKeyRules.TryBuildActiveCoreKey(challenger.Slots, out var nck);
                    coreCounts[nck] = coreCounts.TryGetValue(nck, out var cc) ? cc + 1 : 1;
                }
                else
                {
                    foreach (var id in victim.Slots) charCounts[id]++;
                    coreCounts[vck]++;
                }
            }

            var maxCharAfter300 = charCounts.Values.Max();
            var maxCoreAfter300 = coreCounts.Values.Max();
            var distinctPersonalities = pool.Select(t => t.Personality).Distinct().Count();
            Assert(maxCharAfter300 <= maxPerChar, $"Per-character cap violated after 300 evolutions: max={maxCharAfter300} > {maxPerChar}.");
            Assert(maxCoreAfter300 <= maxPerCore, $"Per-core cap violated after 300 evolutions: max={maxCoreAfter300} > {maxPerCore}.");
            Assert(distinctPersonalities >= 3, $"Expected >=3 Enemy AI personalities preserved after 300 evolutions, got {distinctPersonalities}.");
            Pass("PairSynergyOrchestratorAnd300EvolutionDiversityCaps");
        }

        private static void TestAllMetaRankingEnforcesTop20AndBucketCharacterCaps()
        {
            var profile = DungeonProfile.Filtered(null, 1, 4);
            var key = TeamMetaKeyRules.BuildBucketKey(profile, "v1");
            var evals = new List<AiTeamEvaluationRecord>();

            // Create 40 teams: top 12 all contain fighter.barbara (would flood Top 20 without cap!),
            // plus 28 diverse teams without barbara.
            for (var i = 0; i < 12; i++)
            {
                evals.Add(new AiTeamEvaluationRecord
                {
                    BucketKey = key,
                    Slots = new[] { "fighter.barbara", "fighter.a" + i, "fighter.b" + i, "fighter.c" + i },
                    DisplayArchetype = "Defensive · Barbara / A" + i,
                    Wins = 40 - i, Losses = 5 + i, Draws = 0,
                    EloRating = 1850 - i * 5
                });
            }
            for (var i = 0; i < 28; i++)
            {
                evals.Add(new AiTeamEvaluationRecord
                {
                    BucketKey = key,
                    Slots = new[] { "fighter.d" + i, "fighter.e" + i, "fighter.f" + i, "fighter.g" + i },
                    DisplayArchetype = "Reckless · D" + i + " / E" + i,
                    Wins = 25, Losses = 15, Draws = 0,
                    EloRating = 1650 - i * 3
                });
            }

            var cfg = TeamMetaRankingConfig.Default;
            cfg.MinBucketAiMatches = 20;
            cfg.MinTeamAiMatches = 5;
            cfg.MaxEntriesPerBucket = 40;
            cfg.MaxCharacterAppearancesInTop20 = 3;
            cfg.MaxCharacterShareInBucket = 0.25; // max 10 of 40

            var snap = TeamMetaRankingEngine.BuildSnapshot(profile, "v1", null, evals, 7000, cfg);
            var top20Barbara = snap.Teams.Take(20).Count(t => t.RecommendedSlots.Contains("fighter.barbara"));
            var totalBarbara = snap.Teams.Count(t => t.RecommendedSlots.Contains("fighter.barbara"));

            Assert(top20Barbara <= 3, $"Expected <=3 barbara teams in Top 20, got {top20Barbara}.");
            Assert(totalBarbara <= 10, $"Expected <=25% (10/40) barbara teams in full bucket, got {totalBarbara}.");
            Assert(totalBarbara > 3, $"Deferred barbara teams should still appear in ranks #21..40 up to bucket cap, got {totalBarbara}.");

            // Also verify losing (<1500 Elo) non-capped teams never leapfrog deferred 1600+ Elo winners into Top 20
            var tinyEvals = new List<AiTeamEvaluationRecord>
            {
                new AiTeamEvaluationRecord { BucketKey = key, Slots = new[] { "f.mai", "f.a1", "f.b1", "f.c1" }, Wins = 20, Losses = 4, EloRating = 1640 },
                new AiTeamEvaluationRecord { BucketKey = key, Slots = new[] { "f.mai", "f.a2", "f.b2", "f.c2" }, Wins = 19, Losses = 5, EloRating = 1625 },
                new AiTeamEvaluationRecord { BucketKey = key, Slots = new[] { "f.mai", "f.a3", "f.b3", "f.c3" }, Wins = 18, Losses = 6, EloRating = 1610 },
                new AiTeamEvaluationRecord { BucketKey = key, Slots = new[] { "f.mai", "f.a4", "f.b4", "f.c4" }, Wins = 17, Losses = 7, EloRating = 1595 },
                new AiTeamEvaluationRecord { BucketKey = key, Slots = new[] { "f.x1", "f.x2", "f.x3", "f.x4" }, Wins = 6, Losses = 18, EloRating = 1410 }
            };
            var tinySnap = TeamMetaRankingEngine.BuildSnapshot(profile, "v1", null, tinyEvals, 7001, cfg);
            Assert(tinySnap.Teams[3].EloRating == 1595 && tinySnap.Teams[4].EloRating == 1410,
                "Sub-1500 Elo losing team must never leapfrog a deferred 1595 Elo winning team into Top 20.");
            Pass("AllMetaRankingEnforcesTop20AndBucketCharacterCaps");
        }
    }
}
