/* SPDX-License-Identifier: GPL-3.0-only */
import type { MeshFile } from './mesh';
import type { AssetChange, ModelProperties } from './modelTextureBridge';
import { readOps, type Operation } from './resourceEdits';

export function skeletonFor(base:MeshFile,properties?:ModelProperties|null) {
  return base.id.endsWith('.gfbmdl') ? base.id : properties?.structures?.find(s=>s.id.endsWith('.trskl') &&
    s.bones.length===base.bones.length && s.bones.every((name,i)=>base.bones[i].name===name))?.id;
}

// Use the first trailing unbound slot, or append to a compact skin table.
export function appendBone(file:MeshFile,name:string,parent:number,offset:number[]) {
  const id=file.bones.length;
  let slot=file.joints.length;
  while(slot && file.joints[slot-1]===-1)slot--;
  if(!/^[a-z0-9_]{1,64}$/i.test(name)||file.bones.some(b=>b.name.toLowerCase()===name.toLowerCase())||
    !Number.isInteger(parent)||parent< -1||parent>=id||offset.length!==3||offset.some(x=>!Number.isFinite(x)||Math.abs(x)>10000)
    ||id>=512||slot>=256)throw Error('joint');
  const inverseBind=file.bones[parent]?.inverseBind.slice()??[1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1];
  offset.forEach((v,k)=>inverseBind[12+k]-=v);
  file.bones.push({name,parent,translation:[...offset],rotation:[0,0,0,1],scale:[1,1,1],inverseBind});
  file.joints.push(-1);
  file.joints[slot]=id;
  return slot;
}

export function withJoints(base:MeshFile,change?:AssetChange) {
  const ops=readOps(change).filter(op=>op.kind==='joint');
  if(!ops.length)return base;
  const out={...base,bones:[...base.bones],joints:[...base.joints]};
  for(const op of ops)appendBone(out,op.name!,op.index,op.offset!);
  return out;
}

// Keep the game hierarchy as a stable prefix. Every referenced joint must exist
// in the same reviewed output, even if another detail level added it first.
export function rigPlan(base:MeshFile,file:MeshFile,properties:ModelProperties|null|undefined,prior:AssetChange[]) {
  const rig=skeletonFor(base,properties);
  if(!rig||file.bones.length<=base.bones.length)return;
  const previous=prior.find(c=>c.asset===rig);
  const sourceHash=properties?.assets.find(a=>a.id===rig)?.sourceHash;
  if(!sourceHash||previous?.restore||previous&&previous.sourceHash!==sourceHash)throw Error('joint');
  const ops=readOps(previous);
  const existing=ops.filter(o=>o.kind==='joint');
  const extensions=file.bones.slice(base.bones.length).map((b):Operation=>({kind:'joint',index:b.parent,name:b.name,offset:b.translation}));
  if(existing.some((op,i)=>op.name!==extensions[i]?.name||op.index!==extensions[i]?.index||
    JSON.stringify(op.offset)!==JSON.stringify(extensions[i].offset)))throw Error('joint');
  ops.push(...extensions.slice(existing.length));
  if(ops.length>128)throw Error('joint');
  const change={asset:rig,sourceHash,changes:[],...previous,structure:JSON.stringify(ops)};
  const bound=withJoints(base,change);
  if(bound.joints.some((n,i)=>file.joints[i]!==n)||bound.joints.length!==file.joints.length||
    bound.bones.some((b,i)=>i<base.bones.length?JSON.stringify(b)!==JSON.stringify(file.bones[i]):
      file.bones[i].scale.some(x=>x!==1)||file.bones[i].rotation.some((x,n)=>x!==b.rotation[n])))throw Error('joint');
  return {change,extensions:ops.filter(o=>o.kind==='joint'),plain:{...file,bones:base.bones,joints:base.joints}};
}
