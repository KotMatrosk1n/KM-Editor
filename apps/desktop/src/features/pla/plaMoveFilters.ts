/* SPDX-License-Identifier: GPL-3.0-only */

import type { LoadPlaRequest, PlaPage, PlaProjectBridgeApi } from '../../bridge/plaProjectBridge';
import { matchesMoveFilters, type MoveFilterRow, type MoveFilters } from '../moves/moveFilters';

// Keep the bridge's 100-record limit. Search and paginate the combined move list locally.
export async function loadPlaMoves(
  bridge: PlaProjectBridgeApi,
  request: LoadPlaRequest,
  isCurrent: () => boolean,
  changedMessage: string
) {
  const { page } = await bridge.loadPla(request);
  const records = [...page.records];
  while (records.length < page.total && isCurrent()) {
    const { page: next } = await bridge.loadPla({ ...request, offset: records.length });
    if (next.revision !== page.revision || next.total !== page.total || next.records.length === 0) {
      throw new Error(changedMessage);
    }
    records.push(...next.records);
  }
  return { page: { ...page, records } };
}

export function filterPlaMoves(page: PlaPage, query: string, filters: MoveFilters, offset: number) {
  const choices = (key: string) => new Map(page.fields.find(field => field.key === key)
    ?.choices?.map(choice => [choice.value, choice.label]));
  const types = choices('type');
  const categories = choices('category');
  const search = query.trim().toLowerCase();
  const rows: MoveFilterRow[] = [];
  const searchResults: MoveFilterRow[] = [];
  const matches = page.records.filter(record => {
    const { type, category, power, accuracy, pp, priority, canStyle } = record.values;
    const row = {
      // The PLA catalog only exposes moves with the usable bit set.
      available: true, type: types.get(type), category: categories.get(category), priority,
      power: Number(power), accuracy: accuracy === '101' ? undefined : Number(accuracy),
      alwaysHits: accuracy === '101', cost: Number(pp), styles: canStyle === '1', flags: []
    };
    rows.push(row);
    if (search && !record.id.includes(search) && !record.label.toLowerCase().includes(search)) return false;
    searchResults.push(row);
    return matchesMoveFilters(row, filters);
  });
  const start = offset < matches.length ? offset : 0;
  return {
    rows, searchResults, start,
    page: { ...page, records: matches.slice(start, start + 100), total: matches.length }
  };
}
