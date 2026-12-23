/* SPDX-License-Identifier: GPL-3.0-only */
import { Vector3, Mesh, MeshBasicMaterial } from 'three';
import { remesh } from './meshWorkshop';
import { bind } from './meshBrush';
import { compact, type MeshFile, geometry, recalculate, topology, xyz, type Part, type Shape } from './mesh';
import { conform } from './meshProjection';

function graph(p:Part){
  const links=new Map<number,Set<number>>();
  for(let i=0;i<p.indices.length;i+=3) {
    const face=p.indices.slice(i,i+3);
    for(const a of face){
      const near=links.get(a)??new Set<number>();
      for(const b of face)if(a!==b)near.add(b);
      links.set(a,near);
    }
  }
  return links;
}

export function extend(s:Shape,p:Part,ids:number[],kind:string) {
  const links=graph(p), chosen=new Set(ids);
  if(kind==='shrink')return ids.filter(i=>[...links.get(i)??[]].every(v=>chosen.has(v)));
  if(kind==='grow'){
    for(const i of ids) for(const v of links.get(i)??[])chosen.add(v);
  } else {
    // On triangles follow the straightest connected edge, stopping at sharp turns.
    const walk=(a:number,b:number)=>{
      while(true){
        const point=xyz(s.vertices[b]), direction=point.clone().sub(xyz(s.vertices[a])).normalize();
        let next=-1, best=.5;
        for(const n of links.get(b)??[]){
          const score=xyz(s.vertices[n]).sub(point).normalize().dot(direction);
          if(score>best){best=score;next=n;}
        }
        if(next<0||chosen.has(next))return;
        chosen.add(next);a=b;b=next;
      }
    };
    if(ids.length===2&&links.get(ids[0])?.has(ids[1])){walk(ids[0],ids[1]);walk(ids[1],ids[0]);}
  }
  return [...chosen];
}

export type Modifier={kind:string;value:number;axis:number};
export function modify(base:Shape,index:number,stack:Modifier[]){
  const s=structuredClone(base),p=s.parts[index], original=base.parts[index];
  for(const {kind,value,axis} of stack){
    const ids=[...new Set(p.indices)];
    if(kind==='subdivide'){
      if(p.indices.length>750000)throw Error('size');
      topology(s,p,ids,kind,0);
    } else if(kind==='mirror'){
      if(s.vertices.length+ids.length>500000)throw Error('size');
      const copies=new Map<number,number>();
      for(const i of ids){
        const v=[...s.vertices[i]];v[axis]=2*value-v[axis];v[3+axis]*=-1;v[18+axis]*=-1;
        copies.set(i,s.vertices.push(v)-1);
      }
      const before=p.indices.length;
      for(let i=0;i<before;i+=3)p.indices.push(...[0,2,1].map(k=>copies.get(p.indices[i+k])!));
    } else if(kind==='remesh'){
      remesh(s,p,value);
    } else if(kind==='smooth'){
      const positions=s.vertices.map(v=>xyz(v));
      for(const [i,neighbors] of graph(p)){
        const avg=new Vector3();
        for(const j of neighbors)avg.add(positions[j]);
        positions[i].clone().lerp(avg.divideScalar(neighbors.size),value/100).toArray(s.vertices[i]);
      }
    } else if(kind==='shrinkwrap'){
      const surface=new Mesh(geometry(base,original.indices),new MeshBasicMaterial());
      try{conform(s,p,surface,false,0,value);}finally{surface.geometry.dispose();surface.material.dispose();}
    }
    recalculate(s);
  }
  return s;
}

export function accessory(s:Shape,p:Part,selection:number[]){
  const keep=new Set(selection), indices:number[]=[];
  for(let i=0;i<p.indices.length;i+=3){
    const face=p.indices.slice(i,i+3);
    if(!keep.size||face.every(n=>keep.has(n)))indices.push(...face);
  }
  if(!indices.length)throw Error('selection');
  const item={...structuredClone(s),parts:[{material:p.material,indices}]};
  compact(item);
  return item;
}

export function attach(file:MeshFile,s:Shape,p:Part,item:Shape){
  if(s.parts.length>=128||item.parts.length!==1||
    file.shapes.reduce((n,a)=>n+a.vertices.length,0)+item.vertices.length>500000||
    s.vertices.length+item.vertices.length>65536&&s.vertices.length<=65536)throw Error('size');
  const offset=s.vertices.length;
  const ids=item.vertices.map(v=>s.vertices.push(v.slice())-1);
  s.parts.push({material:p.material,indices:item.parts[0].indices.map(i=>i+offset)});
  if(s.slots.includes(8)){
    const bone=file.joints.findIndex(n=>n>=0);
    if(bone<0)throw Error('joint');
    bind(file,s,ids,'auto',bone);
  }
  recalculate(s);
  return ids;
}
