/* SPDX-License-Identifier: GPL-3.0-only */

import { createContext, type ReactNode, useContext, useMemo } from 'react';
import type { ApiDiagnostic } from './bridge/contracts';
import { cacheDiagnosticCodes, categoryErrorCodes, desktopErrorCodes, mergeWorkspaceErrorCodes, projectBridgeErrorCodes } from './errorCodes';
import { workbenchCapabilityRegistry } from './workbench/capabilityRegistry';
import { createSectionLocation, type WorkbenchLocation } from './workbench/workbenchLocation';
import type { WorkbenchSection } from './workbench/workbenchSections';

export type DiagnosticNavigationAction = {
  location: WorkbenchLocation;
  targetLabel: string;
};

export type DiagnosticNavigationProviderProps = {
  activeLocation: WorkbenchLocation | null;
  children: ReactNode;
  onNavigate: (location: WorkbenchLocation) => void;
};

type DiagnosticNavigationContextValue = {
  navigate: (location: WorkbenchLocation) => void;
  resolveAction: (diagnostic: ApiDiagnostic) => DiagnosticNavigationAction | null;
};

const outputCodes = new Set<string>([
  projectBridgeErrorCodes.zaPokemonSizePlanStale,
  projectBridgeErrorCodes.zaPokemonSizeApplyFailed,
  projectBridgeErrorCodes.outputScopeMismatch,
  projectBridgeErrorCodes.outputReviewExpired,
  projectBridgeErrorCodes.outputOwnershipConflict,
  projectBridgeErrorCodes.outputCheckpointAlreadyCurrent,
  projectBridgeErrorCodes.outputPreimageChanged,
  projectBridgeErrorCodes.outputReviewStateUnverifiable,
  projectBridgeErrorCodes.outputStateRevisionChanged,
  projectBridgeErrorCodes.outputMetadataUnavailable,

  projectBridgeErrorCodes.outputCheckpointConflict,
  projectBridgeErrorCodes.outputCheckpointNotFound,
  projectBridgeErrorCodes.outputConcurrentModification,
  projectBridgeErrorCodes.outputLimitExceeded,
  projectBridgeErrorCodes.outputOwnershipUnproven,
  projectBridgeErrorCodes.outputRecoveryRequired,
  projectBridgeErrorCodes.outputRootBusy,
  projectBridgeErrorCodes.outputUnsafePath
]);
const projectCodes = new Set<string>([
  projectBridgeErrorCodes.dataTruncated,
  projectBridgeErrorCodes.storedJsonInvalid,
  projectBridgeErrorCodes.resourceBusy,
  projectBridgeErrorCodes.storageFull,
  projectBridgeErrorCodes.pathTooLong,

  projectBridgeErrorCodes.accessDenied,
  projectBridgeErrorCodes.dataInvalid,
  projectBridgeErrorCodes.dataLayoutInvalid,
  projectBridgeErrorCodes.dataSupportUnavailable,
  projectBridgeErrorCodes.gameMismatch,
  projectBridgeErrorCodes.ioFailed,
  projectBridgeErrorCodes.projectSupportRequired,
  projectBridgeErrorCodes.projectSupportWrongKind,
  projectBridgeErrorCodes.projectSupportFolderMissing,
  projectBridgeErrorCodes.projectSupportFileMissing,
  projectBridgeErrorCodes.projectOutputMissing,
  projectBridgeErrorCodes.projectOutputNotConfigured,
  projectBridgeErrorCodes.projectRelocationConflict,
  projectBridgeErrorCodes.projectRelocationMismatch,
  projectBridgeErrorCodes.resourceMissing,
  projectBridgeErrorCodes.workspaceConcurrentModification,
  desktopErrorCodes.bridgeRecycleFailed,
  desktopErrorCodes.runtimeUnavailable
]);
const settingsCodes = new Set<string>([
  ...Object.values(cacheDiagnosticCodes),
  ...Object.values(categoryErrorCodes),
  desktopErrorCodes.updateCheckFailed,
  desktopErrorCodes.updateCloseFailed,
  desktopErrorCodes.updateInstallFailed
]);
const capabilityByDomain = new Map(
  workbenchCapabilityRegistry.map((capability) => [capability.domain, capability] as const)
);
const mergerCodes = new Set<string>(Object.values(mergeWorkspaceErrorCodes));

const defaultContext: DiagnosticNavigationContextValue = {
  navigate: () => undefined,
  resolveAction: () => null
};
const DiagnosticNavigationContext =
  createContext<DiagnosticNavigationContextValue>(defaultContext);

export function DiagnosticNavigationProvider({
  activeLocation,
  children,
  onNavigate
}: DiagnosticNavigationProviderProps) {
  const value = useMemo<DiagnosticNavigationContextValue>(
    () => ({
      navigate: onNavigate,
      resolveAction: (diagnostic) => resolveDiagnosticNavigationAction(diagnostic, activeLocation)
    }),
    [activeLocation, onNavigate]
  );
  return (
    <DiagnosticNavigationContext.Provider value={value}>
      {children}
    </DiagnosticNavigationContext.Provider>
  );
}

export function useDiagnosticNavigation() {
  return useContext(DiagnosticNavigationContext);
}

export function resolveDiagnosticNavigationAction(
  diagnostic: ApiDiagnostic,
  activeLocation: WorkbenchLocation | null
): DiagnosticNavigationAction | null {
  if (!activeLocation) {
    return null;
  }
  if (activeLocation.section === 'royalGift' && (diagnostic.domain === 'workflow.customGifts'
    || diagnostic.code?.startsWith('KM-SWSH-CUSTOM-GIFTS-'))) return null;
  const destination = resolveDestination(diagnostic);
  if (!destination || destination === activeLocation.section) {
    return null;
  }
  const capability = workbenchCapabilityRegistry.find((entry) => entry.id === destination);
  if (!capability) {
    return null;
  }
  try {
    return {
      location: createSectionLocation(destination, {
        game: activeLocation.game,
        projectId: activeLocation.projectId
      }),
      targetLabel: capability.label
    };
  } catch {
    return null;
  }
}

function resolveDestination(diagnostic: ApiDiagnostic): WorkbenchSection | null {
  if (diagnostic.domain === 'workflow.modMerger' || diagnostic.domain === 'workflow.mod-merger' || (diagnostic.code && mergerCodes.has(diagnostic.code))) return 'modMerger';
  if (diagnostic.domain === 'tool.trainerDynamax' || diagnostic.code === projectBridgeErrorCodes.trainerDynamaxInvalid
    || diagnostic.code === projectBridgeErrorCodes.trainerDynamaxReviewStale) return 'trainerDynamax';
  if (diagnostic.domain === 'workflow.shakingTrees' || diagnostic.code?.startsWith('KM-SWSH-TREES-')) return 'shakingTrees';
  if (diagnostic.domain === 'workflow.heldItemChance' || diagnostic.code?.startsWith('KM-SWSH-HELD-ITEM-')) return 'heldItemChance';
  if (diagnostic.domain === 'workflow.gameOptions' || diagnostic.code?.startsWith('KM-SWSH-GAME-OPTIONS-')) return 'gameOptions';
  if (diagnostic.domain === 'workflow.obedience' || diagnostic.code?.startsWith('KM-SWSH-OBEDIENCE-')) return 'obedience';
  if (diagnostic.domain === 'workflow.hyperTraining' || diagnostic.code === projectBridgeErrorCodes.hyperTrainingItemsInvalid) return 'hyperTraining';
  if (diagnostic.domain === 'workflow.marnieBoosts' || diagnostic.code?.startsWith('KM-SWSH-MARNIE-')) return 'marnieBoosts';
  if (diagnostic.domain === 'workflow.dynamicGymLeaders' || diagnostic.code?.startsWith('KM-SWSH-DYNAMIC-GYM-')) return 'dynamicGymLeaders';
  if (diagnostic.domain === 'workflow.pokemonFollowers' || diagnostic.code?.startsWith('KM-SWSH-POKEMON-FOLLOWERS-')) return 'pokemonFollowers';
  if (diagnostic.domain === 'workflow.weatherman' || diagnostic.code?.startsWith('KM-SWSH-WEATHERMAN-')) return 'weatherman';
  if (diagnostic.domain === 'workflow.moveRestoration' || diagnostic.code?.startsWith('KM-SWSH-MOVE-RESTORATION-')) return 'moveRestoration';
  if (diagnostic.code === projectBridgeErrorCodes.aiFlagsRepairInvalid) return 'fixAiFlags';
  if (diagnostic.code === projectBridgeErrorCodes.raidDensInvalid || diagnostic.domain === 'workflow.raidDens') {
    return 'raidDens';
  }
  if (diagnostic.code?.startsWith('KM-SWSH-POKE-JOBS-') || diagnostic.domain === 'workflow.pokeJobs') {
    return 'pokeJobs';
  }
  if (diagnostic.code?.startsWith('KM-SWSH-Y-COMM-') || diagnostic.domain === 'workflow.yComm') {
    return 'yComm';
  }
  if (diagnostic.code?.startsWith('KM-SWSH-CUSTOM-GIFTS-') || diagnostic.domain === 'workflow.customGifts') {
    return 'mysteryGift';
  }
  if (diagnostic.code === projectBridgeErrorCodes.trainerWhiteoutInvalid || diagnostic.domain === 'workflow.trainerWhiteout') {
    return 'trainerWhiteout';
  }
  if (diagnostic.field === 'changePlanSourceFingerprint' &&
    diagnostic.code === projectBridgeErrorCodes.dataInvalid && diagnostic.domain) {
    const normalizedDomain = diagnostic.domain
      .replace(/([a-z0-9])([A-Z])/gu, '$1-$2')
      .toLowerCase();
    const editor = capabilityByDomain.get(normalizedDomain)?.id;
    if (editor) return editor;
  }
  if (diagnostic.code && outputCodes.has(diagnostic.code)) {
    return 'changes';
  }
  if (diagnostic.code && projectCodes.has(diagnostic.code)) {
    return 'health';
  }
  if (diagnostic.code && settingsCodes.has(diagnostic.code)) {
    return 'settings';
  }
  if (!diagnostic.domain) {
    return null;
  }
  return capabilityByDomain.get(diagnostic.domain)?.id ?? null;
}
