/* SPDX-License-Identifier: GPL-3.0-only */

import { z } from 'zod';
import { apiDiagnosticSchema, editSessionSchema, projectPathsSchema, workflowSummarySchema } from './contracts';

const rowId = z.string().regex(/^[0-4]:[01]:[0-9]{1,5}:[0-9]{1,10}$/u);
const speciesId = z.number().int().min(1).max(65535);
const formId = z.number().int().min(0).max(4294967295);
const starBarrageRowSchema = z.strictObject({
  id: rowId, squad: z.number().int().min(0).max(4), rematch: z.boolean(),
  speciesId, formId, slotCount: z.number().int().min(1).max(40960)
});
const starBarrageOptionSchema = z.strictObject({
  speciesId, formId, speciesLabel: z.string(), formLabel: z.string()
});
const starBarrageUpdateSchema = z.strictObject({ rowId, speciesId, formId });
const starBarrageWorkflowSchema = z.strictObject({
  summary: workflowSummarySchema,
  sourceRevision: z.string().max(64),
  rows: z.array(starBarrageRowSchema).max(4096),
  options: z.array(starBarrageOptionSchema).max(65536),
  diagnostics: z.array(apiDiagnosticSchema)
}).refine(workflow => workflow.summary.id === 'starBarrage');

export const loadStarBarrageRequestSchema = z.strictObject({ paths: projectPathsSchema, session: editSessionSchema.nullable() });
export const loadStarBarrageResponseSchema = z.strictObject({ workflow: starBarrageWorkflowSchema });
export const stageStarBarrageRequestSchema = loadStarBarrageRequestSchema.extend({
  sourceRevision: z.string().regex(/^[A-F0-9]{64}$/u),
  updates: z.array(starBarrageUpdateSchema).min(1).max(4096)
});
export const stageStarBarrageResponseSchema = z.strictObject({
  workflow: starBarrageWorkflowSchema, session: editSessionSchema, diagnostics: z.array(apiDiagnosticSchema)
});

export type StarBarrageWorkflow = z.infer<typeof starBarrageWorkflowSchema>;
export type StarBarrageRow = z.infer<typeof starBarrageRowSchema>;
export type StarBarrageOption = z.infer<typeof starBarrageOptionSchema>;
export type StarBarrageUpdate = z.infer<typeof starBarrageUpdateSchema>;
export type LoadStarBarrageRequest = z.infer<typeof loadStarBarrageRequestSchema>;
export type LoadStarBarrageResponse = z.infer<typeof loadStarBarrageResponseSchema>;
export type StageStarBarrageRequest = z.infer<typeof stageStarBarrageRequestSchema>;
export type StageStarBarrageResponse = z.infer<typeof stageStarBarrageResponseSchema>;
