// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using KM.Core.Diagnostics;
using KM.Core.Editing;
using KM.Core.Files;
using KM.Core.Output;
using KM.Core.Projects;
using KM.ZA.Data;
using KM.ZA.Workflows;

namespace KM.ZA.SideMissions;

public readonly record struct ZaSideMission70Pokemon(int Species, int Form);
public sealed record ZaSideMission70Slot(string Id, ZaSideMission70Pokemon Pokemon, ZaSideMission70Pokemon OriginalPokemon, bool NeedsSceneSync);
public sealed record ZaSideMission70FormOption(int Value, string Label);
public sealed record ZaSideMission70SpeciesOption(int Value, string Label, IReadOnlyList<ZaSideMission70FormOption> FormOptions);
public sealed record ZaSideMission70Update(string SlotId, int Species, int Form = 0);
public sealed record ZaSideMission70Workflow(ZaWorkflowSummary Summary, string SourceRevision,
    string MissionTitle, IReadOnlyList<ZaSideMission70Slot> Slots,
    IReadOnlyList<ZaSideMission70SpeciesOption> SpeciesOptions, IReadOnlyList<ValidationDiagnostic> Diagnostics);
public sealed record ZaSideMission70EditResult(EditSession Session,
    IReadOnlyList<ValidationDiagnostic> Diagnostics);

internal sealed class ZaSideMission70WorkflowService(ProjectWorkspaceService workspace, ZaWorkflowFileSource files)
{
    internal const string Domain = "workflow.side-mission-70";
    private const string Label = "Side Mission 70";
    private const string Description = "Replace the two overworld Pokémon in Side Mission 70.";
    private const string PokemonField = "species-form";
    private const string Path = ZaDataPaths.PokemonDataArray;
    private const string ArbokSlot = "arbok";
    // Ev_sub_025_020 spawns AABOKKU again after the first grunt battle.
    private static readonly ZaEventScript.ActorCall PostBattleArbok = new(0x469960, 0x0281, 0x0301);
    private const int MissionInternalId = 25;
    private const int MaximumTableRecords = 100_000;
    private const int MaximumNestedRecords = 1_000_000;

    private static readonly (string Slot, string Row, int VanillaSpecies)[] Actors =
    [
        (ArbokSlot, "npc_pokemon_sub025_002", 24),
        ("glalie", "npc_pokemon_sub025_001", 362)
    ];

    internal ZaWorkflowSummary CreateSummary(OpenedProject project) =>
        ZaWorkflowSupport.CreateSummary(project, ZaWorkflowIds.SideMission70, Label, Description);

    internal ZaSideMission70Workflow Load(ProjectPaths paths)
    {
        var project = workspace.Open(paths);
        return LoadState(project).ToWorkflow(project, files);
    }

    internal ZaSideMission70EditResult Stage(ProjectPaths paths, EditSession? session, string sourceRevision,
        IReadOnlyList<ZaSideMission70Update?>? updates)
    {
        using var reads = ZaWorkflowFileSource.BeginFreshReadScope(paths);
        workspace.ClearMemoryCache();
        var project = workspace.Open(paths);
        var state = LoadState(project);
        var original = session ?? EditSession.Start();
        var diagnostics = new List<ValidationDiagnostic>();
        if (!ZaEditSessionSupport.CanEdit(project, state.Summary, state.Diagnostics, Domain, diagnostics))
            return new(original, diagnostics.Concat(state.Diagnostics).Distinct().ToArray());

        if (sourceRevision != state.SourceRevision)
        {
            diagnostics.Add(Error("SOURCE-STALE", "The overworld Pokémon source changed. Reload the editor before staging."));
            return new(original, diagnostics);
        }

        if (updates is null || updates.Count == 0 || updates.Count > state.Slots.Count)
        {
            diagnostics.Add(Error("SELECTION-INVALID", "Select one or more overworld Pokémon."));
            return new(original, diagnostics);
        }

        var pending = original.PendingEdits.ToList();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (pending.Any(edit => edit.Domain == Domain && edit.Owner != sourceRevision))
        {
            diagnostics.Add(Error("SOURCE-STALE", "The staged selections refer to an earlier version of the overworld Pokémon data. Discard them before staging new selections."));
            return new(original, diagnostics);
        }
        foreach (var update in updates)
        {
            var slot = state.Slots.FirstOrDefault(slot => slot.Id == update?.SlotId);
            if (update is null || slot is null || !seen.Add(slot.Id)
                || !IsPokemonAvailable(state.Availability!, new(update.Species, update.Form)))
            {
                diagnostics.Add(Error("SELECTION-INVALID", "Choose an available Pokémon and form for each changed overworld slot."));
                return new(original, diagnostics);
            }

            var pokemon = new ZaSideMission70Pokemon(update.Species, update.Form);
            pending.RemoveAll(edit => edit.Domain == Domain && edit.RecordId == slot.Id
                && edit.Field == PokemonField);
            if (slot.Pokemon == pokemon && !slot.NeedsSceneSync)
                continue;

            var value = string.Create(CultureInfo.InvariantCulture, $"{pokemon.Species}:{pokemon.Form}");
            pending.Add(new(Domain, $"{Label} {slot.Id} Pokémon = {value}", state.GetSources(slot.Id),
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
        var primaryPath = changes is { FieldPokemon.Count: 0 } ? ZaEventScript.Path : Path;
        var plan = ZaEditSessionSupport.CreateSingleFileChangePlan(paths, session, Domain, primaryPath,
            Label, diagnostics.Distinct().ToArray(), mode);
        if (!plan.CanApply || changes is not { ScenePokemon: not null, FieldPokemon.Count: > 0 })
            return plan;

        var script = ZaWorkflowFileSource.CreatePlannedWrite(paths, ZaEventScript.Path, [changes.ScriptSource], mode);
        return plan with
        {
            Writes = plan.Writes.Append(new PlannedFileWrite(script.TargetRelativePath, script.Sources,
                script.ReplacesExistingOutput, "Use the selected Pokémon in the first post-battle scene.")).ToArray()
        };
    }

    internal ApplyResult ApplyChangePlan(ProjectPaths paths, EditSession session, ChangePlan reviewedPlan, ZaOutputMode mode)
    {
        using var reads = ZaWorkflowFileSource.BeginFreshReadScope(paths);
        var current = CreateChangePlan(paths, session, mode);
        var diagnostics = current.Diagnostics.ToList();
        var written = new List<ProjectFileReference>();
        OutputApplyResult? transaction = null;
        if (!ZaEditSessionSupport.ReviewedPlanMatchesCurrentPlan(reviewedPlan, current))
            diagnostics.Add(Error("PLAN-STALE", "The overworld Pokémon source or output changed. Review the changes again."));

        if (diagnostics.All(diagnostic => diagnostic.Severity != DiagnosticSeverity.Error)
            && PrepareChanges(paths, session, diagnostics) is { } changes)
        {
            try
            {
                var writes = new List<ZaWorkflowFileWrite>();
                foreach (var (slot, pokemon) in changes.FieldPokemon)
                {
                    var row = changes.Rows[slot];
                    row.DevNo = pokemon.Species;
                    row.FormNo = pokemon.Form;
                }
                if (changes.FieldPokemon.Count > 0)
                    writes.Add(new(Path, changes.Document.Write()));
                if (changes.ScenePokemon is { } scene)
                {
                    var scriptBytes = changes.Script.CopyBytes();
                    ZaEventScript.WriteActor(scriptBytes, PostBattleArbok, scene.Species, scene.Form);
                    writes.Add(new(ZaEventScript.Path, scriptBytes));
                }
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
                diagnostics.Add(Error("APPLY-FAILED", "The overworld Pokémon output could not be applied."));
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

        var field = pokemon.Where(change => ReadPokemon(state.Rows[change.Key]) != change.Value)
            .ToDictionary(StringComparer.Ordinal);
        ZaSideMission70Pokemon? scene = pokemon.TryGetValue(ArbokSlot, out var arbok) && arbok != state.ScenePokemon
            ? arbok
            : null;
        if (field.Count == 0 && scene is null)
        {
            diagnostics.Add(Error("SESSION-EMPTY", "Stage overworld Pokémon before reviewing changes."));
            return null;
        }

        return new(state.Document!, state.Rows, field, state.Script!, state.ScriptSource!, scene);
    }

    private SourceState LoadState(OpenedProject project)
    {
        var summary = CreateSummary(project);
        if (summary.Availability == ZaWorkflowAvailability.Disabled)
            return new(summary, "", [], new Dictionary<string, ZaPokemonDataEntry>(), null, null, null, null, default, null, summary.Diagnostics);

        var diagnostics = new List<ValidationDiagnostic>();
        try
        {
            var baseline = ReadDocument(files.ReadBase(project, Path));
            var source = files.Read(project, Path);
            var document = ReadDocument(source);
            var baseScript = files.ReadBase(project, ZaEventScript.Path);
            var scriptSource = files.Read(project, ZaEventScript.Path);
            var script = new ZaEventScript(baseScript.Bytes, scriptSource.Bytes);
            var (currentScene, originalScene) = script.ReadActor(PostBattleArbok);
            if (originalScene != (24, 0))
                throw new InvalidDataException("The base Side Mission 70 cutscene actor is unsupported.");

            var scenePokemon = new ZaSideMission70Pokemon(currentScene.Species, currentScene.Form);
            var rows = new Dictionary<string, ZaPokemonDataEntry>(StringComparer.Ordinal);
            var slots = new List<ZaSideMission70Slot>(Actors.Length);
            foreach (var (slot, rowId, species) in Actors)
            {
                var original = ReadPokemon(FindActor(baseline, rowId));
                if (original != new ZaSideMission70Pokemon(species, 0))
                    throw new InvalidDataException("The base Side Mission 70 actor data is unsupported.");

                var row = FindActor(document, rowId);
                rows.Add(slot, row);
                var pokemon = ReadPokemon(row);
                slots.Add(new(slot, pokemon, original, slot == ArbokSlot && pokemon != scenePokemon));
            }

            var availability = ZaPokemonAvailability.Load(project, files, diagnostics, Label);
            if (!availability.HasKnownAvailability)
                throw new InvalidDataException("The list of available Pokémon could not be read.");

            // Other Z-A workflows can write different actors in these files in the same transaction.
            var actorSelections = string.Join('|', slots.Select(slot => string.Create(CultureInfo.InvariantCulture,
                $"{slot.Id}:{slot.Pokemon.Species}:{slot.Pokemon.Form}")).Append(string.Create(CultureInfo.InvariantCulture,
                $"scene:{scenePokemon.Species}:{scenePokemon.Form}")));
            var revision = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(actorSelections)));
            return new(summary, revision, slots, rows, document, ZaWorkflowFileSource.CreateReference(source),
                script, ZaWorkflowFileSource.CreateReference(scriptSource), scenePokemon, availability, diagnostics);
        }
        catch (Exception exception) when (IsSourceFailure(exception))
        {
            diagnostics.Add(Error("SOURCE-UNAVAILABLE", "The overworld Pokémon could not be loaded. Check the Legends Z-A 2.0.2 source and the current mod output."));
            return new(summary with { Availability = ZaWorkflowAvailability.Disabled }, "", [],
                new Dictionary<string, ZaPokemonDataEntry>(), null, null, null, null, default, null, diagnostics);
        }
    }

    private static ZaPokemonDataEntry FindActor(ZaPokemonDataDocument document, string id) =>
        document.Entries.Single(row => row.Id == id);

    private static ZaPokemonDataDocument ReadDocument(ZaWorkflowFile source) =>
        ZaPokemonDataDocument.Parse(source.Bytes, MaximumTableRecords, MaximumNestedRecords);

    private static ZaSideMission70Pokemon ReadPokemon(ZaPokemonDataEntry row)
    {
        if (row.DevNo is <= 0 or > ushort.MaxValue || row.FormNo is < 0 or > ushort.MaxValue)
            throw new InvalidDataException("A Side Mission 70 actor has an invalid Pokémon.");
        return new(row.DevNo, row.FormNo);
    }

    private static Dictionary<string, ZaSideMission70Pokemon>? ResolveChanges(SourceState state, EditSession session,
        List<ValidationDiagnostic> diagnostics)
    {
        var changes = new Dictionary<string, ZaSideMission70Pokemon>(StringComparer.Ordinal);
        foreach (var edit in session.PendingEdits)
        {
            if (edit.Domain != Domain || edit.RecordId is null
                || edit.Owner != state.SourceRevision
                || !edit.Sources.Select(source => source.RelativePath)
                    .SequenceEqual(state.GetSources(edit.RecordId).Select(source => source.RelativePath))
                || !state.Slots.Any(slot => slot.Id == edit.RecordId)
                || !TryReadPendingPokemon(edit, out var pokemon)
                || !IsPokemonAvailable(state.Availability!, pokemon) || !changes.TryAdd(edit.RecordId, pokemon))
            {
                diagnostics.Add(Error("SESSION-INVALID", "The staged overworld selections are invalid or out of date. Stage the selections again."));
                return null;
            }
        }

        if (changes.Count != 0)
            return changes;

        diagnostics.Add(Error("SESSION-EMPTY", "Stage overworld Pokémon before reviewing changes."));
        return null;
    }

    private static bool TryReadPendingPokemon(PendingEdit edit, out ZaSideMission70Pokemon pokemon)
    {
        pokemon = default;
        var value = edit.NewValue.AsSpan();
        var separator = value.IndexOf(':');
        if (edit.Field != PokemonField || separator < 1
            || !ushort.TryParse(value[..separator], NumberStyles.None, CultureInfo.InvariantCulture, out var species)
            || !ushort.TryParse(value[(separator + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var form))
            return false;
        pokemon = new(species, form);
        return true;
    }

    private static bool IsPokemonAvailable(ZaPokemonAvailability availability, ZaSideMission70Pokemon pokemon) =>
        pokemon.Species is > 0 and <= ushort.MaxValue && pokemon.Form is >= 0 and <= ushort.MaxValue
        && availability.IsPresentSpeciesForm(pokemon.Species, pokemon.Form);

    private static bool IsSourceFailure(Exception exception) =>
        exception is IOException or InvalidDataException or UnauthorizedAccessException or SecurityException
            or ArgumentException or InvalidOperationException or NotSupportedException or IndexOutOfRangeException or OverflowException;

    private static ValidationDiagnostic Error(string code, string message) =>
        new(DiagnosticSeverity.Error, message, $"romfs/{Path}", Domain) { Code = $"KM-ZA-SIDE-MISSION-70-{code}" };

    private sealed record PreparedChanges(ZaPokemonDataDocument Document,
        IReadOnlyDictionary<string, ZaPokemonDataEntry> Rows, Dictionary<string, ZaSideMission70Pokemon> FieldPokemon,
        ZaEventScript Script, ProjectFileReference ScriptSource, ZaSideMission70Pokemon? ScenePokemon);

    private sealed record SourceState(ZaWorkflowSummary Summary, string SourceRevision,
        IReadOnlyList<ZaSideMission70Slot> Slots, IReadOnlyDictionary<string, ZaPokemonDataEntry> Rows,
        ZaPokemonDataDocument? Document, ProjectFileReference? Source, ZaEventScript? Script,
        ProjectFileReference? ScriptSource, ZaSideMission70Pokemon ScenePokemon, ZaPokemonAvailability? Availability,
        IReadOnlyList<ValidationDiagnostic> Diagnostics)
    {
        internal IReadOnlyList<ProjectFileReference> GetSources(string slotId) =>
            slotId == ArbokSlot ? [Source!, ScriptSource!] : [Source!];

        internal ZaSideMission70Workflow ToWorkflow(OpenedProject project, ZaWorkflowFileSource files)
        {
            if (Availability is null)
                return new(Summary, "", "", [], [], Diagnostics);

            var diagnostics = Diagnostics.ToList();
            var labels = ZaTextLabelLookup.Load(project, files, diagnostics, project.Paths);
            var options = Availability.CreateSpeciesOptions(labels.PokemonNameCount, labels.Pokemon, includeNone: false)
                .Select(option => new ZaSideMission70SpeciesOption(option.Value, option.Label,
                    Availability.CreateFormOptions(option.Value, form => new ZaSideMission70FormOption(form,
                        ZaLabels.PokemonFormLabel(option.Value, form, labels.Pokemon(option.Value))))))
                .ToArray();
            var title = ZaMissionCatalog.TryGetSideMissionByInternalId(MissionInternalId, out var mission) ? labels.MissionTitle(mission) : Label;
            return new(Summary, SourceRevision, title, Slots, options, diagnostics);
        }
    }
}
