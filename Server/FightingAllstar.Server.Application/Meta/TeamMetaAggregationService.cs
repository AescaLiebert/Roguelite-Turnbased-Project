using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FightingAllstar.Contracts.Meta;
using FightingAllstar.Contracts.Protocol;
using FightingAllstar.Contracts.Security;
using FightingAllstar.Core.Meta;
using FightingAllstar.Core.Run;

namespace FightingAllstar.Server.Application.Meta
{
    public sealed class TeamMetaQueryResult
    {
        public bool Succeeded;
        public TeamMetaSnapshot Snapshot;
        public CommandError Error;

        public static TeamMetaQueryResult Success(TeamMetaSnapshot snapshot) =>
            new TeamMetaQueryResult { Succeeded = true, Snapshot = snapshot };

        public static TeamMetaQueryResult Failure(string code, string message) =>
            new TeamMetaQueryResult { Error = new CommandError { Code = code, Message = message } };
    }

    /// <summary>
    /// Server-authoritative Team META harvesting, AI win-rate ingestion, and bucket publishing service.
    /// Enforces strict Phase/Sub-Phase isolation, verified identity, and per-player daily anti-spam deduplication.
    /// </summary>
    public sealed class TeamMetaAggregationService
    {
        private const long SecondsPerDay = 86400;
        private readonly ITeamMetaRepository _repository;
        private readonly ITokenIdentityValidator _identityValidator;
        private readonly IServerClock _clock;

        public TeamMetaAggregationService(
            ITeamMetaRepository repository,
            ITokenIdentityValidator identityValidator,
            IServerClock clock)
        {
            _repository = repository ?? throw new ArgumentNullException(nameof(repository));
            _identityValidator = identityValidator ?? throw new ArgumentNullException(nameof(identityValidator));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        }

        /// <summary>
        /// Called exclusively by trusted server RunService when a player commits a legal online dungeon run.
        /// Deduplicates by (bucketKey, canonicalTeamKey, subjectHash, utcDay) so no player/bot can spam use rate.
        /// </summary>
        public async Task<bool> RecordAuthoritativeRunUsageAsync(
            VerifiedIdentity identity,
            DungeonProfile profile,
            string contentVersion,
            IReadOnlyList<string> formationSlots,
            string runId,
            int difficultyBonusPercent,
            CancellationToken cancellationToken)
        {
            if (identity == null || string.IsNullOrWhiteSpace(identity.SubjectId)) return false;
            if (profile == null) return false;
            if (!TeamMetaKeyRules.TryCanonicalizeTeam(formationSlots, out var teamKey, out var normalizedSlots))
                return false;

            var now = _clock.UtcNowUnixSeconds;
            var dayBucket = now / SecondsPerDay;
            var bucketKey = TeamMetaKeyRules.BuildBucketKey(profile, contentVersion);
            var subjectHash = HashSubject(identity.SubjectId);
            var dedupeKey = "usage:" + bucketKey + ":" + teamKey + ":" + subjectHash + ":" + dayBucket;

            var record = new TeamUsageEventRecord
            {
                EventId = dedupeKey,
                BucketKey = bucketKey,
                TeamKey = teamKey,
                Slots = normalizedSlots,
                SubjectHash = subjectHash,
                RunId = runId,
                DifficultyBonusPercent = Math.Max(0, Math.Min(100, difficultyBonusPercent)),
                DayBucket = dayBucket,
                CreatedAtUnixSeconds = now
            };

            return await _repository.TryRecordUsageEventAsync(dedupeKey, record, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>Ingests a signed/trusted offline ML-Agents evaluation batch strictly for its declared bucket.</summary>
        public async Task IngestAiEvaluationBatchAsync(AiBucketEvaluationBatch batch, CancellationToken cancellationToken)
        {
            if (batch == null || string.IsNullOrWhiteSpace(batch.BucketKey))
                throw new ArgumentException("A valid AI evaluation batch with a BucketKey is required.", nameof(batch));

            var sanitized = new AiBucketEvaluationBatch
            {
                SchemaVersion = batch.SchemaVersion,
                BucketKey = batch.BucketKey,
                ContentVersion = TeamMetaKeyRules.NormalizeContentVersion(batch.ContentVersion),
                ModelVersion = batch.ModelVersion,
                EvalEpoch = batch.EvalEpoch,
                EvaluatedAtUnixSeconds = batch.EvaluatedAtUnixSeconds > 0 ? batch.EvaluatedAtUnixSeconds : _clock.UtcNowUnixSeconds
            };

            if (batch.Results != null)
            {
                foreach (var item in batch.Results)
                {
                    if (item == null || !string.Equals(item.BucketKey, batch.BucketKey, StringComparison.Ordinal))
                        continue;
                    if (item.TotalMatches <= 0) continue;
                    if (!TeamMetaKeyRules.TryCanonicalizeTeam(item.Slots, out _, out var normalizedSlots))
                        continue;

                    sanitized.Results.Add(new AiTeamEvaluationRecord
                    {
                        BucketKey = batch.BucketKey,
                        Slots = normalizedSlots,
                        DisplayArchetype = item.DisplayArchetype,
                        Wins = Math.Max(0, item.Wins),
                        Losses = Math.Max(0, item.Losses),
                        Draws = Math.Max(0, item.Draws),
                        EloRating = item.EloRating,
                        AvgRemainingHpBp = Math.Max(0, Math.Min(10000, item.AvgRemainingHpBp)),
                        AvgWinTurnsX10 = Math.Max(0, item.AvgWinTurnsX10),
                        CleanWinCount = Math.Max(0, Math.Min(Math.Max(0, item.Wins), item.CleanWinCount)),
                        IsManualTeam = item.IsManualTeam,
                        ModelVersion = string.IsNullOrWhiteSpace(item.ModelVersion) ? batch.ModelVersion : item.ModelVersion
                    });
                }
            }

            await _repository.SaveAiEvaluationBatchAsync(sanitized, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Rolls up rolling-window online player usage + latest AI evaluations for ONE isolated bucket
        /// and atomically publishes the read-only TeamMetaSnapshot.
        /// </summary>
        public async Task<TeamMetaSnapshot> RebuildAndPublishBucketAsync(
            DungeonProfile profile,
            string contentVersion,
            TimeSpan? rollingWindow = null,
            TeamMetaRankingConfig rankingConfig = null,
            CancellationToken cancellationToken = default)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));

            var now = _clock.UtcNowUnixSeconds;
            var windowSeconds = (long)Math.Max(SecondsPerDay, (rollingWindow ?? TimeSpan.FromDays(30)).TotalSeconds);
            var since = Math.Max(0, now - windowSeconds);
            var bucketKey = TeamMetaKeyRules.BuildBucketKey(profile, contentVersion);

            var events = await _repository.ReadUsageEventsAsync(bucketKey, since, cancellationToken).ConfigureAwait(false);
            var aiBatch = await _repository.ReadLatestAiEvaluationBatchAsync(bucketKey, cancellationToken).ConfigureAwait(false);

            var usageSamples = RollUpUsageSamples(bucketKey, events);
            var snapshot = TeamMetaRankingEngine.BuildSnapshot(
                profile,
                contentVersion,
                usageSamples,
                aiBatch?.Results,
                now,
                rankingConfig);

            await _repository.SavePublishedSnapshotAsync(snapshot, cancellationToken).ConfigureAwait(false);
            return snapshot;
        }

        /// <summary>Authenticated read endpoint backing GET /v1/meta/tierlists/{bucketKey}.</summary>
        public async Task<TeamMetaQueryResult> GetPublishedTierlistAsync(
            string bearerToken,
            string bucketKey,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(bearerToken))
                return TeamMetaQueryResult.Failure("unauthenticated", "A verified account identity is required.");

            var identity = await _identityValidator.ValidateAsync(bearerToken, cancellationToken).ConfigureAwait(false);
            if (identity == null || string.IsNullOrWhiteSpace(identity.SubjectId) ||
                identity.ExpiresAtUnixSeconds <= _clock.UtcNowUnixSeconds)
                return TeamMetaQueryResult.Failure("unauthenticated", "The supplied identity token is invalid or expired.");

            if (string.IsNullOrWhiteSpace(bucketKey))
                return TeamMetaQueryResult.Failure("invalid_bucket", "A valid META tierlist bucket key is required.");

            var snapshot = await _repository.ReadPublishedSnapshotAsync(bucketKey, cancellationToken).ConfigureAwait(false);
            if (snapshot == null)
            {
                snapshot = new TeamMetaSnapshot
                {
                    BucketKey = bucketKey,
                    Status = MetaBucketStatus.NotEnoughData,
                    GeneratedAtUnixSeconds = _clock.UtcNowUnixSeconds
                };
            }

            return TeamMetaQueryResult.Success(snapshot);
        }

        private static List<TeamUsageSample> RollUpUsageSamples(string bucketKey, IReadOnlyList<TeamUsageEventRecord> events)
        {
            var result = new List<TeamUsageSample>();
            if (events == null || events.Count == 0) return result;

            var bySlotOrder = new Dictionary<string, (string[] Slots, int Count, HashSet<string> Subjects)>(StringComparer.Ordinal);
            foreach (var ev in events)
            {
                if (ev == null || !string.Equals(ev.BucketKey, bucketKey, StringComparison.Ordinal)) continue;
                if (ev.Slots == null || ev.Slots.Length != 4) continue;

                var orderKey = string.Join("|", ev.Slots);
                if (!bySlotOrder.TryGetValue(orderKey, out var agg))
                {
                    agg = (ev.Slots, 0, new HashSet<string>(StringComparer.Ordinal));
                }
                agg.Count++;
                if (!string.IsNullOrEmpty(ev.SubjectHash)) agg.Subjects.Add(ev.SubjectHash);
                bySlotOrder[orderKey] = agg;
            }

            foreach (var item in bySlotOrder.Values)
            {
                result.Add(new TeamUsageSample
                {
                    BucketKey = bucketKey,
                    Slots = (string[])item.Slots.Clone(),
                    RunCount = item.Count,
                    DistinctPlayerCount = item.Subjects.Count
                });
            }

            return result;
        }

        private static string HashSubject(string subjectId)
        {
            using (var sha = SHA256.Create())
            {
                var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes("fa-meta-uid:" + subjectId));
                var sb = new StringBuilder(16);
                for (var i = 0; i < 8; i++) sb.Append(bytes[i].ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
