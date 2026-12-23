/* SPDX-License-Identifier: GPL-3.0-only */
import { Matrix4, Quaternion, Vector3 } from 'three';
import { editableBone, degrees, evaluator, paths, type Key, type Path, type Rig, type Sheet, type XYZ } from './motion';

type Evaluate = ReturnType<typeof evaluator>;
type MapPair = { source: number; target: number };
// Older rigs use LForeArm and LThigh where newer rigs use left_arm_02 and left_leg_01.
export function jointName(name: string) {
  return name.toLowerCase().replace(/^(mixamorig:|bip0*1|jnt[_:])/, '')
    .replace(/left/g, 'l').replace(/right/g, 'r').replace(/[^a-z0-9]/g, '')
    .replace(/0+(?=[1-9])/g, '')
    .replace(/^([lr])(upperarm|arm)$/, '$1arm1').replace(/^([lr])(forearm|lowerarm)$/, '$1arm2')
    .replace(/^([lr])(thigh|upleg)$/, '$1leg1').replace(/^([lr])(leg|calf|shin)$/, '$1leg2');
}

export function suggestMapping(source: Rig, target: Rig): MapPair[] {
  const candidates = source.clip.tracks.map(t => t.bone);
  const used = new Set<number>();
  const pairs: MapPair[] = [];
  const chain = (rig: Rig, i: number) => {
    const names: string[] = [];
    for (let j = rig.bones[i].parent; j >= 0 && names.length < 5; j = rig.bones[j].parent)
      names.push(jointName(rig.bones[j].name));
    return names;
  };
  // Reserve exact pairs before resolving chain aliases, and leave ambiguous matches for manual mapping.
  for (const exact of [true, false]) for (const { bone } of target.clip.tracks) {
    if (!editableBone(target, bone) || pairs.some(p => p.target === bone)) continue;
    const name = target.bones[bone].name;
    const key = jointName(name);
    let found = candidates.filter(i => !used.has(i) && (exact ? source.bones[i].name === name :
      key && jointName(source.bones[i].name) === key));
    if (found.length > 1) {
      const parents = chain(target, bone);
      const score = (i: number) => chain(source, i).reduce((n, p, depth) =>
        n + (parents[depth] === p ? 10 : parents.includes(p) ? 1 : 0), 0);
      const best = Math.max(...found.map(score));
      found = found.filter(i => score(i) === best);
    }
    if (found.length === 1) {
      used.add(found[0]);
      pairs.push({ source: found[0], target: bone });
    }
  }
  return pairs;
}

function restAxes(rig: Rig) {
  const world: Quaternion[] = [];
  for (const b of rig.bones) {
    const parent = world[b.parent] ?? new Quaternion();
    world.push(parent.clone().multiply(new Quaternion().fromArray(b.rotation).normalize()));
  }
  return world;
}

export function offset(path: Path, base: number[], desired: number[]): XYZ {
  if (path !== 'rotation') return desired.map((v, i) => v - base[i]) as XYZ;
  return degrees(new Quaternion().fromArray(base).invert().multiply(new Quaternion().fromArray(desired)));
}

// Transfer changes relative to each rig's rest axes. Keep unassigned destination tracks intact.
export function transfer(source: Rig, sheet: Sheet, target: Rig, destination: Sheet, mapping: MapPair[], channels: Path[]) {
  const src = evaluator(source, sheet), dst = evaluator(target, destination);
  const from = restAxes(source), to = restAxes(target);
  const end = target.clip.frames - 1;
  if (!mapping.length || !channels.length || mapping.length * channels.length * (end + 1) > 100000) throw new Error('size');
  const keys: Key[] = [];
  for (const { source: i, target: j } of mapping) {
    const a = source.bones[i], b = target.bones[j];
    const basis = to[j].clone().invert().multiply(from[i]);
    const parent = to[b.parent].clone().invert().multiply(from[a.parent] ?? new Quaternion());
    const length = (v: number[]) => new Vector3().fromArray(v).length();
    const ratio = length(a.translation) > 1e-6 && length(b.translation) > 1e-6 ? length(b.translation) / length(a.translation) : 1;
    for (let f = 0; f <= end; f++) for (const path of channels) {
      const values = src(i, path, f / Math.max(1, end) * (source.clip.frames - 1));
      let desired: number[];
      if (path === 'rotation') {
        const delta = new Quaternion().fromArray(a.rotation).invert().multiply(new Quaternion().fromArray(values));
        desired = new Quaternion().fromArray(b.rotation).multiply(basis).multiply(delta).multiply(basis.clone().invert()).normalize().toArray();
      } else if (path === 'translation') {
        desired = new Vector3().fromArray(values).sub(new Vector3().fromArray(a.translation)).applyQuaternion(parent)
          .multiplyScalar(ratio).add(new Vector3().fromArray(b.translation)).toArray();
      } else desired = values.map((v, n) => b.scale[n] * (Math.abs(a.scale[n]) > 1e-6 ? v / a.scale[n] : 1));
      keys.push({ bone: b.name, path, frame: f, mode: 'linear', value: offset(path, dst(j, path, f), desired) });
    }
  }
  return keys;
}

export function worldPose(rig: Rig, at: Evaluate, frame: number, overrides = new Map<number, Quaternion>()) {
  const world: Matrix4[] = [], scales: Vector3[] = [];
  for (let i = 0; i < rig.bones.length; i++) {
    const { parent, compensateScale } = rig.bones[i];
    const translation = new Vector3().fromArray(at(i, 'translation', frame));
    const rotation = overrides.get(i) ?? new Quaternion().fromArray(at(i, 'rotation', frame));
    const scale = new Vector3().fromArray(at(i, 'scale', frame));
    scales.push(scale);
    const local = new Matrix4().makeTranslation(translation);
    if (compensateScale && parent >= 0) {
      const [x, y, z] = scales[parent].toArray().map(v => Math.abs(v) > 1e-6 ? 1 / v : 0);
      local.multiply(new Matrix4().makeScale(x, y, z));
    }
    local.multiply(new Matrix4().makeRotationFromQuaternion(rotation)).scale(scale);
    world.push(parent < 0 ? local : world[parent].clone().multiply(local));
  }
  return world;
}

const point = (m: Matrix4) => new Vector3().setFromMatrixPosition(m);
export function pin(rig: Rig, sheet: Sheet, tip: number, start: number, end: number, follow?: number, target?: Vector3, locks: string[] = [], pole?: Vector3) {
  const at = evaluator(rig, sheet);
  const joint = rig.bones[tip].parent, base = rig.bones[joint]?.parent;
  const movable = (index: number) => rig.bones[index] && editableBone(rig, index) && rig.clip.tracks.some(t => t.bone === index);
  if (!Number.isInteger(start) || !Number.isInteger(end) || start < 0 || end >= rig.clip.frames || !movable(joint) || !movable(base) || start > end || (end - start + 1) * rig.bones.length > 120000) throw new Error('chain');
  if (follow !== undefined) {
    if (!rig.bones[follow]) throw new Error('target');
    // Following a node that the solver itself moves would form a dependency cycle.
    for (let i = follow; i >= 0; i = rig.bones[i].parent) if (i === base) throw new Error('cycle');
  }
  const initial = worldPose(rig, at, start);
  const anchor = target ?? point(initial[tip]);
  if (follow !== undefined) anchor.applyMatrix4(initial[follow].clone().invert());
  const keys: Key[] = [];
  let residual = 0;
  for (let f = start; f <= end; f++) {
    const overrides = new Map<number, Quaternion>();
    let world = worldPose(rig, at, f);
    const goal = follow === undefined ? anchor : anchor.clone().applyMatrix4(world[follow]);
    for (let n = 0; n < 12 && point(world[tip]).distanceTo(goal) > .0001; n++) {
      for (const i of [joint, base]) {
        if (locks.includes(rig.bones[i].name)) continue;
        const origin = point(world[i]);
        const inv = world[i].clone().invert();
        const a = point(world[tip]).sub(origin), b = goal.clone().sub(origin);
        if (a.lengthSq() < 1e-12 || b.lengthSq() < 1e-12) continue;
        const rotate = new Quaternion().setFromUnitVectors(a.transformDirection(inv), b.transformDirection(inv));
        const local = overrides.get(i) ?? new Quaternion().fromArray(at(i, 'rotation', f));
        overrides.set(i, local.multiply(rotate).normalize());
        world = worldPose(rig, at, f, overrides);
      }
    }
    if (pole && !locks.includes(rig.bones[base].name)) {
      const origin = point(world[base]);
      const axis = point(world[tip]).sub(origin).normalize();
      const bend = point(world[joint]).sub(origin).projectOnPlane(axis);
      const aim = pole.clone().sub(origin).projectOnPlane(axis);
      if (axis.lengthSq() && bend.lengthSq() > 1e-12 && aim.lengthSq() > 1e-12) {
        const angle = Math.atan2(axis.dot(bend.clone().cross(aim)), bend.dot(aim));
        const local = overrides.get(base) ?? new Quaternion().fromArray(at(base, 'rotation', f));
        const twist = new Quaternion().setFromAxisAngle(axis.transformDirection(world[base].clone().invert()), angle);
        overrides.set(base, local.multiply(twist).normalize());
        world = worldPose(rig, at, f, overrides);
      }
    }
    residual = Math.max(residual, point(world[tip]).distanceTo(goal));
    for (const i of [joint, base]) {
      if (locks.includes(rig.bones[i].name)) continue;
      const current = at(i, paths[0], f);
      keys.push({ bone: rig.bones[i].name, frame: f, path: 'rotation', mode: 'linear',
        value: offset('rotation', current, overrides.get(i)?.toArray() ?? current) });
    }
  }
  // Limit an additive contact correction to its specified interval.
  for (const frame of [start - 1, end + 1]) {
    if (frame < 0 || frame >= rig.clip.frames) continue;
    for (const i of [joint, base]) if (!locks.includes(rig.bones[i].name)) keys.push({ bone: rig.bones[i].name, frame, path: 'rotation', mode: 'linear', value: [0, 0, 0] });
  }
  return { keys: keys.sort((a, b) => a.frame - b.frame), residual };
}
