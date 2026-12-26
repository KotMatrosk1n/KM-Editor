/* SPDX-License-Identifier: GPL-3.0-only */
import { z } from 'zod';
import { apiDiagnosticSchema, editSessionSchema, projectGameSchema, projectPathsSchema, type EditSession } from './contracts';

const moveId = z.number().int().positive();
const moveRow = z.strictObject({
  id: moveId, name: z.string(), description: z.string(),
  source: z.enum(['base', 'scarletViolet', 'legendsArceus', 'legendsZA']),
  installed: z.boolean(), saveReferences: z.number().int().nonnegative(), animationUpdate: z.boolean()
});
export const moveRestorationWorkflowSchema = z.strictObject({
  canEdit: z.boolean(), detectedGame: projectGameSchema.nullable(), moves: z.array(moveRow),
  unavailable: z.array(z.strictObject({
    id: moveId, name: z.string(), reason: z.enum(['assets', 'audio', 'projectile', 'revive'])
  })),
  saveStatus: z.enum(['missing', 'checked', 'invalid']), diagnostics: z.array(apiDiagnosticSchema)
}).refine(workflow => !workflow.canEdit || ((workflow.detectedGame === 'sword' || workflow.detectedGame === 'shield')
  && workflow.moves.length > 0 && new Set(workflow.moves.map(move => move.id)).size === workflow.moves.length));
export const loadMoveRestorationRequestSchema = z.strictObject({ paths: projectPathsSchema });
const stageFields = { paths: projectPathsSchema, session: editSessionSchema.nullable() };
const selectionRequest = z.strictObject({ ...stageFields,
  scarletViolet: z.string(), legendsArceus: z.string(), legendsZA: z.string(), support: z.string().nullable(),
  enabledIds: z.array(moveId), confirmRemovalWithoutSave: z.boolean()
});
export const stageMoveRestorationRequestSchema = z.union([
  selectionRequest, z.strictObject({ ...stageFields, checkIntegrity: z.literal(true) })
]);
export type MoveRestorationSetting = Omit<z.infer<typeof selectionRequest>, 'paths' | 'session'> | { checkIntegrity: true };
export const loadMoveRestorationResponseSchema = z.strictObject({ workflow: moveRestorationWorkflowSchema });
export const stageMoveRestorationResponseSchema = z.strictObject({ workflow: moveRestorationWorkflowSchema,
  session: editSessionSchema, diagnostics: z.array(apiDiagnosticSchema) });
export type MoveRestorationWorkflow = z.infer<typeof moveRestorationWorkflowSchema>;
export type LoadMoveRestorationRequest = z.infer<typeof loadMoveRestorationRequestSchema>;
export type LoadMoveRestorationResponse = z.infer<typeof loadMoveRestorationResponseSchema>;
export type StageMoveRestorationRequest = z.infer<typeof stageMoveRestorationRequestSchema>;
export type StageMoveRestorationResponse = z.infer<typeof stageMoveRestorationResponseSchema>;

export function getMoveRestorationPending(session: EditSession | null, workflow: MoveRestorationWorkflow): number[] | null {
  const enabled = new Map(workflow.moves.map(move => [move.id, move.installed]));
  const seen = new Set<number>();
  for (const edit of session?.pendingEdits ?? []) {
    if (edit.domain !== 'workflow.moveRestoration') continue;
    const id = Number(edit.recordId);
    const restore = edit.newValue === 'true';
    const update = edit.field === 'animation';
    const move = workflow.moves.find(row => row.id === id);
    const imported = restore && move?.source !== 'base';
    const suffix = imported ? edit.sources[0]?.relativePath.slice(-65) : '';
    if (!move || seen.has(id) || String(id) !== edit.recordId || (imported && !/^\/[a-f0-9]{64}$/.test(suffix))
      || edit.sources.length !== 1 || edit.sources[0].layer !== 'pending'
      || edit.sources[0].relativePath !== 'pending/moveRestoration/' + id + '/' + edit.newValue + suffix) return null;
    if (update) {
      if (!move.installed || !move.animationUpdate || edit.newValue !== 'update'
        || edit.summary !== 'Update animation for move ' + id + '.') return null;
    } else if (edit.field !== 'enabled' || (!restore && edit.newValue !== 'false' && edit.newValue !== 'confirmed')
      || edit.summary !== (restore ? 'Restore move ' + id + '.' : 'Remove restored move ' + id + '.')) return null;
    seen.add(id);
    enabled.set(id, restore || update);
  }
  return workflow.moves.filter(move => enabled.get(move.id)).map(move => move.id);
}
