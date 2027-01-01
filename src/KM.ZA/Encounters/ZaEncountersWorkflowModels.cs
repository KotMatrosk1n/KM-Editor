// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Diagnostics;
using KM.Core.Editing;
using KM.Core.Files;
using KM.ZA.ScriptedBosses;
using KM.ZA.Workflows;

namespace KM.ZA.Encounters;

public sealed record ZaEncounterProvenance(
    string SourceFile,
    ProjectFileLayer SourceLayer,
    ProjectFileGraphEntryState FileState);

public sealed record ZaBossBattleContext(
    string Key,
    string Label,
    int Rank);

public sealed record ZaEncounterSlotRecord(
    int Slot,
    int PokemonDataSourceIndex,
    string? EncounterRecordId,
    string EncounterDataId,
    int SpeciesId,
    string Species,
    int Form,
    int LevelMin,
    int LevelMax,
    int Weight,
    string? TimeOfDay,
    string Weather,
    bool IsAlpha,
    string EncounterKind,
    ZaEncounterProvenance PokemonProvenance,
    bool? ContributesToWildZoneCompletion,
    int? AlphaChancePercent,
    int? AlphaLevelBonus,
    bool HasAlphaChance)
{
    public IReadOnlyList<ZaEncounterEditableFieldOption> FormOptions { get; init; } =
        Array.Empty<ZaEncounterEditableFieldOption>();

    public int SlotMaxCount { get; init; }

    public bool CanEditWeight { get; init; }

    public bool CanEditSlotMaxCount { get; init; }

    public bool CanEditWildZoneCompletion { get; init; }

    public int? AppearanceMinCount { get; init; }

    public int? AppearanceMaxCount { get; init; }

    public int AppearanceObjectCount { get; init; }

    public bool CanEditAppearanceCounts { get; init; }

    internal bool CanEditAppearanceMinCount { get; init; }

    internal bool CanEditAppearanceMaxCount { get; init; }

    public bool CanRevertToVanilla { get; init; }

    public string? CityAlphaRepairId { get; init; }

    public string? RevertToVanillaBlockedReason { get; init; }

    public int? HeldItemId { get; init; }

    public int? Ability { get; init; }

    public int? Nature { get; init; }

    public int? Gender { get; init; }

    public int? ShinyMode { get; init; }

    public IReadOnlyList<int>? MoveIds { get; init; }

    public bool HasExplicitMoves { get; init; }

    public int? FlawlessIvCount { get; init; }

    public int? IvHp { get; init; }

    public int? IvAttack { get; init; }

    public int? IvDefense { get; init; }

    public int? IvSpecialAttack { get; init; }

    public int? IvSpecialDefense { get; init; }

    public int? IvSpeed { get; init; }

    public int? TalentScale { get; init; }

    public int? TalentVCount { get; init; }

    public int? StrengthenHp { get; init; }

    public int? StrengthenAttack { get; init; }

    public int? StrengthenDefense { get; init; }

    public int? StrengthenSpecialAttack { get; init; }

    public int? StrengthenSpecialDefense { get; init; }

    public int? StrengthenSpeed { get; init; }

    public bool CanEditStrengthenValues { get; init; }

    public IReadOnlyList<string> EncounterActivationConditions { get; init; } =
        Array.Empty<string>();

    public string? StrengthenValueSummary { get; init; }

    public IReadOnlyList<string> ItemDropSummaries { get; init; } =
        Array.Empty<string>();
}

public sealed record ZaEncounterTableRecord(
    string TableId,
    string Location,
    string Area,
    string EncounterType,
    string GameVersion,
    string ArchiveMember,
    IReadOnlyList<ZaEncounterSlotRecord> Slots,
    ZaEncounterProvenance Provenance,
    string? LocationKey = null,
    int? LocationSort = null,
    string? TableLabel = null,
    string? TableDetails = null,
    string? LocationDetails = null)
{
    public string? SpawnerCategory { get; init; }

    public string? RawSpawnerId { get; init; }

    public IReadOnlyList<ZaEncounterPhaseCondition> PhaseConditions { get; init; } =
        Array.Empty<ZaEncounterPhaseCondition>();

    public bool IsPostgame { get; init; }

    public string? BossBattleContextKey { get; init; }

    public string? BossBattleContextLabel { get; init; }

    public int? BossBattleContextRank { get; init; }

    public string? BossBattleWaveLabel { get; init; }

    public int? BossBattleWaveRank { get; init; }

    public IReadOnlyList<ZaBossBattleContext>? BossBattleContexts { get; init; }

    public ZaEncounterPlayerPartnerRecord? PlayerPartner { get; init; }

    public ZaScriptedEncounterMoveOwnershipRecord? ScriptedMoveOwnership { get; init; }
}

public sealed record ZaEncounterPhaseCondition(
    int Operator,
    IReadOnlyList<string> Values);

public sealed record ZaEncounterPlayerPartnerRecord(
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
    ZaEncounterProvenance Provenance,
    bool CanRevertToVanilla,
    string? RevertToVanillaBlockedReason)
{
    public IReadOnlyList<ZaEncounterEditableFieldOption> FormOptions { get; init; } =
        Array.Empty<ZaEncounterEditableFieldOption>();

    public IReadOnlyList<ZaEncounterEditableField> EditableFields { get; init; } =
        Array.Empty<ZaEncounterEditableField>();

    internal int TalentScale { get; init; }

    internal int TalentVCount { get; init; }
}

public sealed record ZaEncounterEditableField(
    string Field,
    string Label,
    string ValueKind,
    int? MinimumValue,
    int? MaximumValue,
    IReadOnlyList<ZaEncounterEditableFieldOption> Options);

public sealed record ZaEncounterEditableFieldOption(
    int Value,
    string Label)
{
    public IReadOnlyList<ZaEncounterEditableFieldOption>? FormOptions { get; init; }
}

public sealed record ZaEncountersWorkflowStats(
    int TotalTableCount,
    int TotalSlotCount,
    int SourceFileCount);

public sealed record ZaEncountersWorkflow(
    ZaWorkflowSummary Summary,
    IReadOnlyList<ZaEncounterTableRecord> Tables,
    IReadOnlyList<ZaEncounterEditableField> EditableFields,
    ZaEncountersWorkflowStats Stats,
    IReadOnlyList<ValidationDiagnostic> Diagnostics)
{
    public IReadOnlyList<ZaScriptedBossProfileRecord> ScriptedBosses { get; init; } = [];

    public IReadOnlyList<ZaScriptedBossMoveOptionRecord> ScriptedBossMoveOptions { get; init; } = [];

    internal ZaPokemonAvailability PokemonAvailability { get; init; } =
        ZaPokemonAvailability.Unfiltered;

    internal ZaOutzoneEncounterAvailability OutzoneAvailability { get; init; } =
        ZaOutzoneEncounterAvailability.Unknown;
}

public sealed record ZaEncounterSlotFieldUpdate(
    string TableId,
    int Slot,
    string Field,
    string Value);

public sealed record ZaEncountersEditResult(
    ZaEncountersWorkflow Workflow,
    EditSession Session,
    IReadOnlyList<ValidationDiagnostic> Diagnostics);
