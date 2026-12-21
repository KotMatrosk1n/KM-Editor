/* SPDX-License-Identifier: GPL-3.0-only */
import { z } from 'zod';
import { apiDiagnosticSchema, editSessionSchema, projectGameSchema, projectPathsSchema, type EditSession } from './contracts';

export const dynamicGymLeadersWorkflowSchema = z.strictObject({
  canEdit: z.boolean(), detectedGame: projectGameSchema.nullable(), enabled: z.boolean().nullable(),
  diagnostics: z.array(apiDiagnosticSchema)
}).refine(workflow => !workflow.canEdit || workflow.detectedGame === 'sword' || workflow.detectedGame === 'shield');
export const loadDynamicGymLeadersRequestSchema = z.strictObject({ paths: projectPathsSchema });
export const stageDynamicGymLeadersRequestSchema = z.strictObject({ paths: projectPathsSchema,
  enabled: z.boolean(), session: editSessionSchema.nullable() });
export const loadDynamicGymLeadersResponseSchema = z.strictObject({ workflow: dynamicGymLeadersWorkflowSchema });
export const stageDynamicGymLeadersResponseSchema = z.strictObject({ workflow: dynamicGymLeadersWorkflowSchema,
  session: editSessionSchema, diagnostics: z.array(apiDiagnosticSchema) });
export type DynamicGymLeadersWorkflow = z.infer<typeof dynamicGymLeadersWorkflowSchema>;
export type LoadDynamicGymLeadersRequest = z.infer<typeof loadDynamicGymLeadersRequestSchema>;
export type LoadDynamicGymLeadersResponse = z.infer<typeof loadDynamicGymLeadersResponseSchema>;
export type StageDynamicGymLeadersRequest = z.infer<typeof stageDynamicGymLeadersRequestSchema>;
export type StageDynamicGymLeadersResponse = z.infer<typeof stageDynamicGymLeadersResponseSchema>;

export function getDynamicGymLeadersPending(session: EditSession | null): boolean | null {
  const edits = session?.pendingEdits.filter(edit => edit.domain === 'workflow.dynamicGymLeaders') ?? [];
  if (edits.length !== 1 || !session?.hasPendingChanges || !session.sessionId.trim()) return null;
  const edit = edits[0];
  if (edit.recordId !== 'dynamic-gym-leaders' || edit.field !== 'enabled' ||
    edit.summary !== 'Stage Dynamic Gym Leaders.' || (edit.newValue !== 'true' && edit.newValue !== 'false') ||
    edit.sources.length !== 1 || edit.sources[0].layer !== 'pending' ||
    edit.sources[0].relativePath !== `pending/dynamic-gym-leaders/${edit.newValue}`) return null;
  return edit.newValue === 'true';
}
