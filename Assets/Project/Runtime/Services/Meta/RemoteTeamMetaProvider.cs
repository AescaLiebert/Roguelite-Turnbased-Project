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
    /// Phase-F-ready HTTPS tierlist provider (Cloudflare gateway / Firestore REST read).
    /// Works identically on Windows PC and Android APK without relying on dev-only Firebase desktop SDKs.
    /// </summary>
    public sealed class RemoteTeamMetaProvider : ITeamMetaProvider
    {
        private readonly string _endpointBaseUrl;
        private readonly Func<CancellationToken, Task<string>> _idTokenProvider;
        private readonly TimeSpan _diskCacheTtl;
        private readonly int _timeoutSeconds;

        public RemoteTeamMetaProvider(
            string endpointBaseUrl,
            Func<CancellationToken, Task<string>> idTokenProvider = null,
            TimeSpan? diskCacheTtl = null,
            int timeoutSeconds = 8)
        {
            _endpointBaseUrl = (endpointBaseUrl ?? string.Empty).TrimEnd('/');
            _idTokenProvider = idTokenProvider;
            _diskCacheTtl = diskCacheTtl ?? TimeSpan.FromMinutes(30);
            _timeoutSeconds = Math.Max(2, timeoutSeconds);
        }

        public async Task<TeamMetaSnapshot> GetBucketSnapshotAsync(string bucketKey, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(bucketKey))
                return LocalSeededTeamMetaProvider.EmptySnapshot(bucketKey);

            var cached = TryLoadDiskCache(bucketKey, out var etag, out var isFresh);
            if (cached != null && isFresh)
                return cached;

            if (string.IsNullOrEmpty(_endpointBaseUrl))
                return cached ?? LocalSeededTeamMetaProvider.EmptySnapshot(bucketKey);

            var url = _endpointBaseUrl + "/v1/meta/tierlists/" + Uri.EscapeDataString(bucketKey);
            using (var req = UnityWebRequest.Get(url))
            {
                req.timeout = _timeoutSeconds;
                if (!string.IsNullOrEmpty(etag))
                    req.SetRequestHeader("If-None-Match", etag);

                if (_idTokenProvider != null)
                {
                    try
                    {
                        var token = await _idTokenProvider(ct);
                        if (!string.IsNullOrWhiteSpace(token))
                            req.SetRequestHeader("Authorization", "Bearer " + token);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning("[TeamMeta] Could not acquire auth token: " + ex.Message);
                    }
                }

                var op = req.SendWebRequest();
                while (!op.isDone)
                {
                    if (ct.IsCancellationRequested)
                    {
                        req.Abort();
                        return cached ?? LocalSeededTeamMetaProvider.EmptySnapshot(bucketKey);
                    }
                    await Task.Yield();
                }

                if (req.responseCode == 304 && cached != null)
                {
                    SaveDiskCache(bucketKey, cached, etag);
                    return cached;
                }

                if (req.result == UnityWebRequest.Result.Success)
                {
                    try
                    {
                        var snapshot = JsonConvert.DeserializeObject<TeamMetaSnapshot>(req.downloadHandler.text);
                        if (snapshot != null && string.Equals(snapshot.BucketKey, bucketKey, StringComparison.Ordinal))
                        {
                            var newEtag = req.GetResponseHeader("ETag");
                            SaveDiskCache(bucketKey, snapshot, newEtag);
                            return snapshot;
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning("[TeamMeta] Remote payload parse error for " + bucketKey + ": " + ex.Message);
                    }
                }
                else if (req.responseCode == 404)
                {
                    return LocalSeededTeamMetaProvider.EmptySnapshot(bucketKey);
                }
                else
                {
                    Debug.LogWarning("[TeamMeta] Remote fetch failed (" + req.responseCode + ") for " + bucketKey + ": " + req.error);
                }
            }

            return cached ?? LocalSeededTeamMetaProvider.EmptySnapshot(bucketKey);
        }

        private sealed class DiskCacheEnvelope
        {
            public long SavedAtUnixSeconds;
            public string ETag;
            public TeamMetaSnapshot Snapshot;
        }

        private static string CachePath(string bucketKey)
        {
            var dir = Path.Combine(Application.persistentDataPath, "MetaCache");
            return Path.Combine(dir, TeamMetaKeyRules.ToSafeFileName(bucketKey) + ".json");
        }

        private TeamMetaSnapshot TryLoadDiskCache(string bucketKey, out string etag, out bool isFresh)
        {
            etag = null;
            isFresh = false;
            try
            {
                var path = CachePath(bucketKey);
                if (!File.Exists(path)) return null;
                var env = JsonConvert.DeserializeObject<DiskCacheEnvelope>(File.ReadAllText(path));
                if (env?.Snapshot == null || !string.Equals(env.Snapshot.BucketKey, bucketKey, StringComparison.Ordinal))
                    return null;
                etag = env.ETag;
                var age = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - env.SavedAtUnixSeconds;
                isFresh = age >= 0 && age <= _diskCacheTtl.TotalSeconds;
                return env.Snapshot;
            }
            catch
            {
                return null;
            }
        }

        private static void SaveDiskCache(string bucketKey, TeamMetaSnapshot snapshot, string etag)
        {
            try
            {
                var path = CachePath(bucketKey);
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                var env = new DiskCacheEnvelope
                {
                    SavedAtUnixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                    ETag = etag,
                    Snapshot = snapshot
                };
                File.WriteAllText(path, JsonConvert.SerializeObject(env));
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[TeamMeta] Could not write disk cache for " + bucketKey + ": " + ex.Message);
            }
        }
    }
}
