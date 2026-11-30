// SPDX-License-Identifier: GPL-3.0-only

using KM.Api.Editing;
using KM.Api.Output;
using KM.Api.Projects;
using KM.Api.RuntimeSettings;
using KM.Core.Diagnostics;
using KM.Core.Editing;
using KM.Core.Files;
using KM.Core.Output;
using KM.Core.Projects;
using static KM.Tools.Application.InGameSettingsPackageApplicationService;

namespace KM.Tools.Application;

internal sealed partial class SharedGameplayMenuApplicationService
{
    internal const string SvChangesDomain = "workflow.svGameplaySettings";
    private const string OptionsRecord = "inGameOptions";

    internal static bool HasSvChanges(EditSession session) =>
        session.PendingEdits.Any(edit => edit.Domain == SvChangesDomain);

    internal async Task<EditSession> StageSvChangeAsync(ProjectPaths paths, ProjectPathsDto pathsDto,
        EditSession session, StageSvGameplaySettingsRequest request)
    {
        RequireSvSession(paths, session);
        var cleared = session with { PendingEdits = [] };
        if (request.Operation is null) return cleared;

        var scope = new OutputScopeDto(ProjectIdentity.FromPaths(paths).Value, pathsDto);
        var snapshot = (await InspectAsync(new(scope, UseSharedOutput: true), CancellationToken.None)
            .ConfigureAwait(false)).Snapshot;
        if (snapshot.Revision != request.SourceRevision)
            throw new InGameSettingsPackageStateConflictException();
        if (!SupportsOperation(snapshot, request.Operation.Value))
            throw new InGameSettingsPackageUnavailableException(snapshot.Detail ?? "Choose an available Gameplay Settings change.");

        return cleared.WithPendingEdit(new(SvChangesDomain, "In-game Options", [],
            RecordId: OptionsRecord, Field: OperationKey(request.Operation.Value), NewValue: snapshot.Revision));
    }

    internal async Task<ChangePlan> CreateSvChangePlanAsync(ProjectPaths paths, ProjectPathsDto pathsDto,
        EditSession session, ChangePlanOutputModeDto? outputMode)
    {
        var (_, _, plan) = await PrepareSvChangeAsync(paths, pathsDto, session, outputMode).ConfigureAwait(false);
        return plan;
    }

    internal async Task<ApplyResult> ApplySvChangePlanAsync(ProjectPaths paths, ProjectPathsDto pathsDto,
        EditSession session, ChangePlanOutputModeDto? outputMode, ChangePlan reviewedPlan)
    {
        var (context, review, currentPlan) = await PrepareSvChangeAsync(paths, pathsDto, session, outputMode).ConfigureAwait(false);
        var applyId = Guid.NewGuid().ToString("N");
        var now = DateTimeOffset.UtcNow;
        var manifest = new WriteManifest(applyId, now, reviewedPlan.Writes);
        if (!currentPlan.CanApply)
            return new(applyId, now, [], manifest, currentPlan.Diagnostics);
        if (!ChangePlanReview.Matches(reviewedPlan, currentPlan))
            return new(applyId, now, [], manifest, [Error("Review Gameplay Settings in Changes again before applying.")]);

        var scope = new OutputScopeDto(ProjectIdentity.FromPaths(paths).Value, pathsDto);
        var result = await ApplyReviewedOutputAsync(scope, context!, review!, CancellationToken.None).ConfigureAwait(false);
        if (result.Outcome != OutputApplyOutcome.Committed)
            return new(applyId, now, [], manifest,
                [Error(result.Outcome == OutputApplyOutcome.RolledBack
                    ? "Gameplay Settings output was rolled back."
                    : "Gameplay Settings output requires recovery before applying again.")], result);

        return new(applyId, now, currentPlan.Writes.Select(write =>
            new ProjectFileReference(ProjectFileLayer.Generated, write.TargetRelativePath)).ToArray(), manifest, [], result);
    }

    private async Task<(PackageScopeContext? Context, Review? Review, ChangePlan Plan)> PrepareSvChangeAsync(
        ProjectPaths paths, ProjectPathsDto pathsDto, EditSession session, ChangePlanOutputModeDto? outputMode)
    {
        try
        {
            RequireSvSession(paths, session);
            if (outputMode is not (null or ChangePlanOutputModeDto.Standalone or ChangePlanOutputModeDto.TrinityModManager or ChangePlanOutputModeDto.TrinityBypass))
                throw new InGameSettingsPackageUnavailableException("Choose Standalone, Trinity Mod Manager, or Trinity Bypass output for Gameplay Settings.");
            var edit = session.PendingEdits.Single();
            var operation = edit.Field switch
            {
                "install" => InGameSettingsPackageOperationDto.Install,
                "upgrade" => InGameSettingsPackageOperationDto.Upgrade,
                "remove" => InGameSettingsPackageOperationDto.Remove,
                _ => throw new InGameSettingsPackageUnavailableException("Choose an available Gameplay Settings change."),
            };
            if (edit.RecordId != OptionsRecord || edit.NewValue is not { Length: 64 } revision || !revision.All(Uri.IsHexDigit))
                throw new InGameSettingsPackageUnavailableException("Stage Gameplay Settings again before reviewing.");
            var scope = new OutputScopeDto(ProjectIdentity.FromPaths(paths).Value, pathsDto);
            var (loaded, review) = await PrepareReviewAsync(
                new(scope, revision, operation, UseSharedOutput: true), CancellationToken.None, outputMode).ConfigureAwait(false);

            var fingerprint = Hash(System.Text.Encoding.UTF8.GetBytes(revision + review.Plan.SemanticReviewHash));
            var reason = operation switch
            {
                InGameSettingsPackageOperationDto.Install => "Enable in-game Gameplay Settings",
                InGameSettingsPackageOperationDto.Upgrade => "Update in-game Gameplay Settings",
                _ => "Restore output before Gameplay Settings",
            };
            var writes = review.Plan.Mutations.Select(mutation => new PlannedFileWrite(mutation.Path.Value,
                mutation.ExpectedPreimage.Exists ? [new(ProjectFileLayer.Layered, mutation.Path.Value)] : [],
                mutation.ExpectedPreimage.Exists, reason, fingerprint)
            {
                DeletesOutput = mutation.Kind == OutputMutationKind.Delete,
            }).ToArray();
            if (writes.Length == 0)
                throw new InGameSettingsPackageUnavailableException("No Gameplay Settings files need to change.");
            return (loaded.Context, review, new(session.Id, writes, []));
        }
        catch (InGameSettingsPackageStateConflictException)
        {
            return (null, null, new(session.Id, [], [Error("The project output changed. Reopen Gameplay Settings and stage the change again.")]));
        }
        catch (InGameSettingsPackageUnavailableException exception)
        {
            return (null, null, new(session.Id, [], [Error(exception.Message)]));
        }
    }

    private static void RequireSvSession(ProjectPaths paths, EditSession session)
    {
        if (paths.SelectedGame is not (ProjectGame.Scarlet or ProjectGame.Violet)
            || session.AuthoringBinding is not null || session.PendingEdits.Count > 1
            || session.PendingEdits.Any(edit => edit.Domain != SvChangesDomain || edit.Association is not null))
            throw new InGameSettingsPackageUnavailableException("Open a Gameplay Settings editing session in Scarlet or Violet.");
    }

    private static bool SupportsOperation(InGameSettingsPackageSnapshotDto snapshot, InGameSettingsPackageOperationDto operation) =>
        operation switch
        {
            InGameSettingsPackageOperationDto.Install => snapshot.PackageAvailable && snapshot.State == InGameSettingsPackageStateDto.NotInstalled,
            InGameSettingsPackageOperationDto.Upgrade => snapshot.PackageAvailable && snapshot.State == InGameSettingsPackageStateDto.UpgradeAvailable,
            InGameSettingsPackageOperationDto.Remove => snapshot.InstalledPackage is not null && snapshot.State is
                InGameSettingsPackageStateDto.Installed or InGameSettingsPackageStateDto.UpgradeAvailable or InGameSettingsPackageStateDto.CoexistenceConflict,
            _ => false,
        };

    private static string OperationKey(InGameSettingsPackageOperationDto operation) => operation switch
    {
        InGameSettingsPackageOperationDto.Install => "install",
        InGameSettingsPackageOperationDto.Upgrade => "upgrade",
        InGameSettingsPackageOperationDto.Remove => "remove",
        _ => throw new ArgumentOutOfRangeException(nameof(operation)),
    };

    private static ValidationDiagnostic Error(string message) => new(DiagnosticSeverity.Error, message, Domain: SvChangesDomain);
}
