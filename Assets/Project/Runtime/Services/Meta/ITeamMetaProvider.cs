using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FightingAllstar.Contracts.Meta;

namespace FightingAllstar.Services.Meta
{
    /// <summary>
    /// Provider-neutral seam for fetching read-only Phase/Sub-Phase META tierlist snapshots.
    /// Keeps UI and filtering decoupled from unfinished Phase F Firebase/server transport.
    /// </summary>
    public interface ITeamMetaProvider
    {
        Task<TeamMetaSnapshot> GetBucketSnapshotAsync(string bucketKey, CancellationToken ct = default);
    }

    /// <summary>
    /// Diagnostic/local hook only. Online production use-rate harvesting MUST be emitted server-side
    /// by authoritative RunService rather than trusted client writes.
    /// </summary>
    public interface ITeamTelemetrySink
    {
        void NotifyLocalFormationCommitted(string bucketKey, IReadOnlyList<string> formationSlots);
    }

    public sealed class NoOpTeamTelemetrySink : ITeamTelemetrySink
    {
        public static readonly NoOpTeamTelemetrySink Instance = new NoOpTeamTelemetrySink();
        public void NotifyLocalFormationCommitted(string bucketKey, IReadOnlyList<string> formationSlots) { }
    }
}
