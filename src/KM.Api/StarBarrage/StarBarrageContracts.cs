// SPDX-License-Identifier: GPL-3.0-only

using KM.Api.Diagnostics;
using KM.Api.Editing;
using KM.Api.Projects;
using KM.Api.Workflows;

namespace KM.Api.StarBarrage;

public sealed record StarBarrageRowDto(string Id, int Squad, bool Rematch, ushort SpeciesId, uint FormId, int SlotCount);
public sealed record StarBarrageOptionDto(ushort SpeciesId, uint FormId, string SpeciesLabel, string FormLabel);
public sealed record StarBarrageWorkflowDto(WorkflowSummaryDto Summary, string SourceRevision,
    IReadOnlyList<StarBarrageRowDto> Rows, IReadOnlyList<StarBarrageOptionDto> Options, IReadOnlyList<ApiDiagnostic> Diagnostics);
public sealed record StarBarrageUpdateDto(string RowId, ushort SpeciesId, uint FormId);
public sealed record LoadStarBarrageRequest(ProjectPathsDto Paths, EditSessionDto? Session);
public sealed record LoadStarBarrageResponse(StarBarrageWorkflowDto Workflow);
public sealed record StageStarBarrageRequest(ProjectPathsDto Paths, EditSessionDto? Session,
    string SourceRevision, IReadOnlyList<StarBarrageUpdateDto> Updates);
public sealed record StageStarBarrageResponse(StarBarrageWorkflowDto Workflow, EditSessionDto Session,
    IReadOnlyList<ApiDiagnostic> Diagnostics);

