using System;
using FightingAllstar.Contracts.Multiplayer;
using FightingAllstar.Contracts.Projections;

namespace FightingAllstar.Services.Multiplayer
{
    /// <summary>Scene handoff context for launching Battle / BattleTeyvat in online PvP or online Friendly Match mode.</summary>
    public static class OnlineMatchContext
    {
        public sealed class PendingMatch
        {
            public string MatchId;
            public string MatchMode;
            public string StageScene;
            public string FriendlyRoomCode;
            public BattleView InitialView;
            public Action OnExit;
        }

        private static PendingMatch _pending;

        public static bool IsActive => _pending != null;

        public static void Prepare(string matchId, string matchMode, string stageScene, BattleView initialView,
            string friendlyRoomCode = null, Action onExit = null)
        {
            if (string.IsNullOrWhiteSpace(matchId))
                throw new ArgumentException("An online match ID is required.", nameof(matchId));
            _pending = new PendingMatch
            {
                MatchId = matchId.Trim(),
                MatchMode = string.IsNullOrWhiteSpace(matchMode) ? MultiplayerConstants.MatchModePvp : matchMode,
                StageScene = MultiplayerConstants.NormalizeStageScene(stageScene) ?? MultiplayerConstants.DefaultStageScene,
                FriendlyRoomCode = string.IsNullOrWhiteSpace(friendlyRoomCode) ? null : friendlyRoomCode.Trim().ToUpperInvariant(),
                InitialView = initialView,
                OnExit = onExit
            };
        }

        public static bool TryConsume(out PendingMatch match)
        {
            match = _pending;
            _pending = null;
            return match != null;
        }

        public static void Clear() => _pending = null;
    }
}
