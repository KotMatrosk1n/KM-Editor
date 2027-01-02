/* SPDX-License-Identifier: GPL-3.0-only */
import { z } from 'zod';
import { apiDiagnosticSchema, editSessionSchema, projectGameSchema, projectPathsSchema, type EditSession } from './contracts';

export const weathermanLocationSchema = z.enum(['off', 'motostoke', 'hammerlocke', 'both']);
export type WeathermanLocation = z.infer<typeof weathermanLocationSchema>;
export const weathermanDefaultPrice = 5_000;
export const weathermanMaximumPrice = 9_999_999;
export const weathermanDefaultMinutes = 60;
export const weathermanMaximumHours = 24;
const priceSchema = z.number().int().min(0).max(weathermanMaximumPrice);
const durationSchema = z.number().int().min(1).max(weathermanMaximumHours * 60);
export type WeathermanSetting = { location: WeathermanLocation; price: number; durationMinutes: number };

export const weathermanWorkflowSchema = z.strictObject({
  canEdit: z.boolean(), detectedGame: projectGameSchema.nullable(), location: weathermanLocationSchema.nullable(),
  price: priceSchema, durationMinutes: durationSchema, needsUpdate: z.boolean(), diagnostics: z.array(apiDiagnosticSchema)
}).refine(workflow => !workflow.canEdit || workflow.detectedGame === 'sword' || workflow.detectedGame === 'shield');
export const loadWeathermanRequestSchema = z.strictObject({ paths: projectPathsSchema });
export const stageWeathermanRequestSchema = z.strictObject({ paths: projectPathsSchema,
  location: weathermanLocationSchema, price: priceSchema, session: editSessionSchema.nullable(),
  hours: z.number().int().min(0).max(weathermanMaximumHours), minutes: z.number().int().min(0).max(59)
}).refine(({ hours, minutes }) => durationSchema.safeParse(hours * 60 + minutes).success);
export const loadWeathermanResponseSchema = z.strictObject({ workflow: weathermanWorkflowSchema });
export const stageWeathermanResponseSchema = z.strictObject({ workflow: weathermanWorkflowSchema,
  session: editSessionSchema, diagnostics: z.array(apiDiagnosticSchema) });
export type WeathermanWorkflow = z.infer<typeof weathermanWorkflowSchema>;
export type LoadWeathermanRequest = z.infer<typeof loadWeathermanRequestSchema>;
export type LoadWeathermanResponse = z.infer<typeof loadWeathermanResponseSchema>;
export type StageWeathermanRequest = z.infer<typeof stageWeathermanRequestSchema>;
export type StageWeathermanResponse = z.infer<typeof stageWeathermanResponseSchema>;

export function parseWeathermanSetting(value: string | null | undefined): WeathermanSetting | null {
  if (!value) return null;
  const [name, amount, duration, extra] = value.split('/');
  const location = weathermanLocationSchema.safeParse(name);
  if (!location.success || extra !== undefined || (location.data === 'off' && amount !== undefined)) return null;
  const price = amount === undefined ? weathermanDefaultPrice : Number(amount);
  const durationMinutes = duration === undefined ? weathermanDefaultMinutes : Number(duration);
  if (amount !== undefined && (String(price) !== amount || !priceSchema.safeParse(price).success ||
    (price === weathermanDefaultPrice && duration === undefined))) return null;
  if (duration !== undefined && (String(durationMinutes) !== duration || durationMinutes === weathermanDefaultMinutes ||
    !durationSchema.safeParse(durationMinutes).success)) return null;
  return { location: location.data, price, durationMinutes };
}

export function getWeathermanPending(session: EditSession | null): WeathermanSetting | null {
  const edits = session?.pendingEdits.filter(edit => edit.domain === 'workflow.weatherman') ?? [];
  if (edits.length !== 1 || !session?.hasPendingChanges || !session.sessionId.trim()) return null;
  const edit = edits[0];
  if (edit.recordId !== 'weatherman' || edit.field !== 'location' ||
    edit.summary !== 'Stage Weatherman.' ||
    edit.sources.length !== 1 || edit.sources[0].layer !== 'pending' ||
    edit.sources[0].relativePath !== `pending/weatherman/${edit.newValue}`) return null;
  return parseWeathermanSetting(edit.newValue);
}
