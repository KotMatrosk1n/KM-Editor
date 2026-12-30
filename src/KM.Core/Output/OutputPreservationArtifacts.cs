// SPDX-License-Identifier: GPL-3.0-only

using System.Security.Cryptography;

namespace KM.Core.Output;

public sealed partial class OutputTransactionCoordinator
{
    private const int MaximumPreservationArtifactBytes = 192 * 1024 * 1024;

    /// <summary>Reads immutable restoration data referenced by committed ownership claims.</summary>
    public Task<byte[]> ReadPreservationArtifactAsync(string sha256, CancellationToken cancellationToken = default) =>
        ExecuteExclusiveOutputOperationAsync(token => ReadPreservationArtifactCoreAsync(sha256, token), cancellationToken);

    /// <summary>
    /// Acquires verified immutable artifacts one at a time under one recovery and workspace lease.
    /// After a successful callback the caller owns that artifact's read lease and must bound any
    /// retained buffers. Return false to stop prefetching; remaining artifacts are not read.
    /// </summary>
    public Task VisitPreservationArtifactsAsync(IReadOnlyCollection<string> hashes,
        Func<string, byte[], FileStream, bool> accept, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(hashes);
        ArgumentNullException.ThrowIfNull(accept);
        if (hashes.Count > 468) throw new OutputLimitExceededException("The restoration artifact set exceeds its supported size.");
        if (hashes.Count == 0) return Task.CompletedTask;
        return ExecuteExclusiveOutputOperationAsync(async token =>
        {
            foreach (var hash in hashes.Distinct(StringComparer.Ordinal))
            {
                token.ThrowIfCancellationRequested();
                var artifact = await AcquirePreservationArtifactCoreAsync(hash, token).ConfigureAwait(false);
                try { if (!accept(hash, artifact.Bytes, artifact.Lease)) break; }
                catch { artifact.Lease.Dispose(); throw; }
            }
            return true;
        }, cancellationToken);
    }

    /// <summary>Verifies artifacts and keeps read leases until the caller finishes using their contents.</summary>
    public async Task<IReadOnlyDictionary<string, (byte[] Bytes, FileStream Lease)>> AcquirePreservationArtifactsAsync(
        IReadOnlyCollection<string> hashes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(hashes);
        if (hashes.Count > 468) throw new OutputLimitExceededException("The restoration artifact set exceeds its supported size.");
        var result = new Dictionary<string, (byte[] Bytes, FileStream Lease)>(StringComparer.Ordinal);
        if (hashes.Count == 0) return result;
        try
        {
            await ExecuteExclusiveOutputOperationAsync(async token =>
            {
                long total = 0;
                foreach (var hash in hashes.Distinct(StringComparer.Ordinal))
                {
                    token.ThrowIfCancellationRequested();
                    var artifact = await AcquirePreservationArtifactCoreAsync(hash, token).ConfigureAwait(false);
                    result.Add(hash, artifact);
                    total += artifact.Bytes.Length;
                    if (total > 512L * 1024 * 1024)
                        throw new OutputLimitExceededException("The restoration artifact set exceeds its supported size.");
                }
                return true;
            }, cancellationToken).ConfigureAwait(false);
            return result;
        }
        catch
        {
            foreach (var artifact in result.Values) artifact.Lease.Dispose();
            throw;
        }
    }

    /// <summary>Verifies a bounded set of immutable artifacts under one recovery and workspace lease.</summary>
    public Task<IReadOnlyDictionary<string, byte[]>> ReadPreservationArtifactsAsync(IReadOnlyCollection<string> hashes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(hashes);
        if (hashes.Count > 468) throw new OutputLimitExceededException("The restoration artifact set exceeds its supported size.");
        var identities = hashes.Distinct(StringComparer.Ordinal).ToArray();
        if (identities.Length == 0) return Task.FromResult<IReadOnlyDictionary<string, byte[]>>(new Dictionary<string, byte[]>());
        return ExecuteExclusiveOutputOperationAsync<IReadOnlyDictionary<string, byte[]>>(async token =>
        {
            var result = new Dictionary<string, byte[]>(StringComparer.Ordinal); long total = 0;
            foreach (var identity in identities)
            {
                token.ThrowIfCancellationRequested();
                var bytes = await ReadPreservationArtifactCoreAsync(identity, token).ConfigureAwait(false);
                total += bytes.Length;
                if (total > 512L * 1024 * 1024) throw new OutputLimitExceededException("The restoration artifact set exceeds its supported size.");
                result.Add(identity, bytes);
            }
            return result;
        }, cancellationToken);
    }

    /// <summary>
    /// Durably stores restoration data before its ownership reference is committed. The returned
    /// lease protects it through publication; an unreferenced artifact grants no output authority.
    /// </summary>
    public async Task<FileStream> StorePreservationArtifactAsync(byte[] bytes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        var stored = await StorePreservationArtifactsAsync([bytes], cancellationToken).ConfigureAwait(false);
        return stored.Values.Single();
    }

    /// <summary>Stores a bounded artifact batch under one recovery and workspace lease.</summary>
    public Task<IReadOnlyDictionary<string, FileStream>> StorePreservationArtifactsAsync(
        IReadOnlyCollection<byte[]> payloads, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payloads);
        if (payloads.Count > 468 || payloads.Any(bytes => bytes is null || bytes.Length is 0 or > MaximumPreservationArtifactBytes)
            || payloads.Sum(bytes => bytes.LongLength) > 512L * 1024 * 1024)
            throw new OutputLimitExceededException("The restoration artifact exceeds its supported size.");
        var contents = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var payload in payloads)
        {
            var copy = payload.ToArray();
            contents.TryAdd(Convert.ToHexStringLower(SHA256.HashData(copy)), copy);
        }
        return ExecuteExclusiveOutputOperationAsync<IReadOnlyDictionary<string, FileStream>>(async token =>
        {
            var leases = new Dictionary<string, FileStream>(StringComparer.Ordinal);
            try
            {
                var root = paths.GetContainedMetadataPath(paths.MetadataRoot, "preservation");
                paths.EnsureMetadataDirectory(root, paths.MetadataRoot);
                var missing = contents.Keys.Where(hash => !File.Exists(PreservationArtifactPath(hash))).ToHashSet(StringComparer.Ordinal);
                if (missing.Count > 0)
                {
                    // Reserve room for the whole batch before publishing any new file.
                    var count = missing.Count;
                    var size = missing.Sum(hash => contents[hash].LongLength);
                    foreach (var entry in new DirectoryInfo(root).EnumerateFiles())
                    {
                        token.ThrowIfCancellationRequested();
                        // This is a nonrecursive listing of the validated directory.
                        // Use its lengths directly, without reopening every regular file.
                        if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) paths.ValidateMetadataFile(entry.FullName);
                        if (++count > OutputLimits.MaximumPreservationArtifacts)
                            throw new OutputLimitExceededException($"The restoration store would exceed its limit of {OutputLimits.MaximumPreservationArtifacts} files. Existing restoration data was preserved.") { IsPreservationCapacity = true };
                        size += entry.Length;
                        if (size > OutputLimits.MaximumPreservationBytes)
                            throw new OutputLimitExceededException($"The restoration store would exceed its limit of {OutputLimits.MaximumPreservationBytes >> 30} GiB. Existing restoration data was preserved.") { IsPreservationCapacity = true };
                    }
                }
                foreach (var (hash, content) in contents)
                {
                    token.ThrowIfCancellationRequested();
                    if (missing.Contains(hash))
                    {
                        var destination = PreservationArtifactPath(hash);
                        var temporary = paths.GetContainedMetadataPath(root, "." + hash + ".pending.tmp");
                        paths.ValidateMetadataFile(temporary);
                        try
                        {
                            await using (var output = metadata.OpenPrivateFile(temporary, FileMode.Create, FileAccess.Write,
                                FileShare.None, FileOptions.Asynchronous | FileOptions.WriteThrough))
                            {
                                await output.WriteAsync(content, token).ConfigureAwait(false);
                                await output.FlushAsync(token).ConfigureAwait(false);
                                output.Flush(flushToDisk: true);
                            }
                            token.ThrowIfCancellationRequested();
                            paths.ValidateMetadataFile(destination);
                            OutputFileSystemDurability.Move(temporary, destination, overwrite: false);
                        }
                        finally
                        {
                            paths.ValidateMetadataFile(temporary);
                            if (File.Exists(temporary)) File.Delete(temporary);
                        }
                    }
                    var verified = await AcquirePreservationArtifactCoreAsync(hash, token).ConfigureAwait(false);
                    verified.Lease.Position = 0;
                    leases.Add(hash, verified.Lease);
                }
                return leases;
            }
            catch
            {
                foreach (var lease in leases.Values) lease.Dispose();
                throw;
            }
        }, cancellationToken);
    }

    private string PreservationArtifactPath(string hash)
    {
        if (hash.Length != 64 || hash.Any(character => !char.IsAsciiHexDigitLower(character)))
            throw new InvalidDataException("The restoration artifact identity is invalid.");
        var root = paths.GetContainedMetadataPath(paths.MetadataRoot, "preservation");
        return paths.GetContainedMetadataPath(root, hash + ".bin");
    }

    private async Task<byte[]> ReadPreservationArtifactCoreAsync(string hash, CancellationToken token)
    {
        var artifact = await AcquirePreservationArtifactCoreAsync(hash, token).ConfigureAwait(false);
        using (artifact.Lease) return artifact.Bytes;
    }

    private async Task<(byte[] Bytes, FileStream Lease)> AcquirePreservationArtifactCoreAsync(string hash, CancellationToken token)
    {
        var path = PreservationArtifactPath(hash);
        if (!File.Exists(path)) throw new InvalidDataException("The private restoration artifact is missing.");
        var stream = metadata.OpenPrivateFile(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        try
        {
            if (stream.Length is 0 or > MaximumPreservationArtifactBytes)
                throw new InvalidDataException("The restoration artifact size is invalid.");
            var bytes = new byte[checked((int)stream.Length)];
            await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
            if (Convert.ToHexStringLower(SHA256.HashData(bytes)) != hash)
                throw new InvalidDataException("The private restoration artifact has changed.");
            return (bytes, stream);
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }
}
