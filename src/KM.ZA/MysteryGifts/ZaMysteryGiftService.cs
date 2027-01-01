// SPDX-License-Identifier: GPL-3.0-only

using System.Security.Cryptography;
using System.Text.Json;
using KM.Core.Diagnostics;
using KM.Core.Editing;
using KM.Core.Files;
using KM.Core.Output;
using KM.Core.Projects;
using KM.ZA.Data;
using KM.ZA.ExeFs;
using KM.ZA.SummaryStats;
using KM.ZA.FashionCatalog;
using KM.ZA.Workflows;

namespace KM.ZA.MysteryGifts;

public sealed record ZaMysteryGiftEditResult(EditSession Session, IReadOnlyList<ValidationDiagnostic> Diagnostics);

internal sealed class ZaMysteryGiftService(ProjectWorkspaceService workspace, ZaWorkflowFileSource files)
{
    internal const string Domain = "workflow.customGifts";
    private const string Label = "Mystery Gift";
    private const string Record = "za-library";
    private sealed record Table(string Path, byte[] Base, byte[] Current, ProjectFileReference Reference);
    private sealed record Source(ZaMysteryGiftWorkflow Workflow, Table[] Tables, byte[]? Module, byte[]? Metadata, byte[]? Required)
    {
        public ProjectFileReference[] References => Tables.Select(t => t.Reference).ToArray();
    }

    internal ZaWorkflowSummary CreateSummary(OpenedProject project) =>
        ZaWorkflowSupport.CreateSummary(project, "mysteryGift", Label, "Edit event access and local gifts.");

    private const string SourceUnavailable = "KM-ZA-MYSTERY-GIFT-SOURCE-UNAVAILABLE";
    private const string InvalidLibrary = "KM-ZA-MYSTERY-GIFT-LIBRARY-INVALID";
    private const string TableConflict = "KM-ZA-MYSTERY-GIFT-TABLE-CONFLICT";

    private static ValidationDiagnostic Error(string code, string message, string? field = null) =>
        new(DiagnosticSeverity.Error, message, null, Domain, field) { Code = code };

    private static ValidationDiagnostic Error(Exception exception, string fallback)
    {
        var failure = DiagnosticFailure.From(exception);
        var code = failure?.Code ?? fallback;
        return Error(code, Message(exception), code == TableConflict ? "builtInEvent" : failure?.Field);
    }

    private static bool Expected(Exception ex) => ex is InvalidDataException or IOException or UnauthorizedAccessException
        or ArgumentException or OverflowException or InvalidOperationException or JsonException or IndexOutOfRangeException;
    private static string Message(Exception ex) => ex is InvalidDataException ? ex.Message : "Check the Z-A game files and gift library.";

    internal ZaMysteryGiftWorkflow Load(ProjectPaths paths)
    {
        try { return Read(workspace.Open(paths)).Workflow; }
        catch (Exception ex) when (Expected(ex))
        {
            return new("", false, ZaGiftCards.Empty(), new([], [], [], [], [], [], [], [], [], []), null, new string?[3], [Error(ex, SourceUnavailable)]);
        }
    }

    private ZaGiftChoices Choices(OpenedProject project)
    {
        var diagnostics = new List<ValidationDiagnostic>();
        var names = ZaTextLabelLookup.Load(project, files, diagnostics, project.Paths);
        var availability = ZaPokemonAvailability.Load(project, files, diagnostics, Label);
        var species = availability.CreateSpeciesOptions(names.PokemonNameCount, names.Pokemon, false)
            .Where(x => availability.TryGetPresentFormIds(x.Value, out _)).ToDictionary(x => x.Value, x => names.Pokemon(x.Value));
        var forms = species.Keys.ToDictionary(id => id, id => availability.CreateFormOptions(id, f => f).ToArray());
        var fashion = new ZaFashionCatalogWorkflowService(files).Load(project).Snapshot.DressUpItems
            .GroupBy(x => x.ItemId).ToDictionary(g => g.Key, g => $"{g.First().ModelPart} {g.First().ModelVariant} {g.First().PrimaryColorLabel}".Trim());
        static Dictionary<int, string> Options(int count, Func<int, string> label) =>
            Enumerable.Range(1, Math.Max(0, count - 1)).ToDictionary(i => i, label)
                .Where(x => !string.IsNullOrWhiteSpace(x.Value) && !x.Value.Contains("???")).ToDictionary();
        var details = ZaTextLabelLookup.GiftDetails(project, files, diagnostics);
        return new(Options(names.ItemNameCount, names.Item), Options(names.MoveNameCount, names.Move), species, forms, fashion,
            ZaTextLabelLookup.GiftTitles(project, files, diagnostics), ZaNatureLabels.NamesWithStatEffects, ZaGiftProgress.Titles(names),
            details.Ribbons, details.Locations);
    }

    private Source Read(OpenedProject project)
    {
        var paths = project.Paths;
        using var revision = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Bind(byte[]? bytes) => revision.AppendData(bytes == null ? new byte[32] : SHA256.HashData(bytes));
        var tables = new List<Table>();
        var eventIssues = new string?[3];
        int[] access = [0, 0, 0];
        var starts = new string?[3];
        foreach (var path in new[] { ZaGiftEvents.Distortion, ZaGiftEvents.Missions })
        {
            var original = files.ReadBase(project, path);
            var current = files.Read(project, path);
            try
            {
                var settings = ZaGiftEvents.Identify(path, original.Bytes, current.Bytes);
                for (int i = 0; i < 3; ++i)
                {
                    access[i] += settings.Access[i];
                    starts[i] ??= settings.Starts[i];
                }
            }
            catch (InvalidDataException ex)
            {
                // Keep an unrelated table conflict out of the delivery workflow.
                if (path == ZaGiftEvents.Distortion) eventIssues[0] = ex.Message;
                else eventIssues[1] = eventIssues[2] = ex.Message;
            }
            var reference = ZaWorkflowFileSource.CreateReference(current);
            revision.AppendData([(byte)reference.Layer]);
            Bind(original.Bytes);
            Bind(current.Bytes);
            tables.Add(new(path, original.Bytes, current.Bytes, reference));
        }
        byte[]? module = null, metadata = null, required = null;
        string? issue = null;
        bool updateAvailable = false;
        var library = ZaGiftCards.Empty();
        try
        {
            module = ZaGuestMetadata.Output(paths, ZaGiftReceiver.Slot);
            if (module != null) library = ZaGiftReceiver.Read(module, out updateAvailable);
            metadata = ZaGuestMetadata.Output(paths, ZaGiftReceiver.Metadata);
            var summary = ZaSummaryStatsService.InstalledAt(paths);
            required = ZaGiftReceiver.Check(project, metadata, module != null || summary);
            if (summary && metadata != null) required = metadata;
        }
        catch (Exception ex) when (Expected(ex)) { issue = Message(ex); }
        Bind(module);
        Bind(metadata);
        Bind(required);
        var gifts = library.Gifts.Select(g =>
        {
            int index = Array.IndexOf(ZaGiftCards.Events, g.Claim);
            return index > 0 ? g with { StartAfterMission = starts[index] } : g;
        }).ToArray();
        var workflow = new ZaMysteryGiftWorkflow(Convert.ToHexString(revision.GetHashAndReset()),
            CreateSummary(project).Availability == ZaWorkflowAvailability.Available,
            library with { Access = access, Gifts = gifts }, Choices(project), issue, eventIssues, [], updateAvailable);
        return new(workflow, tables.ToArray(), module, metadata, required);
    }

    internal ZaMysteryGiftEditResult Stage(ProjectPaths paths, EditSession? session, string revision, string value)
    {
        using var scope = ZaWorkflowFileSource.BeginFreshReadScope(paths);
        var active = session ?? EditSession.Start();
        var failure = SourceUnavailable;
        try
        {
            var source = Read(workspace.Open(paths));
            failure = InvalidLibrary;
            var library = ZaGiftCards.Parse(value);
            var serialized = JsonSerializer.Serialize(library, ZaGiftCards.Json);
            // Removing the last draft gift can undo the entire staged change.
            if (active.PendingEdits.FirstOrDefault(e => e.Domain == Domain) is { Field: "library", RecordId: Record } prior
                && revision == source.Workflow.Revision && prior.Owner == revision && prior.Sources.SequenceEqual(source.References)
                && serialized == JsonSerializer.Serialize(source.Workflow.Library, ZaGiftCards.Json))
                return new(active with { PendingEdits = active.PendingEdits.Where(e => e.Domain != Domain).ToArray() }, []);
            var enabled = library.Gifts.Count(x => x.Enabled);
            string[] modes = ["original", "open", "blocked"];
            var changes = new List<string>();
            for (int i = 0; i < ZaGiftCards.Events.Length; ++i)
            {
                var gift = library.Gifts.Single(g => g.Claim == ZaGiftCards.Events[i]);
                var original = source.Workflow.Library.Gifts.Single(g => g.Claim == gift.Claim);
                if (library.Access[i] != source.Workflow.Library.Access[i]) changes.Add($"{original.Name} {modes[library.Access[i]]}");
                if (gift.StartAfterMission != original.StartAfterMission)
                    changes.Add(gift.StartAfterMission is { } key
                        ? $"{original.Name} starts after {source.Workflow.Choices.Missions[key]}"
                        : $"{original.Name} uses its original story requirement");
            }
            if (library.ReleaseIds is { } release) changes.Add($"Release IDs {string.Join(", ", release)}");
            var details = string.Join(", ", changes.Append($"{enabled} enabled"));
            var edit = new PendingEdit(Domain, $"Mystery Gift ({details})", source.References, Record, "library",
                serialized, revision);
            var next = ZaEditSessionSupport.ReplacePendingEdit(active, edit);
            var result = Validate(paths, next with { PendingEdits = [edit] });
            return new(result.IsValid ? next : active, result.Diagnostics);
        }
        catch (Exception ex) when (Expected(ex)) { return new(active, [Error(ex, failure)]); }
    }

    internal ZaEditSessionValidation Validate(ProjectPaths paths, EditSession session)
    {
        var errors = new List<ValidationDiagnostic>();
        _ = Prepare(paths, session, ZaOutputMode.Standalone, errors);
        return new(session, errors.Count == 0, errors);
    }

    private ZaStandaloneMixedBatch? Prepare(ProjectPaths paths, EditSession session, ZaOutputMode mode, List<ValidationDiagnostic> errors, EditSession? combined = null)
    {
        var failure = SourceUnavailable;
        try
        {
            var project = workspace.Open(paths);
            if (!ZaEditSessionSupport.CanEdit(project, CreateSummary(project), [], Domain, errors)) return null;
            if (session.PendingEdits.Count != 1 || session.PendingEdits[0] is not
                { Domain: Domain, Field: "library", RecordId: Record, NewValue: { } json } edit)
                throw DiagnosticFailure.Invalid("KM-ZA-MYSTERY-GIFT-SESSION-INVALID", "Stage a Mystery Gift library first.");
            var source = Read(project);
            if (source.Workflow.Revision != edit.Owner || !source.References.SequenceEqual(edit.Sources))
                throw DiagnosticFailure.Invalid("KM-ZA-MYSTERY-GIFT-SOURCE-STALE", "The Mystery Gift source changed. Reload the library.");
            failure = InvalidLibrary;
            var library = ZaGiftCards.Parse(json);
            var previous = source.Workflow.Library;
            ZaGiftCards.Validate(library, previous, source.Workflow.Choices);
            failure = TableConflict;
            var writes = new List<ZaWorkflowFileWrite>();
            var deletes = new List<string>();
            var mutations = new List<ZaStandaloneOutputMutation>();
            var starts = library.MissionStarts();
            var previousStarts = previous.MissionStarts();
            for (int i = 0; i < library.Access.Length; ++i)
                if ((library.Access[i] != previous.Access[i] || starts[i] != previousStarts[i]) && source.Workflow.EventIssues[i] is { } conflict)
                    throw DiagnosticFailure.Invalid(TableConflict, conflict);
            foreach (var table in source.Tables)
            {
                if (source.Workflow.EventIssues[table.Path == ZaGiftEvents.Distortion ? 0 : 1] != null) continue;
                var bytes = ZaGiftEvents.Apply(table.Path, table.Base, library.Access, starts);
                if (bytes.AsSpan().SequenceEqual(table.Current)) continue;
                var path = ZaWorkflowFileSource.ResolveOutputPath(paths, table.Path, mode);
                if (File.Exists(path) && (new FileInfo(path).Length != table.Current.Length ||
                    !File.ReadAllBytes(path).AsSpan().SequenceEqual(table.Current)))
                    throw new InvalidDataException($"Another edit changes {table.Path} in this output mode.");
                if (!bytes.AsSpan().SequenceEqual(table.Base)) writes.Add(new(table.Path, bytes));
                else if (File.Exists(path)) deletes.Add(table.Path);
                else throw new InvalidDataException("Restore events in the output mode that contains the override.");
            }

            failure = InvalidLibrary;
            // Keep story-only edits in RomFS. An unchanged library can explicitly upgrade delivery.
            bool deliveryChanged = !ZaGiftReceiver.Write(library).AsSpan().SequenceEqual(ZaGiftReceiver.Write(previous));
            bool updateReceiver = source.Workflow.ReceiverUpdateAvailable && writes.Count + deletes.Count == 0;
            if (updateReceiver || deliveryChanged)
            {
                string Kind() => ZaGiftCards.ChangedKind(previous, library);
                if (source.Workflow.ReceiverIssue is { } issue)
                    throw DiagnosticFailure.Invalid("KM-ZA-MYSTERY-GIFT-RECEIVER-CONFLICT", issue, Kind());
                if (mode == ZaOutputMode.ZaRecomp)
                    throw DiagnosticFailure.Invalid("KM-ZA-MYSTERY-GIFT-OUTPUT-UNSUPPORTED",
                        "ZA Recomp supports event access only. Choose another output for local gifts.", Kind());
                mutations.Add(new(ZaGiftReceiver.Slot, ZaGiftReceiver.Write(ZaGiftCards.RepairNames(library))));
                if (combined?.PendingEdits.Any(e => e.Domain == ZaSummaryStatsService.Domain) != true)
                {
                    if (library.Gifts.Any(x => x.Enabled))
                    {
                        if (source.Metadata == null) mutations.Add(new(ZaGiftReceiver.Metadata, source.Required));
                    }
                    else if (source.Module != null && source.Metadata != null && !ReferenceEquals(source.Required, source.Metadata))
                        mutations.Add(new(ZaGiftReceiver.Metadata, null));
                }
            }
            if (writes.Count + deletes.Count + mutations.Count == 0) throw DiagnosticFailure.Invalid("KM-ZA-MYSTERY-GIFT-NO-OUTPUT", "No Mystery Gift changes to stage.");
            return new(writes, deletes, mutations);
        }
        catch (Exception ex) when (Expected(ex)) { errors.Add(Error(ex, failure)); return null; }
    }

    internal ChangePlan CreateChangePlan(ProjectPaths paths, EditSession session, ZaOutputMode mode, EditSession? combined = null) =>
        ZaChangePlanSourceGuard.Capture(paths, session, () =>
        {
            var errors = new List<ValidationDiagnostic>();
            var batch = Prepare(paths, session, mode, errors, combined);
            if (batch == null) return new ChangePlan(session.Id, [], errors);
            var writes = new List<PlannedFileWrite>();
            var sources = session.PendingEdits[0].Sources;
            foreach (var path in batch.RomFsWrites.Select(w => w.VirtualPath).Concat(batch.RomFsDeletes))
            {
                var info = ZaWorkflowFileSource.CreatePlannedWrite(paths, path, sources, mode);
                writes.Add(new(info.TargetRelativePath, sources, info.ReplacesExistingOutput, "Update Mystery Gift event access.")
                    { DeletesOutput = batch.RomFsDeletes.Contains(path) });
            }
            if (writes.Count != 0 && mode == ZaOutputMode.Standalone)
            {
                var info = ZaWorkflowFileSource.CreateDescriptorPlannedWrite(paths);
                writes.Add(new(info.TargetRelativePath, info.Sources, info.ReplacesExistingOutput, "Update the Z-A archive descriptor."));
            }
            foreach (var mutation in batch.OutputMutations)
            {
                var exists = File.Exists(ZaWorkflowFileSource.ResolveStandaloneOutputPath(paths, mutation.RelativePath));
                writes.Add(new(mutation.RelativePath, [new(ProjectFileLayer.Base, "exefs/main"), new(ProjectFileLayer.Base, ZaGiftReceiver.Metadata)],
                    exists, mutation.RelativePath == ZaGiftReceiver.Slot ? "Update the local gift library." : "Update local gift runtime metadata.")
                    { DeletesOutput = mutation.Bytes == null });
            }
            return new ChangePlan(session.Id, writes, errors);
        }, mode);

    internal ApplyResult ApplyChangePlan(ProjectPaths paths, EditSession session, ChangePlan reviewed, ZaOutputMode mode, EditSession? combined = null)
    {
        using var scope = ZaWorkflowFileSource.BeginFreshReadScope(paths);
        var current = CreateChangePlan(paths, session, mode, combined);
        var errors = current.Diagnostics.ToList();
        var written = new List<ProjectFileReference>();
        OutputApplyResult? transaction = null;
        bool Matches() => ZaEditSessionSupport.ReviewedPlanMatchesCurrentPlan(reviewed, CreateChangePlan(paths, session, mode, combined));
        if (!ZaEditSessionSupport.ReviewedPlanMatchesCurrentPlan(reviewed, current))
            errors.Add(Error("KM-ZA-MYSTERY-GIFT-PLAN-STALE", "The Mystery Gift output changed. Review the new plan."));
        if (errors.Count == 0 && Prepare(paths, session, mode, errors, combined) is { } batch)
        {
            try
            {
                transaction = ZaWorkflowFileSource.ApplyHybridMixedBatch(paths, mode, false, () => batch, revalidateReviewedState: Matches);
                written.AddRange(current.Writes.Where(w => !w.DeletesOutput).Select(w => new ProjectFileReference(ProjectFileLayer.Generated, w.TargetRelativePath)));
            }
            catch (Exception ex) when (Expected(ex))
            {
                if (ex is ZaOutputApplyNotCommittedException failed) transaction = failed.Result;
                errors.Add(Error("KM-ZA-MYSTERY-GIFT-APPLY-FAILED", "The Mystery Gift output could not be applied."));
            }
        }
        return ZaEditSessionSupport.CreateApplyResult(Guid.NewGuid().ToString("N"), DateTimeOffset.UtcNow, current, written, errors, transaction);
    }
}
