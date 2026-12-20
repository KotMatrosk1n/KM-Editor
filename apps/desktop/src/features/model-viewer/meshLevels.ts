/* SPDX-License-Identifier: GPL-3.0-only */
import { diff, meshChanges, recalculate, resume, span, topology, type MeshFile } from './mesh';
import type { AssetChange } from './modelTextureBridge';

const material = (name:string) => name.replace(/_(?:lod)?\d+$/i,'').toLowerCase();

// Transfer only the delta since the last staged mesh. Keep the target's topology,
// skin, UVs and previous edits, even if several levels share the same skeleton.
export function transferLevels(base:MeshFile, from:MeshFile, to:MeshFile, levels:MeshFile[], assets:AssetChange[]) {
  if (!diff(from,to) || from.shapes.some((s,i)=>s.vertices.length!==to.shapes[i].vertices.length || s.vertices.length!==base.shapes[i].vertices.length)) throw Error('topology');
  type Sample = {point:number[]; delta:number[]};
  const cells=new Map<string,Sample[]>();
  const width=span(base.shapes.flatMap(s=>s.vertices))*.04;
  const cell=(v:number[])=>v.slice(0,3).map(n=>Math.floor(n/width));
  for (const [i,s] of base.shapes.entries()) for (const p of s.parts) {
    for (const n of new Set(p.indices)) {
      const point=s.vertices[n], key=[material(p.material),...cell(point)].join('/');
      if(!cells.has(key)) cells.set(key,[]);
      cells.get(key)!.push({point,delta:point.slice(0,3).map((_,k)=>to.shapes[i].vertices[n][k]-from.shapes[i].vertices[n][k])});
    }
  }
  const result:AssetChange[]=[];
  for (const level of levels) {
    if (level.id===base.id) continue;
    const saved=assets.find(a=>a.asset===level.id&&a.geometry);
    if (saved && saved.sourceHash!==level.sourceHash) throw Error('stale');
    const descriptor=assets.find(a=>a.asset===level.descriptor?.id&&a.geometry);
    if(descriptor && descriptor.sourceHash!==level.descriptor?.sourceHash)throw Error('stale');
    const draft=structuredClone(resume(level,saved?.geometry??descriptor?.geometry));
    let changed=false;
    for (const [i,s] of level.shapes.entries()) {
      const visited=new Set<number>();
      let update=false;
      for (const p of s.parts) for (const n of p.indices) {
        if(visited.has(n)) continue;
        const point=s.vertices[n], [x,y,z]=cell(point);
        const near:{d:number;sample:Sample}[]=[];
        const prefix=material(p.material);
        for(let a=x-1;a<=x+1;a++) for(let b=y-1;b<=y+1;b++) for(let c=z-1;c<=z+1;c++) {
          for(const sample of cells.get([prefix,a,b,c].join('/'))??[]) {
            const v=sample.point;
            const d=(v[0]-point[0])**2+(v[1]-point[1])**2+(v[2]-point[2])**2;
            if(d<=width*width && (near.length<3||d<near[2].d)){
              near.push({d,sample});near.sort((a,b)=>a.d-b.d);near.length=Math.min(3,near.length);
            }
          }
        }
        if(!near.length)continue;
        visited.add(n);
        const weights=near.map(({d})=>1/Math.max(d,1e-16));
        const total=weights.reduce((a,b)=>a+b);
        for(let k=0;k<3;k++){
          const shift=near.reduce((v,item,j)=>v+item.sample.delta[k]*weights[j]/total,0);
          if(Math.abs(shift)<1e-8)continue;
          draft.shapes[i].vertices[n][k]+=shift;
          update=changed=true;
        }
      }
      if(update&&s.slots.includes(3))recalculate(draft.shapes[i]);
    }
    if(!changed)continue;
    const geometry=diff(level,draft);
    if(!geometry||geometry.length>12000000)throw Error('lod');
    result.push({asset:level.id,sourceHash:level.sourceHash,changes:[],geometry});
  }
  return result;
}

// Reduce the edited surface into existing lower levels. Keep native names, material
// ranges and joint indices. Never replace an independently edited level implicitly.
export function generateLevels(file:MeshFile, levels:MeshFile[], assets:AssetChange[]) {
  const changes:AssetChange[]=[];
  const sources=new Map(file.shapes.map(s=>[s.name,s]));
  for(const [index,level] of levels.entries()){
    if(level.id===file.id)continue;
    if(assets.some(a=>(a.asset===level.id||a.asset===level.descriptor?.id)&&a.geometry) ||
      JSON.stringify(file.joints)!==JSON.stringify(level.joints) ||
      file.bones.some((b,i)=>level.bones[i]?.name!==b.name))throw Error('lod');
    const draft=structuredClone(level);
    let reduced=false;
    for(const shape of draft.shapes){
      const source=sources.get(shape.name.replace(/_lod[0-9]+$/i,''));
      if(!source || source.rigid!==shape.rigid || shape.slots.some(slot=>!source.slots.includes(slot)))continue;
      const names=level.shapes.flatMap(a=>a.parts.map(p=>p.material));
      const mapped=source.parts.map(p=>names.includes(p.material)?p.material:
        names.find(name=>material(name)===material(p.material)));
      if(mapped.some(name=>!name))throw Error('lod');
      // A lower level can list materials in a different order. Match each range once
      // and append newly added parts after the existing ones.
      const used=new Set<number>();
      const ranges=source.parts.map((part,j)=>{
        const slot=shape.parts.findIndex((p,k)=>!used.has(k)&&p.material===mapped[j]);
        if(slot>=0)used.add(slot);
        return {part,material:mapped[j]!,slot:slot<0?shape.parts.length:slot};
      }).sort((a,b)=>a.slot-b.slot);
      const old=shape.parts;
      shape.parts=ranges.map(({part,material})=>({material,indices:[...part.indices]}));
      shape.vertices=structuredClone(source.vertices);
      // Compaction remaps every material, so initialise all parts before reducing any of them.
      const goals=shape.parts.map((part,j)=>Math.max(12,Math.min(old[ranges[j].slot]?.indices.length??part.indices.length,
        Math.floor(part.indices.length*(.65**index)))));
      for(const [j,part] of shape.parts.entries()){
        for(let round=0;round<12&&part.indices.length>goals[j];round++){
          const prior=part.indices.length;
          topology(shape,part,[...new Set(part.indices)],'reduce',0);
          if(part.indices.length>=prior)break;
          reduced=true;
        }
      }
    }
    const geometry=diff(level,draft);
    if(!reduced||!geometry||geometry.length>12000000)throw Error('lod');
    changes.push(...meshChanges(level,geometry,assets));
  }
  return changes;
}
