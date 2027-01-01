/* SPDX-License-Identifier: GPL-3.0-only */
import { mergeBehaviorWorkflow, mergePlacementWorkflow, mergePokemonWorkflow, mergeItemsWorkflow, mergeMovesWorkflow, mergeEncountersWorkflow, mergeRaidBattlesWorkflow, mergeTeraRaidsWorkflow } from './partialWorkflow';
import { create } from 'zustand';
import { mergeGiftWorkflow, mergeTradeWorkflow, mergeRentalWorkflow, mergeStaticEncounterWorkflow } from './partialWorkflow';
import {
  type ApiDiagnostic,
  type ApplyResult,
  type BagHookWorkflow,
  type BehaviorWorkflow,
  type CatchCapWorkflow,
  type ChangePlan,
  type DynamaxAdventuresWorkflow,
  type EditSession,
  type EncounterTableRecord,
  type EncountersWorkflow,
  type ExeFsPatchWorkflow,
  type FlagworkSaveWorkflow,
  type GiftPokemonWorkflow,
  type HyperTrainingWorkflow,
  type ItemsWorkflow,
  type IvScreenWorkflow,
  type MovesWorkflow,
  type PlacementWorkflow,
  type PokemonWorkflow,
  type ProjectGame,
  type ProjectFileGraph,
  type ProjectHealth,
  type RaidBattlesWorkflow,
  type RaidRewardsWorkflow,
  type RentalPokemonWorkflow,
  type RoyalCandyWorkflow,
  type SpreadsheetImportPreview,
  type SpreadsheetImportWorkflow,
  type StartingItemsWorkflow,
  type StaticEncountersWorkflow,
  type ShopsWorkflow,
  type TeraRaidsWorkflow,
  type TextWorkflow,
  type TypeChartWorkflow,
  type TradePokemonWorkflow,
  type TrainersWorkflow,
  type WorkflowSummary
} from './bridge/contracts';
import { type AngeFightWorkflow } from './bridge/angeFightContracts';
import { type BattleCafeRewardsWorkflow } from './bridge/battleCafeRewardsContracts';
import { type FashionUnlockWorkflow } from './bridge/fashionUnlockContracts';
import { type FashionCatalogWorkflow } from './bridge/fashionCatalogContracts';
import { type GymUniformRemovalWorkflow } from './bridge/gymUniformRemovalContracts';
import { type BlueberryWorkflow } from './bridge/blueberryContracts';
import { type StarmobilesWorkflow } from './bridge/starmobilesContracts';
import { type StarBarrageWorkflow } from './bridge/starBarrageContracts';
import type { MainMission20Workflow } from './bridge/mainMission20Contracts';
import type { SideMission70Workflow } from './bridge/sideMission70Contracts';
import type { MissionPokemonWorkflow } from './bridge/missionPokemonContracts';
import type { TitleCardWorkflow } from './bridge/titleCardContracts';
import { type TitanSwapperWorkflow } from './bridge/titanSwapperContracts';
import { type SummaryStatsWorkflow } from './bridge/summaryStatsContracts';
import { type MarnieBoostsWorkflow } from './bridge/marnieBoostsContracts';
import { type DynamicGymLeadersWorkflow } from './bridge/dynamicGymLeadersContracts';
import { type PokemonFollowersWorkflow } from './bridge/pokemonFollowersContracts';
import { type WeathermanWorkflow } from './bridge/weathermanContracts';
import { type MoveRestorationWorkflow } from './bridge/moveRestorationContracts';
import type { RestorationWorkflow } from './bridge/restorationContracts';
import { type ShakingTreesWorkflow } from './bridge/shakingTreesContracts';
import { type HeldItemChanceWorkflow } from './bridge/heldItemChanceContracts';
import { type GameOptionsWorkflow } from './bridge/gameOptionsContracts';
import { type ObedienceWorkflow } from './bridge/obedienceContracts';
import { type RaidDensWorkflow } from './bridge/raidDensContracts';
import { type PokeJobsWorkflow } from './bridge/pokeJobsContracts';
import { type YCommWorkflow } from './bridge/yCommContracts';
import type { CustomGiftWorkflow } from './bridge/customGiftContracts';
import { type FixAiFlagsWorkflow } from './bridge/fixAiFlagsContracts';
import { type TrainerWhiteoutWorkflow } from './bridge/trainerWhiteoutContracts';
import { type HabitatCoordinatesWorkflow } from './bridge/habitatCoordinatesContracts';
import { type FairyGymBoostsWorkflow } from './bridge/fairyGymBoostsContracts';
import { type HyperspaceBypassWorkflow } from './bridge/hyperspaceBypassContracts';
import { type NpcItemGiftWorkflow } from './bridge/npcItemGiftContracts';
import { type ShinyRateWorkflow } from './bridge/shinyRateContracts';
import { type TmMachineControlsWorkflow } from './bridge/tmMachineControlsContracts';
import { type TrainerPoolsWorkflow } from './bridge/trainerPoolsContracts';
import { createLoadedWorkflowEvictionState } from './workflowRetention';
import type { WorkbenchSection } from './workbench/workbenchSections';
export type { WorkbenchSection } from './workbench/workbenchSections';
export type TrainerCategoryId =
  | 'all'
  | 'named'
  | 'hyperspace'
  | 'infinite'
  | 'main-missions'
  | 'side-missions'
  | 'generated';
export type ProjectPathDraft = {
  baseExeFsPath: string;
  baseRomFsPath: string;
  outputRootPath: string;
  pokemonLegendsZASupportFolderPath: string;
  pokemonLegendsArceusSupportFolderPath: string;
  saveFilePath: string;
  scarletVioletSupportFolderPath: string;
  selectedGame: ProjectGame | null;
};
export type ProjectPathFieldName = Exclude<keyof ProjectPathDraft, 'selectedGame'>;
type ProjectPathDraftValues = Pick<ProjectPathDraft, ProjectPathFieldName>;
type ValidatedProjectPathCache = Partial<Record<ProjectGame, ProjectPathDraftValues>>;
const projectPathDraftStorageKey = 'km-editor.project-path-draft.v1';
const validatedProjectPathCacheStorageKey = 'km-editor.validated-project-path-cache.v1';
const showUnusedItemsStorageKey = 'km-editor.items.show-unused.v1';

function loadShowUnusedItems(): boolean {
  try {
    return window.localStorage.getItem(showUnusedItemsStorageKey) === 'true';
  } catch {
    return false;
  }
}

const maximumLegacyProjectPathStorageCharacters = 256 * 1024;
export type OpenProjectState = {
  fileGraph?: ProjectFileGraph;
  health: ProjectHealth;
  projectId: string;
};
type WorkbenchState = {
  activeSection: WorkbenchSection;
  applyResult: ApplyResult | null;
  changePlan: ChangePlan | null;
  draftPaths: ProjectPathDraft;
  editSession: EditSession | null;
  editValidationDiagnostics: ApiDiagnostic[];
  bagHookWorkflow: BagHookWorkflow | null;
  encounterSearchText: string;
  encountersWorkflow: EncountersWorkflow | null;
  catchCapWorkflow: CatchCapWorkflow | null;
  hyperTrainingWorkflow: HyperTrainingWorkflow | null;
  shinyRateWorkflow: ShinyRateWorkflow | null;
  typeChartWorkflow: TypeChartWorkflow | null;
  angeFightWorkflow: AngeFightWorkflow | null;
  fairyGymBoostsWorkflow: FairyGymBoostsWorkflow | null;
  fashionUnlockWorkflow: FashionUnlockWorkflow | null; gymUniformRemovalWorkflow: GymUniformRemovalWorkflow | null; hyperspaceBypassWorkflow: HyperspaceBypassWorkflow | null; ivScreenWorkflow: IvScreenWorkflow | null;
  fashionCatalogWorkflow: FashionCatalogWorkflow | null;
  exeFsPatchSearchText: string;
  exeFsPatchWorkflow: ExeFsPatchWorkflow | null;
  flagworkSaveSearchText: string;
  flagworkSaveWorkflow: FlagworkSaveWorkflow | null;
  giftPokemonSearchText: string;
  giftPokemonWorkflow: GiftPokemonWorkflow | null;
  tradePokemonSearchText: string; tradePokemonWorkflow: TradePokemonWorkflow | null;
  staticEncounterSearchText: string;
  staticEncountersWorkflow: StaticEncountersWorkflow | null;
  rentalPokemonSearchText: string;
  rentalPokemonWorkflow: RentalPokemonWorkflow | null;
  dynamaxAdventureSearchText: string;
  dynamaxAdventuresWorkflow: DynamaxAdventuresWorkflow | null;
  itemSearchText: string;
  showUnusedItems: boolean;
  itemsWorkflow: ItemsWorkflow | null;
  movesSearchText: string;
  movesWorkflow: MovesWorkflow | null;
  openProject: OpenProjectState | null;
  behaviorSearchText: string;
  behaviorWorkflow: BehaviorWorkflow | null;
  placementSearchText: string;
  placementWorkflow: PlacementWorkflow | null;
  pokemonSearchText: string;
  pokemonWorkflow: PokemonWorkflow | null;
  projectHealth: ProjectHealth | null;
  projectStatus: 'idle' | 'validating' | 'opening' | 'open';
  teraRaidSearchText: string;
  teraRaidsWorkflow: TeraRaidsWorkflow | null;
  raidBattleSearchText: string;
  raidBattlesWorkflow: RaidBattlesWorkflow | null;
  raidRewardSearchText: string;
  raidRewardsWorkflow: RaidRewardsWorkflow | null;
  raidBonusRewardSearchText: string;
  raidBonusRewardsWorkflow: RaidRewardsWorkflow | null;
  royalCandySearchText: string;
  royalCandyWorkflow: RoyalCandyWorkflow | null;
  startingItemsWorkflow: StartingItemsWorkflow | null; npcItemGiftWorkflow: NpcItemGiftWorkflow | null;
  battleCafeRewardsWorkflow: BattleCafeRewardsWorkflow | null;
  spreadsheetImportPreview: SpreadsheetImportPreview | null;
  spreadsheetImportSearchText: string;
  spreadsheetImportSourcePath: string;
  spreadsheetImportWorkflow: SpreadsheetImportWorkflow | null;
  selectedRaidRewardTableId: string | null;
  selectedRaidBonusRewardTableId: string | null;
  selectedBehaviorEntryId: string | null;
  selectedPlacementObjectId: string | null;
  selectedFlagId: string | null;
  selectedSaveBlockId: string | null;
  selectedBagHookSlot: number | null;
  selectedExeFsCheckId: string | null;
  selectedExeFsPatchId: string | null;
  selectedCatchCapBadgeCount: number | null;
  selectedGiftPokemonIndex: number | null;
  selectedTradePokemonIndex: number | null;
  selectedStaticEncounterIndex: number | null;
  selectedRentalPokemonIndex: number | null;
  selectedDynamaxAdventureEntryIndex: number | null;
  selectedRoyalCandyCheckId: string | null;
  selectedRoyalCandyWorkflowId: string | null;
  selectedStartingItemSlot: number | null;
  selectedSpreadsheetImportProfileId: string | null;
  selectedItemId: number | null;
  selectedMoveId: number | null;
  selectedPokemonEvolutionSlot: number | null;
  selectedPokemonPersonalId: number | null;
  selectedEncounterTableId: string | null;
  selectedEncounterSlot: number | null;
  selectedTeraRaidRecordId: string | null;
  selectedRaidBattleTableId: string | null;
  selectedShopId: string | null;
  selectedTextKey: string | null;
  selectedTrainerId: number | null;
  selectedTrainerPartySlot: number | null;
  shopSearchText: string;
  shopsWorkflow: ShopsWorkflow | null;
  tmMachineControlsWorkflow: TmMachineControlsWorkflow | null;
  habitatCoordinatesWorkflow: HabitatCoordinatesWorkflow | null;
  bbqRewardsWorkflow: BlueberryWorkflow | null;
  supportBoardWorkflow: BlueberryWorkflow | null;
  snacksworthWorkflow: BlueberryWorkflow | null;
  starmobilesWorkflow: StarmobilesWorkflow | null;
  starBarrageWorkflow: StarBarrageWorkflow | null;
  titanSwapperWorkflow: TitanSwapperWorkflow | null;
  mainMission20Workflow: MainMission20Workflow | null;
  sideMission70Workflow: SideMission70Workflow | null;
  mainMission35Workflow: MissionPokemonWorkflow | null;
  sideMission96Workflow: MissionPokemonWorkflow | null;
  endgameScenesWorkflow: MissionPokemonWorkflow | null;
  sideMission103Workflow: MissionPokemonWorkflow | null;
  sideMission104Workflow: MissionPokemonWorkflow | null;
  sideMission111Workflow: MissionPokemonWorkflow | null;
  titleCardWorkflow: TitleCardWorkflow | null;
  summaryStatsWorkflow: SummaryStatsWorkflow | null;
  marnieBoostsWorkflow: MarnieBoostsWorkflow | null;
  dynamicGymLeadersWorkflow: DynamicGymLeadersWorkflow | null;
  pokemonFollowersWorkflow: PokemonFollowersWorkflow | null;
  weathermanWorkflow: WeathermanWorkflow | null;
  moveRestorationWorkflow: MoveRestorationWorkflow | null;
  shakingTreesWorkflow: ShakingTreesWorkflow | null;
  restoreMissingPokemonWorkflow: RestorationWorkflow | null;
  heldItemChanceWorkflow: HeldItemChanceWorkflow | null;
  gameOptionsWorkflow: GameOptionsWorkflow | null;
  obedienceWorkflow: ObedienceWorkflow | null;
  raidDensWorkflow: RaidDensWorkflow | null;
  pokeJobsWorkflow: PokeJobsWorkflow | null;
  yCommWorkflow: YCommWorkflow | null;
  mysteryGiftWorkflow: CustomGiftWorkflow | null;
  royalGiftWorkflow: CustomGiftWorkflow | null;
  fixAiFlagsWorkflow: FixAiFlagsWorkflow | null;
  trainerWhiteoutWorkflow: TrainerWhiteoutWorkflow | null;
  textSearchText: string;
  textWorkflow: TextWorkflow | null;
  selectedTrainerCategoryId: TrainerCategoryId;
  trainerSearchText: string;
  trainerPoolsWorkflow: TrainerPoolsWorkflow | null;
  trainersWorkflow: TrainersWorkflow | null;
  workflows: WorkflowSummary[];
  evictLoadedWorkflowSections: (sections: Iterable<WorkbenchSection>) => void;
  setDraftPath: (field: ProjectPathFieldName, value: string) => void;
  setProjectPathDraft: (draftPaths: ProjectPathDraft) => void;
  setActiveSection: (activeSection: WorkbenchSection) => void;
  setApplyResult: (applyResult: ApplyResult | null) => void;
  setChangePlan: (changePlan: ChangePlan | null) => void;
  setEditSession: (editSession: EditSession | null) => void;
  setEditValidationDiagnostics: (diagnostics: ApiDiagnostic[]) => void;
  setBagHookWorkflow: (bagHookWorkflow: BagHookWorkflow) => void;
  setEncounterSearchText: (encounterSearchText: string) => void;
  setEncountersWorkflow: (encountersWorkflow: EncountersWorkflow) => void;
  setCatchCapWorkflow: (catchCapWorkflow: CatchCapWorkflow) => void;
  setHyperTrainingWorkflow: (hyperTrainingWorkflow: HyperTrainingWorkflow) => void;
  setShinyRateWorkflow: (shinyRateWorkflow: ShinyRateWorkflow) => void;
  setTypeChartWorkflow: (typeChartWorkflow: TypeChartWorkflow) => void;
  setAngeFightWorkflow: (angeFightWorkflow: AngeFightWorkflow) => void;
  setFairyGymBoostsWorkflow: (fairyGymBoostsWorkflow: FairyGymBoostsWorkflow) => void;
  setFashionUnlockWorkflow: (fashionUnlockWorkflow: FashionUnlockWorkflow) => void;
  setFashionCatalogWorkflow: (fashionCatalogWorkflow: FashionCatalogWorkflow) => void;
  setGymUniformRemovalWorkflow: (
    gymUniformRemovalWorkflow: GymUniformRemovalWorkflow
  ) => void;
  setHyperspaceBypassWorkflow: (hyperspaceBypassWorkflow: HyperspaceBypassWorkflow) => void;
  setIvScreenWorkflow: (ivScreenWorkflow: IvScreenWorkflow) => void;
  setExeFsPatchSearchText: (exeFsPatchSearchText: string) => void;
  setExeFsPatchWorkflow: (exeFsPatchWorkflow: ExeFsPatchWorkflow) => void;
  setFlagworkSaveSearchText: (flagworkSaveSearchText: string) => void;
  setFlagworkSaveWorkflow: (flagworkSaveWorkflow: FlagworkSaveWorkflow) => void;
  setGiftPokemonSearchText: (giftPokemonSearchText: string) => void;
  setGiftPokemonWorkflow: (giftPokemonWorkflow: GiftPokemonWorkflow) => void;
  setTradePokemonSearchText: (tradePokemonSearchText: string) => void;
  setTradePokemonWorkflow: (tradePokemonWorkflow: TradePokemonWorkflow) => void;
  setStaticEncounterSearchText: (staticEncounterSearchText: string) => void;
  setStaticEncountersWorkflow: (staticEncountersWorkflow: StaticEncountersWorkflow) => void;
  setRentalPokemonSearchText: (rentalPokemonSearchText: string) => void;
  setRentalPokemonWorkflow: (rentalPokemonWorkflow: RentalPokemonWorkflow) => void;
  setDynamaxAdventureSearchText: (dynamaxAdventureSearchText: string) => void;
  setDynamaxAdventuresWorkflow: (
    dynamaxAdventuresWorkflow: DynamaxAdventuresWorkflow
  ) => void;
  setItemsWorkflow: (itemsWorkflow: ItemsWorkflow) => void;
  setItemSearchText: (itemSearchText: string) => void;
  setShowUnusedItems: (showUnusedItems: boolean) => void;
  setMovesSearchText: (movesSearchText: string) => void;
  setMovesWorkflow: (movesWorkflow: MovesWorkflow) => void;
  setOpenProject: (project: OpenProjectState) => void;
  setBehaviorSearchText: (behaviorSearchText: string) => void;
  setBehaviorWorkflow: (behaviorWorkflow: BehaviorWorkflow) => void;
  setPlacementSearchText: (placementSearchText: string) => void;
  setPlacementWorkflow: (placementWorkflow: PlacementWorkflow) => void;
  setPlacementWorkflowPage: (placementWorkflow: PlacementWorkflow) => void;
  setPokemonSearchText: (pokemonSearchText: string) => void;
  setPokemonWorkflow: (pokemonWorkflow: PokemonWorkflow) => void;
  setProjectHealth: (health: ProjectHealth) => void;
  setProjectStatus: (projectStatus: WorkbenchState['projectStatus']) => void;
  resetLoadedWorkflowData: () => void;
  resetProjectSession: () => void;
  setTeraRaidSearchText: (teraRaidSearchText: string) => void;
  setTeraRaidsWorkflow: (teraRaidsWorkflow: TeraRaidsWorkflow) => void;
  setRaidBattleSearchText: (raidBattleSearchText: string) => void;
  setRaidBattlesWorkflow: (raidBattlesWorkflow: RaidBattlesWorkflow) => void;
  setRaidRewardSearchText: (raidRewardSearchText: string) => void;
  setRaidRewardsWorkflow: (raidRewardsWorkflow: RaidRewardsWorkflow) => void;
  setRaidBonusRewardSearchText: (raidBonusRewardSearchText: string) => void;
  setRaidBonusRewardsWorkflow: (raidBonusRewardsWorkflow: RaidRewardsWorkflow) => void;
  setRoyalCandySearchText: (royalCandySearchText: string) => void;
  setRoyalCandyWorkflow: (royalCandyWorkflow: RoyalCandyWorkflow) => void;
  setStartingItemsWorkflow: (startingItemsWorkflow: StartingItemsWorkflow) => void; setNpcItemGiftWorkflow: (npcItemGiftWorkflow: NpcItemGiftWorkflow) => void;
  setBattleCafeRewardsWorkflow: (battleCafeRewardsWorkflow: BattleCafeRewardsWorkflow) => void;
  setSpreadsheetImportPreview: (preview: SpreadsheetImportPreview | null) => void;
  setSpreadsheetImportSearchText: (spreadsheetImportSearchText: string) => void;
  setSpreadsheetImportSourcePath: (sourcePath: string) => void;
  setSpreadsheetImportWorkflow: (spreadsheetImportWorkflow: SpreadsheetImportWorkflow) => void;
  setSelectedRaidRewardTableId: (selectedRaidRewardTableId: string | null) => void;
  setSelectedRaidBonusRewardTableId: (selectedRaidBonusRewardTableId: string | null) => void;
  setSelectedBehaviorEntryId: (selectedBehaviorEntryId: string | null) => void;
  setSelectedPlacementObjectId: (selectedPlacementObjectId: string | null) => void;
  setSelectedFlagId: (selectedFlagId: string | null) => void;
  setSelectedSaveBlockId: (selectedSaveBlockId: string | null) => void;
  setSelectedBagHookSlot: (selectedBagHookSlot: number | null) => void;
  setSelectedExeFsCheckId: (selectedExeFsCheckId: string | null) => void;
  setSelectedExeFsPatchId: (selectedExeFsPatchId: string | null) => void;
  setSelectedCatchCapBadgeCount: (selectedCatchCapBadgeCount: number | null) => void;
  setSelectedGiftPokemonIndex: (selectedGiftPokemonIndex: number | null) => void;
  setSelectedTradePokemonIndex: (selectedTradePokemonIndex: number | null) => void;
  setSelectedStaticEncounterIndex: (selectedStaticEncounterIndex: number | null) => void;
  setSelectedRentalPokemonIndex: (selectedRentalPokemonIndex: number | null) => void;
  setSelectedDynamaxAdventureEntryIndex: (
    selectedDynamaxAdventureEntryIndex: number | null
  ) => void;
  setSelectedRoyalCandyCheckId: (selectedRoyalCandyCheckId: string | null) => void;
  setSelectedRoyalCandyWorkflowId: (selectedRoyalCandyWorkflowId: string | null) => void;
  setSelectedStartingItemSlot: (selectedStartingItemSlot: number | null) => void;
  setSelectedSpreadsheetImportProfileId: (
    selectedSpreadsheetImportProfileId: string | null
  ) => void;
  setSelectedItemId: (selectedItemId: number | null) => void;
  setSelectedMoveId: (selectedMoveId: number | null) => void;
  setSelectedPokemonEvolutionSlot: (selectedPokemonEvolutionSlot: number | null) => void;
  setSelectedPokemonPersonalId: (selectedPokemonPersonalId: number | null) => void;
  setSelectedEncounterTableId: (selectedEncounterTableId: string | null) => void;
  setSelectedEncounterSlot: (selectedEncounterSlot: number | null) => void;
  setSelectedTeraRaidRecordId: (selectedTeraRaidRecordId: string | null) => void;
  setSelectedRaidBattleTableId: (selectedRaidBattleTableId: string | null) => void;
  setSelectedShopId: (selectedShopId: string | null) => void;
  setSelectedTextKey: (selectedTextKey: string | null) => void;
  setSelectedTrainerId: (selectedTrainerId: number | null) => void;
  setSelectedTrainerPartySlot: (selectedTrainerPartySlot: number | null) => void;
  setShopSearchText: (shopSearchText: string) => void;
  setShopsWorkflow: (shopsWorkflow: ShopsWorkflow) => void;
  setTmMachineControlsWorkflow: (tmMachineControlsWorkflow: TmMachineControlsWorkflow) => void;
  setBbqRewardsWorkflow: (bbqRewardsWorkflow: BlueberryWorkflow) => void;
  setSupportBoardWorkflow: (supportBoardWorkflow: BlueberryWorkflow) => void;
  setSnacksworthWorkflow: (snacksworthWorkflow: BlueberryWorkflow) => void;
  setStarmobilesWorkflow: (starmobilesWorkflow: StarmobilesWorkflow) => void;
  setStarBarrageWorkflow: (starBarrageWorkflow: StarBarrageWorkflow) => void;
  setTitanSwapperWorkflow: (titanSwapperWorkflow: TitanSwapperWorkflow) => void;
  setMainMission20Workflow: (mainMission20Workflow: MainMission20Workflow) => void;
  setSideMission70Workflow: (sideMission70Workflow: SideMission70Workflow) => void;
  setMainMission35Workflow: (mainMission35Workflow: MissionPokemonWorkflow) => void;
  setSideMission96Workflow: (sideMission96Workflow: MissionPokemonWorkflow) => void;
  setEndgameScenesWorkflow: (endgameScenesWorkflow: MissionPokemonWorkflow) => void;
  setSideMission103Workflow: (sideMission103Workflow: MissionPokemonWorkflow) => void;
  setSideMission104Workflow: (sideMission104Workflow: MissionPokemonWorkflow) => void;
  setSideMission111Workflow: (sideMission111Workflow: MissionPokemonWorkflow) => void;
  setTitleCardWorkflow: (titleCardWorkflow: TitleCardWorkflow) => void;
  setSummaryStatsWorkflow: (summaryStatsWorkflow: SummaryStatsWorkflow) => void;
  setRestorationWorkflow: (restoreMissingPokemonWorkflow: RestorationWorkflow) => void;
  setShakingTreesWorkflow: (shakingTreesWorkflow: ShakingTreesWorkflow) => void;
  setHeldItemChanceWorkflow: (heldItemChanceWorkflow: HeldItemChanceWorkflow) => void;
  setGameOptionsWorkflow: (gameOptionsWorkflow: GameOptionsWorkflow) => void;
  setObedienceWorkflow: (obedienceWorkflow: ObedienceWorkflow) => void;
  setMarnieBoostsWorkflow: (marnieBoostsWorkflow: MarnieBoostsWorkflow) => void;
  setDynamicGymLeadersWorkflow: (dynamicGymLeadersWorkflow: DynamicGymLeadersWorkflow) => void;
  setPokemonFollowersWorkflow: (pokemonFollowersWorkflow: PokemonFollowersWorkflow) => void;
  setWeathermanWorkflow: (weathermanWorkflow: WeathermanWorkflow) => void;
  setMoveRestorationWorkflow: (moveRestorationWorkflow: MoveRestorationWorkflow) => void;
  setRaidDensWorkflow: (raidDensWorkflow: RaidDensWorkflow) => void;
  setPokeJobsWorkflow: (pokeJobsWorkflow: PokeJobsWorkflow) => void;
  setYCommWorkflow: (yCommWorkflow: YCommWorkflow) => void;
  setMysteryGiftWorkflow: (workflow: CustomGiftWorkflow) => void;
  setRoyalGiftWorkflow: (workflow: CustomGiftWorkflow) => void;
  setFixAiFlagsWorkflow: (fixAiFlagsWorkflow: FixAiFlagsWorkflow) => void;
  setTrainerWhiteoutWorkflow: (trainerWhiteoutWorkflow: TrainerWhiteoutWorkflow) => void;
  setHabitatCoordinatesWorkflow: (habitatCoordinatesWorkflow: HabitatCoordinatesWorkflow) => void;
  setTextSearchText: (textSearchText: string) => void;
  setTextWorkflow: (textWorkflow: TextWorkflow) => void;
  setSelectedTrainerCategoryId: (selectedTrainerCategoryId: TrainerCategoryId) => void;
  setTrainerSearchText: (trainerSearchText: string) => void;
  setTrainersWorkflow: (trainersWorkflow: TrainersWorkflow) => void;
  setTrainerPoolsWorkflow: (trainerPoolsWorkflow: TrainerPoolsWorkflow) => void;
  setWorkflows: (workflows: WorkflowSummary[]) => void;
  clearSelectedGame: () => void;
  setSelectedGame: (selectedGame: ProjectGame) => void;
};
function resolveWorkflowLoadSection(
  activeSection: WorkbenchSection,
  workflowSection: WorkbenchSection
) {
  return activeSection === 'workbench' || activeSection === 'workflows'
    ? workflowSection
    : activeSection;
}
function resolveSelectedPokemonPersonalId(
  pokemonWorkflow: PokemonWorkflow,
  currentSelectedPokemonPersonalId: number | null
) {
  const currentSelectedPokemonId =
    currentSelectedPokemonPersonalId === null ? null : Number(currentSelectedPokemonPersonalId);
  const currentSelection =
    currentSelectedPokemonId !== null && currentSelectedPokemonId !== 0
      ? pokemonWorkflow.pokemon.find(
          (pokemon) =>
            Number(pokemon.personalId) === currentSelectedPokemonId &&
            !isPlaceholderPokemonRecord(pokemon)
        )
      : null;
  return (
    currentSelection?.personalId ??
    pokemonWorkflow.pokemon.find((pokemon) => !isPlaceholderPokemonRecord(pokemon))?.personalId ??
    pokemonWorkflow.pokemon[0]?.personalId ??
    null
  );
}

function resolveSelectedEncounterTableId(
  encountersWorkflow: EncountersWorkflow,
  currentSelectedEncounterTableId: string | null
) {
  return encountersWorkflow.tables.some(
    (table) => table.tableId === currentSelectedEncounterTableId
  )
    ? currentSelectedEncounterTableId
    : (resolveDefaultEncounterTable(encountersWorkflow.tables)?.tableId ?? null);
}

function resolveDefaultEncounterTable(tables: EncounterTableRecord[]) {
  if (!tables.some(isPokemonLegendsZAEncounterTable)) {
    return tables[0] ?? null;
  }

  return [...tables].sort(compareEncounterTablesForDefaultSelection)[0] ?? null;
}

function compareEncounterTablesForDefaultSelection(
  left: EncounterTableRecord,
  right: EncounterTableRecord
) {
  const leftZa = isPokemonLegendsZAEncounterTable(left);
  const rightZa = isPokemonLegendsZAEncounterTable(right);
  if (leftZa && rightZa) {
    const locationSort =
      (left.locationSort ?? Number.MAX_SAFE_INTEGER) -
      (right.locationSort ?? Number.MAX_SAFE_INTEGER);
    if (locationSort !== 0) {
      return locationSort;
    }

    const labelSort =
      (parseTrailingInteger(left.tableLabel) ?? Number.MAX_SAFE_INTEGER) -
      (parseTrailingInteger(right.tableLabel) ?? Number.MAX_SAFE_INTEGER);
    if (labelSort !== 0) {
      return labelSort;
    }
  }

  return left.tableId.localeCompare(right.tableId);
}

function isPokemonLegendsZAEncounterTable(table: EncounterTableRecord) {
  return table.gameVersion === 'Pokemon Legends ZA';
}

function parseTrailingInteger(value: string | null | undefined) {
  const match = value?.match(/(\d+)$/);
  return match ? Number.parseInt(match[1]!, 10) : null;
}

function isPlaceholderPokemonRecord(pokemon: Pick<PokemonWorkflow['pokemon'][number], 'name' | 'personalId'>) {
  return Number(pokemon.personalId) === 0 || pokemon.name.trim().toLowerCase() === 'egg';
}

function createLoadedWorkflowResetState(): Partial<WorkbenchState> {
  return {
    applyResult: null,
    changePlan: null,
    editSession: null,
    editValidationDiagnostics: [],
    bagHookWorkflow: null,
    encounterSearchText: '',
    encountersWorkflow: null,
    catchCapWorkflow: null,
    hyperTrainingWorkflow: null,
    shinyRateWorkflow: null,
    typeChartWorkflow: null,
    angeFightWorkflow: null,
    fairyGymBoostsWorkflow: null,
    fashionUnlockWorkflow: null,
    fashionCatalogWorkflow: null,
    gymUniformRemovalWorkflow: null, hyperspaceBypassWorkflow: null, ivScreenWorkflow: null,
    exeFsPatchSearchText: '',
    exeFsPatchWorkflow: null,
    flagworkSaveSearchText: '',
    flagworkSaveWorkflow: null,
    giftPokemonSearchText: '',
    giftPokemonWorkflow: null,
    tradePokemonSearchText: '',
    tradePokemonWorkflow: null,
    staticEncounterSearchText: '',
    staticEncountersWorkflow: null,
    rentalPokemonSearchText: '',
    rentalPokemonWorkflow: null,
    dynamaxAdventureSearchText: '',
    dynamaxAdventuresWorkflow: null,
    itemSearchText: '',
    itemsWorkflow: null,
    movesSearchText: '',
    movesWorkflow: null,
    behaviorSearchText: '',
    behaviorWorkflow: null,
    placementSearchText: '',
    placementWorkflow: null,
    pokemonSearchText: '',
    pokemonWorkflow: null,
    teraRaidSearchText: '',
    teraRaidsWorkflow: null,
    raidBattleSearchText: '',
    raidBattlesWorkflow: null,
    raidRewardSearchText: '',
    raidRewardsWorkflow: null,
    raidBonusRewardSearchText: '',
    raidBonusRewardsWorkflow: null,
    royalCandySearchText: '',
    royalCandyWorkflow: null,
    startingItemsWorkflow: null, npcItemGiftWorkflow: null,
    battleCafeRewardsWorkflow: null,
    spreadsheetImportPreview: null,
    spreadsheetImportSearchText: '',
    spreadsheetImportSourcePath: '',
    spreadsheetImportWorkflow: null,
    selectedEncounterTableId: null,
    selectedEncounterSlot: null,
    selectedBagHookSlot: null,
    selectedExeFsCheckId: null,
    selectedExeFsPatchId: null,
    selectedCatchCapBadgeCount: null,
    selectedGiftPokemonIndex: null,
    selectedTradePokemonIndex: null,
    selectedStaticEncounterIndex: null,
    selectedRentalPokemonIndex: null,
    selectedDynamaxAdventureEntryIndex: null,
    selectedRoyalCandyCheckId: null,
    selectedRoyalCandyWorkflowId: null,
    selectedStartingItemSlot: null,
    selectedSpreadsheetImportProfileId: null,
    selectedFlagId: null,
    selectedItemId: null,
    selectedMoveId: null,
    selectedPokemonEvolutionSlot: null,
    selectedPokemonPersonalId: null,
    selectedBehaviorEntryId: null,
    selectedPlacementObjectId: null,
    selectedTeraRaidRecordId: null,
    selectedRaidBattleTableId: null,
    selectedRaidRewardTableId: null,
    selectedRaidBonusRewardTableId: null,
    selectedSaveBlockId: null,
    selectedShopId: null,
    selectedTextKey: null,
    selectedTrainerId: null,
    selectedTrainerPartySlot: null,
    shopSearchText: '',
    shopsWorkflow: null,
    tmMachineControlsWorkflow: null,
    habitatCoordinatesWorkflow: null,
    bbqRewardsWorkflow: null,
    supportBoardWorkflow: null,
    snacksworthWorkflow: null,
    starmobilesWorkflow: null,
    starBarrageWorkflow: null,
    titanSwapperWorkflow: null,
    mainMission20Workflow: null,
    sideMission70Workflow: null,
    mainMission35Workflow: null,
    sideMission96Workflow: null,
    endgameScenesWorkflow: null,
    sideMission103Workflow: null,
    sideMission104Workflow: null,
    sideMission111Workflow: null,
    titleCardWorkflow: null,
    summaryStatsWorkflow: null,
    marnieBoostsWorkflow: null,
    dynamicGymLeadersWorkflow: null,
    pokemonFollowersWorkflow: null,
    weathermanWorkflow: null,
    moveRestorationWorkflow: null,
    shakingTreesWorkflow: null,
    restoreMissingPokemonWorkflow: null,
    heldItemChanceWorkflow: null,
    gameOptionsWorkflow: null,
    obedienceWorkflow: null,
    raidDensWorkflow: null,
    pokeJobsWorkflow: null,
    yCommWorkflow: null,
    mysteryGiftWorkflow: null,
    royalGiftWorkflow: null,
    fixAiFlagsWorkflow: null,
    trainerWhiteoutWorkflow: null,
    textSearchText: '',
    textWorkflow: null,
    trainerSearchText: '',
    trainerPoolsWorkflow: null,
    trainersWorkflow: null
  };
}
function createProjectSessionResetState(): Partial<WorkbenchState> {
  return {
    ...createLoadedWorkflowResetState(),
    activeSection: 'health',
    openProject: null,
    projectHealth: null,
    projectStatus: 'idle',
    selectedTrainerCategoryId: 'all',
    workflows: []
  };
}

export const useWorkbenchStore = create<WorkbenchState>((set) => ({
  activeSection: 'health',
  applyResult: null,
  changePlan: null,
  draftPaths: loadProjectPathDraft(),
  editSession: null,
  editValidationDiagnostics: [],
  bagHookWorkflow: null,
  encounterSearchText: '',
  encountersWorkflow: null,
  catchCapWorkflow: null,
  hyperTrainingWorkflow: null,
  shinyRateWorkflow: null,
  typeChartWorkflow: null,
  angeFightWorkflow: null,
  fairyGymBoostsWorkflow: null,
  fashionUnlockWorkflow: null,
  fashionCatalogWorkflow: null,
  gymUniformRemovalWorkflow: null, hyperspaceBypassWorkflow: null, ivScreenWorkflow: null,
  exeFsPatchSearchText: '',
  exeFsPatchWorkflow: null,
  flagworkSaveSearchText: '',
  flagworkSaveWorkflow: null,
  giftPokemonSearchText: '',
  giftPokemonWorkflow: null,
  tradePokemonSearchText: '',
  tradePokemonWorkflow: null,
  staticEncounterSearchText: '',
  staticEncountersWorkflow: null,
  rentalPokemonSearchText: '',
  rentalPokemonWorkflow: null,
  dynamaxAdventureSearchText: '',
  dynamaxAdventuresWorkflow: null,
  itemSearchText: '',
  showUnusedItems: loadShowUnusedItems(),
  itemsWorkflow: null,
  movesSearchText: '',
  movesWorkflow: null,
  openProject: null,
  behaviorSearchText: '',
  behaviorWorkflow: null,
  placementSearchText: '',
  placementWorkflow: null,
  pokemonSearchText: '',
  pokemonWorkflow: null,
  projectHealth: null,
  projectStatus: 'idle',
  teraRaidSearchText: '',
  teraRaidsWorkflow: null,
  raidBattleSearchText: '',
  raidBattlesWorkflow: null,
  raidRewardSearchText: '',
  raidRewardsWorkflow: null,
  raidBonusRewardSearchText: '',
  raidBonusRewardsWorkflow: null,
  royalCandySearchText: '',
  royalCandyWorkflow: null,
  startingItemsWorkflow: null, npcItemGiftWorkflow: null,
  battleCafeRewardsWorkflow: null,
  spreadsheetImportPreview: null,
  spreadsheetImportSearchText: '',
  spreadsheetImportSourcePath: '',
  spreadsheetImportWorkflow: null,
  selectedRaidRewardTableId: null,
  selectedBehaviorEntryId: null,
  selectedPlacementObjectId: null,
  selectedFlagId: null,
  selectedBagHookSlot: null,
  selectedExeFsCheckId: null,
  selectedExeFsPatchId: null,
  selectedCatchCapBadgeCount: null,
  selectedGiftPokemonIndex: null,
  selectedTradePokemonIndex: null,
  selectedStaticEncounterIndex: null,
  selectedRentalPokemonIndex: null,
  selectedDynamaxAdventureEntryIndex: null,
  selectedRoyalCandyCheckId: null,
  selectedRoyalCandyWorkflowId: null,
  selectedStartingItemSlot: null,
  selectedSpreadsheetImportProfileId: null,
  selectedItemId: null,
  selectedMoveId: null,
  selectedPokemonEvolutionSlot: null,
  selectedPokemonPersonalId: null,
  selectedSaveBlockId: null,
  selectedEncounterTableId: null,
  selectedEncounterSlot: null,
  selectedTeraRaidRecordId: null,
  selectedRaidBattleTableId: null,
  selectedRaidBonusRewardTableId: null,
  selectedShopId: null,
  selectedTextKey: null,
  selectedTrainerId: null,
  selectedTrainerPartySlot: null,
  shopSearchText: '',
  shopsWorkflow: null,
  tmMachineControlsWorkflow: null,
  habitatCoordinatesWorkflow: null,
  bbqRewardsWorkflow: null,
  supportBoardWorkflow: null,
  snacksworthWorkflow: null,
  starmobilesWorkflow: null,
  starBarrageWorkflow: null,
  titanSwapperWorkflow: null,
  mainMission20Workflow: null,
  sideMission70Workflow: null,
  mainMission35Workflow: null,
  sideMission96Workflow: null,
  endgameScenesWorkflow: null,
  sideMission103Workflow: null,
  sideMission104Workflow: null,
  sideMission111Workflow: null,
  titleCardWorkflow: null,
  summaryStatsWorkflow: null,
  marnieBoostsWorkflow: null,
  dynamicGymLeadersWorkflow: null,
  pokemonFollowersWorkflow: null,
  weathermanWorkflow: null,
  moveRestorationWorkflow: null,
  shakingTreesWorkflow: null,
  restoreMissingPokemonWorkflow: null,
  heldItemChanceWorkflow: null,
  gameOptionsWorkflow: null,
  obedienceWorkflow: null,
  raidDensWorkflow: null,
  pokeJobsWorkflow: null,
  yCommWorkflow: null,
  mysteryGiftWorkflow: null,
  royalGiftWorkflow: null,
  fixAiFlagsWorkflow: null,
  trainerWhiteoutWorkflow: null,
  textSearchText: '',
  textWorkflow: null,
  selectedTrainerCategoryId: 'all',
  trainerSearchText: '',
  trainerPoolsWorkflow: null,
  trainersWorkflow: null,
  workflows: [],
  setActiveSection: (activeSection) => set({ activeSection }),
  setApplyResult: (applyResult) => set({ applyResult }),
  setChangePlan: (changePlan) => set({ changePlan }),
  setDraftPath: (field, value) =>
    set((state) => {
      if (state.draftPaths[field] === value) {
        return state;
      }

      const draftPaths = {
        ...state.draftPaths,
        [field]: value
      };
      return {
        ...createProjectSessionResetState(),
        draftPaths
      };
    }),
  setProjectPathDraft: (draftPaths) =>
    set({
      ...createProjectSessionResetState(),
      draftPaths: normalizeProjectPathDraft(draftPaths)
    }),
  clearSelectedGame: () =>
    set((state) => {
      const draftPaths = {
        ...state.draftPaths,
        selectedGame: null
      };
      return {
        ...createProjectSessionResetState(),
        draftPaths
      };
    }),
  setEditSession: (editSession) => set({ applyResult: null, changePlan: null, editSession }),
  setEditValidationDiagnostics: (editValidationDiagnostics) => set({ editValidationDiagnostics }),
  setEncounterSearchText: (encounterSearchText) => set({ encounterSearchText }),
  setExeFsPatchSearchText: (exeFsPatchSearchText) => set({ exeFsPatchSearchText }),
  setFlagworkSaveSearchText: (flagworkSaveSearchText) => set({ flagworkSaveSearchText }),
  setGiftPokemonSearchText: (giftPokemonSearchText) => set({ giftPokemonSearchText }),
  setTradePokemonSearchText: (tradePokemonSearchText) => set({ tradePokemonSearchText }),
  setStaticEncounterSearchText: (staticEncounterSearchText) =>
    set({ staticEncounterSearchText }),
  setRentalPokemonSearchText: (rentalPokemonSearchText) => set({ rentalPokemonSearchText }),
  setDynamaxAdventureSearchText: (dynamaxAdventureSearchText) =>
    set({ dynamaxAdventureSearchText }),
  setBehaviorSearchText: (behaviorSearchText) => set({ behaviorSearchText }),
  setPlacementSearchText: (placementSearchText) => set({ placementSearchText }),
  setPokemonSearchText: (pokemonSearchText) => set({ pokemonSearchText }),
  setTeraRaidSearchText: (teraRaidSearchText) => set({ teraRaidSearchText }),
  setRaidBattleSearchText: (raidBattleSearchText) => set({ raidBattleSearchText }),
  setRaidRewardSearchText: (raidRewardSearchText) => set({ raidRewardSearchText }),
  setRaidBonusRewardSearchText: (raidBonusRewardSearchText) =>
    set({ raidBonusRewardSearchText }),
  setRoyalCandySearchText: (royalCandySearchText) => set({ royalCandySearchText }),
  setSpreadsheetImportSearchText: (spreadsheetImportSearchText) =>
    set({ spreadsheetImportSearchText }),
  setSpreadsheetImportSourcePath: (spreadsheetImportSourcePath) =>
    set({ spreadsheetImportSourcePath }),
  setSpreadsheetImportPreview: (spreadsheetImportPreview) =>
    set({ spreadsheetImportPreview }),
  setItemsWorkflow: (itemsWorkflow) =>
    set((state) => {
      itemsWorkflow = mergeItemsWorkflow(state.itemsWorkflow, itemsWorkflow);
      const selectableItems = itemsWorkflow.items.filter((item) => item.itemId !== 0);
      const selectedItemId = selectableItems.some((item) => item.itemId === state.selectedItemId)
        ? state.selectedItemId
        : (selectableItems[0]?.itemId ?? null);

      return {
        activeSection: resolveWorkflowLoadSection(state.activeSection, 'items'),
        itemsWorkflow,
        selectedItemId
      };
    }),
  setMovesWorkflow: (movesWorkflow) =>
    set((state) => {
      movesWorkflow = mergeMovesWorkflow(state.movesWorkflow, movesWorkflow);
      const selectedMoveId = movesWorkflow.moves.some(
        (move) => move.moveId === state.selectedMoveId
      )
        ? state.selectedMoveId
        : (movesWorkflow.moves[0]?.moveId ?? null);

      return {
        activeSection: resolveWorkflowLoadSection(state.activeSection, 'moves'),
        movesSearchText: '',
        movesWorkflow,
        selectedMoveId
      };
    }),
  setPokemonWorkflow: (pokemonWorkflow) =>
    set((state) => {
      pokemonWorkflow = mergePokemonWorkflow(state.pokemonWorkflow, pokemonWorkflow);
      const selectedPokemonPersonalId = resolveSelectedPokemonPersonalId(
        pokemonWorkflow,
        state.selectedPokemonPersonalId
      );
      const selectedPokemon = pokemonWorkflow.pokemon.find(
        (candidate) => candidate.personalId === selectedPokemonPersonalId
      );
      const selectedPokemonEvolutionSlot = selectedPokemon?.evolutions.some(
        (evolution) => evolution.slot === state.selectedPokemonEvolutionSlot
      )
        ? state.selectedPokemonEvolutionSlot
        : (selectedPokemon?.evolutions[0]?.slot ?? null);

      return {
        activeSection: resolveWorkflowLoadSection(state.activeSection, 'pokemon'),
        pokemonWorkflow,
        selectedPokemonEvolutionSlot,
        selectedPokemonPersonalId
      };
    }),
  setGiftPokemonWorkflow: (giftPokemonWorkflow) =>
    set((state) => {
      giftPokemonWorkflow = mergeGiftWorkflow(state.giftPokemonWorkflow, giftPokemonWorkflow);
      const selectedGiftPokemonIndex = giftPokemonWorkflow.gifts.some(
        (gift) => gift.giftIndex === state.selectedGiftPokemonIndex
      )
        ? state.selectedGiftPokemonIndex
        : (giftPokemonWorkflow.gifts[0]?.giftIndex ?? null);

      return {
        activeSection: resolveWorkflowLoadSection(state.activeSection, 'giftPokemon'),
        giftPokemonWorkflow,
        selectedGiftPokemonIndex
      };
    }),
  setTradePokemonWorkflow: (tradePokemonWorkflow) =>
    set((state) => {
      tradePokemonWorkflow = mergeTradeWorkflow(state.tradePokemonWorkflow, tradePokemonWorkflow);
      const selectedTradePokemonIndex = tradePokemonWorkflow.trades.some(
        (trade) => trade.tradeIndex === state.selectedTradePokemonIndex
      )
        ? state.selectedTradePokemonIndex
        : (tradePokemonWorkflow.trades[0]?.tradeIndex ?? null);

      return {
        activeSection: resolveWorkflowLoadSection(state.activeSection, 'tradePokemon'),
        selectedTradePokemonIndex,
        tradePokemonWorkflow
      };
    }),
  setStaticEncountersWorkflow: (staticEncountersWorkflow) =>
    set((state) => {
      staticEncountersWorkflow = mergeStaticEncounterWorkflow(state.staticEncountersWorkflow, staticEncountersWorkflow);
      const selectedStaticEncounterIndex = staticEncountersWorkflow.encounters.some(
        (encounter) => encounter.encounterIndex === state.selectedStaticEncounterIndex
      )
        ? state.selectedStaticEncounterIndex
        : (staticEncountersWorkflow.encounters[0]?.encounterIndex ?? null);

      return {
        activeSection: resolveWorkflowLoadSection(state.activeSection, 'staticEncounters'),
        selectedStaticEncounterIndex,
        staticEncountersWorkflow
      };
    }),
  setRentalPokemonWorkflow: (rentalPokemonWorkflow) =>
    set((state) => {
      rentalPokemonWorkflow = mergeRentalWorkflow(state.rentalPokemonWorkflow, rentalPokemonWorkflow);
      const selectedRentalPokemonIndex = rentalPokemonWorkflow.rentals.some(
        (rental) => rental.rentalIndex === state.selectedRentalPokemonIndex
      )
        ? state.selectedRentalPokemonIndex
        : (rentalPokemonWorkflow.rentals[0]?.rentalIndex ?? null);

      return {
        activeSection: resolveWorkflowLoadSection(state.activeSection, 'rentalPokemon'),
        rentalPokemonWorkflow,
        selectedRentalPokemonIndex
      };
    }),
  setDynamaxAdventuresWorkflow: (dynamaxAdventuresWorkflow) =>
    set((state) => {
      const selectedDynamaxAdventureEntryIndex = dynamaxAdventuresWorkflow.encounters.some(
        (encounter) => encounter.entryIndex === state.selectedDynamaxAdventureEntryIndex
      )
        ? state.selectedDynamaxAdventureEntryIndex
        : (dynamaxAdventuresWorkflow.encounters[0]?.entryIndex ?? null);

      return {
        activeSection: resolveWorkflowLoadSection(state.activeSection, 'dynamaxAdventures'),
        dynamaxAdventuresWorkflow,
        selectedDynamaxAdventureEntryIndex
      };
    }),
  setItemSearchText: (itemSearchText) => set({ itemSearchText }),
  setShowUnusedItems: (showUnusedItems) => {
    set({ showUnusedItems });
    try {
      window.localStorage.setItem(showUnusedItemsStorageKey, String(showUnusedItems));
    } catch {
      // Retain the session preference when persistent storage is unavailable.
    }
  },
  setMovesSearchText: (movesSearchText) => set({ movesSearchText }),
  setShopSearchText: (shopSearchText) => set({ shopSearchText }),
  setTextSearchText: (textSearchText) => set({ textSearchText }),
  setSelectedTrainerCategoryId: (selectedTrainerCategoryId) =>
    set({ selectedTrainerCategoryId }),
  setTrainerSearchText: (trainerSearchText) => set({ trainerSearchText }),
  setOpenProject: (openProject) =>
    set({
      ...createProjectSessionResetState(),
      activeSection: 'health',
      openProject,
      projectHealth: openProject.health,
      projectStatus: 'open'
    }),
  setProjectHealth: (health) =>
    set({
      ...createProjectSessionResetState(),
      projectHealth: health,
    }),
  setProjectStatus: (projectStatus) => set({ projectStatus }),
  evictLoadedWorkflowSections: (sections) => set(createLoadedWorkflowEvictionState(sections)),
  resetLoadedWorkflowData: () => set(createLoadedWorkflowResetState()),
  resetProjectSession: () => set(createProjectSessionResetState()),
  setSelectedTeraRaidRecordId: (selectedTeraRaidRecordId) =>
    set({ selectedTeraRaidRecordId }),
  setSelectedRaidBattleTableId: (selectedRaidBattleTableId) =>
    set({ selectedRaidBattleTableId }),
  setSelectedRaidRewardTableId: (selectedRaidRewardTableId) =>
    set({ selectedRaidRewardTableId }),
  setSelectedRaidBonusRewardTableId: (selectedRaidBonusRewardTableId) =>
    set({ selectedRaidBonusRewardTableId }),
  setSelectedBehaviorEntryId: (selectedBehaviorEntryId) =>
    set({ selectedBehaviorEntryId }),
  setSelectedPlacementObjectId: (selectedPlacementObjectId) =>
    set({ selectedPlacementObjectId }),
  setSelectedFlagId: (selectedFlagId) => set({ selectedFlagId }),
  setSelectedSaveBlockId: (selectedSaveBlockId) => set({ selectedSaveBlockId }),
  setSelectedBagHookSlot: (selectedBagHookSlot) => set({ selectedBagHookSlot }),
  setSelectedExeFsCheckId: (selectedExeFsCheckId) => set({ selectedExeFsCheckId }),
  setSelectedExeFsPatchId: (selectedExeFsPatchId) => set({ selectedExeFsPatchId }),
  setSelectedCatchCapBadgeCount: (selectedCatchCapBadgeCount) =>
    set({ selectedCatchCapBadgeCount }),
  setSelectedGiftPokemonIndex: (selectedGiftPokemonIndex) =>
    set({ selectedGiftPokemonIndex }),
  setSelectedTradePokemonIndex: (selectedTradePokemonIndex) =>
    set({ selectedTradePokemonIndex }),
  setSelectedStaticEncounterIndex: (selectedStaticEncounterIndex) =>
    set({ selectedStaticEncounterIndex }),
  setSelectedRentalPokemonIndex: (selectedRentalPokemonIndex) =>
    set({ selectedRentalPokemonIndex }),
  setSelectedDynamaxAdventureEntryIndex: (selectedDynamaxAdventureEntryIndex) =>
    set({ selectedDynamaxAdventureEntryIndex }),
  setSelectedRoyalCandyCheckId: (selectedRoyalCandyCheckId) =>
    set({ selectedRoyalCandyCheckId }),
  setSelectedRoyalCandyWorkflowId: (selectedRoyalCandyWorkflowId) =>
    set({ selectedRoyalCandyWorkflowId }),
  setSelectedStartingItemSlot: (selectedStartingItemSlot) =>
    set({ selectedStartingItemSlot }),
  setSelectedSpreadsheetImportProfileId: (selectedSpreadsheetImportProfileId) =>
    set({ selectedSpreadsheetImportProfileId }),
  setSelectedEncounterTableId: (selectedEncounterTableId) =>
    set((state) => {
      const table = state.encountersWorkflow?.tables.find(
        (candidate) => candidate.tableId === selectedEncounterTableId
      );
      const selectedEncounterSlot = table?.slots.some(
        (slot) => slot.slot === state.selectedEncounterSlot
      )
        ? state.selectedEncounterSlot
        : (table?.slots[0]?.slot ?? null);
      return { selectedEncounterSlot, selectedEncounterTableId };
    }),
  setSelectedEncounterSlot: (selectedEncounterSlot) => set({ selectedEncounterSlot }),
  setSelectedItemId: (selectedItemId) => set({ selectedItemId }),
  setSelectedMoveId: (selectedMoveId) => set({ selectedMoveId }),
  setSelectedPokemonEvolutionSlot: (selectedPokemonEvolutionSlot) =>
    set({ selectedPokemonEvolutionSlot }),
  setSelectedPokemonPersonalId: (selectedPokemonPersonalId) =>
    set((state) => {
      const selectedPokemon = state.pokemonWorkflow?.pokemon.find(
        (candidate) => candidate.personalId === selectedPokemonPersonalId
      );
      return {
        selectedPokemonEvolutionSlot: selectedPokemon?.evolutions[0]?.slot ?? null,
        selectedPokemonPersonalId
      };
    }),
  setSelectedShopId: (selectedShopId) => set({ selectedShopId }),
  setSelectedTextKey: (selectedTextKey) => set({ selectedTextKey }),
  setSelectedTrainerId: (selectedTrainerId) =>
    set((state) => {
      const trainer = state.trainersWorkflow?.trainers.find(
        (candidate) => candidate.trainerId === selectedTrainerId
      );
      const selectedTrainerPartySlot = trainer?.team.some(
        (pokemon) => pokemon.slot === state.selectedTrainerPartySlot
      )
        ? state.selectedTrainerPartySlot
        : (trainer?.team[0]?.slot ?? null);
      return { selectedTrainerId, selectedTrainerPartySlot };
    }),
  setSelectedTrainerPartySlot: (selectedTrainerPartySlot) =>
    set({ selectedTrainerPartySlot }),
  setTextWorkflow: (textWorkflow) =>
    set((state) => {
      const selectedTextKey = textWorkflow.entries.some(
        (entry) => entry.textKey === state.selectedTextKey
      )
        ? state.selectedTextKey
        : (textWorkflow.entries[0]?.textKey ?? null);

      return {
        activeSection: resolveWorkflowLoadSection(state.activeSection, 'text'),
        selectedTextKey,
        textWorkflow
      };
    }),
  setTrainersWorkflow: (trainersWorkflow) =>
    set((state) => {
      const selectedTrainerId = trainersWorkflow.trainers.some(
        (trainer) => trainer.trainerId === state.selectedTrainerId
      )
        ? state.selectedTrainerId
        : (trainersWorkflow.trainers[0]?.trainerId ?? null);
      const selectedTrainer = trainersWorkflow.trainers.find(
        (trainer) => trainer.trainerId === selectedTrainerId
      );
      const selectedTrainerPartySlot = selectedTrainer?.team.some(
        (pokemon) => pokemon.slot === state.selectedTrainerPartySlot
      )
        ? state.selectedTrainerPartySlot
        : (selectedTrainer?.team[0]?.slot ?? null);

      return {
        activeSection: resolveWorkflowLoadSection(state.activeSection, 'trainers'),
        selectedTrainerId,
        selectedTrainerPartySlot,
        trainersWorkflow
      };
    }),
  setTrainerPoolsWorkflow: (trainerPoolsWorkflow) =>
    set((state) => ({
      activeSection: resolveWorkflowLoadSection(state.activeSection, 'trainerPools'),
      trainerPoolsWorkflow
    })),
  setFashionCatalogWorkflow: (fashionCatalogWorkflow) =>
    set((state) => ({
      activeSection: resolveWorkflowLoadSection(state.activeSection, 'fashionCatalog'),
      fashionCatalogWorkflow
    })),
  setShopsWorkflow: (shopsWorkflow) =>
    set((state) => {
      const selectedShopId = shopsWorkflow.shops.some(
        (shop) => shop.shopId === state.selectedShopId
      )
        ? state.selectedShopId
        : (shopsWorkflow.shops[0]?.shopId ?? null);

      return {
        activeSection: resolveWorkflowLoadSection(state.activeSection, 'shops'),
        selectedShopId,
        shopsWorkflow
      };
    }),
  setTmMachineControlsWorkflow: (tmMachineControlsWorkflow) =>
    set((state) => ({
      activeSection: resolveWorkflowLoadSection(state.activeSection, 'tmMachineControls'),
      tmMachineControlsWorkflow
    })),
  setBbqRewardsWorkflow: (bbqRewardsWorkflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'bbqRewards'), bbqRewardsWorkflow
  })),
  setSupportBoardWorkflow: (supportBoardWorkflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'supportBoard'), supportBoardWorkflow
  })),
  setSnacksworthWorkflow: (snacksworthWorkflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'snacksworth'), snacksworthWorkflow
  })),
  setStarmobilesWorkflow: (starmobilesWorkflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'starmobiles'), starmobilesWorkflow
  })),
  setStarBarrageWorkflow: (starBarrageWorkflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'starBarrage'), starBarrageWorkflow
  })),
  setTitanSwapperWorkflow: (titanSwapperWorkflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'titanSwapper'), titanSwapperWorkflow
  })),
  setMainMission20Workflow: (mainMission20Workflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'mainMission20'), mainMission20Workflow
  })),
  setSideMission70Workflow: (sideMission70Workflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'sideMission70'), sideMission70Workflow
  })),
  setMainMission35Workflow: (mainMission35Workflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'mainMission35'), mainMission35Workflow
  })),
  setSideMission96Workflow: (sideMission96Workflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'sideMission96'), sideMission96Workflow
  })),
  setEndgameScenesWorkflow: (endgameScenesWorkflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'endgameScenes'), endgameScenesWorkflow
  })),
  setSideMission103Workflow: (sideMission103Workflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'sideMission103'), sideMission103Workflow
  })),
  setSideMission104Workflow: (sideMission104Workflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'sideMission104'), sideMission104Workflow
  })),
  setSideMission111Workflow: (sideMission111Workflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'sideMission111'), sideMission111Workflow
  })),
  setTitleCardWorkflow: (titleCardWorkflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'titleCard'), titleCardWorkflow
  })),
  setSummaryStatsWorkflow: (summaryStatsWorkflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'summaryStats'), summaryStatsWorkflow
  })),
  setRestorationWorkflow: (restoreMissingPokemonWorkflow) => set(state => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'restoreMissingPokemon'), restoreMissingPokemonWorkflow
  })),
  setShakingTreesWorkflow: (shakingTreesWorkflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'shakingTrees'), shakingTreesWorkflow
  })),
  setHeldItemChanceWorkflow: (heldItemChanceWorkflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'heldItemChance'), heldItemChanceWorkflow
  })),
  setGameOptionsWorkflow: (gameOptionsWorkflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'gameOptions'), gameOptionsWorkflow
  })),
  setObedienceWorkflow: (obedienceWorkflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'obedience'), obedienceWorkflow
  })),
  setMarnieBoostsWorkflow: (marnieBoostsWorkflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'marnieBoosts'), marnieBoostsWorkflow
  })),
  setDynamicGymLeadersWorkflow: (dynamicGymLeadersWorkflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'dynamicGymLeaders'), dynamicGymLeadersWorkflow
  })),
  setPokemonFollowersWorkflow: (pokemonFollowersWorkflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'pokemonFollowers'), pokemonFollowersWorkflow
  })),
  setWeathermanWorkflow: (weathermanWorkflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'weatherman'), weathermanWorkflow
  })),
  setMoveRestorationWorkflow: (moveRestorationWorkflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'moveRestoration'), moveRestorationWorkflow
  })),
  setRaidDensWorkflow: (raidDensWorkflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'raidDens'), raidDensWorkflow
  })),
  setPokeJobsWorkflow: (pokeJobsWorkflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'pokeJobs'), pokeJobsWorkflow
  })),
  setYCommWorkflow: (yCommWorkflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'yComm'), yCommWorkflow
  })),
  setMysteryGiftWorkflow: (workflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'mysteryGift'), mysteryGiftWorkflow: workflow
  })),
  setRoyalGiftWorkflow: (workflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'royalGift'), royalGiftWorkflow: workflow
  })),
  setFixAiFlagsWorkflow: (fixAiFlagsWorkflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'fixAiFlags'), fixAiFlagsWorkflow
  })),
  setTrainerWhiteoutWorkflow: (trainerWhiteoutWorkflow) => set((state) => ({
    activeSection: resolveWorkflowLoadSection(state.activeSection, 'trainerWhiteout'), trainerWhiteoutWorkflow
  })),
  setHabitatCoordinatesWorkflow: (habitatCoordinatesWorkflow) =>
    set((state) => ({
      activeSection: resolveWorkflowLoadSection(state.activeSection, 'habitatCoordinates'),
      habitatCoordinatesWorkflow
    })),
  setEncountersWorkflow: (encountersWorkflow) =>
    set((state) => {
      encountersWorkflow = mergeEncountersWorkflow(state.encountersWorkflow, encountersWorkflow);
      const selectedEncounterTableId = resolveSelectedEncounterTableId(
        encountersWorkflow,
        state.selectedEncounterTableId
      );
      const selectedTable = encountersWorkflow.tables.find(
        (table) => table.tableId === selectedEncounterTableId
      );
      const selectedEncounterSlot = selectedTable?.slots.some(
        (slot) => slot.slot === state.selectedEncounterSlot
      )
        ? state.selectedEncounterSlot
        : (selectedTable?.slots[0]?.slot ?? null);

      return {
        activeSection: resolveWorkflowLoadSection(state.activeSection, 'encounters'),
        encounterSearchText: '',
        encountersWorkflow,
        selectedEncounterSlot,
        selectedEncounterTableId
      };
    }),
  setTeraRaidsWorkflow: (incoming) =>
    set((state) => {
      const teraRaidsWorkflow = mergeTeraRaidsWorkflow(state.teraRaidsWorkflow, incoming);
      const selectedTeraRaidRecordId = teraRaidsWorkflow.raids.some(
        (raid) => raid.recordId === state.selectedTeraRaidRecordId
      )
        ? state.selectedTeraRaidRecordId
        : (teraRaidsWorkflow.raids[0]?.recordId ?? null);

      return {
        activeSection: resolveWorkflowLoadSection(state.activeSection, 'teraRaids'),
        selectedTeraRaidRecordId,
        teraRaidSearchText: '',
        teraRaidsWorkflow
      };
    }),
  setRaidBattlesWorkflow: (incoming) =>
    set((state) => {
      const raidBattlesWorkflow = mergeRaidBattlesWorkflow(state.raidBattlesWorkflow, incoming);
      const selectedRaidBattleTableId = raidBattlesWorkflow.tables.some(
        (table) => table.tableId === state.selectedRaidBattleTableId
      )
        ? state.selectedRaidBattleTableId
        : (raidBattlesWorkflow.tables[0]?.tableId ?? null);

      return {
        activeSection: resolveWorkflowLoadSection(state.activeSection, 'raidBattles'),
        raidBattlesWorkflow,
        selectedRaidBattleTableId
      };
    }),
  setRaidRewardsWorkflow: (raidRewardsWorkflow) =>
    set((state) => {
      const selectedRaidRewardTableId = raidRewardsWorkflow.tables.some(
        (table) => table.tableId === state.selectedRaidRewardTableId
      )
        ? state.selectedRaidRewardTableId
        : (raidRewardsWorkflow.tables[0]?.tableId ?? null);

      return {
        activeSection: resolveWorkflowLoadSection(state.activeSection, 'raidRewards'),
        raidRewardsWorkflow,
        selectedRaidRewardTableId
      };
    }),
  setRaidBonusRewardsWorkflow: (raidBonusRewardsWorkflow) =>
    set((state) => {
      const selectedRaidBonusRewardTableId = raidBonusRewardsWorkflow.tables.some(
        (table) => table.tableId === state.selectedRaidBonusRewardTableId
      )
        ? state.selectedRaidBonusRewardTableId
        : (raidBonusRewardsWorkflow.tables[0]?.tableId ?? null);

      return {
        activeSection: resolveWorkflowLoadSection(state.activeSection, 'raidBonusRewards'),
        raidBonusRewardsWorkflow,
        selectedRaidBonusRewardTableId
      };
    }),
  setPlacementWorkflow: (placementWorkflow) =>
    set((state) => {
      placementWorkflow = mergePlacementWorkflow(state.placementWorkflow, placementWorkflow);
      const selectedPlacementObjectId = placementWorkflow.objects.some(
        (placedObject) => placedObject.objectId === state.selectedPlacementObjectId
      )
        ? state.selectedPlacementObjectId
        : (placementWorkflow.objects[0]?.objectId ?? null);

      return {
        activeSection: resolveWorkflowLoadSection(state.activeSection, 'placement'),
        placementSearchText: '',
        placementWorkflow,
        selectedPlacementObjectId
      };
    }),
  setPlacementWorkflowPage: (placementWorkflow) =>
    set((state) => {
      const selectedPlacementObjectId = placementWorkflow.objects.some(
        (placedObject) => placedObject.objectId === state.selectedPlacementObjectId
      )
        ? state.selectedPlacementObjectId
        : (placementWorkflow.objects[0]?.objectId ?? null);

      return {
        placementWorkflow,
        selectedPlacementObjectId
      };
    }),
  setBehaviorWorkflow: (incoming) =>
    set((state) => {
      const behaviorWorkflow = mergeBehaviorWorkflow(state.behaviorWorkflow, incoming);
      const entries = 'resources' in behaviorWorkflow ? behaviorWorkflow.resources : behaviorWorkflow.entries;
      const selectedBehaviorEntryId = entries.some(
        (entry) => entry.entryId === state.selectedBehaviorEntryId
      )
        ? state.selectedBehaviorEntryId
        : (entries[0]?.entryId ?? null);

      return {
        activeSection: resolveWorkflowLoadSection(state.activeSection, 'behavior'),
        behaviorWorkflow,
        selectedBehaviorEntryId
      };
    }),
  setFlagworkSaveWorkflow: (flagworkSaveWorkflow) =>
    set((state) => {
      const selectedFlagId = flagworkSaveWorkflow.flags.some(
        (flag) => flag.flagId === state.selectedFlagId
      )
        ? state.selectedFlagId
        : (flagworkSaveWorkflow.flags[0]?.flagId ?? null);
      const selectedSaveBlockId = flagworkSaveWorkflow.saveBlocks.some(
        (saveBlock) => saveBlock.blockId === state.selectedSaveBlockId
      )
        ? state.selectedSaveBlockId
        : (flagworkSaveWorkflow.saveBlocks[0]?.blockId ?? null);

      return {
        activeSection: resolveWorkflowLoadSection(state.activeSection, 'flagworkSave'),
        flagworkSaveSearchText: '',
        flagworkSaveWorkflow,
        selectedFlagId,
        selectedSaveBlockId
      };
    }),
  setBagHookWorkflow: (bagHookWorkflow) =>
    set((state) => {
      const selectedBagHookSlot = bagHookWorkflow.slots.some(
        (slot) => slot.slot === state.selectedBagHookSlot
      )
        ? state.selectedBagHookSlot
        : (bagHookWorkflow.slots[0]?.slot ?? null);

      return {
        activeSection: resolveWorkflowLoadSection(state.activeSection, 'bagHook'),
        bagHookWorkflow,
        selectedBagHookSlot
      };
    }),
  setCatchCapWorkflow: (catchCapWorkflow) =>
    set((state) => {
      const selectedCatchCapBadgeCount = catchCapWorkflow.caps.some(
        (cap) => cap.badgeCount === state.selectedCatchCapBadgeCount
      )
        ? state.selectedCatchCapBadgeCount
        : (catchCapWorkflow.caps[0]?.badgeCount ?? null);

      return {
        activeSection: resolveWorkflowLoadSection(state.activeSection, 'catchCap'),
        catchCapWorkflow,
        selectedCatchCapBadgeCount
      };
    }),
  setHyperTrainingWorkflow: (hyperTrainingWorkflow) =>
    set((state) => ({
      activeSection: resolveWorkflowLoadSection(state.activeSection, 'hyperTraining'),
      hyperTrainingWorkflow
    })),
  setShinyRateWorkflow: (shinyRateWorkflow) =>
    set((state) => ({
      activeSection: resolveWorkflowLoadSection(state.activeSection, 'shinyRate'),
      shinyRateWorkflow
    })),
  setTypeChartWorkflow: (typeChartWorkflow) =>
    set((state) => ({
      activeSection: resolveWorkflowLoadSection(state.activeSection, 'typeChart'),
      typeChartWorkflow
    })),
  setAngeFightWorkflow: (angeFightWorkflow) =>
    set((state) => ({
      activeSection: resolveWorkflowLoadSection(state.activeSection, 'angeFight'),
      angeFightWorkflow
    })),
  setFairyGymBoostsWorkflow: (fairyGymBoostsWorkflow) =>
    set((state) => ({
      activeSection: resolveWorkflowLoadSection(state.activeSection, 'fairyGymBoosts'),
      fairyGymBoostsWorkflow
    })),
  setFashionUnlockWorkflow: (fashionUnlockWorkflow) =>
    set((state) => ({
      activeSection: resolveWorkflowLoadSection(state.activeSection, 'fashionUnlock'),
      fashionUnlockWorkflow
    })),
  setIvScreenWorkflow: (ivScreenWorkflow) =>
    set((state) => ({
      activeSection: resolveWorkflowLoadSection(state.activeSection, 'ivScreen'),
      ivScreenWorkflow
    })),
  setGymUniformRemovalWorkflow: (gymUniformRemovalWorkflow) =>
    set((state) => ({
      activeSection: resolveWorkflowLoadSection(state.activeSection, 'gymUniformRemoval'),
      gymUniformRemovalWorkflow
    })),
  setHyperspaceBypassWorkflow: (hyperspaceBypassWorkflow) => set((state) => ({ activeSection: resolveWorkflowLoadSection(state.activeSection, 'hyperspaceBypass'), hyperspaceBypassWorkflow })),
  setExeFsPatchWorkflow: (exeFsPatchWorkflow) =>
    set((state) => {
      const selectedExeFsPatchId = exeFsPatchWorkflow.patches.some(
        (patch) => patch.patchId === state.selectedExeFsPatchId
      )
        ? state.selectedExeFsPatchId
        : (exeFsPatchWorkflow.patches[0]?.patchId ?? null);
      const selectedExeFsCheckId = exeFsPatchWorkflow.checks.some(
        (check) => check.checkId === state.selectedExeFsCheckId
      )
        ? state.selectedExeFsCheckId
        : (exeFsPatchWorkflow.checks[0]?.checkId ?? null);

      return {
        activeSection: resolveWorkflowLoadSection(state.activeSection, 'exefsPatches'),
        exeFsPatchWorkflow,
        selectedExeFsCheckId,
        selectedExeFsPatchId
      };
    }),
  setRoyalCandyWorkflow: (royalCandyWorkflow) =>
    set((state) => {
      const selectedRoyalCandyWorkflowId = royalCandyWorkflow.workflows.some(
        (workflow) => workflow.workflowId === state.selectedRoyalCandyWorkflowId
      )
        ? state.selectedRoyalCandyWorkflowId
        : (royalCandyWorkflow.workflows[0]?.workflowId ?? null);
      const selectedRoyalCandyCheckId = royalCandyWorkflow.checks.some(
        (check) => check.checkId === state.selectedRoyalCandyCheckId
      )
        ? state.selectedRoyalCandyCheckId
        : (royalCandyWorkflow.checks[0]?.checkId ?? null);

      return {
        activeSection: resolveWorkflowLoadSection(state.activeSection, 'royalCandy'),
        royalCandyWorkflow,
        selectedRoyalCandyCheckId,
        selectedRoyalCandyWorkflowId
      };
    }),
  setStartingItemsWorkflow: (startingItemsWorkflow) =>
    set((state) => {
      const selectedStartingItemSlot = startingItemsWorkflow.grants.some(
        (grant) => grant.slot === state.selectedStartingItemSlot
      )
        ? state.selectedStartingItemSlot
        : (startingItemsWorkflow.grants[0]?.slot ?? null);

      return {
        activeSection: resolveWorkflowLoadSection(state.activeSection, 'startingItems'),
        selectedStartingItemSlot,
        startingItemsWorkflow
      };
    }),
  setNpcItemGiftWorkflow: (npcItemGiftWorkflow) =>
    set((state) => ({ activeSection: resolveWorkflowLoadSection(state.activeSection, 'npcItemGift'), npcItemGiftWorkflow })),
  setBattleCafeRewardsWorkflow: (battleCafeRewardsWorkflow) =>
    set((state) => ({
      activeSection: resolveWorkflowLoadSection(state.activeSection, 'battleCafeRewards'),
      battleCafeRewardsWorkflow
    })),
  setSpreadsheetImportWorkflow: (spreadsheetImportWorkflow) =>
    set((state) => {
      const selectedSpreadsheetImportProfileId = spreadsheetImportWorkflow.profiles.some(
        (profile) => profile.profileId === state.selectedSpreadsheetImportProfileId
      )
        ? state.selectedSpreadsheetImportProfileId
        : (spreadsheetImportWorkflow.profiles[0]?.profileId ?? null);

      return {
        activeSection: resolveWorkflowLoadSection(state.activeSection, 'spreadsheetImport'),
        selectedSpreadsheetImportProfileId,
        spreadsheetImportPreview: null,
        spreadsheetImportSearchText: '',
        spreadsheetImportWorkflow
      };
    }),
  setSelectedGame: (selectedGame) =>
    set({
      ...createProjectSessionResetState(),
      draftPaths: {
        ...createEmptyProjectPathDraftValues(),
        selectedGame
      }
    }),
  setWorkflows: (workflows) => set({ workflows })
}));

function loadProjectPathDraft(): ProjectPathDraft {
  const emptyDraft = createEmptyProjectPathDraft();

  if (typeof window === 'undefined') {
    return emptyDraft;
  }

  try {
    const storedValue = window.localStorage.getItem(projectPathDraftStorageKey);

    if (!storedValue || storedValue.length > maximumLegacyProjectPathStorageCharacters) {
      return emptyDraft;
    }

    const parsedValue = JSON.parse(storedValue) as Partial<ProjectPathDraft>;

    return {
      baseExeFsPath: typeof parsedValue.baseExeFsPath === 'string' ? parsedValue.baseExeFsPath : '',
      baseRomFsPath:
        typeof parsedValue.baseRomFsPath === 'string' ? parsedValue.baseRomFsPath : '',
      outputRootPath:
        typeof parsedValue.outputRootPath === 'string' ? parsedValue.outputRootPath : '',
      pokemonLegendsZASupportFolderPath: typeof parsedValue.pokemonLegendsZASupportFolderPath === 'string' ? parsedValue.pokemonLegendsZASupportFolderPath : '',
      pokemonLegendsArceusSupportFolderPath: typeof parsedValue.pokemonLegendsArceusSupportFolderPath === 'string' ? parsedValue.pokemonLegendsArceusSupportFolderPath : '',
      saveFilePath: typeof parsedValue.saveFilePath === 'string' ? parsedValue.saveFilePath : '',
      scarletVioletSupportFolderPath: typeof parsedValue.scarletVioletSupportFolderPath === 'string' ? parsedValue.scarletVioletSupportFolderPath : '',
      selectedGame: null
    };
  } catch {
    return emptyDraft;
  }
}

function loadValidatedProjectPathCache(): ValidatedProjectPathCache {
  if (typeof window === 'undefined') {
    return {};
  }

  try {
    const storedValue = window.localStorage.getItem(validatedProjectPathCacheStorageKey);

    if (!storedValue || storedValue.length > maximumLegacyProjectPathStorageCharacters) {
      return {};
    }

    const parsedValue = JSON.parse(storedValue) as Partial<
      Record<ProjectGame, Partial<ProjectPathDraftValues>>
    >;

    const cache: ValidatedProjectPathCache = {};
    const shieldPaths = coerceProjectPathDraftValues(parsedValue.shield);
    const swordPaths = coerceProjectPathDraftValues(parsedValue.sword);
    const scarletPaths = coerceProjectPathDraftValues(parsedValue.scarlet);
    const violetPaths = coerceProjectPathDraftValues(parsedValue.violet);
    const zaPaths = coerceProjectPathDraftValues(parsedValue.za);

    if (shieldPaths) {
      cache.shield = shieldPaths;
    }

    if (swordPaths) {
      cache.sword = swordPaths;
    }

    if (scarletPaths) {
      cache.scarlet = scarletPaths;
    }

    if (violetPaths) {
      cache.violet = violetPaths;
    }

    if (zaPaths) {
      cache.za = zaPaths;
    }

    return cache;
  } catch {
    return {};
  }
}

export function readLegacyProjectPathState() {
  return {
    draft: loadProjectPathDraft(),
    validatedByGame: loadValidatedProjectPathCache()
  };
}
export function clearLegacyProjectPathState() {
  clearLegacyProjectPathDraft();
  clearLegacyValidatedProjectPathCache();
}

export function clearLegacyProjectPathDraft() {
  if (typeof window === 'undefined') {
    return;
  }
  window.localStorage.removeItem(projectPathDraftStorageKey);
}

export function clearLegacyValidatedProjectPathCache() {
  if (typeof window === 'undefined') {
    return;
  }
  window.localStorage.removeItem(validatedProjectPathCacheStorageKey);
}

function createEmptyProjectPathDraft(): ProjectPathDraft {
  return {
    ...createEmptyProjectPathDraftValues(),
    selectedGame: null
  };
}

function createEmptyProjectPathDraftValues(): ProjectPathDraftValues {
  return {
    baseExeFsPath: '',
    baseRomFsPath: '',
    outputRootPath: '',
    pokemonLegendsZASupportFolderPath: '',
    pokemonLegendsArceusSupportFolderPath: '',
    saveFilePath: '',
    scarletVioletSupportFolderPath: ''
  };
}

function normalizeProjectPathDraft(draftPaths: ProjectPathDraft): ProjectPathDraft {
  return {
    baseExeFsPath: draftPaths.baseExeFsPath,
    baseRomFsPath: draftPaths.baseRomFsPath,
    outputRootPath: draftPaths.outputRootPath,
    pokemonLegendsZASupportFolderPath: draftPaths.pokemonLegendsZASupportFolderPath,
    pokemonLegendsArceusSupportFolderPath: draftPaths.pokemonLegendsArceusSupportFolderPath,
    saveFilePath: draftPaths.saveFilePath,
    scarletVioletSupportFolderPath: draftPaths.scarletVioletSupportFolderPath,
    selectedGame: draftPaths.selectedGame
  };
}

function coerceProjectPathDraftValues(
  draftPaths: Partial<ProjectPathDraftValues> | null | undefined
): ProjectPathDraftValues | undefined {
  if (!draftPaths) {
    return undefined;
  }

  return {
    baseExeFsPath : typeof draftPaths.baseExeFsPath === 'string'
                        ? draftPaths.baseExeFsPath
                        : '',
    baseRomFsPath : typeof draftPaths.baseRomFsPath === 'string'
                        ? draftPaths.baseRomFsPath
                        : '',
    outputRootPath : typeof draftPaths.outputRootPath === 'string'
                         ? draftPaths.outputRootPath
                         : '',
    pokemonLegendsZASupportFolderPath :
        typeof draftPaths.pokemonLegendsZASupportFolderPath === 'string'
            ? draftPaths.pokemonLegendsZASupportFolderPath
            : '',
    pokemonLegendsArceusSupportFolderPath: typeof draftPaths.pokemonLegendsArceusSupportFolderPath === 'string' ? draftPaths.pokemonLegendsArceusSupportFolderPath : '',
    saveFilePath : typeof draftPaths.saveFilePath === 'string'
                       ? draftPaths.saveFilePath
                       : '',
    scarletVioletSupportFolderPath :
        typeof draftPaths.scarletVioletSupportFolderPath === 'string'
            ? draftPaths.scarletVioletSupportFolderPath
            : ''
  };
}
