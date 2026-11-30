// SPDX-License-Identifier: GPL-3.0-only

using System.Reflection;
using System.Security;
using System.Security.Cryptography;
using KM.Api.RuntimeSettings;
using KM.Core.Concurrency;
using KM.Core.Output;
using KM.Core.Projects;
using KM.Core.RuntimeSettings;
using KM.Core.Semantics;
using KM.SV.RuntimeSettings;
using KM.SwSh.RuntimeSettings;
using KM.ZA.RuntimeSettings;

namespace KM.Tools.Application;

/// <summary>
/// Builds an authorized native-menu package from the selected project's exact
/// Base files and, when present, a compatible reviewed standalone executable.
/// Retail executable and menu assets are always read from the user's project;
/// the only embedded binary is KM's independently authored guest runtime.
/// </summary>
public sealed partial class NativeGameplayMenuBundleProvider : IInGameSettingsBundleProvider
{
    private const int MaximumMainBytes = 128 * 1024 * 1024;
    private const int MaximumNpdmBytes = 4 * 1024 * 1024;
    private const int MaximumRuntimeBytes = 8 * 1024 * 1024;
    private const long MaximumPreparationWorkerBytes = 768L * 1024L * 1024L;
    private const string RuntimeResourceName =
        "KM.Tools.Resources.km-native-settings.nso";

    private static readonly Lazy<byte[]> Runtime = new(
        LoadEmbeddedRuntime,
        LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly BoundedConcurrencyPolicy PreparationPolicy = new(
        "native-gameplay-menu-source-preparation",
        BoundedWorkloadKind.Decode,
        MaximumPreparationWorkerBytes,
        maximumDegreeOfParallelism: 3,
        memoryBudgetDivisor: 2,
        degreeOfParallelismWhenMemoryUnknown: 1);

    public Task<InGameSettingsBundleResolution> ResolveAsync(
        ProjectPaths paths,
        ProjectGame game,
        CancellationToken cancellationToken = default) =>
        ResolveAsync(
            paths,
            game,
            InGameSettingsInstallationTargetDto.Atmosphere,
            cancellationToken);

    public Task<InGameSettingsBundleResolution> ResolveAsync(
        ProjectPaths paths,
        ProjectGame game,
        InGameSettingsInstallationTargetDto installationTarget,
        CancellationToken cancellationToken = default) =>
        ResolveAsync(paths, game, installationTarget, false, cancellationToken);

    public Task<InGameSettingsBundleResolution> ResolveAsync(
        ProjectPaths paths, ProjectGame game,
        InGameSettingsInstallationTargetDto installationTarget, bool installToEmulatorRoot,
        CancellationToken cancellationToken = default) =>
        ResolveCoreAsync(paths, game, installationTarget, installToEmulatorRoot, null, cancellationToken, SwShNativeMenuFeatures.Gameplay, null, null, false);

    internal Task<InGameSettingsBundleResolution> ResolveSharedAsync(
        ProjectPaths paths, ProjectGame game, IReadOnlyDictionary<string, byte[]?> normalizedSources,
        CancellationToken cancellationToken, SwShNativeMenuFeatures features = SwShNativeMenuFeatures.All,
        IDictionary<string, byte[]>? verifiedRomFsBases = null, string? preferredRomFsPrefix = null, bool trinityBypass = false) =>
        ResolveCoreAsync(paths, game, InGameSettingsInstallationTargetDto.Atmosphere, false,
            normalizedSources, cancellationToken, features, verifiedRomFsBases, preferredRomFsPrefix, trinityBypass);

    private Task<InGameSettingsBundleResolution> ResolveCoreAsync(
        ProjectPaths paths, ProjectGame game,
        InGameSettingsInstallationTargetDto installationTarget, bool installToEmulatorRoot,
        IReadOnlyDictionary<string, byte[]?>? normalizedSources, CancellationToken cancellationToken,
        SwShNativeMenuFeatures features, IDictionary<string, byte[]>? verifiedRomFsBases, string? preferredRomFsPrefix,
        bool trinityBypass)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (!Enum.IsDefined(installationTarget))
        {
            throw new ArgumentOutOfRangeException(
                nameof(installationTarget),
                installationTarget,
                null);
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (paths.SelectedGame != game)
        {
            return Task.FromResult(Unavailable(
                "The selected project game changed while the native menu package was being prepared."));
        }

        IReadOnlyList<OutputReadDependency>? sourceDependencies = null;
        var usesComposedMain = false;
        var usesComposedMainNpdm = false;
        var requiresOwnedMainSource = false;
        var requiresOwnedMainNpdmSource = false;
        var reviewingOutputSources = false;
        try
        {
            // Fail before scanning or transforming user sources when the KM-owned
            // runtime was not embedded correctly in this application build.
            var runtime = Runtime.Value;
            if (runtime.Length is 0 or > MaximumRuntimeBytes)
            {
                throw new InvalidDataException(
                    "The embedded native gameplay runtime is invalid.");
            }

            var prepared = BoundedParallel.MapOrdered<object>(
                3,
                PreparationPolicy,
                (index, token) => index switch
                {
                    0 => ReadBaseExeFsFile(
                        paths.BaseExeFsPath,
                        "main",
                        MaximumMainBytes,
                        token),
                    1 => ReadBaseExeFsFile(
                        paths.BaseExeFsPath,
                        "main.npdm",
                        MaximumNpdmBytes,
                        token),
                    2 => BuildRomFsComponents(paths, game, token, normalizedSources, features, verifiedRomFsBases, preferredRomFsPrefix),
                    _ => throw new ArgumentOutOfRangeException(nameof(index)),
                },
                cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            var mainSource = (ReviewedBaseSource)prepared[0];
            var npdmSource = (ReviewedBaseSource)prepared[1];
            var preparedRomFs = (PreparedRomFs)prepared[2];
            var main = mainSource.Bytes;
            var npdm = npdmSource.Bytes;
            var romFs = preparedRomFs.Components;
            var externalSourceDependencies = new[]
                {
                    mainSource.Dependency,
                    npdmSource.Dependency,
                }
                .Concat(preparedRomFs.Dependencies)
                .OrderBy(
                    dependency => dependency.AbsolutePath,
                    OperatingSystem.IsWindows()
                        ? StringComparer.OrdinalIgnoreCase
                        : StringComparer.Ordinal)
                .ToArray();

            reviewingOutputSources = true;
            var reviewedSources = BoundedParallel.MapOrdered<ReviewedOutputSource>(
                3,
                PreparationPolicy,
                (index, token) => index switch
                {
                    0 => ReviewOutputExeFsFile(
                        paths.OutputRootPath,
                        "main",
                        MaximumMainBytes,
                        token),
                    1 => ReviewOutputExeFsFile(
                        paths.OutputRootPath,
                        "main.npdm",
                        MaximumNpdmBytes,
                        token),
                    2 => ReviewOutputExeFsFile(
                        paths.OutputRootPath,
                        trinityBypass ? "subsdk8" : NativeGameplayMenuBundleFactory.RuntimeComponentName,
                        MaximumRuntimeBytes,
                        token),
                    _ => throw new ArgumentOutOfRangeException(nameof(index)),
                },
                cancellationToken);
            reviewingOutputSources = false;
            var outputMain = reviewedSources[0];
            var outputNpdm = reviewedSources[1];
            var outputRuntimeSlot = reviewedSources[2];
            sourceDependencies = reviewedSources
                .Select(source => new OutputReadDependency(source.Path, source.State))
                .Concat(preparedRomFs.OutputDependencies)
                .ToArray();
            outputMain = Normalize(outputMain);
            outputNpdm = Normalize(outputNpdm);
            outputRuntimeSlot = Normalize(outputRuntimeSlot);
            usesComposedMain = outputMain.Exists;
            usesComposedMainNpdm = !trinityBypass && outputNpdm.Exists;
            requiresOwnedMainSource = outputMain.Exists
                && !outputMain.Bytes.AsSpan().SequenceEqual(main);
            requiresOwnedMainNpdmSource = usesComposedMainNpdm
                && !outputNpdm.Bytes.AsSpan().SequenceEqual(npdm);
            if (outputRuntimeSlot.Exists)
            {
                return Task.FromResult(Unavailable(
                    $"The output already uses {outputRuntimeSlot.Path.Value}, which Gameplay Settings needs for this output mode.",
                    sourceDependencies,
                    usesComposedMain,
                    usesComposedMainNpdm,
                    requiresOwnedMainSource,
                    requiresOwnedMainNpdmSource));
            }

            var executableSourceMain = outputMain.Exists ? outputMain.Bytes : main;
            // Trinity Bypass supplies the process metadata and uses subsdk9 itself.
            var executableSourceNpdm = usesComposedMainNpdm ? outputNpdm.Bytes : npdm;
            var semanticallyVerifiedMainSource = requiresOwnedMainSource
                && IsSemanticallyVerifiedOutput(main, outputMain.Bytes, game);
            if (!semanticallyVerifiedMainSource && requiresOwnedMainSource
                && game is ProjectGame.Sword or ProjectGame.Shield
                && TryVerifyAdventureComposition(paths, game, main, outputMain.Bytes, cancellationToken) is { } proof)
            {
                semanticallyVerifiedMainSource = true;
                sourceDependencies = [.. sourceDependencies, proof.OutputDependency];
                externalSourceDependencies = [.. externalSourceDependencies, proof.BaseDependency];
            }

            if (normalizedSources is not null && game is (ProjectGame.Scarlet or ProjectGame.Violet))
                runtime = NativeGameplayMenuBundleFactory.ConfigureStandaloneScarletVioletOutput(runtime);

            var entry = NativeGameplayMenuBundleFactory.CreateEntry(
                game,
                main,
                npdm,
                executableSourceMain,
                executableSourceNpdm,
                runtime,
                romFs,
                installationTarget, installToEmulatorRoot, features);
            return Task.FromResult(new InGameSettingsBundleResolution(
                InGameSettingsBundleCatalog.Create([entry]),
                GameplaySettingsBundleAuthority.AllowOnly([entry.AuthorityKey]),
                UnavailableDetail: null,
                sourceDependencies,
                usesComposedMain,
                usesComposedMainNpdm,
                requiresOwnedMainSource,
                requiresOwnedMainNpdmSource,
                AttemptedSourcePath: null,
                SemanticallyVerifiedMainSource: semanticallyVerifiedMainSource,
                ExternalSourceDependencies: externalSourceDependencies));

            ReviewedOutputSource Normalize(ReviewedOutputSource source) =>
                normalizedSources is not null && normalizedSources.TryGetValue(source.Path.Value, out var bytes)
                    ? source with { Exists = bytes is not null, Bytes = bytes ?? [] }
                    : source;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (BoundedConcurrencyResourceException)
        {
            return Task.FromResult(Unavailable(
                "There is not enough working memory to prepare this package. Close other active editors and refresh the package status."));
        }
        catch (Exception exception) when (IsExpectedUnavailable(exception))
        {
            var attemptedSourcePath = reviewingOutputSources
                ? GetAttemptedOutputSourcePath(exception)
                : null;
            return Task.FromResult(Unavailable(
                exception is NativeGameplayMenuSourceLayoutException
                    ? exception.Message
                    : exception is InvalidDataException
                    && exception.Message.StartsWith("Camera Control requires ", StringComparison.Ordinal)
                    ? exception.Message
                    : usesComposedMain || usesComposedMainNpdm
                    ? "The standalone ExeFS is not compatible with the native gameplay menu's verified executable regions. KM preserved it and changed no project file."
                    : "Native in-game controls require the exact supported Base ExeFS and Base RomFS files for this game version. No project file was changed.",
                sourceDependencies,
                usesComposedMain,
                usesComposedMainNpdm,
                requiresOwnedMainSource,
                requiresOwnedMainNpdmSource,
                attemptedSourcePath,
                sourceLayoutRejected: exception is NativeGameplayMenuSourceLayoutException));
        }
    }

    private static bool IsSemanticallyVerifiedOutput(
        ReadOnlySpan<byte> retailMain,
        ReadOnlySpan<byte> candidateMain,
        ProjectGame game)
    {
        return game switch
        {
            ProjectGame.Sword or ProjectGame.Shield =>
                SwShKnownExecutableCompositionVerifier.IsCompatibleRegisteredOutput(
                    retailMain,
                    candidateMain,
                    game),
            ProjectGame.Scarlet or ProjectGame.Violet =>
                SvKnownExecutableCompositionVerifier.IsCompatibleRegisteredOutput(
                    retailMain,
                    candidateMain,
                    game),
            ProjectGame.ZA =>
                ZaKnownExecutableCompositionVerifier.IsCompatibleRegisteredOutput(
                    retailMain,
                    candidateMain,
                    game),
            _ => false,
        };
    }

    private static PreparedRomFs BuildRomFsComponents(
        ProjectPaths paths,
        ProjectGame game,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, byte[]?>? normalizedSources = null,
        SwShNativeMenuFeatures features = SwShNativeMenuFeatures.All,
        IDictionary<string, byte[]>? verifiedRomFsBases = null, string? preferredRomFsPrefix = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var current = new NativeGameplayMenuRomFsSources(paths, cancellationToken, normalizedSources, preferredRomFsPrefix);
        byte[] ResolveScarletViolet(string path, byte[] original)
        {
            if (verifiedRomFsBases is not null) verifiedRomFsBases[path] = original;
            return current.Resolve(path, original);
        }
        var components = game switch
        {
            ProjectGame.Scarlet or ProjectGame.Violet =>
                SvNativeGameplayMenuRomFsMaterializer.Build(paths, cancellationToken, ResolveScarletViolet),
            ProjectGame.Sword or ProjectGame.Shield when
                !string.IsNullOrWhiteSpace(paths.BaseRomFsPath) =>
                SwShNativeGameplayMenuRomFsMaterializer.Build(
                    game,
                    paths.BaseRomFsPath,
                    cancellationToken, current.Resolve, features),
            ProjectGame.ZA =>
                ZaNativeGameplayMenuRomFsMaterializer.Build(paths, cancellationToken, current.Resolve),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        var dependencies = ReviewRomFsDependencies(
            paths,
            game,
            components.Keys,
            cancellationToken);
        return new PreparedRomFs(components, dependencies, current.Dependencies);
    }

    private static IReadOnlyList<InGameSettingsExternalSourceDependency>
        ReviewRomFsDependencies(
            ProjectPaths paths,
            ProjectGame game,
            IEnumerable<string> componentPaths,
            CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(paths.BaseRomFsPath)
            || !Path.IsPathFullyQualified(paths.BaseRomFsPath))
        {
            throw new DirectoryNotFoundException(
                "The selected project has no valid Base RomFS folder.");
        }

        var root = Path.TrimEndingDirectorySeparator(
            Path.GetFullPath(paths.BaseRomFsPath));
        var rootInfo = new DirectoryInfo(root);
        rootInfo.Refresh();
        if (!rootInfo.Exists
            || !string.IsNullOrEmpty(rootInfo.LinkTarget)
            || !rootInfo.Attributes.HasFlag(FileAttributes.Directory))
        {
            throw new IOException("The Base RomFS folder is not a safe regular directory.");
        }

        var virtualPaths = componentPaths
            .Where(path => path.StartsWith("romfs/", StringComparison.Ordinal))
            .Select(path => path["romfs/".Length..])
            .Where(path => game != ProjectGame.ZA
                || !string.Equals(path, "arc/data.trpfd", StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);
        if (game == ProjectGame.ZA)
        {
            virtualPaths.Add(ZaNativeGameplayMenuRomFsMaterializer.GameSettingsUiPath["romfs/".Length..]);
        }

        var pathComparer = OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;
        var reviewed = new Dictionary<string, InGameSettingsExternalSourceDependency>(pathComparer);
        var requiresPackedArchive = false;
        foreach (var virtualPath in virtualPaths.OrderBy(path => path, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var loosePath = game is ProjectGame.Sword or ProjectGame.Shield
                ? ResolveDirectLooseSource(root, virtualPath)
                : TryResolveLooseSource(root, virtualPath);
            if (loosePath is null)
            {
                requiresPackedArchive = true;
                continue;
            }

            reviewed.TryAdd(
                loosePath,
                ReviewExternalSource(
                    root,
                    loosePath,
                    GameplayBundleArchive.MaximumEntryBytes,
                    hashContents: true,
                    cancellationToken));
        }

        if (game is ProjectGame.Sword or ProjectGame.Shield)
        {
            if (requiresPackedArchive)
            {
                throw new FileNotFoundException(
                    "A required Sword/Shield Base RomFS source is missing.");
            }
        }
        else if (requiresPackedArchive || game == ProjectGame.ZA)
        {
            var descriptorPath = ResolveRequiredLooseSource(root, "arc/data.trpfd");
            reviewed.TryAdd(
                descriptorPath,
                ReviewExternalSource(
                    root,
                    descriptorPath,
                    64 * 1024 * 1024,
                    hashContents: true,
                    cancellationToken));
            if (requiresPackedArchive)
            {
                var packPath = ResolveRequiredLooseSource(root, "arc/data.trpfs");
                reviewed.TryAdd(
                    packPath,
                    ReviewExternalSource(
                        root,
                        packPath,
                        OutputLimits.MaximumFingerprintFileBytes,
                        hashContents: false,
                        cancellationToken));
            }
        }

        return reviewed.Values
            .OrderBy(dependency => dependency.AbsolutePath, pathComparer)
            .ToArray();
    }

    private static string? ResolveDirectLooseSource(string root, string virtualPath)
    {
        var path = Path.GetFullPath(Path.Combine(
            root,
            virtualPath.Replace('/', Path.DirectorySeparatorChar)));
        EnsureContained(root, path);
        return File.Exists(path) ? path : null;
    }

    private static string? TryResolveLooseSource(string root, string virtualPath)
    {
        var platformPath = virtualPath.Replace('/', Path.DirectorySeparatorChar);
        foreach (var candidate in new[]
                 {
                     Path.GetFullPath(Path.Combine(root, platformPath)),
                     Path.GetFullPath(Path.Combine(root, "romfs", platformPath)),
                 })
        {
            EnsureContained(root, candidate);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }
        return null;
    }

    private static string ResolveRequiredLooseSource(string root, string virtualPath) =>
        TryResolveLooseSource(root, virtualPath)
        ?? throw new FileNotFoundException("A required packed Base RomFS source is missing.");

    private static InGameSettingsExternalSourceDependency ReviewExternalSource(
        string root,
        string path,
        long maximumBytes,
        bool hashContents,
        CancellationToken cancellationToken)
    {
        EnsureContained(root, path);
        EnsureSafeBaseSourceChain(root, path);
        var file = new FileInfo(path);
        file.Refresh();
        if (!file.Exists
            || !string.IsNullOrEmpty(file.LinkTarget)
            || file.Attributes.HasFlag(FileAttributes.Directory)
            || file.Length <= 0
            || file.Length > maximumBytes)
        {
            throw new IOException("A required Base RomFS source is missing or invalid.");
        }

        var expectedLength = file.Length;
        string? sha256 = null;
        if (hashContents)
        {
            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 128 * 1024,
                FileOptions.SequentialScan);
            if (stream.Length != expectedLength || stream.Length > maximumBytes)
            {
                throw new IOException("A Base RomFS source changed while it was reviewed.");
            }
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[128 * 1024];
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var read = stream.Read(buffer);
                if (read == 0)
                {
                    break;
                }
                hash.AppendData(buffer, 0, read);
            }
            sha256 = Convert.ToHexStringLower(hash.GetHashAndReset());
        }

        EnsureSafeBaseSourceChain(root, path);
        file.Refresh();
        if (!file.Exists
            || !string.IsNullOrEmpty(file.LinkTarget)
            || file.Length != expectedLength)
        {
            throw new IOException("A Base RomFS source changed while it was reviewed.");
        }
        return new InGameSettingsExternalSourceDependency(
            path,
            expectedLength,
            sha256,
            maximumBytes);
    }

    private static void EnsureSafeBaseSourceChain(string root, string path)
    {
        var relative = Path.GetRelativePath(root, path);
        var current = root;
        foreach (var segment in relative.Split(
                     [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                     StringSplitOptions.RemoveEmptyEntries).SkipLast(1))
        {
            current = Path.Combine(current, segment);
            var directory = new DirectoryInfo(current);
            directory.Refresh();
            if (!directory.Exists || !string.IsNullOrEmpty(directory.LinkTarget))
            {
                throw new IOException("A Base RomFS source traverses a linked directory.");
            }
        }
    }

    private static ReviewedBaseSource ReadBaseExeFsFile(
        string? baseExeFsRoot,
        string fileName,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(baseExeFsRoot)
            || !Path.IsPathFullyQualified(baseExeFsRoot))
        {
            throw new DirectoryNotFoundException(
                "The selected project has no valid Base ExeFS folder.");
        }

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(baseExeFsRoot));
        var rootInfo = new DirectoryInfo(root);
        rootInfo.Refresh();
        if (!rootInfo.Exists
            || !string.IsNullOrEmpty(rootInfo.LinkTarget)
            || !rootInfo.Attributes.HasFlag(FileAttributes.Directory))
        {
            throw new IOException("The Base ExeFS folder is not a safe regular directory.");
        }

        var path = Path.GetFullPath(Path.Combine(root, fileName));
        var relative = Path.GetRelativePath(root, path);
        if (Path.IsPathRooted(relative)
            || relative == ".."
            || relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
            || relative.StartsWith($"..{Path.AltDirectorySeparatorChar}", StringComparison.Ordinal))
        {
            throw new IOException("A Base ExeFS source escapes its configured folder.");
        }

        var info = new FileInfo(path);
        info.Refresh();
        if (!info.Exists
            || !string.IsNullOrEmpty(info.LinkTarget)
            || info.Attributes.HasFlag(FileAttributes.Directory)
            || info.Length <= 0
            || info.Length > maximumBytes)
        {
            throw new IOException("A required Base ExeFS source is missing or invalid.");
        }

        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 64 * 1024,
            FileOptions.SequentialScan);
        var expectedLength = stream.Length;
        if (expectedLength <= 0 || expectedLength > maximumBytes)
        {
            throw new IOException("A required Base ExeFS source has an invalid size.");
        }

        var bytes = new byte[checked((int)expectedLength)];
        var offset = 0;
        while (offset < bytes.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var read = stream.Read(bytes.AsSpan(offset));
            if (read == 0)
            {
                throw new EndOfStreamException(
                    "A required Base ExeFS source ended before its reviewed size.");
            }

            offset += read;
        }
        info.Refresh();
        if (!info.Exists
            || !string.IsNullOrEmpty(info.LinkTarget)
            || info.Length != expectedLength)
        {
            throw new IOException("A Base ExeFS source changed while it was being read.");
        }

        return new ReviewedBaseSource(
            bytes,
            new InGameSettingsExternalSourceDependency(
                path,
                bytes.LongLength,
                Convert.ToHexStringLower(SHA256.HashData(bytes)),
                maximumBytes));
    }

    private static ReviewedOutputSource ReviewOutputExeFsFile(
        string? outputRoot,
        string fileName,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        var relativePath = new RelativeOutputPath($"exefs/{fileName}");
        if (string.IsNullOrWhiteSpace(outputRoot)
            || !Path.IsPathFullyQualified(outputRoot))
        {
            throw new DirectoryNotFoundException(
                "The selected project has no valid Output Root folder.");
        }

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(outputRoot));
        var rootInfo = new DirectoryInfo(root);
        rootInfo.Refresh();
        if (!rootInfo.Exists)
        {
            if (!string.IsNullOrEmpty(rootInfo.LinkTarget)
                || File.Exists(root))
            {
                throw new IOException("The Output Root path is not a safe regular directory.");
            }

            return ReviewedOutputSource.Missing(relativePath);
        }
        if (!string.IsNullOrEmpty(rootInfo.LinkTarget)
            || !rootInfo.Attributes.HasFlag(FileAttributes.Directory))
        {
            throw new IOException("The Output Root folder is not a safe regular directory.");
        }

        var exefsPath = Path.GetFullPath(Path.Combine(root, "exefs"));
        EnsureContained(root, exefsPath);
        var exefsDirectory = new DirectoryInfo(exefsPath);
        exefsDirectory.Refresh();
        if (!exefsDirectory.Exists)
        {
            var fileOccupant = new FileInfo(exefsPath);
            fileOccupant.Refresh();
            if (!string.IsNullOrEmpty(exefsDirectory.LinkTarget)
                || !string.IsNullOrEmpty(fileOccupant.LinkTarget)
                || fileOccupant.Exists)
            {
                throw new IOException("The Output Root exefs path is occupied or linked.");
            }

            return ReviewedOutputSource.Missing(relativePath);
        }
        if (!string.IsNullOrEmpty(exefsDirectory.LinkTarget)
            || !exefsDirectory.Attributes.HasFlag(FileAttributes.Directory))
        {
            throw new IOException("The Output Root exefs folder is not a safe regular directory.");
        }

        var path = Path.GetFullPath(Path.Combine(exefsPath, fileName));
        EnsureContained(root, path);
        var file = new FileInfo(path);
        var directory = new DirectoryInfo(path);
        file.Refresh();
        directory.Refresh();
        if (!string.IsNullOrEmpty(file.LinkTarget)
            || !string.IsNullOrEmpty(directory.LinkTarget)
            || directory.Exists)
        {
            throw new IOException("A standalone ExeFS source is occupied, linked, or ambiguous.");
        }
        if (!file.Exists)
        {
            return ReviewedOutputSource.Missing(relativePath);
        }
        if (file.Attributes.HasFlag(FileAttributes.Directory)
            || file.Length <= 0
            || file.Length > maximumBytes)
        {
            throw new IOException("A standalone ExeFS source is not a safe bounded regular file.");
        }

        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 64 * 1024,
            FileOptions.SequentialScan);
        var expectedLength = stream.Length;
        if (expectedLength <= 0 || expectedLength > maximumBytes)
        {
            throw new IOException("A standalone ExeFS source has an invalid size.");
        }

        var bytes = new byte[checked((int)expectedLength)];
        var offset = 0;
        while (offset < bytes.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var read = stream.Read(bytes.AsSpan(offset));
            if (read == 0)
            {
                throw new EndOfStreamException(
                    "A standalone ExeFS source ended before its reviewed size.");
            }

            offset += read;
        }

        file.Refresh();
        directory.Refresh();
        if (!file.Exists
            || !string.IsNullOrEmpty(file.LinkTarget)
            || !string.IsNullOrEmpty(directory.LinkTarget)
            || directory.Exists
            || file.Length != expectedLength)
        {
            throw new IOException("A standalone ExeFS source changed while it was read.");
        }

        var state = OutputFileState.Existing(
            Convert.ToHexStringLower(SHA256.HashData(bytes)),
            bytes.LongLength);
        return new ReviewedOutputSource(relativePath, true, bytes, state);
    }

    private static void EnsureContained(string root, string path)
    {
        var relative = Path.GetRelativePath(root, path);
        if (Path.IsPathRooted(relative)
            || relative == ".."
            || relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
            || relative.StartsWith($"..{Path.AltDirectorySeparatorChar}", StringComparison.Ordinal))
        {
            throw new IOException("A standalone ExeFS source escapes the selected Output Root.");
        }
    }

    private static byte[] LoadEmbeddedRuntime()
    {
        var assembly = typeof(NativeGameplayMenuBundleProvider).Assembly;
        using var stream = assembly.GetManifestResourceStream(RuntimeResourceName)
            ?? throw new InvalidDataException(
                "The native gameplay runtime resource is missing.");
        if (!stream.CanRead || stream.Length is <= 0 or > MaximumRuntimeBytes)
        {
            throw new InvalidDataException(
                "The native gameplay runtime resource has an invalid size.");
        }

        var bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1)
        {
            throw new InvalidDataException(
                "The native gameplay runtime resource changed while it was read.");
        }
        return bytes;
    }

    private static InGameSettingsBundleResolution Unavailable(
        string detail,
        IReadOnlyList<OutputReadDependency>? sourceDependencies = null,
        bool usesComposedMain = false,
        bool usesComposedMainNpdm = false,
        bool requiresOwnedMainSource = false,
        bool requiresOwnedMainNpdmSource = false,
        RelativeOutputPath? attemptedSourcePath = null,
        bool sourceLayoutRejected = false) => new(
            InGameSettingsBundleCatalog.Empty,
            GameplaySettingsBundleAuthority.DenyAll,
            detail,
            sourceDependencies,
            usesComposedMain,
            usesComposedMainNpdm,
            requiresOwnedMainSource,
            requiresOwnedMainNpdmSource,
            attemptedSourcePath,
            SourceLayoutRejected: sourceLayoutRejected);

    private static RelativeOutputPath? GetAttemptedOutputSourcePath(Exception exception)
    {
        var bounded = exception as BoundedWorkItemException;
        if (bounded is null
            && exception is AggregateException aggregate)
        {
            bounded = aggregate.Flatten().InnerExceptions
                .OfType<BoundedWorkItemException>()
                .OrderBy(failure => failure.ItemIndex)
                .FirstOrDefault();
        }

        return bounded?.ItemIndex switch
        {
            0 => new RelativeOutputPath("exefs/main"),
            1 => new RelativeOutputPath("exefs/main.npdm"),
            2 => new RelativeOutputPath(
                $"exefs/{NativeGameplayMenuBundleFactory.RuntimeComponentName}"),
            _ => null,
        };
    }

    private static bool IsExpectedUnavailable(Exception exception)
    {
        return exception is
            IOException or
            UnauthorizedAccessException or
            SecurityException or
            ArgumentException or
            InvalidDataException or
            NotSupportedException or
            OverflowException or
            BadImageFormatException
            || exception is BoundedWorkItemException bounded
                && IsExpectedUnavailable(bounded.InnerException!)
            || exception is AggregateException aggregate
                && aggregate.InnerExceptions.All(IsExpectedUnavailable);
    }

    private sealed record ReviewedOutputSource(
        RelativeOutputPath Path,
        bool Exists,
        byte[] Bytes,
        OutputFileState State)
    {
        public static ReviewedOutputSource Missing(RelativeOutputPath path) => new(
            path,
            false,
            [],
            OutputFileState.Missing);
    }

    private sealed record ReviewedBaseSource(
        byte[] Bytes,
        InGameSettingsExternalSourceDependency Dependency);

    private sealed record PreparedRomFs(
        IReadOnlyDictionary<string, byte[]> Components,
        IReadOnlyList<InGameSettingsExternalSourceDependency> Dependencies,
        IReadOnlyList<OutputReadDependency> OutputDependencies);
}
