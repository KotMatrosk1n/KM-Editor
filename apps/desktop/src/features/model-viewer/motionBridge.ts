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
export async function encodedMotion(paths: ProjectPaths, id: string, rig: Rig, change?: AssetChange, resource: Pick<Rig, 'id' | 'sourceHash'> = rig) {
  const result = await sendProjectBridgeRequest(transport, kmCommandNames.modelProperties, { paths, id, animation: rig.clip.id,
    export: change ?? { asset: resource.id, sourceHash: resource.sourceHash, changes: [] } }, z.object({ bytes: z.string() }));
  return result.bytes;
}
export async function exportNative(paths: ProjectPaths, id: string, rig: Rig, change?: AssetChange, resource: Pick<Rig, 'id' | 'sourceHash'> = rig) {
  const bytes = await encodedMotion(paths, id, rig, change, resource);
  download(resource.id.split('/').at(-1)!, new Blob([Uint8Array.from(atob(bytes), c => c.charCodeAt(0))]));
}
export function download(name: string, blob: Blob) {
  const link = document.createElement('a');
  link.href = URL.createObjectURL(blob);
  link.download = name;
  link.click();
  setTimeout(() => URL.revokeObjectURL(link.href), 10000);
}

export const projectSchema = z.object({ version: z.literal(1), libraryId:z.string().max(64).optional(), rig: rigSchema, sheet: sheetSchema,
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
    || [...sheet.controls??[],...sheet.strips??[],...sheet.effects??[]].some(c=>c.start>c.end||c.end>=clip.frames)
    || sheet.shots?.some((k,i)=>k.frame>=clip.frames||i>0&&sheet.shots![i-1].frame>=k.frame)
    || sheet.layers.some(l => l.keys.some(k => k.frame >= clip.frames)) || sheet.markers.some(m => m.frame >= clip.frames)) throw new Error('project');
  return project;
}

// A strip can use a saved action, including another version of this same clip.
// Keep the sampled sources with the project so it can be reopened on a different machine.
export function packMotion(project:Project,library:Project[]){
  const ids=new Set(project.sheet.strips?.map(s=>s.clip).filter(id=>id.startsWith('@')));
  const sources=library.filter(p=>p.libraryId&&ids.has('@'+p.libraryId)&&p.model===project.model&&p.game===project.game);
  if(sources.length!==ids.size)throw Error('library');
  const blob=new Blob([JSON.stringify(sources.length?{...project,sources}:project)]);
  if(blob.size>32000000)throw Error('size');
  return blob;
}

export function unpackMotion(raw:unknown){
  const main=validateProject(raw);
  const entries=z.object({sources:z.array(z.unknown()).max(23).optional()}).parse(raw).sources??[];
  const remap=new Map<string,string>();
  const sources=entries.map(item=>{
    const source=validateProject(item),id=source.libraryId;
    if(!id||remap.has('@'+id)||source.model!==main.model||source.game!==main.game||
      !main.sheet.strips?.some(s=>s.clip==='@'+id))throw Error('library');
    const libraryId=crypto.randomUUID();
    remap.set('@'+id,'@'+libraryId);
    return {...source,libraryId};
  });
  for(const s of main.sheet.strips??[])s.clip=remap.get(s.clip)??s.clip;
  return [main,...sources];
}
