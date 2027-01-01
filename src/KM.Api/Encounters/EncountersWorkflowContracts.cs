// SPDX-License-Identifier: GPL-3.0-only

using KM.Api.Diagnostics;
using KM.Api.Editing;
using KM.Api.Projects;
using KM.Api.ScriptedBosses;
using KM.Api.Workflows;
using System.Text.Json.Serialization;

namespace KM.Api.Encounters;

public sealed record LoadEncountersWorkflowRequest(ProjectPathsDto Paths)
{
    public IReadOnlyList<string>? TableIds { get; init; }
}

public sealed record UpdateEncounterSlotFieldRequest(
    ProjectPathsDto Paths,
    EditSessionDto? Session,
    string TableId,
    int Slot,
    string Field,
    string Value);

public sealed record EncounterSlotFieldUpdateDto(
    string TableId,
    int Slot,
    string Field,
    string Value);

public sealed record UpdateEncounterSlotFieldsRequest(
    ProjectPathsDto Paths,
    EditSessionDto? Session,
    IReadOnlyList<EncounterSlotFieldUpdateDto> Updates);

public sealed record StageEncounterSlotVanillaRequest(
    ProjectPathsDto Paths,
    EditSessionDto? Session,
    string TableId,
    int Slot);

public sealed record EncounterProvenanceDto(
    string SourceFile,
    ProjectFileLayerDto SourceLayer,
    ProjectFileGraphEntryStateDto FileState);

public sealed record BossBattleContextDto(
    string Key,
    string Label,
    int Rank);

public sealed record EncounterSlotRecordDto(
    int Slot,
    int SpeciesId,
    string Species,
    int Form,
    int LevelMin,
    int LevelMax,
    int Weight,
    string? TimeOfDay,
    string Weather,
    string? EncounterDataId = null,
    string? EncounterKind = null,
    bool IsAlpha = false,
    string? EncounterRecordId = null,
    bool? ContributesToWildZoneCompletion = null,
    int? AlphaChancePercent = null,
    int? AlphaLevelBonus = null,
    int? SlotMaxCount = null,
    int? AppearanceMinCount = null,
    int? AppearanceMaxCount = null,
    int? AppearanceObjectCount = null,
    bool? CanEditWeight = null,
    bool? CanEditSlotMaxCount = null,
    bool? CanEditAppearanceCounts = null)
{
    public IReadOnlyList<EncounterEditableFieldOptionDto> FormOptions { get; init; } =
        Array.Empty<EncounterEditableFieldOptionDto>();

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? CanEditWildZoneCompletion { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? CanRevertToVanilla { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CityAlphaRepairId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RevertToVanillaBlockedReason { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? HeldItemId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? HeldItemChancePercent { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Ability { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Nature { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Gender { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? ShinyMode { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<int>? MoveIds { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? HasExplicitMoves { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? HasAlphaChance { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? FlawlessIvCount { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? IvHp { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? IvAttack { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? IvDefense { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? IvSpecialAttack { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? IvSpecialDefense { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? IvSpeed { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? TalentScale { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? TalentVCount { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? StrengthenHp { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? StrengthenAttack { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? StrengthenDefense { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? StrengthenSpecialAttack { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? StrengthenSpecialDefense { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? StrengthenSpeed { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? CanEditStrengthenValues { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? EncounterActivationConditions { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? StrengthenValueSummary { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? ItemDropSummaries { get; init; }
}

public sealed record EncounterPlayerPartnerRecordDto(
    int Slot,
    int PokemonDataSourceIndex,
    string PokemonDataId,
    string Label,
    string Role,
    string Description,
    int SpeciesId,
    string Species,
    int Form,
    int Level,
    int LevelMax,
    bool CanEditLevel,
    int HeldItemId,
    int Ability,
    int Nature,
    int Gender,
    int ShinyMode,
    IReadOnlyList<int> MoveIds,
    bool HasExplicitMoves,
    int? FlawlessIvCount,
    int IvHp,
    int IvAttack,
    int IvDefense,
    int IvSpecialAttack,
    int IvSpecialDefense,
    int IvSpeed,
    EncounterProvenanceDto Provenance,
    bool CanRevertToVanilla,
    string? RevertToVanillaBlockedReason)
{
    public IReadOnlyList<EncounterEditableFieldOptionDto> FormOptions { get; init; } =
        Array.Empty<EncounterEditableFieldOptionDto>();

    public IReadOnlyList<EncounterEditableFieldDto> EditableFields { get; init; } =
        Array.Empty<EncounterEditableFieldDto>();
}

public sealed record EncounterTableRecordDto(
    string TableId,
    string Location,
    string Area,
    string EncounterType,
    string GameVersion,
    string ArchiveMember,
    IReadOnlyList<EncounterSlotRecordDto> Slots,
    EncounterProvenanceDto Provenance,
    string? LocationKey = null,
    int? LocationSort = null,
    string? TableLabel = null,
    string? TableDetails = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Region { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LocationDetails { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SpawnerCategory { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RawSpawnerId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<EncounterPhaseConditionDto>? PhaseConditions { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? IsPostgame { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BossBattleContextKey { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BossBattleContextLabel { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? BossBattleContextRank { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BossBattleWaveLabel { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? BossBattleWaveRank { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<BossBattleContextDto>? BossBattleContexts { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EncounterPlayerPartnerRecordDto? PlayerPartner { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ScriptedEncounterMoveOwnershipDto? ScriptedMoveOwnership { get; init; }
}

public sealed record EncounterPhaseConditionDto(
    int Operator,
    IReadOnlyList<string> Values);

public sealed record EncounterEditableFieldDto(
    string Field,
    string Label,
    string ValueKind,
    int? MinimumValue,
    int? MaximumValue,
    IReadOnlyList<EncounterEditableFieldOptionDto> Options);

public sealed record EncounterEditableFieldOptionDto(
    int Value,
    string Label)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<EncounterEditableFieldOptionDto>? FormOptions { get; init; }
}

public sealed record EncountersWorkflowStatsDto(
    int TotalTableCount,
    int TotalSlotCount,
    int SourceFileCount);

public sealed record EncountersWorkflowDto(
    WorkflowSummaryDto Summary,
    IReadOnlyList<EncounterTableRecordDto> Tables,
    IReadOnlyList<EncounterEditableFieldDto> EditableFields,
    EncountersWorkflowStatsDto Stats,
    IReadOnlyList<ApiDiagnostic> Diagnostics)
{
    public IReadOnlyList<ScriptedBossProfileDto> ScriptedBosses { get; init; } = [];

    public IReadOnlyList<ScriptedBossMoveOptionDto> ScriptedBossMoveOptions { get; init; } = [];
}

public sealed record LoadEncountersWorkflowResponse(EncountersWorkflowDto Workflow);

public sealed record UpdateEncounterSlotFieldResponse(
    EncountersWorkflowDto Workflow,
    EditSessionDto Session,
    IReadOnlyList<ApiDiagnostic> Diagnostics);

public sealed record UpdateEncounterSlotFieldsResponse(
    EncountersWorkflowDto Workflow,
    EditSessionDto Session,
    IReadOnlyList<ApiDiagnostic> Diagnostics);

public sealed record StageEncounterSlotVanillaResponse(
    EncountersWorkflowDto Workflow,
    EditSessionDto Session,
    IReadOnlyList<ApiDiagnostic> Diagnostics);
