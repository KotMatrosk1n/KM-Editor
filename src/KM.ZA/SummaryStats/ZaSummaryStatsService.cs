// SPDX-License-Identifier: GPL-3.0-only

using System.Security.Cryptography;
using KM.Core.Diagnostics;
using KM.Core.Editing;
using KM.Core.Files;
using KM.Core.Output;
using KM.Core.Projects;
using KM.Formats.Executable;
using KM.ZA.ExeFs;
using KM.ZA.MysteryGifts;
using KM.ZA.Workflows;

namespace KM.ZA.SummaryStats;

public sealed record ZaSummaryStatsWorkflow(ZaWorkflowSummary Summary, string SourceRevision, bool Enabled,
    bool AppliedEnabled, IReadOnlyList<ValidationDiagnostic> Diagnostics);

public sealed record ZaSummaryStatsResult(ZaSummaryStatsWorkflow Workflow, EditSession Session,
    IReadOnlyList<ValidationDiagnostic> Diagnostics);

internal sealed class ZaSummaryStatsService(ProjectWorkspaceService workspace)
{
    internal const string Domain = "workflow.summaryStats";
    internal const string Slot = "exefs/subsdk7";
    private const string Label = "EV/IV Screens";
    private const string Record = "za-summary";
    private const string SourceUnavailable = "KM-ZA-SUMMARY-STATS-SOURCE-UNAVAILABLE";
    private const string Stale = "KM-ZA-SUMMARY-STATS-SOURCE-STALE";
    private static readonly ProjectFileReference[] Sources =
        [new(ProjectFileLayer.Base, "exefs/main"), new(ProjectFileLayer.Base, ZaGuestMetadata.PathName)];
    private static readonly Lazy<byte[]> Module = new(() =>
    {
        using var stream = typeof(ZaSummaryStatsService).Assembly.GetManifestResourceStream("KM.ZA.Resources.km-za-summary.nso")
            ?? throw new InvalidDataException("The EV/IV Screens module is missing.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    });

    internal static bool InstalledAt(ProjectPaths paths)
    {
        if (string.IsNullOrWhiteSpace(paths.OutputRootPath)) return false;
        var file = new FileInfo(ZaWorkflowFileSource.ResolveStandaloneOutputPath(paths, Slot));
        return file.Exists && file.Length == Module.Value.Length && Installed(ZaGuestMetadata.Output(paths, Slot));
    }

    private static bool Installed(byte[]? module) => module != null && module.AsSpan().SequenceEqual(Module.Value);

    internal ZaWorkflowSummary CreateSummary(OpenedProject project) =>
        ZaWorkflowSupport.CreateSummary(project, "summaryStats", Label, "Show raw IVs and numeric EVs on the Pokemon Summary screen.");

    private sealed record Source(string Revision, bool Applied, byte[]? Metadata, byte[] Required, bool Gifts);

    private static ValidationDiagnostic Error(string code, string message) =>
        new(DiagnosticSeverity.Error, message, null, Domain, "enabled") { Code = code };

    private static bool Expected(Exception ex) => ex is InvalidDataException or IOException or UnauthorizedAccessException
        or ArgumentException or OverflowException or InvalidOperationException or System.Text.Json.JsonException or IndexOutOfRangeException;

    private static ValidationDiagnostic SourceError(Exception ex) => Error(SourceUnavailable,
        ex is InvalidDataException ? ex.Message : "Check the Z-A 2.0.2 ExeFS and output files.");

    private static Source Read(OpenedProject project)
    {
        var paths = project.Paths;
        if (string.IsNullOrWhiteSpace(paths.BaseExeFsPath) ||
            ZaExeFsMainFileResolver.ResolveEffective(project) is not { } main || ZaExeFsMainFileResolver.IsPatchPath(main.Reference.RelativePath))
            throw new InvalidDataException("The EV/IV Screens editor requires the Z-A 2.0.2 ExeFS and an output that loads modules.");
        var module = ZaGuestMetadata.Output(paths, Slot);
        if (File.Exists(Path.Combine(paths.BaseExeFsPath, "subsdk7")) || module != null && !Installed(module))
            throw new InvalidDataException("Another module or unsupported changes occupy exefs/subsdk7.");
        var bytes = main.ReadBytes();
        var nso = NsoFile.Inspect(bytes);
        if (Convert.ToHexString(nso.BuildId) != "B1F12FD919EAE86AB8A978317677E64BCE443D1F000000000000000000000000"
            || nso.Text.Header.MemoryOffset != 0 || nso.Ro.Header.MemoryOffset != 0x3164000 || nso.Data.Header.MemoryOffset != 0x3BC2000
            || !MatchesSummaryCode(nso.Text.DecompressedData))
            throw new InvalidDataException("The EV/IV Screens editor requires matching Z-A 2.0.2 Summary and controller code.");
        foreach (var segment in new[] { (nso.Text, NsoFlags.CheckHashText), (nso.Ro, NsoFlags.CheckHashRo), (nso.Data, NsoFlags.CheckHashData) })
            if (nso.Flags.HasFlag(segment.Item2) && !NsoFile.ComputeHash(segment.Item1.DecompressedData).SequenceEqual(segment.Item1.Hash))
                throw new InvalidDataException("A Z-A executable checksum is invalid.");

        var metadata = ZaGuestMetadata.Output(paths, ZaGuestMetadata.PathName);
        var gifts = ZaGuestMetadata.Output(paths, ZaGiftReceiver.Slot);
        var active = gifts != null && ZaGiftReceiver.Read(gifts, out _).Gifts.Any(g => g.Enabled);
        var required = ZaGuestMetadata.Required(paths, metadata, module != null || gifts != null);
        using var revision = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var input in new[] { bytes, metadata, module, gifts, required, Module.Value })
            revision.AppendData(input == null ? new byte[32] : SHA256.HashData(input));
        return new(Convert.ToHexString(revision.GetHashAndReset()), module != null, metadata, required, active);
    }

    // Other editors patch main. Pin the functions and call sites used by this module only.
    private static bool MatchesSummaryCode(byte[] text)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(text.AsSpan(0x1944C, 0x1C0));
        hash.AppendData(text.AsSpan(0x23D414, 0x164));
        hash.AppendData(text.AsSpan(0x699930, 0x70));
        hash.AppendData(text.AsSpan(0x8CCC24, 0x70));
        hash.AppendData(text.AsSpan(0xB240AC, 0x340));
        hash.AppendData(text.AsSpan(0x12D4BE4, 0x4));
        hash.AppendData(text.AsSpan(0x12D59F8, 0x4));
        hash.AppendData(text.AsSpan(0x12D6228, 0x4));
        hash.AppendData(text.AsSpan(0x12D6820, 0x4));
        hash.AppendData(text.AsSpan(0x12D6D80, 0x4));
        hash.AppendData(text.AsSpan(0x15004BC, 0xFC));
        hash.AppendData(text.AsSpan(0x2632700, 0x1C0));
        hash.AppendData(text.AsSpan(0x264FBB0, 0x60));
        hash.AppendData(text.AsSpan(0x2D2BBCC, 0x84));
        hash.AppendData(text.AsSpan(0x2D6F188, 0x240));
        hash.AppendData(text.AsSpan(0x31616F0, 0x2A0));
        return Convert.ToHexString(hash.GetHashAndReset()) == "20BEE9AC72FF99F60F1E90D06B418C3E7D4A87C9039CFA6920F6843F8413CFCF";
    }

    internal ZaSummaryStatsWorkflow Load(ProjectPaths paths, EditSession? session)
    {
        var project = workspace.Open(paths);
        var summary = CreateSummary(project);
        try
        {
            var source = Read(project);
            var pending = session?.PendingEdits.FirstOrDefault(e => e.Domain == Domain);
            if (pending != null && !Matches(pending, source))
                return new(summary, source.Revision, source.Applied, source.Applied, [Error(Stale, "The Summary source changed. Reload the project.")]);
            return new(summary, source.Revision, pending == null ? source.Applied : pending.NewValue == "true", source.Applied, []);
        }
        catch (Exception ex) when (Expected(ex)) { return new(summary, "", false, false, [SourceError(ex)]); }
    }

    private static bool Matches(PendingEdit edit, Source source) =>
        edit is { Domain: Domain, Field: "enabled", RecordId: Record, NewValue: "true" or "false" }
        && edit.Owner == source.Revision && edit.Sources.SequenceEqual(Sources);

    internal ZaSummaryStatsResult Stage(ProjectPaths paths, EditSession? session, string revision, bool enabled)
    {
        var active = session ?? EditSession.Start();
        var workflow = Load(paths, active);
        var errors = workflow.Diagnostics.ToList();
        if (errors.Count == 0 && revision != workflow.SourceRevision)
            errors.Add(Error(Stale, "The Summary source changed. Reload the project."));
        if (errors.Count != 0 || !ZaEditSessionSupport.CanEdit(workspace.Open(paths), workflow.Summary, [], Domain, errors))
            return new(workflow, active, errors);

        var next = enabled == workflow.AppliedEnabled
            ? active with { PendingEdits = active.PendingEdits.Where(e => e.Domain != Domain).ToArray() }
            : ZaEditSessionSupport.ReplacePendingEdit(active,
                new PendingEdit(Domain, Label, Sources, Record, "enabled", enabled ? "true" : "false", revision));
        return new(workflow with { Enabled = enabled }, next, []);
    }

    internal ZaEditSessionValidation Validate(ProjectPaths paths, EditSession session)
    {
        var errors = new List<ValidationDiagnostic>();
        _ = Prepare(paths, session, ZaOutputMode.Standalone, errors);
        return new(session, errors.Count == 0, errors);
    }

    private ZaStandaloneMixedBatch? Prepare(ProjectPaths paths, EditSession session, ZaOutputMode mode,
        List<ValidationDiagnostic> errors, EditSession? combined = null)
    {
        try
        {
            if (mode == ZaOutputMode.ZaRecomp)
            {
                errors.Add(Error("KM-ZA-SUMMARY-STATS-OUTPUT-UNSUPPORTED", "ZA Recomp cannot load the EV/IV Screens module."));
                return null;
            }
            var project = workspace.Open(paths);
            if (!ZaEditSessionSupport.CanEdit(project, CreateSummary(project), [], Domain, errors)) return null;
            var source = Read(project);
            if (session.PendingEdits is not [var edit] || !Matches(edit, source) || (edit.NewValue == "true") == source.Applied)
            {
                errors.Add(Error(Stale, "The Summary source changed. Reload the project."));
                return null;
            }
            var enabled = edit.NewValue == "true";
            var mutations = new List<ZaStandaloneOutputMutation> { new(Slot, enabled ? Module.Value : null) };
            // A mixed apply delegates shared metadata to Summary, including swapping modules in one transaction.
            var library = combined?.PendingEdits.FirstOrDefault(e => e.Domain == ZaMysteryGiftService.Domain)?.NewValue;
            var gifts = library == null ? source.Gifts : ZaGiftCards.Parse(library).Gifts.Any(g => g.Enabled);
            if (enabled || gifts)
            {
                if (source.Metadata == null) mutations.Add(new(ZaGuestMetadata.PathName, source.Required));
            }
            else if (source.Metadata != null && !ReferenceEquals(source.Metadata, source.Required))
                mutations.Add(new(ZaGuestMetadata.PathName, null));
            return new([], [], mutations);
        }
        catch (Exception ex) when (Expected(ex)) { errors.Add(SourceError(ex)); return null; }
    }

    internal ChangePlan CreateChangePlan(ProjectPaths paths, EditSession session, ZaOutputMode mode, EditSession? combined = null) =>
        ZaChangePlanSourceGuard.Capture(paths, session, () =>
        {
            var errors = new List<ValidationDiagnostic>();
            var batch = Prepare(paths, session, mode, errors, combined);
            if (batch == null) return new ChangePlan(session.Id, [], errors);
            var writes = new List<PlannedFileWrite>();
            foreach (var mutation in batch.OutputMutations)
            {
                var exists = File.Exists(ZaWorkflowFileSource.ResolveStandaloneOutputPath(paths, mutation.RelativePath));
                writes.Add(new(mutation.RelativePath, [new(ProjectFileLayer.Base, "exefs/main"), new(ProjectFileLayer.Base, ZaGuestMetadata.PathName)],
                    exists, mutation.RelativePath == Slot ? "Update EV/IV Screens." : "Update shared Z-A runtime metadata.")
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
            errors.Add(Error("KM-ZA-SUMMARY-STATS-PLAN-STALE", "The EV/IV Screens output changed. Review the new plan."));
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
                errors.Add(Error("KM-ZA-SUMMARY-STATS-APPLY-FAILED", "The EV/IV Screens output could not be applied."));
            }
        }
        return ZaEditSessionSupport.CreateApplyResult(Guid.NewGuid().ToString("N"), DateTimeOffset.UtcNow, current, written, errors, transaction);
    }
}
