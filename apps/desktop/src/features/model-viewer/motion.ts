/* SPDX-License-Identifier: GPL-3.0-only */
import { Euler, Quaternion, Vector3 } from 'three';
import { z } from 'zod';
import type { AssetChange } from './modelTextureBridge';

const vector = z.array(z.number().finite()).min(1).max(4);
const samples = z.array(z.object({ frame: z.number().nonnegative(), value: vector, step: z.boolean().optional() })).max(18000);
export const rigSchema = z.object({
  id: z.string(), sourceHash: z.string(), bindings: z.array(z.string()), material: z.string().nullish(),
  signals: z.object({
    id: z.string(), sourceHash: z.string(), bindings: z.array(z.string()),
    rows: z.array(z.object({ row: z.number().int(), name: z.string(), parameter: z.string(), axis: z.number().int(), keys: samples }))
  }).nullish(),
  bones: z.array(z.object({ name: z.string(), parent: z.number().int(), compensateScale: z.boolean(), rotation: vector, translation: vector, scale: vector })).max(4096),
  clip: z.object({
    id: z.string(), frames: z.number().int().min(1).max(18000), rate: z.number().int().min(1).max(240), loop: z.boolean(),
    tracks: z.array(z.object({ bone: z.number().int().nonnegative(), rotation: samples, translation: samples, scale: samples })).max(4096),
    materials: z.array(z.object({ material: z.string(), parameter: z.string(), channels: z.array(samples) })),
    visibility: z.array(z.object({ name: z.string(), keys: samples }))
  })
});
export type Rig = z.infer<typeof rigSchema>;
export const editableBone = (rig: Rig, i: number) => rig.bones[i].parent >= 0 && !/^(origin|root)$/i.test(rig.bones[i].name);
export const paths = ['rotation', 'translation', 'scale'] as const;
export const modes = ['linear', 'hold', 'bezier'] as const;
const coordinate = z.number().finite().min(-1000000).max(1000000);
const keySchema = z.object({
  bone: z.string().min(1), path: z.enum(paths), frame: z.number().int().min(0).max(17999),
  value: z.tuple([coordinate, coordinate, coordinate]), mode: z.enum(modes),
  out: coordinate.optional(), in: coordinate.optional()
});
export type Key = z.infer<typeof keySchema>;
export type Path = Key['path'];
export type XYZ = Key['value'];
const triple = z.tuple([coordinate, coordinate, coordinate]);
const frameNumber = z.number().int().min(0).max(17999);
export const shotsSchema = z.array(z.object({frame:frameNumber, yaw:coordinate, pitch:coordinate, zoom:z.number().min(.05).max(20), target:triple})).max(18000);
const span = {start:frameNumber,end:frameNumber,bone:z.string().max(256)};
export const sheetSchema = z.object({
  shots:shotsSchema.optional(),
  effects:z.array(z.object({...span,offset:triple,color:z.string().regex(/^#[a-fA-F0-9]{6}$/)})).max(256).optional(),
  strips:z.array(z.object({...span,clip:z.string().max(512),fade:frameNumber,reverse:z.boolean(),cycles:z.number().min(.01).max(32),
    ease:z.boolean(),easeIn:z.number().min(0).max(1).optional(),easeOut:z.number().min(0).max(1).optional(),weight:z.number().min(0).max(1)})).max(64).optional(),
  controls:z.array(z.object({...span,kind:z.enum(['IK','FK','wave','limit']),target:triple,pole:triple,usePole:z.boolean(),
    mirror:z.boolean(),axis:z.number().int().min(0).max(2),amount:coordinate,cycles:coordinate,phase:coordinate})).max(64).optional(),
  timing:z.object({frames:z.number().int().min(1).max(18000),rate:z.number().int().min(1).max(240),loop:z.boolean()}).optional(),
  root:z.boolean().optional(), fresh:z.boolean().optional(),
  original:z.array(keySchema).max(100000).optional(),
  layers: z.array(z.object({ generated: z.enum(['controls','strips']).optional(), name: z.string().max(64), muted: z.boolean(), weight: z.number().min(0).max(1),
    contact: z.object({
      tip: z.number().int().nonnegative(), start: z.number().int().nonnegative(), end: z.number().int().nonnegative(),
      follow: z.number().int().nonnegative().optional()
    }).optional(),
    keys: z.array(keySchema).max(100000) })).min(1).max(64),
  signals: z.array(z.object({ row: z.number().int().nonnegative(), index: z.number().int().nonnegative(), value: coordinate })).max(18000).optional(),
  markers: z.array(z.object({ frame: z.number().int().nonnegative(), name: z.string().max(128),
    kind: z.enum(['marker','sound','effect','camera','action']).optional(), sound: z.string().max(4096).optional() })).max(1024)
});
export type Sheet = z.infer<typeof sheetSchema>;
export type Layer = Sheet['layers'][number];
export const blankLayer = (name: string): Layer => ({ name, muted: false, weight: 1, keys: [] });
export const keyId = (k: Key) => JSON.stringify([k.bone, k.path, k.frame]);
export const channelId = (bone: string, path: Path) => JSON.stringify([bone, path]);
export function upsert(keys: Key[], additions: Key[]) {
  const byId = new Map(keys.map(k => [keyId(k), k]));
  for (const k of additions) byId.set(keyId(k), k);
  return [...byId.values()].sort((a, b) => a.frame - b.frame);
}
export function groupKeys(keys: Key[]) {
  const groups = new Map<string, Key[]>();
  for (const k of keys) {
    const id = channelId(k.bone, k.path);
    const group = groups.get(id) ?? [];
    group.push(k);
    groups.set(id, group);
  }
  for (const group of groups.values()) group.sort((a, b) => a.frame - b.frame);
  return groups;
}

function bounds<T extends { frame: number }>(keys: T[], frame: number) {
  let lo = 0, hi = keys.length;
  while (lo < hi) {
    const mid = (lo + hi) >> 1;
    if (keys[mid].frame <= frame) lo = mid + 1;
    else hi = mid;
  }
  const a = keys[Math.max(0, lo - 1)], b = keys[Math.min(lo, keys.length - 1)];
  return { a, b, t: a === b ? 0 : (frame - a.frame) / (b.frame - a.frame) };
}

export function curve(keys: Key[], frame: number): XYZ {
  if (!keys.length) return [0, 0, 0];
  const { a, b, t } = bounds(keys, frame);
  const s = a.mode === 'hold' ? 0 : a.mode === 'linear' ? t :
    3 * (1 - t) ** 2 * t * (a.out ?? 0) + 3 * (1 - t) * t ** 2 * (b.in ?? 1) + t ** 3;
  return a.value.map((v, i) => v + (b.value[i] - v) * s) as XYZ;
}

const rad = Math.PI / 180;
export const quaternion = ([x, y, z]: number[]) => new Quaternion().setFromEuler(new Euler(x * rad, y * rad, z * rad, 'XYZ'));
export function degrees(q: Quaternion): XYZ {
  const { x, y, z } = new Euler().setFromQuaternion(q, 'XYZ');
  return [x / rad, y / rad, z / rad];
}
export function sample(keys: z.infer<typeof samples>, frame: number, rotation: boolean, fallback: number[]) {
  if (!keys.length) return fallback;
  const { a, b, t } = bounds(keys, frame);
  if (a.step || !t) return a.value;
  return rotation ? new Quaternion().fromArray(a.value).slerp(new Quaternion().fromArray(b.value), t).normalize().toArray()
    : a.value.map((v, i) => v + (b.value[i] - v) * t);
}

export function evaluator(rig: Rig, sheet: Sheet) {
  const tracks = new Map(rig.clip.tracks.map(t => [t.bone, t]));
  const original = groupKeys(sheet.original??[]);
  const groups = sheet.layers.filter(layer => !layer.muted && layer.weight > 0 && layer.keys.length)
    .map(layer => ({ weight: layer.weight, curves: groupKeys(layer.keys) }));
  return (bone: number, path: Path, frame: number): number[] => {
    const rest = rig.bones[bone];
    // A timing change can require sampling the root without authorizing pose edits to it.
    if (!sheet.root && !editableBone(rig, bone))
      return sample(tracks.get(bone)?.[path] ?? [], frame, path === 'rotation', rest[path]);
    const id = channelId(rest.name, path);
    const source=original.get(id);
    const override=source&&curve(source,frame);
    const base = override ? (path==='rotation'?quaternion(override).toArray():override) :
      sheet.fresh?rest[path]:sample(tracks.get(bone)?.[path] ?? [], frame, path === 'rotation', rest[path]);
    const value = path === 'rotation' ? new Quaternion().fromArray(base).normalize() : new Vector3().fromArray(base);
    for (const group of groups) {
      const keys = group.curves.get(id);
      if (!keys) continue;
      const delta = curve(keys, frame).map(v => v * group.weight);
      if (value instanceof Quaternion) value.multiply(quaternion(delta));
      else value.add(new Vector3().fromArray(delta));
    }
    return value.toArray();
  };
}

export function bake(rig: Rig, sheet: Sheet, companion = false): AssetChange | undefined {
  const { frames, rate, loop } = sheet.timing??rig.clip;
  if(frames!==rig.clip.frames && (rig.signals || rig.clip.materials.length || rig.clip.visibility.length || companion))throw Error('timing');
  const groups = groupKeys([...(sheet.original??[]),...sheet.layers.filter(l => !l.muted && l.weight > 0).flatMap(l => l.keys)]);
  const resampling = frames !== rig.clip.frames;
  if (!sheet.root) {
    const protectedBones = new Set(rig.bones.filter((_, i) => !editableBone(rig, i)).map(b => b.name));
    for (const [id, keys] of groups) if (protectedBones.has(keys[0].bone)) groups.delete(id);
  }
  if(!companion&&(sheet.fresh||resampling))for(const track of rig.clip.tracks)for(const path of paths){
    const fresh=sheet.fresh&&(sheet.root||editableBone(rig,track.bone));
    if(!fresh&&!resampling||track[path].length<(fresh?1:2))continue;
    const bone=rig.bones[track.bone].name,id=channelId(bone,path);
    if(!groups.has(id))groups.set(id,[{bone,path,frame:0,value:[0,0,0],mode:'linear'}]);
  }
  const signals = sheet.signals ?? [];
  const resource = companion ? rig.signals : rig;
  if (!resource || (signals.length && resource.id !== rig.signals?.id) || (companion && groups.size)) throw new Error('asset');
  if (!groups.size && !signals.length && !sheet.timing) return;
  if (groups.size * frames > 250000) throw new Error('size');
  const evaluate = evaluator(rig, sheet);
  const targets = new Map(rig.bones.map((b,i) => [b.name,i]));
  const animated = new Set(rig.clip.tracks.map(t=>rig.bones[t.bone].name));
  const channels = [...groups.values()].map(([{ bone, path }]) => {
    const index = targets.get(bone);
    if (index === undefined || !editableBone(rig, index)&&!sheet.root&&!resampling) throw new Error('bone');
    return { bone, path, samples: Array.from({ length: frames }, (_, f) =>
      evaluate(index, path, f*(rig.clip.frames-1)/Math.max(1,frames-1)).map(v => {
        if (!Number.isFinite(v) || Math.abs(v) > 1000000) throw new Error('sample');
        return +v.toFixed(8);
      })) };
  });
  const addTracks=[...new Set(channels.map(c=>c.bone).filter(name=>!animated.has(name)))];
  const linkedAsset=rate!==rig.clip.rate&&rig.signals&&rig.signals.id!==rig.id
    ? companion?rig.id:rig.signals.id : undefined;
  const motion = JSON.stringify({ frames, rate, loop, channels, signals, sheet, linkedAsset, addTracks:addTracks.length?addTracks:undefined, root:sheet.root||resampling, retime:!!sheet.timing, originalRate:rig.clip.rate });
  if (motion.length > 12000000) throw new Error('size');
  return { asset: resource.id, sourceHash: resource.sourceHash, changes: [], motion };
}

// Sample the source in the destination's time domain. Keep the destination's
// timing, expressions, event markers and additive layers available for editing.
export function assignMotion(source: Rig, authored: Sheet, target: Rig, sheet: Sheet): Sheet {
  if (source.id === target.id || source.bones.length !== target.bones.length ||
      source.bones.some((bone, i) => bone.name !== target.bones[i].name || bone.parent !== target.bones[i].parent))
    throw Error('skeleton');
  const evaluate = evaluator(source, authored);
  const pairs = new Map<string, [number, Path]>();
  function include(index: number, path: Path) {
    if (index < 0 || !sheet.root && !editableBone(target, index)) return;
    pairs.set(channelId(target.bones[index].name, path), [index, path]);
  }
  for (const track of source.clip.tracks)
    for (const path of paths) if (track[path].length) include(track.bone, path);
  for (const key of [...authored.original ?? [], ...authored.layers.filter(l => !l.muted && l.weight).flatMap(l => l.keys)])
    include(source.bones.findIndex(b => b.name === key.bone), key.path);
  if (!pairs.size) throw Error('empty');
  const original = (sheet.original ?? []).filter(k => !pairs.has(channelId(k.bone, k.path)));
  const frames = target.clip.frames;
  if (frames * pairs.size + original.length > 100000) throw Error('size');
  for (const [index, path] of pairs.values()) {
    const bone = target.bones[index].name;
    for (let frame = 0; frame < frames; frame++) {
      const sample = evaluate(index, path, frame * (source.clip.frames - 1) / Math.max(1, frames - 1));
      const value = path === 'rotation' ? degrees(new Quaternion().fromArray(sample)) : sample as XYZ;
      original.push({ bone, path, frame, mode: 'linear', value });
    }
  }
  const result = { ...sheet, original };
  bake(target, { ...result, signals: target.signals?.id === target.id ? result.signals : undefined });
  return result;
}

export function mirror(keys: Key[], targets: string[]) {
  return keys.map(k => {
    const other = k.bone.replace(/Left|Right|^left(?=_)|^right(?=_)|(^|[_.-])[LR](?=[_.-]|$)|^[LR](?=[A-Z])/g,
      s => s === 'left' ? 'right' : s === 'right' ? 'left' : s === 'Left' ? 'Right' : s === 'Right' ? 'Left' : s.slice(0, -1) + (s.endsWith('L') ? 'R' : 'L'));
    const [x, y, z] = k.value;
    const value: XYZ = k.path === 'rotation' ? [x, -y, -z] : k.path === 'translation' ? [-x, y, z] : [x, y, z];
    return { ...k, bone: targets.includes(other) ? other : k.bone, value };
  });
}

export function loopErrors(rig: Rig, sheet: Sheet, index: number, path: Path) {
  const evaluate = evaluator(rig, sheet);
  const end = rig.clip.frames - 1;
  const at = (frame: number) => evaluate(index, path, frame);
  const diff = (a: number[], b: number[]) => path === 'rotation' ?
    new Vector3().fromArray(degrees(new Quaternion().fromArray(a).invert().multiply(new Quaternion().fromArray(b)))) :
    new Vector3().fromArray(b).sub(new Vector3().fromArray(a));
  const gap = diff(at(0), at(end)).length();
  const speed = end ? diff(at(0), at(1)).sub(diff(at(end - 1), at(end))).length() * rig.clip.rate : 0;
  return [gap, speed].map(value => +value.toFixed(4));
}
