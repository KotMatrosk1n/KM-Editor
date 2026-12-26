// SPDX-License-Identifier: GPL-3.0-only

using KM.Api.Diagnostics;
using KM.Api.Editing;
using KM.Api.Projects;

namespace KM.Api.MoveRestoration;

public sealed record LoadMoveRestorationRequest(ProjectPathsDto Paths);
public sealed record StageMoveRestorationRequest(ProjectPathsDto Paths, int[]? EnabledIds = null,
    EditSessionDto? Session = null, bool ConfirmRemovalWithoutSave = false,
    string? ScarletViolet = null, string? LegendsArceus = null, string? LegendsZA = null, string? Support = null,
    bool CheckIntegrity = false);
public sealed record MoveRestorationRowDto(int Id, string Name, string Description, string Source, bool Installed, int SaveReferences,
    bool AnimationUpdate);
public sealed record UnavailableMoveDto(int Id, string Name, string Reason);
public sealed record MoveRestorationWorkflowDto(bool CanEdit, ProjectGameDto? DetectedGame, IReadOnlyList<MoveRestorationRowDto> Moves,
    string SaveStatus, IReadOnlyList<ApiDiagnostic> Diagnostics, IReadOnlyList<UnavailableMoveDto> Unavailable);
public sealed record LoadMoveRestorationResponse(MoveRestorationWorkflowDto Workflow);
public sealed record StageMoveRestorationResponse(MoveRestorationWorkflowDto Workflow, EditSessionDto Session, IReadOnlyList<ApiDiagnostic> Diagnostics);
