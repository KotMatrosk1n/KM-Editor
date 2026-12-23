/* SPDX-License-Identifier: GPL-3.0-only */
import type { AssetChange, ModelProperties, ModelResource } from './modelTextureBridge';

export type Operation = {
  kind:'joint'|'shader'|'event'|'action'; index:number; name?:string; target?:number; offset?:number[];
  parameters?:Record<string,string>; clipHash?:string; switches?:Record<string,boolean>; start?:number; end?:number; template?:string; templateHash?:string;
};
// A staged copy has no target in the source file. Only the draft knows its slot.
export type Request = { file:ModelResource; op:Operation; replaceCopy?:number };
export const leaf = (path:string) => path.split('/').pop() ?? path;
export function readOps(change?:Pick<AssetChange,'structure'>):Operation[] {
  return change?.structure ? JSON.parse(change.structure) : [];
}

export function buildChanges(properties:ModelProperties, prior:AssetChange[], requests:Request[], targetModel?:string) {
  const files = new Map<string,AssetChange>();
  for (const { file, op, replaceCopy } of requests) {
    const asset = file.id;
    const sourceHash = properties.assets.find(x => x.id === asset)?.sourceHash;
    const base = files.get(asset) ?? prior.find(x => x.asset === asset);
    if (!sourceHash || base?.restore || (base && sourceHash !== base.sourceHash)) throw Error('source');
    const ops = readOps(base);
    if (replaceCopy !== undefined) {
      const old = ops[replaceCopy];
      if (old?.kind !== 'event' || op.kind !== 'event' || old.target !== undefined || op.target !== undefined ||
        old.index !== op.index || old.template !== op.template) throw Error('copy');
    }
    const at = replaceCopy ?? ops.findIndex(old => op.kind === old.kind && (
      op.kind === 'shader' && !op.name && !old.name && op.index === old.index ||
      op.kind === 'event' && op.target !== undefined && op.target === old.target));
    if (at < 0) ops.push(op);
    else ops[at] = op.kind === 'shader' ? { ...op, switches:{...ops[at].switches,...op.switches} } : op;
    if (ops.length > 128) throw Error('limit');
    files.set(asset, { asset, sourceHash, changes:[], ...base, targetModel, structure:JSON.stringify(ops) });
  }
  return [...files.values()];
}

function unique<T>(values:T[], match:(item:T)=>boolean) {
  const index = values.findIndex(match);
  if (index < 0 || values.some((v,i)=>i !== index && match(v))) throw Error('match');
  return index;
}
const role = (file:string) => leaf(file).replace(/^pm\d+_\d{2}(?:_\d{2})?/i, '');

// File and row indices are local to each model. Never copy indices across species.
export function retarget(source:ModelProperties, target:ModelProperties, requests:Request[]) {
  const files = target.structures ?? [];
  const match = (path:string) => files[unique(files, f=>role(f.id) === role(path))];
  return requests.map(({file,op}) => {
    const next = match(file.id);
    const mapped = { ...op };
    if (op.kind === 'joint') {
      mapped.index = op.index === -1 ? -1 : unique(next.bones, b=>b === file.bones[op.index]);
    } else if (op.kind === 'shader') {
      const material = file.programs[op.index];
      mapped.index = unique(next.programs, p => p.material === material.material && p.shader === material.shader &&
        Object.keys(op.switches ?? {}).every(k=>Object.hasOwn(p.switches,k)));
    } else if (op.kind === 'action') {
      mapped.index = unique(next.actions, n => n === file.actions[op.index]);
      if (op.clipHash) {
        const hash = next.clipHashes?.[mapped.index];
        if (!hash) throw Error('clip');
        mapped.clipHash = hash;
      }
      if (op.target !== undefined) mapped.target = unique(next.actions, n => n === file.actions[op.target!]);
    } else {
      const template = source.structures?.find(f=>f.id===op.template) ?? file;
      const donor = match(template.id);
      const original = template.events[op.index];
      const i = unique(donor.events, e=>e.name === original.name && e.start === original.start && e.detail === original.detail);
      mapped.index = i;
      if (op.target !== undefined) mapped.target = i;
      if (op.template) {
        mapped.template = donor.id;
        mapped.templateHash = target.assets.find(a=>a.id===donor.id)?.sourceHash;
      }
      if ((op.end ?? 0) > next.frames) throw Error('range');
    }
    return { file:next, op:mapped };
  });
}
