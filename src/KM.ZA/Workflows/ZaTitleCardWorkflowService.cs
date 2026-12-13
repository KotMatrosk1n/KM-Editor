// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using KM.Core.Diagnostics;
using KM.Core.Editing;
using KM.Core.Files;
using KM.Core.Output;
using KM.Core.Projects;
using KM.Formats.ZA;

namespace KM.ZA.Workflows;

public sealed record ZaTitleCard(string Revision, string Preview, string OriginalPreview, bool IsOriginal);
public sealed record ZaTitleCardWorkflow(ZaWorkflowSummary Summary, ZaTitleCard? Card,
    IReadOnlyList<ValidationDiagnostic> Diagnostics);
public sealed record ZaTitleCardEditResult(EditSession Session, IReadOnlyList<ValidationDiagnostic> Diagnostics);

internal sealed class ZaTitleCardWorkflowService(ProjectWorkspaceService workspace, ZaWorkflowFileSource files)
{
    internal const string Domain = "workflow.title-card";
    private const string Label = "Title Card";
    private const string RecordId = "opening-title";
    private const string Field = "lettering";
    private const int MaximumEncodedLength = 180_000;
    private const string SharedPath = "ui/data/transition/transition_title_00.arc";
    private const string EnglishPath = "ui/data/transition/transition_title_00_eng.arc";

    // If the packed localized entry is absent, the game opens the shared archive instead.
    // Export consistent lettering for both the shared and localized lookup paths.
    private static readonly string[] TitlePaths =
    [
        SharedPath, EnglishPath,
        "ui/data/transition/transition_title_00_spa.arc",
        "ui/data/transition/transition_title_00_ltm.arc",
        "ui/data/transition/transition_title_00_fre.arc",
        "ui/data/transition/transition_title_00_ger.arc",
        "ui/data/transition/transition_title_00_ita.arc",
        "ui/data/transition/transition_title_00_kor.arc",
        "ui/data/transition/transition_title_00_sch.arc",
        "ui/data/transition/transition_title_00_tch.arc",
    ];

    internal ZaWorkflowSummary CreateSummary(OpenedProject project) =>
        ZaWorkflowSupport.CreateSummary(project, ZaWorkflowIds.TitleCard, Label, "Change the lettering in the opening cinematic.");

    internal ZaTitleCardWorkflow Load(ProjectPaths paths)
    {
        var project = workspace.Open(paths);
        var summary = CreateSummary(project);
        if (summary.Availability == ZaWorkflowAvailability.Disabled)
            return new(summary, null, summary.Diagnostics);

        try
        {
            var source = Read(project);
            var english = source.Archives.Single(archive => archive.Path == EnglishPath);
            var current = source.Archives.FirstOrDefault(archive => archive.HasChangedLettering);
            var originalPreview = Pack(english.Original.ReadLettering());
            var preview = current is null ? originalPreview : Pack(current.Current.ReadLettering());
            return new(summary, new(source.Revision, preview, originalPreview, current is null), []);
        }
        catch (Exception exception) when (IsSourceFailure(exception))
        {
            return new(summary with { Availability = ZaWorkflowAvailability.Disabled }, null,
                [Diagnostic("SOURCE-UNAVAILABLE", "The opening title archives could not be read.")]);
        }
    }

    internal ZaTitleCardEditResult Stage(ProjectPaths paths, EditSession? session, string sourceRevision,
        string? text, string? mask, int? fontSize, int? letterSpacing, string? fontId)
    {
        using var reads = ZaWorkflowFileSource.BeginFreshReadScope(paths);
        var active = session ?? EditSession.Start();
        var diagnostics = new List<ValidationDiagnostic>();
        var project = workspace.Open(paths);
        if (!ZaEditSessionSupport.CanEdit(project, CreateSummary(project), [], Domain, diagnostics))
            return new(active, diagnostics);

        if (fontId is not null && !ValidFont(fontId))
            return new(active, [Diagnostic("FONT-INVALID", "Choose a valid title card font.")]);

        if ((fontSize.HasValue || letterSpacing.HasValue || fontId is not null)
            && (text is null || !ValidFormat(fontSize, letterSpacing)))
            return new(active, [Diagnostic("FORMAT-INVALID", "Choose a font size from 8 to 96 px and letter spacing from 0 to 48 px.")]);

        if (!TryReadLettering(text, mask, out _))
            return new(active, [Diagnostic("LETTERING-INVALID", "Enter visible lettering on one line, up to 64 characters.")]);

        try
        {
            var source = Read(project);
            if (sourceRevision != source.Revision)
                return new(active, [Diagnostic("SOURCE-STALE", "The title card changed. Reload the editor before staging.")]);

            if (text is null && !source.Archives.Any(archive => archive.HasChangedLettering))
            {
                var pending = active.PendingEdits.Where(edit => edit.Domain != Domain || edit.RecordId != RecordId).ToArray();
                return new(active with { PendingEdits = pending }, diagnostics);
            }

            var summary = text is null ? "Restore the opening title" : $"Opening title: {text}";
            var value = text is null ? "" : text + "\n" + mask;
            // Keep the editable settings with the staged mask. Only the mask goes into the archives.
            if (fontSize.HasValue)
                value += FormattableString.Invariant($"\n{fontSize},{letterSpacing}");
            if (fontId is not null)
                value += "\n" + fontId;
            var replacement = new PendingEdit(Domain, summary, source.References, RecordId, Field, value, source.Revision);
            return new(ZaEditSessionSupport.ReplacePendingEdit(active, replacement), diagnostics);
        }
        catch (Exception exception) when (IsSourceFailure(exception))
        {
            return new(active, [Diagnostic("SOURCE-UNAVAILABLE", "The opening title archives could not be read.")]);
        }
    }

    internal ZaEditSessionValidation Validate(ProjectPaths paths, EditSession session)
    {
        using var reads = ZaWorkflowFileSource.BeginFreshReadScope(paths);
        var diagnostics = new List<ValidationDiagnostic>();
        _ = Prepare(paths, session, diagnostics);
        return new(session, diagnostics.All(item => item.Severity != DiagnosticSeverity.Error), diagnostics);
    }

    internal ChangePlan CreateChangePlan(ProjectPaths paths, EditSession session, ZaOutputMode mode) =>
        ZaChangePlanSourceGuard.Capture(paths, session, () => CreateChangePlanCore(paths, session, mode), mode);

    private ChangePlan CreateChangePlanCore(ProjectPaths paths, EditSession session, ZaOutputMode mode)
    {
        var diagnostics = new List<ValidationDiagnostic>();
        var prepared = Prepare(paths, session, diagnostics);
        if (prepared is null)
            return new(session.Id, [], diagnostics);

        var writes = new List<PlannedFileWrite>();
        var restoring = prepared.Mask is null;
        foreach (var archive in prepared.Source.Archives)
        {
            var info = ZaWorkflowFileSource.CreatePlannedWrite(paths, archive.Path, [archive.Reference], mode);
            if (restoring)
            {
                if (!info.ReplacesExistingOutput)
                    continue;
                var target = ZaWorkflowFileSource.ResolveOutputPath(paths, archive.Path, mode);
                if (new FileInfo(target).Length > ZaTitleCardArchive.MaximumArchiveLength
                    || !new ZaTitleCardArchive(File.ReadAllBytes(target)).CanRestoreTo(archive.Original))
                {
                    diagnostics.Add(Diagnostic("RESTORE-CONFLICT", "The output archive also contains other changes.", archive.Path));
                    continue;
                }
            }

            writes.Add(new(info.TargetRelativePath, info.Sources, info.ReplacesExistingOutput,
                restoring ? "Remove the opening title override." : "Replace the opening title lettering.")
            {
                DeletesOutput = restoring,
            });
        }

        if (writes.Count == 0 && diagnostics.Count == 0)
            diagnostics.Add(Diagnostic("NO-OUTPUT", "No opening title overrides exist in the selected output mode."));
        if (diagnostics.Count > 0)
            return new(session.Id, [], diagnostics);

        if (mode == ZaOutputMode.Standalone)
        {
            var descriptor = ZaWorkflowFileSource.CreateDescriptorPlannedWrite(paths);
            writes.Add(new(descriptor.TargetRelativePath, descriptor.Sources, descriptor.ReplacesExistingOutput,
                "Update the Z-A archive descriptor for the opening title."));
        }

        return new(session.Id, writes, diagnostics);
    }

    internal ApplyResult ApplyChangePlan(ProjectPaths paths, EditSession session, ChangePlan reviewedPlan, ZaOutputMode mode)
    {
        using var reads = ZaWorkflowFileSource.BeginFreshReadScope(paths);
        var current = CreateChangePlan(paths, session, mode);
        var diagnostics = current.Diagnostics.ToList();
        var written = new List<ProjectFileReference>();
        OutputApplyResult? transaction = null;

        bool ReviewMatches() => ZaEditSessionSupport.ReviewedPlanMatchesCurrentPlan(reviewedPlan, CreateChangePlan(paths, session, mode));

        if (!ZaEditSessionSupport.ReviewedPlanMatchesCurrentPlan(reviewedPlan, current))
            diagnostics.Add(Diagnostic("PLAN-STALE", "The title card source or output changed. Review the changes again."));

        if (diagnostics.All(item => item.Severity != DiagnosticSeverity.Error)
            && Prepare(paths, session, diagnostics) is { } prepared)
        {
            try
            {
                ZaWorkflowFileWrite[] writes = [];
                string[] deletes = [];
                if (prepared.Mask is { } mask)
                {
                    var shared = prepared.Source.Archives.Single(archive => archive.Path == SharedPath);
                    var english = prepared.Source.Archives.Single(archive => archive.Path == EnglishPath).Original;
                    // Preserve the authored outline and blur, and avoid another lossy BC4 pass.
                    var sharedBytes = mask.AsSpan().SequenceEqual(english.ReadLettering())
                        ? shared.Current.CopyLetteringFrom(english)
                        : shared.Current.ReplaceLettering(mask);
                    var lettering = new ZaTitleCardArchive(sharedBytes);
                    writes = prepared.Source.Archives.Select(archive => new ZaWorkflowFileWrite(archive.Path,
                        archive.Path == SharedPath ? sharedBytes : archive.Current.CopyLetteringFrom(lettering))).ToArray();
                }
                else
                {
                    var reviewedDeletes = current.Writes.Where(write => write.DeletesOutput)
                        .Select(write => write.TargetRelativePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    deletes = TitlePaths.Where(path => reviewedDeletes.Contains(
                        ZaWorkflowFileSource.CreatePlannedWrite(paths, path, [], mode).TargetRelativePath)).ToArray();
                }

                transaction = ZaWorkflowFileSource.ApplyBatch(paths, writes, deletes, mode, revalidateReviewedState: ReviewMatches);
                written.AddRange(writes.Select(write => ZaEditSessionSupport.GeneratedReference(write.VirtualPath, mode)));
                if (mode == ZaOutputMode.Standalone)
                    written.Add(ZaEditSessionSupport.GeneratedDescriptorReference());
            }
            catch (Exception exception) when (IsSourceFailure(exception))
            {
                if (exception is ZaOutputApplyNotCommittedException failed)
                    transaction = failed.Result;
                diagnostics.Add(Diagnostic("APPLY-FAILED", "The title card output could not be applied."));
            }
        }

        return ZaEditSessionSupport.CreateApplyResult(Guid.NewGuid().ToString("N"), DateTimeOffset.UtcNow,
            current, written, diagnostics.Distinct().ToArray(), transaction);
    }

    private Prepared? Prepare(ProjectPaths paths, EditSession session, List<ValidationDiagnostic> diagnostics)
    {
        var project = workspace.Open(paths);
        if (!ZaEditSessionSupport.CanEdit(project, CreateSummary(project), [], Domain, diagnostics))
            return null;

        if (session.PendingEdits.Count != 1 || session.PendingEdits[0] is not
            { Domain: Domain, Field: Field, RecordId: RecordId, NewValue: { } value }
            || !TryReadPendingLettering(value, out var mask))
        {
            diagnostics.Add(Diagnostic("SESSION-INVALID", "Stage a title card edit before reviewing changes."));
            return null;
        }

        try
        {
            var edit = session.PendingEdits[0];
            var source = Read(project);
            if (source.Revision == edit.Owner && source.References.SequenceEqual(edit.Sources))
                return new(source, mask);
            diagnostics.Add(Diagnostic("SOURCE-STALE", "The staged title card source changed. Stage it again."));
        }
        catch (Exception exception) when (IsSourceFailure(exception))
        {
            diagnostics.Add(Diagnostic("SOURCE-UNAVAILABLE", "The opening title archives could not be read."));
        }

        return null;
    }

    private Source Read(OpenedProject project)
    {
        using var revision = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var archives = new List<Archive>(TitlePaths.Length);
        foreach (var path in TitlePaths)
        {
            var effective = files.Read(project, path);
            var original = files.ReadBase(project, path);
            var reference = ZaWorkflowFileSource.CreateReference(effective);
            revision.AppendData(Encoding.UTF8.GetBytes(path));
            revision.AppendData([(byte)reference.Layer]);
            revision.AppendData(SHA256.HashData(original.Bytes));
            revision.AppendData(SHA256.HashData(effective.Bytes));

            var originalArchive = new ZaTitleCardArchive(original.Bytes);
            var currentArchive = reference.Layer == ProjectFileLayer.Base ? originalArchive : new(effective.Bytes);
            archives.Add(new(path, currentArchive, originalArchive, reference));
        }

        return new(archives, Convert.ToHexString(revision.GetHashAndReset()));
    }

    private static bool TryReadPendingLettering(string value, out byte[]? mask)
    {
        mask = null;
        if (value.Length == 0)
            return true;
        if (value.Length > MaximumEncodedLength + 143)
            return false;

        // Older sessions have only the text and mask.
        var parts = value.Split('\n', 5);
        if (parts.Length == 4 && !ValidFont(parts[3]))
            return false;
        if (parts.Length >= 3)
        {
            var format = parts[2].Split(',', 3);
            if (format.Length != 2
                || !int.TryParse(format[0], NumberStyles.None, CultureInfo.InvariantCulture, out var fontSize)
                || !int.TryParse(format[1], NumberStyles.None, CultureInfo.InvariantCulture, out var letterSpacing)
                || !ValidFormat(fontSize, letterSpacing))
                return false;
        }

        return parts.Length is 2 or 3 or 4 && TryReadLettering(parts[0], parts[1], out mask);
    }

    private static bool ValidFont(string id) =>
        id is "bundled:montserrat" or "bundled:bebas-neue" or "bundled:cinzel" or "bundled:orbitron"
            or "bundled:press-start-2p" or "bundled:noto-sans"
        || (id.StartsWith("system:", StringComparison.Ordinal) && id.Length is > 7 and <= 70 && !id.Any(char.IsControl))
        || (id.StartsWith("import:", StringComparison.Ordinal) && id.Length == 71
            && !id.AsSpan(7).ContainsAnyExcept("0123456789abcdef"));

    private static bool ValidFormat(int? fontSize, int? letterSpacing) =>
        fontSize is >= 8 and <= 96 && letterSpacing is >= 0 and <= 48;

    private static bool TryReadLettering(string? text, string? encoded, out byte[]? mask)
    {
        mask = null;
        if (text is null)
            return encoded is null;
        if (string.IsNullOrWhiteSpace(text) || text.Length > 64 || text.Any(char.IsControl)
            || encoded is null || encoded.Length > MaximumEncodedLength || encoded.Contains('\n'))
            return false;
        try
        {
            using var compressed = new MemoryStream(Convert.FromBase64String(encoded));
            using var stream = new ZLibStream(compressed, CompressionMode.Decompress);
            var pixels = new byte[ZaTitleCardArchive.PixelCount];
            stream.ReadExactly(pixels);
            if (stream.ReadByte() != -1 || !pixels.Any(value => value >= 128))
                return false;
            mask = pixels;
            return true;
        }
        catch (Exception exception) when (exception is FormatException or IOException or InvalidDataException)
        {
            return false;
        }
    }

    private static string Pack(byte[] pixels)
    {
        using var compressed = new MemoryStream();
        using (var stream = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
            stream.Write(pixels);
        return Convert.ToBase64String(compressed.ToArray());
    }

    private static bool IsSourceFailure(Exception exception) =>
        exception is IOException or InvalidDataException or UnauthorizedAccessException or SecurityException
            or ArgumentException or InvalidOperationException or NotSupportedException or OverflowException;

    private static ValidationDiagnostic Diagnostic(string code, string message, string? path = null) =>
        new(DiagnosticSeverity.Error, message, path is null ? null : $"romfs/{path}", Domain) { Code = $"KM-ZA-TITLE-CARD-{code}" };

    private sealed record Archive(string Path, ZaTitleCardArchive Current, ZaTitleCardArchive Original, ProjectFileReference Reference)
    {
        public bool HasChangedLettering => Current != Original && !Current.HasSameLettering(Original);
    }

    private sealed record Source(IReadOnlyList<Archive> Archives, string Revision)
    {
        public IReadOnlyList<ProjectFileReference> References => Archives.Select(archive => archive.Reference).ToArray();
    }

    private sealed record Prepared(Source Source, byte[]? Mask);
}