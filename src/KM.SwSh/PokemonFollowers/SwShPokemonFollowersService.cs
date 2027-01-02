// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Diagnostics;
using KM.Core.Editing;
using KM.Core.Files;
using KM.Core.Projects;
using KM.SwSh.Editing;
using KM.SwSh.HyperTraining;
using KM.SwSh.FpsPatch;
using KM.SwSh.Items;
using KM.SwSh.YComm;
using KM.SwSh.Workflows;

namespace KM.SwSh.PokemonFollowers;

public sealed record SwShPokemonFollowersWorkflow(bool CanEdit, ProjectGame? DetectedGame, bool? Enabled,
    IReadOnlyList<ValidationDiagnostic> Diagnostics);
public sealed record SwShPokemonFollowersResult(SwShPokemonFollowersWorkflow Workflow, EditSession Session,
    IReadOnlyList<ValidationDiagnostic> Diagnostics);

internal sealed record FollowerFile(string Path, string? Target, byte[] Vanilla, byte[] Source, bool Layered);
internal sealed record FollowerChange(FollowerFile File, bool Installed, byte[] Bytes);

public sealed class SwShPokemonFollowersService(ProjectWorkspaceService? workspace = null)
{
    public const string Domain = "workflow.pokemonFollowers";
    public const string SourceCode = "KM-SWSH-POKEMON-FOLLOWERS-SOURCE-INVALID";
    public const string SessionCode = "KM-SWSH-POKEMON-FOLLOWERS-SESSION-INVALID";
    public const string StaleCode = "KM-SWSH-POKEMON-FOLLOWERS-PLAN-STALE";
    public const string ApplyCode = "KM-SWSH-POKEMON-FOLLOWERS-APPLY-FAILED";
    private const string Record = "pokemon-followers";
    private const string Field = "enabled";
    private readonly ProjectWorkspaceService workspace = workspace ?? new ProjectWorkspaceService();

    public SwShWorkflowSummary CreateSummary(OpenedProject project)
    {
        var available = ProjectGameMetadata.IsSwordShield(project.Paths.SelectedGame) && project.Health.CanOpenReadOnlyWorkflows;
        return new(SwShWorkflowIds.PokemonFollowers, "Pokemon Followers",
            "Send out or recall the first Pokemon in your party with R + D-pad Up.",
            !available ? SwShWorkflowAvailability.Disabled
                : project.Health.CanOpenEditableWorkflows ? SwShWorkflowAvailability.Available
                : SwShWorkflowAvailability.ReadOnly,
            available ? [] : [Error(SourceCode, "Check the configured Sword or Shield sources.")]);
    }

    public SwShPokemonFollowersWorkflow Load(ProjectPaths paths) => Read(paths).Workflow;

    public SwShPokemonFollowersResult Stage(ProjectPaths paths, bool enabled, EditSession? session)
    {
        var current = session ?? EditSession.Start();
        var state = Read(paths, enabled);
        var diagnostics = RequireEditable(state);
        if (!HasErrors(diagnostics))
        {
            var retained = current.PendingEdits.Where(edit => edit.Domain != Domain);
            if (state.Workflow.Enabled != enabled)
                retained = retained.Append(CreateEdit(enabled));
            current = current with { PendingEdits = retained.ToArray() };
        }
        return new(state.Workflow, current, diagnostics);
    }

    public SwShEditSessionValidation Validate(ProjectPaths paths, EditSession session)
    {
        var diagnostics = new List<ValidationDiagnostic>();
        if (Decode(session, diagnostics) is { } setting)
            diagnostics.AddRange(RequireEditable(Read(paths, setting)));
        return new(session, !HasErrors(diagnostics), diagnostics);
    }

    public ChangePlan CreateChangePlan(ProjectPaths paths, EditSession session) => Plan(paths, session, out _);

    private ChangePlan Plan(ProjectPaths paths, EditSession session, out List<(FollowerFile File, byte[] Bytes)> outputs)
    {
        outputs = [];
        var diagnostics = new List<ValidationDiagnostic>();
        var setting = Decode(session, diagnostics);
        if (setting is null) return new(session.Id, [], diagnostics);
        var state = Read(paths, setting);
        diagnostics.AddRange(RequireEditable(state));
        if (HasErrors(diagnostics)) return new(session.Id, [], diagnostics);
        var writes = new List<PlannedFileWrite>();
        var description = setting.Value ? "Enable Pokemon Followers with R + D-pad Up." : "Restore normal DLC follower behavior.";
        var edit = CreateEdit(setting.Value);
        foreach (var (file, _, bytes) in state.Changes)
        {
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
            if (!ChangePlanReview.Matches(reviewedPlan, plan)) diagnostics.Add(Error(StaleCode, "The Pokemon Followers plan changed. Review it again."));
            diagnostics.AddRange(SwShChangePlanSourceGuard.Validate(paths, reviewedPlan));
            if (HasErrors(diagnostics)) return Result(plan, [], diagnostics);
            if (!SwShChangePlanSourceGuard.TryAcquireApplyScope(paths, plan, out var scope, out var failures)) return Result(plan, [], failures);
            using var verified = scope!;
            if (!verified.TryPrepareSnapshotPlan(Plan(verified.ApplyPaths, session, out var outputs), out var prepared))
                return Result(plan, [], [.. prepared.Diagnostics, Error(StaleCode, "Pokemon Followers sources changed. Review again.")]);
            foreach (var (file, bytes) in outputs)
            {
                var target = file.Target!;
                if (bytes.AsSpan().SequenceEqual(file.Vanilla)) File.Delete(target);
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.WriteAllBytes(target, bytes);
                    if (!File.ReadAllBytes(target).AsSpan().SequenceEqual(bytes)) throw new InvalidDataException("Pokemon Followers output did not round trip.");
                }
            }
            return verified.Commit(Result(prepared, outputs.Select(output =>
                new ProjectFileReference(ProjectFileLayer.Generated, output.File.Path)).ToArray(), prepared.Diagnostics));
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            return Result(reviewedPlan, [], [Error(ApplyCode, "Pokemon Followers output could not be applied. Check the sources and output, then review again.")]);
        }
        finally { workspace.ClearMemoryCache(); }
    }

    private sealed record State(SwShPokemonFollowersWorkflow Workflow, List<FollowerChange> Changes, List<ProjectFileReference> Sources);

    private State Read(ProjectPaths paths, bool? requested = null)
    {
        var changes = new List<FollowerChange>();
        var sources = new List<ProjectFileReference>();
        string? reading = null;

        byte[] Original(string path)
        {
            reading = path;
            var input = SwShHyperTrainingWorkflowService.ResolveBaseSourcePath(paths, path) ?? throw new InvalidDataException();
            sources.Add(new(ProjectFileLayer.Base, path));
            return File.ReadAllBytes(input);
        }

        FollowerFile FileAt(string path, bool generated = false)
        {
            reading = path;
            var vanilla = generated ? Array.Empty<byte>() : Original(path);
            var target = SwShHyperTrainingWorkflowService.ResolveOutputPath(paths, path);
            if (Directory.Exists(target)) throw new InvalidDataException();
            var exists = File.Exists(target);
            if (exists) sources.Add(new(ProjectFileLayer.Layered, path));
            return new(path, target, vanilla, exists ? File.ReadAllBytes(target!) : vanilla, exists);
        }

        try
        {
            var project = workspace.Open(paths);
            if (!ProjectGameMetadata.IsSwordShield(paths.SelectedGame) || !project.Health.CanOpenReadOnlyWorkflows)
                return new(new(false, paths.SelectedGame, null, [Error(SourceCode, "Check the configured Sword or Shield sources.")]), [], []);
            var main = FileAt(SwShPokemonFollowersMainPatcher.RelativePath);
            var game = paths.SelectedGame!.Value;
            var (module, installed) = SwShPokemonFollowersMainPatcher.Read(main.Source, game);
            var patched = requested is null ? main.Source : SwShPokemonFollowersMainPatcher.Apply(main.Vanilla, main.Source, game, requested ?? installed);
            changes.Add(new(main, installed && !SwShPokemonFollowersMainPatcher.IsLegacy(module, game), patched));

            var patchPath = SwShYCommIpsPatcher.RelativePath(game);
            var patchTarget = SwShHyperTrainingWorkflowService.ResolveOutputPath(paths, patchPath);
            if (File.Exists(patchTarget))
            {
                reading = patchPath;
                sources.Add(new(ProjectFileLayer.Layered, patchPath));
                SwShYCommIpsPatcher.Read(File.ReadAllBytes(patchTarget), game,
                    (address, length) => SwShPokemonFollowersMainPatcher.CheckOverlap(game, address, length));
            }

            changes.Add(SwShFollowerPlacement.Inspect(FileAt(SwShFollowerPlacement.Path), requested));
            var script = FileAt(SwShFpsFieldAnimationPatcher.RelativePath);
            if (!SwShFollowerScript.TrySeparate(script.Vanilla, script.Source, out var timing, out var revision))
                throw new InvalidDataException();
            var hasScript = timing != script.Source;
            var currentScript = hasScript && revision == SwShFollowerScript.Revision.Current;
            if (requested == true && !script.Layered)
            {
                var fast = SwShFpsFieldAnimationPatcher.ConvertScript(script.Vanilla);
                if (SwShFpsPatchService.HasVerifiedFieldTiming(paths, fast))
                {
                    sources.Add(new(ProjectFileLayer.Layered, SwShFpsPatchService.ManifestRelativePath));
                    timing = fast;
                }
            }
            var bytes = requested is null || (requested.Value ? currentScript : !hasScript) ? script.Source
                : requested.Value ? SwShFollowerScript.Install(timing, !timing.AsSpan().SequenceEqual(script.Vanilla)) : timing;
            changes.Add(new(script, currentScript, bytes));
            using var donor = new FollowerSource(paths, path => reading = path);
            Func<SwShFollowerMotion.Trainer, SwShFollowerMotion.Actions>? convert = null;
            byte[]? maleField = null;
            foreach (var trainer in SwShFollowerMotion.Trainers)
            {
                var field = FileAt(trainer.Archive);
                maleField ??= field.Vanilla;
                changes.Add(SwShFollowerMotion.Inspect(trainer, field, requested, () =>
                {
                    convert ??= SwShFollowerMotion.Converter(donor, Original, maleField);
                    return convert(trainer);
                }));
                changes.Add(SwShFollowerFlight.Inspect(trainer, FileAt(trainer.Body), requested, false));
                changes.Add(SwShFollowerFlight.Inspect(trainer, FileAt(trainer.Body.Replace("_base.", "_face01.", StringComparison.Ordinal)), requested, true));
            }
            var bank = FileAt(Restoration.SwShRestorationComposer.VoicesPath);
            changes.Add(SwShFollowerSounds.Inspect(bank, requested, donor));
            changes.Add(SwShFollowerEffect.Table(FileAt(SwShFollowerEffect.IndexPath), requested));
            var effect = FileAt(SwShFollowerEffect.ParticlePath, generated: true);
            changes.Add(SwShFollowerEffect.Particle(effect, requested, donor));
            bool? enabled = changes.All(change => change.Installed == installed) ? installed : null;
            var canEdit = project.Health.CanOpenEditableWorkflows && changes.All(change => change.File.Target is not null);
            return new(new(canEdit, paths.SelectedGame, enabled, []), changes, sources);
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            return new(new(false, paths.SelectedGame, null,
                [Error(SourceCode, "A Pokemon Followers source is missing or incompatible. Check the listed file in the game sources or output, and the Z-A RomFS and Oodle folder when installing.", reading)]), [], []);
        }
    }

    private static bool IsFileError(Exception exception) =>
        exception is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException or InvalidOperationException or NotSupportedException or InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or OverflowException or IndexOutOfRangeException;

    private static List<ValidationDiagnostic> RequireEditable(State state)
    {
        var diagnostics = state.Workflow.Diagnostics.ToList();
        if (!state.Workflow.CanEdit && !HasErrors(diagnostics))
            diagnostics.Add(Error(SourceCode, "Pokemon Followers requires an editable output."));
        return diagnostics;
    }

    private static PendingEdit CreateEdit(bool enabled)
    {
        var value = enabled ? "true" : "false";
        return new(Domain, "Stage Pokemon Followers.", [new(ProjectFileLayer.Pending, $"pending/pokemon-followers/{value}")], Record, Field, value);
    }

    private static bool? Decode(EditSession session, List<ValidationDiagnostic> diagnostics)
    {
        if (session.PendingEdits is [var edit] && edit.NewValue is "true" or "false"
            && edit.Domain == Domain && edit.RecordId == Record && edit.Field == Field)
        {
            var enabled = edit.NewValue == "true";
            var expected = CreateEdit(enabled);
            if (edit.Summary == expected.Summary && edit.Sources.SequenceEqual(expected.Sources)) return enabled;
        }
        diagnostics.Add(Error(SessionCode, "Stage Pokemon Followers again."));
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
