// SPDX-License-Identifier: GPL-3.0-only

using KM.Api.Diagnostics;
using KM.Api.Editing;
using KM.Api.Projects;
using KM.Api.Workflows;

namespace KM.Api.TitleCard;

public sealed record TitleCardDto(string Revision, string Preview, string OriginalPreview, bool IsOriginal);
public sealed record TitleCardWorkflowDto(WorkflowSummaryDto Summary, TitleCardDto? Card,
    IReadOnlyList<ApiDiagnostic> Diagnostics);
public sealed record LoadTitleCardRequest(ProjectPathsDto Paths);
public sealed record LoadTitleCardResponse(TitleCardWorkflowDto Workflow);
public sealed record StageTitleCardRequest(ProjectPathsDto Paths, EditSessionDto? Session,
    string SourceRevision, string? Text, string? Mask, int? FontSize = null, int? LetterSpacing = null, string? FontId = null);
public sealed record StageTitleCardResponse(EditSessionDto Session, IReadOnlyList<ApiDiagnostic> Diagnostics);
