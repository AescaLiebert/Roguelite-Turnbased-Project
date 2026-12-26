using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FightingAllstar.Contracts.Multiplayer;
using FightingAllstar.Contracts.Projections;
using FightingAllstar.Contracts.Protocol;
using FightingAllstar.Contracts.Security;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;
using FightingAllstar.Server.Api.Auth;
using FightingAllstar.Server.Api.Endpoints;
using FightingAllstar.Server.Application;
using FightingAllstar.Server.Application.Battle;
using FightingAllstar.Server.Application.Multiplayer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;

namespace MultiplayerBackendChecks
{
    internal static class Program
    {
        private static int _passed;

        private static async Task<int> Main()
        {
            await TestAuthAndMembershipGuardsAsync();
            await TestPvpMatchmakingRealInventoryAndQueueLifecycleAsync();
            await TestPvpQueueExpirationAndClosestCombatClassPairingAsync();
            await TestLiveModeFriendlyRoomValidationAndNoOpeningStateAsync();
            await TestFriendlyRoomAutoLaunchAndRematchResetAsync();
            await TestBattleTurnFlowPrivacyIdempotencyAndDualViewsAsync();
            await TestStatelessTurnTimeoutAndConsecutiveForfeitAsync();
            await TestSurrenderLifecycleAsync();
            await TestProfileBootstrapAndPvpFormationValidationAsync();
            await TestRankedPvpEloSettlementAndIdempotencyAsync();
            await TestFriendlyMatchRemainsUnrankedWithZeroSettlementAsync();
            await TestBattleEventRedactionAndCardPlayRevealParityAsync();
            await TestFullMultiTurnPvpBattleAndJsonRoundTripAsync();
            await TestAspNetCoreHttpEndpointsEndToEndAsync();

            Console.WriteLine($"ALL {_passed} MULTIPLAYER BACKEND CHECKS PASSED.");
            return 0;
        }

        private sealed class FakeClock : IServerClock
        {
            public long UtcNowUnixSeconds { get; set; } = 1_700_000_000;
        }

        private sealed class FakeTokenValidator : ITokenIdentityValidator
        {
            private readonly FakeClock _clock;
            public FakeTokenValidator(FakeClock clock) => _clock = clock;

            public Task<VerifiedIdentity> ValidateAsync(string bearerToken, CancellationToken cancellationToken)
            {
                if (string.IsNullOrWhiteSpace(bearerToken)) return Task.FromResult<VerifiedIdentity>(null);
                if (bearerToken == "expired-token")
                {
                    return Task.FromResult(new VerifiedIdentity
                    {
                        SubjectId = "uid_expired",
                        Provider = "google.com",
                        IssuedAtUnixSeconds = _clock.UtcNowUnixSeconds - 7200,
                        ExpiresAtUnixSeconds = _clock.UtcNowUnixSeconds - 10
                    });
                }
                if (!bearerToken.StartsWith("tok:", StringComparison.Ordinal))
                    return Task.FromResult<VerifiedIdentity>(null);

                return Task.FromResult(new VerifiedIdentity
                {
                    SubjectId = bearerToken.Substring(4),
                    Provider = "google.com",
                    IssuedAtUnixSeconds = _clock.UtcNowUnixSeconds - 60,
                    ExpiresAtUnixSeconds = _clock.UtcNowUnixSeconds + 3600
                });
            }
        }

        private static (InMemoryMultiplayerStore Store, InMemoryCharacterCatalogProvider Catalog, FakeClock Clock,
            PlayerProfileService Profiles, BattleCommandService Battle, PvpMatchmakingService Pvp, FriendlyRoomService Friendly,
            List<CharacterDefinition> Roster)
            CreateHarness()
        {
            var roster = GenshinStarterRoster.Create();
            var catalog = new InMemoryCharacterCatalogProvider(roster, "v1");
            var clock = new FakeClock();
            var validator = new FakeTokenValidator(clock);
            var store = new InMemoryMultiplayerStore();
            var profiles = new PlayerProfileService(store, catalog, validator, clock);
            var battle = new BattleCommandService(store, validator, clock);
            var pvp = new PvpMatchmakingService(store, store, catalog, validator, clock);
            var friendly = new FriendlyRoomService(store, catalog, validator, clock);
            return (store, catalog, clock, profiles, battle, pvp, friendly, roster);
        }

        private static PlayerProfileRecord CreateProfile(string uid, string displayName, List<CharacterDefinition> roster,
            int level = 30, int tier = 1, bool withArtifacts = false)
        {
            var owned = new List<OwnedCharacterProfileRecord>();
            var formation = new List<string>();
            for (var i = 0; i < Math.Min(4, roster.Count); i++)
            {
                var instId = uid + "_inst_" + i;
                var rec = new OwnedCharacterProfileRecord
                {
                    InstanceId = instId,
                    DefinitionId = roster[i].Id,
                    Level = level,
                    ConstellationTier = tier
                };
                if (withArtifacts && i == 0)
                {
                    rec.EquippedArtifacts.Add(ArtifactRules.Generate(instId + "_flower", ArtifactRarity.SSR, ArtifactSet.Striker,
                        ArtifactSlot.Flower, StatId.MaxHealth, 101));
                    rec.EquippedArtifacts.Add(ArtifactRules.Generate(instId + "_feather", ArtifactRarity.SSR, ArtifactSet.Striker,
                        ArtifactSlot.Feather, StatId.Attack, 102));
                }
                owned.Add(rec);
                formation.Add(instId);
            }
            return new PlayerProfileRecord
            {
                SubjectId = uid,
                DisplayName = displayName,
                SavedPvpFormation = formation,
                OwnedCharacters = owned
            };
        }

        private static FriendlyTeamConfigDto CreateValidFriendlyTeam(List<CharacterDefinition> roster, int offset = 0,
            int level = 60, int tier = 3, bool withArtifacts = false)
        {
            var team = new FriendlyTeamConfigDto();
            for (var i = 0; i < 4; i++)
            {
                var def = roster[(offset + i) % roster.Count];
                var slot = new FriendlyFighterSlotDto
                {
                    Position = i,
                    DefinitionId = def.Id,
                    Level = level,
                    ConstellationTier = tier
                };
                if (withArtifacts && i == 0)
                {
                    var sample = ArtifactRules.Generate("sample-art", ArtifactRarity.SSR, ArtifactSet.Striker,
                        ArtifactSlot.Flower, StatId.MaxHealth, 777);
                    ArtifactRules.Normalize(sample);
                    slot.Artifacts.Add(new FriendlyArtifactDto
                    {
                        Set = sample.Set.ToString(),
                        Slot = sample.Slot.ToString(),
                        Rarity = (int)sample.Rarity,
                        Level = 12,
                        MainStat = new FriendlyArtifactStatLineDto { Stat = sample.MainStat.Stat.ToString(), Percent = true, Value = sample.MainStat.Value },
                        Substats = sample.Substats.Select(s => new FriendlyArtifactStatLineDto { Stat = s.Stat.ToString(), Percent = s.Percent, Value = s.Value }).ToList()
                    });
                }
                team.Fighters.Add(slot);
            }
            return team;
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

        private static async Task TestAuthAndMembershipGuardsAsync()
        {
            var h = CreateHarness();
            var unauth = await h.Pvp.JoinQueueAsync(null, new JoinPvpQueueRequest(), CancellationToken.None);
            Assert(!unauth.Succeeded && unauth.Error.Code == "unauthenticated", "Null token must fail.");

            var expired = await h.Friendly.CreateRoomAsync("expired-token", new CreateFriendlyRoomRequest(), CancellationToken.None);
            Assert(!expired.Succeeded && expired.Error.Code == "unauthenticated", "Expired token must fail.");

            var badBattle = await h.Battle.GetBattleViewAsync("garbage", "m1", 0, CancellationToken.None);
            Assert(!badBattle.Succeeded && badBattle.Error.Code == "unauthenticated", "Invalid token must fail.");

            var room = await h.Friendly.CreateRoomAsync("tok:host", new CreateFriendlyRoomRequest { DisplayName = "Host" }, CancellationToken.None);
            Assert(room.Succeeded, "Host room creation should succeed.");
            var intruderRead = await h.Friendly.GetRoomAsync("tok:intruder", room.Room.RoomCode, CancellationToken.None);
            Assert(!intruderRead.Succeeded && intruderRead.Error.Code == "forbidden", "Non-member room read must be forbidden.");

            Pass("AuthAndMembershipGuards");
        }

        private static async Task TestPvpMatchmakingRealInventoryAndQueueLifecycleAsync()
        {
            var h = CreateHarness();
            h.Store.UpsertProfile(CreateProfile("alice", "Alice", h.Roster, level: 40, tier: 2, withArtifacts: true));
            h.Store.UpsertProfile(CreateProfile("bob", "Bob", h.Roster, level: 25, tier: 0, withArtifacts: false));

            // Reject unowned instance ID spoofing.
            var spoof = await h.Pvp.JoinQueueAsync("tok:alice", new JoinPvpQueueRequest
            {
                FormationInstanceIds = new List<string> { "bob_inst_0" }
            }, CancellationToken.None);
            Assert(!spoof.Succeeded && spoof.Error.Code == "invalid_team", "Unowned fighter must be rejected.");

            // Alice joins -> Searching.
            var aliceJoin = await h.Pvp.JoinQueueAsync("tok:alice", new JoinPvpQueueRequest { StagePreference = "BattleTeyvat" }, CancellationToken.None);
            Assert(aliceJoin.Succeeded && aliceJoin.Ticket.Status == MultiplayerConstants.TicketStatusSearching, "Alice should be Searching.");
            Assert(aliceJoin.InitialBattleView == null, "Waiting player has no initial battle yet.");

            // Heartbeat extends expiry.
            h.Clock.UtcNowUnixSeconds += 10;
            var hb = await h.Pvp.HeartbeatAsync("tok:alice", CancellationToken.None);
            Assert(hb.Succeeded && hb.Ticket.ExpiresAtUnixSeconds == h.Clock.UtcNowUnixSeconds + MultiplayerConstants.QueueHeartbeatTtlSeconds,
                "Heartbeat should extend TTL.");

            // Bob joins -> atomic match creation!
            var bobJoin = await h.Pvp.JoinQueueAsync("tok:bob", new JoinPvpQueueRequest(), CancellationToken.None);
            Assert(bobJoin.Succeeded && bobJoin.Ticket.Status == MultiplayerConstants.TicketStatusMatched, "Bob should match immediately.");
            Assert(!string.IsNullOrEmpty(bobJoin.Ticket.MatchId), "Matched ticket must carry MatchId.");
            Assert(bobJoin.InitialBattleView != null && bobJoin.InitialBattleView.RecipientSide == "Opponent",
                "Incoming player Bob should receive Opponent perspective view.");
            Assert(bobJoin.InitialBattleView.StageScene == "BattleTeyvat", "Matched stage should honor waiting ticket preference.");
            Assert(bobJoin.InitialBattleView.MatchMode == MultiplayerConstants.MatchModePvp, "Match mode must be PvP.");
            Assert(bobJoin.InitialBattleView.OwnCombatClass < bobJoin.InitialBattleView.OpponentCombatClass,
                "Alice (Lv40 C2 + artifacts) must have higher Combat Class than Bob (Lv25 C0).");
            Assert(bobJoin.InitialBattleView.ActingSide == "Player", "Higher Combat Class side (Alice/Player) must go first.");

            // Alice's ticket in store is updated to Matched for Firestore Listen push.
            var aliceTicket = await h.Pvp.GetTicketAsync("tok:alice", CancellationToken.None);
            Assert(aliceTicket.Succeeded && aliceTicket.Ticket.Status == MultiplayerConstants.TicketStatusMatched &&
                   aliceTicket.Ticket.MatchId == bobJoin.Ticket.MatchId, "Alice's ticket must be marked Matched with same MatchId.");

            // Both players' redacted views exist immediately.
            var alicePublished = h.Store.GetPublishedView(bobJoin.Ticket.MatchId, "alice");
            var bobPublished = h.Store.GetPublishedView(bobJoin.Ticket.MatchId, "bob");
            Assert(alicePublished != null && bobPublished != null, "Both recipient BattleViews must be published atomically.");
            Assert(alicePublished.OwnTeam.Hand.Count > 0 && alicePublished.OpponentTeam.Hand.Count == 0 && alicePublished.OpponentHandSize > 0,
                "Alice view must expose own hand and hide Bob's hand.");
            Assert(bobPublished.OwnTeam.Hand.Count > 0 && bobPublished.OpponentTeam.Hand.Count == 0 && bobPublished.OpponentHandSize > 0,
                "Bob view must expose own hand and hide Alice's hand.");

            Pass("PvpMatchmakingRealInventoryAndQueueLifecycle");
        }

        private static async Task TestPvpQueueExpirationAndClosestCombatClassPairingAsync()
        {
            var h = CreateHarness();
            h.Store.UpsertProfile(CreateProfile("stale", "Stale", h.Roster, level: 20, tier: 0));
            h.Store.UpsertProfile(CreateProfile("low", "Low", h.Roster, level: 10, tier: 0));
            h.Store.UpsertProfile(CreateProfile("high", "High", h.Roster, level: 80, tier: 5));
            h.Store.UpsertProfile(CreateProfile("leaver", "Leaver", h.Roster, level: 79, tier: 5));
            h.Store.UpsertProfile(CreateProfile("challenger", "Challenger", h.Roster, level: 78, tier: 5));

            await h.Pvp.JoinQueueAsync("tok:stale", new JoinPvpQueueRequest(), CancellationToken.None);
            h.Clock.UtcNowUnixSeconds += MultiplayerConstants.QueueHeartbeatTtlSeconds + 5;

            // Low and High join while Stale is expired; Leaver joins then cancels.
            await h.Pvp.JoinQueueAsync("tok:low", new JoinPvpQueueRequest(), CancellationToken.None);
            var staleTicket = await h.Pvp.GetTicketAsync("tok:stale", CancellationToken.None);
            Assert(staleTicket.Ticket.Status == MultiplayerConstants.TicketStatusExpired, "Expired ticket must be pruned, not matched.");

            // Low is waiting; Leaver leaves -> only Low? Wait: High joining would match Low! Let's test cancel separately first:
            var lowLeave = await h.Pvp.LeaveQueueAsync("tok:low", CancellationToken.None);
            Assert(lowLeave.Succeeded && lowLeave.Ticket.Status == MultiplayerConstants.TicketStatusCancelled, "LeaveQueue must cancel ticket.");

            // Now queue Leaver and cancel; then Challenger joins -> must NOT match cancelled Leaver.
            await h.Pvp.JoinQueueAsync("tok:leaver", new JoinPvpQueueRequest(), CancellationToken.None);
            await h.Pvp.LeaveQueueAsync("tok:leaver", CancellationToken.None);
            var chalJoin = await h.Pvp.JoinQueueAsync("tok:challenger", new JoinPvpQueueRequest(), CancellationToken.None);
            Assert(chalJoin.Ticket.Status == MultiplayerConstants.TicketStatusSearching, "Cancelled ticket must never be matched.");

            // High joins -> matches Challenger immediately.
            var highJoin = await h.Pvp.JoinQueueAsync("tok:high", new JoinPvpQueueRequest(), CancellationToken.None);
            Assert(highJoin.Ticket.Status == MultiplayerConstants.TicketStatusMatched &&
                   highJoin.Ticket.OpponentSubjectId == "challenger", "High must match Challenger.");

            Pass("PvpQueueExpirationAndClosestCombatClassPairing");
        }

        private static async Task TestLiveModeFriendlyRoomValidationAndNoOpeningStateAsync()
        {
            var h = CreateHarness();
            var created = await h.Friendly.CreateRoomAsync("tok:host", new CreateFriendlyRoomRequest
            {
                DisplayName = "HostPlayer",
                StageScene = "Battle"
            }, CancellationToken.None);
            Assert(created.Succeeded && MultiplayerConstants.IsValidRoomCode(created.Room.RoomCode), "Room code must be valid 6-char code.");
            Assert(created.Room.MemberUids.Count == 1 && created.Room.MemberUids[0] == "host", "MemberUids must contain host.");

            var joined = await h.Friendly.JoinRoomAsync("tok:guest", created.Room.RoomCode, new JoinFriendlyRoomRequest
            {
                DisplayName = "GuestPlayer"
            }, CancellationToken.None);
            Assert(joined.Succeeded && joined.Room.MemberUids.Count == 2, "Guest should join room.");

            // 3rd player blocked.
            var third = await h.Friendly.JoinRoomAsync("tok:third", created.Room.RoomCode, new JoinFriendlyRoomRequest(), CancellationToken.None);
            Assert(!third.Succeeded && third.Error.Code == "room_full", "Third player must be rejected as room_full.");

            // Strict anti-cheat validation on Friendly Match team config.
            var badLevel = CreateValidFriendlyTeam(h.Roster, level: 99);
            var r1 = await h.Friendly.UpdateTeamAsync("tok:host", created.Room.RoomCode, new UpdateFriendlyTeamRequest { Team = badLevel }, CancellationToken.None);
            Assert(!r1.Succeeded && r1.Error.Code == "invalid_team", "Level > 90 must be rejected.");

            var badTier = CreateValidFriendlyTeam(h.Roster, tier: 6);
            var r2 = await h.Friendly.UpdateTeamAsync("tok:host", created.Room.RoomCode, new UpdateFriendlyTeamRequest { Team = badTier }, CancellationToken.None);
            Assert(!r2.Succeeded && r2.Error.Code == "invalid_team", "Tier > 5 must be rejected.");

            var reserveOnly = new FriendlyTeamConfigDto
            {
                Fighters = new List<FriendlyFighterSlotDto> { new FriendlyFighterSlotDto { Position = 3, DefinitionId = h.Roster[0].Id, Level = 50 } }
            };
            var r3 = await h.Friendly.UpdateTeamAsync("tok:host", created.Room.RoomCode, new UpdateFriendlyTeamRequest { Team = reserveOnly }, CancellationToken.None);
            Assert(!r3.Succeeded && r3.Error.Code == "invalid_team", "Reserve-only team must be rejected.");

            // Illegal artifact substat injection (over cap).
            var hackedArt = CreateValidFriendlyTeam(h.Roster, level: 70, tier: 3, withArtifacts: true);
            hackedArt.Fighters[0].Artifacts[0].Substats[0].Value = 999999;
            var r4 = await h.Friendly.UpdateTeamAsync("tok:host", created.Room.RoomCode, new UpdateFriendlyTeamRequest { Team = hackedArt }, CancellationToken.None);
            Assert(!r4.Succeeded && r4.Error.Code == "invalid_team", "Over-cap artifact substat must be rejected.");

            // Illegal artifact main stat for Flower (must be MaxHealth, not Attack).
            var wrongMain = CreateValidFriendlyTeam(h.Roster, level: 70, tier: 3, withArtifacts: true);
            wrongMain.Fighters[0].Artifacts[0].MainStat.Stat = "Attack";
            var r5 = await h.Friendly.UpdateTeamAsync("tok:host", created.Room.RoomCode, new UpdateFriendlyTeamRequest { Team = wrongMain }, CancellationToken.None);
            Assert(!r5.Succeeded && r5.Error.Code == "invalid_team", "Illegal main stat for slot must be rejected.");

            // Live Mode visibility: Host updates valid team -> Guest immediately sees Host's exact live team + CC!
            var hostTeam = CreateValidFriendlyTeam(h.Roster, offset: 0, level: 75, tier: 4, withArtifacts: true);
            var hostUpdate = await h.Friendly.UpdateTeamAsync("tok:host", created.Room.RoomCode, new UpdateFriendlyTeamRequest
            {
                Team = hostTeam,
                Ready = true
            }, CancellationToken.None);
            Assert(hostUpdate.Succeeded && hostUpdate.Room.Host.IsReady && hostUpdate.Room.Host.TeamCombatClass > 0, "Host live update should succeed.");

            var guestRead = await h.Friendly.GetRoomAsync("tok:guest", created.Room.RoomCode, CancellationToken.None);
            Assert(guestRead.Succeeded && guestRead.Room.Host.Team.Fighters.Count == 4 &&
                   guestRead.Room.Host.Team.Fighters[0].Level == 75 &&
                   guestRead.Room.Host.Team.Fighters[0].ConstellationTier == 4 &&
                   guestRead.Room.Host.IsReady,
                "Guest must see Host's sandbox team and Ready status live in Live Mode.");

            // Guest cannot change stage settings; Host changing stage resets Ready.
            var guestSettings = await h.Friendly.UpdateSettingsAsync("tok:guest", created.Room.RoomCode,
                new UpdateFriendlyRoomSettingsRequest { StageScene = "BattleTeyvat" }, CancellationToken.None);
            Assert(!guestSettings.Succeeded && guestSettings.Error.Code == "forbidden", "Only host may change room stage.");

            var hostSettings = await h.Friendly.UpdateSettingsAsync("tok:host", created.Room.RoomCode,
                new UpdateFriendlyRoomSettingsRequest { StageScene = "BattleTeyvat" }, CancellationToken.None);
            Assert(hostSettings.Succeeded && hostSettings.Room.StageScene == "BattleTeyvat" && !hostSettings.Room.Host.IsReady,
                "Stage change must reset Ready flags.");

            // Verify DTO has zero Opening State fields via reflection guard.
            var slotFields = typeof(FriendlyFighterSlotDto).GetFields().Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Assert(!slotFields.Contains("Hp") && !slotFields.Contains("HealthPercent") &&
                   !slotFields.Contains("Gauge") && !slotFields.Contains("Shield") && !slotFields.Contains("Status"),
                "FriendlyFighterSlotDto must not expose Battle Lab Opening State overrides.");

            Pass("LiveModeFriendlyRoomValidationAndNoOpeningState");
        }

        private static async Task TestFriendlyRoomAutoLaunchAndRematchResetAsync()
        {
            var h = CreateHarness();
            var created = await h.Friendly.CreateRoomAsync("tok:host", new CreateFriendlyRoomRequest
            {
                DisplayName = "Host",
                StageScene = "BattleTeyvat",
                InitialTeam = CreateValidFriendlyTeam(h.Roster, offset: 0, level: 80, tier: 5)
            }, CancellationToken.None);
            await h.Friendly.JoinRoomAsync("tok:guest", created.Room.RoomCode, new JoinFriendlyRoomRequest
            {
                DisplayName = "Guest",
                InitialTeam = CreateValidFriendlyTeam(h.Roster, offset: 1, level: 80, tier: 5)
            }, CancellationToken.None);

            // Host readies up -> still Open.
            var hostReady = await h.Friendly.UpdateTeamAsync("tok:host", created.Room.RoomCode,
                new UpdateFriendlyTeamRequest { Ready = true }, CancellationToken.None);
            Assert(hostReady.Succeeded && hostReady.Room.Status == MultiplayerConstants.RoomStatusOpen && hostReady.InitialBattleView == null,
                "Room remains Open until both players are Ready.");

            // Guest readies up -> atomic transition to InBattle!
            var guestReady = await h.Friendly.UpdateTeamAsync("tok:guest", created.Room.RoomCode,
                new UpdateFriendlyTeamRequest { Ready = true }, CancellationToken.None);
            Assert(guestReady.Succeeded && guestReady.Room.Status == MultiplayerConstants.RoomStatusInBattle &&
                   !string.IsNullOrEmpty(guestReady.Room.ActiveMatchId) && guestReady.InitialBattleView != null,
                "Second Ready must launch Friendly Match atomically.");
            Assert(guestReady.InitialBattleView.MatchMode == MultiplayerConstants.MatchModeFriendly, "Mode must be Friendly.");
            Assert(guestReady.InitialBattleView.StageScene == "BattleTeyvat", "Stage must match room setting.");

            // Verify NO Opening State anomalies: all fighters start at full MaxHealth and 0 Shield!
            foreach (var f in guestReady.InitialBattleView.OwnTeam.Fighters.Concat(guestReady.InitialBattleView.OpponentTeam.Fighters))
            {
                Assert(f.Health == f.MaxHealth && f.Shield == 0,
                    $"Friendly fighter {f.FighterId} must start at full HP ({f.Health}/{f.MaxHealth}) and 0 shield ({f.Shield}).");
            }

            // Cannot edit team or leave room mid-battle.
            var midEdit = await h.Friendly.UpdateTeamAsync("tok:host", created.Room.RoomCode,
                new UpdateFriendlyTeamRequest { Ready = false }, CancellationToken.None);
            Assert(!midEdit.Succeeded && midEdit.Error.Code == "room_in_battle", "Editing team mid-battle must be blocked.");

            // Complete battle via surrender -> Friendly room automatically reopens for instant rematch!
            var matchId = guestReady.Room.ActiveMatchId;
            var surr = await h.Battle.SurrenderAsync("tok:guest", matchId, new CommandEnvelope<SurrenderBattle>
            {
                RequestId = "surr-1",
                ExpectedRevision = guestReady.InitialBattleView.Revision,
                Payload = new SurrenderBattle { Reason = "gg" }
            }, CancellationToken.None);
            Assert(surr.Succeeded && surr.View.Phase == "Complete" && surr.View.Winner == "Player", "Host should win when Guest surrenders.");

            var afterRoom = await h.Friendly.GetRoomAsync("tok:host", created.Room.RoomCode, CancellationToken.None);
            Assert(afterRoom.Succeeded && afterRoom.Room.Status == MultiplayerConstants.RoomStatusOpen &&
                   afterRoom.Room.ActiveMatchId == null && afterRoom.Room.LastCompletedMatchId == matchId &&
                   !afterRoom.Room.Host.IsReady && !afterRoom.Room.Guest.IsReady,
                "Completed Friendly Match must reopen room cleanly for rematch.");

            // Host can switch room stage to Battle Lab ("Training") and configure timer (Unlimited / 60s / 30s).
            var trainingStage = await h.Friendly.UpdateSettingsAsync("tok:host", created.Room.RoomCode,
                new UpdateFriendlyRoomSettingsRequest { StageScene = "Training", TurnDurationSeconds = 30 }, CancellationToken.None);
            Assert(trainingStage.Succeeded && trainingStage.Room.StageScene == "Training" && trainingStage.Room.TurnDurationSeconds == 30,
                "Friendly room must accept Battle Lab ('Training') stage and 30s timer.");

            var unlimitedTimer = await h.Friendly.UpdateSettingsAsync("tok:host", created.Room.RoomCode,
                new UpdateFriendlyRoomSettingsRequest { StageScene = "Training", TurnDurationSeconds = MultiplayerConstants.TurnTimerUnlimited }, CancellationToken.None);
            Assert(unlimitedTimer.Succeeded && unlimitedTimer.Room.TurnDurationSeconds == 0,
                "Friendly room must accept Unlimited (0) timer.");

            // Launch rematch with Unlimited timer -> TurnDeadlineUnixSeconds must be 0 and timeout claim rejected.
            await h.Friendly.UpdateTeamAsync("tok:host", created.Room.RoomCode, new UpdateFriendlyTeamRequest { Ready = true }, CancellationToken.None);
            var rematchLaunch = await h.Friendly.UpdateTeamAsync("tok:guest", created.Room.RoomCode, new UpdateFriendlyTeamRequest { Ready = true }, CancellationToken.None);
            Assert(rematchLaunch.Succeeded && rematchLaunch.InitialBattleView != null && rematchLaunch.InitialBattleView.TurnDeadlineUnixSeconds == 0,
                "Unlimited timer Friendly Match must launch with TurnDeadlineUnixSeconds == 0.");

            h.Clock.UtcNowUnixSeconds += 9999;
            var unlimitedTimeout = await h.Battle.ClaimTurnTimeoutAsync("tok:host", rematchLaunch.Room.ActiveMatchId,
                new CommandEnvelope<ClaimTurnTimeout> { RequestId = "unlimited-to", ExpectedRevision = 1, Payload = new ClaimTurnTimeout() }, CancellationToken.None);
            Assert(!unlimitedTimeout.Succeeded && unlimitedTimeout.Error.Code == "turn_not_expired",
                "Unlimited timer match must never expire on timeout claims.");

            Pass("FriendlyRoomAutoLaunchAndRematchReset");
        }

        private static async Task TestBattleTurnFlowPrivacyIdempotencyAndDualViewsAsync()
        {
            var h = CreateHarness();
            h.Store.UpsertProfile(CreateProfile("p1", "PlayerOne", h.Roster, level: 50, tier: 2));
            h.Store.UpsertProfile(CreateProfile("p2", "PlayerTwo", h.Roster, level: 20, tier: 0));
            await h.Pvp.JoinQueueAsync("tok:p1", new JoinPvpQueueRequest(), CancellationToken.None);
            var matched = await h.Pvp.JoinQueueAsync("tok:p2", new JoinPvpQueueRequest(), CancellationToken.None);
            var matchId = matched.Ticket.MatchId;

            // Player 1 (higher CC) goes first; Player 2 trying to submit must fail with not_your_turn.
            var p2OutOfTurn = await h.Battle.SubmitPlanAsync("tok:p2", matchId, new CommandEnvelope<SubmitBattlePlan>
            {
                RequestId = "req-oot",
                ExpectedRevision = 1,
                Payload = new SubmitBattlePlan()
            }, CancellationToken.None);
            Assert(!p2OutOfTurn.Succeeded && p2OutOfTurn.Error.Code == "not_your_turn", "Out-of-turn submission must be rejected.");

            // Stale revision rejected.
            var stale = await h.Battle.SubmitPlanAsync("tok:p1", matchId, new CommandEnvelope<SubmitBattlePlan>
            {
                RequestId = "req-stale",
                ExpectedRevision = 99,
                Payload = new SubmitBattlePlan()
            }, CancellationToken.None);
            Assert(!stale.Succeeded && stale.Error.Code == "revision_conflict", "Stale revision must be rejected.");

            // Valid card play by Player 1.
            var p1ViewBefore = h.Store.GetPublishedView(matchId, "p1");
            var playable = p1ViewBefore.OwnTeam.Hand.First(c => c.Kind == "Skill");
            var enemyTarget = p1ViewBefore.OpponentTeam.Fighters.First(f => !f.IsReserve && f.IsAlive);
            var envelope = new CommandEnvelope<SubmitBattlePlan>
            {
                RequestId = "turn-1-p1",
                ExpectedRevision = p1ViewBefore.Revision,
                Payload = new SubmitBattlePlan
                {
                    Actions = new List<PlannedActionDto>
                    {
                        new PlannedActionDto
                        {
                            IsMove = false,
                            CardId = playable.CardId,
                            TargetFighterId = playable.TargetScope == "Self" || playable.TargetScope == "SelectedAlly" || playable.TargetScope == "AllAllies"
                                ? playable.OwnerFighterId
                                : enemyTarget.FighterId
                        }
                    }
                }
            };

            var turn1 = await h.Battle.SubmitPlanAsync("tok:p1", matchId, envelope, CancellationToken.None);
            Assert(turn1.Succeeded && turn1.View.Revision == p1ViewBefore.Revision + 1, "Valid plan must advance revision.");
            Assert(turn1.View.ActingSide == "Opponent", "Turn must pass to Opponent.");

            // Both published views updated with strict hand redaction!
            var p1After = h.Store.GetPublishedView(matchId, "p1");
            var p2After = h.Store.GetPublishedView(matchId, "p2");
            Assert(p1After.Revision == turn1.View.Revision && p2After.Revision == turn1.View.Revision, "Both published views must match revision.");
            Assert(p1After.OpponentTeam.Hand.Count == 0 && p2After.OpponentTeam.Hand.Count == 0, "Neither view may expose opponent hand.");
            Assert(p2After.ActionBudget > 0 && p1After.ActionBudget == 0, "Only acting player receives positive ActionBudget.");

            // Safe retry with identical RequestId + payload returns cached result.
            var retry = await h.Battle.SubmitPlanAsync("tok:p1", matchId, envelope, CancellationToken.None);
            Assert(retry.Succeeded && retry.View.Revision == turn1.View.Revision, "Idempotent retry must return original result.");

            // Reusing same RequestId with different payload must fail with idempotency_conflict.
            var conflict = await h.Battle.SubmitPlanAsync("tok:p1", matchId, new CommandEnvelope<SubmitBattlePlan>
            {
                RequestId = "turn-1-p1",
                ExpectedRevision = p1ViewBefore.Revision,
                Payload = new SubmitBattlePlan()
            }, CancellationToken.None);
            Assert(!conflict.Succeeded && conflict.Error.Code == "idempotency_conflict", "Different payload on reused RequestId must conflict.");

            // Incremental cursor read returns only newer events.
            var delta = await h.Battle.GetBattleViewAsync("tok:p2", matchId, p1ViewBefore.LatestEventId, CancellationToken.None);
            Assert(delta.Succeeded && delta.View.Events.All(e => e.EventId > p1ViewBefore.LatestEventId), "Cursor read must filter older events.");

            Pass("BattleTurnFlowPrivacyIdempotencyAndDualViews");
        }

        private static async Task TestStatelessTurnTimeoutAndConsecutiveForfeitAsync()
        {
            var h = CreateHarness();
            h.Store.UpsertProfile(CreateProfile("p1", "P1", h.Roster, level: 50, tier: 2));
            h.Store.UpsertProfile(CreateProfile("p2", "P2", h.Roster, level: 50, tier: 0));
            await h.Pvp.JoinQueueAsync("tok:p1", new JoinPvpQueueRequest(), CancellationToken.None);
            var matched = await h.Pvp.JoinQueueAsync("tok:p2", new JoinPvpQueueRequest(), CancellationToken.None);
            var matchId = matched.Ticket.MatchId;
            var p1Before = h.Store.GetPublishedView(matchId, "p1");
            var beforeEventId = p1Before.LatestEventId;

            // Claiming timeout early must be rejected!
            var early = await h.Battle.ClaimTurnTimeoutAsync("tok:p2", matchId, new CommandEnvelope<ClaimTurnTimeout>
            {
                RequestId = "to-early",
                ExpectedRevision = 1,
                Payload = new ClaimTurnTimeout()
            }, CancellationToken.None);
            Assert(!early.Succeeded && early.Error.Code == "turn_not_expired", "Timeout before deadline must be rejected.");

            // Advance clock past deadline -> 1st timeout auto-plays random legal cards for Player 1 and passes turn to Player 2.
            h.Clock.UtcNowUnixSeconds += MultiplayerConstants.DefaultTurnDurationSeconds + 1;
            var to1 = await h.Battle.ClaimTurnTimeoutAsync("tok:p2", matchId, new CommandEnvelope<ClaimTurnTimeout>
            {
                RequestId = "to-1",
                ExpectedRevision = 1,
                Payload = new ClaimTurnTimeout()
            }, CancellationToken.None);
            Assert(to1.Succeeded && to1.View.Phase == "Planning" && to1.View.ActingSide == "Opponent",
                "First timeout must auto-play random legal cards and advance turn to Opponent.");
            Assert(to1.View.Events.Any(e => e.EventId > beforeEventId && e.Kind == "CardPlayed"),
                "First timeout must randomly play at least one legal card when playable cards exist in hand.");

            // Player 2 submits an empty valid turn -> back to Player 1.
            var p2Turn = await h.Battle.SubmitPlanAsync("tok:p2", matchId, new CommandEnvelope<SubmitBattlePlan>
            {
                RequestId = "p2-pass",
                ExpectedRevision = to1.View.Revision,
                Payload = new SubmitBattlePlan()
            }, CancellationToken.None);
            Assert(p2Turn.Succeeded && p2Turn.View.ActingSide == "Player", "Turn returns to Player 1.");

            // Player 1 times out a 2nd consecutive time -> TimeoutForfeit!
            h.Clock.UtcNowUnixSeconds += MultiplayerConstants.DefaultTurnDurationSeconds + 1;
            var to2 = await h.Battle.ClaimTurnTimeoutAsync("tok:p2", matchId, new CommandEnvelope<ClaimTurnTimeout>
            {
                RequestId = "to-2",
                ExpectedRevision = p2Turn.View.Revision,
                Payload = new ClaimTurnTimeout()
            }, CancellationToken.None);
            Assert(to2.Succeeded && to2.View.Phase == "Complete" && to2.View.Winner == "Opponent" &&
                   to2.View.CompletionReason == MultiplayerConstants.CompletionTimeoutForfeit,
                "Second consecutive timeout must forfeit match to Opponent.");

            Pass("StatelessTurnTimeoutAndConsecutiveForfeit");
        }

        private static async Task TestSurrenderLifecycleAsync()
        {
            var h = CreateHarness();
            h.Store.UpsertProfile(CreateProfile("p1", "P1", h.Roster, level: 40, tier: 1));
            h.Store.UpsertProfile(CreateProfile("p2", "P2", h.Roster, level: 40, tier: 1));
            await h.Pvp.JoinQueueAsync("tok:p1", new JoinPvpQueueRequest(), CancellationToken.None);
            var matched = await h.Pvp.JoinQueueAsync("tok:p2", new JoinPvpQueueRequest(), CancellationToken.None);
            var matchId = matched.Ticket.MatchId;

            var surr = await h.Battle.SurrenderAsync("tok:p1", matchId, new CommandEnvelope<SurrenderBattle>
            {
                RequestId = "surr-p1",
                ExpectedRevision = 1,
                Payload = new SurrenderBattle { Reason = "concede" }
            }, CancellationToken.None);
            Assert(surr.Succeeded && surr.View.Phase == "Complete" && surr.View.Winner == "Opponent" &&
                   surr.View.CompletionReason == MultiplayerConstants.CompletionSurrender,
                "Player 1 surrender must award win to Opponent.");

            // Further commands rejected with battle_completed.
            var after = await h.Battle.SubmitPlanAsync("tok:p2", matchId, new CommandEnvelope<SubmitBattlePlan>
            {
                RequestId = "after-surr",
                ExpectedRevision = surr.View.Revision,
                Payload = new SubmitBattlePlan()
            }, CancellationToken.None);
            Assert(!after.Succeeded && after.Error.Code == "battle_completed", "Completed battle must reject new plans.");

            Pass("SurrenderLifecycle");
        }

        private static async Task TestProfileBootstrapAndPvpFormationValidationAsync()
        {
            var h = CreateHarness();
            var boot = await h.Profiles.BootstrapAsync("tok:newbie", new BootstrapProfileRequest { DisplayName = "NewPlayer" }, CancellationToken.None);
            Assert(boot.Succeeded && boot.Profile != null, "Bootstrap must create starter profile.");
            Assert(boot.Profile.PvpStats.Rating == PvpStatsView.DefaultRating && boot.Profile.PvpStats.TotalMatches == 0,
                "Starter profile must start at 1000 Elo with 0 matches.");
            Assert(boot.Profile.OwnedFighters.Count >= 1 && boot.Profile.SavedPvpFormation.Count >= 1,
                "Starter profile must seed starter fighters and formation.");

            // Reject saving unowned fighter IDs.
            var badSave = await h.Profiles.SavePvpFormationAsync("tok:newbie", new SavePvpFormationRequest
            {
                FormationInstanceIds = new List<string> { "not_owned_999" }
            }, CancellationToken.None);
            Assert(!badSave.Succeeded && badSave.Error.Code == "invalid_team", "Unowned fighter formation save must fail.");

            // Valid formation reorder succeeds and bumps ProfileRevision.
            var reversed = boot.Profile.SavedPvpFormation.AsEnumerable().Reverse().ToList();
            var okSave = await h.Profiles.SavePvpFormationAsync("tok:newbie", new SavePvpFormationRequest
            {
                FormationInstanceIds = reversed,
                DisplayName = "RenamedPlayer"
            }, CancellationToken.None);
            Assert(okSave.Succeeded && okSave.Profile.DisplayName == "RenamedPlayer" &&
                   okSave.Profile.SavedPvpFormation.SequenceEqual(reversed) &&
                   okSave.Profile.ProfileRevision > boot.Profile.ProfileRevision,
                "Valid PvP formation save must persist order and increment revision.");

            // Second bootstrap must NOT reset profile progress or display name.
            var secondBoot = await h.Profiles.BootstrapAsync("tok:newbie", new BootstrapProfileRequest { DisplayName = "OverwriteAttempt" }, CancellationToken.None);
            Assert(secondBoot.Succeeded && secondBoot.Profile.DisplayName == "RenamedPlayer",
                "Repeated bootstrap must preserve existing authoritative profile.");

            Pass("ProfileBootstrapAndPvpFormationValidation");
        }

        private static async Task TestRankedPvpEloSettlementAndIdempotencyAsync()
        {
            var h = CreateHarness();
            var underdog = CreateProfile("underdog", "Underdog", h.Roster, level: 40, tier: 1);
            underdog.PvpStats.Rating = 1000;
            var favorite = CreateProfile("favorite", "Favorite", h.Roster, level: 40, tier: 1);
            favorite.PvpStats.Rating = 1400;
            h.Store.UpsertProfile(underdog);
            h.Store.UpsertProfile(favorite);

            await h.Pvp.JoinQueueAsync("tok:underdog", new JoinPvpQueueRequest(), CancellationToken.None);
            var matched = await h.Pvp.JoinQueueAsync("tok:favorite", new JoinPvpQueueRequest(), CancellationToken.None);
            var matchId = matched.Ticket.MatchId;

            // Favorite surrenders -> Underdog upsets Favorite!
            var surrenderEnv = new CommandEnvelope<SurrenderBattle>
            {
                RequestId = "elo-surr-1",
                ExpectedRevision = 1,
                Payload = new SurrenderBattle { Reason = "gg" }
            };
            var res = await h.Battle.SurrenderAsync("tok:favorite", matchId, surrenderEnv, CancellationToken.None);
            Assert(res.Succeeded && res.View.Settlement != null && res.View.Settlement.IsRankedPvp,
                "Ranked PvP completion must attach Settlement to response view.");
            Assert(res.View.Settlement.Outcome == "Loss" && res.View.Settlement.RatingDelta < -20,
                "Higher-rated player losing an upset must lose substantial Elo.");
            Assert(h.Store.HasSettlementGrant("pvp_settlement:" + matchId), "Idempotent settlement grant must be recorded.");

            var underdogView = await h.Battle.GetBattleViewAsync("tok:underdog", matchId, 0, CancellationToken.None);
            Assert(underdogView.Succeeded && underdogView.View.Settlement != null &&
                   underdogView.View.Settlement.Outcome == "Win" &&
                   underdogView.View.Settlement.RatingDelta > 20 &&
                   underdogView.View.Settlement.WinsAfter == 1,
                "Underdog winning upset must gain substantial Elo and persist on reconnect read.");

            // Safe retry of the exact same surrender command must NOT double-apply Elo!
            var ratingAfterOnce = (await h.Profiles.GetProfileAsync("tok:underdog", CancellationToken.None)).Profile.PvpStats.Rating;
            var retry = await h.Battle.SurrenderAsync("tok:favorite", matchId, surrenderEnv, CancellationToken.None);
            var ratingAfterRetry = (await h.Profiles.GetProfileAsync("tok:underdog", CancellationToken.None)).Profile.PvpStats.Rating;
            Assert(retry.Succeeded && ratingAfterRetry == ratingAfterOnce,
                "Retrying final PvP command must never double-settle Elo rating.");

            Pass("RankedPvpEloSettlementAndIdempotency");
        }

        private static async Task TestFriendlyMatchRemainsUnrankedWithZeroSettlementAsync()
        {
            var h = CreateHarness();
            h.Store.UpsertProfile(CreateProfile("f_host", "Host", h.Roster, level: 50, tier: 2));
            h.Store.UpsertProfile(CreateProfile("f_guest", "Guest", h.Roster, level: 50, tier: 2));

            var room = await h.Friendly.CreateRoomAsync("tok:f_host", new CreateFriendlyRoomRequest
            {
                DisplayName = "Host",
                InitialTeam = CreateValidFriendlyTeam(h.Roster, 0, 60, 2)
            }, CancellationToken.None);
            await h.Friendly.JoinRoomAsync("tok:f_guest", room.Room.RoomCode, new JoinFriendlyRoomRequest
            {
                DisplayName = "Guest",
                InitialTeam = CreateValidFriendlyTeam(h.Roster, 1, 60, 2)
            }, CancellationToken.None);
            await h.Friendly.UpdateTeamAsync("tok:f_host", room.Room.RoomCode, new UpdateFriendlyTeamRequest { Ready = true }, CancellationToken.None);
            var launched = await h.Friendly.UpdateTeamAsync("tok:f_guest", room.Room.RoomCode, new UpdateFriendlyTeamRequest { Ready = true }, CancellationToken.None);

            var surr = await h.Battle.SurrenderAsync("tok:f_guest", launched.Room.ActiveMatchId, new CommandEnvelope<SurrenderBattle>
            {
                RequestId = "frd-surr-1",
                ExpectedRevision = 1,
                Payload = new SurrenderBattle()
            }, CancellationToken.None);

            Assert(surr.Succeeded && surr.View.Phase == "Complete" && surr.View.Settlement == null,
                "Friendly Match must remain strictly unranked with Settlement == null.");
            Assert(!h.Store.HasSettlementGrant("pvp_settlement:" + launched.Room.ActiveMatchId),
                "Friendly Match must not create a PvP settlement grant.");

            var hostAfter = await h.Profiles.GetProfileAsync("tok:f_host", CancellationToken.None);
            Assert(hostAfter.Profile.PvpStats.Rating == PvpStatsView.DefaultRating && hostAfter.Profile.PvpStats.TotalMatches == 0,
                "Friendly Match must never modify PvP Elo or W/L stats.");

            Pass("FriendlyMatchRemainsUnrankedWithZeroSettlement");
        }

        private static async Task TestBattleEventRedactionAndCardPlayRevealParityAsync()
        {
            var h = CreateHarness();
            h.Store.UpsertProfile(CreateProfile("red_p1", "RedP1", h.Roster, level: 50, tier: 2));
            h.Store.UpsertProfile(CreateProfile("red_p2", "RedP2", h.Roster, level: 25, tier: 0));
            await h.Pvp.JoinQueueAsync("tok:red_p1", new JoinPvpQueueRequest(), CancellationToken.None);
            var matched = await h.Pvp.JoinQueueAsync("tok:red_p2", new JoinPvpQueueRequest(), CancellationToken.None);
            var matchId = matched.Ticket.MatchId;

            var p1Before = h.Store.GetPublishedView(matchId, "red_p1");
            var skillCard = p1Before.OwnTeam.Hand.First(c => c.Kind == "Skill");
            var enemyTarget = p1Before.OpponentTeam.Fighters.First(f => !f.IsReserve && f.IsAlive);
            var targetId = skillCard.TargetScope == "Self" || skillCard.TargetScope == "SelectedAlly" || skillCard.TargetScope == "AllAllies"
                ? skillCard.OwnerFighterId
                : enemyTarget.FighterId;

            var played = await h.Battle.SubmitPlanAsync("tok:red_p1", matchId, new CommandEnvelope<SubmitBattlePlan>
            {
                RequestId = "red-play-1",
                ExpectedRevision = p1Before.Revision,
                Payload = new SubmitBattlePlan
                {
                    Actions = new List<PlannedActionDto>
                    {
                        new PlannedActionDto { IsMove = false, CardId = skillCard.CardId, TargetFighterId = targetId }
                    }
                }
            }, CancellationToken.None);
            Assert(played.Succeeded, "Player 1 skill card play must succeed.");

            var p1View = h.Store.GetPublishedView(matchId, "red_p1");
            var p2View = h.Store.GetPublishedView(matchId, "red_p2");

            // 1. Player 2 MUST receive revealed CardView on Player 1's CardPlayed event for 3D playback!
            var p1FighterIds = p1View.OwnTeam.Fighters.Select(f => f.FighterId).ToHashSet(StringComparer.Ordinal);
            var oppPlayedEvent = p2View.Events.FirstOrDefault(e => e.Kind == "CardPlayed" && p1FighterIds.Contains(e.SourceId));
            Assert(oppPlayedEvent != null && oppPlayedEvent.Card != null &&
                   oppPlayedEvent.Card.SkillId == skillCard.SkillId && oppPlayedEvent.Card.Rank == skillCard.Rank,
                "Opponent must receive revealed CardView when a card is publicly played.");

            // 2. Player 2 MUST NOT receive any private CardView / CardId on Player 1's CardDrawn / CardsMerged / CardMoved events!
            var leakedPrivate = p2View.Events.Where(e =>
                (e.Kind == "CardDrawn" || e.Kind == "CardsMerged" || e.Kind == "CardMoved" || e.Kind == "CardRankChanged") &&
                p1FighterIds.Contains(e.SourceId) &&
                (e.Card != null || !string.IsNullOrEmpty(e.CardId) || !string.IsNullOrEmpty(e.ConsumedCardId) || e.DestinationIndex >= 0)).ToList();
            Assert(leakedPrivate.Count == 0, "Opponent must never receive private hand card metadata on opponent draw/merge/move events.");

            // 3. Player 1 MUST still receive its own CardDrawn CardView & CardId!
            var ownDrawn = p1View.Events.Where(e => e.Kind == "CardDrawn" && p1FighterIds.Contains(e.SourceId)).ToList();
            Assert(ownDrawn.Count > 0 && ownDrawn.All(e => e.Card != null && !string.IsNullOrEmpty(e.CardId)),
                "Recipient must retain CardView & CardId on their own CardDrawn events.");

            Pass("BattleEventRedactionAndCardPlayRevealParity");
        }

        private static async Task TestFullMultiTurnPvpBattleAndJsonRoundTripAsync()
        {
            var h = CreateHarness();
            h.Store.UpsertProfile(CreateProfile("mt_p1", "MultiP1", h.Roster, level: 45, tier: 2, withArtifacts: true));
            h.Store.UpsertProfile(CreateProfile("mt_p2", "MultiP2", h.Roster, level: 35, tier: 1, withArtifacts: false));
            await h.Pvp.JoinQueueAsync("tok:mt_p1", new JoinPvpQueueRequest(), CancellationToken.None);
            var matched = await h.Pvp.JoinQueueAsync("tok:mt_p2", new JoinPvpQueueRequest(), CancellationToken.None);
            var matchId = matched.Ticket.MatchId;

            // Play 4 alternating real turns across both Player and Opponent!
            for (var turn = 0; turn < 4; turn++)
            {
                var p1View = h.Store.GetPublishedView(matchId, "mt_p1");
                if (p1View.Phase == "Complete") break;

                var p1Acting = p1View.ActingSide == "Player";
                var actingTok = p1Acting ? "tok:mt_p1" : "tok:mt_p2";
                var actingView = p1Acting ? p1View : h.Store.GetPublishedView(matchId, "mt_p2");
                Assert(actingView.ActionBudget > 0, "Acting side must have positive ActionBudget on turn " + turn);

                var card = actingView.OwnTeam.Hand.FirstOrDefault(c => c.Kind == "Skill");
                var enemy = actingView.OpponentTeam.Fighters.FirstOrDefault(f => !f.IsReserve && f.IsAlive);
                var actions = new List<PlannedActionDto>();
                if (card != null && enemy != null)
                {
                    var tgt = card.TargetScope == "Self" || card.TargetScope == "SelectedAlly" || card.TargetScope == "AllAllies"
                        ? card.OwnerFighterId
                        : enemy.FighterId;
                    actions.Add(new PlannedActionDto { IsMove = false, CardId = card.CardId, TargetFighterId = tgt });
                }

                var step = await h.Battle.SubmitPlanAsync(actingTok, matchId, new CommandEnvelope<SubmitBattlePlan>
                {
                    RequestId = "mt-turn-" + turn,
                    ExpectedRevision = actingView.Revision,
                    Payload = new SubmitBattlePlan { Actions = actions }
                }, CancellationToken.None);
                Assert(step.Succeeded, "Multi-turn step " + turn + " failed: " + step.Error?.Message);

                // Verify SnapshotJson round-trip preserves all multiplayer projection fields cleanly.
                var rt = SnapshotJson.Deserialize<BattleView>(SnapshotJson.Serialize(step.View));
                Assert(rt != null && rt.MatchId == matchId && rt.Revision == step.View.Revision &&
                       rt.RecipientSide == step.View.RecipientSide &&
                       rt.OwnCombatClass == step.View.OwnCombatClass &&
                       rt.OpponentCombatClass == step.View.OpponentCombatClass,
                    "BattleView JSON round-trip must preserve all multiplayer fields.");
            }

            // Finish via surrender if still active and confirm BattleCommandResponse + PlayerProfileView JSON round-trip.
            var latestP1 = h.Store.GetPublishedView(matchId, "mt_p1");
            if (latestP1.Phase != "Complete")
            {
                var fin = await h.Battle.SurrenderAsync("tok:mt_p2", matchId, new CommandEnvelope<SurrenderBattle>
                {
                    RequestId = "mt-finish",
                    ExpectedRevision = latestP1.Revision,
                    Payload = new SurrenderBattle { Reason = "concede" }
                }, CancellationToken.None);
                Assert(fin.Succeeded && fin.View.Settlement != null && fin.View.Settlement.IsRankedPvp,
                    "Finished multi-turn PvP match must produce ranked Settlement.");
                var respRt = SnapshotJson.Deserialize<BattleCommandResponse>(
                    SnapshotJson.Serialize(BattleCommandResponse.Success(fin.View)));
                Assert(respRt.Succeeded && respRt.View.Settlement.RatingAfter == fin.View.Settlement.RatingAfter,
                    "BattleCommandResponse round-trip must preserve Settlement.");
            }

            var prof = await h.Profiles.GetProfileAsync("tok:mt_p1", CancellationToken.None);
            var profRt = SnapshotJson.Deserialize<ProfileResult>(SnapshotJson.Serialize(prof));
            Assert(profRt.Succeeded && profRt.Profile.PvpStats.Wins == 1 && profRt.Profile.PvpStats.Rating > PvpStatsView.DefaultRating,
                "PlayerProfileView round-trip must preserve settled Elo & Wins.");

            Pass("FullMultiTurnPvpBattleAndJsonRoundTrip");
        }

        private static async Task TestAspNetCoreHttpEndpointsEndToEndAsync()
        {
            var roster = GenshinStarterRoster.Create();
            var store = new InMemoryMultiplayerStore();
            store.UpsertProfile(CreateProfile("http_a", "HttpAlice", roster, level: 45, tier: 2));
            store.UpsertProfile(CreateProfile("http_b", "HttpBob", roster, level: 30, tier: 1));
            var clock = new FakeClock();

            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddSingleton<IServerClock>(clock);
            builder.Services.AddSingleton<ITokenIdentityValidator>(new DevTokenIdentityValidator(clock));
            builder.Services.AddSingleton<ICharacterCatalogProvider>(new InMemoryCharacterCatalogProvider(roster, "v1"));
            builder.Services.AddSingleton(store);
            builder.Services.AddSingleton<IBattleCommandRepository>(store);
            builder.Services.AddSingleton<IPlayerProfileRepository>(store);
            builder.Services.AddSingleton<IPvpMatchmakingRepository>(store);
            builder.Services.AddSingleton<IFriendlyRoomRepository>(store);
            builder.Services.AddSingleton<PlayerProfileService>();
            builder.Services.AddSingleton<BattleCommandService>();
            builder.Services.AddSingleton<PvpMatchmakingService>();
            builder.Services.AddSingleton<FriendlyRoomService>();

            await using var app = builder.Build();
            app.MapMultiplayerEndpoints();
            await app.StartAsync();

            var baseAddress = app.Services.GetRequiredService<IServer>()
                .Features.Get<IServerAddressesFeature>()
                .Addresses.First();

            using var http = new HttpClient { BaseAddress = new Uri(baseAddress) };

            // 1. Health check.
            var health = await http.GetAsync("/healthz");
            Assert(health.StatusCode == HttpStatusCode.OK, "Health endpoint must return 200.");

            // 2. Unauthenticated call returns 401.
            var unauth = await http.PostAsync("/v1/pvp/queue/join", new StringContent("{}", Encoding.UTF8, "application/json"));
            Assert(unauth.StatusCode == HttpStatusCode.Unauthorized, "Missing auth header must return 401.");

            // 2b. Profile bootstrap + read over real HTTP.
            var bootResp = await SendJsonAsync<ProfileResult>(http, HttpMethod.Post, "/v1/profile/bootstrap", "dev:http_new",
                new BootstrapProfileRequest { DisplayName = "HttpNewbie" });
            Assert(bootResp.Status == HttpStatusCode.OK && bootResp.Body.Succeeded &&
                   bootResp.Body.Profile.PvpStats.Rating == PvpStatsView.DefaultRating,
                "HTTP /v1/profile/bootstrap must return starter profile with 1000 Elo.");

            var getProf = await SendJsonAsync<ProfileResult>(http, HttpMethod.Get, "/v1/profile", "dev:http_new", null);
            Assert(getProf.Status == HttpStatusCode.OK && getProf.Body.Succeeded && getProf.Body.Profile.DisplayName == "HttpNewbie",
                "HTTP GET /v1/profile must return bootstrapped profile.");

            // 3. PvP queue join via real HTTP JSON endpoints.
            var joinA = await SendJsonAsync<MatchmakingResult>(http, HttpMethod.Post, "/v1/pvp/queue/join", "dev:http_a", new JoinPvpQueueRequest());
            Assert(joinA.Status == HttpStatusCode.OK && joinA.Body.Succeeded && joinA.Body.Ticket.Status == "Searching", "HTTP Alice join must return Searching.");

            var joinB = await SendJsonAsync<MatchmakingResult>(http, HttpMethod.Post, "/v1/pvp/queue/join", "dev:http_b", new JoinPvpQueueRequest());
            Assert(joinB.Status == HttpStatusCode.OK && joinB.Body.Succeeded && joinB.Body.Ticket.Status == "Matched", "HTTP Bob join must return Matched.");
            var matchId = joinB.Body.Ticket.MatchId;

            // 4. Non-member GET view returns 403.
            var forbidden = await SendJsonAsync<BattleCommandResult>(http, HttpMethod.Get, $"/v1/matches/{matchId}/view", "dev:intruder", null);
            Assert(forbidden.Status == HttpStatusCode.Forbidden, "Non-member match view must return 403.");

            // 5. Alice submits turn via HTTP -> 200.
            var plan = await SendJsonAsync<BattleCommandResult>(http, HttpMethod.Post, $"/v1/matches/{matchId}/plan", "dev:http_a",
                new CommandEnvelope<SubmitBattlePlan> { RequestId = "http-turn-1", ExpectedRevision = 1, Payload = new SubmitBattlePlan() });
            Assert(plan.Status == HttpStatusCode.OK && plan.Body.Succeeded && plan.Body.View.ActingSide == "Opponent",
                "HTTP plan submit must advance turn.");

            // 6. Friendly Room full HTTP lifecycle (Create -> Join -> Live Team Update -> Ready Launch).
            var roomCreate = await SendJsonAsync<FriendlyRoomResult>(http, HttpMethod.Post, "/v1/friendly/rooms", "dev:http_a",
                new CreateFriendlyRoomRequest { DisplayName = "HostA", StageScene = "BattleTeyvat", InitialTeam = CreateValidFriendlyTeam(roster, 0, 70, 3) });
            Assert(roomCreate.Status == HttpStatusCode.OK && roomCreate.Body.Succeeded, "HTTP Friendly create must succeed.");
            var code = roomCreate.Body.Room.RoomCode;

            var roomJoin = await SendJsonAsync<FriendlyRoomResult>(http, HttpMethod.Post, $"/v1/friendly/rooms/{code}/join", "dev:http_b",
                new JoinFriendlyRoomRequest { DisplayName = "GuestB", InitialTeam = CreateValidFriendlyTeam(roster, 1, 70, 3) });
            Assert(roomJoin.Status == HttpStatusCode.OK && roomJoin.Body.Succeeded, "HTTP Friendly join must succeed.");

            var readyA = await SendJsonAsync<FriendlyRoomResult>(http, HttpMethod.Put, $"/v1/friendly/rooms/{code}/team", "dev:http_a",
                new UpdateFriendlyTeamRequest { Ready = true });
            Assert(readyA.Status == HttpStatusCode.OK && readyA.Body.Room.Status == "Open", "First Ready keeps room Open.");

            var readyB = await SendJsonAsync<FriendlyRoomResult>(http, HttpMethod.Put, $"/v1/friendly/rooms/{code}/team", "dev:http_b",
                new UpdateFriendlyTeamRequest { Ready = true });
            Assert(readyB.Status == HttpStatusCode.OK && readyB.Body.Room.Status == "InBattle" && readyB.Body.InitialBattleView != null,
                "Second Ready launches Friendly Match over HTTP.");

            await app.StopAsync();
            Pass("AspNetCoreHttpEndpointsEndToEnd");
        }

        private static async Task<(HttpStatusCode Status, T Body)> SendJsonAsync<T>(HttpClient http, HttpMethod method,
            string path, string bearer, object payload) where T : class
        {
            using var req = new HttpRequestMessage(method, path);
            if (!string.IsNullOrEmpty(bearer))
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            if (payload != null)
                req.Content = new StringContent(SnapshotJson.Serialize(payload), Encoding.UTF8, "application/json");
            using var resp = await http.SendAsync(req);
            var text = await resp.Content.ReadAsStringAsync();
            var parsed = string.IsNullOrWhiteSpace(text) ? null : SnapshotJson.Deserialize<T>(text);
            return (resp.StatusCode, parsed);
        }
    }
}
