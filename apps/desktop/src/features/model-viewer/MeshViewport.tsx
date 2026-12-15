/* SPDX-License-Identifier: GPL-3.0-only */
import { useEffect, useLayoutEffect, useRef, useState } from 'react';
import * as T from 'three';
import { OrbitControls } from 'three/examples/jsm/controls/OrbitControls.js';
import { bounds, geometry, span, type MeshFile } from './mesh';
import { previewMap } from './meshMaterials';
import { makeRig, skin, textureMap } from './meshExchange';
import { useLocalization } from '../../localization';

export type Pick = { shape: number; part: number; triangle: number[]; point: T.Vector3; uv: T.Vector2; add: boolean; start: boolean; sample: boolean };
type Props = {
  file: MeshFile; shape: number; part: number; mode: string; joint: number; selected: number[];
  maps: Map<string, HTMLCanvasElement>; wire: boolean; isolate: boolean; uv: boolean; slot: number;
  pose: Map<number,number>; onPick: (pick: Pick) => void; onFinish: () => void; revision: number;
};
function create(canvas: HTMLCanvasElement, uv: boolean, file: MeshFile) {
  const renderer = new T.WebGLRenderer({ canvas, antialias: true, alpha: true, preserveDrawingBuffer: true });
  renderer.setPixelRatio(Math.min(2,devicePixelRatio));
  const scene = new T.Scene();
  const camera = uv ? new T.OrthographicCamera(-1,1,1,-1,.001,100) : new T.PerspectiveCamera(34,1,.001,100000);
  const controls = new OrbitControls(camera, canvas);
  controls.mouseButtons = { LEFT: null, MIDDLE: T.MOUSE.PAN, RIGHT: uv ? T.MOUSE.PAN : T.MOUSE.ROTATE };
  controls.enableRotate = !uv;
  const vs = file.shapes.flatMap(s => s.vertices), size = span(vs);
  const center = bounds(vs).getCenter(new T.Vector3());
  if (uv) { camera.position.set(.5,.5,4); controls.target.set(.5,.5,0); }
  else {
    camera.near = size * .001; camera.far = size * 200;
    camera.position.set(size*.68,size*.37,size*1.86).add(center);
    controls.target.copy(center);
    const grid = new T.GridHelper(size*10,100,0x78838c,0x49535e);
    grid.position.y = bounds(vs).min.y;
    scene.add(grid);
  }
  const key = new T.DirectionalLight(0xfff3de,1.95);
  key.position.set(4,6,5);
  scene.add(new T.HemisphereLight(0xf4faff,0xaab8cf,1.85), key);
  const draw = () => renderer.render(scene, camera);
  controls.update(); controls.saveState(); controls.addEventListener('change',draw);
  let framed = false;
  const observer = new ResizeObserver(() => {
    const w = canvas.clientWidth, h = canvas.clientHeight;
    if (!w || !h) return;
    renderer.setSize(w,h,false);
    if (camera instanceof T.PerspectiveCamera) {
      camera.aspect = w/h;
      if (!framed) {
        const dir = camera.position.clone().sub(center).normalize();
        const down = new T.Vector3(0,1,0).applyQuaternion(camera.quaternion);
        const right = new T.Vector3(1,0,0).applyQuaternion(camera.quaternion);
        const tangent = Math.tan(camera.fov*Math.PI/360);
        let distance = .01;
        for (const point of vs) {
          const d = new T.Vector3().fromArray(point).sub(center);
          const extent = Math.max(Math.abs(d.dot(right))/camera.aspect,Math.abs(d.dot(down)));
          distance = Math.max(distance,d.dot(dir)+1.24*extent/tangent);
        }
        camera.position.copy(center).addScaledVector(dir,distance);
        controls.update();controls.saveState();framed=true;
      }
    }
    else {
      camera.right = .58 * Math.max(1,w/h); camera.left = -camera.right;
      camera.top = .58 * Math.max(1,h/w); camera.bottom = -camera.top;
    }
    camera.updateProjectionMatrix(); draw();
  });
  observer.observe(canvas);
  return { scene, camera, controls, draw, dispose() {
    observer.disconnect(); controls.dispose(); dispose(scene); renderer.dispose();
  }};
}
function dispose(root: T.Object3D) {
  root.traverse(o => {
    if (o instanceof T.Mesh || o instanceof T.Line || o instanceof T.Points) {
      o.geometry.dispose();
      for (const m of Array.isArray(o.material) ? o.material : [o.material]) {
        if ('map' in m && m.map instanceof T.Texture) m.map.dispose();
        m.dispose();
      }
    }
    if (o instanceof T.SkinnedMesh) o.skeleton.dispose();
  });
}
export function MeshViewport(props: Props) {
  const {t} = useLocalization();
  const canvas = useRef<HTMLCanvasElement>(null);
  const runtime = useRef<ReturnType<typeof create> | null>(null);
  const [error,setError] = useState(false);
  const objects = useRef<T.Mesh[]>([]);
  const {file, shape, part, mode, joint, selected, maps, wire, isolate, uv, slot, pose, revision} = props;
  const source = useRef(file); source.current = file;
  useLayoutEffect(() => {
    try { runtime.current = create(canvas.current!,uv,source.current); }
    catch { setError(true); }
    return () => { runtime.current?.dispose(); runtime.current = null; };
  },[file.id, uv]);
  useEffect(() => {
    const view = runtime.current;
    if (!view) return;
    const {group, nodes, skeleton} = makeRig(file);
    const hits: T.Mesh[] = [];
    const heat = mode === 'rigging';
    const colors = [0x172459,0x126ee8,0x25d3c6,0xe9db39,0xf05630].map(c => new T.Color(c));
    const active = file.shapes[shape].parts[part];
    const anchor = file.shapes[shape].vertices[active.indices[0] ?? 0];
    const tile = [Math.floor(anchor[slot]),Math.floor(anchor[slot+1])];
    if (uv) {
      const canvas = maps.get(active.material);
      const plane = new T.Mesh(new T.PlaneGeometry(1,1), new T.MeshBasicMaterial({
        color: canvas ? 0xffffff : 0x4d5862, map: canvas ? textureMap(canvas) : null }));
      plane.position.set(.5,.5,-.01); group.add(plane);
    }
    file.shapes.forEach((s,i) => s.parts.forEach((p,j) => {
      const current = shape === i && part === j;
      if (!current && (isolate || uv)) return;
      const g = geometry(s,p.indices,slot);
      if (uv) {
        const positions = g.getAttribute('position');
        s.vertices.forEach((v,k) => positions.setXYZ(k, v[slot]-tile[0], v[slot+1]-tile[1],0));
      }
      const map = maps.get(p.material);
      const material = uv ? new T.MeshBasicMaterial({ transparent:true, opacity:0, side:T.DoubleSide, depthWrite:false }) :
        new T.MeshStandardMaterial({ color: heat || map ? 0xffffff : 0xb7c2ce, roughness:.88, side:T.DoubleSide,
          ...previewMap(heat ? undefined : map), vertexColors:heat, polygonOffset:true, polygonOffsetFactor:1, polygonOffsetUnits:1 });
      if (heat) {
        g.setAttribute('color', new T.Float32BufferAttribute(s.vertices.flatMap(v => {
          const w = v.slice(8,12).reduce((sum,k,n) => sum + (k===joint ? v[12+n] : 0), 0);
          const x = Math.min(4,Math.max(0,w*4)), n = Math.floor(x);
          return colors[n].clone().lerp(colors[Math.min(4,n+1)],x-n).toArray();
        }),3));
      }
      const mesh = uv ? new T.Mesh(g,material) : skin(file,s,g,material,skeleton);
      mesh.userData = {shape:i,part:j};
      (uv ? group : nodes[s.rigid] ?? group).add(mesh); hits.push(mesh);
      if ((wire || (uv && mode !== 'paint')) && !pose.size) {
        const overlay = new T.Mesh(g,new T.MeshBasicMaterial({ color:current ? 0xffcc64 : 0x14212c,
          wireframe:true, transparent:true, opacity: current ? .72 : .35, depthWrite:false }));
        mesh.add(overlay);
      }
      if (current && selected.length && !pose.size) {
        const points = new T.BufferGeometry().setFromPoints(selected.map(k => new T.Vector3().fromBufferAttribute(g.getAttribute('position'),k)));
        mesh.add(new T.Points(points, new T.PointsMaterial({color:0xffc14f,size:5,sizeAttenuation:false})));
      }
    }));
    for (const [i,degrees] of pose) nodes[i]?.rotateX(degrees*Math.PI/180);
    if (heat && !uv) {
      const helper = new T.SkeletonHelper(group);
      (helper.material as T.Material).depthTest = false;
      helper.renderOrder = 5; group.add(helper);
    }
    objects.current = hits;
    view.scene.add(group); view.draw();
    return () => { view.scene.remove(group); dispose(group); };
  }, [file, shape, part, mode, joint, selected, maps, wire, isolate, uv, slot, pose, revision]);
  function pick(event: React.PointerEvent<HTMLCanvasElement>, start: boolean) {
    const view = runtime.current;
    if (!view || !start && !['sculpt','paint','rigging'].includes(mode)) return;
    const rect = event.currentTarget.getBoundingClientRect();
    const cursor = new T.Vector2((event.clientX-rect.left)/rect.width*2-1,1-(event.clientY-rect.top)/rect.height*2);
    const ray = new T.Raycaster();
    ray.setFromCamera(cursor,view.camera);
    const hit = ray.intersectObjects(objects.current,false)[0];
    if (!hit?.face || !hit.uv) {
      if (uv && mode === 'paint') {
        const p = ray.ray.origin;
        props.onPick({shape,part,point:p,uv:new T.Vector2(p.x,p.y),triangle:[],add:false,start,sample:event.altKey});
      }
      return;
    }
    props.onPick({shape:hit.object.userData.shape,part:hit.object.userData.part,point:hit.point,
      uv:hit.uv,triangle:[hit.face.a,hit.face.b,hit.face.c],add:event.shiftKey,start,sample:event.altKey});
  }
  return <div className="mesh-view">
    <canvas ref={canvas} onContextMenu={e => e.preventDefault()} onPointerDown={e => {
      if (!e.button) { e.currentTarget.setPointerCapture(e.pointerId); pick(e,true); }
    }} onPointerMove={e => { if (e.buttons === 1 && e.currentTarget.hasPointerCapture(e.pointerId)) pick(e,false); }}
    onPointerUp={props.onFinish} onPointerCancel={props.onFinish} />
    {error && <p role="alert">{t('mesh.gpu')}</p>}
    <div className="mesh-caption">{t('mesh.' + mode)} &nbsp; / &nbsp; {file.shapes[shape].parts[part].material}</div>
    {mode === 'rigging' && <div className="mesh-heat">0 <i/> 1</div>}
    <button type="button" className="mesh-frame" onClick={() => runtime.current?.controls.reset()}>{t('mesh.center')}</button>
  </div>;
}
