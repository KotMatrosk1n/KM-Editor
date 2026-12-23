/* SPDX-License-Identifier: GPL-3.0-only */
import type { AssetChange, ModelProperties, ModelResource } from './modelTextureBridge';
import { readOps, type Operation, type Request } from './resourceEdits';

export function lane(name:string) {
  if(/^(Sound|Audio)\/|\/SEStart$/.test(name))return 'audio';
  if(/^Particle\/|\/EffectStart$/.test(name))return 'particles';
  if(/^Camera\//.test(name))return 'camera';
  return 'trigger';
}

export function gameRows(file:ModelResource,files:ModelResource[],prior?:AssetChange) {
  const ops=readOps(prior);
  function row(op:Operation,replaceCopy?:number) {
    const source=op.template?files.find(f=>f.id===op.template):file;
    const cue=source?.events[op.index];
    if(!cue)return;
    return {cue,start:op.start??cue.start,end:op.end??cue.end,op,replaceCopy};
  }
  const rows=file.events.map((_,index)=>{
    const patch=ops.find(o=>o.kind==='event'&&o.target===index);
    return (patch && row(patch)) ?? row({kind:'event',index,target:index})!;
  });
  ops.forEach((op,i)=>{
    if(op.kind!=='event'||op.target!==undefined)return;
    const copy=row(op,i);
    if(copy)rows.push(copy);
  });
  return rows;
}

// End frames are exclusive. A group move must fit in its entirety.
export function moveCues(file:ModelResource,rows:ReturnType<typeof gameRows>,indices:number[],
  delta:number,scale=1,copy=false):Request[] {
  if(!indices.length||new Set(indices).size!==indices.length||!Number.isInteger(delta)||
    !Number.isFinite(scale)||scale<=0||indices.some(i=>!rows[i]))throw Error('range');
  const anchor=Math.min(...indices.map(i=>rows[i].start));
  const move=(frame:number)=>anchor+delta+Math.round((frame-anchor)*scale);
  return indices.map(i=>{
    const row=rows[i],start=move(row.start),end=Math.max(start+1,move(row.end));
    if(start<0||end>file.frames||copy&&lane(row.cue.name)==='trigger')throw Error('range');
    const op:Operation={...row.op,start,end};
    if(copy)delete op.target;
    return {file,op,replaceCopy:copy?undefined:row.replaceCopy};
  });
}

// Each copied cue continues to refer to its original verified template, even
// when a group has already moved between several clips.
export function copyCues(data:ModelProperties,source:ModelResource,destination:ModelResource,
  rows:ReturnType<typeof gameRows>,indices:number[],delta:number,scale:number) {
  if(source.id.split('.').pop()!==destination.id.split('.').pop())throw Error('template');
  return moveCues(destination,rows,indices,delta,scale,true).map(request=>{
    const op=request.op;
    const template=op.template??source.id;
    const hash=data.assets.find(a=>a.id===template)?.sourceHash;
    if(!hash||op.templateHash&&op.templateHash!==hash)throw Error('template');
    if(template===destination.id){
      delete op.template;delete op.templateHash;
    }else{
      op.template=template;op.templateHash=hash;
    }
    return request;
  });
}
