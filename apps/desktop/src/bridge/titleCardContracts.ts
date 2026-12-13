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
export const titleCardFormatLimits = {
  fontSize: { min: 8, max: 96 },
  letterSpacing: { min: 0, max: 48 }
} as const;

function pixelValue({ min, max }: { min: number; max: number }) {
  return z.number().int().min(min).max(max);
}

export const titleCardFormatSchema = z.object({
  fontSize: pixelValue(titleCardFormatLimits.fontSize),
  letterSpacing: pixelValue(titleCardFormatLimits.letterSpacing)
});
export type TitleCardFormat = z.infer<typeof titleCardFormatSchema>;

export const bundledTitleCardFonts = {
  'montserrat': 'Montserrat ExtraBold',
  'bebas-neue': 'Bebas Neue',
  'cinzel': 'Cinzel Bold',
  'orbitron': 'Orbitron Bold',
  'press-start-2p': 'Press Start 2P',
  'noto-sans': 'Noto Sans Bold'
};
export const titleCardFontIdSchema = z.string().max(71).refine(id =>
  (id.startsWith('bundled:') && Object.hasOwn(bundledTitleCardFonts, id.slice(8)))
  || (/^system:[^\p{Cc}]+$/u.test(id) && id.length <= 70)
  || /^import:[a-f0-9]{64}$/u.test(id));

export const stageTitleCardRequestSchema = loadTitleCardRequestSchema.extend({
  session: editSessionSchema,
  sourceRevision: revisionSchema,
  text: z.string().min(1).max(64).nullable(),
  mask: z.string().min(1).max(180_000).nullable(),
  fontId: titleCardFontIdSchema.optional(),
  ...titleCardFormatSchema.partial().shape
}).refine(({ text, mask, fontSize, letterSpacing, fontId }) =>
  (fontId === undefined || fontSize !== undefined) &&
  (text === null) === (mask === null) && (fontSize === undefined) === (letterSpacing === undefined)
  && (text !== null || fontSize === undefined));
export const stageTitleCardResponseSchema = z.strictObject({
  session: editSessionSchema,
  diagnostics: z.array(apiDiagnosticSchema)
});

export type TitleCardWorkflow = z.infer<typeof workflowSchema>;
export type LoadTitleCardRequest = z.infer<typeof loadTitleCardRequestSchema>;
export type LoadTitleCardResponse = z.infer<typeof loadTitleCardResponseSchema>;
export type StageTitleCardRequest = z.infer<typeof stageTitleCardRequestSchema>;
export type StageTitleCardResponse = z.infer<typeof stageTitleCardResponseSchema>;
