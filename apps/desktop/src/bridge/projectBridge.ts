/* SPDX-License-Identifier: GPL-3.0-only */
import { readRestorationSources } from '../features/restore-missing-pokemon/restorationSourceSettings';
import { type LoadTrainerDynamaxRequest, type LoadTrainerDynamaxResponse,
  type ReviewTrainerDynamaxRequest, type ReviewTrainerDynamaxResponse,
  type ApplyTrainerDynamaxRequest, type ApplyTrainerDynamaxResponse,
  loadTrainerDynamaxResponseSchema, reviewTrainerDynamaxResponseSchema, applyTrainerDynamaxResponseSchema
} from './trainerDynamaxContracts';

import { type LoadBlueberryRequest, type LoadBlueberryResponse, type StageBlueberryRequest, type StageBlueberryResponse,
  loadBlueberryRequestSchema, loadBlueberryResponseSchema, stageBlueberryRequestSchema, stageBlueberryResponseSchema } from './blueberryContracts';
import { type LoadStarmobilesRequest, type LoadStarmobilesResponse, type StageStarmobilesRequest, type StageStarmobilesResponse,
  loadStarmobilesRequestSchema, loadStarmobilesResponseSchema, stageStarmobilesRequestSchema, stageStarmobilesResponseSchema } from './starmobilesContracts';
import { type LoadStarBarrageRequest, type LoadStarBarrageResponse, type StageStarBarrageRequest, type StageStarBarrageResponse,
  loadStarBarrageRequestSchema, loadStarBarrageResponseSchema, stageStarBarrageRequestSchema, stageStarBarrageResponseSchema } from './starBarrageContracts';
import { type LoadTitanSwapperRequest, type LoadTitanSwapperResponse, type StageTitanSwapperRequest, type StageTitanSwapperResponse,
  loadTitanSwapperRequestSchema, loadTitanSwapperResponseSchema, stageTitanSwapperRequestSchema, stageTitanSwapperResponseSchema } from './titanSwapperContracts';
import {
  type LoadMainMission20Request, type LoadMainMission20Response, type StageMainMission20Request, type StageMainMission20Response,
  loadMainMission20RequestSchema, loadMainMission20ResponseSchema, stageMainMission20RequestSchema, stageMainMission20ResponseSchema
} from './mainMission20Contracts';
import {
  type LoadSideMission70Request, type LoadSideMission70Response, type StageSideMission70Request, type StageSideMission70Response,
  loadSideMission70RequestSchema, loadSideMission70ResponseSchema, stageSideMission70RequestSchema, stageSideMission70ResponseSchema
} from './sideMission70Contracts';
import {
  type LoadMissionPokemonRequest, type LoadMissionPokemonResponse, type StageMissionPokemonRequest, type StageMissionPokemonResponse,
  loadMissionPokemonRequestSchema, loadMissionPokemonResponseSchema, stageMissionPokemonRequestSchema, stageMissionPokemonResponseSchema
} from './missionPokemonContracts';
import {
  type LoadTitleCardRequest, type LoadTitleCardResponse, type StageTitleCardRequest, type StageTitleCardResponse,
  loadTitleCardRequestSchema, loadTitleCardResponseSchema, stageTitleCardRequestSchema, stageTitleCardResponseSchema
} from './titleCardContracts';
import { type LoadSummaryStatsRequest, type LoadSummaryStatsResponse, type StageSummaryStatsRequest, type StageSummaryStatsResponse,
  loadSummaryStatsRequestSchema, loadSummaryStatsResponseSchema, stageSummaryStatsRequestSchema, stageSummaryStatsResponseSchema } from './summaryStatsContracts';
import { type LoadMarnieBoostsRequest, type LoadMarnieBoostsResponse, type StageMarnieBoostsRequest, type StageMarnieBoostsResponse,
  loadMarnieBoostsRequestSchema, loadMarnieBoostsResponseSchema, stageMarnieBoostsRequestSchema, stageMarnieBoostsResponseSchema } from './marnieBoostsContracts';
import { type LoadDynamicGymLeadersRequest, type LoadDynamicGymLeadersResponse, type StageDynamicGymLeadersRequest, type StageDynamicGymLeadersResponse,
  loadDynamicGymLeadersRequestSchema, loadDynamicGymLeadersResponseSchema, stageDynamicGymLeadersRequestSchema, stageDynamicGymLeadersResponseSchema } from './dynamicGymLeadersContracts';
import { type LoadPokemonFollowersRequest, type LoadPokemonFollowersResponse, type StagePokemonFollowersRequest, type StagePokemonFollowersResponse,
  getPokemonFollowersPending, loadPokemonFollowersRequestSchema, loadPokemonFollowersResponseSchema, stagePokemonFollowersRequestSchema, stagePokemonFollowersResponseSchema } from './pokemonFollowersContracts';
import { type LoadWeathermanRequest, type LoadWeathermanResponse, type StageWeathermanRequest, type StageWeathermanResponse,
  loadWeathermanRequestSchema, loadWeathermanResponseSchema, stageWeathermanRequestSchema, stageWeathermanResponseSchema } from './weathermanContracts';
import { type LoadMoveRestorationRequest, type LoadMoveRestorationResponse, type StageMoveRestorationRequest, type StageMoveRestorationResponse,
  loadMoveRestorationRequestSchema, loadMoveRestorationResponseSchema, stageMoveRestorationRequestSchema, stageMoveRestorationResponseSchema } from './moveRestorationContracts';
import { createRestorationProjectBridge, type RestorationProjectBridgeApi } from './restorationProjectBridge';
import { type LoadShakingTreesRequest, type LoadShakingTreesResponse, type StageShakingTreesRequest, type StageShakingTreesResponse,
  loadShakingTreesRequestSchema, loadShakingTreesResponseSchema, stageShakingTreesRequestSchema, stageShakingTreesResponseSchema } from './shakingTreesContracts';
import { type LoadHeldItemChanceRequest, type LoadHeldItemChanceResponse, type StageHeldItemChanceRequest, type StageHeldItemChanceResponse,
  loadHeldItemChanceRequestSchema, loadHeldItemChanceResponseSchema, stageHeldItemChanceRequestSchema, stageHeldItemChanceResponseSchema } from './heldItemChanceContracts';
import { type LoadGameOptionsRequest, type LoadGameOptionsResponse, type StageGameOptionsRequest, type StageGameOptionsResponse,
  loadGameOptionsRequestSchema, loadGameOptionsResponseSchema, stageGameOptionsRequestSchema, stageGameOptionsResponseSchema } from './gameOptionsContracts';
import { type LoadObedienceRequest, type LoadObedienceResponse, type StageObedienceRequest, type StageObedienceResponse,
  loadObedienceRequestSchema, loadObedienceResponseSchema, stageObedienceRequestSchema, stageObedienceResponseSchema } from './obedienceContracts';
import { type LoadRaidDensRequest, type LoadRaidDensResponse, type StageRaidDensRequest, type StageRaidDensResponse,
  loadRaidDensRequestSchema, loadRaidDensResponseSchema, stageRaidDensRequestSchema, stageRaidDensResponseSchema } from './raidDensContracts';
import { type LoadPokeJobsRequest, type LoadPokeJobsResponse, type StagePokeJobsRequest, type StagePokeJobsResponse,
  loadPokeJobsRequestSchema, loadPokeJobsResponseSchema, stagePokeJobsRequestSchema, stagePokeJobsResponseSchema } from './pokeJobsContracts';
import { type LoadCustomGiftsRequest, type LoadCustomGiftsResponse, type StageCustomGiftsRequest, type StageCustomGiftsResponse,
  loadCustomGiftsRequestSchema, loadCustomGiftsResponseSchema, stageCustomGiftsRequestSchema, stageCustomGiftsResponseSchema } from './customGiftContracts';
import { type LoadYCommRequest, type LoadYCommResponse, type StageYCommRequest, type StageYCommResponse,
  loadYCommRequestSchema, loadYCommResponseSchema, stageYCommRequestSchema, stageYCommResponseSchema } from './yCommContracts';
import { type LoadFixAiFlagsRequest, type LoadFixAiFlagsResponse, type StageFixAiFlagsRequest, type StageFixAiFlagsResponse,
  loadFixAiFlagsRequestSchema, loadFixAiFlagsResponseSchema, stageFixAiFlagsRequestSchema, stageFixAiFlagsResponseSchema } from './fixAiFlagsContracts';
import { type LoadTrainerWhiteoutRequest, type LoadTrainerWhiteoutResponse, type StageTrainerWhiteoutRequest, type StageTrainerWhiteoutResponse,
  loadTrainerWhiteoutRequestSchema, loadTrainerWhiteoutResponseSchema, stageTrainerWhiteoutRequestSchema, stageTrainerWhiteoutResponseSchema } from './trainerWhiteoutContracts';
import { Channel, invoke } from "@tauri-apps/api/core";
import { z } from "zod";
import { createPlaProjectBridge, type PlaProjectBridgeApi } from './plaProjectBridge';
import {
  type ApplyChangePlanRequest,
  type ApplyChangePlanResponse,
  type CreateChangePlanRequest,
  type CreateChangePlanResponse,
  type ListWorkflowsRequest,
  type ListWorkflowsResponse,
  type LoadEncountersWorkflowRequest,
  type LoadEncountersWorkflowResponse,
  type LoadBagHookWorkflowRequest,
  type LoadBagHookWorkflowResponse,
  type LoadCatchCapWorkflowRequest,
  type LoadCatchCapWorkflowResponse,
  type LoadHyperTrainingWorkflowRequest,
  type LoadHyperTrainingWorkflowResponse,
  type LoadTypeChartWorkflowRequest,
  type LoadTypeChartWorkflowResponse,
  type LoadIvScreenWorkflowRequest,
  type LoadIvScreenWorkflowResponse,
  type LoadExeFsPatchWorkflowRequest,
  type LoadExeFsPatchWorkflowResponse,
  type LoadFlagworkSaveWorkflowRequest,
  type LoadFlagworkSaveWorkflowResponse,
  type LoadGiftPokemonWorkflowRequest,
  type LoadGiftPokemonWorkflowResponse,
  type LoadTradePokemonWorkflowRequest,
  type LoadTradePokemonWorkflowResponse,
  type LoadStaticEncountersWorkflowRequest,
  type LoadStaticEncountersWorkflowResponse,
  type LoadRentalPokemonWorkflowRequest,
  type LoadRentalPokemonWorkflowResponse,
  type LoadDynamaxAdventuresWorkflowRequest,
  type LoadDynamaxAdventuresWorkflowResponse,
  type PlanDynamaxAdventureSeedRequest,
  type PlanDynamaxAdventureSeedResponse,
  type SearchDynamaxAdventureSeedRequest,
  type SearchDynamaxAdventureSeedResponse,
  type SetDynamaxAdventureSaveSeedRequest,
  type SetDynamaxAdventureSaveSeedResponse,
  type PreviewDynamaxAdventureDefaultsRequest,
  type PreviewDynamaxAdventureDefaultsResponse,
  type StageDynamaxAdventureRepairRequest,
  type StageDynamaxAdventureRepairResponse,
  type StageDynamaxAdventureRestoreRequest,
  type StageDynamaxAdventureRestoreResponse,
  type LoadItemsWorkflowRequest,
  type LoadItemsWorkflowResponse,
  type LoadMovesWorkflowRequest,
  type LoadMovesWorkflowResponse,
  type CheckPokemonIntegrityRequest,
  type CheckPokemonIntegrityResponse,
  type LoadPokemonWorkflowRequest,
  type LoadPokemonWorkflowResponse,
  type LoadBehaviorWorkflowRequest,
  type LoadBehaviorWorkflowResponse,
  type LoadRaidBattlesWorkflowRequest,
  type LoadRaidBattlesWorkflowResponse,
  type LoadTeraRaidsWorkflowRequest,
  type LoadTeraRaidsWorkflowResponse,
  type UpdatePokemonEvolutionRequest,
  type UpdatePokemonEvolutionResponse,
  type MovePokemonDexPlacementRequest,
  type MovePokemonDexPlacementResponse,
  type ResizePokemonDexRequest,
  type ResizePokemonDexResponse,
  type StagePokemonDexVanillaRequest,
  type StagePokemonDexVanillaResponse,
  type StagePokemonDexMegaSyncRequest,
  type StagePokemonDexMegaSyncResponse,
  type SwapPokemonDexPlacementRequest,
  type SwapPokemonDexPlacementResponse,
  type UpdatePokemonFieldRequest,
  type UpdatePokemonFieldResponse,
  type UpdatePokemonLearnsetRequest,
  type UpdatePokemonLearnsetResponse,
  type LoadPlacementWorkflowRequest,
  type LoadPlacementWorkflowResponse,
  type LoadRaidRewardsWorkflowRequest,
  type LoadRaidRewardsWorkflowResponse,
  type LoadRaidBonusRewardsWorkflowRequest,
  type LoadRaidBonusRewardsWorkflowResponse,
  type LoadRoyalCandyWorkflowRequest,
  type LoadRoyalCandyWorkflowResponse,
  type LoadStartingItemsWorkflowRequest,
  type LoadStartingItemsWorkflowResponse,
  type StageBagHookInstallRequest,
  type StageBagHookInstallResponse,
  type StageBagHookUninstallRequest,
  type StageBagHookUninstallResponse,
  type StageCatchCapRequest,
  type StageCatchCapResponse,
  type StageCatchCapUninstallRequest,
  type StageCatchCapUninstallResponse,
  type StageHyperTrainingRequest,
  type StageHyperTrainingResponse,
  type StageTypeChartRequest,
  type StageTypeChartResponse,
  type StageTypeChartUninstallRequest,
  type StageTypeChartUninstallResponse,
  type StageIvScreenInstallRequest,
  type StageIvScreenInstallResponse,
  type StageIvScreenUninstallRequest,
  type StageIvScreenUninstallResponse,
  type StageExeFsPatchRequest,
  type StageExeFsPatchResponse,
  type StageRoyalCandyWorkflowRequest,
  type StageRoyalCandyWorkflowResponse,
  type StageStartingItemsRequest,
  type StageStartingItemsResponse,
  type LoadSpreadsheetImportWorkflowRequest,
  type LoadSpreadsheetImportWorkflowResponse,
  type PreviewSpreadsheetImportRequest,
  type PreviewSpreadsheetImportResponse,
  type LoadModMergerWorkflowRequest,
  type LoadModMergerWorkflowResponse,
  type StageModMergeRequest,
  type StageModMergeResponse,
  type ApplyModMergeRequest,
  type ApplyModMergeResponse,
  type LoadSvModMergerWorkflowRequest,
  type LoadSvModMergerWorkflowResponse,
  type StageSvModMergeRequest,
  type StageSvModMergeResponse,
  type ApplySvModMergeRequest,
  type ApplySvModMergeResponse,
  type LoadZaModMergerWorkflowRequest,
  type LoadZaModMergerWorkflowResponse,
  type StageZaModMergeRequest,
  type StageZaModMergeResponse,
  type ApplyZaModMergeRequest,
  type ApplyZaModMergeResponse,
  type ImportRandomizerSeedRequest,
  type ImportRandomizerSeedResponse,
  type ApplyRandomizerRequest,
  type ApplyRandomizerResponse,
  type RestoreRandomizerRequest,
  type RestoreRandomizerResponse,
  type LoadShopsWorkflowRequest,
  type LoadShopsWorkflowResponse,
  type LoadTextWorkflowRequest,
  type LoadTextWorkflowResponse,
  type LoadTrainersWorkflowRequest,
  type LoadTrainersWorkflowResponse,
  type OpenProjectRequest,
  type OpenProjectResponse,
  type RefreshFileGraphRequest,
  type RefreshFileGraphResponse,
  type StartEditSessionRequest,
  type StartEditSessionResponse,
  type UpdateItemFieldRequest,
  type UpdateItemFieldResponse,
  type UpdateGiftPokemonFieldRequest,
  type UpdateGiftPokemonFieldResponse,
  type UpdateTradePokemonFieldRequest,
  type UpdateTradePokemonFieldResponse,
  type UpdateStaticEncounterFieldRequest,
  type UpdateStaticEncounterFieldResponse,
  type UpdateStaticEncounterFieldsRequest,
  type UpdateRentalPokemonFieldRequest,
  type UpdateRentalPokemonFieldResponse,
  type UpdateDynamaxAdventureFieldRequest,
  type UpdateDynamaxAdventureFieldResponse,
  type UpdateDynamaxAdventureFieldsRequest,
  type UpdateDynamaxAdventureFieldsResponse,
  type UpdateMoveFieldRequest,
  type UpdateMoveFieldResponse,
  type UpdateBehaviorEntryFieldRequest,
  type UpdateBehaviorEntryFieldResponse,
  type UpdateBehaviorEntryFieldsRequest,
  type UpdateBehaviorEntryFieldsResponse,
  type UpdateRaidBattleSlotFieldRequest,
  type UpdateRaidBattleSlotFieldResponse,
  type UpdateRaidBattleSlotFieldsRequest,
  type UpdateRaidBattleSlotFieldsResponse,
  type UpdateTeraRaidFieldRequest,
  type UpdateTeraRaidFieldResponse,
  type UpdateTeraRaidFieldsRequest,
  type UpdateTeraRaidFieldsResponse,
  type UpdateRaidRewardFieldRequest,
  type UpdateRaidRewardFieldResponse,
  type UpdateRaidRewardFieldsRequest,
  type UpdateRaidRewardFieldsResponse,
  type UpdateRaidBonusRewardFieldRequest,
  type UpdateRaidBonusRewardFieldResponse,
  type UpdateRaidBonusRewardFieldsRequest,
  type UpdateRaidBonusRewardFieldsResponse,
  type UpdateShopInventoryItemRequest,
  type UpdateShopInventoryItemResponse,
  type UpdateShopInventoryItemsRequest,
  type UpdateShopInventoryItemsResponse,
  type UpdateTextEntryRequest,
  type UpdateTextEntryResponse,
  type UpdateTrainerFieldRequest,
  type UpdateTrainerFieldResponse,
  type ValidateEditSessionRequest,
  type ValidateEditSessionResponse,
  type ValidateProjectRequest,
  type ValidateProjectResponse,
  applyChangePlanResponseSchema,
  createChangePlanResponseSchema,
  kmCommandNames,
  listWorkflowsResponseSchema,
  loadEncountersWorkflowResponseSchema,
  loadBagHookWorkflowResponseSchema,
  loadCatchCapWorkflowResponseSchema,
  loadHyperTrainingWorkflowResponseSchema,
  loadTypeChartWorkflowResponseSchema,
  loadIvScreenWorkflowResponseSchema,
  loadExeFsPatchWorkflowResponseSchema,
  loadFlagworkSaveWorkflowResponseSchema,
  loadGiftPokemonWorkflowResponseSchema,
  loadTradePokemonWorkflowResponseSchema,
  loadStaticEncountersWorkflowResponseSchema,
  loadRentalPokemonWorkflowResponseSchema,
  loadDynamaxAdventuresWorkflowRequestSchema,
  loadDynamaxAdventuresWorkflowResponseSchema,
  planDynamaxAdventureSeedRequestSchema,
  planDynamaxAdventureSeedResponseSchema,
  searchDynamaxAdventureSeedRequestSchema,
  searchDynamaxAdventureSeedResponseSchema,
  setDynamaxAdventureSaveSeedRequestSchema,
  setDynamaxAdventureSaveSeedResponseSchema,
  previewDynamaxAdventureDefaultsRequestSchema,
  previewDynamaxAdventureDefaultsResponseSchema,
  stageDynamaxAdventureRepairRequestSchema,
  stageDynamaxAdventureRepairResponseSchema,
  stageDynamaxAdventureRestoreRequestSchema,
  stageDynamaxAdventureRestoreResponseSchema,
  loadItemsWorkflowResponseSchema,
  loadMovesWorkflowResponseSchema,
  checkPokemonIntegrityResponseSchema,
  loadPokemonWorkflowResponseSchema,
  loadBehaviorWorkflowResponseSchema,
  loadPlacementWorkflowResponseSchema,
  loadRaidBattlesWorkflowResponseSchema,
  loadTeraRaidsWorkflowResponseSchema,
  loadRaidRewardsWorkflowResponseSchema,
  loadRaidBonusRewardsWorkflowResponseSchema,
  loadRoyalCandyWorkflowResponseSchema,
  loadStartingItemsWorkflowResponseSchema,
  stageBagHookInstallResponseSchema,
  stageBagHookUninstallResponseSchema,
  stageCatchCapResponseSchema,
  stageCatchCapUninstallResponseSchema,
  stageHyperTrainingResponseSchema,
  stageTypeChartResponseSchema,
  stageTypeChartUninstallResponseSchema,
  stageIvScreenInstallResponseSchema,
  stageIvScreenUninstallResponseSchema,
  stageExeFsPatchResponseSchema,
  stageRoyalCandyWorkflowResponseSchema,
  stageStartingItemsResponseSchema,
  loadSpreadsheetImportWorkflowResponseSchema,
  previewSpreadsheetImportResponseSchema,
  loadModMergerWorkflowResponseSchema,
  stageModMergeResponseSchema,
  applyModMergeResponseSchema,
  loadSvModMergerWorkflowResponseSchema,
  stageSvModMergeResponseSchema,
  applySvModMergeResponseSchema,
  loadZaModMergerWorkflowResponseSchema,
  stageZaModMergeResponseSchema,
  applyZaModMergeResponseSchema,
  importRandomizerSeedResponseSchema,
  applyRandomizerResponseSchema,
  restoreRandomizerResponseSchema,
  loadShopsWorkflowResponseSchema,
  loadTextWorkflowResponseSchema,
  loadTrainersWorkflowResponseSchema,
  openProjectResponseSchema,
  refreshFileGraphResponseSchema,
  startEditSessionResponseSchema,
  updateItemFieldResponseSchema,
  updateGiftPokemonFieldResponseSchema,
  updateTradePokemonFieldResponseSchema,
  updateStaticEncounterFieldResponseSchema,
  updateRentalPokemonFieldResponseSchema,
  updateDynamaxAdventureFieldRequestSchema,
  updateDynamaxAdventureFieldResponseSchema,
  updateDynamaxAdventureFieldsRequestSchema,
  updateDynamaxAdventureFieldsResponseSchema,
  updateMoveFieldResponseSchema,
  updatePokemonFieldResponseSchema,
  updatePokemonEvolutionResponseSchema,
  movePokemonDexPlacementResponseSchema,
  resizePokemonDexResponseSchema,
  stagePokemonDexVanillaResponseSchema,
  stagePokemonDexMegaSyncResponseSchema,
  swapPokemonDexPlacementResponseSchema,
  updatePokemonLearnsetResponseSchema,
  updateBehaviorEntryFieldResponseSchema,
  updateBehaviorEntryFieldsResponseSchema,
  updateRaidBattleSlotFieldResponseSchema,
  updateRaidBattleSlotFieldsResponseSchema,
  updateTeraRaidFieldResponseSchema,
  updateTeraRaidFieldsResponseSchema,
  updateRaidRewardFieldResponseSchema,
  updateRaidRewardFieldsResponseSchema,
  updateRaidBonusRewardFieldResponseSchema,
  updateRaidBonusRewardFieldsResponseSchema,
  updateShopInventoryItemResponseSchema,
  updateShopInventoryItemsResponseSchema,
  updateTextEntryResponseSchema,
  updateTrainerFieldResponseSchema,
  validateEditSessionResponseSchema,
  validateProjectResponseSchema,
  projectPathCheckProgressSchema,
  type ProjectPathCheckProgress,
} from "./contracts";
import {
  type LoadFashionUnlockWorkflowRequest,
  type LoadFashionUnlockWorkflowResponse,
  type StageFashionUnlockInstallRequest,
  type StageFashionUnlockInstallResponse,
  type StageFashionUnlockUninstallRequest,
  type StageFashionUnlockUninstallResponse,
  loadFashionUnlockWorkflowResponseSchema,
  stageFashionUnlockInstallResponseSchema,
  stageFashionUnlockUninstallResponseSchema,
} from "./fashionUnlockContracts";
import {
  type LoadFashionCatalogWorkflowRequest,
  type LoadFashionCatalogWorkflowResponse,
  type StageFashionCatalogFieldEditRequest,
  type StageFashionCatalogFieldEditResponse,
  loadFashionCatalogWorkflowRequestSchema,
  loadFashionCatalogWorkflowResponseSchema,
  stageFashionCatalogFieldEditRequestSchema,
  stageFashionCatalogFieldEditResponseSchema,
} from "./fashionCatalogContracts";
import {
  type LoadTmMachineControlsRequest,
  type LoadTmMachineControlsResponse,
  type StageTmMaterialVisibilityRequest,
  type StageTmMaterialVisibilityResponse,
  type StageTmRecipeAvailabilityRequest,
  type StageTmRecipeAvailabilityResponse,
  loadTmMachineControlsRequestSchema,
  loadTmMachineControlsResponseSchema,
  stageTmMaterialVisibilityRequestSchema,
  stageTmMaterialVisibilityResponseSchema,
  stageTmRecipeAvailabilityRequestSchema,
  stageTmRecipeAvailabilityResponseSchema,
} from "./tmMachineControlsContracts";
import {
  type LoadHabitatCoordinatesRequest,
  type LoadHabitatCoordinatesResponse,
  type StageHabitatCoordinateRequest,
  type StageHabitatCoordinateResponse,
  loadHabitatCoordinatesRequestSchema,
  loadHabitatCoordinatesResponseSchema,
  stageHabitatCoordinateRequestSchema,
  stageHabitatCoordinateResponseSchema,
} from "./habitatCoordinatesContracts";
import {
  type LoadTrainerPoolsWorkflowRequest,
  type LoadTrainerPoolsWorkflowResponse,
  type StageTrainerPoolFixedCountSwapRequest,
  type StageTrainerPoolFixedCountSwapResponse,
  loadTrainerPoolsWorkflowRequestSchema,
  loadTrainerPoolsWorkflowResponseSchema,
  stageTrainerPoolFixedCountSwapRequestSchema,
  stageTrainerPoolFixedCountSwapResponseSchema,
} from "./trainerPoolsContracts";
import {
  type LoadGymUniformRemovalWorkflowRequest,
  type LoadGymUniformRemovalWorkflowResponse,
  type StageGymUniformRemovalInstallRequest,
  type StageGymUniformRemovalInstallResponse,
  type StageGymUniformRemovalUninstallRequest,
  type StageGymUniformRemovalUninstallResponse,
  loadGymUniformRemovalWorkflowResponseSchema,
  stageGymUniformRemovalInstallResponseSchema,
  stageGymUniformRemovalUninstallResponseSchema,
} from "./gymUniformRemovalContracts";
import {
  type ApplyFpsPatchRequest,
  type ApplyFpsPatchResponse,
  type LoadFpsPatchRequest,
  type LoadFpsPatchResponse,
  type RestoreFpsPatchRequest,
  type RestoreFpsPatchResponse,
  applyFpsPatchResponseSchema,
  loadFpsPatchResponseSchema,
  restoreFpsPatchResponseSchema,
} from "./fpsPatchContracts";
import {
  type ApplyProfanityFilterRequest,
  type ApplyProfanityFilterResponse,
  type LoadProfanityFilterRequest,
  type LoadProfanityFilterResponse,
  type RestoreProfanityFilterRequest,
  type RestoreProfanityFilterResponse,
  applyProfanityFilterResponseSchema,
  loadProfanityFilterResponseSchema,
  restoreProfanityFilterResponseSchema,
} from "./profanityFilterContracts";
import {
  type LoadNpcItemGiftWorkflowRequest,
  type LoadNpcItemGiftWorkflowResponse,
  type StageNpcItemGiftRequest,
  type StageNpcItemGiftResponse,
  loadNpcItemGiftWorkflowResponseSchema,
  stageNpcItemGiftResponseSchema,
} from "./npcItemGiftContracts";
import {
  type LoadBattleCafeRewardsWorkflowRequest,
  type LoadBattleCafeRewardsWorkflowResponse,
  type StageBattleCafeRewardRowsRequest,
  type StageBattleCafeRewardRowsResponse,
  loadBattleCafeRewardsWorkflowResponseSchema,
  stageBattleCafeRewardRowsResponseSchema,
} from "./battleCafeRewardsContracts";
import {
  type LoadFairyGymBoostsWorkflowRequest,
  type LoadFairyGymBoostsWorkflowResponse,
  type StageFairyGymBoostsRequest,
  type StageFairyGymBoostsResponse,
  loadFairyGymBoostsWorkflowResponseSchema,
  stageFairyGymBoostsResponseSchema,
} from "./fairyGymBoostsContracts";
import {
  type LoadAngeFightWorkflowRequest,
  type LoadAngeFightWorkflowResponse,
  type StageAngeFightRequest,
  type StageAngeFightResponse,
  type StageAngeFightUninstallRequest,
  type StageAngeFightUninstallResponse,
  loadAngeFightWorkflowResponseSchema,
  stageAngeFightResponseSchema,
  stageAngeFightUninstallResponseSchema,
} from "./angeFightContracts";
import {
  type LoadShinyRateWorkflowRequest,
  type LoadShinyRateWorkflowResponse,
  type StageShinyRateRequest,
  type StageShinyRateResponse,
  loadShinyRateWorkflowResponseSchema,
  stageShinyRateResponseSchema,
} from "./shinyRateContracts";
import {
  type LoadHyperspaceBypassWorkflowRequest,
  type LoadHyperspaceBypassWorkflowResponse,
  type StageHyperspaceBypassInstallRequest,
  type StageHyperspaceBypassInstallResponse,
  type StageHyperspaceBypassUninstallRequest,
  type StageHyperspaceBypassUninstallResponse,
  loadHyperspaceBypassWorkflowResponseSchema,
  stageHyperspaceBypassInstallResponseSchema,
  stageHyperspaceBypassUninstallResponseSchema,
} from "./hyperspaceBypassContracts";
export { ProjectBridgeError } from "./projectBridgeError";
import {
  sendProjectBridgeRequest,
  type ProjectBridgeTransport,
} from "./projectBridgeRequest";
import {
  createSvBatchFieldProjectBridgeApi,
  type SvBatchFieldProjectBridgeApi,
} from "./svBatchFieldProjectBridge";
import {
  createSvCacheProjectBridgeApi,
  type SvCacheProjectBridgeApi,
} from "./svCacheProjectBridge";
import {
  createZaCacheProjectBridgeApi,
  type ZaCacheProjectBridgeApi,
} from "./zaCacheProjectBridge";
import {
  createSwShCacheProjectBridgeApi,
  type SwShCacheProjectBridgeApi,
} from "./swShCacheProjectBridge";
import {
  createPlaCacheProjectBridgeApi,
  type PlaCacheProjectBridgeApi,
} from "./plaCacheProjectBridge";
import {
  createGameDumpProjectBridgeApi,
  type GameDumpProjectBridgeApi,
} from "./gameDumpProjectBridge";
import {
  createSwShPlacementProjectBridgeApi,
  type SwShPlacementProjectBridgeApi,
} from "./swShPlacementProjectBridge";
import {
  createWorkspaceDraftProjectBridgeApi,
  type WorkspaceDraftProjectBridgeApi,
} from "./workspaceDraftProjectBridge";
import {
  createProjectSourceRevisionProjectBridgeApi,
  type ProjectSourceRevisionProjectBridgeApi,
} from "./projectSourceRevisionProjectBridge";
import {
  createWorkspacePersonalStateProjectBridgeApi,
  type WorkspacePersonalStateProjectBridgeApi,
} from "./workspacePersonalStateProjectBridge";
import {
  createOutputSafetyProjectBridgeApi,
  type OutputSafetyProjectBridgeApi,
} from "./outputSafetyProjectBridge";
import {
  createGameplaySettingsProjectBridgeApi,
  type GameplaySettingsProjectBridgeApi,
} from "./gameplaySettingsProjectBridge";
import {
  createInGameSettingsPackageProjectBridgeApi,
  type InGameSettingsPackageProjectBridgeApi,
} from "./inGameSettingsPackageProjectBridge";
import {
  createChangeSetProjectBridgeApi,
  type ChangeSetProjectBridgeApi,
} from "./changeSetProjectBridge";
import {
  createSemanticExploreProjectBridgeApi,
  type SemanticExploreProjectBridgeApi,
} from "./semanticExploreProjectBridge";
import {
  createBalanceLabProjectBridgeApi,
  type BalanceLabProjectBridgeApi,
} from "./balanceLabProjectBridge";
import {
  createGameModuleProjectBridgeApi,
  type GameModuleProjectBridgeApi,
} from "./gameModuleProjectBridge";
import {
  createGuidedDesignProjectBridgeApi,
  type GuidedDesignProjectBridgeApi,
} from "./guidedDesignProjectBridge";
import {
  createSemanticMergeProjectBridgeApi,
  type SemanticMergeProjectBridgeApi,
} from "./semanticMergeProjectBridge";
import {
  createResearchLabProjectBridgeApi,
  type ResearchLabProjectBridgeApi,
} from "./researchLabProjectBridge";
import {
  createRowClipboardProjectBridgeApi,
  type RowClipboardProjectBridgeApi,
} from "./rowClipboardProjectBridge";

const applyOutputProgressSchema = z.strictObject({
  phase: z.enum(["verifying", "staging", "checking", "writing", "finalizing", "rollingBack"]),
  completed: z.number().int().nonnegative(),
  total: z.number().int().nonnegative(),
  currentPath: z.string().max(4096).refine(path =>
    !/[\\:\x00-\x1f]/u.test(path) &&
    path.split("/").every(segment => segment && segment !== "." && segment !== ".."),
  ).nullable(),
}).refine(progress => progress.completed <= progress.total);

export type ApplyOutputProgress = z.infer<typeof applyOutputProgressSchema>;

export type ProjectBridge = {
  applyChangePlan: (
    request: ApplyChangePlanRequest,
    onProgress?: (progress: ApplyOutputProgress) => void,
  ) => Promise<ApplyChangePlanResponse>;
  createChangePlan: (
    request: CreateChangePlanRequest,
  ) => Promise<CreateChangePlanResponse>;
  listWorkflows: (
    request: ListWorkflowsRequest,
  ) => Promise<ListWorkflowsResponse>;
  loadEncountersWorkflow: (
    request: LoadEncountersWorkflowRequest,
  ) => Promise<LoadEncountersWorkflowResponse>;
  loadExeFsPatchWorkflow: (
    request: LoadExeFsPatchWorkflowRequest,
  ) => Promise<LoadExeFsPatchWorkflowResponse>;
  stageExeFsPatch: (
    request: StageExeFsPatchRequest,
  ) => Promise<StageExeFsPatchResponse>;
  loadFlagworkSaveWorkflow: (
    request: LoadFlagworkSaveWorkflowRequest,
  ) => Promise<LoadFlagworkSaveWorkflowResponse>;
  loadGiftPokemonWorkflow: (
    request: LoadGiftPokemonWorkflowRequest,
  ) => Promise<LoadGiftPokemonWorkflowResponse>;
  loadTradePokemonWorkflow: (
    request: LoadTradePokemonWorkflowRequest,
  ) => Promise<LoadTradePokemonWorkflowResponse>;
  loadStaticEncountersWorkflow: (
    request: LoadStaticEncountersWorkflowRequest,
  ) => Promise<LoadStaticEncountersWorkflowResponse>;
  loadRentalPokemonWorkflow: (
    request: LoadRentalPokemonWorkflowRequest,
  ) => Promise<LoadRentalPokemonWorkflowResponse>;
  loadDynamaxAdventuresWorkflow: (
    request: LoadDynamaxAdventuresWorkflowRequest,
  ) => Promise<LoadDynamaxAdventuresWorkflowResponse>;
  planDynamaxAdventureSeed: (
    request: PlanDynamaxAdventureSeedRequest,
  ) => Promise<PlanDynamaxAdventureSeedResponse>;
  searchDynamaxAdventureSeed: (
    request: SearchDynamaxAdventureSeedRequest,
  ) => Promise<SearchDynamaxAdventureSeedResponse>;
  setDynamaxAdventureSaveSeed: (
    request: SetDynamaxAdventureSaveSeedRequest,
  ) => Promise<SetDynamaxAdventureSaveSeedResponse>;
  previewDynamaxAdventureDefaults: (
    request: PreviewDynamaxAdventureDefaultsRequest,
  ) => Promise<PreviewDynamaxAdventureDefaultsResponse>;
  stageDynamaxAdventureRepair: (
    request: StageDynamaxAdventureRepairRequest,
  ) => Promise<StageDynamaxAdventureRepairResponse>;
  stageDynamaxAdventureRestore: (
    request: StageDynamaxAdventureRestoreRequest,
  ) => Promise<StageDynamaxAdventureRestoreResponse>;
  loadItemsWorkflow: (
    request: LoadItemsWorkflowRequest,
  ) => Promise<LoadItemsWorkflowResponse>;
  loadMovesWorkflow: (
    request: LoadMovesWorkflowRequest,
  ) => Promise<LoadMovesWorkflowResponse>;
  checkPokemonIntegrity: (request: CheckPokemonIntegrityRequest) => Promise<CheckPokemonIntegrityResponse>;
  loadPokemonWorkflow: (
    request: LoadPokemonWorkflowRequest,
  ) => Promise<LoadPokemonWorkflowResponse>;
  updatePokemonField: (
    request: UpdatePokemonFieldRequest,
  ) => Promise<UpdatePokemonFieldResponse>;
  updatePokemonLearnset: (
    request: UpdatePokemonLearnsetRequest,
  ) => Promise<UpdatePokemonLearnsetResponse>;
  updatePokemonEvolution: (
    request: UpdatePokemonEvolutionRequest,
  ) => Promise<UpdatePokemonEvolutionResponse>;
  movePokemonDexPlacement: (
    request: MovePokemonDexPlacementRequest,
  ) => Promise<MovePokemonDexPlacementResponse>;
  resizePokemonDex: (
    request: ResizePokemonDexRequest,
  ) => Promise<ResizePokemonDexResponse>;
  stagePokemonDexVanilla: (
    request: StagePokemonDexVanillaRequest,
  ) => Promise<StagePokemonDexVanillaResponse>;
  stagePokemonDexMegaSync: (
    request: StagePokemonDexMegaSyncRequest,
  ) => Promise<StagePokemonDexMegaSyncResponse>;
  swapPokemonDexPlacement: (
    request: SwapPokemonDexPlacementRequest,
  ) => Promise<SwapPokemonDexPlacementResponse>;
  loadPlacementWorkflow: (
    request: LoadPlacementWorkflowRequest,
  ) => Promise<LoadPlacementWorkflowResponse>;
  loadBehaviorWorkflow: (
    request: LoadBehaviorWorkflowRequest,
  ) => Promise<LoadBehaviorWorkflowResponse>;
  loadRaidBattlesWorkflow: (
    request: LoadRaidBattlesWorkflowRequest,
  ) => Promise<LoadRaidBattlesWorkflowResponse>;
  loadTeraRaidsWorkflow: (
    request: LoadTeraRaidsWorkflowRequest,
  ) => Promise<LoadTeraRaidsWorkflowResponse>;
  loadRaidRewardsWorkflow: (
    request: LoadRaidRewardsWorkflowRequest,
  ) => Promise<LoadRaidRewardsWorkflowResponse>;
  loadRaidBonusRewardsWorkflow: (
    request: LoadRaidBonusRewardsWorkflowRequest,
  ) => Promise<LoadRaidBonusRewardsWorkflowResponse>;
  loadBagHookWorkflow: (
    request: LoadBagHookWorkflowRequest,
  ) => Promise<LoadBagHookWorkflowResponse>;
  stageBagHookInstall: (
    request: StageBagHookInstallRequest,
  ) => Promise<StageBagHookInstallResponse>;
  stageBagHookUninstall: (
    request: StageBagHookUninstallRequest,
  ) => Promise<StageBagHookUninstallResponse>;
  loadCatchCapWorkflow: (
    request: LoadCatchCapWorkflowRequest,
  ) => Promise<LoadCatchCapWorkflowResponse>;
  stageCatchCap: (
    request: StageCatchCapRequest,
  ) => Promise<StageCatchCapResponse>;
  stageCatchCapUninstall: (
    request: StageCatchCapUninstallRequest,
  ) => Promise<StageCatchCapUninstallResponse>;
  loadHyperTrainingWorkflow: (
    request: LoadHyperTrainingWorkflowRequest,
  ) => Promise<LoadHyperTrainingWorkflowResponse>;
  stageHyperTraining: (
    request: StageHyperTrainingRequest,
  ) => Promise<StageHyperTrainingResponse>;
  loadShinyRateWorkflow: (
    request: LoadShinyRateWorkflowRequest,
  ) => Promise<LoadShinyRateWorkflowResponse>;
  stageShinyRate: (
    request: StageShinyRateRequest,
  ) => Promise<StageShinyRateResponse>;
  loadTypeChartWorkflow: (
    request: LoadTypeChartWorkflowRequest,
  ) => Promise<LoadTypeChartWorkflowResponse>;
  stageTypeChart: (
    request: StageTypeChartRequest,
  ) => Promise<StageTypeChartResponse>;
  stageTypeChartUninstall: (
    request: StageTypeChartUninstallRequest,
  ) => Promise<StageTypeChartUninstallResponse>;
  loadAngeFightWorkflow: (
    request: LoadAngeFightWorkflowRequest,
  ) => Promise<LoadAngeFightWorkflowResponse>;
  stageAngeFight: (
    request: StageAngeFightRequest,
  ) => Promise<StageAngeFightResponse>;
  stageAngeFightUninstall: (
    request: StageAngeFightUninstallRequest,
  ) => Promise<StageAngeFightUninstallResponse>;
  loadFairyGymBoostsWorkflow: (
    request: LoadFairyGymBoostsWorkflowRequest,
  ) => Promise<LoadFairyGymBoostsWorkflowResponse>;
  stageFairyGymBoosts: (
    request: StageFairyGymBoostsRequest,
  ) => Promise<StageFairyGymBoostsResponse>;
  loadFashionUnlockWorkflow: (
    request: LoadFashionUnlockWorkflowRequest,
  ) => Promise<LoadFashionUnlockWorkflowResponse>;
  stageFashionUnlockInstall: (
    request: StageFashionUnlockInstallRequest,
  ) => Promise<StageFashionUnlockInstallResponse>;
  stageFashionUnlockUninstall: (
    request: StageFashionUnlockUninstallRequest,
  ) => Promise<StageFashionUnlockUninstallResponse>;
  loadGymUniformRemovalWorkflow: (
    request: LoadGymUniformRemovalWorkflowRequest,
  ) => Promise<LoadGymUniformRemovalWorkflowResponse>;
  stageGymUniformRemovalInstall: (
    request: StageGymUniformRemovalInstallRequest,
  ) => Promise<StageGymUniformRemovalInstallResponse>;
  stageGymUniformRemovalUninstall: (
    request: StageGymUniformRemovalUninstallRequest,
  ) => Promise<StageGymUniformRemovalUninstallResponse>;
  loadHyperspaceBypassWorkflow: (
    request: LoadHyperspaceBypassWorkflowRequest,
  ) => Promise<LoadHyperspaceBypassWorkflowResponse>;
  stageHyperspaceBypassInstall: (
    request: StageHyperspaceBypassInstallRequest,
  ) => Promise<StageHyperspaceBypassInstallResponse>;
  stageHyperspaceBypassUninstall: (
    request: StageHyperspaceBypassUninstallRequest,
  ) => Promise<StageHyperspaceBypassUninstallResponse>;
  loadIvScreenWorkflow: (
    request: LoadIvScreenWorkflowRequest,
  ) => Promise<LoadIvScreenWorkflowResponse>;
  stageIvScreenInstall: (
    request: StageIvScreenInstallRequest,
  ) => Promise<StageIvScreenInstallResponse>;
  stageIvScreenUninstall: (
    request: StageIvScreenUninstallRequest,
  ) => Promise<StageIvScreenUninstallResponse>;
  loadRoyalCandyWorkflow: (
    request: LoadRoyalCandyWorkflowRequest,
  ) => Promise<LoadRoyalCandyWorkflowResponse>;
  stageRoyalCandyWorkflow: (
    request: StageRoyalCandyWorkflowRequest,
  ) => Promise<StageRoyalCandyWorkflowResponse>;
  loadStartingItemsWorkflow: (
    request: LoadStartingItemsWorkflowRequest,
  ) => Promise<LoadStartingItemsWorkflowResponse>;
  stageStartingItems: (
    request: StageStartingItemsRequest,
  ) => Promise<StageStartingItemsResponse>;
  loadNpcItemGiftWorkflow: (
    request: LoadNpcItemGiftWorkflowRequest,
  ) => Promise<LoadNpcItemGiftWorkflowResponse>;
  stageNpcItemGift: (
    request: StageNpcItemGiftRequest,
  ) => Promise<StageNpcItemGiftResponse>;
  loadBattleCafeRewardsWorkflow: (
    request: LoadBattleCafeRewardsWorkflowRequest,
  ) => Promise<LoadBattleCafeRewardsWorkflowResponse>;
  stageBattleCafeRewardRows: (
    request: StageBattleCafeRewardRowsRequest,
  ) => Promise<StageBattleCafeRewardRowsResponse>;
  loadSpreadsheetImportWorkflow: (
    request: LoadSpreadsheetImportWorkflowRequest,
  ) => Promise<LoadSpreadsheetImportWorkflowResponse>;
  previewSpreadsheetImport: (
    request: PreviewSpreadsheetImportRequest,
  ) => Promise<PreviewSpreadsheetImportResponse>;
  loadModMergerWorkflow: (
    request: LoadModMergerWorkflowRequest,
  ) => Promise<LoadModMergerWorkflowResponse>;
  stageModMerge: (
    request: StageModMergeRequest,
  ) => Promise<StageModMergeResponse>;
  applyModMerge: (
    request: ApplyModMergeRequest,
  ) => Promise<ApplyModMergeResponse>;
  loadSvModMergerWorkflow: (
    request: LoadSvModMergerWorkflowRequest,
  ) => Promise<LoadSvModMergerWorkflowResponse>;
  stageSvModMerge: (
    request: StageSvModMergeRequest,
  ) => Promise<StageSvModMergeResponse>;
  applySvModMerge: (
    request: ApplySvModMergeRequest,
  ) => Promise<ApplySvModMergeResponse>;
  loadZaModMergerWorkflow: (
    request: LoadZaModMergerWorkflowRequest,
  ) => Promise<LoadZaModMergerWorkflowResponse>;
  stageZaModMerge: (
    request: StageZaModMergeRequest,
  ) => Promise<StageZaModMergeResponse>;
  applyZaModMerge: (
    request: ApplyZaModMergeRequest,
  ) => Promise<ApplyZaModMergeResponse>;
  loadFpsPatch: (request: LoadFpsPatchRequest) => Promise<LoadFpsPatchResponse>;
  applyFpsPatch: (
    request: ApplyFpsPatchRequest,
  ) => Promise<ApplyFpsPatchResponse>;
  restoreFpsPatch: (
    request: RestoreFpsPatchRequest,
  ) => Promise<RestoreFpsPatchResponse>;
  loadProfanityFilter: (
    request: LoadProfanityFilterRequest,
  ) => Promise<LoadProfanityFilterResponse>;
  loadTrainerDynamax: (request: LoadTrainerDynamaxRequest) => Promise<LoadTrainerDynamaxResponse>;
  reviewTrainerDynamax: (request: ReviewTrainerDynamaxRequest) => Promise<ReviewTrainerDynamaxResponse>;
  applyTrainerDynamax: (request: ApplyTrainerDynamaxRequest) => Promise<ApplyTrainerDynamaxResponse>;
  applyProfanityFilter: (
    request: ApplyProfanityFilterRequest,
  ) => Promise<ApplyProfanityFilterResponse>;
  restoreProfanityFilter: (
    request: RestoreProfanityFilterRequest,
  ) => Promise<RestoreProfanityFilterResponse>;
  importRandomizerSeed: (
    request: ImportRandomizerSeedRequest,
  ) => Promise<ImportRandomizerSeedResponse>;
  applyRandomizer: (
    request: ApplyRandomizerRequest,
  ) => Promise<ApplyRandomizerResponse>;
  restoreRandomizer: (
    request: RestoreRandomizerRequest,
  ) => Promise<RestoreRandomizerResponse>;
  loadShopsWorkflow: (
    request: LoadShopsWorkflowRequest,
  ) => Promise<LoadShopsWorkflowResponse>;
  loadTmMachineControls: (
    request: LoadTmMachineControlsRequest,
  ) => Promise<LoadTmMachineControlsResponse>;
  stageTmRecipeAvailability: (
    request: StageTmRecipeAvailabilityRequest,
  ) => Promise<StageTmRecipeAvailabilityResponse>;
  stageTmMaterialVisibility: (
    request: StageTmMaterialVisibilityRequest,
  ) => Promise<StageTmMaterialVisibilityResponse>;
  loadBlueberry: (request: LoadBlueberryRequest) => Promise<LoadBlueberryResponse>;
  loadStarmobiles: (request: LoadStarmobilesRequest) => Promise<LoadStarmobilesResponse>;
  loadStarBarrage: (request: LoadStarBarrageRequest) => Promise<LoadStarBarrageResponse>;
  loadTitanSwapper: (request: LoadTitanSwapperRequest) => Promise<LoadTitanSwapperResponse>;
  loadMainMission20: (request: LoadMainMission20Request) => Promise<LoadMainMission20Response>;
  loadSideMission70: (request: LoadSideMission70Request) => Promise<LoadSideMission70Response>;
  loadMissionPokemon: (request: LoadMissionPokemonRequest) => Promise<LoadMissionPokemonResponse>;
  loadTitleCard: (request: LoadTitleCardRequest) => Promise<LoadTitleCardResponse>;
  stageMainMission20: (request: StageMainMission20Request) => Promise<StageMainMission20Response>;
  stageSideMission70: (request: StageSideMission70Request) => Promise<StageSideMission70Response>;
  stageMissionPokemon: (request: StageMissionPokemonRequest) => Promise<StageMissionPokemonResponse>;
  stageTitleCard: (request: StageTitleCardRequest) => Promise<StageTitleCardResponse>;
  loadSummaryStats: (request: LoadSummaryStatsRequest) => Promise<LoadSummaryStatsResponse>;
  loadMarnieBoosts: (request: LoadMarnieBoostsRequest) => Promise<LoadMarnieBoostsResponse>;
  loadDynamicGymLeaders: (request: LoadDynamicGymLeadersRequest) => Promise<LoadDynamicGymLeadersResponse>;
  loadPokemonFollowers: (request: LoadPokemonFollowersRequest) => Promise<LoadPokemonFollowersResponse>;
  loadWeatherman: (request: LoadWeathermanRequest) => Promise<LoadWeathermanResponse>;
  loadMoveRestoration: (request: LoadMoveRestorationRequest) => Promise<LoadMoveRestorationResponse>;
  loadShakingTrees: (request: LoadShakingTreesRequest) => Promise<LoadShakingTreesResponse>;
  loadHeldItemChance: (request: LoadHeldItemChanceRequest) => Promise<LoadHeldItemChanceResponse>;
  loadGameOptions: (request: LoadGameOptionsRequest) => Promise<LoadGameOptionsResponse>;
  loadObedience: (request: LoadObedienceRequest) => Promise<LoadObedienceResponse>;
  loadRaidDens: (request: LoadRaidDensRequest) => Promise<LoadRaidDensResponse>;
  loadPokeJobs: (request: LoadPokeJobsRequest) => Promise<LoadPokeJobsResponse>;
  loadYComm: (request: LoadYCommRequest) => Promise<LoadYCommResponse>;
  loadCustomGifts: (request: LoadCustomGiftsRequest) => Promise<LoadCustomGiftsResponse>;
  stageCustomGifts: (request: StageCustomGiftsRequest) => Promise<StageCustomGiftsResponse>;
  loadFixAiFlags: (request: LoadFixAiFlagsRequest) => Promise<LoadFixAiFlagsResponse>;
  stageFixAiFlags: (request: StageFixAiFlagsRequest) => Promise<StageFixAiFlagsResponse>;
  loadTrainerWhiteout: (request: LoadTrainerWhiteoutRequest) => Promise<LoadTrainerWhiteoutResponse>;
  stageBlueberry: (request: StageBlueberryRequest) => Promise<StageBlueberryResponse>;
  stageStarmobiles: (request: StageStarmobilesRequest) => Promise<StageStarmobilesResponse>;
  stageStarBarrage: (request: StageStarBarrageRequest) => Promise<StageStarBarrageResponse>;
  stageTitanSwapper: (request: StageTitanSwapperRequest) => Promise<StageTitanSwapperResponse>;
  stageSummaryStats: (request: StageSummaryStatsRequest) => Promise<StageSummaryStatsResponse>;
  stageMarnieBoosts: (request: StageMarnieBoostsRequest) => Promise<StageMarnieBoostsResponse>;
  stageDynamicGymLeaders: (request: StageDynamicGymLeadersRequest) => Promise<StageDynamicGymLeadersResponse>;
  stagePokemonFollowers: (request: StagePokemonFollowersRequest) => Promise<StagePokemonFollowersResponse>;
  stageWeatherman: (request: StageWeathermanRequest) => Promise<StageWeathermanResponse>;
  stageMoveRestoration: (request: StageMoveRestorationRequest, installedIds?: number[]) => Promise<StageMoveRestorationResponse>;
  stageShakingTrees: (request: StageShakingTreesRequest) => Promise<StageShakingTreesResponse>;
  stageHeldItemChance: (request: StageHeldItemChanceRequest) => Promise<StageHeldItemChanceResponse>;
  stageGameOptions: (request: StageGameOptionsRequest) => Promise<StageGameOptionsResponse>;
  stageObedience: (request: StageObedienceRequest) => Promise<StageObedienceResponse>;
  stageRaidDens: (request: StageRaidDensRequest) => Promise<StageRaidDensResponse>;
  stagePokeJobs: (request: StagePokeJobsRequest) => Promise<StagePokeJobsResponse>;
  stageYComm: (request: StageYCommRequest) => Promise<StageYCommResponse>;
  stageTrainerWhiteout: (request: StageTrainerWhiteoutRequest) => Promise<StageTrainerWhiteoutResponse>;
  loadHabitatCoordinates: (
    request: LoadHabitatCoordinatesRequest,
  ) => Promise<LoadHabitatCoordinatesResponse>;
  stageHabitatCoordinate: (
    request: StageHabitatCoordinateRequest,
  ) => Promise<StageHabitatCoordinateResponse>;
  loadTextWorkflow: (
    request: LoadTextWorkflowRequest,
  ) => Promise<LoadTextWorkflowResponse>;
  loadTrainersWorkflow: (
    request: LoadTrainersWorkflowRequest,
  ) => Promise<LoadTrainersWorkflowResponse>;
  loadTrainerPoolsWorkflow: (
    request: LoadTrainerPoolsWorkflowRequest,
  ) => Promise<LoadTrainerPoolsWorkflowResponse>;
  stageTrainerPoolFixedCountSwap: (
    request: StageTrainerPoolFixedCountSwapRequest,
  ) => Promise<StageTrainerPoolFixedCountSwapResponse>;
  loadFashionCatalogWorkflow: (
    request: LoadFashionCatalogWorkflowRequest,
  ) => Promise<LoadFashionCatalogWorkflowResponse>;
  stageFashionCatalogFieldEdit: (
    request: StageFashionCatalogFieldEditRequest,
  ) => Promise<StageFashionCatalogFieldEditResponse>;
  openProject: (request: OpenProjectRequest) => Promise<OpenProjectResponse>;
  refreshFileGraph: (
    request: RefreshFileGraphRequest,
  ) => Promise<RefreshFileGraphResponse>;
  startEditSession: (
    request: StartEditSessionRequest,
  ) => Promise<StartEditSessionResponse>;
  updateItemField: (
    request: UpdateItemFieldRequest,
  ) => Promise<UpdateItemFieldResponse>;
  updateGiftPokemonField: (
    request: UpdateGiftPokemonFieldRequest,
  ) => Promise<UpdateGiftPokemonFieldResponse>;
  updateTradePokemonField: (
    request: UpdateTradePokemonFieldRequest,
  ) => Promise<UpdateTradePokemonFieldResponse>;
  updateStaticEncounterField: (
    request: UpdateStaticEncounterFieldRequest,
  ) => Promise<UpdateStaticEncounterFieldResponse>;
  updateStaticEncounterFields: (
    request: UpdateStaticEncounterFieldsRequest,
  ) => Promise<UpdateStaticEncounterFieldResponse>;
  updateRentalPokemonField: (
    request: UpdateRentalPokemonFieldRequest,
  ) => Promise<UpdateRentalPokemonFieldResponse>;
  updateDynamaxAdventureField: (
    request: UpdateDynamaxAdventureFieldRequest,
  ) => Promise<UpdateDynamaxAdventureFieldResponse>;
  updateDynamaxAdventureFields: (
    request: UpdateDynamaxAdventureFieldsRequest,
  ) => Promise<UpdateDynamaxAdventureFieldsResponse>;
  updateMoveField: (
    request: UpdateMoveFieldRequest,
  ) => Promise<UpdateMoveFieldResponse>;
  updateRaidBattleSlotField: (
    request: UpdateRaidBattleSlotFieldRequest,
  ) => Promise<UpdateRaidBattleSlotFieldResponse>;
  updateRaidBattleSlotFields: (
    request: UpdateRaidBattleSlotFieldsRequest,
  ) => Promise<UpdateRaidBattleSlotFieldsResponse>;
  updateTeraRaidField: (
    request: UpdateTeraRaidFieldRequest,
  ) => Promise<UpdateTeraRaidFieldResponse>;
  updateTeraRaidFields: (
    request: UpdateTeraRaidFieldsRequest,
  ) => Promise<UpdateTeraRaidFieldsResponse>;
  updateRaidRewardField: (
    request: UpdateRaidRewardFieldRequest,
  ) => Promise<UpdateRaidRewardFieldResponse>;
  updateRaidRewardFields: (
    request: UpdateRaidRewardFieldsRequest,
  ) => Promise<UpdateRaidRewardFieldsResponse>;
  updateRaidBonusRewardField: (
    request: UpdateRaidBonusRewardFieldRequest,
  ) => Promise<UpdateRaidBonusRewardFieldResponse>;
  updateRaidBonusRewardFields: (
    request: UpdateRaidBonusRewardFieldsRequest,
  ) => Promise<UpdateRaidBonusRewardFieldsResponse>;
  updateBehaviorEntryField: (
    request: UpdateBehaviorEntryFieldRequest,
  ) => Promise<UpdateBehaviorEntryFieldResponse>;
  updateBehaviorEntryFields: (
    request: UpdateBehaviorEntryFieldsRequest,
  ) => Promise<UpdateBehaviorEntryFieldsResponse>;
  updateShopInventoryItem: (
    request: UpdateShopInventoryItemRequest,
  ) => Promise<UpdateShopInventoryItemResponse>;
  updateShopInventoryItems: (
    request: UpdateShopInventoryItemsRequest,
  ) => Promise<UpdateShopInventoryItemsResponse>;
  updateTextEntry: (
    request: UpdateTextEntryRequest,
  ) => Promise<UpdateTextEntryResponse>;
  updateTrainerField: (
    request: UpdateTrainerFieldRequest,
  ) => Promise<UpdateTrainerFieldResponse>;
  validateEditSession: (
    request: ValidateEditSessionRequest,
  ) => Promise<ValidateEditSessionResponse>;
  validateProject: (
    request: ValidateProjectRequest,
    onProgress?: (progress: ProjectPathCheckProgress) => void,
  ) => Promise<ValidateProjectResponse>;
} & PlaProjectBridgeApi & RestorationProjectBridgeApi & SvBatchFieldProjectBridgeApi &
  SvCacheProjectBridgeApi &
  ZaCacheProjectBridgeApi &
  GameDumpProjectBridgeApi &
  SwShPlacementProjectBridgeApi &
  PlaCacheProjectBridgeApi &
  SwShCacheProjectBridgeApi &
  WorkspaceDraftProjectBridgeApi &
  ProjectSourceRevisionProjectBridgeApi &
  WorkspacePersonalStateProjectBridgeApi &
  OutputSafetyProjectBridgeApi &
  GameplaySettingsProjectBridgeApi &
  InGameSettingsPackageProjectBridgeApi &
  ChangeSetProjectBridgeApi &
  SemanticExploreProjectBridgeApi &
  BalanceLabProjectBridgeApi &
  GameModuleProjectBridgeApi &
  GuidedDesignProjectBridgeApi &
  SemanticMergeProjectBridgeApi &
  ResearchLabProjectBridgeApi &
  RowClipboardProjectBridgeApi;

const tauriProjectBridgeTransport = (requestJson: string, applyProgress?: Channel<unknown>) => {
  if (!hasTauriRuntime()) {
    return Promise.reject(
      new Error("Project bridge is only available in the desktop app."),
    );
  }

  return invoke<string>("project_bridge", { requestJson, applyProgress });
};

async function tauriProjectBridgeProgressTransport(requestJson: string, onProgress: (progress: unknown) => void) {
  const channel = new Channel<unknown>();
  channel.onmessage = onProgress;
  try {
    return await tauriProjectBridgeTransport(requestJson, channel);
  } finally {
    channel.onmessage = () => {};
  }
}

function validateDynamaxAdventureResponseGame<
  TResponse extends { workflow: { detectedGame: "sword" | "shield" | null } },
>(selectedGame: string | null, response: TResponse) {
  if (
    response.workflow.detectedGame !== null &&
    response.workflow.detectedGame !== selectedGame
  ) {
    throw new Error(
      `Dynamax Adventures response detected ${response.workflow.detectedGame}, but the request selected ${selectedGame}.`,
    );
  }

  return response;
}

// Keep donor preferences local. Only send them while preparing a follower install.
function withFollowerSources<T extends { paths: import('./contracts').ProjectPaths; session: import('./contracts').EditSession | null }>(
  request: T, enabled = getPokemonFollowersPending(request.session) === true,
): T {
  if (!enabled) return request;
  const { donorZa, support } = readRestorationSources('', '');
  return { ...request, paths: { ...request.paths, followerRomFsPath: donorZa.trim() || null,
    pokemonLegendsZASupportFolderPath: support.trim() || null } };
}

export function createProjectBridge(
  transport: ProjectBridgeTransport = tauriProjectBridgeTransport,
): ProjectBridge {
  return {
    applyChangePlan: async (request, onProgress) => {
      if (transport !== tauriProjectBridgeTransport || !onProgress || !hasTauriRuntime()) {
        return sendProjectBridgeRequest(
          transport, kmCommandNames.applyChangePlan, withFollowerSources(request), applyChangePlanResponseSchema,
        );
      }

      return sendProjectBridgeRequest(
        (requestJson) => tauriProjectBridgeProgressTransport(requestJson, (message) => {
          const progress = applyOutputProgressSchema.safeParse(message);
          if (progress.success) onProgress(progress.data);
        }),
        kmCommandNames.applyChangePlan,
        { ...withFollowerSources(request), reportProgress: true },
        applyChangePlanResponseSchema,
      );
    },
    createChangePlan: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.createChangePlan,
        withFollowerSources(request),
        createChangePlanResponseSchema,
      ),
    listWorkflows: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.listWorkflows,
        request,
        listWorkflowsResponseSchema,
      ),
    loadEncountersWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadEncountersWorkflow,
        request,
        loadEncountersWorkflowResponseSchema,
      ),
    loadBagHookWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadBagHookWorkflow,
        request,
        loadBagHookWorkflowResponseSchema,
      ),
    stageBagHookInstall: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageBagHookInstall,
        request,
        stageBagHookInstallResponseSchema,
      ),
    stageBagHookUninstall: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageBagHookUninstall,
        request,
        stageBagHookUninstallResponseSchema,
      ),
    loadCatchCapWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadCatchCapWorkflow,
        request,
        loadCatchCapWorkflowResponseSchema,
      ),
    stageCatchCap: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageCatchCap,
        request,
        stageCatchCapResponseSchema,
      ),
    stageCatchCapUninstall: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageCatchCapUninstall,
        request,
        stageCatchCapUninstallResponseSchema,
      ),
    loadHyperTrainingWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadHyperTrainingWorkflow,
        request,
        loadHyperTrainingWorkflowResponseSchema,
      ),
    stageHyperTraining: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageHyperTraining,
        request,
        stageHyperTrainingResponseSchema,
      ),
    loadShinyRateWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadShinyRateWorkflow,
        request,
        loadShinyRateWorkflowResponseSchema,
      ),
    stageShinyRate: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageShinyRate,
        request,
        stageShinyRateResponseSchema,
      ),
    loadTypeChartWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadTypeChartWorkflow,
        request,
        loadTypeChartWorkflowResponseSchema,
      ),
    stageTypeChart: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageTypeChart,
        request,
        stageTypeChartResponseSchema,
      ),
    stageTypeChartUninstall: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageTypeChartUninstall,
        request,
        stageTypeChartUninstallResponseSchema,
      ),
    loadAngeFightWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadAngeFightWorkflow,
        request,
        loadAngeFightWorkflowResponseSchema,
      ),
    stageAngeFight: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageAngeFight,
        request,
        stageAngeFightResponseSchema,
      ),
    stageAngeFightUninstall: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageAngeFightUninstall,
        request,
        stageAngeFightUninstallResponseSchema,
      ),
    loadFairyGymBoostsWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadFairyGymBoostsWorkflow,
        request,
        loadFairyGymBoostsWorkflowResponseSchema,
      ),
    stageFairyGymBoosts: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageFairyGymBoosts,
        request,
        stageFairyGymBoostsResponseSchema,
      ),
    loadFashionUnlockWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadFashionUnlockWorkflow,
        request,
        loadFashionUnlockWorkflowResponseSchema,
      ),
    stageFashionUnlockInstall: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageFashionUnlockInstall,
        request,
        stageFashionUnlockInstallResponseSchema,
      ),
    stageFashionUnlockUninstall: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageFashionUnlockUninstall,
        request,
        stageFashionUnlockUninstallResponseSchema,
      ),
    loadGymUniformRemovalWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadGymUniformRemovalWorkflow,
        request,
        loadGymUniformRemovalWorkflowResponseSchema,
      ),
    stageGymUniformRemovalInstall: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageGymUniformRemovalInstall,
        request,
        stageGymUniformRemovalInstallResponseSchema,
      ),
    stageGymUniformRemovalUninstall: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageGymUniformRemovalUninstall,
        request,
        stageGymUniformRemovalUninstallResponseSchema,
      ),
    loadHyperspaceBypassWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadHyperspaceBypassWorkflow,
        request,
        loadHyperspaceBypassWorkflowResponseSchema,
      ),
    stageHyperspaceBypassInstall: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageHyperspaceBypassInstall,
        request,
        stageHyperspaceBypassInstallResponseSchema,
      ),
    stageHyperspaceBypassUninstall: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageHyperspaceBypassUninstall,
        request,
        stageHyperspaceBypassUninstallResponseSchema,
      ),
    loadIvScreenWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadIvScreenWorkflow,
        request,
        loadIvScreenWorkflowResponseSchema,
      ),
    stageIvScreenInstall: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageIvScreenInstall,
        request,
        stageIvScreenInstallResponseSchema,
      ),
    stageIvScreenUninstall: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageIvScreenUninstall,
        request,
        stageIvScreenUninstallResponseSchema,
      ),
    loadExeFsPatchWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadExeFsPatchWorkflow,
        request,
        loadExeFsPatchWorkflowResponseSchema,
      ),
    stageExeFsPatch: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageExeFsPatch,
        request,
        stageExeFsPatchResponseSchema,
      ),
    loadFlagworkSaveWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadFlagworkSaveWorkflow,
        request,
        loadFlagworkSaveWorkflowResponseSchema,
      ),
    loadGiftPokemonWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadGiftPokemonWorkflow,
        request,
        loadGiftPokemonWorkflowResponseSchema,
      ),
    loadTradePokemonWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadTradePokemonWorkflow,
        request,
        loadTradePokemonWorkflowResponseSchema,
      ),
    loadStaticEncountersWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadStaticEncountersWorkflow,
        request,
        loadStaticEncountersWorkflowResponseSchema,
      ),
    loadRentalPokemonWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadRentalPokemonWorkflow,
        request,
        loadRentalPokemonWorkflowResponseSchema,
      ),
    loadDynamaxAdventuresWorkflow: async (request) => {
      const validatedRequest =
        loadDynamaxAdventuresWorkflowRequestSchema.parse(request);
      const response = await sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadDynamaxAdventuresWorkflow,
        validatedRequest,
        loadDynamaxAdventuresWorkflowResponseSchema,
      );
      return validateDynamaxAdventureResponseGame(
        validatedRequest.paths.selectedGame,
        response,
      );
    },
    planDynamaxAdventureSeed: async (request) => {
      const validatedRequest =
        planDynamaxAdventureSeedRequestSchema.parse(request);
      return await sendProjectBridgeRequest(
        transport,
        kmCommandNames.planDynamaxAdventureSeed,
        validatedRequest,
        planDynamaxAdventureSeedResponseSchema,
      );
    },
    searchDynamaxAdventureSeed: async (request) => {
      const validatedRequest =
        searchDynamaxAdventureSeedRequestSchema.parse(request);
      return await sendProjectBridgeRequest(
        transport,
        kmCommandNames.searchDynamaxAdventureSeed,
        validatedRequest,
        searchDynamaxAdventureSeedResponseSchema,
      );
    },
    setDynamaxAdventureSaveSeed: async (request) => {
      const validatedRequest =
        setDynamaxAdventureSaveSeedRequestSchema.parse(request);
      return await sendProjectBridgeRequest(
        transport,
        kmCommandNames.setDynamaxAdventureSaveSeed,
        validatedRequest,
        setDynamaxAdventureSaveSeedResponseSchema,
      );
    },
    previewDynamaxAdventureDefaults: async (request) => {
      const validatedRequest =
        previewDynamaxAdventureDefaultsRequestSchema.parse(request);
      return await sendProjectBridgeRequest(
        transport,
        kmCommandNames.previewDynamaxAdventureDefaults,
        validatedRequest,
        previewDynamaxAdventureDefaultsResponseSchema,
      );
    },
    stageDynamaxAdventureRepair: async (request) => {
      const validatedRequest =
        stageDynamaxAdventureRepairRequestSchema.parse(request);
      const response = await sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageDynamaxAdventureRepair,
        validatedRequest,
        stageDynamaxAdventureRepairResponseSchema,
      );
      return validateDynamaxAdventureResponseGame(
        validatedRequest.paths.selectedGame,
        response,
      );
    },
    stageDynamaxAdventureRestore: async (request) => {
      const validatedRequest =
        stageDynamaxAdventureRestoreRequestSchema.parse(request);
      const response = await sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageDynamaxAdventureRestore,
        validatedRequest,
        stageDynamaxAdventureRestoreResponseSchema,
      );
      return validateDynamaxAdventureResponseGame(
        validatedRequest.paths.selectedGame,
        response,
      );
    },
    loadItemsWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadItemsWorkflow,
        request,
        loadItemsWorkflowResponseSchema,
      ),
    loadMovesWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadMovesWorkflow,
        request,
        loadMovesWorkflowResponseSchema,
      ),
    checkPokemonIntegrity: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.checkPokemonIntegrity,
        request,
        checkPokemonIntegrityResponseSchema,
      ),
    loadPokemonWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadPokemonWorkflow,
        request,
        loadPokemonWorkflowResponseSchema,
      ),
    loadPlacementWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadPlacementWorkflow,
        request,
        loadPlacementWorkflowResponseSchema,
      ),
    loadBehaviorWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadBehaviorWorkflow,
        request,
        loadBehaviorWorkflowResponseSchema,
      ),
    loadRaidBattlesWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadRaidBattlesWorkflow,
        request,
        loadRaidBattlesWorkflowResponseSchema,
      ),
    loadTeraRaidsWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadTeraRaidsWorkflow,
        request,
        loadTeraRaidsWorkflowResponseSchema,
      ),
    loadRaidRewardsWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadRaidRewardsWorkflow,
        request,
        loadRaidRewardsWorkflowResponseSchema,
      ),
    loadRaidBonusRewardsWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadRaidBonusRewardsWorkflow,
        request,
        loadRaidBonusRewardsWorkflowResponseSchema,
      ),
    loadRoyalCandyWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadRoyalCandyWorkflow,
        request,
        loadRoyalCandyWorkflowResponseSchema,
      ),
    stageRoyalCandyWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageRoyalCandyWorkflow,
        request,
        stageRoyalCandyWorkflowResponseSchema,
      ),
    loadStartingItemsWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadStartingItemsWorkflow,
        request,
        loadStartingItemsWorkflowResponseSchema,
      ),
    stageStartingItems: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageStartingItems,
        request,
        stageStartingItemsResponseSchema,
      ),
    loadNpcItemGiftWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadNpcItemGiftWorkflow,
        request,
        loadNpcItemGiftWorkflowResponseSchema,
      ),
    stageNpcItemGift: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageNpcItemGift,
        request,
        stageNpcItemGiftResponseSchema,
      ),
    loadBattleCafeRewardsWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadBattleCafeRewardsWorkflow,
        request,
        loadBattleCafeRewardsWorkflowResponseSchema,
      ),
    stageBattleCafeRewardRows: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageBattleCafeRewardRows,
        request,
        stageBattleCafeRewardRowsResponseSchema,
      ),
    loadSpreadsheetImportWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadSpreadsheetImportWorkflow,
        request,
        loadSpreadsheetImportWorkflowResponseSchema,
      ),
    previewSpreadsheetImport: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.previewSpreadsheetImport,
        request,
        previewSpreadsheetImportResponseSchema,
      ),
    loadModMergerWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadModMergerWorkflow,
        request,
        loadModMergerWorkflowResponseSchema,
      ),
    stageModMerge: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageModMerge,
        request,
        stageModMergeResponseSchema,
      ),
    applyModMerge: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.applyModMerge,
        request,
        applyModMergeResponseSchema,
      ),
    loadSvModMergerWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadSvModMergerWorkflow,
        request,
        loadSvModMergerWorkflowResponseSchema,
      ),
    stageSvModMerge: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageSvModMerge,
        request,
        stageSvModMergeResponseSchema,
      ),
    applySvModMerge: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.applySvModMerge,
        request,
        applySvModMergeResponseSchema,
      ),
    loadZaModMergerWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadZaModMergerWorkflow,
        request,
        loadZaModMergerWorkflowResponseSchema,
      ),
    stageZaModMerge: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageZaModMerge,
        request,
        stageZaModMergeResponseSchema,
      ),
    applyZaModMerge: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.applyZaModMerge,
        request,
        applyZaModMergeResponseSchema,
      ),
    loadFpsPatch: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadFpsPatch,
        request,
        loadFpsPatchResponseSchema,
      ),
    applyFpsPatch: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.applyFpsPatch,
        request,
        applyFpsPatchResponseSchema,
      ),
    restoreFpsPatch: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.restoreFpsPatch,
        request,
        restoreFpsPatchResponseSchema,
      ),
    loadTrainerDynamax: (request) => sendProjectBridgeRequest(transport, kmCommandNames.loadTrainerDynamax, request, loadTrainerDynamaxResponseSchema),
    reviewTrainerDynamax: (request) => sendProjectBridgeRequest(transport, kmCommandNames.reviewTrainerDynamax, request, reviewTrainerDynamaxResponseSchema),
    applyTrainerDynamax: (request) => sendProjectBridgeRequest(transport, kmCommandNames.applyTrainerDynamax, request, applyTrainerDynamaxResponseSchema),
    loadProfanityFilter: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadProfanityFilter,
        request,
        loadProfanityFilterResponseSchema,
      ),
    applyProfanityFilter: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.applyProfanityFilter,
        request,
        applyProfanityFilterResponseSchema,
      ),
    restoreProfanityFilter: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.restoreProfanityFilter,
        request,
        restoreProfanityFilterResponseSchema,
      ),
    importRandomizerSeed: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.importRandomizerSeed,
        request,
        importRandomizerSeedResponseSchema,
      ),
    applyRandomizer: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.applyRandomizer,
        request,
        applyRandomizerResponseSchema,
      ),
    restoreRandomizer: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.restoreRandomizer,
        request,
        restoreRandomizerResponseSchema,
      ),
    loadShopsWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadShopsWorkflow,
        request,
        loadShopsWorkflowResponseSchema,
      ),
    loadTmMachineControls: (request) => {
      const validatedRequest =
        loadTmMachineControlsRequestSchema.parse(request);
      return sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadTmMachineControls,
        validatedRequest,
        loadTmMachineControlsResponseSchema,
      );
    },
    stageTmRecipeAvailability: (request) => {
      const validatedRequest =
        stageTmRecipeAvailabilityRequestSchema.parse(request);
      return sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageTmRecipeAvailability,
        validatedRequest,
        stageTmRecipeAvailabilityResponseSchema,
      );
    },
    stageTmMaterialVisibility: (request) => {
      const validatedRequest =
        stageTmMaterialVisibilityRequestSchema.parse(request);
      return sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageTmMaterialVisibility,
        validatedRequest,
        stageTmMaterialVisibilityResponseSchema,
      );
    },
    loadBlueberry: (request) => sendProjectBridgeRequest(transport, kmCommandNames.loadBlueberry,
      loadBlueberryRequestSchema.parse(request), loadBlueberryResponseSchema),
    loadStarmobiles: (request) => sendProjectBridgeRequest(transport, kmCommandNames.loadStarmobiles,
      loadStarmobilesRequestSchema.parse(request), loadStarmobilesResponseSchema),
    loadStarBarrage: (request) => sendProjectBridgeRequest(transport, kmCommandNames.loadStarBarrage,
      loadStarBarrageRequestSchema.parse(request), loadStarBarrageResponseSchema),
    loadTitanSwapper: (request) => sendProjectBridgeRequest(transport, kmCommandNames.loadTitanSwapper,
      loadTitanSwapperRequestSchema.parse(request), loadTitanSwapperResponseSchema),
    loadMainMission20: (request) => sendProjectBridgeRequest(transport, kmCommandNames.loadMainMission20,
      loadMainMission20RequestSchema.parse(request), loadMainMission20ResponseSchema),
    stageMainMission20: (request) => sendProjectBridgeRequest(transport, kmCommandNames.stageMainMission20,
      stageMainMission20RequestSchema.parse(request), stageMainMission20ResponseSchema),
    loadSideMission70: (request) => sendProjectBridgeRequest(transport, kmCommandNames.loadSideMission70,
      loadSideMission70RequestSchema.parse(request), loadSideMission70ResponseSchema),
    stageSideMission70: (request) => sendProjectBridgeRequest(transport, kmCommandNames.stageSideMission70,
      stageSideMission70RequestSchema.parse(request), stageSideMission70ResponseSchema),
    loadMissionPokemon: (request) => sendProjectBridgeRequest(transport, kmCommandNames.loadMissionPokemon,
      loadMissionPokemonRequestSchema.parse(request), loadMissionPokemonResponseSchema),
    stageMissionPokemon: (request) => sendProjectBridgeRequest(transport, kmCommandNames.stageMissionPokemon,
      stageMissionPokemonRequestSchema.parse(request), stageMissionPokemonResponseSchema),
    loadTitleCard: (request) => sendProjectBridgeRequest(transport, kmCommandNames.loadTitleCard,
      loadTitleCardRequestSchema.parse(request), loadTitleCardResponseSchema),
    stageTitleCard: (request) => sendProjectBridgeRequest(transport, kmCommandNames.stageTitleCard,
      stageTitleCardRequestSchema.parse(request), stageTitleCardResponseSchema),
    loadSummaryStats: (request) => sendProjectBridgeRequest(transport, kmCommandNames.loadSummaryStats,
      loadSummaryStatsRequestSchema.parse(request), loadSummaryStatsResponseSchema),
    loadMarnieBoosts: (request) => sendProjectBridgeRequest(transport, kmCommandNames.loadMarnieBoosts,
      loadMarnieBoostsRequestSchema.parse(request), loadMarnieBoostsResponseSchema),
    loadDynamicGymLeaders: (request) => sendProjectBridgeRequest(transport, kmCommandNames.loadDynamicGymLeaders,
      loadDynamicGymLeadersRequestSchema.parse(request), loadDynamicGymLeadersResponseSchema),
    loadPokemonFollowers: (request) => sendProjectBridgeRequest(transport, kmCommandNames.loadPokemonFollowers,
      loadPokemonFollowersRequestSchema.parse(request), loadPokemonFollowersResponseSchema),
    loadWeatherman: (request) => sendProjectBridgeRequest(transport, kmCommandNames.loadWeatherman,
      loadWeathermanRequestSchema.parse(request), loadWeathermanResponseSchema),
    loadMoveRestoration: (request) => sendProjectBridgeRequest(transport, kmCommandNames.loadMoveRestoration,
      loadMoveRestorationRequestSchema.parse(request), loadMoveRestorationResponseSchema),
    loadShakingTrees: (request) => sendProjectBridgeRequest(transport, kmCommandNames.loadShakingTrees,
      loadShakingTreesRequestSchema.parse(request), loadShakingTreesResponseSchema),
    loadHeldItemChance: (request) => sendProjectBridgeRequest(transport, kmCommandNames.loadHeldItemChance,
      loadHeldItemChanceRequestSchema.parse(request), loadHeldItemChanceResponseSchema),
    loadGameOptions: (request) => sendProjectBridgeRequest(transport, kmCommandNames.loadGameOptions,
      loadGameOptionsRequestSchema.parse(request), loadGameOptionsResponseSchema),
    loadObedience: (request) => sendProjectBridgeRequest(transport, kmCommandNames.loadObedience,
      loadObedienceRequestSchema.parse(request), loadObedienceResponseSchema),
    loadRaidDens: (request) => sendProjectBridgeRequest(transport, kmCommandNames.loadRaidDens,
      loadRaidDensRequestSchema.parse(request), loadRaidDensResponseSchema),
    loadPokeJobs: (request) => sendProjectBridgeRequest(transport, kmCommandNames.loadPokeJobs,
      loadPokeJobsRequestSchema.parse(request), loadPokeJobsResponseSchema),
    loadYComm: (request) => sendProjectBridgeRequest(transport, kmCommandNames.loadYComm,
      loadYCommRequestSchema.parse(request), loadYCommResponseSchema),
    loadCustomGifts: (request) => sendProjectBridgeRequest(transport, kmCommandNames.loadCustomGifts,
      loadCustomGiftsRequestSchema.parse(request), loadCustomGiftsResponseSchema),
    stageCustomGifts: (request) => sendProjectBridgeRequest(transport, kmCommandNames.stageCustomGifts,
      stageCustomGiftsRequestSchema.parse(request), stageCustomGiftsResponseSchema),
    loadFixAiFlags: (request) => sendProjectBridgeRequest(transport, kmCommandNames.loadFixAiFlags,
      loadFixAiFlagsRequestSchema.parse(request), loadFixAiFlagsResponseSchema),
    stageFixAiFlags: (request) => sendProjectBridgeRequest(transport, kmCommandNames.stageFixAiFlags,
      stageFixAiFlagsRequestSchema.parse(request), stageFixAiFlagsResponseSchema),
    loadTrainerWhiteout: (request) => sendProjectBridgeRequest(transport, kmCommandNames.loadTrainerWhiteout,
      loadTrainerWhiteoutRequestSchema.parse(request), loadTrainerWhiteoutResponseSchema),
    stageBlueberry: (request) => sendProjectBridgeRequest(transport, kmCommandNames.stageBlueberry,
      stageBlueberryRequestSchema.parse(request), stageBlueberryResponseSchema),
    stageStarmobiles: (request) => sendProjectBridgeRequest(transport, kmCommandNames.stageStarmobiles,
      stageStarmobilesRequestSchema.parse(request), stageStarmobilesResponseSchema),
    stageStarBarrage: (request) => sendProjectBridgeRequest(transport, kmCommandNames.stageStarBarrage,
      stageStarBarrageRequestSchema.parse(request), stageStarBarrageResponseSchema),
    stageTitanSwapper: (request) => sendProjectBridgeRequest(transport, kmCommandNames.stageTitanSwapper,
      stageTitanSwapperRequestSchema.parse(request), stageTitanSwapperResponseSchema),
    stageSummaryStats: (request) => sendProjectBridgeRequest(transport, kmCommandNames.stageSummaryStats,
      stageSummaryStatsRequestSchema.parse(request), stageSummaryStatsResponseSchema),
    stageMarnieBoosts: (request) => sendProjectBridgeRequest(transport, kmCommandNames.stageMarnieBoosts,
      stageMarnieBoostsRequestSchema.parse(request), stageMarnieBoostsResponseSchema),
    stageDynamicGymLeaders: (request) => sendProjectBridgeRequest(transport, kmCommandNames.stageDynamicGymLeaders,
      stageDynamicGymLeadersRequestSchema.parse(request), stageDynamicGymLeadersResponseSchema),
    stagePokemonFollowers: (request) => sendProjectBridgeRequest(transport, kmCommandNames.stagePokemonFollowers,
      stagePokemonFollowersRequestSchema.parse(withFollowerSources(request, request.enabled)), stagePokemonFollowersResponseSchema),
    stageWeatherman: (request) => sendProjectBridgeRequest(transport, kmCommandNames.stageWeatherman,
      stageWeathermanRequestSchema.parse(request), stageWeathermanResponseSchema),
    stageMoveRestoration: (request, installedIds) => sendProjectBridgeRequest(transport, kmCommandNames.stageMoveRestoration,
      stageMoveRestorationRequestSchema.parse(request), stageMoveRestorationResponseSchema, { ...request, installedIds }),
    stageShakingTrees: (request) => sendProjectBridgeRequest(transport, kmCommandNames.stageShakingTrees,
      stageShakingTreesRequestSchema.parse(request), stageShakingTreesResponseSchema),
    stageHeldItemChance: (request) => sendProjectBridgeRequest(transport, kmCommandNames.stageHeldItemChance,
      stageHeldItemChanceRequestSchema.parse(request), stageHeldItemChanceResponseSchema),
    stageGameOptions: (request) => sendProjectBridgeRequest(transport, kmCommandNames.stageGameOptions,
      stageGameOptionsRequestSchema.parse(request), stageGameOptionsResponseSchema),
    stageObedience: (request) => sendProjectBridgeRequest(transport, kmCommandNames.stageObedience,
      stageObedienceRequestSchema.parse(request), stageObedienceResponseSchema),
    stageRaidDens: (request) => sendProjectBridgeRequest(transport, kmCommandNames.stageRaidDens,
      stageRaidDensRequestSchema.parse(request), stageRaidDensResponseSchema),
    stagePokeJobs: (request) => sendProjectBridgeRequest(transport, kmCommandNames.stagePokeJobs,
      stagePokeJobsRequestSchema.parse(request), stagePokeJobsResponseSchema),
    stageYComm: (request) => sendProjectBridgeRequest(transport, kmCommandNames.stageYComm,
      stageYCommRequestSchema.parse(request), stageYCommResponseSchema),
    stageTrainerWhiteout: (request) => sendProjectBridgeRequest(transport, kmCommandNames.stageTrainerWhiteout,
      stageTrainerWhiteoutRequestSchema.parse(request), stageTrainerWhiteoutResponseSchema),
    loadHabitatCoordinates: (request) => {
      const validatedRequest =
        loadHabitatCoordinatesRequestSchema.parse(request);
      return sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadHabitatCoordinates,
        validatedRequest,
        loadHabitatCoordinatesResponseSchema,
      );
    },
    stageHabitatCoordinate: (request) => {
      const validatedRequest =
        stageHabitatCoordinateRequestSchema.parse(request);
      return sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageHabitatCoordinate,
        validatedRequest,
        stageHabitatCoordinateResponseSchema,
      );
    },
    loadTextWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadTextWorkflow,
        request,
        loadTextWorkflowResponseSchema,
      ),
    loadTrainersWorkflow: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadTrainersWorkflow,
        request,
        loadTrainersWorkflowResponseSchema,
      ),
    loadTrainerPoolsWorkflow: (request) => {
      const validatedRequest =
        loadTrainerPoolsWorkflowRequestSchema.parse(request);
      return sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadTrainerPoolsWorkflow,
        validatedRequest,
        loadTrainerPoolsWorkflowResponseSchema,
      );
    },
    stageTrainerPoolFixedCountSwap: (request) => {
      const validatedRequest =
        stageTrainerPoolFixedCountSwapRequestSchema.parse(request);
      return sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageTrainerPoolFixedCountSwap,
        validatedRequest,
        stageTrainerPoolFixedCountSwapResponseSchema,
      );
    },
    loadFashionCatalogWorkflow: (request) => {
      const validatedRequest =
        loadFashionCatalogWorkflowRequestSchema.parse(request);
      return sendProjectBridgeRequest(
        transport,
        kmCommandNames.loadFashionCatalogWorkflow,
        validatedRequest,
        loadFashionCatalogWorkflowResponseSchema,
      );
    },
    stageFashionCatalogFieldEdit: (request) => {
      const validatedRequest =
        stageFashionCatalogFieldEditRequestSchema.parse(request);
      return sendProjectBridgeRequest(
        transport,
        kmCommandNames.stageFashionCatalogFieldEdit,
        validatedRequest,
        stageFashionCatalogFieldEditResponseSchema,
      );
    },
    openProject: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.openProject,
        request,
        openProjectResponseSchema,
      ),
    refreshFileGraph: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.refreshFileGraph,
        request,
        refreshFileGraphResponseSchema,
      ),
    startEditSession: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.startEditSession,
        request,
        startEditSessionResponseSchema,
      ),
    updateItemField: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.updateItemField,
        request,
        updateItemFieldResponseSchema,
      ),
    updateGiftPokemonField: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.updateGiftPokemonField,
        request,
        updateGiftPokemonFieldResponseSchema,
      ),
    updateTradePokemonField: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.updateTradePokemonField,
        request,
        updateTradePokemonFieldResponseSchema,
      ),
    updateStaticEncounterField: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.updateStaticEncounterField,
        request,
        updateStaticEncounterFieldResponseSchema,
      ),
    updateStaticEncounterFields: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.updateStaticEncounterFields,
        request,
        updateStaticEncounterFieldResponseSchema,
      ),
    updateRentalPokemonField: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.updateRentalPokemonField,
        request,
        updateRentalPokemonFieldResponseSchema,
      ),
    updateDynamaxAdventureField: async (request) => {
      const validatedRequest =
        updateDynamaxAdventureFieldRequestSchema.parse(request);
      const response = await sendProjectBridgeRequest(
        transport,
        kmCommandNames.updateDynamaxAdventureField,
        validatedRequest,
        updateDynamaxAdventureFieldResponseSchema,
      );
      return validateDynamaxAdventureResponseGame(
        validatedRequest.paths.selectedGame,
        response,
      );
    },
    updateDynamaxAdventureFields: async (request) => {
      const validatedRequest =
        updateDynamaxAdventureFieldsRequestSchema.parse(request);
      const response = await sendProjectBridgeRequest(
        transport,
        kmCommandNames.updateDynamaxAdventureFields,
        validatedRequest,
        updateDynamaxAdventureFieldsResponseSchema,
      );
      return validateDynamaxAdventureResponseGame(
        validatedRequest.paths.selectedGame,
        response,
      );
    },
    updateMoveField: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.updateMoveField,
        request,
        updateMoveFieldResponseSchema,
      ),
    updatePokemonField: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.updatePokemonField,
        request,
        updatePokemonFieldResponseSchema,
      ),
    updatePokemonLearnset: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.updatePokemonLearnset,
        request,
        updatePokemonLearnsetResponseSchema,
      ),
    updatePokemonEvolution: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.updatePokemonEvolution,
        request,
        updatePokemonEvolutionResponseSchema,
      ),
    movePokemonDexPlacement: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.movePokemonDexPlacement,
        request,
        movePokemonDexPlacementResponseSchema,
      ),
    resizePokemonDex: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.resizePokemonDex,
        request,
        resizePokemonDexResponseSchema,
      ),
    stagePokemonDexVanilla: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stagePokemonDexVanilla,
        request,
        stagePokemonDexVanillaResponseSchema,
      ),
    stagePokemonDexMegaSync: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.stagePokemonDexMegaSync,
        request,
        stagePokemonDexMegaSyncResponseSchema,
      ),
    swapPokemonDexPlacement: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.swapPokemonDexPlacement,
        request,
        swapPokemonDexPlacementResponseSchema,
      ),
    updateRaidBattleSlotField: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.updateRaidBattleSlotField,
        request,
        updateRaidBattleSlotFieldResponseSchema,
      ),
    updateRaidBattleSlotFields: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.updateRaidBattleSlotFields,
        request,
        updateRaidBattleSlotFieldsResponseSchema,
      ),
    updateTeraRaidField: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.updateTeraRaidField,
        request,
        updateTeraRaidFieldResponseSchema,
      ),
    updateTeraRaidFields: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.updateTeraRaidFields,
        request,
        updateTeraRaidFieldsResponseSchema,
      ),
    updateRaidRewardField: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.updateRaidRewardField,
        request,
        updateRaidRewardFieldResponseSchema,
      ),
    updateRaidRewardFields: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.updateRaidRewardFields,
        request,
        updateRaidRewardFieldsResponseSchema,
      ),
    updateRaidBonusRewardField: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.updateRaidBonusRewardField,
        request,
        updateRaidBonusRewardFieldResponseSchema,
      ),
    updateRaidBonusRewardFields: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.updateRaidBonusRewardFields,
        request,
        updateRaidBonusRewardFieldsResponseSchema,
      ),
    updateBehaviorEntryField: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.updateBehaviorEntryField,
        request,
        updateBehaviorEntryFieldResponseSchema,
      ),
    updateBehaviorEntryFields: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.updateBehaviorEntryFields,
        request,
        updateBehaviorEntryFieldsResponseSchema,
      ),
    updateShopInventoryItem: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.updateShopInventoryItem,
        request,
        updateShopInventoryItemResponseSchema,
      ),
    updateShopInventoryItems: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.updateShopInventoryItems,
        request,
        updateShopInventoryItemsResponseSchema,
      ),
    updateTextEntry: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.updateTextEntry,
        request,
        updateTextEntryResponseSchema,
      ),
    updateTrainerField: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.updateTrainerField,
        request,
        updateTrainerFieldResponseSchema,
      ),
    ...createGameDumpProjectBridgeApi(transport),
    ...createPlaProjectBridge(transport),
    ...createSvBatchFieldProjectBridgeApi(transport),
    ...createSvCacheProjectBridgeApi(transport),
    ...createZaCacheProjectBridgeApi(transport),
    ...createPlaCacheProjectBridgeApi(transport),
    ...createSwShCacheProjectBridgeApi(transport),
    ...createRestorationProjectBridge(transport, transport === tauriProjectBridgeTransport && hasTauriRuntime()
      ? tauriProjectBridgeProgressTransport : undefined),
    ...createSwShPlacementProjectBridgeApi(transport),
    ...createWorkspaceDraftProjectBridgeApi(transport),
    ...createProjectSourceRevisionProjectBridgeApi(transport),
    ...createWorkspacePersonalStateProjectBridgeApi(transport),
    ...createOutputSafetyProjectBridgeApi(transport),
    ...createGameplaySettingsProjectBridgeApi(transport),
    ...createInGameSettingsPackageProjectBridgeApi(transport),
    ...createChangeSetProjectBridgeApi(transport),
    ...createSemanticExploreProjectBridgeApi(transport),
    ...createBalanceLabProjectBridgeApi(transport),
    ...createGameModuleProjectBridgeApi(transport),
    ...createGuidedDesignProjectBridgeApi(transport),
    ...createSemanticMergeProjectBridgeApi(transport),
    ...createResearchLabProjectBridgeApi(transport),
    ...createRowClipboardProjectBridgeApi(transport),
    validateEditSession: (request) =>
      sendProjectBridgeRequest(
        transport,
        kmCommandNames.validateEditSession,
        withFollowerSources(request),
        validateEditSessionResponseSchema,
      ),
    validateProject: (request, onProgress) => {
      const shouldStream = transport === tauriProjectBridgeTransport && onProgress && hasTauriRuntime();
      return sendProjectBridgeRequest(
        shouldStream ? (requestJson) => tauriProjectBridgeProgressTransport(requestJson, (message) => {
          const progress = projectPathCheckProgressSchema.safeParse(message);
          if (progress.success) onProgress(progress.data);
        }) : transport,
        kmCommandNames.validateProject,
        shouldStream ? { ...request, reportProgress: true } : request,
        validateProjectResponseSchema,
      );
    },
  };
}

export const projectBridge = createProjectBridge();

function hasTauriRuntime() {
  return typeof window !== "undefined" && "__TAURI_INTERNALS__" in window;
}
