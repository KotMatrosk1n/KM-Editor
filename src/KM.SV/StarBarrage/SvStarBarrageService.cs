// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json;
using Google.FlatBuffers;
using KM.Core.Diagnostics;
using KM.Core.Editing;
using KM.Core.Files;
using KM.Core.Output;
using KM.Core.Pokemon;
using KM.Core.Projects;
using KM.Core.Semantics;
using KM.Formats.SV.StarBarrage;
using KM.SV.Data;
using KM.SV.Workflows;

namespace KM.SV.StarBarrage;

public sealed record SvStarBarrageOption(ushort SpeciesId, uint FormId, string SpeciesLabel, string FormLabel);
public sealed record SvStarBarrageUpdate(string RowId, ushort SpeciesId, uint FormId);
public sealed record SvStarBarrageWorkflow(SvWorkflowSummary Summary, string SourceRevision,
    IReadOnlyList<SvStarBarrageRow> Rows, IReadOnlyList<SvStarBarrageOption> Options,
    IReadOnlyList<ValidationDiagnostic> Diagnostics);
public sealed record SvStarBarrageEditResult(SvStarBarrageWorkflow Workflow, EditSession Session,
    IReadOnlyList<ValidationDiagnostic> Diagnostics);

internal sealed class SvStarBarrageService(ProjectWorkspaceService projects)
{
    public const string Domain = "workflow.starBarrage";
    private const string PokemonPath = "world/data/ajito/AjitoPokemon/AjitoPokemon_array.bin";
    private const string UnitPath = "world/data/ajito/AjitoUnit/AjitoUnit_array.bin";
    private const int MaximumUpdates = SvStarBarrageDocument.MaximumRows;
    private const string PokemonField = "pokemon";
    private static readonly string[] Squads = ["Schedar Squad", "Segin Squad", "Ruchbah Squad", "Caph Squad", "Navi Squad"];
    private readonly SvWorkflowFileSource files = new(bypassReusableBaseCache: true);
    private sealed record Intent(string Revision, ushort SpeciesId, uint FormId);
    private sealed record Source(SvStarBarrageDocument Document,
        IReadOnlyDictionary<SvStarBarragePokemon, SvStarBarrageOption> Options, ProjectFileReference[] References);
    private sealed record Prepared(ChangePlan Plan, IReadOnlyList<SvWorkflowFileWrite> Writes);

    public SvWorkflowSummary CreateSummary(OpenedProject project) => SvWorkflowSupport.CreateSummary(
        project, "starBarrage", "Star Barrage", "Edit the original and rematch Pokémon rosters for all five Team Star squads.");

    public SvStarBarrageWorkflow Load(ProjectPaths paths, EditSession? session = null)
    {
        using var fresh = SvWorkflowFileSource.BeginFreshReadScope(paths);
        var project = projects.Open(paths);
        var summary = CreateSummary(project);
        var diagnostics = summary.Diagnostics.ToList();
        if (!SvWorkflowFileSource.IsScarletViolet(paths.SelectedGame) || summary.Availability == SvWorkflowAvailability.Disabled)
            return new(summary, "", [], [], diagnostics);
        try
        {
            var source = Read(project, diagnostics);
            var changes = Resolve(source, session?.PendingEdits.Where(edit => edit.Domain == Domain) ?? [], diagnostics);
            return ToWorkflow(summary, source, changes, diagnostics);
        }
        catch (Exception exception) when (IsSourceFailure(exception))
        {
            diagnostics.Add(Error("Star Barrage data could not be read. Check the selected source and reload the editor.", "source"));
            return new(summary with { Availability = SvWorkflowAvailability.Disabled }, "", [], [], diagnostics);
        }
    }

    public SvStarBarrageEditResult Stage(ProjectPaths paths, EditSession? session,
        string revision, IReadOnlyList<SvStarBarrageUpdate> updates)
    {
        using var fresh = SvWorkflowFileSource.BeginFreshReadScope(paths);
        var current = session ?? EditSession.Start();
        var project = projects.Open(paths);
        var summary = CreateSummary(project);
        var diagnostics = new List<ValidationDiagnostic>();
        try
        {
            if (SvEditSessionSupport.CanEdit(project, summary, [], Domain, diagnostics))
            {
                var source = Read(project, diagnostics);
                if (revision != source.Document.Revision)
                    diagnostics.Add(Error("Star Barrage data changed. Reload before staging.", "sourceRevision"));
                if (updates.Count is < 1 or > MaximumUpdates || updates.Select(update => update.RowId).Distinct().Count() != updates.Count)
                    diagnostics.Add(Error("Select a valid set of Star Barrage roster entries.", "session"));
                if (!HasErrors(diagnostics))
                {
                    var edits = current.PendingEdits.ToList();
                    var rows = source.Document.Rows.ToDictionary(row => row.Id, StringComparer.Ordinal);
                    foreach (var update in updates)
                    {
                        var pokemon = new SvStarBarragePokemon(update.SpeciesId, update.FormId);
                        if (!rows.TryGetValue(update.RowId, out var row)
                            || !source.Options.TryGetValue(pokemon, out var option))
                        {
                            diagnostics.Add(Error("Select an available Pokémon and form for this Star Barrage roster.", PokemonField));
                            continue;
                        }
                        edits.RemoveAll(edit => edit.Domain == Domain && edit.RecordId == row.Id && edit.Field == PokemonField);
                        if (pokemon == row.Pokemon) continue;
                        var phase = row.Rematch ? "Rematch" : "Original";
                        var replacement = pokemon.FormId == 0 ? option.SpeciesLabel : $"{option.SpeciesLabel} ({option.FormLabel})";
                        edits.Add(new(Domain, $"{Squads[row.Squad]} ({phase}): {replacement}", source.References,
                            row.Id, PokemonField, JsonSerializer.Serialize(new Intent(source.Document.Revision, pokemon.SpeciesId, pokemon.FormId))));
                    }
                    var changes = Resolve(source, edits.Where(edit => edit.Domain == Domain), diagnostics);
                    if (!HasErrors(diagnostics))
                        return new(ToWorkflow(summary, source, changes, diagnostics), current with { PendingEdits = edits }, diagnostics);
                }
            }
        }
        catch (Exception exception) when (IsSourceFailure(exception))
        {
            diagnostics.Add(Error("Star Barrage changes could not be staged. Reload the editor and try again.", "source"));
        }
        return new(Load(paths, current), current, diagnostics);
    }

    public SvEditSessionValidation Validate(ProjectPaths paths, EditSession session)
    {
        using var fresh = SvWorkflowFileSource.BeginFreshReadScope(paths);
        var diagnostics = new List<ValidationDiagnostic>();
        ReadChanges(paths, session, diagnostics);
        return new(session, !HasErrors(diagnostics), diagnostics);
    }

    public ChangePlan CreateChangePlan(ProjectPaths paths, EditSession session, SvOutputMode mode) =>
        Prepare(paths, session, mode).Plan;

    public ApplyResult ApplyChangePlan(ProjectPaths paths, EditSession session, ChangePlan reviewed, SvOutputMode mode)
    {
        using var outputLock = SvWorkflowFileSource.AcquireOutputLock(paths);
        using var fresh = SvWorkflowFileSource.BeginFreshReadScope(paths);
        var prepared = Prepare(paths, session, mode);
        var diagnostics = prepared.Plan.Diagnostics.ToList();
        var written = new List<ProjectFileReference>();
        OutputApplyResult? transaction = null;
        if (!ChangePlanReview.Matches(reviewed, prepared.Plan))
            diagnostics.Add(Error("The Star Barrage review is stale. Review Changes again before applying.", "sourceRevision"));
        if (!HasErrors(diagnostics))
        {
            try
            {
                var context = new SvOutputApplyContext(OutputReviewFingerprint.FromChangePlan(prepared.Plan),
                    new OwnershipOwnerId("workflow.sv.star-barrage"), [new OutputApplyOrigin(OutputApplyOriginKind.Workflow, Domain)])
                { HistoryDetails = OutputHistoryDetails.Capture(session.PendingEdits) };
                transaction = SvWorkflowFileSource.WriteBatch(paths, prepared.Writes, mode, context,
                    () => ChangePlanReview.Matches(reviewed, CreateChangePlan(paths, session, mode)));
                written.AddRange(prepared.Writes.Select(write => SvEditSessionSupport.GeneratedReference(write.VirtualPath, mode)));
                if (mode == SvOutputMode.Standalone) written.Add(SvEditSessionSupport.GeneratedDescriptorReference());
            }
            catch (SvOutputApplyNotCommittedException exception)
            {
                transaction = exception.Result;
                diagnostics.Add(Error("Star Barrage output could not be written. Review the output status before retrying.", "output"));
            }
            catch (Exception exception) when (IsSourceFailure(exception))
            {
                diagnostics.Add(Error("Star Barrage output could not be written. Review the output status before retrying.", "output"));
            }
        }
        return SvEditSessionSupport.CreateApplyResult(Guid.NewGuid().ToString("N"), DateTimeOffset.UtcNow,
            prepared.Plan, written, diagnostics, transaction);
    }

    private Prepared Prepare(ProjectPaths paths, EditSession session, SvOutputMode mode)
    {
        using var fresh = SvWorkflowFileSource.BeginFreshReadScope(paths);
        var diagnostics = new List<ValidationDiagnostic>();
        var writes = new List<SvWorkflowFileWrite>();
        var targets = new List<PlannedFileWrite>();
        var (source, changes) = ReadChanges(paths, session, diagnostics);
        if (source is not null && !HasErrors(diagnostics))
        {
            try
            {
                var output = source.Document.Write(changes);
                writes.Add(new(UnitPath, output.Units));
                if (output.Pokemon is not null) writes.Add(new(PokemonPath, output.Pokemon));
                foreach (var write in writes)
                {
                    var target = SvWorkflowFileSource.CreatePlannedWrite(paths, write.VirtualPath, source.References, mode);
                    targets.Add(new(target.TargetRelativePath, target.Sources, target.ReplacesExistingOutput,
                        "Apply Star Barrage roster changes."));
                }
                if (mode == SvOutputMode.Standalone)
                {
                    var target = SvWorkflowFileSource.CreateDescriptorPlannedWrite(paths);
                    targets.Add(new(target.TargetRelativePath, target.Sources, target.ReplacesExistingOutput,
                        "Register Star Barrage LayeredFS output."));
                }
            }
            catch (Exception exception) when (IsSourceFailure(exception))
            {
                diagnostics.Add(Error("Star Barrage output could not be prepared.", "output"));
                targets.Clear();
            }
        }
        return new(SvChangePlanSourceGuard.Capture(paths, session, new ChangePlan(session.Id, targets, diagnostics), mode), writes);
    }

    private (Source? Source, Dictionary<string, SvStarBarragePokemon> Changes) ReadChanges(
        ProjectPaths paths, EditSession session, List<ValidationDiagnostic> diagnostics)
    {
        try
        {
            var project = projects.Open(paths);
            if (!SvEditSessionSupport.CanEdit(project, CreateSummary(project), [], Domain, diagnostics))
                return (null, []);
            if (session.PendingEdits.Count is < 1 or > MaximumUpdates)
            {
                diagnostics.Add(Error("Stage Star Barrage roster changes before review.", "session"));
                return (null, []);
            }
            var source = Read(project, diagnostics);
            return (source, Resolve(source, session.PendingEdits, diagnostics));
        }
        catch (Exception exception) when (IsSourceFailure(exception))
        {
            diagnostics.Add(Error("Star Barrage changes could not be validated against the current source.", "source"));
            return (null, []);
        }
    }

    private Source Read(OpenedProject project, List<ValidationDiagnostic> diagnostics)
    {
        var pokemon = files.Read(project, PokemonPath);
        var units = files.Read(project, UnitPath);
        var personal = files.Read(project, SvDataPaths.PersonalArray);
        var document = new SvStarBarrageDocument(pokemon.Bytes, units.Bytes);
        var labels = SvTextLabelLookup.LoadPokemonNames(project, files, diagnostics, project.Paths);
        var table = global::personal_table.GetRootAspersonal_table(new ByteBuffer(personal.Bytes));
        files.EnsureBoundedTableCount(table.EntryLength, "The S/V personal table");
        var options = new Dictionary<SvStarBarragePokemon, SvStarBarrageOption>();
        for (var index = 0; index < table.EntryLength; index++)
        {
            if (table.Entry(index) is not { IsPresent: true, Species: { Species: > 0 } identity }) continue;
            var id = new SvStarBarragePokemon(identity.Species, identity.Form);
            var name = labels.Pokemon(id.SpeciesId);
            var form = (id.FormId == 0
                ? PokemonFormLabels.ResolveBaseFormLabel(id.SpeciesId, name, PokemonFormLabelFamily.ScarletViolet)
                : PokemonFormLabels.ResolveFormLabel(id.SpeciesId, name, checked((int)id.FormId), PokemonFormLabelFamily.ScarletViolet))
                ?? (id.FormId == 0 ? "Base" : FormattableString.Invariant($"Form {id.FormId}"));
            options.TryAdd(id, new(id.SpeciesId, id.FormId, name, form));
        }
        if (options.Count == 0) throw new InvalidDataException("No Scarlet/Violet Pokémon are available.");
        return new(document, options,
            [SvWorkflowFileSource.CreateReference(pokemon), SvWorkflowFileSource.CreateReference(units)]);
    }

    private static Dictionary<string, SvStarBarragePokemon> Resolve(Source source, IEnumerable<PendingEdit> edits,
        List<ValidationDiagnostic> diagnostics)
    {
        var rows = source.Document.Rows.ToDictionary(row => row.Id, StringComparer.Ordinal);
        var changes = new Dictionary<string, SvStarBarragePokemon>(StringComparer.Ordinal);
        foreach (var edit in edits)
        {
            if (edit.Domain != Domain || edit.Field != PokemonField || edit.RecordId is null
                || !rows.TryGetValue(edit.RecordId, out var row)
                || edit.NewValue is not { Length: > 0 and <= 256 } || !edit.Sources.SequenceEqual(source.References))
            {
                diagnostics.Add(Error("The staged Star Barrage source changed. Reload and stage again.", "sourceRevision"));
                continue;
            }
            Intent? intent;
            try { intent = JsonSerializer.Deserialize<Intent>(edit.NewValue); }
            catch (JsonException) { intent = null; }
            if (intent is null || intent.Revision != source.Document.Revision)
            {
                diagnostics.Add(Error("The staged Star Barrage source changed. Reload and stage again.", "sourceRevision"));
                continue;
            }
            var pokemon = new SvStarBarragePokemon(intent.SpeciesId, intent.FormId);
            if (pokemon == row.Pokemon || !source.Options.ContainsKey(pokemon) || !changes.TryAdd(row.Id, pokemon))
                diagnostics.Add(Error("Select one valid replacement per Star Barrage roster entry.", PokemonField));
        }
        return changes;
    }

    private static SvStarBarrageWorkflow ToWorkflow(SvWorkflowSummary summary, Source source,
        IReadOnlyDictionary<string, SvStarBarragePokemon> changes, IReadOnlyList<ValidationDiagnostic> diagnostics) =>
        new(summary, source.Document.Revision, source.Document.Rows.Select(row => changes.TryGetValue(row.Id, out var pokemon)
            ? row with { Pokemon = pokemon } : row).ToArray(),
            source.Options.Values.OrderBy(option => option.SpeciesId).ThenBy(option => option.FormId).ToArray(), diagnostics);

    private static bool HasErrors(IEnumerable<ValidationDiagnostic> diagnostics) =>
        diagnostics.Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

    private static bool IsSourceFailure(Exception exception) => exception is IOException or InvalidDataException
        or UnauthorizedAccessException or InvalidOperationException or ArgumentException or OverflowException;

    private static ValidationDiagnostic Error(string message, string field) =>
        new(DiagnosticSeverity.Error, message, Domain: Domain, Field: field)
        {
            Code = field switch
            {
                "sourceRevision" => "KM-SV-STAR-BARRAGE-SOURCE-STALE",
                "source" => "KM-SV-STAR-BARRAGE-SOURCE-UNAVAILABLE",
                "output" => "KM-SV-STAR-BARRAGE-OUTPUT-FAILED",
                _ => "KM-SV-STAR-BARRAGE-EDIT-INVALID",
            },
        };
}
