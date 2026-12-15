/* SPDX-License-Identifier: GPL-3.0-only */
import { diff, recalculate, resume, span, type MeshFile } from './mesh';
import type { AssetChange } from './modelTextureBridge';

const material = (name:string) => name.replace(/_(?:lod)?\d+$/i,'').toLowerCase();

// Transfer only the delta since the last staged mesh. Keep the target's topology,
// skin, UVs and previous edits, even if several levels share the same skeleton.
export function transferLevels(base:MeshFile, from:MeshFile, to:MeshFile, levels:MeshFile[], assets:AssetChange[]) {
  if (!diff(from,to)) throw Error('topology');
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
    const draft=structuredClone(resume(level,saved?.geometry));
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
