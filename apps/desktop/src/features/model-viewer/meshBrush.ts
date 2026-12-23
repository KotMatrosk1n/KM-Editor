/* SPDX-License-Identifier: GPL-3.0-only */
import { Vector3, Vector2 } from 'three';
import { normalize, recalculate, xyz, type MeshFile, type Shape, type Part } from './mesh';
import { makeRig } from './meshExchange';

export function sculpt(s:Shape,p:Part,point:Vector3,radius:number,strength:number,tool:string,mirror:boolean,joint:number,
  mask?:Set<number>, falloff=2, movement=new Vector3()) {
  const positions = s.vertices.map(v => xyz(v));
  const linked = new Map<number,Set<number>>();
  for (let n=0;n<p.indices.length;n+=3) {
    const face=p.indices.slice(n,n+3);
    for (const i of face) {
      if (!linked.has(i)) linked.set(i,new Set());
      for (const j of face) linked.get(i)!.add(j);
    }
  }
  const plane=new Vector3();
  if(tool==='clay'||tool==='scrape')for(const i of linked.keys()){
    const d=positions[i].distanceTo(point);
    if(d<radius&&!mask?.has(i))plane.addScaledVector(xyz(s.vertices[i],3),1-d/radius);
  }
  plane.normalize();
  const reflected = point.clone(); reflected.x*=-1;
  for (const [i,neighbors] of linked) {
    const v = s.vertices[i], a = positions[i];
    if(mask?.has(i))continue;
    const flip=mirror && a.distanceToSquared(reflected)<a.distanceToSquared(point);
    const center=flip?reflected:point;
    const d=a.distanceTo(center);
    if (d>=radius) continue;
    const amount = (1-d/radius)**falloff*strength;
    const normal=xyz(v,3).normalize();
    const toward=center.clone().sub(a);
    if(tool==='clay'||tool==='scrape'){
      const axis=plane.clone();if(flip)axis.x*=-1;
      if(normal.dot(axis)<=0)continue;
      const sign=Math.sign(amount);
      const height=toward.dot(axis)*sign;
      const delta=tool==='clay'?Math.max(0,height+radius*.12):Math.min(0,height);
      a.clone().addScaledVector(axis,delta*amount).toArray(v);
    } else if(tool==='grab'){
      const delta=movement.clone(); if(flip)delta.x*=-1;
      a.clone().addScaledVector(delta,amount).toArray(v);
    } else if(tool==='flatten'){
      a.clone().addScaledVector(normal,toward.dot(normal)*amount).toArray(v);
    } else if(tool==='crease'||tool==='pinch'){
      toward.addScaledVector(normal,-toward.dot(normal));
      a.clone().addScaledVector(toward,amount).addScaledVector(normal,tool==='crease'?-radius*.2*amount:0).toArray(v);
    } else if (tool==='weights') {
      const before = v.slice(8,12).reduce((sum,k,n) => sum + (k===joint ? v[12+n] : 0),0);
      normalize(v,joint,joint,Math.max(0,Math.min(1,before+amount)));
    } else if (tool==='smooth') {
      const center = new Vector3();
      for (const j of neighbors) center.add(positions[j]);
      a.clone().lerp(center.divideScalar(neighbors.size),Math.abs(amount)).toArray(v);
    } else a.clone().addScaledVector(xyz(v,3),amount*radius*.2).toArray(v);
  }
  if (tool!=='weights') recalculate(s);
}

export function bind(file:MeshFile,s:Shape,ids:number[],tool:string,joint:number) {
  const {nodes} = makeRig(file);
  const positions = file.joints.map(n => nodes[n]?.getWorldPosition(new Vector3()));
  const before = tool === 'mirror' ? structuredClone(s.vertices) : [];
  const segments = positions.map((start, j) => {
    if (!start || tool !== 'segments') return [];
    return file.bones.flatMap((bone, i) => {
      if (bone.parent !== file.joints[j] || !file.joints.includes(i)) return [];
      const axis = nodes[i].getWorldPosition(new Vector3()).sub(start);
      return axis.lengthSq() > 1e-12 ? [axis] : [];
    });
  });
  const delta = new Vector3();
  for (const i of ids) {
    const v = s.vertices[i];
    if (tool==='auto' || tool==='segments') {
      const p = xyz(v);
      const near = positions.flatMap((a,j) => {
        if (!a) return [];
        let d = p.distanceToSquared(a);
        for (const axis of segments[j]) {
          delta.subVectors(p, a);
          const t = Math.min(1, Math.max(0, delta.dot(axis) / axis.lengthSq()));
          d = Math.min(d, delta.addScaledVector(axis, -t).lengthSq());
        }
        return [{ j, d }];
      }).sort((a,b)=>a.d-b.d).slice(0,4);
      v.fill(0,8,16);
      near.forEach(({j,d},n)=>{ v[8+n]=j;v[12+n]=1/(d+1e-10); });
    } else if (tool==='mirror') {
      const p = xyz(v); p.x*=-1;
      let d=Infinity, best=i;
      before.forEach((a,n)=>{
        const dist = (p.x-a[0])**2+(p.y-a[1])**2+(p.z-a[2])**2;
        if (dist<d) { best=n; d=dist; }
      });
      v.splice(8,8,...before[best].slice(8,16));
      for(let n=8;n<12;n++){
        const name=file.bones[file.joints[v[n]]]?.name;
        const other=name?.replace(/(^|_)([lr])(?=_|[A-Z]|$)/i,(_,prefix,c)=>prefix+({l:'r',r:'l',L:'R',R:'L'} as Record<string,string>)[c]);
        const k=file.joints.findIndex(b=>file.bones[b]?.name===other);
        if(k>=0)v[n]=k;
      }
    }
    for(let n=0;n<4;n++) if (!(file.joints[v[8+n]]>=0)) v[12+n]=0;
    normalize(v,joint);
  }
}

// Broad phase grid, followed by strict separating-axis tests. Shared edges may touch.
export function inspectUv(s:Shape,p:Part,slot:number) {
  const overlap = new Set<number>(), stretched = new Set<number>();
  const grid = new Map<number, number[]>();
  const points = s.vertices.map(v=>new Vector2(v[slot],v[slot+1]));
  const ids = (n:number)=>p.indices.slice(n,n+3);
  let budget=2000000;
  for(let n=0;n<p.indices.length;n+=3) {
    const face=ids(n), a=face.map(i=>points[i]);
    const ratios = face.map((i,k)=>a[k].distanceTo(a[(k+1)%3])/Math.max(1e-8,xyz(s.vertices[i]).distanceTo(xyz(s.vertices[face[(k+1)%3]]))));
    if(Math.max(...ratios)>Math.min(...ratios)*4) face.forEach(i=>stretched.add(i));
    const cell=(v:number)=>Math.min(63,Math.max(-64,Math.floor(v*32)));
    const u=a.map(v=>cell(v.x)),v=a.map(v=>cell(v.y)), seen=new Set<number>();
    for(let x=Math.min(...u);x<=Math.max(...u);x++)for(let y=Math.min(...v);y<=Math.max(...v);y++){
      if(--budget<0) throw Error('size');
      const key=x*128+y;
      const bucket=grid.get(key)??[];
      for(const k of bucket) {
        if(--budget<0) throw Error('size');
        if(seen.has(k)) continue;
        seen.add(k);
        const b=ids(k).map(i=>points[i]);
        const separate=(t:Vector2[])=>t.some((q,i)=>{
          const e=q.clone().sub(t[(i+1)%3]).normalize();
          const x=a.map(p=>p.cross(e)), y=b.map(p=>p.cross(e));
          return Math.max(...x)<=Math.min(...y)+1e-7 || Math.max(...y)<=Math.min(...x)+1e-7;
        });
        if(!separate(a)&&!separate(b)) [...face,...ids(k)].forEach(i=>overlap.add(i));
      }
      bucket.push(n);grid.set(key,bucket);
    }
  }
  return { overlap:[...overlap], stretched:[...stretched] };
}
