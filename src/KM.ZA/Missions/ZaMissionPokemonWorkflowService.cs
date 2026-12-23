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

namespace KM.ZA.Missions;

public sealed record ZaMissionPokemonFormOption(int Value, string Label);
public sealed record ZaMissionPokemonSpeciesOption(int Value, string Label, IReadOnlyList<ZaMissionPokemonFormOption> FormOptions,
    string? SpriteName = null);
public sealed record ZaMissionPokemonUpdate(string SlotId, int Species, int Form, bool? Alpha);
public sealed record ZaMissionPokemonWorkflow(ZaWorkflowSummary Summary, string SourceRevision, string MissionTitle,
    IReadOnlyList<ZaMissionPokemonSlot> Slots, IReadOnlyList<ZaMissionPokemonSpeciesOption> SpeciesOptions,
    IReadOnlyList<ValidationDiagnostic> Diagnostics);
public sealed record ZaMissionPokemonEditResult(EditSession Session, IReadOnlyList<ValidationDiagnostic> Diagnostics);

internal sealed class ZaMissionPokemonWorkflowService(ProjectWorkspaceService workspace, ZaWorkflowFileSource files, string id)
{
    internal const string Main35 = "workflow.main-mission-35";
    internal const string Side96 = "workflow.side-mission-96";
    internal const string Side103 = "workflow.side-mission-103";
    internal const string EndgameScenes = "workflow.endgame-scenes";
    internal const string Side104 = "workflow.side-mission-104";
    internal const string Side111 = "workflow.side-mission-111";
    private bool HasAlpha => id == ZaWorkflowIds.MainMission35;
    private string Domain => id switch
    {
        ZaWorkflowIds.MainMission35 => Main35,
        ZaWorkflowIds.SideMission96 => Side96,
        ZaWorkflowIds.SideMission103 => Side103,
        ZaWorkflowIds.SideMission104 => Side104,
        ZaWorkflowIds.SideMission111 => Side111,
        ZaWorkflowIds.EndgameScenes => EndgameScenes,
        _ => throw new ArgumentException("Unknown mission.", nameof(id))
    };
    private string Label => id switch
    {
        ZaWorkflowIds.MainMission35 => "Main Mission 35",
        ZaWorkflowIds.SideMission96 => "Side Mission 96",
        ZaWorkflowIds.SideMission103 => "Side Mission 103",
        ZaWorkflowIds.SideMission104 => "Side Mission 104",
        ZaWorkflowIds.SideMission111 => "Side Mission 111",
        ZaWorkflowIds.EndgameScenes => "Endgame Scenes",
        _ => throw new ArgumentException("Unknown mission.", nameof(id))
    };
    private string Field => HasAlpha ? "species-form-alpha" : "species-form";

    internal ZaWorkflowSummary CreateSummary(OpenedProject project) =>
        ZaWorkflowSupport.CreateSummary(project, id, Label, id switch
        {
            ZaWorkflowIds.MainMission35 => "Choose separate field and battle Pokemon in Lysandre Labs.",
            ZaWorkflowIds.SideMission103 => "Choose the five Furfrou League actors and their forms.",
            ZaWorkflowIds.SideMission111 => "Choose the two Pokemon shown beside the trainer before and after battle.",
            ZaWorkflowIds.EndgameScenes => "Choose the Mega Pokemon shown in the scenes leading up to Ange.",
            _ => "Choose the three Pokemon shown after the battle."
        });

    internal ZaMissionPokemonWorkflow Load(ProjectPaths paths)
    {
        var project = workspace.Open(paths);
        var diagnostics = new List<ValidationDiagnostic>();
        var summary = CreateSummary(project);
        var state = Read(project, summary, diagnostics);
        if (state is null)
            return new(summary with { Availability = ZaWorkflowAvailability.Disabled }, "", "", [], [], diagnostics);

        var labels = ZaTextLabelLookup.Load(project, files, diagnostics, paths);
        var spriteLabels = ZaGameTextLanguage.Resolve(paths) == ZaGameTextLanguage.English
            ? labels : ZaTextLabelLookup.Load(project, files, diagnostics);
        var options = state.Availability.CreateSpeciesOptions(labels.PokemonNameCount, labels.Pokemon, includeNone: false)
            .Select(option => new ZaMissionPokemonSpeciesOption(option.Value, option.Label,
                state.Availability.CreateFormOptions(option.Value, form => new ZaMissionPokemonFormOption(form,
                    ZaLabels.PokemonFormLabel(option.Value, form, labels.Pokemon(option.Value)))), spriteLabels.Pokemon(option.Value)))
            .ToArray();
        ZaMissionDescriptor mission;
        var found = id switch
        {
            ZaWorkflowIds.MainMission35 => ZaMissionCatalog.TryGetMainMission(35, out mission),
            ZaWorkflowIds.EndgameScenes => ZaMissionCatalog.TryGetMainMission(37, out mission),
            _ => ZaMissionCatalog.TryGetSideMissionByInternalId(id switch
            {
                ZaWorkflowIds.SideMission96 => 41,
                ZaWorkflowIds.SideMission103 => 61,
                ZaWorkflowIds.SideMission104 => 64,
                ZaWorkflowIds.SideMission111 => 73,
                _ => throw new ArgumentException("Unknown mission.", nameof(id))
            }, out mission)
        };
        return new(summary, state.Revision, found ? labels.MissionTitle(mission) : Label,
            state.Data.Slots.Select(slot => new ZaMissionPokemonSlot(slot.Id, slot.Pokemon, slot.Original, slot.NeedsSync)).ToArray(),
            options, diagnostics);
    }

    internal ZaMissionPokemonEditResult Stage(ProjectPaths paths, EditSession? session, string revision,
        IReadOnlyList<ZaMissionPokemonUpdate?>? updates)
    {
        using var scope = ZaWorkflowFileSource.BeginFreshReadScope(paths);
        workspace.ClearMemoryCache();
        var diagnostics = new List<ValidationDiagnostic>();
        var original = session ?? EditSession.Start();
        var state = ReadEditable(paths, diagnostics);
        if (state is null)
            return new(original, diagnostics);
        if (revision != state.Revision || original.PendingEdits.Any(edit => edit.Domain == Domain && edit.Owner != revision))
            return new(original, [Error("SOURCE-STALE", "Reload the mission and discard stale selections.")]);
        if (updates is null || updates.Count == 0 || updates.Count > state.Data.Slots.Count)
            return new(original, [InvalidSelection()]);

        var pending = original.PendingEdits.ToList();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var update in updates)
        {
            if (update is null || !seen.Add(update.SlotId)
                || state.Data.Slots.Find(slot => slot.Id == update.SlotId) is not { } slot)
                return new(original, [InvalidSelection()]);
            var value = new ZaMissionPokemon(update.Species, update.Form, update.Alpha);
            if (!IsAvailable(state, value))
                return new(original, [InvalidSelection()]);

            pending.RemoveAll(edit => edit.Domain == Domain && edit.RecordId == slot.Id && edit.Field == Field);
            if (slot.Pokemon != value || slot.NeedsSync)
            {
                var description = HasAlpha ? $"{Label} {slot.Id} Pokemon = {value.Value}"
                    : $"{Label} scene Pokemon {state.Data.Slots.IndexOf(slot) + 1} = {value.Value}";
                pending.Add(new(Domain, description, slot.Sources, slot.Id, Field, value.Value, revision));
            }
        }
        return new(original with { PendingEdits = pending.ToArray() }, diagnostics);
    }

    internal ZaEditSessionValidation Validate(ProjectPaths paths, EditSession session)
    {
        using var scope = ZaWorkflowFileSource.BeginFreshReadScope(paths);
        var diagnostics = new List<ValidationDiagnostic>();
        var changes = Prepare(paths, session, diagnostics);
        return new(session, changes is not null, diagnostics.Distinct().ToArray());
    }

    internal ChangePlan CreateChangePlan(ProjectPaths paths, EditSession session, ZaOutputMode mode) =>
        ZaChangePlanSourceGuard.Capture(paths, session, () => Plan(paths, session, mode), mode);

    private ChangePlan Plan(ProjectPaths paths, EditSession session, ZaOutputMode mode)
    {
        var diagnostics = new List<ValidationDiagnostic>();
        var writes = new List<PlannedFileWrite>();
        if (Prepare(paths, session, diagnostics) is { } data)
        {
            try
            {
                var sources = session.PendingEdits.SelectMany(edit => edit.Sources).Distinct().ToArray();
                foreach (var path in data.Writes.Keys)
                {
                    var inputs = data.DialogueSources.TryGetValue(path, out var dialogue)
                        ? sources.Concat(dialogue).Distinct().ToArray() : sources;
                    var file = ZaWorkflowFileSource.CreatePlannedWrite(paths, path, inputs, mode);
                    writes.Add(new(file.TargetRelativePath, file.Sources, file.ReplacesExistingOutput,
                        $"Update {Label} Pokemon."));
                }
                if (mode == ZaOutputMode.Standalone)
                {
                    var descriptor = ZaWorkflowFileSource.CreateDescriptorPlannedWrite(paths);
                    writes.Add(new(descriptor.TargetRelativePath, descriptor.Sources, descriptor.ReplacesExistingOutput,
                        "Update the Legends Z-A standalone descriptor."));
                }
            }
            catch (Exception exception) when (IsSourceFailure(exception))
            {
                writes.Clear();
                diagnostics.Add(Error("SOURCE-UNAVAILABLE", "Check the mission source and output folder."));
            }
        }
        return new(session.Id, writes, diagnostics.Distinct().ToArray());
    }

    internal ApplyResult ApplyChangePlan(ProjectPaths paths, EditSession session, ChangePlan reviewedPlan, ZaOutputMode mode)
    {
        using var scope = ZaWorkflowFileSource.BeginFreshReadScope(paths);
        var current = CreateChangePlan(paths, session, mode);
        var diagnostics = current.Diagnostics.ToList();
        var written = new List<ProjectFileReference>();
        OutputApplyResult? transaction = null;
        if (!ZaEditSessionSupport.ReviewedPlanMatchesCurrentPlan(reviewedPlan, current))
            diagnostics.Add(Error("PLAN-STALE", "Review the mission changes again."));
        else if (Prepare(paths, session, diagnostics) is { } data)
        {
            try
            {
                var writes = data.Writes.Select(pair => new ZaWorkflowFileWrite(pair.Key, pair.Value())).ToArray();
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
                diagnostics.Add(Failure(exception, Error("APPLY-FAILED", "The mission Pokemon could not be applied.")));
            }
        }
        return ZaEditSessionSupport.CreateApplyResult(Guid.NewGuid().ToString("N"), DateTimeOffset.UtcNow,
            current, written, diagnostics, transaction);
    }

    private ZaMissionPokemonData? Prepare(ProjectPaths paths, EditSession session, List<ValidationDiagnostic> diagnostics)
    {
        var state = ReadEditable(paths, diagnostics);
        if (state is null)
            return null;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var edit in session.PendingEdits)
        {
            if (edit.Domain != Domain || edit.Owner != state.Revision || edit.Field != Field
                || edit.RecordId is null || !seen.Add(edit.RecordId)
                || state.Data.Slots.Find(slot => slot.Id == edit.RecordId) is not { } slot
                || !edit.Sources.Select(s => s.RelativePath).SequenceEqual(slot.Sources.Select(s => s.RelativePath))
                || !TryRead(edit.NewValue, out var pokemon) || !IsAvailable(state, pokemon))
            {
                diagnostics.Add(Error("SESSION-INVALID", "The mission selections are invalid or out of date."));
                return null;
            }
            try
            {
                slot.Update(pokemon);
            }
            catch (Exception exception) when (IsSourceFailure(exception))
            {
                diagnostics.Add(Failure(exception, Error("SOURCE-UNAVAILABLE", "Check the mission data and localized game text.")));
                return null;
            }
        }
        if (state.Data.Writes.Count > 0)
            return state.Data;
        diagnostics.Add(Error("SESSION-EMPTY", "Stage mission Pokemon before reviewing changes."));
        return null;
    }

    private State? ReadEditable(ProjectPaths paths, List<ValidationDiagnostic> diagnostics)
    {
        var project = workspace.Open(paths);
        var summary = CreateSummary(project);
        var state = Read(project, summary, diagnostics);
        return state is not null && ZaEditSessionSupport.CanEdit(project, summary, diagnostics.ToArray(), Domain, diagnostics)
            ? state : null;
    }

    private State? Read(OpenedProject project, ZaWorkflowSummary summary, List<ValidationDiagnostic> diagnostics)
    {
        if (summary.Availability == ZaWorkflowAvailability.Disabled)
        {
            diagnostics.AddRange(summary.Diagnostics);
            return null;
        }
        try
        {
            var data = id switch
            {
                ZaWorkflowIds.MainMission35 => ZaMainMission35.Read(project, files),
                ZaWorkflowIds.EndgameScenes or ZaWorkflowIds.SideMission103 or ZaWorkflowIds.SideMission111
                    => ZaMissionScenes.Read(project, files, id),
                _ => ZaSideMissionScene.Read(project, files, id)
            };
            var availability = ZaPokemonAvailability.Load(project, files, diagnostics, Label);
            if (!availability.HasKnownAvailability)
                throw new InvalidDataException("Missing Pokemon availability.");
            // Other editors can change unrelated entries in the same files during a combined apply.
            var selections = string.Join('|', data.Slots.Select(slot => $"{slot.Id}:{slot.Pokemon.Value}:{slot.Scene?.Value}"));
            var revision = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(selections)));
            return new(data, availability, revision);
        }
        catch (Exception exception) when (IsSourceFailure(exception))
        {
            diagnostics.Add(Failure(exception, Error("SOURCE-UNAVAILABLE", "Check the Legends Z-A 2.0.2 mission data and current mod output.")));
            return null;
        }
    }

    private bool TryRead(string? value, out ZaMissionPokemon pokemon)
    {
        pokemon = default;
        var parts = value?.Split(':');
        if (parts is null || parts.Length != (HasAlpha ? 3 : 2)
            || !ushort.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var species)
            || !ushort.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var form)
            || (HasAlpha && parts[2] is not ("0" or "1")))
            return false;
        pokemon = new(species, form, HasAlpha ? parts[2] == "1" : null);
        return true;
    }

    private bool IsAvailable(State state, ZaMissionPokemon pokemon) =>
        pokemon.Alpha.HasValue == HasAlpha && pokemon.Species is > 0 and <= ushort.MaxValue
        && pokemon.Form is >= 0 and <= short.MaxValue && state.Availability.IsPresentSpeciesForm(pokemon.Species, pokemon.Form);

    internal static bool IsSourceFailure(Exception exception) =>
        exception is IOException or InvalidDataException or UnauthorizedAccessException or SecurityException
            or ArgumentException or InvalidOperationException or NotSupportedException or IndexOutOfRangeException or OverflowException;

    private static ValidationDiagnostic Failure(Exception exception, ValidationDiagnostic fallback) =>
        DiagnosticFailure.From(exception) is { } reason
            ? fallback with { Code = reason.Code, Message = exception.Message }
            : fallback;

    private ValidationDiagnostic InvalidSelection() => Error("SELECTION-INVALID", "Choose an available Pokemon and form for each changed slot.");
    private ValidationDiagnostic Error(string code, string message) =>
        new(DiagnosticSeverity.Error, message, null, Domain) { Code = $"KM-ZA-MISSION-POKEMON-{code}" };

    private sealed record State(ZaMissionPokemonData Data, ZaPokemonAvailability Availability, string Revision);
}
