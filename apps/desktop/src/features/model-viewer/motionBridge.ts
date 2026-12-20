/* SPDX-License-Identifier: GPL-3.0-only */
import { invoke } from '@tauri-apps/api/core';
import { z } from 'zod';
import { kmCommandNames, type EditSession, type ProjectPaths } from '../../bridge/contracts';
import { sendProjectBridgeRequest } from '../../bridge/projectBridgeRequest';
import type { AssetChange } from './modelTextureBridge';
import { rigSchema, sheetSchema, type Rig, type Sheet } from './motion';

const transport = (requestJson: string) => invoke<string>('project_bridge', { requestJson });
export function loadRig(paths: ProjectPaths, id: string, animation: string, upload?: string, importSignals = false) {
  return sendProjectBridgeRequest(transport, kmCommandNames.modelProperties, { paths, id, animation, import: upload, importSignals }, rigSchema);
}
export async function exportNative(paths: ProjectPaths, id: string, rig: Rig, change?: AssetChange, resource: Pick<Rig, 'id' | 'sourceHash'> = rig) {
  const result = await sendProjectBridgeRequest(transport, kmCommandNames.modelProperties, { paths, id, animation: rig.clip.id,
    export: change ?? { asset: resource.id, sourceHash: resource.sourceHash, changes: [] } }, z.object({ bytes: z.string() }));
  download(resource.id.split('/').at(-1)!, new Blob([Uint8Array.from(atob(result.bytes), c => c.charCodeAt(0))]));
}
export function download(name: string, blob: Blob) {
  const link = document.createElement('a');
  link.href = URL.createObjectURL(blob);
  link.download = name;
  link.click();
  setTimeout(() => URL.revokeObjectURL(link.href), 10000);
}

export const projectSchema = z.object({ version: z.literal(1), rig: rigSchema, sheet: sheetSchema,
  model: z.string(), game: z.string() });
export type Project = z.infer<typeof projectSchema>;
export function readSheet(change?: AssetChange): Sheet | undefined {
  if (!change?.motion) return;
  return sheetSchema.parse(JSON.parse(change.motion).sheet);
}

export function stagedMotions(session: EditSession | null, model: string): AssetChange[] {
  return (session?.pendingEdits ?? []).flatMap(edit => {
    if (edit.domain !== 'workflow.modelTextures') return [];
    try {
      const data = JSON.parse(edit.newValue ?? '');
      if (data.Kind !== 'animation' || data.Model !== model || data.Texture !== edit.recordId) return [];
      return [{ asset: data.Texture, sourceHash: data.SourceHash, changes: [], structure:data.Structure, motion: data.Motion }];
    } catch { return []; }
  });
}
export function validateProject(raw: unknown) {
  const project = projectSchema.parse(raw);
  const { rig, sheet } = project;
  const { bones, clip } = rig;
  if (bones.some((b, i) => b.parent < -1 || b.parent >= i || b.rotation.length !== 4 || b.translation.length !== 3 || b.scale.length !== 3)
    || clip.tracks.some(t => !bones[t.bone] || t.rotation.some(k => k.value.length !== 4) ||
      [...t.scale, ...t.translation].some(k => k.value.length !== 3))
    || sheet.layers.some(l => l.keys.some(k => k.frame >= clip.frames)) || sheet.markers.some(m => m.frame >= clip.frames)) throw new Error('project');
  return project;
}
