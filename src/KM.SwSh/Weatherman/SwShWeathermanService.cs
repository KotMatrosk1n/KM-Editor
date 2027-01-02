// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using KM.Core.Diagnostics;
using KM.Core.Editing;
using KM.Core.Files;
using KM.Core.Projects;
using KM.SwSh.Editing;
using KM.SwSh.HyperTraining;
using KM.SwSh.Items;
using KM.SwSh.YComm;
using KM.SwSh.Workflows;

namespace KM.SwSh.Weatherman;

public sealed record SwShWeathermanWorkflow(bool CanEdit, ProjectGame? DetectedGame, string? Location,
    IReadOnlyList<ValidationDiagnostic> Diagnostics, int Price = SwShWeathermanScript.DefaultPrice,
    int DurationMinutes = SwShWeathermanMainPatcher.DefaultMinutes, bool NeedsUpdate = false);
public sealed record SwShWeathermanResult(SwShWeathermanWorkflow Workflow, EditSession Session,
    IReadOnlyList<ValidationDiagnostic> Diagnostics);

internal sealed record WeatherFile(string Path, string? Target, byte[] Vanilla, byte[] Source, bool Layered);
internal sealed record WeatherChange(WeatherFile File, byte[]? Off, byte[]? On, byte[]? Replacement = null)
{
    public bool Installed => On is not null && File.Source.AsSpan().SequenceEqual(On);
}

public sealed class SwShWeathermanService(ProjectWorkspaceService? workspace = null)
{
    public const string Domain = "workflow.weatherman";
    public const string SourceCode = "KM-SWSH-WEATHERMAN-SOURCE-INVALID";
    public const string SessionCode = "KM-SWSH-WEATHERMAN-SESSION-INVALID";
    public const string StaleCode = "KM-SWSH-WEATHERMAN-PLAN-STALE";
    public const string ApplyCode = "KM-SWSH-WEATHERMAN-APPLY-FAILED";
    public const string OccupiedCode = "KM-SWSH-WEATHERMAN-LOCATION-OCCUPIED";
    public const string PriceCode = "KM-SWSH-WEATHERMAN-PRICE-INVALID";
    public const string DurationCode = "KM-SWSH-WEATHERMAN-DURATION-INVALID";
    private const string Record = "weatherman";
    private const string Field = "location";
    private readonly ProjectWorkspaceService workspace = workspace ?? new ProjectWorkspaceService();

    public SwShWorkflowSummary CreateSummary(OpenedProject project)
    {
        var available = ProjectGameMetadata.IsSwordShield(project.Paths.SelectedGame) && project.Health.CanOpenReadOnlyWorkflows;
        return new(SwShWorkflowIds.Weatherman, "Weatherman",
            "Choose where the Weatherman appears, how much he charges, and how long the weather lasts.",
            !available ? SwShWorkflowAvailability.Disabled
                : project.Health.CanOpenEditableWorkflows ? SwShWorkflowAvailability.Available
                : SwShWorkflowAvailability.ReadOnly,
            available ? [] : [Error(SourceCode, "Check the configured Sword or Shield sources.")]);
    }

    public SwShWeathermanWorkflow Load(ProjectPaths paths) => Read(paths).Workflow;

    public SwShWeathermanResult Stage(ProjectPaths paths, string location, EditSession? session, int? price = null,
        int? hours = null, int? minutes = null)
    {
        var current = session ?? EditSession.Start();
        if (!IsLocation(location))
            return new(Load(paths), current, [Error(SessionCode, "Choose a Weatherman location.")]);
        if (price is < 0 or > SwShWeathermanScript.MaximumPrice)
            return new(Load(paths), current, [Error(PriceCode, "Enter a whole number from 0 to 9,999,999.", field: "price")]);
        if (hours.HasValue != minutes.HasValue || hours is < 0 or > 24 || minutes is < 0 or > 59
            || (hours == 24 && minutes != 0) || (hours == 0 && minutes == 0))
            return new(Load(paths), current, [Error(DurationCode, "Enter a duration from 1 minute to 24 hours.", field: "duration")]);
        var duration = hours * 60 + minutes;
        var state = Read(paths, location, price, duration);
        var diagnostics = RequireEditable(state);
        if (!HasErrors(diagnostics))
        {
            var retained = current.PendingEdits.Where(edit => edit.Domain != Domain);
            var targetPrice = price ?? state.Workflow.Price;
            var targetMinutes = duration ?? state.Workflow.DurationMinutes;
            if (state.Workflow.Location != location || (location != "off" &&
                (state.Workflow.NeedsUpdate || state.Workflow.Price != targetPrice || state.Workflow.DurationMinutes != targetMinutes)))
                retained = retained.Append(CreateEdit(location, targetPrice, targetMinutes));
            current = current with { PendingEdits = retained.ToArray() };
        }
        return new(state.Workflow, current, diagnostics);
    }

    public SwShEditSessionValidation Validate(ProjectPaths paths, EditSession session)
    {
        var diagnostics = new List<ValidationDiagnostic>();
        if (Decode(session, diagnostics) is { } setting)
            diagnostics.AddRange(RequireEditable(Read(paths, setting.Location, setting.Price, setting.DurationMinutes)));
        return new(session, !HasErrors(diagnostics), diagnostics);
    }

    public ChangePlan CreateChangePlan(ProjectPaths paths, EditSession session) => Plan(paths, session, out _);

    private ChangePlan Plan(ProjectPaths paths, EditSession session, out List<(WeatherFile File, byte[] Bytes)> outputs)
    {
        outputs = [];
        var diagnostics = new List<ValidationDiagnostic>();
        var setting = Decode(session, diagnostics);
        if (setting is null) return new(session.Id, [], diagnostics);
        var (location, price, duration) = setting;
        var state = Read(paths, location, price, duration);
        diagnostics.AddRange(RequireEditable(state));
        if (HasErrors(diagnostics)) return new(session.Id, [], diagnostics);
        var writes = new List<PlannedFileWrite>();
        var description = location switch
        {
            "motostoke" => "Place the Weatherman only at the Motostoke stairs.",
            "hammerlocke" => "Place the Weatherman only at the Hammerlocke stairs.",
            "both" => "Place the Weatherman at both the Motostoke and Hammerlocke stairs.",
            _ => "Remove the Weatherman and restore normal weather."
        };
        if (location != "off")
        {
            description += price == 0 ? " Weather changes are free." : FormattableString.Invariant($" Charge {price:N0} per change.");
            description += FormattableString.Invariant($" Duration {duration / 60} h {duration % 60} min.");
        }
        var edit = CreateEdit(location, price, duration);
        foreach (var change in state.Changes)
        {
            var file = change.File;
            var bytes = location == "off" ? change.Off : change.Replacement ?? change.On;
            if (bytes is null)
                return new(session.Id, [], [Error(SourceCode, "The selected Weatherman placement is unavailable.", file.Path)]);
            if (bytes.AsSpan().SequenceEqual(file.Source)) continue;
            // Capture every dependency even when repairing a partial installation.
            var inputs = writes.Count == 0 ? state.Sources : state.Sources.Where(source => source.RelativePath == file.Path);
            writes.Add(new(file.Path, [.. inputs, .. edit.Sources], file.Layered, description)
            {
                DeletesOutput = bytes.AsSpan().SequenceEqual(file.Vanilla)
            });
            outputs.Add((file, bytes));
        }
        return SwShChangePlanSourceGuard.Capture(paths, new(session.Id, writes, diagnostics));
    }

    public ApplyResult ApplyChangePlan(ProjectPaths paths, EditSession session, ChangePlan reviewedPlan)
    {
        try
        {
            var plan = CreateChangePlan(paths, session);
            var diagnostics = plan.Diagnostics.ToList();
            if (!ChangePlanReview.Matches(reviewedPlan, plan)) diagnostics.Add(Error(StaleCode, "The Weatherman plan changed. Review it again."));
            diagnostics.AddRange(SwShChangePlanSourceGuard.Validate(paths, reviewedPlan));
            if (HasErrors(diagnostics)) return Result(plan, [], diagnostics);
            if (!SwShChangePlanSourceGuard.TryAcquireApplyScope(paths, plan, out var scope, out var failures)) return Result(plan, [], failures);
            using var verified = scope!;
            if (!verified.TryPrepareSnapshotPlan(Plan(verified.ApplyPaths, session, out var outputs), out var prepared))
                return Result(plan, [], [.. prepared.Diagnostics, Error(StaleCode, "Weatherman sources changed. Review again.")]);
            foreach (var (file, bytes) in outputs)
            {
                var target = file.Target!;
                if (bytes.AsSpan().SequenceEqual(file.Vanilla)) File.Delete(target);
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.WriteAllBytes(target, bytes);
                    if (!File.ReadAllBytes(target).AsSpan().SequenceEqual(bytes)) throw new InvalidDataException("Weatherman output did not round trip.");
                }
            }
            return verified.Commit(Result(prepared, outputs.Select(output =>
                new ProjectFileReference(ProjectFileLayer.Generated, output.File.Path)).ToArray(), prepared.Diagnostics));
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            return Result(reviewedPlan, [], [Error(ApplyCode, "Weatherman output could not be applied. Check the sources and output, then review again.")]);
        }
        finally { workspace.ClearMemoryCache(); }
    }

    private sealed record State(SwShWeathermanWorkflow Workflow, List<WeatherChange> Changes, List<ProjectFileReference> Sources);

    private State Read(ProjectPaths paths, string? requested = null, int? price = null, int? duration = null) =>
        Inspect(paths, requested, price, duration, () => workspace.Open(paths));

    private static State Inspect(ProjectPaths paths, string? requested, int? price, int? duration, Func<OpenedProject> open)
    {
        var changes = new List<WeatherChange>();
        var sources = new List<ProjectFileReference>();
        string? reading = null;

        byte[] Original(string path)
        {
            reading = path;
            var input = SwShHyperTrainingWorkflowService.ResolveBaseSourcePath(paths, path) ?? throw new InvalidDataException();
            sources.Add(new(ProjectFileLayer.Base, path));
            return File.ReadAllBytes(input);
        }

        WeatherFile FileAt(string path)
        {
            var vanilla = Original(path);
            var target = SwShHyperTrainingWorkflowService.ResolveOutputPath(paths, path);
            if (Directory.Exists(target)) throw new InvalidDataException();
            var exists = File.Exists(target);
            if (exists) sources.Add(new(ProjectFileLayer.Layered, path));
            return new(path, target, vanilla, exists ? File.ReadAllBytes(target!) : vanilla, exists);
        }

        try
        {
            var project = open();
            if (!ProjectGameMetadata.IsSwordShield(paths.SelectedGame) || !project.Health.CanOpenReadOnlyWorkflows)
                return new(new(false, paths.SelectedGame, null, [Error(SourceCode, "Check the configured Sword or Shield sources.")]), [], []);
            var main = FileAt(SwShWeathermanMainPatcher.RelativePath);
            var game = paths.SelectedGame!.Value;
            var (_, installed, installedMinutes, needsUpdate) = SwShWeathermanMainPatcher.Read(main.Source, game);
            var enable = requested is null ? installed : requested != "off";
            var patched = SwShWeathermanMainPatcher.Apply(main.Vanilla, main.Source, game, enable, duration ?? installedMinutes, upgrade: requested is not null);
            // Only produce the requested image. Reading settings or changing the fee
            // should not recompress the executable to simulate an uninstall.
            changes.Add(installed
                ? new(main, enable ? null : patched, main.Source, enable ? patched : null)
                : new(main, main.Source, enable ? patched : null));

            var patchPath = SwShYCommIpsPatcher.RelativePath(game);
            var patchTarget = SwShHyperTrainingWorkflowService.ResolveOutputPath(paths, patchPath);
            if (File.Exists(patchTarget))
            {
                reading = patchPath;
                sources.Add(new(ProjectFileLayer.Layered, patchPath));
                SwShYCommIpsPatcher.Read(File.ReadAllBytes(patchTarget), game,
                    (address, length) => SwShWeathermanMainPatcher.CheckOverlap(game, address, length));
            }

            changes.Add(SwShWeathermanPlacement.ReadChange(FileAt(SwShWeathermanPlacement.Path), requested, out var placement));
            var script = FileAt(SwShWeathermanScript.Path);
            changes.Add(SwShWeathermanScript.ReadChange(script, requested, price, out var installedPrice, out var legacy));
            foreach (var language in SwShGameTextLanguage.SupportedMessageLanguages)
            {
                WeatherFile Bank(string extension) => FileAt(SwShGameTextLanguage.ScriptMessagePath(language, $"sub_event_135.{extension}"));
                SwShWeathermanMessages.AddChanges(language, Bank("tbl"), Bank("dat"), changes, ref installedPrice, price);
            }

            foreach (var change in changes)
            {
                reading = change.File.Path;
                if (!change.Installed && !change.File.Source.AsSpan().SequenceEqual(change.Off))
                    throw new InvalidDataException("Conflicting Weatherman edits.");
            }
            var location = changes.All(change => change.Installed) && (!legacy || placement == "motostoke")
                ? placement : changes.All(change => !change.Installed) ? "off" : null;
            var canEdit = project.Health.CanOpenEditableWorkflows && changes.All(change => change.File.Target is not null);
            return new(new(canEdit, paths.SelectedGame, location, [], installedPrice ?? SwShWeathermanScript.DefaultPrice,
                installedMinutes, needsUpdate), changes, sources);
        }
        catch (WeathermanLocationOccupiedException)
        {
            return new(new(false, paths.SelectedGame, null,
                [Error(OccupiedCode, "Another NPC occupies a selected spot. Choose a different location or move that NPC.", reading)]), [], []);
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            return new(new(false, paths.SelectedGame, null,
                [Error(SourceCode, "A Weatherman source is missing or incompatible. Check the listed file in Base and output.", reading)]), [], []);
        }
    }

    private static bool IsFileError(Exception exception) =>
        exception is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or OverflowException;

    private static List<ValidationDiagnostic> RequireEditable(State state)
    {
        var diagnostics = state.Workflow.Diagnostics.ToList();
        if (!state.Workflow.CanEdit && !HasErrors(diagnostics))
            diagnostics.Add(Error(SourceCode, "Weatherman requires an editable output."));
        return diagnostics;
    }

    private static bool IsLocation(string? value) => value is "off" or "motostoke" or "hammerlocke" or "both";

    private sealed record Setting(string Location, int Price, int DurationMinutes);

    private static PendingEdit CreateEdit(string location, int price, int duration)
    {
        // Preserve existing location and price sessions. Only append non-default durations.
        var value = location == "off" ? location
            : duration != SwShWeathermanMainPatcher.DefaultMinutes ? FormattableString.Invariant($"{location}/{price}/{duration}")
            : price != SwShWeathermanScript.DefaultPrice ? FormattableString.Invariant($"{location}/{price}") : location;
        return new(Domain, "Stage Weatherman.", [new(ProjectFileLayer.Pending, $"pending/weatherman/{value}")], Record, Field, value);
    }

    private static Setting? Decode(EditSession session, List<ValidationDiagnostic> diagnostics)
    {
        if (session.PendingEdits is [var edit] && edit.NewValue is { } value && edit.Domain == Domain
            && edit.RecordId == Record && edit.Field == Field)
        {
            var parts = value.Split('/', 3);
            var price = SwShWeathermanScript.DefaultPrice;
            var duration = SwShWeathermanMainPatcher.DefaultMinutes;
            if (IsLocation(parts[0]) && (parts.Length < 2 ||
                (int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out price)
                    && price is >= 0 and <= SwShWeathermanScript.MaximumPrice))
                && (parts.Length < 3 || (int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out duration)
                    && duration is >= 1 and <= SwShWeathermanMainPatcher.MaximumMinutes)))
            {
                var expected = CreateEdit(parts[0], price, duration);
                if (value == expected.NewValue && edit.Summary == expected.Summary && edit.Sources.SequenceEqual(expected.Sources))
                    return new(parts[0], price, duration);
            }
        }
        diagnostics.Add(Error(SessionCode, "Stage the Weatherman setting again."));
        return null;
    }

    private static ValidationDiagnostic Error(string code, string message, string? path = null, string field = Field) =>
        new(DiagnosticSeverity.Error, message, File: path, Domain: Domain, Field: field) { Code = code };
    private static bool HasErrors(IEnumerable<ValidationDiagnostic> diagnostics) => diagnostics.Any(item => item.Severity == DiagnosticSeverity.Error);
    private static ApplyResult Result(ChangePlan plan, IReadOnlyList<ProjectFileReference> written, IReadOnlyList<ValidationDiagnostic> diagnostics)
    {
        var id = Guid.NewGuid().ToString("N");
        var now = DateTimeOffset.UtcNow;
        return new(id, now, written, new WriteManifest(id, now, plan.Writes), diagnostics);
    }
}
