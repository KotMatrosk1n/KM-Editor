/* SPDX-License-Identifier: GPL-3.0-only */

import type { MoveEditableField, MoveRecord } from '../../bridge/contracts';
import {
  getEditableMoveFieldValue,
  getMoveEditableFieldGroup,
  getMoveRuntimeVariants,
  getMoveRuntimeView,
  resolveMoveRuntimeVariant
} from '../../movesEditor';

export type MoveFilterMode = 'standard' | 'za' | 'pla';

export type MoveFilterRow = {
  available: boolean;
  type?: string;
  category?: string;
  target?: string;
  priority?: string;
  flags: string[];
  power?: number;
  accuracy?: number;
  cost?: number;
  alwaysHits?: boolean;
  boss?: boolean;
  styles?: boolean;
};

export const emptyMoveFilters = {
  available: false,
  boss: false,
  styles: false,
  alwaysHits: false,
  type: '',
  category: '',
  target: '',
  priority: '',
  flag: '',
  powerMin: '',
  powerMax: '',
  accuracyMin: '',
  accuracyMax: '',
  costMin: '',
  costMax: ''
};
export type MoveFilters = typeof emptyMoveFilters;
export const rangeKeys = ['power', 'accuracy', 'cost'] as const;

export function moveFilterCount(filters: MoveFilters) {
  return Object.values(filters).filter(Boolean).length
    - rangeKeys.filter(key => filters[`${key}Min`] && filters[`${key}Max`]).length;
}

export function matchesMoveFilters(row: MoveFilterRow, filters: MoveFilters) {
  if (filters.available && !row.available
    || filters.boss && !row.boss
    || filters.styles && !row.styles
    || filters.alwaysHits && !row.alwaysHits
    || filters.type && filters.type !== row.type
    || filters.category && filters.category !== row.category
    || filters.target && filters.target !== row.target
    || filters.priority && filters.priority !== row.priority
    || filters.flag && !row.flags.includes(filters.flag)) return false;

  return rangeKeys.every(key => {
    const min = filters[`${key}Min`];
    const max = filters[`${key}Max`];
    const value = row[key];
    return (!min && !max) || (value !== undefined
      && (!min || value >= Number(min)) && (!max || value <= Number(max)));
  });
}

export function getMoveFilterRows(
  moves: MoveRecord[],
  runtimeGame: boolean,
  editableFields: MoveEditableField[],
  variants: Record<string, number>
) {
  const runtimeFlags = editableFields.filter(field =>
    field.field.startsWith('battle.') && getMoveEditableFieldGroup(field) === 'Runtime Flags'
  );
  // The Z-A catalog and battle records use different capitalization for shared flags.
  const flagLabels = new Map(runtimeFlags.map(field => [field.label.toLowerCase(), field.label]));
  return new Map(moves.map(move => [move.moveId,
    getMoveFilterRow(move, runtimeGame, runtimeFlags, flagLabels, variants[move.moveId])
  ]));
}

function getMoveFilterRow(
  move: MoveRecord,
  runtimeGame: boolean,
  runtimeFlags: MoveEditableField[],
  flagLabels: Map<string, string>,
  requestedVariant?: number
): MoveFilterRow {
  // Scarlet and Violet mark the empty move slot (ID 0) as enabled.
  const available = move.moveId > 0 && move.canUseMove;
  if (move.hasRuntimeData) {
    const view = getMoveRuntimeView(move, resolveMoveRuntimeVariant(move, requestedVariant));
    const battle = view?.battleRow;
    return {
      available,
      type: battle?.typeName,
      category: battle?.damageTypeName,
      power: battle?.power,
      accuracy: view?.timingRow?.hitPercent,
      cost: view?.timingRow?.cooldown,
      flags: battle ? runtimeFlags
        .filter(field => field.field.startsWith(`battle.${battle.variant}.`) && getEditableMoveFieldValue(move, field.field) === 1)
        .map(field => field.label) : [],
      boss: getMoveRuntimeVariants(move).includes(2)
    };
  }

  return {
    available,
    type: move.typeName,
    category: move.categoryName,
    power: move.power,
    accuracy: move.accuracy === 0 || move.accuracy === 101 ? undefined : move.accuracy,
    alwaysHits: move.accuracy === 101,
    cost: runtimeGame ? undefined : move.pp,
    target: move.targetName,
    priority: String(move.priority),
    flags: move.flags.filter(flag => flag.enabled).map(flag => flagLabels.get(flag.label.toLowerCase()) ?? flag.label)
  };
}
