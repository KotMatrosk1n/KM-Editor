/* SPDX-License-Identifier: GPL-3.0-only */

import type { PendingEditContext } from '../../App';
import type { ProjectGame, ProjectPaths } from '../../bridge/contracts';
import type { ProjectBridge } from '../../bridge/projectBridge';

export function createHistoryDisplayContext(selectedGame: ProjectGame): PendingEditContext {
  return {
    selectedGame,
    angeFightWorkflow: null,
    mainMission20Workflow: null,
    sideMission70Workflow: null,
    mainMission35Workflow: null,
    sideMission96Workflow: null,
    endgameScenesWorkflow: null,
    sideMission103Workflow: null,
    sideMission104Workflow: null,
    sideMission111Workflow: null,
    bagHookWorkflow: null,
    catchCapWorkflow: null,
    dynamaxAdventuresWorkflow: null,
    encountersWorkflow: null,
    exeFsPatchWorkflow: null,
    fairyGymBoostsWorkflow: null,
    fashionCatalogWorkflow: null,
    fashionUnlockWorkflow: null,
    flagworkSaveWorkflow: null,
    giftPokemonWorkflow: null,
    behaviorWorkflow: null,
    hyperTrainingWorkflow: null,
    hyperspaceBypassWorkflow: null,
    itemsWorkflow: null,
    ivScreenWorkflow: null,
    movesWorkflow: null,
    placementWorkflow: null,
    pokemonWorkflow: null,
    raidBattlesWorkflow: null,
    raidBonusRewardsWorkflow: null,
    raidRewardsWorkflow: null,
    rentalPokemonWorkflow: null,
    royalCandyWorkflow: null,
    shopsWorkflow: null,
    startingItemsWorkflow: null,
    staticEncountersWorkflow: null,
    teraRaidsWorkflow: null,
    textWorkflow: null,
    shinyRateWorkflow: null,
    trainerPoolsWorkflow: null,
    typeChartWorkflow: null,
    tradePokemonWorkflow: null,
    trainersWorkflow: null,
  };
}

// Load only the viewed history domain, without staging a session or changing editor state.
export async function loadHistoryDisplayContext(
  bridge: ProjectBridge, paths: ProjectPaths, domain: string
): Promise<PendingEditContext> {
  if (!paths.selectedGame) throw new Error('Select a game to resolve history labels.');
  const context = createHistoryDisplayContext(paths.selectedGame);
  if (paths.selectedGame === 'pla') return context;
  switch (domain) {
    case 'workflow.main-mission-20':
      context.mainMission20Workflow = (await bridge.loadMainMission20({ paths })).workflow;
      break;
    case 'workflow.side-mission-70':
      context.sideMission70Workflow = (await bridge.loadSideMission70({ paths })).workflow;
      break;
    case 'workflow.main-mission-35':
      context.mainMission35Workflow = (await bridge.loadMissionPokemon({ missionId: 'mainMission35', paths })).workflow;
      break;
    case 'workflow.side-mission-96':
      context.sideMission96Workflow = (await bridge.loadMissionPokemon({ missionId: 'sideMission96', paths })).workflow;
      break;
    case 'workflow.endgame-scenes':
      context.endgameScenesWorkflow = (await bridge.loadMissionPokemon({ missionId: 'endgameScenes', paths })).workflow;
      break;
    case 'workflow.side-mission-103':
      context.sideMission103Workflow = (await bridge.loadMissionPokemon({ missionId: 'sideMission103', paths })).workflow;
      break;
    case 'workflow.side-mission-104':
      context.sideMission104Workflow = (await bridge.loadMissionPokemon({ missionId: 'sideMission104', paths })).workflow;
      break;
    case 'workflow.side-mission-111':
      context.sideMission111Workflow = (await bridge.loadMissionPokemon({ missionId: 'sideMission111', paths })).workflow;
      break;
    case 'workflow.items':
      context.itemsWorkflow = (await bridge.loadItemsWorkflow({ paths })).workflow;
      break;
    case 'workflow.pokemon':
      context.pokemonWorkflow = (await bridge.loadPokemonWorkflow({ paths })).workflow;
      break;
    case 'workflow.moves':
      context.movesWorkflow = (await bridge.loadMovesWorkflow({ paths })).workflow;
      break;
    case 'workflow.trainers':
      context.trainersWorkflow = (await bridge.loadTrainersWorkflow({ paths })).workflow;
      break;
    case 'workflow.giftPokemon':
      context.giftPokemonWorkflow = (await bridge.loadGiftPokemonWorkflow({ paths })).workflow;
      break;
    case 'workflow.tradePokemon':
      context.tradePokemonWorkflow = (await bridge.loadTradePokemonWorkflow({ paths })).workflow;
      break;
    case 'workflow.staticEncounters':
      context.staticEncountersWorkflow = (await bridge.loadStaticEncountersWorkflow({ paths })).workflow;
      break;
    case 'workflow.rentalPokemon':
      context.rentalPokemonWorkflow = (await bridge.loadRentalPokemonWorkflow({ paths })).workflow;
      break;
    case 'workflow.dynamaxAdventures':
      context.dynamaxAdventuresWorkflow = (await bridge.loadDynamaxAdventuresWorkflow({ paths })).workflow;
      break;
    case 'workflow.shops':
      context.shopsWorkflow = (await bridge.loadShopsWorkflow({ paths })).workflow;
      context.itemsWorkflow = (await bridge.loadItemsWorkflow({ paths })).workflow;
      break;
    case 'workflow.encounters':
      context.encountersWorkflow = (await bridge.loadEncountersWorkflow({ paths })).workflow;
      break;
    case 'workflow.teraRaids':
      context.teraRaidsWorkflow = (await bridge.loadTeraRaidsWorkflow({ paths })).workflow;
      break;
    case 'workflow.raidBattles':
      context.raidBattlesWorkflow = (await bridge.loadRaidBattlesWorkflow({ paths })).workflow;
      break;
    case 'workflow.raidRewards':
      context.raidRewardsWorkflow = (await bridge.loadRaidRewardsWorkflow({ paths })).workflow;
      break;
    case 'workflow.raidBonusRewards':
      context.raidBonusRewardsWorkflow = (await bridge.loadRaidBonusRewardsWorkflow({ paths })).workflow;
      break;
    case 'workflow.placement':
      context.placementWorkflow = (await bridge.loadPlacementWorkflow({ paths })).workflow;
      break;
    case 'workflow.behavior':
      context.behaviorWorkflow = (await bridge.loadBehaviorWorkflow({ paths })).workflow;
      break;
    case 'workflow.startingItems':
      context.startingItemsWorkflow = (await bridge.loadStartingItemsWorkflow({ paths })).workflow;
      break;
    case 'workflow.trainerPools':
      context.trainerPoolsWorkflow = (await bridge.loadTrainerPoolsWorkflow({ paths })).workflow;
      break;
    case 'workflow.fashionCatalog':
      context.fashionCatalogWorkflow = (await bridge.loadFashionCatalogWorkflow({ paths })).workflow;
      break;
    case 'workflow.exefs':
    case 'workflow.exefsPatches':
      context.exeFsPatchWorkflow = (await bridge.loadExeFsPatchWorkflow({ paths })).workflow;
      break;
    case 'workflow.bbqRewards':
      context.bbqRewardsWorkflow = (await bridge.loadBlueberry({ paths, session: null, editor: 'bbqRewards' })).workflow;
      break;
    case 'workflow.supportBoard':
      context.supportBoardWorkflow = (await bridge.loadBlueberry({ paths, session: null, editor: 'supportBoard' })).workflow;
      break;
    case 'workflow.snacksworth':
      context.snacksworthWorkflow = (await bridge.loadBlueberry({ paths, session: null, editor: 'snacksworth' })).workflow;
      break;
    case 'workflow.starmobiles':
      context.starmobilesWorkflow = (await bridge.loadStarmobiles({ paths, session: null })).workflow;
      break;
    case 'workflow.starBarrage':
      context.starBarrageWorkflow = (await bridge.loadStarBarrage({ paths, session: null })).workflow;
      break;
  }
  return context;
}
