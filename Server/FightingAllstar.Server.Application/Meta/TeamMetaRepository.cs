using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FightingAllstar.Contracts.Meta;

namespace FightingAllstar.Server.Application.Meta
{
    /// <summary>Server-only immutable record of one qualifying online player formation entry.</summary>
    public sealed class TeamUsageEventRecord
    {
        public string EventId;
        public string BucketKey;
        public string TeamKey;
        public string[] Slots = Array.Empty<string>();
        public string SubjectHash;
        public string RunId;
        public int DifficultyBonusPercent;
        public long DayBucket;
        public long CreatedAtUnixSeconds;

        public TeamUsageEventRecord Clone() => new TeamUsageEventRecord
        {
            EventId = EventId,
            BucketKey = BucketKey,
            TeamKey = TeamKey,
            Slots = Slots == null ? Array.Empty<string>() : (string[])Slots.Clone(),
            SubjectHash = SubjectHash,
            RunId = RunId,
            DifficultyBonusPercent = DifficultyBonusPercent,
            DayBucket = DayBucket,
            CreatedAtUnixSeconds = CreatedAtUnixSeconds
        };
    }

    /// <summary>
    /// Provider-neutral persistence seam for Team META Tierlists (Firestore Admin SDK adapter in Phase F).
    /// All writes are server-only; clients only ever read published snapshots.
    /// </summary>
    public interface ITeamMetaRepository
    {
        Task<bool> TryRecordUsageEventAsync(string dedupeKey, TeamUsageEventRecord record, CancellationToken cancellationToken);
        Task<IReadOnlyList<TeamUsageEventRecord>> ReadUsageEventsAsync(string bucketKey, long sinceUnixSeconds, CancellationToken cancellationToken);
        Task SaveAiEvaluationBatchAsync(AiBucketEvaluationBatch batch, CancellationToken cancellationToken);
        Task<AiBucketEvaluationBatch> ReadLatestAiEvaluationBatchAsync(string bucketKey, CancellationToken cancellationToken);
        Task SavePublishedSnapshotAsync(TeamMetaSnapshot snapshot, CancellationToken cancellationToken);
        Task<TeamMetaSnapshot> ReadPublishedSnapshotAsync(string bucketKey, CancellationToken cancellationToken);
    }

    /// <summary>Thread-safe in-memory implementation for headless tests and local development servers.</summary>
    public sealed class InMemoryTeamMetaRepository : ITeamMetaRepository
    {
        private readonly object _gate = new object();
        private readonly Dictionary<string, TeamUsageEventRecord> _usageByDedupeKey = new Dictionary<string, TeamUsageEventRecord>(StringComparer.Ordinal);
        private readonly Dictionary<string, AiBucketEvaluationBatch> _aiByBucket = new Dictionary<string, AiBucketEvaluationBatch>(StringComparer.Ordinal);
        private readonly Dictionary<string, TeamMetaSnapshot> _publishedByBucket = new Dictionary<string, TeamMetaSnapshot>(StringComparer.Ordinal);

        public Task<bool> TryRecordUsageEventAsync(string dedupeKey, TeamUsageEventRecord record, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(dedupeKey) || record == null) return Task.FromResult(false);
            lock (_gate)
            {
                if (_usageByDedupeKey.ContainsKey(dedupeKey)) return Task.FromResult(false);
                _usageByDedupeKey.Add(dedupeKey, record.Clone());
                return Task.FromResult(true);
            }
        }

        public Task<IReadOnlyList<TeamUsageEventRecord>> ReadUsageEventsAsync(string bucketKey, long sinceUnixSeconds, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                var matches = _usageByDedupeKey.Values
                    .Where(e => string.Equals(e.BucketKey, bucketKey, StringComparison.Ordinal) && e.CreatedAtUnixSeconds >= sinceUnixSeconds)
                    .Select(e => e.Clone())
                    .ToList();
                return Task.FromResult<IReadOnlyList<TeamUsageEventRecord>>(matches);
            }
        }

        public Task SaveAiEvaluationBatchAsync(AiBucketEvaluationBatch batch, CancellationToken cancellationToken)
        {
            if (batch == null || string.IsNullOrWhiteSpace(batch.BucketKey)) return Task.CompletedTask;
            lock (_gate)
            {
                _aiByBucket[batch.BucketKey] = CloneBatch(batch);
            }
            return Task.CompletedTask;
        }

        public Task<AiBucketEvaluationBatch> ReadLatestAiEvaluationBatchAsync(string bucketKey, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                return Task.FromResult(_aiByBucket.TryGetValue(bucketKey, out var found) ? CloneBatch(found) : null);
            }
        }

        public Task SavePublishedSnapshotAsync(TeamMetaSnapshot snapshot, CancellationToken cancellationToken)
        {
            if (snapshot == null || string.IsNullOrWhiteSpace(snapshot.BucketKey)) return Task.CompletedTask;
            lock (_gate)
            {
                _publishedByBucket[snapshot.BucketKey] = snapshot.Clone();
            }
            return Task.CompletedTask;
        }

        public Task<TeamMetaSnapshot> ReadPublishedSnapshotAsync(string bucketKey, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                return Task.FromResult(_publishedByBucket.TryGetValue(bucketKey, out var found) ? found.Clone() : null);
            }
        }

        private static AiBucketEvaluationBatch CloneBatch(AiBucketEvaluationBatch source)
        {
            var copy = new AiBucketEvaluationBatch
            {
                SchemaVersion = source.SchemaVersion,
                BucketKey = source.BucketKey,
                ContentVersion = source.ContentVersion,
                ModelVersion = source.ModelVersion,
                EvaluatedAtUnixSeconds = source.EvaluatedAtUnixSeconds
            };
            if (source.Results != null)
            {
                foreach (var r in source.Results)
                {
                    if (r == null) continue;
                    copy.Results.Add(new AiTeamEvaluationRecord
                    {
                        BucketKey = r.BucketKey,
                        Slots = r.Slots == null ? Array.Empty<string>() : (string[])r.Slots.Clone(),
                        DisplayArchetype = r.DisplayArchetype,
                        Wins = r.Wins,
                        Losses = r.Losses,
                        Draws = r.Draws,
                        EloRating = r.EloRating,
                        ModelVersion = r.ModelVersion
                    });
                }
            }
            return copy;
        }
    }
}
