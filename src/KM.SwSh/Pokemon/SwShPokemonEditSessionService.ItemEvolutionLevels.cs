// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Diagnostics;
using KM.Core.Editing;
using KM.Core.Files;
using KM.Core.Projects;
using KM.SwSh.ExeFs;

namespace KM.SwSh.Pokemon;

public sealed record SwShItemEvolutionBranch(int PersonalId, SwShPokemonEvolutionRecord Evolution);
public sealed record SwShItemEvolutionIntegrity(string State, IReadOnlyList<SwShItemEvolutionBranch> Rows, string? Detail,
    IReadOnlyList<ValidationDiagnostic> Diagnostics);

public sealed partial class SwShPokemonEditSessionService
{
    private const string ItemEvolutionField = "itemEvolutionLevels";
    private const string MainPath = SwShExeFsPatchWorkflowService.ExeFsMainPath;
    private const string ItemEvolutionSummary = "Enforce minimum levels for item evolutions.";

    private sealed record ItemEvolutionCheck(bool Installed, bool HasOutput, IReadOnlyList<ProjectFileReference> Sources, ValidationDiagnostic? Error);

    private static bool IsItemEvolutionEdit(PendingEdit edit) => IsPokemonDomainEdit(edit) && edit.Field == ItemEvolutionField;

    internal static bool CanPatchItemLevels(PendingEdit edit) => IsItemEvolutionEdit(edit) || IsEvolutionEdit(edit);

    private static bool IsItemBranch(SwShPokemonEvolutionRecord row) =>
        row.Species > 0 && SwShPokemonWorkflowService.IsUseItemEvolutionMethod(row.Method);

    private static bool HasItemLevel(SwShPokemonEvolutionRecord row) => IsItemBranch(row) && row.Level > 0;

    private static bool IsAffected(SwShPokemonRecord pokemon) => pokemon.IsAvailable && pokemon.Evolutions.Any(HasItemLevel);

    // Compare the final staged data with its source, ignoring slot moves and reverted edits.
    private static bool RequiresItemEvolutionCheck(SwShPokemonWorkflow original, SwShPokemonWorkflow effective,
        IReadOnlyList<PendingEdit> edits)
    {
        if (edits.Any(IsItemEvolutionEdit)) return true;
        if (!edits.Any(IsEvolutionEdit)) return false;
        var previous = original.Pokemon.ToDictionary(p => p.PersonalId);
        return effective.Pokemon.Where(IsAffected).Any(p => p.Evolutions.Where(HasItemLevel).Any(row =>
            !previous[p.PersonalId].Evolutions.Any(old => old.Method == row.Method && old.Argument == row.Argument
                && old.Species == row.Species && old.Form == row.Form && old.Level == row.Level)));
    }

    public SwShItemEvolutionIntegrity CheckIntegrity(ProjectPaths paths, EditSession? session)
    {
        ClearMemoryCaches();
        var project = projectWorkspaceService.Open(paths);
        var original = pokemonWorkflowService.Load(project);
        var edits = session?.PendingEdits ?? [];
        var effective = OverlayPendingEdits(project, original, edits);
        var rows = effective.Pokemon.Where(p => p.IsAvailable)
            .SelectMany(p => p.Evolutions.Where(IsItemBranch).Select(row => new SwShItemEvolutionBranch(p.PersonalId, row)))
            .OrderByDescending(branch => branch.Evolution.Level > 0).ToArray();
        var diagnostics = new List<ValidationDiagnostic>();
        if (!CanEditPokemon(project, effective, diagnostics))
            return new("Blocked", rows, diagnostics.First(d => d.Severity == DiagnosticSeverity.Error).Message, diagnostics);

        var check = InspectItemEvolutionLevels(paths);
        var state = check.Error is not null ? "Blocked"
            : check.Installed ? "Installed"
            : RequiresItemEvolutionCheck(original, effective, edits) ? "Staged"
            : rows.Any(branch => branch.Evolution.Level > 0) ? "Available" : "NotApplicable";
        return new(state, rows, check.Error?.Message, check.Error is { } error ? [error] : []);
    }

    private static SwShPokemonEditResult StageItemEvolutionLevels(ProjectPaths paths, EditSession session,
        int personalId, string value, SwShPokemonWorkflow workflow, List<ValidationDiagnostic> diagnostics)
    {
        if (personalId != 0 || value != "install")
            diagnostics.Add(CreateDiagnostic(DiagnosticSeverity.Error, "Invalid item evolution level repair.", field: ItemEvolutionField));
        else if (workflow.Pokemon.Any(IsAffected) && !session.PendingEdits.Any(IsItemEvolutionEdit))
        {
            var check = InspectItemEvolutionLevels(paths);
            if (check.Error is { } error)
                diagnostics.Add(error);
            else if (!check.Installed)
                session = ReplacePendingPokemonEdit(session, new PendingEdit(PokemonEditDomain, ItemEvolutionSummary,
                    check.Sources, GlobalEvYieldRecordId, ItemEvolutionField, value));
        }
        return new(workflow, session, diagnostics);
    }

    private static (byte[] Base, byte[] Current, string Target, ProjectGame Game) ReadItemEvolutionMain(ProjectPaths paths)
    {
        if (paths.SelectedGame is not (ProjectGame.Sword or ProjectGame.Shield)
            || string.IsNullOrWhiteSpace(paths.BaseExeFsPath) || !File.Exists(Path.Combine(paths.BaseExeFsPath, "main")))
            throw DiagnosticFailure.Invalid("KM-SWSH-ITEM-EVOLUTION-BASE-MISSING", "Select the game's original 1.3.2 Base ExeFS folder to check item evolution levels.");
        var target = SwShPokemonWorkflowService.ResolveOutputPath(paths, MainPath)
            ?? throw new InvalidDataException("Select a valid output folder to check item evolution levels.");
        var baseline = Read(Path.Combine(paths.BaseExeFsPath, "main"), true);
        return (baseline, File.Exists(target) ? Read(target) : baseline, target, paths.SelectedGame.Value);

        static byte[] Read(string path, bool original = false)
        {
            using var stream = File.OpenRead(path);
            if (stream.Length is < 1 or > 64 * 1024 * 1024)
                throw DiagnosticFailure.Invalid(original ? "KM-SWSH-ITEM-EVOLUTION-BASE-UNSUPPORTED" : "KM-SWSH-ITEM-EVOLUTION-PATCH-CONFLICT",
                    "Unexpected executable size for item evolution levels.");
            var bytes = new byte[checked((int)stream.Length)];
            stream.ReadExactly(bytes);
            return bytes;
        }
    }

    private static bool IsExecutableFailure(Exception error) => error is IOException or InvalidDataException
        or UnauthorizedAccessException or ArgumentException or OverflowException or NotSupportedException;

    private static ItemEvolutionCheck InspectItemEvolutionLevels(ProjectPaths paths)
    {
        try
        {
            var (baseline, current, _, game) = ReadItemEvolutionMain(paths);
            var sources = new List<ProjectFileReference> { new(ProjectFileLayer.Base, MainPath) };
            var hasOutput = !ReferenceEquals(baseline, current);
            if (hasOutput) sources.Add(new(ProjectFileLayer.Layered, MainPath));
            return new(SwShItemEvolutionLevelPatcher.Check(baseline, current, game), hasOutput, sources, null);
        }
        catch (Exception error) when (IsExecutableFailure(error))
        {
            return new(false, false, [], CreateDiagnostic(DiagnosticSeverity.Error, error.Message, file: MainPath) with
            {
                Code = DiagnosticFailure.From(error)?.Code ?? "KM-SWSH-ITEM-EVOLUTION-SOURCE-UNAVAILABLE"
            });
        }
    }

    private static void ApplyItemEvolutionLevels(ProjectPaths paths, List<ProjectFileReference> writtenFiles,
        ICollection<ValidationDiagnostic> diagnostics)
    {
        try
        {
            var (baseline, current, target, game) = ReadItemEvolutionMain(paths);
            var patched = SwShItemEvolutionLevelPatcher.Apply(baseline, current, game);
            if (ReferenceEquals(current, patched)) return;
            WriteAllBytesAtomically(target, patched, "Item evolution levels");
            writtenFiles.Add(new(ProjectFileLayer.Generated, MainPath));
        }
        catch (Exception error) when (IsExecutableFailure(error))
        {
            diagnostics.Add(CreateDiagnostic(DiagnosticSeverity.Error, error.Message, file: MainPath) with
            {
                Code = DiagnosticFailure.From(error)?.Code ?? "KM-SWSH-ITEM-EVOLUTION-APPLY-FAILED"
            });
        }
    }
}
