// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.Immutable;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using KM.Core.Semantics;
using KM.Core.Files;

namespace KM.Core.Output;

internal sealed class OutputPathSafety
{
    private const UnixFileMode PrivateDirectoryUnixMode =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private const UnixFileMode PrivateFileUnixMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const string MetadataMarkerName = "output-store.marker";
    private const string MetadataMarkerPendingName = ".output-store.marker.pending.tmp";
    private const int MaximumRecognizedManifestBytes = 4 * 1024 * 1024;
    private const int MaximumRecognizedManifestEntries = 32_768;
    private static readonly string[] RecognizedManifestNames =
    [
        "sv-mod-merger-manifest.json",
        "za-mod-merger-manifest.json",
    ];
    // An unclaimed layout may adopt only the framework-owned roots that the
    // current layout creates itself. Journal or checkpoint content is never
    // inferred, rewritten, or discarded here.
    private static readonly string[] RecognizedEmptyMetadataDirectoryNames =
    [
        "transactions",
        "checkpoints",
    ];
    private static readonly byte[] MetadataMarkerContent =
        Encoding.ASCII.GetBytes("KM output metadata store v1\n");
    private readonly StringComparison pathComparison = OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;
    private readonly SecurityIdentifier? currentUserSid;
    private bool metadataClaimVerified;
    private readonly OutputPathSafety? workingPaths;
    private readonly bool portableMetadata;

    // Only workspace migration can collect untrusted legacy manifests for
    // preservation. A regular reader must never accept these as deletion claims.
    internal ISet<string>? ManifestsToPreserve { get; init; }

    public OutputPathSafety(string outputRoot, string? metadataRoot = null, string? workingRoot = null,
        bool allowPortableMetadata = false)
    {
        if (string.IsNullOrWhiteSpace(outputRoot) || !Path.IsPathFullyQualified(outputRoot))
        {
            throw new ArgumentException("The output root must be a fully qualified path.", nameof(outputRoot));
        }

        OutputRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(outputRoot));
        ValidateExistingAncestorChain(OutputRoot, allowMissing: true);
        if (OperatingSystem.IsWindows())
        {
            currentUserSid = GetCurrentWindowsUserSid();
        }

        MetadataRoot = metadataRoot is null ? GetContainedPath(OutputRoot, ".km") : Path.GetFullPath(metadataRoot);
        if (!FileSystemPathBoundary.HasSafeExistingAncestorChain(MetadataRoot)) throw new OutputPathSecurityException();
        portableMetadata = allowPortableMetadata && OutputVolumeCapabilities.RequiresPrivateWorkspaceJournal(MetadataRoot);
        workingPaths = workingRoot is null ? null : new OutputPathSafety(outputRoot, workingRoot, allowPortableMetadata: true);
        TransactionsRoot = workingPaths?.TransactionsRoot ?? GetContainedPath(MetadataRoot, "transactions");
        CheckpointsRoot = GetContainedPath(MetadataRoot, "checkpoints");
    }

    private bool IsWorkingPath(string path) => workingPaths is not null
        && (string.Equals(path, workingPaths.MetadataRoot, pathComparison)
            || path.StartsWith(workingPaths.MetadataRoot + Path.DirectorySeparatorChar, pathComparison));

    internal static void CreatePrivateStorageDirectory(string path)
    {
        if (!FileSystemPathBoundary.HasSafeExistingAncestorChain(path))
            throw new OutputMetadataSecurityException(OutputMetadataSecurityFailure.WorkspaceStorageUnsafe);
        if (!Directory.Exists(path))
        {
            var parent = Path.GetDirectoryName(path)!;
            if (!Directory.Exists(parent)) CreatePrivateStorageDirectory(parent);
            if (OperatingSystem.IsWindows()) new OutputPathSafety(Path.GetDirectoryName(path)!).CreatePrivateWindowsDirectory(path);
            else Directory.CreateDirectory(path, PrivateDirectoryUnixMode);
        }
        ValidateExistingAncestorChain(path);
    }

    public string OutputRoot { get; }

    public string MetadataRoot { get; }

    public string TransactionsRoot { get; }

    public string CheckpointsRoot { get; }

    public bool UsesPrivateWorkspaceJournal => workingPaths is not null
        && (workingPaths.portableMetadata || Directory.Exists(PrivateJournalsRoot));

    internal bool HasPortableMetadata => portableMetadata;

    private string PrivateJournalsRoot => GetContainedPath(MetadataRoot, "transaction-journals");

    public string GetTransactionJournalPath(string transactionDirectory)
    {
        if (!UsesPrivateWorkspaceJournal) return GetContainedMetadataPath(transactionDirectory, "journal.json");
        EnsureContained(transactionDirectory, TransactionsRoot, allowRoot: false);
        var name = Path.GetFileName(transactionDirectory);
        if (name.StartsWith("preparing-", StringComparison.Ordinal)) name = name[10..];
        else if (name.StartsWith("retired-", StringComparison.Ordinal)) name = name[8..];
        var id = new OutputTransactionId(name);
        return GetContainedMetadataPath(PrivateJournalsRoot, id.Value + ".json");
    }

    public void ValidatePrivateJournalMembership()
    {
        if (!UsesPrivateWorkspaceJournal) return;
        ValidateMetadataDirectory(PrivateJournalsRoot);
        var count = 0;
        foreach (var entry in Directory.EnumerateFileSystemEntries(PrivateJournalsRoot))
        {
            if (++count > OutputLimits.MaximumRecoveryTransactions * 2 + 4)
                throw new OutputLimitExceededException("Too many interrupted output transaction journals were discovered.");
            ValidateMetadataFile(entry);
            var name = Path.GetFileName(entry);
            if (name.StartsWith('.') && name.EndsWith(".json.pending.tmp", StringComparison.Ordinal))
                name = name[1..^12];
            if (!name.EndsWith(".json", StringComparison.Ordinal)) throw new OutputPathSecurityException();
            OutputTransactionId id;
            try { id = new OutputTransactionId(name[..^5]); }
            catch (ArgumentException) { throw new OutputPathSecurityException(); }
            if (!Directory.Exists(ResolveTransactionDirectory(id))
                && !Directory.Exists(ResolveTransactionPreparationDirectory(id))
                && !Directory.Exists(ResolveTransactionTombstoneDirectory(id))) throw new OutputPathSecurityException();
        }
    }

    public bool MetadataLayoutExists()
    {
        ValidateExistingAncestorChain(OutputRoot, allowMissing: true);
        if (!FileSystemPathBoundary.HasSafeExistingAncestorChain(MetadataRoot)) throw new OutputPathSecurityException();
        ValidatePortableChildIdentity(Path.GetDirectoryName(MetadataRoot)!, Path.GetFileName(MetadataRoot));

        var metadataDirectory = new DirectoryInfo(MetadataRoot);
        metadataDirectory.Refresh();
        if (!metadataDirectory.Exists)
        {
            if (File.Exists(MetadataRoot) || HasLinkTarget(metadataDirectory))
            {
                throw new OutputPathSecurityException();
            }

            return false;
        }

        ValidateDirectory(MetadataRoot);
        return true;
    }

    public void EnsureMetadataLayout()
    {
        ValidateExistingAncestorChain(OutputRoot, createMissing: true);
        if (!FileSystemPathBoundary.HasSafeExistingAncestorChain(MetadataRoot)) throw new OutputPathSecurityException();
        ValidatePortableChildIdentity(Path.GetDirectoryName(MetadataRoot)!, Path.GetFileName(MetadataRoot));
        EnsureMetadataRootClaimed();
        if (workingPaths is null) EnsurePrivateMetadataDirectory(TransactionsRoot, MetadataRoot);
        EnsurePrivateMetadataDirectory(CheckpointsRoot, MetadataRoot);
        if (UsesPrivateWorkspaceJournal) EnsurePrivateMetadataDirectory(PrivateJournalsRoot, MetadataRoot);
        metadataClaimVerified = true;
    }

    public string ResolveTarget(RelativeOutputPath path)
    {
        ArgumentNullException.ThrowIfNull(path);
        ValidatePortablePathIdentity(path);
        return GetContainedTargetPath(path);
    }

    private string GetContainedTargetPath(RelativeOutputPath path)
    {
        if (path.Value.Count(character => character == '/') >= OutputLimits.MaximumOutputPathDepth)
        {
            throw new OutputLimitExceededException("An output path exceeds the supported directory depth.");
        }

        var firstSeparator = path.Value.IndexOf('/');
        var firstSegment = firstSeparator < 0 ? path.Value : path.Value[..firstSeparator];
        if (OutputMetadataNamespace.ContainsReservedSegment(firstSegment))
        {
            throw new OutputPathSecurityException();
        }

        var result = Path.GetFullPath(Path.Combine(
            OutputRoot,
            path.Value.Replace('/', Path.DirectorySeparatorChar)));
        EnsureContained(result, OutputRoot, allowRoot: false);
        return result;
    }

    public string ResolveTransactionDirectory(OutputTransactionId transactionId)
    {
        return GetContainedPath(TransactionsRoot, transactionId.Value);
    }

    public string ResolveTransactionPreparationDirectory(OutputTransactionId transactionId)
    {
        return GetContainedPath(TransactionsRoot, "preparing-" + transactionId.Value);
    }

    public string ResolveTransactionTombstoneDirectory(OutputTransactionId transactionId)
    {
        return GetContainedPath(TransactionsRoot, "retired-" + transactionId.Value);
    }

    public string ResolveCheckpointDirectory(OutputCheckpointId checkpointId)
    {
        return GetContainedPath(CheckpointsRoot, checkpointId.Value);
    }

    public string ResolveCheckpointTombstoneDirectory(OutputCheckpointId checkpointId)
    {
        return GetContainedPath(CheckpointsRoot, "retired-" + checkpointId.Value);
    }

    public string GetContainedMetadataPath(string parent, string child)
    {
        if (IsWorkingPath(parent)) { return workingPaths!.GetContainedMetadataPath(parent, child); }
        EnsureContained(parent, MetadataRoot, allowRoot: true);
        if (string.IsNullOrWhiteSpace(child)
            || child is "." or ".."
            || child.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]) >= 0
            || child.Any(char.IsControl))
        {
            throw new OutputPathSecurityException();
        }

        return GetContainedPath(parent, child);
    }

    public void EnsureMetadataDirectory(string path, string parent)
    {
        if (IsWorkingPath(path)) { workingPaths!.EnsureMetadataLayout(); workingPaths.EnsureMetadataDirectory(path, parent); return; }
        EnsureContained(path, MetadataRoot, allowRoot: false);
        EnsureContained(parent, MetadataRoot, allowRoot: true);
        EnsurePrivateMetadataDirectory(path, parent);
    }

    public void CreateMetadataDirectory(string path, string parent)
    {
        if (IsWorkingPath(path)) { workingPaths!.EnsureMetadataLayout(); workingPaths.CreateMetadataDirectory(path, parent); return; }
        EnsureContained(path, MetadataRoot, allowRoot: false);
        EnsureContained(parent, MetadataRoot, allowRoot: true);
        var directory = new DirectoryInfo(path);
        directory.Refresh();
        if (directory.Exists || File.Exists(path) || HasLinkTarget(directory))
        {
            throw new OutputPathSecurityException();
        }

        EnsurePrivateMetadataDirectory(path, parent);
    }

    public void MoveMetadataDirectory(string source, string destination, string parent)
    {
        EnsureContained(source, parent, allowRoot: false);
        EnsureContained(destination, parent, allowRoot: false);
        ValidateMetadataDirectory(source);
        var destinationInfo = new DirectoryInfo(destination);
        destinationInfo.Refresh();
        if (destinationInfo.Exists || File.Exists(destination) || HasLinkTarget(destinationInfo))
        {
            throw new OutputPathSecurityException();
        }

        OutputFileSystemDurability.MoveDirectory(source, destination);
    }

    public void ValidateTarget(RelativeOutputPath path)
    {
        ValidatePortablePathIdentity(path);
        var targetPath = ResolveTarget(path);
        ValidateDirectoryChain(Path.GetDirectoryName(targetPath)!, OutputRoot, allowMissingBoundary: true);
        ValidateFileDestination(targetPath);
    }

    // Inventory records are ordered by path. Share a single directory listing
    // between adjacent siblings, never across inventory reads or live writes.
    public void ValidateInventoryTargets(IEnumerable<RelativeOutputPath> targets)
    {
        string? listedDirectory = null;
        ILookup<string, string>? names = null;
        foreach (var path in targets)
        {
            var target = GetContainedTargetPath(path);
            var directory = Path.GetDirectoryName(target)!;
            ValidateDirectoryChain(directory, OutputRoot, allowMissingBoundary: true);
            // GetFullPath can expand Windows short names. Check the original
            // spelling of both the directory and the leaf against the listing.
            var leafStart = path.Value.LastIndexOf('/') + 1;
            var requestedDirectory = path.Value[..leafStart];
            if (requestedDirectory != listedDirectory)
            {
                ValidatePortablePathIdentity(path, parentsOnly: true);
                names = Directory.Exists(directory)
                    ? EnumeratePortableNames(directory).ToLookup(PortableNameKey, StringComparer.Ordinal)
                    : null;
                listedDirectory = names is null ? null : requestedDirectory;
            }

            if (names is not null)
                ValidatePortableChildIdentity(directory, path.Value[leafStart..], names);
            ValidateFileDestination(target);
        }
    }

    public void ValidateMetadataFile(string path)
    {
        if (IsWorkingPath(path)) { workingPaths!.ValidateMetadataFile(path); return; }
        EnsureContained(path, MetadataRoot, allowRoot: false);
        ValidateDirectoryChain(Path.GetDirectoryName(path)!, MetadataRoot);
        ValidateFileDestination(path);
    }

    public void ValidateMetadataDirectory(string path)
    {
        if (IsWorkingPath(path)) { workingPaths!.ValidateMetadataDirectory(path); return; }
        EnsureContained(path, MetadataRoot, allowRoot: true);
        ValidateDirectoryChain(path, MetadataRoot);
        ValidateDirectory(path);
    }

    public FileStream OpenPrivateMetadataFile(string path, FileStreamOptions options,
        WindowsMetadataVerification? verification = null)
    {
        if (IsWorkingPath(path)) return workingPaths!.OpenPrivateMetadataFile(path, options, verification);
        ValidateMetadataFile(path);
        if (OperatingSystem.IsWindows())
            OutputDiagnosticJournal.Object(Path.GetFileName(path) == MetadataMarkerPendingName
                ? OutputDiagnosticObject.MarkerTemporaryFile : OutputDiagnosticObject.MetadataFile);
        var stream = OpenStorageFile(path, options, portableMetadata, currentUserSid);
        try
        {
            // ACL based creation returns a handle without a path in FileStream.Name.
            ValidateMetadataFile(path);
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(stream.SafeFileHandle, PrivateFileUnixMode);
            else if (options.Mode != FileMode.CreateNew && !portableMetadata)
                EnsurePrivateWindowsFile(path, stream, verification);
            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    internal static FileStream OpenStorageFile(string path, FileStreamOptions options, bool portable) =>
        OpenStorageFile(path, options, portable, null);

    internal static void ValidateStorageCopySource(FileStream source)
    {
        // A private destination must not give foreign metadata a new trusted owner.
        // Legacy stores on volumes without persistent ACLs are excluded before import.
        if (OperatingSystem.IsWindows())
            ValidateCurrentWindowsOwner(source.GetAccessControl(), GetCurrentWindowsUserSid());
    }

    private static FileStream OpenStorageFile(string path, FileStreamOptions options,
        bool portable, SecurityIdentifier? user)
    {
        if (!OperatingSystem.IsWindows())
        {
            if (options.Mode != FileMode.Open) options.UnixCreateMode = PrivateFileUnixMode;
            return new FileStream(path, options);
        }
        if (portable || options.Mode == FileMode.Open) return new FileStream(path, options);

        // An elevated token may default to the Administrators group. Set the individual
        // owner and private permissions atomically. Windows ignores this descriptor
        // when opening an existing file, whose ownership must still be checked.
        user ??= GetCurrentWindowsUserSid();
        var security = CreatePrivateWindowsFileSecurity(user);
        security.SetOwner(user);
        var rights = options.Access switch
        {
            FileAccess.Write => FileSystemRights.Write,
            FileAccess.ReadWrite => FileSystemRights.Read | FileSystemRights.Write,
            _ => throw new ArgumentOutOfRangeException(nameof(options)),
        };
        var mode = options.Mode == FileMode.Create ? FileMode.OpenOrCreate : options.Mode;
        var stream = new FileInfo(path).Create(mode, rights | FileSystemRights.ReadPermissions | FileSystemRights.Synchronize,
            options.Share, options.BufferSize, options.Options, security);
        try
        {
            if (options.Mode == FileMode.CreateNew)
                ValidatePrivateWindowsAcl(stream.GetAccessControl(), user);
            else if (options.Mode == FileMode.Create)
            {
                // A previous interrupted write may have left the temporary file in place.
                ValidateCurrentWindowsOwner(stream.GetAccessControl(), user);
                stream.SetLength(0);
            }
            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    internal void ValidateSupportMetadataFile(FileStream stream)
    {
        ValidateMetadataFile(stream.Name);
        // Support collection must validate existing permissions without repairing
        // them. In particular, it must work without changing evidence of failure.
        if (OperatingSystem.IsWindows())
            ValidatePrivateWindowsAcl(stream.GetAccessControl());
        else if (File.GetUnixFileMode(stream.SafeFileHandle) != PrivateFileUnixMode)
            throw new OutputMetadataSecurityException(OutputMetadataSecurityFailure.PermissionsMismatch);
    }

    private void EnsurePrivateMetadataFile(string path)
    {
        if (IsWorkingPath(path)) { workingPaths!.EnsurePrivateMetadataFile(path); return; }
        ValidateMetadataFile(path);
        if (OperatingSystem.IsWindows())
        {
            EnsurePrivateWindowsFile(path);
        }
        else
        {
            File.SetUnixFileMode(path, PrivateFileUnixMode);
        }
    }

    public ImmutableArray<RelativeOutputPath> EnsureTargetParentDirectories(RelativeOutputPath target)
    {
        ValidatePortablePathIdentity(target);
        var segments = target.Value.Split('/');
        var current = OutputRoot;
        var relativeSegments = new List<string>();
        var created = ImmutableArray.CreateBuilder<RelativeOutputPath>();
        for (var index = 0; index < segments.Length - 1; index++)
        {
            var segment = segments[index];
            relativeSegments.Add(segment);
            current = GetContainedPath(current, segment);
            var directory = new DirectoryInfo(current);
            directory.Refresh();
            if (directory.Exists)
            {
                ValidateDirectory(current);
                continue;
            }

            if (File.Exists(current) || HasLinkTarget(directory))
            {
                throw new OutputPathSecurityException();
            }

            Directory.CreateDirectory(current);
            OutputFileSystemDurability.FlushDirectory(Path.GetDirectoryName(current)!);
            ValidateDirectory(current);
            created.Add(new RelativeOutputPath(string.Join('/', relativeSegments)));
        }

        return created.ToImmutable();
    }

    public IEnumerable<RelativeOutputPath> EnumerateOrdinaryFiles(int maximumCount)
    {
        if (!metadataClaimVerified)
        {
            throw new OutputPathSecurityException();
        }

        var count = 0;
        var directoryCount = 0;
        var pending = new Stack<(string Path, int Depth)>();
        pending.Push((OutputRoot, 0));
        while (pending.Count > 0)
        {
            var (directory, depth) = pending.Pop();
            if (depth > OutputLimits.MaximumOutputPathDepth
                || directoryCount == OutputLimits.MaximumInventoryDirectories)
            {
                throw new OutputLimitExceededException("The output directory tree exceeds its traversal limits.");
            }

            directoryCount++;
            ValidateDirectory(directory);
            ValidatePortableSiblingNames(directory);
            foreach (var child in Directory.EnumerateFileSystemEntries(directory))
            {
                var name = Path.GetFileName(child);
                if (string.Equals(directory, OutputRoot, pathComparison)
                    && OutputMetadataNamespace.ContainsReservedSegment(name))
                {
                    continue;
                }

                var info = new FileInfo(child);
                info.Refresh();
                if (HasLinkTarget(info))
                {
                    throw new OutputPathSecurityException();
                }

                if (Directory.Exists(child))
                {
                    pending.Push((child, depth + 1));
                    continue;
                }

                if (!File.Exists(child))
                {
                    throw new OutputPathSecurityException();
                }

                if (count == maximumCount)
                {
                    throw new OutputLimitExceededException(
                        $"The output inventory cannot contain more than {maximumCount} files.");
                }

                count++;
                var relative = Path.GetRelativePath(OutputRoot, child)
                    .Replace(Path.DirectorySeparatorChar, '/');
                yield return new RelativeOutputPath(relative);
            }
        }
    }

    public IEnumerable<OutputDirectoryMembershipEntry> EnumerateDirectoryMembership(
        RelativeOutputPath directory,
        int maximumCount)
    {
        if (!metadataClaimVerified)
        {
            throw new OutputPathSecurityException();
        }

        return EnumerateDirectoryMembershipReadOnly(directory, maximumCount);
    }

    internal IEnumerable<OutputDirectoryMembershipEntry> EnumerateDirectoryMembershipReadOnly(
        RelativeOutputPath directory,
        int maximumCount)
    {
        ArgumentNullException.ThrowIfNull(directory);
        if (maximumCount <= 0 || maximumCount > OutputLimits.MaximumIntegrityEntries)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumCount));
        }

        if (!OwnedDirectoryExists(directory))
        {
            yield break;
        }

        var root = ResolveTarget(directory);
        var count = 0;
        var pending = new Stack<(string Path, int Depth)>();
        pending.Push((root, 0));
        while (pending.Count > 0)
        {
            var (current, depth) = pending.Pop();
            if (depth > OutputLimits.MaximumOutputPathDepth)
            {
                throw new OutputLimitExceededException(
                    "A dependency directory exceeds the supported traversal depth.");
            }

            ValidateDirectory(current);
            ValidatePortableSiblingNames(current);
            foreach (var child in Directory.EnumerateFileSystemEntries(current))
            {
                if (count == maximumCount)
                {
                    throw new OutputLimitExceededException(
                        "A directory membership dependency contains too many entries.");
                }

                var info = new FileInfo(child);
                info.Refresh();
                if (HasLinkTarget(info))
                {
                    throw new OutputPathSecurityException();
                }

                var isDirectory = Directory.Exists(child);
                if (!isDirectory && !File.Exists(child))
                {
                    throw new OutputPathSecurityException();
                }

                count++;
                var relative = new RelativeOutputPath(
                    Path.GetRelativePath(OutputRoot, child)
                        .Replace(Path.DirectorySeparatorChar, '/'));
                yield return new OutputDirectoryMembershipEntry(relative, isDirectory);
                if (isDirectory)
                {
                    pending.Push((child, depth + 1));
                }
            }
        }
    }

    public void DeleteEmptyOwnedDirectories(IEnumerable<RelativeOutputPath> directories)
    {
        foreach (var directory in directories
                     .OrderByDescending(path => path.Value.Count(character => character == '/'))
                     .ThenByDescending(path => path.Value.Length))
        {
            var path = ResolveTarget(directory);
            if (!Directory.Exists(path))
            {
                continue;
            }

            ValidateDirectoryChain(path, OutputRoot);
            if (!Directory.EnumerateFileSystemEntries(path).Any())
            {
                Directory.Delete(path);
            }
        }
    }

    public bool OwnedDirectoryExists(RelativeOutputPath directory)
    {
        ValidatePortablePathIdentity(directory);
        var path = ResolveTarget(directory);
        if (!Directory.Exists(path))
        {
            if (File.Exists(path) || HasLinkTarget(new DirectoryInfo(path)))
            {
                throw new OutputPathSecurityException();
            }

            return false;
        }

        ValidateDirectoryChain(path, OutputRoot);
        ValidateDirectory(path);
        return true;
    }

    public void DeleteMetadataTree(string directory)
    {
        if (IsWorkingPath(directory))
        {
            if (UsesPrivateWorkspaceJournal && string.Equals(Path.GetDirectoryName(directory), TransactionsRoot, pathComparison))
            {
                var journal = GetTransactionJournalPath(directory);
                ValidateMetadataFile(journal);
                File.Delete(journal);
                var temporary = GetContainedMetadataPath(PrivateJournalsRoot, "." + Path.GetFileName(journal) + ".pending.tmp");
                ValidateMetadataFile(temporary);
                File.Delete(temporary);
                OutputFileSystemDurability.FlushDirectory(PrivateJournalsRoot);
            }
            workingPaths!.DeleteMetadataTree(directory);
            return;
        }
        EnsureContained(directory, MetadataRoot, allowRoot: false);
        if (!Directory.Exists(directory))
        {
            return;
        }

        var visitedEntries = 0;
        DeleteMetadataTreeCore(directory, depth: 0, ref visitedEntries);
    }

    private void DeleteMetadataTreeCore(string directory, int depth, ref int visitedEntries)
    {
        if (depth > OutputLimits.MaximumMetadataTreeDepth)
        {
            throw new OutputPathSecurityException();
        }

        ValidateDirectory(directory);
        foreach (var child in Directory.EnumerateFileSystemEntries(directory))
        {
            if (visitedEntries == OutputLimits.MaximumMetadataTreeEntries)
            {
                throw new OutputLimitExceededException("An output metadata tree exceeds its cleanup limit.");
            }

            visitedEntries++;
            var info = new FileInfo(child);
            info.Refresh();
            if (HasLinkTarget(info))
            {
                throw new OutputPathSecurityException();
            }

            if (Directory.Exists(child))
            {
                DeleteMetadataTreeCore(child, depth + 1, ref visitedEntries);
            }
            else if (File.Exists(child))
            {
                File.Delete(child);
            }
            else
            {
                throw new OutputPathSecurityException();
            }
        }

        Directory.Delete(directory);
    }

    private void EnsurePrivateMetadataDirectory(string path, string parent)
    {
        ValidateExistingAncestorChain(parent);
        var directory = new DirectoryInfo(path);
        directory.Refresh();
        if (HasLinkTarget(directory) || (File.Exists(path) && !directory.Exists))
        {
            throw new OutputPathSecurityException();
        }

        var existed = directory.Exists;
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(path, PrivateDirectoryUnixMode);
        }
        else
        {
            if (!Directory.Exists(path))
            {
                CreatePrivateWindowsDirectory(path);
            }
        }

        ValidateDirectory(path);
        EnsurePrivateMetadataDirectoryPermissions(path);
        if (!existed)
        {
            OutputFileSystemDurability.FlushDirectory(parent);
        }
    }

    private void EnsureMetadataRootClaimed()
    {
        var metadataDirectory = new DirectoryInfo(MetadataRoot);
        metadataDirectory.Refresh();
        if (File.Exists(MetadataRoot) || HasLinkTarget(metadataDirectory))
        {
            throw new OutputPathSecurityException();
        }

        if (!metadataDirectory.Exists)
        {
            if (!OperatingSystem.IsWindows())
            {
                Directory.CreateDirectory(MetadataRoot, PrivateDirectoryUnixMode);
            }
            else
            {
                CreatePrivateWindowsDirectory(MetadataRoot);
            }

            OutputFileSystemDurability.FlushDirectory(Path.GetDirectoryName(MetadataRoot)!);
        }

        ValidateDirectory(MetadataRoot);
        var markerPath = GetContainedPath(MetadataRoot, MetadataMarkerName);
        var pendingPath = GetContainedPath(MetadataRoot, MetadataMarkerPendingName);
        if (File.Exists(markerPath))
        {
            ValidateMetadataMarker(markerPath);
            if (File.Exists(pendingPath))
            {
                CleanupRecognizedPendingMarker(pendingPath);
            }

            if (Directory.Exists(pendingPath) || HasLinkTarget(new FileInfo(pendingPath)))
            {
                throw new OutputPathSecurityException();
            }
        }
        else
        {
            var onlyPendingMarker = ValidateUnclaimedMetadataRoot(pendingPath);
            if (OperatingSystem.IsWindows() && !portableMetadata && onlyPendingMarker)
            {
                // Check the original inherited permissions before hardening the directory.
                WindowsPendingMarker.DiscardFailedCreation(MetadataRoot, pendingPath, currentUserSid!);
            }
            EnsurePrivateMetadataDirectoryPermissions(MetadataRoot);
            EnsurePrivateUnclaimedMetadataEntries(pendingPath);
            ValidateUnclaimedMetadataRoot(pendingPath);
            PublishMetadataMarker(markerPath, pendingPath);
            ValidateMetadataMarker(markerPath);
        }

        EnsurePrivateMetadataDirectoryPermissions(MetadataRoot);
        EnsurePrivateMetadataFile(markerPath);
        EnsurePrivateRecognizedManifestFiles();
        ValidateMetadataMarker(markerPath);
    }

    private bool ValidateUnclaimedMetadataRoot(string pendingPath)
    {
        var maximumEntryCount = checked(
            RecognizedManifestNames.Length
            + RecognizedEmptyMetadataDirectoryNames.Length
            + 1);
        var entries = Directory
            .EnumerateFileSystemEntries(MetadataRoot)
            .Take(checked(maximumEntryCount + 1))
            .ToArray();
        if (entries.Length == 0)
        {
            return false;
        }

        if (entries.Length > maximumEntryCount)
        {
            throw new OutputPathSecurityException();
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hasPendingMarker = false;
        foreach (var entry in entries)
        {
            var name = Path.GetFileName(entry);
            var entryInfo = new FileInfo(entry);
            entryInfo.Refresh();
            if (!names.Add(name) || HasLinkTarget(entryInfo))
            {
                throw new OutputPathSecurityException();
            }

            var isDirectory = Directory.Exists(entry);
            var isFile = File.Exists(entry);
            if (isDirectory == isFile)
            {
                throw new OutputPathSecurityException();
            }

            if (string.Equals(entry, pendingPath, pathComparison))
            {
                if (!isFile)
                {
                    throw new OutputPathSecurityException();
                }

                hasPendingMarker = true;
                continue;
            }

            if (RecognizedEmptyMetadataDirectoryNames.Contains(name, StringComparer.Ordinal))
            {
                if (!isDirectory)
                {
                    throw new OutputPathSecurityException();
                }

                ValidateDirectory(entry);
                if (Directory.EnumerateFileSystemEntries(entry).Any())
                {
                    throw new OutputPathSecurityException();
                }

                continue;
            }

            if (!isFile
                || !RecognizedManifestNames.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                throw new OutputPathSecurityException();
            }

            ValidateRecognizedManifest(entry);
        }

        if (hasPendingMarker)
        {
            ValidateRecognizedPendingMarkerWithRetry(pendingPath);
        }

        return hasPendingMarker && entries.Length == 1 && entries[0] == pendingPath;
    }

    private void EnsurePrivateUnclaimedMetadataEntries(string pendingPath)
    {
        foreach (var entry in Directory.EnumerateFileSystemEntries(MetadataRoot))
        {
            var name = Path.GetFileName(entry);
            if (string.Equals(entry, pendingPath, pathComparison)
                || RecognizedManifestNames.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                EnsurePrivateMetadataFile(entry);
                continue;
            }

            if (!RecognizedEmptyMetadataDirectoryNames.Contains(name, StringComparer.Ordinal))
            {
                throw new OutputPathSecurityException();
            }

            ValidateDirectory(entry);
            EnsurePrivateMetadataDirectoryPermissions(entry);
        }
    }

    private void EnsurePrivateRecognizedManifestFiles()
    {
        foreach (var name in RecognizedManifestNames)
        {
            var path = GetContainedPath(MetadataRoot, name);
            if (!File.Exists(path))
            {
                continue;
            }

            if (Directory.Exists(path) || HasLinkTarget(new FileInfo(path)))
            {
                throw new OutputPathSecurityException();
            }

            EnsurePrivateMetadataFile(path);
        }
    }

    private static void ValidateRecognizedManifest(string path)
    {
        try
        {
            var info = new FileInfo(path);
            info.Refresh();
            if (!info.Exists
                || HasLinkTarget(info)
                || info.Length is < 2 or > MaximumRecognizedManifestBytes)
            {
                throw new OutputPathSecurityException();
            }

            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 4096,
                FileOptions.SequentialScan);
            using var document = JsonDocument.Parse(
                stream,
                new JsonDocumentOptions
                {
                    AllowTrailingCommas = false,
                    CommentHandling = JsonCommentHandling.Disallow,
                    MaxDepth = 32,
                });
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("entries", out var entries)
                || entries.ValueKind != JsonValueKind.Array
                || entries.GetArrayLength() > MaximumRecognizedManifestEntries)
            {
                throw new OutputPathSecurityException();
            }

            var paths = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in entries.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object
                    || !entry.TryGetProperty("relativePath", out var relativePathProperty)
                    || relativePathProperty.ValueKind != JsonValueKind.String
                    || !entry.TryGetProperty("sha256", out var sha256Property)
                    || sha256Property.ValueKind != JsonValueKind.String)
                {
                    throw new OutputPathSecurityException();
                }

                var relativePath = relativePathProperty.GetString();
                var sha256 = sha256Property.GetString();
                if (relativePath is null
                    || !relativePath.StartsWith("romfs/", StringComparison.OrdinalIgnoreCase)
                    || OutputMetadataNamespace.ContainsReservedSegment(relativePath)
                    || sha256 is null
                    || sha256.Length != 64
                    || sha256.Any(character => !Uri.IsHexDigit(character)))
                {
                    throw new OutputPathSecurityException();
                }

                var validatedPath = new RelativeOutputPath(relativePath);
                if (!paths.Add(validatedPath.CanonicalKey))
                {
                    throw new OutputPathSecurityException();
                }
            }
        }
        catch (Exception exception) when (exception is
            IOException or
            UnauthorizedAccessException or
            JsonException or
            ArgumentException or
            NotSupportedException or
            OverflowException)
        {
            throw new OutputPathSecurityException();
        }
    }

    private static void ValidateRecognizedPendingMarkerWithRetry(string pendingPath)
    {
        for (var attempt = 0; attempt < 40; attempt++)
        {
            try
            {
                _ = ValidateRecognizedPendingMarker(pendingPath, requireComplete: false);
                return;
            }
            catch (Exception exception) when (
                attempt < 39
                && exception is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(TimeSpan.FromMilliseconds(10));
            }
        }

        throw new OutputPathSecurityException();
    }

    private static void CleanupRecognizedPendingMarker(string pendingPath)
    {
        for (var attempt = 0; attempt < 40; attempt++)
        {
            try
            {
                ValidateRecognizedPendingMarker(pendingPath, requireComplete: false);
                File.Delete(pendingPath);
                return;
            }
            catch (Exception exception) when (
                attempt < 39
                && exception is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(TimeSpan.FromMilliseconds(10));
            }
        }

        throw new OutputPathSecurityException();
    }

    private void PublishMetadataMarker(string markerPath, string pendingPath)
    {
        for (var attempt = 0; attempt < 40; attempt++)
        {
            if (File.Exists(markerPath))
            {
                ValidateMetadataMarker(markerPath);
                if (File.Exists(pendingPath))
                {
                    CleanupRecognizedPendingMarker(pendingPath);
                }

                return;
            }

            try
            {
                if (File.Exists(pendingPath))
                {
                    var isComplete = ValidateRecognizedPendingMarker(pendingPath, requireComplete: false);
                    if (isComplete)
                    {
                        EnsurePrivateMetadataFile(pendingPath);
                        OutputFileSystemDurability.Move(pendingPath, markerPath, overwrite: false);
                        return;
                    }

                    File.Delete(pendingPath);
                }

                OutputDiagnosticJournal.Object(OutputDiagnosticObject.MarkerTemporaryFile);
                var streamOptions = new FileStreamOptions
                {
                    Mode = FileMode.CreateNew,
                    Access = FileAccess.ReadWrite,
                    Share = FileShare.None,
                    Options = FileOptions.WriteThrough,
                };
                using (var marker = OpenPrivateMetadataFile(pendingPath, streamOptions))
                {
                    marker.Write(MetadataMarkerContent);
                    marker.Flush(flushToDisk: true);
                }

                ValidateRecognizedPendingMarker(pendingPath, requireComplete: true);
                OutputFileSystemDurability.Move(pendingPath, markerPath, overwrite: false);
                return;
            }
            catch (Exception exception) when (
                attempt < 39
                && exception is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(TimeSpan.FromMilliseconds(10));
            }
        }

        throw new OutputPathSecurityException();
    }

    private static void ValidateMetadataMarker(string markerPath)
    {
        var markerInfo = new FileInfo(markerPath);
        markerInfo.Refresh();
        if (!markerInfo.Exists || HasLinkTarget(markerInfo) || markerInfo.Length != MetadataMarkerContent.Length)
        {
            throw new OutputPathSecurityException();
        }

        Span<byte> content = stackalloc byte[MetadataMarkerContent.Length];
        using var marker = new FileStream(
            markerPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: MetadataMarkerContent.Length,
            FileOptions.SequentialScan);
        marker.ReadExactly(content);
        markerInfo.Refresh();
        if (HasLinkTarget(markerInfo) || !content.SequenceEqual(MetadataMarkerContent))
        {
            throw new OutputPathSecurityException();
        }
    }

    private static bool ValidateRecognizedPendingMarker(string pendingPath, bool requireComplete)
    {
        var pending = new FileInfo(pendingPath);
        pending.Refresh();
        if (!pending.Exists
            || HasLinkTarget(pending)
            || pending.Length > MetadataMarkerContent.Length)
        {
            throw new OutputPathSecurityException();
        }

        var content = new byte[checked((int)pending.Length)];
        using (var stream = new FileStream(
                   pendingPath,
                   FileMode.Open,
                   FileAccess.Read,
                   FileShare.None,
                   bufferSize: MetadataMarkerContent.Length,
                   FileOptions.SequentialScan))
        {
            stream.ReadExactly(content);
        }

        var complete = content.Length == MetadataMarkerContent.Length;
        if (!content.AsSpan().SequenceEqual(MetadataMarkerContent.AsSpan(0, content.Length))
            || requireComplete && !complete)
        {
            throw new OutputPathSecurityException();
        }

        return complete;
    }

    private void ValidateDirectoryChain(string targetDirectory, string boundary, bool allowMissingBoundary = false)
    {
        EnsureContained(targetDirectory, boundary, allowRoot: true);
        if (allowMissingBoundary && !Directory.Exists(boundary))
            ValidateExistingAncestorChain(boundary, allowMissing: true);
        else
            ValidateDirectory(boundary);
        var relative = Path.GetRelativePath(boundary, targetDirectory);
        if (relative == ".")
        {
            return;
        }

        var segments = relative.Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length > OutputLimits.MaximumOutputPathDepth)
        {
            throw new OutputLimitExceededException("An output path exceeds the supported directory depth.");
        }

        var current = boundary;
        foreach (var segment in segments)
        {
            current = GetContainedPath(current, segment);
            if (!Directory.Exists(current))
            {
                if (File.Exists(current) || HasLinkTarget(new DirectoryInfo(current)))
                {
                    throw new OutputPathSecurityException();
                }

                return;
            }

            ValidateDirectory(current);
        }
    }

    private string GetContainedPath(string parent, string child)
    {
        var result = Path.GetFullPath(Path.Combine(parent, child));
        EnsureContained(result, parent, allowRoot: false);
        return result;
    }

    private void EnsureContained(string candidate, string boundary, bool allowRoot)
    {
        var fullCandidate = Path.GetFullPath(candidate);
        var fullBoundary = Path.TrimEndingDirectorySeparator(Path.GetFullPath(boundary));
        var relative = Path.GetRelativePath(fullBoundary, fullCandidate);
        if ((!allowRoot && relative == ".")
            || Path.IsPathRooted(relative)
            || relative == ".."
            || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new OutputPathSecurityException();
        }
    }

    private static void ValidateExistingAncestorChain(string path, bool allowMissing = false, bool createMissing = false)
    {
        var fullPath = Path.GetFullPath(path);
        var root = Path.GetPathRoot(fullPath);
        if (string.IsNullOrWhiteSpace(root))
        {
            throw new OutputPathSecurityException();
        }

        var current = Path.TrimEndingDirectorySeparator(root);
        if (current.Length == 0)
        {
            current = root;
        }

        ValidateDirectory(current);
        var relative = Path.GetRelativePath(root, fullPath);
        if (relative == ".")
        {
            return;
        }

        var segments = relative.Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries);
        foreach (var segment in segments)
        {
            current = Path.Combine(current, segment);
            if (!Directory.Exists(current))
            {
                if (File.Exists(current) || HasLinkTarget(new DirectoryInfo(current)))
                {
                    throw new OutputPathSecurityException();
                }

                if (createMissing)
                {
                    Directory.CreateDirectory(current);
                }
                else if (allowMissing)
                {
                    continue;
                }
            }
            ValidateDirectory(current);
        }
    }

    private void ValidatePortablePathIdentity(RelativeOutputPath path, bool parentsOnly = false)
    {
        var current = OutputRoot;
        var segments = path.Value.Split('/');
        var count = parentsOnly ? segments.Length - 1 : segments.Length;
        for (var index = 0; index < count; index++)
        {
            var segment = segments[index];
            if (!Directory.Exists(current))
            {
                return;
            }

            ValidatePortableChildIdentity(current, segment);
            current = Path.Combine(current, segment);
        }
    }

    private static IEnumerable<string> EnumeratePortableNames(string directory)
    {
        var inspected = 0;
        foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
        {
            if (inspected == OutputLimits.MaximumInventoryDirectories)
            {
                throw new OutputLimitExceededException(
                    "An output directory contains too many entries for portable path validation.");
            }

            inspected++;
            yield return Path.GetFileName(entry);
        }
    }

    private static void ValidatePortableChildIdentity(
        string directory,
        string expectedName,
        ILookup<string, string>? names = null)
    {
        var expectedKey = PortableNameKey(expectedName);
        var matches = 0;
        foreach (var name in names?[expectedKey] ?? EnumeratePortableNames(directory))
        {
            if (names is null && !string.Equals(PortableNameKey(name), expectedKey, StringComparison.Ordinal))
            {
                continue;
            }

            matches++;
            if (matches > 1 || !string.Equals(name, expectedName, StringComparison.Ordinal))
            {
                throw new OutputPathSecurityException();
            }
        }

        // On Windows, a DOS 8.3 alias can resolve to an existing child without
        // appearing as that name in directory enumeration. Treat any such
        // unenumerated-but-resolvable name as an alias and reject it.
        if (matches == 0)
        {
            var expectedPath = Path.Combine(directory, expectedName);
            var expectedEntry = new FileInfo(expectedPath);
            expectedEntry.Refresh();
            if (expectedEntry.Exists
                || Directory.Exists(expectedPath)
                || HasLinkTarget(expectedEntry))
            {
                throw new OutputPathSecurityException();
            }
        }
    }

    private static void ValidatePortableSiblingNames(string directory)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in EnumeratePortableNames(directory))
        {
            if (!seen.Add(PortableNameKey(name)))
            {
                throw new OutputPathSecurityException();
            }
        }
    }

    private static string PortableNameKey(string value)
    {
        try
        {
            return value.Normalize(NormalizationForm.FormC).ToUpperInvariant();
        }
        catch (ArgumentException)
        {
            throw new OutputPathSecurityException();
        }
    }

    private void EnsurePrivateMetadataDirectoryPermissions(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            EnsurePrivateWindowsDirectory(path);
        }
        else
        {
            File.SetUnixFileMode(path, PrivateDirectoryUnixMode);
        }
    }

    [SupportedOSPlatform("windows")]
    private static SecurityIdentifier GetCurrentWindowsUserSid()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return identity.User ?? throw new OutputMetadataSecurityException(OutputMetadataSecurityFailure.CurrentWindowsAccountUnavailable);
        }
        catch (Exception exception) when (IsAclFailure(exception))
        {
            throw new OutputMetadataSecurityException(OutputMetadataSecurityFailure.CurrentWindowsAccountUnavailable, exception);
        }
    }

    [SupportedOSPlatform("windows")]
    private void EnsurePrivateWindowsDirectory(string path)
    {
        if (portableMetadata) { ValidateDirectory(path); return; }
        try
        {
            var directory = new DirectoryInfo(path);
            var existing = directory.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
            var group = WindowsMetadataOwner.IsGroup(existing, currentUserSid!);
            if (HasPrivateWindowsRules(existing, currentUserSid!)) return;
            if (group && directory.EnumerateFileSystemInfos().Any())
                throw new OutputMetadataSecurityException(OutputMetadataSecurityFailure.PermissionsMismatch);
            var security = CreatePrivateWindowsDirectorySecurity(setOwner: false);
            directory.SetAccessControl(security);
            ValidatePrivateWindowsAcl(
                directory.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner),
                currentUserSid!, group ? existing.GetOwner(typeof(SecurityIdentifier)) : null);
        }
        catch (Exception exception) when (IsAclFailure(exception))
        {
            throw new OutputMetadataSecurityException(OutputMetadataSecurityFailure.DirectoryPermissionsUnavailable, exception);
        }
    }

    [SupportedOSPlatform("windows")]
    private void CreatePrivateWindowsDirectory(string path)
    {
        if (portableMetadata) { Directory.CreateDirectory(path); ValidateDirectory(path); return; }
        try
        {
            var directory = new DirectoryInfo(path);
            directory.Create(CreatePrivateWindowsDirectorySecurity(setOwner: true));
            ValidatePrivateWindowsAcl(
                directory.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner));
        }
        catch (Exception exception) when (IsAclFailure(exception))
        {
            throw new OutputMetadataSecurityException(OutputMetadataSecurityFailure.DirectoryCreationUnavailable, exception);
        }
    }

    [SupportedOSPlatform("windows")]
    private DirectorySecurity CreatePrivateWindowsDirectorySecurity(bool setOwner)
    {
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        if (setOwner)
        {
            security.SetOwner(currentUserSid!);
        }

        security.AddAccessRule(new FileSystemAccessRule(
            currentUserSid!,
            FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None,
            AccessControlType.Allow));
        return security;
    }

    [SupportedOSPlatform("windows")]
    public void ProtectReviewedWindowsOutput(string path, OutputFileState reviewed)
    {
        if (IsWorkingPath(path)) { workingPaths!.ProtectReviewedWindowsOutput(path, reviewed); return; }
        ValidateMetadataFile(path);
        using var input = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        ValidateMetadataFile(path);
        EnsurePrivateWindowsFile(path, input, reviewed: reviewed);
    }

    [SupportedOSPlatform("windows")]
    private void EnsurePrivateWindowsFile(string path, FileStream? opened = null,
        WindowsMetadataVerification? verification = null, OutputFileState? reviewed = null)
    {
        OutputDiagnosticJournal.Object(Path.GetFileName(path) == MetadataMarkerPendingName
            ? OutputDiagnosticObject.MarkerTemporaryFile : OutputDiagnosticObject.MetadataFile);
        if (portableMetadata) { ValidateMetadataFile(path); return; }
        try
        {
            var file = new FileInfo(path);
            var existing = opened?.GetAccessControl() ?? file.GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access);
            var group = WindowsMetadataOwner.IsGroup(existing, currentUserSid!);
            if (group && reviewed is not null)
            {
                // The transaction has moved an output into private storage and
                // checked its reviewed fingerprint. This includes nested editor
                // snapshots created with the elevated token's default owner.
                var directory = file.Directory!.Name;
                if (opened is null || opened.CanWrite || !reviewed.Exists || opened.Length != reviewed.LengthBytes
                    || directory is not ("capture" or "discard")
                    || !file.Name.EndsWith("." + directory + ".bin", StringComparison.Ordinal)
                    || !WindowsPendingMarker.HasSingleDataStream(opened.SafeFileHandle))
                    throw new OutputPathSecurityException();
            }
            else if (group)
            {
                // A marker contains a fixed string and a lock carries no instructions.
                // Never accept a pending file, an unverified journal or a claim on that basis.
                var name = file.Name;
                if (name == MetadataMarkerPendingName || !HasPrivateWindowsRules(existing, currentUserSid!))
                    throw new OutputMetadataSecurityException(OutputMetadataSecurityFailure.PermissionsMismatch);
                using var inspection = opened is null ? file.Open(FileMode.Open, FileAccess.Read, FileShare.Read) : null;
                var input = opened ?? inspection!;
                if (!WindowsPendingMarker.HasSingleDataStream(input.SafeFileHandle))
                    throw new OutputPathSecurityException();
                if (name == MetadataMarkerName || (name == "output.lock" && input.Length == 0)) return;
                if (opened is null && ManifestsToPreserve is not null
                    && RecognizedManifestNames.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    ValidateRecognizedManifest(path);
                    ManifestsToPreserve.Add(path);
                    return;
                }
                if (verification is null || !verification.Verify(path, input))
                    throw new OutputMetadataSecurityException(OutputMetadataSecurityFailure.UnverifiedGroupMetadata);
                return;
            }
            if (HasPrivateWindowsRules(existing, currentUserSid!)) return;
            var security = CreatePrivateWindowsFileSecurity(currentUserSid!);
            try { file.SetAccessControl(security); }
            catch (UnauthorizedAccessException) when (group && reviewed is not null)
            {
                // A normal launch may have permission to replace an earlier admin
                // output but not to change its ACL. Keep a private rollback copy.
                ReplaceReviewedWindowsOutput(path, opened!, reviewed);
                return;
            }
            ValidatePrivateWindowsAcl(
                opened?.GetAccessControl() ?? file.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner),
                currentUserSid!, group ? existing.GetOwner(typeof(SecurityIdentifier)) : null);
        }
        catch (Exception exception) when (IsAclFailure(exception))
        {
            throw new OutputMetadataSecurityException(OutputMetadataSecurityFailure.FilePermissionsUnavailable, exception);
        }
    }

    [SupportedOSPlatform("windows")]
    private void ReplaceReviewedWindowsOutput(string path, FileStream input, OutputFileState reviewed)
    {
        var temporary = Path.Combine(Path.GetDirectoryName(path)!, Guid.NewGuid().ToString("N") + ".tmp");
        var output = OpenPrivateMetadataFile(temporary, new FileStreamOptions
            { Mode = FileMode.CreateNew, Access = FileAccess.ReadWrite, Share = FileShare.None });
        try
        {
            using (output)
            {
                input.CopyTo(output);
                output.Flush(true);
                output.Position = 0;
                if (output.Length != reviewed.LengthBytes
                    || Convert.ToHexStringLower(SHA256.HashData(output)) != reviewed.Sha256
                    || !WindowsPendingMarker.HasSingleDataStream(input.SafeFileHandle))
                    throw new OutputPathSecurityException();
            }
            // Windows requires the destination handle to be closed for replacement.
            // Both names are confined to the same private transaction directory.
            ValidateMetadataFile(temporary);
            ValidateMetadataFile(path);
            input.Dispose();
            OutputFileSystemDurability.Move(temporary, path, overwrite: true);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }

    [SupportedOSPlatform("windows")]
    private static FileSecurity CreatePrivateWindowsFileSecurity(SecurityIdentifier user)
    {
        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(
            user,
            FileSystemRights.FullControl,
            AccessControlType.Allow));
        return security;
    }

    [SupportedOSPlatform("windows")]
    private static void ValidateCurrentWindowsOwner(FileSystemSecurity security, SecurityIdentifier currentUserSid)
    {
        var owner = security.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
        OutputDiagnosticJournal.ObserveOwner(owner, currentUserSid);
        if (owner != currentUserSid)
        {
            throw new OutputMetadataSecurityException(OutputMetadataSecurityFailure.OwnerMismatch);
        }
    }

    [SupportedOSPlatform("windows")]
    private void ValidatePrivateWindowsAcl(FileSystemSecurity security) =>
        ValidatePrivateWindowsAcl(security, currentUserSid!);

    [SupportedOSPlatform("windows")]
    internal static void ValidatePrivateWindowsAcl(FileSystemSecurity security, SecurityIdentifier currentUserSid,
        IdentityReference? expectedOwner = null)
    {
        var owner = security.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
        if (owner != (expectedOwner ?? currentUserSid))
            throw new OutputMetadataSecurityException(OutputMetadataSecurityFailure.OwnerMismatch);
        if (!HasPrivateWindowsRules(security, currentUserSid))
            throw new OutputMetadataSecurityException(OutputMetadataSecurityFailure.PermissionsMismatch);
    }

    [SupportedOSPlatform("windows")]
    private static bool HasPrivateWindowsRules(FileSystemSecurity security, SecurityIdentifier currentUserSid)
    {
        var owner = security.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
        var rules = security.GetAccessRules(
                includeExplicit: true,
                includeInherited: true,
                typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .ToArray();
        OutputDiagnosticJournal.ObserveOwner(owner, currentUserSid, security.AreAccessRulesProtected, rules.Length);
        return security.AreAccessRulesProtected && rules.Length == 1
            && rules[0].IdentityReference == currentUserSid
            && rules[0].AccessControlType == AccessControlType.Allow
            && rules[0].PropagationFlags == PropagationFlags.None
            && rules[0].InheritanceFlags == (security is DirectorySecurity
                ? InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit : InheritanceFlags.None)
            && rules[0].FileSystemRights == FileSystemRights.FullControl;
    }

    private static bool IsAclFailure(Exception exception)
    {
        return exception is
            IOException or
            UnauthorizedAccessException or
            System.Security.SecurityException or
            PlatformNotSupportedException or
            NotSupportedException or
            InvalidOperationException or
            ArgumentException or
            IdentityNotMappedException or
            PrivilegeNotHeldException;
    }

    private static void ValidateDirectory(string path)
    {
        var directory = new DirectoryInfo(path);
        directory.Refresh();
        if (!directory.Exists
            || HasLinkTarget(directory))
        {
            throw new OutputPathSecurityException();
        }
    }

    private static void ValidateFileDestination(string path)
    {
        var file = new FileInfo(path);
        file.Refresh();
        if (HasLinkTarget(file) || Directory.Exists(path))
        {
            throw new OutputPathSecurityException();
        }
    }

    private static bool HasLinkTarget(FileSystemInfo entry)
    {
        try
        {
            // Cloud Files placeholders are reparse entries without a link target.
            // Symbolic links and junctions expose a target and remain forbidden.
            return FileSystemPathBoundary.HasLinkTarget(entry);
        }
        catch (Exception exception) when (exception is
            IOException or
            UnauthorizedAccessException or
            System.Security.SecurityException or
            ArgumentException or
            NotSupportedException)
        {
            throw new OutputPathSecurityException();
        }
    }
}
