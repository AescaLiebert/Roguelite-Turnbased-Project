using System.Threading;
using System.Threading.Tasks;
using FightingAllstar.Contracts.Multiplayer;
using FightingAllstar.Contracts.Projections;
using FightingAllstar.Contracts.Protocol;
using FightingAllstar.Core.Combat;

namespace FightingAllstar.Server.Application.Battle
{
    /// <summary>Server-owned match record; subject membership is loaded from trusted persistence, never command JSON.</summary>
    public sealed class BattleCommandSnapshot
    {
        public string StorageVersion;
        public string PlayerSubjectId;
        public string OpponentSubjectId;
        public string MatchMode = MultiplayerConstants.MatchModePvp;
        public string StageScene = MultiplayerConstants.DefaultStageScene;
        public string PlayerDisplayName;
        public string OpponentDisplayName;
        public long PlayerCombatClass;
        public long OpponentCombatClass;
        public int TurnDurationSeconds = MultiplayerConstants.DefaultTurnDurationSeconds;
        public long TurnDeadlineUnixSeconds;
        public int PlayerConsecutiveTimeouts;
        public int OpponentConsecutiveTimeouts;
        public string CompletionReason;
        public string FriendlyRoomCode;
        public PvpMatchSettlementView PlayerSettlement;
        public PvpMatchSettlementView OpponentSettlement;
        public BattleState State;
        public CommandReceipt<BattleView> ExistingReceipt;
    }

    /// <summary>Atomic write payload updating the private authoritative match and both players' redacted BattleViews.</summary>
    public sealed class BattleCommitRequest
    {
        public BattleState NextState;
        public BattleView PlayerView;
        public BattleView OpponentView;
        public long TurnDeadlineUnixSeconds;
        public int PlayerConsecutiveTimeouts;
        public int OpponentConsecutiveTimeouts;
        public string CompletionReason;
        public string FriendlyRoomCode;
        public bool SettleRankedPvp;
        public string PvpSettlementGrantId;
        public long CommittedAtUnixSeconds;
        public CommandReceipt<BattleView> Receipt;
    }

    /// <summary>Result of an atomic battle commit, returning the finalized (and if ranked PvP completed, settled) views.</summary>
    public sealed class BattleCommitOutcome
    {
        public bool Committed;
        public BattleView PlayerView;
        public BattleView OpponentView;

        public static BattleCommitOutcome Conflict() => new BattleCommitOutcome { Committed = false };
        public static BattleCommitOutcome Success(BattleView playerView, BattleView opponentView) =>
            new BattleCommitOutcome { Committed = true, PlayerView = playerView, OpponentView = opponentView };
    }

    /// <summary>Initial authoritative match + dual redacted recipient views created by PvP matchmaking or Friendly Rooms.</summary>
    public sealed class BattleMatchCreationRecord
    {
        public string MatchId;
        public string MatchMode = MultiplayerConstants.MatchModePvp;
        public string StageScene = MultiplayerConstants.DefaultStageScene;
        public string PlayerSubjectId;
        public string OpponentSubjectId;
        public string PlayerDisplayName;
        public string OpponentDisplayName;
        public long PlayerCombatClass;
        public long OpponentCombatClass;
        public int TurnDurationSeconds = MultiplayerConstants.DefaultTurnDurationSeconds;
        public long TurnDeadlineUnixSeconds;
        public string FriendlyRoomCode;
        public long CreatedAtUnixSeconds;
        public BattleState InitialState;
        public BattleView PlayerView;
        public BattleView OpponentView;
    }

    /// <summary>
    /// Persistence adapter must read match and request receipt consistently and atomically compare the match version
    /// while writing the new authoritative state, both per-recipient redacted views, and the idempotency receipt.
    /// Receipt keys are scoped by match and authenticated subject.
    /// </summary>
    public interface IBattleCommandRepository
    {
        Task<BattleCommandSnapshot> ReadAsync(string matchId, string authenticatedSubjectId, string requestId,
            CancellationToken cancellationToken);

        Task<BattleCommitOutcome> TryCommitAsync(string matchId, string authenticatedSubjectId, string expectedStorageVersion,
            BattleCommitRequest commit, CancellationToken cancellationToken);
    }
}
