/* SPDX-License-Identifier: GPL-3.0-only */
import { Quaternion, Vector3 } from 'three';
import { blankLayer, degrees, editableBone, evaluator, mirror, paths, quaternion, sheetSchema, type Key, type Rig, type Sheet, type XYZ } from './motion';
import { jointName, offset, pin, worldPose } from './motionRig';

export type Strip = NonNullable<Sheet['strips']>[number];
export type Control = NonNullable<Sheet['controls']>[number];
export type Source = { rig: Rig; sheet: Sheet };
export const emptySheet = (): Sheet => ({ layers: [blankLayer('')], markers: [] });
const q = (values: number[]) => new Quaternion().fromArray(values).normalize();
const v = (values: number[]) => new Vector3().fromArray(values);
const clamp = (x:number) => Math.max(0, Math.min(1, x));
const fraction = (f:number, span:Pick<Strip,'start'|'end'>) => (f-span.start)/Math.max(1,span.end-span.start);
function depth(rig:Rig, index:number, root:number) {
  for (let i=index, d=0; i>=0 && d<rig.bones.length; d++,i=rig.bones[i].parent) if (root===i) return d;
  return -1;
}

// Each strip replaces only its masked channels. Blend in pose space before converting back to a single additive layer.
export function mixStrips(rig:Rig, sheet:Sheet, sources:Map<string, Source>):Key[] {
  const at=evaluator(rig,sheet);
  const rows=(sheet.strips??[]).map(strip=>{
    const source=sources.get(strip.clip);
    const root=rig.bones.findIndex(b=>b.name===strip.bone);
    if(!source || strip.start>strip.end || strip.end>=rig.clip.frames || (strip.bone && root<0)) throw Error('strip');
    const map=new Map(source.rig.bones.map((b,i)=>[jointName(b.name),i]));
    const tracks=new Map(source.rig.clip.tracks.map(t=>[t.bone,t]));
    const channels=source.sheet.layers.flatMap(l=>l.keys).concat(source.sheet.original??[]);
    const edited=new Set(channels.map(k=>k.bone+'\0'+k.path));
    return {strip,root,map,tracks,edited,source,sample:evaluator(source.rig,source.sheet)};
  });
  const keys:Key[]=[];
  for (const [index,bone] of rig.bones.entries()) {
    if(!editableBone(rig,index)) continue;
    for(const path of paths) {
      const active=rows.flatMap(row=>{
        const id=row.map.get(jointName(bone.name));
        if(id===undefined || (row.root>=0 && depth(rig,index,row.root)<0) ||
           (!row.tracks.get(id)?.[path].length && !row.edited.has(row.source.rig.bones[id].name+'\0'+path))) return [];
        return [{...row,id}];
      });
      if (!active.length) continue;
      if(keys.length+rig.clip.frames>100000) throw Error('size');
      const result:Key[]=[];
      for(let frame=0;frame<rig.clip.frames;frame++) {
        const base=at(index,path,frame);
        let value=base;
        for(const {strip,source,sample,id} of active) {
          if(frame<strip.start||frame>strip.end) continue;
          const t=fraction(frame,strip);
          const lead=strip.easeIn??0, tail=strip.easeOut??1;
          const curve=3*(1-t)**2*t*lead+3*(1-t)*t*t*tail+t**3;
          const u=(strip.ease?curve:t)*strip.cycles;
          const p=t===1 && Number.isInteger(u)?1:u%1;
          const other=sample(id,path,(strip.reverse?1-p:p)*(source.rig.clip.frames-1));
          const w=strip.weight*(strip.fade?clamp(Math.min(frame-strip.start,strip.end-frame)/strip.fade):1);
          value=path==='rotation'?q(value).slerp(q(other),w).toArray():v(value).lerp(v(other),w).toArray();
        }
        result.push({frame,bone:bone.name,path,mode:'linear',value:offset(path,base,value)});
      }
      if(result.some(k=>k.value.some(x=>Math.abs(x)>1e-6))) keys.push(...result);
    }
  }
  if(!keys.length) throw Error('empty');
  return keys;
}

export function generateControls(rig:Rig):Control[] {
  const controls:Control[]=[];
  const animated=new Set(rig.clip.tracks.map(t=>t.bone));
  const movable=(index:number)=>animated.has(index)&&editableBone(rig,index);
  const rest=worldPose(rig,evaluator(rig,emptySheet()),0);
  for(const [i,b] of rig.bones.entries()){
    if(!editableBone(rig,i))continue;
    const name=jointName(b.name);
    const ik=/(hand|foot|paw)$/.test(name) && movable(b.parent) && movable(rig.bones[b.parent].parent);
    if(!ik && !/(ear|tail|wing|feeler)[a-z]?1?$|^(head|waist|jaw)$/.test(name)) continue;
    const target=new Vector3().setFromMatrixPosition(rest[i]);
    controls.push({bone:b.name,kind:ik?'IK':/^(head|waist|jaw)$/.test(name)?'FK':'wave',target:target.toArray(),pole:[0,0,1],
      start:0,end:rig.clip.frames-1,mirror:false,usePole:false,axis:2,amount:0,cycles:1,phase:30});
    if(controls.length===64) break;
  }
  return controls;
}

export function solveControls(rig:Rig,sheet:Sheet) {
  const result={...sheet,layers:sheet.layers.filter(l=>l.generated!=='controls')};
  let residual=0;
  for(const c of sheet.controls??[]) {
    const root=rig.bones.findIndex(b=>b.name===c.bone);
    if(root<0 || !editableBone(rig,root) || c.start>c.end || c.end>=rig.clip.frames) throw Error('control');
    const at=evaluator(rig,result);
    let keys:Key[]=[];
    if(c.kind==='IK'){
      const solve=pin(rig,result,root,c.start,c.end,undefined,v(c.target),[],c.usePole?v(c.pole):undefined);
      residual=Math.max(residual,solve.residual);
      keys=solve.keys;
    } else for(const [i,b] of rig.bones.entries()) {
      const d=depth(rig,i,root);
      if(d<0 || !editableBone(rig,i) || (d && c.kind!=='wave')) continue;
      for(let frame=Math.max(c.start-1,0);frame<=Math.min(c.end+1,rig.clip.frames-1);frame++){
        let value:XYZ=[0,0,0];
        if(frame>=c.start && frame<=c.end){
          if(c.kind==='limit'){
            const base=at(i,'rotation',frame), angles=degrees(q(base));
            angles[c.axis]=Math.min(Math.abs(c.amount),Math.max(-Math.abs(c.amount),angles[c.axis]));
            value=offset('rotation',base,quaternion(angles).toArray());
          }else value[c.axis]=c.amount*(c.kind==='wave'?Math.sin(2*Math.PI*(c.cycles*fraction(frame,c)-d*c.phase/360)):1);
        }
        keys.push({frame,path:'rotation',bone:b.name,value,mode:'linear'});
        if(keys.length>100000) throw Error('size');
      }
    }
    if(c.mirror){
      const names=rig.bones.map(b=>b.name);
      keys=keys.concat(mirror(keys,names).filter((k,i)=>k.bone!==keys[i].bone));
    }
    result.layers.push({...blankLayer((c.kind+' '+c.bone).slice(0,64)),generated:'controls',keys});
    if(result.layers.length>64)throw Error('size');
  }
  return {sheet:sheetSchema.parse(result),residual};
}

export function comparePoses(rig:Rig, sheet:Sheet, reopened:Rig) {
  const {frames,rate,loop}=sheet.timing??rig.clip;
  if(reopened.clip.frames!==frames || reopened.clip.rate!==rate || reopened.clip.loop!==loop ||
    reopened.bones.length!==rig.bones.length || reopened.bones.some((b,i)=>b.name!==rig.bones[i].name || b.parent!==rig.bones[i].parent))
    throw Error('timing');
  const before=evaluator(rig,sheet), after=evaluator(reopened,emptySheet());
  const worst={angle:0,distance:0,frame:0,bone:0,score:0};
  const errors:number[]=[];
  for(let frame=0;frame<frames;frame++){
    const source=frames===rig.clip.frames?frame:frame*(rig.clip.frames-1)/Math.max(1,frames-1);
    const a=worldPose(rig,before,source),b=worldPose(reopened,after,frame);
    let peak=0;
    for(let i=0;i<rig.bones.length;i++){
      const angle=q(before(i,'rotation',source)).angleTo(q(after(i,'rotation',frame)))*180/Math.PI;
      const distance=new Vector3().setFromMatrixPosition(a[i]).distanceTo(new Vector3().setFromMatrixPosition(b[i]));
      const score=Math.max(angle,distance);
      if(!Number.isFinite(score))throw Error('pose');
      if(score>worst.score) Object.assign(worst,{angle,distance,frame,bone:i,score});
      peak=Math.max(peak,score);
    }
    errors.push(peak);
  }
  return {worst,errors};
}
