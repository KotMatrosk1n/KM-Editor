// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;
using KM.Core.Diagnostics;
using KM.Core.Editing;
using KM.Core.Files;
using KM.Core.Projects;
using KM.SwSh.CustomGifts;
using KM.SwSh.Editing;
using KM.SwSh.Restoration;
using KM.Api.Bridge;
using KM.Api.Diagnostics;
using KM.Api.Restoration;
using KM.Api.Editing;
using KM.Api.Projects;
using KM.Tools.Application;
using KM.Formats.SwSh;
using KM.SwSh;

namespace KM.Tools.Bridge;

public sealed partial class ProjectBridgeDispatcher
{
    private readonly SwShRestorationPreparationJobs restorationJobs = new();
    private readonly SwShRestorationService restorationService = new();
    private sealed record LoadedRestorationCatalog(ProjectPaths Paths, string? StateHash, SwShRestorationCatalog Catalog,
        IReadOnlyList<SwShRestorationRepairStatus> Repairs, bool CanRepairAudio, bool CanRepairPokedex, bool BrowseOnly);
    private volatile LoadedRestorationCatalog? displayedRestorationCatalog;

    private static IDisposable? OpenRestorationReadScope(string json, ProjectGame? game)
    {
        if (game is not (ProjectGame.Sword or ProjectGame.Shield)) return null;
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("payload", out var payload) || payload.ValueKind != JsonValueKind.Object
            || !payload.TryGetProperty("paths", out var rawPaths) || rawPaths.ValueKind != JsonValueKind.Object) return null;
        var paths = rawPaths.Deserialize<ProjectPathsDto>(RequestSerializerOptions);
        return paths is null ? null : SwShRestorationReadScope.Begin(ProjectBridgeMapper.ToCore(paths));
    }

    private static KM.SwSh.DynamaxAdventures.SwShDynamaxAdventuresEditResult MergeDynamaxSession(
        KM.SwSh.DynamaxAdventures.SwShDynamaxAdventuresEditResult result, EditSession? original) => original is null ? result : result with
        { Session = result.Session with { PendingEdits = original.PendingEdits.Where(e => e.Domain != "workflow.dynamaxAdventures").Concat(result.Session.PendingEdits).ToArray() } };

    private IDisposable? OpenRestorationReadView(string json, string? command, ProjectGame? game)
    {
        if (game is not (ProjectGame.Sword or ProjectGame.Shield) || command is null ||
            !new[] { "pokemon.", "trainers.", "encounters.", "giftPokemon.", "tradePokemon.", "rentalPokemon.",
                "staticEncounters.", "raidBattles.", "placement.", "swshPlacement.", "shakingTrees.", "models.", "dynamaxAdventures.",
                "behavior.", "heldItemChance.", "spreadsheetImport.", "gameDump.", "semantic." }
                .Any(prefix => command.StartsWith(prefix, StringComparison.Ordinal))
            || command == KmCommandNames.SetDynamaxAdventureSaveSeed) return null;
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("speciesSession", out var sessionJson) || sessionJson.ValueKind == JsonValueKind.Null
            || !document.RootElement.TryGetProperty("payload", out var payload)) return null;
        if (!payload.TryGetProperty("paths", out var pathsJson)
            && (!payload.TryGetProperty("scope", out var scope) || !scope.TryGetProperty("paths", out pathsJson))) return null;
        var dto = sessionJson.Deserialize<EditSessionDto>(RequestSerializerOptions);
        if (dto is null) return null;
        var session = EditSessionBridgeMapper.ToCore(dto);
        if (!session.PendingEdits.Any(e => e.Domain == SwShRestorationDefinitions.Domain && !SwShRestorationService.IsIntegrityRepair(e)))
            return null;
        var paths = ProjectBridgeMapper.ToCore(pathsJson.Deserialize<ProjectPathsDto>(RequestSerializerOptions)!);
        var preview = restorationService.Preview(paths, session);
        var view = new SwShRestorationView(paths);
        try
        {
            SwShRestorationService.WritePreview(view.Paths, preview);
            view.State = new(preview.StateHash, preview.State);
            ClearCriticalSwShApplyCaches();
            return new RestorationReadLease(ProjectBridgeMapper.UseProspectivePaths(paths, view.Paths), view, ClearCriticalSwShApplyCaches);
        }
        catch { view.Dispose(); throw; }
    }
    private sealed class RestorationReadLease(IDisposable mapping, SwShRestorationView view, Action clear) : IDisposable
    {
        public void Dispose() { mapping.Dispose(); clear(); view.Dispose(); }
    }

    private string DispatchRestoration(string requestJson, string command, Action<SwShRestorationStageProgress>? reportProgress = null)
    {
        if (command == KmCommandNames.InspectRestorationDonor)
        {
            var request = DeserializeRequest<InspectRestorationDonorRequest>(requestJson);
            return PreparationResponse(request.RequestId, SwShRestorationService.SourceCode, () =>
                restorationJobs.InspectDonor(request.Payload.Donor, request.Payload.DonorRomFsPath,
                    request.Payload.CompressionSupportFolderPath));
        }
        if (command == KmCommandNames.LoadRestoration)
        {
            var request = DeserializeRequest<LoadRestorationRequest>(requestJson);
            return SerializeSuccess(new LoadRestorationResponse(LoadRestoration(ProjectBridgeMapper.ToCore(request.Payload.Paths),
                request.Payload.Session is null ? null : EditSessionBridgeMapper.ToCore(request.Payload.Session), browseOnly: request.Payload.BrowseOnly)), request.RequestId);
        }
        if (command == KmCommandNames.PrepareRestoration)
        {
            var request = DeserializeRequest<PrepareRestorationRequest>(requestJson);
            return PreparationResponse(request.RequestId, SwShRestorationService.SessionCode, () =>
                new RestorationPreparationResponse(restorationJobs.Start(ProjectBridgeMapper.ToCore(request.Payload.Paths),
                    request.Payload.DefinitionId, request.Payload.DonorRomFsPath, request.Payload.CompressionSupportFolderPath)));
        }
        if (command is KmCommandNames.GetRestorationPreparation or KmCommandNames.CancelRestorationPreparation)
        {
            var request = DeserializeRequest<RestorationPreparationRequest>(requestJson);
            return PreparationResponse(request.RequestId, SwShRestorationService.SessionCode, () =>
                new RestorationPreparationResponse(restorationJobs.Get(ProjectBridgeMapper.ToCore(request.Payload.Paths),
                    request.Payload.PreparationId, command == KmCommandNames.CancelRestorationPreparation)));
        }
        var stage = DeserializeRequest<StageRestorationRequest>(requestJson);
        var paths = ProjectBridgeMapper.ToCore(stage.Payload.Paths);
        var payload = stage.Payload;
        if (!payload.ReportProgress) reportProgress = null;
        if (payload.CheckIntegrity || payload.AcceptCurrentFiles)
        {
            if (payload.CheckIntegrity && payload.AcceptCurrentFiles || payload.RepairAudio || payload.Selections is not null || payload.DefinitionId is not null
                || payload.PreparedHash is not null || payload.Enabled is not null
                || payload.RemoveAssets || payload.UpdateAssets || payload.AdoptExternal)
                return SerializeFailure(SwShRestorationService.SessionCode, "Check restoration integrity without a Pokemon selection.", stage.RequestId);
            var session = payload.Session is null ? null : EditSessionBridgeMapper.ToCore(payload.Session);
            var service = restorationService;
            var repair = payload.AcceptCurrentFiles
                ? service.StageTrackingUpdate(paths, session)
                : service.StageIntegrity(paths, session, SwShRestorationStateStore.Read(paths).State.Selections.Any(selection => selection.Enabled));
            reportProgress?.Invoke(new("refreshing"));
            return SerializeSuccess(new StageRestorationResponse(LoadRestoration(paths, repair.Session),
                EditSessionBridgeMapper.ToDto(repair.Session), repair.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray()), stage.RequestId);
        }
        if (payload.RepairAudio)
        {
            if (payload.Selections is not null || payload.DefinitionId is not null || payload.PreparedHash is not null || payload.Enabled is not null
                || payload.RemoveAssets || payload.UpdateAssets || payload.AdoptExternal)
                return SerializeFailure(SwShRestorationService.SessionCode, "Stage restoration audio repair without a Pokemon selection.", stage.RequestId);
            var repair = restorationService.StageAudioRepair(paths,
                payload.Session is null ? null : EditSessionBridgeMapper.ToCore(payload.Session), out var upToDate);
            reportProgress?.Invoke(new("refreshing"));
            return SerializeSuccess(new StageRestorationResponse(LoadRestoration(paths, repair.Session), EditSessionBridgeMapper.ToDto(repair.Session),
                repair.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray()) { AudioRepairUpToDate = upToDate }, stage.RequestId);
        }
        var selections = payload.Selections;
        if (selections is null && payload.DefinitionId is { } id && payload.PreparedHash is { } hash && payload.Enabled is { } enabled)
            selections = [new(id, hash, enabled, payload.RemoveAssets, payload.UpdateAssets, payload.AdoptExternal)];
        else if (selections is null || selections.Any(s => s is null)
            || payload.DefinitionId is not null || payload.PreparedHash is not null || payload.Enabled is not null
            || payload.RemoveAssets || payload.UpdateAssets || payload.AdoptExternal)
            return SerializeFailure(SwShRestorationService.SessionCode, "Provide one restoration selection or a list of selections.", stage.RequestId);

        var result = restorationService.StageBatch(paths, selections.Select(selection =>
            new SwShRestorationStageSelection(selection.DefinitionId, selection.PreparedHash, selection.Enabled, selection.RemoveAssets,
                PreparedAssets: selection.RemoveAssets ? restorationJobs.ActivePreparedHashes(paths, selection.DefinitionId) : null,
                UpdateAssets: selection.UpdateAssets, AdoptExternal: selection.AdoptExternal)).ToArray(),
            payload.Session is null ? null : EditSessionBridgeMapper.ToCore(payload.Session), reportProgress);
        reportProgress?.Invoke(new("refreshing"));
        return SerializeSuccess(new StageRestorationResponse(LoadRestoration(paths, result.Session, staging: true), EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray()), stage.RequestId);
    }

    private static string PreparationResponse<T>(string? requestId, string fallback, Func<T> read)
    {
        T result;
        try { result = read(); }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException
            or ArgumentException or JsonException or OverflowException or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            var diagnostic = SwShRestorationPreparationJobs.Error(error, fallback);
            return SerializeFailure(diagnostic.Code ?? fallback, diagnostic.Message, requestId, [diagnostic]);
        }
        return SerializeSuccess(result, requestId);
    }

    private IReadOnlyList<ValidationDiagnostic> CleanupRemovedRestoration(ProjectPaths paths, SwShRestorationState? state = null)
    {
        try
        {
            state ??= SwShRestorationStateStore.Read(paths).State;
            foreach (var removed in state.Selections.Where(s => s.RemovalId is not null))
                restorationJobs.ReleaseRemoved(paths, removed.DefinitionId, removed.RemovalId!);
            SwShRestorationAssetCleanup.Collect(paths, state, restorationJobs.ActivePreparedHashes(paths));
            return [];
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or JsonException or KM.Core.Output.OutputCoordinatorException)
        {
            return [new(DiagnosticSeverity.Warning, "Removed Pokemon assets could not be fully cleared. Refresh to retry.",
                Domain: SwShRestorationDefinitions.Domain) { Code = BridgeErrorCodes.RestorationCleanupPending }];
        }
    }

    private RestorationWorkflowDto LoadRestoration(ProjectPaths paths, EditSession? session, bool staging = false, bool browseOnly = false)
    {
        if (session is not null) session = SwShRestorationService.UpgradeSession(paths, session);
        var state = SwShRestorationStateStore.Read(paths);
        var cleanupDiagnostics = CleanupRemovedRestoration(paths, state.State).Select(ProjectBridgeMapper.ToDto).ToArray();
        // Staging only changes pending flags. Reuse the displayed entries for this response.
        // Only navigation and automatic post-commit reloads request browsing. Refresh,
        // Check Integrity and all assignment writers still validate complete resources.
        var displayed = displayedRestorationCatalog;
        if (!staging || displayed is null || displayed.Paths != paths || displayed.StateHash != state.Hash
            || displayed.Catalog.UnavailableReason is not null)
        {
            using var reads = SwShRestorationReadScope.BeginPreview(paths, retainVoiceBank: true);
            displayed = new(paths, state.Hash, SwShRestorationCatalog.Discover(paths, browseOnly, state),
                SwShRestorationService.InspectIntegrity(paths, [], state.State.Selections.Any(selection => selection.Enabled)),
                SwShRestorationService.CanRepairAudio(paths), SwShRestorationService.CanRepairPokedex(paths), browseOnly);
            displayedRestorationCatalog = displayed;
        }
        var catalog = displayed.Catalog;
        var pending = session?.PendingEdits ?? [];
        var repairs = SwShRestorationService.WithPendingRepairs(displayed.Repairs, pending);
        foreach (var repair in repairs.Where(repair => repair.Code is not null && repair.Detail is not null))
        {
            var warning = new ValidationDiagnostic(DiagnosticSeverity.Warning, repair.Detail!, Domain: SwShRestorationDefinitions.Domain)
                { Code = repair.Code };
            cleanupDiagnostics = [.. cleanupDiagnostics, ProjectBridgeMapper.ToDto(warning)];
        }
        var intents = pending.Where(e => e.Domain == SwShRestorationDefinitions.Domain && !SwShRestorationService.IsIntegrityRepair(e)).ToDictionary(e => e.RecordId!,
            e => JsonSerializer.Deserialize<SwShRestorationIntent>(e.NewValue!)!);
        return new(paths.SelectedGame is ProjectGame.Sword or ProjectGame.Shield && !string.IsNullOrWhiteSpace(paths.OutputRootPath)
            && catalog.UnavailableReason is null, catalog.Revision + ":" + state.Hash,
            catalog.Entries.Select(e =>
            {
                var selected = state.State.Selections.SingleOrDefault(s => s.DefinitionId == e.DefinitionId);
                var intent = e.DefinitionId is { } id ? intents.GetValueOrDefault(id) : null;
                return new RestorationEntryDto(e.SpeciesId, e.Name, e.DefinitionId, e.Support.ToString(), e.Installation.ToString(), e.Family,
                    intent?.RemovalId is not null ? null : intent?.PreparedHash ?? (selected?.RemovalId is null ? selected?.PreparedHash : null),
                    intent?.Enabled ?? selected?.Enabled == true, intent is not null)
                    { Form = e.Form, FormLabel = e.FormLabel, SpriteName = e.SpriteName, PlannedPersonalId = e.PlannedPersonalId, Donor = e.Donor?.ToString(),
                        AssetsRemoved = selected?.RemovalId, RemovalStaged = intent?.RemovalId is not null,
                        AvailableForAssignment = e.AvailableForAssignment,
                        UpdateAvailable = intent?.RemovalId is null && e.DefinitionId is { } definitionId
                            && (e.Installation == SwShRestorationInstallation.External
                                ? e.Support != SwShRestorationSupport.NotSupported
                                : SwShRestorationDefinitions.Get(definitionId).HasAssetUpdate(selected)) };
            }).ToArray(), catalog.UnavailableReason is null ? cleanupDiagnostics : [.. cleanupDiagnostics, ProjectBridgeMapper.ToDto(new ValidationDiagnostic(DiagnosticSeverity.Error, catalog.UnavailableReason,
                Domain: SwShRestorationDefinitions.Domain) { Code = SwShRestorationService.SourceCode })])
        {
            BrowseOnly = displayed.BrowseOnly,
            CanRepairAudio = displayed.CanRepairAudio,
            AudioRepairStaged = pending.Any(SwShRestorationService.IsAudioRepair),
            Repairs = repairs
                .Select(repair => new RestorationRepairStatusDto(repair.Id, repair.State.ToString(), repair.Detail)).ToArray(),
            CanRepairPokedex = !pending.Any(SwShRestorationService.IsPokedexRepair)
                && !intents.Values.Any(intent => intent.Enabled || intent.UpdateAssets)
                && displayed.CanRepairPokedex,
        };
    }
    private static bool HasRestoration(EditSession session) => session.PendingEdits.Any(e => e.Domain == SwShRestorationDefinitions.Domain);
    // Gift edits can share the verified transaction with integrity repairs because the repairs leave the roster unchanged.
    private static bool RequiresRestorationBatch(EditSession session) =>
        HasRestoration(session)
        && (!session.PendingEdits.Any(e => e.Domain == SwShCustomGiftService.Domain)
            || session.PendingEdits.Any(e => e.Domain != SwShCustomGiftService.Domain && !SwShRestorationService.IsIntegrityRepair(e)));

    private sealed record RestorationBatch(ChangePlan Plan, SwShRestorationPreview? Output);

    private ChangePlan CreateRestorationBatchPlan(ProjectPaths paths, EditSession session) => PrepareRestorationBatch(paths, session).Plan;

    private RestorationBatch PrepareRestorationBatch(ProjectPaths paths, EditSession session)
    {
        try
        {
            var service = restorationService;
            session = SwShRestorationService.UpgradeSession(paths, session);
            var restoration = session with { PendingEdits = session.PendingEdits.Where(e => e.Domain == SwShRestorationDefinitions.Domain).ToArray() };
            var ordinary = session with { PendingEdits = session.PendingEdits.Where(e => e.Domain != SwShRestorationDefinitions.Domain).ToArray() };
            var domains = ordinary.PendingEdits.Select(e => GetEditSessionDomain(e.Domain)).Distinct().ToList();
            if (domains.Any(d => !IsNormalSwShDomain(d) && d != EditSessionDomain.DynamaxAdventures))
                throw new InvalidDataException("This editor cannot be combined with a Pokemon restoration. Apply its changes separately.");
            OrderDomainsBySourceDependencies(domains);
            if (restoration.PendingEdits.Any(SwShRestorationService.IsTrackingUpdate) && ordinary.PendingEdits.Count > 0)
                throw new InvalidDataException("Review and apply current files separately from gameplay edits.");
            var initial = service.Preview(paths, restoration);
            var enable = restoration with { PendingEdits = restoration.PendingEdits.Where(IsEnable).ToArray() };
            if (domains.Count == 0 && enable.PendingEdits.Count == restoration.PendingEdits.Count)
                return CapturePlan(initial);

            var selections = initial.State.Selections.ToDictionary(s => s.DefinitionId, StringComparer.Ordinal);
            var sources = initial.Sources.ToHashSet();
            var targets = initial.Files.Keys.ToHashSet(StringComparer.Ordinal);
            using var view = new SwShRestorationView(paths);
            var remove = restoration with { PendingEdits = restoration.PendingEdits.Where(e => !IsEnable(e)).ToArray() };
            // Integrity checks leave the roster unchanged. Apply pending Behavior
            // edits against their signed source before repairing legacy string
            // offsets and filling in any entries that are still missing.
            var behaviorRepair = initial.StateHash is null && domains.Contains(EditSessionDomain.Behavior)
                ? enable.PendingEdits.SingleOrDefault(SwShRestorationService.IsBehaviorRepair) : null;
            if (behaviorRepair is not null)
                enable = enable with { PendingEdits = enable.PendingEdits.Where(e => e != behaviorRepair).ToArray() };
            if (enable.PendingEdits.Count > 0)
            {
                var preview = service.Preview(view.Paths, enable);
                SwShRestorationService.WritePreview(view.Paths, preview);
                if (preview.StateHash is { } hash) view.State = new(hash, preview.State);
            }
            foreach (var domain in domains)
            {
                ClearCriticalSwShApplyCaches();
                var slice = domain == EditSessionDomain.ShakingTrees ? ordinary : SliceSession(ordinary, domain);
                var plan = CreateSingleSwShChangePlan(view.Paths, slice, domain);
                if (!plan.CanApply) return new(new(session.Id, [], plan.Diagnostics), null);
                foreach (var write in plan.Writes)
                {
                    targets.Add(write.TargetRelativePath);
                    foreach (var source in write.Sources) sources.Add(source);
                }
                var result = ApplySingleSwShChangePlan(view.Paths, slice, plan, domain);
                if (result.Diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error)) return new(new(session.Id, [], result.Diagnostics), null);
            }
            if (behaviorRepair is not null)
            {
                var repair = service.Preview(view.Paths, restoration with { PendingEdits = [behaviorRepair] });
                SwShRestorationService.WritePreview(view.Paths, repair);
                foreach (var source in repair.Sources) sources.Add(source);
                foreach (var file in repair.Files.Keys) targets.Add(file);
            }
            var nativeFormSources = initial.State.NativeFormSources;
            if (remove.PendingEdits.Count > 0)
            {
                var removalSession = remove with { PendingEdits = [] };
                foreach (var edit in remove.PendingEdits)
                {
                    var intent = JsonSerializer.Deserialize<SwShRestorationIntent>(edit.NewValue!)!;
                    var staged = service.Stage(view.Paths, intent.DefinitionId, intent.PreparedHash, false, removalSession, intent.RemovalId is not null, intent.RemovalId, intent.AdditionalPreparedHashes);
                    if (staged.Diagnostics.Count > 0) return new(new(session.Id, [], staged.Diagnostics), null);
                    removalSession = staged.Session;
                }
                var preview = service.Preview(view.Paths, removalSession);
                SwShRestorationService.WritePreview(view.Paths, preview);
                view.State = new(preview.StateHash, preview.State);
                nativeFormSources = preview.State.NativeFormSources;
                foreach (var selection in preview.State.Selections)
                    selections[selection.DefinitionId] = selection;
                foreach (var source in preview.Sources) sources.Add(source);
                foreach (var file in preview.Files.Keys) targets.Add(file);
                var references = SwShPokemonReferenceIndex.FindIdentities(view.Paths, initial.RemovedIdentities.ToHashSet());
                if (references.References.Count > 0) return new(new(session.Id, [], SwShRestorationService.ReferenceDiagnostics(references)), null);
                foreach (var source in references.Sources) sources.Add(source);
            }
            var files = targets.ToDictionary(p => p, p => File.Exists(view.Output(p)) ? File.ReadAllBytes(view.Output(p)) : null, StringComparer.Ordinal);
            var combinedPreview = initial with { Files = files, Sources = sources.ToArray() };
            if (initial.StateHash is null) return CapturePlan(combinedPreview);
            var finalState = new SwShRestorationState(1, selections.Values.OrderBy(s => s.DefinitionId, StringComparer.Ordinal).ToArray())
                { NativeFormSources = nativeFormSources };
            var stored = SwShRestorationStateStore.Store(paths, finalState); using (stored.Lease) { }
            finalState = SwShRestorationStateStore.ReadState(paths, stored.Hash).State;
            return CapturePlan(combinedPreview with { StateHash = stored.Hash, State = finalState });

            RestorationBatch CapturePlan(SwShRestorationPreview preview)
            {
                var originalSources = RebaseRestorationSources(paths, preview.Sources);
                var repairOnly = preview.StateHash is null;
                var batchAnimationRepair = restoration.PendingEdits.Any(SwShRestorationService.IsAttackAnimationRepair);
                // The reviewed plan validates all writes together. Bind the shared
                // inputs once so a batch repair does not rehash every archive per write.
                var writes = preview.Files.Keys.Order(StringComparer.Ordinal).Select((p, index) => new PlannedFileWrite(p,
                    (batchAnimationRepair ? index == 0 : repairOnly)
                        || p == SwShRestorationComposer.PersonalPath || p == SwShRestorationAbilityRuntime.ModulePath
                        ? originalSources : [],
                    File.Exists(Path.Combine(paths.OutputRootPath!, p)),
                    repairOnly ? SwShRestorationService.IntegrityRepairSummary(session.PendingEdits)
                        : "Apply Pokemon restoration and dependent editor changes together.")).ToArray();
                var combined = SwShChangePlanSourceGuard.Capture(paths, new(session.Id, writes, []) { EffectivePendingEdits = session.PendingEdits }, preserveExplicitSourceLayers: true);
                return new(combined, preview with { Sources = originalSources });
            }
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or JsonException or OverflowException or KM.Core.Output.OutputCoordinatorException)
        {
            return new(new(session.Id, [], [SwShRestorationService.Error(exception, SwShRestorationService.ConflictCode)]), null);
        }
        finally { ClearCriticalSwShApplyCaches(); }
    }

    private static bool IsEnable(PendingEdit edit)
    {
        if (SwShRestorationService.IsIntegrityRepair(edit)) return true;
        var intent = JsonSerializer.Deserialize<SwShRestorationIntent>(edit.NewValue!)
            ?? throw new InvalidDataException("Restoration selection is missing.");
        return intent.Enabled || intent.UpdateAssets;
    }

    private static ProjectFileReference[] RebaseRestorationSources(ProjectPaths paths, IEnumerable<ProjectFileReference> sources) => sources
        .Where(s => s.Layer != ProjectFileLayer.Pending)
        .SelectMany(s =>
        {
            if (s.Layer == ProjectFileLayer.Generated)
                return SwShRestorationService.IsAbilityRuntimeDependency(s) ? new[] { s } : Array.Empty<ProjectFileReference>();
            var native = s.RelativePath.StartsWith("romfs/", StringComparison.Ordinal)
                ? Path.Combine(paths.BaseRomFsPath!, s.RelativePath[6..])
                : s.RelativePath.StartsWith("exefs/", StringComparison.Ordinal) && paths.BaseExeFsPath is not null
                    ? Path.Combine(paths.BaseExeFsPath, s.RelativePath[6..]) : null;
            var layered = File.Exists(Path.Combine(paths.OutputRootPath!, s.RelativePath));
            if (s.Layer == ProjectFileLayer.Base && native is not null && File.Exists(native)) return new[] { new ProjectFileReference(ProjectFileLayer.Base, s.RelativePath) };
            if (layered) return new[] { new ProjectFileReference(ProjectFileLayer.Layered, s.RelativePath) };
            if (native is not null && File.Exists(native)) return new[] { new ProjectFileReference(ProjectFileLayer.Base, s.RelativePath) };
            return Array.Empty<ProjectFileReference>();
        }).Distinct().OrderBy(s => s.RelativePath, StringComparer.Ordinal).ThenBy(s => s.Layer).ToArray();

    private static ApplyResult ApplyRestorationBatch(ProjectPaths paths, ChangePlan reviewed, RestorationBatch batch)
    {
        if (!batch.Plan.CanApply || batch.Output is null) return CreateStaleSourceApplyResult(reviewed, batch.Plan.Diagnostics);
        if (!ChangePlanReview.Matches(reviewed, batch.Plan)) return CreateStaleSourceApplyResult(reviewed, [CreateStaleSwShPlanDiagnostic()]);
        SwShRestorationService.BindOutputState(paths, batch.Output);
        var written = SwShRestorationService.WritePreview(paths, batch.Output);
        return CreateCombinedApplyResult(Guid.NewGuid().ToString("N"), DateTimeOffset.UtcNow, reviewed, written, []);
    }
}
