// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json.Serialization;
using KM.Api.Diagnostics;
using KM.Api.Editing;
using KM.Api.Projects;

namespace KM.Api.PokemonFollowers;

public sealed record LoadPokemonFollowersRequest(ProjectPathsDto Paths);
public sealed record StagePokemonFollowersRequest(ProjectPathsDto Paths, [property: JsonRequired] bool Enabled, EditSessionDto? Session);
public sealed record PokemonFollowersWorkflowDto(bool CanEdit, ProjectGameDto? DetectedGame, bool? Enabled,
    IReadOnlyList<ApiDiagnostic> Diagnostics);
public sealed record LoadPokemonFollowersResponse(PokemonFollowersWorkflowDto Workflow);
public sealed record StagePokemonFollowersResponse(PokemonFollowersWorkflowDto Workflow, EditSessionDto Session, IReadOnlyList<ApiDiagnostic> Diagnostics);
