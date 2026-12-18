/* SPDX-License-Identifier: GPL-3.0-only */

import {
  gameplaySettingsErrorCodes,
  mergeWorkspaceErrorCodes,
  guidedDesignErrorCodes,
  inGameSettingsPackageErrorCodes,
  kmRecipeErrorCodes,
  projectBridgeErrorCodes,
  researchLabErrorCodes,
  semanticExploreErrorCodes,
  semanticMergeErrorCodes,
  swshDynamaxAdventuresErrorCodes,
  swshPlacementErrorCodes,
  type KmErrorCode
} from '../errorCodes';
import { StaleSpeciesCatalogError } from './restorationRequestContext';
import { ProjectBridgeError } from './projectBridgeError';

// These codes describe anticipated capability boundaries, stale reviews, and
// safety guards. They remain visible to the caller, but they are not evidence
// that the bridge itself failed unexpectedly.
const expectedProjectBridgeRejectionCodes = new Set<KmErrorCode>([
  projectBridgeErrorCodes.zaBehaviorSelectionInvalid,
  projectBridgeErrorCodes.zaBehaviorValueInvalid,
  projectBridgeErrorCodes.zaBehaviorSessionInvalid,
  projectBridgeErrorCodes.zaBehaviorPlanStale,
  projectBridgeErrorCodes.titleCardFontInvalid,
  projectBridgeErrorCodes.titleCardFormatInvalid,
  projectBridgeErrorCodes.mainMission20SourceStale,
  projectBridgeErrorCodes.sideMission70SourceStale,
  projectBridgeErrorCodes.missionPokemonSourceStale,
  projectBridgeErrorCodes.mainMission20SelectionInvalid,
  projectBridgeErrorCodes.sideMission70SelectionInvalid,
  projectBridgeErrorCodes.missionPokemonSelectionInvalid,
  projectBridgeErrorCodes.mainMission20SessionInvalid,
  projectBridgeErrorCodes.sideMission70SessionInvalid,
  projectBridgeErrorCodes.missionPokemonSessionInvalid,
  projectBridgeErrorCodes.mainMission20SessionEmpty,
  projectBridgeErrorCodes.sideMission70SessionEmpty,
  projectBridgeErrorCodes.missionPokemonSessionEmpty,
  projectBridgeErrorCodes.mainMission20PlanStale,
  projectBridgeErrorCodes.sideMission70PlanStale,
  projectBridgeErrorCodes.missionPokemonPlanStale,
  projectBridgeErrorCodes.zaPokemonSizeSelectionInvalid,
  projectBridgeErrorCodes.zaPokemonSizeBindingInvalid,
  projectBridgeErrorCodes.zaPokemonSizeSessionConflict,
  projectBridgeErrorCodes.zaPokemonSizePlanStale,
  projectBridgeErrorCodes.workspaceDraftInvalid,
  projectBridgeErrorCodes.workspacePersonalStateInvalid,
  projectBridgeErrorCodes.changeSetInvalid,
  projectBridgeErrorCodes.editSessionContractInvalid,
  projectBridgeErrorCodes.outputScopeMismatch,
  projectBridgeErrorCodes.outputReviewExpired,
  projectBridgeErrorCodes.outputOwnershipConflict,
  projectBridgeErrorCodes.outputCheckpointAlreadyCurrent,
  projectBridgeErrorCodes.outputPreimageChanged,
  projectBridgeErrorCodes.outputReviewStateUnverifiable,
  projectBridgeErrorCodes.outputStateRevisionChanged,
  projectBridgeErrorCodes.outputMetadataUnavailable,
  projectBridgeErrorCodes.restorationCleanupPending,

  ...Object.values(gameplaySettingsErrorCodes),
  ...Object.values(mergeWorkspaceErrorCodes).filter(code => code !== mergeWorkspaceErrorCodes.exportFailed && code !== mergeWorkspaceErrorCodes.outputRecovery),
  ...Object.values(guidedDesignErrorCodes),
  ...Object.values(inGameSettingsPackageErrorCodes),
  ...Object.values(kmRecipeErrorCodes),
  ...Object.values(semanticMergeErrorCodes),
  ...Object.values(semanticExploreErrorCodes),
  ...Object.values(researchLabErrorCodes),
  swshDynamaxAdventuresErrorCodes.seedInvalid,
  swshDynamaxAdventuresErrorCodes.seedLimitInvalid,
  swshDynamaxAdventuresErrorCodes.startSeedInvalid,
  swshPlacementErrorCodes.catalogStale,
  projectBridgeErrorCodes.gameMismatch,
  projectBridgeErrorCodes.outputCheckpointConflict,
  projectBridgeErrorCodes.outputCheckpointNotFound,
  projectBridgeErrorCodes.outputConcurrentModification,
  projectBridgeErrorCodes.outputLimitExceeded,
  projectBridgeErrorCodes.outputOwnershipUnproven,
  projectBridgeErrorCodes.outputRecoveryRequired,
  projectBridgeErrorCodes.outputRootBusy,
  projectBridgeErrorCodes.outputUnsafePath,
  projectBridgeErrorCodes.projectRelocationConflict,
  projectBridgeErrorCodes.projectRelocationMismatch,
  projectBridgeErrorCodes.workspaceConcurrentModification
]);

export function isExpectedProjectBridgeRejection(error: unknown) {
  return error instanceof StaleSpeciesCatalogError || error instanceof ProjectBridgeError &&
    error.semanticCode !== null &&
    expectedProjectBridgeRejectionCodes.has(error.semanticCode);
}
