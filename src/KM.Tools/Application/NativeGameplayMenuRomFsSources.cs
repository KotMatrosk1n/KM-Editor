// SPDX-License-Identifier: GPL-3.0-only

using System.Security.Cryptography;
using KM.Core.Output;
using KM.Core.Projects;
using KM.Core.Semantics;

namespace KM.Tools.Application;

/// <summary>Reviews current loose menu sources without claiming or modifying their ownership.</summary>
internal sealed class NativeGameplayMenuRomFsSources(ProjectPaths paths, CancellationToken cancellationToken,
    IReadOnlyDictionary<string, byte[]?>? normalizedSources = null, string? preferredRomFsPrefix = null)
{
    private const int MaximumSourceBytes = 64 * 1024 * 1024;
    private readonly List<OutputReadDependency> dependencies = [];
    public IReadOnlyList<OutputReadDependency> Dependencies => dependencies.ToArray();

    public byte[] Resolve(string relativePath, byte[] original)
    {
        if (!relativePath.StartsWith("romfs/", StringComparison.Ordinal))
            throw new InvalidDataException("A menu source must be a normalized RomFS path.");
        if (preferredRomFsPrefix is not null)
        {
            var suffix = relativePath[6..];
            var preferred = preferredRomFsPrefix + suffix;
            var source = Read(new RelativeOutputPath(preferred));
            if (normalizedSources is not null && normalizedSources.TryGetValue(preferred, out var restored))
                return restored ?? original;
            if (source.Bytes is not null) return source.Bytes;
            var alternatives = new[] { "romfs/", SharedGameplayMenuReceipt.TrinityManagerRomFsPrefix, "" }
                .Where(prefix => prefix != preferredRomFsPrefix)
                .Select(prefix => Read(new RelativeOutputPath(prefix + suffix)));
            return alternatives.OrderByDescending(candidate => candidate.Modified)
                .Select(candidate => candidate.Bytes).FirstOrDefault(bytes => bytes is not null) ?? original;
        }
        var standalone = Read(new RelativeOutputPath(relativePath));
        if (normalizedSources is not null && normalizedSources.TryGetValue(relativePath, out var normalized))
            return normalized ?? original;
        if (paths.SelectedGame is ProjectGame.Sword or ProjectGame.Shield)
            return standalone.Bytes ?? original;
        var manager = Read(new RelativeOutputPath(relativePath[6..]));
        // Match the ordinary editors when a project has switched output modes.
        var candidates = new List<(byte[]? Bytes, DateTime Modified, int Priority)>
        {
            (standalone.Bytes, standalone.Modified, 1),
            (manager.Bytes, manager.Modified, 2),
        };
        if (paths.SelectedGame == ProjectGame.ZA)
        {
            var isolated = Read(new RelativeOutputPath($"trinity-mod-manager-romfs/{relativePath[6..]}"));
            candidates.Add((isolated.Bytes, isolated.Modified, 3));
        }
        return candidates.Where(candidate => candidate.Bytes is not null)
            .OrderByDescending(candidate => candidate.Modified).ThenByDescending(candidate => candidate.Priority)
            .Select(candidate => candidate.Bytes!).FirstOrDefault() ?? original;
    }

    private (byte[]? Bytes, DateTime Modified) Read(RelativeOutputPath relative)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(paths.OutputRootPath) || !Path.IsPathFullyQualified(paths.OutputRootPath))
            throw new DirectoryNotFoundException("The project requires a valid Output Root.");
        var path = Path.GetFullPath(paths.OutputRootPath);
        var segments = relative.Value.Split('/');
        for (var index = -1; index < segments.Length; index++)
        {
            if (index >= 0) path = Path.Combine(path, segments[index]);
            var isFile = index == segments.Length - 1;
            FileSystemInfo info = isFile ? new FileInfo(path) : new DirectoryInfo(path);
            info.Refresh();
            if (info.LinkTarget is not null || info.Exists && info.Attributes.HasFlag(FileAttributes.ReparsePoint)
                || (isFile ? Directory.Exists(path) : File.Exists(path)))
                throw new IOException("A shared menu source is linked or has an unexpected entry type.");
            if (!info.Exists)
            {
                dependencies.Add(new(relative, OutputFileState.Missing));
                return (null, default);
            }
        }
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is <= 0 or > MaximumSourceBytes)
            throw new InvalidDataException("A shared menu source exceeds its supported size.");
        var bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        cancellationToken.ThrowIfCancellationRequested();
        if (stream.ReadByte() != -1) throw new IOException("A shared menu source changed during review.");
        dependencies.Add(new(relative, OutputFileState.Existing(
            Convert.ToHexStringLower(SHA256.HashData(bytes)), bytes.LongLength)));
        return (bytes, File.GetLastWriteTimeUtc(path));
    }
}
