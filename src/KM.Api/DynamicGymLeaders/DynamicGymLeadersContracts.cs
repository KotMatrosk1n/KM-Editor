// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json.Serialization;
using KM.Api.Diagnostics;
using KM.Api.Editing;
using KM.Api.Projects;

namespace KM.Api.DynamicGymLeaders;

public sealed record LoadDynamicGymLeadersRequest(ProjectPathsDto Paths);
public sealed record StageDynamicGymLeadersRequest(ProjectPathsDto Paths, [property: JsonRequired] bool Enabled, EditSessionDto? Session);
public sealed record DynamicGymLeadersWorkflowDto(bool CanEdit, ProjectGameDto? DetectedGame, bool? Enabled,
    IReadOnlyList<ApiDiagnostic> Diagnostics);
public sealed record LoadDynamicGymLeadersResponse(DynamicGymLeadersWorkflowDto Workflow);
public sealed record StageDynamicGymLeadersResponse(DynamicGymLeadersWorkflowDto Workflow, EditSessionDto Session, IReadOnlyList<ApiDiagnostic> Diagnostics);
