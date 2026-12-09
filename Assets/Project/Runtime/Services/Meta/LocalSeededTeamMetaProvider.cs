using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FightingAllstar.Contracts.Meta;
using FightingAllstar.Core.Meta;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Networking;

namespace FightingAllstar.Services.Meta
{
    /// <summary>
    /// Reads strictly Phase/Sub-Phase-isolated JSON snapshots from StreamingAssets/MetaTierlists/
    /// (with optional Resources/MetaTierlists/ fallback). Never inherits previous phase data.
    /// </summary>
    public sealed class LocalSeededTeamMetaProvider : ITeamMetaProvider
    {
        private const string FolderName = "MetaTierlists";

        public async Task<TeamMetaSnapshot> GetBucketSnapshotAsync(string bucketKey, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(bucketKey))
                return EmptySnapshot(bucketKey);

            var fileName = TeamMetaKeyRules.ToSafeFileName(bucketKey);
            var json = await TryReadStreamingAssetAsync(fileName + ".json", ct);

            if (string.IsNullOrWhiteSpace(json))
            {
                var resource = Resources.Load<TextAsset>(FolderName + "/" + fileName);
                if (resource != null) json = resource.text;
            }

            if (string.IsNullOrWhiteSpace(json))
                return EmptySnapshot(bucketKey);

            try
            {
                var snapshot = JsonConvert.DeserializeObject<TeamMetaSnapshot>(json);
                // Enforce strict bucket isolation: reject mismatched bucket files rather than bleeding phases.
                if (snapshot == null || !string.Equals(snapshot.BucketKey, bucketKey, StringComparison.Ordinal))
                    return EmptySnapshot(bucketKey);
                return snapshot;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[TeamMeta] Failed to parse local snapshot for " + bucketKey + ": " + ex.Message);
                return EmptySnapshot(bucketKey);
            }
        }

        private static async Task<string> TryReadStreamingAssetAsync(string fileName, CancellationToken ct)
        {
            var basePath = Application.streamingAssetsPath;
            if (string.IsNullOrEmpty(basePath)) return null;

            var fullPath = Path.Combine(basePath, FolderName, fileName);

            // Android APK StreamingAssets live inside a jar: URI and must be read via UnityWebRequest.
            if (fullPath.IndexOf("://", StringComparison.Ordinal) >= 0 || fullPath.IndexOf("jar:", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                using (var req = UnityWebRequest.Get(fullPath))
                {
                    var op = req.SendWebRequest();
                    while (!op.isDone)
                    {
                        if (ct.IsCancellationRequested)
                        {
                            req.Abort();
                            return null;
                        }
                        await Task.Yield();
                    }
                    return req.result == UnityWebRequest.Result.Success ? req.downloadHandler.text : null;
                }
            }

            if (!File.Exists(fullPath)) return null;
            try
            {
                return await Task.Run(() => File.ReadAllText(fullPath), ct);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[TeamMeta] Could not read local snapshot " + fullPath + ": " + ex.Message);
                return null;
            }
        }

        internal static TeamMetaSnapshot EmptySnapshot(string bucketKey) => new TeamMetaSnapshot
        {
            BucketKey = bucketKey,
            Status = MetaBucketStatus.NotEnoughData
        };
    }
}
