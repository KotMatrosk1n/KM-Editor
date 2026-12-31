/* SPDX-License-Identifier: GPL-3.0-only */
import { z } from 'zod';
import type { EditSession } from './contracts';

const variant = z.strictObject({
  key: z.string(), card: z.string().length(952), original: z.string().length(952).nullable(), randomForm: z.literal(true).optional()
});
export const missionLimits = { main: 42, hyperspace: 14, side: 200, extra: 3 } as const;
const mission = z.string().refine(value => {
  const [kind, number] = value.split(':');
  return /^[a-z]+:[1-9][0-9]{0,2}$/.test(value) && Object.hasOwn(missionLimits, kind)
    && +number <= missionLimits[kind as keyof typeof missionLimits];
});
export function canStartAfter(claim: number, mission: string, gifts: { claim: number; startAfterMission?: string }[]) {
  if (claim !== 2002 && claim !== 2003) return false;
  const self = claim === 2002 ? 'extra:1' : 'extra:2';
  const other = claim === 2002 ? 2003 : 2002;
  const otherMission = claim === 2002 ? 'extra:2' : 'extra:1';
  return mission !== self && !(mission === otherMission && gifts.some(g => g.claim === other && g.startAfterMission === self));
}

const gift = z.strictObject({
  key: z.string(), claim: z.int().positive().max(2047), name: z.string().max(80),
  enabled: z.boolean(), listed: z.boolean(), code: z.string().max(16), selected: z.int().nonnegative(),
  variants: z.array(variant).min(1).max(64),
  afterMission: mission.optional(), unlockEvent: z.literal([0, 2004, 2002, 2003]).optional(),
  startAfterMission: mission.optional()
}).refine(g => g.selected < g.variants.length && (!g.unlockEvent || ![2004, 2002, 2003].includes(g.claim)));

export const zaGiftLibrarySchema = z.strictObject({
  version: z.literal(1), access: z.array(z.int().min(0).max(2)).length(3),
  reservations: z.record(z.string(), z.int().min(1000).max(1499)), gifts: z.array(gift).min(3).max(128),
  releaseIds: z.array(z.int().min(1000).max(1499)).min(1).max(500).optional()
}).refine(({ gifts }) => gifts.every(g => !g.startAfterMission || canStartAfter(g.claim, g.startAfterMission, gifts)));
const labels = z.record(z.string(), z.string());
export const zaGiftChangeSchema = z.strictObject({ revision: z.string(), library: zaGiftLibrarySchema });
export const zaGiftWorkflowSchema = zaGiftChangeSchema.extend({
  receiverIssue: z.string().nullable(), receiverUpdateAvailable: z.boolean(), eventIssues: z.array(z.string().nullable()).length(3),
  choices: z.strictObject({ items: labels, moves: labels, species: labels, fashion: labels, titles: labels, natures: z.array(z.string()),
    missions: labels, ribbons: labels, locations: labels, forms: z.record(z.string(), z.array(z.int())) })
});
export type ZaGiftWorkflow = z.infer<typeof zaGiftWorkflowSchema>;
export type ZaGiftChange = z.infer<typeof zaGiftChangeSchema>;
export type ZaGiftLibrary = z.infer<typeof zaGiftLibrarySchema>;
export type ZaGift = z.infer<typeof gift>;

export function getPendingZaGifts(session: EditSession | null): ZaGiftLibrary | null {
  const edit = session?.pendingEdits.find(e => e.domain === 'workflow.customGifts' && e.recordId === 'za-library' && e.field === 'library');
  if (!edit || !session?.hasPendingChanges) return null;
  try { return zaGiftLibrarySchema.parse(JSON.parse(edit.newValue ?? '')); }
  catch { return null; }
}

export function matchesZaGiftStage(change: ZaGiftChange, before: EditSession, after: EditSession, applied?: ZaGiftWorkflow | null) {
  // Parse both sides in schema order. The two mission selectors can be edited in either order.
  const expected = JSON.stringify(zaGiftLibrarySchema.parse(change.library));
  if (after.hasPendingChanges) return JSON.stringify(getPendingZaGifts(after)) === expected;
  // Restaging the applied library clears the last pending edit.
  return after.pendingEdits.length === 0 && getPendingZaGifts(before) !== null && applied?.revision === change.revision
    && JSON.stringify(applied.library) === expected;
}
