// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Output;
using KM.Core.Projects;
using KM.Core.Semantics;
using KM.Formats.SV;
using static KM.Tools.Application.InGameSettingsPackageApplicationService;

namespace KM.Tools.Application;

internal sealed partial class SharedGameplayMenuApplicationService
{
    private const int MaximumTrinityDescriptorBytes = 64 * 1024 * 1024;
    private static readonly RelativeOutputPath TrinityDescriptorPath = new("romfs/" + SvTrinityDescriptorPatcher.DescriptorVirtualPath);
    private static readonly OwnedTarget TrinityDescriptorClaim = new(GameFamily.ScarletViolet, new(TrinityDescriptorPath),
        new("workflow.sv.trinity-descriptor"), new("sv.trinity-descriptor-rebuild", 1, true, true));

    private static async Task<TrinityOutput> InspectTrinityOutput(Loaded loaded, List<SharedGameplayMenuFile> generated, CancellationToken token)
    {
        var membership = ReadOnlyOutputDirectoryMembership.Capture(loaded.Context.Paths.OutputRootPath!, new("romfs"));
        var target = await Track(loaded, TrinityDescriptorPath, token).ConfigureAwait(false);
        var baseRoot = loaded.Context.Paths.BaseRomFsPath!;
        var baseline = await ReviewTargetAsync(baseRoot, new(SvTrinityDescriptorPatcher.DescriptorVirtualPath),
            MaximumTrinityDescriptorBytes, token).ConfigureAwait(false);
        if (!baseline.Exists) throw new InvalidDataException("The Base RomFS Trinity descriptor is missing.");
        loaded.ExternalDependencies = loaded.ExternalDependencies.Add(new(
            Path.GetFullPath(Path.Combine(baseRoot, baseline.Path.Value)), baseline.State.LengthBytes, baseline.State.Sha256,
            MaximumTrinityDescriptorBytes));

        var layeredPaths = membership.Entries.Where(entry => !entry.IsDirectory && entry.Path.CanonicalKey != TrinityDescriptorPath.CanonicalKey)
            .ToDictionary(entry => entry.Path.CanonicalKey, entry => entry.Path.Value, StringComparer.Ordinal);
        var baselineBytes = baseline.Bytes.ToArray();
        // Bypass already redirects other mods. Only move the Gameplay Settings replacements out of the archive.
        var gameplayPaths = generated.Select(file => file.Path);
        var installedBytes = BuildTrinityDescriptor(baselineBytes,
            loaded.UsesTrinityBypass ? gameplayPaths : layeredPaths.Values.Concat(gameplayPaths));
        var owned = FindOwner(loaded.Ownership, target.Path, target.State);
        if (owned is not null && (!loaded.Context.Coordinator.OwnershipScopeMatches(owned, loaded.Context.ProjectId, loaded.Context.GameFamily)
            || owned.OutputMode != loaded.OutputMode || owned.RuntimeMutableDescriptor is not null
            || !owned.Claims.Contains(TrinityDescriptorClaim)
            || owned.Claims.Any(claim => !claim.PreservationRule.PreservesUnownedData || !claim.PreservationRule.RequiresPreimage)))
            throw new InvalidDataException("The existing Trinity descriptor ownership is incompatible with the selected output mode.");
        if (loaded.UsesTrinityBypass && owned is not null && (!owned.FileDeleteEligible || owned.Claims.Length != 1))
            throw new InvalidDataException("Trinity Bypass requires a descriptor that Gameplay Settings can remove independently.");
        var needsUpdate = !target.Bytes.AsSpan().SequenceEqual(installedBytes);
        if (target.Exists && owned is null && (needsUpdate || loaded.UsesTrinityBypass))
            throw new InvalidDataException("The existing Trinity descriptor has no matching preservation record.");
        return new(membership, target, owned, layeredPaths, baselineBytes, installedBytes, needsUpdate);
    }

    private static void PlanTrinityOutput(TrinityOutput trinity, List<OutputMutation> mutations, string outputMode,
        bool remove, bool usesTrinityBypass)
    {
        var target = trinity.Current;
        var owned = trinity.Ownership;
        var claims = owned?.Claims.ToArray() ?? [TrinityDescriptorClaim];
        var bytes = trinity.InstalledBytes;
        if (remove && usesTrinityBypass)
        {
            if (owned is not null) mutations.Add(OutputMutation.Delete(target.Path, target.State, claims));
            return;
        }
        if (remove)
        {
            var retained = new Dictionary<string, string>(trinity.LayeredPaths, StringComparer.Ordinal);
            foreach (var mutation in mutations.Where(mutation => mutation.Path.CanonicalKey.StartsWith("ROMFS/", StringComparison.Ordinal)))
            {
                if (mutation.Kind == OutputMutationKind.Delete) retained.Remove(mutation.Path.CanonicalKey);
                else retained[mutation.Path.CanonicalKey] = mutation.Path.Value;
            }
            if (retained.Count == 0 && !target.Exists) return;
            if (retained.Count == 0 && owned is { FileDeleteEligible: true } && claims.Length == 1)
            {
                mutations.Add(OutputMutation.Delete(target.Path, target.State, claims));
                return;
            }
            bytes = BuildTrinityDescriptor(trinity.BaselineBytes, retained.Values);
        }
        if (target.Bytes.AsSpan().SequenceEqual(bytes)) return;
        if (target.Exists && owned is null) throw new InvalidDataException("The existing Trinity descriptor has no matching preservation record.");
        mutations.Add(OutputMutation.Write(target.Path, bytes, target.State, claims, outputMode));
    }

    private static byte[] BuildTrinityDescriptor(byte[] baseline, IEnumerable<string> layeredPaths)
    {
        var hashes = layeredPaths.Where(path => path.StartsWith("romfs/", StringComparison.OrdinalIgnoreCase))
            .Select(path => SvTrinityPathHasher.HashPath(path["romfs/".Length..])).ToHashSet();
        return hashes.Count == 0 ? baseline : SvTrinityDescriptorPatcher.RemoveFileHashes(baseline, hashes);
    }

    private sealed record TrinityOutput(OutputDirectoryMembershipSnapshot Membership, ReviewedTarget Current,
        OutputOwnershipRecord? Ownership, Dictionary<string, string> LayeredPaths, byte[] BaselineBytes, byte[] InstalledBytes, bool NeedsUpdate);
}
