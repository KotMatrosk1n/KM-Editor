/* SPDX-License-Identifier: GPL-3.0-only */

import type { EditSession } from './bridge/contracts';
import { pendingEditorDomain } from './features/moves/battleEffects';
import type { WorkbenchSection } from './workbenchStore';

export const workflowRetentionMaxCount = 6;
export const workflowRetentionMaxUnits = 60_000;
export const workflowRetentionMinimumRecent = 2;

export const workflowStoreKeyBySection = {
  angeFight: 'angeFightWorkflow',
  mainMission20: 'mainMission20Workflow',
  sideMission70: 'sideMission70Workflow',
  mainMission35: 'mainMission35Workflow',
  sideMission96: 'sideMission96Workflow',
  endgameScenes: 'endgameScenesWorkflow',
  sideMission103: 'sideMission103Workflow',
  sideMission104: 'sideMission104Workflow',
  sideMission111: 'sideMission111Workflow',
  titleCard: 'titleCardWorkflow',
  bagHook: 'bagHookWorkflow',
  battleCafeRewards: 'battleCafeRewardsWorkflow',
  behavior: 'behaviorWorkflow',
  catchCap: 'catchCapWorkflow',
  dynamaxAdventures: 'dynamaxAdventuresWorkflow',
  encounters: 'encountersWorkflow',
  exefsPatches: 'exeFsPatchWorkflow',
  fairyGymBoosts: 'fairyGymBoostsWorkflow',
  fashionUnlock: 'fashionUnlockWorkflow',
  fashionCatalog: 'fashionCatalogWorkflow',
  flagworkSave: 'flagworkSaveWorkflow',
  giftPokemon: 'giftPokemonWorkflow',
  gymUniformRemoval: 'gymUniformRemovalWorkflow',
  hyperTraining: 'hyperTrainingWorkflow',
  hyperspaceBypass: 'hyperspaceBypassWorkflow',
  items: 'itemsWorkflow',
  ivScreen: 'ivScreenWorkflow',
  moves: 'movesWorkflow',
  npcItemGift: 'npcItemGiftWorkflow',
  placement: 'placementWorkflow',
  pokemon: 'pokemonWorkflow',
  raidBattles: 'raidBattlesWorkflow',
  raidBonusRewards: 'raidBonusRewardsWorkflow',
  raidRewards: 'raidRewardsWorkflow',
  rentalPokemon: 'rentalPokemonWorkflow',
  royalCandy: 'royalCandyWorkflow',
  shinyRate: 'shinyRateWorkflow',
  shops: 'shopsWorkflow',
  tmMachineControls: 'tmMachineControlsWorkflow',
  habitatCoordinates: 'habitatCoordinatesWorkflow',
  bbqRewards: 'bbqRewardsWorkflow',
  supportBoard: 'supportBoardWorkflow',
  snacksworth: 'snacksworthWorkflow',
  starmobiles: 'starmobilesWorkflow',
  starBarrage: 'starBarrageWorkflow',
  titanSwapper: 'titanSwapperWorkflow',
  summaryStats: 'summaryStatsWorkflow',
  marnieBoosts: 'marnieBoostsWorkflow',
  dynamicGymLeaders: 'dynamicGymLeadersWorkflow',
  pokemonFollowers: 'pokemonFollowersWorkflow',
  weatherman: 'weathermanWorkflow',
  moveRestoration: 'moveRestorationWorkflow',
  shakingTrees: 'shakingTreesWorkflow',
  restoreMissingPokemon: 'restoreMissingPokemonWorkflow',
  heldItemChance: 'heldItemChanceWorkflow',
  gameOptions: 'gameOptionsWorkflow',
  obedience: 'obedienceWorkflow',
  raidDens: 'raidDensWorkflow',
  pokeJobs: 'pokeJobsWorkflow',
  yComm: 'yCommWorkflow',
  mysteryGift: 'mysteryGiftWorkflow',
  royalGift: 'royalGiftWorkflow',
  fixAiFlags: 'fixAiFlagsWorkflow',
  trainerWhiteout: 'trainerWhiteoutWorkflow',
  spreadsheetImport: 'spreadsheetImportWorkflow',
  startingItems: 'startingItemsWorkflow',
  staticEncounters: 'staticEncountersWorkflow',
  teraRaids: 'teraRaidsWorkflow',
  text: 'textWorkflow',
  tradePokemon: 'tradePokemonWorkflow',
  trainers: 'trainersWorkflow',
  trainerPools: 'trainerPoolsWorkflow',
  typeChart: 'typeChartWorkflow'
} as const satisfies Partial<Record<WorkbenchSection, string>>;

export type StoredRetainedWorkflowSection = keyof typeof workflowStoreKeyBySection;
export type RetainedWorkflowSection = StoredRetainedWorkflowSection | 'modMerger';
export type WorkflowStoreKey = (typeof workflowStoreKeyBySection)[keyof typeof workflowStoreKeyBySection];
export type WorkflowEvictionKey = WorkflowStoreKey | 'spreadsheetImportPreview';
export type WorkflowRetentionState = Partial<Record<WorkflowStoreKey, unknown>>;
export const storedRetainedWorkflowSections = Object.keys(
  workflowStoreKeyBySection
) as StoredRetainedWorkflowSection[];

const refreshDependentsBySection: Partial<
  Record<RetainedWorkflowSection, readonly RetainedWorkflowSection[]>
> = {
  encounters: ['pokemon', 'heldItemChance', 'shakingTrees'],
  shakingTrees: ['placement', 'encounters'],
  restoreMissingPokemon: ['pokemon', 'trainers', 'encounters', 'giftPokemon', 'mysteryGift', 'royalGift', 'tradePokemon', 'rentalPokemon', 'staticEncounters', 'raidBattles', 'placement', 'shakingTrees', 'dynamaxAdventures'],
  placement: ['shakingTrees'],
  pokemon: ['shakingTrees', 'mysteryGift', 'royalGift'],
  heldItemChance: ['encounters'],
  royalCandy: ['placement'],
  staticEncounters: ['placement'],
  text: ['placement', 'trainers', 'trainerPools', 'behavior', 'fixAiFlags', 'shakingTrees'],
  trainers: ['trainerPools', 'fixAiFlags'],
  fixAiFlags: ['trainers'],
  mysteryGift: ['royalGift'],
  royalGift: ['mysteryGift']
};

export type LoadedWorkflowRetentionEntry = {
  cost: number;
  section: RetainedWorkflowSection;
};

type WorkflowRetentionSizeHint = {
  readonly estimatedWorkflowRetentionUnits: number;
};

type WorkflowRetentionLimits = {
  maxCount?: number;
  maxUnits?: number;
  minimumRecent?: number;
};

const pendingEditSectionByDomain: Readonly<Record<string, RetainedWorkflowSection>> = {
  'workflow.angeFight': 'angeFight',
  'workflow.main-mission-20': 'mainMission20',
  'workflow.side-mission-70': 'sideMission70',
  'workflow.main-mission-35': 'mainMission35',
  'workflow.side-mission-96': 'sideMission96',
  'workflow.endgame-scenes': 'endgameScenes',
  'workflow.side-mission-103': 'sideMission103',
  'workflow.side-mission-104': 'sideMission104',
  'workflow.side-mission-111': 'sideMission111',
  'workflow.title-card': 'titleCard',
  'workflow.bagHook': 'bagHook',
  'workflow.battleCafeRewards': 'battleCafeRewards',
  'workflow.behavior': 'behavior',
  'workflow.catchCap': 'catchCap',
  'workflow.dynamaxAdventures': 'dynamaxAdventures',
  'workflow.encounters': 'encounters',
  'workflow.exefs': 'exefsPatches',
  'workflow.exefsPatches': 'exefsPatches',
  'workflow.fairyGymBoosts': 'fairyGymBoosts',
  'workflow.fashionUnlock': 'fashionUnlock',
  'workflow.fashionCatalog': 'fashionCatalog',
  'workflow.flagworkSave': 'flagworkSave',
  'workflow.giftPokemon': 'giftPokemon',
  'workflow.gymUniformRemoval': 'gymUniformRemoval',
  'workflow.hyperTraining': 'hyperTraining',
  'workflow.hyperspaceBypass': 'hyperspaceBypass',
  'workflow.items': 'items',
  'workflow.ivScreen': 'ivScreen',
  'workflow.modMerger': 'modMerger',
  'workflow.moves': 'moves',
  'workflow.npcItemGift': 'npcItemGift',
  'workflow.placement': 'placement',
  'workflow.pokemon': 'pokemon',
  'workflow.raidBattles': 'raidBattles',
  'workflow.raidBonusRewards': 'raidBonusRewards',
  'workflow.raidRewards': 'raidRewards',
  'workflow.rentalPokemon': 'rentalPokemon',
  'workflow.royalCandy': 'royalCandy',
  'workflow.shinyRate': 'shinyRate',
  'workflow.shops': 'shops',
  'workflow.tmMachineControls': 'tmMachineControls',
  'workflow.habitatCoordinates': 'habitatCoordinates',
  'workflow.bbqRewards': 'bbqRewards',
  'workflow.supportBoard': 'supportBoard',
  'workflow.snacksworth': 'snacksworth',
  'workflow.starmobiles': 'starmobiles',
  'workflow.starBarrage': 'starBarrage',
  'workflow.titan-swapper': 'titanSwapper',
  'workflow.summaryStats': 'summaryStats',
  'workflow.marnieBoosts': 'marnieBoosts',
  'workflow.dynamicGymLeaders': 'dynamicGymLeaders',
  'workflow.pokemonFollowers': 'pokemonFollowers',
  'workflow.weatherman': 'weatherman',
  'workflow.moveRestoration': 'moveRestoration',
  'workflow.shakingTrees': 'shakingTrees',
  'workflow.restoreMissingPokemon': 'restoreMissingPokemon',
  'workflow.heldItemChance': 'heldItemChance',
  'workflow.gameOptions': 'gameOptions',
  'workflow.obedience': 'obedience',
  'workflow.raidDens': 'raidDens',
  'workflow.pokeJobs': 'pokeJobs',
  'workflow.yComm': 'yComm',
  'workflow.customGifts': 'mysteryGift',
  'workflow.trainerWhiteout': 'trainerWhiteout',
  'workflow.spreadsheetImport': 'spreadsheetImport',
  'workflow.startingItems': 'startingItems',
  'workflow.staticEncounters': 'staticEncounters',
  'workflow.svModMerger': 'modMerger',
  'workflow.teraRaids': 'teraRaids',
  'workflow.text': 'text',
  'workflow.tradePokemon': 'tradePokemon',
  'workflow.trainers': 'trainers',
  'workflow.trainerPools': 'trainerPools',
  'workflow.typeChart': 'typeChart',
  'workflow.zaModMerger': 'modMerger'
};

const estimatedCostByObject = new WeakMap<object, number>();

export class WorkflowLoadGeneration {
  private readonly activeTokens = new Map<RetainedWorkflowSection, symbol>();

  begin(section: RetainedWorkflowSection) {
    const token = Symbol(section);
    this.activeTokens.set(section, token);
    return token;
  }

  canCommit(section: RetainedWorkflowSection, token: symbol) {
    return this.activeTokens.get(section) === token;
  }

  getActiveSections() {
    return [...this.activeTokens.keys()];
  }

  finish(section: RetainedWorkflowSection, token: symbol) {
    const activeToken = this.activeTokens.get(section);
    if (activeToken === token) {
      this.activeTokens.delete(section);
      return 'current' as const;
    }

    return activeToken === undefined ? 'invalidated' as const : 'superseded' as const;
  }

  invalidate(section: RetainedWorkflowSection) {
    this.activeTokens.delete(section);
  }

  invalidateAll() {
    this.activeTokens.clear();
  }
}

export function isRetainedWorkflowSection(
  section: WorkbenchSection
): section is RetainedWorkflowSection {
  return section === 'modMerger' || section in workflowStoreKeyBySection;
}

export function resolveRetainedWorkflowSection(
  section: WorkbenchSection
): RetainedWorkflowSection | null {
  if (section === 'dexLayout') {
    return 'pokemon';
  }

  return isRetainedWorkflowSection(section) ? section : null;
}

export function getLoadedWorkflowRetentionEntries(
  state: WorkflowRetentionState,
  modMergerWorkflow: unknown = null
) {
  const entries: LoadedWorkflowRetentionEntry[] = [];
  for (const [section, key] of Object.entries(workflowStoreKeyBySection) as Array<
    [keyof typeof workflowStoreKeyBySection, WorkflowStoreKey]
  >) {
    const workflow = state[key];
    if (workflow !== null && workflow !== undefined) {
      entries.push({ cost: estimateWorkflowRetentionUnits(workflow), section });
    }
  }

  if (modMergerWorkflow !== null && modMergerWorkflow !== undefined) {
    entries.push({ cost: estimateWorkflowRetentionUnits(modMergerWorkflow), section: 'modMerger' });
  }

  return entries;
}

export function createWorkflowRetentionSizeHint(units: number): WorkflowRetentionSizeHint {
  return { estimatedWorkflowRetentionUnits: Math.max(0, Math.round(units)) };
}

export function createLoadedWorkflowEvictionState(
  sections: Iterable<WorkbenchSection>
): Partial<Record<WorkflowEvictionKey, null>> {
  const resetState: Partial<Record<WorkflowEvictionKey, null>> = {};
  for (const section of sections) {
    if (section === 'modMerger') {
      continue;
    }

    const key = workflowStoreKeyBySection[section as keyof typeof workflowStoreKeyBySection];
    if (key) {
      resetState[key] = null;
    }
    if (section === 'spreadsheetImport') {
      resetState.spreadsheetImportPreview = null;
    }
  }

  return resetState;
}

export function getEditSessionOwnerSections(
  editSession: EditSession | null,
  editSessionSection: WorkbenchSection | null
) {
  const sections = new Set<RetainedWorkflowSection>();
  if (editSessionSection) {
    const retainedSection = resolveRetainedWorkflowSection(editSessionSection);
    if (retainedSection) {
      sections.add(retainedSection);
    }
  }

  for (const edit of editSession?.pendingEdits ?? []) {
    if (edit.domain === 'workflow.customGifts') {
      sections.add('mysteryGift');
      sections.add('royalGift');
      continue;
    }
    const section = pendingEditSectionByDomain[pendingEditorDomain(edit)];
    if (section) {
      sections.add(section);
    }
  }

  return sections;
}

export function touchWorkflowRecency(
  currentOrder: readonly RetainedWorkflowSection[],
  section: RetainedWorkflowSection
) {
  return [...currentOrder.filter((candidate) => candidate !== section), section];
}

export function removeWorkflowRecency(
  currentOrder: readonly RetainedWorkflowSection[],
  sections: ReadonlySet<WorkbenchSection>
) {
  return currentOrder.filter((section) => !sections.has(section));
}

export function selectWorkflowSectionsToEvict(
  entries: readonly LoadedWorkflowRetentionEntry[],
  recency: readonly RetainedWorkflowSection[],
  protectedSections: ReadonlySet<WorkbenchSection>,
  limits: WorkflowRetentionLimits = {}
) {
  const maxCount = limits.maxCount ?? workflowRetentionMaxCount;
  const maxUnits = limits.maxUnits ?? workflowRetentionMaxUnits;
  const minimumRecent = limits.minimumRecent ?? workflowRetentionMinimumRecent;
  const loadedSections = new Set(entries.map((entry) => entry.section));
  const pinnedSections = new Set(
    [...protectedSections].filter(
      (section): section is RetainedWorkflowSection =>
        isRetainedWorkflowSection(section) && loadedSections.has(section)
    )
  );

  if (protectedSections.has('encounters')) {
    if (loadedSections.has('pokemon')) pinnedSections.add('pokemon');
    if (loadedSections.has('heldItemChance')) pinnedSections.add('heldItemChance');
  }

  let recentCount = 0;
  for (let index = recency.length - 1; index >= 0 && recentCount < minimumRecent; index -= 1) {
    const section = recency[index];
    if (section && loadedSections.has(section) && !pinnedSections.has(section)) {
      pinnedSections.add(section);
      recentCount += 1;
    }
  }

  const recencyIndex = new Map(recency.map((section, index) => [section, index]));
  const evictionCandidates = entries
    .filter((entry) => !pinnedSections.has(entry.section))
    .sort((left, right) =>
      (recencyIndex.get(left.section) ?? -1) - (recencyIndex.get(right.section) ?? -1)
    );
  let retainedCount = entries.length;
  let retainedUnits = entries.reduce((total, entry) => total + entry.cost, 0);
  const evicted: RetainedWorkflowSection[] = [];

  for (const candidate of evictionCandidates) {
    if (retainedCount <= maxCount && retainedUnits <= maxUnits) {
      break;
    }

    evicted.push(candidate.section);
    retainedCount -= 1;
    retainedUnits -= candidate.cost;
  }

  return evicted;
}

export function selectWorkflowSectionsToRefresh(
  entries: readonly LoadedWorkflowRetentionEntry[],
  recency: readonly RetainedWorkflowSection[],
  preferredSections: ReadonlySet<WorkbenchSection>,
  recentCount = workflowRetentionMinimumRecent,
  includeInactiveDependents = true
) {
  const loadedSections = new Set(entries.map((entry) => entry.section));
  const selected = new Set<RetainedWorkflowSection>();
  for (const section of preferredSections) {
    if (
      section !== 'modMerger' &&
      isRetainedWorkflowSection(section) &&
      loadedSections.has(section)
    ) {
      selected.add(section);

      for (const dependentSection of (includeInactiveDependents
        ? refreshDependentsBySection[section] ?? []
        : section === 'encounters' ? ['pokemon', 'heldItemChance'] as const : [])) {
        if (loadedSections.has(dependentSection)) {
          selected.add(dependentSection);
        }
      }
    }
  }

  let selectedRecentCount = 0;
  for (let index = recency.length - 1; index >= 0 && selectedRecentCount < recentCount; index -= 1) {
    const section = recency[index];
    if (
      section &&
      section !== 'modMerger' &&
      loadedSections.has(section) &&
      !selected.has(section)
    ) {
      selected.add(section);
      selectedRecentCount += 1;
    }
  }

  return selected;
}

export function estimateWorkflowRetentionUnits(value: unknown) {
  if (typeof value !== 'object' || value === null) {
    return estimateSampledValue(value, 0);
  }

  const cached = estimatedCostByObject.get(value);
  if (cached !== undefined) {
    return cached;
  }

  const estimated = Math.max(1, Math.round(estimateSampledValue(value, 0)));
  estimatedCostByObject.set(value, estimated);
  return estimated;
}

function estimateSampledValue(value: unknown, depth: number): number {
  if (value === null || value === undefined) {
    return 1;
  }

  if (typeof value === 'string') {
    return 1 + Math.min(256, Math.ceil(value.length / 16));
  }

  if (typeof value !== 'object') {
    return 1;
  }

  if ('estimatedWorkflowRetentionUnits' in value) {
    const hintedUnits = value.estimatedWorkflowRetentionUnits;
    if (typeof hintedUnits === 'number' && Number.isFinite(hintedUnits)) {
      return Math.max(1, hintedUnits);
    }
  }

  if (value instanceof Map || value instanceof Set) {
    return 2 + value.size * 2;
  }

  if (Array.isArray(value)) {
    if (value.length === 0) {
      return 2;
    }

    if (depth >= 3) {
      return 2 + value.length;
    }

    const sampleCount = Math.min(4, value.length);
    let sampleUnits = 0;
    for (let index = 0; index < sampleCount; index += 1) {
      const sampleIndex = Math.floor((index * value.length) / sampleCount);
      sampleUnits += estimateSampledValue(value[sampleIndex], depth + 1);
    }

    return 2 + value.length + (sampleUnits / sampleCount) * value.length;
  }

  let units = 2;
  let fieldCount = 0;
  for (const key in value) {
    if (!Object.prototype.hasOwnProperty.call(value, key)) {
      continue;
    }

    fieldCount += 1;
    units += 1;
    if (depth < 3) {
      units += estimateSampledValue((value as Record<string, unknown>)[key], depth + 1);
    }
  }

  return units + fieldCount;
}
