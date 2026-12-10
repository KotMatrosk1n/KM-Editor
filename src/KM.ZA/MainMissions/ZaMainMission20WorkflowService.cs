// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using KM.Core.Diagnostics;
using KM.Core.Editing;
using KM.Core.Files;
using KM.Core.Output;
using KM.Core.Projects;
using KM.ZA.Data;
using KM.ZA.Workflows;

namespace KM.ZA.MainMissions;

public readonly record struct ZaMainMission20Pokemon(int Species, int Form);
public sealed record ZaMainMission20Slot(string Id, ZaMainMission20Pokemon Pokemon, ZaMainMission20Pokemon OriginalPokemon);
public sealed record ZaMainMission20FormOption(int Value, string Label);
public sealed record ZaMainMission20SpeciesOption(int Value, string Label, IReadOnlyList<ZaMainMission20FormOption> FormOptions);
public sealed record ZaMainMission20Update(string SlotId, int Species, int Form = 0);
public sealed record ZaMainMission20Workflow(ZaWorkflowSummary Summary, string SourceRevision,
    string MissionTitle, IReadOnlyList<ZaMainMission20Slot> Slots,
    IReadOnlyList<ZaMainMission20SpeciesOption> SpeciesOptions, IReadOnlyList<ValidationDiagnostic> Diagnostics);
public sealed record ZaMainMission20EditResult(EditSession Session,
    IReadOnlyList<ValidationDiagnostic> Diagnostics);

internal sealed class ZaMainMission20WorkflowService(ProjectWorkspaceService workspace, ZaWorkflowFileSource files)
{
    internal const string Domain = "workflow.main-mission-20";
    private const string Label = "Main Mission 20";
    private const string Description = "Replace the Pokémon in the Old Building cutscenes.";
    private const string LegacySpeciesField = "species";
    private const string PokemonField = "species-form";

    internal ZaWorkflowSummary CreateSummary(OpenedProject project) =>
        ZaWorkflowSupport.CreateSummary(project, ZaWorkflowIds.MainMission20, Label, Description);

    internal ZaMainMission20Workflow Load(ProjectPaths paths)
    {
        var project = workspace.Open(paths);
        return LoadState(project).ToWorkflow(project, files);
    }

    internal ZaMainMission20EditResult Stage(ProjectPaths paths, EditSession? session, string sourceRevision,
        IReadOnlyList<ZaMainMission20Update?>? updates)
    {
        using var reads = ZaWorkflowFileSource.BeginFreshReadScope(paths);
        workspace.ClearMemoryCache();
        var project = workspace.Open(paths);
        var state = LoadState(project);
        var original = session ?? EditSession.Start();
        var diagnostics = new List<ValidationDiagnostic>();
        if (!ZaEditSessionSupport.CanEdit(project, state.Summary, state.Diagnostics, Domain, diagnostics))
            return new(original, diagnostics.Concat(state.Diagnostics).Distinct().ToArray());

        if (sourceRevision != state.Script!.SourceRevision)
        {
            diagnostics.Add(Error("SOURCE-STALE", "The cutscene source changed. Reload the editor before staging."));
            return new(original, diagnostics);
        }

        if (updates is null || updates.Count == 0 || updates.Count > state.Script.Slots.Count)
        {
            diagnostics.Add(Error("SELECTION-INVALID", "Select one or more cutscene Pokémon."));
            return new(original, diagnostics);
        }

        var pending = original.PendingEdits.ToList();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (pending.Any(edit => edit.Domain == Domain && edit.Owner != sourceRevision))
        {
            diagnostics.Add(Error("SOURCE-STALE", "The staged cutscene selections refer to an earlier script. Discard them before staging new selections."));
            return new(original, diagnostics);
        }
        foreach (var update in updates)
        {
            var slot = state.Script.Slots.FirstOrDefault(slot => slot.Id == update?.SlotId);
            if (update is null || slot is null || !seen.Add(slot.Id)
                || !IsPokemonAvailable(state.Availability!, new(update.Species, update.Form)))
            {
                diagnostics.Add(Error("SELECTION-INVALID", "Choose an available Pokémon and form for each changed cutscene slot."));
                return new(original, diagnostics);
            }

            var pokemon = new ZaMainMission20Pokemon(update.Species, update.Form);
            pending.RemoveAll(edit => edit.Domain == Domain && edit.RecordId == slot.Id
                && edit.Field is LegacySpeciesField or PokemonField);
            if (slot.Pokemon == pokemon)
                continue;

            var value = string.Create(CultureInfo.InvariantCulture, $"{pokemon.Species}:{pokemon.Form}");
            pending.Add(new(Domain, $"{Label} {slot.Id} Pokémon = {value}", [state.Source!],
                slot.Id, PokemonField, value, sourceRevision));
        }

        return new(original with { PendingEdits = pending.ToArray() }, diagnostics);
    }

    internal ZaEditSessionValidation Validate(ProjectPaths paths, EditSession session)
    {
        using var reads = ZaWorkflowFileSource.BeginFreshReadScope(paths);
        var diagnostics = new List<ValidationDiagnostic>();
        _ = PrepareChanges(paths, session, diagnostics);
        return new(session, diagnostics.All(diagnostic => diagnostic.Severity != DiagnosticSeverity.Error), diagnostics.Distinct().ToArray());
    }

    internal ChangePlan CreateChangePlan(ProjectPaths paths, EditSession session, ZaOutputMode mode) =>
        ZaChangePlanSourceGuard.Capture(paths, session, () => CreateChangePlanCore(paths, session, mode), mode);

    private ChangePlan CreateChangePlanCore(ProjectPaths paths, EditSession session, ZaOutputMode mode)
    {
        var diagnostics = new List<ValidationDiagnostic>();
        var changes = PrepareChanges(paths, session, diagnostics);
        var plan = ZaEditSessionSupport.CreateSingleFileChangePlan(paths, session, Domain, ZaMainMission20Script.Path,
            Label, diagnostics.Distinct().ToArray(), mode);
        if (!plan.CanApply || changes is null || changes.Dialogue.Count == 0)
            return plan;

        var dialogue = changes.Dialogue.Select(write =>
        {
            var info = ZaWorkflowFileSource.CreatePlannedWrite(paths, write.Output.VirtualPath, write.Sources, mode);
            return new PlannedFileWrite(info.TargetRelativePath, info.Sources, info.ReplacesExistingOutput,
                "Use the selected Pokémon’s name in the post-battle dialogue.");
        });
        return plan with { Writes = plan.Writes.Concat(dialogue).ToArray() };
    }

    internal ApplyResult ApplyChangePlan(ProjectPaths paths, EditSession session, ChangePlan reviewedPlan, ZaOutputMode mode)
    {
        using var reads = ZaWorkflowFileSource.BeginFreshReadScope(paths);
        var current = CreateChangePlan(paths, session, mode);
        var diagnostics = current.Diagnostics.ToList();
        var written = new List<ProjectFileReference>();
        OutputApplyResult? transaction = null;
        if (!ZaEditSessionSupport.ReviewedPlanMatchesCurrentPlan(reviewedPlan, current))
            diagnostics.Add(Error("PLAN-STALE", "The cutscene source or output changed. Review the changes again."));

        if (diagnostics.All(diagnostic => diagnostic.Severity != DiagnosticSeverity.Error)
            && PrepareChanges(paths, session, diagnostics) is { } changes)
        {
            try
            {
                var writes = new List<ZaWorkflowFileWrite> { new(ZaMainMission20Script.Path, changes.Script.Write(changes.Pokemon)) };
                writes.AddRange(changes.Dialogue.Select(write => write.Output));
                transaction = ZaWorkflowFileSource.WriteBatch(paths, writes, mode,
                    revalidateReviewedState: () => ZaEditSessionSupport.ReviewedPlanMatchesCurrentPlan(
                        reviewedPlan, CreateChangePlan(paths, session, mode)));
                written.AddRange(writes.Select(write => ZaEditSessionSupport.GeneratedReference(write.VirtualPath, mode)));
                if (mode == ZaOutputMode.Standalone)
                    written.Add(ZaEditSessionSupport.GeneratedDescriptorReference());
            }
            catch (Exception exception) when (IsSourceFailure(exception))
            {
                if (exception is ZaOutputApplyNotCommittedException failed)
                    transaction = failed.Result;
                diagnostics.Add(Error("APPLY-FAILED", "The cutscene output could not be applied."));
            }
        }
        return ZaEditSessionSupport.CreateApplyResult(Guid.NewGuid().ToString("N"), DateTimeOffset.UtcNow,
            current, written, diagnostics, transaction);
    }

    private PreparedChanges? PrepareChanges(ProjectPaths paths, EditSession session, List<ValidationDiagnostic> diagnostics)
    {
        var project = workspace.Open(paths);
        var state = LoadState(project);
        if (!ZaEditSessionSupport.CanEdit(project, state.Summary, state.Diagnostics, Domain, diagnostics))
        {
            diagnostics.AddRange(state.Diagnostics);
            return null;
        }

        if (ResolveChanges(state, session, diagnostics) is not { } pokemon)
            return null;
        if (!pokemon.TryGetValue(ZaMainMission20Script.PostBattleSlot, out var selected))
            return new(state.Script!, pokemon, []);

        try
        {
            var slot = state.Script!.Slots.Single(slot => slot.Id == ZaMainMission20Script.PostBattleSlot);
            var dialogue = ZaMainMission20Dialogue.CreateWrites(project, files, state.Source!, slot, selected);
            return new(state.Script, pokemon, dialogue);
        }
        catch (Exception exception) when (IsSourceFailure(exception))
        {
            diagnostics.Add(Error("DIALOGUE-UNAVAILABLE", $"The post-battle dialogue could not be updated. {exception.Message}"));
            return null;
        }
    }

    private SourceState LoadState(OpenedProject project)
    {
        var summary = CreateSummary(project);
        if (summary.Availability == ZaWorkflowAvailability.Disabled)
            return new(summary, null, null, null, summary.Diagnostics);

        var diagnostics = new List<ValidationDiagnostic>();
        try
        {
            var baseline = files.ReadBase(project, ZaMainMission20Script.Path);
            var source = files.Read(project, ZaMainMission20Script.Path);
            var script = new ZaMainMission20Script(baseline.Bytes, source.Bytes);
            var availability = ZaPokemonAvailability.Load(project, files, diagnostics, Label);
            if (!availability.HasKnownAvailability)
                throw new InvalidDataException("The list of available Pokémon could not be read.");
            return new(summary, script, ZaWorkflowFileSource.CreateReference(source), availability, diagnostics);
        }
        catch (Exception exception) when (IsSourceFailure(exception))
        {
            diagnostics.Add(Error("SOURCE-UNAVAILABLE", "The cutscene could not be loaded. Check the Legends Z-A 2.0.2 source and the current mod output."));
            return new(summary with { Availability = ZaWorkflowAvailability.Disabled }, null, null, null, diagnostics);
        }
    }

    private static Dictionary<string, ZaMainMission20Pokemon>? ResolveChanges(SourceState state, EditSession session,
        List<ValidationDiagnostic> diagnostics)
    {
        var changes = new Dictionary<string, ZaMainMission20Pokemon>(StringComparer.Ordinal);
        foreach (var edit in session.PendingEdits)
        {
            if (edit.Domain != Domain || edit.RecordId is null
                || edit.Owner != state.Script!.SourceRevision || edit.Sources.Count != 1
                || edit.Sources[0].RelativePath != state.Source!.RelativePath
                || !state.Script.Slots.Any(slot => slot.Id == edit.RecordId)
                || !TryReadPendingPokemon(edit, out var pokemon)
                || !IsPokemonAvailable(state.Availability!, pokemon) || !changes.TryAdd(edit.RecordId, pokemon))
            {
                diagnostics.Add(Error("SESSION-INVALID", "The staged cutscene selections are invalid or out of date. Stage the selections again."));
                return null;
            }
        }

        if (changes.Count != 0)
            return changes;

        diagnostics.Add(Error("SESSION-EMPTY", "Stage cutscene Pokémon before reviewing changes."));
        return null;
    }

    private static bool TryReadPendingPokemon(PendingEdit edit, out ZaMainMission20Pokemon pokemon)
    {
        pokemon = default;
        var value = edit.NewValue.AsSpan();
        var separator = value.IndexOf(':');
        var form = 0;
        switch (edit.Field)
        {
            case LegacySpeciesField:
                break;
            case PokemonField when separator > 0
                && ushort.TryParse(value[(separator + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var parsedForm):
                form = parsedForm;
                value = value[..separator];
                break;
            default:
                return false;
        }

        if (!ushort.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var species))
            return false;
        pokemon = new(species, form);
        return true;
    }

    private static bool IsPokemonAvailable(ZaPokemonAvailability availability, ZaMainMission20Pokemon pokemon) =>
        pokemon.Species is > 0 and <= ushort.MaxValue && pokemon.Form is >= 0 and <= ushort.MaxValue
        && availability.IsPresentSpeciesForm(pokemon.Species, pokemon.Form);

    private static bool IsSourceFailure(Exception exception) =>
        exception is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException;

    private static ValidationDiagnostic Error(string code, string message) =>
        new(DiagnosticSeverity.Error, message, $"romfs/{ZaMainMission20Script.Path}", Domain) { Code = $"KM-ZA-MAIN-MISSION-20-{code}" };

    private sealed record PreparedChanges(ZaMainMission20Script Script, Dictionary<string, ZaMainMission20Pokemon> Pokemon,
        IReadOnlyList<ZaMainMission20Dialogue.DialogueWrite> Dialogue);

    private sealed record SourceState(ZaWorkflowSummary Summary, ZaMainMission20Script? Script,
        ProjectFileReference? Source, ZaPokemonAvailability? Availability, IReadOnlyList<ValidationDiagnostic> Diagnostics)
    {
        internal ZaMainMission20Workflow ToWorkflow(OpenedProject project, ZaWorkflowFileSource files)
        {
            if (Script is null || Availability is null)
                return new(Summary, "", "", [], [], Diagnostics);

            var diagnostics = Diagnostics.ToList();
            var labels = ZaTextLabelLookup.Load(project, files, diagnostics, project.Paths);
            var options = Availability.CreateSpeciesOptions(labels.PokemonNameCount, labels.Pokemon, includeNone: false)
                .Select(option => new ZaMainMission20SpeciesOption(option.Value, option.Label,
                    Availability.CreateFormOptions(option.Value, form => new ZaMainMission20FormOption(form,
                        ZaLabels.PokemonFormLabel(option.Value, form, labels.Pokemon(option.Value))))))
                .ToArray();
            var title = ZaMissionCatalog.TryGetMainMission(20, out var mission) ? labels.MissionTitle(mission) : Label;
            return new(Summary, Script.SourceRevision, title, Script.Slots, options, diagnostics);
        }
    }
}
