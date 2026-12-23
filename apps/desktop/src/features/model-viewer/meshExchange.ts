/* SPDX-License-Identifier: GPL-3.0-only */
import * as T from 'three';
import { bounds, geometry, label, meshSchema, normalize, recalculate, span, xyz, type MeshFile, type Part, type Shape } from './mesh';
import { jointName } from './motionRig';
import { evaluator, paths, type Rig, type Sheet } from './motion';
import type { ModelTexture } from './modelTextureBridge';

export function textureFor(textures: ModelTexture[], material: string) {
  const matches = textures.filter(t => t.materials.includes(material));
  return matches.find(t => /_(alb|col|albedo|diffuse)(?:\.|_)/i.test(t.id)) ?? matches[0];
}
export function pixels(width: number, height: number, data?: string) {
  const canvas = document.createElement('canvas');
  canvas.width = width; canvas.height = height;
  if (data) canvas.getContext('2d')!.putImageData(new ImageData(Uint8ClampedArray.from(atob(data), c => c.charCodeAt(0)), width, height), 0, 0);
  return canvas;
}
export function textureMap(canvas: HTMLCanvasElement) {
  const map = new T.CanvasTexture(canvas);
  map.colorSpace = T.SRGBColorSpace;
  map.flipY = true;
  map.wrapS = map.wrapT = T.RepeatWrapping;
  return map;
}

export function makeRig(file: MeshFile) {
  const group = new T.Group();
  const nodes = file.bones.map(b => {
    const o = new T.Bone();
    o.name = b.name;
    o.position.fromArray(b.translation); o.quaternion.fromArray(b.rotation); o.scale.fromArray(b.scale);
    return o;
  });
  nodes.forEach((o, i) => (nodes[file.bones[i].parent] ?? group).add(o));
  group.updateMatrixWorld();
  return { group, nodes, skeleton: new T.Skeleton(nodes) };
}
export function skin(file: MeshFile, s: Shape, g: T.BufferGeometry, mat: T.Material, skeleton: T.Skeleton) {
  if (!s.slots.includes(8) || !file.joints.length) return new T.Mesh(g, mat);
  const indices = s.vertices.flatMap(v => v.slice(8, 12).map(j => Math.max(0, file.joints[j] ?? 0)));
  g.setAttribute('skinIndex', new T.Uint16BufferAttribute(indices, 4));
  g.setAttribute('skinWeight', new T.Float32BufferAttribute(s.vertices.flatMap(v => v.slice(12, 16)), 4));
  const mesh = new T.SkinnedMesh(g, mat);
  mesh.normalizeSkinWeights(); mesh.bind(skeleton, new T.Matrix4());
  return mesh;
}
// A project supplies geometry and skin data only. The receiving model keeps its asset references.
export function sourceParts(file: MeshFile) {
  const { skeleton } = makeRig(file);
  return file.shapes.flatMap((s, i) => s.parts.map((p, j) => {
    const mesh = skin(file, s, geometry(s,p.indices), new T.MeshBasicMaterial({ name: p.material }), skeleton);
    mesh.name = label(s) + ' / ' + p.material + ' ' + (j+1);
    mesh.userData = { shape: i, part: j };
    return mesh;
  }));
}
export function matchParts(file: MeshFile, sources: T.Mesh[]) {
  const clean = (s: string) => s.replace(/^pm[0-9_]+/i,'').replace(/[^a-z0-9]/gi,'').toLowerCase();
  const matches = file.shapes.flatMap(s => s.parts.map(p => {
    const scores = sources.map((source,index) => {
      const { geometry: g, material: mat } = source;
      const material = (Array.isArray(mat)?mat:[mat]).some(m=>m.name && clean(m.name) === clean(p.material));
      const name = clean(label(s));
      const shape = name.length>1 && clean(source.name).startsWith(name);
      const count = p.indices.length === (g.index?.count ?? g.getAttribute('position').count);
      return { index, score: (material?4:0)+(shape?2:0)+(count?1:0) };
    }).sort((a,b)=>b.score-a.score);
    return scores[0]?.score >= 2 && scores[0]?.score !== scores[1]?.score ? scores[0].index : -1;
  }));
  return matches.map(i=>matches.indexOf(i)===matches.lastIndexOf(i)?i:-1);
}

// Joint slots remain stable when project bones are renamed, removed or appended.
// Bake bind-pose offsets into skinned vertices and fold helper weights onto the
// closest surviving parent so all original game clips still address their rig.
export function bakeRig(base: MeshFile, file: MeshFile) {
  if (base.id !== file.id || base.binding !== file.binding || base.shapes.length !== file.shapes.length)
    throw Error('joint');
  const source = makeRig(base), edited = makeRig(file);
  const remap = file.joints.map((node, slot) => {
    if (node < 0) return;
    let joint = slot;
    while (!(base.joints[joint] >= 0)) {
      const parent = file.bones[node].parent;
      if (parent < 0 || parent >= node) return;
      node = parent;
      joint = file.joints.indexOf(parent);
    }
    const matrix = edited.nodes[node].matrixWorld.clone().multiply(source.skeleton.boneInverses[base.joints[joint]]);
    return { joint, matrix };
  });
  for (const [i, shape] of file.shapes.entries()) {
    shape.rigid = base.shapes[i].rigid;
    if (!shape.slots.includes(8)) continue;
    for (const vertex of shape.vertices) {
      const position = new T.Vector3();
      let sum = 0, fallback = -1, rebound = false;
      for (let n = 0; n < 4; n++) {
        const weight = vertex[n + 12];
        if (!weight) continue;
        const link = remap[vertex[n + 8]];
        if (!link) throw Error('joint');
        fallback = link.joint;
        position.addScaledVector(xyz(vertex).applyMatrix4(link.matrix), weight);
        sum += weight;
        if (link.joint !== vertex[n + 8]) {
          vertex[n + 8] = link.joint;
          rebound = true;
        }
      }
      if (sum && position.divideScalar(sum).distanceToSquared(xyz(vertex)) > 1e-14) position.toArray(vertex);
      if (rebound) normalize(vertex, fallback);
    }
    recalculate(shape);
  }
  file.bones = structuredClone(base.bones);
  file.joints = [...base.joints];
}

export function bakePose(file: MeshFile, pose: Map<number,number>) {
  const { group, nodes, skeleton } = makeRig(file);
  for (const [bone,degrees] of pose) nodes[bone]?.rotateX(degrees*Math.PI/180);
  group.updateMatrixWorld(true);
  const matrices = nodes.map((bone,i)=>bone.matrixWorld.clone().multiply(skeleton.boneInverses[i]));
  for (const s of file.shapes) {
    if (!s.slots.includes(8)) continue;
    for (const v of s.vertices) {
      const point = new T.Vector3();
      let weight = 0;
      for (let n=0;n<4;n++) {
        const matrix = matrices[file.joints[v[8+n]]], influence=v[n+12];
        if (!matrix || !influence) continue;
        point.addScaledVector(xyz(v).applyMatrix4(matrix),influence);
        weight+=influence;
      }
      if (weight && point.divideScalar(weight).distanceToSquared(xyz(v))>1e-14) point.toArray(v);
    }
    recalculate(s);
  }
}

export type Animation = { rig: Rig; sheet: Sheet };
export async function exportMesh(file: MeshFile, format: string, images: Map<string, HTMLCanvasElement>, animation?: Animation, morph?: MeshFile) {
  const { group, nodes, skeleton } = makeRig(file);
  const animations: T.AnimationClip[] = [];
  if (animation) {
    const { rig, sheet } = animation, sample = evaluator(rig, sheet);
    const timing = sheet.timing ?? rig.clip;
    const animated = new Set(rig.clip.tracks.map(track => track.bone));
    for (const key of [...sheet.original ?? [], ...sheet.layers.filter(layer => !layer.muted).flatMap(layer => layer.keys)]) {
      const index = rig.bones.findIndex(b => b.name === key.bone);
      if (index >= 0) animated.add(index);
    }
    if (timing.frames * animated.size > 500000) throw Error('size');
    const frames = Array.from({ length: timing.frames }, (_, i) => i);
    const tracks = [...animated].flatMap(bone => paths.flatMap(path => {
      const target = nodes.find(n => n.name === rig.bones[bone].name);
      if (!target) return [];
      const name = path === 'translation' ? 'position' : path === 'rotation' ? 'quaternion' : 'scale';
      const Track = path === 'rotation' ? T.QuaternionKeyframeTrack : T.VectorKeyframeTrack;
      return [new Track(target.uuid + '.' + name, frames.map(i => i / timing.rate),
          frames.flatMap(f => sample(bone, path, f * (rig.clip.frames - 1) / Math.max(1, timing.frames - 1))))];
    }));
    if (tracks.length) animations.push(new T.AnimationClip(rig.clip.id, -1, tracks));
  }
  for (const [i, s] of file.shapes.entries()) for (const [j,p] of s.parts.entries()) {
    const g = geometry(s, p.indices);
    const target = morph?.shapes[i];
    if ((format==='glb' || format==='gltf') && target && target.vertices.length === s.vertices.length) {
      const attr = new T.Float32BufferAttribute(target.vertices.flatMap(v=>v.slice(0,3)),3);
      attr.name = 'Expression';
      g.morphAttributes.position = [attr];
    }
    if (s.slots.includes(16)) g.setAttribute('uv1', new T.Float32BufferAttribute(s.vertices.flatMap(v => v.slice(16, 18)), 2));
    if (format === 'glb' || format === 'gltf') {
      for (const key of ['uv','uv1']) {
        const uv = g.getAttribute(key);
        if (uv) for (let n=0; n<uv.count; n++) uv.setY(n,1-uv.getY(n));
      }
    }
    const canvas = images.get(p.material);
    const mat = new T.MeshStandardMaterial({ name: p.material, map: canvas ? textureMap(canvas) : null, side: T.DoubleSide });
    if (mat.map) mat.map.flipY = false;
    const mesh = skin(file, s, g, mat, skeleton);
    mesh.name = label(s) + '_' + j; mesh.userData = { shape: i, part: j };
    (nodes[s.rigid] ?? group).add(mesh);
  }
  group.updateMatrixWorld(true);
  if (format === 'obj') {
    const { OBJExporter } = await import('three/examples/jsm/exporters/OBJExporter.js');
    return new Blob([new OBJExporter().parse(group)]);
  }
  if (format === 'dae') return collada(file);
  if (format === 'fbx' && animation) return (await import('./motionFbx')).exportFbx(animation.rig, animation.sheet, file);
  const { GLTFExporter } = await import('three/examples/jsm/exporters/GLTFExporter.js');
  const result = await new GLTFExporter().parseAsync(group, { binary: format === 'glb', animations });
  return new Blob([result instanceof ArrayBuffer ? result : JSON.stringify(result)]);
}

function collada(file: MeshFile) {
  const nodes: string[] = [];
  const shapes = file.shapes.flatMap((s,i) => s.parts.map((p,j) => {
    const id = 'part_' + i + '_' + j;
    nodes.push(`<node id="${id}_node"><instance_geometry url="#${id}"/></node>`);
    function source(key: string, start: number, names: string) {
      const src = id + key;
      const data = s.vertices.flatMap(v => v.slice(start,start+names.length));
      return `<source id="${src}"><float_array id="${src}_a" count="${data.length}">${data.join(' ')}</float_array>
      <technique_common><accessor source="#${src}_a" count="${s.vertices.length}" stride="${names.length}">${[...names].map(n => `<param name="${n}" type="float"/>`).join('')}</accessor></technique_common></source>`;
    }
    return `<geometry id="${id}"><mesh>${source('p',0,'XYZ')}${source('n',3,'XYZ')}${source('uv',6,'ST')}
      <vertices id="${id}v"><input semantic="POSITION" source="#${id}p"/></vertices>
      <triangles count="${p.indices.length/3}"><input semantic="VERTEX" source="#${id}v" offset="0"/><input semantic="NORMAL" source="#${id}n" offset="0"/><input semantic="TEXCOORD" source="#${id}uv" offset="0" set="0"/><p>${p.indices.join(' ')}</p></triangles></mesh></geometry>`;
  }));
  return new Blob([`<COLLADA xmlns="http://www.collada.org/2005/11/COLLADASchema" version="1.4.1"><asset><created>2000-01-01T00:00:00Z</created><modified>2000-01-01T00:00:00Z</modified><up_axis>Y_UP</up_axis></asset><library_geometries>${shapes.join('')}</library_geometries><library_visual_scenes><visual_scene id="Scene">${nodes.join('')}</visual_scene></library_visual_scenes><scene><instance_visual_scene url="#Scene"/></scene></COLLADA>`]);
}

export async function importMesh(file: File) {
  if (file.size > 64000000) throw Error('size');
  const manager = new T.LoadingManager();
  manager.setURLModifier(url => { if (!/^(data:|blob:)/i.test(url)) throw Error('external'); return url; });
  let root: T.Object3D;
  if (/\.obj$/i.test(file.name)) {
    const { OBJLoader } = await import('three/examples/jsm/loaders/OBJLoader.js');
    root = new OBJLoader(manager).parse(await file.text());
  } else if (/\.dae$/i.test(file.name)) {
    const { ColladaLoader } = await import('three/examples/jsm/loaders/ColladaLoader.js');
    root = new ColladaLoader(manager).parse(await file.text(), '').scene;
  } else if (/\.fbx$/i.test(file.name)) {
    const { FBXLoader } = await import('three/examples/jsm/loaders/FBXLoader.js');
    root = new FBXLoader(manager).parse(await file.arrayBuffer(), '');
  } else {
    const { GLTFLoader } = await import('three/examples/jsm/loaders/GLTFLoader.js');
    root = (await new GLTFLoader(manager).parseAsync(await file.arrayBuffer(), '')).scene;
  }
  root.updateMatrixWorld(true);
  const meshes: T.Mesh[] = [];
  let total = 0;
  root.traverse(o => {
    if (!(o instanceof T.Mesh)) return;
    total += o.geometry.getAttribute('position').count;
    if (total > 500000 || meshes.length >= 256) throw Error('size');
    if (/\.gl(b|tf)$/i.test(file.name)) {
      o.geometry = o.geometry.clone();
      for (const channel of ['uv','uv1']) {
        const uv = o.geometry.getAttribute(channel);
        if (uv) for (let i=0; i<uv.count; i++) uv.setY(i,1-uv.getY(i));
      }
    }
    meshes.push(o);
  });
  if (!meshes.length) throw Error('empty');
  return meshes;
}

// Use matching indices where possible. Triangle corner correspondence also handles split OBJ vertices.
export function replacePart(file: MeshFile, shape: Shape, part: Part, mesh: T.Mesh, fit: boolean, angle: number, weights: boolean) {
  const g = mesh.geometry.clone().applyMatrix4(mesh.matrixWorld).rotateX(angle * Math.PI / 180);
  const pos = g.getAttribute('position'), uv = g.getAttribute('uv');
  const uv1 = g.getAttribute('uv1');
  const indices = g.index ? Array.from(g.index.array) : Array.from({length:pos.count}, (_, i) => i);
  if (!indices.length || indices.length % 3 || indices.some(i => i >= pos.count)) throw Error('indices');
  const points = Array.from({length:pos.count}, (_,i) => new T.Vector3().fromBufferAttribute(pos,i).toArray());
  const old = [...new Set(part.indices)].map(i => shape.vertices[i]);
  const pivot = bounds(indices.map(i => points[i])).getCenter(new T.Vector3());
  const center = bounds(old).getCenter(new T.Vector3());
  const ratio = span(old) / span(indices.map(i => points[i]));
  const native = part.indices.length === indices.length;
  const mapped = new Map<number, number>(), applied = new Map<number, number[]>();
  const joints = mesh instanceof T.SkinnedMesh ? mesh.skeleton.bones.map(b =>
    file.joints.findIndex(n => n >= 0 && jointName(file.bones[n].name) === jointName(b.name))) : [];
  const out = indices.map((n, i) => {
    const p = xyz(points[n]);
    if (fit) p.sub(pivot).multiplyScalar(ratio).add(center);
    const index = native ? part.indices[i] : mapped.get(n) ?? shape.vertices.length;
    const v = [...(shape.vertices[index] ?? old[0])];
    p.toArray(v);
    if (uv) { v[6] = uv.getX(n); v[7] = uv.getY(n); }
    if (uv1 && shape.slots.includes(16)) { v[16] = uv1.getX(n); v[17] = uv1.getY(n); }
    if (weights && joints.length && shape.slots.includes(8)) {
      for (let k = 0; k < 4; k++) {
        const j = joints[g.getAttribute('skinIndex').getComponent(n,k)], w = g.getAttribute('skinWeight').getComponent(n,k);
        if (w && !(j >= 0)) throw Error('joint');
        v[8+k] = w ? j : 0; v[12+k] = w;
      }
      normalize(v, 0);
    }
    const existing = applied.get(index);
    if (existing && v.some((x,k) => Math.abs(x-existing[k]) > .00001)) throw Error('seam');
    applied.set(index, v); mapped.set(n,index);
    shape.vertices[index] = v;
    return index;
  });
  part.indices = out;
  recalculate(shape);
  meshSchema.parse(file);
  g.dispose();
}

// Transfer only compatible local transforms. Native slot numbers and inverse binds belong to the target.
export function transferRestPose(file:MeshFile, donor:MeshFile) {
  const source=new Map(donor.bones.map(b=>[jointName(b.name),b]));
  if(source.size!==donor.bones.length)throw Error('ambiguous');
  let matches=0;
  for(const b of file.bones){
    const from=source.get(jointName(b.name));
    if(!from || jointName(donor.bones[from.parent]?.name??'')!==jointName(file.bones[b.parent]?.name??''))continue;
    if(from.scale.some(x=>Math.abs(x)<1e-8)||Math.abs(new T.Quaternion().fromArray(from.rotation).length()-1)>.01)throw Error('transform');
    b.rotation=[...from.rotation];
    b.translation=[...from.translation];
    b.scale=[...from.scale];
    matches++;
  }
  if(!matches)throw Error('joint');
  return matches;
}
