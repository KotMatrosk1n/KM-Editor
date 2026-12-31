/* SPDX-License-Identifier: GPL-3.0-only */

import { type EditSession } from '../../bridge/contracts';
import {
  zaFashionSelectionSchema,
  type ZaFashionCategory,
  type FashionUnlockAction,
  type FashionUnlockWorkflow
} from '../../bridge/fashionUnlockContracts';
import { calculatePendingPayloadSha256 } from '../../utils/pendingPayloadHash';

export const zaFashionCategoryLabels: Record<ZaFashionCategory, string> = {
  tops: 'Tops',
  bottoms: 'Bottoms',
  allInOne: 'All-in-one outfits',
  headwear: 'Headwear',
  eyewear: 'Eyewear',
  gloves: 'Gloves',
  legwear: 'Legwear',
  footwear: 'Footwear',
  satchels: 'Satchels',
  earrings: 'Earrings',
  hairstyles: 'Hairstyles',
  hairColor: 'Hair color',
  colorBlocking: 'Color blocking',
  balayage: 'Balayage',
  eyebrowColor: 'Eyebrow color',
  eyelashColor: 'Eyelash color',
  contacts: 'Contacts'
};

export function formatFashionUnlockPendingValue(
  payload: string | null | undefined,
  translateLiteral: (literal: string) => string
): string {
  const selection = zaFashionSelectionSchema.safeParse(payload?.split(','));
  return selection.success
    ? selection.data.map(id => translateLiteral(zaFashionCategoryLabels[id])).join(', ')
    : 'Unlock fashion ownership checks';
}

const fashionUnlockDomain = 'workflow.fashionUnlock';
const fashionUnlockSourcePath = 'exefs/main';

const pendingDefinitions = {
  install: {
    field: 'install',
    recordId: 'fashion-unlock-v1-install',
    summary: 'Stage Fashion Unlock install.'
  },
  uninstall: {
    field: 'uninstall',
    recordId: 'fashion-unlock-v1-uninstall',
    summary: 'Stage Fashion Unlock uninstall.'
  }
} as const;

export function getCanonicalFashionUnlockPendingAction(
  editSession: EditSession | null,
  workflow: FashionUnlockWorkflow | null
): FashionUnlockAction | null {
  if (
    !workflow ||
    editSession?.sessionId.trim().length === 0 ||
    editSession?.hasPendingChanges !== true ||
    editSession.pendingEdits.length !== 1
  ) {
    return null;
  }

  const edit = editSession.pendingEdits[0];
  const action = getPendingAction(edit?.recordId);
  if (!edit || action === null) {
    return null;
  }

  const definition = pendingDefinitions[action];
  if (
    edit.domain !== fashionUnlockDomain ||
    edit.field !== definition.field ||
    !edit.newValue ||
    (edit.newValue !== 'true' && !(workflow.editorFamily === 'za' && action === 'install' &&
      zaFashionSelectionSchema.safeParse(edit.newValue.split(',')).success)) ||
    edit.summary !== definition.summary ||
    !hasCanonicalSources(workflow, action, edit.sources, edit.newValue)
  ) {
    return null;
  }

  return action;
}

function getPendingAction(recordId: string | null | undefined): FashionUnlockAction | null {
  if (recordId === pendingDefinitions.install.recordId) {
    return 'install';
  }

  if (recordId === pendingDefinitions.uninstall.recordId) {
    return 'uninstall';
  }

  return null;
}

function hasCanonicalSources(
  workflow: FashionUnlockWorkflow,
  action: FashionUnlockAction,
  sources: EditSession['pendingEdits'][number]['sources'],
  payload: string
) {
  const expectedSources = workflow.editorFamily === 'swsh' || workflow.editorFamily === 'za'
    ? getVerifiedBaseSources(workflow, action, payload)
    : getSvSources(workflow, action);

  return (
    expectedSources !== null &&
    sources.length === expectedSources.length &&
    sources.every(
      (source, index) =>
        source.layer === expectedSources[index]?.layer &&
        source.relativePath === expectedSources[index]?.relativePath
    )
  );
}

function getVerifiedBaseSources(
  workflow: Extract<FashionUnlockWorkflow, { editorFamily: 'swsh' | 'za' }>,
  action: FashionUnlockAction,
  payload: string
) {
  if (
    workflow.provenance.sourceLayer !== 'base' &&
    workflow.provenance.sourceLayer !== 'layered'
  ) {
    return null;
  }

  return [
    { layer: 'base' as const, relativePath: fashionUnlockSourcePath },
    ...(workflow.provenance.sourceLayer === 'layered'
      ? [{ layer: 'layered' as const, relativePath: workflow.provenance.sourceFile }]
      : []),
    {
      layer: 'pending' as const,
      relativePath: `pending/fashion-unlock/${action}/${calculatePendingPayloadSha256(payload)}`
    }
  ];
}

function getSvSources(
  workflow: Extract<FashionUnlockWorkflow, { editorFamily: 'sv' }>,
  action: FashionUnlockAction
) {
  if (action === 'uninstall') {
    return [
      { layer: 'generated' as const, relativePath: fashionUnlockSourcePath },
      { layer: 'base' as const, relativePath: fashionUnlockSourcePath }
    ];
  }

  if (
    workflow.provenance.sourceLayer !== 'base' &&
    workflow.provenance.sourceLayer !== 'layered'
  ) {
    return null;
  }

  return [
    {
      layer: workflow.provenance.sourceLayer,
      relativePath: fashionUnlockSourcePath
    }
  ];
}
