/* SPDX-License-Identifier: GPL-3.0-only */

import { z } from 'zod';
import { apiDiagnosticSchema, editSessionSchema, projectPathsSchema } from './contracts';
import { createMissionPokemonSchemas } from './mainMission20Contracts';

export const sideMission70SlotIdSchema = z.enum(['arbok', 'glalie']);
const sourceRevisionSchema = z.string().regex(/^[A-F0-9]{64}$/u);
const { updateSchema, workflowSchema } = createMissionPokemonSchemas('sideMission70', sideMission70SlotIdSchema);

export const loadSideMission70RequestSchema = z.strictObject({ paths: projectPathsSchema });
export const loadSideMission70ResponseSchema = z.strictObject({ workflow: workflowSchema });
export const stageSideMission70RequestSchema = loadSideMission70RequestSchema.extend({
  session: editSessionSchema,
  sourceRevision: sourceRevisionSchema,
  updates: z.array(updateSchema).min(1).max(sideMission70SlotIdSchema.options.length)
});
export const stageSideMission70ResponseSchema = z.strictObject({
  session: editSessionSchema,
  diagnostics: z.array(apiDiagnosticSchema)
});

export type SideMission70Workflow = z.infer<typeof workflowSchema>;
export type SideMission70Update = z.infer<typeof updateSchema>;
export type LoadSideMission70Request = z.infer<typeof loadSideMission70RequestSchema>;
export type LoadSideMission70Response = z.infer<typeof loadSideMission70ResponseSchema>;
export type StageSideMission70Request = z.infer<typeof stageSideMission70RequestSchema>;
export type StageSideMission70Response = z.infer<typeof stageSideMission70ResponseSchema>;
