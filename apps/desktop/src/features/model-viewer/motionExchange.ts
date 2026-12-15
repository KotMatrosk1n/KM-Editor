/* SPDX-License-Identifier: GPL-3.0-only */
import { AnimationClip, AnimationMixer, Bone, Group, LoadingManager, LoopOnce, NumberKeyframeTrack,
  Object3D, Quaternion, QuaternionKeyframeTrack, VectorKeyframeTrack } from 'three';
import { degrees, evaluator, paths, rigSchema, type Rig, type Sheet } from './motion';

const fields = { rotation: 'quaternion', translation: 'position', scale: 'scale' };

export async function exportExchange(rig: Rig, sheet: Sheet, format: 'glb' | 'gltf' | 'bvh' | 'fbx') {
  const at = evaluator(rig, sheet);
  const { clip } = rig;
  if (rig.bones.length * clip.frames > 500000) throw new Error('size');
  if (format === 'fbx') return (await import('./motionFbx')).exportFbx(rig, sheet);
  const frames = Array.from({ length: clip.frames }, (_, i) => i);
  if (format === 'bvh') {
    const lines = ['HIERARCHY'], order: number[] = [];
    const visit = (i: number, space: string) => {
      const b = rig.bones[i];
      order.push(i);
      lines.push(space + (b.parent < 0 ? 'ROOT ' : 'JOINT ') + b.name.replace(/\s/g, '_'), space + '{',
        space + '  OFFSET ' + b.translation.join(' '), space + '  CHANNELS 6 Xposition Yposition Zposition Xrotation Yrotation Zrotation');
      const children = rig.bones.flatMap((child, n) => child.parent === i ? [n] : []);
      for (const child of children) visit(child, space + '  ');
      if (!children.length) lines.push(space + '  End Site', space + '  {', space + '    OFFSET 0 0 0', space + '  }');
      lines.push(space + '}');
    };
    const root = rig.bones.findIndex(b => b.parent < 0);
    visit(root, '');
    if (order.length !== rig.bones.length) throw new Error('hierarchy');
    lines.push('MOTION', 'Frames: ' + clip.frames, 'Frame Time: ' + (1 / clip.rate));
    for (const f of frames) lines.push(order.flatMap(i => [
      ...at(i, 'translation', f).map((n, j) => n - rig.bones[i].translation[j]),
      ...degrees(new Quaternion().fromArray(at(i, 'rotation', f)))
    ]).join(' '));
    return new Blob([lines.join('\n') + '\n']);
  }
  const { GLTFExporter } = await import('three/examples/jsm/exporters/GLTFExporter.js');
  const scene = new Group();
  const nodes = rig.bones.map(b => {
    const node = new Bone();
    node.name = b.name;
    node.position.fromArray(b.translation); node.quaternion.fromArray(b.rotation); node.scale.fromArray(b.scale);
    return node;
  });
  rig.bones.forEach((b, i) => (nodes[b.parent] ?? scene).add(nodes[i]));
  const times = frames.map(f => f / clip.rate);
  const tracks = clip.tracks.flatMap(({ bone }) => paths.map(path => {
    const Track = path === 'rotation' ? QuaternionKeyframeTrack : VectorKeyframeTrack;
    return new Track(nodes[bone].uuid + '.' + fields[path], times, frames.flatMap(f => at(bone, path, f)));
  }));
  const animations = [new AnimationClip(clip.id, -1, tracks)];
  const data = await new GLTFExporter().parseAsync(scene, { animations, binary: format === 'glb' });
  return new Blob([data instanceof ArrayBuffer ? data : JSON.stringify(data)]);
}

export async function importExchange(file: File, frames: number, rate: number): Promise<Rig[]> {
  if (file.size > 12000000) throw new Error('size');
  const manager = new LoadingManager();
  manager.setURLModifier(url => {
    if (!/^(data:|blob:)/i.test(url)) throw new Error('external resource');
    return url;
  });
  let root: Object3D, clips: AnimationClip[];
  if (/\.bvh$/i.test(file.name)) {
    const { BVHLoader } = await import('three/examples/jsm/loaders/BVHLoader.js');
    const text = await file.text();
    const count = Number(/Frames:\s*(\d+)/i.exec(text)?.[1]);
    if (!Number.isInteger(count) || count < 1 || count > 18000 || count * (text.match(/CHANNELS/gi)?.length ?? 0) > 500000) throw new Error('size');
    const result = new BVHLoader(manager).parse(text);
    root = result.skeleton.bones[0]; clips = [result.clip];
  } else if (/\.fbx$/i.test(file.name)) {
    const { FBXLoader } = await import('three/examples/jsm/loaders/FBXLoader.js');
    root = new FBXLoader(manager).parse(await file.arrayBuffer(), ''); clips = root.animations;
  } else {
    const { GLTFLoader } = await import('three/examples/jsm/loaders/GLTFLoader.js');
    const result = await new GLTFLoader(manager).parseAsync(await file.arrayBuffer(), '');
    root = result.scene; clips = result.animations;
  }
  const nodes: Object3D[] = [];
  root.traverse(n => nodes.push(n));
  if (!clips.length || nodes.length > 4096 || clips.length * nodes.length * frames > 500000) throw new Error('size');
  const bones = nodes.map(n => ({ name: n.name || n.uuid, parent: n.parent ? nodes.indexOf(n.parent) : -1, compensateScale: false,
    rotation: n.quaternion.toArray(), translation: n.position.toArray(), scale: n.scale.toArray() }));
  return clips.map(animation => {
    const mixer = new AnimationMixer(root);
    const action = mixer.clipAction(animation);
    action.clampWhenFinished = true;
    action.setLoop(LoopOnce, 1).play();
    const tracks: Rig['clip']['tracks'] = nodes.flatMap((node, bone) => {
      const matched = animation.tracks.some(t => !(t instanceof NumberKeyframeTrack) &&
        (t.name.startsWith(node.name + '.') || t.name.startsWith(node.uuid + '.')));
      return matched ? [{ bone, rotation: [], translation: [], scale: [] }] : [];
    });
    if (!tracks.length) throw new Error('tracks');
    for (let frame = 0; frame < frames; frame++) {
      mixer.setTime(frame * animation.duration / Math.max(1, frames - 1));
      for (const t of tracks) for (const path of paths) t[path].push({ frame, value: nodes[t.bone][fields[path] as 'position' | 'scale' | 'quaternion'].toArray() });
    }
    mixer.stopAllAction(); mixer.uncacheRoot(root);
    return rigSchema.parse({ id: file.name, sourceHash: '', bones, bindings: [], clip: {
      id: animation.name || file.name, frames, rate, loop: false, tracks, materials: [], visibility: [] } });
  });
}
