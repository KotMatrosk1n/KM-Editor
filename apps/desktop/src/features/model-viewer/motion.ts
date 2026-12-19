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
export const sheetSchema = z.object({
  layers: z.array(z.object({ name: z.string().max(64), muted: z.boolean(), weight: z.number().min(0).max(1),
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
  const groups = sheet.layers.filter(layer => !layer.muted && layer.weight > 0 && layer.keys.length)
    .map(layer => ({ weight: layer.weight, curves: groupKeys(layer.keys) }));
  return (bone: number, path: Path, frame: number): number[] => {
    const rest = rig.bones[bone];
    const base = sample(tracks.get(bone)?.[path] ?? [], frame, path === 'rotation', rest[path]);
    const id = channelId(rest.name, path);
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
  const { frames, rate, loop } = rig.clip;
  const groups = groupKeys(sheet.layers.filter(l => !l.muted && l.weight > 0).flatMap(l => l.keys));
  const signals = sheet.signals ?? [];
  const resource = companion ? rig.signals : rig;
  if (!resource || (signals.length && resource.id !== rig.signals?.id) || (companion && groups.size)) throw new Error('asset');
  if (!groups.size && !signals.length) return;
  if (groups.size * frames > 250000) throw new Error('size');
  const evaluate = evaluator(rig, sheet);
  const targets = new Map(rig.clip.tracks.map(t => [rig.bones[t.bone].name, t.bone]));
  const channels = [...groups.values()].map(([{ bone, path }]) => {
    const index = targets.get(bone);
    if (index === undefined || !editableBone(rig, index)) throw new Error('bone');
    return { bone, path, samples: Array.from({ length: frames }, (_, f) =>
      evaluate(index, path, f).map(v => {
        if (!Number.isFinite(v) || Math.abs(v) > 1000000) throw new Error('sample');
        return +v.toFixed(8);
      })) };
  });
  const motion = JSON.stringify({ frames, rate, loop, channels, signals, sheet });
  if (motion.length > 12000000) throw new Error('size');
  return { asset: resource.id, sourceHash: resource.sourceHash, changes: [], motion };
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
