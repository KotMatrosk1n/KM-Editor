// SPDX-License-Identifier: GPL-3.0-only

using KM.Api.Diagnostics;
using KM.Api.Editing;
using KM.Api.Projects;
using KM.Api.Workflows;

namespace KM.Api.SideMissions;

public sealed record SideMission70SlotDto(string Id, int Species, int Form, int OriginalSpecies, int OriginalForm, bool NeedsSceneSync);
public sealed record SideMission70FormOptionDto(int Value, string Label);
public sealed record SideMission70SpeciesOptionDto(int Value, string Label, IReadOnlyList<SideMission70FormOptionDto> FormOptions);
public sealed record SideMission70WorkflowDto(WorkflowSummaryDto Summary, string SourceRevision,
    string MissionTitle, IReadOnlyList<SideMission70SlotDto> Slots, IReadOnlyList<SideMission70SpeciesOptionDto> SpeciesOptions,
    IReadOnlyList<ApiDiagnostic> Diagnostics);
public sealed record SideMission70UpdateDto(string SlotId, int Species, int Form = 0);
public sealed record LoadSideMission70Request(ProjectPathsDto Paths);
public sealed record LoadSideMission70Response(SideMission70WorkflowDto Workflow);
public sealed record StageSideMission70Request(ProjectPathsDto Paths, EditSessionDto? Session, string SourceRevision,
    IReadOnlyList<SideMission70UpdateDto?>? Updates);
public sealed record StageSideMission70Response(EditSessionDto Session,
    IReadOnlyList<ApiDiagnostic> Diagnostics);
