// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json.Serialization;
using KM.Api.Diagnostics;
using KM.Api.Editing;
using KM.Api.Projects;
using KM.Api.Workflows;

namespace KM.Api.Missions;

public sealed record MissionPokemonSlotDto(string Id, int Species, int Form, int OriginalSpecies, int OriginalForm, bool NeedsSceneSync,
    bool? Alpha, bool? OriginalAlpha);
public sealed record MissionPokemonFormOptionDto(int Value, string Label);
public sealed record MissionPokemonSpeciesOptionDto(int Value, string Label, IReadOnlyList<MissionPokemonFormOptionDto> FormOptions,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SpriteName = null);
public sealed record MissionPokemonWorkflowDto(WorkflowSummaryDto Summary, string SourceRevision,
    string MissionTitle, IReadOnlyList<MissionPokemonSlotDto> Slots, IReadOnlyList<MissionPokemonSpeciesOptionDto> SpeciesOptions,
    IReadOnlyList<ApiDiagnostic> Diagnostics);
public sealed record MissionPokemonUpdateDto(string SlotId, int Species, int Form = 0, bool? Alpha = null);
public sealed record LoadMissionPokemonRequest(ProjectPathsDto Paths, string MissionId);
public sealed record LoadMissionPokemonResponse(MissionPokemonWorkflowDto Workflow);
public sealed record StageMissionPokemonRequest(ProjectPathsDto Paths, string MissionId, EditSessionDto? Session, string SourceRevision,
    IReadOnlyList<MissionPokemonUpdateDto?>? Updates);
public sealed record StageMissionPokemonResponse(EditSessionDto Session,
    IReadOnlyList<ApiDiagnostic> Diagnostics);
