/* SPDX-License-Identifier: GPL-3.0-only */
import { Matrix4 } from 'three';
import type { MeshFile } from './mesh';
import { evaluator, type Rig, type Sheet } from './motion';
import { worldPose } from './motionRig';

export const regions = ['foot', 'hand', 'wing', 'tail', 'body'] as const;
export type Region = typeof regions[number];
function regionOf(rig: Rig, index: number): Region {
  for (let i = index; i >= 0; i = rig.bones[i].parent) {
    const name = rig.bones[i].name;
    if (/wing|feather/i.test(name)) return 'wing';
    if (/tail/i.test(name)) return 'tail';
    if (/foot|ankle|toe|paw|hoof/i.test(name)) return 'foot';
    if (/hand|finger|wrist/i.test(name)) return 'hand';
  }
  return 'body';
}
type Peak = { frame: number; amount: number; region?: Region };
const peak = (): Peak => ({ frame: 0, amount: 0 });
function record(worst: Peak, frame: number, amount: number, region?: Region) {
  if (Math.abs(amount) > Math.abs(worst.amount)) Object.assign(worst, { frame, amount, region });
}

// Use model space (Y up). Measuring against the original motion avoids
// reporting the authored travel of a walk cycle as foot slide.
export async function analyzeGround(rig: Rig, sheet: Sheet, base: MeshFile, draft: MeshFile,
  cancelled = () => false, filter?: Region) {
  const indices = new Map(rig.bones.map((bone, i) => [bone.name, i]));
  const bindings = base.joints.map(j => {
    const bone = base.bones[j];
    const index = bone && indices.get(bone.name);
    return index == null ? null : { index, inverse: new Matrix4().fromArray(bone.inverseBind) };
  });
  const original = evaluator(rig, { layers: [], markers: [] });
  const edited = evaluator(rig, sheet);
  function skin(at: typeof original, frame: number) {
    const pose = worldPose(rig, at, frame);
    return bindings.map(b => b && new Matrix4().multiplyMatrices(pose[b.index], b.inverse).elements);
  }
  const source: number[][] = [], target: number[][] = [];
  // Rebuilt faces can remove, reorder, or append vertices. Sample both surfaces in
  // full, and compute contact drift only for vertices with a known correspondence.
  const paired: boolean[] = [];
  let min = Infinity, max = -Infinity;
  for (const [i, shape] of base.shapes.entries()) {
    const used = new Set<number>();
    for (const part of shape.parts) for (const index of part.indices) used.add(index);
    const next = draft.shapes[i], editedIndices = new Set(next.parts.flatMap(p => p.indices));
    const same = shape.vertices.length === next.vertices.length;
    const before = [...used], after = [...editedIndices];
    const match = new Map(before.map(index => [shape.vertices[index].slice(0, 8).join('/'), index]));
    for (const index of before) {
      min = Math.min(min, shape.vertices[index][1]);
      max = Math.max(max, shape.vertices[index][1]);
    }
    for (const index of after) {
      const v = next.vertices[index];
      const prior = same && used.has(index) ? index : match.get(v.slice(0, 8).join('/'));
      source.push(shape.vertices[prior ?? before[0]]);
      target.push(v);
      paired.push(prior !== undefined);
      if (prior !== undefined) used.delete(prior);
    }
    for (const index of used) {
      source.push(shape.vertices[index]);
      target.push(next.vertices[after[0]]);
      paired.push(false);
    }
  }
  const categories = bindings.map(b => b && regionOf(rig, b.index));
  const parts = source.map(v => {
    let best = 0;
    for (let n = 1; n < 4; n++) if (v[12+n] > v[12+best]) best = n;
    return categories[v[8+best]] ?? 'body';
  });
  if (filter && !parts.includes(filter)) throw Error('part');
  const height = max - min;
  if (!(height > 0)) throw Error('height');
  function sample(matrices: ReturnType<typeof skin>, v: number[], out: number[]) {
    const [x, y, z] = v;
    let a = 0, b = 0, c = 0, total = 0;
    for (let i = 0; i < 4; i++) {
      const weight = v[12 + i];
      if (!weight) continue;
      const m = matrices[v[8 + i]];
      if (!m) throw Error('joint');
      a += weight * (m[0]*x + m[4]*y + m[8]*z + m[12]);
      b += weight * (m[1]*x + m[5]*y + m[9]*z + m[13]);
      c += weight * (m[2]*x + m[6]*y + m[10]*z + m[14]);
      total += weight;
    }
    if (!total || !Number.isFinite(a + b + c)) throw Error('skin');
    const scale = 100 / (height * total);
    out[0] = a * scale;
    out[1] = b * scale;
    out[2] = c * scale;
  }
  const a = [0, 0, 0], b = [0, 0, 0];
  const contact = new Uint8Array(source.length);
  const dx = new Float32Array(source.length), dz = new Float32Array(source.length);
  const slide = peak(), clip = peak(), added = peak(), hover = peak();
  const corrections: { lift: number; clearance: number; x: number; z: number }[] = [];
  let last = performance.now();
  for (let frame = 0; frame < rig.clip.frames; frame++) {
    const from = skin(original, frame), to = skin(edited, frame);
    let floor = Infinity, low = Infinity, region: Region = 'body';
    let sx = 0, sz = 0, contacts = 0;
    for (let i = 0; i < source.length; i++) {
      if (!(i % 4096) && performance.now() - last > 12) {
        await new Promise(resolve => setTimeout(resolve, 0));
        if (cancelled()) return;
        last = performance.now();
      }
      if (filter && parts[i] !== filter) continue;
      sample(from, source[i], a);
      sample(to, target[i], b);
      floor = Math.min(floor, a[1]);
      if (b[1] < low) { low = b[1]; region = parts[i]; }
      if (!paired[i] || Math.abs(a[1]) > 2 || Math.abs(b[1]) > 2) { contact[i] = 0; continue; }
      const x = b[0] - a[0], z = b[2] - a[2];
      if (!contact[i]) {
        dx[i] = x;
        dz[i] = z;
        contact[i] = 1;
      } else {
        record(slide, frame, Math.hypot(x - dx[i], z - dz[i]), parts[i]);
        // A hand may be a front paw. Never anchor a floating hand or a wing by default.
        if (parts[i] === 'foot' || filter === 'hand') {
          sx += dx[i] - x; sz += dz[i] - z; contacts++;
        }
      }
    }
    record(clip, frame, Math.max(0, -low), region);
    // Compare like frames. Subtracting the two overall peaks can hide a new collision.
    const lift = Math.max(0, Math.min(0, floor) - low);
    const airborne = floor > 2 || low > 2;
    record(added, frame, lift, region);
    if (airborne) record(hover, frame, low - floor, region);
    const unit = height / 100;
    corrections.push({ lift: lift * unit, clearance: (airborne ? floor - low : lift) * unit,
      x: contacts ? sx * unit / contacts : 0, z: contacts ? sz * unit / contacts : 0 });
  }
  return { clip, added, slide, hover, corrections };
}
