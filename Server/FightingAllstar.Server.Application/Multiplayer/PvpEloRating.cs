using System;
using FightingAllstar.Contracts.Multiplayer;
using FightingAllstar.Core.Combat;

namespace FightingAllstar.Server.Application.Multiplayer
{
    /// <summary>Atomic PvP settlement output written together with the final battle state and grant ledger.</summary>
    public sealed class PvpSettlementOutcome
    {
        public PvpStatsView UpdatedPlayerStats;
        public PvpStatsView UpdatedOpponentStats;
        public PvpMatchSettlementView PlayerSettlement;
        public PvpMatchSettlementView OpponentSettlement;
    }

    /// <summary>Deterministic Elo rating calculator for server-authoritative ranked PvP matches.</summary>
    public static class PvpEloRating
    {
        public const int ProvisionalMatchLimit = 10;
        public const int ProvisionalKFactor = 40;
        public const int StandardKFactor = 32;
        public const int HighTierKFactor = 24;
        public const int HighTierThreshold = 1800;

        public static string GetRankTierName(int rating)
        {
            if (rating >= 2100) return "Grandmaster";
            if (rating >= 1800) return "Master";
            if (rating >= 1500) return "Platinum";
            if (rating >= 1300) return "Gold";
            if (rating >= 1100) return "Silver";
            return "Bronze";
        }

        public static int GetKFactor(PvpStatsView stats)
        {
            if (stats == null || stats.TotalMatches < ProvisionalMatchLimit) return ProvisionalKFactor;
            if (stats.Rating >= HighTierThreshold) return HighTierKFactor;
            return StandardKFactor;
        }

        public static PvpSettlementOutcome Settle(string matchId, PvpStatsView playerBeforeRaw, PvpStatsView opponentBeforeRaw,
            TeamSide? winner, bool isDraw, long nowUnixSeconds)
        {
            var pBefore = Normalize(playerBeforeRaw);
            var oBefore = Normalize(opponentBeforeRaw);

            var expectedPlayer = 1.0 / (1.0 + Math.Pow(10.0, (oBefore.Rating - pBefore.Rating) / 400.0));
            var expectedOpponent = 1.0 - expectedPlayer;

            double scorePlayer;
            double scoreOpponent;
            string playerOutcome;
            string opponentOutcome;

            if (isDraw || !winner.HasValue)
            {
                scorePlayer = 0.5;
                scoreOpponent = 0.5;
                playerOutcome = "Draw";
                opponentOutcome = "Draw";
            }
            else if (winner.Value == TeamSide.Player)
            {
                scorePlayer = 1.0;
                scoreOpponent = 0.0;
                playerOutcome = "Win";
                opponentOutcome = "Loss";
            }
            else
            {
                scorePlayer = 0.0;
                scoreOpponent = 1.0;
                playerOutcome = "Loss";
                opponentOutcome = "Win";
            }

            var pDelta = ComputeDelta(GetKFactor(pBefore), scorePlayer, expectedPlayer, playerOutcome);
            var oDelta = ComputeDelta(GetKFactor(oBefore), scoreOpponent, expectedOpponent, opponentOutcome);

            var pAfter = ApplyStats(pBefore, pDelta, playerOutcome, nowUnixSeconds);
            var oAfter = ApplyStats(oBefore, oDelta, opponentOutcome, nowUnixSeconds);

            return new PvpSettlementOutcome
            {
                UpdatedPlayerStats = pAfter,
                UpdatedOpponentStats = oAfter,
                PlayerSettlement = new PvpMatchSettlementView
                {
                    MatchId = matchId,
                    IsRankedPvp = true,
                    Outcome = playerOutcome,
                    RatingBefore = pBefore.Rating,
                    RatingAfter = pAfter.Rating,
                    RatingDelta = pAfter.Rating - pBefore.Rating,
                    WinsAfter = pAfter.Wins,
                    LossesAfter = pAfter.Losses,
                    DrawsAfter = pAfter.Draws,
                    RankTierName = GetRankTierName(pAfter.Rating)
                },
                OpponentSettlement = new PvpMatchSettlementView
                {
                    MatchId = matchId,
                    IsRankedPvp = true,
                    Outcome = opponentOutcome,
                    RatingBefore = oBefore.Rating,
                    RatingAfter = oAfter.Rating,
                    RatingDelta = oAfter.Rating - oBefore.Rating,
                    WinsAfter = oAfter.Wins,
                    LossesAfter = oAfter.Losses,
                    DrawsAfter = oAfter.Draws,
                    RankTierName = GetRankTierName(oAfter.Rating)
                }
            };
        }

        private static PvpStatsView Normalize(PvpStatsView raw)
        {
            var copy = raw == null ? new PvpStatsView() : raw.Clone();
            if (copy.Rating < PvpStatsView.MinimumRating) copy.Rating = PvpStatsView.DefaultRating;
            if (copy.PeakRating < copy.Rating) copy.PeakRating = copy.Rating;
            return copy;
        }

        private static int ComputeDelta(int kFactor, double actualScore, double expectedScore, string outcome)
        {
            var raw = (int)Math.Round(kFactor * (actualScore - expectedScore), MidpointRounding.AwayFromZero);
            if (outcome == "Win" && raw < 1) return 1;
            if (outcome == "Loss" && raw > -1) return -1;
            return raw;
        }

        private static PvpStatsView ApplyStats(PvpStatsView before, int delta, string outcome, long nowUnixSeconds)
        {
            var after = before.Clone();
            after.Rating = Math.Max(PvpStatsView.MinimumRating, before.Rating + delta);
            if (after.Rating > after.PeakRating) after.PeakRating = after.Rating;
            after.LastMatchAtUnixSeconds = nowUnixSeconds;

            if (outcome == "Win")
            {
                after.Wins++;
                after.CurrentWinStreak++;
                if (after.CurrentWinStreak > after.BestWinStreak) after.BestWinStreak = after.CurrentWinStreak;
            }
            else if (outcome == "Loss")
            {
                after.Losses++;
                after.CurrentWinStreak = 0;
            }
            else
            {
                after.Draws++;
                after.CurrentWinStreak = 0;
            }
            return after;
        }
    }
}
