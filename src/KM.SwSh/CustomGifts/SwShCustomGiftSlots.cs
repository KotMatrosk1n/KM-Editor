// SPDX-License-Identifier: GPL-3.0-only
using KM.Core.Files;
using KM.Core.Projects;
using KM.SwSh.Editing;
using KM.SwSh.HyperTraining;

namespace KM.SwSh.CustomGifts;

internal sealed class SwShCustomGiftSlots
{
    // 0 and 1 belong to the original game. 7, 8, and 9 are used by the
    // Mega Evolution, restoration abilities, and gameplay settings runtimes.
    private static readonly int[] InstallOrder = [6, 5, 4, 3, 2];
    internal const string LegacyPath = "exefs/subsdk8";
    internal const string NoFreeSlot = "Custom Gift module conflict. Every supported receiver slot (subsdk2 through subsdk6) is occupied or stubbed in Base or Output.";

    private readonly ProjectPaths paths;
    private readonly Slot[] slots;

    internal SwShCustomGiftSlots(ProjectPaths paths, ProjectGame game)
    {
        this.paths = paths;
        slots = Enumerable.Range(0, 10).Select(index =>
        {
            var path = $"exefs/subsdk{index}";
            var original = BasePath(paths, path);
            var target = OutputPath(paths, path) ?? "";
            var stubbed = HasEntry(path + ".stub");
            var hasOutput = EntryExists(target) || OriginalOutputDirectory(path);
            var hasBase = EntryExists(original) || EntryExists(BasePath(SwShChangePlanSourceGuard.OriginalPaths(paths), path));
            var source = stubbed ? null : ReadModule(hasOutput ? target : original);
            var receiver = SwShCustomGiftModule.TryReadReceiver(source, game);
            return new Slot(path, target, hasOutput ? source : null, hasBase, source, receiver?.Catalog, receiver?.Moves ?? [],
                receiver is not null && SwShCustomGiftModule.IsCurrent(source!), source is not null && receiver is null,
                !stubbed && !hasOutput && !hasBase && target.Length != 0);
        }).ToArray();
        Receivers = slots.Where(slot => slot.Catalog is not null).ToArray();
        UnverifiedReceivers = slots.Where(slot => slot.Unverified).Select(slot => slot.Path).ToArray();
        FreeSlot = InstallOrder.Select(index => slots[index]).FirstOrDefault(slot => slot.IsFree);
    }

    internal IReadOnlyList<Slot> Receivers { get; }
    internal IReadOnlyList<string> UnverifiedReceivers { get; }
    internal Slot? FreeSlot { get; }

    internal IEnumerable<ProjectFileReference> Sources()
    {
        foreach (var slot in slots)
        foreach (var path in new[] { slot.Path, slot.Path + ".stub" })
        {
            if (File.Exists(BasePath(paths, path))) yield return new(ProjectFileLayer.Base, path);
            if (!OriginalOutputDirectory(path) && OutputPath(paths, path) is not null)
                yield return new(ProjectFileLayer.Generated, path);
        }
    }

    private bool HasEntry(string path) => EntryExists(BasePath(paths, path)) || EntryExists(OutputPath(paths, path))
        || EntryExists(BasePath(SwShChangePlanSourceGuard.OriginalPaths(paths), path)) || OriginalOutputDirectory(path);

    private bool OriginalOutputDirectory(string path)
    {
        // File snapshots do not mirror directories occupying a module name.
        var original = SwShChangePlanSourceGuard.OriginalPaths(paths);
        return Directory.Exists(OutputPath(original, path));
    }

    private static bool EntryExists(string? path) => File.Exists(path) || Directory.Exists(path);
    private static string? BasePath(ProjectPaths paths, string path) =>
        SwShHyperTrainingWorkflowService.ResolveBaseSourcePath(paths, path);
    private static string? OutputPath(ProjectPaths paths, string path) =>
        SwShHyperTrainingWorkflowService.ResolveOutputPath(paths, path);

    private static byte[]? ReadModule(string? path)
    {
        // Header identity avoids decompressing unrelated NSOs while still
        // treating every existing entry as occupied.
        if (path is null || !File.Exists(path)) return null;
        using var stream = File.OpenRead(path);
        if (stream.Length is < 0x100 or > 2 * 1024 * 1024) return null;
        Span<byte> header = stackalloc byte[0x60];
        stream.ReadExactly(header);
        if (!SwShCustomGiftModule.HasKnownHeader(header)) return null;
        var bytes = new byte[(int)stream.Length];
        header.CopyTo(bytes);
        stream.ReadExactly(bytes.AsSpan(header.Length));
        return bytes;
    }

    internal sealed record Slot(string Path, string Target, byte[]? Output, bool HasBase,
        byte[]? Source, SwShCustomGiftCatalog? Catalog, int[][] Moves, bool Current, bool Unverified, bool IsFree);
}
