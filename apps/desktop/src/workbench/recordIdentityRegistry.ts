/* SPDX-License-Identifier: GPL-3.0-only */

import type { WorkbenchSection } from './workbenchSections';

export type RecordIdentityStability =
  | 'intrinsic'
  | 'fixedSchemaSlot'
  | 'sourceRevisionBound'
  | 'operationScoped'
  | 'notRecordScoped';

export type WorkbenchRecordIdentityRegistration = {
  basis: string;
  canNavigateAcrossSourceRevisions: boolean;
  canUseForStructuralMutation: boolean;
  section: WorkbenchSection;
  stability: RecordIdentityStability;
};

const registrations = {
  health: notRecordScoped('health'),
  workbench: notRecordScoped('workbench'),
  workflows: notRecordScoped('workflows'),
  items: intrinsic('items', 'stored item ID'),
  crafting: sourceRevisionBound('crafting', 'stored recipe ID and exact source revision'),
  pokemonDrops: sourceRevisionBound('pokemonDrops', 'stored drop group identity and exact source revision'),
  research: sourceRevisionBound('research', 'stored species and task slot or rank identity with exact source revision'),
  outbreaks: sourceRevisionBound('outbreaks', 'area, event group, fixed slot, and exact source revision'),
  distortions: sourceRevisionBound('distortions', 'area, encounter or item table, fixed slot, and exact source revision'),
  weather: sourceRevisionBound('weather', 'area identity and exact source revision'),
  gameplayRules: sourceRevisionBound('gameplayRules', 'setting group, fixed parameter key, and exact source revision'),
  pokemon: sourceRevisionBound('pokemon', 'personal-table row plus exact source revision'),
  dexLayout: intrinsic('dexLayout', 'stored species ID and dex kind'),
  moves: intrinsic('moves', 'stored move ID'),
  text: intrinsic('text', 'stored message key'),
  bbqRewards: sourceRevisionBound('bbqRewards', 'quest type, ID, difficulty and exact source revision'),
  supportBoard: sourceRevisionBound('supportBoard', 'stored service ID and exact source revision'),
  snacksworth: sourceRevisionBound('snacksworth', 'stored event ID and exact source revision'),
  starmobiles: sourceRevisionBound('starmobiles', 'physical boss row and exact source revision'),
  starBarrage: sourceRevisionBound('starBarrage', 'squad, phase, species, form, and exact source revision'),
  titanSwapper: sourceRevisionBound('titanSwapper', 'Titan phase label and exact source revision'),
  summaryStats: sourceRevisionBound('summaryStats', 'Summary setting and exact source revision'),
  trainers: intrinsic('trainers', 'stored trainer ID and fixed party slot'),
  trainerPools: fixedSchemaSlot('trainerPools', 'stored pool identity and fixed member slot'),
  fashionCatalog: sourceRevisionBound(
    'fashionCatalog',
    'catalog family, stored identity where present, and exact source revision'
  ),
  giftPokemon: sourceRevisionBound(
    'giftPokemon',
    'physical gift row plus exact source revision'
  ),
  tradePokemon: sourceRevisionBound(
    'tradePokemon',
    'physical trade row plus exact source revision'
  ),
  staticEncounters: sourceRevisionBound(
    'staticEncounters',
    'physical encounter row plus exact source revision'
  ),
  rentalPokemon: sourceRevisionBound(
    'rentalPokemon',
    'physical rental row plus exact source revision'
  ),
  dynamaxAdventures: sourceRevisionBound(
    'dynamaxAdventures',
    'physical Adventure row plus exact source revision'
  ),
  shops: sourceRevisionBound(
    'shops',
    'stored shop ID with inventory row identity bound to the exact source revision'
  ),
  battleCafeRewards: fixedSchemaSlot(
    'battleCafeRewards',
    'verified fixed reward row and owner columns'
  ),
  tmMachineControls: fixedSchemaSlot(
    'tmMachineControls',
    'verified executable control site'
  ),
  habitatCoordinates: sourceRevisionBound(
    'habitatCoordinates',
    'region cell binding plus exact source revision'
  ),
  encounters: sourceRevisionBound(
    'encounters',
    'stored table identity and physical slot plus exact source revision'
  ),
  teraRaids: sourceRevisionBound(
    'teraRaids',
    'source key and physical raid or reward row plus exact source revision'
  ),
  raidBattles: sourceRevisionBound(
    'raidBattles',
    'stored table identity and physical slot plus exact source revision'
  ),
  raidRewards: sourceRevisionBound(
    'raidRewards',
    'stored table identity and physical reward slot plus exact source revision'
  ),
  raidBonusRewards: sourceRevisionBound(
    'raidBonusRewards',
    'stored table identity and physical reward slot plus exact source revision'
  ),
  placement: sourceRevisionBound(
    'placement',
    'source member, object kind, and physical row plus exact source revision'
  ),
  behavior: sourceRevisionBound(
    'behavior',
    'source member and physical behavior row plus exact source revision'
  ),
  flagworkSave: intrinsic('flagworkSave', 'stored flag hash or save block key'),
  bagHook: operationScoped('bagHook'),
  catchCap: operationScoped('catchCap'),
  hyperTraining: operationScoped('hyperTraining'),
  shinyRate: operationScoped('shinyRate'),
  typeChart: fixedSchemaSlot('typeChart', 'verified attacking and defending type pair'),
  mainMission20: sourceRevisionBound('mainMission20', 'entrance cutscene slot and exact source revision'),
  sideMission70: sourceRevisionBound('sideMission70', 'overworld actor and exact source revision'),
  mainMission35: sourceRevisionBound('mainMission35', 'mission slot and exact source revision'),
  sideMission96: sourceRevisionBound('sideMission96', 'mission slot and exact source revision'),
  endgameScenes: sourceRevisionBound('endgameScenes', 'mission slot and exact source revision'),
  sideMission103: sourceRevisionBound('sideMission103', 'mission slot and exact source revision'),
  sideMission104: sourceRevisionBound('sideMission104', 'mission slot and exact source revision'),
  sideMission111: sourceRevisionBound('sideMission111', 'mission slot and exact source revision'),
  titleCard: sourceRevisionBound('titleCard', 'game language and exact source revision'),
  angeFight: sourceRevisionBound(
    'angeFight',
    'scripted action identity plus exact source revision'
  ),
  fairyGymBoosts: fixedSchemaSlot('fairyGymBoosts', 'verified quiz sequence and stat slot'),
  fashionUnlock: operationScoped('fashionUnlock'),
  gymUniformRemoval: operationScoped('gymUniformRemoval'),
  hyperspaceBypass: operationScoped('hyperspaceBypass'),
  ivScreen: operationScoped('ivScreen'),
  exefsPatches: intrinsic('exefsPatches', 'registered patch or verification check ID'),
  royalCandy: intrinsic('royalCandy', 'registered workflow, milestone, or check ID'),
  startingItems: fixedSchemaSlot('startingItems', 'verified hook slot'),
  npcItemGift: intrinsic('npcItemGift', 'registered NPC, gift, and operand slot ID'),
  spreadsheetImport: intrinsic('spreadsheetImport', 'registered import profile ID'),
  modMerger: operationScoped('modMerger'),
  fpsPatch: operationScoped('fpsPatch'),
  profanityFilter: operationScoped('profanityFilter'),
  trainerDynamax: operationScoped('trainerDynamax'),
  marnieBoosts: fixedSchemaSlot('marnieBoosts', 'Wyndon cheering answer outcomes'),
  dynamicGymLeaders: fixedSchemaSlot('dynamicGymLeaders', 'Gym Leader choice'),
  pokemonFollowers: fixedSchemaSlot('pokemonFollowers', 'Party follower'),
  weatherman: fixedSchemaSlot('weatherman', 'Weatherman'),
  moveRestoration: intrinsic('moveRestoration', 'move ID'),
  restoreMissingPokemon: intrinsic('restoreMissingPokemon', 'restoration definition ID and species/form identity'),
  shakingTrees: intrinsic('shakingTrees', 'placement member, stored zone ID and tree actor hash'),
  heldItemChance: sourceRevisionBound('heldItemChance', 'personal record, species and form plus exact source revision'),
  gameOptions: fixedSchemaSlot('gameOptions', 'Starting values and hidden game option selections'),
  obedience: fixedSchemaSlot('obedience', 'Obedience level limits by badge count'),
  raidDens: fixedSchemaSlot('raidDens', 'den interaction dispatch'),
  pokeJobs: fixedSchemaSlot('pokeJobs', 'Poke Jobs terminal access'),
  yComm: fixedSchemaSlot('yComm', 'Y Comm access'),
  mysteryGift: fixedSchemaSlot('mysteryGift', 'Code gift catalog'),
  royalGift: fixedSchemaSlot('royalGift', 'Badge gift catalog'),
  fixAiFlags: intrinsic('fixAiFlags', 'stored trainer ID'),
  trainerWhiteout: intrinsic('trainerWhiteout', 'stored trainer ID'),
  randomizer: operationScoped('randomizer'),
  gameDump: operationScoped('gameDump'),
  gameplaySettings: operationScoped('gameplaySettings'),
  cameraControl: operationScoped('cameraControl'),
  battleItems: operationScoped('battleItems'),
  cameraHook: operationScoped('cameraHook'),
  modelViewer: operationScoped('modelViewer'),
  soundStudio: operationScoped('soundStudio'),
  changes: notRecordScoped('changes'),
  history: notRecordScoped('history'),
  settings: operationScoped('settings')
} as const satisfies Readonly<Record<WorkbenchSection, WorkbenchRecordIdentityRegistration>>;

export const workbenchRecordIdentityRegistry: Readonly<
  Record<WorkbenchSection, WorkbenchRecordIdentityRegistration>
> = registrations;

export function getWorkbenchRecordIdentityRegistration(section: WorkbenchSection) {
  return workbenchRecordIdentityRegistry[section];
}

export function canUseWorkbenchIdentityForStructuralMutation(section: WorkbenchSection) {
  return getWorkbenchRecordIdentityRegistration(section).canUseForStructuralMutation;
}

function intrinsic(section: WorkbenchSection, basis: string) {
  // Intrinsic identity is necessary but not sufficient for structural mutation. A section may
  // opt in only after its schema-specific allocator, reference census, and rebuild proof exist.
  return registration(section, 'intrinsic', basis, true, false);
}

function fixedSchemaSlot(section: WorkbenchSection, basis: string) {
  return registration(section, 'fixedSchemaSlot', basis, true, false);
}

function sourceRevisionBound(section: WorkbenchSection, basis: string) {
  return registration(section, 'sourceRevisionBound', basis, false, false);
}

function operationScoped(section: WorkbenchSection) {
  return registration(section, 'operationScoped', 'workflow operation', false, false);
}

function notRecordScoped(section: WorkbenchSection) {
  return registration(section, 'notRecordScoped', 'section state', false, false);
}

function registration(
  section: WorkbenchSection,
  stability: RecordIdentityStability,
  basis: string,
  canNavigateAcrossSourceRevisions: boolean,
  canUseForStructuralMutation: boolean
): WorkbenchRecordIdentityRegistration {
  return {
    basis,
    canNavigateAcrossSourceRevisions,
    canUseForStructuralMutation,
    section,
    stability
  };
}
