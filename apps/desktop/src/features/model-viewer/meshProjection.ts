/* SPDX-License-Identifier: GPL-3.0-only */
import { Box3, Mesh, Ray, Triangle, Vector3 } from 'three';
import { bounds, recalculate, span, xyz, type Part, type Shape } from './mesh';

type Face = { triangle: Triangle; center: Vector3 };
type Node = { box: Box3 } & ({ faces: Face[] } | { left: Node; right: Node });

// Build a small bounding volume hierarchy so projecting each destination
// vertex does not require visiting every triangle in an imported model.
function tree(faces: Face[]): Node {
  const box = new Box3();
  for (const {triangle:t} of faces) box.expandByPoint(t.a).expandByPoint(t.b).expandByPoint(t.c);
  if (faces.length <= 12) return { box, faces };
  const size = box.getSize(new Vector3());
  const axis = size.x >= size.y && size.x >= size.z ? 'x' : size.y >= size.z ? 'y' : 'z';
  faces.sort((a,b)=>a.center[axis]-b.center[axis]);
  const mid = faces.length >> 1;
  return { box, left: tree(faces.slice(0,mid)), right: tree(faces.slice(mid)) };
}

function project(s: Shape, part: Part, source: Mesh, fit: boolean, degrees: number, influence: number) {
  const g = source.geometry, positions = g.getAttribute('position');
  const count = g.index?.count ?? positions.count;
  if(!count || count%3 || count>1500000 || influence<=0 || influence>100) throw Error('size');
  const ids = [...new Set(part.indices)];
  const old = ids.map(i=>s.vertices[i]), target = bounds(old).getCenter(new Vector3());
  const axis = new Vector3(1,0,0), points = new Map<number,Vector3>(), box = new Box3();
  function point(i:number) {
    const id = g.index ? g.index.getX(i) : i;
    let v = points.get(id);
    if (!v) {
      v = new Vector3().fromBufferAttribute(positions,id).applyMatrix4(source.matrixWorld).applyAxisAngle(axis,degrees*Math.PI/180);
      if (!Number.isFinite(v.lengthSq())) throw Error('size');
      points.set(id,v);
      box.expandByPoint(v);
    }
    return v;
  }
  for(let i=0;i<count;i++) point(i);
  if (fit) {
    const center = box.getCenter(new Vector3()), size = box.getSize(new Vector3());
    const extent = Math.max(size.x,size.y,size.z);
    if (!extent) throw Error('size');
    const scale = span(old)/extent;
    for (const v of points.values()) v.sub(center).multiplyScalar(scale).add(target);
  }
  const faces:Face[]=[];
  for(let i=0;i<count;i+=3) {
    const triangle = new Triangle(point(i),point(i+1),point(i+2));
    if (triangle.getArea()>0) faces.push({triangle,center:triangle.getMidpoint(new Vector3())});
  }
  if(!faces.length)throw Error('size');
  const root = tree(faces);
  const best = new Vector3(), hit = new Vector3();
  let visits=0;
  const result = new Map<number, Vector3>();
  for(const id of ids) {
    const start = xyz(s.vertices[id]);
    let minimum=Infinity;
    function search(node:Node) {
      if(++visits>20000000) throw Error('size');
      if('faces' in node) {
        for(const face of node.faces) {
          face.triangle.closestPointToPoint(start,hit);
          const d = hit.distanceToSquared(start);
          if (d < minimum) { minimum=d; best.copy(hit); }
        }
        return;
      }
      const a = node.left.box.distanceToPoint(start)**2, b = node.right.box.distanceToPoint(start)**2;
      if (Math.min(a,b)<minimum) search(a<b?node.left:node.right);
      if (Math.max(a,b)<minimum) search(a<b?node.right:node.left);
    }
    search(root);
    if (!Number.isFinite(minimum))throw Error('size');
    if (minimum>1e-16) start.lerp(best,influence/100);
    result.set(id,start);
  }
  return result;
}

export function conform(s: Shape, part: Part, source: Mesh, fit: boolean, degrees: number, influence: number) {
  for (const [id, point] of project(s,part,source,fit,degrees,influence)) point.toArray(s.vertices[id]);
  recalculate(s);
}

// Project from one unchanged surface. Keep shared borders with skipped parts fixed
// and average the proposed positions where two fitted parts meet.
export function fitParts(s: Shape, sources: (Mesh | undefined)[], fit: boolean, degrees: number, influence: number) {
  if (!sources.some(Boolean)) return;
  const fixed = new Set<number>(), proposals = new Map<number, { point: Vector3; count: number }>();
  for (const [i,part] of s.parts.entries()) {
    const source = sources[i];
    if (!source) {
      for (const id of part.indices) fixed.add(id);
      continue;
    }
    for (const [id,point] of project(s,part,source,fit,degrees,influence)) {
      const entry = proposals.get(id);
      if (entry) {
        entry.point.add(point);
        entry.count++;
      } else proposals.set(id,{ point, count: 1 });
    }
  }
  for (const [id,{point,count}] of proposals) {
    if (!fixed.has(id)) point.divideScalar(count).toArray(s.vertices[id]);
  }
  recalculate(s);
}

// Return the fraction of the outward hemisphere that can see the background.
// Cosine-weighted, deterministic samples keep consecutive bakes reproducible.
export function visibility(shapes:Shape[]) {
  const faces:Face[]=[];
  for(const s of shapes){
    const points=s.vertices.map(v=>xyz(v));
    for(const part of s.parts){
      if(faces.length+part.indices.length/3>300000)throw Error('size');
      for(let i=0;i<part.indices.length;i+=3){
        const [a,b,c]=part.indices.slice(i,i+3).map(n=>points[n]);
        const triangle=new Triangle(a,b,c);
        if(triangle.getArea())faces.push({triangle,center:triangle.getMidpoint(new Vector3())});
      }
    }
  }
  if(!faces.length)throw Error('size');
  const root=tree(faces), ray=new Ray(), hit=new Vector3();
  const epsilon=root.box.getSize(hit).length()*1e-5;
  let visits=0;
  function blocked(node:Node):boolean{
    if(++visits>30000000)throw Error('size');
    if(!ray.intersectsBox(node.box))return false;
    if('faces' in node){
      for(const {triangle:t} of node.faces)if(ray.intersectTriangle(t.a,t.b,t.c,false,hit))return true;
      return false;
    }
    return blocked(node.left)||blocked(node.right);
  }
  return (point:Vector3,normal:Vector3)=>{
    const u=(Math.abs(normal.y)>.9?new Vector3(1,0,0):new Vector3(0,1,0)).cross(normal).normalize();
    const v=new Vector3().crossVectors(normal,u);
    ray.origin.copy(point).addScaledVector(normal,epsilon);
    let open=0;
    for(let j=0;j<16;j++){
      const t=j*2.39996323,r=Math.sqrt((j+.5)/16);
      ray.direction.copy(normal).multiplyScalar(Math.sqrt(1-r*r))
        .addScaledVector(u,r*Math.cos(t)).addScaledVector(v,r*Math.sin(t));
      if(!blocked(root))open++;
    }
    return open/16;
  };
}
