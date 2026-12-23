/* SPDX-License-Identifier: GPL-3.0-only */
import { Vector3 } from 'three';
import { compact, islands, recalculate, span, unwrap, xyz, type Shape, type Part } from './mesh';

function blend(vertices:number[][],weights:number[]){
  const out=vertices[0].map((_,i)=>vertices.reduce((sum,v,n)=>sum+weights[n]*v[i],0));
  const skin=new Map<number,number>();
  for(const [i,v] of vertices.entries())for(let k=0;k<4;k++){
    const j=v[k+8],w=weights[i]*v[k+12];
    if(w>0)skin.set(j,(skin.get(j)??0)+w);
  }
  const biggest=[...skin].sort((a,b)=>b[1]-a[1]).slice(0,4);
  const sum=biggest.reduce((a,b)=>a+b[1],0);
  out.fill(0,8,16);
  biggest.forEach(([j,w],i)=>{out[8+i]=j;out[12+i]=w/sum;});
  return out;
}
const edge=(a:number,b:number)=>a<b?a+'/'+b:b+'/'+a;
function triangles(part:Part){
  return Array.from({length:part.indices.length/3},(_,i)=>part.indices.slice(i*3,i*3+3));
}
function finish(shape:Shape,part:Part,indices:number[]){
  if(!indices.length||indices.length>3000000||shape.vertices.length>500000)throw Error('size');
  part.indices=indices;
  compact(shape);recalculate(shape);
}

// Clip a triangulated surface in both half spaces. Cache each crossing so the new edges form a continuous loop.
export function cut(shape:Shape,part:Part,selection:number[],axis:number,amount:number,loop:boolean){
  const selected=new Set(selection);
  const vertices=shape.vertices;
  const plane=loop?selection.reduce((a,i)=>a+vertices[i][axis],0)/selection.length:amount;
  if(!Number.isFinite(plane))throw Error('plane');
  const line=(i:number)=>vertices[i][axis]-plane;
  const cache=new Map<string,number>();
  const out:number[]=[];
  const allowed=new Set<number>();
  if(loop) for(const group of islands(part))if(group.some(i=>selected.has(i)))for(const i of group)allowed.add(i);
  for(const face of triangles(part)){
    if((loop&&!allowed.has(face[0]))||!face.some(i=>line(i)>0)||!face.some(i=>line(i)<0)){out.push(...face);continue;}
    for(const sign of [1,-1]){
      const polygon:number[]=[];
      for(const [k,i] of face.entries()){
        const j=face[(k+1)%3],a=line(i),b=line(j);
        if(a*sign>=0)polygon.push(i);
        if(a*b>=0)continue;
        const key=edge(i,j),t=a/(a-b);
        if(!cache.has(key))cache.set(key,vertices.push(blend([vertices[i],vertices[j]],[1-t,t]))-1);
        polygon.push(cache.get(key)!);
      }
      for(let i=2;i<polygon.length;i++)out.push(polygon[0],polygon[i-1],polygon[i]);
    }
  }
  if(!cache.size)throw Error('plane');
  finish(shape,part,out);
}

export function inset(shape:Shape,part:Part,selection:number[],amount:number,bevel:boolean){
  const vertices=shape.vertices,chosen=new Set(selection),out:number[]=[];
  let count=0;
  for(const face of triangles(part)){
    if(!face.every(i=>chosen.has(i))){out.push(...face);continue;}
    count++;
    const [a,b,c]=face.map(i=>xyz(vertices[i]));
    const normal=b.sub(a).cross(c.sub(a)).normalize();
    const t=Math.min(.9,Math.max(.005,Math.abs(amount)));
    const inner=face.map(i=>{
      const v=blend(face.map(j=>vertices[j]),face.map(j=>t/3+(i===j?1-t:0)));
      if(bevel)xyz(v).addScaledVector(normal,amount).toArray(v);
      return vertices.push(v)-1;
    });
    for(let i=0;i<3;i++){
      const j=(i+1)%3;
      out.push(face[i],face[j],inner[j],face[i],inner[j],inner[i]);
    }
    out.push(...inner);
  }
  if(!count)throw Error('selection');
  finish(shape,part,out);
}

// Vertex clustering for a low density cage. Keep disconnected surfaces and material boundaries separate.
export function remesh(s:Shape,p:Part,cells:number){
  const step=span(s.vertices)/Math.max(2,cells);
  const next=new Map<number,number>();
  for(const group of islands(p)){
    const buckets=new Map<string,number[]>();
    for(const i of group){
      const key=s.vertices[i].slice(0,3).map(v=>Math.round(v/step)).join('/');
      if(!buckets.has(key))buckets.set(key,[]);
      buckets.get(key)!.push(i);
    }
    for(const bag of buckets.values()){
      const id=bag.length===1?bag[0]:s.vertices.push(blend(bag.map(i=>s.vertices[i]),bag.map(()=>1/bag.length)))-1;
      for(const i of bag)next.set(i,id);
    }
  }
  const out:number[]=[],seen=new Set<string>();
  for(const tri of triangles(p)){
    const face=tri.map(i=>next.get(i)!);
    const key=[...face].sort((a,b)=>a-b).join('/');
    if(new Set(face).size===3&&!seen.has(key)){out.push(...face);seen.add(key);}
  }
  finish(s,p,out);
}

export function charts(s:Shape,p:Part,slot:number,angle:number){
  const faces=triangles(p);
  const normals=faces.map(tri=>{
    const [a,b,c]=tri.map(i=>xyz(s.vertices[i]));
    return b.sub(a).cross(c.sub(a)).normalize();
  });
  const adjacent=faces.map(()=>[] as number[]),edges=new Map<string,number>();
  for(const [i,tri] of faces.entries())for(let j=0;j<3;j++){
    const key=edge(tri[j],tri[(j+1)%3]),n=edges.get(key);
    if(n===undefined)edges.set(key,i);
    else{adjacent[n].push(i);adjacent[i].push(n);}
  }
  // Keep the UVs of adjacent material groups unchanged when splitting charts.
  const visited=new Set<number>(),used=new Set(s.parts.filter(other=>other!==p).flatMap(other=>other.indices));
  const threshold=Math.cos(angle*Math.PI/180);
  for(let seed=0;seed<faces.length;seed++){
    if(visited.has(seed))continue;
    const queue=[seed],ids=new Map<number,number>();
    const z=normals[seed],x=new Vector3().crossVectors(z,Math.abs(z.y)<.9?new Vector3(0,1,0):new Vector3(1,0,0)).normalize();
    const y=new Vector3().crossVectors(z,x);
    while(queue.length){
      const n=queue.pop()!;
      if(visited.has(n))continue;
      visited.add(n);
      for(const k of adjacent[n])if(!visited.has(k)&&normals[k].dot(z)>=threshold)queue.push(k);
      faces[n].forEach((i,j)=>{
        if(!ids.has(i)){
          const index=used.has(i)?s.vertices.push([...s.vertices[i]])-1:i;
          used.add(i);ids.set(i,index);
          const v=s.vertices[index];v[slot]=xyz(v).dot(x);v[slot+1]=xyz(v).dot(y);
        }
        p.indices[3*n+j]=ids.get(i)!;
      });
    }
  }
  if(s.vertices.length>500000)throw Error('size');
  unwrap(s,p,slot,true);
}

export function relax(s:Shape,p:Part,slot:number,selection:number[]){
  const pinned=new Set(selection), edges=new Map<string,number[]>(),neighbors=new Map<number,Set<number>>();
  for(const tri of triangles(p))for(const [k,i] of tri.entries()){
    const j=tri[(k+1)%3],id=edge(i,j);
    if(edges.has(id))edges.delete(id);else edges.set(id,[i,j]);
    for(const [a,b] of [[i,j],[j,i]]){
      if(!neighbors.has(a))neighbors.set(a,new Set());
      neighbors.get(a)!.add(b);
    }
  }
  for(const pair of edges.values())for(const i of pair)pinned.add(i);
  for(let pass=0;pass<10;pass++){
    const next=new Map<number,number[]>();
    for(const [i,ids] of neighbors){
      if(pinned.has(i))continue;
      const v=s.vertices[i],p=xyz(v);
      let u=0,w=0,total=0;
      for(const id of ids){
        const other=s.vertices[id],factor=1/Math.max(.000001,p.distanceTo(xyz(other)));
        u+=factor*other[slot];w+=factor*other[slot+1];total+=factor;
      }
      next.set(i,[(v[slot]+u/total)/2,(v[slot+1]+w/total)/2]);
    }
    for(const [i,[u,v]] of next){s.vertices[i][slot]=u;s.vertices[i][slot+1]=v;}
  }
}
export function stitch(s:Shape,p:Part,slot:number,selection:number[]){
  const key=(i:number)=>s.vertices[i].slice(0,3).map(v=>v.toFixed(6)).join('/');
  const anchors=new Map(selection.map(i=>[key(i),i]));
  for(const i of new Set(p.indices)){
    const id=anchors.get(key(i));
    if(id===undefined||id===i)continue;
    s.vertices[i][slot]=s.vertices[id][slot];s.vertices[i][slot+1]=s.vertices[id][slot+1];
  }
}

// Mark long edges near the stroke. Split every incident face (also on the
// other side of a material boundary) so a brush cannot leave T junctions.
export function refineBrush(s:Shape,p:Part,center:Vector3,radius:number,detail:number,mirror:boolean,mask?:Set<number>){
  if(!(radius>0&&detail>=1&&detail<=16))return 0;
  const reflected=center.clone();reflected.x*=-1;
  const mid=new Map<string,number>(),extra:number[][]=[];
  const min=radius/detail;
  for(let k=0;k<p.indices.length;k++){
    const a=p.indices[k],b=p.indices[k%3===2?k-2:k+1];
    if(mask?.has(a)||mask?.has(b)||mid.has(edge(a,b)))continue;
    const u=xyz(s.vertices[a]),v=xyz(s.vertices[b]);
    if(u.distanceToSquared(v)<=min*min)continue;
    const d=v.sub(u);
    const near=(x:Vector3)=>u.clone().addScaledVector(d,Math.min(1,Math.max(0,x.clone().sub(u).dot(d)/d.lengthSq()))).distanceToSquared(x)<radius*radius;
    if(!near(center)&&!(mirror&&near(reflected)))continue;
    mid.set(edge(a,b),s.vertices.length+extra.length);
    extra.push(blend([s.vertices[a],s.vertices[b]],[.5,.5]));
    if(s.vertices.length+extra.length>500000)return 0;
  }
  if(!extra.length)return 0;
  const changes=s.parts.map(part=>{
    const out:number[]=[];
    for(let i=0;i<part.indices.length;i+=3){
      const face=part.indices.slice(i,i+3);
      let pieces=[face];
      for(let j=0;j<3;j++){
        const a=face[j],b=face[(j+1)%3],m=mid.get(edge(a,b));
        if(m===undefined)continue;
        const at=pieces.findIndex(f=>f.includes(a)&&f.includes(b));
        const c=pieces[at].find(n=>n!==a&&n!==b);
        if(c===undefined)continue;
        pieces.splice(at,1,[a,m,c],[m,b,c]);
      }
      for(const f of pieces)out.push(...f);
    }
    return out;
  });
  if(changes.some(a=>a.length>3000000))return 0;
  for(const row of extra)s.vertices.push(row);
  changes.forEach((indices,i)=>s.parts[i].indices=indices);
  return extra.length;
}
