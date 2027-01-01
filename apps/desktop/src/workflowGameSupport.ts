/* SPDX-License-Identifier: GPL-3.0-only */
import {
  type BagHookWorkflow,
  type BehaviorWorkflow,
  type CatchCapWorkflow,
  type DynamaxAdventuresWorkflow,
  type EncountersWorkflow,
  type ExeFsPatchWorkflow,
  type FlagworkSaveWorkflow,
  type GiftPokemonWorkflow,
  type HyperTrainingWorkflow,
  type ItemsWorkflow,
  type IvScreenWorkflow,
  type ModMergerWorkflow,
  type MovesWorkflow,
  type PlacementWorkflow,
  type PokemonWorkflow,
  type ProjectGame,
  type RaidBattlesWorkflow,
  type RaidRewardsWorkflow,
  type RentalPokemonWorkflow,
  type RoyalCandyWorkflow,
  type ShopsWorkflow,
  type SpreadsheetImportWorkflow,
  type StartingItemsWorkflow,
  type StaticEncountersWorkflow,
  type SvModMergerWorkflow,
  type TeraRaidsWorkflow,
  type TextWorkflow,
  type TradePokemonWorkflow,
  type TrainersWorkflow,
  type TypeChartWorkflow,
  type ZaModMergerWorkflow,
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
import { type HyperspaceBypassWorkflow } from './bridge/hyperspaceBypassContracts';
import { type FairyGymBoostsWorkflow } from './bridge/fairyGymBoostsContracts';
import { type NpcItemGiftWorkflow } from './bridge/npcItemGiftContracts';
import { type ShinyRateWorkflow } from './bridge/shinyRateContracts';
import { type TmMachineControlsWorkflow } from './bridge/tmMachineControlsContracts';
import { type TrainerPoolsWorkflow } from './bridge/trainerPoolsContracts';
import { type WorkbenchSection } from './workbenchStore';
import {
  getWorkbenchCapabilityRegistration,
  hiddenWorkflowSectionIds,
  isCapabilityRegisteredForGame,
  isRegisteredWorkbenchSection,
  readOnlyViewerSectionIds,
  standaloneWorkflowSectionIds
} from './workbench/capabilityRegistry';

export { readOnlyViewerSectionIds, standaloneWorkflowSectionIds } from './workbench/capabilityRegistry';

export type WorkflowNavigationGroup = {
  id:
    | 'viewers'
    | 'editors'
    | 'encountersPokemonSources'
    | 'mainMissions'
    | 'sideMissions'
    | 'economy'
    | 'tools'
    | 'hooks'
    | 'advancedEditors'
    | 'betaEditors';
  label: string;
  labelKey?: string;
  games?: readonly ProjectGame[];
  sectionIds: WorkbenchSection[];
};

export const workflowNavigationGroups: WorkflowNavigationGroup[] = [
  { id: 'viewers', label: 'Viewers', sectionIds: ['flagworkSave'] },
  {
    id: 'editors',
    label: 'Editors',
    sectionIds: ['pokemon', 'behavior', 'trainers', 'starmobiles', 'starBarrage', 'trainerPools', 'moves', 'items', 'placement', 'text']
  },
  {
    id: 'encountersPokemonSources',
    label: 'Encounters & Pokemon Sources',
    sectionIds: [
      'encounters',
      'outbreaks',
      'distortions',
      'weather',
      'habitatCoordinates',
      'staticEncounters',
      'giftPokemon',
      'snacksworth',
      'tradePokemon',
      'rentalPokemon',
      'teraRaids',
      'raidBattles'
    ]
  },
  {
    id: 'mainMissions',
    label: 'Main Missions',
    labelKey: 'workbench.navigation.mainMissions',
    games: ['za'],
    sectionIds: ['mainMission20', 'mainMission35', 'endgameScenes']
  },
  {
    id: 'sideMissions',
    label: 'Side Missions',
    labelKey: 'workbench.navigation.sideMissions',
    games: ['za'],
    sectionIds: ['sideMission70', 'sideMission96', 'sideMission103', 'sideMission104', 'sideMission111']
  },
  {
    id: 'economy',
    label: 'Economy',
    sectionIds: ['bbqRewards', 'supportBoard', 'shops', 'crafting', 'pokemonDrops', 'research', 'battleCafeRewards', 'tmMachineControls', 'raidRewards', 'raidBonusRewards']
  },
  { id: 'tools', label: 'Tools', sectionIds: ['modelViewer', 'soundStudio', 'fashionCatalog', 'fpsPatch', 'profanityFilter', 'raidDens', 'fixAiFlags', 'randomizer', 'gameDump', 'spreadsheetImport', 'modMerger'] },
  { id: 'hooks', label: 'Hooks', sectionIds: ['bagHook', 'cameraHook'] },
  {
    id: 'advancedEditors',
    label: 'Advanced Editors',
    sectionIds: [
      'royalCandy',
      'startingItems',
      'npcItemGift',
      'catchCap',
      'obedience',
      'pokeJobs',
      'yComm',
      'mysteryGift',
      'royalGift',
      'ivScreen',
      'summaryStats',
      'hyperTraining',
      'shinyRate',
      'typeChart',
      'dexLayout',
      'angeFight',
      'titleCard',
      'fairyGymBoosts',
      'marnieBoosts',
      'dynamicGymLeaders',
      'pokemonFollowers',
      'weatherman',
      'moveRestoration',
      'shakingTrees',
  'restoreMissingPokemon',
      'heldItemChance',
      'battleItems',
      'gameOptions',
      'gameplayRules',
      'gameplaySettings',
      'fashionUnlock',
      'gymUniformRemoval',
      'hyperspaceBypass',
      'dynamaxAdventures'
    ]
  },
  {
    id: 'betaEditors',
    label: 'Beta Editors',
    labelKey: 'workbench.navigation.betaEditors',
    sectionIds: ['cameraControl', 'trainerWhiteout', 'trainerDynamax', 'titanSwapper']
  }
];

export function canAccessWorkflowSectionForHealth(
  section: WorkbenchSection,
  canOpenReadOnlyWorkflows: boolean,
  canOpenEditableWorkflows: boolean
) {
  if (section === 'gameplaySettings' || section === 'cameraControl' || section === 'battleItems' || section === 'cameraHook' || section === 'modMerger') {
    return true;
  }

  return (
    canOpenEditableWorkflows ||
    (canOpenReadOnlyWorkflows && readOnlyViewerSectionIds.has(section))
  );
}

export const scarletVioletAdvancedEditorSectionIds = new Set<WorkbenchSection>([
  'typeChart',
  'fashionUnlock',
  'hyperspaceBypass'
]);

export const scarletVioletAdvancedEditorDomains = new Set([
  'workflow.typeChart',
  'workflow.fashionUnlock',
  'workflow.hyperspaceBypass'
]);

export const sharedStagedEditorSectionIds = new Set<WorkbenchSection>([
  'dynamaxAdventures',
  'modelViewer',
  'pokemon',
  'trainers',
  'bbqRewards',
  'supportBoard',
  'snacksworth',
  'starmobiles',
  'starBarrage',
  'titanSwapper',
  'mainMission20',
  'sideMission70',
  'mainMission35',
  'sideMission96',
  'endgameScenes',
  'sideMission103',
  'sideMission104',
  'sideMission111',
  'titleCard',
  'summaryStats',
  'marnieBoosts',
  'dynamicGymLeaders',
  'pokemonFollowers',
  'weatherman',
  'moveRestoration',
  'shakingTrees',
  'restoreMissingPokemon',
  'heldItemChance',
  'gameOptions',
  'obedience',
  'raidDens',
  'pokeJobs',
  'yComm',
  'mysteryGift',
  'royalGift',
  'fixAiFlags',
  'trainerWhiteout',
  'moves',
  'items',
  'placement',
  'behavior',
  'encounters',
  'teraRaids',
  'staticEncounters',
  'giftPokemon',
  'tradePokemon',
  'rentalPokemon',
  'raidBattles',
  'shops',
  'crafting',
  'pokemonDrops',
  'research',
  'outbreaks',
  'distortions',
  'weather',
  'gameplayRules',
  'tmMachineControls',
  'raidRewards',
  'raidBonusRewards',
  'text'
]);

export const sharedStagedEditorDomains = new Set([
  'workflow.dynamaxAdventures',
  'workflow.modelTextures',
  'workflow.pokemon',
  'workflow.trainers',
  'workflow.bbqRewards',
  'workflow.supportBoard',
  'workflow.snacksworth',
  'workflow.starmobiles',
  'workflow.starBarrage',
  'workflow.titan-swapper',
  'workflow.main-mission-20',
  'workflow.summaryStats',
  'workflow.marnieBoosts',
  'workflow.dynamicGymLeaders',
  'workflow.pokemonFollowers',
  'workflow.weatherman',
  'workflow.moveRestoration',
  'workflow.shakingTrees',
  'workflow.restoreMissingPokemon',
  'workflow.heldItemChance',
  'workflow.gameOptions',
  'workflow.obedience',
  'workflow.raidDens',
  'workflow.pokeJobs',
  'workflow.yComm',
  'workflow.customGifts',
  'workflow.trainerWhiteout',
  'workflow.battleEffects',
  'workflow.moves',
  'workflow.items',
  'workflow.placement',
  'workflow.behavior',
  'workflow.encounters',
  'workflow.outbreaks',
  'workflow.distortions',
  'workflow.weather',
  'workflow.gameplayRules',
  'workflow.teraRaids',
  'workflow.staticEncounters',
  'workflow.giftPokemon',
  'workflow.tradePokemon',
  'workflow.rentalPokemon',
  'workflow.raidBattles',
  'workflow.shops',
  'workflow.tmMachineControls',
  'workflow.raidRewards',
  'workflow.raidBonusRewards',
  'workflow.text'
]);

export function isSharedStagedEditorSection(
  section: WorkbenchSection,
  game: ProjectGame | null | undefined
) {
  return (sharedStagedEditorSectionIds.has(section) || game === 'pla' && section === 'typeChart')
    && isWorkflowSupportedForGame(section, game);
}

export function isSharedStagedEditorDomain(domain: string, game: ProjectGame | null | undefined) {
  return sharedStagedEditorDomains.has(domain) || game === 'pla' && domain === 'workflow.typeChart';
}

export function isScarletVioletAdvancedEditorSection(
  section: WorkbenchSection | null,
  game: ProjectGame | null | undefined
) {
  return (
    section !== null &&
    isScarletVioletGame(game) &&
    scarletVioletAdvancedEditorSectionIds.has(section)
  );
}

export type LoadedWorkflowStateBySection = {
  angeFightWorkflow: AngeFightWorkflow | null;
  bagHookWorkflow: BagHookWorkflow | null;
  battleCafeRewardsWorkflow: BattleCafeRewardsWorkflow | null;
  behaviorWorkflow: BehaviorWorkflow | null;
  catchCapWorkflow: CatchCapWorkflow | null;
  dynamaxAdventuresWorkflow: DynamaxAdventuresWorkflow | null;
  encountersWorkflow: EncountersWorkflow | null;
  exeFsPatchWorkflow: ExeFsPatchWorkflow | null;
  fairyGymBoostsWorkflow: FairyGymBoostsWorkflow | null;
  fashionUnlockWorkflow: FashionUnlockWorkflow | null;
  fashionCatalogWorkflow: FashionCatalogWorkflow | null;
  flagworkSaveWorkflow: FlagworkSaveWorkflow | null;
  giftPokemonWorkflow: GiftPokemonWorkflow | null;
  gymUniformRemovalWorkflow: GymUniformRemovalWorkflow | null;
  hyperTrainingWorkflow: HyperTrainingWorkflow | null;
  hyperspaceBypassWorkflow: HyperspaceBypassWorkflow | null;
  itemsWorkflow: ItemsWorkflow | null;
  ivScreenWorkflow: IvScreenWorkflow | null;
  modMergerWorkflow: ModMergerWorkflow | null;
  movesWorkflow: MovesWorkflow | null;
  npcItemGiftWorkflow: NpcItemGiftWorkflow | null;
  placementWorkflow: PlacementWorkflow | null;
  pokemonWorkflow: PokemonWorkflow | null;
  raidBattlesWorkflow: RaidBattlesWorkflow | null;
  raidBonusRewardsWorkflow: RaidRewardsWorkflow | null;
  raidRewardsWorkflow: RaidRewardsWorkflow | null;
  rentalPokemonWorkflow: RentalPokemonWorkflow | null;
  royalCandyWorkflow: RoyalCandyWorkflow | null;
  selectedGame: ProjectGame | null;
  shinyRateWorkflow: ShinyRateWorkflow | null;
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
  spreadsheetImportWorkflow: SpreadsheetImportWorkflow | null;
  startingItemsWorkflow: StartingItemsWorkflow | null;
  staticEncountersWorkflow: StaticEncountersWorkflow | null;
  svModMergerWorkflow: SvModMergerWorkflow | null;
  teraRaidsWorkflow: TeraRaidsWorkflow | null;
  textWorkflow: TextWorkflow | null;
  tradePokemonWorkflow: TradePokemonWorkflow | null;
  trainersWorkflow: TrainersWorkflow | null;
  trainerPoolsWorkflow: TrainerPoolsWorkflow | null;
  typeChartWorkflow: TypeChartWorkflow | null;
  zaModMergerWorkflow: ZaModMergerWorkflow | null;
};

export function isScarletVioletGame(game: ProjectGame | null | undefined) {
  return game === 'scarlet' || game === 'violet';
}

export function isPokemonLegendsZAGame(game: ProjectGame | null | undefined) {
  return game === 'za';
}

export function isTrinityCacheGame(game: ProjectGame | null | undefined) {
  return isScarletVioletGame(game) || isPokemonLegendsZAGame(game);
}

export function isWorkflowSupportedForGame(
  section: WorkbenchSection,
  game: ProjectGame | null | undefined
) {
  return isWorkflowSection(section) && isCapabilityRegisteredForGame(section, game);
}

export function getGameScopedWorkflowSummaries(
  workflows: WorkflowSummary[],
  game: ProjectGame | null | undefined
) {
  return workflows.filter((workflow): workflow is WorkflowSummary & { id: WorkbenchSection } => {
    if (!isRegisteredWorkbenchSection(workflow.id)) {
      return false;
    }

    return (
      isWorkflowSupportedForGame(workflow.id, game) &&
      !hiddenWorkflowSectionIds.has(workflow.id)
    );
  });
}

export function getLoadedWorkflowStateForSection(
  section: WorkbenchSection,
  state: LoadedWorkflowStateBySection
) {
  switch (section) {
    case 'angeFight':
      return state.angeFightWorkflow !== null;
    case 'bagHook':
      return state.bagHookWorkflow !== null;
    case 'battleCafeRewards':
      return state.battleCafeRewardsWorkflow !== null;
    case 'behavior':
      return state.behaviorWorkflow !== null;
    case 'catchCap':
      return state.catchCapWorkflow !== null;
    case 'dynamaxAdventures':
      return state.dynamaxAdventuresWorkflow !== null;
    case 'dexLayout':
      return state.pokemonWorkflow !== null;
    case 'encounters':
      return state.encountersWorkflow !== null;
    case 'exefsPatches':
      return state.exeFsPatchWorkflow !== null;
    case 'fairyGymBoosts':
      return state.fairyGymBoostsWorkflow !== null;
    case 'fashionUnlock':
      return state.fashionUnlockWorkflow !== null;
    case 'fashionCatalog':
      return state.fashionCatalogWorkflow !== null;
    case 'flagworkSave':
      return state.flagworkSaveWorkflow !== null;
    case 'giftPokemon':
      return state.giftPokemonWorkflow !== null;
    case 'gameplaySettings':
    case 'cameraControl':
    case 'battleItems':
    case 'cameraHook':
    case 'trainerDynamax':
    case 'modelViewer':
    case 'soundStudio':
      return true;
    case 'gymUniformRemoval':
      return state.gymUniformRemovalWorkflow !== null;
    case 'hyperTraining':
      return state.hyperTrainingWorkflow !== null;
    case 'hyperspaceBypass':
      return state.hyperspaceBypassWorkflow !== null;
    case 'items':
      return state.itemsWorkflow !== null;
    case 'ivScreen':
      return state.ivScreenWorkflow !== null;
    case 'modMerger':
      return true;
    case 'moves':
      return state.movesWorkflow !== null;
    case 'npcItemGift':
      return state.npcItemGiftWorkflow !== null;
    case 'placement':
      return state.placementWorkflow !== null;
    case 'pokemon':
      return state.pokemonWorkflow !== null;
    case 'raidBattles':
      return state.raidBattlesWorkflow !== null;
    case 'teraRaids':
      return state.teraRaidsWorkflow !== null;
    case 'raidBonusRewards':
      return state.raidBonusRewardsWorkflow !== null;
    case 'raidRewards':
      return state.raidRewardsWorkflow !== null;
    case 'rentalPokemon':
      return state.rentalPokemonWorkflow !== null;
    case 'royalCandy':
      return state.royalCandyWorkflow !== null;
    case 'shinyRate':
      return state.shinyRateWorkflow !== null;
    case 'shops':
      return state.shopsWorkflow !== null;
    case 'tmMachineControls':
      return state.tmMachineControlsWorkflow !== null;
    case 'bbqRewards':
      return state.bbqRewardsWorkflow !== null;
    case 'supportBoard':
      return state.supportBoardWorkflow !== null;
    case 'snacksworth':
      return state.snacksworthWorkflow !== null;
    case 'starmobiles':
      return state.starmobilesWorkflow !== null;
    case 'starBarrage':
      return state.starBarrageWorkflow !== null;
    case 'mainMission20':
      return state.mainMission20Workflow !== null;
    case 'sideMission70':
      return state.sideMission70Workflow !== null;
    case 'mainMission35':
      return state.mainMission35Workflow !== null;
    case 'sideMission96':
      return state.sideMission96Workflow !== null;
    case 'endgameScenes':
      return state.endgameScenesWorkflow !== null;
    case 'sideMission103':
      return state.sideMission103Workflow !== null;
    case 'sideMission104':
      return state.sideMission104Workflow !== null;
    case 'sideMission111':
      return state.sideMission111Workflow !== null;
    case 'titleCard':
      return state.titleCardWorkflow !== null;
    case 'titanSwapper':
      return state.titanSwapperWorkflow !== null;
    case 'summaryStats':
      return state.summaryStatsWorkflow !== null;
    case 'restoreMissingPokemon':
      return state.restoreMissingPokemonWorkflow !== null;
    case 'shakingTrees':
      return state.shakingTreesWorkflow !== null;
    case 'heldItemChance':
      return state.heldItemChanceWorkflow !== null;
    case 'gameOptions':
      return state.gameOptionsWorkflow !== null;
    case 'obedience':
      return state.obedienceWorkflow !== null;
    case 'marnieBoosts':
      return state.marnieBoostsWorkflow !== null;
    case 'dynamicGymLeaders':
      return state.dynamicGymLeadersWorkflow !== null;
    case 'pokemonFollowers':
      return state.pokemonFollowersWorkflow !== null;
    case 'weatherman':
      return state.weathermanWorkflow !== null;
    case 'moveRestoration':
      return state.moveRestorationWorkflow !== null;
    case 'raidDens':
      return state.raidDensWorkflow !== null;
    case 'pokeJobs':
      return state.pokeJobsWorkflow !== null;
    case 'yComm':
      return state.yCommWorkflow !== null;
    case 'mysteryGift':
      return state.mysteryGiftWorkflow !== null;
    case 'royalGift':
      return state.royalGiftWorkflow !== null;
    case 'fixAiFlags':
      return state.fixAiFlagsWorkflow !== null;
    case 'trainerWhiteout':
      return state.trainerWhiteoutWorkflow !== null;
    case 'habitatCoordinates':
      return state.habitatCoordinatesWorkflow !== null;
    case 'spreadsheetImport':
      return state.spreadsheetImportWorkflow !== null;
    case 'startingItems':
      return state.startingItemsWorkflow !== null;
    case 'staticEncounters':
      return state.staticEncountersWorkflow !== null;
    case 'text':
      return state.textWorkflow !== null;
    case 'tradePokemon':
      return state.tradePokemonWorkflow !== null;
    case 'trainers':
      return state.trainersWorkflow !== null;
    case 'trainerPools':
      return state.trainerPoolsWorkflow !== null;
    case 'typeChart':
      return state.typeChartWorkflow !== null;
    default:
      return false;
  }
}

export function isWorkflowSection(section: WorkbenchSection) {
  const navigationKind = getWorkbenchCapabilityRegistration(section).navigationKind;
  return navigationKind === 'workflow' || navigationKind === 'hidden';
}

export function resolveWorkflowDataSection(section: WorkbenchSection): WorkbenchSection {
  return section === 'dexLayout' ? 'pokemon' : section;
}

export function isWorkflowNavigationVisibleForGame(
  section: WorkbenchSection,
  game: ProjectGame | null | undefined,
  availableWorkflowSectionIds: ReadonlySet<WorkbenchSection>
) {
  return (
    !hiddenWorkflowSectionIds.has(section) &&
    isWorkflowSupportedForGame(section, game) &&
    (
      availableWorkflowSectionIds.has(resolveWorkflowDataSection(section)) ||
      standaloneWorkflowSectionIds.has(section)
    )
  );
}
