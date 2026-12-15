/* SPDX-License-Identifier: GPL-3.0-only */
import { Matrix3, Quaternion, Vector3 } from 'three';
import { blankLayer, editableBone, evaluator, paths, type Layer, type Rig, type Sheet } from './motion';
import { offset, worldPose } from './motionRig';
import type { analyzeGround } from './groundAnalysis';

export type Report = NonNullable<Awaited<ReturnType<typeof analyzeGround>>>;
export function correct(rig: Rig, sheet: Sheet, report: Report, mode: 'lift'|'clearance'|'slide', name: string) {
  const layer = blankLayer(name);
  const index = rig.clip.tracks.map(t => t.bone).find(i => editableBone(rig,i) && /^(waist|hips|pelvis|body)$/i.test(rig.bones[i].name));
  if (index === undefined || report.corrections.length !== rig.clip.frames) throw Error('root');
  const at = evaluator(rig,sheet), bone = rig.bones[index];
  for (const [frame, c] of report.corrections.entries()) {
    const parent = new Matrix3().setFromMatrix4(worldPose(rig, at, frame)[bone.parent]);
    if (!parent.determinant()) throw Error('scale');
    const v = mode === 'slide' ? new Vector3(c.x,0,c.z) : new Vector3(0,c[mode],0);
    layer.keys.push({ bone: bone.name, path: 'translation', frame, mode: 'linear', value: v.applyMatrix3(parent.invert()).toArray() });
  }
  return layer;
}

export function smoothTurns(rig: Rig, sheet: Sheet, bone: number, name: string) {
  const layer = blankLayer(name), at = evaluator(rig,sheet);
  const rot = (f: number) => new Quaternion().fromArray(at(bone,'rotation',f));
  for (let frame=0; frame<rig.clip.frames; frame++) {
    const q = rot(frame), target = q.clone();
    if (frame && frame < rig.clip.frames-1) {
      const avg = rot(frame-1).slerp(rot(frame+1),.5);
      if (avg.angleTo(q) > .035) target.slerp(avg,.55);
    }
    layer.keys.push({ bone: rig.bones[bone].name, path:'rotation', frame, mode:'linear', value:offset('rotation',q.toArray(),target.toArray()) });
  }
  return layer;
}

export type Segment = { rig: Rig; sheet: Sheet; first: number; last: number };
export function compose(clip: Segment, rig: Rig, sheet: Sheet, start: number, root: number, fade: number, ease: number) {
  const layer = blankLayer(clip.rig.clip.id.slice(0,64));
  const src = evaluator(clip.rig,clip.sheet), dest = evaluator(rig,sheet);
  const tracks = new Map(clip.rig.clip.tracks.map(t => [clip.rig.bones[t.bone].name,t.bone]));
  const end = Math.min(rig.clip.frames-1, start + Math.round((clip.last-clip.first)*rig.clip.rate/clip.rig.clip.rate));
  if (clip.last < clip.first || start > end) throw Error('range');
  const mask = rig.bones.map(() => false);
  for (const [i,b] of rig.bones.entries()) mask[i] = root < 0 || i === root || !!mask[b.parent];
  for (const { bone } of rig.clip.tracks) {
    const name = rig.bones[bone].name, from = tracks.get(name);
    if (!mask[bone] || !editableBone(rig,bone) || from === undefined) continue;
    for (const path of paths) {
      const batch: Layer['keys'] = [];
      for (let frame=Math.max(0,start-1);frame<=Math.min(rig.clip.frames-1,end+1);frame++) {
        const f = Math.max(clip.first,Math.min(clip.last,clip.first+(frame-start)*clip.rig.clip.rate/rig.clip.rate));
        const t = Math.min(1,(frame-start+1)/(fade+1),(end-frame+1)/(fade+1));
        const factor = t*(1-ease)+ease*t*t*(3-2*t);
        const value = dest(bone,path,frame), target = src(from,path,f);
        const blended = path==='rotation' ? new Quaternion().fromArray(value).slerp(new Quaternion().fromArray(target),factor).toArray()
          : value.map((v,i) => v+(target[i]-v)*factor);
        batch.push({bone:name,path,frame,mode:'linear',value:offset(path,value,blended)});
      }
      if (batch.some(k => k.value.some(v => Math.abs(v)>1e-6))) layer.keys.push(...batch);
      if (layer.keys.length>100000) throw Error('size');
    }
  }
  return layer;
}
