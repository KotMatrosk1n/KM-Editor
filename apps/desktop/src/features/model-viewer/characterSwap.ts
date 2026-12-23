/* SPDX-License-Identifier: GPL-3.0-only */
import { Box3, Bone, Matrix4, Mesh, SkinnedMesh, Vector3 } from 'three';
import { bounds, diff, meshSchema, normalize, recalculate, span, type MeshFile } from './mesh';
import { appendBone } from './rigExtensions';
import { jointName } from './motionRig';

// Search the original rest surface. A missing influence inherits nearby skin instead of binding to the root.
type Sample={vertex:number[];shape:number};
type Node={point:Sample;axis:number;left?:Node;right?:Node};
function tree(samples:Sample[],axis=0):Node|undefined {
  if(!samples.length)return;
  samples.sort((a,b)=>a.vertex[axis]-b.vertex[axis]);
  const mid=samples.length>>1,next=(axis+1)%3;
  return {point:samples[mid],axis,left:tree(samples.slice(0,mid),next),right:tree(samples.slice(mid+1),next)};
}
function nearest(root:Node,v:number[]){
  let best=root.point,distance=Infinity;
  function visit(node?:Node){
    if(!node)return;
    const {point,axis,left,right}=node,delta=v[axis]-point.vertex[axis];
    const d=(v[0]-point.vertex[0])**2+(v[1]-point.vertex[1])**2+(v[2]-point.vertex[2])**2;
    if(d<distance){best=point;distance=d;}
    visit(delta<0?left:right);
    if(delta*delta<=distance)visit(delta<0?right:left);
  }
  visit(root);return best;
}
const canonical=(name:string)=>name.toLowerCase().replace(/^pm\d+[_\d]+/,'').replace(/(_mesh_shape|\.\d+)$/,'');
type Face={source:number;indices:number[];material:string};
export function replaceCharacter(file:MeshFile,sources:Mesh[],fit:boolean,turn:number,weights:boolean,extend=false){
  const original=structuredClone(file);
  const old=file.shapes.flatMap((s,shape)=>s.vertices.map(vertex=>({vertex,shape})));
  const lookup=tree(old)!;
  const all=new Box3();
  const converted=sources.map(mesh=>{
    mesh.updateWorldMatrix(true,false);
    const g=mesh.geometry.clone().applyMatrix4(mesh.matrixWorld).rotateX(turn*Math.PI/180);
    const pos=g.getAttribute('position'),uv=g.getAttribute('uv'),uv1=g.getAttribute('uv1');
    const skin=g.getAttribute('skinIndex'),influence=g.getAttribute('skinWeight');
    const indices=g.index?Array.from(g.index.array):Array.from({length:pos.count},(_,i)=>i);
    if(!indices.length||indices.length%3||indices.some(i=>i>=pos.count)||pos.count>500000)throw Error('indices');
    const vertices=Array.from({length:pos.count},(_,i)=>{
      const p=new Vector3().fromBufferAttribute(pos,i);all.expandByPoint(p);return p;
    });
    const map=mesh instanceof SkinnedMesh?mesh.skeleton.bones.map(b=>{
      for(let node:Bone|null=b;node;node=node.parent instanceof Bone?node.parent:null){
        const name=jointName(node.name);
        const joint=file.joints.findIndex(i=>i>=0&&jointName(file.bones[i].name)===name);
        if(joint>=0)return joint;
      }
      return -1;
    }):[];
    g.dispose();
    return {mesh,vertices,indices,skin,influence,map,uv,uv1};
  });
  const points=old.map(p=>p.vertex),center=bounds(points).getCenter(new Vector3()),pivot=all.getCenter(new Vector3());
  const ratio=span(points)/Math.max(.00001,...all.getSize(new Vector3()).toArray());
  if(weights&&extend) {
    const rotate=new Matrix4().makeRotationX(turn*Math.PI/180);
    const added=new Map<string,{id:number;parent:number;point:Vector3}>();
    const originalIndex=(name:string)=>original.bones.findIndex(b=>jointName(b.name)===jointName(name));
    for(const {mesh,map,skin,influence} of converted) {
      if(!(mesh instanceof SkinnedMesh)||!skin||!influence)continue;
      const bones=mesh.skeleton.bones;
      const resolved=new Map<Bone,number>();
      function include(bone:Bone):number {
        const known=resolved.get(bone)??originalIndex(bone.name);
        if(known>=0)return known;
        const parent=bone.parent instanceof Bone?include(bone.parent):-1;
        const point=bone.getWorldPosition(new Vector3()).applyMatrix4(rotate);
        if(fit)point.sub(pivot).multiplyScalar(ratio).add(center);
        const name=bone.name.replace(/[^a-zA-Z0-9_]/g,'_');
        const existing=added.get(name.toLowerCase());
        if(existing) {
          if(existing.parent!==parent||existing.point.distanceTo(point)>1e-4)throw Error('joint');
          return existing.id;
        }
        const offset=point.clone();
        if(parent>=0)offset.applyMatrix4(new Matrix4().fromArray(file.bones[parent].inverseBind));
        const id=file.bones.length;
        appendBone(file,name,parent,offset.toArray());
        resolved.set(bone,id);added.set(name.toLowerCase(),{id,parent,point});
        return id;
      }
      const used=new Set<number>();
      for(let i=0;i<skin.count;i++)for(let j=0;j<4;j++){
        if(influence.getComponent(i,j)>0)used.add(skin.getComponent(i,j));
      }
      for(const i of used) {
        if(!bones[i])throw Error('joint');
        const slot=file.joints.indexOf(include(bones[i]));
        if(slot>=0)map[i]=slot;
      }
    }
  }
  const groups:Face[][]=file.shapes.map(()=>[]);
  for(const [source,{mesh,vertices,indices}] of converted.entries()){
    if(fit)for(const v of vertices)v.sub(pivot).multiplyScalar(ratio).add(center);
    const key=canonical(mesh.name.split(' / ')[0]);
    const named=file.shapes.findIndex(s=>!!key&&canonical(s.name)===key);
    for(let j=0;j<indices.length;j+=3){
      const ids=indices.slice(j,j+3);
      const material=Array.isArray(mesh.material)?mesh.material[mesh.geometry.groups.find(g=>g.start<=j&&j<g.start+g.count)?.materialIndex??0]?.name:mesh.material.name;
      const middle=vertices[ids[0]].clone().add(vertices[ids[1]]).add(vertices[ids[2]]).divideScalar(3);
      const index=named>=0?named:nearest(lookup,middle.toArray()).shape;
      groups[index].push({source,indices:ids,material:material??''});
    }
  }
  // Native layouts require at least one part per shape. Repartition only between compatible shapes.
  for(const [i,faces] of groups.entries()){
    if(faces.length)continue;
    const target=file.shapes[i];
    const donor=groups.filter((g,n)=>g.length>1&&file.shapes[n].rigid===target.rigid&&
      file.shapes[n].slots.join()===target.slots.join()).sort((a,b)=>b.length-a.length)[0];
    if(!donor)throw Error('shape');
    faces.push(donor.pop()!);
  }
  let transferred=0,matched=0;
  for(const [i,shape] of file.shapes.entries()){
    const slots=new Map<string,number[]>(),mapped=new Map<string,number>();
    const local=tree(shape.vertices.map(vertex=>({vertex,shape:i})))!;
    const output:number[][]=[];
    for(const face of groups[i]){
      const material=shape.parts.find(p=>canonical(p.material)===canonical(face.material))?.material??shape.parts[0].material;
      if(!slots.has(material))slots.set(material,[]);
      const {vertices,uv,uv1,skin,influence,map}=converted[face.source];
      for(const n of face.indices){
        const key=face.source+'/'+n;
        if(!mapped.has(key)){
          const point=vertices[n].toArray(),v=[...nearest(local,point).vertex];
          vertices[n].toArray(v);
          if(uv){v[6]=uv.getX(n);v[7]=uv.getY(n);}
          if(uv1){v[16]=uv1.getX(n);v[17]=uv1.getY(n);}
          if(shape.slots.includes(8)){
            const fallback=v[8];
            let imported=false;
            if(weights&&skin&&influence&&map.length){
              const joints=Array.from({length:4},(_,k)=>map[skin.getComponent(n,k)]);
              const values=Array.from({length:4},(_,k)=>influence.getComponent(n,k));
              if(values.every((w,k)=>Number.isFinite(w)&&w>=0&&(!w||joints[k]>=0))&&values.some(w=>w>0)){
                v.splice(8,8,...joints.map(j=>Math.max(0,j??0)),...values);imported=true;
              }
            }
            if(imported)matched++;else transferred++;
            normalize(v,fallback);
          }
          mapped.set(key,output.push(v)-1);
        }
        slots.get(material)!.push(mapped.get(key)!);
      }
    }
    shape.vertices=output;shape.parts=[...slots].map(([material,indices])=>({material,indices}));
    recalculate(shape);
  }
  meshSchema.parse(file);
  if(diff(original,{...file,bones:original.bones,joints:original.joints})===null)throw Error('layout');
  return {matched,transferred,added:file.bones.length-original.bones.length};
}
