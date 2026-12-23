/* SPDX-License-Identifier: GPL-3.0-only */

import { z } from 'zod';
import { apiDiagnosticSchema, editSessionSchema, projectPathsSchema } from './contracts';
import { createMissionPokemonSchemas } from './mainMission20Contracts';

const missionId = z.enum(['mainMission35', 'sideMission96', 'sideMission103', 'sideMission104', 'sideMission111', 'endgameScenes']);
export const missionPokemonSlotIdSchema = z.enum([
  'aegislash', 'honedge1', 'honedge2', 'garbodor', 'vanilluxe', 'gourgeist',
  'battle-aegislash', 'battle-honedge1', 'battle-honedge2',
  'furfrou1', 'furfrou2', 'furfrou3', 'furfrou4', 'furfrou5',
  'gengar', 'kangaskhan', 'pidgeot', 'garchomp', 'scizor', 'sharpedo1',
  'sharpedo2', 'falinks', 'blastoise', 'steelix', 'lopunny', 'beedrill1',
  'beedrill2', 'salamence', 'aggron', 'houndoom1', 'houndoom2', 'houndoom3',
  'abomasnow1', 'abomasnow2', 'gardevoir', 'gallade', 'metagross', 'aerodactyl',
  'alakazam',
  'scyther', 'heracross', 'pinsir', 'cleffa', 'pichu'
]);
const sourceRevisionSchema = z.string().regex(/^[A-F0-9]{64}$/u);
const { updateSchema, workflowSchema } = createMissionPokemonSchemas(missionId.options, missionPokemonSlotIdSchema);

export const loadMissionPokemonRequestSchema = z.strictObject({ paths: projectPathsSchema, missionId });
export const loadMissionPokemonResponseSchema = z.strictObject({ workflow: workflowSchema });
export const stageMissionPokemonRequestSchema = loadMissionPokemonRequestSchema.extend({
  session: editSessionSchema,
  sourceRevision: sourceRevisionSchema,
  updates: z.array(updateSchema).min(1).max(27)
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

export function endgameActorLabel(workflow: { slots: { id: string; originalSpecies: number }[];
  speciesOptions: { value: number; label: string }[] } | null | undefined, id: string) {
  const original = workflow?.slots.find(slot => slot.id === id)?.originalSpecies;
  const name = workflow?.speciesOptions.find(option => option.value === original)?.label;
  const number = id.match(/\d+$/u)?.[0];
  return name ? (number ? `${name} ${number}` : name) : id;
}
