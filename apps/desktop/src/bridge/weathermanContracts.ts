/* SPDX-License-Identifier: GPL-3.0-only */
import { z } from 'zod';
import { apiDiagnosticSchema, editSessionSchema, projectGameSchema, projectPathsSchema, type EditSession } from './contracts';

export const weathermanLocationSchema = z.enum(['off', 'motostoke', 'hammerlocke', 'both']);
export type WeathermanLocation = z.infer<typeof weathermanLocationSchema>;

export const weathermanWorkflowSchema = z.strictObject({
  canEdit: z.boolean(), detectedGame: projectGameSchema.nullable(), location: weathermanLocationSchema.nullable(),
  diagnostics: z.array(apiDiagnosticSchema)
}).refine(workflow => !workflow.canEdit || workflow.detectedGame === 'sword' || workflow.detectedGame === 'shield');
export const loadWeathermanRequestSchema = z.strictObject({ paths: projectPathsSchema });
export const stageWeathermanRequestSchema = z.strictObject({ paths: projectPathsSchema,
  location: weathermanLocationSchema, session: editSessionSchema.nullable() });
export const loadWeathermanResponseSchema = z.strictObject({ workflow: weathermanWorkflowSchema });
export const stageWeathermanResponseSchema = z.strictObject({ workflow: weathermanWorkflowSchema,
  session: editSessionSchema, diagnostics: z.array(apiDiagnosticSchema) });
export type WeathermanWorkflow = z.infer<typeof weathermanWorkflowSchema>;
export type LoadWeathermanRequest = z.infer<typeof loadWeathermanRequestSchema>;
export type LoadWeathermanResponse = z.infer<typeof loadWeathermanResponseSchema>;
export type StageWeathermanRequest = z.infer<typeof stageWeathermanRequestSchema>;
export type StageWeathermanResponse = z.infer<typeof stageWeathermanResponseSchema>;

export function getWeathermanPending(session: EditSession | null): WeathermanLocation | null {
  const edits = session?.pendingEdits.filter(edit => edit.domain === 'workflow.weatherman') ?? [];
  if (edits.length !== 1 || !session?.hasPendingChanges || !session.sessionId.trim()) return null;
  const edit = edits[0];
  if (edit.recordId !== 'weatherman' || edit.field !== 'location' ||
    edit.summary !== 'Stage Weatherman.' ||
    edit.sources.length !== 1 || edit.sources[0].layer !== 'pending' ||
    edit.sources[0].relativePath !== `pending/weatherman/${edit.newValue}`) return null;
  const location = weathermanLocationSchema.safeParse(edit.newValue);
  return location.success ? location.data : null;
}
