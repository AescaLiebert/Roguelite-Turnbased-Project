using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FightingAllstar.Contracts.Meta;
using FightingAllstar.Core.Meta;
using FightingAllstar.Core.Run;

namespace FightingAllstar.Services.Meta
{
    /// <summary>
    /// Session-cached entry point for Team META Tierlists.
    /// Defaults to LocalSeededTeamMetaProvider until Phase F bootstrap registers RemoteTeamMetaProvider.
    /// </summary>
    public sealed class TeamMetaService
    {
        private sealed class CacheEntry
        {
            public TeamMetaSnapshot Snapshot;
            public DateTime CachedAtUtc;
        }

        private static TeamMetaService _instance;
        public static TeamMetaService Instance => _instance ??= new TeamMetaService(new LocalSeededTeamMetaProvider(), NoOpTeamTelemetrySink.Instance);

        private readonly Dictionary<string, CacheEntry> _cache = new Dictionary<string, CacheEntry>(StringComparer.Ordinal);
        private readonly TimeSpan _memoryTtl;
        private ITeamMetaProvider _provider;
        private ITeamTelemetrySink _telemetrySink;

        public TeamMetaService(ITeamMetaProvider provider, ITeamTelemetrySink telemetrySink = null, TimeSpan? memoryTtl = null)
        {
            _provider = provider ?? new LocalSeededTeamMetaProvider();
            _telemetrySink = telemetrySink ?? NoOpTeamTelemetrySink.Instance;
            _memoryTtl = memoryTtl ?? TimeSpan.FromMinutes(15);
        }

        public static void Configure(ITeamMetaProvider provider, ITeamTelemetrySink telemetrySink = null)
        {
            var svc = Instance;
            svc._provider = provider ?? new LocalSeededTeamMetaProvider();
            svc._telemetrySink = telemetrySink ?? NoOpTeamTelemetrySink.Instance;
            svc.InvalidateCache();
        }

        public ITeamTelemetrySink Telemetry => _telemetrySink;

        public Task<TeamMetaSnapshot> GetForProfileAsync(
            DungeonProfile profile,
            string contentVersion = TeamMetaKeyRules.DefaultContentVersion,
            CancellationToken ct = default)
        {
            var bucketKey = TeamMetaKeyRules.BuildBucketKey(profile, contentVersion);
            return GetByBucketKeyAsync(bucketKey, ct);
        }

        public async Task<TeamMetaSnapshot> GetByBucketKeyAsync(string bucketKey, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(bucketKey))
                return LocalSeededTeamMetaProvider.EmptySnapshot(bucketKey);

            if (_cache.TryGetValue(bucketKey, out var cached) &&
                DateTime.UtcNow - cached.CachedAtUtc <= _memoryTtl)
            {
                return cached.Snapshot;
            }

            var snapshot = await _provider.GetBucketSnapshotAsync(bucketKey, ct);
            snapshot ??= LocalSeededTeamMetaProvider.EmptySnapshot(bucketKey);
            _cache[bucketKey] = new CacheEntry { Snapshot = snapshot, CachedAtUtc = DateTime.UtcNow };
            return snapshot;
        }

        public void InvalidateCache(string bucketKey = null)
        {
            if (string.IsNullOrEmpty(bucketKey)) _cache.Clear();
            else _cache.Remove(bucketKey);
        }
    }
}
