// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using KM.Core.Output;
using KM.Core.Projects;
using KM.SwSh.Editing;

namespace KM.SwSh.Restoration;

/// <summary>Reuses verified immutable artifacts during one operation, never mutable output state.</summary>
public sealed class SwShRestorationReadScope : IDisposable
{
    private const long MaximumCachedBytes = 512L * 1024 * 1024;
    // Leave room for one artifact at the coordinator's per-file limit. Stop before
    // prefetching would evict the prefix that the caller is about to consume.
    private const long PrefetchStopBytes = MaximumCachedBytes - 192L * 1024 * 1024;
    private static readonly AsyncLocal<SwShRestorationReadScope?> Ambient = new();
    private readonly SwShRestorationReadScope? parent;
    private readonly SwShRestorationReadScope owner;
    private readonly ProjectPaths paths;
    private readonly string? outputRoot;
    private readonly Dictionary<string, Artifact> artifacts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string[]> dataIndexes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (bool IsBundle, SwShPreparedRestoration Prepared)> data = new(StringComparer.Ordinal);
    private readonly object sync = new();
    private Dictionary<string, byte[]>? previewInputs;
    private long inputBytes;
    private bool retainVoiceBank;
    private long cachedBytes;
    private bool disposed;

    private sealed class Artifact(byte[] bytes, FileStream lease)
    {
        internal byte[]? Bytes = bytes;
        internal readonly int EncodedLength = bytes.Length;
        internal readonly bool IsBundle = bytes.Length >= 2 && bytes[0] == 'P' && bytes[1] == 'K';
        internal readonly FileStream Lease = lease;
        internal SwShPreparedRestoration? Prepared;
        internal Peer? Peer;
        internal string? PeerBase;
        internal string? ProjectionKey;
        internal IReadOnlySet<string>? ProjectionPaths;
        internal SwShPreparedRestoration? Projection;
        internal long Size = bytes.LongLength;
    }

    private SwShRestorationReadScope(ProjectPaths project)
    {
        paths = SwShChangePlanSourceGuard.OriginalPaths(project);
        outputRoot = NormalizeRoot(paths.OutputRootPath);
        parent = Ambient.Value;
        owner = Find(paths) ?? this;
        Ambient.Value = this;
    }

    public static SwShRestorationReadScope Begin(ProjectPaths paths) => new(paths);

    // Live inputs belong only to this synchronous preview. Never carry them
    // into the next preview, in particular from live output to the snapshot.
    public static SwShRestorationReadScope BeginPreview(ProjectPaths paths, bool retainVoiceBank = false) => new(paths)
    {
        retainVoiceBank = retainVoiceBank,
        previewInputs = new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal),
    };

    internal static SwShRestorationReadScope? BeginCatalog(ProjectPaths paths)
        => Ambient.Value?.previewInputs is null ? BeginPreview(paths) : null;

    internal static byte[] ReadSource(string path, int maximumBytes)
    {
        const int budget = 160 * 1024 * 1024;
        var scope = Ambient.Value;
        var cache = scope?.previewInputs;
        if (cache is not null)
        {
            path = Path.GetFullPath(path);
            if (cache.TryGetValue(path, out var saved))
                return saved.Length <= maximumBytes ? saved : throw new InvalidDataException("Restoration source exceeds its file budget.");
        }
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > maximumBytes) throw new InvalidDataException("Restoration source exceeds its file budget.");
        var bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        if (cache is not null && scope!.retainVoiceBank && Path.GetFileName(path) == "Common.bnk")
        {
            cache.Add(path, bytes);
            scope.retainVoiceBank = false;
        }
        else if (cache is not null && (bytes.Length <= 1024 * 1024 || Path.GetFileName(path) == "main"
            || bytes.Length <= 4 * 1024 * 1024 && Path.GetFileName(path) == Path.GetFileName(SwShRestorationComposer.BattleCameraPath))
            && scope!.inputBytes + bytes.Length <= budget && cache.Count < 4096)
        {
            cache.Add(path, bytes);
            scope.inputBytes += bytes.Length;
        }
        return bytes;
    }

    internal static SwShRestorationReadScope? Find(ProjectPaths paths)
    {
        paths = SwShChangePlanSourceGuard.OriginalPaths(paths);
        var outputRoot = NormalizeRoot(paths.OutputRootPath);
        for (var scope = Ambient.Value; scope is not null; scope = scope.parent)
            if (!scope.disposed && !scope.owner.disposed && paths.SelectedGame == scope.paths.SelectedGame
                && outputRoot is not null && string.Equals(scope.outputRoot, outputRoot,
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) return scope.owner;
        return null;
    }

    private static string? NormalizeRoot(string? path) => string.IsNullOrWhiteSpace(path)
        ? null : Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    internal byte[] ReadBytes(string hash)
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            Ensure([hash]);
            var artifact = artifacts[hash];
            if (artifact.Bytes is not null) return artifact.Bytes.ToArray();
            // Decoded artifacts retain their protected file lease, not a second payload buffer.
            if (artifact.Lease.Length != artifact.EncodedLength)
                throw new InvalidDataException("Restoration artifact length has changed.");
            var bytes = new byte[artifact.EncodedLength];
            artifact.Lease.Position = 0;
            artifact.Lease.ReadExactly(bytes);
            if (Convert.ToHexStringLower(SHA256.HashData(bytes)) != hash)
                throw new InvalidDataException("Restoration artifact content does not match its identity.");
            return bytes;
        }
    }

    // Peer checks need resource identities, gameplay rows and the sampler decision.
    // Discard model payloads after inspection, retaining the verified lease and
    // shared contributions for the verified preview and customization capture.
    internal sealed record Peer(SwShPreparedRestoration Shared, HashSet<string> Models, bool NeedsSampler)
    {
        internal long Size => Shared.Contributions.Sum(c => (c.Before?.LongLength ?? 0) + c.After.LongLength);

        internal IEnumerable<(string Path, SwShRestorationWriter Writer, string Key)> Keys =>
            Shared.Contributions.Select(c => (c.Path, c.Writer, c.Key))
                .Concat(Models.Select(path => (path, SwShRestorationWriter.File, "")));

        internal static Peer Inspect(SwShPreparedRestoration prepared)
        {
            var models = prepared.Contributions.Where(c => c.Writer == SwShRestorationWriter.File
                && (c.Path.StartsWith("romfs/bin/archive/", StringComparison.Ordinal)
                    || c.Path.StartsWith("romfs/bin/pokemon/", StringComparison.Ordinal)))
                .Select(c => c.Path).ToHashSet(StringComparer.Ordinal);
            return new(prepared with { Contributions = prepared.Contributions.Where(c => !models.Contains(c.Path)).ToArray() },
                models, SwShRestorationService.RequiresSamplerSupport(prepared));
        }
    }

    // Keep only immutable package summaries across requests. A hit still requires
    // the coordinator to open and verify the content hash in this operation.
    internal sealed class PeerCache
    {
        private readonly Dictionary<string, Peer> summaries = new(StringComparer.Ordinal);
        private long bytes;

        internal Peer GetOrInspect(string hash, byte[] content)
        {
            lock (summaries)
                if (summaries.TryGetValue(hash, out var peer)) return peer;

            var inspected = Peer.Inspect(SwShPreparedRestoration.Decode(content));
            lock (summaries)
            {
                if (summaries.Count < 468 && bytes + inspected.Size <= 384L * 1024 * 1024
                    && summaries.TryAdd(hash, inspected)) bytes += inspected.Size;
            }
            return inspected;
        }
    }

    internal void PrefetchPeers(IEnumerable<string> hashes, PeerCache? cache = null)
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var bases = new HashSet<string>(StringComparer.Ordinal);
            Load(hashes, allowOverlay: true);
            // Resolve flat data patches outside the coordinator callback.
            Load(bases, allowOverlay: false);

            void Load(IEnumerable<string> identities, bool allowOverlay)
            {
                var missing = identities.Distinct(StringComparer.Ordinal).Where(h => !artifacts.ContainsKey(h)).ToArray();
                foreach (var batch in missing.Chunk(468))
                    OutputTransactionCoordinator.ForProject(paths).VisitPreservationArtifactsAsync(batch, (hash, bytes, lease) =>
                    {
                        var artifact = new Artifact(bytes, lease);
                        if (SwShRestorationStateStore.ReadCustomization(bytes) is { } overlay)
                        {
                            if (!allowOverlay) throw new InvalidDataException("Restoration customization dependency is not a prepared bundle.");
                            bases.Add(overlay.BaseHash);
                        }
                        else
                        {
                            artifact.Peer = cache?.GetOrInspect(hash, bytes) ?? Peer.Inspect(SwShPreparedRestoration.Decode(bytes));
                            if (artifact.Peer.Shared.Game != paths.SelectedGame)
                                throw new InvalidDataException("Prepared restoration belongs to another game edition.");
                            artifact.Bytes = null;
                            artifact.Size = artifact.Peer.Size;
                        }
                        artifacts.Add(hash, artifact);
                        cachedBytes += artifact.Size;
                        Trim(hash);
                        return true;
                    }).GetAwaiter().GetResult();
            }
        }
    }

    internal Peer ReadPeer(string hash)
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (!artifacts.ContainsKey(hash)) PrefetchPeers([hash]);
            var artifact = artifacts[hash];
            if (artifact.Peer is { } peer) return peer;
            if (artifact.IsBundle || artifact.Prepared is not null)
            {
                if (artifact.Prepared is null) ReadPrepared([hash]);
                return artifact.Peer = Peer.Inspect(artifact.Prepared!);
            }

            var overlay = SwShRestorationStateStore.ReadCustomization(ReadBytes(hash))!;
            if (!artifacts.ContainsKey(overlay.BaseHash)) PrefetchPeers([overlay.BaseHash]);
            if (!artifacts[overlay.BaseHash].IsBundle)
                throw new InvalidDataException("Restoration customization dependency is not a prepared bundle.");
            var baseline = ReadPeer(overlay.BaseHash);
            var merged = SwShRestorationStateStore.MergeCustomization(baseline.Shared, SwShPreparedRestoration.Decode(overlay.Patch), overlay.Schema);
            artifact.PeerBase = overlay.BaseHash;
            return artifact.Peer = baseline with { Shared = merged };
        }
    }

    internal void Prefetch(IEnumerable<string> hashes)
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (cachedBytes >= PrefetchStopBytes) return;
            var missing = hashes.Distinct(StringComparer.Ordinal).Where(h => !artifacts.ContainsKey(h)).ToArray();
            OutputTransactionCoordinator.ForProject(paths).VisitPreservationArtifactsAsync(missing, (hash, bytes, lease) =>
            {
                artifacts.Add(hash, new(bytes, lease));
                cachedBytes += bytes.LongLength;
                Trim(hash);
                return cachedBytes < PrefetchStopBytes;
            }).GetAwaiter().GetResult();
        }
    }

    internal void PrefetchContributions(IEnumerable<string> hashes, IReadOnlySet<string> contributionPaths)
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var dataOnly = contributionPaths.IsSubsetOf(SwShRestorationStateStore.DataPaths);
            var missing = hashes.Distinct(StringComparer.Ordinal).Where(h => !artifacts.ContainsKey(h) && !(dataOnly && data.ContainsKey(h))).ToArray();
            var key = string.Join('\n', contributionPaths.Order(StringComparer.Ordinal));
            OutputTransactionCoordinator.ForProject(paths).VisitPreservationArtifactsAsync(missing, (hash, bytes, lease) =>
            {
                // Descriptors resolve their base after the outer coordinator lease
                // has ended. Plain legacy bundles can be projected immediately.
                if (bytes.Length < 2 || bytes[0] != 'P' || bytes[1] != 'K')
                {
                    artifacts.Add(hash, new(bytes, lease));
                    cachedBytes += bytes.LongLength;
                }
                else
                {
                    var prepared = SwShPreparedRestoration.DecodeContributions(bytes, contributionPaths);
                    if (prepared.Game != paths.SelectedGame) throw new InvalidDataException("Prepared restoration belongs to another game edition.");
                    var size = prepared.Contributions.Sum(c => (c.Before?.LongLength ?? 0) + c.After.LongLength);
                    artifacts.Add(hash, new(bytes, lease) { Bytes = null, Projection = prepared, ProjectionKey = key, ProjectionPaths = contributionPaths.ToHashSet(StringComparer.Ordinal), Size = size });
                    cachedBytes += size;
                }
                Trim(hash);
                return true;
            }).GetAwaiter().GetResult();
        }
    }

    internal IReadOnlyDictionary<string, SwShPreparedRestoration> ReadPrepared(IReadOnlyCollection<string> hashes)
    {
        if (hashes.Count > 468) throw new OutputLimitExceededException("The restoration artifact set exceeds its supported size.");
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var result = new Dictionary<string, SwShPreparedRestoration>(StringComparer.Ordinal);
            long total = 0;
            // Bound each acquisition independently. Large valid sets can evict earlier entries.
            foreach (var hash in hashes)
            {
                Ensure([hash]);
                var artifact = artifacts[hash];
                total += artifact.EncodedLength;
                if (total > MaximumCachedBytes)
                    throw new OutputLimitExceededException("The restoration artifact set exceeds its supported size.");
                if (artifact.Prepared is null)
                {
                    var prepared = SwShRestorationStateStore.DecodePrepared(paths, ReadBytes(hash));
                    if (prepared.Game != paths.SelectedGame)
                        throw new InvalidDataException("Prepared restoration belongs to another game edition.");
                    if (artifact.Peer is not null) InvalidatePeer(hash, artifact);
                    artifact.Projection = null;
                    artifact.ProjectionPaths = null;
                    artifact.ProjectionKey = null;
                    artifact.Prepared = prepared;
                    var size = prepared.Contributions.SelectMany(c => c.Before is null ? new[] { c.After } : new[] { c.Before, c.After })
                        .Distinct<byte[]>(ReferenceEqualityComparer.Instance).Sum(b => b.LongLength);
                    cachedBytes += size - artifact.Size;
                    artifact.Size = size;
                    artifact.Bytes = null;
                    Trim(hash);
                }
                // Public callers may edit contribution buffers. Keep the verified copy private.
                result.Add(hash, Copy(artifact.Prepared));
            }
            return result;
        }
    }

    internal SwShPreparedRestoration ReadPreparedContributions(string hash, IReadOnlySet<string> contributionPaths)
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (contributionPaths.IsSubsetOf(SwShRestorationStateStore.DataPaths) && data.TryGetValue(hash, out var indexed))
                return Copy(indexed.Prepared with { Contributions = indexed.Prepared.Contributions.Where(c => contributionPaths.Contains(c.Path)).ToArray() });
            Ensure([hash]);
            var artifact = artifacts[hash];
            if (artifact.Prepared is not null)
                return Copy(artifact.Prepared with { Contributions = artifact.Prepared.Contributions.Where(c => contributionPaths.Contains(c.Path)).ToArray() });
            if (artifact.Peer is { } peer && !peer.Models.Overlaps(contributionPaths))
                return Copy(peer.Shared with { Contributions = peer.Shared.Contributions.Where(c => contributionPaths.Contains(c.Path)).ToArray() });
            if (artifact.ProjectionPaths is not null && contributionPaths.IsSubsetOf(artifact.ProjectionPaths))
                return Copy(artifact.Projection! with { Contributions = artifact.Projection!.Contributions.Where(c => contributionPaths.Contains(c.Path)).ToArray() });
            var key = string.Join('\n', contributionPaths.Order(StringComparer.Ordinal));
            if (artifact.ProjectionKey != key)
            {
                var prepared = SwShRestorationStateStore.DecodePrepared(paths, ReadBytes(hash), contributionPaths);
                if (prepared.Game != paths.SelectedGame)
                    throw new InvalidDataException("Prepared restoration belongs to another game edition.");
                if (artifact.Peer is not null) InvalidatePeer(hash, artifact);
                artifact.Projection = prepared;
                artifact.ProjectionKey = key;
                artifact.ProjectionPaths = contributionPaths.ToHashSet(StringComparer.Ordinal);
                var size = prepared.Contributions.Sum(c => (c.Before?.LongLength ?? 0) + c.After.LongLength);
                cachedBytes += size - artifact.Size;
                artifact.Size = size;
                artifact.Bytes = null;
                Trim(hash);
            }
            return Copy(artifact.Projection!);
        }
    }

    // A live preview and its verified snapshot often have identical selections.
    // Only reuse an index whose verified file is still leased in this operation.
    internal string? MatchingDataIndex(string[] hashes, IReadOnlyList<SwShRestorationSelection> selections)
    {
        lock (sync)
        {
            foreach (var (hash, entries) in dataIndexes)
            {
                if (!artifacts.ContainsKey(hash) || !entries.SequenceEqual(hashes)) continue;
                if (entries.All(key => selections.Any(s => s.DefinitionId == data[key].Prepared.DefinitionId
                    && (s.PreparedHash == key || s.CustomizationHash == key)))) return hash;
            }
            return null;
        }
    }

    // The coordinator returns an open lease on the verified content. Keep it
    // and the private serialized bytes instead of reopening the same file.
    internal string StoreSerialized(byte[] bytes, CancellationToken token)
    {
        var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        StoreSerialized(new Dictionary<string, byte[]>(StringComparer.Ordinal) { [hash] = bytes }, token);
        return hash;
    }

    internal void StoreSerialized(IReadOnlyDictionary<string, byte[]> contents, CancellationToken token)
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            token.ThrowIfCancellationRequested();
            var missing = contents.Where(pair => !artifacts.ContainsKey(pair.Key)).Select(pair => pair.Value).ToArray();
            if (missing.Length == 0) return;
            var leases = OutputTransactionCoordinator.ForProject(paths).StorePreservationArtifactsAsync(missing, token).GetAwaiter().GetResult();
            try
            {
                foreach (var (hash, lease) in leases)
                {
                    var bytes = contents[hash];
                    artifacts.Add(hash, new(bytes, lease));
                    cachedBytes += bytes.LongLength;
                    Trim(hash);
                }
            }
            catch
            {
                foreach (var (hash, lease) in leases)
                    if (!artifacts.ContainsKey(hash)) lease.Dispose();
                throw;
            }
        }
    }

    internal void BindDataIndex(string? hash)
    {
        if (hash is null) return;
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (dataIndexes.ContainsKey(hash)) return;
            var index = SwShRestorationStateStore.DecodeDataIndex(ReadBytes(hash));
            foreach (var (identity, entry) in index)
            {
                if (entry.Prepared.Game != paths.SelectedGame) throw new InvalidDataException("Restoration data belongs to another game edition.");
                data[identity] = entry;
            }
            dataIndexes.Add(hash, index.Keys.ToArray());
            if (data.Count > 1404) throw new InvalidDataException("Restoration data set exceeds its size limit.");
        }
    }

    internal bool IsPreparedBundle(string hash)
    {
        lock (sync)
        {
            if (data.TryGetValue(hash, out var indexed)) return indexed.IsBundle;
            Ensure([hash]);
            return artifacts[hash].IsBundle;
        }
    }

    internal SwShPreparedRestoration ReadBaseContributions(string hash, IReadOnlySet<string> contributionPaths)
    {
        lock (sync)
        {
            if (!IsPreparedBundle(hash)) throw new InvalidDataException("Restoration customization dependency is not a prepared bundle.");
            return ReadPreparedContributions(hash, contributionPaths);
        }
    }

    private void Ensure(IReadOnlyCollection<string> hashes)
    {
        var missing = hashes.Where(h => !artifacts.ContainsKey(h)).ToArray();
        if (missing.Length == 0) return;
        var acquired = OutputTransactionCoordinator.ForProject(paths).AcquirePreservationArtifactsAsync(missing).GetAwaiter().GetResult();
        try
        {
            foreach (var (hash, value) in acquired)
            {
                artifacts.Add(hash, new(value.Bytes, value.Lease));
                cachedBytes += value.Bytes.LongLength;
                Trim(hash);
            }
        }
        catch
        {
            foreach (var (hash, value) in acquired)
                if (!artifacts.ContainsKey(hash)) value.Lease.Dispose();
            throw;
        }
    }

    private void InvalidatePeer(string hash, Artifact artifact)
    {
        artifact.Peer = null;
        if (!artifact.IsBundle) return;
        // Merged views borrow payloads from their base. Release them with it.
        foreach (var overlay in artifacts.Values)
            if (overlay.PeerBase == hash) overlay.Peer = null;
    }

    private void Trim(string retained)
    {
        if (cachedBytes <= MaximumCachedBytes && artifacts.Count <= 1404) return;
        foreach (var hash in artifacts.Keys.Where(h => h != retained).ToArray())
        {
            // A data customization retains a small descriptor and its original
            // bundle. Keep both for the registered set without evicting by count.
            if (cachedBytes <= MaximumCachedBytes && artifacts.Count <= 1404) break;
            var artifact = artifacts[hash];
            if (artifact.IsBundle && artifact.Peer is not null) InvalidatePeer(hash, artifact);
            artifacts.Remove(hash);
            cachedBytes -= artifact.Size;
            artifact.Lease.Dispose();
        }
    }

    private static SwShPreparedRestoration Copy(SwShPreparedRestoration prepared) => prepared with
    {
        Sources = prepared.Sources.ToArray(),
        Contributions = prepared.Contributions.Select(c => c with { Before = c.Before?.ToArray(), After = c.After.ToArray() }).ToArray(),
        UnavailableSourceMoves = prepared.UnavailableSourceMoves.ToDictionary(p => p.Key, p => p.Value.ToArray()),
    };

    public void Dispose()
    {
        lock (sync)
        {
            if (disposed) return;
            disposed = true;
            if (Ambient.Value == this) Ambient.Value = parent;
            previewInputs = null;
            if (owner != this) return;
            foreach (var artifact in artifacts.Values) artifact.Lease.Dispose();
            artifacts.Clear();
            data.Clear();
            dataIndexes.Clear();
            cachedBytes = 0;
        }
    }
}
