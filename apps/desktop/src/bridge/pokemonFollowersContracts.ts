/* SPDX-License-Identifier: GPL-3.0-only */
import { z } from 'zod';
import { apiDiagnosticSchema, editSessionSchema, projectGameSchema, projectPathsSchema, type EditSession } from './contracts';

export const pokemonFollowersWorkflowSchema = z.strictObject({
  canEdit: z.boolean(), detectedGame: projectGameSchema.nullable(), enabled: z.boolean().nullable(),
  diagnostics: z.array(apiDiagnosticSchema)
}).refine(workflow => !workflow.canEdit || workflow.detectedGame === 'sword' || workflow.detectedGame === 'shield');
export const loadPokemonFollowersRequestSchema = z.strictObject({ paths: projectPathsSchema });
export const stagePokemonFollowersRequestSchema = z.strictObject({ paths: projectPathsSchema,
  enabled: z.boolean(), session: editSessionSchema.nullable() });
export const loadPokemonFollowersResponseSchema = z.strictObject({ workflow: pokemonFollowersWorkflowSchema });
export const stagePokemonFollowersResponseSchema = z.strictObject({ workflow: pokemonFollowersWorkflowSchema,
  session: editSessionSchema, diagnostics: z.array(apiDiagnosticSchema) });
export type PokemonFollowersWorkflow = z.infer<typeof pokemonFollowersWorkflowSchema>;
export type LoadPokemonFollowersRequest = z.infer<typeof loadPokemonFollowersRequestSchema>;
export type LoadPokemonFollowersResponse = z.infer<typeof loadPokemonFollowersResponseSchema>;
export type StagePokemonFollowersRequest = z.infer<typeof stagePokemonFollowersRequestSchema>;
export type StagePokemonFollowersResponse = z.infer<typeof stagePokemonFollowersResponseSchema>;

export function getPokemonFollowersPending(session: EditSession | null): boolean | null {
  const edits = session?.pendingEdits.filter(edit => edit.domain === 'workflow.pokemonFollowers') ?? [];
  if (edits.length !== 1 || !session?.hasPendingChanges || !session.sessionId.trim()) return null;
  const edit = edits[0];
  if (edit.recordId !== 'pokemon-followers' || edit.field !== 'enabled' ||
    edit.summary !== 'Stage Pokemon Followers.' || (edit.newValue !== 'true' && edit.newValue !== 'false') ||
    edit.sources.length !== 1 || edit.sources[0].layer !== 'pending' ||
    edit.sources[0].relativePath !== `pending/pokemon-followers/${edit.newValue}`) return null;
  return edit.newValue === 'true';
}
