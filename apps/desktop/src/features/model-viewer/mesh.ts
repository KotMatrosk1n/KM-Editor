/* SPDX-License-Identifier: GPL-3.0-only */
import { Box3, BufferGeometry, Float32BufferAttribute, Vector3 } from 'three';
import { z } from 'zod';
import { textureRuleSchema, type AssetChange, type TextureChange } from './modelTextureBridge';
import { readOps, type Operation } from './resourceEdits';
import { invoke } from '@tauri-apps/api/core';
import { kmCommandNames, type ProjectPaths } from '../../bridge/contracts';
import { sendProjectBridgeRequest } from '../../bridge/projectBridgeRequest';

const index = z.number().int().nonnegative();
const row = z.array(z.number().finite().min(-1000000).max(1000000));
export const meshSchema = z.object({
  id: z.string(), sourceHash: z.string(), binding: z.string(),
  availableMaterials: z.array(z.string()).optional(),
  descriptor: z.object({ id:z.string(), sourceHash:z.string() }).nullish(),
  joints: z.array(z.number().int()).max(512),
  bones: z.array(z.object({ name: z.string(), parent: z.number().int(), translation: row.length(3),
    scale: row.length(3), rotation: row.length(4), inverseBind: row.length(16) })).max(512),
  shapes: z.array(z.object({
    name: z.string(), rigid: z.number().int(), slots: z.array(index), vertices: z.array(row.length(21)).min(1).max(500000),
    parts: z.array(z.object({ material: z.string(), indices: z.array(index).min(3).max(3000000) })).min(1).max(128)
  })).min(1).max(256)
}).superRefine((m, ctx) => {
  if (m.bones.some((b, i) => b.parent < -1 || b.parent >= i) || m.joints.some(j => j < -1 || j >= m.bones.length)
    || m.shapes.some(s => s.parts.some(p => p.indices.length % 3 || p.indices.some(n => n >= s.vertices.length))))
    ctx.addIssue({ code: 'custom', message: 'mesh' });
});
export type MeshFile = z.infer<typeof meshSchema>;
export type Shape = MeshFile['shapes'][number];
export type Part = Shape['parts'][number];
export const xyz = (v: number[], offset = 0) => new Vector3().fromArray(v, offset);
export const bounds = (vs: number[][]) => new Box3().setFromPoints(vs.map(v => xyz(v)));
export const span = (vs: number[][]) => Math.max(0.00001, ...bounds(vs).getSize(new Vector3()).toArray());
export const label = (s: Shape) => s.name.replace(/^pm\d+_\d+_\d+_/i, '').replace(/_mesh_shape$/, '') || s.parts[0]?.material;
export const loadMesh = (paths: ProjectPaths, id: string) => sendProjectBridgeRequest(
  requestJson => invoke<string>('project_bridge', { requestJson }), kmCommandNames.modelProperties,
  { paths, id, geometry: true }, z.object({ files: z.array(meshSchema).min(1) }));

// A checked package can append joints to the native rig. Geometry edits still
// refer to the original joint table until the structure changes are applied.
export function originalBinding(file:MeshFile,added:Operation[]):MeshFile {
  if(!added.length)return file;
  const count=file.bones.length-added.length;
  if(count<0 || added.some((op,i)=>{
    const b=file.bones[count+i];
    return b.name!==op.name || b.parent!==op.index || op.offset?.length!==3 ||
      b.translation.some((x,j)=>Math.abs(x-op.offset![j])>Math.max(1,Math.abs(x))*1e-6) ||
      !file.joints.includes(count+i);
  }))throw Error('joint');
  // Separate skeletons can use reserved slots. Packed models append to the compact skin table.
  const joints=file.joints.map(n=>n>=count?-1:n);
  joints.length-=added.length;
  return {...file,bones:file.bones.slice(0,count),joints};
}

export async function readNative(paths: ProjectPaths, id: string, base: MeshFile, file: File,
  receive?:(assets:AssetChange[],textures:TextureChange[])=>void, verify?:(files:MeshFile[])=>void, skeleton?:string) {
  if (file.size > 64 * 1024 * 1024) throw Error('size');
  const upload = await new Promise<string>((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result).split(',')[1]);
    reader.onerror = reject;
    reader.readAsDataURL(file);
  });
  const result = await sendProjectBridgeRequest(requestJson => invoke<string>('project_bridge', { requestJson }),
    kmCommandNames.modelProperties, { paths, id, texture: skeleton??base.id, geometry: true, bundle: /[.]zip$/i.test(file.name), import: upload },
    z.union([z.object({ files:z.array(meshSchema) }),z.object({mesh:z.object({files:z.array(meshSchema)}),
      package:z.object({assets:z.array(z.object({asset:z.string(),sourceHash:z.string(),structure:z.string().nullish(),motion:z.string().nullish(),geometry:z.string().nullish(),
        changes:z.array(z.object({key:z.string(),values:z.array(z.number()),text:z.string().nullish()}))})),
        textures:z.array(z.object({texture:z.string(),sourceHash:z.string(),changes:z.array(textureRuleSchema)}))})})]));
  const files = 'mesh' in result ? result.mesh.files.map(file=>{
    const added=result.package.assets.filter(a=>a.asset===file.id||a.asset.endsWith('.trskl'))
      .flatMap(a=>readOps({structure:a.structure??undefined}))
      .filter(op=>op.kind==='joint');
    return originalBinding(file,added);
  }) : result.files;
  verify?.(files);
  const imported = files.find(r => r.id === base.id);
  if(skeleton && imported && imported.bones.length) return imported;
  if (!imported || diff(base, imported) === null) throw Error('layout');
  if ('package' in result) receive?.(result.package.assets.map(a=>({...a,structure:a.structure??undefined,motion:a.motion??undefined,geometry:a.geometry??undefined})),result.package.textures);
  if ('package' in result && receive) {
    const native = result.mesh.files.find(f=>f.id===base.id);
    if(native && native.bones.length>base.bones.length) return native;
  }
  return { ...base, shapes: imported.shapes };
}

export async function writeNative(paths: ProjectPaths, id: string, texture: string, bundle: boolean,
  assetChanges: import('./modelTextureBridge').AssetChange[], textureChanges: import('./modelTextureBridge').TextureChange[]) {
  const result = await sendProjectBridgeRequest(requestJson => invoke<string>('project_bridge', { requestJson }),
    kmCommandNames.modelProperties, { paths, id, texture, geometry: true, bundle, assetChanges, textureChanges },
    z.object({ bytes: z.string() }));
  const bytes = atob(result.bytes);
  const buffer = new Uint8Array(bytes.length);
  for (let i = 0; i < bytes.length; i++) buffer[i] = bytes.charCodeAt(i);
  return new Blob([buffer], { type: bundle ? 'application/zip' : 'application/octet-stream' });
}

export function geometry(s: Shape, indices: number[], slot = 6) {
  const g = new BufferGeometry();
  for (const [name, start, count] of [['position', 0, 3], ['normal', 3, 3], ['uv', slot, 2]] as const)
    g.setAttribute(name, new Float32BufferAttribute(s.vertices.flatMap(v => v.slice(start, start + count)), count));
  g.setIndex(indices);
  return g;
}

export function recalculate(s: Shape) {
  const g = geometry(s, s.parts.flatMap(p => p.indices));
  g.computeVertexNormals();
  if (s.slots.includes(18)) g.computeTangents();
  for (const [i, v] of s.vertices.entries()) for (const [name, at] of [['normal', 3], ['tangent', 18]] as const) {
    const a = g.getAttribute(name);
    if (!a || !s.slots.includes(at)) continue;
    const normal = new Vector3().fromBufferAttribute(a, i);
    if (normal.lengthSq() > 0) normal.normalize().toArray(v, at);
  }
  g.dispose();
}

export function diff(base: MeshFile, file: MeshFile) {
  if (base.shapes.length !== file.shapes.length || JSON.stringify(base.bones) !== JSON.stringify(file.bones)
    || JSON.stringify(base.joints) !== JSON.stringify(file.joints)) return null;
  const edits: number[][] = [];
  const topology: ({ sources:number[]; parts:number[][]; materials?:string[] } | null)[] = [];
  for (const [i, s] of file.shapes.entries()) {
    const old = base.shapes[i];
    if (s.name !== old.name || s.rigid !== old.rigid || !s.parts.length || s.parts.length>128) return null;
    const materials=old.parts.length!==s.parts.length || s.parts.some((p,j)=>p.material!==old.parts[j].material)
      ? s.parts.map(p=>p.material) : undefined;
    if(materials?.some(name=>!base.availableMaterials?.includes(name)&&!base.shapes.some(a=>a.parts.some(p=>p.material===name))))return null;
    const parts=s.parts.map(p=>p.indices);
    const changed=!!materials || old.vertices.length!==s.vertices.length || parts.some((a,j)=>a.length!==old.parts[j].indices.length
      || a.some((v,k)=>v!==old.parts[j].indices[k]));
    // Match compacted and split vertices by position and UV before applying channel edits.
    const key=(a:number[])=>[a[0],a[1],a[2],a[6],a[7]].join('/');
    const lookup=changed?new Map(old.vertices.map((v,j)=>[key(v),j])):undefined;
    const sources=lookup?s.vertices.map((v,j)=>old.vertices[j]&&key(old.vertices[j])===key(v)?j:
      lookup.get(key(v))??Math.min(j,old.vertices.length-1)):undefined;
    topology.push(sources?{sources,parts,materials}:null);
    for (const [n, v] of s.vertices.entries()) for (const slot of old.slots) {
      if (slot === 12) continue;
      const values = v.slice(slot, slot + (slot === 8 ? 8 : slot === 6 || slot === 16 ? 2 : 3));
      if (!values.some((value, c) => value !== old.vertices[sources?.[n]??n][slot + c])) continue;
      if(slot===8){
        const sum=values.slice(4).reduce((a,b)=>a+b,0);
        if(Math.abs(sum-1)>.02)return null;
        for(let k=0;k<4;k++){
          if(!values[k+4])values[k]=0;
          values[k+4]/=sum;
        }
      }
      edits.push([i, n, slot, ...values]);
    }
  }
  return JSON.stringify({ binding: base.binding, edits, topology: topology.some(Boolean)?topology:undefined });
}

export function verifyMesh(base:MeshFile, intended:MeshFile, reopened:MeshFile) {
  if(diff(base,reopened)===null)throw Error('skeleton');
  const planned=diff(base,intended);
  if(!planned)throw Error('layout');
  const expected=resume(base,planned);
  for(const [i,shape] of expected.shapes.entries()){
    const actual=reopened.shapes[i];
    if(!actual || actual.vertices.length!==shape.vertices.length || actual.parts.length!==shape.parts.length ||
      shape.parts.some((p,j)=>p.material!==actual.parts[j].material || p.indices.length!==actual.parts[j].indices.length ||
        p.indices.some((n,k)=>n!==actual.parts[j].indices[k])))throw Error('indices');
    for(const [n,v] of shape.vertices.entries())for(const slot of shape.slots){
      const size=slot===8||slot===12?4:slot===6||slot===16?2:3;
      for(let j=slot;j<slot+size;j++){
        const tolerance=slot===8?0:slot===12?1/255:Math.max(1e-6,Math.abs(v[j])*.0006);
        if(Math.abs(actual.vertices[n][j]-v[j])>tolerance)throw Error('channel');
      }
    }
  }
}

export function meshChanges(base:MeshFile, geometry:string, previous:import('./modelTextureBridge').AssetChange[]) {
  const result:import('./modelTextureBridge').AssetChange[]=[{asset:base.id,sourceHash:base.sourceHash,geometry,structure:previous.find(a=>a.asset===base.id)?.structure,changes:previous.find(a=>a.asset===base.id)?.changes??[]}];
  const d=base.descriptor;
  if(d) {
    const patch=JSON.parse(geometry);
    if(patch.topology || previous.some(c=>c.asset===d.id&&c.geometry))
      result.push({asset:d.id,sourceHash:d.sourceHash,geometry:JSON.stringify({...patch,buffer:base.id}),changes:[]});
  }
  return result;
}
export function resume(base: MeshFile, json?: string) {
  if (!json) return base;
  const patch = JSON.parse(json);
  if (patch.binding !== base.binding) throw Error('binding');
  const file = structuredClone(base);
  for (const [i, row] of (patch.topology??[]).entries()) {
    if(!row)continue;
    const s=file.shapes[i];
    if(row.materials)s.parts=row.materials.map((material:string)=>({material,indices:[]}));
    if(row.sources.length>500000||row.parts.length!==s.parts.length)throw Error('size');
    s.vertices=row.sources.map((n:number)=>[...s.vertices[n]]);
    s.parts.forEach((p,j)=>p.indices=row.parts[j]);
  }
  for (const [i, n, slot, ...v] of patch.edits) file.shapes[i].vertices[n].splice(slot, v.length, ...v);
  return meshSchema.parse(file);
}
export function normalize(v: number[], fallback: number, joint?: number, amount = 1) {
  const map = new Map<number, number>();
  for (let i = 0; i < 4; i++) if (v[12 + i] > 0 && v[8 + i] !== joint)
    map.set(v[8 + i], (map.get(v[8 + i]) ?? 0) + v[12 + i]);
  const sorted = [...map].sort((a, b) => b[1] - a[1]).slice(0, joint === undefined ? 4 : 3);
  const total = sorted.reduce((sum, pair) => sum + pair[1], 0);
  if (joint === undefined) amount = 0;
  else if (!total) amount = 1;
  v.fill(0, 8, 16);
  sorted.forEach(([key, value], i) => { v[8 + i] = key; v[12 + i] = value / total * (1 - amount); });
  if (joint !== undefined) { v[8 + sorted.length] = joint; v[12 + sorted.length] = amount; }
  else if (!total) { v[8] = fallback; v[12] = 1; }
}
export function islands(part: Part) {
  const roots = new Map<number, number>();
  function root(i: number) {
    let r = i;
    while (roots.has(r) && roots.get(r) !== r) r = roots.get(r)!;
    roots.set(i, r);
    return r;
  }
  const ids = part.indices;
  for (let n = 0; n < ids.length; n += 3) {
    const a = root(ids[n]);
    roots.set(root(ids[n + 1]), a); roots.set(root(ids[n + 2]), a);
  }
  const result = new Map<number, number[]>();
  for (const i of roots.keys()) {
    const k = root(i);
    if (!result.has(k)) result.set(k, []);
    result.get(k)!.push(i);
  }
  return [...result.values()];
}
export function unwrap(s: Shape, part: Part, slot: number, pack: boolean) {
  const groups = islands(part), cols = Math.ceil(Math.sqrt(groups.length));
  groups.forEach((group, index) => {
    const coords = group.map(i => pack ? new Vector3(s.vertices[i][slot], s.vertices[i][slot + 1], 0) : xyz(s.vertices[i]));
    const box = new Box3().setFromPoints(coords), size = box.getSize(new Vector3()).toArray();
    const [u, v] = pack ? [0, 1] : [0, 1, 2].sort((a, b) => size[b] - size[a]);
    const scale = .94 / Math.max(size[u], size[v], 1e-8);
    coords.forEach((point, n) => {
      const p = point.sub(box.min).toArray(), vertex = s.vertices[group[n]];
      vertex[slot] = (index % cols + .03 + p[u] * scale) / cols;
      vertex[slot + 1] = (Math.floor(index / cols) + .03 + p[v] * scale) / cols;
    });
  });
}

export function transform(s: Shape, selection: number[], slot: number, tool: string, axis: number, amount: number, radius: number) {
  if (!selection.length) return;
  const selected = new Set(selection);
  const point = (v: number[]) => slot ? new Vector3(v[slot], v[slot + 1], 0) : xyz(v);
  const points = selection.map(i => point(s.vertices[i]));
  const pivot = new Box3().setFromPoints(points).getCenter(new Vector3());
  const direction = new Vector3().setComponent(slot && tool === 'rotate' ? 2 : axis, 1);
  for (const [i, v] of s.vertices.entries()) {
    if (!selected.has(i) && !radius) continue;
    const p = point(v);
    const weight = selected.has(i) ? 1 : Math.max(0, 1 - points.reduce((d, o) => Math.min(d, p.distanceTo(o)), Infinity) / radius) ** 2;
    if (!weight) continue;
    const q = p.clone().sub(pivot);
    if (tool === 'rotate') q.applyAxisAngle(direction, amount * Math.PI / 180);
    else if (tool === 'scale') q.multiplyScalar(amount);
    else if (tool === 'mirror') q.setComponent(axis, -q.getComponent(axis));
    else q.addScaledVector(direction, amount);
    const out = p.lerp(q.add(pivot), weight);
    if (slot) { v[slot] = out.x; v[slot + 1] = out.y; } else out.toArray(v);
  }
  recalculate(s);
}

export function topology(s: Shape, part: Part, selected: number[], tool: string, distance: number) {
  const chosen = new Set(selected), ids: number[] = [], copies = new Map<number, number>();
  const edges = new Map<string, number[]>(), mids = new Map<string, number>();
  const copy = (a: number) => {
    if (!copies.has(a)) {
      const v = [...s.vertices[a]];
      if (tool === 'extrude') xyz(v).addScaledVector(xyz(v, 3), distance).toArray(v);
      copies.set(a, s.vertices.push(v) - 1);
    }
    return copies.get(a)!;
  };
  const key = (a: number, b: number) => [Math.min(a, b), Math.max(a, b)].join('/');
  const mid = (a: number, b: number) => {
    const id = key(a, b);
    if (!mids.has(id)) {
      const v = s.vertices[a].map((x, i) => i >= 8 && i <= 15 ? x : (x + s.vertices[b][i]) / 2);
      mids.set(id, s.vertices.push(v) - 1);
    }
    return mids.get(id)!;
  };
  const collapses = new Map<number, number>();
  if (tool === 'reduce') {
    // Collapse the shortest nonadjacent edges. Keep the surviving endpoint's UVs and skin.
    const candidates: { a: number; b: number; length: number }[] = [];
    for (let i = 0; i < part.indices.length; i += 3) for (let j = 0; j < 3; j++) {
      const a = part.indices[i+j], b = part.indices[i+(j+1)%3];
      if (a !== b && chosen.has(a) && chosen.has(b) && !edges.has(key(a,b))) {
        edges.set(key(a,b), [a,b]);
        candidates.push({a,b,length: xyz(s.vertices[a]).distanceToSquared(xyz(s.vertices[b]))});
      }
    }
    const used = new Set<number>();
    for (const {a,b} of candidates.sort((x,y) => x.length-y.length)) {
      if (used.has(a) || used.has(b)) continue;
      used.add(a); used.add(b);
      collapses.set(b,a);
      if (collapses.size >= Math.ceil(chosen.size / 5)) break;
    }
    edges.clear();
    if (!collapses.size) throw Error('selection');
  }
  const separated: number[] = [];
  for (let i = 0; i < part.indices.length; i += 3) {
    const face = part.indices.slice(i, i + 3);
    if (tool === 'merge' || tool === 'reduce') {
      const merged = face.map(n => tool === 'reduce' ? collapses.get(n) ?? n : chosen.has(n) ? selected[0] : n);
      if (new Set(merged).size === 3) ids.push(...merged);
    } else if (!face.every(n => chosen.has(n))) ids.push(...face);
    else if (tool === 'delete') continue;
    else if (tool === 'subdivide') {
      const [a,b,c] = face, d = mid(a,b), e = mid(b,c), f = mid(c,a);
      ids.push(a,d,f,d,b,e,f,e,c,d,e,f);
    } else {
      (tool === 'separate' ? separated : ids).push(...face.map(copy));
      if (tool === 'extrude') face.forEach((a, n) => {
        const b = face[(n + 1) % 3], k = key(a,b);
        if (edges.has(k)) edges.delete(k); else edges.set(k, [a,b]);
      });
    }
    if (s.vertices.length > 500000) throw Error('size');
  }
  for (const [a,b] of edges.values()) ids.push(a,b,copy(b),a,copy(b),copy(a));
  if (!ids.length) throw Error('empty');
  if (separated.length) s.parts.push({ material: part.material, indices: separated });
  part.indices = ids;
  if (['delete','reduce','merge'].includes(tool)) compact(s);
  recalculate(s);
}
export function compact(s: Shape) {
  const used = new Set(s.parts.flatMap(p=>p.indices));
  const remap = new Map(Array.from(used).sort((a,b)=>a-b).map((v,i)=>[v,i]));
  s.vertices = Array.from(remap.keys(),i=>s.vertices[i]);
  for(const p of s.parts)p.indices=p.indices.map(i=>remap.get(i)!);
}
export function issues(file: MeshFile, original?: MeshFile) {
  const result: { shape: number; kind: string; ids: number[] }[] = [];
  for (const [shape, s] of file.shapes.entries()) {
    const check = (kind: string, test: (v: number[]) => boolean) => {
      const ids = s.vertices.flatMap((v, i) => test(v) ? [i] : []);
      if (ids.length) result.push({ shape, kind, ids });
    };
    if (s.slots.includes(8)) {
      check('weights', v => Math.abs(v[12] + v[13] + v[14] + v[15] - 1) > .01);
      check('joints', v => v.slice(8,12).some((j,i) => v[12+i] > 0 && !(file.joints[j] >= 0)));
    }
    if (s.slots.includes(3)) check('normals', v => Math.abs(xyz(v,3).length() - 1) > .02);
    const flat = new Set<number>(), collapsed = new Set<number>();
    const turned = new Set<number>(), before = original?.shapes[shape];
    for (const [j,p] of s.parts.entries()) for (let i = 0; i < p.indices.length; i += 3) {
      const tri = p.indices.slice(i, i+3), [a,b,c] = tri.map(n => s.vertices[n]);
      const face = xyz(b).sub(xyz(a)).cross(xyz(c).sub(xyz(a)));
      if (face.lengthSq() < 1e-20) tri.forEach(n => flat.add(n));
      else if (before && tri.every((n,k) => before.parts[j]?.indices[i+k] === n)) {
        const [x,y,z] = tri.map(n => before.vertices[n]);
        if (face.dot(xyz(y).sub(xyz(x)).cross(xyz(z).sub(xyz(x)))) < 0) tri.forEach(n => turned.add(n));
      }
      if (s.slots.includes(6) && Math.abs((b[6]-a[6])*(c[7]-a[7])-(c[6]-a[6])*(b[7]-a[7])) < 1e-10)
        tri.forEach(n => collapsed.add(n));
    }
    if (turned.size) result.push({ shape, kind: 'turned', ids: [...turned] });
    if (flat.size) result.push({ shape, kind: 'degenerate', ids: [...flat] });
    if (collapsed.size) result.push({ shape, kind: 'collapsed', ids: [...collapsed] });
  }
  return result;
}
