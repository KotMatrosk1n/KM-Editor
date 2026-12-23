// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json.Serialization;
using KM.Api.Diagnostics;
using KM.Api.Editing;
using KM.Api.Projects;

namespace KM.Api.Weatherman;

public sealed record LoadWeathermanRequest(ProjectPathsDto Paths);
public sealed record StageWeathermanRequest(ProjectPathsDto Paths, [property: JsonRequired] string Location, EditSessionDto? Session);
public sealed record WeathermanWorkflowDto(bool CanEdit, ProjectGameDto? DetectedGame, string? Location,
    IReadOnlyList<ApiDiagnostic> Diagnostics);
public sealed record LoadWeathermanResponse(WeathermanWorkflowDto Workflow);
public sealed record StageWeathermanResponse(WeathermanWorkflowDto Workflow, EditSessionDto Session, IReadOnlyList<ApiDiagnostic> Diagnostics);
