/* SPDX-License-Identifier: GPL-3.0-only */
import * as T from 'three';
import { geometry, bounds, type MeshFile } from './mesh';
import { makeRig, skin } from './meshExchange';
import { previewImage, previewMap, surface } from './meshMaterials';
import type { AssetChange, ModelProperties, ModelTexture } from './modelTextureBridge';
import { evaluator, type Rig, type Sheet } from './motion';
import { worldPose } from './motionRig';

export type Actor = { file: MeshFile; textures: ModelTexture[]; rig: Rig; properties:ModelProperties; edits:AssetChange[] };
export function createStage(canvas: HTMLCanvasElement, actors: Actor[], state: () => {
  sheet: Sheet; frame: number; bone: number; path: boolean; camera: number; light: number; time: number;
  select: (i:number) => void; drag: (index:number, target:T.Vector3) => void;
}) {
  const pair = actors.length > 1;
  const renderer = new T.WebGLRenderer({ canvas, antialias: true });
  const scene = new T.Scene(), camera = new T.PerspectiveCamera(38,.9,.01,1000);
  const sky = new T.HemisphereLight(0xffffff,0x747d8f,1.7), sun = new T.DirectionalLight(0xffffff,2);
  scene.add(sky,sun);
  const size = actors.map(a => bounds(a.file.shapes.flatMap(s => s.vertices)));
  const unit = Math.max(.01,...size.map(b => b.getSize(new T.Vector3()).length()*.59));
  const grid = new T.GridHelper(unit*12,60,0xb7aba2,0x4d535c);
  scene.add(grid);
  const objects = actors.map(({file,textures,rig,properties,edits}) => {
    const { group,nodes,skeleton } = makeRig(file);
    skeleton.boneInverses = file.bones.map(b => new T.Matrix4().fromArray(b.inverseBind));
    const indices = nodes.map(b => rig.bones.findIndex(n => n.name === b.name));
    const materials = new Map<string,T.MeshStandardMaterial>();
    for (const shape of file.shapes) for (const p of shape.parts) {
      let mat = materials.get(p.material);
      if (!mat) {
        const recipe = surface(p.material,textures,properties,edits);
        mat = new T.MeshStandardMaterial({...previewMap(previewImage(recipe)),side:T.DoubleSide,roughness:.77});
        materials.set(p.material,mat);
      }
      const mesh = skin(file,shape,geometry(shape,p.indices),mat,skeleton);
      mesh.frustumCulled = false;
      (nodes[shape.rigid] ?? group).add(mesh);
    }
    scene.add(group);
    const rest = evaluator(rig,{layers:[],markers:[]});
    return { group,skeleton,rest,rig, pose(world:T.Matrix4[]) {
      nodes.forEach((node,j) => {
        const parent = file.bones[j].parent;
        const local = world[indices[j]], prev = world[indices[parent]];
        if (!local) return;
        node.matrixAutoUpdate = false;
        if (prev) node.matrix.copy(prev).invert().multiply(local);
        else node.matrix.copy(local);
      });
    }};
  });
  const line = (color:number) => new T.LineBasicMaterial({color,depthTest:false,transparent:true});
  const links = new T.LineSegments(new T.BufferGeometry(),line(0xffcf73));
  const trail = new T.Line(new T.BufferGeometry(),line(0x59e9e9));
  const dots = (color:number, size:number) => new T.Points(new T.BufferGeometry(),new T.PointsMaterial({size,sizeAttenuation:false,color,depthTest:false,transparent:true}));
  const joints = dots(0xffedce,6), marker = dots(0x57d7ff,12);
  if (!pair) scene.add(links,joints,trail,marker);
  const set = (line:T.Line | T.Points, points:T.Vector3[]) => {
    if (line.geometry.attributes.position?.count !== points.length) {
      line.geometry.dispose(); line.geometry = new T.BufferGeometry();
    }
    line.geometry.setFromPoints(points); line.frustumCulled=false;
  };
  const cameraTarget = new T.Vector3(0,Math.max(...size.map(b => b.getCenter(new T.Vector3()).y),.25*unit),0);
  camera.near=unit/1000; camera.far=unit*100;
  const {rig} = actors[0];
  let prevSheet: Sheet | undefined, at = objects[0].rest, lastBone=-2, previousCamera=-1;
  let yaw=0, pitch=.14, zoom=1, points:T.Vector3[]=[], pointer:number|undefined, target:T.Vector3|undefined;
  let x=0,y=0,index=-1;
  const plane = new T.Plane(), ray = new T.Raycaster();
  const render = () => {
    const s = state(), w=canvas.clientWidth, h=canvas.clientHeight;
    if (!w || !h) return;
    if (canvas.width!==w || canvas.height!==h) renderer.setSize(w,h,false);
    if (previousCamera!==s.camera) {
      previousCamera=s.camera;
      yaw=[0,1.22,-1.22,.46][s.camera]; pitch=s.camera===3?.32:.14; zoom=1;
    }
    const field = pair && s.camera===3;
    scene.background=new T.Color([0x343c47,0x71635e,0x253043][s.light]);
    sun.color.setHex([0xffffff,0xffce9d,0xc0d8ff][s.light]);
    sun.position.set(s.light===1?-3:2,4,3);
    sky.intensity=s.light===2?.75:1.65;
    const dist = zoom*unit*(pair?4.5:3.1)*Math.max(1,(pair?1.65:1)*h/w);
    camera.aspect=w/h; camera.updateProjectionMatrix();
    camera.position.setFromSphericalCoords(dist,Math.PI/2-pitch,yaw).add(cameraTarget);
    camera.lookAt(cameraTarget); camera.updateMatrixWorld();
    if (prevSheet!==s.sheet) { at=evaluator(rig,s.sheet); prevSheet=s.sheet; lastBone=-2; }
    objects.forEach(({group,rig:r,pose,rest},i) => {
      group.position.x=pair?(i?1:-1)*unit*(field?.65:1.05):0;
      group.rotation.y=pair&&!field?(i?-1:1)*1.32:0;
      const frame=pair?(s.time*r.clip.rate)%r.clip.frames:s.frame;
      const world=worldPose(r,i?rest:at,frame);
      pose(world);
      if (pair) return;
      points=world.map(m=>new T.Vector3().setFromMatrixPosition(m));
      set(joints,points);
      set(links,rig.bones.flatMap((b,k) => b.parent<0?[]:[points[k],points[b.parent]]));
      marker.visible=!!points[s.bone];
      if (marker.visible) set(marker,[target??points[s.bone]]);
      trail.visible=s.path && marker.visible;
      if (trail.visible && lastBone!==s.bone) {
        lastBone=s.bone;
        const count=Math.min(rig.clip.frames,121);
        set(trail,Array.from({length:count},(_,k)=>new T.Vector3().setFromMatrixPosition(
          worldPose(rig,at,k*(rig.clip.frames-1)/Math.max(1,count-1))[s.bone])));
      }
    });
    renderer.render(scene,camera);
  };
  canvas.onpointerdown = e => {
    if (pointer!==undefined) return;
    canvas.setPointerCapture(pointer=e.pointerId); x=e.offsetX; y=e.offsetY; index=-1;
    let best=13;
    if (!pair) points.forEach((p,i)=>{
      const v=p.clone().project(camera);
      const d=Math.hypot((v.x+1)*canvas.clientWidth/2-x,(1-v.y)*canvas.clientHeight/2-y);
      if (d<best) { best=d; index=i; }
    });
    if (index>=0) {
      state().select(index);
      plane.setFromNormalAndCoplanarPoint(camera.getWorldDirection(new T.Vector3()),points[index]);
    }
  };
  canvas.onpointermove=e=>{
    if (pointer!==e.pointerId) return;
    if (index<0) {
      yaw-=(e.offsetX-x)*.009; pitch=T.MathUtils.clamp(pitch+(e.offsetY-y)*.009,-1.48,1.48);
      x=e.offsetX;y=e.offsetY;
    } else if (Math.hypot(e.offsetX-x,e.offsetY-y)>3) {
      ray.setFromCamera(new T.Vector2(e.offsetX*2/canvas.clientWidth-1,1-e.offsetY*2/canvas.clientHeight),camera);
      target=ray.ray.intersectPlane(plane,new T.Vector3())??undefined;
    }
    render();
  };
  canvas.onpointerup=e=>{
    if (e.pointerId!==pointer) return;
    if (target && index>=0) state().drag(index,target);
    pointer=undefined;target=undefined;render();
  };
  canvas.onlostpointercapture=()=>{pointer=undefined;target=undefined;};
  canvas.onwheel=e=>{e.preventDefault();zoom=T.MathUtils.clamp(zoom*Math.exp(e.deltaY*.001),.15,6);render();};
  const observer=new ResizeObserver(render); observer.observe(canvas);render();
  return {render,dispose() {
    observer.disconnect();
    canvas.onwheel=canvas.onpointerup=canvas.onpointerdown=canvas.onpointermove=canvas.onlostpointercapture=null;
    scene.traverse(obj=>{
      if(obj instanceof T.Mesh || obj instanceof T.Line || obj instanceof T.Points) {
        obj.geometry.dispose(); obj.material.map?.dispose(); obj.material.dispose();
      }
    });
    for (const o of objects) o.skeleton.dispose();
    renderer.dispose();
  }};
}
