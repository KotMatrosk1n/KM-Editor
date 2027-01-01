// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Projects;
using KM.Formats.Executable;
using KM.ZA.Workflows;

namespace KM.ZA.ExeFs;

internal static class ZaGuestMetadata
{
    internal const string PathName = "exefs/main.npdm";

    internal static byte[]? Output(ProjectPaths paths, string path)
    {
        if (string.IsNullOrWhiteSpace(paths.OutputRootPath)) return null;
        var file = new FileInfo(ZaWorkflowFileSource.ResolveStandaloneOutputPath(paths, path));
        if (!file.Exists) return null;
        if (file.Length > 1024 * 1024) throw new InvalidDataException($"Unsupported file in {path}.");
        return File.ReadAllBytes(file.FullName);
    }

    internal static byte[] Required(ProjectPaths paths, byte[]? existing, bool installed)
    {
        if (string.IsNullOrWhiteSpace(paths.BaseExeFsPath))
            throw new InvalidDataException("Select the Z-A Base ExeFS first.");
        var file = new FileInfo(Path.Combine(paths.BaseExeFsPath, "main.npdm"));
        if (!file.Exists || file.Length > NpdmRuntimeCapabilityPatcher.MaximumNpdmBytes)
            throw new InvalidDataException("The Z-A game metadata is unavailable.");
        var original = File.ReadAllBytes(file.FullName);
        var derived = NpdmRuntimeCapabilityPatcher.AddGuestRuntimeCapabilities(original, needsSdCard: false);
        if (existing != null && (!installed || !existing.AsSpan().SequenceEqual(derived)))
        {
            if (existing.AsSpan().SequenceEqual(NpdmRuntimeCapabilityPatcher.AddGuestRuntimeCapabilities(original)))
                return existing;
            throw new InvalidDataException("The existing main.npdm belongs to another mod. Resolve the conflict before changing runtime modules.");
        }
        return derived;
    }
}
