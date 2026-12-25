// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Editing;
using KM.Core.Files;
using KM.Core.Projects;
using KM.Formats.SwSh;
using System.Collections.ObjectModel;
using System.Globalization;

namespace KM.SwSh.Moves;

internal sealed record SwShMoveAvailabilityResult(
    IReadOnlySet<int> UsableMoveIds,
    IReadOnlyDictionary<int, ProjectFileReference> UsableMoveSources,
    IReadOnlySet<string> ParsedSourcePaths,
    bool HasSemanticData)
{
    public IReadOnlyDictionary<int, SwShAvailableMoveType> UsableMoveTypes { get; init; } =
        ReadOnlyDictionary<int, SwShAvailableMoveType>.Empty;
}

internal sealed record SwShAvailableMoveType(byte Type, ProjectFileReference Source);

internal static class SwShMoveAvailability
{
    // The verified Apply snapshot contains only reviewed output files. Include
    // the assigned move records once, even when a team or learnset spans many rows.
    internal static ChangePlan BindAssignments(ProjectPaths paths, ChangePlan plan, IEnumerable<PendingEdit> edits)
        => BindAssignments(paths, plan, edits
            .Where(edit => edit.Field is "move0Id" or "move1Id" or "move2Id" or "move3Id" or "move4Id"
                or "specialMoveId" or "relearnMove0" or "relearnMove1" or "relearnMove2" or "relearnMove3")
            .Select(edit => int.TryParse(edit.NewValue, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0));

    internal static ChangePlan BindAssignments(ProjectPaths paths, ChangePlan plan, IEnumerable<int> moveIds)
    {
        if (plan.Writes.Count == 0 || string.IsNullOrEmpty(paths.OutputRootPath)) return plan;
        var sources = moveIds.Where(id => id is > 0 and <= ushort.MaxValue).Distinct().Order()
            .Select(id => $"{SwShMoveDataFile.MoveDataRelativeDirectory}/waza{id:D4}.wazabin")
            .Where(path => File.Exists(Path.Combine(paths.OutputRootPath, path)))
            .Select(path => new ProjectFileReference(ProjectFileLayer.Layered, path)).ToArray();
        if (sources.Length == 0) return plan;
        var writes = plan.Writes.ToArray();
        writes[0] = writes[0] with { Sources = writes[0].Sources.Concat(sources).Distinct().ToArray() };
        return plan with { Writes = writes };
    }

    public static IReadOnlySet<int> LoadUsableMoveIds(OpenedProject project)
    {
        return Load(project, File.ReadAllBytes, maximumSourceCount: null).UsableMoveIds;
    }

    public static IReadOnlySet<int> LoadUsableMoveIds(
        OpenedProject project,
        Func<string, byte[]> readAllBytes,
        int? maximumSourceCount = null)
    {
        return Load(project, readAllBytes, maximumSourceCount).UsableMoveIds;
    }

    public static SwShMoveAvailabilityResult Load(OpenedProject project)
    {
        return Load(project, File.ReadAllBytes, maximumSourceCount: null);
    }

    public static SwShMoveAvailabilityResult Load(
        OpenedProject project,
        Func<string, byte[]> readAllBytes,
        int? maximumSourceCount,
        bool includeMoveTypes = false)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(readAllBytes);
        if (maximumSourceCount is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumSourceCount));
        }

        var moveSources = ResolveWorkflowFiles(project, SwShMoveDataFile.MoveDataRelativeDirectory)
            .Where(source => IsMoveDataFile(source.GraphEntry.RelativePath))
            .OrderBy(source => source.GraphEntry.RelativePath, StringComparer.OrdinalIgnoreCase)
            .Take(maximumSourceCount is null ? int.MaxValue : maximumSourceCount.Value + 1)
            .ToArray();
        if (maximumSourceCount is not null && moveSources.Length > maximumSourceCount.Value)
        {
            throw new InvalidDataException("Move availability sources exceed the bounded semantic record limit.");
        }

        var records = new List<MoveAvailabilityRecord>();
        var parsedSourcePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in moveSources)
        {
            try
            {
                var move = SwShMoveDataFile.Parse(readAllBytes(source.AbsolutePath)).Record;
                parsedSourcePaths.Add(Path.GetFullPath(source.AbsolutePath));
                if (move.MoveId <= int.MaxValue)
                {
                    records.Add(new MoveAvailabilityRecord(
                        checked((int)move.MoveId),
                        move.CanUseMove,
                        move.Core.Type,
                        GetSourceLayer(source.GraphEntry),
                        source.GraphEntry.RelativePath));
                }
            }
            catch (InvalidDataException) when (maximumSourceCount is null)
            {
            }
            catch (IOException) when (maximumSourceCount is null)
            {
            }
            catch (UnauthorizedAccessException) when (maximumSourceCount is null)
            {
            }
        }

        var selectedRecords = records
            .GroupBy(record => record.MoveId)
            .Select(group => group
                .OrderByDescending(record => IsCanonicalMoveDataFile(record.RelativePath, record.MoveId))
                .ThenByDescending(record => record.SourceLayer == ProjectFileLayer.Layered)
                .ThenByDescending(record => IsPreferredMoveDataFile(record.RelativePath))
                .ThenBy(record => record.RelativePath, StringComparer.OrdinalIgnoreCase)
                .First())
            .ToArray();
        var usableMoves = selectedRecords
            .Where(record => record.CanUseMove)
            .ToArray();
        var usableMoveSources = usableMoves.ToDictionary(
            record => record.MoveId,
            record => new ProjectFileReference(record.SourceLayer, record.RelativePath));

        var availability = new SwShMoveAvailabilityResult(
            usableMoveSources.Keys.ToHashSet(),
            usableMoveSources,
            parsedSourcePaths,
            records.Count > 0);
        return !includeMoveTypes ? availability : availability with
        {
            UsableMoveTypes = usableMoves.ToDictionary(
                record => record.MoveId,
                record => new SwShAvailableMoveType(record.Type, usableMoveSources[record.MoveId])),
        };
    }

    public static IReadOnlyList<TOption> CreateMoveOptions<TOption>(
        IReadOnlyList<string> moveNames,
        IReadOnlySet<int> usableMoveIds,
        Func<int, string, TOption> createOption,
        bool includeNone = false)
    {
        ArgumentNullException.ThrowIfNull(moveNames);
        ArgumentNullException.ThrowIfNull(usableMoveIds);
        ArgumentNullException.ThrowIfNull(createOption);

        var hasNonnegativeCandidate = moveNames.Count > 0 || usableMoveIds.Any(moveId => moveId >= 0);
        if (!hasNonnegativeCandidate)
        {
            return [];
        }

        var shouldFilter = usableMoveIds.Count > 0;
        var candidateMoveIds = Enumerable.Range(0, moveNames.Count)
            .Concat(usableMoveIds);
        if (includeNone)
        {
            candidateMoveIds = candidateMoveIds.Append(0);
        }

        return candidateMoveIds
            .Where(moveId =>
                (includeNone && moveId == 0)
                || (moveId > 0 && (!shouldFilter || usableMoveIds.Contains(moveId))))
            .Distinct()
            .Order()
            .Select(moveId => createOption(moveId, FormatMoveOptionLabel(moveId, moveNames)))
            .ToArray();
    }

    private static string FormatMoveOptionLabel(int moveId, IReadOnlyList<string> moveNames)
    {
        var label = (uint)moveId < (uint)moveNames.Count && !string.IsNullOrWhiteSpace(moveNames[moveId])
            ? moveNames[moveId]
            : moveId == 0 ? "None" : $"Move {moveId.ToString(CultureInfo.InvariantCulture)}";

        return string.Create(CultureInfo.InvariantCulture, $"{moveId:000} {label}");
    }

    private static bool IsMoveDataFile(string relativePath)
    {
        return relativePath.EndsWith(".wazabin", StringComparison.OrdinalIgnoreCase)
            || relativePath.EndsWith(".bin", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsPreferredMoveDataFile(string relativePath)
    {
        return relativePath.EndsWith(".wazabin", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsCanonicalMoveDataFile(string relativePath, int moveId)
    {
        var fileName = Path.GetFileName(relativePath.Replace('/', Path.DirectorySeparatorChar));
        return string.Equals(fileName, $"waza{moveId:D4}.wazabin", StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<WorkflowFileSource> ResolveWorkflowFiles(
        OpenedProject project,
        string relativeDirectory)
    {
        var prefix = relativeDirectory.TrimEnd('/') + "/";

        return project.FileGraph.Entries
            .Where(entry => entry.RelativePath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Select(entry => new
            {
                Entry = entry,
                SourcePath = ResolveSourcePath(project.Paths, entry),
            })
            .Where(source => source.SourcePath is not null && File.Exists(source.SourcePath))
            .Select(source => new WorkflowFileSource(source.Entry, source.SourcePath!));
    }

    private static string? ResolveSourcePath(ProjectPaths paths, ProjectFileGraphEntry entry)
    {
        if (entry.LayeredFile is not null && !string.IsNullOrWhiteSpace(paths.OutputRootPath))
        {
            return CombineGraphPath(paths.OutputRootPath, entry.RelativePath);
        }

        if (entry.BaseFile is not null && entry.RelativePath.StartsWith("romfs/", StringComparison.OrdinalIgnoreCase))
        {
            return CombineGraphPath(paths.BaseRomFsPath, entry.RelativePath["romfs/".Length..]);
        }

        return null;
    }

    private static string? CombineGraphPath(string? rootPath, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(rootPath))
        {
            return null;
        }

        return Path.Combine(
            rootPath,
            relativePath.Replace('/', Path.DirectorySeparatorChar));
    }

    private static ProjectFileLayer GetSourceLayer(ProjectFileGraphEntry entry)
    {
        return entry.LayeredFile is not null
            ? ProjectFileLayer.Layered
            : ProjectFileLayer.Base;
    }

    private sealed record MoveAvailabilityRecord(
        int MoveId,
        bool CanUseMove,
        byte Type,
        ProjectFileLayer SourceLayer,
        string RelativePath);

    private sealed record WorkflowFileSource(ProjectFileGraphEntry GraphEntry, string AbsolutePath);
}
