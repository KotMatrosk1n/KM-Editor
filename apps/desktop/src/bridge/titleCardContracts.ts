/* SPDX-License-Identifier: GPL-3.0-only */

import { z } from 'zod';
import { apiDiagnosticSchema, editSessionSchema, projectPathsSchema, workflowSummarySchema } from './contracts';

const revisionSchema = z.string().regex(/^[A-F0-9]{64}$/u);
const cardSchema = z.strictObject({
  revision: revisionSchema,
  preview: z.string(),
  originalPreview: z.string(),
  isOriginal: z.boolean()
});
const workflowSchema = z.strictObject({
  summary: workflowSummarySchema,
  card: cardSchema.nullish(),
  diagnostics: z.array(apiDiagnosticSchema)
});

export const loadTitleCardRequestSchema = z.strictObject({ paths: projectPathsSchema });
export const loadTitleCardResponseSchema = z.strictObject({ workflow: workflowSchema });
export const stageTitleCardRequestSchema = loadTitleCardRequestSchema.extend({
  session: editSessionSchema,
  sourceRevision: revisionSchema,
  text: z.string().min(1).max(64).nullable(),
  mask: z.string().min(1).max(180_000).nullable()
});
export const stageTitleCardResponseSchema = z.strictObject({
  session: editSessionSchema,
  diagnostics: z.array(apiDiagnosticSchema)
});

export type TitleCardWorkflow = z.infer<typeof workflowSchema>;
export type LoadTitleCardRequest = z.infer<typeof loadTitleCardRequestSchema>;
export type LoadTitleCardResponse = z.infer<typeof loadTitleCardResponseSchema>;
export type StageTitleCardRequest = z.infer<typeof stageTitleCardRequestSchema>;
export type StageTitleCardResponse = z.infer<typeof stageTitleCardResponseSchema>;
