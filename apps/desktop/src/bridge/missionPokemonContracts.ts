/* SPDX-License-Identifier: GPL-3.0-only */

import { z } from 'zod';
import { apiDiagnosticSchema, editSessionSchema, projectPathsSchema } from './contracts';
import { createMissionPokemonSchemas } from './mainMission20Contracts';

const missionId = z.enum(['mainMission35', 'sideMission96', 'sideMission104']);
export const missionPokemonSlotIdSchema = z.enum([
  'aegislash', 'honedge1', 'honedge2', 'carbink', 'haunter', 'onix', 'garbodor', 'vanilluxe', 'gourgeist',
  'beedrill', 'ariados', 'scyther', 'heracross', 'pinsir'
]);
const sourceRevisionSchema = z.string().regex(/^[A-F0-9]{64}$/u);
const { updateSchema, workflowSchema } = createMissionPokemonSchemas(missionId.options, missionPokemonSlotIdSchema);

export const loadMissionPokemonRequestSchema = z.strictObject({ paths: projectPathsSchema, missionId });
export const loadMissionPokemonResponseSchema = z.strictObject({ workflow: workflowSchema });
export const stageMissionPokemonRequestSchema = loadMissionPokemonRequestSchema.extend({
  session: editSessionSchema,
  sourceRevision: sourceRevisionSchema,
  updates: z.array(updateSchema).min(1).max(missionPokemonSlotIdSchema.options.length)
});
export const stageMissionPokemonResponseSchema = z.strictObject({
  session: editSessionSchema,
  diagnostics: z.array(apiDiagnosticSchema)
});

export type MissionPokemonWorkflow = z.infer<typeof workflowSchema>;
export type MissionPokemonUpdate = z.infer<typeof updateSchema>;
export type LoadMissionPokemonRequest = z.infer<typeof loadMissionPokemonRequestSchema>;
export type LoadMissionPokemonResponse = z.infer<typeof loadMissionPokemonResponseSchema>;
export type StageMissionPokemonRequest = z.infer<typeof stageMissionPokemonRequestSchema>;
export type StageMissionPokemonResponse = z.infer<typeof stageMissionPokemonResponseSchema>;
