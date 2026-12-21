// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Diagnostics;
using KM.Core.Editing;
using KM.Core.Files;
using KM.Core.Projects;
using KM.SwSh.Editing;
using KM.SwSh.HyperTraining;
using KM.SwSh.Items;
using KM.SwSh.TrainerWhiteout;
using KM.SwSh.Workflows;

namespace KM.SwSh.DynamicGymLeaders;

public sealed record SwShDynamicGymLeadersWorkflow(bool CanEdit, ProjectGame? DetectedGame, bool? Enabled,
    IReadOnlyList<ValidationDiagnostic> Diagnostics);
public sealed record SwShDynamicGymLeadersResult(SwShDynamicGymLeadersWorkflow Workflow, EditSession Session,
    IReadOnlyList<ValidationDiagnostic> Diagnostics);

internal sealed record GymFile(string Path, string? Target, byte[] Vanilla, byte[] Source, bool Layered);
internal sealed record GymChange(GymFile File, byte[] Off, byte[] On)
{
    public bool Installed => File.Source.AsSpan().SequenceEqual(On);
}

public sealed class SwShDynamicGymLeadersService(ProjectWorkspaceService? workspace = null)
{
    public const string Domain = "workflow.dynamicGymLeaders";
    public const string SourceCode = "KM-SWSH-DYNAMIC-GYM-SOURCE-INVALID";
    public const string SessionCode = "KM-SWSH-DYNAMIC-GYM-SESSION-INVALID";
    public const string StaleCode = "KM-SWSH-DYNAMIC-GYM-PLAN-STALE";
    public const string ApplyCode = "KM-SWSH-DYNAMIC-GYM-APPLY-FAILED";
    private const string Record = "dynamic-gym-leaders";
    private const string Field = "enabled";
    private readonly ProjectWorkspaceService workspace = workspace ?? new ProjectWorkspaceService();

    public SwShWorkflowSummary CreateSummary(OpenedProject project)
    {
        var available = ProjectGameMetadata.IsSwordShield(project.Paths.SelectedGame) && project.Health.CanOpenReadOnlyWorkflows;
        return new(SwShWorkflowIds.DynamicGymLeaders, "Dynamic Gym Leaders",
            "Let players choose their Gym Leaders in Stow-on-Side and Circhester.",
            !available ? SwShWorkflowAvailability.Disabled
                : project.Health.CanOpenEditableWorkflows ? SwShWorkflowAvailability.Available
                : SwShWorkflowAvailability.ReadOnly,
            available ? [] : [Error(SourceCode, "Check the configured Sword or Shield sources.")]);
    }

    public SwShDynamicGymLeadersWorkflow Load(ProjectPaths paths) => Read(paths).Workflow;

    public SwShDynamicGymLeadersResult Stage(ProjectPaths paths, bool enabled, EditSession? session)
    {
        var current = session ?? EditSession.Start();
        var state = Read(paths);
        var diagnostics = RequireEditable(state);
        if (!HasErrors(diagnostics))
        {
            var retained = current.PendingEdits.Where(edit => edit.Domain != Domain);
            if (state.Workflow.Enabled != enabled) retained = retained.Append(CreateEdit(enabled));
            current = current with { PendingEdits = retained.ToArray() };
        }
        return new(state.Workflow, current, diagnostics);
    }

    public SwShEditSessionValidation Validate(ProjectPaths paths, EditSession session)
    {
        var diagnostics = RequireEditable(Read(paths));
        _ = Decode(session, diagnostics);
        return new(session, !HasErrors(diagnostics), diagnostics);
    }

    public ChangePlan CreateChangePlan(ProjectPaths paths, EditSession session) => Plan(paths, session, out _);

    private ChangePlan Plan(ProjectPaths paths, EditSession session, out List<(GymFile File, byte[] Bytes)> outputs)
    {
        outputs = [];
        var state = Read(paths);
        var diagnostics = RequireEditable(state);
        var enabled = Decode(session, diagnostics);
        if (HasErrors(diagnostics)) return new(session.Id, [], diagnostics);
        var writes = new List<PlannedFileWrite>();
        foreach (var change in state.Changes.Where(change => change.Installed != enabled))
        {
            var file = change.File;
            // The first write captures all dependencies, including untouched banks and
            // the opposite edition's entry arguments, for the verified snapshot.
            var inputs = writes.Count == 0 ? state.Sources : state.Sources.Where(source => source.RelativePath == file.Path);
            var bytes = enabled ? change.On : change.Off;
            writes.Add(new(file.Path, [.. inputs, .. CreateEdit(enabled).Sources], file.Layered,
                enabled ? "Add Gym Leader choices and route challenges by League Card." : "Restore the original Gym Leader selection.")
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
            if (!ChangePlanReview.Matches(reviewedPlan, plan)) diagnostics.Add(Error(StaleCode, "The Gym Leader plan changed. Review it again."));
            diagnostics.AddRange(SwShChangePlanSourceGuard.Validate(paths, reviewedPlan));
            if (HasErrors(diagnostics)) return Result(plan, [], diagnostics);
            if (!SwShChangePlanSourceGuard.TryAcquireApplyScope(paths, plan, out var scope, out var failures)) return Result(plan, [], failures);
            using var verified = scope!;
            if (!verified.TryPrepareSnapshotPlan(Plan(verified.ApplyPaths, session, out var outputs), out var prepared))
                return Result(plan, [], [.. prepared.Diagnostics, Error(StaleCode, "Gym Leader sources changed. Review again.")]);
            foreach (var (file, bytes) in outputs)
            {
                var target = file.Target!;
                if (bytes.AsSpan().SequenceEqual(file.Vanilla)) File.Delete(target);
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.WriteAllBytes(target, bytes);
                    if (!File.ReadAllBytes(target).AsSpan().SequenceEqual(bytes)) throw new InvalidDataException("Gym Leader output did not round trip.");
                }
            }
            return verified.Commit(Result(prepared, outputs.Select(output =>
                new ProjectFileReference(ProjectFileLayer.Generated, output.File.Path)).ToArray(), prepared.Diagnostics));
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            return Result(reviewedPlan, [], [Error(ApplyCode, "Gym Leader output could not be applied. Check the sources and output, then review again.")]);
        }
        finally { workspace.ClearMemoryCache(); }
    }

    private sealed record State(SwShDynamicGymLeadersWorkflow Workflow, List<GymChange> Changes, List<ProjectFileReference> Sources);

    // Capture the installation dependencies when reviewing an alternate leader
    // so the verified NPC Item Gift snapshot has the same roster.
    internal static IReadOnlyList<ProjectFileReference> EnabledSources(OpenedProject project)
    {
        if (!File.Exists(SwShHyperTrainingWorkflowService.ResolveOutputPath(project.Paths, SwShGymLeaderScripts.PathFor("0940"))))
            return [];
        var state = Inspect(project.Paths, () => project);
        return state.Workflow.Enabled == true ? state.Sources : [];
    }

    private State Read(ProjectPaths paths) => Inspect(paths, () => workspace.Open(paths));

    private static State Inspect(ProjectPaths paths, Func<OpenedProject> open)
    {
        var changes = new List<GymChange>();
        var sources = new List<ProjectFileReference>();
        string? reading = null;

        byte[] Original(string path)
        {
            reading = path;
            var input = SwShHyperTrainingWorkflowService.ResolveBaseSourcePath(paths, path) ?? throw new InvalidDataException();
            sources.Add(new(ProjectFileLayer.Base, path));
            return File.ReadAllBytes(input);
        }

        GymFile FileAt(string path)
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
            var routes = new[] { new GymRoute(true, paths.SelectedGame == ProjectGame.Shield), new GymRoute(false, paths.SelectedGame == ProjectGame.Shield) };
            foreach (var route in routes)
            {
                var other = (route with { Shield = !route.Shield }).Desk;
                var otherDesk = SwShGymLeaderScripts.Original(other, Original(SwShGymLeaderScripts.PathFor(other)));
                foreach (var id in new[] { route.Scene, route.Desk, route.AwayMission, route.AwayBattle })
                {
                    var file = FileAt(SwShGymLeaderScripts.PathFor(id));
                    var original = SwShGymLeaderScripts.Original(id, file.Vanilla);
                    var on = id == route.Scene ? SwShGymLeaderScripts.Ask(route, original)
                        : id == route.Desk ? SwShGymLeaderScripts.Route(route, original, otherDesk)
                        : SwShGymLeaderScripts.ReturnToLobby(route, original, id == route.AwayBattle);
                    var off = file.Vanilla;
                    var name = Path.GetFileName(file.Path);
                    if (!file.Source.AsSpan().SequenceEqual(off) && !file.Source.AsSpan().SequenceEqual(on)
                        && SwShTrainerWhiteoutCatalog.ScriptHashes.ContainsKey(name))
                        (off, on) = SwShTrainerWhiteoutAmxPatcher.PreserveSettings(off, file.Source, name, on);
                    changes.Add(new(file, off, on));
                }
            }

            foreach (var language in SwShGameTextLanguage.SupportedMessageLanguages)
            {
                var nameTable = Original(SwShGameTextLanguage.CommonMessagePath(language, "namelist.tbl"));
                var nameData = Original(SwShGameTextLanguage.CommonMessagePath(language, "namelist.dat"));
                foreach (var route in routes)
                {
                    GymFile Bank(string extension) => FileAt(SwShGameTextLanguage.ScriptMessagePath(language, $"main_event_{route.Bank}.{extension}"));
                    SwShGymLeaderMessages.AddChanges(route, language, Bank("tbl"), Bank("dat"), nameTable, nameData, changes);
                }
            }
            foreach (var change in changes)
            {
                reading = change.File.Path;
                if (!change.Installed && !change.File.Source.AsSpan().SequenceEqual(change.Off))
                    throw new InvalidDataException("Conflicting Gym Leader edits.");
            }
            bool? enabled = changes.All(change => change.Installed) ? true : changes.All(change => !change.Installed) ? false : null;
            var canEdit = project.Health.CanOpenEditableWorkflows && changes.All(change => change.File.Target is not null);
            return new(new(canEdit, paths.SelectedGame, enabled, []), changes, sources);
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            return new(new(false, paths.SelectedGame, null,
                [Error(SourceCode, "A Gym script or message bank is missing, unreadable or incompatible. Check its original and output files.", reading)]), [], []);
        }
    }

    private static bool IsFileError(Exception exception) =>
        exception is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException;

    private static List<ValidationDiagnostic> RequireEditable(State state)
    {
        var diagnostics = state.Workflow.Diagnostics.ToList();
        if (!state.Workflow.CanEdit && !HasErrors(diagnostics))
            diagnostics.Add(Error(SourceCode, "Dynamic Gym Leaders requires an editable output."));
        return diagnostics;
    }

    private static PendingEdit CreateEdit(bool enabled)
    {
        var value = enabled ? "true" : "false";
        return new(Domain, "Stage Dynamic Gym Leaders.", [new(ProjectFileLayer.Pending, $"pending/dynamic-gym-leaders/{value}")], Record, Field, value);
    }

    private static bool Decode(EditSession session, List<ValidationDiagnostic> diagnostics)
    {
        if (session.PendingEdits is [var edit])
        {
            var enabled = edit.NewValue == "true";
            var expected = CreateEdit(enabled);
            if (edit.Domain == Domain && edit.RecordId == Record && edit.Field == Field && edit.NewValue == expected.NewValue
                && edit.Summary == expected.Summary && edit.Sources.SequenceEqual(expected.Sources)) return enabled;
        }
        diagnostics.Add(Error(SessionCode, "Stage the Gym Leader setting again."));
        return false;
    }

    private static ValidationDiagnostic Error(string code, string message, string? path = null) =>
        new(DiagnosticSeverity.Error, message, File: path, Domain: Domain, Field: Field) { Code = code };
    private static bool HasErrors(IEnumerable<ValidationDiagnostic> diagnostics) => diagnostics.Any(item => item.Severity == DiagnosticSeverity.Error);
    private static ApplyResult Result(ChangePlan plan, IReadOnlyList<ProjectFileReference> written, IReadOnlyList<ValidationDiagnostic> diagnostics)
    {
        var id = Guid.NewGuid().ToString("N");
        var now = DateTimeOffset.UtcNow;
        return new(id, now, written, new WriteManifest(id, now, plan.Writes), diagnostics);
    }
}
