// SPDX-License-Identifier: GPL-3.0-only

using KM.Api.Editing;
using KM.Api.FashionUnlock;
using KM.ZA.FashionUnlock;
using KM.Api.Behavior;
using KM.ZA.Behavior;
using KM.Api.AngeFight;
using KM.Api.Encounters;
using KM.Api.GameModules;
using KM.Api.Gifts;
using KM.Api.Items;
using KM.Api.ModMerger;
using KM.Api.Moves;
using KM.Api.Placement;
using KM.Api.Pokemon;
using KM.Api.Shops;
using KM.Api.ScriptedBosses;
using KM.Api.SpreadsheetImport;
using KM.Api.StaticEncounters;
using KM.Api.Text;
using KM.Api.TypeChart;
using KM.Api.Trainers;
using KM.Api.TrainerPools;
using KM.Api.Trades;
using KM.Api.Workflows;
using KM.Api.ZaCache;
using KM.ZA.Encounters;
using KM.ZA.AngeFight;
using KM.Api.MainMissions;
using KM.ZA.MainMissions;
using KM.ZA.Missions;
using KM.ZA.SideMissions;
using KM.Api.Missions;
using KM.Api.SideMissions;
using KM.Api.TitleCard;
using KM.ZA.GameModules;
using KM.ZA.Gifts;
using KM.ZA.Items;
using KM.ZA.ModMerger;
using KM.ZA.Moves;
using KM.ZA.Placement;
using KM.ZA.Pokemon;
using KM.ZA.Shops;
using KM.ZA.ScriptedBosses;
using KM.ZA.StaticEncounters;
using KM.ZA.Text;
using KM.ZA.TypeChart;
using KM.ZA.Trainers;
using KM.ZA.TrainerPools;
using KM.ZA.Trades;
using KM.ZA.DumpImport;
using KM.ZA.Workflows;

namespace KM.Tools.Bridge;

public static class ZaBridgeMapper
{
    public static MainMission20WorkflowDto ToDto(ZaMainMission20Workflow workflow) =>
        new(ToDto(workflow.Summary), workflow.SourceRevision, workflow.MissionTitle,
            workflow.Slots.Select(slot => new MainMission20SlotDto(slot.Id, slot.Pokemon.Species, slot.Pokemon.Form,
                slot.OriginalPokemon.Species, slot.OriginalPokemon.Form)).ToArray(),
            workflow.SpeciesOptions.Select(option => new MainMission20SpeciesOptionDto(option.Value, option.Label,
                option.FormOptions.Select(form => new MainMission20FormOptionDto(form.Value, form.Label)).ToArray())).ToArray(),
            workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    public static TitleCardWorkflowDto ToDto(ZaTitleCardWorkflow workflow) =>
        new(ToDto(workflow.Summary),
            workflow.Card is { } card ? new(card.Revision, card.Preview, card.OriginalPreview, card.IsOriginal) : null,
            workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());

    public static SideMission70WorkflowDto ToDto(ZaSideMission70Workflow workflow) =>
        new(ToDto(workflow.Summary), workflow.SourceRevision, workflow.MissionTitle,
            workflow.Slots.Select(slot => new SideMission70SlotDto(slot.Id, slot.Pokemon.Species, slot.Pokemon.Form,
                slot.OriginalPokemon.Species, slot.OriginalPokemon.Form, slot.NeedsSceneSync)).ToArray(),
            workflow.SpeciesOptions.Select(option => new SideMission70SpeciesOptionDto(option.Value, option.Label,
                option.FormOptions.Select(form => new SideMission70FormOptionDto(form.Value, form.Label)).ToArray())).ToArray(),
            workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());

    public static MissionPokemonWorkflowDto ToDto(ZaMissionPokemonWorkflow workflow) =>
        new(ToDto(workflow.Summary), workflow.SourceRevision, workflow.MissionTitle,
            workflow.Slots.Select(slot => new MissionPokemonSlotDto(slot.Id, slot.Pokemon.Species, slot.Pokemon.Form,
                slot.OriginalPokemon.Species, slot.OriginalPokemon.Form, slot.NeedsSceneSync,
                slot.Pokemon.Alpha, slot.OriginalPokemon.Alpha)).ToArray(),
            workflow.SpeciesOptions.Select(option => new MissionPokemonSpeciesOptionDto(option.Value, option.Label,
                option.FormOptions.Select(form => new MissionPokemonFormOptionDto(form.Value, form.Label)).ToArray(), option.SpriteName)).ToArray(),
            workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());

    public static LoadFashionUnlockWorkflowResponse ToDto(ZaFashionUnlockWorkflow workflow)
        => new(ToFashionUnlockWorkflowDto(workflow));

    public static StageFashionUnlockInstallResponse ToFashionUnlockInstallDto(ZaFashionUnlockEditResult result)
        => new(ToFashionUnlockWorkflowDto(result.Workflow), EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());

    public static StageFashionUnlockUninstallResponse ToFashionUnlockUninstallDto(ZaFashionUnlockEditResult result)
        => new(ToFashionUnlockWorkflowDto(result.Workflow), EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());

    private static FashionUnlockWorkflowDto ToFashionUnlockWorkflowDto(ZaFashionUnlockWorkflow workflow)
        => new(ToDto(workflow.Summary), workflow.InstallStatus, workflow.InstallMessage,
            workflow.CanUninstall, "za", workflow.BuildId, string.Empty, string.Empty,
            workflow.OwnershipCheckOffsetHex, workflow.StubKind,
            workflow.DetectedGame is null ? null : ProjectBridgeMapper.ToDto(workflow.DetectedGame.Value),
            workflow.ReservedRegions.Select(region => new FashionUnlockReservedRegionDto(
                region.RegionId, region.Label, region.OffsetLabel, region.StartOffset, region.Length, region.Rule)).ToArray(),
            new FashionUnlockProvenanceDto(workflow.Provenance.SourceFile,
                ProjectBridgeMapper.ToDto(workflow.Provenance.SourceLayer), ProjectBridgeMapper.ToDto(workflow.Provenance.FileState)),
            new FashionUnlockWorkflowStatsDto(workflow.Stats.ReservedMainTextRegionCount,
                workflow.Stats.SourceFileCount, workflow.Stats.OwnedByteCount),
            workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray(), workflow.UnlockedCategories);

    public static LoadZaBehaviorWorkflowResponse ToDto(ZaBehaviorWorkflow workflow) => new(ToBehaviorDto(workflow));
    public static UpdateZaBehaviorResponse ToDto(ZaBehaviorEditResult result) => new(ToBehaviorDto(result.Workflow),
        EditSessionBridgeMapper.ToDto(result.Session), result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    private static ZaBehaviorWorkflowDto ToBehaviorDto(ZaBehaviorWorkflow workflow) => new("za", ToDto(workflow.Summary),
        workflow.Resources.Select(r => new ZaBehaviorResourceDto(r.EntryId, r.SpeciesId, r.SpeciesName, r.Form, r.Gender,
            r.SourceFile, r.SourceLayer, r.Profile, r.IsInitialized, r.Tags, r.Fields,
            r.VanillaTags, r.VanillaFields, r.VanillaProfile, r.CityRoaming)).ToArray(),
        workflow.Fields.Select(f => new ZaBehaviorFieldDto(f.Field, f.Label, f.Minimum, f.Maximum, f.StockMinimum, f.StockMaximum)).ToArray(),
        workflow.Profiles.Select(p => new ZaBehaviorProfileDto(p.Value, p.Label)).ToArray(),
        workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());

    public static ZaCacheMode ToCore(ZaCacheModeDto mode)
    {
        return mode switch
        {
            ZaCacheModeDto.Minimal => ZaCacheMode.Minimal,
            ZaCacheModeDto.Balanced => ZaCacheMode.Balanced,
            ZaCacheModeDto.Performance => ZaCacheMode.Performance,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
        };
    }

    public static ZaCacheStatusResponse ToDto(ZaCacheStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);

        return new ZaCacheStatusResponse(new ZaCacheStatusDto(
            new ZaCacheSettingsDto(ToDto(status.Settings.Mode), status.Settings.MaxCacheSizeBytes),
            status.CacheSizeBytes,
            status.WarmupCompleted,
            status.WarmupTotal,
            status.ProgressPercent,
            status.Phase,
            status.Message,
            status.IsActiveProjectPreserved));
    }

    public static ZaOutputMode ToCore(ChangePlanOutputModeDto? outputMode)
    {
        return outputMode switch
        {
            null => ZaOutputMode.Standalone,
            ChangePlanOutputModeDto.Standalone => ZaOutputMode.Standalone,
            ChangePlanOutputModeDto.TrinityModManager => ZaOutputMode.TrinityModManager,
            ChangePlanOutputModeDto.TrinityBypass => ZaOutputMode.TrinityBypass,
            ChangePlanOutputModeDto.ZaRecomp => ZaOutputMode.ZaRecomp,
            _ => throw new ArgumentOutOfRangeException(nameof(outputMode), outputMode, null),
        };
    }

    public static ListWorkflowsResponse ToDto(ZaWorkflowList workflowList)
    {
        ArgumentNullException.ThrowIfNull(workflowList);

        return new ListWorkflowsResponse(workflowList.Workflows.Select(ToDto).ToArray());
    }

    public static LoadPokemonWorkflowResponse ToDto(ZaPokemonWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);

        return new LoadPokemonWorkflowResponse(ToPokemonWorkflowDto(workflow));
    }

    public static PokemonWorkflowDto ToGameModuleDto(ZaPokemonWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        return ToPokemonWorkflowDto(workflow);
    }

    public static EncounterCompatibilityWorkflowDto ToGameModuleDto(
        ZaEncounterCompatibilityWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        return new EncounterCompatibilityWorkflowDto(
            workflow.Rules.Select(rule => new EncounterCompatibilityRuleDto(
                rule.RuleId,
                rule.DisplayName,
                rule.Policy switch
                {
                    ZaEncounterCompatibilityPolicy.PreserveForEveryReplacement =>
                        EncounterCompatibilityPolicyDto.PreserveForEveryReplacement,
                    ZaEncounterCompatibilityPolicy.FilterByVerifiedPair =>
                        EncounterCompatibilityPolicyDto.FilterByVerifiedPair,
                    _ => throw new ArgumentOutOfRangeException(nameof(rule.Policy), rule.Policy, null),
                },
                rule.ActionIds,
                rule.HasTagSelector,
                rule.CompatiblePairs.Select(ToDto).ToArray())).ToArray(),
            workflow.CityBehaviorPairs.Select(ToDto).ToArray(),
            workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static LoadItemsWorkflowResponse ToDto(ZaItemsWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);

        return new LoadItemsWorkflowResponse(ToItemsWorkflowDto(workflow));
    }

    public static LoadSpreadsheetImportWorkflowResponse ToDto(ZaDumpImportWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);

        return new LoadSpreadsheetImportWorkflowResponse(ToSpreadsheetImportWorkflowDto(workflow));
    }

    public static PreviewSpreadsheetImportResponse ToDto(ZaDumpImportExecutionResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new PreviewSpreadsheetImportResponse(
            ToSpreadsheetImportWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            ToDto(result.Preview),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static LoadMovesWorkflowResponse ToDto(ZaMovesWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);

        return new LoadMovesWorkflowResponse(ToMovesWorkflowDto(workflow));
    }

    public static LoadTextWorkflowResponse ToDto(ZaTextWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);

        return new LoadTextWorkflowResponse(ToTextWorkflowDto(workflow));
    }

    public static LoadShopsWorkflowResponse ToDto(ZaShopsWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);

        return new LoadShopsWorkflowResponse(ToShopsWorkflowDto(workflow));
    }

    public static LoadTrainersWorkflowResponse ToDto(ZaTrainersWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);

        return new LoadTrainersWorkflowResponse(ToTrainersWorkflowDto(workflow)) { IsPartial = workflow.Summary.IsPartial };
    }

    public static LoadTrainerPoolsWorkflowResponse ToDto(ZaTrainerPoolsWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);

        return new LoadTrainerPoolsWorkflowResponse(ToTrainerPoolsWorkflowDto(workflow));
    }

    public static TrainerPoolsWorkflowDto ToGameModuleDto(ZaTrainerPoolsWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        return ToTrainerPoolsWorkflowDto(workflow);
    }

    public static LegendsZaTypeEffectivenessStateDto ToGameModuleDto(
        ZaTypeEffectivenessState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new LegendsZaTypeEffectivenessStateDto(
            state.BuildId,
            state.ChartOffsetHex,
            ToDto(state.BaseSource),
            ToDto(state.EffectiveSource),
            state.Types.Select(type => new LegendsZaTypeEffectivenessStateTypeDto(
                type.TypeIndex,
                type.Label,
                type.ShortLabel)).ToArray(),
            state.Cells.Select(cell => new LegendsZaTypeEffectivenessStateCellDto(
                cell.AttackTypeIndex,
                cell.DefenseTypeIndex,
                cell.CurrentValue,
                cell.BaseValue)).ToArray(),
            state.DifferenceCount);
    }

    private static LegendsZaTypeEffectivenessStateSourceDto ToDto(
        ZaTypeEffectivenessStateSource source)
    {
        return new LegendsZaTypeEffectivenessStateSourceDto(
            source.RelativePath,
            ProjectBridgeMapper.ToDto(source.SourceLayer),
            ProjectBridgeMapper.ToDto(source.FileState));
    }

    private static EncounterCompatibilityPairDto ToDto(ZaEncounterCompatibilityPair pair)
    {
        return new EncounterCompatibilityPairDto(
            pair.SpeciesId,
            pair.Form,
            pair.ObservedInBasePlacement,
            pair.VerifiedExtension);
    }

    public static LoadPlacementWorkflowResponse ToDto(ZaPlacementWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);

        return new LoadPlacementWorkflowResponse(ToPlacementWorkflowDto(workflow));
    }

    public static LoadGiftPokemonWorkflowResponse ToDto(ZaGiftPokemonWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);

        return new LoadGiftPokemonWorkflowResponse(ToGiftPokemonWorkflowDto(workflow));
    }

    public static LoadEncountersWorkflowResponse ToDto(ZaEncountersWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);

        return new LoadEncountersWorkflowResponse(ToEncountersWorkflowDto(workflow));
    }

    public static LoadStaticEncountersWorkflowResponse ToDto(ZaStaticEncountersWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);

        return new LoadStaticEncountersWorkflowResponse(ToStaticEncountersWorkflowDto(workflow));
    }

    public static LoadTypeChartWorkflowResponse ToDto(ZaTypeChartWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);

        return new LoadTypeChartWorkflowResponse(ToTypeChartWorkflowDto(workflow));
    }

    public static LoadAngeFightWorkflowResponse ToDto(ZaAngeFightWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);

        return new LoadAngeFightWorkflowResponse(ToAngeFightWorkflowDto(workflow));
    }

    public static LoadTradePokemonWorkflowResponse ToDto(ZaTradePokemonWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);

        return new LoadTradePokemonWorkflowResponse(ToTradePokemonWorkflowDto(workflow));
    }

    public static LoadZaModMergerWorkflowResponse ToDto(ZaModMergerWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);

        return new LoadZaModMergerWorkflowResponse(ToWorkflowDto(workflow));
    }

    public static UpdatePokemonFieldResponse ToDto(ZaPokemonEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new UpdatePokemonFieldResponse(
            ToPokemonWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static UpdateItemFieldResponse ToDto(ZaItemsEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new UpdateItemFieldResponse(
            ToItemsWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static UpdateItemFieldsResponse ToItemFieldsDto(ZaItemsEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new UpdateItemFieldsResponse(
            ToItemsWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static StageItemVanillaResponse ToItemVanillaDto(ZaItemsEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new StageItemVanillaResponse(
            ToItemsWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static UpdateMoveFieldResponse ToDto(ZaMovesEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new UpdateMoveFieldResponse(
            ToMovesWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static UpdateMoveFieldsResponse ToMoveFieldsDto(ZaMovesEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new UpdateMoveFieldsResponse(
            ToMovesWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static StageMoveVanillaResponse ToMoveVanillaDto(ZaMovesEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new StageMoveVanillaResponse(
            ToMovesWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static UpdateTextEntryResponse ToDto(ZaTextEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new UpdateTextEntryResponse(
            ToTextWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static UpdateShopInventoryItemResponse ToDto(ZaShopsEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new UpdateShopInventoryItemResponse(
            ToShopsWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static UpdateTrainerFieldResponse ToDto(
        ZaTrainersEditResult result,
        IEnumerable<int> changedTrainerIds)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(changedTrainerIds);

        return new UpdateTrainerFieldResponse(
            ToTrainersWorkflowDeltaDto(result.Workflow, changedTrainerIds),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static UpdateTrainerFieldsResponse ToTrainerFieldsDto(
        ZaTrainersEditResult result,
        IEnumerable<int> changedTrainerIds)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(changedTrainerIds);

        return new UpdateTrainerFieldsResponse(
            ToTrainersWorkflowDeltaDto(result.Workflow, changedTrainerIds),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static UpdatePlacementObjectFieldResponse ToDto(ZaPlacementEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new UpdatePlacementObjectFieldResponse(
            ToPlacementWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static UpdatePlacementObjectFieldsResponse ToPlacementObjectFieldsDto(ZaPlacementEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new UpdatePlacementObjectFieldsResponse(
            ToPlacementWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static StageTrainerPoolFixedCountSwapResponse ToDto(ZaTrainerPoolsEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new StageTrainerPoolFixedCountSwapResponse(
            ToTrainerPoolsWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static UpdateGiftPokemonFieldResponse ToDto(ZaGiftPokemonEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new UpdateGiftPokemonFieldResponse(
            ToGiftPokemonWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static UpdateEncounterSlotFieldResponse ToDto(ZaEncountersEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new UpdateEncounterSlotFieldResponse(
            ToEncountersWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static UpdateEncounterSlotFieldsResponse ToEncounterSlotFieldsDto(ZaEncountersEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new UpdateEncounterSlotFieldsResponse(
            ToEncountersWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static UpdateStaticEncounterFieldResponse ToDto(ZaStaticEncountersEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new UpdateStaticEncounterFieldResponse(
            ToStaticEncountersWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static StageTypeChartResponse ToDto(ZaTypeChartEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new StageTypeChartResponse(
            ToTypeChartWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static StageTypeChartUninstallResponse ToTypeChartUninstallDto(ZaTypeChartEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new StageTypeChartUninstallResponse(
            ToTypeChartWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static StageAngeFightResponse ToDto(ZaAngeFightEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new StageAngeFightResponse(
            ToAngeFightWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static StageAngeFightUninstallResponse ToAngeFightUninstallDto(
        ZaAngeFightEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new StageAngeFightUninstallResponse(
            ToAngeFightWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static UpdateGiftPokemonFieldsResponse ToGiftPokemonFieldsDto(ZaGiftPokemonEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new UpdateGiftPokemonFieldsResponse(
            ToGiftPokemonWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static StageGiftPokemonVanillaResponse ToGiftPokemonVanillaDto(
        ZaGiftPokemonEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new StageGiftPokemonVanillaResponse(
            ToGiftPokemonWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static UpdateTradePokemonFieldResponse ToDto(ZaTradePokemonEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new UpdateTradePokemonFieldResponse(
            ToTradePokemonWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static UpdateTradePokemonFieldsResponse ToTradePokemonFieldsDto(ZaTradePokemonEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new UpdateTradePokemonFieldsResponse(
            ToTradePokemonWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static StageZaModMergeResponse ToDto(ZaModMergerStageResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new StageZaModMergeResponse(
            ToWorkflowDto(result.Workflow),
            ToDto(result.Preview),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static ApplyZaModMergeResponse ToDto(ZaModMergerApplyResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new ApplyZaModMergeResponse(
            ToWorkflowDto(result.Workflow),
            ToDto(result.Preview),
            result.WrittenFiles,
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static UpdatePokemonFieldsResponse ToPokemonFieldsDto(ZaPokemonEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new UpdatePokemonFieldsResponse(
            ToPokemonWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static UpdateShopInventoryItemsResponse ToShopInventoryItemsDto(ZaShopsEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new UpdateShopInventoryItemsResponse(
            ToShopsWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static UpdatePokemonCompositeResponse ToPokemonCompositeDto(ZaPokemonEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new UpdatePokemonCompositeResponse(
            ToPokemonWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static UpdatePokemonLearnsetResponse ToDtoLearnsetUpdate(ZaPokemonEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new UpdatePokemonLearnsetResponse(
            ToPokemonWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static UpdatePokemonEvolutionResponse ToDtoEvolutionUpdate(ZaPokemonEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new UpdatePokemonEvolutionResponse(
            ToPokemonWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static SwapPokemonDexPlacementResponse ToDtoDexPlacementSwap(ZaPokemonEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new SwapPokemonDexPlacementResponse(
            ToPokemonWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static StageEncounterSlotVanillaResponse ToEncounterSlotVanillaDto(
        ZaEncountersEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new StageEncounterSlotVanillaResponse(
            ToEncountersWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static MovePokemonDexPlacementResponse ToDtoDexPlacementMove(ZaPokemonEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new MovePokemonDexPlacementResponse(
            ToPokemonWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static ResizePokemonDexResponse ToDtoDexResize(ZaPokemonEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new ResizePokemonDexResponse(
            ToPokemonWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static StagePokemonDexVanillaResponse ToDtoDexVanilla(
        ZaPokemonEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new StagePokemonDexVanillaResponse(
            ToPokemonWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static StagePokemonDexMegaSyncResponse ToDtoDexMegaSync(
        ZaPokemonEditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new StagePokemonDexMegaSyncResponse(
            ToPokemonWorkflowDto(result.Workflow),
            EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    public static ValidateEditSessionResponse ToDto(ZaEditSessionValidation validation)
    {
        ArgumentNullException.ThrowIfNull(validation);

        return new ValidateEditSessionResponse(
            EditSessionBridgeMapper.ToDto(validation.Session),
            validation.IsValid,
            validation.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    internal static WorkflowSummaryDto ToDto(ZaWorkflowSummary summary)
    {
        return new WorkflowSummaryDto(
            summary.Id,
            summary.Label,
            summary.Description,
            ToDto(summary.Availability),
            summary.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray()) { IsPartial = summary.IsPartial };
    }

    private static PokemonWorkflowDto ToPokemonWorkflowDto(ZaPokemonWorkflow workflow)
    {
        return new PokemonWorkflowDto(
            ToDto(workflow.Summary),
            workflow.Pokemon.Select(ToDto).ToArray(),
            new PokemonWorkflowStatsDto(
                workflow.Stats.TotalPokemonCount,
                workflow.Stats.PresentPokemonCount,
                workflow.Stats.TotalEvolutionCount,
                workflow.Stats.TotalLearnsetMoveCount,
                workflow.Stats.SourceFileCount),
            workflow.EvolutionMethodOptions.Select(ToDto).ToArray(),
            workflow.LearnsetMoveOptions.Select(ToDto).ToArray(),
            workflow.EditableFields.Select(ToDto).ToArray(),
            workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray(),
            workflow.DexEditor is null
                ? null
                : new PokemonDexEditorDto(
                    workflow.DexEditor.CanEdit,
                    workflow.DexEditor.BlockedReason,
                    workflow.DexEditor.CanEditAdvanced,
                    workflow.DexEditor.AdvancedBlockedReason,
                    workflow.DexEditor.IsVanillaLayout,
                    workflow.DexEditor.CanReturnToVanilla,
                    workflow.DexEditor.ReturnToVanillaBlockedReason,
                    workflow.DexEditor.CanSyncMegasToRegular,
                    workflow.DexEditor.ExecutableBuildId,
                    workflow.DexEditor.ExecutableRegularCount,
                    workflow.DexEditor.RegularCount,
                    workflow.DexEditor.HyperspaceCount,
                    workflow.DexEditor.Placements
                        .Select(placement => new PokemonDexPlacementDto(
                            placement.SpeciesId,
                            placement.InternalIndex,
                            placement.DexKind,
                            placement.DisplayedNumber,
                            placement.Label))
                        .ToArray()));
    }

    private static ItemsWorkflowDto ToItemsWorkflowDto(ZaItemsWorkflow workflow)
    {
        return new ItemsWorkflowDto(
            ToDto(workflow.Summary),
            workflow.Items.Select(ToDto).ToArray(),
            workflow.EditableFields.Select(ToDto).ToArray(),
            new ItemsWorkflowStatsDto(
                workflow.Stats.TotalItemCount,
                workflow.Stats.SourceFileCount),
            workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    private static MovesWorkflowDto ToMovesWorkflowDto(ZaMovesWorkflow workflow)
    {
        return new MovesWorkflowDto(
            ToDto(workflow.Summary),
            workflow.Moves.Select(ToDto).ToArray(),
            workflow.EditableFields.Select(ToDto).ToArray(),
            new MovesWorkflowStatsDto(
                workflow.Stats.TotalMoveCount,
                workflow.Stats.EnabledMoveCount,
                workflow.Stats.SourceFileCount,
                workflow.Stats.ActiveFlagCount),
            workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray())
        {
            ProjectileOptions = workflow.ProjectileOptions.Select(ToDto).ToArray(),
            ScriptedBosses = workflow.ScriptedBosses.Select(ToDto).ToArray(),
        };
    }

    private static TextWorkflowDto ToTextWorkflowDto(ZaTextWorkflow workflow)
    {
        return new TextWorkflowDto(
            ToDto(workflow.Summary),
            workflow.Entries.Select(ToDto).ToArray(),
            workflow.DialogueReferences.Select(ToDto).ToArray(),
            workflow.EditableFields.Select(ToDto).ToArray(),
            new TextWorkflowStatsDto(
                workflow.Stats.TotalTextEntryCount,
                workflow.Stats.DialogueReferenceCount,
                workflow.Stats.SourceFileCount),
            workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray())
        {
            Categories = workflow.Categories
                .Select(category => new TextCategoryDto(
                    category.CategoryId,
                    category.Label,
                    category.Description,
                    category.SourceFileCount))
                .ToArray(),
            SelectedCategoryId = workflow.SelectedCategoryId,
            Languages = workflow.Languages
                .Select(language => new TextLanguageDto(language.Language, language.Label))
                .ToArray(),
            SelectedLanguage = workflow.SelectedLanguage,
            Page = workflow.Page is null
                ? null
                : new TextResultPageDto(
                    workflow.Page.Offset,
                    workflow.Page.Limit,
                    workflow.Page.ReturnedEntryCount,
                    workflow.Page.HasPrevious,
                    workflow.Page.HasNext),
        };
    }

    private static ScriptedBossProfileDto ToDto(ZaScriptedBossProfileRecord profile)
    {
        return new ScriptedBossProfileDto(
            profile.Key,
            profile.LineageKey,
            profile.SpeciesId,
            profile.Form,
            profile.Name,
            profile.Scope,
            new ScriptedBossPhaseModelDto(
                profile.PhaseModel.State,
                profile.PhaseModel.Kind,
                profile.PhaseModel.Phases
                    .Select(phase => new ScriptedBossPhaseDto(
                        phase.Key,
                        phase.Stage,
                        phase.HpPhase,
                        phase.SpeciesId,
                        phase.Form,
                        phase.StageName,
                        phase.MinimumHpPercent,
                        phase.MaximumHpPercent))
                    .ToArray()),
            profile.Actions.Select(ToDto).ToArray());
    }

    private static ScriptedBossActionDto ToDto(ZaScriptedBossActionRecord action)
    {
        return new ScriptedBossActionDto(
            action.Key,
            action.Kind,
            action.SelectorActionId,
            action.MoveId,
            action.VanillaMoveId,
            action.RuntimeMoveId,
            action.Variant,
            action.Name,
            action.UsesBattleParameters,
            action.UsesTimingParameters,
            action.CanEdit,
            action.RuntimeState,
            action.CompatibilityState,
            action.CompatibilityReason,
            action.LockReason,
            action.PhaseAvailability
                .Select(availability => new ScriptedBossPhaseAvailabilityDto(
                    availability.PhaseKey,
                    availability.State))
                .ToArray(),
            action.PhaseContext)
        {
            AffectedScopes = action.AffectedScopes.Select(ToDto).ToArray(),
        };
    }

    private static ScriptedBossAffectedScopeDto ToDto(
        ZaScriptedBossAffectedScopeRecord scope)
    {
        return new ScriptedBossAffectedScopeDto(
            scope.Key,
            scope.Label,
            scope.BattleContexts,
            scope.SpeciesIds,
            scope.IncludesPrimaryController);
    }

    private static ScriptedBossMoveOptionDto ToDto(ZaScriptedBossMoveOptionRecord option)
    {
        return new ScriptedBossMoveOptionDto(
            option.MoveId,
            option.RuntimeMoveId,
            option.Variant,
            option.Name,
            option.DefaultCompatibilityState,
            option.SelectorCompatibilities
                .Select(compatibility => new ScriptedBossMoveCompatibilityDto(
                    compatibility.SelectorActionId,
                    compatibility.State,
                    compatibility.Reason))
                .ToArray());
    }

    private static ShopsWorkflowDto ToShopsWorkflowDto(ZaShopsWorkflow workflow)
    {
        return new ShopsWorkflowDto(
            ToDto(workflow.Summary),
            workflow.Shops.Select(ToDto).ToArray(),
            workflow.EditableFields.Select(ToDto).ToArray(),
            new ShopsWorkflowStatsDto(
                workflow.Stats.TotalShopCount,
                workflow.Stats.TotalInventoryItemCount,
                workflow.Stats.SourceFileCount),
            workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray())
        {
            EditorFamily = "za",
        };
    }

    private static TrainersWorkflowDto ToTrainersWorkflowDto(ZaTrainersWorkflow workflow)
    {
        return new TrainersWorkflowDto(
            ToDto(workflow.Summary),
            workflow.Trainers.Select(ToDto).ToArray(),
            workflow.EditableFields.Select(ToDto).ToArray(),
            new TrainersWorkflowStatsDto(
                workflow.Stats.TotalTrainerCount,
                workflow.Stats.TotalPokemonCount,
                workflow.Stats.SourceFileCount),
            workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray())
        {
            ZaClassPairOptions = workflow.ClassPairOptions.Select(option =>
                new TrainerClassPairOptionDto(
                    option.PairId,
                    option.Label,
                    option.UsageCount,
                    option.PresentationCanaryRequired)).ToArray(),
        };
    }

    private static TrainerPoolsWorkflowDto ToTrainerPoolsWorkflowDto(ZaTrainerPoolsWorkflow workflow)
    {
        return new TrainerPoolsWorkflowDto(
            workflow.Pools.Select(pool => new TrainerPoolRecordDto(
                pool.LogicalPoolId,
                pool.DisplayLabel,
                pool.CompatibilityGroup,
                pool.Kind switch
                {
                    ZaTrainerPoolKind.Story => TrainerPoolKindDto.Story,
                    ZaTrainerPoolKind.Infinity => TrainerPoolKindDto.Infinity,
                    _ => throw new ArgumentOutOfRangeException(nameof(pool.Kind), pool.Kind, null),
                },
                pool.PhysicalTableIds,
                pool.ReferencedPhysicalTableCount,
                pool.MemberCount,
                pool.TotalWeight,
                pool.Members.Select(member => new TrainerPoolMemberDto(
                    member.RawTrainerId,
                    member.AppearanceAssetId,
                    member.RawRosterId,
                    member.RosterIndex,
                    member.DisplayName,
                    member.StoredRank,
                    member.TeamSize,
                    member.Weight)).ToArray())).ToArray(),
            new TrainerPoolsWorkflowStatsDto(
                workflow.Stats.LogicalPoolCount,
                workflow.Stats.PhysicalMirrorCount,
                workflow.Stats.MemberReferenceCount,
                workflow.Stats.DormantPhysicalMirrorCount),
            workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray(),
            workflow.CanStage);
    }

    private static TrainersWorkflowDeltaDto ToTrainersWorkflowDeltaDto(
        ZaTrainersWorkflow workflow,
        IEnumerable<int> changedTrainerIds)
    {
        var changedTrainerIdSet = changedTrainerIds.ToHashSet();
        return new TrainersWorkflowDeltaDto(
            workflow.Trainers
                .Where(trainer => changedTrainerIdSet.Contains(trainer.TrainerId))
                .Select(ToDto)
                .ToArray(),
            new TrainersWorkflowStatsDto(
                workflow.Stats.TotalTrainerCount,
                workflow.Stats.TotalPokemonCount,
                workflow.Stats.SourceFileCount),
            workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray()) { IsPartial = workflow.Summary.IsPartial };
    }

    private static PlacementWorkflowDto ToPlacementWorkflowDto(ZaPlacementWorkflow workflow)
    {
        return new PlacementWorkflowDto(
            ToDto(workflow.Summary),
            workflow.Objects.Select(ToDto).ToArray(),
            workflow.EditableFields.Select(ToDto).ToArray(),
            new PlacementWorkflowStatsDto(
                workflow.Stats.TotalObjectCount,
                workflow.Stats.TotalAreaCount,
                workflow.Stats.SourceFileCount),
            workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray(),
            workflow.Categories.Select(ToDto).ToArray());
    }

    private static GiftPokemonWorkflowDto ToGiftPokemonWorkflowDto(ZaGiftPokemonWorkflow workflow)
    {
        return new GiftPokemonWorkflowDto(
            ToDto(workflow.Summary),
            workflow.Gifts.Select(ToDto).ToArray(),
            workflow.EditableFields.Select(ToDto).ToArray(),
            new GiftPokemonWorkflowStatsDto(
                workflow.Stats.TotalGiftCount,
                workflow.Stats.EggGiftCount,
                workflow.Stats.FixedIvGiftCount,
                workflow.Stats.SourceFileCount),
            workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray())
        {
            EditorFamily = "za",
        };
    }

    private static TradePokemonWorkflowDto ToTradePokemonWorkflowDto(ZaTradePokemonWorkflow workflow)
    {
        return new TradePokemonWorkflowDto(
            ToDto(workflow.Summary),
            workflow.Trades.Select(ToDto).ToArray(),
            workflow.EditableFields.Select(ToDto).ToArray(),
            new TradePokemonWorkflowStatsDto(
                workflow.Stats.TotalTradeCount,
                workflow.Stats.FixedIvTradeCount,
                workflow.Stats.SourceFileCount),
            workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray())
        {
            EditorFamily = "za",
        };
    }

    private static EncountersWorkflowDto ToEncountersWorkflowDto(ZaEncountersWorkflow workflow)
    {
        return new EncountersWorkflowDto(
            ToDto(workflow.Summary),
            workflow.Tables.Select(ToDto).ToArray(),
            workflow.EditableFields.Select(ToDto).ToArray(),
            new EncountersWorkflowStatsDto(
                workflow.Stats.TotalTableCount,
                workflow.Stats.TotalSlotCount,
                workflow.Stats.SourceFileCount),
            workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray())
        {
            ScriptedBosses = workflow.ScriptedBosses.Select(ToDto).ToArray(),
            ScriptedBossMoveOptions = workflow.ScriptedBossMoveOptions.Select(ToDto).ToArray(),
        };
    }

    private static EncounterTableRecordDto ToDto(ZaEncounterTableRecord table)
    {
        return new EncounterTableRecordDto(
            table.TableId,
            table.Location,
            table.Area,
            table.EncounterType,
            table.GameVersion,
            table.ArchiveMember,
            table.Slots.Select(ToDto).ToArray(),
            ToDto(table.Provenance),
            table.LocationKey,
            table.LocationSort,
            table.TableLabel,
            table.TableDetails)
        {
            LocationDetails = table.LocationDetails,
            SpawnerCategory = table.SpawnerCategory,
            RawSpawnerId = table.RawSpawnerId,
            PhaseConditions = table.PhaseConditions.Count > 0
                ? table.PhaseConditions
                    .Select(condition => new EncounterPhaseConditionDto(
                        condition.Operator,
                        condition.Values))
                    .ToArray()
                : null,
            IsPostgame = table.IsPostgame ? true : null,
            BossBattleContextKey = table.BossBattleContextKey,
            BossBattleContextLabel = table.BossBattleContextLabel,
            BossBattleContextRank = table.BossBattleContextRank,
            BossBattleWaveLabel = table.BossBattleWaveLabel,
            BossBattleWaveRank = table.BossBattleWaveRank,
            BossBattleContexts = table.BossBattleContexts?
                .Select(context => new BossBattleContextDto(
                    context.Key,
                    context.Label,
                    context.Rank))
                .ToArray(),
            PlayerPartner = table.PlayerPartner is null
                ? null
                : ToDto(table.PlayerPartner),
            ScriptedMoveOwnership = table.ScriptedMoveOwnership is null
                ? null
                : new ScriptedEncounterMoveOwnershipDto(
                    table.ScriptedMoveOwnership.State,
                    table.ScriptedMoveOwnership.Authority,
                    table.ScriptedMoveOwnership.ProfileKey,
                    table.ScriptedMoveOwnership.ProfileName,
                    table.ScriptedMoveOwnership.EncounterMoveListAuthoritative,
                    table.ScriptedMoveOwnership.Caveat,
                    table.ScriptedMoveOwnership.SelectorActionIds,
                    table.ScriptedMoveOwnership.AffectedScopes.Select(ToDto).ToArray()),
        };
    }

    private static EncounterPlayerPartnerRecordDto ToDto(
        ZaEncounterPlayerPartnerRecord partner)
    {
        return new EncounterPlayerPartnerRecordDto(
            partner.Slot,
            partner.PokemonDataSourceIndex,
            partner.PokemonDataId,
            partner.Label,
            partner.Role,
            partner.Description,
            partner.SpeciesId,
            partner.Species,
            partner.Form,
            partner.Level,
            partner.LevelMax,
            partner.CanEditLevel,
            partner.HeldItemId,
            partner.Ability,
            partner.Nature,
            partner.Gender,
            partner.ShinyMode,
            partner.MoveIds,
            partner.HasExplicitMoves,
            partner.FlawlessIvCount,
            partner.IvHp,
            partner.IvAttack,
            partner.IvDefense,
            partner.IvSpecialAttack,
            partner.IvSpecialDefense,
            partner.IvSpeed,
            ToDto(partner.Provenance),
            partner.CanRevertToVanilla,
            partner.RevertToVanillaBlockedReason)
        {
            FormOptions = partner.FormOptions.Select(ToDto).ToArray(),
            EditableFields = partner.EditableFields.Select(ToDto).ToArray(),
        };
    }

    private static EncounterSlotRecordDto ToDto(ZaEncounterSlotRecord slot)
    {
        return new EncounterSlotRecordDto(
            slot.Slot,
            slot.SpeciesId,
            slot.Species,
            slot.Form,
            slot.LevelMin,
            slot.LevelMax,
            slot.Weight,
            slot.TimeOfDay,
            slot.Weather,
            slot.EncounterDataId,
            slot.EncounterKind,
            slot.IsAlpha,
            slot.EncounterRecordId,
            slot.ContributesToWildZoneCompletion,
            slot.AlphaChancePercent,
            slot.AlphaLevelBonus,
            slot.SlotMaxCount,
            slot.AppearanceMinCount,
            slot.AppearanceMaxCount,
            slot.AppearanceObjectCount,
            slot.CanEditWeight,
            slot.CanEditSlotMaxCount,
            slot.CanEditAppearanceCounts)
        {
            FormOptions = slot.FormOptions.Select(ToDto).ToArray(),
            CanEditWildZoneCompletion = slot.ContributesToWildZoneCompletion is null ? null : slot.CanEditWildZoneCompletion,
            CanRevertToVanilla = slot.CanRevertToVanilla,
            CityAlphaRepairId = slot.CityAlphaRepairId,
            RevertToVanillaBlockedReason = slot.RevertToVanillaBlockedReason,
            HeldItemId = slot.HeldItemId,
            Ability = slot.Ability,
            Nature = slot.Nature,
            Gender = slot.Gender,
            ShinyMode = slot.ShinyMode,
            MoveIds = slot.MoveIds,
            HasExplicitMoves = slot.HasExplicitMoves,
            HasAlphaChance = slot.HasAlphaChance,
            FlawlessIvCount = slot.FlawlessIvCount,
            IvHp = slot.IvHp,
            IvAttack = slot.IvAttack,
            IvDefense = slot.IvDefense,
            IvSpecialAttack = slot.IvSpecialAttack,
            IvSpecialDefense = slot.IvSpecialDefense,
            IvSpeed = slot.IvSpeed,
            TalentScale = slot.TalentScale,
            TalentVCount = slot.TalentVCount,
            StrengthenHp = slot.StrengthenHp,
            StrengthenAttack = slot.StrengthenAttack,
            StrengthenDefense = slot.StrengthenDefense,
            StrengthenSpecialAttack = slot.StrengthenSpecialAttack,
            StrengthenSpecialDefense = slot.StrengthenSpecialDefense,
            StrengthenSpeed = slot.StrengthenSpeed,
            CanEditStrengthenValues = slot.CanEditStrengthenValues,
            EncounterActivationConditions = slot.EncounterActivationConditions,
            StrengthenValueSummary = slot.StrengthenValueSummary,
            ItemDropSummaries = slot.ItemDropSummaries,
        };
    }

    private static EncounterProvenanceDto ToDto(ZaEncounterProvenance provenance)
    {
        return new EncounterProvenanceDto(
            provenance.SourceFile,
            ProjectBridgeMapper.ToDto(provenance.SourceLayer),
            ProjectBridgeMapper.ToDto(provenance.FileState));
    }

    private static EncounterEditableFieldDto ToDto(ZaEncounterEditableField field)
    {
        return new EncounterEditableFieldDto(
            field.Field,
            field.Label,
            field.ValueKind,
            field.MinimumValue,
            field.MaximumValue,
            field.Options.Select(ToDto).ToArray());
    }

    private static EncounterEditableFieldOptionDto ToDto(ZaEncounterEditableFieldOption option)
    {
        return new EncounterEditableFieldOptionDto(option.Value, option.Label)
        {
            FormOptions = option.FormOptions?.Select(ToDto).ToArray(),
        };
    }

    private static StaticEncountersWorkflowDto ToStaticEncountersWorkflowDto(
        ZaStaticEncountersWorkflow workflow)
    {
        return new StaticEncountersWorkflowDto(
            ToDto(workflow.Summary),
            workflow.Encounters.Select(ToDto).ToArray(),
            workflow.EditableFields.Select(ToDto).ToArray(),
            new StaticEncountersWorkflowStatsDto(
                workflow.Stats.TotalEncounterCount,
                null,
                workflow.Stats.FixedIvEncounterCount,
                workflow.Stats.SourceFileCount)
            {
                FixedSymbolCount = workflow.Stats.PokemonDataEncounterCount,
                CoinSymbolCount = 0,
            },
            workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray())
        {
            EditorFamily = "za",
        };
    }

    private static StaticEncounterRecordDto ToDto(ZaStaticEncounterEntry encounter)
    {
        return new StaticEncounterRecordDto(
            encounter.EncounterIndex,
            encounter.Label,
            encounter.EncounterId,
            encounter.SpeciesId,
            encounter.Species,
            encounter.Form,
            encounter.Level,
            encounter.HeldItemId,
            encounter.HeldItem,
            encounter.Ability,
            encounter.AbilityLabel,
            encounter.Nature,
            encounter.NatureLabel,
            encounter.Gender,
            encounter.GenderLabel,
            encounter.ShinyLock,
            encounter.ShinyLockLabel,
            encounter.EncounterScenario,
            encounter.EncounterScenarioLabel,
            null,
            null,
            ToDto(encounter.Evs),
            ToDto(encounter.Ivs),
            encounter.FlawlessIvCount,
            encounter.IvSummary,
            encounter.Moves.Select(ToDto).ToArray(),
            new StaticEncounterProvenanceDto(
                encounter.Provenance.SourceFile,
                ProjectBridgeMapper.ToDto(encounter.Provenance.SourceLayer),
                ProjectBridgeMapper.ToDto(encounter.Provenance.FileState)))
        {
            EditorFamily = "za",
            CategoryId = encounter.CategoryId,
            CategoryLabel = encounter.CategoryLabel,
            ScenarioDetails = encounter.ScenarioDetails,
            SupportedFields = encounter.SupportedFields,
            FieldValues = encounter.FieldValues,
            FieldDisplayValues = encounter.FieldDisplayValues,
            FieldReadOnly = encounter.FieldReadOnly,
            AbilityOptions = encounter.AbilityOptions.Select(ToDto).ToArray(),
            FormOptions = encounter.FormOptions.Select(ToDto).ToArray(),
        };
    }

    private static StaticEncounterStatsDto ToDto(ZaStaticEncounterStatsRecord stats)
    {
        return new StaticEncounterStatsDto(
            stats.HP,
            stats.Attack,
            stats.Defense,
            stats.SpecialAttack,
            stats.SpecialDefense,
            stats.Speed);
    }

    private static StaticEncounterMoveDto ToDto(ZaStaticEncounterMoveRecord move)
    {
        return new StaticEncounterMoveDto(move.Slot, move.MoveId, move.Move);
    }

    private static StaticEncounterEditableFieldDto ToDto(ZaStaticEncounterEditableField field)
    {
        return new StaticEncounterEditableFieldDto(
            field.Field,
            field.Label,
            field.ValueKind,
            field.MinimumValue,
            field.MaximumValue,
            field.Options.Select(ToDto).ToArray())
        {
            Group = field.Group,
            IsReadOnly = field.IsReadOnly,
            Description = field.Description,
        };
    }

    private static StaticEncounterEditableFieldOptionDto ToDto(
        ZaStaticEncounterEditableFieldOption option)
    {
        return new StaticEncounterEditableFieldOptionDto(option.Value, option.Label)
        {
            FormOptions = option.FormOptions?.Select(ToDto).ToArray(),
        };
    }

    private static TypeChartWorkflowDto ToTypeChartWorkflowDto(ZaTypeChartWorkflow workflow)
    {
        return new TypeChartWorkflowDto(
            ToDto(workflow.Summary),
            workflow.InstallStatus,
            workflow.InstallMessage,
            workflow.BuildId,
            workflow.ChartOffsetHex,
            workflow.DetectedGame is null ? null : ProjectBridgeMapper.ToDto(workflow.DetectedGame.Value),
            workflow.Source is null ? null : ToDto(workflow.Source),
            workflow.Types.Select(ToDto).ToArray(),
            workflow.Cells.Select(ToDto).ToArray(),
            new TypeChartWorkflowStatsDto(
                workflow.Stats.SourceFileCount,
                workflow.Stats.OutputFileCount,
                workflow.Stats.ChartCellCount),
            workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    private static TypeChartSourceRecordDto ToDto(ZaTypeChartSourceRecord source)
    {
        return new TypeChartSourceRecordDto(
            source.SourceId,
            source.Label,
            source.RelativePath,
            source.Status,
            ToDto(source.Provenance));
    }

    private static TypeChartProvenanceDto ToDto(ZaTypeChartProvenance provenance)
    {
        return new TypeChartProvenanceDto(
            provenance.SourceFile,
            ProjectBridgeMapper.ToDto(provenance.SourceLayer),
            ProjectBridgeMapper.ToDto(provenance.FileState));
    }

    private static TypeChartTypeDefinitionDto ToDto(ZaTypeChartTypeDefinition type)
    {
        return new TypeChartTypeDefinitionDto(
            type.TypeIndex,
            type.Label,
            type.ShortLabel,
            type.Color);
    }

    private static TypeChartCellDto ToDto(ZaTypeChartCell cell)
    {
        return new TypeChartCellDto(
            cell.AttackTypeIndex,
            cell.DefenseTypeIndex,
            cell.Effectiveness,
            cell.VanillaEffectiveness);
    }

    private static AngeFightWorkflowDto ToAngeFightWorkflowDto(
        ZaAngeFightWorkflow workflow)
    {
        return new AngeFightWorkflowDto(
            ToDto(workflow.Summary),
            workflow.InstallStatus,
            workflow.InstallMessage,
            workflow.CanUninstall,
            workflow.UninstallMessage,
            workflow.Sources.Select(ToDto).ToArray(),
            workflow.Flowers.Select(ToDto).ToArray(),
            workflow.Attacks.Select(ToDto).ToArray(),
            new AngeFightWorkflowStatsDto(
                workflow.Stats.SourceFileCount,
                workflow.Stats.FlowerCount,
                workflow.Stats.AttackCount,
                workflow.Stats.EditableValueCount),
            workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    private static AngeFightSourceRecordDto ToDto(ZaAngeFightSourceRecord source)
    {
        return new AngeFightSourceRecordDto(
            source.Id,
            source.Label,
            source.RelativePath,
            source.Status,
            source.EffectiveSha256,
            source.VanillaSha256,
            new AngeFightProvenanceDto(
                source.Provenance.RelativePath,
                ProjectBridgeMapper.ToDto(source.Provenance.SourceLayer),
                ProjectBridgeMapper.ToDto(source.Provenance.State)));
    }

    private static AngeFightFlowerRecordDto ToDto(ZaAngeFightFlowerRecord flower)
    {
        return new AngeFightFlowerRecordDto(
            flower.FlowerId,
            flower.Label,
            flower.Hp,
            flower.VanillaHp);
    }

    private static AngeFightAttackRecordDto ToDto(ZaAngeFightAttackRecord attack)
    {
        return new AngeFightAttackRecordDto(
            attack.MoveId,
            attack.Label,
            attack.Usage,
            attack.BulletId,
            attack.AttackId,
            attack.DamageToPokemon,
            attack.DamageToPlayer,
            attack.VanillaDamageToPokemon,
            attack.VanillaDamageToPlayer,
            attack.HitIntervalSeconds,
            attack.SharedByMultipleActions,
            attack.CanRepeatHit);
    }

    private static SpreadsheetImportWorkflowDto ToSpreadsheetImportWorkflowDto(
        ZaDumpImportWorkflow workflow)
    {
        return new SpreadsheetImportWorkflowDto(
            ToDto(workflow.Summary),
            workflow.Profiles.Select(ToDto).ToArray(),
            new SpreadsheetImportWorkflowStatsDto(
                workflow.Stats.TotalProfileCount,
                workflow.Stats.TotalColumnCount,
                workflow.Stats.SourceFileCount),
            workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    private static SpreadsheetImportProfileRecordDto ToDto(ZaDumpImportProfileRecord profile)
    {
        return new SpreadsheetImportProfileRecordDto(
            profile.ProfileId,
            profile.Name,
            profile.SourceKind,
            profile.TargetWorkflow,
            profile.Status,
            profile.Description,
            profile.Columns.Select(ToDto).ToArray(),
            ToDto(profile.Provenance));
    }

    private static SpreadsheetImportColumnRecordDto ToDto(ZaDumpImportColumnRecord column)
    {
        return new SpreadsheetImportColumnRecordDto(
            column.Column,
            column.Header,
            column.ValueKind,
            column.IsRequired,
            column.Description);
    }

    private static SpreadsheetImportProvenanceDto ToDto(ZaDumpImportProvenance provenance)
    {
        return new SpreadsheetImportProvenanceDto(
            provenance.SourceFile,
            ProjectBridgeMapper.ToDto(provenance.SourceLayer),
            ProjectBridgeMapper.ToDto(provenance.FileState));
    }

    private static SpreadsheetImportPreviewDto ToDto(ZaDumpImportPreview preview)
    {
        return new SpreadsheetImportPreviewDto(
            preview.ProfileId,
            preview.SourcePath,
            preview.TotalRowCount,
            preview.AcceptedRowCount,
            preview.RejectedRowCount,
            preview.SkippedRowCount,
            preview.Rows.Select(ToDto).ToArray());
    }

    private static SpreadsheetImportRowPreviewRecordDto ToDto(ZaDumpImportRowPreviewRecord row)
    {
        return new SpreadsheetImportRowPreviewRecordDto(
            row.RowNumber,
            row.RecordId,
            row.Status,
            row.Summary,
            row.Cells.Select(ToDto).ToArray(),
            row.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    private static SpreadsheetImportCellPreviewRecordDto ToDto(ZaDumpImportCellPreviewRecord cell)
    {
        return new SpreadsheetImportCellPreviewRecordDto(
            cell.Header,
            cell.Field,
            cell.Value,
            cell.Status,
            cell.Message);
    }

    private static ZaModMergerWorkflowDto ToWorkflowDto(ZaModMergerWorkflow workflow)
    {
        return new ZaModMergerWorkflowDto(
            ToDto(workflow.Summary),
            workflow.OutputRootPath,
            workflow.Sources.Select(ToDto).ToArray(),
            new ZaModMergerWorkflowStatsDto(
                workflow.Stats.SourceCount,
                workflow.Stats.EnabledSourceCount,
                workflow.Stats.SourceFileCount,
                workflow.Stats.OutputFileCount,
                workflow.Stats.OverrideCount),
            workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    private static PokemonRecordDto ToDto(ZaPokemonRecord pokemon)
    {
        return new PokemonRecordDto(
            pokemon.PersonalId,
            pokemon.SpeciesId,
            pokemon.Form,
            pokemon.Name,
            pokemon.FormLabel,
            pokemon.Type1,
            pokemon.Type2,
            new PokemonBaseStatsDto(
                pokemon.BaseStats.HP,
                pokemon.BaseStats.Attack,
                pokemon.BaseStats.Defense,
                pokemon.BaseStats.SpecialAttack,
                pokemon.BaseStats.SpecialDefense,
                pokemon.BaseStats.Speed,
                pokemon.BaseStats.Total),
            new PokemonAbilitySetDto(
                pokemon.Abilities.Ability1,
                pokemon.Abilities.Ability1Label,
                pokemon.Abilities.Ability2,
                pokemon.Abilities.Ability2Label,
                pokemon.Abilities.HiddenAbility,
                pokemon.Abilities.HiddenAbilityLabel),
            new PokemonDexPresenceDto(
                pokemon.DexPresence.IsPresentInGame,
                pokemon.DexPresence.IsInAnyDex,
                pokemon.DexPresence.RegionalDexIndex,
                pokemon.DexPresence.ArmorDexIndex,
                pokemon.DexPresence.CrownDexIndex),
            new PokemonPersonalDetailsDto(
                pokemon.Personal.Type1,
                pokemon.Personal.Type2,
                pokemon.Personal.CatchRate,
                pokemon.Personal.EvolutionStage,
                pokemon.Personal.EVYieldHP,
                pokemon.Personal.EVYieldAttack,
                pokemon.Personal.EVYieldDefense,
                pokemon.Personal.EVYieldSpecialAttack,
                pokemon.Personal.EVYieldSpecialDefense,
                pokemon.Personal.EVYieldSpeed,
                pokemon.Personal.HeldItem1,
                pokemon.Personal.HeldItem2,
                pokemon.Personal.HeldItem3,
                pokemon.Personal.GenderRatio,
                pokemon.Personal.HatchCycles,
                pokemon.Personal.BaseFriendship,
                pokemon.Personal.ExpGrowth,
                pokemon.Personal.EggGroup1,
                pokemon.Personal.EggGroup2,
                pokemon.Personal.FormStatsIndex,
                pokemon.Personal.FormCount,
                pokemon.Personal.Color,
                pokemon.Personal.IsPresentInGame,
                pokemon.Personal.HasSpriteForm,
                pokemon.Personal.ModelId,
                pokemon.Personal.HatchedSpecies,
                pokemon.Personal.LocalFormIndex,
                pokemon.Personal.IsRegionalForm,
                null,
                pokemon.Personal.Form),
            pokemon.CatchRate,
            pokemon.EvolutionStage,
            pokemon.GenderRatio,
            pokemon.GenderRatioLabel,
            pokemon.BaseExperience,
            pokemon.Height,
            pokemon.Weight,
            pokemon.Evolutions.Select(ToDto).ToArray(),
            pokemon.Learnset.Select(ToDto).ToArray(),
            pokemon.Compatibility.Select(ToDto).ToArray(),
            new PokemonProvenanceDto(
                pokemon.Provenance.SourceFile,
                ProjectBridgeMapper.ToDto(pokemon.Provenance.SourceLayer),
                ProjectBridgeMapper.ToDto(pokemon.Provenance.FileState)),
            pokemon.SpriteName,
            pokemon.AlphaMove is null
                ? null
                : new PokemonAlphaMoveDto(
                    pokemon.AlphaMove.HasMapping,
                    pokemon.AlphaMove.MoveId,
                    pokemon.AlphaMove.MoveName,
                    pokemon.AlphaMove.VanillaMoveId,
                    pokemon.AlphaMove.VanillaMoveName,
                    pokemon.AlphaMove.CanEdit,
                    pokemon.AlphaMove.BlockedReason,
                    pokemon.AlphaMove.DiffersFromVanilla,
                    pokemon.AlphaMove.CanRevertToVanilla,
                    pokemon.AlphaMove.RestoreBlockedReason,
                    pokemon.AlphaMove.Options.Select(ToDto).ToArray(),
                    pokemon.AlphaMove.Provenance is null
                        ? null
                        : new PokemonProvenanceDto(
                            pokemon.AlphaMove.Provenance.SourceFile,
                            ProjectBridgeMapper.ToDto(pokemon.AlphaMove.Provenance.SourceLayer),
                            ProjectBridgeMapper.ToDto(pokemon.AlphaMove.Provenance.FileState))),
            pokemon.AlphaSizes?.Select(size => new PokemonAlphaSizeDto(size.Field, size.ResourcePath,
                size.Genders, size.Scale, size.MinimumScale, size.VanillaScale, size.SharedPersonalIds,
                size.OrdinaryScale)).ToArray());
    }

    private static ItemRecordDto ToDto(ZaItemRecord item)
    {
        return new ItemRecordDto(
            item.ItemId,
            item.Name,
            item.Category,
            item.BuyPrice,
            item.SellPrice,
            item.WattsPrice,
            item.AlternatePrice,
            item.FieldValues,
            ToDto(item.Metadata),
            item.SharedItemIds.ToArray(),
            item.DetailGroups.Select(ToDto).ToArray(),
            ToDto(item.Provenance))
        {
            CanRevertToVanilla = item.CanRevertToVanilla,
            RevertToVanillaBlockedReason = item.RevertToVanillaBlockedReason,
        };
    }

    private static ItemMetadataDto ToDto(ZaItemMetadata metadata)
    {
        return new ItemMetadataDto(
            metadata.Pouch,
            metadata.PouchFlags,
            metadata.FlingPower,
            metadata.FieldUseType,
            metadata.FieldFlags,
            metadata.CanUseOnPokemon,
            metadata.ItemType,
            metadata.SortIndex,
            metadata.ItemSprite,
            metadata.GroupType,
            metadata.GroupIndex,
            metadata.CureStatusFlags,
            metadata.Boost0,
            metadata.Boost1,
            metadata.Boost2,
            metadata.Boost3,
            metadata.UseFlags1,
            metadata.UseFlags2,
            metadata.EvHp,
            metadata.EvAttack,
            metadata.EvDefense,
            metadata.EvSpeed,
            metadata.EvSpecialAttack,
            metadata.EvSpecialDefense,
            metadata.HealAmount,
            metadata.PpGain,
            metadata.FriendshipGain1,
            metadata.FriendshipGain2,
            metadata.FriendshipGain3,
            metadata.MachineSlot,
            metadata.MachineMoveId,
            metadata.MachineMoveName)
        {
            BaseMachineMoveId = metadata.BaseMachineMoveId,
            BaseMachineMoveName = metadata.BaseMachineMoveName,
            MachineAssignmentDiffersFromBase = metadata.MachineAssignmentDiffersFromBase,
            CompatiblePokemonCount = metadata.CompatiblePokemonCount,
            IsOwnedTechnicalMachineSlot = metadata.IsOwnedTechnicalMachineSlot,
            IsProjectedTechnicalMachineSlot = metadata.IsProjectedTechnicalMachineSlot,
            IsTechnicalMachineProvisioned = metadata.IsTechnicalMachineProvisioned,
            CanMaterializeTechnicalMachine = metadata.CanMaterializeTechnicalMachine,
            TechnicalMachineCompatibilityRequiresReload = metadata.TechnicalMachineCompatibilityRequiresReload,
        };
    }

    private static ItemDetailGroupDto ToDto(ZaItemDetailGroup group)
    {
        return new ItemDetailGroupDto(
            group.Label,
            group.Details.Select(ToDto).ToArray());
    }

    private static ItemDetailDto ToDto(ZaItemDetail detail)
    {
        return new ItemDetailDto(detail.Label, detail.Value);
    }

    private static ItemProvenanceDto ToDto(ZaItemProvenance provenance)
    {
        return new ItemProvenanceDto(
            provenance.SourceFile,
            ProjectBridgeMapper.ToDto(provenance.SourceLayer),
            ProjectBridgeMapper.ToDto(provenance.FileState));
    }

    private static ItemEditableFieldDto ToDto(ZaItemEditableField field)
    {
        return new ItemEditableFieldDto(
            field.Field,
            field.Label,
            field.ValueKind,
            field.MinimumValue,
            field.MaximumValue,
            field.Options.Select(ToDto).ToArray());
    }

    private static ItemEditableFieldOptionDto ToDto(ZaItemEditableFieldOption option)
    {
        return new ItemEditableFieldOptionDto(option.Value, option.Label);
    }

    private static PokemonEditableFieldDto ToDto(ZaPokemonEditableField field)
    {
        return new PokemonEditableFieldDto(
            field.Field,
            field.Label,
            field.Group,
            field.ValueKind,
            field.MinimumValue,
            field.MaximumValue,
            field.Options.Select(ToDto).ToArray());
    }

    private static PokemonEditableFieldOptionDto ToDto(ZaPokemonEditableFieldOption option)
    {
        return new PokemonEditableFieldOptionDto(option.Value, option.Label);
    }

    private static PokemonEvolutionRecordDto ToDto(ZaPokemonEvolutionRecord evolution)
    {
        return new PokemonEvolutionRecordDto(
            evolution.Slot,
            evolution.Method,
            evolution.Argument,
            evolution.Species,
            evolution.Form,
            evolution.Level,
            evolution.MethodName,
            evolution.ArgumentKind,
            evolution.ArgumentLabel,
            evolution.ArgumentValue);
    }

    private static PokemonEvolutionMethodOptionDto ToDto(ZaPokemonEvolutionMethodOption option)
    {
        return new PokemonEvolutionMethodOptionDto(
            option.Value,
            option.Label,
            option.ArgumentKind,
            option.ArgumentLabel,
            option.ArgumentOptions.Select(ToDto).ToArray(),
            option.UsesLevel);
    }

    private static PokemonLearnsetMoveDto ToDto(ZaPokemonLearnsetMove learnsetMove)
    {
        return new PokemonLearnsetMoveDto(
            learnsetMove.Slot,
            learnsetMove.MoveId,
            learnsetMove.MoveName,
            learnsetMove.Level,
            learnsetMove.RawLevel == learnsetMove.Level ? null : learnsetMove.RawLevel,
            learnsetMove.LevelLabel);
    }

    private static PokemonCompatibilityGroupDto ToDto(ZaPokemonCompatibilityGroup group)
    {
        return new PokemonCompatibilityGroupDto(
            group.GroupId,
            group.Label,
            group.EnabledCount,
            group.Entries.Select(ToDto).ToArray())
        {
            VanillaMoveIds = group.VanillaMoveIds,
        };
    }

    private static PokemonCompatibilityEntryDto ToDto(ZaPokemonCompatibilityEntry entry)
    {
        return new PokemonCompatibilityEntryDto(
            entry.Slot,
            entry.MoveId,
            entry.MoveName,
            entry.Label,
            entry.CanLearn)
        {
            VanillaCanLearn = entry.VanillaCanLearn,
        };
    }

    private static MoveRecordDto ToDto(ZaMoveRecord move)
    {
        return new MoveRecordDto(
            move.MoveId,
            move.Name,
            move.Description,
            move.Version,
            move.CanUseMove,
            move.Type,
            move.TypeName,
            move.Quality,
            move.Category,
            move.CategoryName,
            move.Power,
            move.Accuracy,
            move.PP,
            move.Priority,
            move.CritStage,
            move.MaxMovePower,
            move.Target,
            move.TargetName,
            move.HitMin,
            move.HitMax,
            move.TurnMin,
            move.TurnMax,
            move.Inflict,
            move.InflictName,
            move.InflictPercent,
            move.RawInflictCount,
            move.Flinch,
            move.EffectSequence,
            move.Recoil,
            move.RawHealing,
            move.StatChanges.Select(ToDto).ToArray(),
            move.Flags.Select(ToDto).ToArray(),
            ToDto(move.Provenance))
        {
            RuntimeVariants = move.RuntimeVariants.Select(ToDto).ToArray(),
            Timing = move.Timing is null ? null : ToDto(move.Timing),
            TimingRows = move.TimingRows.Select(ToDto).ToArray(),
            GameModuleTimingCounts = new Dictionary<int, int>(move.GameModuleTimingCounts),
            GameModuleVariantMultiplicities =
                new Dictionary<int, int>(move.GameModuleVariantMultiplicities),
            PlayerDamageRows = move.PlayerDamageRows.Select(ToDto).ToArray(),
            Hitboxes = move.Hitboxes,
            VanillaValues = move.VanillaValues
                .Select(value => new MoveVanillaFieldValueDto(value.Field, value.Value))
                .ToArray(),
            RuntimeSourceFiles = move.RuntimeSourceFiles.ToArray(),
            HasRuntimeData = move.HasRuntimeData,
            CanRevertToVanilla = move.CanRevertToVanilla,
            RevertToVanillaBlockedReason = move.RevertToVanillaBlockedReason,
        };
    }

    private static MoveEditableFieldDto ToDto(ZaMoveEditableField field)
    {
        return new MoveEditableFieldDto(
            field.Field,
            field.Label,
            field.ValueKind,
            field.MinimumValue,
            field.MaximumValue,
            field.Options.Select(ToDto).ToArray());
    }

    private static MoveEditableFieldOptionDto ToDto(ZaMoveEditableFieldOption option)
    {
        return new MoveEditableFieldOptionDto(option.Value, option.Label);
    }

    private static MoveRuntimeVariantRecordDto ToDto(ZaMoveRuntimeVariantRecord variant)
    {
        return new MoveRuntimeVariantRecordDto(
            variant.Variant,
            variant.Type,
            variant.TypeName,
            variant.EffectCategory,
            variant.DamageType,
            variant.DamageTypeName,
            variant.Power,
            variant.CriticalRank,
            variant.HpRecoverRatio,
            variant.ShrinkPercent,
            variant.ConditionId,
            variant.ConditionPercent,
            variant.ConditionCount,
            variant.ConditionTurnMin,
            variant.ConditionTurnMax,
            variant.StatChanges.Select(ToDto).ToArray(),
            variant.DamageRecoverRatio,
            variant.DamageDrainRatio,
            variant.IsGuard,
            variant.IsAvoidedByFloating,
            variant.MakesContact,
            variant.IsSlicing,
            variant.IsWind,
            variant.BypassesSubstitute,
            variant.ThawsUser,
            variant.RestoresHp,
            variant.AllowedWhileHealBlocked,
            variant.CallableByMetronome,
            variant.AppliesCondition,
            variant.BlockedByProtect,
            variant.CannotKnockOut,
            variant.ValueEffectRatio);
    }

    private static MoveTimingRecordDto ToDto(ZaMoveTimingRecord timing)
    {
        return new MoveTimingRecordDto(
            timing.TimingMoveId,
            timing.Variant,
            timing.Occurrence,
            timing.ChargeFrames,
            timing.AttackLoopFrames,
            timing.SpawnOrigin,
            timing.SpawnLocator,
            timing.SpawnLocatorOption,
            timing.SpawnOffsetX,
            timing.SpawnOffsetY,
            timing.SpawnOffsetZ,
            timing.ShotDirection,
            timing.TargetCorrectionType,
            timing.ImpactMotionSpeed,
            timing.MovementType,
            timing.RangeMin,
            timing.RangeMax,
            timing.HeightTolerance,
            timing.EffectiveRange,
            timing.ProjectileCountMin,
            timing.ProjectileCountMax,
            timing.HitPercent,
            timing.Cooldown,
            timing.EffectTime,
            timing.EffectValue,
            timing.MegaPowerBonus,
            timing.PlayedMotionSpeed,
            timing.OverwriteProjectile1,
            timing.ReplacementProjectile1,
            timing.OverwriteProjectile2,
            timing.ReplacementProjectile2,
            timing.OverwriteProjectile3,
            timing.ReplacementProjectile3,
            timing.OverwriteProjectile4,
            timing.ReplacementProjectile4,
            timing.OverwriteProjectile5,
            timing.ReplacementProjectile5,
            timing.ProjectileCorrectionScale);
    }

    private static MovePlayerDamageRecordDto ToDto(ZaMovePlayerDamageRecord damage)
    {
        return new MovePlayerDamageRecordDto(
            damage.AttackId,
            damage.RuntimeMoveId,
            damage.DefaultDamage,
            damage.PlayerDamage,
            damage.VanillaPlayerDamage,
            damage.HitIntervalSeconds,
            damage.BulletMappingMatchesVerifiedVanilla,
            damage.VerifiedVanillaTimelineCatalogAvailable,
            damage.Invocations.Select(ToDto).ToArray());
    }

    private static MovePlayerDamageInvocationRecordDto ToDto(
        ZaMovePlayerDamageInvocationRecord invocation)
    {
        return new MovePlayerDamageInvocationRecordDto(
            invocation.BulletId,
            invocation.ResourceName,
            invocation.ResourcePath,
            invocation.Role,
            invocation.LifetimeSeconds,
            invocation.IsSelf,
            invocation.Sources
                .Select(source => new MovePlayerDamageInvocationSourceRecordDto(
                    source.ParentBulletId,
                    source.Kind))
                .ToArray(),
            invocation.VerifiedVanillaTimelineLaunches
                .Select(launch => new MovePlayerDamageTimelineLaunchRecordDto(
                    launch.ShootActionKey,
                    launch.RootBulletId,
                    launch.TimelineName,
                    launch.TimelinePath,
                    new MovePlayerDamageLocalConditionRecordDto(
                        launch.LocalCondition.State,
                        launch.LocalCondition.Kind,
                        launch.LocalCondition.SemanticKey,
                        launch.LocalCondition.RawTag))
                {
                    LaunchFrames = launch.LaunchFrames,
                    RelationshipPaths = launch.RelationshipPaths
                        .Select(path => (IReadOnlyList<MovePlayerDamageTimelinePathEdgeRecordDto>)path
                            .Select(edge => new MovePlayerDamageTimelinePathEdgeRecordDto(
                                edge.ParentBulletId,
                                edge.ChildBulletId,
                                edge.Kind))
                            .ToArray())
                        .ToArray(),
                })
                .ToArray());
    }

    private static MoveStatChangeRecordDto ToDto(ZaMoveStatChangeRecord statChange)
    {
        return new MoveStatChangeRecordDto(
            statChange.Slot,
            statChange.Stat,
            statChange.StatName,
            statChange.Stage,
            statChange.Percent);
    }

    private static MoveFlagRecordDto ToDto(ZaMoveFlagRecord flag)
    {
        return new MoveFlagRecordDto(
            flag.Field,
            flag.Label,
            flag.Enabled);
    }

    private static MoveProvenanceDto ToDto(ZaMoveProvenance provenance)
    {
        return new MoveProvenanceDto(
            provenance.SourceFile,
            ProjectBridgeMapper.ToDto(provenance.SourceLayer),
            ProjectBridgeMapper.ToDto(provenance.FileState),
            provenance.SourcePath);
    }

    private static TextEntryRecordDto ToDto(ZaTextEntryRecord entry)
    {
        return new TextEntryRecordDto(
            entry.TextId,
            entry.TextKey,
            entry.Label,
            entry.Language,
            entry.SourceFile,
            entry.LineIndex,
            entry.Value,
            entry.CanEdit,
            entry.EditBlockedReason,
            ToDto(entry.Provenance),
            entry.MessageKey);
    }

    private static TextEditableFieldDto ToDto(ZaTextEditableField field)
    {
        return new TextEditableFieldDto(
            field.Field,
            field.Label,
            field.ValueKind,
            field.MinimumLength,
            field.MaximumLength);
    }

    private static DialogueReferenceRecordDto ToDto(ZaDialogueReferenceRecord reference)
    {
        return new DialogueReferenceRecordDto(
            reference.DialogueId,
            reference.Label,
            reference.TextId,
            reference.Context,
            reference.Preview,
            ToDto(reference.Provenance));
    }

    private static TextProvenanceDto ToDto(ZaTextProvenance provenance)
    {
        return new TextProvenanceDto(
            provenance.SourceFile,
            ProjectBridgeMapper.ToDto(provenance.SourceLayer),
            ProjectBridgeMapper.ToDto(provenance.FileState));
    }

    private static ShopRecordDto ToDto(ZaShopRecord shop)
    {
        return new ShopRecordDto(
            shop.ShopId,
            shop.Name,
            shop.Kind,
            shop.InventoryLabel,
            shop.InventoryIndex,
            shop.InventoryCount,
            shop.SourceHash,
            shop.InventorySummary,
            shop.Location,
            shop.Currency,
            shop.Inventory.Select(ToDto).ToArray(),
            ToDto(shop.Provenance))
        {
            EditorFamily = "za",
            CanEditInventoryOrder = shop.CanEditInventoryOrder,
            SourceInventory = shop.SourceInventory.Select(ToDto).ToArray(),
            GlobalPriceField = shop.GlobalPriceField,
            GlobalPriceMinimumValue = shop.GlobalPriceMinimumValue,
            GlobalPriceMaximumValue = shop.GlobalPriceMaximumValue,
            GlobalStockField = shop.GlobalStockField,
            GlobalStockMinimumValue = shop.GlobalStockMinimumValue,
            GlobalStockMaximumValue = shop.GlobalStockMaximumValue,
        };
    }

    private static ShopInventoryRecordDto ToDto(ZaShopInventoryRecord inventoryItem)
    {
        return new ShopInventoryRecordDto(
            inventoryItem.Slot,
            inventoryItem.ItemId,
            inventoryItem.ItemName,
            inventoryItem.Price,
            inventoryItem.IsKnownItem,
            inventoryItem.StockLimit)
        {
            FieldValues = inventoryItem.FieldValues,
            FieldDisplayValues = inventoryItem.FieldDisplayValues,
            SupportedFields = inventoryItem.SupportedFields,
            PriceField = inventoryItem.PriceField,
            CanEditPrice = inventoryItem.CanEditPrice,
            RowId = inventoryItem.RowId,
        };
    }

    private static ShopProvenanceDto ToDto(ZaShopProvenance provenance)
    {
        return new ShopProvenanceDto(
            provenance.SourceFile,
            ProjectBridgeMapper.ToDto(provenance.SourceLayer),
            ProjectBridgeMapper.ToDto(provenance.FileState));
    }

    private static ShopEditableFieldDto ToDto(ZaShopEditableField field)
    {
        return new ShopEditableFieldDto(
            field.Field,
            field.Label,
            field.ValueKind,
            field.MinimumValue,
            field.MaximumValue,
            field.Options.Select(ToDto).ToArray());
    }

    private static ShopEditableFieldOptionDto ToDto(ZaShopEditableFieldOption option)
    {
        return new ShopEditableFieldOptionDto(
            option.Value,
            option.Label,
            option.ItemName,
            option.Price)
        {
            Prices = option.Prices,
            StockLimit = option.StockLimit,
        };
    }

    private static TrainerRecordDto ToDto(ZaTrainerRecord trainer)
    {
        return new TrainerRecordDto(
            trainer.TrainerId,
            trainer.Name,
            trainer.TrainerClassId,
            trainer.TrainerClass,
            trainer.Location,
            trainer.BattleTypeValue,
            trainer.BattleType,
            trainer.ItemIds,
            trainer.Items,
            trainer.AiFlags,
            trainer.AiFlagStates.Select(ToDto).ToArray(),
            null,
            null,
            trainer.Heal,
            trainer.Money,
            trainer.Gift,
            trainer.ClassBallId,
            trainer.ClassBall,
            trainer.CanEditClassBall,
            trainer.ClassBallScope,
            trainer.Team.Select(ToDto).ToArray(),
            ToDto(trainer.Provenance))
        {
            ZaRank = trainer.Rank,
            ZaMegaEvolution = trainer.MegaEvolution,
            ZaLastHand = trainer.LastHand,
            ZaSharedRivalRoster = trainer.IsSharedRivalRoster,
            ZaRivalStarterBranch = trainer.RivalStarterBranch,
            ZaNameTextTarget = trainer.NameTextTarget is { } nameTarget
                ? new TrainerTextTargetDto(
                    nameTarget.MessageKey,
                    nameTarget.LineIndex,
                    nameTarget.Kind,
                    nameTarget.SharedTrainerCount)
                : null,
            ZaClassTextTarget = trainer.ClassTextTarget is { } classTarget
                ? new TrainerTextTargetDto(
                    classTarget.MessageKey,
                    classTarget.LineIndex,
                    classTarget.Kind,
                    classTarget.SharedTrainerCount)
                : null,
            ZaClassPairId = trainer.ClassPairId,
            ZaCanReassignClass = trainer.CanReassignClass,
            ZaClassReassignmentBlockedReason = trainer.ClassReassignmentBlockedReason,
        };
    }

    private static GiftPokemonRecordDto ToDto(ZaGiftPokemonEntry gift)
    {
        var firstMove = gift.Moves.FirstOrDefault(move => move.MoveId != 0)
            ?? gift.Moves.FirstOrDefault();

        return new GiftPokemonRecordDto(
            gift.GiftIndex,
            gift.Label,
            gift.SpeciesId,
            gift.Species,
            gift.Form,
            gift.Level,
            gift.IsEgg,
            gift.HeldItemId,
            gift.HeldItem,
            0,
            "None",
            gift.Ability,
            gift.AbilityLabel,
            gift.Nature,
            gift.NatureLabel,
            gift.Gender,
            gift.GenderLabel,
            gift.ShinyLock,
            gift.ShinyLockLabel,
            null,
            null,
            firstMove?.MoveId ?? 0,
            firstMove?.Move,
            new GiftPokemonIvsDto(
                gift.Ivs.HP,
                gift.Ivs.Attack,
                gift.Ivs.Defense,
                gift.Ivs.SpecialAttack,
                gift.Ivs.SpecialDefense,
                gift.Ivs.Speed),
            gift.FlawlessIvCount,
            gift.IvSummary,
            new GiftPokemonProvenanceDto(
                gift.Provenance.SourceFile,
                ProjectBridgeMapper.ToDto(gift.Provenance.SourceLayer),
                ProjectBridgeMapper.ToDto(gift.Provenance.FileState)))
        {
            AlphaChancePercent = gift.CanEditAlphaSettings ? gift.AlphaChancePercent : null,
            AlphaLevelBonus = gift.CanEditAlphaSettings ? gift.AlphaAdditionalLevel : null,
            EditorFamily = "za",
            AbilityOptions = gift.AbilityOptions.Select(ToDto).ToArray(),
            CanEditAlphaSettings = gift.CanEditAlphaSettings,
            CanRevertToVanilla = gift.CanRevertToVanilla,
            RevertToVanillaBlockedReason = gift.RevertToVanillaBlockedReason,
            FormOptions = gift.FormOptions.Select(ToDto).ToArray(),
            EventLabel = gift.EventLabel,
            Moves = gift.Moves.Select(ToDto).ToArray(),
        };
    }

    private static GiftPokemonMoveDto ToDto(ZaGiftPokemonMoveRecord move)
    {
        return new GiftPokemonMoveDto(move.Slot, move.MoveId, move.Move, move.PointUps);
    }

    private static GiftPokemonEditableFieldDto ToDto(ZaGiftPokemonEditableField field)
    {
        return new GiftPokemonEditableFieldDto(
            field.Field,
            field.Label,
            field.ValueKind,
            field.MinimumValue,
            field.MaximumValue,
            field.Options.Select(ToDto).ToArray());
    }

    private static GiftPokemonEditableFieldOptionDto ToDto(ZaGiftPokemonEditableFieldOption option)
    {
        return new GiftPokemonEditableFieldOptionDto(option.Value, option.Label)
        {
            FormOptions = option.FormOptions?.Select(ToDto).ToArray(),
        };
    }

    private static TradePokemonRecordDto ToDto(ZaTradePokemonEntry trade)
    {
        var moves = trade.Moves.Select(ToDto).ToArray();

        return new TradePokemonRecordDto(
            trade.TradeIndex,
            trade.Label,
            trade.SpeciesId,
            trade.Species,
            trade.Form,
            trade.Level,
            trade.HeldItemId,
            trade.HeldItem,
            0,
            "None",
            trade.Ability,
            trade.AbilityLabel,
            trade.Nature,
            trade.NatureLabel,
            trade.Gender,
            trade.GenderLabel,
            trade.ShinyLock,
            trade.ShinyLockLabel,
            null,
            null,
            0,
            "Handled by trade event",
            0,
            0,
            "Default",
            0,
            0,
            0,
            "Default",
            0,
            0,
            0,
            0,
            0,
            "0x0000000000000000",
            "0x0000000000000000",
            "0x0000000000000000",
            moves,
            new TradePokemonIvsDto(
                trade.Ivs.HP,
                trade.Ivs.Attack,
                trade.Ivs.Defense,
                trade.Ivs.SpecialAttack,
                trade.Ivs.SpecialDefense,
                trade.Ivs.Speed),
            trade.FlawlessIvCount,
            trade.IvSummary,
            new TradePokemonProvenanceDto(
                trade.Provenance.SourceFile,
                ProjectBridgeMapper.ToDto(trade.Provenance.SourceLayer),
                ProjectBridgeMapper.ToDto(trade.Provenance.FileState)))
        {
            EditorFamily = "za",
            EventLabel = trade.EventLabel,
            Moves = moves,
            AbilityOptions = trade.AbilityOptions.Select(ToDto).ToArray(),
            FormOptions = trade.FormOptions.Select(ToDto).ToArray(),
        };
    }

    private static TradePokemonMoveRecordDto ToDto(ZaTradePokemonMoveRecord move)
    {
        return new TradePokemonMoveRecordDto(move.Slot, move.MoveId, move.Move);
    }

    private static TradePokemonEditableFieldDto ToDto(ZaTradePokemonEditableField field)
    {
        return new TradePokemonEditableFieldDto(
            field.Field,
            field.Label,
            field.ValueKind,
            field.MinimumValue,
            field.MaximumValue,
            field.Options.Select(ToDto).ToArray());
    }

    private static TradePokemonEditableFieldOptionDto ToDto(ZaTradePokemonEditableFieldOption option)
    {
        return new TradePokemonEditableFieldOptionDto(option.Value, option.Label)
        {
            FormOptions = option.FormOptions?.Select(ToDto).ToArray(),
        };
    }

    private static ZaModMergerSourceRecordDto ToDto(ZaModMergerSourceRecord source)
    {
        return new ZaModMergerSourceRecordDto(
            source.SourceIndex,
            source.Path,
            source.Name,
            source.Kind,
            source.IsEnabled,
            source.Status,
            source.FileCount,
            source.OverrideCount,
            source.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    private static ZaModMergerPreviewDto ToDto(ZaModMergerPreview preview)
    {
        return new ZaModMergerPreviewDto(
            preview.CanApply,
            preview.Status,
            preview.SelectedFileCount,
            preview.ReadyFileCount,
            preview.ConflictFileCount,
            preview.UnresolvedConflictCount,
            preview.Files.Select(ToDto).ToArray(),
            preview.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    }

    private static ZaModMergerFilePreviewRecordDto ToDto(ZaModMergerFilePreviewRecord file)
    {
        return new ZaModMergerFilePreviewRecordDto(
            file.RelativePath,
            file.OutputRelativePath,
            file.SupportKind,
            file.Status,
            file.MergeKind,
            file.Summary,
            file.SourceIndex,
            file.SourceName,
            file.OverrideCount);
    }

    private static TrainerPokemonRecordDto ToDto(ZaTrainerPokemonRecord pokemon)
    {
        return new TrainerPokemonRecordDto(
            pokemon.Slot,
            pokemon.SpeciesId,
            pokemon.Species,
            pokemon.Form,
            pokemon.Level,
            pokemon.HeldItemId,
            pokemon.HeldItem,
            pokemon.MoveIds,
            pokemon.Moves,
            pokemon.Gender,
            pokemon.GenderLabel,
            pokemon.Ability,
            pokemon.AbilityLabel,
            pokemon.Nature,
            pokemon.NatureLabel,
            ToDto(pokemon.Evs),
            null,
            null,
            ToDto(pokemon.Ivs),
            pokemon.Shiny,
            null,
            null,
            null)
        {
            AbilityOptions = pokemon.AbilityOptions.Select(ToDto).ToArray(),
            FormOptions = pokemon.FormOptions.Select(ToDto).ToArray(),
            BaseStats = pokemon.BaseStats is null ? null : ToDto(pokemon.BaseStats),
            SpriteName = pokemon.SpriteName,
        };
    }

    private static PlacedObjectRecordDto ToDto(ZaPlacedObjectRecord placedObject)
    {
        return new PlacedObjectRecordDto(
            placedObject.ObjectId,
            placedObject.ObjectType,
            placedObject.Label,
            placedObject.Map,
            placedObject.ArchiveMember,
            placedObject.ZoneIndex,
            placedObject.ObjectIndex,
            placedObject.ChanceIndex,
            placedObject.ItemId,
            placedObject.ItemName,
            placedObject.ItemHash,
            placedObject.Quantity,
            placedObject.Chance,
            placedObject.X,
            placedObject.Y,
            placedObject.Z,
            placedObject.RotationY,
            placedObject.ScriptId,
            ToDto(placedObject.Provenance),
            placedObject.CategoryId,
            placedObject.CategoryLabel,
            placedObject.Fields.Select(ToDto).ToArray());
    }

    private static PlacementFieldValueDto ToDto(ZaPlacementFieldValue field)
    {
        return new PlacementFieldValueDto(
            field.Field,
            field.Label,
            field.Group,
            field.Value,
            field.DisplayValue,
            field.IsReadOnly,
            field.ValueKind,
            field.MinimumValue,
            field.MaximumValue,
            field.Description,
            field.Options?.Select(ToDto).ToArray());
    }

    private static PlacementEditableFieldDto ToDto(ZaPlacementEditableField field)
    {
        return new PlacementEditableFieldDto(
            field.Field,
            field.Label,
            field.ValueKind,
            field.MinimumValue,
            field.MaximumValue,
            field.Options.Select(ToDto).ToArray(),
            field.Group,
            field.IsReadOnly,
            field.Description);
    }

    private static PlacementEditableFieldOptionDto ToDto(ZaPlacementEditableFieldOption option)
    {
        return new PlacementEditableFieldOptionDto(option.Value, option.Label);
    }

    private static PlacementCategoryDto ToDto(ZaPlacementCategory category)
    {
        return new PlacementCategoryDto(
            category.Id,
            category.Label,
            category.Description,
            category.ObjectCount);
    }

    private static PlacementProvenanceDto ToDto(ZaPlacementProvenance provenance)
    {
        return new PlacementProvenanceDto(
            provenance.SourceFile,
            ProjectBridgeMapper.ToDto(provenance.SourceLayer),
            ProjectBridgeMapper.ToDto(provenance.FileState));
    }

    private static TrainerAiFlagStateDto ToDto(ZaTrainerAiFlagState flag)
    {
        return new TrainerAiFlagStateDto(
            flag.Bit,
            flag.Mask,
            flag.Label,
            flag.Description,
            flag.Enabled);
    }

    private static TrainerPokemonStatsDto ToDto(ZaTrainerPokemonStatsRecord stats)
    {
        return new TrainerPokemonStatsDto(
            stats.HP,
            stats.Attack,
            stats.Defense,
            stats.SpecialAttack,
            stats.SpecialDefense,
            stats.Speed);
    }

    private static TrainerEditableFieldDto ToDto(ZaTrainerEditableField field)
    {
        return new TrainerEditableFieldDto(
            field.Field,
            field.Label,
            field.ValueKind,
            field.MinimumValue,
            field.MaximumValue,
            field.Options.Select(ToDto).ToArray());
    }

    private static TrainerEditableFieldOptionDto ToDto(ZaTrainerEditableFieldOption option)
    {
        return new TrainerEditableFieldOptionDto(option.Value, option.Label)
        {
            FormOptions = option.FormOptions?.Select(ToDto).ToArray(),
        };
    }

    private static TrainerProvenanceDto ToDto(ZaTrainerProvenance provenance)
    {
        return new TrainerProvenanceDto(
            provenance.SourceFile,
            provenance.TeamSourceFile,
            provenance.ClassSourceFile,
            ProjectBridgeMapper.ToDto(provenance.SourceLayer),
            ProjectBridgeMapper.ToDto(provenance.TeamSourceLayer),
            provenance.ClassSourceLayer is null ? null : ProjectBridgeMapper.ToDto(provenance.ClassSourceLayer.Value),
            ProjectBridgeMapper.ToDto(provenance.FileState),
            ProjectBridgeMapper.ToDto(provenance.TeamFileState),
            provenance.ClassFileState is null ? null : ProjectBridgeMapper.ToDto(provenance.ClassFileState.Value),
            provenance.StoragePath,
            provenance.StoragePath);
    }

    private static ZaCacheModeDto ToDto(ZaCacheMode mode)
    {
        return mode switch
        {
            ZaCacheMode.Minimal => ZaCacheModeDto.Minimal,
            ZaCacheMode.Balanced => ZaCacheModeDto.Balanced,
            ZaCacheMode.Performance => ZaCacheModeDto.Performance,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
        };
    }

    private static WorkflowAvailabilityDto ToDto(ZaWorkflowAvailability availability)
    {
        return availability switch
        {
            ZaWorkflowAvailability.Disabled => WorkflowAvailabilityDto.Disabled,
            ZaWorkflowAvailability.ReadOnly => WorkflowAvailabilityDto.ReadOnly,
            ZaWorkflowAvailability.Available => WorkflowAvailabilityDto.Available,
            _ => throw new ArgumentOutOfRangeException(nameof(availability), availability, null),
        };
    }
}
