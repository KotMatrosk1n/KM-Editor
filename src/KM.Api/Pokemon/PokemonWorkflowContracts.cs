// SPDX-License-Identifier: GPL-3.0-only

using KM.Api.Diagnostics;
using KM.Api.Editing;
using KM.Api.Projects;
using KM.Api.Workflows;
using System.Text.Json.Serialization;

namespace KM.Api.Pokemon;

public sealed record LoadPokemonWorkflowRequest(ProjectPathsDto Paths)
{
    public IReadOnlyList<int>? RecordIndices { get; init; }
}

public sealed record CheckPokemonIntegrityRequest(ProjectPathsDto Paths, EditSessionDto? Session);
public sealed record ItemEvolutionBranchDto(int PersonalId, PokemonEvolutionRecordDto Evolution);
public sealed record CheckPokemonIntegrityResponse(string State, IReadOnlyList<ItemEvolutionBranchDto> Rows, string? Detail,
    IReadOnlyList<ApiDiagnostic> Diagnostics);

public sealed record UpdatePokemonFieldRequest(
    ProjectPathsDto Paths,
    EditSessionDto? Session,
    int PersonalId,
    string Field,
    string Value,
    bool RepairInvalidHeldItems = false);

public sealed record PokemonFieldUpdateDto(
    int PersonalId,
    string Field,
    string Value);

public sealed record UpdatePokemonFieldsRequest(
    ProjectPathsDto Paths,
    EditSessionDto? Session,
    IReadOnlyList<PokemonFieldUpdateDto> Updates,
    bool RepairInvalidHeldItems = false);

public sealed record PokemonEvolutionUpdateDto(
    int PersonalId,
    string Action,
    int? Slot,
    int? Method,
    int? Argument,
    int? Species,
    int? Form,
    int? Level);

public sealed record PokemonLearnsetUpdateDto(
    int PersonalId,
    string Action,
    int? Slot,
    int? MoveId,
    int? Level,
    int? RawLevel = null);

public sealed record UpdatePokemonCompositeRequest(
    ProjectPathsDto Paths,
    EditSessionDto? Session,
    IReadOnlyList<PokemonFieldUpdateDto> FieldUpdates,
    IReadOnlyList<PokemonEvolutionUpdateDto> EvolutionUpdates,
    IReadOnlyList<PokemonLearnsetUpdateDto> LearnsetUpdates,
    bool RepairInvalidHeldItems = false);

public sealed record UpdatePokemonLearnsetRequest(
    ProjectPathsDto Paths,
    EditSessionDto? Session,
    int PersonalId,
    string Action,
    int? Slot,
    int? MoveId,
    int? Level,
    bool RepairInvalidHeldItems = false);

public sealed record UpdatePokemonEvolutionRequest(
    ProjectPathsDto Paths,
    EditSessionDto? Session,
    int PersonalId,
    string Action,
    int? Slot,
    int? Method,
    int? Argument,
    int? Species,
    int? Form,
    int? Level,
    bool RepairInvalidHeldItems = false);

public sealed record SwapPokemonDexPlacementRequest(
    ProjectPathsDto Paths,
    EditSessionDto? Session,
    int SourceSpeciesId,
    int TargetSpeciesId);

public sealed record MovePokemonDexPlacementRequest(
    ProjectPathsDto Paths,
    EditSessionDto? Session,
    int SourceSpeciesId,
    string DestinationDexKind,
    int DestinationDisplayedNumber);

public sealed record ResizePokemonDexRequest(
    ProjectPathsDto Paths,
    EditSessionDto? Session,
    int RegularCount);

public sealed record StagePokemonDexVanillaRequest(
    ProjectPathsDto Paths,
    EditSessionDto? Session);

public sealed record StagePokemonDexMegaSyncRequest(
    ProjectPathsDto Paths,
    EditSessionDto? Session);

public sealed record PokemonProvenanceDto(
    string SourceFile,
    ProjectFileLayerDto SourceLayer,
    ProjectFileGraphEntryStateDto FileState);

public sealed record PokemonBaseStatsDto(
    int HP,
    int Attack,
    int Defense,
    int SpecialAttack,
    int SpecialDefense,
    int Speed,
    int Total);

public sealed record PokemonAbilitySetDto(
    int Ability1,
    string Ability1Label,
    int Ability2,
    string Ability2Label,
    int HiddenAbility,
    string HiddenAbilityLabel);

public sealed record PokemonDexPresenceDto(
    bool IsPresentInGame,
    bool IsInAnyDex,
    int RegionalDexIndex,
    int ArmorDexIndex,
    int CrownDexIndex);

public sealed record PokemonPersonalDetailsDto(
    int Type1,
    int Type2,
    int CatchRate,
    int EvolutionStage,
    int EVYieldHP,
    int EVYieldAttack,
    int EVYieldDefense,
    int EVYieldSpecialAttack,
    int EVYieldSpecialDefense,
    int EVYieldSpeed,
    int HeldItem1,
    int HeldItem2,
    int HeldItem3,
    int GenderRatio,
    int HatchCycles,
    int BaseFriendship,
    int ExpGrowth,
    int EggGroup1,
    int EggGroup2,
    int FormStatsIndex,
    int FormCount,
    int Color,
    bool IsPresentInGame,
    bool HasSpriteForm,
    uint ModelId,
    int HatchedSpecies,
    int LocalFormIndex,
    bool IsRegionalForm,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    bool? CanNotDynamax,
    int Form);

public sealed record PokemonEvolutionRecordDto(
    int Slot,
    int Method,
    int Argument,
    int Species,
    int Form,
    int Level,
    string MethodName,
    string ArgumentKind,
    string ArgumentLabel,
    string ArgumentValue);

public sealed record PokemonEvolutionMethodOptionDto(
    int Value,
    string Label,
    string ArgumentKind,
    string ArgumentLabel,
    IReadOnlyList<PokemonEditableFieldOptionDto> ArgumentOptions,
    bool UsesLevel);

public sealed record PokemonLearnsetMoveDto(
    int Slot,
    int MoveId,
    string MoveName,
    int Level,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? RawLevel = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? LevelLabel = null);

public sealed record PokemonCompatibilityGroupDto(
    string GroupId,
    string Label,
    int EnabledCount,
    IReadOnlyList<PokemonCompatibilityEntryDto> Entries)
{
    public IReadOnlyList<int>? VanillaMoveIds { get; init; }
}

public sealed record PokemonCompatibilityEntryDto(
    int Slot,
    int MoveId,
    string MoveName,
    string Label,
    bool CanLearn)
{
    public bool? VanillaCanLearn { get; init; }
}

public sealed record PokemonAlphaMoveDto(
    bool HasMapping,
    int? MoveId,
    string? MoveName,
    int? VanillaMoveId,
    string? VanillaMoveName,
    bool CanEdit,
    string? BlockedReason,
    bool DiffersFromVanilla,
    bool CanRevertToVanilla,
    string? RestoreBlockedReason,
    IReadOnlyList<PokemonEditableFieldOptionDto> Options,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    PokemonProvenanceDto? Provenance);

public sealed record PokemonRecordDto(
    int PersonalId,
    int SpeciesId,
    int Form,
    string Name,
    string FormLabel,
    string Type1,
    string Type2,
    PokemonBaseStatsDto BaseStats,
    PokemonAbilitySetDto Abilities,
    PokemonDexPresenceDto DexPresence,
    PokemonPersonalDetailsDto Personal,
    int CatchRate,
    int EvolutionStage,
    int GenderRatio,
    string GenderRatioLabel,
    int BaseExperience,
    int Height,
    int Weight,
    IReadOnlyList<PokemonEvolutionRecordDto> Evolutions,
    IReadOnlyList<PokemonLearnsetMoveDto> Learnset,
    IReadOnlyList<PokemonCompatibilityGroupDto> Compatibility,
    PokemonProvenanceDto Provenance,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SpriteName = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    PokemonAlphaMoveDto? AlphaMove = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<PokemonAlphaSizeDto>? AlphaSizes = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? LearnsetSyncBaseForm = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    PokemonMaterialDropDto? MaterialDrop = null);

public sealed record PokemonMaterialDropDto(
    int ItemId, string Item, int Rate, int Count, PokemonProvenanceDto Provenance);

public sealed record PokemonAlphaSizeDto(
    string Field, string ResourcePath, IReadOnlyList<int> Genders,
    float Scale, float MinimumScale, float VanillaScale,
    IReadOnlyList<int> SharedPersonalIds, float OrdinaryScale);

public sealed record PokemonEditableFieldDto(
    string Field,
    string Label,
    string Group,
    string ValueKind,
    int? MinimumValue,
    int? MaximumValue,
    IReadOnlyList<PokemonEditableFieldOptionDto> Options);

public sealed record PokemonEditableFieldOptionDto(
    int Value,
    string Label);

public sealed record PokemonDexPlacementDto(
    int SpeciesId,
    int InternalIndex,
    string DexKind,
    int DisplayedNumber,
    string Label);

public sealed record PokemonDexEditorDto(
    bool CanEdit,
    string? BlockedReason,
    bool CanEditAdvanced,
    string? AdvancedBlockedReason,
    bool IsVanillaLayout,
    bool CanReturnToVanilla,
    string? ReturnToVanillaBlockedReason,
    bool CanSyncMegasToRegular,
    string? ExecutableBuildId,
    int? ExecutableRegularCount,
    int RegularCount,
    int HyperspaceCount,
    IReadOnlyList<PokemonDexPlacementDto> Placements);

public sealed record PokemonWorkflowStatsDto(
    int TotalPokemonCount,
    int PresentPokemonCount,
    int TotalEvolutionCount,
    int TotalLearnsetMoveCount,
    int SourceFileCount);

public sealed record PokemonWorkflowDto(
    WorkflowSummaryDto Summary,
    IReadOnlyList<PokemonRecordDto> Pokemon,
    PokemonWorkflowStatsDto Stats,
    IReadOnlyList<PokemonEvolutionMethodOptionDto> EvolutionMethodOptions,
    IReadOnlyList<PokemonEditableFieldOptionDto> LearnsetMoveOptions,
    IReadOnlyList<PokemonEditableFieldDto> EditableFields,
    IReadOnlyList<ApiDiagnostic> Diagnostics,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    PokemonDexEditorDto? DexEditor = null);

public sealed record LoadPokemonWorkflowResponse(PokemonWorkflowDto Workflow);

public sealed record UpdatePokemonFieldResponse(
    PokemonWorkflowDto Workflow,
    EditSessionDto Session,
    IReadOnlyList<ApiDiagnostic> Diagnostics);

public sealed record UpdatePokemonFieldsResponse(
    PokemonWorkflowDto Workflow,
    EditSessionDto Session,
    IReadOnlyList<ApiDiagnostic> Diagnostics);

public sealed record UpdatePokemonCompositeResponse(
    PokemonWorkflowDto Workflow,
    EditSessionDto Session,
    IReadOnlyList<ApiDiagnostic> Diagnostics);

public sealed record UpdatePokemonLearnsetResponse(
    PokemonWorkflowDto Workflow,
    EditSessionDto Session,
    IReadOnlyList<ApiDiagnostic> Diagnostics);

public sealed record UpdatePokemonEvolutionResponse(
    PokemonWorkflowDto Workflow,
    EditSessionDto Session,
    IReadOnlyList<ApiDiagnostic> Diagnostics);

public sealed record SwapPokemonDexPlacementResponse(
    PokemonWorkflowDto Workflow,
    EditSessionDto Session,
    IReadOnlyList<ApiDiagnostic> Diagnostics);

public sealed record MovePokemonDexPlacementResponse(
    PokemonWorkflowDto Workflow,
    EditSessionDto Session,
    IReadOnlyList<ApiDiagnostic> Diagnostics);

public sealed record ResizePokemonDexResponse(
    PokemonWorkflowDto Workflow,
    EditSessionDto Session,
    IReadOnlyList<ApiDiagnostic> Diagnostics);

public sealed record StagePokemonDexVanillaResponse(
    PokemonWorkflowDto Workflow,
    EditSessionDto Session,
    IReadOnlyList<ApiDiagnostic> Diagnostics);

public sealed record StagePokemonDexMegaSyncResponse(
    PokemonWorkflowDto Workflow,
    EditSessionDto Session,
    IReadOnlyList<ApiDiagnostic> Diagnostics);
