// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Diagnostics;
using KM.Core.Editing;
using KM.Core.Files;
using KM.Core.Projects;
using KM.Formats.SwSh;
using KM.SwSh.Editing;
using KM.SwSh.Items;
using KM.SwSh.Workflows;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace KM.SwSh.Text;

public sealed class SwShTextEditSessionService
{
    public const string TextValueField = SwShTextWorkflowService.TextValueField;

    private const string TextEditDomain = "workflow.text";

    private readonly ProjectWorkspaceService projectWorkspaceService;
    private readonly SwShTextWorkflowService textWorkflowService;

    public SwShTextEditSessionService(
        ProjectWorkspaceService? projectWorkspaceService = null,
        SwShTextWorkflowService? textWorkflowService = null)
    {
        this.projectWorkspaceService = projectWorkspaceService ?? new ProjectWorkspaceService();
        this.textWorkflowService = textWorkflowService ?? new SwShTextWorkflowService();
    }

    public EditSession StartSession()
    {
        return EditSession.Start();
    }

    public SwShTextEditResult UpdateEntry(
        ProjectPaths paths,
        EditSession? session,
        string textKey,
        string value,
        SwShTextWorkflowQuery? query = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(textKey);
        ArgumentNullException.ThrowIfNull(value);

        var currentSession = session ?? StartSession();
        var project = projectWorkspaceService.Open(paths);
        var sourceWorkflow = textWorkflowService.LoadForEdit(project, textKey, query);
        var workflow = OverlayPendingEdits(sourceWorkflow, currentSession.PendingEdits);
        var diagnostics = new List<ValidationDiagnostic>();

        if (!CanEditText(project, workflow, diagnostics))
        {
            return new SwShTextEditResult(workflow, currentSession, diagnostics);
        }

        var selectedEntry = workflow.Entries.FirstOrDefault(entry =>
            string.Equals(entry.TextKey, textKey, StringComparison.Ordinal));
        var sourceEntry = sourceWorkflow.Entries.FirstOrDefault(entry =>
            string.Equals(entry.TextKey, textKey, StringComparison.Ordinal));
        if (selectedEntry is null || sourceEntry is null)
        {
            diagnostics.Add(CreateDiagnostic(
                DiagnosticSeverity.Error,
                $"Text entry '{textKey}' is not present in the loaded Text workflow.",
                field: "textKey",
                expected: "Existing text entry"));
            return new SwShTextEditResult(workflow, currentSession, diagnostics);
        }

        if (string.Equals(value, sourceEntry.Value, StringComparison.Ordinal))
        {
            var revertedSession = RemovePendingTextEdit(currentSession, textKey);
            return new SwShTextEditResult(
                OverlayPendingEdits(sourceWorkflow, revertedSession.PendingEdits),
                revertedSession,
                diagnostics);
        }

        var pendingEdit = CreatePendingEdit(sourceEntry, value, diagnostics);
        if (pendingEdit is null)
        {
            return new SwShTextEditResult(workflow, currentSession, diagnostics);
        }

        var updatedSession = ReplacePendingTextEdit(currentSession, pendingEdit);

        return new SwShTextEditResult(
            OverlayPendingEdits(sourceWorkflow, updatedSession.PendingEdits),
            updatedSession,
            diagnostics);
    }

    public SwShEditSessionValidation Validate(ProjectPaths paths, EditSession session)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(session);

        var project = projectWorkspaceService.Open(paths);
        return Validate(project, session);
    }

    private SwShEditSessionValidation Validate(OpenedProject project, EditSession session)
    {
        var diagnostics = new List<ValidationDiagnostic>();
        var textEdits = session.PendingEdits.Where(IsTextEdit).ToArray();
        var summary = textWorkflowService.CreateSummary(project);

        if (CanEditText(project, summary, diagnostics))
        {
            ValidatePendingEdits(project, textEdits, diagnostics);
        }

        if (textEdits.Length > 0 && diagnostics.All(diagnostic => diagnostic.Severity != DiagnosticSeverity.Error))
        {
            diagnostics.Add(CreateDiagnostic(
                DiagnosticSeverity.Info,
                "Pending text change is valid."));
        }

        return new SwShEditSessionValidation(
            session,
            diagnostics.All(diagnostic => diagnostic.Severity != DiagnosticSeverity.Error),
            diagnostics);
    }

    public ChangePlan CreateChangePlan(ProjectPaths paths, EditSession session)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(session);

        projectWorkspaceService.ClearMemoryCache();
        var project = projectWorkspaceService.Open(paths);
        var validation = Validate(project, session);
        var diagnostics = validation.Diagnostics.ToList();
        var textEdits = session.PendingEdits.Where(IsTextEdit).ToArray();

        if (textEdits.Length == 0)
        {
            diagnostics.Add(CreateDiagnostic(
                DiagnosticSeverity.Error,
                "Create a pending Text edit before reviewing a change plan.",
                expected: "Pending text edit") with { Code = EditDiagnosticCodes.SessionEmpty });
        }

        if (diagnostics.Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
        {
            return new ChangePlan(session.Id, Array.Empty<PlannedFileWrite>(), diagnostics);
        }

        var writes = CreatePlannedWrites(project, paths, textEdits, diagnostics);
        if (diagnostics.Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
        {
            return new ChangePlan(session.Id, Array.Empty<PlannedFileWrite>(), diagnostics);
        }

        diagnostics.Add(CreateDiagnostic(
            DiagnosticSeverity.Info,
            $"Change plan preview contains {writes.Count} target file{(writes.Count == 1 ? string.Empty : "s")}."));

        return SwShChangePlanSourceGuard.CaptureWithAssignmentSources(
            paths,
            new ChangePlan(session.Id, writes, diagnostics));
    }

    public ApplyResult ApplyChangePlan(ProjectPaths paths, EditSession session, ChangePlan reviewedPlan)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(reviewedPlan);

        try
        {
            return ApplyChangePlanCore(paths, session, reviewedPlan);
        }
        finally
        {
            projectWorkspaceService.ClearMemoryCache();
        }
    }

    private ApplyResult ApplyChangePlanCore(ProjectPaths paths, EditSession session, ChangePlan reviewedPlan)
    {
        var applyId = Guid.NewGuid().ToString("N");
        var appliedAt = DateTimeOffset.UtcNow;
        var currentPlan = CreateChangePlan(paths, session);
        var diagnostics = currentPlan.Diagnostics.ToList();
        var writtenFiles = new List<ProjectFileReference>();

        if (!ChangePlanReview.Matches(reviewedPlan, currentPlan))
        {
            diagnostics.Add(CreateDiagnostic(
                DiagnosticSeverity.Error,
                "Reviewed change plan is stale. Review the change plan again before applying.",
                expected: "Current reviewed Text change plan") with { Code = EditDiagnosticCodes.PlanStale });
        }

        diagnostics.AddRange(SwShChangePlanSourceGuard.Validate(paths, reviewedPlan));

        if (diagnostics.Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
        {
            return CreateApplyResult(applyId, appliedAt, currentPlan, writtenFiles, diagnostics);
        }

        if (!SwShChangePlanSourceGuard.TryAcquireApplyScope(
                paths,
                currentPlan,
                out var applyScope,
                out var scopeDiagnostics))
        {
            return CreateApplyResult(applyId, appliedAt, currentPlan, writtenFiles, scopeDiagnostics);
        }

        using var verifiedApply = applyScope!;
        paths = verifiedApply.ApplyPaths;
        var project = projectWorkspaceService.Open(paths);
        var pendingOutputs = new List<TextOutput>();
        var textEdits = session.PendingEdits.Where(IsTextEdit).ToArray();

        foreach (var editGroup in textEdits.GroupBy(
                     edit => GetSourceFile(edit.RecordId),
                     StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(editGroup.Key))
            {
                diagnostics.Add(CreateDiagnostic(
                    DiagnosticSeverity.Error,
                    "Pending text edit does not include a valid source file.",
                    field: "textKey",
                    expected: "Text key in source#line format"));
                continue;
            }

            var source = SwShTextWorkflowService.ResolveWorkflowFile(project, editGroup.Key);
            if (source is null)
            {
                diagnostics.Add(CreateDiagnostic(
                    DiagnosticSeverity.Error,
                    $"Text apply could not resolve source message table '{editGroup.Key}'.",
                    file: editGroup.Key,
                    expected: "Loaded Sword/Shield message table"));
                continue;
            }

            var targetPath = ResolveOutputPath(paths, source.Entry.RelativePath, diagnostics);
            if (targetPath is null)
            {
                continue;
            }

            try
            {
                var textFile = SwShGameTextFile.Parse(File.ReadAllBytes(source.AbsolutePath));
                var lines = textFile.Lines.ToArray();

                foreach (var edit in editGroup)
                {
                    if (!SwShTextWorkflowService.TryParseTextKey(edit.RecordId, out _, out var lineIndex)
                        || lineIndex >= lines.Length)
                    {
                        diagnostics.Add(CreateDiagnostic(
                            DiagnosticSeverity.Error,
                            "Pending text edit targets a line that is not loaded.",
                            field: "textKey",
                            expected: "Existing text line"));
                        continue;
                    }

                    var value = edit.NewValue ?? string.Empty;
                    if (!TryValidateTextValue(value, diagnostics))
                    {
                        continue;
                    }

                    lines[lineIndex] = lines[lineIndex] with { Text = value };
                }

                pendingOutputs.Add(new TextOutput(
                    source.Entry.RelativePath,
                    targetPath,
                    textFile.WritePreserving(lines)));
            }
            catch (InvalidDataException exception)
            {
                diagnostics.Add(CreateDiagnostic(
                    DiagnosticSeverity.Error,
                    $"Text source file could not be decoded: {exception.Message}",
                    file: source.Entry.RelativePath,
                    expected: "Sword/Shield encrypted text table"));
            }
            catch (IOException exception)
            {
                diagnostics.Add(CreateDiagnostic(
                    DiagnosticSeverity.Error,
                    $"Text source file could not be read: {exception.Message}",
                    file: source.Entry.RelativePath,
                    expected: "Readable Sword/Shield message table"));
            }
            catch (UnauthorizedAccessException exception)
            {
                diagnostics.Add(CreateDiagnostic(
                    DiagnosticSeverity.Error,
                    $"Text source file could not be read: {exception.Message}",
                    file: source.Entry.RelativePath,
                    expected: "Readable Sword/Shield message table"));
            }
        }

        if (diagnostics.Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
        {
            return CreateApplyResult(applyId, appliedAt, currentPlan, writtenFiles, diagnostics);
        }

        if (!SwShOutputRollbackScope.TryCapture(
                paths,
                currentPlan.Writes.Select(write => write.TargetRelativePath),
                out var rollbackScope,
                out var captureFailure))
        {
            diagnostics.Add(CreateDiagnostic(
                DiagnosticSeverity.Error,
                $"Text could not snapshot output before apply: {captureFailure?.Message ?? "Unknown snapshot error."}",
                file: captureFailure?.RelativePath,
                expected: "Readable existing outputs and writable temporary storage"));
            return CreateApplyResult(applyId, appliedAt, currentPlan, writtenFiles, diagnostics);
        }

        var outputRollback = rollbackScope!;
        using (outputRollback)
        {
            foreach (var output in pendingOutputs)
            {
                try
                {
                    WriteAllBytesAtomically(output.AbsolutePath, output.Contents);
                    writtenFiles.Add(new ProjectFileReference(ProjectFileLayer.Generated, output.RelativePath));
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    diagnostics.Add(CreateDiagnostic(
                        DiagnosticSeverity.Error,
                        $"Text output file could not be written: {exception.Message}",
                        file: output.RelativePath,
                        expected: "Writable output root"));
                    break;
                }
            }

            if (diagnostics.Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
            {
                RollbackFailedApply(outputRollback, writtenFiles, diagnostics);
            }
            else
            {
                outputRollback.Commit();
            }
        }

        if (writtenFiles.Count > 0 && diagnostics.All(diagnostic => diagnostic.Severity != DiagnosticSeverity.Error))
        {
            diagnostics.Add(CreateDiagnostic(
                DiagnosticSeverity.Info,
                "Applied Text change plan to the configured LayeredFS output root."));
        }

        return verifiedApply.Commit(
            CreateApplyResult(applyId, appliedAt, currentPlan, writtenFiles, diagnostics));
    }

    private static bool CanEditText(
        OpenedProject project,
        SwShTextWorkflow workflow,
        ICollection<ValidationDiagnostic> diagnostics)
    {
        if (!project.Health.CanOpenEditableWorkflows || workflow.Summary.Availability != SwShWorkflowAvailability.Available)
        {
            diagnostics.Add(CreateDiagnostic(
                DiagnosticSeverity.Error,
                "Text edit sessions require valid base paths and a valid output root.",
                expected: "Editable project paths") with { Code = EditDiagnosticCodes.PathsInvalid });
            return false;
        }

        foreach (var diagnostic in workflow.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
        {
            diagnostics.Add(diagnostic);
        }

        return diagnostics.All(diagnostic => diagnostic.Severity != DiagnosticSeverity.Error);
    }

    private static bool CanEditText(
        OpenedProject project,
        SwShWorkflowSummary summary,
        ICollection<ValidationDiagnostic> diagnostics)
    {
        if (!project.Health.CanOpenEditableWorkflows
            || summary.Availability != SwShWorkflowAvailability.Available)
        {
            diagnostics.Add(CreateDiagnostic(
                DiagnosticSeverity.Error,
                "Text edit sessions require valid base paths and a valid output root.",
                expected: "Editable project paths") with { Code = EditDiagnosticCodes.PathsInvalid });
            return false;
        }

        foreach (var diagnostic in summary.Diagnostics.Where(diagnostic =>
                     diagnostic.Severity == DiagnosticSeverity.Error))
        {
            diagnostics.Add(diagnostic);
        }

        return diagnostics.All(diagnostic => diagnostic.Severity != DiagnosticSeverity.Error);
    }

    private static void ValidatePendingEdits(
        OpenedProject project,
        IReadOnlyList<PendingEdit> edits,
        ICollection<ValidationDiagnostic> diagnostics)
    {
        var validTargets = new List<(PendingEdit Edit, string VirtualPath, int LineIndex)>();
        foreach (var edit in edits)
        {
            if (!string.Equals(edit.Domain, TextEditDomain, StringComparison.Ordinal))
            {
                diagnostics.Add(CreateDiagnostic(
                    DiagnosticSeverity.Error,
                    $"Pending edit domain '{edit.Domain}' is not supported by the Text workflow.",
                    expected: TextEditDomain));
                continue;
            }

            if (!string.Equals(edit.Field, TextValueField, StringComparison.Ordinal))
            {
                diagnostics.Add(CreateUnsupportedFieldDiagnostic(edit.Field ?? "(missing)"));
                continue;
            }

            if (!SwShTextWorkflowService.TryGetVirtualPathFromTextKey(
                edit.RecordId,
                out var virtualPath,
                out var lineIndex))
            {
                diagnostics.Add(CreateDiagnostic(
                    DiagnosticSeverity.Error,
                    "Pending text edit does not include a valid Sword/Shield message source line.",
                    field: "textKey",
                    expected: "Text key in source#line format"));
                continue;
            }

            validTargets.Add((edit, virtualPath, lineIndex));
        }

        foreach (var targetGroup in validTargets.GroupBy(
            target => target.VirtualPath,
            StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var source = SwShTextWorkflowService.ResolveWorkflowFile(project, targetGroup.Key);
                if (source is null)
                {
                    diagnostics.Add(CreateDiagnostic(
                        DiagnosticSeverity.Error,
                        "Pending text edit targets a source table that is not present.",
                        field: "textKey",
                        file: targetGroup.Key,
                        expected: "Existing Sword/Shield message table"));
                    continue;
                }

                var textFile = SwShGameTextFile.Parse(File.ReadAllBytes(source.AbsolutePath));
                foreach (var target in targetGroup)
                {
                    if (target.LineIndex >= textFile.Lines.Count)
                    {
                        diagnostics.Add(CreateDiagnostic(
                            DiagnosticSeverity.Error,
                            "Pending text edit targets a line that is not present in its source table.",
                            field: "textKey",
                            file: target.VirtualPath,
                            expected: "Existing text line"));
                        continue;
                    }

                    TryValidateTextValue(target.Edit.NewValue ?? string.Empty, diagnostics);
                }
            }
            catch (InvalidDataException exception)
            {
                diagnostics.Add(CreateDiagnostic(
                    DiagnosticSeverity.Error,
                    $"Sword/Shield text source file could not be decoded: {exception.Message}",
                    file: targetGroup.Key,
                    expected: "Sword/Shield encrypted text table"));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                diagnostics.Add(CreateDiagnostic(
                    DiagnosticSeverity.Error,
                    $"Sword/Shield text source file could not be read: {exception.Message}",
                    file: targetGroup.Key,
                    expected: "Readable Sword/Shield message table"));
            }
        }
    }

    private static PendingEdit? CreatePendingEdit(
        SwShTextEntryRecord selectedEntry,
        string value,
        ICollection<ValidationDiagnostic> diagnostics)
    {
        if (!selectedEntry.CanEdit)
        {
            diagnostics.Add(CreateDiagnostic(
                DiagnosticSeverity.Error,
                $"Text entry '{selectedEntry.Label}' is read-only: {selectedEntry.EditBlockedReason}",
                field: TextValueField,
                expected: "Editable text line"));
            return null;
        }

        if (!TryValidateTextValue(value, diagnostics))
        {
            return null;
        }

        return new PendingEdit(
            TextEditDomain,
            $"Set {selectedEntry.Label} to \"{CreatePreview(value)}\".",
            [new ProjectFileReference(selectedEntry.Provenance.SourceLayer, selectedEntry.Provenance.SourceFile)],
            RecordId: selectedEntry.TextKey,
            Field: TextValueField,
            NewValue: value);
    }

    private static bool TryValidateTextValue(
        string value,
        ICollection<ValidationDiagnostic> diagnostics)
    {
        if (value.Length > SwShTextWorkflowService.MaximumTextLength)
        {
            diagnostics.Add(CreateDiagnostic(
                DiagnosticSeverity.Error,
                $"Text value must be {SwShTextWorkflowService.MaximumTextLength} characters or fewer.",
                field: TextValueField,
                expected: "Safe text line length"));
            return false;
        }

        try
        {
            SwShGameTextFile.ValidateText(value);
            return true;
        }
        catch (InvalidDataException exception)
        {
            diagnostics.Add(CreateDiagnostic(
                DiagnosticSeverity.Error,
                exception.Message,
                field: TextValueField,
                expected: "Valid escaped text, [VAR], [WAIT n], [~ n], or {base|ruby} syntax"));
            return false;
        }
    }

    private static EditSession ReplacePendingTextEdit(EditSession session, PendingEdit pendingEdit)
    {
        var pendingEdits = session.PendingEdits
            .Where(edit => !IsSameTextEdit(edit, pendingEdit))
            .Append(pendingEdit)
            .ToArray();

        return session with { PendingEdits = pendingEdits };
    }

    private static EditSession RemovePendingTextEdit(EditSession session, string textKey)
    {
        var pendingEdits = session.PendingEdits
            .Where(edit => !IsTextEdit(edit)
                || !string.Equals(edit.RecordId, textKey, StringComparison.Ordinal)
                || !string.Equals(edit.Field, TextValueField, StringComparison.Ordinal))
            .ToArray();

        return session with { PendingEdits = pendingEdits };
    }

    private static bool IsTextEdit(PendingEdit edit)
    {
        return string.Equals(edit.Domain, TextEditDomain, StringComparison.Ordinal);
    }

    private static bool IsSameTextEdit(PendingEdit candidate, PendingEdit pendingEdit)
    {
        return string.Equals(candidate.Domain, pendingEdit.Domain, StringComparison.Ordinal)
            && string.Equals(candidate.RecordId, pendingEdit.RecordId, StringComparison.Ordinal)
            && string.Equals(candidate.Field, pendingEdit.Field, StringComparison.Ordinal);
    }

    private static SwShTextWorkflow OverlayPendingEdit(SwShTextWorkflow workflow, PendingEdit edit)
    {
        if (!string.Equals(edit.Domain, TextEditDomain, StringComparison.Ordinal)
            || !string.Equals(edit.Field, TextValueField, StringComparison.Ordinal)
            || string.IsNullOrWhiteSpace(edit.RecordId))
        {
            return workflow;
        }

        var newValue = edit.NewValue ?? string.Empty;
        var updatedEntries = workflow.Entries
            .Select(entry => string.Equals(entry.TextKey, edit.RecordId, StringComparison.Ordinal)
                ? entry with { Value = newValue }
                : entry)
            .ToArray();
        var textId = updatedEntries.FirstOrDefault(entry =>
            string.Equals(entry.TextKey, edit.RecordId, StringComparison.Ordinal))?.TextId;
        var updatedReferences = textId is null
            ? workflow.DialogueReferences
            : workflow.DialogueReferences
                .Select(reference => reference.TextId == textId.Value
                    ? reference with { Preview = CreatePreview(newValue) }
                    : reference)
                .ToArray();

        return workflow with
        {
            Entries = updatedEntries,
            DialogueReferences = updatedReferences,
        };
    }

    private static SwShTextWorkflow OverlayPendingEdits(
        SwShTextWorkflow workflow,
        IEnumerable<PendingEdit> edits)
    {
        var updatedWorkflow = workflow;

        foreach (var edit in edits)
        {
            updatedWorkflow = OverlayPendingEdit(updatedWorkflow, edit);
        }

        return updatedWorkflow;
    }

    private static IReadOnlyList<PlannedFileWrite> CreatePlannedWrites(
        OpenedProject project,
        ProjectPaths paths,
        IReadOnlyList<PendingEdit> edits,
        ICollection<ValidationDiagnostic> diagnostics)
    {
        return edits
            .GroupBy(edit => GetSourceFile(edit.RecordId), StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var targetRelativePath = group.Key;
                if (string.IsNullOrWhiteSpace(targetRelativePath))
                {
                    diagnostics.Add(CreateDiagnostic(
                        DiagnosticSeverity.Error,
                        "Pending text edit does not include a valid source file.",
                        field: "textKey",
                        expected: "Text key in source#line format"));
                    return null;
                }

                var source = SwShTextWorkflowService.ResolveWorkflowFile(project, targetRelativePath);
                if (source is null)
                {
                    diagnostics.Add(CreateDiagnostic(
                        DiagnosticSeverity.Error,
                        $"Text change plan could not resolve source message table '{targetRelativePath}'.",
                        file: targetRelativePath,
                        expected: "Loaded Sword/Shield message table"));
                    return null;
                }

                var targetPath = SwShTextWorkflowService.ResolveOutputPath(paths, targetRelativePath);
                if (targetPath is null)
                {
                    diagnostics.Add(CreateDiagnostic(
                        DiagnosticSeverity.Error,
                        "Text apply target must stay inside the configured output root.",
                        file: targetRelativePath,
                        expected: "Output-root-contained target"));
                    return null;
                }

                var groupEdits = group.ToArray();
                var sourceLayer = source.Entry.LayeredFile is null
                    ? ProjectFileLayer.Base
                    : ProjectFileLayer.Layered;
                var editFingerprint = ComputePendingEditFingerprint(groupEdits);
                var reason = (groupEdits.Length == 1
                    ? $"Apply pending Text edit: {groupEdits[0].Summary}"
                    : $"Apply {groupEdits.Length} pending Text edits.")
                    + $" Edit fingerprint: {editFingerprint}.";

                return new PlannedFileWrite(
                    targetRelativePath,
                    [new ProjectFileReference(sourceLayer, source.Entry.RelativePath)],
                    File.Exists(targetPath),
                    reason);
            })
            .Where(write => write is not null)
            .Select(write => write!)
            .OrderBy(write => write.TargetRelativePath, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static string? ResolveOutputPath(
        ProjectPaths paths,
        string targetRelativePath,
        ICollection<ValidationDiagnostic> diagnostics)
    {
        if (string.IsNullOrWhiteSpace(paths.OutputRootPath))
        {
            diagnostics.Add(CreateDiagnostic(
                DiagnosticSeverity.Error,
                "Text apply requires a configured output root.",
                expected: "Valid output root"));
            return null;
        }

        if (Path.IsPathRooted(targetRelativePath))
        {
            diagnostics.Add(CreateDiagnostic(
                DiagnosticSeverity.Error,
                "Text apply target must be relative to the output root.",
                file: targetRelativePath,
                expected: "Relative output target"));
            return null;
        }

        var targetPath = SwShTextWorkflowService.ResolveOutputPath(paths, targetRelativePath);
        if (targetPath is null)
        {
            diagnostics.Add(CreateDiagnostic(
                DiagnosticSeverity.Error,
                "Text apply target must stay inside the configured output root.",
                file: targetRelativePath,
                expected: "Output-root-contained target"));
        }

        return targetPath;
    }

    private static string ComputePendingEditFingerprint(IReadOnlyList<PendingEdit> edits)
    {
        var canonical = new StringBuilder();
        for (var index = 0; index < edits.Count; index++)
        {
            var edit = edits[index];
            AppendFingerprintComponent(canonical, index.ToString(CultureInfo.InvariantCulture));
            AppendFingerprintComponent(canonical, edit.Domain);
            AppendFingerprintComponent(canonical, edit.RecordId);
            AppendFingerprintComponent(canonical, edit.Field);
            AppendFingerprintComponent(canonical, edit.NewValue);
            foreach (var source in edit.Sources
                         .OrderBy(source => source.Layer)
                         .ThenBy(source => source.RelativePath, StringComparer.Ordinal))
            {
                AppendFingerprintComponent(canonical, ((int)source.Layer).ToString(CultureInfo.InvariantCulture));
                AppendFingerprintComponent(canonical, source.RelativePath);
            }
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical.ToString())));
    }

    private static void AppendFingerprintComponent(StringBuilder destination, string? value)
    {
        destination.Append(value?.Length ?? -1);
        destination.Append(':');
        destination.Append(value);
        destination.Append('|');
    }

    private static void RollbackFailedApply(
        SwShOutputRollbackScope rollbackScope,
        ICollection<ProjectFileReference> writtenFiles,
        ICollection<ValidationDiagnostic> diagnostics)
    {
        var rollbackFailures = rollbackScope.Rollback();
        writtenFiles.Clear();
        if (rollbackFailures.Count == 0)
        {
            diagnostics.Add(CreateDiagnostic(
                DiagnosticSeverity.Info,
                "Text apply failed and all output changes were rolled back."));
            return;
        }

        foreach (var failure in rollbackFailures)
        {
            diagnostics.Add(CreateDiagnostic(
                DiagnosticSeverity.Error,
                $"Text rollback failed: {failure.Message}",
                file: string.IsNullOrWhiteSpace(failure.RelativePath) ? null : failure.RelativePath,
                expected: "Output restored to its exact pre-apply state"));
            if (!string.IsNullOrWhiteSpace(failure.RelativePath))
            {
                writtenFiles.Add(new ProjectFileReference(ProjectFileLayer.Generated, failure.RelativePath));
            }
        }
    }

    private static void WriteAllBytesAtomically(string targetPath, byte[] contents)
    {
        var directory = Path.GetDirectoryName(targetPath)
            ?? throw new IOException("Text output has no parent directory.");
        Directory.CreateDirectory(directory);

        var temporaryPath = Path.Combine(
            directory,
            $".{Path.GetFileName(targetPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(temporaryPath, contents);
            if (!File.ReadAllBytes(temporaryPath).AsSpan().SequenceEqual(contents))
            {
                throw new IOException("Text temporary output verification failed.");
            }

            File.Move(temporaryPath, targetPath, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(temporaryPath))
                {
                    File.Delete(temporaryPath);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    private static ApplyResult CreateApplyResult(
        string applyId,
        DateTimeOffset appliedAt,
        ChangePlan currentPlan,
        IReadOnlyList<ProjectFileReference> writtenFiles,
        IReadOnlyList<ValidationDiagnostic> diagnostics)
    {
        return new ApplyResult(
            applyId,
            appliedAt,
            writtenFiles,
            new WriteManifest(applyId, appliedAt, currentPlan.Writes),
            diagnostics);
    }

    private static string? GetSourceFile(string? textKey)
    {
        return SwShTextWorkflowService.TryParseTextKey(textKey, out var sourceFile, out _)
            ? sourceFile
            : null;
    }

    private static string CreatePreview(string value)
    {
        const int maxPreviewLength = 72;
        var singleLine = value.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);
        return singleLine.Length <= maxPreviewLength ? singleLine : $"{singleLine[..maxPreviewLength]}...";
    }

    private static ValidationDiagnostic CreateUnsupportedFieldDiagnostic(string field)
    {
        return CreateDiagnostic(
            DiagnosticSeverity.Error,
            $"Text field '{field}' is not supported by the Text workflow yet.",
            field: "field",
            expected: TextValueField);
    }

    private static ValidationDiagnostic CreateDiagnostic(
        DiagnosticSeverity severity,
        string message,
        string? field = null,
        string? expected = null,
        string? file = null)
    {
        return new ValidationDiagnostic(
            severity,
            message,
            File: file,
            Domain: TextEditDomain,
            Field: field,
            Expected: expected);
    }

    private sealed record TextOutput(
        string RelativePath,
        string AbsolutePath,
        byte[] Contents);
}
