// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json.Serialization;
using KM.Api.Diagnostics;
using KM.Api.Editing;
using KM.Api.Projects;
using KM.Api.Workflows;

namespace KM.Api.Items;

public sealed record LoadItemsWorkflowRequest(ProjectPathsDto Paths)
{
    public bool IncludeBattleEffects { get; init; }
    public IReadOnlyList<int>? RecordIndices { get; init; }
}

public sealed record UpdateItemFieldRequest(
    ProjectPathsDto Paths,
    EditSessionDto? Session,
    int ItemId,
    string Field,
    string Value);

public sealed record ItemFieldUpdateDto(
    int ItemId,
    string Field,
    string Value);

public sealed record UpdateItemFieldsRequest(
    ProjectPathsDto Paths,
    EditSessionDto? Session,
    IReadOnlyList<ItemFieldUpdateDto> Updates);

public sealed record StageItemVanillaRequest(
    ProjectPathsDto Paths,
    EditSessionDto? Session,
    int ItemId);

public sealed record UpdateItemFieldResponse(
    ItemsWorkflowDto Workflow,
    EditSessionDto Session,
    IReadOnlyList<ApiDiagnostic> Diagnostics);

public sealed record UpdateItemFieldsResponse(
    ItemsWorkflowDto Workflow,
    EditSessionDto Session,
    IReadOnlyList<ApiDiagnostic> Diagnostics);

public sealed record ItemProvenanceDto(
    string SourceFile,
    ProjectFileLayerDto SourceLayer,
    ProjectFileGraphEntryStateDto FileState);

public sealed record ItemDetailDto(
    string Label,
    string Value);

public sealed record ItemDetailGroupDto(
    string Label,
    IReadOnlyList<ItemDetailDto> Details);

public sealed record ItemMetadataDto(
    int Pouch,
    int PouchFlags,
    int FlingPower,
    int FieldUseType,
    int FieldFlags,
    bool CanUseOnPokemon,
    int ItemType,
    int SortIndex,
    int ItemSprite,
    int GroupType,
    int GroupIndex,
    int CureStatusFlags,
    int Boost0,
    int Boost1,
    int Boost2,
    int Boost3,
    int UseFlags1,
    int UseFlags2,
    int EvHp,
    int EvAttack,
    int EvDefense,
    int EvSpeed,
    int EvSpecialAttack,
    int EvSpecialDefense,
    int HealAmount,
    int PpGain,
    int FriendshipGain1,
    int FriendshipGain2,
    int FriendshipGain3,
    int? MachineSlot,
    int? MachineMoveId,
    string? MachineMoveName)
{
    public int? BaseMachineMoveId { get; init; }

    public string? BaseMachineMoveName { get; init; }

    public bool MachineAssignmentDiffersFromBase { get; init; }

    public int CompatiblePokemonCount { get; init; }

    public bool IsOwnedTechnicalMachineSlot { get; init; }

    public bool IsProjectedTechnicalMachineSlot { get; init; }

    public bool IsTechnicalMachineProvisioned { get; init; }

    public bool CanMaterializeTechnicalMachine { get; init; }

    public bool TechnicalMachineCompatibilityRequiresReload { get; init; }
}

public sealed record ItemRecordDto(
    int ItemId,
    string Name,
    string Category,
    int BuyPrice,
    int SellPrice,
    int WattsPrice,
    int AlternatePrice,
    IReadOnlyDictionary<string, int?> FieldValues,
    ItemMetadataDto Metadata,
    IReadOnlyList<int> SharedItemIds,
    IReadOnlyList<ItemDetailGroupDto> DetailGroups,
    ItemProvenanceDto Provenance)
{
    public bool CanRevertToVanilla { get; init; }

    public string? RevertToVanillaBlockedReason { get; init; }
}

public sealed record ItemEditableFieldOptionDto(
    int Value,
    string Label);

public sealed record ItemEditableFieldDto(
    string Field,
    string Label,
    string ValueKind,
    int? MinimumValue,
    int? MaximumValue,
    IReadOnlyList<ItemEditableFieldOptionDto> Options,
    bool IsReadOnly = false,
    string? ReadOnlyReason = null);

public sealed record ItemsWorkflowStatsDto(
    int TotalItemCount,
    int SourceFileCount);

public sealed record ItemsWorkflowDto(
    WorkflowSummaryDto Summary,
    IReadOnlyList<ItemRecordDto> Items,
    IReadOnlyList<ItemEditableFieldDto> EditableFields,
    ItemsWorkflowStatsDto Stats,
    IReadOnlyList<ApiDiagnostic> Diagnostics)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, string>? BattleEffects { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BattleEffectsError { get; init; }
}

public sealed record LoadItemsWorkflowResponse(ItemsWorkflowDto Workflow);

public sealed record StageItemVanillaResponse(
    ItemsWorkflowDto Workflow,
    EditSessionDto Session,
    IReadOnlyList<ApiDiagnostic> Diagnostics);
