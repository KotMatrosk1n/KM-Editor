/* SPDX-License-Identifier: GPL-3.0-only */

import { useCallback, useState } from 'react';
import { type ApiDiagnostic, type ChangePlanOutputMode } from '../bridge/contracts';
import { type WorkbenchSection } from '../workbenchStore';
import { type WorkflowPanelOutput } from './workflowPanels';

export type ScopedEditorPanelState = WorkflowPanelOutput & {
  changePlanSessionSignature: string | null;
  outputMode?: ChangePlanOutputMode;
};

export const scopedEditorPanelSectionIds = new Set<WorkbenchSection>([
  'angeFight',
  'mainMission20',
  'sideMission70',
  'mainMission35',
  'sideMission96',
  'endgameScenes',
  'sideMission103',
  'sideMission104',
  'sideMission111',
  'titleCard',
  'bagHook',
  'royalCandy',
  'startingItems',
  'npcItemGift',
  'catchCap',
  'ivScreen',
  'hyperTraining',
  'shinyRate',
  'tmMachineControls',
  'habitatCoordinates',
  'bbqRewards',
  'supportBoard',
  'snacksworth',
  'starmobiles',
  'starBarrage',
  'raidDens',
  'trainerWhiteout',
  'typeChart',
  'fairyGymBoosts',
  'dynamicGymLeaders',
  'pokemonFollowers',
  'weatherman',
  'moveRestoration',
  'fashionUnlock',
  'fashionCatalog',
  'gymUniformRemoval',
  'hyperspaceBypass'
]);

export function useScopedEditorPanelOutput(currentEditSessionSignature: string | null) {
  const [scopedEditorPanelStates, setScopedEditorPanelStates] = useState<
    Partial<Record<WorkbenchSection, ScopedEditorPanelState>>
  >({});

  const getScopedEditorPanelOutput = useCallback(
    (section: WorkbenchSection): WorkflowPanelOutput => {
      const state = scopedEditorPanelStates[section];
      const isPlanCurrent =
        state?.changePlan !== null &&
        state?.changePlan !== undefined &&
        currentEditSessionSignature !== null &&
        currentEditSessionSignature === state.changePlanSessionSignature;

      return {
        actionDiagnostics: state?.actionDiagnostics ?? [],
        applyResult: state?.applyResult ?? null,
        changePlan: isPlanCurrent ? state.changePlan : null
      };
    },
    [currentEditSessionSignature, scopedEditorPanelStates]
  );

  const clearScopedEditorPanelState = useCallback((section?: WorkbenchSection) => {
    if (section === undefined) {
      setScopedEditorPanelStates({});
      return;
    }

    setScopedEditorPanelStates((currentStates) => {
      if (!(section in currentStates)) {
        return currentStates;
      }

      const nextStates = { ...currentStates };
      delete nextStates[section];
      return nextStates;
    });
  }, []);

  const setScopedEditorPanelDiagnostics = useCallback(
    (section: WorkbenchSection, diagnostics: ApiDiagnostic[]) => {
      setScopedEditorPanelStates((currentStates) => ({
        ...currentStates,
        [section]: {
          actionDiagnostics: diagnostics,
          applyResult: null,
          changePlan: null,
          changePlanSessionSignature: null
        }
      }));
    },
    []
  );

  return {
    clearScopedEditorPanelState,
    getScopedEditorPanelOutput,
    scopedEditorPanelStates,
    setScopedEditorPanelDiagnostics,
    setScopedEditorPanelStates
  };
}
