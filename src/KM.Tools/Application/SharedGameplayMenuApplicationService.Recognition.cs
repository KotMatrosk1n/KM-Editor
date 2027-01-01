// SPDX-License-Identifier: GPL-3.0-only

using KM.Api.RuntimeSettings;
using KM.Core.Output;
using KM.Core.RuntimeSettings;
using KM.Core.Semantics;
using KM.SwSh.RuntimeSettings;
using static KM.Tools.Application.InGameSettingsPackageApplicationService;

namespace KM.Tools.Application;

internal sealed partial class SharedGameplayMenuApplicationService
{
    private const string RegistrationReason = "shared-installation-registration-required";

    private sealed record RecognizedOutput(
        SharedGameplayMenuReceipt Receipt,
        Dictionary<string, byte[]?> NormalizedSources,
        InGameSettingsBundleResolution Resolution);

    private async Task<RecognizedOutput?> RecognizeOutput(Loaded loaded, CancellationToken token)
    {
        var runtime = await Track(loaded, new("exefs/subsdk9"), token).ConfigureAwait(false);
        if (!runtime.Exists) return null;
        RequireUnregistered(loaded, runtime);
        SwShNativeMenuFeatures features;
        try { features = SwShNativeMenuFeatureReader.Read(runtime.Bytes.ToArray()); }
        catch (InvalidDataException) { throw RecognitionFailure(runtime, "shared-runtime-unrecognized"); }

        var paths = new[] { "exefs/main", "exefs/main.npdm", "exefs/subsdk9" }
            .Concat(SharedGameplayMenuReceipt.Languages.SelectMany(language => new[] {
                $"romfs/bin/message/{language}/common/option.dat", $"romfs/bin/message/{language}/common/option.tbl" })).ToArray();
        var clean = paths.ToDictionary(path => path, _ => (byte[]?)null, StringComparer.Ordinal);
        var templateResolution = await provider.ResolveSharedAsync(loaded.Context.Paths,
            loaded.Context.Paths.SelectedGame!.Value, clean, token, features).ConfigureAwait(false);
        var entry = templateResolution.Catalog.GetEntries(loaded.Context.GameFamily, loaded.TitleId)
            .SingleOrDefault(candidate => candidate.IsCurrent && templateResolution.Authority.IsAuthorized(candidate.AuthorityKey));
        if (entry is null) throw RecognitionFailure(runtime, "shared-base-unavailable");
        loaded.ExternalDependencies = loaded.ExternalDependencies.AddRange(templateResolution.ExternalSourceDependencies ?? []);
        var template = GameplayBundleArchive.Read(entry.ArchiveBytes, GameplaySettingsFamily.SwordShield);
        var prefix = $"atmosphere/contents/{loaded.TitleId:X16}/";
        var currentRuntime = template.ImmutableComponents[prefix + runtime.Path.Value];
        var version = runtime.Bytes.AsSpan().SequenceEqual(currentRuntime.AsSpan())
            ? ToDto(entry).PackageVersion
            : RecognizePreviousRuntime(runtime);
        // Only the module can differ from the current build. Use its verified bytes
        // to undo the installation, then independently rebuild every other file.
        var files = new List<SharedGameplayMenuFile>();
        foreach (var path in paths)
        {
            var current = await Track(loaded, new(path), token).ConfigureAwait(false);
            if (!current.Exists) throw RecognitionFailure(current, "shared-installation-incomplete");
            byte[]? before = null;
            if (path != runtime.Path.Value)
            {
                var root = path.StartsWith("exefs/", StringComparison.Ordinal)
                    ? loaded.Context.Paths.BaseExeFsPath! : loaded.Context.Paths.BaseRomFsPath!;
                before = (await InGameSettingsPackageApplicationService.ReviewTargetAsync(root, new(path[6..]), MaximumBytes, token)
                    .ConfigureAwait(false)).Bytes.ToArray();
            }
            files.Add(new(path, true, before, path == runtime.Path.Value
                ? runtime.Bytes.ToArray() : template.ImmutableComponents[prefix + path].ToArray()));
        }
        var receipt = new SharedGameplayMenuReceipt(1, ToDto(entry) with { PackageVersion = version },
            template.SettingsJournal.ToArray(), files.ToArray(), loaded.Targets[loaded.JournalPath.CanonicalKey].Exists, features);
        Dictionary<string, byte[]?> normalized;
        try { normalized = receipt.RemoveFrom(paths.ToDictionary(path => path, path => (byte[]?)loaded.Targets[new RelativeOutputPath(path).CanonicalKey].Bytes.ToArray())); }
        catch (InvalidDataException) { throw RecognitionFailure(runtime, "shared-installation-content-conflict"); }
        var resolution = await provider.ResolveSharedAsync(loaded.Context.Paths,
            loaded.Context.Paths.SelectedGame.Value, normalized, token, features).ConfigureAwait(false);
        var rebuiltEntry = resolution.Catalog.GetEntries(loaded.Context.GameFamily, loaded.TitleId)
            .SingleOrDefault(candidate => candidate.IsCurrent && resolution.Authority.IsAuthorized(candidate.AuthorityKey));
        if (rebuiltEntry is null) throw RecognitionFailure(runtime, "shared-installation-content-conflict");
        var rebuilt = GameplayBundleArchive.Read(rebuiltEntry.ArchiveBytes, GameplaySettingsFamily.SwordShield);
        foreach (var path in paths)
        {
            if (path == runtime.Path.Value) continue; // Already verified against the exact build above.
            var current = loaded.Targets[new RelativeOutputPath(path).CanonicalKey];
            if (!ComponentMatches(path, rebuilt.ImmutableComponents[prefix + path].AsSpan(), current.Bytes.AsSpan()))
                throw RecognitionFailure(current, "shared-installation-content-conflict");
        }
        loaded.Registrations.Add(runtime.Path.CanonicalKey);
        var recognizedReceipt = receipt with { Package = ToDto(rebuiltEntry) with { PackageVersion = version },
            Files = files.Select(file => file with { Before = normalized[file.Path],
                After = loaded.Targets[new RelativeOutputPath(file.Path).CanonicalKey].Bytes.ToArray() }).ToArray() };
        return new(recognizedReceipt, normalized, resolution);
    }

    // Full SHA-256 of the shipped Sword/Shield module after ConfigureSwShFeatures,
    // in mask order. The marker and NSO checksums alone cannot identify a KM build.
    // Two different builds shipped as 2.5.10. Registration preserves the installed build.
    private static InGameSettingsPackageVersionDto RecognizePreviousRuntime(ReviewedTarget runtime) =>
        runtime.State.Sha256 switch
        {
            // 19d8b985, masks 1 to 7
            "a9e57c19f3f8da0d40b67ed29f396932836d8f9a806263825a0e271c823695eb" or
            "40ca8a4491aecf4879f278696f20398656e720e297470cc3fa9634d0452a6aa4" or
            "ccd0e5a61aee92128692f742106628829f454615204eb16f8afdac1ff00ad982" or
            "d382f8bceedb4f3028980d76513163a640060835e237768e6d0bbc748aaba2af" or
            "0cbbe9a862271ec95c106cb9a81537f1591bcf8109d06bc1a26f6e4e081518bb" or
            "8fd67073320d991423b8c7f7b4b979f5088f153c7d292aed9b05ad4984b5fb21" or
            "e117969585ece92435bd54d933859f727afe4e376001c3115f803abb4c1c9412" => new(2, 5, 12),
            // 47338258, masks 1 to 7
            "27978b0710b64095e2fc9d0ddeb47832e8db1aa4493664d65ae1febb2169a748" or
            "acba42c3d0d7b44e8a71d4c1e0ccdad609b0fb2649852c3958ebde22c628b0cb" or
            "f5023c0544c4744486a8c05e2ae5874b7a6ee948208c615c2263b51c6e49b5a1" or
            "ea70918ae4ef4f2834b6dc8acfcaea0f3aa9fee9c9806dadedc3933f38b717c5" or
            "b119245a6bc00a41e680e3e1654e739486adb40ad0d859f73829915b434b97a8" or
            "87b88bd73cc5b65dea2c1dbcc1d4b482a265408d80a03b1987439d5f5ca81018" or
            "81bc5d49d4ec7043036a3d2b73763c676156d1a52bbf54d2bfc5bdafbbb02778" => new(2, 5, 11),
            // df87a2ab, masks 1 to 7
            "68306a9b6afc3cfc33e7f602c617c51133f21fdb2ac2e06b783c6a2cb9dc4b10" or
            "fedd7b173939bed1694bc17998d201209ed50f28ed276b4a5c2adf5bb96e58bc" or
            "63a6dfbc1e0183ca6a7328f56f3648636f8ff12bf11c3d4767f2950a4c661897" or
            "3f4d0651bd7bd2470a1c128a0d3a01659c4ba1936a22193e2897f529b932ef6b" or
            "a67deda5a26a26f9c97ee10aa452e8ada628416225a62bf66d3f66578aa0405c" or
            "cf75a70484d4dd2264d274c47d3f1c64b4a8cfa01224fc0e0a6f698fd1f6f765" or
            "64b1ddb63fba11463f3c711789b9e17c5b702bfdf1cbe700dce38f0ec03d6de8" => new(2, 5, 10),
            // 2b32c664, masks 1 to 7
            "31fe7ee8a5820b2d4f599c43389c70f28f47a1a027e2cc0089eb2a60ce34c8f3" or
            "7926286d427b45bb42f06e721e57921b7da24472ec847b8c4369245d50300fb9" or
            "41ed6f63beca99b9f3f31208fcb85e9620c5b134017fe631b1e8395e2cd240c5" or
            "39d6209f6a9ba3e36aadc9989979cf16f66f5e0f0b7d8878314c4911643771f5" or
            "e905525f3d6461533e44f19b931bedbe4ed95454c9654753df03046a12c9184a" or
            "edeebd7a9a20fe0214549c4c3e9e3f1f7be2de70891c86dd83e4d081b4ac4c92" or
            "cfdaf71fd2ded8183a000f5114d0f7aa9a9bf148208eb5f8b03d133cc3aa9d51" => new(2, 5, 10),
            // d15b84e7, masks 1 to 7
            "36bc1049ad6b1e05221fd46c27438a64180b0c978b1b31ef8736ff2a8b64f223" or
            "cdc2666dd2441e843b11bca48cd959290665658c59db15cecb126da32ffbd0fe" or
            "4b7f2a26d5d521dccf0c4f982fb33c6a1833f9ff97a1be3007e39237d0611d62" or
            "fd63a0651a4d5c5d5dca7dae1078e491a0d25b671a6fcc527abf8f80d7d43e74" or
            "5adfa005c550cf0379676139fbe58060d8078abcb0e6eaa557cd4fc2ba311eca" or
            "e1d31d32a92ba144b2cef73f64f6f1be97c035fd168b0429c0e373348aeb22ff" or
            "3be8cf43e5bbac2c8739e4931be8aa52979b2560441bca0d86a8c40cb342e747" => new(2, 5, 9),
            // 3288bc18, masks 1 to 3
            "2cf4bbaf7f395ba1d151f4ed6e1f208c0a33c6739d3276281d4e6a2d190b320b" or
            "66701ed3443a848fc3e813531b414b228a47f48d073148e8754ebb02b88139a5" or
            "9a4e1fcdca671bb8bdb6332c8287a53b8cc686116e1123ce0584ac67267ab537" => new(2, 5, 8),
            _ => throw RecognitionFailure(runtime, "shared-runtime-unrecognized")
        };

    private static void RequireUnregistered(Loaded loaded, ReviewedTarget target)
    {
        if (loaded.Ownership.Inventory.Files.Any(record => record.Path == target.Path))
            throw RecognitionFailure(target, "shared-installation-record-conflict");
    }

    private static void ValidateOrRecognizeJournal(Loaded loaded, ReviewedTarget journal)
    {
        if (loaded.Ownership.Inventory.Files.Any(record => record.Path == journal.Path))
        {
            RequireJournal(loaded, journal);
            return;
        }
        var inspection = GameplaySettingsJournal.Inspect(journal.Bytes.ToArray(), GameplaySettingsFamily.SwordShield, loaded.TitleId);
        if (!inspection.WritesAllowed || inspection.ActiveSnapshot is null)
            throw RecognitionFailure(journal, "shared-settings-invalid");
        loaded.Registrations.Add(journal.Path.CanonicalKey);
    }

    private static SourceOwnershipException RecognitionFailure(ReviewedTarget source, string reason) => new(source, reason,
        reason switch {
            "shared-base-unavailable" => "The selected Base files could not be verified. Check the game version and Base folders, then refresh.",
            "shared-runtime-unrecognized" => "The installed runtime is not a supported KM module. Its contents were preserved.",
            "shared-installation-incomplete" => "The copied installation is missing a required file. Restore the complete installation, then refresh.",
            "shared-settings-invalid" => "The settings file is damaged, unsupported, or belongs to another game. Its contents were preserved.",
            "shared-installation-record-conflict" => "The existing installation records do not match this file. Review the affected installation before making changes.",
            _ => "The installed runtime, executable changes, or menu text could not be verified together. Existing files were preserved."
        });

    private static OutputMutation Register(Loaded loaded, ReviewedTarget target, OwnedTarget claim, bool settings = false) =>
        OutputMutation.RegisterVerifiedFile(target.Path, target.Bytes.AsMemory(), target.State, claim,
            OutputMode, settings ? loaded.TitleId : null);
}
