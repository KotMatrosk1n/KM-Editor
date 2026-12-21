/* SPDX-License-Identifier: GPL-3.0-only */

import { z } from 'zod';
import { apiDiagnosticSchema, editSessionSchema, projectPathsSchema, workflowSummarySchema } from './contracts';

export const mainMission20SlotIdSchema = z.enum(['left', 'center', 'right', 'post-battle']);
const speciesSchema = z.number().int().min(1).max(65535);
const formSchema = z.number().int().min(0).max(65535);
const sourceRevisionSchema = z.string().regex(/^[A-F0-9]{64}$/u);
const pokemonSchema = z.strictObject({ species: speciesSchema, form: formSchema, alpha: z.boolean().nullish() });
export function createMissionPokemonSchemas<const Slots extends Record<string, string>>(id: string | readonly string[], slotIds: z.ZodEnum<Slots>) {
  const updateSchema = pokemonSchema.extend({ slotId: slotIds });
  const workflowSchema = z.strictObject({
    summary: workflowSummarySchema,
    sourceRevision: z.union([sourceRevisionSchema, z.literal('')]),
    missionTitle: z.string(),
    slots: z.array(pokemonSchema.extend({
      id: slotIds, originalSpecies: speciesSchema, originalForm: formSchema,
      originalAlpha: z.boolean().nullish(), needsSceneSync: z.boolean().optional()
    })).max(slotIds.options.length),
    speciesOptions: z.array(z.strictObject({
      value: speciesSchema, label: z.string(), spriteName: z.string().optional(),
      formOptions: z.array(z.strictObject({ value: formSchema, label: z.string() })).min(1)
    })),
    diagnostics: z.array(apiDiagnosticSchema)
  }).refine(workflow => typeof id === 'string' ? workflow.summary.id === id : id.includes(workflow.summary.id));
  return { updateSchema, workflowSchema };
}

const { updateSchema, workflowSchema } = createMissionPokemonSchemas('mainMission20', mainMission20SlotIdSchema);

export const loadMainMission20RequestSchema = z.strictObject({ paths: projectPathsSchema });
export const loadMainMission20ResponseSchema = z.strictObject({ workflow: workflowSchema });
export const stageMainMission20RequestSchema = loadMainMission20RequestSchema.extend({
  session: editSessionSchema,
  sourceRevision: sourceRevisionSchema,
  updates: z.array(updateSchema).min(1).max(mainMission20SlotIdSchema.options.length)
});
export const stageMainMission20ResponseSchema = z.strictObject({
  session: editSessionSchema,
  diagnostics: z.array(apiDiagnosticSchema)
});

export type MainMission20Workflow = z.infer<typeof workflowSchema>;
export type MainMission20Pokemon = z.infer<typeof pokemonSchema>;
export type MainMission20Update = z.infer<typeof updateSchema>;
export type LoadMainMission20Request = z.infer<typeof loadMainMission20RequestSchema>;
export type LoadMainMission20Response = z.infer<typeof loadMainMission20ResponseSchema>;
export type StageMainMission20Request = z.infer<typeof stageMainMission20RequestSchema>;
export type StageMainMission20Response = z.infer<typeof stageMainMission20ResponseSchema>;

export function readMainMission20PendingPokemon(edit: { field?: string | null; newValue?: string | null }) {
  const value = edit.newValue ?? '';
  const match = edit.field === 'species-form' ? /^(\d+):(\d+)$/u.exec(value)
    : edit.field === 'species-form-alpha' ? /^(\d+):(\d+):([01])$/u.exec(value)
    : edit.field === 'species' ? /^(\d+)$/u.exec(value)
    : null;
  if (!match) return undefined;
  const parsed = pokemonSchema.safeParse({ species: Number(match[1]), form: Number(match[2] ?? 0),
    ...(match[3] == null ? {} : { alpha: match[3] === '1' }) });
  return parsed.success ? parsed.data : undefined;
}

export function sameMainMission20Pokemon(left: MainMission20Pokemon | undefined, right: MainMission20Pokemon) {
  return left?.species === right.species && left.form === right.form && (left.alpha ?? null) === (right.alpha ?? null);
}
