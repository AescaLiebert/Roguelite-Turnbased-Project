using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FightingAllstar.Contracts.Multiplayer;
using FightingAllstar.Contracts.Projections;
using FightingAllstar.Contracts.Protocol;
using FightingAllstar.Contracts.Security;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Server.Application.Battle
{
    public sealed class BattleCommandResult
    {
        public bool Succeeded;
        public BattleView View;
        public CommandError Error;

        public static BattleCommandResult Success(BattleView view) => new BattleCommandResult { Succeeded = true, View = view };
        public static BattleCommandResult Failure(string code, string message, long revision = 0) =>
            new BattleCommandResult { Error = new CommandError { Code = code, Message = message, CurrentRevision = revision } };
    }

    /// <summary>Applies authenticated battle plans, turn timeouts, and surrenders through the shared Core and stores dual views atomically.</summary>
    public sealed class BattleCommandService
    {
        private readonly IBattleCommandRepository _repository;
        private readonly ITokenIdentityValidator _identityValidator;
        private readonly IServerClock _clock;

        public BattleCommandService(IBattleCommandRepository repository, ITokenIdentityValidator identityValidator, IServerClock clock)
        {
            _repository = repository ?? throw new ArgumentNullException(nameof(repository));
            _identityValidator = identityValidator ?? throw new ArgumentNullException(nameof(identityValidator));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        }

        public async Task<BattleCommandResult> GetBattleViewAsync(string bearerToken, string matchId, long afterEventId,
            CancellationToken cancellationToken)
        {
            var auth = await AuthenticateAsync(bearerToken, cancellationToken).ConfigureAwait(false);
            if (!auth.Succeeded) return auth.Failure;
            if (string.IsNullOrWhiteSpace(matchId))
                return BattleCommandResult.Failure("invalid_match", "A match ID is required.");
            if (afterEventId < 0)
                return BattleCommandResult.Failure("invalid_cursor", "Event cursor cannot be negative.");

            var snapshot = await _repository.ReadAsync(matchId, auth.Identity.SubjectId, null, cancellationToken).ConfigureAwait(false);
            if (snapshot == null || snapshot.State == null)
                return BattleCommandResult.Failure("match_not_found", "No active match was found.");

            var side = GetMemberSide(snapshot, auth.Identity.SubjectId);
            if (!side.HasValue)
                return BattleCommandResult.Failure("forbidden", "This account is not a member of the match.");

            var metadata = BuildMetadata(snapshot, _clock.UtcNowUnixSeconds, snapshot.TurnDeadlineUnixSeconds, snapshot.CompletionReason);
            var view = BattleProjectionBuilder.Build(snapshot.State, side.Value, auth.Identity.SubjectId, afterEventId, metadata);
            view.Settlement = side.Value == TeamSide.Player ? snapshot.PlayerSettlement : snapshot.OpponentSettlement;
            return BattleCommandResult.Success(view);
        }

        public async Task<BattleCommandResult> SubmitPlanAsync(string bearerToken, string matchId,
            CommandEnvelope<SubmitBattlePlan> envelope, CancellationToken cancellationToken)
        {
            var auth = await AuthenticateAsync(bearerToken, cancellationToken).ConfigureAwait(false);
            if (!auth.Succeeded) return auth.Failure;
            if (string.IsNullOrWhiteSpace(matchId))
                return BattleCommandResult.Failure("invalid_match", "A match ID is required.");
            if (envelope == null || envelope.SchemaVersion != 1 || string.IsNullOrWhiteSpace(envelope.RequestId))
                return BattleCommandResult.Failure("invalid_command", "A supported command envelope and request ID are required.");
            if (envelope.Payload == null || envelope.Payload.Actions == null)
                return BattleCommandResult.Failure("invalid_command", "A battle plan is required.");

            var payloadHash = CommandFingerprint.Compute("battle.submit-plan", envelope.RequestId,
                envelope.ExpectedRevision, Canonicalize(envelope.Payload));
            var snapshot = await _repository.ReadAsync(matchId, auth.Identity.SubjectId, envelope.RequestId, cancellationToken)
                .ConfigureAwait(false);
            if (snapshot == null || snapshot.State == null)
                return BattleCommandResult.Failure("match_not_found", "No active match was found.");

            var side = GetMemberSide(snapshot, auth.Identity.SubjectId);
            if (!side.HasValue)
                return BattleCommandResult.Failure("forbidden", "This account is not a member of the match.");

            var existing = CheckExistingReceipt(snapshot, payloadHash);
            if (existing != null) return existing;

            if (snapshot.State.Phase != BattlePhase.Planning || snapshot.State.Winner.HasValue || snapshot.State.IsDraw)
                return BattleCommandResult.Failure("battle_completed", "The battle is no longer accepting turns.", snapshot.State.Revision);
            if (snapshot.State.ActingSide != side.Value)
                return BattleCommandResult.Failure("not_your_turn", "The match is waiting for the other player.", snapshot.State.Revision);
            if (snapshot.State.Revision != envelope.ExpectedRevision)
                return BattleCommandResult.Failure("revision_conflict", "The battle has changed since this plan was prepared.", snapshot.State.Revision);

            var plan = new TurnPlan { RequestId = envelope.RequestId, ExpectedRevision = envelope.ExpectedRevision };
            foreach (var action in envelope.Payload.Actions)
            {
                if (action == null)
                    return BattleCommandResult.Failure("invalid_command", "The plan contains an empty action.", snapshot.State.Revision);
                plan.Actions.Add(new PlannedAction
                {
                    IsMove = action.IsMove,
                    CardId = action.CardId,
                    TargetFighterId = action.TargetFighterId,
                    DestinationIndex = action.DestinationIndex
                });
            }

            if (!BattleEngine.TryResolvePlan(snapshot.State, plan, out var nextState, out var error))
                return BattleCommandResult.Failure("illegal_plan", error, snapshot.State.Revision);

            var playerTimeouts = side.Value == TeamSide.Player ? 0 : snapshot.PlayerConsecutiveTimeouts;
            var opponentTimeouts = side.Value == TeamSide.Opponent ? 0 : snapshot.OpponentConsecutiveTimeouts;
            var completionReason = nextState.Phase == BattlePhase.Complete
                ? (nextState.IsDraw ? MultiplayerConstants.CompletionDrawTurnLimit : MultiplayerConstants.CompletionNormal)
                : null;

            return await CommitTransitionAsync(matchId, auth.Identity.SubjectId, side.Value, snapshot, envelope.RequestId,
                payloadHash, nextState, playerTimeouts, opponentTimeouts, completionReason, cancellationToken).ConfigureAwait(false);
        }

        public async Task<BattleCommandResult> ClaimTurnTimeoutAsync(string bearerToken, string matchId,
            CommandEnvelope<ClaimTurnTimeout> envelope, CancellationToken cancellationToken)
        {
            var auth = await AuthenticateAsync(bearerToken, cancellationToken).ConfigureAwait(false);
            if (!auth.Succeeded) return auth.Failure;
            if (string.IsNullOrWhiteSpace(matchId))
                return BattleCommandResult.Failure("invalid_match", "A match ID is required.");
            if (envelope == null || envelope.SchemaVersion != 1 || string.IsNullOrWhiteSpace(envelope.RequestId))
                return BattleCommandResult.Failure("invalid_command", "A supported command envelope and request ID are required.");

            var payloadHash = CommandFingerprint.Compute("battle.claim-timeout", envelope.RequestId,
                envelope.ExpectedRevision, envelope.Payload?.Reason ?? string.Empty);
            var snapshot = await _repository.ReadAsync(matchId, auth.Identity.SubjectId, envelope.RequestId, cancellationToken)
                .ConfigureAwait(false);
            if (snapshot == null || snapshot.State == null)
                return BattleCommandResult.Failure("match_not_found", "No active match was found.");

            var side = GetMemberSide(snapshot, auth.Identity.SubjectId);
            if (!side.HasValue)
                return BattleCommandResult.Failure("forbidden", "This account is not a member of the match.");

            var existing = CheckExistingReceipt(snapshot, payloadHash);
            if (existing != null) return existing;

            if (snapshot.State.Phase != BattlePhase.Planning || snapshot.State.Winner.HasValue || snapshot.State.IsDraw)
                return BattleCommandResult.Failure("battle_completed", "The battle is already complete.", snapshot.State.Revision);
            if (snapshot.State.Revision != envelope.ExpectedRevision)
                return BattleCommandResult.Failure("revision_conflict", "The battle has already advanced.", snapshot.State.Revision);

            var now = _clock.UtcNowUnixSeconds;
            if (snapshot.TurnDeadlineUnixSeconds <= 0 || now < snapshot.TurnDeadlineUnixSeconds)
                return BattleCommandResult.Failure("turn_not_expired", "The active turn timer has not expired yet.", snapshot.State.Revision);

            var timedOutSide = snapshot.State.ActingSide;
            var playerTimeouts = snapshot.PlayerConsecutiveTimeouts + (timedOutSide == TeamSide.Player ? 1 : 0);
            var opponentTimeouts = snapshot.OpponentConsecutiveTimeouts + (timedOutSide == TeamSide.Opponent ? 1 : 0);
            var streak = timedOutSide == TeamSide.Player ? playerTimeouts : opponentTimeouts;

            BattleState nextState;
            string error;
            string completionReason;
            if (streak >= MultiplayerConstants.MaxConsecutiveTimeoutsForForfeit)
            {
                if (!BattleEngine.TryForfeit(snapshot.State, timedOutSide, "Battle ended due to consecutive turn timeouts.", out nextState, out error))
                    return BattleCommandResult.Failure("timeout_failed", error, snapshot.State.Revision);
                completionReason = MultiplayerConstants.CompletionTimeoutForfeit;
            }
            else
            {
                var timeoutPlan = CreateRandomTimeoutPlan(snapshot.State, "timeout:" + envelope.RequestId);
                if (!BattleEngine.TryResolvePlan(snapshot.State, timeoutPlan, out nextState, out error))
                {
                    // Defensive fallback: if random plan fails validation for any unexpected reason, resolve empty pass.
                    var emptyPlan = new TurnPlan
                    {
                        RequestId = "timeout:" + envelope.RequestId,
                        ExpectedRevision = snapshot.State.Revision
                    };
                    if (!BattleEngine.TryResolvePlan(snapshot.State, emptyPlan, out nextState, out error))
                        return BattleCommandResult.Failure("timeout_failed", error, snapshot.State.Revision);
                }
                completionReason = nextState.Phase == BattlePhase.Complete
                    ? (nextState.IsDraw ? MultiplayerConstants.CompletionDrawTurnLimit : MultiplayerConstants.CompletionNormal)
                    : null;
            }

            return await CommitTransitionAsync(matchId, auth.Identity.SubjectId, side.Value, snapshot, envelope.RequestId,
                payloadHash, nextState, playerTimeouts, opponentTimeouts, completionReason, cancellationToken).ConfigureAwait(false);
        }

        public async Task<BattleCommandResult> SurrenderAsync(string bearerToken, string matchId,
            CommandEnvelope<SurrenderBattle> envelope, CancellationToken cancellationToken)
        {
            var auth = await AuthenticateAsync(bearerToken, cancellationToken).ConfigureAwait(false);
            if (!auth.Succeeded) return auth.Failure;
            if (string.IsNullOrWhiteSpace(matchId))
                return BattleCommandResult.Failure("invalid_match", "A match ID is required.");
            if (envelope == null || envelope.SchemaVersion != 1 || string.IsNullOrWhiteSpace(envelope.RequestId))
                return BattleCommandResult.Failure("invalid_command", "A supported command envelope and request ID are required.");

            var payloadHash = CommandFingerprint.Compute("battle.surrender", envelope.RequestId,
                envelope.ExpectedRevision, envelope.Payload?.Reason ?? string.Empty);
            var snapshot = await _repository.ReadAsync(matchId, auth.Identity.SubjectId, envelope.RequestId, cancellationToken)
                .ConfigureAwait(false);
            if (snapshot == null || snapshot.State == null)
                return BattleCommandResult.Failure("match_not_found", "No active match was found.");

            var side = GetMemberSide(snapshot, auth.Identity.SubjectId);
            if (!side.HasValue)
                return BattleCommandResult.Failure("forbidden", "This account is not a member of the match.");

            var existing = CheckExistingReceipt(snapshot, payloadHash);
            if (existing != null) return existing;

            if (snapshot.State.Phase == BattlePhase.Complete || snapshot.State.Winner.HasValue || snapshot.State.IsDraw)
                return BattleCommandResult.Failure("battle_completed", "The battle is already complete.", snapshot.State.Revision);
            if (envelope.ExpectedRevision > 0 && snapshot.State.Revision != envelope.ExpectedRevision)
                return BattleCommandResult.Failure("revision_conflict", "The battle changed before surrender was applied.", snapshot.State.Revision);

            if (!BattleEngine.TryForfeit(snapshot.State, side.Value, side.Value + " surrendered.", out var nextState, out var error))
                return BattleCommandResult.Failure("surrender_failed", error, snapshot.State.Revision);

            return await CommitTransitionAsync(matchId, auth.Identity.SubjectId, side.Value, snapshot, envelope.RequestId,
                payloadHash, nextState, snapshot.PlayerConsecutiveTimeouts, snapshot.OpponentConsecutiveTimeouts,
                MultiplayerConstants.CompletionSurrender, cancellationToken).ConfigureAwait(false);
        }

        public static BattleProjectionMetadata BuildMetadata(BattleCommandSnapshot snapshot, long nowUnixSeconds,
            long turnDeadlineUnixSeconds, string completionReason)
        {
            return new BattleProjectionMetadata
            {
                MatchMode = string.IsNullOrWhiteSpace(snapshot.MatchMode) ? MultiplayerConstants.MatchModePvp : snapshot.MatchMode,
                StageScene = string.IsNullOrWhiteSpace(snapshot.StageScene) ? MultiplayerConstants.DefaultStageScene : snapshot.StageScene,
                PlayerDisplayName = snapshot.PlayerDisplayName,
                OpponentDisplayName = snapshot.OpponentDisplayName,
                PlayerCombatClass = snapshot.PlayerCombatClass,
                OpponentCombatClass = snapshot.OpponentCombatClass,
                TurnDeadlineUnixSeconds = turnDeadlineUnixSeconds,
                ServerTimeUnixSeconds = nowUnixSeconds,
                CompletionReason = completionReason
            };
        }

        private async Task<BattleCommandResult> CommitTransitionAsync(string matchId, string subjectId, TeamSide callerSide,
            BattleCommandSnapshot snapshot, string requestId, string payloadHash, BattleState nextState,
            int playerTimeouts, int opponentTimeouts, string completionReason, CancellationToken cancellationToken)
        {
            var now = _clock.UtcNowUnixSeconds;
            var turnDuration = snapshot.TurnDurationSeconds < 0
                ? MultiplayerConstants.DefaultTurnDurationSeconds
                : snapshot.TurnDurationSeconds;
            var nextDeadline = nextState.Phase == BattlePhase.Planning && turnDuration > 0
                ? now + turnDuration
                : 0;

            var metadata = BuildMetadata(snapshot, now, nextDeadline, completionReason);
            var playerView = BattleProjectionBuilder.Build(nextState, TeamSide.Player, snapshot.PlayerSubjectId, 0, metadata);
            var opponentView = BattleProjectionBuilder.Build(nextState, TeamSide.Opponent, snapshot.OpponentSubjectId, 0, metadata);
            var callerView = callerSide == TeamSide.Player ? playerView : opponentView;

            var receipt = new CommandReceipt<BattleView>
            {
                RequestId = requestId,
                PayloadHash = payloadHash,
                ResultRevision = nextState.Revision,
                Result = callerView
            };

            var isRankedPvpComplete = nextState.Phase == BattlePhase.Complete &&
                string.Equals(snapshot.MatchMode, MultiplayerConstants.MatchModePvp, StringComparison.Ordinal);

            var commit = new BattleCommitRequest
            {
                NextState = nextState,
                PlayerView = playerView,
                OpponentView = opponentView,
                TurnDeadlineUnixSeconds = nextDeadline,
                PlayerConsecutiveTimeouts = playerTimeouts,
                OpponentConsecutiveTimeouts = opponentTimeouts,
                CompletionReason = completionReason,
                FriendlyRoomCode = snapshot.FriendlyRoomCode,
                SettleRankedPvp = isRankedPvpComplete,
                PvpSettlementGrantId = isRankedPvpComplete ? "pvp_settlement:" + matchId : null,
                CommittedAtUnixSeconds = now,
                Receipt = receipt
            };

            var commitOutcome = await _repository.TryCommitAsync(matchId, subjectId, snapshot.StorageVersion, commit, cancellationToken)
                .ConfigureAwait(false);
            if (commitOutcome != null && commitOutcome.Committed)
            {
                var finalCallerView = callerSide == TeamSide.Player
                    ? (commitOutcome.PlayerView ?? playerView)
                    : (commitOutcome.OpponentView ?? opponentView);
                return BattleCommandResult.Success(finalCallerView);
            }

            // Another request may have won the compare-and-swap. Reload to distinguish a safe retry from a stale plan.
            var latest = await _repository.ReadAsync(matchId, subjectId, requestId, cancellationToken).ConfigureAwait(false);
            if (latest == null || !GetMemberSide(latest, subjectId).HasValue)
                return BattleCommandResult.Failure("forbidden", "This account is not a member of the match.");
            if (latest.ExistingReceipt != null)
            {
                if (string.Equals(latest.ExistingReceipt.PayloadHash, payloadHash, StringComparison.Ordinal))
                    return BattleCommandResult.Success(latest.ExistingReceipt.Result);
                return BattleCommandResult.Failure("idempotency_conflict",
                    "This request ID was already used with a different command.", latest.State?.Revision ?? 0);
            }
            return BattleCommandResult.Failure("revision_conflict",
                "The battle changed before this command could be saved.", latest.State?.Revision ?? snapshot.State.Revision);
        }

        private async Task<(bool Succeeded, VerifiedIdentity Identity, BattleCommandResult Failure)> AuthenticateAsync(
            string bearerToken, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(bearerToken))
                return (false, null, BattleCommandResult.Failure("unauthenticated", "A verified account identity is required."));
            var identity = await _identityValidator.ValidateAsync(bearerToken, cancellationToken).ConfigureAwait(false);
            if (identity == null || string.IsNullOrWhiteSpace(identity.SubjectId)
                || identity.ExpiresAtUnixSeconds <= _clock.UtcNowUnixSeconds)
                return (false, null, BattleCommandResult.Failure("unauthenticated", "The supplied identity token is invalid or expired."));
            return (true, identity, null);
        }

        private static BattleCommandResult CheckExistingReceipt(BattleCommandSnapshot snapshot, string payloadHash)
        {
            if (snapshot.ExistingReceipt == null) return null;
            if (!string.Equals(snapshot.ExistingReceipt.PayloadHash, payloadHash, StringComparison.Ordinal))
                return BattleCommandResult.Failure("idempotency_conflict",
                    "This request ID was already used with a different command.", snapshot.State.Revision);
            return BattleCommandResult.Success(snapshot.ExistingReceipt.Result);
        }

        private static TurnPlan CreateRandomTimeoutPlan(BattleState state, string requestId)
        {
            var draft = new PlanDraft(state);
            var seed = state.RngState ^ ((ulong)state.Revision * 0x9E3779B97F4A7C15UL) ^ ((ulong)state.TurnNumber << 32) ^ 0xBF58476D1CE4E5B9UL;
            var rng = new DeterministicRandom(seed);

            while (draft.RemainingActions > 0)
            {
                var team = draft.Preview;
                if (team?.Hand == null || team.Hand.Count == 0) break;

                var candidates = new List<CardState>();
                for (var i = 0; i < team.Hand.Count; i++)
                {
                    var card = team.Hand[i];
                    if (card == null) continue;
                    var owner = team.FindFighter(card.OwnerFighterId);
                    if (owner == null || !owner.IsAlive || owner.IsReserve) continue;

                    EffectDefinition effect;
                    var hasEffect = card.Kind == CardKind.Skill
                        ? CardRules.TryGetSkill(owner.Definition, card.SkillId, card.Rank, out effect)
                        : CardRules.TryGetUltimate(owner.Definition, card.UltimateTier, out effect);
                    if (hasEffect && StatusSystem.IsCardUseBlocked(owner,
                            CardRules.GetEffectCategory(card), card.Rank,
                            card.Kind == CardKind.Ultimate, effect.Sequence != null && effect.Sequence.Count > 0))
                        continue;

                    if (card.Kind == CardKind.Ultimate && owner.PowerGauge < CardRules.UltimateGaugeCost && !team.TrainingDeck)
                        continue;

                    candidates.Add(card);
                }

                if (candidates.Count == 0) break;

                var queuedAny = false;
                while (candidates.Count > 0)
                {
                    var pickIndex = rng.Next(candidates.Count);
                    var chosen = candidates[pickIndex];
                    candidates.RemoveAt(pickIndex);

                    var owner = team.FindFighter(chosen.OwnerFighterId);
                    var targetId = PickTimeoutTargetId(draft, chosen, owner, rng);
                    if (string.IsNullOrEmpty(targetId)) continue;

                    if (draft.QueuePlay(chosen.Id, targetId, out _))
                    {
                        queuedAny = true;
                        break;
                    }
                }

                if (!queuedAny) break;
            }

            return draft.BuildPlan(requestId);
        }

        private static string PickTimeoutTargetId(PlanDraft draft, CardState card, FighterState owner, DeterministicRandom rng)
        {
            if (owner == null || card == null) return null;
            var previewSnapshot = draft.GetPreviewSnapshot();
            var friendly = previewSnapshot.Team(owner.Side);
            var enemy = previewSnapshot.OtherTeam(owner.Side);

            switch (card.TargetScope)
            {
                case EffectTargetScope.Self:
                    return owner.Id;
                case EffectTargetScope.SelectedAlly:
                {
                    var allies = friendly.LivingActive();
                    return allies.Count == 0 ? null : allies[rng.Next(allies.Count)].Id;
                }
                case EffectTargetScope.AllAllies:
                {
                    var allies = friendly.LivingActive();
                    return allies.Count == 0 ? null : allies[0].Id;
                }
                case EffectTargetScope.AllEnemies:
                {
                    var enemies = enemy.LivingActive();
                    return enemies.Count == 0 ? null : enemies[0].Id;
                }
                default:
                {
                    if (!draft.IgnoresTaunt(card))
                    {
                        var taunter = CardTargetingSystem.GetActiveTaunter(enemy);
                        if (taunter != null) return taunter.Id;
                    }
                    var enemies = enemy.LivingActive();
                    return enemies.Count == 0 ? null : enemies[rng.Next(enemies.Count)].Id;
                }
            }
        }

        private static TeamSide? GetMemberSide(BattleCommandSnapshot snapshot, string subjectId)
        {
            if (string.Equals(snapshot.PlayerSubjectId, subjectId, StringComparison.Ordinal)) return TeamSide.Player;
            if (string.Equals(snapshot.OpponentSubjectId, subjectId, StringComparison.Ordinal)) return TeamSide.Opponent;
            return null;
        }

        private static string Canonicalize(SubmitBattlePlan payload)
        {
            var builder = new StringBuilder();
            builder.Append(payload.Actions.Count.ToString(CultureInfo.InvariantCulture)).Append('|');
            foreach (var action in payload.Actions)
            {
                if (action == null) { builder.Append("null|"); continue; }
                builder.Append(action.IsMove ? '1' : '0').Append('|');
                Append(builder, action.CardId);
                Append(builder, action.TargetFighterId);
                builder.Append(action.DestinationIndex.ToString(CultureInfo.InvariantCulture)).Append('|');
            }
            return builder.ToString();
        }

        private static void Append(StringBuilder builder, string value)
        {
            value = value ?? string.Empty;
            builder.Append(value.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(value).Append('|');
        }
    }
}
